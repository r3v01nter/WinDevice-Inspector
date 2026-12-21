using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class V11SnapshotPersistenceTests
{
    [Fact]
    public void LastScanSnapshotStore_RoundTrips_StorageAndSmartAttributes_Safely()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_v11_snap_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = Path.Combine(root, "Reports"),
                SourceDescription = "Test"
            };

            var storage = new StorageSnapshotDto
            {
                PhysicalDisks =
                [
                    new PhysicalDiskInfo
                    {
                        DiskNumber = 0,
                        Model = "Samsung SSD 980 1TB",
                        DriveLetters = "C: D:",
                        Smart = new SmartHealthInfo
                        {
                            CollectionStatus = CollectionItemStatus.Success,
                            HealthPercent = 95,
                            TemperatureCelsiusDeviceReported = 33,
                            Attributes =
                            [
                                new SmartAttributeEntry
                                {
                                    IdHex = "02",
                                    Name = "Composite Temperature",
                                    RawValueText = "33 °C (306 K)",
                                    RawHexText = "0x0132",
                                    Status = "Normal"
                                }
                            ]
                        }
                    }
                ]
            };

            var snap = new DiagnosticScanSnapshot
            {
                ScanId = Guid.NewGuid(),
                ScanMode = ScanMode.Full,
                ComputerName = "TEST-PC",
                SoftwareVersion = "v1.1",
                StartedAtLocal = DateTimeOffset.Now.AddSeconds(-2),
                EndedAtLocal = DateTimeOffset.Now,
                TimeZoneId = "UTC",
                UtcOffset = TimeSpan.Zero,
                StartedAtUtc = DateTimeOffset.UtcNow.AddSeconds(-2),
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = ExecutionPrivilegeLevel.Administrator,
                PortableRoot = root,
                ModuleResults =
                [
                    new ModuleExecutionResult
                    {
                        ModuleId = "storage",
                        ChapterNumber = 8,
                        DisplayNameZh = "存储",
                        DisplayNameEn = "Storage",
                        Status = CollectionItemStatus.Success,
                        NotRunReason = NotRunReason.None,
                        StartedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(-100),
                        EndedAtUtc = DateTimeOffset.UtcNow,
                        Privilege = ExecutionPrivilegeLevel.Administrator,
                        DataSource = "Test",
                        ParsedData = storage
                    }
                ]
            };

            Assert.True(LastScanSnapshotStore.TrySave(paths, snap, out var err), err);
            var loaded = LastScanSnapshotStore.TryLoad(paths);
            Assert.NotNull(loaded);
            Assert.Equal(snap.ScanId, loaded!.ScanId);
            var loadedStorage = loaded.ModuleResults[0].ParsedData as StorageSnapshotDto;
            Assert.NotNull(loadedStorage);
            Assert.Equal("0x0132", loadedStorage!.PhysicalDisks[0].Smart.Attributes[0].RawHexText);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
