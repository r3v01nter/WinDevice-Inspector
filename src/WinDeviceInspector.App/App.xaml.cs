using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Threading;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.Views;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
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

        // Optional headless CLI scan mode: WinDeviceInspector.exe --scan-and-exit <outputDir>
        int cliIdx = Array.FindIndex(e.Args, a => string.Equals(a, "--scan-and-exit", StringComparison.OrdinalIgnoreCase));
        if (cliIdx >= 0)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            int code = await RunCliScanAndExitAsync(e.Args, cliIdx, paths, store);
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

    private static async Task<int> RunCliScanAndExitAsync(string[] args, int cliIdx, PortablePathInfo defaultPaths, IPortableReportStore store)
    {
        try
        {
            var outRoot = (cliIdx + 1 < args.Length && !string.IsNullOrWhiteSpace(args[cliIdx + 1]))
                ? Path.GetFullPath(args[cliIdx + 1])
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
            var privilege = ElevationBootstrapper.IsCurrentProcessAdministrator()
                ? ExecutionPrivilegeLevel.Administrator
                : ExecutionPrivilegeLevel.StandardUser;
            long elevMs = totalSw.ElapsedMilliseconds;

            var settings = new UserSettingsStore().Load(cliPaths);
            bool skipUsb = settings.SkipUsbSmartPassThrough ||
                args.Any(a => string.Equals(a, "--skip-usb-smart", StringComparison.OrdinalIgnoreCase));
            var collectors = Views.MainWindow.CreateDefaultCollectors(() => skipUsb);
            var engine = new ScanEngine(new AutoConfirmGate(), collectors, maxConcurrency: 0, logger: new InMemorySafeLogger());
            var collectSw = System.Diagnostics.Stopwatch.StartNew();
            var outcome = await engine.ExecuteAsync(
                ScanMode.Full,
                collectors.Select(c => c.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase),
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

            var saveSw = System.Diagnostics.Stopwatch.StartNew();
            var timedSnapshot = outcome.Snapshot with
            {
                StageTimings = new ScanStageTimings(0, elevMs, collectSw.ElapsedMilliseconds, null)
            };
            var bytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(timedSnapshot, ReportLanguage.BilingualZhEn);
            var fileName = $"WinDeviceInspector_FullScan_{outcome.Snapshot.StartedAtLocal:yyyyMMdd_HHmmss}.txt";
            var save = await store.SaveReportAsync(cliPaths, fileName, bytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            saveSw.Stop();
            if (!save.Succeeded)
                Console.Error.WriteLine($"[WinDeviceInspector] CLI report save failed: {save.FailureReason}");
            else
                Console.WriteLine($"[WinDeviceInspector] TimingsMs: Startup=0 Elevation={elevMs} Collection={collectSw.ElapsedMilliseconds} Save={saveSw.ElapsedMilliseconds}");
            return save.Succeeded ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[WinDeviceInspector] CLI scan failed: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }
}
