using System.Text;

namespace WinDeviceInspector.Persistence;

public sealed record ReportDiffEntry(string Marker, string Kind, string LineText);

public sealed record SemanticDiffItem(
    string Field,
    string OldValue,
    string NewValue,
    string Verdict); // Same | Changed | Missing | Added | Removed

public sealed record ReportDiffResult(
    IReadOnlyList<ReportDiffEntry> Rows,
    int AddedCount,
    int RemovedCount,
    int UnchangedCount,
    IReadOnlyList<SemanticDiffItem>? SemanticVerdicts = null);

public static class ReportDiffEngine
{
    public const long MaxDiffFileBytes = 32L * 1024 * 1024;

    public static (string[] Lines, string? ErrorMessage) SafeLoadLines(string filePath, string? allowedRoot = null, bool isEnglish = false)
    {
        if (string.IsNullOrWhiteSpace(filePath))
            return ([], isEnglish ? "Report file path is empty." : "报告文件路径为空。");

        try
        {
            byte[] bytes;
            if (!string.IsNullOrWhiteSpace(allowedRoot))
            {
                var rel = Path.GetRelativePath(allowedRoot, filePath);
                if (!LocalScanHistoryStore.TryReadAllBytesInsideRoot(allowedRoot, rel, MaxDiffFileBytes, out bytes, out var reason))
                {
                    return ([], isEnglish
                        ? $"Blocked or unreadable report path ({reason})"
                        : $"路径被安全策略拒绝或无法读取（{reason}）");
                }
                if (bytes.Length > MaxDiffFileBytes)
                {
                    return ([], isEnglish
                        ? $"Report file exceeds {MaxDiffFileBytes / (1024 * 1024)} MiB diff limit."
                        : $"报告文件超过 {MaxDiffFileBytes / (1024 * 1024)} MiB 对比上限。");
                }
            }
            else
            {
                if (!File.Exists(filePath))
                    return ([], isEnglish ? $"File not found: {filePath}" : $"文件不存在：{filePath}");
                if ((File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
                    return ([], isEnglish ? "Reparse point / symlink is not allowed." : "安全策略拒绝读取符号链接/连接点文件。");
                var fi = new FileInfo(filePath);
                if (fi.Length > MaxDiffFileBytes)
                    return ([], isEnglish ? $"Report file exceeds {MaxDiffFileBytes / (1024 * 1024)} MiB diff limit." : $"报告文件超过 {MaxDiffFileBytes / (1024 * 1024)} MiB 对比上限。");
                bytes = File.ReadAllBytes(filePath);
            }

            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false)
                .GetString(bytes, offset, bytes.Length - offset);
            var lines = text.Split(["\r\n", "\n", "\r"], StringSplitOptions.None);
            return (lines, null);
        }
        catch (UnauthorizedAccessException ex)
        {
            return ([], isEnglish ? $"Access denied: {ex.Message}" : $"无权限读取文件：{ex.Message}");
        }
        catch (IOException ex)
        {
            return ([], isEnglish ? $"I/O error reading file: {ex.Message}" : $"读取文件发生 I/O 错误：{ex.Message}");
        }
        catch (Exception ex)
        {
            return ([], isEnglish ? $"Failed to read report: {ex.Message}" : $"读取报告失败：{ex.Message}");
        }
    }

    /// <summary>
    /// Sequence-aware, duplicate-preserving line diff (prefix/suffix trim + bounded LCS).
    /// </summary>
    public static ReportDiffResult ComputeLineDiff(IReadOnlyList<string> oldLines, IReadOnlyList<string> newLines)
    {
        int n = oldLines.Count;
        int m = newLines.Count;

        int prefix = 0;
        while (prefix < n && prefix < m && string.Equals(oldLines[prefix], newLines[prefix], StringComparison.Ordinal))
            prefix++;

        int suffix = 0;
        while (suffix < (n - prefix) && suffix < (m - prefix) &&
               string.Equals(oldLines[n - 1 - suffix], newLines[m - 1 - suffix], StringComparison.Ordinal))
            suffix++;

        var rows = new List<ReportDiffEntry>(Math.Max(n, m));
        int unchanged = 0, added = 0, removed = 0;

        for (int i = 0; i < prefix; i++)
        {
            rows.Add(new ReportDiffEntry("=", "Same", oldLines[i]));
            unchanged++;
        }

        int midN = n - prefix - suffix;
        int midM = m - prefix - suffix;

        if (midN > 0 || midM > 0)
        {
            // Keep DP table bounded (~16M ints max); if larger, fall back to multiset-aware sequential scan
            if ((long)midN * midM <= 16_000_000L)
            {
                ComputeLcsMiddle(oldLines, prefix, midN, newLines, prefix, midM, rows, ref added, ref removed, ref unchanged);
            }
            else
            {
                ComputeBoundedFallbackMiddle(oldLines, prefix, midN, newLines, prefix, midM, rows, ref added, ref removed, ref unchanged);
            }
        }

        for (int i = 0; i < suffix; i++)
        {
            rows.Add(new ReportDiffEntry("=", "Same", oldLines[n - suffix + i]));
            unchanged++;
        }

        var semantic = ComputeSemanticDiff(oldLines, newLines);
        return new ReportDiffResult(rows, added, removed, unchanged, semantic);
    }

    public static IReadOnlyList<SemanticDiffItem> ComputeSemanticDiff(IReadOnlyList<string> oldLines, IReadOnlyList<string> newLines)
    {
        var oldMap = ExtractSemanticFacts(oldLines);
        var newMap = ExtractSemanticFacts(newLines);
        var keys = oldMap.Keys.Union(newMap.Keys, StringComparer.OrdinalIgnoreCase)
            .OrderBy(static k => k, StringComparer.OrdinalIgnoreCase);

        var items = new List<SemanticDiffItem>();
        foreach (var k in keys)
        {
            bool hasOld = oldMap.TryGetValue(k, out var ov) && !string.IsNullOrWhiteSpace(ov);
            bool hasNew = newMap.TryGetValue(k, out var nv) && !string.IsNullOrWhiteSpace(nv);
            var verdict = (hasOld, hasNew) switch
            {
                (true, true) when string.Equals(ov, nv, StringComparison.Ordinal) => "Same",
                (true, true) => "Changed",
                (true, false) => "Removed",
                (false, true) => "Added",
                _ => "Missing"
            };
            items.Add(new SemanticDiffItem(k, hasOld ? ov! : "-", hasNew ? nv! : "-", verdict));
        }
        return items;
    }

    private static Dictionary<string, string> ExtractSemanticFacts(IReadOnlyList<string> lines)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in lines)
        {
            var ln = raw.Trim();
            if (ln.StartsWith("MachineFingerprint:", StringComparison.OrdinalIgnoreCase))
                map["MachineFingerprint"] = ln["MachineFingerprint:".Length..].Trim();
            else if (ln.StartsWith("SoftwareVersion:", StringComparison.OrdinalIgnoreCase))
                map["SoftwareVersion"] = ln["SoftwareVersion:".Length..].Trim();
            else if (ln.StartsWith("ClockCredibility:", StringComparison.OrdinalIgnoreCase))
                map["ClockCredibility"] = ln["ClockCredibility:".Length..].Trim();
            else if (ln.StartsWith("主板厂商/型号/版本", StringComparison.OrdinalIgnoreCase) || ln.StartsWith("Baseboard:", StringComparison.OrdinalIgnoreCase))
                map["Baseboard"] = ln[(ln.IndexOf(':') + 1)..].Trim();
            else if (ln.StartsWith("主板序列号", StringComparison.OrdinalIgnoreCase) || ln.StartsWith("Baseboard Serial:", StringComparison.OrdinalIgnoreCase))
                map["BaseboardSerial"] = ln[(ln.IndexOf(':') + 1)..].Trim();
            else if (ln.StartsWith("BIOS/UEFI", StringComparison.OrdinalIgnoreCase))
                map["BIOS/UEFI"] = ln[(ln.IndexOf(':') + 1)..].Trim();
            else if (ln.StartsWith("处理器型号", StringComparison.OrdinalIgnoreCase) || ln.StartsWith("CPU Name:", StringComparison.OrdinalIgnoreCase))
                map["CPU"] = ln[(ln.IndexOf(':') + 1)..].Trim();
            else if (ln.StartsWith("[RAM-", StringComparison.Ordinal))
            {
                int sp = ln.IndexOf(']');
                if (sp > 0) map[ln[..(sp + 1)]] = ln[(sp + 1)..].Trim();
            }
            else if (ln.StartsWith("[DISK-", StringComparison.Ordinal) && ln.Contains("Disk #", StringComparison.Ordinal))
            {
                int sp = ln.IndexOf(']');
                if (sp > 0) map[ln[..(sp + 1)]] = ln[(sp + 1)..].Trim();
            }
            else if (ln.StartsWith("Status4Layer:", StringComparison.Ordinal) && ln.Contains("SMART=", StringComparison.Ordinal))
            {
                int idx = map.Keys.Count(static k => k.StartsWith("SMART#", StringComparison.Ordinal));
                map[$"SMART#{idx + 1}"] = ln["Status4Layer:".Length..].Trim();
            }
            else if (ln.StartsWith("[USB-PORT]", StringComparison.Ordinal) && !ln.Contains("NoDeviceConnected", StringComparison.Ordinal))
            {
                int pipe = ln.IndexOf('|');
                var key = pipe > 0 ? ln[..pipe].Trim() : ln;
                var val = pipe > 0 ? ln[(pipe + 1)..].Trim() : "-";
                map[key] = val;
            }
        }
        return map;
    }

    private static void ComputeLcsMiddle(
        IReadOnlyList<string> oldLines, int offA, int lenA,
        IReadOnlyList<string> newLines, int offB, int lenB,
        List<ReportDiffEntry> rows, ref int added, ref int removed, ref int unchanged)
    {
        var dp = new int[lenA + 1, lenB + 1];
        for (int i = lenA - 1; i >= 0; i--)
        {
            var a = oldLines[offA + i];
            for (int j = lenB - 1; j >= 0; j--)
            {
                dp[i, j] = string.Equals(a, newLines[offB + j], StringComparison.Ordinal)
                    ? dp[i + 1, j + 1] + 1
                    : Math.Max(dp[i + 1, j], dp[i, j + 1]);
            }
        }

        int x = 0, y = 0;
        while (x < lenA && y < lenB)
        {
            if (string.Equals(oldLines[offA + x], newLines[offB + y], StringComparison.Ordinal))
            {
                rows.Add(new ReportDiffEntry("=", "Same", oldLines[offA + x]));
                unchanged++;
                x++;
                y++;
            }
            else if (dp[x + 1, y] >= dp[x, y + 1])
            {
                rows.Add(new ReportDiffEntry("-", "Removed", oldLines[offA + x]));
                removed++;
                x++;
            }
            else
            {
                rows.Add(new ReportDiffEntry("+", "Added", newLines[offB + y]));
                added++;
                y++;
            }
        }
        while (x < lenA)
        {
            rows.Add(new ReportDiffEntry("-", "Removed", oldLines[offA + x++]));
            removed++;
        }
        while (y < lenB)
        {
            rows.Add(new ReportDiffEntry("+", "Added", newLines[offB + y++]));
            added++;
        }
    }

    private static void ComputeBoundedFallbackMiddle(
        IReadOnlyList<string> oldLines, int offA, int lenA,
        IReadOnlyList<string> newLines, int offB, int lenB,
        List<ReportDiffEntry> rows, ref int added, ref int removed, ref int unchanged)
    {
        // Two-pointer order-preserving fallback: interleave removals and additions smoothly instead of dumping all removals first.
        var countsB = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int j = 0; j < lenB; j++)
            countsB[newLines[offB + j]] = countsB.GetValueOrDefault(newLines[offB + j]) + 1;

        var countsA = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < lenA; i++)
            countsA[oldLines[offA + i]] = countsA.GetValueOrDefault(oldLines[offA + i]) + 1;

        int ia = 0, ib = 0;
        while (ia < lenA || ib < lenB)
        {
            if (ia < lenA && ib < lenB && string.Equals(oldLines[offA + ia], newLines[offB + ib], StringComparison.Ordinal))
            {
                rows.Add(new ReportDiffEntry("=", "Same", oldLines[offA + ia]));
                countsA[oldLines[offA + ia]]--;
                countsB[newLines[offB + ib]]--;
                unchanged++;
                ia++;
                ib++;
            }
            else if (ia < lenA && countsB.GetValueOrDefault(oldLines[offA + ia]) <= 0)
            {
                rows.Add(new ReportDiffEntry("-", "Removed", oldLines[offA + ia]));
                countsA[oldLines[offA + ia]]--;
                removed++;
                ia++;
            }
            else if (ib < lenB && countsA.GetValueOrDefault(newLines[offB + ib]) <= 0)
            {
                rows.Add(new ReportDiffEntry("+", "Added", newLines[offB + ib]));
                countsB[newLines[offB + ib]]--;
                added++;
                ib++;
            }
            else if (ia < lenA)
            {
                rows.Add(new ReportDiffEntry("-", "Removed", oldLines[offA + ia]));
                countsA[oldLines[offA + ia]]--;
                removed++;
                ia++;
            }
            else
            {
                rows.Add(new ReportDiffEntry("+", "Added", newLines[offB + ib]));
                countsB[newLines[offB + ib]]--;
                added++;
                ib++;
            }
        }
    }
}
