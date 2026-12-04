using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Audio;
using WinDeviceInspector.Collectors.Display;
using WinDeviceInspector.Collectors.Gpu;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Pnp;
using WinDeviceInspector.Collectors.Power;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.Usb;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

/// <summary>
/// TASK-0003-AUDIT-R1 独立审计定点修复回归测试（10 项，全部为受控 Mock/Stub 单元测试，不冒充真实硬件验收）。
/// </summary>
public sealed class StageEAuditRegressionTests
{
    private sealed class StubCim(Func<string, string, CimMultiRowQueryOutcome> handler) : INativeSystemQueryClient
    {
        public string GetComputerName() => "AUDIT-R1-HOST";
        public string GetOsArchitecture() => "X64";
        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames) => new(true, new Dictionary<string, object?>());
        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(string ns, string cls, string[] props, TimeSpan timeout, CancellationToken ct)
            => Task.FromResult(handler(ns, cls));
    }

    private sealed class EmptyCfgMgr : ICfgMgr32Client
    {
        public CfgMgrNodeDetails TryQueryNode(string deviceInstanceId) =>
            new(false, false, 0, 0, null, ImmutableArray<string>.Empty, null);
    }

    private sealed class StubCoreAudio(CoreAudioQueryOutcome outcome) : ICoreAudioQueryClient
    {
        public Task<CoreAudioQueryOutcome> QueryEndpointsAsync(CancellationToken ct) => Task.FromResult(outcome);
    }

    [Fact]
    public async Task E06_Power_Native_Api_Failures_Record_Win32_Errors_And_Never_Pretend_Success()
    {
        var cim = new StubCim((_, _) => new CimMultiRowQueryOutcome(true, []));
        var client = new NativePowerClient(
            cim,
            schemeProbe: () => new NativePowerSchemeProbeResult(ReturnCode: 5, SchemeGuid: null, FriendlyName: null),
            systemPowerProbe: () => new NativeSystemPowerStatusProbeResult(Succeeded: false, Win32Error: 31, 255, 255, 255, 0));

        var collector = new PowerAndBatteryCollector(client);
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Failed, res.Status);
        Assert.Equal("Faulted", res.ExecutionState);
        Assert.Contains(res.Errors, e => e.ErrorCode == "POWER_SCHEME_WIN32_ERROR" && e.NativeErrorCode == 5);
        Assert.Contains(res.Errors, e => e.ErrorCode == "GET_SYSTEM_POWER_STATUS_FAILED" && e.NativeErrorCode == 31);
        var dto = Assert.IsType<PowerAndBatterySnapshotDto>(res.ParsedData);
        Assert.Equal("Unknown", dto.BatteryPresence);
    }

    [Fact]
    public async Task E06_Power_Unknown_BatteryFlag_255_Is_Never_Converted_To_NotPresent()
    {
        var cim = new StubCim((_, _) => new CimMultiRowQueryOutcome(true, []));
        var client = new NativePowerClient(
            cim,
            schemeProbe: () => new NativePowerSchemeProbeResult(0, Guid.Parse("381B4222-F694-41F0-9685-FF5BB260DF2E"), "Balanced"),
            systemPowerProbe: () => new NativeSystemPowerStatusProbeResult(Succeeded: true, Win32Error: 0, AcLineStatus: 1, BatteryFlag: 255, BatteryLifePercent: 255, SystemStatusFlag: 0));

        var collector = new PowerAndBatteryCollector(client);
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<PowerAndBatterySnapshotDto>(res.ParsedData);
        Assert.Equal("Unknown", dto.BatteryPresence);
        Assert.DoesNotContain("NOTE:DESKTOP_NO_BATTERY", res.Notes);
    }

    [Fact]
    public async Task E06_Power_BatteryCycleCount_Query_Failure_Records_Error_And_PartialSuccess()
    {
        var cim = new StubCim((ns, cls) => cls switch
        {
            "Win32_Battery" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "BAT0", ["EstimatedChargeRemaining"] = 80 }]),
            "BatteryCycleCount" => new CimMultiRowQueryOutcome(false, [], new UnauthorizedAccessException("WMI root\\wmi BatteryCycleCount denied")),
            _ => new CimMultiRowQueryOutcome(true, [])
        });
        var client = new NativePowerClient(
            cim,
            schemeProbe: () => new NativePowerSchemeProbeResult(0, Guid.Parse("381B4222-F694-41F0-9685-FF5BB260DF2E"), "Balanced"),
            systemPowerProbe: () => new NativeSystemPowerStatusProbeResult(true, 0, 1, 1, 80, 0));

        var collector = new PowerAndBatteryCollector(client);
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Contains(res.Errors, e => e.ErrorCode == "WMI_BATTERY_CYCLECOUNT_UNAVAILABLE");
        var dto = Assert.IsType<PowerAndBatterySnapshotDto>(res.ParsedData);
        Assert.Equal("Present", dto.BatteryPresence);
        Assert.Single(dto.Batteries);
    }

    [Fact]
    public async Task E04_Audio_CoreAudio_HResult_Failure_Records_HResult_And_Does_Not_Claim_Success()
    {
        var cim = new StubCim((_, _) => new CimMultiRowQueryOutcome(false, [], new InvalidOperationException("Win32_SoundDevice failed")));
        var comErr = new CollectionErrorDetail
        {
            DataSource = "CoreAudio:EnumAudioEndpoints(Render)",
            ErrorCode = "COREAUDIO_ENUM_FAILED",
            HResult = unchecked((int)0x80070005),
            RawErrorMessage = "IMMDeviceEnumerator.EnumAudioEndpoints(Render) failed with HRESULT 0x80070005."
        };
        var audioOutcome = new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, null, ImmutableArray.Create(comErr), PartialData: false);

        var collector = new AudioDevicesAndEndpointsCollector(cim, new StubCoreAudio(audioOutcome));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Failed, res.Status);
        Assert.Contains(res.Errors, e => e.ErrorCode == "COREAUDIO_ENUM_FAILED" && e.HResult == unchecked((int)0x80070005));
    }

    [Fact]
    public async Task E04_Audio_Partial_Endpoint_Failure_Returns_PartialSuccess_And_Preserves_Good_Endpoints()
    {
        var cim = new StubCim((_, cls) => cls == "Win32_SoundDevice"
            ? new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "Realtek Audio", ["PNPDeviceID"] = @"HDAUDIO\1" }])
            : new CimMultiRowQueryOutcome(true, []));
        var goodEp = new AudioEndpointInfo { EndpointId = "{ep-1}", FriendlyName = "Speakers", Direction = "Render", EndpointState = "Active", IsDefaultPlayback = true };
        var itemErr = new CollectionErrorDetail
        {
            DataSource = "CoreAudio:IMMDeviceCollection.Item(Capture[0])",
            ErrorCode = "COREAUDIO_ITEM_FAILED",
            HResult = unchecked((int)0x88890004),
            RawErrorMessage = "IMMDeviceCollection.Item(0) for Capture failed with HRESULT 0x88890004."
        };
        var audioOutcome = new CoreAudioQueryOutcome(true, ImmutableArray.Create(goodEp), "Speakers", null, null, ImmutableArray.Create(itemErr), PartialData: true);

        var collector = new AudioDevicesAndEndpointsCollector(cim, new StubCoreAudio(audioOutcome));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        var dto = Assert.IsType<AudioSnapshotDto>(res.ParsedData);
        Assert.Single(dto.Endpoints);
        Assert.Contains(res.Errors, e => e.ErrorCode == "COREAUDIO_ITEM_FAILED");
    }

    [Fact]
    public async Task E03_Display_WmiMonitorConnectionParams_Failure_Records_Error_And_Detached_State()
    {
        var cim = new StubCim((_, cls) => cls switch
        {
            "WmiMonitorID" => new CimMultiRowQueryOutcome(true, []),
            "WmiMonitorConnectionParams" => new CimMultiRowQueryOutcome(
                Succeeded: false,
                Rows: [],
                Error: new TimeoutException("WmiMonitorConnectionParams timed out"),
                TimedOut: true,
                BackgroundWorkerStillRunning: true),
            _ => new CimMultiRowQueryOutcome(true, [])
        });

        var client = new NativeDisplayClient(cim);
        var collector = new DisplayInfoCollector(client);
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Contains(res.Errors, e => e.ErrorCode == "WMI_MONITOR_CONN_TIMEOUT_DETACHED");
        Assert.True(res.ExecutionState is "CompletedWithDetachedCimWorker" or "DetachedBackgroundWorkerStillRunning");
        var dto = Assert.IsType<DisplaySnapshotDto>(res.ParsedData);
        Assert.All(dto.Displays, d =>
        {
            Assert.Null(d.DesktopEffectiveWidthPx);
            Assert.Null(d.DesktopEffectiveHeightPx);
        });
    }

    [Fact]
    public async Task E01_Gpu_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed()
    {
        var cim = new StubCim((_, cls) => cls switch
        {
            "Win32_VideoController" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "RTX 4070", ["PNPDeviceID"] = @"PCI\VEN_10DE&DEV_2786\1" }]),
            "Win32_PnPSignedDriver" => new CimMultiRowQueryOutcome(false, [], new TimeoutException("Driver table timeout"), TimedOut: true, BackgroundWorkerStillRunning: true),
            _ => new CimMultiRowQueryOutcome(true, [])
        });

        var collector = new GpuInfoCollector(cim, new EmptyCfgMgr());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Equal("CompletedWithDetachedCimWorker", res.ExecutionState);
        Assert.Contains(res.Errors, e => e.ErrorCode == "CIM_DRIVER_TIMEOUT_DETACHED");
    }

    [Fact]
    public async Task E02_Pnp_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed()
    {
        var cim = new StubCim((_, cls) => cls switch
        {
            "Win32_PnPEntity" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "Dev1", ["DeviceID"] = @"PCI\1", ["Present"] = true, ["ConfigManagerErrorCode"] = 0, ["Status"] = "OK" }]),
            "Win32_PnPSignedDriver" => new CimMultiRowQueryOutcome(false, [], new TimeoutException("PnP driver timeout"), TimedOut: true, BackgroundWorkerStillRunning: true),
            _ => new CimMultiRowQueryOutcome(true, [])
        });

        var collector = new PnpDevicesAndDriversCollector(cim, new EmptyCfgMgr());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Equal("CompletedWithDetachedCimWorker", res.ExecutionState);
        Assert.Contains(res.Errors, e => e.ErrorCode == "CIM_PNPDRIVER_TIMEOUT_DETACHED");
    }

    [Fact]
    public async Task E05_Usb_Single_Query_Timeout_Records_Detached_State_And_Preserves_Other_Nodes()
    {
        var cim = new StubCim((_, cls) => cls switch
        {
            "Win32_USBController" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "AMD xHCI", ["DeviceID"] = @"PCI\VEN_1022\1", ["Status"] = "OK" }]),
            "Win32_USBHub" => new CimMultiRowQueryOutcome(false, [], new TimeoutException("Win32_USBHub timeout"), TimedOut: true, BackgroundWorkerStillRunning: true),
            "Win32_PnPEntity" => new CimMultiRowQueryOutcome(true, []),
            _ => new CimMultiRowQueryOutcome(true, [])
        });

        var collector = new UsbTopologyCollector(cim, new EmptyCfgMgr());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Equal("CompletedWithDetachedCimWorker", res.ExecutionState);
        Assert.Contains(res.Errors, e => e.ErrorCode == "CIM_USB_TIMEOUT_DETACHED");
        var dto = Assert.IsType<UsbTopologySnapshotDto>(res.ParsedData);
        Assert.Single(dto.HostControllers);
    }

    [Fact]
    public async Task E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted_And_Disabled_Is_Not_HardwareFault()
    {
        var cim = new StubCim((_, cls) => cls == "Win32_PnPEntity"
            ? new CimMultiRowQueryOutcome(true, [
                new Dictionary<string, object?> { ["Name"] = "UnknownOnlineDev", ["DeviceID"] = @"PCI\UNK1", ["Status"] = null, ["ConfigManagerErrorCode"] = null, ["Present"] = true },
                new Dictionary<string, object?> { ["Name"] = "DisabledDev", ["DeviceID"] = @"USB\DIS1", ["Status"] = "Error", ["ConfigManagerErrorCode"] = 22, ["Present"] = true },
                new Dictionary<string, object?> { ["Name"] = "ErrorNotStartedDev", ["DeviceID"] = @"PCI\ERR1", ["Status"] = "Error", ["ConfigManagerErrorCode"] = 10, ["Present"] = true }
            ])
            : new CimMultiRowQueryOutcome(true, []));

        var collector = new PnpDevicesAndDriversCollector(cim, new EmptyCfgMgr());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        var dto = Assert.IsType<PnpDevicesSnapshotDto>(res.ParsedData);
        Assert.Equal(1, dto.UnknownStatusCount);
        Assert.Equal(1, dto.DisabledCount);
        Assert.Equal(1, dto.WithProblemCodeCount); // Only ProblemCode 10; Disabled(22) excluded
        Assert.Equal(1, dto.NotStartedCount);      // Only ErrorNotStartedDev; UnknownOnlineDev & DisabledDev excluded!
    }
}
