using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class V113ReportReaderAndSettingsTests
{
    [Fact]
    public void TxtReportReader_ParsesGenerated15ChapterReport_AndFindsLatest()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_v113_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var reportsDir = Path.Combine(root, "Reports");
            Directory.CreateDirectory(reportsDir);

            var snapshot = new DiagnosticScanSnapshot
            {
                ScanId = Guid.NewGuid(),
                ScanMode = ScanMode.Full,
                ComputerName = "OTHER-PC-01",
                SoftwareVersion = "v1.1.3",
                StartedAtLocal = new DateTimeOffset(2026, 12, 13, 19, 0, 0, TimeSpan.FromHours(8)),
                EndedAtLocal = new DateTimeOffset(2026, 12, 13, 19, 0, 5, TimeSpan.FromHours(8)),
                TimeZoneId = "China Standard Time",
                UtcOffset = TimeSpan.FromHours(8),
                StartedAtUtc = DateTimeOffset.UtcNow.AddSeconds(-5),
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = ExecutionPrivilegeLevel.Administrator,
                PortableRoot = root,
                ModuleResults =
                [
                    new ModuleExecutionResult
                    {
                        ModuleId = "basic-system",
                        ChapterNumber = 1,
                        DisplayNameZh = "基础系统",
                        DisplayNameEn = "Basic System",
                        Status = CollectionItemStatus.Success,
                        DataSource = "Test",
                        StartedAtUtc = DateTimeOffset.UtcNow.AddSeconds(-1),
                        EndedAtUtc = DateTimeOffset.UtcNow,
                        Privilege = ExecutionPrivilegeLevel.Administrator,
                        ParsedData = new BasicSystemSnapshotDto
                        {
                            ComputerName = "OTHER-PC-01",
                            OsCaption = "Windows 11 Pro",
                            CpuName = "AMD Ryzen 7 7800X3D",
                            CpuCores = 8,
                            CpuLogicalProcessors = 16
                        }
                    }
                ]
            };

            var gen = new BilingualTxtReportGenerator();
            var bytes = gen.GenerateUtf8BomCrlfBytes(snapshot, ReportLanguage.BilingualZhEn);
            var reportPath = Path.Combine(reportsDir, "OTHER-PC-01 FullScan 2026.12.13-19.00.05.txt");
            File.WriteAllBytes(reportPath, bytes);

            var sharePath = Path.Combine(reportsDir, "SHAREABLE_OTHER-PC-01.Shareable.txt");
            File.WriteAllBytes(sharePath, bytes);
            File.SetLastWriteTimeUtc(sharePath, DateTime.UtcNow.AddMinutes(5));

            Assert.True(TxtReportReader.TryParseFile(reportPath, out var parsed, out var err), err);
            Assert.NotNull(parsed);
            Assert.Equal("OTHER-PC-01", parsed!.ComputerName);
            Assert.Equal("Full", parsed.ScanMode);
            Assert.Contains("2026-12-13 19:00:00", parsed.StartedLocal);
            Assert.Equal(15, parsed.Chapters.Length);
            Assert.Contains("AMD Ryzen 7 7800X3D", parsed.CpuSummary);

            var latest = TxtReportReader.TryLoadLatestTxtReport(reportsDir);
            Assert.NotNull(latest);
            Assert.Equal(reportPath, latest!.FilePath);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void TxtReportReader_MissingFile_ReturnsFalseSafely()
    {
        var ok = TxtReportReader.TryParseFile(Path.Combine(Path.GetTempPath(), $"missing_{Guid.NewGuid():N}.txt"), out var report, out var err);
        Assert.False(ok);
        Assert.Null(report);
        Assert.False(string.IsNullOrWhiteSpace(err));
    }

    [Fact]
    public void UserSettingsStore_PersistsUnredactedAgentMode()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_v113_cfg_{Guid.NewGuid():N}");
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = Path.Combine(root, "Reports"),
                SourceDescription = "Test"
            };
            var store = new UserSettingsStore();
            var dto = new UserAppSettings
            {
                RedactHostname = false,
                RedactUsernameAndPaths = false,
                RedactSerialNumbers = false,
                RedactMacAddresses = false,
                RedactIpv4Addresses = false,
                RedactPnpUniqueInstances = false,
                AllowIpv6AutoRedaction = false
            };

            var saveRes = store.Save(paths, dto);
            Assert.True(saveRes.Succeeded, saveRes.ErrorMessage);

            var loaded = store.Load(paths);
            Assert.False(loaded.RedactHostname);
            Assert.False(loaded.RedactUsernameAndPaths);
            Assert.False(loaded.RedactSerialNumbers);
            Assert.False(loaded.RedactMacAddresses);
            Assert.False(loaded.RedactIpv4Addresses);
            Assert.False(loaded.RedactPnpUniqueInstances);
            Assert.False(loaded.AllowIpv6AutoRedaction);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }
    }
}
