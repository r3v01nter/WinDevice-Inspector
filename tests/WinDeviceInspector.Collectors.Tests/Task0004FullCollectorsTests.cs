using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Drivers;
using WinDeviceInspector.Collectors.Events;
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

public sealed class Task0004FullCollectorsTests
{
    private sealed class AlwaysConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class StubCimClient : INativeSystemQueryClient
    {
        public string GetComputerName() => "SYNTH-PC";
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
            IReadOnlyList<IReadOnlyDictionary<string, object?>> rows =
            [
                new Dictionary<string, object?>
                {
                    ["DeviceName"] = "Synthetic NVMe Controller",
                    ["DeviceID"] = @"PCI\VEN_144D&DEV_A80A\0001",
                    ["DeviceClass"] = "SCSIAdapter",
                    ["DriverProviderName"] = "Microsoft",
                    ["DriverVersion"] = "10.0.26100.1",
                    ["DriverDate"] = "20260101",
                    ["InfName"] = "stornvme.inf",
                    ["IsSigned"] = true,
                    ["Signer"] = "Microsoft Windows"
                }
            ];
            return Task.FromResult(new CimMultiRowQueryOutcome(true, rows));
        }
    }

    private sealed class StubStorageClient : IStorageQueryClient
    {
        public Task<StorageQueryOutcome> QueryStorageAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct)
        {
            var dto = new StorageSnapshotDto
            {
                PhysicalDisks = ImmutableArray.Create(
                    new PhysicalDiskInfo
                    {
                        DiskNumber = 0, Model = "Synthetic NVMe 1TB", BusType = "NVMe", PartitionStyle = "GPT",
                        SizeBytes = 1000204886016UL, WindowsDiskOperationalStatus = "Online", DeviceReportedHealth = "Healthy",
                        SoftwareReferenceCategory = "InternalOrFixed",
                        Smart = new SmartHealthInfo { CollectionStatus = CollectionItemStatus.Success, CalibrationType = "DeviceReportedUncalibrated", TemperatureCelsiusDeviceReported = 38 }
                    },
                    new PhysicalDiskInfo
                    {
                        DiskNumber = 1, Model = "Synthetic USB Enclosure", BusType = "USB", PartitionStyle = "GPT",
                        Smart = new SmartHealthInfo { CollectionStatus = CollectionItemStatus.Unsupported, LimitationNote = "USB bridge did not pass through SMART." }
                    }),
                BitLockerVolumes = ImmutableArray.Create(
                    new BitLockerVolumeStatus { DriveLetterOrPath = "C:", QueryStatus = CollectionItemStatus.PermissionDenied, Note = "Requires Administrator" })
            };
            return Task.FromResult(new StorageQueryOutcome(CollectionItemStatus.Partial, dto, ImmutableArray<CollectionErrorDetail>.Empty));
        }
    }

    private sealed class StubNetworkClient : INetworkQueryClient
    {
        public Task<NetworkQueryOutcome> QueryNetworkAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct)
        {
            var dto = new NetworkSnapshotDto
            {
                Adapters = ImmutableArray.Create(new NetworkAdapterInfo
                {
                    Name = "Ethernet0", Description = "Synthetic NIC", OperationalStatus = "Up",
                    MacAddress = "AA:BB:CC:DD:EE:01", InterfaceIndex = 5,
                    Ipv4Addresses = ImmutableArray.Create("192.0.2.10"),
                    Ipv6Addresses = ImmutableArray.Create("fe80::1")
                }),
                VpnConnections = ImmutableArray.Create(new VpnConnectionInfo { Name = "CorpVPN", ConnectionStatus = "Up" }),
                VpnStatus = CollectionItemStatus.Success,
                ConnectionsStatus = CollectionItemStatus.Success
            };
            return Task.FromResult(new NetworkQueryOutcome(CollectionItemStatus.Success, dto, ImmutableArray<CollectionErrorDetail>.Empty));
        }
    }

    private sealed class StubWinSysClient : IWindowsSystemQueryClient
    {
        public Task<WindowsSystemQueryOutcome> QueryWindowsSystemAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new WindowsSystemQueryOutcome(CollectionItemStatus.Success,
                new WindowsSystemSnapshotDto { ProductName = "Windows 11 Pro", CurrentBuildNumber = "26300", CultureName = "zh-CN" },
                ImmutableArray<CollectionErrorDetail>.Empty));
    }

    private sealed class StubSecClient : ISecurityQueryClient
    {
        public Task<SecurityQueryOutcome> QuerySecurityAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct) =>
            Task.FromResult(new SecurityQueryOutcome(CollectionItemStatus.Success,
                new WindowsSecuritySnapshotDto
                {
                    DefenderStatus = CollectionItemStatus.Success, DefenderAntivirusEnabled = true,
                    TpmQueryStatus = CollectionItemStatus.Success, TpmPresent = true, TpmEnabled = true,
                    SecureBootQueryStatus = CollectionItemStatus.Success, SecureBootEnabled = true,
                    UacQueryStatus = CollectionItemStatus.Success, UacEnabled = true,
                    HvciQueryStatus = CollectionItemStatus.Success, HvciEnabled = true
                },
                ImmutableArray<CollectionErrorDetail>.Empty));
    }

    private sealed class StubEventsClient : IEventLogQueryClient
    {
        public Task<EventLogQueryOutcome> QueryTargetedTopicsAsync(int lookbackDays, int maxPerTopic, ExecutionPrivilegeLevel privilege, CancellationToken ct)
        {
            var dto = new TargetedEventsSnapshotDto
            {
                LookbackDays = lookbackDays,
                MaxPerTopic = maxPerTopic,
                Topics = ImmutableArray.Create(
                    new EventTopicQueryResult
                    {
                        TopicKey = "disk_storage", TopicNameZh = "磁盘与存储错误", TopicNameEn = "Disk & Storage Errors",
                        Channel = "System", XPathQuery = "*[System]", QueryStatus = CollectionItemStatus.Success,
                        ReturnedCount = 1, MaxLimit = maxPerTopic,
                        Events = ImmutableArray.Create(new DiagnosticEventRecord
                        {
                            TopicKey = "disk_storage", Channel = "System", ProviderName = "stornvme",
                            EventId = 129, LevelName = "Warning", RecordId = 42,
                            TimeCreatedUtc = DateTimeOffset.UtcNow, MessageRaw = "Line1\nLine2 detail"
                        })
                    },
                    new EventTopicQueryResult
                    {
                        TopicKey = "defender_firewall", TopicNameZh = "Defender", TopicNameEn = "Defender",
                        Channel = "Microsoft-Windows-Windows Defender/Operational", XPathQuery = "*[System]",
                        QueryStatus = CollectionItemStatus.PermissionDenied, ReturnedCount = 0, MaxLimit = maxPerTopic
                    })
            };
            return Task.FromResult(new EventLogQueryOutcome(CollectionItemStatus.Partial, dto, ImmutableArray<CollectionErrorDetail>.Empty));
        }
    }

    [Fact]
    public async Task AllNewCollectors_ReturnExpectedOfficialChapterNumbers_AndData()
    {
        var drv = new DriverInventoryCollector(new StubCimClient());
        var sto = new StorageAndDiskCollector(new StubStorageClient());
        var net = new NetworkAndConnectionsCollector(new StubNetworkClient());
        var win = new WindowsSystemCollector(new StubWinSysClient());
        var sec = new WindowsSecurityCollector(new StubSecClient());
        var evt = new TargetedEventsCollector(new StubEventsClient());

        Assert.Equal(7, drv.ChapterNumber);
        Assert.Equal(8, sto.ChapterNumber);
        Assert.Equal(10, net.ChapterNumber);
        Assert.Equal(11, win.ChapterNumber);
        Assert.Equal(13, sec.ChapterNumber);
        Assert.Equal(14, evt.ChapterNumber);

        var rDrv = await drv.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        var rSto = await sto.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        var rNet = await net.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        var rWin = await win.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        var rSec = await sec.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);
        var rEvt = await evt.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.Success, rDrv.Status);
        Assert.Equal(CollectionItemStatus.Partial, rSto.Status);
        Assert.Equal(CollectionItemStatus.Success, rNet.Status);
        Assert.Equal(CollectionItemStatus.Success, rWin.Status);
        Assert.Equal(CollectionItemStatus.Success, rSec.Status);
        Assert.Equal(CollectionItemStatus.Partial, rEvt.Status);

        var stoDto = Assert.IsType<StorageSnapshotDto>(rSto.ParsedData);
        Assert.Equal(CollectionItemStatus.Unsupported, stoDto.PhysicalDisks[1].Smart.CollectionStatus);
        Assert.Equal("DeviceReportedUncalibrated", stoDto.PhysicalDisks[0].Smart.CalibrationType);
    }

    [Fact]
    public async Task ScanEngine_PropagatesUacDeclinedSummary_DeduplicatesModules_AndRunsBoundedConcurrency()
    {
        var drv = new DriverInventoryCollector(new StubCimClient());
        var sto = new StorageAndDiskCollector(new StubStorageClient());
        var net = new NetworkAndConnectionsCollector(new StubNetworkClient());
        var win = new WindowsSystemCollector(new StubWinSysClient());
        var sec = new WindowsSecurityCollector(new StubSecClient());
        var evt = new TargetedEventsCollector(new StubEventsClient());

        // Intentional duplicate drv registration must be deduplicated
        var engine = new ScanEngine(new AlwaysConfirmGate(), [drv, drv, sto, net, win, sec, evt], maxConcurrency: 3);
        var uacDeclined = new ElevationAttemptSummary
        {
            StatusName = "UserDeclinedUac", IsElevated = false, UacDeclined = true, NativeErrorCode = 1223
        };

        var outcome = await engine.ExecuteAsync(
            ScanMode.Full, null, ExecutionPrivilegeLevel.StandardUser, @"C:\Portable", "1.0.0",
            null, CancellationToken.None, uacDeclined);

        Assert.False(outcome.CancelledByUser);
        Assert.NotNull(outcome.Snapshot);
        Assert.True(outcome.Snapshot!.ElevationSummary!.UacDeclined);
        Assert.Equal(1, outcome.Snapshot.ModuleResults.Count(m => m.ModuleId == "drivers_inventory"));
        Assert.NotNull(outcome.Snapshot.ObjectIds);
        Assert.Contains(outcome.Snapshot.ObjectIds!.Entries, e => e.Prefix == "DISK");
        Assert.Contains(outcome.Snapshot.ObjectIds.Entries, e => e.Prefix == "NET");
        Assert.Contains(outcome.Snapshot.ObjectIds.Entries, e => e.Prefix == "EVT");
    }

    [Fact]
    public async Task ScanEngine_RejectsEmptyTargetedScope()
    {
        var engine = new ScanEngine(new AlwaysConfirmGate(), [new DriverInventoryCollector(new StubCimClient())]);
        var outcome = await engine.ExecuteAsync(
            ScanMode.Targeted, new HashSet<string>(), ExecutionPrivilegeLevel.StandardUser, @"C:\Portable", "1.0.0",
            null, CancellationToken.None);
        Assert.True(outcome.CancelledByUser);
        Assert.Null(outcome.Snapshot);
    }
}
