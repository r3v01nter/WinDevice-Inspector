using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0004ReportPrivacyHistoryTests
{
    private static DiagnosticScanSnapshot BuildSampleSnapshot()
    {
        var reg = new ObjectIdRegistry();
        reg.Register("SYS", 1, "host:TEST-PC", "TEST-PC");
        reg.Register("DISK", 8, "disk:0", "NVMe0");
        reg.Register("NET", 10, "nic:1", "Ethernet0");
        reg.Register("EVT", 14, "evt:System:99", "stornvme/129");

        return new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "TEST-PC",
            SoftwareVersion = "1.0.0-task0004",
            StartedAtLocal = DateTimeOffset.Now,
            EndedAtLocal = DateTimeOffset.Now.AddSeconds(1),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = DateTimeOffset.UtcNow,
            EndedAtUtc = DateTimeOffset.UtcNow.AddSeconds(1),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ElevationSummary = new ElevationAttemptSummary
            {
                StatusName = "UserDeclinedUac", IsElevated = false, UacDeclined = true, NativeErrorCode = 1223
            },
            PortableRoot = @"C:\Users\TestUser\Portable",
            ObjectIds = reg,
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "network_diag", ChapterNumber = 10, DisplayNameZh = "网络与当前连接", DisplayNameEn = "Network & Current Connections",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new NetworkSnapshotDto
                    {
                        Adapters = ImmutableArray.Create(new NetworkAdapterInfo
                        {
                            Name = "Ethernet0", MacAddress = "AA:BB:CC:DD:EE:FF", InterfaceIndex = 1,
                            Ipv4Addresses = ImmutableArray.Create("192.0.2.55"),
                            Ipv6Addresses = ImmutableArray.Create("fe80::1234")
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "system_events", ChapterNumber = 14, DisplayNameZh = "定向错误与事件记录", DisplayNameEn = "Relevant Errors & Event Records",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new TargetedEventsSnapshotDto
                    {
                        Topics = ImmutableArray.Create(new EventTopicQueryResult
                        {
                            TopicKey = "disk_storage", TopicNameZh = "磁盘与存储错误", TopicNameEn = "Disk & Storage Errors",
                            Channel = "System", XPathQuery = "*", QueryStatus = CollectionItemStatus.Success, ReturnedCount = 1, MaxLimit = 25,
                            Events = ImmutableArray.Create(new DiagnosticEventRecord
                            {
                                TopicKey = "disk_storage", Channel = "System", ProviderName = "stornvme", EventId = 129, RecordId = 99,
                                MessageRaw = "First line error\nSecond line detail"
                            })
                        })
                    }
                })
        };
    }

    [Fact]
    public void Bilingual15ChapterReport_HasUtf8BomPureCrlf_All15Chapters_UacDecline_AndMultilineEvents()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildSampleSnapshot();
        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);

        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));

        for (int ch = 1; ch <= 15; ch++)
            Assert.Contains($"[{ch:D2}] ", text);

        Assert.Contains("[TOC]", text);
        Assert.Contains("UserDeclinedUac", text);
        Assert.Contains("UacDeclined=True", text);
        Assert.Contains("      | Second line detail", text);
    }

    [Fact]
    public void ReportRedactionService_PreservesRawBytes_RedactsNonIpv6_AndHardGatesIpv6Off()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildSampleSnapshot();
        var rawBytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var rawSnapshotCopy = rawBytes.ToArray();

        var svc = new ReportRedactionService();
        // Even if caller tries AllowIpv6AutoRedaction = true, TASK-0003 gate keeps it disabled
        var result = svc.CreateShareableRedactedCopy(rawBytes, snap, new RedactionPolicy { AllowIpv6AutoRedaction = true });

        Assert.Equal(rawSnapshotCopy, rawBytes); // Raw bytes untouched!
        Assert.False(result.Ipv6AutoRedactionEnabled);
        Assert.Contains("NOT VERIFIED", result.Ipv6GateStatus);

        var shareText = Encoding.UTF8.GetString(result.RedactedUtf8BomCrlfBytes, 3, result.RedactedUtf8BomCrlfBytes.Length - 3);
        Assert.Contains("IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)", shareText);
        Assert.DoesNotContain("TEST-PC", shareText);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", shareText);
        Assert.DoesNotContain("192.0.2.55", shareText);
    }

    [Fact]
    public async Task LocalScanHistoryStore_QuarantinesCorruptIndex_RebuildsFromTxt_AndBlocksPathTraversal()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "wdi_hist_test_" + Guid.NewGuid().ToString("N"));
        var reportsDir = Path.Combine(tempRoot, "Reports");
        var histDir = Path.Combine(tempRoot, ".wdi_history");
        Directory.CreateDirectory(reportsDir);
        Directory.CreateDirectory(histDir);

        try
        {
            var paths = new PortablePathInfo { PortableRoot = tempRoot, ReportsDirectory = reportsDir, SourceDescription = "Test" };
            var gen = new BilingualTxtReportGenerator();
            var snap = BuildSampleSnapshot();
            var txtPath = Path.Combine(reportsDir, gen.BuildFileName(snap, ReportLanguage.BilingualZhEn));
            await File.WriteAllBytesAsync(txtPath, gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn));

            // Write corrupt index.json
            await File.WriteAllTextAsync(Path.Combine(histDir, "index.json"), "{ CORRUPT JSON !!!");

            var store = new LocalScanHistoryStore();
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);

            Assert.True(loaded.CorruptIndexQuarantined);
            Assert.True(loaded.IndexRebuiltFromTxt);
            Assert.Single(loaded.Entries);
            Assert.Equal(Path.GetFileName(txtPath), loaded.Entries[0].FileName);

            // Path traversal must be rejected
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @"..\outside.txt", deleteTxtFile: true, CancellationToken.None));
            Assert.True(File.Exists(txtPath));
        }
        finally
        {
            if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, recursive: true);
        }
    }
}
