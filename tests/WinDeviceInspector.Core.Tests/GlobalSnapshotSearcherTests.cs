using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Search;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class GlobalSnapshotSearcherTests
{
    private static DiagnosticScanSnapshot BuildSampleSnapshot()
    {
        var now = DateTimeOffset.UtcNow;
        var basic = new BasicSystemSnapshotDto
        {
            ComputerName = "TEST-PC",
            OsCaption = "Windows 11 Pro",
            OsBuildNumber = "26300",
            CpuName = "AMD Ryzen 5 7500F",
            MemoryModules = ImmutableArray.Create(
                new MemoryDimmInfo { DeviceLocator = "DIMM_A1", Manufacturer = "Crucial", PartNumber = "CT16G48C40U5", MemoryTypeLabel = "DDR5" })
        };
        var storage = new StorageSnapshotDto
        {
            PhysicalDisks = ImmutableArray.Create(
                new PhysicalDiskInfo { FriendlyName = "Samsung SSD 980 1TB", BusType = "NVMe", MediaType = "SSD", DriveLetters = "C: D:" })
        };
        var audio = new AudioSnapshotDto
        {
            Endpoints = ImmutableArray.Create(
                new AudioEndpointInfo { FriendlyName = "HECATE G1500 BAR", Direction = "Render", EndpointState = "Active", ConnectionBusType = "USB" })
        };
        var net = new NetworkSnapshotDto
        {
            Adapters = ImmutableArray.Create(
                new NetworkAdapterInfo { Name = "WLAN", Description = "MediaTek Wi-Fi 6E", OperationalStatus = "Up" }),
            ConnectionsAndListeners = ImmutableArray.Create(
                new ActiveConnectionInfo { Protocol = "TCP", LocalEndpoint = "127.0.0.1:443", State = "LISTEN", ProcessName = "proxy-host" })
        };
        var sys = new WindowsSystemSnapshotDto
        {
            RuntimesAndEnvironments = ImmutableArray.Create(
                new RuntimeEnvironmentItem { Category = "SDK", Name = ".NET SDK 10.0", Version = "10.0.404", DataSource = "Disk" }),
            PathConflicts = ImmutableArray.Create(
                new PathConflictItem { ToolName = "python.exe", EffectivePath = @"C:\Python312\python.exe" })
        };
        var evts = new TargetedEventsSnapshotDto
        {
            Minidumps = ImmutableArray.Create(
                new MinidumpSummaryItem { FileName = "120126-9999-01.dmp", FullPath = @"C:\Windows\Minidump\120126-9999-01.dmp", SizeBytes = 1024, LastWriteUtc = now })
        };

        ModuleExecutionResult Mod(string id, int ch, object data) => new()
        {
            ModuleId = id,
            ChapterNumber = ch,
            DisplayNameZh = id,
            DisplayNameEn = id,
            Status = CollectionItemStatus.Success,
            DataSource = "Test",
            StartedAtUtc = now,
            EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = data
        };

        return new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "TEST-PC",
            SoftwareVersion = "1.2.0",
            StartedAtLocal = now,
            EndedAtLocal = now,
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now,
            EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"C:\Portable",
            ModuleResults = ImmutableArray.Create(
                Mod("basic", 1, basic),
                Mod("storage", 8, storage),
                Mod("audio", 9, audio),
                Mod("net", 10, net),
                Mod("sys", 11, sys),
                Mod("evts", 14, evts))
        };
    }

    [Fact]
    public void Search_EmptyOrNull_ReturnsEmpty()
    {
        var snap = BuildSampleSnapshot();
        Assert.Empty(GlobalSnapshotSearcher.Search(null, "Ryzen"));
        Assert.Empty(GlobalSnapshotSearcher.Search(snap, ""));
        Assert.Empty(GlobalSnapshotSearcher.Search(snap, "   "));
    }

    [Fact]
    public void Search_FindsMatchesAcrossModules_WithCorrectNavIndexAndFilterKeyword()
    {
        var snap = BuildSampleSnapshot();

        var cpu = GlobalSnapshotSearcher.Search(snap, "7500f");
        Assert.Contains(cpu, h => h.TargetNavIndex == 0 && h.Title.Contains("Ryzen"));

        var dimm = GlobalSnapshotSearcher.Search(snap, "CT16G48");
        Assert.Contains(dimm, h => h.TargetNavIndex == 1 && h.CategoryEn == "Memory DIMM");

        var disk = GlobalSnapshotSearcher.Search(snap, "samsung");
        Assert.Contains(disk, h => h.TargetNavIndex == 5 && h.Title.Contains("980") && h.FilterKeyword == "Samsung SSD 980 1TB");

        var audio = GlobalSnapshotSearcher.Search(snap, "hecate");
        Assert.Contains(audio, h => h.TargetNavIndex == 13 && h.FilterKeyword == "HECATE G1500 BAR");

        var port = GlobalSnapshotSearcher.Search(snap, "proxy-host");
        Assert.Contains(port, h => h.TargetNavIndex == 6 && h.FilterKeyword == "proxy-host");

        var rt = GlobalSnapshotSearcher.Search(snap, "10.0.404");
        Assert.Contains(rt, h => h.TargetNavIndex == 2 && h.FilterKeyword == ".NET SDK 10.0");

        var pathConflict = GlobalSnapshotSearcher.Search(snap, "python.exe");
        Assert.Contains(pathConflict, h => h.TargetNavIndex == 11 && h.FilterKeyword == "python.exe");

        var dmp = GlobalSnapshotSearcher.Search(snap, "120126-9999");
        Assert.Contains(dmp, h => h.TargetNavIndex == 7 && h.FilterKeyword == "120126-9999-01.dmp");
    }

    [Fact]
    public void Search_RespectsMaxResultsCap()
    {
        var snap = BuildSampleSnapshot();
        var hits = GlobalSnapshotSearcher.Search(snap, "a", maxResults: 2);
        Assert.Equal(2, hits.Length);
    }
}
