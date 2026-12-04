using System.Text;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Reporting.Txt;

public sealed class BilingualTxtReportGenerator : ITxtReportGenerator
{
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private static readonly (int Num, string Zh, string En)[] FixedChapters =
    [
        (1,  "01 计算机基本信息与当前硬件环境", "Computer Overview & Hardware Environment"),
        (2,  "02 处理器信息", "CPU Information"),
        (3,  "03 显卡信息", "GPU Information"),
        (4,  "04 主板与 BIOS", "Motherboard & BIOS"),
        (5,  "05 内存信息", "Memory Information"),
        (6,  "06 设备与驱动", "Devices & Drivers"),
        (7,  "07 存储与磁盘管理", "Storage & Disk Management"),
        (8,  "08 显示器与音频", "Display & Audio"),
        (9,  "09 网络配置", "Network Configuration"),
        (10, "10 Windows 系统设置", "Windows Configuration"),
        (11, "11 电源管理", "Power Management"),
        (12, "12 Windows 安全", "Windows Security"),
        (13, "13 系统错误与事件记录", "System Errors & Event Records"),
        (14, "14 采集完整性与数据来源", "Collection Status & Data Sources")
    ];

    public string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        var safeHost = SanitizeFileToken(snapshot.ComputerName);
        var ts = snapshot.StartedAtLocal.ToString("yyyyMMdd_HHmmss");
        return language == ReportLanguage.ZhCn
            ? (snapshot.ScanMode == ScanMode.Full ? $"WDI_全面扫描_{safeHost}_{ts}.txt" : $"WDI_专项扫描_{safeHost}_{ts}.txt")
            : (snapshot.ScanMode == ScanMode.Full ? $"WDI_FullScan_{safeHost}_{ts}.txt" : $"WDI_TargetedScan_{safeHost}_{ts}.txt");
    }

    public byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sb = new StringBuilder(8192);
        void Line(string text = "") => sb.Append(text).Append("\r\n");

        var isZh = language == ReportLanguage.ZhCn;
        var basicMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "basic_system_hardware");
        var basic = basicMod?.ParsedData as BasicSystemSnapshotDto;
        var offsetSign = snapshot.UtcOffset >= TimeSpan.Zero ? "+" : "-";
        var offsetText = $"UTC{offsetSign}{snapshot.UtcOffset.Duration().ToString(@"hh\:mm")}";

        Line("================================================================================");
        Line(isZh ? "WinDevice-Inspector 诊断证据报告 | Diagnostic Evidence Report" : "WinDevice-Inspector Diagnostic Evidence Report | 诊断证据报告");
        Line("================================================================================");
        Line(isZh ? "[报告元数据 | Report Metadata]" : "[Report Metadata | 报告元数据]");
        Line($"计算机名称 | Computer Name        : {snapshot.ComputerName}");
        Line($"扫描模式 | Scan Mode              : {(snapshot.ScanMode == ScanMode.Full ? "全面扫描 | Full Scan" : "专项扫描 | Targeted Scan")}");
        Line($"报告语言 | Report Language        : {(isZh ? "简体中文 (zh-CN)" : "English (en-US)")}");
        Line($"开始时间(本地) | Start (Local)    : {snapshot.StartedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"结束时间(本地) | End (Local)      : {snapshot.EndedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"总耗时 | Elapsed Duration         : {snapshot.DurationMs} ms");
        Line($"目标时区 | Target Time Zone       : {snapshot.TimeZoneId} ({offsetText})");
        Line($"开始时间(UTC) | Start (UTC)       : {snapshot.StartedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"结束时间(UTC) | End (UTC)         : {snapshot.EndedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"执行权限 | Execution Privilege    : {snapshot.Privilege}");
        Line($"软件版本 | Software Version       : {snapshot.SoftwareVersion}");
        Line($"便携根目录 | Portable Root        : {snapshot.PortableRoot}");
        Line();

        Line("================================================================================");
        Line("[目录索引 | Table of Contents]");
        Line("================================================================================");
        foreach (var (num, zh, en) in FixedChapters)
            Line($"[{num:D2}] {zh} | {en}");
        Line();

        string Val(string? s) => string.IsNullOrWhiteSpace(s) ? "[Unavailable / 未获取到]" : s;

        foreach (var (num, zh, en) in FixedChapters)
        {
            Line("================================================================================");
            Line($"[{num:D2}] {zh} | {en}");
            Line("================================================================================");

            if (num == 1)
            {
                Line($"采集状态 | Status                 : {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"数据来源 | Data Source            : {basicMod?.DataSource ?? "N/A"}");
                Line($"计算机名称 | Computer Name        : {Val(basic?.ComputerName)}");
                Line($"操作系统 | Operating System       : {Val(basic?.OsCaption)}");
                Line($"系统版本/Build | Version / Build  : {Val(basic?.OsVersion)} / {Val(basic?.OsBuildNumber)}");
                Line($"系统架构 | OS Architecture        : {Val(basic?.OsArchitecture)}");
                Line($"当前权限 | Execution Privilege    : {snapshot.Privilege}");
            }
            else if (num == 2)
            {
                Line($"采集状态 | Status                 : {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"处理器名称 | Processor Name       : {Val(basic?.CpuName)}");
                Line($"核心/逻辑处理器 | Cores / Logical : {(basic?.CpuCores?.ToString() ?? "[Unavailable]")} / {(basic?.CpuLogicalProcessors?.ToString() ?? "[Unavailable]")}");
                Line($"基准频率 | Max Clock (MHz)        : {(basic?.CpuMaxClockMhz?.ToString() ?? "[Unavailable]")}");
            }
            else if (num == 4)
            {
                Line($"采集状态 | Status                 : {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"主板厂商/产品 | Baseboard         : {Val(basic?.BaseboardManufacturer)} / {Val(basic?.BaseboardProduct)}");
                Line($"BIOS 厂商/版本 | BIOS             : {Val(basic?.BiosManufacturer)} / {Val(basic?.BiosVersion)}");
                Line($"BIOS 日期原文 | BIOS Release Raw  : {Val(basic?.BiosReleaseDateRaw)}");
            }
            else if (num == 5)
            {
                Line($"采集状态 | Status                 : {basicMod?.Status ?? CollectionItemStatus.NotExecuted}");
                var memText = basic?.TotalPhysicalMemoryBytes is ulong bytes
                    ? $"{bytes} Bytes ({bytes / (1024.0 * 1024.0):F0} MiB)"
                    : "[Unavailable / 未获取到]";
                Line($"物理内存总容量 | Total Memory     : {memText}");
            }
            else if (num == 14)
            {
                Line("模块采集汇总 | Module Execution Summary:");
                foreach (var mod in snapshot.ModuleResults.OrderBy(m => m.ChapterNumber))
                {
                    var matchInfo = mod.MatchedCount.HasValue ? $" | MatchedCount={mod.MatchedCount.Value}" : string.Empty;
                    Line($"  - [Ch{mod.ChapterNumber:D2}] {mod.ModuleId,-24} : {mod.Status,-14} | {mod.DurationMs} ms | {mod.DataSource}{matchInfo}");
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
                Line($"采集状态 | Status                 : {mod?.Status ?? CollectionItemStatus.NotExecuted}");
                Line($"数据来源 | Data Source            : {mod?.DataSource ?? "NotImplementedInStageD"}");
                if (mod?.MatchedCount is int mc && mod.Status == CollectionItemStatus.Success && mc == 0)
                    Line("事件匹配 | Matched Events         : MatchedCount=0 (查询成功，未检索到匹配事件，不代表事件未发生)");
                foreach (var note in mod?.Notes ?? [])
                    Line($"说明 | Note                       : {note}");
                foreach (var err in mod?.Errors ?? [])
                    Line($"原始错误 | Raw Error              : [{err.ErrorCode}] {err.RawErrorMessage}");
            }
            Line();
        }

        Line("================================================================================");
        Line("报告结束 | End of Report");
        Line("================================================================================");
        var preamble = Utf8WithBom.GetPreamble();
        var payload = Utf8WithBom.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + payload.Length];
        preamble.CopyTo(result, 0);
        payload.CopyTo(result, preamble.Length);
        return result;
    }

    private static string SanitizeFileToken(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "UNKNOWN_HOST" : cleaned;
    }
}
