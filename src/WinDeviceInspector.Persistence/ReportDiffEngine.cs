using System.Text;

namespace WinDeviceInspector.Persistence;

public sealed record ReportDiffEntry(string Marker, string Kind, string LineText);

public sealed record ReportDiffResult(
    IReadOnlyList<ReportDiffEntry> Rows,
    int AddedCount,
    int RemovedCount,
    int UnchangedCount);

public static class ReportDiffEngine
{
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
                if (!LocalScanHistoryStore.TryReadAllBytesInsideRoot(allowedRoot, rel, out bytes, out var reason))
                {
                    return ([], isEnglish
                        ? $"Blocked or unreadable report path ({reason})"
                        : $"路径被安全策略拒绝或无法读取（{reason}）");
                }
            }
            else
            {
                if (!File.Exists(filePath))
                    return ([], isEnglish ? $"File not found: {filePath}" : $"文件不存在：{filePath}");
                if ((File.GetAttributes(filePath) & FileAttributes.ReparsePoint) != 0)
                    return ([], isEnglish ? "Reparse point / symlink is not allowed." : "安全策略拒绝读取符号链接/连接点文件。");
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

        return new ReportDiffResult(rows, added, removed, unchanged);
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
        var countsB = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int j = 0; j < lenB; j++)
            countsB[newLines[offB + j]] = countsB.GetValueOrDefault(newLines[offB + j]) + 1;

        var countsA = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < lenA; i++)
            countsA[oldLines[offA + i]] = countsA.GetValueOrDefault(oldLines[offA + i]) + 1;

        for (int i = 0; i < lenA; i++)
        {
            var ln = oldLines[offA + i];
            if (countsB.TryGetValue(ln, out var remB) && remB > 0)
                countsB[ln] = remB - 1;
            else
            {
                rows.Add(new ReportDiffEntry("-", "Removed", ln));
                removed++;
            }
        }
        for (int j = 0; j < lenB; j++)
        {
            var ln = newLines[offB + j];
            if (countsA.TryGetValue(ln, out var remA) && remA > 0)
            {
                countsA[ln] = remA - 1;
                rows.Add(new ReportDiffEntry("=", "Same", ln));
                unchanged++;
            }
            else
            {
                rows.Add(new ReportDiffEntry("+", "Added", ln));
                added++;
            }
        }
    }
}
