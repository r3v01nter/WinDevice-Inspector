using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Collectors.Audio;
using WinDeviceInspector.Collectors.Display;
using WinDeviceInspector.Collectors.Drivers;
using WinDeviceInspector.Collectors.Events;
using WinDeviceInspector.Collectors.Gpu;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Network;
using WinDeviceInspector.Collectors.Pnp;
using WinDeviceInspector.Collectors.Power;
using WinDeviceInspector.Collectors.Security;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.Usb;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;

namespace WinDeviceInspector.App.Views;

public partial class MainWindow : Window, IScanConfirmationGate
{
    private readonly MainViewModel _vm;

    public MainWindow(
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevation,
        IPortableReportStore store)
    {
        InitializeComponent();

        var cim = new WindowsCimSystemQueryClient();
        var cfgMgr = new NativeCfgMgr32Client();
        var collectors = new IDiagnosticCollectorModule[]
        {
            new BasicSystemAndHardwareCollector(cim),
            new GpuInfoCollector(cim, cfgMgr),
            new PnpDevicesAndDriversCollector(cim, cfgMgr),
            new UsbTopologyCollector(cim, cfgMgr),
            new DriverInventoryCollector(cim),
            new StorageAndDiskCollector(new NativeStorageQueryClient()),
            new DisplayInfoCollector(new NativeDisplayClient(cim)),
            new AudioDevicesAndEndpointsCollector(cim, new NativeCoreAudioClient()),
            new NetworkAndConnectionsCollector(new NativeNetworkQueryClient()),
            new WindowsSystemCollector(new NativeWindowsSystemQueryClient()),
            new PowerAndBatteryCollector(new NativePowerClient(cim)),
            new WindowsSecurityCollector(new NativeSecurityQueryClient()),
            new TargetedEventsCollector(new NativeEventLogQueryClient())
        };

        var logger = new InMemorySafeLogger();
        var engine = new ScanEngine(this, collectors, maxConcurrency: 2, logger: logger);
        var generator = new BilingualTxtReportGenerator();
        var redactor = new ReportRedactionService();
        var historyStore = new LocalScanHistoryStore();
        var settingsStore = new UserSettingsStore();

        _vm = new MainViewModel(
            engine, generator, redactor, store, historyStore, settingsStore,
            paths, privilege, elevation, collectors,
            PromptFallbackPathAsync, ConfirmDialogAsync, ApplyTheme);
        DataContext = _vm;
        Loaded += async (_, _) => await _vm.RefreshHistoryAsync();
    }

    private static void ApplyTheme(bool softDark)
    {
        var res = Application.Current?.Resources;
        if (res is null) return;

        void SetBrush(string key, string hex) => res[key] = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

        if (softDark)
        {
            SetBrush("AppCanvasBrush", "#1E1E1E");
            SetBrush("SidebarSurfaceBrush", "#252526");
            SetBrush("CardSurfaceBrush", "#252526");
            SetBrush("CardSubtleBrush", "#2D2D30");
            SetBrush("ActionBtnBrush", "#333337");
            SetBrush("TabInactiveBrush", "#2D2D30");
            SetBrush("GridLineBrush", "#333337");
            SetBrush("NavHoverBrush", "#2A2D2E");
            SetBrush("HairlineBorderBrush", "#3F3F46");
            SetBrush("InputBorderBrush", "#55555E");
            SetBrush("PrimaryTextBrush", "#E6E6E6");
            SetBrush("SecondaryTextBrush", "#A0A0A0");
            SetBrush("AccentBrush", "#3399FF");
            SetBrush("AccentHoverBrush", "#1C86EE");
            SetBrush("AccentSoftBrush", "#264F78");
            SetBrush("AccentSoftTextBrush", "#FFFFFF");
            SetBrush("ChipSurfaceBrush", "#2A2D2E");
            SetBrush("DangerBrush", "#F48771");
            SetBrush("DangerSoftBrush", "#3C2020");
            SetBrush("WarningBrush", "#CCA700");
            SetBrush("WarningSoftBrush", "#3B311B");
            SetBrush("SuccessBrush", "#89D185");
            SetBrush("SuccessSoftBrush", "#1D3525");
        }
        else
        {
            SetBrush("AppCanvasBrush", "#F0F0F0");
            SetBrush("SidebarSurfaceBrush", "#F5F5F5");
            SetBrush("CardSurfaceBrush", "#FFFFFF");
            SetBrush("CardSubtleBrush", "#F9F9F9");
            SetBrush("ActionBtnBrush", "#E1E1E1");
            SetBrush("TabInactiveBrush", "#E6E6E6");
            SetBrush("GridLineBrush", "#E6E6E6");
            SetBrush("NavHoverBrush", "#E5F1FB");
            SetBrush("HairlineBorderBrush", "#C8C8C8");
            SetBrush("InputBorderBrush", "#ABADB3");
            SetBrush("PrimaryTextBrush", "#1F1F1F");
            SetBrush("SecondaryTextBrush", "#595959");
            SetBrush("AccentBrush", "#0078D7");
            SetBrush("AccentHoverBrush", "#0063B1");
            SetBrush("AccentSoftBrush", "#CCE8FF");
            SetBrush("AccentSoftTextBrush", "#000000");
            SetBrush("ChipSurfaceBrush", "#E5F1FB");
            SetBrush("DangerBrush", "#C42B1C");
            SetBrush("DangerSoftBrush", "#FDE7E9");
            SetBrush("WarningBrush", "#9D5D00");
            SetBrush("WarningSoftBrush", "#FFF4CE");
            SetBrush("SuccessBrush", "#107C10");
            SetBrush("SuccessSoftBrush", "#DFF6DD");
        }
    }

