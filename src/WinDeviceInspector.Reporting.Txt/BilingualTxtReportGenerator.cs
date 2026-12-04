using System.Text;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Reporting.Txt;

public sealed class BilingualTxtReportGenerator : ITxtReportGenerator
{
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private static readonly (int Num, string Zh, string En)[] FixedChapters =
    [
        (1,  "计算机基本信息与当前硬件环境", "Computer Overview & Hardware Environment"),
        (2,  "处理器信息", "CPU Information"),
        (3,  "显卡信息", "GPU Information"),
        (4,  "主板与 BIOS", "Motherboard & BIOS"),
        (5,  "内存信息", "Memory Information"),
        (6,  "设备与驱动", "Devices & Drivers"),
        (7,  "存储与磁盘管理", "Storage & Disk Management"),
        (8,  "显示器与音频", "Display & Audio"),
        (9,  "网络配置", "Network Configuration"),
        (10, "Windows 系统设置", "Windows Configuration"),
        (11, "电源管理", "Power Management"),
        (12, "Windows 安全", "Windows Security"),
        (13, "系统错误与事件记录", "System Errors & Event Records"),
        (14, "采集完整性与数据来源", "Collection Status & Data Sources")
    ];

    public string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var safeHost = SanitizeFileToken(snapshot.ComputerName);
        var ts = snapshot.StartedAtLocal.ToString("yyyyMMdd_HHmmss_fff");
        var uniqueToken = (snapshot.ScanId == Guid.Empty ? Guid.NewGuid() : snapshot.ScanId).ToString("N")[..8];

