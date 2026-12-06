using System.Windows;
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

        _vm = new MainViewModel(
            engine, generator, redactor, store, historyStore,
            paths, privilege, elevation, collectors,
            PromptFallbackPathAsync, ConfirmDialogAsync);
        DataContext = _vm;
        Loaded += async (_, _) => await _vm.RefreshHistoryAsync();
    }

    public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var msg = $"确认启动只读 {mode} 扫描？（当前权限：{privilege}）\n" +
                  "本工具不会修改任何系统设置、驱动、电源计划或注册表，也不会联网上传数据。\n\n" +
                  $"Start read-only {mode} scan (Privilege: {privilege})?";
        var res = MessageBox.Show(this, msg, "扫描确认 | Confirm Scan", MessageBoxButton.YesNo, MessageBoxImage.Question);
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
            Title = $"主目录写入失败，请另选保存路径 ({failureReason})",
            FileName = defaultFileName,
            Filter = "Text Report (*.txt)|*.txt"
        };
        return Task.FromResult(dlg.ShowDialog(this) == true ? dlg.FileName : null);
    }

    private async void OnFullScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Full);
    private async void OnTargetedScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Targeted);
    private void OnCancelClick(object sender, RoutedEventArgs e) => _vm.CancelScan();
    private async void OnExportShareableClick(object sender, RoutedEventArgs e) => await _vm.ExportShareableCopyAsync();
    private async void OnRefreshHistoryClick(object sender, RoutedEventArgs e) => await _vm.RefreshHistoryAsync();
    private void OnOpenHistoryClick(object sender, RoutedEventArgs e) => _vm.OpenSelectedHistoryTxt();
    private async void OnDeleteHistoryClick(object sender, RoutedEventArgs e) => await _vm.DeleteSelectedHistoryAsync();
}
