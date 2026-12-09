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
/// R4 安全加固：所有目录/索引/临时文件/备份/报告操作均通过统一 Win32 句柄与 ReparsePoint 边界校验，
/// 拒绝任何 NTFS Junction / Symbolic Link 越界访问，避免 TOCTOU 窗口。
/// </summary>
public sealed class LocalScanHistoryStore : ILocalScanHistoryStore
{
    private const string HistoryDirName = ".wdi_history";
    private const string IndexFileName = "index.json";
    private static readonly string RelativeIndexPath = Path.Combine(HistoryDirName, IndexFileName);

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
            if (loaded.SecurityRejected)
                return;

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
                return false; // 拒绝路径穿越 / ReparsePoint

            var loaded = LoadOrRebuildCore(paths, cancellationToken);
            if (loaded.SecurityRejected)
                return false; // .wdi_history 或 index.json 存在越界链接，拒绝操作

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

            if (!WriteIndexAtomic(paths, remaining, out _))
                return false;

            return removed;
        }, cancellationToken);
    }

    private static ScanHistoryLoadResult LoadOrRebuildCore(PortablePathInfo paths, CancellationToken ct)
    {
        // 1. Validate .wdi_history directory if it exists (reject Junction / Symlink / external target)
        var rawHistoryPath = Path.Combine(paths.PortableRoot, HistoryDirName);
        if (Directory.Exists(rawHistoryPath) || File.Exists(rawHistoryPath))
        {
            if (!IsExistingDirectorySafeInsideRoot(paths.PortableRoot, HistoryDirName, out var dirReason))
            {
                return new ScanHistoryLoadResult
                {
                    Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                    IndexRebuiltFromTxt = false,
                    CorruptIndexQuarantined = false,
                    SecurityRejected = true,
                    Note = $"Security rejected .wdi_history directory: {dirReason}"
                };
            }

            // 2. If index.json exists (even as a broken/target symlink), read strictly through handle-verified layer
            var rawIndexPath = Path.Combine(rawHistoryPath, IndexFileName);
            if (PathExistsIncludingReparsePoint(rawIndexPath))
            {
                if (!TryReadAllBytesInsideRoot(paths.PortableRoot, RelativeIndexPath, out var indexBytes, out var readReason))
                {
                    return new ScanHistoryLoadResult
                    {
                        Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                        IndexRebuiltFromTxt = false,
                        CorruptIndexQuarantined = false,
                        SecurityRejected = true,
                        Note = $"Security rejected index.json read: {readReason}"
                    };
                }

                try
                {
                    var json = DecodeUtf8StripBom(indexBytes);
                    var parsed = JsonSerializer.Deserialize<List<ScanHistoryEntry>>(json, JsonOpts);
                    if (parsed is not null)
                    {
                        var valid = parsed
                            .Where(e => ResolveSafePathInsideRoot(paths.PortableRoot, e.RelativeReportPath) is { } fp && File.Exists(fp))
                            .OrderByDescending(e => e.CreatedAtUtc)
                            .ToImmutableArray();
                        return new ScanHistoryLoadResult { Entries = valid, IndexRebuiltFromTxt = false, CorruptIndexQuarantined = false };
                    }
                }
                catch
                {
                    // Corrupt JSON: quarantine safely inside verified .wdi_history without touching external targets
                    var quarantineRel = Path.Combine(HistoryDirName, $"corrupt_index_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.json");
                    var quarantineFull = TryQuarantineCorruptIndexInsideRoot(paths.PortableRoot, RelativeIndexPath, quarantineRel, out _);
                    var rebuilt = RebuildFromTxtFiles(paths, ct);
                    WriteIndexAtomic(paths, rebuilt);
                    return new ScanHistoryLoadResult
                    {
                        Entries = rebuilt.ToImmutableArray(),
                        IndexRebuiltFromTxt = true,
                        CorruptIndexQuarantined = quarantineFull is not null,
                        QuarantinePath = quarantineFull,
                        Note = "Corrupt history index was safely quarantined and rebuilt from TXT report files."
                    };
                }
            }
        }

        // 3. Index missing (and .wdi_history is absent or verified safe): rebuild from Reports/*.txt
        var fresh = RebuildFromTxtFiles(paths, ct);
        if (fresh.Count > 0 && !WriteIndexAtomic(paths, fresh, out var writeErr))
        {
            return new ScanHistoryLoadResult
            {
                Entries = fresh.ToImmutableArray(),
                IndexRebuiltFromTxt = true,
                CorruptIndexQuarantined = false,
                SecurityRejected = true,
                Note = $"History index write rejected: {writeErr}"
            };
        }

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
                var fi = new FileInfo(file);

                list.Add(new ScanHistoryEntry
                {
                    ScanId = scanId,
                    RelativeReportPath = relPath,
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

    private static bool WriteIndexAtomic(PortablePathInfo paths, List<ScanHistoryEntry> entries) =>
        WriteIndexAtomic(paths, entries, out _);

    private static bool WriteIndexAtomic(PortablePathInfo paths, List<ScanHistoryEntry> entries, out string? failureReason)
    {
        try
        {
            var json = JsonSerializer.Serialize(entries, JsonOpts);
            var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(json);
            var tempRel = Path.Combine(HistoryDirName, $".tmp_{Guid.NewGuid():N}.json");
            return TryWriteAllBytesAtomicallyInsideRoot(paths.PortableRoot, RelativeIndexPath, tempRel, bytes, out failureReason);
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public static bool EnsureSafeDirectoryInsideRoot(string rootDir, string relativeDir, out string? safeDirPath, out string? failureReason)
    {
        safeDirPath = null;
        using var dirHandle = OpenOrCreateSafeDirectoryHandleInsideRoot(rootDir, relativeDir, out _, out failureReason);
        if (dirHandle is null)
            return false;

        safeDirPath = Path.GetFullPath(Path.Combine(Path.GetFullPath(rootDir), relativeDir));
        return true;
    }

    /// <summary>
    /// Opens (and creates missing strictly-in-root segments) a directory step-by-step using
    /// handle-relative <c>NtCreateFile</c> with <c>FILE_OPEN_REPARSE_POINT</c>, returning an open,
    /// verified <see cref="SafeFileHandle"/> bound to the directory inode without TOCTOU re-traversal.
    /// </summary>
    public static SafeFileHandle? OpenOrCreateSafeDirectoryHandleInsideRoot(
        string rootDir,
        string relativeDir,
        out string? finalRootPrefix,
        out string? failureReason)
    {
        finalRootPrefix = null;
        failureReason = null;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativeDir) || Path.IsPathRooted(relativeDir))
        {
            failureReason = "Invalid root or relative directory path.";
            return null;
        }

        SafeFileHandle? currentHandle = null;
        try
        {
            var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            var combined = Path.GetFullPath(Path.Combine(fullRoot, relativeDir));
            if (!combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Directory escapes PortableRoot.";
                return null;
            }

            currentHandle = CreateFileW(
                fullRoot,
                0x00000001 | 0x00000002 | 0x00000004 | 0x00000080 | 0x00100000, // FILE_LIST_DIRECTORY | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                0x00000001 | 0x00000002 | 0x00000004,
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x02000000 | 0x00200000, // FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT
                IntPtr.Zero);

            if (currentHandle.IsInvalid || IsHandleReparsePoint(currentHandle))
            {
                currentHandle.Dispose();
                failureReason = "PortableRoot does not exist, is a ReparsePoint, or cannot be opened.";
                return null;
            }

            var finalRoot = TryGetFinalPath(currentHandle);
            if (finalRoot is null)
            {
                currentHandle.Dispose();
                failureReason = "PortableRoot final path cannot be resolved.";
                return null;
            }
            finalRootPrefix = finalRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            var relNormalized = combined[rootPrefix.Length..];
            var segments = relNormalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            foreach (var seg in segments)
            {
                var nextHandle = OpenOrCreateRelativeNt(
                    currentHandle,
                    seg,
                    desiredAccess: 0x00000001 | 0x00000002 | 0x00000004 | 0x00000080 | 0x00100000, // FILE_LIST_DIRECTORY | FILE_ADD_FILE | FILE_ADD_SUBDIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                    shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                    fileAttributes: 0x10, // FILE_ATTRIBUTE_DIRECTORY
                    createDisposition: 3, // FILE_OPEN_IF
                    createOptions: 0x00000001 | 0x00200000 | 0x00000020, // FILE_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT | FILE_SYNCHRONOUS_IO_NONALERT
                    out int ntStatus);

                currentHandle.Dispose();
                currentHandle = null;

                if (nextHandle is null || nextHandle.IsInvalid)
                {
                    nextHandle?.Dispose();
                    failureReason = $"Cannot safely open/create directory '{seg}' (NTSTATUS=0x{ntStatus:X8}).";
                    return null;
                }

                if (IsHandleReparsePoint(nextHandle))
                {
                    nextHandle.Dispose();
                    failureReason = $"Directory segment '{seg}' is a ReparsePoint/Junction/Symlink.";
                    return null;
                }

                var finalSeg = TryGetFinalPath(nextHandle);
                if (finalSeg is null || !finalSeg.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    nextHandle.Dispose();
                    failureReason = $"Directory '{seg}' resolves outside PortableRoot.";
                    return null;
                }

                currentHandle = nextHandle;
            }

            var result = currentHandle;
            currentHandle = null;
            return result;
        }
        catch (Exception ex)
        {
            currentHandle?.Dispose();
            failureReason = ex.Message;
            return null;
        }
    }

    public static bool IsExistingDirectorySafeInsideRoot(string rootDir, string relativeDir, out string? failureReason)
    {
        failureReason = null;
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativeDir) || Path.IsPathRooted(relativeDir))
        {
            failureReason = "Invalid directory path.";
            return false;
        }

        try
        {
            var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            var combined = Path.GetFullPath(Path.Combine(fullRoot, relativeDir));
            if (!combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Directory escapes PortableRoot.";
                return false;
            }

            var finalRoot = TryGetFinalPathForDirectory(fullRoot);
            if (finalRoot is null)
            {
                failureReason = "PortableRoot cannot be resolved.";
                return false;
            }
            var finalRootPrefix = finalRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            var relNormalized = combined[rootPrefix.Length..];
            var segments = relNormalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            var cursor = fullRoot;
            foreach (var seg in segments)
            {
                cursor = Path.Combine(cursor, seg);
                if (!PathExistsIncludingReparsePoint(cursor) || !Directory.Exists(cursor))
                {
                    failureReason = $"Directory '{seg}' does not exist.";
                    return false;
                }
                if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                {
                    failureReason = $"Directory '{seg}' is a ReparsePoint/Junction/Symlink.";
                    return false;
                }
                using var segHandle = OpenReadHandleNoFollow(cursor, isDirectory: true);
                if (segHandle is null || segHandle.IsInvalid || IsHandleReparsePoint(segHandle))
                {
                    failureReason = $"Directory '{seg}' handle failed ReparsePoint validation.";
                    return false;
                }
                var finalSeg = TryGetFinalPath(segHandle);
                if (finalSeg is null || !finalSeg.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    failureReason = $"Directory '{seg}' final path escapes PortableRoot.";
                    return false;
                }
            }
            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public static bool TryWriteAllBytesAtomicallyInsideRoot(
        string rootDir,
        string relativeTargetPath,
        string relativeTempPath,
        byte[] content,
        out string? failureReason)
    {
        failureReason = null;

        var targetParentRel = Path.GetDirectoryName(relativeTargetPath);
        var tempParentRel = Path.GetDirectoryName(relativeTempPath);
        if (string.IsNullOrWhiteSpace(targetParentRel) ||
            !string.Equals(targetParentRel, tempParentRel, StringComparison.OrdinalIgnoreCase))
        {
            failureReason = "Target and temp file must reside in the same validated directory.";
            return false;
        }

        var targetName = Path.GetFileName(relativeTargetPath);
        var tempName = Path.GetFileName(relativeTempPath);
        if (string.IsNullOrWhiteSpace(targetName) || string.IsNullOrWhiteSpace(tempName))
        {
            failureReason = "Invalid target or temp file name.";
            return false;
        }

        // Hold an open, verified handle to the parent directory across the entire create->write->verify->rename sequence.
        using var dirHandle = OpenOrCreateSafeDirectoryHandleInsideRoot(rootDir, targetParentRel, out var finalRootPrefix, out failureReason);
        if (dirHandle is null || finalRootPrefix is null)
        {
            failureReason ??= "Target parent directory is invalid or unsafe.";
            return false;
        }

        // If target already exists in dirHandle, verify via dirHandle-relative open (no path re-traversal)
        using (var existingTarget = OpenOrCreateRelativeNt(
            dirHandle,
            targetName,
            desiredAccess: 0x00000080 | 0x00100000, // FILE_READ_ATTRIBUTES | SYNCHRONIZE
            shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
            fileAttributes: 0x80,
            createDisposition: 1, // FILE_OPEN
            createOptions: 0x00000040 | 0x00200000, // FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT
            out _))
        {
            if (existingTarget is not null && !existingTarget.IsInvalid)
            {
                if (IsHandleReparsePoint(existingTarget))
                {
                    failureReason = "Existing target is a ReparsePoint/Symlink.";
                    return false;
                }
                var finalTarget = TryGetFinalPath(existingTarget);
                if (finalTarget is null || !finalTarget.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    failureReason = "Existing target final path escapes PortableRoot.";
                    return false;
                }
            }
        }

        // Create temp file strictly relative to dirHandle with FILE_CREATE (fails if pre-planted) & keep handle OPEN
        using var tmpHandle = OpenOrCreateRelativeNt(
            dirHandle,
            tempName,
            desiredAccess: 0x40000000 | 0x80000000 | 0x00010000 | 0x00000080 | 0x00100000, // GENERIC_WRITE | GENERIC_READ | DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE
            shareAccess: 0, // exclusive
            fileAttributes: 0x80,
            createDisposition: 2, // FILE_CREATE
            createOptions: 0x00000040 | 0x00200000 | 0x00000020, // FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT | FILE_SYNCHRONOUS_IO_NONALERT
            out int tmpNtStatus);

        if (tmpHandle is null || tmpHandle.IsInvalid)
        {
            failureReason = $"Cannot safely create temp file (NTSTATUS=0x{tmpNtStatus:X8}).";
            return false;
        }

        try
        {
            if (IsHandleReparsePoint(tmpHandle))
            {
                failureReason = "Temp handle is a ReparsePoint.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }
            var finalTmp = TryGetFinalPath(tmpHandle);
            if (finalTmp is null || !finalTmp.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Temp file final path escapes PortableRoot.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }

            // Write & flush directly on the open SafeFileHandle without disposing/closing it
            RandomAccess.Write(tmpHandle, content.AsSpan(), 0);
            FlushFileBuffers(tmpHandle);

            // Re-verify target relative to the still-open dirHandle right before handle-based rename
            using (var targetRecheck = OpenOrCreateRelativeNt(
                dirHandle,
                targetName,
                desiredAccess: 0x00000080 | 0x00100000,
                shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                fileAttributes: 0x80,
                createDisposition: 1, // FILE_OPEN
                createOptions: 0x00000040 | 0x00200000, // FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT
                out _))
            {
                if (targetRecheck is not null && !targetRecheck.IsInvalid)
                {
                    if (IsHandleReparsePoint(targetRecheck))
                    {
                        failureReason = "Target became a ReparsePoint/Symlink before replace.";
                        TryMarkDeleteOnClose(tmpHandle);
                        return false;
                    }
                    var finalTarget = TryGetFinalPath(targetRecheck);
                    if (finalTarget is null || !finalTarget.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        failureReason = "Target final path escaped PortableRoot before replace.";
                        TryMarkDeleteOnClose(tmpHandle);
                        return false;
                    }
                }
            }

            // Atomic handle-bound rename: renames STILL-OPEN tmpHandle onto targetName inside STILL-OPEN dirHandle
            if (!TryRenameOpenHandleInDirectory(tmpHandle, dirHandle, targetName, out int renameNtStatus))
            {
                failureReason = $"Handle-bound NtSetInformationFile(FileRenameInformation) failed (NTSTATUS=0x{renameNtStatus:X8}).";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            TryMarkDeleteOnClose(tmpHandle);
            return false;
        }
    }

    public static string? TryQuarantineCorruptIndexInsideRoot(
        string rootDir,
        string relativeSourcePath,
        string relativeQuarantinePath,
        out string? failureReason)
    {
        if (!TryReadAllBytesInsideRoot(rootDir, relativeSourcePath, out var bytes, out failureReason))
            return null;

        var tempRel = Path.Combine(HistoryDirName, $".tmp_q_{Guid.NewGuid():N}.json");
        if (!TryWriteAllBytesAtomicallyInsideRoot(rootDir, relativeQuarantinePath, tempRel, bytes, out failureReason))
            return null;

        if (!TryDeleteFileInsideRoot(rootDir, relativeSourcePath))
        {
            failureReason = "Failed to remove corrupt source index after quarantine copy.";
            return null;
        }

        return ResolveSafePathInsideRoot(rootDir, relativeQuarantinePath);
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
                if (PathExistsIncludingReparsePoint(cursor))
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

            if (PathExistsIncludingReparsePoint(combined))
            {
                bool isDir = Directory.Exists(combined);
                using var handle = OpenReadHandleNoFollow(combined, isDirectory: isDir);
                if (handle is null || handle.IsInvalid) return null;
                if (IsHandleReparsePoint(handle)) return null;
                var finalFile = TryGetFinalPath(handle);
                if (finalFile is null || !finalFile.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
                    return null;
            }
            else if (Path.GetDirectoryName(combined) is { } parentDir && PathExistsIncludingReparsePoint(parentDir))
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

            return TryMarkDeleteOnClose(handle);
        }
        catch
        {
            return false;
        }
    }

    private static bool TryMarkDeleteOnClose(SafeFileHandle handle)
    {
        var disp = new FILE_DISPOSITION_INFO { DeleteFile = true };
        return SetFileInformationByHandle(handle, 4 /* FileDispositionInfo */, ref disp, (uint)Marshal.SizeOf<FILE_DISPOSITION_INFO>());
    }

    private static bool PathExistsIncludingReparsePoint(string path) =>
        File.Exists(path) || Directory.Exists(path) || Path.Exists(path);

    private static string DecodeUtf8StripBom(byte[] bytes)
    {
        int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        return Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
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
        uint flags = isDirectory ? (0x02000000u | 0x00200000u) : 0x00200000u;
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
        if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return null;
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

    private static SafeFileHandle? OpenOrCreateRelativeNt(
        SafeFileHandle rootDirHandle,
        string relativeChildName,
        uint desiredAccess,
        uint shareAccess,
        uint fileAttributes,
        uint createDisposition,
        uint createOptions,
        out int ntStatus)
    {
        ntStatus = -1;
        if (relativeChildName.IndexOfAny(['\\', '/']) >= 0 || relativeChildName is "." or "..")
            return null;

        IntPtr namePtr = Marshal.StringToHGlobalUni(relativeChildName);
        IntPtr unicodePtr = Marshal.AllocHGlobal(Marshal.SizeOf<UNICODE_STRING>());
        try
        {
            var unicodeName = new UNICODE_STRING
            {
                Length = (ushort)(relativeChildName.Length * 2),
                MaximumLength = (ushort)((relativeChildName.Length + 1) * 2),
                Buffer = namePtr
            };
            Marshal.StructureToPtr(unicodeName, unicodePtr, fDeleteOld: false);

            var objAttr = new OBJECT_ATTRIBUTES
            {
                Length = Marshal.SizeOf<OBJECT_ATTRIBUTES>(),
                RootDirectory = rootDirHandle.DangerousGetHandle(),
                ObjectName = unicodePtr,
                Attributes = 0x00000040, // OBJ_CASE_INSENSITIVE
                SecurityDescriptor = IntPtr.Zero,
                SecurityQualityOfService = IntPtr.Zero
            };

            ntStatus = NtCreateFile(
                out SafeFileHandle handle,
                desiredAccess,
                ref objAttr,
                out _,
                IntPtr.Zero,
                fileAttributes,
                shareAccess,
                createDisposition,
                createOptions,
                IntPtr.Zero,
                0);

            if (ntStatus < 0 || handle.IsInvalid)
            {
                handle.Dispose();
                return null;
            }
            return handle;
        }
        finally
        {
            Marshal.FreeHGlobal(unicodePtr);
            Marshal.FreeHGlobal(namePtr);
        }
    }

    private static bool TryRenameOpenHandleInDirectory(
        SafeFileHandle fileHandle,
        SafeFileHandle targetDirHandle,
        string targetFileName,
        out int win32Error)
    {
        win32Error = 0;
        int nameBytes = targetFileName.Length * 2;
        int headerSize = Marshal.OffsetOf<FILE_RENAME_INFO>(nameof(FILE_RENAME_INFO.FirstChar)).ToInt32();
        int totalSize = headerSize + nameBytes;
        IntPtr buffer = Marshal.AllocHGlobal(totalSize);
        try
        {
            for (int i = 0; i < totalSize; i++)
                Marshal.WriteByte(buffer, i, 0);

            Marshal.WriteByte(buffer, 0, 1); // ReplaceIfExists = 1
            Marshal.WriteIntPtr(buffer, IntPtr.Size, targetDirHandle.DangerousGetHandle());
            Marshal.WriteInt32(buffer, IntPtr.Size * 2, nameBytes);
            Marshal.Copy(targetFileName.ToCharArray(), 0, IntPtr.Add(buffer, headerSize), targetFileName.Length);

            int ntStatus = NtSetInformationFile(fileHandle, out _, buffer, (uint)totalSize, 10 /* FileRenameInformation */);
            if (ntStatus >= 0)
                return true;

            win32Error = ntStatus;
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING
    {
        public ushort Length;
        public ushort MaximumLength;
        public IntPtr Buffer;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct OBJECT_ATTRIBUTES
    {
        public int Length;
        public IntPtr RootDirectory;
        public IntPtr ObjectName;
        public uint Attributes;
        public IntPtr SecurityDescriptor;
        public IntPtr SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_STATUS_BLOCK
    {
        public IntPtr Status;
        public IntPtr Information;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct FILE_RENAME_INFO
    {
        [MarshalAs(UnmanagedType.U1)]
        public bool ReplaceIfExists;
        public IntPtr RootDirectory;
        public uint FileNameLength;
        public char FirstChar;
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

    [DllImport("ntdll.dll")]
    private static extern int NtCreateFile(
        out SafeFileHandle FileHandle,
        uint DesiredAccess,
        ref OBJECT_ATTRIBUTES ObjectAttributes,
        out IO_STATUS_BLOCK IoStatusBlock,
        IntPtr AllocationSize,
        uint FileAttributes,
        uint ShareAccess,
        uint CreateDisposition,
        uint CreateOptions,
        IntPtr EaBuffer,
        uint EaLength);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint GetFinalPathNameByHandleW(
        SafeFileHandle hFile, [Out] StringBuilder lpszFilePath, uint cchFilePath, uint dwFlags);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool FlushFileBuffers(SafeFileHandle hFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleEx(
        SafeFileHandle hFile, int FileInformationClass, out FILE_ATTRIBUTE_TAG_INFO lpFileInformation, uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile, int FileInformationClass, ref FILE_DISPOSITION_INFO lpFileInformation, uint dwBufferSize);

    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(
        SafeFileHandle FileHandle,
        out IO_STATUS_BLOCK IoStatusBlock,
        IntPtr FileInformation,
        uint Length,
        int FileInformationClass);
}
