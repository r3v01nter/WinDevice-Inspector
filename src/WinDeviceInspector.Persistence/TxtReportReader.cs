using System.Collections.Immutable;
using System.Text;
using System.Text.RegularExpressions;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Persistence;

public enum ReportRedactionTier
{
    RawOrUnredacted = 0,
    PartiallyRedacted = 1,
    ShareableRedacted = 2
}

public sealed record LoadedTxtChapter(
    int ChapterNumber,
    string Title,
    string Content);

public sealed record LoadedTxtReport(
    string FilePath,
    string FileName,
    long FileSizeBytes,
    DateTimeOffset FileLastWriteLocal,
    string ComputerName,
    string ScanMode,
    string StartedLocal,
    string EndedLocal,
    string Privilege,
    string SoftwareVersion,
    bool IsShareableRedacted,
    string OsSummary,
    string CpuSummary,
    string GpuSummary,
    string MotherboardSummary,
    string MemorySummary,
    string StorageSummary,
    string DisplayAudioSummary,
    string ChipsetBtSummary,
    string NetworkSummary,
    string PowerSecuritySummary,
    ImmutableArray<LoadedTxtChapter> Chapters,
    string FullText,
    EnvelopeVerificationResult? EnvelopeVerification = null,
    ReportRedactionTier RedactionTier = ReportRedactionTier.RawOrUnredacted);

/// <summary>
/// 读取并解析 WinDevice-Inspector 生成的 15 章双语 TXT 报告（支持本机最新报告及外部导入报告）。
/// 只读操作，绝不修改原文件。
/// </summary>
public static partial class TxtReportReader
{
    public const long MaxReportFileBytes = 32L * 1024 * 1024;

    [GeneratedRegex(@"^\[(\d{2})\]\s+(.+)$", RegexOptions.Compiled)]
    private static partial Regex ChapterHeadingRegex();

