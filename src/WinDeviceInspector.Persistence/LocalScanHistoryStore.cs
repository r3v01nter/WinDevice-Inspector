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
            if (loaded.Status is not (HistoryLoadStatus.Success or HistoryLoadStatus.NotFound) || loaded.SecurityRejected)
                return;

            var list = loaded.Entries
                .Where(e => !string.Equals(e.RelativeReportPath, entry.RelativeReportPath, StringComparison.OrdinalIgnoreCase))
                .Append(entry)
                .OrderByDescending(e => e.CreatedAtUtc)
                .ToList();
            WriteIndexAtomic(paths, list);
        }, cancellationToken);
    }

    private static readonly string[] ReservedInternalDirs = [".wdi_config", ".wdi_history"];

    public static bool IsSafeCustomReportsRelativeDir(string? relativeDir)
    {
        if (string.IsNullOrWhiteSpace(relativeDir) || Path.IsPathRooted(relativeDir))
            return false;
        var normalized = relativeDir.Replace('/', '\\').Trim();
        if (normalized.StartsWith('\\') || normalized.Contains(':'))
            return false;
        var parts = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;
        foreach (var rawPart in parts)
        {
            var trimmedPart = rawPart.TrimEnd('.', ' ');
            if (string.IsNullOrEmpty(trimmedPart) || trimmedPart is "." or "..")
                return false;
        }
        var first = parts[0].TrimEnd('.', ' ');
        if (ReservedInternalDirs.Any(r => string.Equals(first, r, StringComparison.OrdinalIgnoreCase)))
            return false;
        // Block Windows 8.3 short-name aliases targeting reserved internal directories (.wdi_config / .wdi_history).
        if (first.Contains('~') &&
            (first.StartsWith("WDI_CO", StringComparison.OrdinalIgnoreCase) ||
             first.StartsWith("WDI_HI", StringComparison.OrdinalIgnoreCase) ||
             first.StartsWith(".WDI_", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }
        return true;
    }

    public static bool IsAllowedHistoryReportRelativePath(string? relativePath)
        => IsAllowedHistoryReportRelativePath(relativePath, allowedReportsRelativeDir: "Reports");

    public static bool IsAllowedHistoryReportRelativePath(string? relativePath, PortablePathInfo paths)
    {
        if (paths is null)
            return false;
        try
        {
            var fullRoot = Path.GetFullPath(paths.PortableRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullReports = Path.GetFullPath(paths.ReportsDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!fullReports.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;
            var relReports = Path.GetRelativePath(fullRoot, fullReports);
            return IsAllowedHistoryReportRelativePath(relativePath, relReports);
        }
        catch
        {
            return false;
        }
    }

    private static bool IsAllowedHistoryReportRelativePath(string? relativePath, string allowedReportsRelativeDir)
    {
        if (!IsSafeCustomReportsRelativeDir(allowedReportsRelativeDir))
            return false;
        if (string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return false;
        var normalized = relativePath.Replace('/', '\\');
        if (normalized != normalized.Trim() || normalized.StartsWith('\\') || normalized.Contains(':'))
            return false;
        var parts = normalized.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Any(p =>
            {
                var trimmed = p.TrimEnd('.', ' ');
                return string.IsNullOrEmpty(trimmed) ||
                       !string.Equals(p, trimmed, StringComparison.Ordinal) ||
                       trimmed is "." or "..";
            }))
            return false;

        var baseParts = allowedReportsRelativeDir.Replace('/', '\\').Trim()
            .Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != baseParts.Length + 1 && parts.Length != baseParts.Length + 2)
            return false;
        for (int i = 0; i < baseParts.Length; i++)
        {
            if (!string.Equals(parts[i].TrimEnd('.', ' '), baseParts[i].TrimEnd('.', ' '), StringComparison.OrdinalIgnoreCase))
                return false;
        }
        if (parts.Length == baseParts.Length + 2 &&
            !string.Equals(parts[baseParts.Length].TrimEnd('.', ' '), "Shareable", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }
        var fileName = parts[^1];
        var trimmedFile = fileName.TrimEnd('.', ' ');
        return string.Equals(fileName, trimmedFile, StringComparison.Ordinal) &&
               trimmedFile.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) &&
               trimmedFile.Length > 4;
    }

    public static bool IsSafeTextFileToOpen(string? fullPath, out string? failureReason)
    {
        failureReason = null;
        if (string.IsNullOrWhiteSpace(fullPath))
        {
            failureReason = "Empty report path.";
            return false;
        }
        try
        {
            var resolved = Path.GetFullPath(fullPath);
            if (!string.Equals(Path.GetExtension(resolved), ".txt", StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Blocked: only .txt report files may be opened.";
                return false;
            }
            if (!PathExistsIncludingReparsePoint(resolved))
            {
                failureReason = "Report file does not exist.";
                return false;
            }
            using var handle = OpenReadHandleNoFollow(resolved, isDirectory: false);
            if (handle is null || handle.IsInvalid)
            {
                failureReason = "Unable to safely open report handle (may be a directory or inaccessible).";
                return false;
            }
            if (IsHandleReparsePoint(handle))
            {
                failureReason = "Blocked: target file is a ReparsePoint / Symbolic Link.";
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    private static string NormalizeRelForMatch(string path) =>
        path.Replace('/', '\\').Trim();

    public Task<bool> DeleteHistoryEntryAsync(PortablePathInfo paths, string relativeReportPath, bool deleteTxtFile, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (string.IsNullOrWhiteSpace(relativeReportPath))
            return Task.FromResult(false);

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsAllowedHistoryReportRelativePath(relativeReportPath, paths))
                return false; // 仅允许删除受配置报告目录下的 .txt（含 Shareable 子目录）

            var fullTarget = ResolveSafePathInsideRoot(paths.PortableRoot, relativeReportPath);
            if (fullTarget is null)
                return false; // 拒绝路径穿越 / ReparsePoint

            var loaded = LoadOrRebuildCore(paths, cancellationToken);
            if (loaded.Status is not (HistoryLoadStatus.Success or HistoryLoadStatus.NotFound) || loaded.SecurityRejected)
                return false; // 历史加载失败或存在越界链接，拒绝操作

            var normTarget = NormalizeRelForMatch(relativeReportPath);
            var matched = loaded.Entries.Any(e =>
                string.Equals(NormalizeRelForMatch(e.RelativeReportPath), normTarget, StringComparison.OrdinalIgnoreCase));
            if (!matched)
                return false; // 必须精确匹配已加载索引中的条目

            var remaining = loaded.Entries
                .Where(e => !string.Equals(NormalizeRelForMatch(e.RelativeReportPath), normTarget, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (deleteTxtFile)
            {
                if (!TryDeleteFileInsideRoot(paths.PortableRoot, relativeReportPath) && File.Exists(fullTarget))
                    return false; // 安全策略拒绝删除
            }

            if (!WriteIndexAtomic(paths, remaining, out _))
                return false;

            return true;
        }, cancellationToken);
    }

    private static ScanHistoryLoadResult LoadOrRebuildCore(PortablePathInfo paths, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        // 1. Validate .wdi_history directory if it exists (reject Junction / Symlink / external target)
        using (var histChain = OpenSafeDirectoryChainInsideRootCore(paths.PortableRoot, HistoryDirName, createMissingInsideRoot: false, out var histStatus, out _, out var histReason))
        {
            if (histChain is null)
            {
                if (histStatus != HistoryLoadStatus.NotFound)
                {
                    return new ScanHistoryLoadResult
                    {
                        Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                        Status = histStatus,
                        SecurityRejected = histStatus == HistoryLoadStatus.SecurityRejected,
                        Note = $"History directory rejected ({histStatus}): {histReason}"
                    };
                }
            }
            else
            {
                // 2. .wdi_history exists and is locked inside PortableRoot: read index.json strictly through handle-verified layer
                if (TryReadAllBytesInsideRootCore(paths.PortableRoot, RelativeIndexPath, out var indexBytes, out var readStatus, out var readReason))
                {
                    try
                    {
                        var json = DecodeUtf8StripBom(indexBytes);
                        var parsed = JsonSerializer.Deserialize<List<ScanHistoryEntry>>(json, JsonOpts);
                        if (parsed is not null)
                        {
                            var valid = parsed
                                .Where(e => IsAllowedHistoryReportRelativePath(e.RelativeReportPath, paths) &&
                                            ResolveSafePathInsideRoot(paths.PortableRoot, e.RelativeReportPath) is { } fp &&
                                            File.Exists(fp))
                                .OrderByDescending(e => e.CreatedAtUtc)
                                .ToImmutableArray();
                            return new ScanHistoryLoadResult
                            {
                                Entries = valid,
                                Status = HistoryLoadStatus.Success,
                                IndexRebuiltFromTxt = false,
                                CorruptIndexQuarantined = false
                            };
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch
                    {
                        // Corrupt JSON: quarantine safely inside verified .wdi_history, then rebuild via handle-relative enumeration
                        var quarantineRel = Path.Combine(HistoryDirName, $"corrupt_index_{DateTimeOffset.UtcNow:yyyyMMdd_HHmmss_fff}.json");
                        var quarantineFull = TryQuarantineCorruptIndexInsideRoot(paths.PortableRoot, RelativeIndexPath, quarantineRel, out _);
                        var rebuildCorrupt = RebuildFromTxtFilesCore(paths, ct);
                        if (rebuildCorrupt.Status is not (HistoryLoadStatus.Success or HistoryLoadStatus.NotFound))
                        {
                            return new ScanHistoryLoadResult
                            {
                                Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                                Status = rebuildCorrupt.Status,
                                FailedFileCount = rebuildCorrupt.FailedFileCount,
                                IndexRebuiltFromTxt = false,
                                CorruptIndexQuarantined = quarantineFull is not null,
                                SecurityRejected = rebuildCorrupt.Status == HistoryLoadStatus.SecurityRejected,
                                QuarantinePath = quarantineFull,
                                Note = $"Corrupt index quarantined, but TXT rebuild failed ({rebuildCorrupt.Status}): {rebuildCorrupt.Note}"
                            };
                        }

                        if (!WriteIndexAtomic(paths, rebuildCorrupt.Entries, out var writeErr))
                        {
                            return new ScanHistoryLoadResult
                            {
                                Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                                Status = HistoryLoadStatus.SecurityRejected,
                                IndexRebuiltFromTxt = false,
                                CorruptIndexQuarantined = quarantineFull is not null,
                                SecurityRejected = true,
                                QuarantinePath = quarantineFull,
                                Note = $"Corrupt index quarantined, but rebuilt index write rejected: {writeErr}"
                            };
                        }

                        return new ScanHistoryLoadResult
                        {
                            Entries = rebuildCorrupt.Entries.ToImmutableArray(),
                            Status = HistoryLoadStatus.Success,
                            IndexRebuiltFromTxt = true,
                            CorruptIndexQuarantined = quarantineFull is not null,
                            QuarantinePath = quarantineFull,
                            Note = "Corrupt history index was safely quarantined and rebuilt from TXT report files."
                        };
                    }
                }
                else if (readStatus != HistoryLoadStatus.NotFound)
                {
                    return new ScanHistoryLoadResult
                    {
                        Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                        Status = readStatus,
                        SecurityRejected = readStatus == HistoryLoadStatus.SecurityRejected,
                        Note = $"index.json read failed ({readStatus}): {readReason}"
                    };
                }
            }
        }

        // 3. Index missing (and .wdi_history is absent or verified safe): rebuild strictly via handle-relative enumeration
        var fresh = RebuildFromTxtFilesCore(paths, ct);
        if (fresh.Status is not (HistoryLoadStatus.Success or HistoryLoadStatus.NotFound))
        {
            return new ScanHistoryLoadResult
            {
                Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                Status = fresh.Status,
                FailedFileCount = fresh.FailedFileCount,
                IndexRebuiltFromTxt = false,
                CorruptIndexQuarantined = false,
                SecurityRejected = fresh.Status == HistoryLoadStatus.SecurityRejected,
                Note = $"History rebuild failed ({fresh.Status}): {fresh.Note}"
            };
        }

        if (fresh.Entries.Count > 0 && !WriteIndexAtomic(paths, fresh.Entries, out var writeErr2))
        {
            return new ScanHistoryLoadResult
            {
                Entries = ImmutableArray<ScanHistoryEntry>.Empty,
                Status = HistoryLoadStatus.SecurityRejected,
                IndexRebuiltFromTxt = false,
                CorruptIndexQuarantined = false,
                SecurityRejected = true,
                Note = $"History index write rejected: {writeErr2}"
            };
        }

        return new ScanHistoryLoadResult
        {
            Entries = fresh.Entries.ToImmutableArray(),
            Status = fresh.Status == HistoryLoadStatus.NotFound && fresh.Entries.Count == 0
                ? HistoryLoadStatus.NotFound
                : HistoryLoadStatus.Success,
            IndexRebuiltFromTxt = true,
            CorruptIndexQuarantined = false,
            Note = fresh.Status == HistoryLoadStatus.NotFound
                ? "No Reports directory found; history is empty."
                : "History index rebuilt from TXT report files."
        };
    }

    internal sealed record RebuildTxtOutcome(
        List<ScanHistoryEntry> Entries,
        HistoryLoadStatus Status,
        int FailedFileCount,
        string? Note);

    private sealed record NtDirEntry(string Name, uint FileAttributes, long LastWriteTime, long FileId);

    internal static RebuildTxtOutcome RebuildFromTxtFilesCore(
        PortablePathInfo paths,
        CancellationToken ct,
        Action? duringEnumBarrier = null,
        Action<string>? beforeFileOpenBarrier = null,
        Action? duringReadBarrier = null,
        Func<string, int?>? injectedOpenFailureNtStatus = null)
    {
        ct.ThrowIfCancellationRequested();
        var list = new List<ScanHistoryEntry>();

        string relReports;
        try
        {
            var fullRoot = Path.GetFullPath(paths.PortableRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullRep = Path.GetFullPath(paths.ReportsDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(fullRep, fullRoot, StringComparison.OrdinalIgnoreCase) &&
                !fullRep.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return new RebuildTxtOutcome(list, HistoryLoadStatus.SecurityRejected, 0, "ReportsDirectory escapes PortableRoot.");
            }
            relReports = string.Equals(fullRep, fullRoot, StringComparison.OrdinalIgnoreCase)
                ? string.Empty
                : Path.GetRelativePath(fullRoot, fullRep);
        }
        catch (Exception ex)
        {
            return new RebuildTxtOutcome(list, HistoryLoadStatus.IoFailure, 0, ex.Message);
        }

        using var chain = OpenSafeDirectoryChainInsideRootCore(
            paths.PortableRoot,
            string.IsNullOrWhiteSpace(relReports) ? null : relReports,
            createMissingInsideRoot: false,
            out var openStatus,
            out _,
            out var openReason);

        if (chain is null)
        {
            return new RebuildTxtOutcome(list, openStatus, 0, openReason);
        }

        var enumOutcome = EnumerateAndReadRecursiveNt(
            chain,
            chain.TargetHandle,
            relReports,
            relReports,
            list,
            ct,
            duringEnumBarrier,
            beforeFileOpenBarrier,
            duringReadBarrier,
            injectedOpenFailureNtStatus);

        if (enumOutcome.Status != HistoryLoadStatus.Success)
        {
            return new RebuildTxtOutcome(new List<ScanHistoryEntry>(), enumOutcome.Status, enumOutcome.FailedFileCount, enumOutcome.Note);
        }

        return new RebuildTxtOutcome(list.OrderByDescending(e => e.CreatedAtUtc).ToList(), HistoryLoadStatus.Success, 0, null);
    }

    private static (HistoryLoadStatus Status, int FailedFileCount, string? Note) EnumerateAndReadRecursiveNt(
        SafeDirectoryChainHandle chain,
        SafeFileHandle currentDirHandle,
        string currentRelDir,
        string allowedReportsRelDir,
        List<ScanHistoryEntry> results,
        CancellationToken ct,
        Action? duringEnumBarrier,
        Action<string>? beforeFileOpenBarrier,
        Action? duringReadBarrier,
        Func<string, int?>? injectedOpenFailureNtStatus)
    {
        ct.ThrowIfCancellationRequested();

        if (!EnumerateDirectoryEntriesNt(currentDirHandle, out var entries, out var enumStatus, out var enumErr))
        {
            return (enumStatus, 0, enumErr);
        }

        duringEnumBarrier?.Invoke();

        if (!chain.VerifyChainUnchanged(out var chainErr))
        {
            return (HistoryLoadStatus.SecurityRejected, 0, chainErr);
        }

        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();

            bool isReparse = (entry.FileAttributes & (uint)FileAttributes.ReparsePoint) != 0;
            if (isReparse)
            {
                var badRel = string.IsNullOrEmpty(currentRelDir) ? entry.Name : Path.Combine(currentRelDir, entry.Name);
                return (HistoryLoadStatus.SecurityRejected, 1, $"ReparsePoint rejected during enumeration: '{badRel}'.");
            }

            bool isDir = (entry.FileAttributes & (uint)FileAttributes.Directory) != 0;
            string relEntry = string.IsNullOrEmpty(currentRelDir) ? entry.Name : Path.Combine(currentRelDir, entry.Name);

            if (entry.FileId == 0)
            {
                return (HistoryLoadStatus.SecurityRejected, isDir ? 0 : 1, $"Enumerated object identity (FileId) unavailable for '{relEntry}'.");
            }

            if (isDir)
            {
                using var subHandle = OpenOrCreateRelativeNt(
                    currentDirHandle,
                    entry.Name,
                    desiredAccess: 0x00000001 | 0x00000080 | 0x00100000, // FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                    shareAccess: 0x00000001 | 0x00000002, // NO FILE_SHARE_DELETE
                    fileAttributes: 0x10,
                    createDisposition: 1, // FILE_OPEN
                    createOptions: 0x00000001 | 0x00200000 | 0x00000020,
                    out int subNtStatus);

                if (subHandle is null || subHandle.IsInvalid)
                {
                    var st = ClassifyNtStatus(subNtStatus, isDeleteLockOperation: true);
                    return (st, 0, $"Cannot safely open/lock subdirectory '{relEntry}' (NTSTATUS=0x{subNtStatus:X8}).");
                }

                if (IsHandleReparsePoint(subHandle))
                {
                    return (HistoryLoadStatus.SecurityRejected, 0, $"Subdirectory '{relEntry}' is a ReparsePoint.");
                }

                var finalSub = TryGetFinalPath(subHandle);
                if (finalSub is null || !finalSub.StartsWith(chain.RootPrefix, StringComparison.OrdinalIgnoreCase) || !TryGetFileIdInfo(subHandle, out var subId))
                {
                    return (HistoryLoadStatus.SecurityRejected, 0, $"Subdirectory '{relEntry}' escapes PortableRoot or identity unavailable.");
                }

                if (subId.FileIdLow != (ulong)entry.FileId || subId.VolumeSerialNumber != chain.TargetEntry.ObjectIdentity.VolumeSerialNumber)
                {
                    return (HistoryLoadStatus.SecurityRejected, 0, $"Subdirectory object identity mismatch between enumeration and open for '{relEntry}' (enum=0x{entry.FileId:X16}, open=0x{subId.FileIdLow:X16}).");
                }

                if (!chain.VerifyChainUnchanged(out var subChainErr))
                {
                    return (HistoryLoadStatus.SecurityRejected, 0, subChainErr);
                }

                var childRes = EnumerateAndReadRecursiveNt(
                    chain,
                    subHandle,
                    relEntry,
                    allowedReportsRelDir,
                    results,
                    ct,
                    duringEnumBarrier: null,
                    beforeFileOpenBarrier,
                    duringReadBarrier,
                    injectedOpenFailureNtStatus);

                if (childRes.Status != HistoryLoadStatus.Success)
                    return childRes;
            }
            else if (entry.Name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsAllowedHistoryReportRelativePath(relEntry, allowedReportsRelDir))
                    continue;
                beforeFileOpenBarrier?.Invoke(relEntry);

                int? injected = injectedOpenFailureNtStatus?.Invoke(relEntry);
                if (injected.HasValue)
                {
                    var injStatus = ClassifyNtStatus(injected.Value, isDeleteLockOperation: false);
                    return (injStatus, 1, $"Injected open failure for '{relEntry}' (NTSTATUS=0x{injected.Value:X8}).");
                }

                using var fileHandle = OpenOrCreateRelativeNt(
                    currentDirHandle,
                    entry.Name,
                    desiredAccess: 0x80000000 | 0x00000080 | 0x00100000, // GENERIC_READ | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                    shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                    fileAttributes: 0x80,
                    createDisposition: 1, // FILE_OPEN
                    createOptions: 0x00000040 | 0x00200000 | 0x00000020, // FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT | FILE_SYNCHRONOUS_IO_NONALERT
                    out int fileNtStatus);

                if (fileHandle is null || fileHandle.IsInvalid)
                {
                    var fStatus = ClassifyNtStatus(fileNtStatus, isDeleteLockOperation: false);
                    if (fileNtStatus == unchecked((int)0xC0000034))
                        fStatus = HistoryLoadStatus.SecurityRejected; // vanished between enumeration and open (race)
                    return (fStatus, 1, $"Failed to open enumerated TXT '{relEntry}' (NTSTATUS=0x{fileNtStatus:X8}).");
                }

                if (IsHandleReparsePoint(fileHandle))
                {
                    return (HistoryLoadStatus.SecurityRejected, 1, $"TXT file '{relEntry}' is a ReparsePoint.");
                }

                var finalFile = TryGetFinalPath(fileHandle);
                if (finalFile is null || !finalFile.StartsWith(chain.RootPrefix, StringComparison.OrdinalIgnoreCase) || !TryGetFileIdInfo(fileHandle, out var openFileId))
                {
                    return (HistoryLoadStatus.SecurityRejected, 1, $"Resolved path or object identity unavailable for '{relEntry}'.");
                }

                if (openFileId.FileIdLow != (ulong)entry.FileId || openFileId.VolumeSerialNumber != chain.TargetEntry.ObjectIdentity.VolumeSerialNumber)
                {
                    return (HistoryLoadStatus.SecurityRejected, 1, $"File object identity mismatch between enumeration and open for '{relEntry}' (enum=0x{entry.FileId:X16}, open=0x{openFileId.FileIdLow:X16}).");
                }

                byte[] bytes;
                try
                {
                    using var fs = new FileStream(fileHandle, FileAccess.Read, bufferSize: 4096, isAsync: false);
                    using var ms = new MemoryStream();
                    duringReadBarrier?.Invoke();
                    ct.ThrowIfCancellationRequested();
                    fs.CopyTo(ms);
                    bytes = ms.ToArray();
                }
                catch (OperationCanceledException) { throw; }
                catch (UnauthorizedAccessException ex)
                {
                    return (HistoryLoadStatus.PermissionDenied, 1, $"Permission denied reading '{relEntry}': {ex.Message}");
                }
                catch (IOException ex)
                {
                    return (HistoryLoadStatus.IoFailure, 1, $"I/O error reading '{relEntry}': {ex.Message}");
                }

                if (!chain.VerifyChainUnchanged(out var afterReadErr))
                {
                    return (HistoryLoadStatus.SecurityRejected, 1, afterReadErr);
                }

                var sha = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
                var text = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                    ? Encoding.UTF8.GetString(bytes, 3, Math.Min(bytes.Length - 3, 2048))
                    : Encoding.UTF8.GetString(bytes, 0, Math.Min(bytes.Length, 2048));

                var lines = text.Split(["\r\n", "\n"], StringSplitOptions.None);
                string scanId = ExtractHeaderValue(lines, "ScanId") ?? Path.GetFileNameWithoutExtension(entry.Name);
                string mode = ExtractHeaderValue(lines, "ScanMode") ?? "Unknown";
                string priv = ExtractHeaderValue(lines, "Privilege") ?? "Unknown";
                bool isShare = text.Contains("[SHAREABLE COPY NOTICE", StringComparison.Ordinal);

                results.Add(new ScanHistoryEntry
                {
                    ScanId = scanId,
                    RelativeReportPath = relEntry,
                    FileName = entry.Name,
                    CreatedAtUtc = DateTimeOffset.FromFileTime(entry.LastWriteTime).ToUniversalTime(),
                    ScanModeText = mode,
                    PrivilegeText = priv,
                    Sha256Hex = sha,
                    ByteLength = bytes.Length,
                    IsShareableCopy = isShare
                });
            }
        }

        return (HistoryLoadStatus.Success, 0, null);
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
        using var chain = OpenSafeDirectoryChainInsideRoot(rootDir, relativeDir, createMissingInsideRoot: true, out failureReason);
        if (chain is null)
            return false;

        safeDirPath = Path.GetFullPath(Path.Combine(Path.GetFullPath(rootDir), relativeDir));
        return true;
    }

    internal sealed record DirectoryChainEntry(
        SafeFileHandle Handle,
        string ExpectedFinalPath,
        FILE_ID_INFO ObjectIdentity,
        bool IsPortableRoot,
        bool IsTarget,
        bool DeleteLocked);

    internal sealed class SafeDirectoryChainHandle : IDisposable
    {
        public IReadOnlyList<DirectoryChainEntry> Entries { get; }
        public DirectoryChainEntry RootEntry { get; }
        public DirectoryChainEntry TargetEntry { get; }
        public SafeFileHandle TargetHandle => TargetEntry.Handle;
        public string RootPrefix { get; }
        public bool AllAncestorsDeleteLocked { get; }

        public SafeDirectoryChainHandle(
            IReadOnlyList<DirectoryChainEntry> entries,
            DirectoryChainEntry rootEntry,
            DirectoryChainEntry targetEntry,
            bool allAncestorsDeleteLocked)
        {
            Entries = entries;
            RootEntry = rootEntry;
            TargetEntry = targetEntry;
            RootPrefix = rootEntry.ExpectedFinalPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            AllAncestorsDeleteLocked = allAncestorsDeleteLocked;
        }

        public bool VerifyChainUnchanged(out string? failureReason)
        {
            failureReason = null;
            foreach (var entry in Entries)
            {
                if (entry.Handle.IsInvalid || entry.Handle.IsClosed)
                {
                    failureReason = $"Directory handle closed for '{entry.ExpectedFinalPath}'.";
                    return false;
                }
                if (IsHandleReparsePoint(entry.Handle))
                {
                    failureReason = $"Directory became a ReparsePoint: '{entry.ExpectedFinalPath}'.";
                    return false;
                }
                if (!TryGetFileIdInfo(entry.Handle, out var currentId) || !currentId.Equals(entry.ObjectIdentity))
                {
                    failureReason = $"Directory object identity changed for '{entry.ExpectedFinalPath}'.";
                    return false;
                }
                var currentFinal = TryGetFinalPath(entry.Handle);
                if (currentFinal is null || !string.Equals(currentFinal, entry.ExpectedFinalPath, StringComparison.OrdinalIgnoreCase))
                {
                    failureReason = $"Directory path moved/changed: expected '{entry.ExpectedFinalPath}', actual '{currentFinal ?? "<null>"}'.";
                    return false;
                }
            }

            var rootNorm = RootEntry.ExpectedFinalPath.TrimEnd(Path.DirectorySeparatorChar);
            var targetNorm = TargetEntry.ExpectedFinalPath.TrimEnd(Path.DirectorySeparatorChar);
            if (!string.Equals(targetNorm, rootNorm, StringComparison.OrdinalIgnoreCase) &&
                !targetNorm.StartsWith(RootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = $"Target directory '{targetNorm}' is outside PortableRoot '{rootNorm}'.";
                return false;
            }

            return true;
        }

        public void Dispose()
        {
            for (int i = Entries.Count - 1; i >= 0; i--)
                Entries[i].Handle.Dispose();
        }
    }

    internal static SafeDirectoryChainHandle? OpenSafeDirectoryChainInsideRoot(
        string rootDir,
        string? relativeDir,
        bool createMissingInsideRoot,
        out string? failureReason) =>
        OpenSafeDirectoryChainInsideRootCore(rootDir, relativeDir, createMissingInsideRoot, out _, out _, out failureReason);

    internal static SafeDirectoryChainHandle? OpenSafeDirectoryChainInsideRootCore(
        string rootDir,
        string? relativeDir,
        bool createMissingInsideRoot,
        out HistoryLoadStatus status,
        out int ntStatusOut,
        out string? failureReason)
    {
        status = HistoryLoadStatus.Success;
        ntStatusOut = 0;
        failureReason = null;
        if (string.IsNullOrWhiteSpace(rootDir))
        {
            status = HistoryLoadStatus.IoFailure;
            failureReason = "Invalid root directory path.";
            return null;
        }
        if (relativeDir is not null && Path.IsPathRooted(relativeDir))
        {
            status = HistoryLoadStatus.SecurityRejected;
            failureReason = "Relative directory path cannot be rooted.";
            return null;
        }

        var opened = new List<DirectoryChainEntry>();
        bool allAncestorsDeleteLocked = true;
        try
        {
            var fullRoot = Path.GetFullPath(rootDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var rootPrefix = fullRoot + Path.DirectorySeparatorChar;
            var combined = string.IsNullOrWhiteSpace(relativeDir)
                ? fullRoot
                : Path.GetFullPath(Path.Combine(fullRoot, relativeDir));

            if (!string.Equals(combined, fullRoot, StringComparison.OrdinalIgnoreCase) &&
                !combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Directory escapes PortableRoot.";
                status = HistoryLoadStatus.SecurityRejected;
                return null;
            }

            var driveRoot = Path.GetPathRoot(fullRoot);
            if (string.IsNullOrWhiteSpace(driveRoot))
            {
                status = HistoryLoadStatus.IoFailure;
                failureReason = "Cannot determine volume/drive root.";
                return null;
            }

            // Compute ancestor segments before opening drive anchor so we only grant FILE_ADD_SUBDIRECTORY (0x04) when creating a missing PortableRoot.
            var rootTail = fullRoot[driveRoot.TrimEnd(Path.DirectorySeparatorChar).Length..].TrimStart(Path.DirectorySeparatorChar);
            var ancestorSegments = rootTail.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
            bool anchorNeedsCreateRoot = createMissingInsideRoot && ancestorSegments.Length == 1;

            // 1. Open drive root handle (anchor for ancestor chain)
            var anchorHandle = CreateFileW(
                driveRoot,
                0x00000001u | 0x00000080u | 0x00100000u | (anchorNeedsCreateRoot ? 0x00000004u : 0u), // FILE_LIST_DIRECTORY | FILE_READ_ATTRIBUTES | SYNCHRONIZE [+ FILE_ADD_SUBDIRECTORY]
                0x00000001 | 0x00000002 | 0x00000004, // Drive root itself cannot be moved; share read/write/delete
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x02000000 | 0x00200000,
                IntPtr.Zero);

            if (anchorHandle.IsInvalid || IsHandleReparsePoint(anchorHandle))
            {
                anchorHandle.Dispose();
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = $"Cannot open drive root '{driveRoot}'.";
                return null;
            }
            var anchorFinal = TryGetFinalPath(anchorHandle);
            if (anchorFinal is null || !TryGetFileIdInfo(anchorHandle, out var anchorId))
            {
                anchorHandle.Dispose();
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = $"Cannot resolve drive root identity '{driveRoot}'.";
                return null;
            }
            opened.Add(new DirectoryChainEntry(anchorHandle, anchorFinal, anchorId, IsPortableRoot: false, IsTarget: false, DeleteLocked: false));

            // 2. Walk ancestors from driveRoot to PortableRoot (holding every handle; omitting FILE_SHARE_DELETE)
            SafeFileHandle currentHandle = anchorHandle;

            for (int i = 0; i < ancestorSegments.Length; i++)
            {
                string seg = ancestorSegments[i];
                bool isPortableRoot = (i == ancestorSegments.Length - 1);
                bool parentNeedsCreateRoot = createMissingInsideRoot && (i == ancestorSegments.Length - 2);
                bool deleteLocked = true;

                // Ancestors strictly above PortableRoot only need read/list attributes (except immediate parent when creating missing PortableRoot)
                uint ancAccess = (isPortableRoot || parentNeedsCreateRoot) && createMissingInsideRoot
                    ? (0x00000001u | 0x00000002u | 0x00000004u | 0x00000080u | 0x00100000u)
                    : (0x00000001u | 0x00000080u | 0x00100000u);

                // R5-B01: Every ancestor and root directory MUST be locked without FILE_SHARE_DELETE; no downgrade fallback!
                var nextHandle = OpenOrCreateRelativeNt(
                    currentHandle,
                    seg,
                    desiredAccess: ancAccess,
                    shareAccess: 0x00000001 | 0x00000002, // FILE_SHARE_READ | FILE_SHARE_WRITE (NO FILE_SHARE_DELETE)
                    fileAttributes: 0x10,
                    createDisposition: (isPortableRoot && createMissingInsideRoot) ? 3u : 1u, // FILE_OPEN_IF only for target PortableRoot when writing; ancestors strictly FILE_OPEN
                    createOptions: 0x00000001 | 0x00200000 | 0x00000020,
                    out int ntStatus);

                if (nextHandle is null || nextHandle.IsInvalid)
                {
                    nextHandle?.Dispose();
                    ntStatusOut = ntStatus;
                    status = ClassifyNtStatus(ntStatus, isDeleteLockOperation: true);
                    failureReason = $"Cannot lock ancestor/root directory '{seg}' against deletion/move (NTSTATUS=0x{ntStatus:X8}); failing closed.";
                    DisposeEntries(opened);
                    return null;
                }
                if (IsHandleReparsePoint(nextHandle))
                {
                    nextHandle.Dispose();
                    status = HistoryLoadStatus.SecurityRejected;
                    failureReason = $"Ancestor/root directory '{seg}' is a ReparsePoint/Junction/Symlink.";
                    DisposeEntries(opened);
                    return null;
                }
                var finalSeg = TryGetFinalPath(nextHandle);
                if (finalSeg is null || !TryGetFileIdInfo(nextHandle, out var segId))
                {
                    nextHandle.Dispose();
                    status = HistoryLoadStatus.SecurityRejected;
                    failureReason = $"Cannot resolve identity for '{seg}'.";
                    DisposeEntries(opened);
                    return null;
                }

                opened.Add(new DirectoryChainEntry(nextHandle, finalSeg, segId, IsPortableRoot: isPortableRoot, IsTarget: isPortableRoot && string.IsNullOrWhiteSpace(relativeDir), DeleteLocked: deleteLocked));
                currentHandle = nextHandle;
            }

            var rootEntry = opened.FirstOrDefault(e => e.IsPortableRoot) ?? opened[^1];
            var verifiedRootPrefix = rootEntry.ExpectedFinalPath.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            // 3. Walk relative subdirectories strictly inside PortableRoot (never sharing FILE_SHARE_DELETE)
            if (!string.IsNullOrWhiteSpace(relativeDir))
            {
                var relNormalized = combined[rootPrefix.Length..];
                var childSegments = relNormalized.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries);
                for (int i = 0; i < childSegments.Length; i++)
                {
                    string seg = childSegments[i];
                    bool isTarget = (i == childSegments.Length - 1);
                    var nextHandle = OpenOrCreateRelativeNt(
                        currentHandle,
                        seg,
                        desiredAccess: 0x00000001 | 0x00000002 | 0x00000004 | 0x00000080 | 0x00100000,
                        shareAccess: 0x00000001 | 0x00000002, // FILE_SHARE_READ | FILE_SHARE_WRITE (NO FILE_SHARE_DELETE)
                        fileAttributes: 0x10,
                        createDisposition: createMissingInsideRoot ? 3u : 1u, // FILE_OPEN_IF : FILE_OPEN
                        createOptions: 0x00000001 | 0x00200000 | 0x00000020,
                        out int ntStatus);

                    if (nextHandle is null || nextHandle.IsInvalid)
                    {
                        nextHandle?.Dispose();
                        ntStatusOut = ntStatus;
                        status = (!createMissingInsideRoot && (ntStatus == unchecked((int)0xC0000034) || ntStatus == unchecked((int)0xC000003A)))
                            ? HistoryLoadStatus.NotFound
                            : ClassifyNtStatus(ntStatus, isDeleteLockOperation: true);
                        failureReason = $"Cannot safely open/create directory '{seg}' (NTSTATUS=0x{ntStatus:X8}).";
                        DisposeEntries(opened);
                        return null;
                    }
                    if (IsHandleReparsePoint(nextHandle))
                    {
                        nextHandle.Dispose();
                        status = HistoryLoadStatus.SecurityRejected;
                        failureReason = $"Directory segment '{seg}' is a ReparsePoint/Junction/Symlink.";
                        DisposeEntries(opened);
                        return null;
                    }
                    var finalSeg = TryGetFinalPath(nextHandle);
                    if (finalSeg is null || !finalSeg.StartsWith(verifiedRootPrefix, StringComparison.OrdinalIgnoreCase) || !TryGetFileIdInfo(nextHandle, out var segId))
                    {
                        nextHandle.Dispose();
                        status = HistoryLoadStatus.SecurityRejected;
                        failureReason = $"Directory '{seg}' escapes PortableRoot or identity unavailable.";
                        DisposeEntries(opened);
                        return null;
                    }

                    opened.Add(new DirectoryChainEntry(nextHandle, finalSeg, segId, IsPortableRoot: false, IsTarget: isTarget, DeleteLocked: true));
                    currentHandle = nextHandle;
                }
            }

            var chain = new SafeDirectoryChainHandle(opened, rootEntry, opened[^1], allAncestorsDeleteLocked);
            if (!chain.VerifyChainUnchanged(out failureReason))
            {
                status = HistoryLoadStatus.SecurityRejected;
                chain.Dispose();
                return null;
            }
            return chain;
        }
        catch (Exception ex)
        {
            DisposeEntries(opened);
            status = HistoryLoadStatus.IoFailure;
            failureReason = ex.Message;
            return null;
        }
    }

    private static void DisposeEntries(List<DirectoryChainEntry> opened)
    {
        for (int i = opened.Count - 1; i >= 0; i--)
            opened[i].Handle.Dispose();
    }

    public static bool IsExistingDirectorySafeInsideRoot(string rootDir, string relativeDir, out string? failureReason)
    {
        using var chain = OpenSafeDirectoryChainInsideRoot(rootDir, relativeDir, createMissingInsideRoot: false, out failureReason);
        return chain is not null;
    }

    public static bool TryWriteNewFileAtomicallyWithCollisionRetryInsideRoot(
        string rootDir,
        string relativeDir,
        IEnumerable<string> candidateFileNames,
        string tempFileName,
        byte[] content,
        out string? savedFileName,
        out bool renamedDueToCollision,
        out bool conflictDetected,
        out bool securityRejected,
        out string? failureReason,
        Action? afterChainOpenedBarrier = null)
    {
        savedFileName = null;
        renamedDueToCollision = false;
        conflictDetected = false;
        securityRejected = false;
        failureReason = null;

        if (string.IsNullOrWhiteSpace(tempFileName) || tempFileName.IndexOfAny(['\\', '/']) >= 0)
        {
            failureReason = "Invalid temporary file name.";
            return false;
        }

        // Hold the full ancestor -> PortableRoot -> target directory handle chain across the entire write + collision retry loop
        using var chain = OpenSafeDirectoryChainInsideRootCore(
            rootDir,
            string.IsNullOrWhiteSpace(relativeDir) ? null : relativeDir,
            createMissingInsideRoot: true,
            out var openStatus,
            out _,
            out failureReason);
        if (chain is null)
        {
            securityRejected = openStatus == HistoryLoadStatus.SecurityRejected;
            failureReason ??= $"Target directory chain is invalid or unsafe ({openStatus}).";
            return false;
        }

        afterChainOpenedBarrier?.Invoke();

        if (!chain.VerifyChainUnchanged(out failureReason))
        {
            securityRejected = true;
            return false;
        }

        var dirHandle = chain.TargetHandle;
        var finalRootPrefix = chain.RootPrefix;

        return WriteNewFileAtomicallyInsideOpenDirHandle(
            dirHandle,
            finalRootPrefix,
            chain.RootEntry.ObjectIdentity.VolumeSerialNumber,
            () => chain.VerifyChainUnchanged(out _),
            candidateFileNames,
            tempFileName,
            content,
            out savedFileName,
            out renamedDueToCollision,
            out conflictDetected,
            out securityRejected,
            out failureReason);
    }

    /// <summary>
    /// Writes a new file atomically inside a user-selected explicit directory (which may sit beneath a
    /// redirected ancestor such as OneDrive). Strictly rejects the explicit directory itself if it is a
    /// ReparsePoint/Junction/Symlink, and performs temp creation, flush, collision checks, ReplaceIfExists=0
    /// rename, and post-rename FileId verification strictly relative to the open directory handle.
    /// </summary>
    public static bool TryWriteNewFileAtomicallyInExplicitDirectory(
        string explicitDirectory,
        IEnumerable<string> candidateFileNames,
        string tempFileName,
        byte[] content,
        out string? savedFileName,
        out bool renamedDueToCollision,
        out bool conflictDetected,
        out bool securityRejected,
        out string? failureReason)
    {
        savedFileName = null;
        renamedDueToCollision = false;
        conflictDetected = false;
        securityRejected = false;
        failureReason = null;

        if (string.IsNullOrWhiteSpace(explicitDirectory))
        {
            failureReason = "Invalid explicit fallback directory.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(tempFileName) || tempFileName.IndexOfAny(['\\', '/']) >= 0)
        {
            failureReason = "Invalid temporary file name.";
            return false;
        }

        string fullDir;
        try
        {
            fullDir = Path.GetFullPath(explicitDirectory);
            if (!Directory.Exists(fullDir) && !PathExistsIncludingReparsePoint(fullDir))
                Directory.CreateDirectory(fullDir);
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }

        // Open explicit directory WITHOUT following reparse points and disallowing concurrent delete/rename.
        using var dirHandle = CreateFileW(
            fullDir,
            0x00000001u | 0x00000002u | 0x00000004u | 0x00000080u | 0x00100000u, // LIST | ADD_FILE | ADD_SUBDIR | READ_ATTR | SYNC
            0x00000001u | 0x00000002u, // FILE_SHARE_READ | FILE_SHARE_WRITE (NO FILE_SHARE_DELETE)
            IntPtr.Zero,
            3, // OPEN_EXISTING
            0x02000000u | 0x00200000u, // FILE_FLAG_BACKUP_SEMANTICS | FILE_FLAG_OPEN_REPARSE_POINT
            IntPtr.Zero);

        if (dirHandle.IsInvalid)
        {
            int win32 = Marshal.GetLastWin32Error();
            failureReason = $"Cannot safely open fallback directory (Win32={win32}).";
            return false;
        }
        if (IsHandleReparsePoint(dirHandle))
        {
            securityRejected = true;
            failureReason = "Fallback directory is a ReparsePoint/Junction/Symlink.";
            return false;
        }

        var finalDir = TryGetFinalPath(dirHandle);
        if (finalDir is null || !TryGetFileIdInfo(dirHandle, out var dirIdentity))
        {
            securityRejected = true;
            failureReason = "Cannot resolve fallback directory identity.";
            return false;
        }
        var dirPrefix = finalDir.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

        return WriteNewFileAtomicallyInsideOpenDirHandle(
            dirHandle,
            dirPrefix,
            dirIdentity.VolumeSerialNumber,
            () => !IsHandleReparsePoint(dirHandle) &&
                  TryGetFileIdInfo(dirHandle, out var curId) &&
                  curId.Equals(dirIdentity),
            candidateFileNames,
            tempFileName,
            content,
            out savedFileName,
            out renamedDueToCollision,
            out conflictDetected,
            out securityRejected,
            out failureReason);
    }

    private static bool WriteNewFileAtomicallyInsideOpenDirHandle(
        SafeFileHandle dirHandle,
        string allowedFinalPrefix,
        ulong expectedVolumeSerial,
        Func<bool> verifyDirUnchanged,
        IEnumerable<string> candidateFileNames,
        string tempFileName,
        byte[] content,
        out string? savedFileName,
        out bool renamedDueToCollision,
        out bool conflictDetected,
        out bool securityRejected,
        out string? failureReason)
    {
        savedFileName = null;
        renamedDueToCollision = false;
        conflictDetected = false;
        securityRejected = false;
        failureReason = null;

        // Create temp file strictly relative to dirHandle with FILE_CREATE & keep handle OPEN
        using var tmpHandle = OpenOrCreateRelativeNt(
            dirHandle,
            tempFileName,
            desiredAccess: 0x40000000 | 0x80000000 | 0x00010000 | 0x00000080 | 0x00100000,
            shareAccess: 0,
            fileAttributes: 0x80,
            createDisposition: 2, // FILE_CREATE
            createOptions: 0x00000040 | 0x00200000 | 0x00000020,
            out int tmpNtStatus);

        if (tmpHandle is null || tmpHandle.IsInvalid)
        {
            failureReason = $"Cannot safely create temp report file (NTSTATUS=0x{tmpNtStatus:X8}).";
            return false;
        }

        try
        {
            if (IsHandleReparsePoint(tmpHandle))
            {
                securityRejected = true;
                failureReason = "Temp report handle is a ReparsePoint.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }
            if (!TryGetFileIdInfo(tmpHandle, out var tmpIdentity) ||
                tmpIdentity.VolumeSerialNumber != expectedVolumeSerial)
            {
                securityRejected = true;
                failureReason = "Temp report file volume identity mismatch.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }
            var finalTmp = TryGetFinalPath(tmpHandle);
            if (finalTmp is null || !finalTmp.StartsWith(allowedFinalPrefix, StringComparison.OrdinalIgnoreCase))
            {
                securityRejected = true;
                failureReason = "Temp report file final path escapes allowed directory.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }

            RandomAccess.Write(tmpHandle, content.AsSpan(), 0);
            if (!FlushFileBuffers(tmpHandle))
            {
                int flushWin32 = Marshal.GetLastWin32Error();
                bool cleaned = TryMarkDeleteOnClose(tmpHandle);
                failureReason = cleaned
                    ? $"FlushFileBuffers failed (Win32={flushWin32}); report rename aborted and temp file removed."
                    : $"FlushFileBuffers failed (Win32={flushWin32}); temp cleanup also failed.";
                return false;
            }

            if (!verifyDirUnchanged())
            {
                securityRejected = true;
                failureReason = "Directory chain changed during report write.";
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }

            int attemptIdx = 0;
            foreach (var candidateName in candidateFileNames)
            {
                if (string.IsNullOrWhiteSpace(candidateName) || candidateName.IndexOfAny(['\\', '/']) >= 0)
                {
                    attemptIdx++;
                    continue;
                }

                // Check existing entry strictly via handle-relative no-follow open
                using (var existingTarget = OpenOrCreateRelativeNt(
                    dirHandle,
                    candidateName,
                    desiredAccess: 0x00000080 | 0x00100000,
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
                            securityRejected = true;
                            failureReason = $"Existing report candidate '{candidateName}' is a ReparsePoint/Symlink.";
                            TryMarkDeleteOnClose(tmpHandle);
                            return false;
                        }
                        attemptIdx++;
                        continue;
                    }
                }

                // Atomic handle-bound rename with ReplaceIfExists = FALSE (kernel never overwrites)
                if (TryRenameOpenHandleInDirectory(tmpHandle, dirHandle, candidateName, out int renameNtStatus, replaceIfExists: false))
                {
                    if (!verifyDirUnchanged())
                    {
                        securityRejected = true;
                        failureReason = "Directory chain changed after report rename.";
                        return false;
                    }

                    using var postTarget = OpenOrCreateRelativeNt(
                        dirHandle,
                        candidateName,
                        desiredAccess: 0x00000080 | 0x00100000,
                        shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                        fileAttributes: 0x80,
                        createDisposition: 1,
                        createOptions: 0x00000040 | 0x00200000,
                        out int postNtStatus);

                    if (postTarget is null || postTarget.IsInvalid || IsHandleReparsePoint(postTarget) ||
                        !TryGetFileIdInfo(postTarget, out var postId) || !postId.Equals(tmpIdentity))
                    {
                        securityRejected = true;
                        failureReason = $"Post-rename report verification failed (NTSTATUS=0x{postNtStatus:X8}).";
                        return false;
                    }
                    var postFinal = TryGetFinalPath(postTarget);
                    if (postFinal is null || !postFinal.StartsWith(allowedFinalPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        securityRejected = true;
                        failureReason = "Post-rename report final path escapes allowed directory.";
                        return false;
                    }

                    savedFileName = candidateName;
                    renamedDueToCollision = attemptIdx > 0;
                    return true;
                }

                // STATUS_OBJECT_NAME_COLLISION (0xC0000035): concurrent writer claimed candidateName; retry with next name
                if (renameNtStatus == unchecked((int)0xC0000035))
                {
                    attemptIdx++;
                    continue;
                }

                bool cleaned = TryMarkDeleteOnClose(tmpHandle);
                failureReason = cleaned
                    ? $"Handle-bound NtSetInformationFile(FileRenameInformation, ReplaceIfExists=0) failed (NTSTATUS=0x{renameNtStatus:X8})."
                    : $"NtSetInformationFile failed (NTSTATUS=0x{renameNtStatus:X8}); temp cleanup also failed.";
                return false;
            }

            conflictDetected = true;
            TryMarkDeleteOnClose(tmpHandle);
            failureReason = "Target report filename collision could not be resolved without overwriting.";
            return false;
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            TryMarkDeleteOnClose(tmpHandle);
            return false;
        }
    }

    public static bool TryWriteAllBytesAtomicallyInsideRoot(
        string rootDir,
        string relativeTargetPath,
        string relativeTempPath,
        byte[] content,
        out string? failureReason) =>
        TryWriteAllBytesAtomicallyInsideRootCore(rootDir, relativeTargetPath, relativeTempPath, content, out failureReason);

    internal static bool TryWriteAllBytesAtomicallyInsideRootCore(
        string rootDir,
        string relativeTargetPath,
        string relativeTempPath,
        byte[] content,
        out string? failureReason,
        Action? afterChainOpenedBarrier = null,
        Action? duringWriteBeforeFlushBarrier = null,
        Func<SafeFileHandle, bool>? flushBuffersOverride = null)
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

        // Hold the full ancestor -> PortableRoot -> target directory handle chain across the entire operation
        using var chain = OpenSafeDirectoryChainInsideRoot(rootDir, targetParentRel, createMissingInsideRoot: true, out failureReason);
        if (chain is null)
        {
            failureReason ??= "Target parent directory chain is invalid or unsafe.";
            return false;
        }

        afterChainOpenedBarrier?.Invoke();

        if (!chain.VerifyChainUnchanged(out failureReason))
            return false;

        var dirHandle = chain.TargetHandle;
        var finalRootPrefix = chain.RootPrefix;

        // If target already exists in dirHandle, verify via dirHandle-relative open
        using (var existingTarget = OpenOrCreateRelativeNt(
            dirHandle,
            targetName,
            desiredAccess: 0x00000080 | 0x00100000,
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

        // Create temp file strictly relative to dirHandle with FILE_CREATE & keep handle OPEN
        using var tmpHandle = OpenOrCreateRelativeNt(
            dirHandle,
            tempName,
            desiredAccess: 0x40000000 | 0x80000000 | 0x00010000 | 0x00000080 | 0x00100000,
            shareAccess: 0,
            fileAttributes: 0x80,
            createDisposition: 2, // FILE_CREATE
            createOptions: 0x00000040 | 0x00200000 | 0x00000020,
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
            if (!TryGetFileIdInfo(tmpHandle, out var tmpIdentity) ||
                tmpIdentity.VolumeSerialNumber != chain.RootEntry.ObjectIdentity.VolumeSerialNumber)
            {
                failureReason = "Temp file volume identity mismatch.";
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

            RandomAccess.Write(tmpHandle, content.AsSpan(), 0);
            duringWriteBeforeFlushBarrier?.Invoke();

            var flushFn = flushBuffersOverride ?? FlushFileBuffers;
            if (!flushFn(tmpHandle))
            {
                int flushWin32 = Marshal.GetLastWin32Error();
                bool cleaned = TryMarkDeleteOnClose(tmpHandle);
                int cleanupWin32 = cleaned ? 0 : Marshal.GetLastWin32Error();
                failureReason = cleaned
                    ? $"FlushFileBuffers failed (Win32={flushWin32}); rename aborted and temp file marked for deletion."
                    : $"FlushFileBuffers failed (Win32={flushWin32}); temp cleanup also failed (Win32={cleanupWin32}).";
                return false;
            }

            if (!chain.VerifyChainUnchanged(out failureReason))
            {
                TryMarkDeleteOnClose(tmpHandle);
                return false;
            }

            using (var targetRecheck = OpenOrCreateRelativeNt(
                dirHandle,
                targetName,
                desiredAccess: 0x00000080 | 0x00100000,
                shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                fileAttributes: 0x80,
                createDisposition: 1,
                createOptions: 0x00000040 | 0x00200000,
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

            if (!TryRenameOpenHandleInDirectory(tmpHandle, dirHandle, targetName, out int renameNtStatus))
            {
                bool cleaned = TryMarkDeleteOnClose(tmpHandle);
                int cleanupWin32 = cleaned ? 0 : Marshal.GetLastWin32Error();
                failureReason = cleaned
                    ? $"Handle-bound NtSetInformationFile(FileRenameInformation) failed (NTSTATUS=0x{renameNtStatus:X8})."
                    : $"NtSetInformationFile failed (NTSTATUS=0x{renameNtStatus:X8}); temp cleanup failed (Win32={cleanupWin32}).";
                return false;
            }

            // R5-03.5: Post-replace verification of directory chain and final target object
            if (!chain.VerifyChainUnchanged(out failureReason))
                return false;

            using var postTarget = OpenOrCreateRelativeNt(
                dirHandle,
                targetName,
                desiredAccess: 0x00000080 | 0x00100000,
                shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                fileAttributes: 0x80,
                createDisposition: 1,
                createOptions: 0x00000040 | 0x00200000,
                out int postNtStatus);

            if (postTarget is null || postTarget.IsInvalid || IsHandleReparsePoint(postTarget))
            {
                failureReason = $"Post-replace target verification failed (NTSTATUS=0x{postNtStatus:X8}).";
                return false;
            }
            if (!TryGetFileIdInfo(postTarget, out var postId) || !postId.Equals(tmpIdentity))
            {
                failureReason = "Post-replace target object identity mismatch.";
                return false;
            }
            var postFinal = TryGetFinalPath(postTarget);
            if (postFinal is null || !postFinal.StartsWith(finalRootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                failureReason = "Post-replace target final path escapes PortableRoot.";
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

    public static bool TryReadAllBytesInsideRoot(string rootDir, string relativePath, out byte[] bytes, out string? failureReason) =>
        TryReadAllBytesInsideRootCore(rootDir, relativePath, out bytes, out _, out failureReason);

    public static bool TryReadAllBytesInsideRoot(string rootDir, string relativePath, long maxBytes, out byte[] bytes, out string? failureReason) =>
        TryReadAllBytesInsideRootCore(rootDir, relativePath, out bytes, out _, out failureReason, duringReadBarrier: null, maxBytes: maxBytes);

    internal static bool TryReadAllBytesInsideRootCore(
        string rootDir,
        string relativePath,
        out byte[] bytes,
        out string? failureReason,
        Action? duringReadBarrier = null) =>
        TryReadAllBytesInsideRootCore(rootDir, relativePath, out bytes, out _, out failureReason, duringReadBarrier, maxBytes: -1);

    internal static bool TryReadAllBytesInsideRootCore(
        string rootDir,
        string relativePath,
        out byte[] bytes,
        out HistoryLoadStatus status,
        out string? failureReason,
        Action? duringReadBarrier = null,
        long maxBytes = -1)
    {
        bytes = Array.Empty<byte>();
        status = HistoryLoadStatus.Success;
        failureReason = null;

        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
        {
            status = HistoryLoadStatus.SecurityRejected;
            failureReason = "Invalid root or relative file path.";
            return false;
        }

        if (relativePath.Contains(':'))
        {
            status = HistoryLoadStatus.SecurityRejected;
            failureReason = "Alternate data streams / drive designators (':') are rejected.";
            return false;
        }

        var rawSegs = relativePath.Replace('/', '\\').Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (rawSegs.Length > 0 && rawSegs.Any(static s =>
            {
                var tr = s.TrimEnd('.', ' ');
                return string.IsNullOrEmpty(tr) || !string.Equals(s, tr, StringComparison.Ordinal) || tr is "." or "..";
            }))
        {
            status = HistoryLoadStatus.SecurityRejected;
            failureReason = "Invalid trailing dot/space or traversal segment in relative path.";
            return false;
        }

        if (rawSegs.Length > 0 && rawSegs[0].Contains('~') &&
            (rawSegs[0].StartsWith("WDI_CO", StringComparison.OrdinalIgnoreCase) ||
             rawSegs[0].StartsWith("WDI_HI", StringComparison.OrdinalIgnoreCase) ||
             rawSegs[0].StartsWith(".WDI_", StringComparison.OrdinalIgnoreCase)))
        {
            status = HistoryLoadStatus.SecurityRejected;
            failureReason = "Windows 8.3 short-name alias targeting reserved directory is rejected.";
            return false;
        }

        try
        {
            var parentRel = Path.GetDirectoryName(relativePath);
            var fileName = Path.GetFileName(relativePath);
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Contains(':'))
            {
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = "Invalid file name.";
                return false;
            }

            using var chain = OpenSafeDirectoryChainInsideRootCore(rootDir, string.IsNullOrWhiteSpace(parentRel) ? null : parentRel, createMissingInsideRoot: false, out status, out _, out failureReason);
            if (chain is null)
                return false;

            using var handle = OpenOrCreateRelativeNt(
                chain.TargetHandle,
                fileName,
                desiredAccess: 0x80000000 | 0x00000080 | 0x00100000, // GENERIC_READ | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                shareAccess: 0x00000001 | 0x00000002 | 0x00000004,
                fileAttributes: 0x80,
                createDisposition: 1, // FILE_OPEN
                createOptions: 0x00000040 | 0x00200000 | 0x00000020, // FILE_NON_DIRECTORY_FILE | FILE_OPEN_REPARSE_POINT | FILE_SYNCHRONOUS_IO_NONALERT
                out int ntStatus);

            if (handle is null || handle.IsInvalid)
            {
                status = ntStatus == unchecked((int)0xC0000034) ? HistoryLoadStatus.NotFound : ClassifyNtStatus(ntStatus, isDeleteLockOperation: false);
                failureReason = $"File not found or access denied (NTSTATUS=0x{ntStatus:X8}).";
                return false;
            }
            if (IsHandleReparsePoint(handle))
            {
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = "Target is a reparse point / symlink.";
                return false;
            }
            var finalFile = TryGetFinalPath(handle);
            if (finalFile is null || !finalFile.StartsWith(chain.RootPrefix, StringComparison.OrdinalIgnoreCase))
            {
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = "Resolved final path escapes allowed root.";
                return false;
            }

            using var fs = new FileStream(handle, FileAccess.Read, bufferSize: 4096, isAsync: false);
            if (maxBytes >= 0 && fs.Length > maxBytes)
            {
                status = HistoryLoadStatus.SecurityRejected;
                failureReason = $"File size ({fs.Length} bytes) exceeds maximum allowed limit ({maxBytes} bytes).";
                return false;
            }
            using var ms = new MemoryStream();
            duringReadBarrier?.Invoke();
            if (maxBytes >= 0)
            {
                var buffer = new byte[4096];
                long total = 0;
                int read;
                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    total += read;
                    if (total > maxBytes)
                    {
                        status = HistoryLoadStatus.SecurityRejected;
                        failureReason = $"File read exceeded maximum allowed limit ({maxBytes} bytes).";
                        return false;
                    }
                    ms.Write(buffer, 0, read);
                }
            }
            else
            {
                fs.CopyTo(ms);
            }

            if (!chain.VerifyChainUnchanged(out failureReason))
            {
                status = HistoryLoadStatus.SecurityRejected;
                return false;
            }

            bytes = ms.ToArray();
            return true;
        }
        catch (UnauthorizedAccessException ex)
        {
            status = HistoryLoadStatus.PermissionDenied;
            failureReason = ex.Message;
            return false;
        }
        catch (Exception ex)
        {
            status = HistoryLoadStatus.IoFailure;
            failureReason = ex.Message;
            return false;
        }
    }

    public static bool TryDeleteFileInsideRoot(string rootDir, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(rootDir) || string.IsNullOrWhiteSpace(relativePath) || Path.IsPathRooted(relativePath))
            return false;

        try
        {
            var parentRel = Path.GetDirectoryName(relativePath);
            var fileName = Path.GetFileName(relativePath);
            if (string.IsNullOrWhiteSpace(fileName))
                return false;

            using var chain = OpenSafeDirectoryChainInsideRoot(rootDir, string.IsNullOrWhiteSpace(parentRel) ? null : parentRel, createMissingInsideRoot: false, out _);
            if (chain is null)
                return false;

            using var handle = OpenOrCreateRelativeNt(
                chain.TargetHandle,
                fileName,
                desiredAccess: 0x00010000 | 0x00000080 | 0x00100000, // DELETE | FILE_READ_ATTRIBUTES | SYNCHRONIZE
                shareAccess: 0, // exclusive
                fileAttributes: 0x80,
                createDisposition: 1, // FILE_OPEN
                createOptions: 0x00000040 | 0x00200000 | 0x00000020,
                out _);

            if (handle is null || handle.IsInvalid) return false;
            if (IsHandleReparsePoint(handle)) return false;

            var finalFile = TryGetFinalPath(handle);
            if (finalFile is null || !finalFile.StartsWith(chain.RootPrefix, StringComparison.OrdinalIgnoreCase))
                return false;

            if (!chain.VerifyChainUnchanged(out _))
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

    internal static HistoryLoadStatus ClassifyNtStatus(int ntStatus, bool isDeleteLockOperation)
    {
        return ntStatus switch
        {
            unchecked((int)0xC0000034) or unchecked((int)0xC000003A) => HistoryLoadStatus.NotFound, // STATUS_OBJECT_NAME_NOT_FOUND / STATUS_OBJECT_PATH_NOT_FOUND
            unchecked((int)0xC0000022) => HistoryLoadStatus.PermissionDenied, // STATUS_ACCESS_DENIED
            unchecked((int)0xC0000043) => isDeleteLockOperation ? HistoryLoadStatus.SecurityRejected : HistoryLoadStatus.IoFailure, // STATUS_SHARING_VIOLATION
            _ => HistoryLoadStatus.IoFailure
        };
    }

    private static bool EnumerateDirectoryEntriesNt(
        SafeFileHandle dirHandle,
        out List<NtDirEntry> entries,
        out HistoryLoadStatus status,
        out string? failureReason)
    {
        entries = new List<NtDirEntry>();
        status = HistoryLoadStatus.Success;
        failureReason = null;

        const uint bufferSize = 65536;
        IntPtr buffer = Marshal.AllocHGlobal((int)bufferSize);
        bool restartScan = true;
        try
        {
            while (true)
            {
                int ntStatus = NtQueryDirectoryFile(
                    dirHandle,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    out IO_STATUS_BLOCK ioStatus,
                    buffer,
                    bufferSize,
                    37 /* FileIdBothDirectoryInformation */,
                    ReturnSingleEntry: false,
                    IntPtr.Zero,
                    restartScan);
                restartScan = false;

                if (ntStatus == unchecked((int)0x80000006)) // STATUS_NO_MORE_FILES
                    break;

                if (ntStatus < 0)
                {
                    status = ClassifyNtStatus(ntStatus, isDeleteLockOperation: false);
                    failureReason = $"NtQueryDirectoryFile failed (NTSTATUS=0x{ntStatus:X8}).";
                    return false;
                }

                int offset = 0;
                while (true)
                {
                    IntPtr entryPtr = IntPtr.Add(buffer, offset);
                    uint nextOffset = (uint)Marshal.ReadInt32(entryPtr, 0);
                    long lastWriteTime = Marshal.ReadInt64(entryPtr, 24);
                    uint fileAttributes = (uint)Marshal.ReadInt32(entryPtr, 56);
                    int nameByteLen = Marshal.ReadInt32(entryPtr, 60);
                    long fileId = Marshal.ReadInt64(entryPtr, 96);

                    if (nameByteLen > 0)
                    {
                        string name = Marshal.PtrToStringUni(IntPtr.Add(entryPtr, 104), nameByteLen / 2);
                        if (name is not "." and not "..")
                        {
                            entries.Add(new NtDirEntry(name, fileAttributes, lastWriteTime, fileId));
                        }
                    }

                    if (nextOffset == 0)
                        break;
                    offset += (int)nextOffset;
                }
            }

            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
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
        out int win32Error,
        bool replaceIfExists = true)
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

            Marshal.WriteByte(buffer, 0, replaceIfExists ? (byte)1 : (byte)0);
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

    private static bool TryGetFileIdInfo(SafeFileHandle handle, out FILE_ID_INFO info)
    {
        return GetFileInformationByHandleExId(handle, 18 /* FileIdInfo */, out info, (uint)Marshal.SizeOf<FILE_ID_INFO>());
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct FILE_ID_INFO : IEquatable<FILE_ID_INFO>
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;

        public bool Equals(FILE_ID_INFO other) =>
            VolumeSerialNumber == other.VolumeSerialNumber &&
            FileIdLow == other.FileIdLow &&
            FileIdHigh == other.FileIdHigh;

        public override string ToString() => $"Vol=0x{VolumeSerialNumber:X16},Id=0x{FileIdHigh:X16}{FileIdLow:X16}";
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

    [DllImport("kernel32.dll", EntryPoint = "GetFileInformationByHandleEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetFileInformationByHandleExId(
        SafeFileHandle hFile, int FileInformationClass, out FILE_ID_INFO lpFileInformation, uint dwBufferSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetFileInformationByHandle(
        SafeFileHandle hFile, int FileInformationClass, ref FILE_DISPOSITION_INFO lpFileInformation, uint dwBufferSize);

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_DIRECTORY_INFORMATION
    {
        public uint NextEntryOffset;
        public uint FileIndex;
        public long CreationTime;
        public long LastAccessTime;
        public long LastWriteTime;
        public long ChangeTime;
        public long EndOfFile;
        public long AllocationSize;
        public uint FileAttributes;
        public uint FileNameLength;
    }

    [DllImport("ntdll.dll")]
    private static extern int NtQueryDirectoryFile(
        SafeFileHandle FileHandle,
        IntPtr Event,
        IntPtr ApcRoutine,
        IntPtr ApcContext,
        out IO_STATUS_BLOCK IoStatusBlock,
        IntPtr FileInformation,
        uint Length,
        int FileInformationClass,
        [MarshalAs(UnmanagedType.U1)] bool ReturnSingleEntry,
        IntPtr FileName,
        [MarshalAs(UnmanagedType.U1)] bool RestartScan);

    [DllImport("ntdll.dll")]
    private static extern int NtSetInformationFile(
        SafeFileHandle FileHandle,
        out IO_STATUS_BLOCK IoStatusBlock,
        IntPtr FileInformation,
        uint Length,
        int FileInformationClass);
}
