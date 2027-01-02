using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;
using WinDeviceInspector.App.Helpers;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Core.Classification;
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
    private UsbHotPlugTestSession? _lastHotPlugSession;

    internal static IDiagnosticCollectorModule[] CreateDefaultCollectors(Func<bool>? skipUsbSmartPassThrough = null)
    {
        var cim = new WindowsCimSystemQueryClient();
        var cfgMgr = new NativeCfgMgr32Client();
        return
        [
            new BasicSystemAndHardwareCollector(cim),
            new GpuInfoCollector(cim, cfgMgr),
            new PnpDevicesAndDriversCollector(cim, cfgMgr),
            new UsbTopologyCollector(cim, cfgMgr, new NativeUsbHubClient()),
            new DriverInventoryCollector(cim),
            new StorageAndDiskCollector(new NativeStorageQueryClient(skipUsbSmartPassThrough, cim)),
            new DisplayInfoCollector(new NativeDisplayClient(cim)),
            new AudioDevicesAndEndpointsCollector(cim, new NativeCoreAudioClient()),
            new NetworkAndConnectionsCollector(new NativeNetworkQueryClient(cim)),
            new WindowsSystemCollector(new NativeWindowsSystemQueryClient(cim)),
            new PowerAndBatteryCollector(new NativePowerClient(cim)),
            new WindowsSecurityCollector(new NativeSecurityQueryClient(cim)),
            new TargetedEventsCollector(new NativeEventLogQueryClient())
        ];
    }

    public MainWindow(
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevation,
        IPortableReportStore store)
    {
        InitializeComponent();
        Icon = NativeSystemIconProvider.WindowAppIcon;

        var collectors = CreateDefaultCollectors(() => _vm?.SkipUsbSmartPassThrough == true);

        var logger = new InMemorySafeLogger();
        var engine = new ScanEngine(this, collectors, maxConcurrency: 0, logger: logger);
        var generator = new BilingualTxtReportGenerator();
        var redactor = new ReportRedactionService();
        var historyStore = new LocalScanHistoryStore();
        var settingsStore = new UserSettingsStore();

        _vm = new MainViewModel(
            engine, generator, redactor, store, historyStore, settingsStore,
            paths, privilege, elevation, collectors,
            PromptFallbackPathAsync, ConfirmDialogAsync, ApplyTheme);
        DataContext = _vm;
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.ShareableExportCompleted += OnShareableExportCompleted;
        Loaded += async (_, _) => await _vm.InitializeOnStartupAsync();
    }

    private void OnShareableExportCompleted(string savedPath, int redactedCount, bool isUnredactedCopy, int disabledToggleCount)
    {
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return;
        void ShowDialogCore()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
                return;
            var dlg = new ShareableSavedWindow(savedPath, redactedCount, _vm.IsEnglishUi, isUnredactedCopy, disabledToggleCount) { Owner = this };
            dlg.ShowDialog();
        }
        if (Dispatcher.CheckAccess())
            ShowDialogCore();
        else
            _ = Dispatcher.InvokeAsync(ShowDialogCore, System.Windows.Threading.DispatcherPriority.Normal);
    }

    private bool _syncingTreeSelection;

    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.SelectedNavIndex) && !_syncingTreeSelection)
        {
            SelectTreeItemByIndex(_vm.SelectedNavIndex);
        }
    }

    private void SelectTreeItemByIndex(int index)
    {
        _syncingTreeSelection = true;
        try
        {
            var tagStr = index.ToString();
            foreach (var rootObj in NavTreeView.Items)
            {
                if (rootObj is not System.Windows.Controls.TreeViewItem groupItem) continue;
                foreach (var childObj in groupItem.Items)
                {
                    if (childObj is System.Windows.Controls.TreeViewItem leaf &&
                        string.Equals(leaf.Tag?.ToString(), tagStr, StringComparison.Ordinal))
                    {
                        groupItem.IsExpanded = true;
                        leaf.IsSelected = true;
                        return;
                    }
                }
            }
        }
        finally
        {
            _syncingTreeSelection = false;
        }
    }

    private void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (_syncingTreeSelection || _vm is null) return;
        if (e.NewValue is System.Windows.Controls.TreeViewItem item &&
            item.Tag is not null &&
            int.TryParse(item.Tag.ToString(), out var idx))
        {
            _syncingTreeSelection = true;
            try
            {
                _vm.SelectedNavIndex = idx;
            }
            finally
            {
                _syncingTreeSelection = false;
            }
        }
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
            SetBrush("PrimarySoftBtnBrush", "#1F3F5F");
            SetBrush("TabInactiveBrush", "#2D2D30");
            SetBrush("GridLineBrush", "#333337");
            SetBrush("NavHoverBrush", "#2A2D2E");
            SetBrush("HairlineBorderBrush", "#3F3F46");
            SetBrush("SunkenBorderBrush", "#55555E");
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
            SetBrush("SidebarSurfaceBrush", "#FFFFFF");
            SetBrush("CardSurfaceBrush", "#FFFFFF");
            SetBrush("CardSubtleBrush", "#F7F7F7");
            SetBrush("ActionBtnBrush", "#E1E1E1");
            SetBrush("PrimarySoftBtnBrush", "#E1E1E1");
            SetBrush("TabInactiveBrush", "#F0F0F0");
            SetBrush("SunkenBorderBrush", "#828790");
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

    private Task<T> RunOnUiThreadAsync<T>(Func<T> action, T shutdownFallback, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
            return Task.FromResult(shutdownFallback);
        if (Dispatcher.CheckAccess())
            return Task.FromResult(action());
        return Dispatcher.InvokeAsync(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished)
                return shutdownFallback;
            return action();
        }, System.Windows.Threading.DispatcherPriority.Normal, cancellationToken).Task;
    }

    private bool ShowCancelableConfirmDialog(string title, string message, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool confirmed = false;
        var dlg = new Window
        {
            Title = title,
            Width = 440,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = IsVisible ? this : null,
            ShowInTaskbar = false
        };
        dlg.SetResourceReference(BackgroundProperty, "AppCanvasBrush");
        dlg.SetResourceReference(ForegroundProperty, "PrimaryTextBrush");

        var root = new System.Windows.Controls.StackPanel { Margin = new Thickness(16) };
        root.Children.Add(new System.Windows.Controls.TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 14)
        });
        var btns = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var yesBtn = new System.Windows.Controls.Button
        {
            Content = _vm.IsEnglishUi ? "Yes" : "是",
            MinWidth = 76,
            Padding = new Thickness(12, 4, 12, 4),
            Margin = new Thickness(0, 0, 8, 0),
            IsDefault = true
        };
        yesBtn.Click += (_, _) => { confirmed = true; dlg.DialogResult = true; };
        var noBtn = new System.Windows.Controls.Button
        {
            Content = _vm.IsEnglishUi ? "No" : "否",
            MinWidth = 76,
            Padding = new Thickness(12, 4, 12, 4),
            IsCancel = true
        };
        noBtn.Click += (_, _) => { dlg.DialogResult = false; };
        btns.Children.Add(yesBtn);
        btns.Children.Add(noBtn);
        root.Children.Add(btns);
        dlg.Content = root;

        using var reg = cancellationToken.Register(() =>
        {
            if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished)
            {
                _ = Dispatcher.BeginInvoke(() =>
                {
                    try { if (dlg.IsVisible) dlg.Close(); } catch { }
                });
            }
        });
        _ = dlg.ShowDialog();
        cancellationToken.ThrowIfCancellationRequested();
        return confirmed;
    }

    public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return RunOnUiThreadAsync(() =>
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
            return ShowCancelableConfirmDialog(title, msg, cancellationToken);
        }, shutdownFallback: false, cancellationToken);
    }

    private Task<bool> ConfirmDialogAsync(string title, string message)
    {
        return RunOnUiThreadAsync(() =>
        {
            var res = MessageBox.Show(this, message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning);
            return res == MessageBoxResult.Yes;
        }, shutdownFallback: false);
    }

    private Task<string?> PromptFallbackPathAsync(string failureReason, string defaultFileName)
    {
        return RunOnUiThreadAsync<string?>(() =>
        {
            var dlg = new SaveFileDialog
            {
                Title = _vm.IsEnglishUi
                    ? $"Primary path write failed; choose fallback path ({failureReason})"
                    : $"主目录写入失败，请另选保存路径 ({failureReason})",
                FileName = defaultFileName,
                Filter = "Text Report (*.txt)|*.txt"
            };
            return dlg.ShowDialog(this) == true ? dlg.FileName : null;
        }, shutdownFallback: null);
    }

    private static void SafeCopyText(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        try { Clipboard.SetText(text); } catch { /* clipboard locked by another process */ }
    }

    private void OnToggleUiLanguageClick(object sender, RoutedEventArgs e) => _vm.ToggleUiLanguage();
    private void OnExitClick(object sender, RoutedEventArgs e) => Close();

    private void OnOpenAboutDialogClick(object sender, RoutedEventArgs e)
    {
        var body = $"{_vm.Ui.AboutPrinciple1}\n" +
                   $"{_vm.Ui.AboutPrinciple2}\n" +
                   $"{_vm.Ui.AboutPrinciple3}\n" +
                   $"{_vm.Ui.AboutPrinciple4}\n\n" +
                   $"{_vm.Ipv6GateNotice}\n" +
                   $"{_vm.ElevationBanner}";
        var dlg = new AboutWindow(_vm.SoftwareVersionDisplay, body, _vm.Ui.AboutTitle, _vm.IsEnglishUi) { Owner = this };
        dlg.ShowDialog();
    }

    private void OnNavSettingsClick(object sender, RoutedEventArgs e)
    {
        _vm.SelectedNavIndex = 10;
        SelectTreeItemByIndex(10);
    }

    private async void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control;
        if (ctrl && e.Key == Key.K)
        {
            OpenGlobalSearch();
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.O)
        {
            OnImportTxtReportClick(sender, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (ctrl && e.Key == Key.F)
        {
            FocusCurrentPageSearchBox();
            e.Handled = true;
        }
        else if (e.Key == Key.F5)
        {
            if (_vm.SelectedNavIndex == 9)
                await _vm.RefreshHistoryAsync();
            else if (_vm.CanStart)
                await _vm.RunScanAsync(ScanMode.Full);
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _vm.IsBusy)
        {
            _vm.CancelScan();
            e.Handled = true;
        }
    }

    private void FocusCurrentPageSearchBox()
    {
        switch (_vm.SelectedNavIndex)
        {
            case 2: RuntimeSearchTextBox.Focus(); RuntimeSearchTextBox.SelectAll(); break;
            case 4: DeviceSearchTextBox.Focus(); DeviceSearchTextBox.SelectAll(); break;
            case 6: PortSearchTextBox.Focus(); PortSearchTextBox.SelectAll(); break;
            case 7: EventSearchTextBox.Focus(); EventSearchTextBox.SelectAll(); break;
            case 8: ReportSearchTextBox.Focus(); ReportSearchTextBox.SelectAll(); break;
            case 9: HistorySearchTextBox.Focus(); HistorySearchTextBox.SelectAll(); break;
            case 11: HealthSearchTextBox.Focus(); HealthSearchTextBox.SelectAll(); break;
            case 13: AudioSearchTextBox.Focus(); AudioSearchTextBox.SelectAll(); break;
            default: OpenGlobalSearch(); break;
        }
    }

    private void OnOpenGlobalSearchClick(object sender, RoutedEventArgs e) => OpenGlobalSearch();

    private void OpenGlobalSearch()
    {
        var dlg = new GlobalSearchWindow(_vm.CurrentSnapshot, _vm.IsEnglishUi) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.SelectedHit is null)
            return;

        var hit = dlg.SelectedHit;
        _vm.ApplyGlobalSearchSelection(hit.TargetNavIndex, hit.FilterKeyword);
        SelectTreeItemByIndex(hit.TargetNavIndex);
    }

    private void OnClearRuntimeSearchClick(object sender, RoutedEventArgs e) => _vm.ClearRuntimeSearch();

    private void OnRuntimeSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _vm.ClearRuntimeSearch();
            e.Handled = true;
        }
    }

    private async void OnFastScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Fast);
    private async void OnFullScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Full);
    private async void OnDeepScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Deep);
    private async void OnTargetedScanClick(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedNavIndex != 3)
        {
            _vm.PrepareTargetedScanScope();
            return;
        }
        await _vm.RunScanAsync(ScanMode.Targeted);
    }
    private void OnOpenUsbHotPlugClick(object sender, RoutedEventArgs e)
    {
        var dlg = new UsbHotPlugTestWindow(new NativeUsbHubClient(), _vm.SoftwareVersionDisplay, _vm.IsEnglishUi)
        {
            Owner = this
        };
        dlg.ShowDialog();
        if (dlg.LastSession is not null)
            _lastHotPlugSession = dlg.LastSession;
    }
    private void OnOpenHardwareAcceptanceClick(object sender, RoutedEventArgs e)
    {
        var dlg = new HardwareAcceptanceWindow(
            _vm.CurrentSnapshot,
            _lastHotPlugSession,
            new NativeUsbHubClient(),
            _vm.SoftwareVersionDisplay,
            _vm.IsEnglishUi)
        {
            Owner = this
        };
        dlg.ShowDialog();
        if (dlg.HotPlugSession is not null)
            _lastHotPlugSession = dlg.HotPlugSession;
    }
    private void OnCancelClick(object sender, RoutedEventArgs e) => _vm.CancelScan();
    private async void OnExportShareableClick(object sender, RoutedEventArgs e) => await _vm.ExportShareableCopyAsync();
    private void OnOpenReportsFolderClick(object sender, RoutedEventArgs e) => _vm.OpenReportsFolder();
    private void OnOpenLastRawClick(object sender, RoutedEventArgs e) => _vm.OpenLastRawReport();
    private void OnOpenLastShareableClick(object sender, RoutedEventArgs e) => _vm.OpenLastShareableReport();
    private void OnStatusPathDoubleClick(object sender, MouseButtonEventArgs e) => _vm.OpenLastRawReport();
    private void OnSelectAllModulesClick(object sender, RoutedEventArgs e) => _vm.SelectAllModules();
    private void OnClearAllModulesClick(object sender, RoutedEventArgs e) => _vm.ClearAllModules();
    private void OnSaveSettingsClick(object sender, RoutedEventArgs e) => _vm.SaveSettings();
    private void OnBrowseReportsDirClick(object sender, RoutedEventArgs e)
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog
        {
            Title = _vm.IsEnglishUi ? "Select Reports Output Folder" : "选择报告输出目录",
            InitialDirectory = System.IO.Directory.Exists(_vm.ReportsDirDisplay) ? _vm.ReportsDirDisplay : _vm.PortableRootDisplay
        };
        if (dlg.ShowDialog(this) == true)
            _vm.SetCustomReportsDirectory(dlg.FolderName);
    }

    private void OnResetReportsDirClick(object sender, RoutedEventArgs e) => _vm.ResetDefaultReportsDirectory();
    private void OnSelectNetworkAdapterClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is NetworkAdapterRow row)
            _vm.SelectNetworkAdapter(row);
    }

    private void OnSelectDisplayMonitorClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is DisplayMonitorCard card)
            _vm.SelectDisplayMonitor(card);
    }

    private void OnSelectEventTopicCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is EventTopicCard card)
            _vm.SelectEventTopicCard(card);
    }

    private void OnSelectSystemHealthTopicCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is SystemHealthTopicCard card)
            _vm.SelectSystemHealthTopicCard(card);
    }

    private void OnSelectAudioDeviceCardClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is AudioDeviceCard card)
            _vm.SelectAudioDeviceCard(card);
    }

    private void OnAudioPageSizeChanged(object sender, SizeChangedEventArgs e)
    {
        _vm.AudioGridColumns = AudioPageOrganizer.ComputeResponsiveColumns(e.NewSize.Width);
    }

    private void OnClearAudioFiltersClick(object sender, RoutedEventArgs e)
    {
        _vm.ClearAudioFilters();
    }

    private void OnCopyAudioNameClick(object sender, RoutedEventArgs e)
        => _vm.CopyAudioDetailValue("Device Name", _vm.SelectedAudioDeviceCard?.Name);

    private void OnCopyAudioIdClick(object sender, RoutedEventArgs e)
        => _vm.CopyAudioDetailValue("Endpoint / Device ID", _vm.SelectedAudioDeviceCard?.DeviceId);

    private void OnCopyAudioFormatClick(object sender, RoutedEventArgs e)
        => _vm.CopyAudioDetailValue("Audio Format", _vm.SelectedAudioDeviceCard?.FormatText);

    private void OnCopyAudioFullDiagnosticClick(object sender, RoutedEventArgs e)
        => _vm.CopyAudioDetailValue("Audio Diagnostic Summary", _vm.SelectedAudioDeviceCard?.DiagnosticCopyText);

    private void OnOverviewRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsRowDoubleClick(sender, e) && _vm.SelectedOverviewRow is { } row && row.TargetNavIndex != 0)
        {
            _vm.SelectedNavIndex = row.TargetNavIndex;
            SelectTreeItemByIndex(row.TargetNavIndex);
        }
    }

    private void OnOpenSelectedEventDetailClick(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedEventLogRow is { } row)
        {
            var win = new EventDetailWindow(row, _vm.IsEnglishUi) { Owner = this };
            win.ShowDialog();
        }
    }

    private void OnEventRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsRowDoubleClick(sender, e) && _vm.SelectedEventLogRow is { } row)
        {
            var win = new EventDetailWindow(row, _vm.IsEnglishUi) { Owner = this };
            win.ShowDialog();
        }
    }

    private static void OpenSystemUriOrTool(string target)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = target,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignore if system settings URI is blocked
        }
    }

    private void OnOpenWindowsNetworkSettingsClick(object sender, RoutedEventArgs e) => OpenSystemUriOrTool("ms-settings:network");
    private void OnOpenNcpaCplClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var sysDir = Environment.GetFolderPath(Environment.SpecialFolder.System);
            if (string.IsNullOrWhiteSpace(sysDir) || !System.IO.Path.IsPathRooted(sysDir))
                return;
            var controlExe = System.IO.Path.Combine(sysDir, "control.exe");
            var ncpaCpl = System.IO.Path.Combine(sysDir, "ncpa.cpl");
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = controlExe,
                Arguments = $"\"{ncpaCpl}\"",
                UseShellExecute = false
            });
        }
        catch
        {
            // Ignore if blocked by policy
        }
    }
    private async void OnEnableUnredactedAgentModeClick(object sender, RoutedEventArgs e) => await _vm.EnableUnredactedAgentModeAsync();
    private void OnRestoreDefaultRedactionClick(object sender, RoutedEventArgs e) => _vm.RestoreDefaultRedaction();

    private void OnImportTxtReportClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = _vm.IsEnglishUi ? "Select WinDevice-Inspector Report (.txt)" : "选择 WinDevice-Inspector 诊断报告 (.txt)",
            Filter = "WinDevice-Inspector Report (*.txt)|*.txt|All Files (*.*)|*.*",
            InitialDirectory = System.IO.Directory.Exists(_vm.ReportsDirDisplay) ? _vm.ReportsDirDisplay : _vm.PortableRootDisplay
        };
        if (dlg.ShowDialog(this) == true)
            _vm.LoadTxtReportIntoReader(dlg.FileName, updateOverview: true, switchToReportsTab: true);
    }

    private void OnViewHistoryInAppClick(object sender, RoutedEventArgs e)
    {
        var path = _vm.ResolveHistoryFilePath(_vm.SelectedHistoryEntry);
        if (!string.IsNullOrWhiteSpace(path))
            _vm.LoadTxtReportIntoReader(path, updateOverview: true, switchToReportsTab: true);
    }

    private async void OnRefreshHistoryClick(object sender, RoutedEventArgs e) => await _vm.RefreshHistoryAsync();
    private void OnCopyAiBriefClick(object sender, RoutedEventArgs e) => _vm.CopyAiBriefToClipboard();
    private void OnOpenHistoryClick(object sender, RoutedEventArgs e) => _vm.OpenSelectedHistoryTxt();
    private void OnLocateHistoryFileClick(object sender, RoutedEventArgs e) => _vm.LocateSelectedHistoryInExplorer();
    private async void OnDeleteHistoryClick(object sender, RoutedEventArgs e) => await _vm.DeleteSelectedHistoryAsync();

    private static bool IsRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not System.Windows.Controls.DataGrid grid || e.OriginalSource is not DependencyObject dep)
            return false;
        return System.Windows.Controls.ItemsControl.ContainerFromElement(grid, dep)
            is System.Windows.Controls.DataGridRow;
    }

    // Diagnostics Center Row Inspection (AIDA64 structured detail inspector)
    private void ShowSelectedModuleDetails()
    {
        var row = _vm.SelectedModuleRow;
        if (row is null) return;
        var win = new ModuleDetailWindow(row, _vm.CurrentSnapshot, _vm.IsEnglishUi) { Owner = this };
        win.ShowDialog();
    }

    private void OnCompareHistoryClick(object sender, RoutedEventArgs e)
    {
        if (_vm.HistoryEntries.Count < 2) return;
        var selected = HistoryDataGrid.SelectedItems.OfType<ScanHistoryEntry>().ToList();
        if (selected.Count == 1)
        {
            MessageBox.Show(this, _vm.Ui.HistoryCompareNeedTwoMsg, _vm.Ui.HistoryCompareBtn,
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        ScanHistoryEntry first, second;
        if (selected.Count >= 2)
        {
            var ordered = selected.OrderBy(x => x.CreatedAtUtc).ToList();
            first = ordered[0];
            second = ordered[^1];
        }
        else
        {
            var ordered = _vm.HistoryEntries.OrderBy(x => x.CreatedAtUtc).ToList();
            first = ordered[^2];
            second = ordered[^1];
        }

        var pathA = _vm.ResolveHistoryFilePath(first);
        var pathB = _vm.ResolveHistoryFilePath(second);
        if (string.IsNullOrWhiteSpace(pathA) || string.IsNullOrWhiteSpace(pathB) ||
            !System.IO.File.Exists(pathA) || !System.IO.File.Exists(pathB))
        {
            MessageBox.Show(this,
                _vm.IsEnglishUi ? "One or both selected report files do not exist on disk." : "所选历史报告文件不存在或已被移除。",
                _vm.Ui.HistoryCompareBtn, MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var win = new ReportDiffWindow(pathA, pathB, _vm.IsEnglishUi, _vm.PortableRootDisplay) { Owner = this };
        win.ShowDialog();
    }

    private void OnDiagnosticsRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsRowDoubleClick(sender, e)) ShowSelectedModuleDetails();
    }

    private void OnDiagnosticsViewDetailsClick(object sender, RoutedEventArgs e) => ShowSelectedModuleDetails();

    private void OnDiagnosticsCopyRowClick(object sender, RoutedEventArgs e)
    {
        var r = _vm.SelectedModuleRow;
        if (r is null) return;
        SafeCopyText($"{r.ChapterLabel}\t{r.ModuleName}\t{r.StatusText}\t{r.DurationText}\t{r.ErrorCount}\t{r.DataSource}");
    }

    // Device Inventory Search, Inspection & Context Menu
    private void OnClearDeviceSearchClick(object sender, RoutedEventArgs e) => _vm.ClearDeviceSearch();
    private void OnToggleDeviceViewClick(object sender, RoutedEventArgs e) => _vm.ToggleDeviceViewMode();

    private void OnDeviceTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (e.NewValue is DeviceInventoryRow row)
            _vm.SelectedDeviceRow = row;
    }

    // Storage & SMART Layout / Disk Selector / DEC-HEX Toggle
    private void OnToggleStorageLayoutClick(object sender, RoutedEventArgs e) => _vm.ToggleStorageLayout();
    private void OnToggleSmartRawFormatClick(object sender, RoutedEventArgs e) => _vm.ToggleSmartRawFormat();

    private void OnSelectStorageDiskClick(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is StorageDiskCard card)
            _vm.SelectStorageDisk(card);
    }

    private void OnDeviceSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _vm.ClearDeviceSearch();
            e.Handled = true;
        }
    }

    private void OnDeviceRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!IsRowDoubleClick(sender, e)) return;
        var d = _vm.SelectedDeviceRow;
        if (d is null) return;
        var summary = $"{d.Name}\n" +
                      $"{_vm.Ui.ColDevCategory}: {d.Category}\n" +
                      $"{_vm.Ui.ColDevStatus}: {d.StatusText}\n" +
                      $"{_vm.Ui.ColDevManufacturer}: {d.Manufacturer}\n" +
                      $"{_vm.Ui.DevPropInstanceId}: {d.DeviceInstanceId}\n" +
                      $"{_vm.Ui.DevPropHardwareId}: {d.HardwareIdSummary}\n" +
                      $"{_vm.Ui.DevPropDriverDetail}: {d.DriverDetailSummary}\n" +
                      $"{_vm.Ui.DevPropClassService}: {d.ClassAndServiceSummary}";
        var dlg = new TextDetailWindow(d.Name, summary, _vm.IsEnglishUi) { Owner = this };
        dlg.ShowDialog();
    }

    private void OnCopyDeviceNameClick(object sender, RoutedEventArgs e) =>
        SafeCopyText(_vm.SelectedDeviceRow?.Name);

    private void OnCopyDeviceHardwareIdClick(object sender, RoutedEventArgs e)
    {
        var d = _vm.SelectedDeviceRow;
        if (d is null) return;
        SafeCopyText($"{d.DeviceInstanceId}{Environment.NewLine}{d.HardwareIdSummary}");
    }

    private void OnCopyDeviceRowClick(object sender, RoutedEventArgs e)
    {
        var d = _vm.SelectedDeviceRow;
        if (d is null) return;
        SafeCopyText($"{d.Name}\t{d.Category}\t{d.StatusText}\t{d.Manufacturer}\t{d.DriverSummary}\t{d.ErrorCodeText}\t{d.DeviceInstanceId}");
    }

    // History Search & Double-Click Open TXT
    private void OnClearHistorySearchClick(object sender, RoutedEventArgs e) => _vm.ClearHistorySearch();

    private void OnHistorySearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            _vm.ClearHistorySearch();
            e.Handled = true;
        }
    }

    private void OnHistoryRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IsRowDoubleClick(sender, e)) _vm.OpenSelectedHistoryTxt();
    }

    // Universal DataGrid Right-Click Copy Helpers
    private static System.Windows.Controls.DataGrid? ResolveOwnerDataGrid(object sender)
    {
        if (sender is System.Windows.Controls.MenuItem mi &&
            mi.Parent is System.Windows.Controls.ContextMenu cm &&
            cm.PlacementTarget is System.Windows.Controls.DataGrid grid)
            return grid;
        return null;
    }

    private void OnGridCopyCellClick(object sender, RoutedEventArgs e)
    {
        var grid = ResolveOwnerDataGrid(sender);
        if (grid is null) return;
        var cellInfo = grid.CurrentCell;
        if (cellInfo.Column is null || cellInfo.Item is null) return;
        var content = cellInfo.Column.GetCellContent(cellInfo.Item);
        if (content is System.Windows.Controls.TextBlock tb)
            SafeCopyText(tb.Text);
        else if (content is System.Windows.Controls.CheckBox cb)
            SafeCopyText(cb.IsChecked?.ToString());
        else if (content is FrameworkElement fe)
        {
            var inner = FindFirstTextBlock(fe);
            SafeCopyText(inner?.Text);
        }
    }

    private static System.Windows.Controls.TextBlock? FindFirstTextBlock(DependencyObject root)
    {
        int count = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is System.Windows.Controls.TextBlock tb) return tb;
            var nested = FindFirstTextBlock(child);
            if (nested is not null) return nested;
        }
        return null;
    }

    private void OnGridCopyRowClick(object sender, RoutedEventArgs e)
    {
        var grid = ResolveOwnerDataGrid(sender);
        if (grid?.SelectedItem is null) return;
        var parts = new List<string>();
        foreach (var col in grid.Columns)
        {
            var cell = col.GetCellContent(grid.SelectedItem);
            if (cell is System.Windows.Controls.TextBlock tb)
                parts.Add(tb.Text);
            else if (cell is System.Windows.Controls.CheckBox cb)
                parts.Add(cb.IsChecked?.ToString() ?? string.Empty);
            else if (cell is FrameworkElement fe && FindFirstTextBlock(fe) is { } inner)
                parts.Add(inner.Text);
        }
        if (parts.Count > 0)
            SafeCopyText(string.Join("\t", parts));
    }

    // Overview Attention Link Jump
    private void OnAttentionLinkClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement fe && fe.Tag is MainViewModel.OverviewAttentionLink link)
        {
            _vm.SelectedNavIndex = link.TargetNavIndex;
            SelectTreeItemByIndex(link.TargetNavIndex);
        }
    }

    // Memory Copy All
    private void OnCopyAllMemoryClick(object sender, RoutedEventArgs e) =>
        SafeCopyText(_vm.BuildAllMemoryCopyText());

    // Runtimes Detail Popup
    private void OnRuntimeRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!IsRowDoubleClick(sender, e) || sender is not System.Windows.Controls.DataGrid grid) return;
        if (grid.SelectedItem is not RuntimeGridRow rt) return;
        var body = $"{rt.Name}\n" +
                   $"{_vm.Ui.ColRtCategory}: {rt.Category}\n" +
                   $"{_vm.Ui.ColRtVersion}: {rt.Version}\n" +
                   $"{_vm.Ui.ColRtArch}: {rt.Architecture}\n" +
                   $"{_vm.Ui.ColRtDate}: {rt.InstallOrUpdateDate}\n" +
                   $"{_vm.Ui.ColRtDateSource}: {rt.DateSource}\n" +
                   $"{_vm.Ui.ColRtLocation}: {rt.InstallLocation}\n" +
                   $"{_vm.Ui.ColRtSource}: {rt.DataSource}";
        new TextDetailWindow(rt.Name, body, _vm.IsEnglishUi) { Owner = this }.ShowDialog();
    }

    // Diagnostics Re-run Issues Only
    private async void OnRetryIssueModulesClick(object sender, RoutedEventArgs e)
    {
        int count = _vm.SelectIssueModulesOnly();
        if (count == 0)
        {
            MessageBox.Show(this,
                _vm.IsEnglishUi ? "All modules succeeded in the last scan — nothing to re-run." : "上次扫描所有模块均已成功，没有需要重跑的异常/受限项。",
                _vm.Ui.RetryIssuesOnlyBtn, MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        await _vm.RunScanAsync(ScanMode.Targeted);
    }

    // Storage Back to Tile Overview
    private void OnBackToStorageTileClick(object sender, RoutedEventArgs e) => _vm.IsStorageTileMode = true;

    // Network Ports Context Menu Copy Actions
    private void OnNetCopyPidClick(object sender, RoutedEventArgs e) => SafeCopyText(_vm.SelectedNetworkPort?.PidText);
    private void OnNetCopyEndpointClick(object sender, RoutedEventArgs e)
    {
        var p = _vm.SelectedNetworkPort;
        if (p is null) return;
        SafeCopyText($"{p.Protocol} {p.LocalEndpoint} -> {p.RemoteEndpoint} ({p.State})");
    }
    private void OnNetCopyProcessPathClick(object sender, RoutedEventArgs e) => SafeCopyText(_vm.SelectedNetworkPort?.ProcessPath);

    // Events Search
    private void OnClearEventSearchClick(object sender, RoutedEventArgs e) => _vm.ClearEventSearch();
    private void OnEventSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { _vm.ClearEventSearch(); e.Handled = true; }
    }

    // System Health Search & Detail Popup
    private void OnClearHealthSearchClick(object sender, RoutedEventArgs e) => _vm.ClearHealthSearch();
    private void OnHealthSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { _vm.ClearHealthSearch(); e.Handled = true; }
    }
    private void OnSystemHealthRowDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (!IsRowDoubleClick(sender, e) || _vm.SelectedSystemHealthRow is not { } row) return;
        var body = $"[{row.Category}] {row.Name}\n{_vm.Ui.ColHealthStatus}: {row.Status}\n{_vm.Ui.ColHealthSource}: {row.Source}\n\n{row.Detail}";
        new TextDetailWindow(row.Name, body, _vm.IsEnglishUi) { Owner = this }.ShowDialog();
    }

    // Reports Reader Search & Quick Copy
    private int _lastReportSearchIdx = -1;
    private void OnCopyReportFullClick(object sender, RoutedEventArgs e) => SafeCopyText(_vm.SelectedReportChapterText);
    private void OnCopyReportSha256Click(object sender, RoutedEventArgs e) => SafeCopyText(_vm.LastRawSha256Full);
    private void OnReportChapterSearchKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) { FindNextInReportChapter(); e.Handled = true; }
        else if (e.Key == Key.Escape) { ReportSearchTextBox.Text = string.Empty; _lastReportSearchIdx = -1; e.Handled = true; }
    }
    private void OnReportFindNextClick(object sender, RoutedEventArgs e) => FindNextInReportChapter();
    private void FindNextInReportChapter()
    {
        string q = ReportSearchTextBox.Text ?? string.Empty;
        string text = ReportChapterTextBox.Text ?? string.Empty;
        if (string.IsNullOrEmpty(q) || string.IsNullOrEmpty(text)) return;
        int start = Math.Clamp(_lastReportSearchIdx + 1, 0, text.Length);
        int idx = text.IndexOf(q, start, StringComparison.OrdinalIgnoreCase);
        if (idx < 0 && start > 0)
            idx = text.IndexOf(q, 0, StringComparison.OrdinalIgnoreCase);
        if (idx >= 0)
        {
            _lastReportSearchIdx = idx;
            ReportChapterTextBox.Focus();
            ReportChapterTextBox.Select(idx, q.Length);
            ReportChapterTextBox.ScrollToLine(ReportChapterTextBox.GetLineIndexFromCharacterIndex(idx));
        }
    }

    // Audio Expand / Collapse All Non-Active Expanders
    private void OnExpandAllAudioClick(object sender, RoutedEventArgs e) => SetAudioExpandersState(true);
    private void OnCollapseAllAudioClick(object sender, RoutedEventArgs e) => SetAudioExpandersState(false);
    private void SetAudioExpandersState(bool expanded)
    {
        AudioDisabledExpander.IsExpanded = expanded;
        AudioDisconnectedExpander.IsExpanded = expanded;
        AudioUnknownExpander.IsExpanded = expanded;
        AudioControllersExpander.IsExpanded = expanded;
        AudioPeripheralsExpander.IsExpanded = expanded;
    }

    // Settings Restart as Administrator (UAC)
    private void OnRestartAsAdminClick(object sender, RoutedEventArgs e)
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exe)) return;
            var psi = new System.Diagnostics.ProcessStartInfo(exe)
            {
                UseShellExecute = true,
                Verb = "runas"
            };
            if (ElevationBootstrapper.TryValidatePortableRootDir(_vm.PortableRootDisplay, out var validRoot) && validRoot is not null)
            {
                psi.WorkingDirectory = validRoot;
                psi.ArgumentList.Add("--portable-root");
                psi.ArgumentList.Add(validRoot);
            }
            psi.ArgumentList.Add("--no-auto-elevate");
            System.Diagnostics.Process.Start(psi);
            Close();
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            // User declined UAC prompt — stay open safely
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, _vm.Ui.RestartAsAdminBtn, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
