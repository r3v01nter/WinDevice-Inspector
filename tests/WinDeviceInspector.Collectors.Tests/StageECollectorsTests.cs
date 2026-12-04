using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Audio;
using WinDeviceInspector.Collectors.Display;
using WinDeviceInspector.Collectors.Gpu;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Pnp;
using WinDeviceInspector.Collectors.Power;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.Usb;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class StageECollectorsTests
{
    private sealed class StubMultiRowCimClient(
        Func<string, string, CimMultiRowQueryOutcome> handler) : INativeSystemQueryClient
    {
        public string GetComputerName() => "STAGEE-STUB-HOST";
        public string GetOsArchitecture() => "X64";
        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames) =>
            new(true, new Dictionary<string, object?>());

        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
            string wmiNamespace,
            string wmiClassName,
            string[] propertyNames,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(handler(wmiNamespace, wmiClassName));
        }
    }

    private sealed class StubCfgMgrClient(Dictionary<string, CfgMgrNodeDetails>? nodes = null) : ICfgMgr32Client
    {
        public CfgMgrNodeDetails TryQueryNode(string deviceInstanceId)
        {
            if (nodes is not null && nodes.TryGetValue(deviceInstanceId, out var found))
                return found;
            return new CfgMgrNodeDetails(false, false, 0, 0, null, ImmutableArray<string>.Empty, null);
        }
    }

    private sealed class StubDisplayClient(DisplayQueryOutcome outcome) : IDisplayQueryClient
    {
        public Task<DisplayQueryOutcome> QueryDisplaysAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(outcome);
        }
    }

    private sealed class StubCoreAudioClient(CoreAudioQueryOutcome outcome) : ICoreAudioQueryClient
    {
        public Task<CoreAudioQueryOutcome> QueryEndpointsAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(outcome);
        }
    }

    private sealed class StubPowerClient(PowerQueryOutcome outcome) : IPowerQueryClient
    {
        public Task<PowerQueryOutcome> QueryPowerAndBatteryAsync(TimeSpan timeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(outcome);
        }
    }

    private sealed class AlwaysConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    [Fact]
    public async Task E01_GpuCollector_Distinguishes_Physical_And_Virtual_Adapters_And_Parses_Pci_Ids()
    {
        var cim = new StubMultiRowCimClient((_, cls) =>
        {
            if (cls == "Win32_VideoController")
            {
                return new CimMultiRowQueryOutcome(true, [
                    new Dictionary<string, object?>
                    {
                        ["Name"] = "NVIDIA GeForce RTX 4070",
                        ["AdapterCompatibility"] = "NVIDIA",
                        ["PNPDeviceID"] = @"PCI\VEN_10DE&DEV_2786&SUBSYS_40D51458&REV_A1\4&123456&0&0008",
                        ["DriverVersion"] = "32.0.15.6636",
                        ["DriverDate"] = "20250110000000.000000-000",
                        ["InfFilename"] = "oem12.inf",
                        ["Status"] = "OK",
                        ["Availability"] = 3,
                        ["ConfigManagerErrorCode"] = 0
                    },
                    new Dictionary<string, object?>
                    {
                        ["Name"] = "Parsec Virtual Display Adapter",
                        ["AdapterCompatibility"] = "Parsec Cloud Inc.",
                        ["PNPDeviceID"] = @"ROOT\DISPLAY\0000",
                        ["DriverVersion"] = "0.45.0.0",
                        ["Status"] = "OK",
                        ["ConfigManagerErrorCode"] = "invalid_int_should_not_throw"
                    }
                ]);
            }
            return new CimMultiRowQueryOutcome(true, []);
        });

        var collector = new GpuInfoCollector(cim, new StubCfgMgrClient());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<GpuSnapshotDto>(res.ParsedData);
        Assert.Equal(2, dto.Adapters.Length);
        Assert.Equal(1, dto.PhysicalAdapterCount);
        Assert.Equal(1, dto.VirtualAdapterCount);

        var phys = dto.Adapters[0];
        Assert.False(phys.IsVirtualAdapter);
        Assert.Equal("10DE", phys.PciVendorId);
        Assert.Equal("2786", phys.PciDeviceId);
        Assert.Equal("40D51458", phys.SubsystemId);
        Assert.Equal("A1", phys.RevisionId);

        var virt = dto.Adapters[1];
        Assert.True(virt.IsVirtualAdapter);
        Assert.Equal("VirtualDisplayAdapter", virt.AdapterTypeClassification);
        Assert.Null(virt.ProblemCode);
    }

    [Fact]
    public async Task E01_GpuCollector_AccessDenied_Returns_AccessDenied_And_Preserves_Raw_Error()
    {
        var cim = new StubMultiRowCimClient((_, _) =>
            new CimMultiRowQueryOutcome(false, [], new UnauthorizedAccessException("WMI access denied on Win32_VideoController")));
        var collector = new GpuInfoCollector(cim, new StubCfgMgrClient());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.AccessDenied, res.Status);
        var err = Assert.Single(res.Errors);
        Assert.Contains("WMI access denied on Win32_VideoController", err.RawErrorMessage);
    }

    [Fact]
    public async Task E02_PnpCollector_Separates_Disabled_Present_NonPresent_And_Problem_Devices()
    {
        var cim = new StubMultiRowCimClient((_, cls) =>
        {
            if (cls == "Win32_PnPEntity")
            {
                return new CimMultiRowQueryOutcome(true, [
                    new Dictionary<string, object?> { ["Name"] = "Realtek PCIe GbE", ["DeviceID"] = @"PCI\VEN_10EC&DEV_8168\1", ["PNPClass"] = "Net", ["Status"] = "OK", ["ConfigManagerErrorCode"] = 0, ["Present"] = true },
                    new Dictionary<string, object?> { ["Name"] = "Disabled Webcam", ["DeviceID"] = @"USB\VID_046D&PID_0825\2", ["PNPClass"] = "USB", ["Status"] = "Error", ["ConfigManagerErrorCode"] = 22, ["Present"] = true },
                    new Dictionary<string, object?> { ["Name"] = "Broken Audio", ["DeviceID"] = @"HDAUDIO\FUNC_01\3", ["PNPClass"] = "MEDIA", ["Status"] = "Error", ["ConfigManagerErrorCode"] = 43, ["Present"] = true },
                    new Dictionary<string, object?> { ["Name"] = "Disconnected USB Stick", ["DeviceID"] = @"USB\VID_0781&PID_5581\4", ["PNPClass"] = "USB", ["Status"] = null, ["ConfigManagerErrorCode"] = null, ["Present"] = false }
                ]);
            }
            return new CimMultiRowQueryOutcome(true, []);
        });

        var cfgNodes = new Dictionary<string, CfgMgrNodeDetails>(StringComparer.OrdinalIgnoreCase)
        {
            [@"PCI\VEN_10EC&DEV_8168\1"] = new(true, true, 0, 0, @"ACPI\PNP0A08\0", ImmutableArray.Create("PCIROOT(0)#PCI(1C00)"), "{11111111-1111-1111-1111-111111111111}")
        };

        var collector = new PnpDevicesAndDriversCollector(cim, new StubCfgMgrClient(cfgNodes));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.Administrator, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<PnpDevicesSnapshotDto>(res.ParsedData);
        Assert.Equal(4, dto.TotalCount);
        Assert.Equal(3, dto.PresentCount);
        Assert.Equal(1, dto.NonPresentCount);
        Assert.Equal(1, dto.DisabledCount);
        Assert.Equal(1, dto.WithProblemCodeCount); // ProblemCode 22 (Disabled) is NOT counted as hardware fault!
        Assert.Equal(1, dto.UnknownStatusCount);
        Assert.Equal(@"ACPI\PNP0A08\0", dto.Devices[0].ParentDeviceInstanceId);
        Assert.Null(dto.Devices[1].ParentDeviceInstanceId); // Missing parent stays null honestly
    }

    [Fact]
    public async Task E03_DisplayCollector_Handles_Missing_Edid_Without_Marking_As_Fault()
    {
        var dispOutcome = new DisplayQueryOutcome(
            Succeeded: true,
            Displays: ImmutableArray.Create(new MonitorDisplayInfo
            {
                DisplayDeviceName = @"\\.\DISPLAY1",
                MonitorFriendlyName = "Generic PnP Monitor",
                IsConnected = true,
                IsPrimary = true,
                IsVirtualDisplay = false,
                CurrentWidthPx = 2560,
                CurrentHeightPx = 1440,
                RefreshRateHz = 144,
                EdidAvailability = "NotAvailable"
            }),
            Errors: ImmutableArray<CollectionErrorDetail>.Empty,
            Notes: ImmutableArray.Create("NOTE:EDID_MISSING_NOT_FAULT"));

        var collector = new DisplayInfoCollector(new StubDisplayClient(dispOutcome));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<DisplaySnapshotDto>(res.ParsedData);
        Assert.Single(dto.Displays);
        Assert.Equal("NotAvailable", dto.Displays[0].EdidAvailability);
        Assert.Contains("NOTE:EDID_MISSING_NOT_FAULT", res.Notes);
    }

    [Fact]
    public async Task E04_AudioCollector_Separates_Controllers_And_Endpoints_And_Handles_CoreAudio_Error()
    {
        var cim = new StubMultiRowCimClient((_, cls) =>
        {
            if (cls == "Win32_SoundDevice")
                return new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "Realtek High Definition Audio", ["Manufacturer"] = "Realtek", ["PNPDeviceID"] = @"HDAUDIO\FUNC_01\1", ["Status"] = "OK", ["ConfigManagerErrorCode"] = 0 }]);
            return new CimMultiRowQueryOutcome(true, []);
        });

        var coreAudioErr = new CoreAudioQueryOutcome(false, ImmutableArray<AudioEndpointInfo>.Empty, null, null, new PlatformNotSupportedException("CoreAudio COM unavailable"));
        var collector = new AudioDevicesAndEndpointsCollector(cim, new StubCoreAudioClient(coreAudioErr));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        var dto = Assert.IsType<AudioSnapshotDto>(res.ParsedData);
        Assert.Single(dto.ControllersAndDevices);
        Assert.Empty(dto.Endpoints);
        Assert.Contains("NOTE:AUDIO_READONLY_NO_CAPTURE", res.Notes);
        Assert.Contains(res.Errors, e => e.RawErrorMessage.Contains("CoreAudio COM unavailable"));
    }

    [Fact]
    public async Task E05_UsbTopologyCollector_Builds_Roles_And_Records_Unknown_Parent_Honestly()
    {
        var cim = new StubMultiRowCimClient((_, cls) => cls switch
        {
            "Win32_USBController" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "AMD USB 3.10 eXtensible Host Controller", ["DeviceID"] = @"PCI\VEN_1022&DEV_15E0\1", ["Status"] = "OK" }]),
            "Win32_USBHub" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "USB Root Hub (USB 3.0)", ["DeviceID"] = @"USB\ROOT_HUB30\4&111", ["Status"] = "OK" }]),
            "Win32_PnPEntity" => new CimMultiRowQueryOutcome(true, [new Dictionary<string, object?> { ["Name"] = "SanDisk USB Mass Storage", ["DeviceID"] = @"USB\VID_0781&PID_5581\AA010203", ["Status"] = "OK", ["Present"] = true }]),
            _ => new CimMultiRowQueryOutcome(true, [])
        });

        var cfgNodes = new Dictionary<string, CfgMgrNodeDetails>(StringComparer.OrdinalIgnoreCase)
        {
            [@"USB\ROOT_HUB30\4&111"] = new(true, true, 0, 0, @"PCI\VEN_1022&DEV_15E0\1", ImmutableArray<string>.Empty, null)
            // Intentionally omit parent for SanDisk USB device to test unknown parent handling
        };

        var collector = new UsbTopologyCollector(cim, new StubCfgMgrClient(cfgNodes));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<UsbTopologySnapshotDto>(res.ParsedData);
        Assert.Single(dto.HostControllers);
        Assert.Single(dto.Hubs);
        Assert.Single(dto.Devices);
        Assert.Equal("0781", dto.Devices[0].VendorId);
        Assert.Equal("5581", dto.Devices[0].ProductId);
        Assert.Equal("AA010203", dto.Devices[0].SerialNumber);
        Assert.True(dto.NodesWithUnknownParent >= 1);
        Assert.Contains("NOTE:USB_NO_PROTOCOL_INFERENCE", res.Notes);
    }

    [Fact]
    public async Task E06_PowerCollector_Desktop_Without_Battery_Returns_Success_With_NotPresent()
    {
        var desktopOutcome = new PowerQueryOutcome(
            Succeeded: true,
            Snapshot: new PowerAndBatterySnapshotDto
            {
                ActivePowerPlanName = "Balanced",
                ActivePowerPlanGuid = "381B4222-F694-41F0-9685-FF5BB260DF2E",
                PowerPlanStatus = "Active",
                AcDcLineStatus = "ACOnline",
                BatteryPresence = "NotPresent"
            },
            Errors: ImmutableArray<CollectionErrorDetail>.Empty,
            Notes: ImmutableArray.Create("NOTE:DESKTOP_NO_BATTERY", "NOTE:DESKTOP_PSU_UNREADABLE"));

        var collector = new PowerAndBatteryCollector(new StubPowerClient(desktopOutcome));
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, res.Status);
        var dto = Assert.IsType<PowerAndBatterySnapshotDto>(res.ParsedData);
        Assert.Equal("NotPresent", dto.BatteryPresence);
        Assert.Empty(dto.Batteries);
        Assert.Contains("NOTE:DESKTOP_NO_BATTERY", res.Notes);
    }

    [Fact]
    public async Task ScanEngine_Single_StageE_Module_Failure_Does_Not_Block_Remaining_Modules()
    {
        var failingGpu = new GpuInfoCollector(
            new StubMultiRowCimClient((_, _) => new CimMultiRowQueryOutcome(false, [], new InvalidOperationException("Simulated GPU CIM failure"))),
            new StubCfgMgrClient());

        var healthyPower = new PowerAndBatteryCollector(new StubPowerClient(new PowerQueryOutcome(
            true,
            new PowerAndBatterySnapshotDto { ActivePowerPlanName = "Balanced", AcDcLineStatus = "ACOnline", BatteryPresence = "NotPresent" },
            ImmutableArray<CollectionErrorDetail>.Empty,
            ImmutableArray<string>.Empty)));

        var engine = new ScanEngine(new AlwaysConfirmGate(), [failingGpu, healthyPower]);
        var outcome = await engine.ExecuteAsync(ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"E:\WDI", "0.2.0-stageE", null, CancellationToken.None);

        Assert.NotNull(outcome.Snapshot);
        var gpuRes = Assert.Single(outcome.Snapshot!.ModuleResults, m => m.ModuleId == "gpu_info");
        var powerRes = Assert.Single(outcome.Snapshot.ModuleResults, m => m.ModuleId == "power_battery");
        Assert.Equal(CollectionItemStatus.Failed, gpuRes.Status);
        Assert.Equal(CollectionItemStatus.Success, powerRes.Status);
    }
}
