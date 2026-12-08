using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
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

            if (deleteTxtFile)
            {
                if (TryDeleteFileInsideRoot(paths.PortableRoot, relativeReportPath))
                    removed = true;
                else if (File.Exists(fullTarget))
                    return false; // 安全策略拒绝删除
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

        foreach (var file in EnumerateFilesSafely(paths.PortableRoot, paths.ReportsDirectory, "*.txt", ct))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var relPath = Path.GetRelativePath(paths.PortableRoot, file);
                if (!TryReadAllBytesInsideRoot(paths.PortableRoot, relPath, out var bytes, out _))
                    continue;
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
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath))
            return null;
        if (Path.IsPathRooted(relativePath))
            return null;

        try
        {
            var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            var combined = Path.GetFullPath(Path.Combine(fullRoot, relativePath));
            if (!combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                return null;

            // 1. Check every path segment strictly inside rootDir for ReparsePoint (Junction / Symlink)
            var relNormalized = combined[rootPrefix.Length..];
            var segments = relNormalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            var cursor = fullRoot;
            foreach (var seg in segments)
            {
                cursor = Path.Combine(cursor, seg);
                if (File.Exists(cursor) || Directory.Exists(cursor))
                {
                    var attrs = File.GetAttributes(cursor);
                    if ((attrs & FileAttributes.ReparsePoint) != 0)
                        return null;
                }
            }

            // 2. Verify final real path via Win32 handle (GetFinalPathNameByHandleW) when target or parent exists
            var finalRoot = TryGetFinalPathForDirectory(fullRoot);
            if (finalRoot is null)
                return null;
            var finalRootPrefix = finalRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            if (File.Exists(combined))
            {
                using var handle = OpenReadHandleNoFollow(combined, isDirectory: false);
                if (handle is null || handle.IsInvalid) return null;
                if (IsHandleReparsePoint(handle)) return null;
                var finalFile = TryGetFinalPath(handle);
                if (finalFile is null || !finalFile.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                    return null;
            }
            else if (Path.GetDirectoryName(combined) is { } parentDir && Directory.Exists(parentDir))
            {
                var finalParent = TryGetFinalPathForDirectory(parentDir);
                if (finalParent is null) return null;
                var finalParentNorm = finalParent.TrimEnd(Path.DirectorySeparatorChar);
                if (!string.Equals(finalParentNorm, finalRoot.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase) &&
                    !finalParentNorm.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                    return null;
            }

            return combined;
        }
        catch
        {
            return null;
        }
    }

    public static bool TryReadAllBytesInsideRoot(string rootDir, string relativePath, out byte[] bytes, out string? failureReason)
    {
        bytes = Array.Empty<byte>();
        failureReason = null;

        var safePath = ResolveSafePathInsideRoot(rootDir, relativePath);
        if (safePath is null)
        {
            failureReason = "Path rejected by root/reparse-point safety policy.";
            return false;
        }

        try
        {
            var finalRoot = TryGetFinalPathForDirectory(Path.GetFullPath(rootDir));
            if (finalRoot is null)
            {
                failureReason = "Root directory cannot be resolved.";
                return false;
            }
            var finalRootPrefix = finalRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // Open handle directly and verify handle's final path + reparse tag before reading (TOCTOU-safe)
            using var handle = OpenReadHandleNoFollow(safePath, isDirectory: false);
            if (handle is null || handle.IsInvalid)
            {
                failureReason = "File not found or access denied.";
                return false;
            }
            if (IsHandleReparsePoint(handle))
            {
                failureReason = "Target is a reparse point / symlink.";
                return false;
            }
            var finalFile = TryGetFinalPath(handle);
            if (finalFile is null || !finalFile.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Resolved final path escapes allowed root.";
                return false;
            }

            using var fs = new FileStream(handle, FileAccess.Read, bufferSize: 4096, isAsync: false);
            using var ms = new MemoryStream();
            fs.CopyTo(ms);
            bytes = ms.ToArray();
            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public static bool TryDeleteFileInsideRoot(string rootDir, string relativePath)
    {
        var safePath = ResolveSafePathInsideRoot(rootDir, relativePath);
        if (safePath is null || !File.Exists(safePath))
            return false;

        try
        {
            var finalRoot = TryGetFinalPathForDirectory(Path.GetFullPath(rootDir));
            if (finalRoot is null) return false;
            var finalRootPrefix = finalRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // Open with DELETE access + FILE_FLAG_OPEN_REPARSE_POINT to check & delete atomically without following links
            using var handle = CreateFileW(
                safePath,
                0x00010000 | 0x00000080, // DELETE | FILE_READ_ATTRIBUTES
                0, // exclusive
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x00200000, // FILE_FLAG_OPEN_REPARSE_POINT
                IntPtr.Zero);

            if (handle.IsInvalid) return false;
            if (IsHandleReparsePoint(handle)) return false;

            var finalFile = TryGetFinalPath(handle);
            if (finalFile is null || !finalFile.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            var disp = new FILE_DISPOSITION_INFO { DeleteFile = true };
            return SetFileInformationByHandle(handle, 4 /* FileDispositionInfo */, ref disp, (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO>());
        }
        catch
        {
            return false;
        }
    }

    private static IEnumerable<string> EnumerateFilesSafely(string portableRoot, string dir, string pattern, CancellationToken ct)
    {
        if (!Directory.Exists(dir)) yield break;
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) yield break;

        IEnumerable<string> files;
        try { files = Directory.EnumerateFiles(dir, pattern, SearchOption.TopDirectoryOnly); }
        catch { yield break; }

        foreach (var f in files)
        {
            ct.ThrowIfCancellationRequested();
            if ((File.GetAttributes(f) & FileAttributes.ReparsePoint) != 0) continue;
            var rel = Path.GetRelativePath(portableRoot, f);
            if (ResolveSafePathInsideRoot(portableRoot, rel) is not null)
                yield return f;
        }

        IEnumerable<string> subDirs;
        try { subDirs = Directory.EnumerateDirectories(dir, "*", SearchOption.TopDirectoryOnly); }
        catch { yield break; }

        foreach (var sd in subDirs)
        {
            ct.ThrowIfCancellationRequested();
            if ((File.GetAttributes(sd) & FileAttributes.ReparsePoint) != 0) continue;
            foreach (var child in EnumerateFilesSafely(portableRoot, sd, pattern, ct))
                yield return child;
        }
    }

    private static SafeFileHandle? OpenReadHandleNoFollow(string path, bool isDirectory)
    {
        uint flags = isDirectory ? 0x02000000u : 0x00200000u; // FILE_FLAG_BACKUP_SEMANTICS : FILE_FLAG_OPEN_REPARSE_POINT
        if (isDirectory) flags |= 0x00200000u;
        var handle = CreateFileW(
            path,
            0x80000000 | 0x00000080, // GENERIC_READ | FILE_READ_ATTRIBUTES (read-only)
            0x00000001 | 0x00000002 | 0x00000004,
            IntPtr.Zero,
            3, // OPEN_EXISTING
            flags,
            IntPtr.Zero);
        return handle.IsInvalid ? null : handle;
    }

    private static bool IsHandleReparsePoint(SafeFileHandle handle)
    {
        if (GetFileInformationByHandleEx(handle, 9 /* FileAttributeTagInfo */, out FILE_ATTRIBUTE_TAG_INFO info, (uint)Marshal.SizeOf<FILE_ATTRIBUTE_TAG_INFO>()))
            return (info.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0;
        return true; // fail closed
    }

    private static string? TryGetFinalPathForDirectory(string dir)
    {
        if (!Directory.Exists(dir)) return null;
        using var handle = CreateFileW(
            dir,
            0x00000080, // FILE_READ_ATTRIBUTES
            0x00000001 | 0x00000002 | 0x00000004,
            IntPtr.Zero,
            3,
            0x02000000, // FILE_FLAG_BACKUP_SEMANTICS
            IntPtr.Zero);
        return handle.IsInvalid ? null : TryGetFinalPath(handle);
    }

    private static string? TryGetFinalPath(SafeFileHandle handle)
    {
        var sb = new StringBuilder(512);
        var len = GetFinalPathNameByHandleW(handle, sb, (uint)sb.Capacity, 0);
        if (len == 0) return null;
        if (len >= sb.Capacity)
        {
            sb.EnsureCapacity((int)len + 1);
            len = GetFinalPathNameByHandleW(handle, sb, (uint)sb.Capacity, 0);
            if (len == 0) return null;
        }
        var raw = sb.ToString();
        if (raw.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
            return @"\\" + raw[8..];
        if (raw.StartsWith(@"\\?\", StringComparison.OrdinalIgnoreCase))
            return raw[4..];
        return raw;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ATTRIBUTE_TAG_INFO
    {
        public uint FileAttributes;
        public uint ReparseTag;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DISPOSITION_INFO
    {
        [MarshalAs(UnmanagedType.U1)]
        public bool DeleteFile;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle hFile, [Out] StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile, int FileInformationClass, out FILE_ATTRIBUTE_TAG_INFO lpFileInformation, uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile, int FileInformationClass, ref FILE_DISPOSITION_INFO lpFileInformation, uint dwBufferSize);
}