    public static bool TryParseFile(string filePath, out LoadedTxtReport? report, out string? errorMessage)
    {
        report = null;
        errorMessage = null;

        try
        {
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
            {
                errorMessage = "报告文件不存在 / Report file not found.";
                return false;
            }

            if ((File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
            {
                errorMessage = "安全策略拒绝读取符号链接/连接点报告 / ReparsePoint/symlink reports are blocked.";
                return false;
            }

            var fi = new FileInfo(filePath);
            if (fi.Length > MaxReportFileBytes)
            {
                errorMessage = $"报告文件超过 {MaxReportFileBytes / (1024 * 1024)} MiB 安全上限 / Report exceeds safe size cap.";
                return false;
            }
            var text = File.ReadAllText(filePath, Encoding.UTF8);
            if (string.IsNullOrWhiteSpace(text))
            {
                errorMessage = "报告文件为空 / Report file is empty.";
                return false;
            }

            var lines = text.Replace("\r\n", "\n").Split('\n');
            bool hasFormatHeader = lines.Take(35).Any(static l => l.Contains("FormatVersion: WDI-TXT-15CH-v2", StringComparison.OrdinalIgnoreCase));
            string computerName = ExtractHeaderValue(lines, "计算机名称", "Computer Name", "计算机名", "ComputerName") ?? "Unknown";
            string scanMode = ExtractHeaderValue(lines, "扫描模式", "ScanMode") ?? "Unknown";
            string startedLocal = ExtractHeaderValue(lines, "开始时间 (本地)", "Started (Local)") ?? fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
            string endedLocal = ExtractHeaderValue(lines, "结束时间 (本地)", "Ended (Local)") ?? startedLocal;
            string privilege = ExtractHeaderValue(lines, "执行权限", "Privilege") ?? "Unknown";
            string softwareVersion = ExtractHeaderValue(lines, "软件版本", "SoftwareVersion") ?? "Unknown";
            // Only inspect the leading notice header (first 25 lines) so embedded body text cannot spoof a shareable copy banner.
            var headText = string.Join("\n", lines.Take(25));
            bool hasUnredactedBanner = headText.Contains("[UNREDACTED COPY NOTICE", StringComparison.OrdinalIgnoreCase)
                || fi.Name.StartsWith("UNREDACTED_", StringComparison.OrdinalIgnoreCase);
            bool hasPartialBanner = headText.Contains("[PARTIALLY REDACTED COPY NOTICE", StringComparison.OrdinalIgnoreCase);
            bool hasShareableBanner = headText.Contains("[SHAREABLE COPY NOTICE", StringComparison.OrdinalIgnoreCase)
                || headText.Contains("[SHAREABLE REDACTED COPY]", StringComparison.OrdinalIgnoreCase);
            var redactionTier = hasUnredactedBanner
                ? ReportRedactionTier.RawOrUnredacted
                : (hasPartialBanner
                    ? ReportRedactionTier.PartiallyRedacted
                    : ((hasShareableBanner || fi.Name.Contains(".Shareable.", StringComparison.OrdinalIgnoreCase))
                        ? ReportRedactionTier.ShareableRedacted
                        : ReportRedactionTier.RawOrUnredacted));
            bool isShareable = redactionTier == ReportRedactionTier.ShareableRedacted;
            var envelope = ReportEvidenceEnvelope.VerifyEnvelope(text);

            // Parse chapters [01] .. [15]
            var chapters = ImmutableArray.CreateBuilder<LoadedTxtChapter>();
            int? currentNum = null;
            string? currentTitle = null;
            var sb = new StringBuilder();

            foreach (var rawLine in lines)
            {
                var trimmed = rawLine.TrimEnd();
                // Chapter headers in WDI-TXT-15CH-v2 are top-level `[01] ...` (not indented TOC lines)
                if (!rawLine.StartsWith(' ') && ChapterHeadingRegex().Match(trimmed) is { Success: true } m &&
                    int.TryParse(m.Groups[1].Value, out var chNum) && chNum is >= 1 and <= 15)
                {
                    if (currentNum.HasValue && currentTitle is not null)
                    {
                        chapters.Add(new LoadedTxtChapter(currentNum.Value, currentTitle, sb.ToString().TrimEnd()));
                    }
                    currentNum = chNum;
                    currentTitle = trimmed;
                    sb.Clear();
                    sb.AppendLine(trimmed);
                }
                else if (currentNum.HasValue)
                {
                    sb.AppendLine(trimmed);
                }
            }

            if (currentNum.HasValue && currentTitle is not null)
            {
                chapters.Add(new LoadedTxtChapter(currentNum.Value, currentTitle, sb.ToString().TrimEnd()));
            }

            if (!hasFormatHeader && chapters.Count == 0)
            {
                errorMessage = "不是有效的 WDI 15 章诊断报告格式 / Invalid WDI report format.";
                return false;
            }

            var ch01Lines = chapters.FirstOrDefault(c => c.ChapterNumber == 1)?.Content.Split('\n') ?? Array.Empty<string>();
            string osSummary = ExtractHeaderValue(ch01Lines, "操作系统", "OS") ?? "-";
            string cpuSummary = ExtractHeaderValue(ch01Lines, "处理器摘要", "CPU Summary") ?? "-";
            string gpuSummary = ExtractHeaderValue(ch01Lines, "显卡摘要", "GPU Summary") ?? "-";
            string mbSummary = ExtractHeaderValue(ch01Lines, "主板/BIOS 摘要", "Motherboard/BIOS Summary") ?? "-";
            string memSummary = ExtractHeaderValue(ch01Lines, "内存摘要", "Memory Summary") ?? "-";
            string storageSummary = ExtractHeaderValue(ch01Lines, "存储摘要", "Storage Summary") ?? "-";
            string dispAudioSummary = ExtractHeaderValue(ch01Lines, "显示/音频摘要", "Display/Audio Summary") ?? "-";
            string chipsetBtSummary = ExtractHeaderValue(ch01Lines, "芯片组/蓝牙摘要", "Chipset/Bluetooth Summary") ?? "-";
            string networkSummary = ExtractHeaderValue(ch01Lines, "网络/VPN 摘要", "Network/VPN Summary") ?? "-";
            string powerSecSummary = ExtractHeaderValue(ch01Lines, "电源/安全摘要", "Power/Security Summary") ?? "-";

            report = new LoadedTxtReport(
                FilePath: fi.FullName,
                FileName: fi.Name,
                FileSizeBytes: fi.Length,
                FileLastWriteLocal: new DateTimeOffset(fi.LastWriteTime),
                ComputerName: computerName,
                ScanMode: scanMode,
                StartedLocal: startedLocal,
                EndedLocal: endedLocal,
                Privilege: privilege,
                SoftwareVersion: softwareVersion,
                IsShareableRedacted: isShareable,
                OsSummary: osSummary,
                CpuSummary: cpuSummary,
                GpuSummary: gpuSummary,
                MotherboardSummary: mbSummary,
                MemorySummary: memSummary,
                StorageSummary: storageSummary,
                DisplayAudioSummary: dispAudioSummary,
                ChipsetBtSummary: chipsetBtSummary,
                NetworkSummary: networkSummary,
                PowerSecuritySummary: powerSecSummary,
                Chapters: chapters.ToImmutable(),
                FullText: text,
                EnvelopeVerification: envelope,
                RedactionTier: redactionTier);

            return true;
        }
        catch (Exception ex)
        {
            errorMessage = ex.Message;
            return false;
        }
    }

    public static LoadedTxtReport? TryLoadLatestTxtReport(string reportsDirectory)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(reportsDirectory) || !Directory.Exists(reportsDirectory))
                return null;

            var latest = new DirectoryInfo(reportsDirectory)
                .EnumerateFiles("*.txt", SearchOption.TopDirectoryOnly)
                .Where(f => !f.Name.Contains(".Shareable.", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null) return null;
            return TryParseFile(latest.FullName, out var report, out _) ? report : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? ExtractHeaderValue(string[] lines, params string[] keys)
    {
        foreach (var raw in lines)
        {
            var line = raw.Trim();
            var colonIdx = line.IndexOf(':');
            if (colonIdx <= 0) continue;

            var labelPart = line[..colonIdx];
            var val = line[(colonIdx + 1)..].Trim();
            if (string.IsNullOrWhiteSpace(val)) continue;

            var segments = labelPart.Split(['|', '/'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            foreach (var key in keys)
            {
                foreach (var seg in segments)
                {
                    if (string.Equals(seg, key, StringComparison.OrdinalIgnoreCase))
                        return val;
                }
            }
        }
        return null;
    }
}