        return language == ReportLanguage.ZhCn
            ? (snapshot.ScanMode == ScanMode.Full
                ? $"WDI_全面扫描_{safeHost}_{ts}_{uniqueToken}.txt"
                : $"WDI_专项扫描_{safeHost}_{ts}_{uniqueToken}.txt")
            : (snapshot.ScanMode == ScanMode.Full
                ? $"WDI_FullScan_{safeHost}_{ts}_{uniqueToken}.txt"
                : $"WDI_TargetedScan_{safeHost}_{ts}_{uniqueToken}.txt");
    }

    public byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sb = new StringBuilder(8192);
        void Line(string text = "") => sb.Append(text).Append("\r\n");

        var isZh = language == ReportLanguage.ZhCn;
        string L(string zh, string en) => isZh ? zh : en;
        string Val(string? s) => string.IsNullOrWhiteSpace(s) ? L("[未获取到]", "[Unavailable]") : s;

        var basicMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "basic_system_hardware");
        var basic = basicMod?.ParsedData as BasicSystemSnapshotDto;
        var offsetSign = snapshot.UtcOffset >= TimeSpan.Zero ? "+" : "-";
        var offsetText = $"UTC{offsetSign}{snapshot.UtcOffset.Duration():hh\\:mm}";

        Line("================================================================================");
        Line(L("WinDevice-Inspector 诊断证据报告", "WinDevice-Inspector Diagnostic Evidence Report"));
        Line("================================================================================");
        Line(L("[报告元数据]", "[Report Metadata]"));
        Line($"{L("计算机名称", "Computer Name"),-20}: {snapshot.ComputerName}");
        Line($"{L("扫描模式", "Scan Mode"),-20}: {(snapshot.ScanMode == ScanMode.Full ? L("全面扫描", "Full Scan") : L("专项扫描", "Targeted Scan"))}");
        Line($"{L("报告语言", "Report Language"),-20}: {(isZh ? "简体中文 (zh-CN)" : "English (en-US)")}");
        Line($"{L("扫描标识", "Scan ID"),-20}: {snapshot.ScanId:D}");
        Line($"{L("开始时间(本地)", "Start Time (Local)"),-20}: {snapshot.StartedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"{L("结束时间(本地)", "End Time (Local)"),-20}: {snapshot.EndedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"{L("总耗时", "Elapsed Duration"),-20}: {snapshot.DurationMs} ms");
        Line($"{L("目标时区", "Target Time Zone"),-20}: {snapshot.TimeZoneId} ({offsetText})");
        Line($"{L("开始时间(UTC)", "Start Time (UTC)"),-20}: {snapshot.StartedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"{L("结束时间(UTC)", "End Time (UTC)"),-20}: {snapshot.EndedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"{L("执行权限", "Execution Privilege"),-20}: {snapshot.Privilege}");
        Line($"{L("软件版本", "Software Version"),-20}: {snapshot.SoftwareVersion}");
        Line($"{L("便携根目录", "Portable Root"),-20}: {snapshot.PortableRoot}");
        Line();

        Line("================================================================================");
        Line(L("[目录索引]", "[Table of Contents]"));
        Line("================================================================================");
        foreach (var (num, zh, en) in FixedChapters)
            Line($"[{num:D2}] {L(zh, en)}");
        Line();

        foreach (var (num, zh, en) in FixedChapters)
        {
            Line("================================================================================");
            Line($"[{num:D2}] {L(zh, en)}");
            Line("================================================================================");

            if (num == 1)
            {
                Line($"{L("采集状态", "Status"),-20}: {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"{L("数据来源", "Data Source"),-20}: {basicMod?.DataSource ?? "N/A"}");
                Line($"{L("计算机名称", "Computer Name"),-20}: {Val(basic?.ComputerName)}");
                Line($"{L("操作系统", "Operating System"),-20}: {Val(basic?.OsCaption)}");
                Line($"{L("系统版本/Build", "Version / Build"),-20}: {Val(basic?.OsVersion)} / {Val(basic?.OsBuildNumber)}");
                Line($"{L("系统架构", "OS Architecture"),-20}: {Val(basic?.OsArchitecture)}");
                Line($"{L("当前权限", "Execution Privilege"),-20}: {snapshot.Privilege}");
            }
            else if (num == 2)
            {
                Line($"{L("采集状态", "Status"),-20}: {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"{L("处理器名称", "Processor Name"),-20}: {Val(basic?.CpuName)}");
                Line($"{L("核心/逻辑处理器", "Cores / Logical"),-20}: {(basic?.CpuCores?.ToString() ?? L("[未获取到]", "[Unavailable]"))} / {(basic?.CpuLogicalProcessors?.ToString() ?? L("[未获取到]", "[Unavailable]"))}");
                Line($"{L("基准频率 (MHz)", "Max Clock (MHz)"),-20}: {(basic?.CpuMaxClockMhz?.ToString() ?? L("[未获取到]", "[Unavailable]"))}");
            }
            else if (num == 4)
            {
                Line($"{L("采集状态", "Status"),-20}: {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"{L("主板厂商/产品", "Baseboard"),-20}: {Val(basic?.BaseboardManufacturer)} / {Val(basic?.BaseboardProduct)}");
                Line($"{L("BIOS 厂商/版本", "BIOS"),-20}: {Val(basic?.BiosManufacturer)} / {Val(basic?.BiosVersion)}");
                Line($"{L("BIOS 日期原文", "BIOS Release Raw"),-20}: {Val(basic?.BiosReleaseDateRaw)}");
            }
            else if (num == 5)
            {
                Line($"{L("采集状态", "Status"),-20}: {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                var memText = basic?.TotalPhysicalMemoryBytes is ulong bytes
                    ? $"{bytes} Bytes ({bytes / (1024.0 * 1024.0):F0} MiB)"
                    : L("[未获取到]", "[Unavailable]");
                Line($"{L("物理内存总容量", "Total Memory"),-20}: {memText}");
            }
            else if (num == 14)
            {
                Line(L("模块采集汇总:", "Module Execution Summary:"));
                foreach (var mod in snapshot.ModuleResults.OrderBy(m => m.ChapterNumber))
                {
                    var matchInfo = mod.MatchedCount.HasValue ? $" | MatchedCount={mod.MatchedCount.Value}" : string.Empty;
                    var execStateInfo = !string.IsNullOrWhiteSpace(mod.ExecutionState) ? $" | ExecutionState={mod.ExecutionState}" : string.Empty;
                    Line($"  - [Ch{mod.ChapterNumber:D2}] {mod.ModuleId,-24} : {mod.Status,-14} | {mod.DurationMs} ms | {mod.DataSource}{execStateInfo}{matchInfo}");
                    foreach (var err in mod.Errors)
                    {
                        Line($"      ERROR [{err.ErrorCode}] Type={err.ExceptionType} HResult={(err.HResult.HasValue ? $"0x{err.HResult.Value:X8}" : "N/A")} Native={err.NativeErrorCode?.ToString() ?? "N/A"}");
                        Line($"      RawMessage: {err.RawErrorMessage}");
                    }
                }
            }
            else
            {
                var mod = snapshot.ModuleResults.FirstOrDefault(m => m.ChapterNumber == num);
                Line($"{L("采集状态", "Status"),-20}: {mod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"{L("数据来源", "Data Source"),-20}: {mod?.DataSource ?? "NotImplementedInStageD"}");
                if (!string.IsNullOrWhiteSpace(mod?.ExecutionState))
                    Line($"{L("执行状态", "Execution State"),-20}: {mod.ExecutionState}");
                if (mod?.MatchedCount is int mc && mod.Status == CollectionItemStatus.Success && mc == 0)
                    Line($"{L("事件匹配", "Matched Events"),-20}: {L("MatchedCount=0（查询成功，未检索到匹配事件，不代表事件未发生）", "MatchedCount=0 (Query succeeded with 0 matching events; does not imply no event occurred)")}");
                foreach (var note in mod?.Notes ?? [])
                    Line($"{L("说明", "Note"),-20}: {note}");
                foreach (var err in mod?.Errors ?? [])
                    Line($"{L("原始错误", "Raw Error"),-20}: [{err.ErrorCode}] {err.RawErrorMessage}");
            }
            Line();
        }

        Line("================================================================================");
        Line(L("报告结束", "End of Report"));
        Line("================================================================================");
        var preamble = Utf8WithBom.GetPreamble();
        var body = Utf8WithBom.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    private static string SanitizeFileToken(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "UNKNOWN_HOST" : cleaned;
    }
}
