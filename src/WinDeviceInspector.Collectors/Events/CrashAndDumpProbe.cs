using System.Collections.Immutable;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Events;

public sealed record CrashProbeOutcome<T>(
    ImmutableArray<T> Items,
    CollectionItemStatus Status,
    string? Note,
    ImmutableArray<CollectionErrorDetail> Errors);

public static class CrashAndDumpProbe
{
    public static CrashProbeOutcome<MinidumpSummaryItem> QueryMinidumps(string? windowsDir = null, CancellationToken ct = default)
    {
        var list = new List<MinidumpSummaryItem>();
        var errors = new List<CollectionErrorDetail>();
        var winDir = string.IsNullOrWhiteSpace(windowsDir)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Windows)
            : windowsDir;
        var minidumpDir = Path.Combine(winDir, "Minidump");

        bool dirExists;
        try
        {
            dirExists = Directory.Exists(minidumpDir);
        }
        catch (Exception ex)
        {
            RecordError(errors, $"FileSystem:{minidumpDir}", ex);
            return new CrashProbeOutcome<MinidumpSummaryItem>(
                ImmutableArray<MinidumpSummaryItem>.Empty,
                NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex),
                "Minidump directory check failed",
                errors.ToImmutableArray());
        }

        if (dirExists)
        {
            try
            {
                var files = new DirectoryInfo(minidumpDir)
                    .EnumerateFiles("*.dmp")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(12);
                foreach (var f in files)
                {
                    ct.ThrowIfCancellationRequested();
                    try
                    {
                        list.Add(new MinidumpSummaryItem
                        {
                            FileName = f.Name,
                            FullPath = f.FullName,
                            SizeBytes = f.Length,
                            LastWriteUtc = new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)
                        });
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { RecordError(errors, $"FileSystem:{f.FullName}", ex); }
                }
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception ex) { RecordError(errors, $"FileSystem:{minidumpDir}", ex); }
        }

        var memDump = Path.Combine(winDir, "MEMORY.DMP");
        try
        {
            if (File.Exists(memDump))
            {
                var fi = new FileInfo(memDump);
                list.Add(new MinidumpSummaryItem
                {
                    FileName = fi.Name,
                    FullPath = fi.FullName,
                    SizeBytes = fi.Length,
                    LastWriteUtc = new DateTimeOffset(fi.LastWriteTimeUtc, TimeSpan.Zero)
                });
            }
        }
        catch (Exception ex) { RecordError(errors, $"FileSystem:{memDump}", ex); }

        var status = errors.Count == 0
            ? (!dirExists && list.Count == 0 ? CollectionItemStatus.NotFound : CollectionItemStatus.Success)
            : (list.Count > 0 ? CollectionItemStatus.Partial : DetermineStatus(errors));

        var note = errors.Count > 0
            ? $"Minidump probe encountered {errors.Count} error(s)."
            : (!dirExists && list.Count == 0 ? "Minidump folder does not exist." : null);

        return new CrashProbeOutcome<MinidumpSummaryItem>(list.ToImmutableArray(), status, note, errors.ToImmutableArray());
    }

    public static CrashProbeOutcome<WerCrashSummaryItem> QueryWerCrashes(string? commonAppDataDir = null, CancellationToken ct = default)
    {
        var list = new List<WerCrashSummaryItem>();
        var errors = new List<CollectionErrorDetail>();
        var root = string.IsNullOrWhiteSpace(commonAppDataDir)
            ? Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
            : commonAppDataDir;
        var archiveDir = Path.Combine(root, "Microsoft", "Windows", "WER", "ReportArchive");

        bool dirExists;
        try
        {
            dirExists = Directory.Exists(archiveDir);
        }
        catch (Exception ex)
        {
            RecordError(errors, $"FileSystem:{archiveDir}", ex);
            return new CrashProbeOutcome<WerCrashSummaryItem>(
                ImmutableArray<WerCrashSummaryItem>.Empty,
                NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex),
                "WER ReportArchive check failed",
                errors.ToImmutableArray());
        }

        if (!dirExists)
        {
            return new CrashProbeOutcome<WerCrashSummaryItem>(
                ImmutableArray<WerCrashSummaryItem>.Empty,
                CollectionItemStatus.NotFound,
                "WER ReportArchive directory does not exist.",
                ImmutableArray<CollectionErrorDetail>.Empty);
        }

        try
        {
            var dirs = new DirectoryInfo(archiveDir)
                .EnumerateDirectories()
                .Where(d => d.Name.StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase) ||
                            d.Name.StartsWith("BlueScreen_", StringComparison.OrdinalIgnoreCase) ||
                            d.Name.StartsWith("Kernel_", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.LastWriteTimeUtc)
                .Take(15);

            foreach (var dir in dirs)
            {
                ct.ThrowIfCancellationRequested();
                string? appName = null;
                string? exCode = null;
                string? faultMod = null;
                var werFile = Path.Combine(dir.FullName, "Report.wer");
                if (File.Exists(werFile))
                {
                    try
                    {
                        foreach (var line in File.ReadLines(werFile).Take(120))
                        {
                            if (line.StartsWith("AppName=", StringComparison.OrdinalIgnoreCase))
                                appName = line["AppName=".Length..].Trim();
                            else if (line.StartsWith("Sig[3].Value=", StringComparison.OrdinalIgnoreCase))
                                faultMod ??= line["Sig[3].Value=".Length..].Trim();
                            else if (line.StartsWith("Sig[6].Value=", StringComparison.OrdinalIgnoreCase))
                                exCode ??= line["Sig[6].Value=".Length..].Trim();
                        }
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { RecordError(errors, $"FileSystem:{werFile}", ex); }
                }

                list.Add(new WerCrashSummaryItem
                {
                    ReportName = dir.Name,
                    AppName = appName,
                    ExceptionCode = exCode,
                    FaultModule = faultMod,
                    EventTimeUtc = new DateTimeOffset(dir.LastWriteTimeUtc, TimeSpan.Zero)
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, $"FileSystem:{archiveDir}", ex); }

        var status = errors.Count == 0
            ? CollectionItemStatus.Success
            : (list.Count > 0 ? CollectionItemStatus.Partial : DetermineStatus(errors));

        var note = errors.Count > 0 ? $"WER probe encountered {errors.Count} error(s)." : null;
        return new CrashProbeOutcome<WerCrashSummaryItem>(list.ToImmutableArray(), status, note, errors.ToImmutableArray());
    }

    private static CollectionItemStatus DetermineStatus(List<CollectionErrorDetail> errors)
    {
        if (errors.Any(e => string.Equals(e.ErrorCode, "PermissionDenied", StringComparison.OrdinalIgnoreCase)))
            return CollectionItemStatus.PermissionDenied;
        return CollectionItemStatus.Failed;
    }

    private static void RecordError(List<CollectionErrorDetail> errors, string source, Exception ex)
    {
        var classified = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
        errors.Add(new CollectionErrorDetail
        {
            DataSource = source,
            ErrorCode = classified == CollectionItemStatus.PermissionDenied ? "PermissionDenied" : $"HResult_0x{ex.HResult:X8}",
            RawErrorMessage = ex.Message,
            ExceptionType = ex.GetType().FullName,
            HResult = ex.HResult
        });
    }
}
