using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Persistence;

/// <summary>
/// 本地扫描历史存储（严格遵守 Persistence 独立边界：零引用 Collectors/Engine）。
/// TXT 报告是唯一事实源；.wdi_history/index.json 仅为可重建元数据索引。
/// 索引丢失或损坏时自动隔离并从 Reports/*.txt 重建；浏览/删除历史绝不触发新扫描。
/// </summary>
public sealed class LocalScanHistoryStore : ILocalScanHistoryStore
{
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public Task<ScanHistoryLoadResult> LoadHistoryAsync(PortablePathInfo paths, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Task.Run(() => LoadOrRebuildCore(paths, cancellationToken), cancellationToken);
    }

    public Task RecordSavedReportAsync(PortablePathInfo paths, ScanHistoryEntry entry, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(entry);
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var loaded = LoadOrRebuildCore(paths, cancellationToken);
            var list = loaded.Entries
                .Where(e => !string.Equals(e.RelativeReportPath, entry.RelativeReportPath, StringComparison.OrdinalIgnoreCase))
                .Append(entry)
                .OrderByDescending(e => e.CreatedAtUtc)
                .ToList();
            WriteIndexAtomic(paths, list);
        }, cancellationToken);
    }

    public Task<bool> DeleteHistoryEntryAsync(PortablePathInfo paths, string relativeReportPath, bool deleteTxtFile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (string.IsNullOrWhiteSpace(relativeReportPath))
            return Task.FromResult(false);

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var fullTarget = ResolveSafePathInsideRoot(paths.PortableRoot, relativeReportPath);
            if (fullTarget is null)
                return false; // 拒绝路径穿越

            var loaded = LoadOrRebuildCore(paths, cancellationToken);
            var remaining = loaded.Entries
                .Where(e => !string.Equals(e.RelativeReportPath, relativeReportPath, StringComparison.OrdinalIgnoreCase))
                .ToList();
            bool removed = remaining.Count != loaded.Entries.Length;

            if (deleteTxtFile && File.Exists(fullTarget))
            {
                File.Delete(fullTarget);
                removed = true;
            }

            WriteIndexAtomic(paths, remaining);
            return removed;
        }, cancellationToken);
    }

    private static ScanHistoryLoadResult LoadOrRebuildCore(PortablePathInfo paths, CancellationToken ct)
    {
        var historyDir = Path.Combine(paths.PortableRoot, ".wdi_history");
        var indexPath = Path.Combine(historyDir, "index.json");

        if (File.Exists(indexPath))
        {
            try
            {
                var json = File.ReadAllText(indexPath, Encoding.UTF8);
                var parsed = JsonSerializer.Deserialize<List<ScanHistoryEntry>>(json, JsonOpts);
                if (parsed is not null)
                {
                    // 校验索引条目对应的 TXT 是否仍存在且无路径穿越
                    var valid = parsed
                        .Where(e => ResolveSafePathInsideRoot(paths.PortableRoot, e.RelativeReportPath) is { } fp && File.Exists(fp))
                        .OrderByDescending(e => e.CreatedAtUtc)
                        .ToImmutableArray();
                    return new ScanHistoryLoadResult { Entries = valid, IndexRebuiltFromTxt = false, CorruptIndexQuarantined = false };
                }
            }
            catch
            {
                // 索引损坏：隔离损坏文件并从 TXT 重建，绝不丢失报告
                Directory.CreateDirectory(historyDir);
                var quarantinePath = Path.Combine(historyDir, $"corrupt_index_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.json");
                try { File.Move(indexPath, quarantinePath, overwrite: true); } catch { quarantinePath = null; }
                var rebuilt = RebuildFromTxtFiles(paths, ct);
                WriteIndexAtomic(paths, rebuilt);
                return new ScanHistoryLoadResult
                {
                    Entries = rebuilt.ToImmutableArray(),
                    IndexRebuiltFromTxt = true,
                    CorruptIndexQuarantined = true,
                    QuarantinePath = quarantinePath,
                    Note = "Corrupt history index was quarantined and rebuilt from TXT report files."
                };
            }
        }

        // 索引缺失：直接从 Reports/*.txt 重建
        var fresh = RebuildFromTxtFiles(paths, ct);
        if (fresh.Count > 0)
            WriteIndexAtomic(paths, fresh);
        return new ScanHistoryLoadResult
        {
            Entries = fresh.ToImmutableArray(),
            IndexRebuiltFromTxt = true,
            CorruptIndexQuarantined = false,
            Note = "History index rebuilt from TXT report files."
        };
    }

    private static List<ScanHistoryEntry> RebuildFromTxtFiles(PortablePathInfo paths, CancellationToken ct)
    {
        var list = new List<ScanHistoryEntry>();
        if (!Directory.Exists(paths.ReportsDirectory))
            return list;

        foreach (var file in Directory.EnumerateFiles(paths.ReportsDirectory, "*.txt", SearchOption.AllDirectories))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var bytes = File.ReadAllBytes(file);
                var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var text = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                    ? Encoding.UTF8.GetString(bytes, 3, Math.Min(bytes.Length - 3, 2048))
                    : Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048));

                var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
                string scanId = ExtractHeaderValue(lines, "ScanId") ?? Path.GetFileNameWithoutExtension(file);
                string mode = ExtractHeaderValue(lines, "ScanMode") ?? "Unknown";
                string priv = ExtractHeaderValue(lines, "Privilege") ?? "Unknown";
                bool isShare = text.Contains("[SHAREABLE COPY NOTICE", StringComparison.Ordinal);
                var rel = Path.GetRelativePath(paths.PortableRoot, file);
                var fi = new FileInfo(file);

                list.Add(new ScanHistoryEntry
                {
                    ScanId = scanId,
                    RelativeReportPath = rel,
                    FileName = fi.Name,
                    CreatedAtUtc = fi.LastWriteTimeUtc,
                    ScanModeText = mode,
                    PrivilegeText = priv,
                    Sha256Hex = sha,
                    ByteLength = bytes.Length,
                    IsShareableCopy = isShare
                });
            }
            catch { /* 跳过不可读的单文件，不中断整体重建 */ }
        }

        return list.OrderByDescending(e => e.CreatedAtUtc).ToList();
    }

    private static string? ExtractHeaderValue(string[] lines, string key)
    {
        foreach (var ln in lines)
        {
            var idx = ln.IndexOf(key + ":", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                return ln[(idx + key.Length + 1)..].Trim();
        }
        return null;
    }

    private static void WriteIndexAtomic(PortablePathInfo paths, List<ScanHistoryEntry> entries)
    {
        try
        {
            var historyDir = Path.Combine(paths.PortableRoot, ".wdi_history");
            Directory.CreateDirectory(historyDir);
            var indexPath = Path.Combine(historyDir, "index.json");
            var tmpPath = Path.Combine(historyDir, $".tmp_{Guid.NewGuid():N}.json");
            var json = JsonSerializer.Serialize(entries, JsonOpts);
            File.WriteAllText(tmpPath, json, Encoding.UTF8);
            File.Move(tmpPath, indexPath, overwrite: true);
        }
        catch { /* 便携介质只读时静默降级，不破坏主报告保存 */ }
    }

    public static string? ResolveSafePathInsideRoot(string rootDir, string relativePath)
    {
        if (Path.IsPathRooted(relativePath)) return null;
        var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var combined = Path.GetFullPath(Path.Combine(rootDir, relativePath));
        return combined.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase) ? combined : null;
    }
}
