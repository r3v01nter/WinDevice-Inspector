using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.App.Startup;

public enum CliOutputFormat
{
    Txt = 0,
    Json = 1,
    Both = 2
}

public sealed record CliOptions(
    bool ShowHelp,
    bool IsScanAndExit,
    string? OutputDirectory,
    CliOutputFormat Format,
    ReportLanguage Language,
    bool Redacted,
    bool Quiet,
    bool SkipUsbSmart,
    ScanMode TierMode,
    IReadOnlySet<string>? ModuleIds,
    string? PortableRootOverride,
    bool NoAutoElevate);

public static class CliOptionsParser
{
    public const string UsageText =
        "WinDevice-Inspector CLI Options:\n" +
        "  --help | -h                 Show this help and exit 0.\n" +
        "  --scan-and-exit [dir]       Run headless read-only scan and write outputs to [dir].\n" +
        "  --format <txt|json|both>    Output format (default: txt).\n" +
        "  --tier <fast|full|deep>     Scan tier preset (default: full).\n" +
        "  --modules <id1,id2,...>     Targeted module IDs (comma-separated).\n" +
        "  --lang <bi|zh|en>           TXT report language (default: bi).\n" +
        "  --redacted                  Write redacted shareable copy instead of raw report.\n" +
        "  --quiet                     Emit one-line JSON summary to stdout.\n" +
        "  --skip-usb-smart            Skip USB SMART pass-through probes.\n" +
        "  --portable-root <dir>       Override portable root directory.\n" +
        "  --no-auto-elevate           Do not trigger startup UAC prompt.\n" +
        "Exit Codes: 0=Success, 2=Partial/NotFound/Unsupported, 3=PermissionDenied, 1=Failed/InvalidArgs.";

    public static bool TryParse(string[] args, out CliOptions? options, out string? error)
    {
        options = null;
        error = null;

        bool showHelp = false, isScan = false, redacted = false, quiet = false, skipUsb = false, noAuto = false;
        string? outDir = null, portableRoot = null;
        var format = CliOutputFormat.Txt;
        var lang = ReportLanguage.BilingualZhEn;
        var tier = ScanMode.Full;
        HashSet<string>? modules = null;

        for (int i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (string.Equals(a, "--help", StringComparison.OrdinalIgnoreCase) || string.Equals(a, "-h", StringComparison.OrdinalIgnoreCase))
            {
                showHelp = true;
            }
            else if (string.Equals(a, "--scan-and-exit", StringComparison.OrdinalIgnoreCase))
            {
                isScan = true;
                if (i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                    outDir = args[++i];
            }
            else if (string.Equals(a, "--format", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) { error = "Missing value for --format (expected txt|json|both)."; return false; }
                var v = args[++i].ToLowerInvariant();
                format = v switch
                {
                    "txt" => CliOutputFormat.Txt,
                    "json" => CliOutputFormat.Json,
                    "both" => CliOutputFormat.Both,
                    _ => (CliOutputFormat)(-1)
                };
                if ((int)format < 0) { error = $"Invalid --format '{v}' (expected txt|json|both)."; return false; }
            }
            else if (string.Equals(a, "--lang", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) { error = "Missing value for --lang (expected bi|zh|en)."; return false; }
                var v = args[++i].ToLowerInvariant();
                lang = v switch
                {
                    "bi" or "bilingual" => ReportLanguage.BilingualZhEn,
                    "zh" or "zh-cn" => ReportLanguage.ZhCn,
                    "en" or "en-us" => ReportLanguage.EnUs,
                    _ => (ReportLanguage)(-1)
                };
                if ((int)lang < 0) { error = $"Invalid --lang '{v}' (expected bi|zh|en)."; return false; }
            }
            else if (string.Equals(a, "--tier", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) { error = "Missing value for --tier (expected fast|full|deep)."; return false; }
                var v = args[++i].ToLowerInvariant();
                tier = v switch
                {
                    "fast" => ScanMode.Fast,
                    "full" => ScanMode.Full,
                    "deep" => ScanMode.Deep,
                    _ => (ScanMode)(-1)
                };
                if ((int)tier < 0) { error = $"Invalid --tier '{v}' (expected fast|full|deep)."; return false; }
            }
            else if (string.Equals(a, "--modules", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) { error = "Missing value for --modules."; return false; }
                var parts = args[++i].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 0) { error = "--modules list cannot be empty."; return false; }
                modules = new HashSet<string>(parts, StringComparer.OrdinalIgnoreCase);
            }
            else if (string.Equals(a, "--redacted", StringComparison.OrdinalIgnoreCase))
            {
                redacted = true;
            }
            else if (string.Equals(a, "--quiet", StringComparison.OrdinalIgnoreCase))
            {
                quiet = true;
            }
            else if (string.Equals(a, "--skip-usb-smart", StringComparison.OrdinalIgnoreCase))
            {
                skipUsb = true;
            }
            else if (string.Equals(a, "--no-auto-elevate", StringComparison.OrdinalIgnoreCase))
            {
                noAuto = true;
            }
            else if (string.Equals(a, "--portable-root", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length) { error = "Missing value for --portable-root."; return false; }
                portableRoot = args[++i];
            }
            else if (a.StartsWith('-'))
            {
                error = $"Unknown CLI argument: '{a}'. Run with --help for usage.";
                return false;
            }
        }

        options = new CliOptions(showHelp, isScan, outDir, format, lang, redacted, quiet, skipUsb, tier, modules, portableRoot, noAuto);
        return true;
    }

    /// <summary>
    /// Exit codes: 0 = all executed modules Success; 2 = Partial (or NotFound/Unsupported);
    /// 3 = PermissionDenied (no hard failure); 1 = Failed.
    /// </summary>
    public static int ComputeExitCode(DiagnosticScanSnapshot snapshot)
    {
        var executed = snapshot.ModuleResults.Where(static m => m.Status != CollectionItemStatus.NotRun).ToList();
        if (executed.Count == 0)
            return 1;
        if (executed.Any(static m => m.Status == CollectionItemStatus.Failed))
            return 1;
        if (executed.Any(static m => m.Status == CollectionItemStatus.PermissionDenied))
            return 3;
        if (executed.Any(static m => m.Status is CollectionItemStatus.Partial or CollectionItemStatus.Unavailable or CollectionItemStatus.NotFound or CollectionItemStatus.Unsupported))
            return 2;
        return 0;
    }
}
