using System.IO;
using System.Windows;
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
    private sealed class AutoConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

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
            Directory.CreateDirectory(cliPaths.ReportsDirectory);

            var privilege = ElevationBootstrapper.IsCurrentProcessAdministrator()
                ? ExecutionPrivilegeLevel.Administrator
                : ExecutionPrivilegeLevel.StandardUser;

            var settings = new UserSettingsStore().Load(cliPaths);
            bool skipUsb = settings.SkipUsbSmartPassThrough ||
                args.Any(a => string.Equals(a, "--skip-usb-smart", StringComparison.OrdinalIgnoreCase));
            var collectors = Views.MainWindow.CreateDefaultCollectors(() => skipUsb);
            var engine = new ScanEngine(new AutoConfirmGate(), collectors, maxConcurrency: 2, logger: new InMemorySafeLogger());
            var outcome = await engine.ExecuteAsync(
                ScanMode.Full,
                collectors.Select(c => c.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase),
                privilege,
                cliPaths.PortableRoot,
                "v1.2.4",
                progress: null,
                cancellationToken: CancellationToken.None);

            if (outcome.Snapshot is null)
                return 1;

            var bytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(outcome.Snapshot, ReportLanguage.BilingualZhEn);
            var fileName = $"WinDeviceInspector_FullScan_{outcome.Snapshot.StartedAtLocal:yyyyMMdd_HHmmss}.txt";
            var save = await store.SaveReportAsync(cliPaths, fileName, bytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            return save.Succeeded ? 0 : 1;
        }
        catch
        {
            return 1;
        }
    }
}
