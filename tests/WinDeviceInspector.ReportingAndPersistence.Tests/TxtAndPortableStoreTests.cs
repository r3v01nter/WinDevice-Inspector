using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class TxtAndPortableStoreTests
{
    [Fact]
    public void Generated_Txt_Has_Utf8Bom_PureCrlf_14Chapters_And_Consistent_Language()
    {
        var now = DateTimeOffset.Now;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "TEST-HOST",
            SoftwareVersion = "0.1.0-staged",
            StartedAtLocal = now,
            EndedAtLocal = now.AddSeconds(2),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now.ToUniversalTime(),
            EndedAtUtc = now.AddSeconds(2).ToUniversalTime(),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"E:\WinDeviceInspector",
            ModuleResults = ImmutableArray.Create(new ModuleExecutionResult
            {
                ModuleId = "basic_system_hardware",
                ChapterNumber = 1,
                DisplayNameZh = "基础系统",
                DisplayNameEn = "Basic System",
                Status = CollectionItemStatus.Success,
                DataSource = "CIMv2",
                StartedAtUtc = now.ToUniversalTime(),
                EndedAtUtc = now.ToUniversalTime(),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = new BasicSystemSnapshotDto { ComputerName = "TEST-HOST", OsCaption = "Windows 11", CpuName = "TestCPU" }
            })
        };

        var gen = new BilingualTxtReportGenerator();
        var zhName = gen.BuildFileName(snap, ReportLanguage.ZhCn);
        var enName = gen.BuildFileName(snap, ReportLanguage.EnUs);
        Assert.StartsWith("WDI_全面扫描_", zhName);
        Assert.StartsWith("WDI_FullScan_", enName);

        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.ZhCn);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        Assert.Contains("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        Assert.Contains("[01] 01 计算机基本信息与当前硬件环境", text);
        Assert.Contains("[14] 14 采集完整性与数据来源", text);
        Assert.Contains("TestCPU", text);
        Assert.Contains("NotExecuted", text);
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
