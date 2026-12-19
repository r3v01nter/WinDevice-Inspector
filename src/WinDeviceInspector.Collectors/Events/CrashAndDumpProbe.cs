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
                bool canReadWer = false;
                try { canReadWer = File.Exists(werFile); }
                catch (Exception ex) { RecordError(errors, $"FileSystem:{werFile}", ex); }

                if (canReadWer)
                {
                    try
                    {
                        var parsed = ParseReportWerLines(File.ReadLines(werFile).Take(250));
                        appName = parsed.AppName;
                        faultMod = parsed.FaultModule;
                        exCode = parsed.ExceptionCode;
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { RecordError(errors, $"FileSystem:{werFile}", ex); }
                }

                // Fallback to deterministic report folder prefix when Report.wer is restricted/missing
                var folderFallback = ParseWerFolderNameFallback(dir.Name);
                appName ??= folderFallback.AppName;
                faultMod ??= folderFallback.FaultModule;
                exCode ??= folderFallback.ExceptionCode;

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

    public static (string? AppName, string? FaultModule, string? ExceptionCode) ParseReportWerLines(IEnumerable<string> lines)
    {
        string? eventType = null;
        string? friendlyName = null;
        string? appName = null;
        string? nsAppName = null;
        string? faultMod = null;
        string? exCode = null;
        var sigNames = new Dictionary<int, string>();
        var sigVals = new Dictionary<int, string>();

        foreach (var raw in lines)
        {
            if (string.IsNullOrWhiteSpace(raw)) continue;
            int eq = raw.IndexOf('=');
            if (eq <= 0) continue;
            var key = raw[..eq].Trim();
            var val = raw[(eq + 1)..].Trim();
            if (val.Length == 0) continue;

            if (key.Equals("EventType", StringComparison.OrdinalIgnoreCase)) eventType = val;
            else if (key.Equals("FriendlyEventName", StringComparison.OrdinalIgnoreCase)) friendlyName = val;
            else if (key.Equals("AppName", StringComparison.OrdinalIgnoreCase)) appName = val;
            else if (key.Equals("NsAppName", StringComparison.OrdinalIgnoreCase)) nsAppName = val;
            else if (key.StartsWith("Sig[", StringComparison.OrdinalIgnoreCase))
            {
                int close = key.IndexOf(']');
                if (close > 4 && int.TryParse(key.AsSpan(4, close - 4), out int idx))
                {
                    if (key.EndsWith(".Name", StringComparison.OrdinalIgnoreCase)) sigNames[idx] = val;
                    else if (key.EndsWith(".Value", StringComparison.OrdinalIgnoreCase)) sigVals[idx] = val;
                }
            }
        }

        // Match signatures semantically by Name first (handles APPCRASH, BEX64, LiveKernelEvent, BlueScreen)
        foreach (var (idx, sName) in sigNames)
        {
            if (!sigVals.TryGetValue(idx, out var sVal)) continue;
            if (appName is null && (sName.Contains("Application Name", StringComparison.OrdinalIgnoreCase) || sName.Contains("应用名称", StringComparison.OrdinalIgnoreCase)))
                appName = sVal;
            else if (faultMod is null && (sName.Contains("Fault Module Name", StringComparison.OrdinalIgnoreCase) || sName.Contains("故障模块名称", StringComparison.OrdinalIgnoreCase)))
                faultMod = sVal;
            else if (exCode is null && (sName.Contains("Exception Code", StringComparison.OrdinalIgnoreCase) || sName.Contains("异常代码", StringComparison.OrdinalIgnoreCase)))
                exCode = sVal;
            else if (exCode is null && (sName.Equals("Code", StringComparison.OrdinalIgnoreCase) || sName.Contains("BugCheck", StringComparison.OrdinalIgnoreCase)))
                exCode = EnsureHexPrefix(sVal);
        }

        bool isKernelOrBsod = eventType is not null &&
            (eventType.Contains("LiveKernelEvent", StringComparison.OrdinalIgnoreCase) ||
             eventType.Contains("BlueScreen", StringComparison.OrdinalIgnoreCase));

        if (isKernelOrBsod)
        {
            appName ??= $"{eventType}{(friendlyName is not null ? $" ({friendlyName})" : "")}";
            if (exCode is null && sigVals.TryGetValue(0, out var kCode)) exCode = EnsureHexPrefix(kCode);
        }
        else
        {
            appName ??= nsAppName ?? (sigVals.TryGetValue(0, out var s0) ? s0 : null);
            faultMod ??= sigVals.TryGetValue(3, out var s3) && !s3.All(c => c is '0' or '_') ? s3 : null;
            exCode ??= sigVals.TryGetValue(6, out var s6) ? s6 : null;
        }

        return (appName, faultMod, exCode);
    }

    private static string EnsureHexPrefix(string raw) =>
        raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? raw : $"0x{raw}";

    public static (string? AppName, string? FaultModule, string? ExceptionCode) ParseWerFolderNameFallback(string folderName)
    {
        if (string.IsNullOrWhiteSpace(folderName)) return (null, null, null);
        if (folderName.StartsWith("Kernel_", StringComparison.OrdinalIgnoreCase))
        {
            var parts = folderName.Split('_');
            if (parts.Length >= 2)
                return ("LiveKernelEvent (FolderName)", null, EnsureHexPrefix(parts[1]));
        }
        if (folderName.StartsWith("BlueScreen_", StringComparison.OrdinalIgnoreCase))
        {
            var parts = folderName.Split('_');
            if (parts.Length >= 2)
                return ("BlueScreen (FolderName)", null, EnsureHexPrefix(parts[1]));
        }
        if (folderName.StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase))
        {
            var parts = folderName.Split('_');
            if (parts.Length >= 2 && !string.IsNullOrWhiteSpace(parts[1]))
                return ($"{parts[1]} (from folder name)", null, null);
        }
        return (null, null, null);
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