    public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        string title;
        string msg;
        if (_vm.IsEnglishUi)
        {
            title = "Confirm Read-Only Scan";
            msg = $"Start read-only {mode} scan? (Privilege: {privilege})\n" +
                  "This tool never modifies system settings, drivers, power plans, or the Registry, and never uploads data.";
        }
        else
        {
            title = "扫描确认";
            msg = $"确认启动只读 {mode} 扫描？（当前权限：{privilege}）\n" +
                  "本工具不会修改任何系统设置、驱动、电源计划或注册表，也不会联网上传数据。";
        }
        var res = MessageBox.Show(this, msg, title, MessageBoxButton.YesNo, MessageBoxImage.Question);
        return Task.FromResult(res == MessageBoxResult.Yes);
    }

    private Task<bool> ConfirmDialogAsync(string title, string message)
    {
        var res = MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
        return Task.FromResult(res == MessageBoxResult.Yes);
    }

    private Task<string?> PromptFallbackPathAsync(string defaultFileName, string failureReason)
    {
        var dlg = new SaveFileDialog
        {
            Title = _vm.IsEnglishUi
                ? $"Primary path write failed; choose fallback path ({failureReason})"
                : $"主目录写入失败，请另选保存路径 ({failureReason})",
            FileName = defaultFileName,
            Filter = "Text Report (*.txt)|*.txt"
        };
        return Task.FromResult(dlg.ShowDialog(this) == true ? dlg.FileName : null);
    }

    private void OnToggleUiLanguageClick(object sender, RoutedEventArgs e) => _vm.ToggleUiLanguage();
    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnOpenAboutDialogClick(object sender, RoutedEventArgs e)
    {
        var msg = $"WinDevice-Inspector {_vm.SoftwareVersionDisplay}\n\n" +
                  $"{_vm.Ui.AboutPrinciple1}\n" +
                  $"{_vm.Ui.AboutPrinciple2}\n" +
                  $"{_vm.Ui.AboutPrinciple3}\n" +
                  $"{_vm.Ui.AboutPrinciple4}\n\n" +
                  $"{_vm.Ipv6GateNotice}\n" +
                  $"{_vm.ElevationBanner}";
        MessageBox.Show(this, msg, _vm.Ui.AboutTitle, MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void OnNavOverviewClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 0;
    private void OnNavDiagnosticsClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 1;
    private void OnNavDevicesClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 2;
    private void OnNavReportsClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 3;
    private void OnNavHistoryClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 4;
    private void OnNavSettingsClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 5;
    private void OnNavAboutClick(object sender, RoutedEventArgs e) => _vm.SelectedNavIndex = 6;

    private async void OnFullScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Full);
    private async void OnTargetedScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Targeted);
    private void OnCancelClick(object sender, RoutedEventArgs e) => _vm.CancelScan();
    private async void OnExportShareableClick(object sender, RoutedEventArgs e) => await _vm.ExportShareableCopyAsync();
    private void OnOpenReportsFolderClick(object sender, RoutedEventArgs e) => _vm.OpenReportsFolder();
    private void OnOpenLastRawClick(object sender, RoutedEventArgs e) => _vm.OpenLastRawReport();
    private void OnOpenLastShareableClick(object sender, RoutedEventArgs e) => _vm.OpenLastShareableReport();
    private void OnSelectAllModulesClick(object sender, RoutedEventArgs e) => _vm.SelectAllModules();
    private void OnClearAllModulesClick(object sender, RoutedEventArgs e) => _vm.ClearAllModules();
    private void OnSaveSettingsClick(object sender, RoutedEventArgs e) => _vm.SaveSettings();
    private async void OnRefreshHistoryClick(object sender, RoutedEventArgs e) => await _vm.RefreshHistoryAsync();
    private void OnOpenHistoryClick(object sender, RoutedEventArgs e) => _vm.OpenSelectedHistoryTxt();
    private async void OnDeleteHistoryClick(object sender, RoutedEventArgs e) => await _vm.DeleteSelectedHistoryAsync();
}
