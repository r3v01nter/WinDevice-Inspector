using System.ComponentModel;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Persistence;

public sealed class PortableReportStore : IPortableReportStore
{
    public const long MinimumRequiredFreeBytes = 20L * 1024L * 1024L;
    private const int MaxCollisionAttempts = 32;

    public PortablePathInfo ResolvePortablePaths(string[] commandLineArgs, string? processPath, string? baseDirectory)
    {
        string? root = null;
        string source = "AppContext.BaseDirectory";

        for (int i = 0; i < commandLineArgs.Length - 1; i++)
        {
            if (string.Equals(commandLineArgs[i], "--portable-root", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(commandLineArgs[i + 1]))
            {
                root = commandLineArgs[i + 1].Trim();
                source = "CommandLine:--portable-root";
                break;
            }
        }

        if (string.IsNullOrWhiteSpace(root) && !string.IsNullOrWhiteSpace(processPath))
        {
            root = Path.GetDirectoryName(processPath);
            source = "Environment.ProcessPath";
        }

        if (string.IsNullOrWhiteSpace(root))
        {
            root = string.IsNullOrWhiteSpace(baseDirectory) ? AppContext.BaseDirectory : baseDirectory;
            source = "AppContext.BaseDirectory";
        }

        // Guard against accidental System32 fallback after UAC
        var systemDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
        if (!string.IsNullOrWhiteSpace(systemDir) &&
            root.TrimEnd(Path.DirectorySeparatorChar).Equals(systemDir.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
        {
            root = Path.GetDirectoryName(processPath) ?? AppContext.BaseDirectory;
            source = "System32GuardFallback";
        }

        var reportsDir = Path.Combine(root, "Reports");
        return new PortablePathInfo
        {
            PortableRoot = root,
            ReportsDirectory = reportsDir,
            SourceDescription = source
        };
    }

    public async Task<ReportSaveResult> SaveReportAsync(
        PortablePathInfo paths,
        string fileName,
        byte[] contentBytes,
        Func<string, string, Task<string?>> fallbackPathPrompt,
        CancellationToken cancellationToken)
    {
        var primaryAttempt = await TryWriteAtomicallyNoOverwriteAsync(
            paths.PortableRoot,
            paths.ReportsDirectory,
            fileName,
            contentBytes,
            enforcePortableRootChain: true,
            cancellationToken).ConfigureAwait(false);
        if (primaryAttempt.Succeeded)
            return primaryAttempt;

        // Primary USB Reports write failed (read-only / write-protected / disk full / access denied / ReparsePoint / conflict) -> NEVER discard collected data!
        var altPath = await fallbackPathPrompt(primaryAttempt.FailureReason ?? "Write failed", fileName).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(altPath))
            return primaryAttempt;

        var altDir = Path.GetDirectoryName(altPath) ?? paths.PortableRoot;
        var altName = Path.GetFileName(altPath);
        var fallbackAttempt = await TryWriteAtomicallyNoOverwriteAsync(
            altDir,
            altDir,
            altName,
            contentBytes,
            enforcePortableRootChain: false,
            cancellationToken).ConfigureAwait(false);
        return fallbackAttempt with { UsedFallbackLocation = fallbackAttempt.Succeeded };
    }

    private static IEnumerable<string> BuildCollisionCandidates(string fileName, string baseName, string ext)
    {
        for (int attempt = 0; attempt < MaxCollisionAttempts; attempt++)
        {
            yield return attempt == 0
                ? fileName
                : attempt <= 16
                    ? $"{baseName}_{attempt:D2}{ext}"
                    : $"{baseName}_{Guid.NewGuid():N}"[..Math.Min(baseName.Length + 7, 120)] + ext;
        }
    }

    private static bool TryComputeRelativeDirectory(string portableRoot, string targetDirectory, out string relativeDir)
    {
        relativeDir = string.Empty;
        try
        {
            var fullRoot = Path.GetFullPath(portableRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var fullTarget = Path.GetFullPath(targetDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (string.Equals(fullTarget, fullRoot, StringComparison.OrdinalIgnoreCase))
                return true;
            if (!fullTarget.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return false;
            relativeDir = Path.GetRelativePath(fullRoot, fullTarget);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<ReportSaveResult> TryWriteAtomicallyNoOverwriteAsync(
        string portableRoot,
        string directory,
        string fileName,
        byte[] contentBytes,
        bool enforcePortableRootChain,
        CancellationToken cancellationToken)
    {
        string? tempPath = null;
        bool moved = false;

        try
        {
            cancellationToken.ThrowIfCancellationRequested();

            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            var tempName = $".{baseName}.{Guid.NewGuid():N}.tmp";

            // Primary portable writes strictly reuse LocalScanHistoryStore's NT handle-relative chain:
            // locks every directory segment without FILE_SHARE_DELETE, rejects ReparsePoints/Junctions/Symlinks,
            // writes & flushes temp file inside the verified directory handle, and renames with ReplaceIfExists = 0.
            if (enforcePortableRootChain)
            {
                if (!TryComputeRelativeDirectory(portableRoot, directory, out var relDir))
                {
                    return new ReportSaveResult
                    {
                        Succeeded = false,
                        UsedFallbackLocation = false,
                        FailureReason = $"Blocked: report output directory escapes PortableRoot ({directory}).",
                        OriginalRequestedFileName = fileName
                    };
                }

                var spaceRoot = Path.GetPathRoot(Path.GetFullPath(portableRoot));
                if (!string.IsNullOrWhiteSpace(spaceRoot))
                {
                    var drive = new DriveInfo(spaceRoot);
                    if (drive.IsReady && drive.AvailableFreeSpace < Math.Max(MinimumRequiredFreeBytes, contentBytes.LongLength + 1024L * 1024L))
                    {
                        return new ReportSaveResult
                        {
                            Succeeded = false,
                            UsedFallbackLocation = false,
                            FailureReason = $"Insufficient free space on {spaceRoot}: available {drive.AvailableFreeSpace} bytes.",
                            OriginalRequestedFileName = fileName
                        };
                    }
                }

                string? savedName = null;
                bool renamed = false;
                bool conflict = false;
                bool secRejected = false;
                string? failReason = null;

                bool ok = await Task.Run(() =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    return LocalScanHistoryStore.TryWriteNewFileAtomicallyWithCollisionRetryInsideRoot(
                        portableRoot,
                        relDir,
                        BuildCollisionCandidates(fileName, baseName, ext),
                        tempName,
                        contentBytes,
                        out savedName,
                        out renamed,
                        out conflict,
                        out secRejected,
                        out failReason);
                }, cancellationToken).ConfigureAwait(false);

                if (ok && !string.IsNullOrWhiteSpace(savedName))
                {
                    return new ReportSaveResult
                    {
                        Succeeded = true,
                        UsedFallbackLocation = false,
                        SavedFilePath = Path.Combine(directory, savedName),
                        RenamedDueToCollision = renamed,
                        ConflictDetected = false,
                        OriginalRequestedFileName = fileName
                    };
                }

                return new ReportSaveResult
                {
                    Succeeded = false,
                    UsedFallbackLocation = false,
                    ConflictDetected = conflict,
                    FailureReason = secRejected
                        ? $"Blocked (SecurityRejected): {failReason}"
                        : failReason ?? "Handle-relative atomic report save failed.",
                    OriginalRequestedFileName = fileName
                };
            }

            Directory.CreateDirectory(directory);

            var rootPath = Path.GetPathRoot(directory);
            if (!string.IsNullOrWhiteSpace(rootPath))
            {
                var drive = new DriveInfo(rootPath);
                if (drive.IsReady && drive.AvailableFreeSpace < Math.Max(MinimumRequiredFreeBytes, contentBytes.LongLength + 1024L * 1024L))
                {
                    return new ReportSaveResult
                    {
                        Succeeded = false,
                        UsedFallbackLocation = false,
                        FailureReason = $"Insufficient free space on {rootPath}: available {drive.AvailableFreeSpace} bytes.",
                        OriginalRequestedFileName = fileName
                    };
                }
            }

            tempPath = Path.Combine(directory, tempName);

            await using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, bufferSize: 81920, useAsync: true))
            {
                await fs.WriteAsync(contentBytes, cancellationToken).ConfigureAwait(false);
                await fs.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            int attempt = 0;
            foreach (var candidateName in BuildCollisionCandidates(fileName, baseName, ext))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var candidatePath = Path.Combine(directory, candidateName);
                if (File.Exists(candidatePath) || Directory.Exists(candidatePath))
                {
                    if (File.Exists(candidatePath) && (File.GetAttributes(candidatePath) & FileAttributes.ReparsePoint) != 0)
                    {
                        return new ReportSaveResult
                        {
                            Succeeded = false,
                            UsedFallbackLocation = false,
                            OriginalRequestedFileName = fileName,
                            FailureReason = $"Blocked: fallback target '{candidateName}' is a ReparsePoint/Symlink."
                        };
                    }
                    attempt++;
                    continue;
                }

                try
                {
                    // NEVER silently overwrite an existing report.
                    File.Move(tempPath, candidatePath, overwrite: false);
                    moved = true;

                    return new ReportSaveResult
                    {
                        Succeeded = true,
                        UsedFallbackLocation = false,
                        SavedFilePath = candidatePath,
                        RenamedDueToCollision = attempt > 0,
                        ConflictDetected = false,
                        OriginalRequestedFileName = fileName
                    };
                }
                catch (IOException) when (File.Exists(candidatePath))
                {
                    attempt++;
                    continue;
                }
            }

            return new ReportSaveResult
            {
                Succeeded = false,
                UsedFallbackLocation = false,
                ConflictDetected = true,
                OriginalRequestedFileName = fileName,
                FailureReason = $"Target report filename collision could not be resolved without overwriting after {MaxCollisionAttempts} attempts: {fileName}"
            };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or Win32Exception)
        {
            var nativeCode = ex is Win32Exception w32 ? w32.NativeErrorCode : (ex.HResult & 0xFFFF);
            return new ReportSaveResult
            {
                Succeeded = false,
                UsedFallbackLocation = false,
                FailureReason = $"{ex.GetType().Name}: {ex.Message}",
                NativeErrorCode = nativeCode,
                OriginalRequestedFileName = fileName
            };
        }
        finally
        {
            if (!moved && !string.IsNullOrWhiteSpace(tempPath))
            {
                TryDeleteTempFile(tempPath);
            }
        }
    }

    private static void TryDeleteTempFile(string tempPath)
    {
        try
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
        catch
        {
            // Best-effort cleanup of residual temporary file; never mask original save error.
        }
    }
}
