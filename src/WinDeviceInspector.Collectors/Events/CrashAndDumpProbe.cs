using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Events;

internal static class CrashAndDumpProbe
{
    public static ImmutableArray<MinidumpSummaryItem> QueryMinidumps()
    {
        var list = new List<MinidumpSummaryItem>();
        try
        {
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            var minidumpDir = Path.Combine(winDir, "Minidump");
            if (Directory.Exists(minidumpDir))
            {
                var files = new DirectoryInfo(minidumpDir)
                    .EnumerateFiles("*.dmp")
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Take(12);
                foreach (var f in files)
                {
                    list.Add(new MinidumpSummaryItem
                    {
                        FileName = f.Name,
                        FullPath = f.FullName,
                        SizeBytes = f.Length,
                        LastWriteUtc = new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)
                    });
                }
            }

            var memDump = Path.Combine(winDir, "MEMORY.DMP");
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
        catch { /* non-fatal when folder restricted */ }
        return list.ToImmutableArray();
    }

    public static ImmutableArray<WerCrashSummaryItem> QueryWerCrashes()
    {
        var list = new List<WerCrashSummaryItem>();
        try
        {
            var archiveDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Microsoft", "Windows", "WER", "ReportArchive");
            if (!Directory.Exists(archiveDir))
                return ImmutableArray<WerCrashSummaryItem>.Empty;

            var dirs = new DirectoryInfo(archiveDir)
                .EnumerateDirectories()
                .Where(d => d.Name.StartsWith("AppCrash_", StringComparison.OrdinalIgnoreCase) ||
                            d.Name.StartsWith("BlueScreen_", StringComparison.OrdinalIgnoreCase) ||
                            d.Name.StartsWith("Kernel_", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(d => d.LastWriteTimeUtc)
                .Take(15);

            foreach (var dir in dirs)
            {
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
                    catch { /* ignore unreadable Report.wer */ }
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
        catch { /* non-fatal */ }
        return list.ToImmutableArray();
    }
}
