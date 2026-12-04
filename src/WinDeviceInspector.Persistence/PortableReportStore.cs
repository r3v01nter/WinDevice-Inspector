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
        var primaryAttempt = await TryWriteAtomicallyNoOverwriteAsync(paths.ReportsDirectory, fileName, contentBytes, cancellationToken).ConfigureAwait(false);
        if (primaryAttempt.Succeeded)
            return primaryAttempt;

        // Primary USB Reports write failed (read-only / write-protected / disk full / access denied / unresolvable conflict) -> NEVER discard collected data!
        var altPath = await fallbackPathPrompt(primaryAttempt.FailureReason ?? "Write failed", fileName).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(altPath))
            return primaryAttempt;

        var altDir = Path.GetDirectoryName(altPath) ?? paths.PortableRoot;
        var altName = Path.GetFileName(altPath);
        var fallbackAttempt = await TryWriteAtomicallyNoOverwriteAsync(altDir, altName, contentBytes, cancellationToken).ConfigureAwait(false);
        return fallbackAttempt with { UsedFallbackLocation = fallbackAttempt.Succeeded };
    }

    private static async Task<ReportSaveResult> TryWriteAtomicallyNoOverwriteAsync(
        string directory,
        string fileName,
        byte[] contentBytes,
        CancellationToken cancellationToken)
    {
        string? tempPath = null;
        bool moved = false;

        try
        {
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

            var baseName = Path.GetFileNameWithoutExtension(fileName);
            var ext = Path.GetExtension(fileName);
            tempPath = Path.Combine(directory, $".{baseName}.{Guid.NewGuid():N}.tmp");

            await File.WriteAllBytesAsync(tempPath, contentBytes, cancellationToken).ConfigureAwait(false);

            for (int attempt = 0; attempt < MaxCollisionAttempts; attempt++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string candidateName;
                if (attempt == 0)
                {
                    candidateName = fileName;
                }
                else if (attempt <= 16)
                {
                    candidateName = $"{baseName}_{attempt:D2}{ext}";
                }
                else
                {
                    var shortGuid = Guid.NewGuid().ToString("N")[..8];
                    var maxBaseLen = Math.Max(1, 120 - shortGuid.Length - 1 - ext.Length);
                    var trimmedBase = baseName.Length > maxBaseLen ? baseName[..maxBaseLen] : baseName;
                    candidateName = $"{trimmedBase}_{shortGuid}{ext}";
                }

                var candidatePath = Path.Combine(directory, candidateName);
                if (File.Exists(candidatePath))
                    continue;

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
                    // Concurrent writer created the same target between File.Exists and File.Move; retry with next unique name.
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
