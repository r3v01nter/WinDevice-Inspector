using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Collectors.Audio;
using WinDeviceInspector.Collectors.Display;
using WinDeviceInspector.Collectors.Gpu;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Pnp;
using WinDeviceInspector.Collectors.Power;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.Usb;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using WinDeviceInspector.Reporting.Txt;

namespace WinDeviceInspector.App.Views;

public partial class MainWindow : Window, IScanConfirmationGate
{
    private readonly MainViewModel _vm;

    public MainWindow(
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevation,
        IPortableReportStore reportStore)
    {
        InitializeComponent();

        var cimClient = new WindowsCimSystemQueryClient();
        var cfgMgrClient = new NativeCfgMgr32Client();
        var displayClient = new NativeDisplayClient(cimClient);
        var audioClient = new NativeCoreAudioClient();
        var powerClient = new NativePowerClient(cimClient);

        var collectors = new IDiagnosticCollectorModule[]
        {
            new BasicSystemAndHardwareCollector(cimClient),
            new GpuInfoCollector(cimClient, cfgMgrClient),
            new PnpDevicesAndDriversCollector(cimClient, cfgMgrClient),
            new DisplayInfoCollector(displayClient),
            new AudioDevicesAndEndpointsCollector(cimClient, audioClient),
            new UsbTopologyCollector(cimClient, cfgMgrClient),
            new PowerAndBatteryCollector(powerClient)
        };

        var engine = new ScanEngine(this, collectors);
        var generator = new BilingualTxtReportGenerator();

        _vm = new MainViewModel(engine, generator, reportStore, paths, privilege, elevation, collectors);
        DataContext = _vm;
        LangCombo.SelectedIndex = _vm.SelectedLanguage == ReportLanguage.ZhCn ? 0 : 1;
    }

    public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var msg = _vm.SelectedLanguage == ReportLanguage.ZhCn
            ? $"即将执行只读{(mode == ScanMode.Full ? "全面" : "专项")}扫描（当前权限：{privilege}）。\n不会修改系统、驱动、电源计划或注册表。确认开始吗？"
            : $"Start read-only {mode} scan (Privilege: {privilege})?\nNo system, driver, power plan, or registry changes will be made.";
        var res = MessageBox.Show(msg, "WinDevice-Inspector", MessageBoxButton.YesNo, MessageBoxImage.Question);
        return Task.FromResult(res == MessageBoxResult.Yes);
    }

    private Task<string?> PromptFallbackSavePathAsync(string reason, string defaultFileName)
    {
        var prompt = _vm.SelectedLanguage == ReportLanguage.ZhCn
            ? $"默认 U 盘 Reports 目录写入失败（{reason}）。\n是否另选保存位置以保留本次采集结果？"
            : $"Failed to write to default USB Reports directory ({reason}).\nChoose an alternative location to save the report?";
        if (MessageBox.Show(prompt, "Save Report", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return Task.FromResult<string?>(null);

        var dlg = new SaveFileDialog { Filter = "Text Report (*.txt)|*.txt", FileName = defaultFileName };
        return Task.FromResult(dlg.ShowDialog() == true ? dlg.FileName : null);
    }

    private async void OnFullScanClick(object sender, RoutedEventArgs e) =>
        await _vm.RunScanAsync(ScanMode.Full, PromptFallbackSavePathAsync);

    private async void OnTargetedScanClick(object sender, RoutedEventArgs e) =>
        await _vm.RunScanAsync(ScanMode.Targeted, PromptFallbackSavePathAsync);

    private void OnCancelClick(object sender, RoutedEventArgs e) => _vm.CancelScan();

    private void OnLanguageChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_vm is null || LangCombo.SelectedItem is not ComboBoxItem item) return;
        _vm.SelectedLanguage = string.Equals(item.Tag?.ToString(), "EnUs", StringComparison.Ordinal)
            ? ReportLanguage.EnUs
            : ReportLanguage.ZhCn;
    }
}
