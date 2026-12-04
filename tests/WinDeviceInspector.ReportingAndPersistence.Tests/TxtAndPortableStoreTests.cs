using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class TxtAndPortableStoreTests
{
    private static DiagnosticScanSnapshot CreateSnapshot(DateTimeOffset startedLocal, Guid? scanId = null, ScanMode mode = ScanMode.Full)
    {
        return new DiagnosticScanSnapshot
        {
            ScanId = scanId ?? Guid.NewGuid(),
            ScanMode = mode,
            ComputerName = "TEST-HOST",
            SoftwareVersion = "0.1.1-stageD-r1",
            StartedAtLocal = startedLocal,
            EndedAtLocal = startedLocal.AddSeconds(2),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = startedLocal.ToUniversalTime(),
            EndedAtUtc = startedLocal.AddSeconds(2).ToUniversalTime(),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"E:\WinDeviceInspector",
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "basic_system_hardware",
                    ChapterNumber = 1,
                    DisplayNameZh = "基础系统",
                    DisplayNameEn = "Basic System",
                    Status = CollectionItemStatus.PartialSuccess,
                    DataSource = "CIMv2",
                    StartedAtUtc = startedLocal.ToUniversalTime(),
                    EndedAtUtc = startedLocal.ToUniversalTime().AddMilliseconds(250),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ExecutionState = "CompletedWithDetachedCimWorker",
                    ParsedData = new BasicSystemSnapshotDto
                    {
                        ComputerName = "TEST-HOST",
                        OsCaption = "Microsoft Windows 11 Pro",
                        CpuName = "Intel(R) Core(TM) i9-14900K"
                    },
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = "CIM:Win32_BIOS",
                        ErrorCode = "CIM_QUERY_TIMEOUT_DETACHED",
                        ExceptionType = nameof(TimeoutException),
                        RawErrorMessage = "Raw WMI error: Access denied or timeout on Win32_BIOS"
                    })
                })
        };
    }

    [Fact]
    public void ZhCn_Report_Has_Utf8Bom_PureCrlf_Unified_Chinese_Labels_And_Preserves_Raw_English_Evidence()
    {
        var snap = CreateSnapshot(new DateTimeOffset(2026, 12, 4, 12, 30, 45, 123, TimeSpan.Zero));
        var gen = new BilingualTxtReportGenerator();

        var zhName = gen.BuildFileName(snap, ReportLanguage.ZhCn);
        Assert.StartsWith("WDI_全面扫描_TEST-HOST_20261204_123045_123_", zhName);
        Assert.EndsWith(".txt", zhName);

        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.ZhCn);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));

        // Unified Simplified Chinese labels & headings (no mixed bilingual "| English" headers)
        Assert.Contains("WinDevice-Inspector 诊断证据报告", text);
        Assert.Contains("[报告元数据]", text);
        Assert.Contains("[目录索引]", text);
        Assert.Contains("[01] 计算机基本信息与当前硬件环境", text);
        Assert.Contains("[14] 采集完整性与数据来源", text);
        Assert.Contains("报告结束", text);
        Assert.DoesNotContain("| Computer Name", text);
        Assert.DoesNotContain("| Table of Contents", text);
        Assert.DoesNotContain("| End of Report", text);

        // Raw English hardware names, API names, error codes & raw error messages preserved verbatim
        Assert.Contains("Microsoft Windows 11 Pro", text);
        Assert.Contains("Intel(R) Core(TM) i9-14900K", text);
        Assert.Contains("CIMv2", text);
        Assert.Contains("CIM_QUERY_TIMEOUT_DETACHED", text);
        Assert.Contains("Raw WMI error: Access denied or timeout on Win32_BIOS", text);
    }

    [Fact]
    public void EnUs_Report_Has_Unified_English_Labels_And_No_Chinese_Label_Leakage()
    {
        var snap = CreateSnapshot(new DateTimeOffset(2026, 12, 4, 12, 30, 45, 123, TimeSpan.Zero));
        var gen = new BilingualTxtReportGenerator();

        var enName = gen.BuildFileName(snap, ReportLanguage.EnUs);
        Assert.StartsWith("WDI_FullScan_TEST-HOST_20261204_123045_123_", enName);
        Assert.EndsWith(".txt", enName);

        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("WinDevice-Inspector Diagnostic Evidence Report", text);
        Assert.Contains("[Report Metadata]", text);
        Assert.Contains("[Table of Contents]", text);
        Assert.Contains("[01] Computer Overview & Hardware Environment", text);
        Assert.Contains("[14] Collection Status & Data Sources", text);
        Assert.Contains("End of Report", text);

        // Ensure no Chinese UI/section labels leak into English mode
        Assert.DoesNotContain("报告元数据", text);
        Assert.DoesNotContain("目录索引", text);
        Assert.DoesNotContain("报告结束", text);
        Assert.DoesNotContain("计算机名称", text);
        Assert.DoesNotContain("采集状态", text);
        Assert.DoesNotContain("未获取到", text);

        // Raw evidence preserved verbatim
        Assert.Contains("Intel(R) Core(TM) i9-14900K", text);
        Assert.Contains("Raw WMI error: Access denied or timeout on Win32_BIOS", text);
    }

    [Fact]
    public async Task Same_Second_Consecutive_Reports_Have_Unique_Filenames_And_Never_Overwrite_Original()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_test_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var sameTimestamp = new DateTimeOffset(2026, 12, 4, 12, 0, 0, 500, TimeSpan.Zero);
            var snap1 = CreateSnapshot(sameTimestamp, Guid.NewGuid(), ScanMode.Full);
            var snap2 = CreateSnapshot(sameTimestamp, Guid.NewGuid(), ScanMode.Full);

            var gen = new BilingualTxtReportGenerator();
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            var name1 = gen.BuildFileName(snap1, ReportLanguage.ZhCn);
            var name2 = gen.BuildFileName(snap2, ReportLanguage.ZhCn);
            Assert.NotEqual(name1, name2);

            var bytes1 = gen.GenerateUtf8BomCrlfBytes(snap1, ReportLanguage.ZhCn);
            var bytes2 = gen.GenerateUtf8BomCrlfBytes(snap2, ReportLanguage.ZhCn);

            var res1 = await store.SaveReportAsync(paths, name1, bytes1, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            var res2 = await store.SaveReportAsync(paths, name2, bytes2, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);

            Assert.True(res1.Succeeded);
            Assert.True(res2.Succeeded);
            Assert.NotEqual(res1.SavedFilePath, res2.SavedFilePath);
            Assert.Equal(bytes1, await File.ReadAllBytesAsync(res1.SavedFilePath!));
            Assert.Equal(bytes2, await File.ReadAllBytesAsync(res2.SavedFilePath!));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Exact_Filename_Collision_Generates_New_Unique_File_And_Never_Overwrites_Existing_Report()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_collision_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            var originalBytes = Encoding.UTF8.GetBytes("ORIGINAL_REPORT_CONTENT_DO_NOT_OVERWRITE");
            var secondBytes = Encoding.UTF8.GetBytes("SECOND_REPORT_CONTENT");
            const string sharedFileName = "WDI_FullScan_HOST_20261204_120000_000_deadbeef.txt";

            var first = await store.SaveReportAsync(paths, sharedFileName, originalBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            var second = await store.SaveReportAsync(paths, sharedFileName, secondBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);

            Assert.True(first.Succeeded);
            Assert.False(first.RenamedDueToCollision);
            Assert.True(second.Succeeded);
            Assert.True(second.RenamedDueToCollision);
            Assert.NotEqual(first.SavedFilePath, second.SavedFilePath);

            // Original file MUST remain completely untouched!
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(first.SavedFilePath!));
            Assert.Equal(secondBytes, await File.ReadAllBytesAsync(second.SavedFilePath!));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Cancelled_Write_Cleans_Up_Residual_Temp_Files()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_tmpclean_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.SaveReportAsync(
                    paths,
                    "WDI_FullScan_HOST_cancel.txt",
                    new byte[4096],
                    (_, _) => Task.FromResult<string?>(null),
                    cts.Token));

            var leftovers = Directory.Exists(reportsDir) ? Directory.GetFiles(reportsDir, "*.tmp") : [];
            Assert.Empty(leftovers);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void PortablePathResolver_Prefers_Explicit_PortableRoot_Over_CurrentDirectory()
    {
        var store = new PortableReportStore();
        var info = store.ResolvePortablePaths(
            ["--portable-root", @"E:\测试 U盘\WDI", "--no-auto-elevate"],
            @"C:\Other\WinDeviceInspector.exe",
            @"C:\Windows\System32");

        Assert.Equal(@"E:\测试 U盘\WDI", info.PortableRoot);
        Assert.Equal(Path.Combine(@"E:\测试 U盘\WDI", "Reports"), info.ReportsDirectory);
    }
}
