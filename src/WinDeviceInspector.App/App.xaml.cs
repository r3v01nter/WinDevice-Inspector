using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.Views;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;
using WinDeviceInspector.Core.Serialization;
using WinDeviceInspector.Engine;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;

namespace WinDeviceInspector.App;

public partial class App : Application
{
    internal static string GetApplicationVersion()
    {
        var ver = (Assembly.GetEntryAssembly() ?? typeof(App).Assembly)
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? (Assembly.GetEntryAssembly() ?? typeof(App).Assembly).GetName().Version?.ToString(3)
            ?? "0.0.0";
        var plusIdx = ver.IndexOf('+');
        if (plusIdx > 0) ver = ver[..plusIdx];
        return ver.StartsWith('v') || ver.StartsWith('V') ? ver : $"v{ver}";
    }

    private sealed class AutoConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        RegisterGlobalExceptionHandlers();

        var store = new PortableReportStore();
        var paths = store.ResolvePortablePaths(e.Args, Environment.ProcessPath, AppContext.BaseDirectory);

        // Strict CLI option parsing (T8): --help, unknown arg error, --format, --tier, --modules, --lang, --redacted, --quiet
        if (!CliOptionsParser.TryParse(e.Args, out var cliOpts, out var cliErr) || cliOpts is null)
        {
            Console.Error.WriteLine($"[WinDeviceInspector] {cliErr}");
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(1);
            return;
        }
        if (cliOpts.ShowHelp)
        {
            Console.WriteLine(CliOptionsParser.UsageText);
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Shutdown(0);
            return;
        }
        if (cliOpts.IsScanAndExit)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = await RunCliScanAndExitAsync(cliOpts, paths, store);
            Shutdown(code);
            return;
        }

        try
        {
            var settings = new UserSettingsStore().Load(paths);

            var elevation = ElevationBootstrapper.TryAutoElevateOnStartup(e.Args, suppressAutoElevate: !settings.AutoElevateOnStartup);
            if (elevation.Status == ElevationStatus.ElevatedProcessStarted)
            {
                Shutdown(0);
                return;
            }

            var privilege = ElevationBootstrapper.IsCurrentProcessAdministrator()
                ? ExecutionPrivilegeLevel.Administrator
                : ExecutionPrivilegeLevel.StandardUser;

            var win = new MainWindow(paths, privilege, elevation, store);
            MainWindow = win;
            win.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"WinDevice-Inspector failed to initialize:\n{ex.GetType().Name}: {ex.Message}",
                "WinDevice-Inspector",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    private void RegisterGlobalExceptionHandlers()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        try
        {
            Console.Error.WriteLine($"[WinDeviceInspector] Unhandled UI exception: {e.Exception.GetType().Name}: {e.Exception.Message}");
            MessageBox.Show(
                $"An unexpected error occurred:\n{e.Exception.GetType().Name}: {e.Exception.Message}\n\nThe application will try to stay open so unsaved report views are not lost.",
                "WinDevice-Inspector",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        catch (Exception dialogEx)
        {
            Console.Error.WriteLine($"[WinDeviceInspector] Failed to display error dialog: {dialogEx.Message}");
        }
        e.Handled = true;
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            Console.Error.WriteLine($"[WinDeviceInspector] Fatal domain exception: {ex.GetType().Name}: {ex.Message}");
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        Console.Error.WriteLine($"[WinDeviceInspector] Unobserved task exception: {e.Exception.GetType().Name}: {e.Exception.Message}");
        e.SetObserved();
    }

    private static async Task<int> RunCliScanAndExitAsync(CliOptions opts, PortablePathInfo defaultPaths, IPortableReportStore store)
    {
        try
        {
            var outRoot = !string.IsNullOrWhiteSpace(opts.OutputDirectory)
                ? Path.GetFullPath(opts.OutputDirectory)
                : defaultPaths.PortableRoot;
            var cliPaths = new PortablePathInfo
            {
                PortableRoot = outRoot,
                ReportsDirectory = Path.Combine(outRoot, "Reports"),
                SourceDescription = "CLI --scan-and-exit"
            };
            // Do NOT pre-create Reports via raw Directory.CreateDirectory; let PortableReportStore's
            // NT handle-relative chain create/validate it safely (rejecting ReparsePoints/Junctions).

            var totalSw = System.Diagnostics.Stopwatch.StartNew();
            long? startupMs = null;
            try
            {
                var elapsed = (DateTime.UtcNow - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime()).TotalMilliseconds;
                if (elapsed >= 0 && elapsed < 600_000)
                    startupMs = (long)Math.Round(elapsed);
            }
            catch { startupMs = null; }
            var privilege = ElevationBootstrapper.IsCurrentProcessAdministrator()
                ? ExecutionPrivilegeLevel.Administrator
                : ExecutionPrivilegeLevel.StandardUser;
            long elevMs = totalSw.ElapsedMilliseconds;

            var settings = new UserSettingsStore().Load(cliPaths);
            bool skipUsb = settings.SkipUsbSmartPassThrough || opts.SkipUsbSmart;
            var collectors = Views.MainWindow.CreateDefaultCollectors(() => skipUsb);

            ScanMode runMode = opts.ModuleIds is not null ? ScanMode.Targeted : opts.TierMode;
            IReadOnlySet<string> selectedIds = opts.ModuleIds ?? collectors.Select(c => c.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (opts.ModuleIds is not null)
            {
                var valid = collectors.Select(c => c.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var bad = opts.ModuleIds.Where(id => !valid.Contains(id)).ToList();
                if (bad.Count > 0)
                {
                    Console.Error.WriteLine($"[WinDeviceInspector] Unknown module ID(s): {string.Join(", ", bad)}");
                    return 1;
                }
            }

            var engine = new ScanEngine(new AutoConfirmGate(), collectors, maxConcurrency: 0, logger: new InMemorySafeLogger());
            var collectSw = System.Diagnostics.Stopwatch.StartNew();
            var outcome = await engine.ExecuteAsync(
                runMode,
                selectedIds,
                privilege,
                cliPaths.PortableRoot,
                GetApplicationVersion(),
                progress: null,
                cancellationToken: CancellationToken.None);
            collectSw.Stop();

            if (outcome.Snapshot is null)
            {
                Console.Error.WriteLine("[WinDeviceInspector] CLI scan returned no snapshot.");
                return 1;
            }

            var timedSnapshot = outcome.Snapshot with
            {
                StageTimings = new ScanStageTimings(startupMs, elevMs, collectSw.ElapsedMilliseconds, null)
            };

            var savedPaths = new List<string>();
            var shaMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var stamp = timedSnapshot.StartedAtLocal.ToString("yyyyMMdd_HHmmss");

            var saveSw = System.Diagnostics.Stopwatch.StartNew();
            if (opts.Format is CliOutputFormat.Txt or CliOutputFormat.Both)
            {
                var rawBytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(timedSnapshot, opts.Language);
                var outBytes = opts.Redacted
                    ? new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, timedSnapshot, settings.ToRedactionPolicy()).RedactedUtf8BomCrlfBytes
                    : rawBytes;
                var fileName = opts.Redacted
                    ? $"WinDeviceInspector_{runMode}_{stamp}.Shareable.txt"
                    : $"WinDeviceInspector_{runMode}_{stamp}.txt";
                var save = await store.SaveReportAsync(cliPaths, fileName, outBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
                if (!save.Succeeded || save.SavedFilePath is null)
                {
                    Console.Error.WriteLine($"[WinDeviceInspector] CLI TXT save failed: {save.FailureReason}");
                    return 1;
                }
                savedPaths.Add(save.SavedFilePath);
                shaMap[save.SavedFilePath] = ReportEvidenceEnvelope.ComputeSha256Hex(outBytes);
            }
            if (opts.Format is CliOutputFormat.Json or CliOutputFormat.Both)
            {
                var rawJsonBytes = JsonReportExporter.ExportUtf8Bytes(timedSnapshot, redactedMarkerOnly: opts.Redacted);
                var jsonBytes = opts.Redacted
                    ? new ReportRedactionService().CreateRedactedJsonCopy(rawJsonBytes, timedSnapshot, settings.ToRedactionPolicy())
                    : rawJsonBytes;
                var jsonName = opts.Redacted
                    ? $"WinDeviceInspector_{runMode}_{stamp}.Shareable.json"
                    : $"WinDeviceInspector_{runMode}_{stamp}.json";
                var save = await store.SaveReportAsync(cliPaths, jsonName, jsonBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
                if (!save.Succeeded || save.SavedFilePath is null)
                {
                    Console.Error.WriteLine($"[WinDeviceInspector] CLI JSON save failed: {save.FailureReason}");
                    return 1;
                }
                savedPaths.Add(save.SavedFilePath);
                shaMap[save.SavedFilePath] = ReportEvidenceEnvelope.ComputeSha256Hex(jsonBytes);
            }
            saveSw.Stop();
            var finalSnapshot = timedSnapshot with
            {
                StageTimings = new ScanStageTimings(startupMs, elevMs, collectSw.ElapsedMilliseconds, saveSw.ElapsedMilliseconds)
            };

            int exitCode = CliOptionsParser.ComputeExitCode(finalSnapshot);
            if (opts.Quiet)
                Console.WriteLine(JsonReportExporter.BuildQuietSummaryLine(exitCode, savedPaths, shaMap, finalSnapshot));
            else
                Console.WriteLine($"[WinDeviceInspector] ExitCode={exitCode} TimingsMs: Startup={(startupMs?.ToString() ?? "N/A")} Elevation={elevMs} Collection={collectSw.ElapsedMilliseconds} Save={saveSw.ElapsedMilliseconds} Files={savedPaths.Count}");
            return exitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[WinDeviceInspector] CLI scan failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
}
