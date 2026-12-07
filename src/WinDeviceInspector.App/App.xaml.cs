using System.Windows;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.Views;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var store = new PortableReportStore();
        var paths = store.ResolvePortablePaths(e.Args, Environment.ProcessPath, AppContext.BaseDirectory);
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
}
