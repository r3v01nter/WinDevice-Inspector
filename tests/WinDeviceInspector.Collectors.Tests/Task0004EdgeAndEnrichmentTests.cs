using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Drivers;
using WinDeviceInspector.Collectors.Events;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Network;
using WinDeviceInspector.Collectors.Security;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Task0004EdgeAndEnrichmentTests
{
    private sealed class AlwaysConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class EmptyCimClient : INativeSystemQueryClient
    {
        private readonly bool _succeeded;
        private readonly Exception? _error;

        public EmptyCimClient(bool succeeded = true, Exception? error = null)
        {
            _succeeded = succeeded;
            _error = error;
        }

        public string GetComputerName() => "EDGE-PC";
        public string GetOsArchitecture() => "X64";

        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames) =>
            new(_succeeded, new Dictionary<string, object?>(), _error);

        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
            string wmiNamespace,
            string wmiClassName,
            string[] propertyNames,
            TimeSpan timeout,
            CancellationToken cancellationToken) =>
            Task.FromResult(new CimMultiRowQueryOutcome(_succeeded, Array.Empty<IReadOnlyDictionary<string, object?>>(), _error));
    }

    private sealed class SyntheticCollector : IDiagnosticCollectorModule
    {
        private readonly ModuleExecutionResult _result;
        public SyntheticCollector(ModuleExecutionResult result) => _result = result;
        public string ModuleId => _result.ModuleId;
        public int ChapterNumber => _result.ChapterNumber;
        public string DisplayNameZh => _result.DisplayNameZh;
        public string DisplayNameEn => _result.DisplayNameEn;
        public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(5);
        public Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken) =>
            Task.FromResult(_result);
    }

    [Fact]
    public async Task NativePowerClient_PopulatesAll8PowerSubSettings_WhenActiveSchemeAndProbesSucceed()
    {
        var schemeGuid = Guid.Parse("381b4222-f694-41f0-9685-ff5bb260df2e");
        var client = new NativePowerClient(
            new EmptyCimClient(),
            () => new NativePowerSchemeProbeResult(0, schemeGuid, "Balanced"),
            () => new NativeSystemPowerStatusProbeResult(true, 0, 1, 128, 255, 0),
            (scheme, sub, set) =>
            {
                if (set == NativePowerClient.SettingProcThrottleMin) return new NativePowerSettingIndexProbeResult(0, 5, 0, 5);
                if (set == NativePowerClient.SettingProcThrottleMax) return new NativePowerSettingIndexProbeResult(0, 100, 0, 80);
                if (set == NativePowerClient.SettingStandbyIdle) return new NativePowerSettingIndexProbeResult(0, 1800, 0, 600);
                if (set == NativePowerClient.SettingHibernateIdle) return new NativePowerSettingIndexProbeResult(0, 0, 0, 3600);
                if (set == NativePowerClient.SettingUsbSelectiveSuspend) return new NativePowerSettingIndexProbeResult(0, 1, 0, 0);
                if (set == NativePowerClient.SettingPcieAspm) return new NativePowerSettingIndexProbeResult(0, 1, 0, 2);
                if (set == NativePowerClient.SettingDiskIdle) return new NativePowerSettingIndexProbeResult(0, 1200, 0, 300);
                return new NativePowerSettingIndexProbeResult(1168, 0, 1168, 0);
            },
            () => new NativeFastStartupProbeResult(CollectionItemStatus.Success, true));

        var outcome = await client.QueryPowerAndBatteryAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.True(outcome.Succeeded);
        Assert.Equal(8, outcome.Snapshot.PowerSettings.Length);
        Assert.All(outcome.Snapshot.PowerSettings, s => Assert.Equal(CollectionItemStatus.Success, s.QueryStatus));

        var minCpu = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "Minimum Processor State");
        Assert.Equal("5%", minCpu.AcValueText);
        Assert.Equal("5%", minCpu.DcValueText);

        var sleep = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "Sleep After");
        Assert.Equal("30 min (1800s)", sleep.AcValueText);
        Assert.Equal("10 min (600s)", sleep.DcValueText);

        var hib = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "Hibernate After");
        Assert.Equal("Never (0s)", hib.AcValueText);
        Assert.Equal("60 min (3600s)", hib.DcValueText);

        var usb = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "USB Selective Suspend");
        Assert.Equal("Enabled (1)", usb.AcValueText);
        Assert.Equal("Disabled (0)", usb.DcValueText);

        var pcie = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "PCI Express Link State Power Management");
        Assert.Equal("Moderate power savings (1)", pcie.AcValueText);
        Assert.Equal("Maximum power savings (2)", pcie.DcValueText);

        var fast = outcome.Snapshot.PowerSettings.First(s => s.SettingNameEn == "Fast Startup (HiberbootEnabled)");
        Assert.Equal("Enabled (HiberbootEnabled=1)", fast.AcValueText);
        Assert.Equal("Enabled (HiberbootEnabled=1)", fast.DcValueText);
    }

    [Fact]
    public async Task NativePowerClient_MapsWin32ErrorsAndPartialAcDc_Honestly()
    {
        var schemeGuid = Guid.Parse("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        var client = new NativePowerClient(
            new EmptyCimClient(),
            () => new NativePowerSchemeProbeResult(0, schemeGuid, "High Performance"),
            () => new NativeSystemPowerStatusProbeResult(true, 0, 1, 128, 255, 0),
            (scheme, sub, set) =>
            {
                if (set == NativePowerClient.SettingProcThrottleMin) return new NativePowerSettingIndexProbeResult(0, 100, 5, 0); // Partial
                if (set == NativePowerClient.SettingProcThrottleMax) return new NativePowerSettingIndexProbeResult(5, 0, 5, 0); // PermissionDenied
                if (set == NativePowerClient.SettingStandbyIdle) return new NativePowerSettingIndexProbeResult(50, 0, 50, 0); // Unsupported
                if (set == NativePowerClient.SettingHibernateIdle) return new NativePowerSettingIndexProbeResult(1168, 0, 1168, 0); // NotFound
                return new NativePowerSettingIndexProbeResult(87, 0, 87, 0); // Failed
            },
            () => new NativeFastStartupProbeResult(CollectionItemStatus.PermissionDenied, null, "Registry access denied"));

        var outcome = await client.QueryPowerAndBatteryAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal(8, outcome.Snapshot.PowerSettings.Length);
        Assert.Equal(CollectionItemStatus.Partial, outcome.Snapshot.PowerSettings[0].QueryStatus);
        Assert.Equal("100%", outcome.Snapshot.PowerSettings[0].AcValueText);
        Assert.Null(outcome.Snapshot.PowerSettings[0].DcValueText);

        Assert.Equal(CollectionItemStatus.PermissionDenied, outcome.Snapshot.PowerSettings[1].QueryStatus);
        Assert.Equal(CollectionItemStatus.Unsupported, outcome.Snapshot.PowerSettings[2].QueryStatus);
        Assert.Equal(CollectionItemStatus.NotFound, outcome.Snapshot.PowerSettings[3].QueryStatus);
        Assert.Equal(CollectionItemStatus.Failed, outcome.Snapshot.PowerSettings[4].QueryStatus);
        Assert.Equal(CollectionItemStatus.PermissionDenied, outcome.Snapshot.PowerSettings[7].QueryStatus);
        Assert.Contains(outcome.Errors, e => e.ErrorCode == "FAST_STARTUP_READ_ERROR");
    }

    [Fact]
    public async Task NativePowerClient_Marks7SchemeSettingsUnavailable_WhenActiveSchemeFails_WhileKeepingFastStartup()
    {
        var client = new NativePowerClient(
            new EmptyCimClient(),
            () => new NativePowerSchemeProbeResult(5, null, null),
            () => new NativeSystemPowerStatusProbeResult(true, 0, 1, 255, 255, 0),
            (_, _, _) => throw new InvalidOperationException("Should not be called when active scheme failed"),
            () => new NativeFastStartupProbeResult(CollectionItemStatus.Success, false));

        var outcome = await client.QueryPowerAndBatteryAsync(TimeSpan.FromSeconds(5), CancellationToken.None);

        Assert.Equal("Unknown", outcome.Snapshot.BatteryPresence);
        Assert.Equal(8, outcome.Snapshot.PowerSettings.Length);
        for (int i = 0; i < 7; i++)
            Assert.Equal(CollectionItemStatus.Unavailable, outcome.Snapshot.PowerSettings[i].QueryStatus);

        Assert.Equal(CollectionItemStatus.Success, outcome.Snapshot.PowerSettings[7].QueryStatus);
        Assert.Equal("Disabled (HiberbootEnabled=0)", outcome.Snapshot.PowerSettings[7].AcValueText);
    }

    [Fact]
    public async Task ScanEngine_EnrichesCh01ChipsetAndBluetooth_AndCh10RecentVpnFailures()
    {
        var now = DateTimeOffset.UtcNow;
        var basicCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "basic_system", ChapterNumber = 1, DisplayNameZh = "基本信息", DisplayNameEn = "Basic",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new BasicSystemSnapshotDto { ComputerName = "ENRICH-PC", ChipsetSummary = null, BluetoothSummary = null }
        });

        var pnpCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "pnp_devices", ChapterNumber = 6, DisplayNameZh = "PnP", DisplayNameEn = "PnP",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new PnpDevicesSnapshotDto
            {
                TotalCount = 3,
                Devices = ImmutableArray.Create(
                    new PnpDeviceRecord { Name = "Intel(R) SMBus - 7AA3", ClassName = "System", Category = "System", IsPresent = true },
                    new PnpDeviceRecord { Name = "Intel(R) Management Engine Interface #1", ClassName = "System", Category = "System", IsPresent = true },
                    new PnpDeviceRecord { Name = "Intel(R) Wireless Bluetooth(R)", ClassName = "Bluetooth", Category = "Bluetooth", DeviceInstanceId = @"USB\VID_8087&PID_0033\0001", IsPresent = true })
            }
        });

        var netCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "network_diag", ChapterNumber = 10, DisplayNameZh = "网络", DisplayNameEn = "Network",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new NetworkSnapshotDto { VpnStatus = CollectionItemStatus.NotFound }
        });

        var evtCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "system_events", ChapterNumber = 14, DisplayNameZh = "事件", DisplayNameEn = "Events",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new TargetedEventsSnapshotDto
            {
                Topics = ImmutableArray.Create(new EventTopicQueryResult
                {
                    TopicKey = "vpn_failures", TopicNameZh = "VPN 失败", TopicNameEn = "VPN Failures",
                    Channel = "Application", XPathQuery = "*", QueryStatus = CollectionItemStatus.Success,
                    ReturnedCount = 1, MaxLimit = 25,
                    Events = ImmutableArray.Create(new DiagnosticEventRecord
                    {
                        TopicKey = "vpn_failures", Channel = "Application", ProviderName = "RasClient",
                        EventId = 20227, RecordId = 777, MessageRaw = "VPN dialed failed 809"
                    })
                })
            }
        });

        var engine = new ScanEngine(new AlwaysConfirmGate(), [basicCollector, pnpCollector, netCollector, evtCollector], maxConcurrency: 2);
        var outcome = await engine.ExecuteAsync(
            ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"C:\Portable", "1.0.0-opt",
            null, CancellationToken.None);

        Assert.NotNull(outcome.Snapshot);
        var basic = outcome.Snapshot!.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().Single();
        Assert.NotNull(basic.ChipsetSummary);
        Assert.Contains("Intel(R) SMBus - 7AA3", basic.ChipsetSummary);
        Assert.NotNull(basic.BluetoothSummary);
        Assert.Contains("1/1 present: Intel(R) Wireless Bluetooth(R)", basic.BluetoothSummary);

        var net = outcome.Snapshot.ModuleResults.Select(r => r.ParsedData).OfType<NetworkSnapshotDto>().Single();
        Assert.Single(net.RecentVpnFailures);
        Assert.Equal(20227, net.RecentVpnFailures[0].EventId);
    }

    [Fact]
    public async Task ScanEngine_PreservesPrePopulatedChipsetAndBluetooth_AndReportsNoneDetectedWhenAbsent()
    {
        var now = DateTimeOffset.UtcNow;
        var basicCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "basic_system", ChapterNumber = 1, DisplayNameZh = "基本信息", DisplayNameEn = "Basic",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new BasicSystemSnapshotDto { ComputerName = "KEEP-PC", ChipsetSummary = "Explicit Chipset", BluetoothSummary = null }
        });

        var pnpCollector = new SyntheticCollector(new ModuleExecutionResult
        {
            ModuleId = "pnp_devices", ChapterNumber = 6, DisplayNameZh = "PnP", DisplayNameEn = "PnP",
            Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = now, EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = new PnpDevicesSnapshotDto
            {
                TotalCount = 1,
                Devices = ImmutableArray.Create(new PnpDeviceRecord { Name = "Generic USB Mouse", ClassName = "Mouse", Category = "HID", IsPresent = true })
            }
        });

        var engine = new ScanEngine(new AlwaysConfirmGate(), [basicCollector, pnpCollector]);
        var outcome = await engine.ExecuteAsync(
            ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"C:\Portable", "1.0.0-opt",
            null, CancellationToken.None);

        var basic = outcome.Snapshot!.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().Single();
        Assert.Equal("Explicit Chipset", basic.ChipsetSummary);
        Assert.Equal("None detected in PnP inventory", basic.BluetoothSummary);
    }

    [Fact]
    public async Task DriverInventoryCollector_ReturnsPermissionDenied_WhenCimThrowsUnauthorizedAccess()
    {
        var collector = new DriverInventoryCollector(new EmptyCimClient(false, new UnauthorizedAccessException("Access denied")));
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.PermissionDenied, result.Status);
        Assert.NotEmpty(result.Errors);
    }

    [Fact]
    public async Task DriverInventoryCollector_ReturnsNotFound_WhenCimReturnsZeroRows()
    {
        var collector = new DriverInventoryCollector(new EmptyCimClient(true, null));
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.NotFound, result.Status);
    }

    private sealed class FailingStorageClient : IStorageQueryClient
    {
        public Task<StorageQueryOutcome> QueryStorageAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new StorageQueryOutcome(
                CollectionItemStatus.PermissionDenied,
                new StorageSnapshotDto(),
                ImmutableArray.Create(new CollectionErrorDetail { DataSource = "Storage", ErrorCode = "ACCESS_DENIED", RawErrorMessage = "Denied" })));
    }

    [Fact]
    public async Task StorageAndDiskCollector_PropagatesPermissionDeniedAndErrors()
    {
        var collector = new StorageAndDiskCollector(new FailingStorageClient());
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.PermissionDenied, result.Status);
        Assert.Single(result.Errors);
    }

    private sealed class FailingNetworkClient : INetworkQueryClient
    {
        public Task<NetworkQueryOutcome> QueryNetworkAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new NetworkQueryOutcome(
                CollectionItemStatus.Failed,
                new NetworkSnapshotDto(),
                ImmutableArray.Create(new CollectionErrorDetail { DataSource = "Network", ErrorCode = "NET_FAIL", RawErrorMessage = "Failed" })));
    }

    [Fact]
    public async Task NetworkAndConnectionsCollector_PropagatesFailedStatusAndErrors()
    {
        var collector = new NetworkAndConnectionsCollector(new FailingNetworkClient());
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.Failed, result.Status);
        Assert.Single(result.Errors);
    }

    private sealed class PartialWinSysClient : IWindowsSystemQueryClient
    {
        public Task<WindowsSystemQueryOutcome> QueryWindowsSystemAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new WindowsSystemQueryOutcome(
                CollectionItemStatus.Partial,
                new WindowsSystemSnapshotDto { ProductName = "Windows 11" },
                ImmutableArray.Create(new CollectionErrorDetail { DataSource = "HotFix", ErrorCode = "PARTIAL", RawErrorMessage = "Partial" })));
    }

    [Fact]
    public async Task WindowsSystemCollector_PropagatesPartialStatus()
    {
        var collector = new WindowsSystemCollector(new PartialWinSysClient());
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.Partial, result.Status);
        Assert.Single(result.Errors);
    }

    private sealed class DeniedSecurityClient : ISecurityQueryClient
    {
        public Task<SecurityQueryOutcome> QuerySecurityAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new SecurityQueryOutcome(
                CollectionItemStatus.PermissionDenied,
                new WindowsSecuritySnapshotDto { TpmQueryStatus = CollectionItemStatus.PermissionDenied },
                ImmutableArray.Create(new CollectionErrorDetail { DataSource = "TPM", ErrorCode = "DENIED", RawErrorMessage = "Requires Admin" })));
    }

    [Fact]
    public async Task WindowsSecurityCollector_PropagatesPermissionDeniedStatus()
    {
        var collector = new WindowsSecurityCollector(new DeniedSecurityClient());
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.PermissionDenied, result.Status);
        Assert.Single(result.Errors);
    }

    private sealed class EmptyEventsClient : IEventLogQueryClient
    {
        public Task<EventLogQueryOutcome> QueryTargetedTopicsAsync(int lookbackDays, int maxPerTopic, ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new EventLogQueryOutcome(
                CollectionItemStatus.NotFound,
                new TargetedEventsSnapshotDto { LookbackDays = lookbackDays, MaxPerTopic = maxPerTopic },
                ImmutableArray<CollectionErrorDetail>.Empty));
    }

    [Fact]
    public async Task TargetedEventsCollector_PropagatesNotFound_WhenNoEventsMatched()
    {
        var collector = new TargetedEventsCollector(new EmptyEventsClient());
        var result = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        Assert.Equal(CollectionItemStatus.NotFound, result.Status);
        var dto = Assert.IsType<TargetedEventsSnapshotDto>(result.ParsedData);
        Assert.Equal(7, dto.LookbackDays);
        Assert.Equal(25, dto.MaxPerTopic);
    }
}
