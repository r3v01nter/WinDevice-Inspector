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

    internal static IDiagnosticCollectorModule[] CreateDefaultCollectors(Func<bool>? skipUsbSmartPassThrough = null)
    {
        var cim = new WindowsCimSystemQueryClient();
        var cfgMgr = new NativeCfgMgr32Client();
        return
        [
            new BasicSystemAndHardwareCollector(cim),
            new GpuInfoCollector(cim, cfgMgr),
            new PnpDevicesAndDriversCollector(cim, cfgMgr),
            new UsbTopologyCollector(cim, cfgMgr),
            new DriverInventoryCollector(cim),
            new StorageAndDiskCollector(new NativeStorageQueryClient(skipUsbSmartPassThrough)),
            new DisplayInfoCollector(new NativeDisplayClient(cim)),
            new AudioDevicesAndEndpointsCollector(cim, new NativeCoreAudioClient()),
            new NetworkAndConnectionsCollector(new NativeNetworkQueryClient()),
            new WindowsSystemCollector(new NativeWindowsSystemQueryClient()),
            new PowerAndBatteryCollector(new NativePowerClient(cim)),
            new WindowsSecurityCollector(new NativeSecurityQueryClient()),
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
        _vm.PropertyChanged += OnViewModelPropertyChanged;
        _vm.ShareableExportCompleted += OnShareableExportCompleted;
        Loaded += async (_, _) => await _vm.InitializeOnStartupAsync();
    }

    private void OnShareableExportCompleted(string savedPath, int redactedCount)
    {
        var msg = _vm.IsEnglishUi
            ? $"Shareable redacted copy saved (raw report untouched).\n" +
              $"Items redacted: {redactedCount}\n" +
              $"Path: {savedPath}\n\n" +
              $"⚠ IPv6 auto-redaction is DISABLED per TASK-0003-AUDIT-R7. Please review IPv6 addresses before sharing.\n\n" +
              $"Yes = Open file   |   No = Copy path   |   Cancel = Close"
            : $"脱敏分享副本已生成（原始报告未改动）。\n" +
              $"已脱敏替换项数：{redactedCount}\n" +
              $"文件路径：{savedPath}\n\n" +
              $"⚠ 注意：IPv6 自动脱敏当前仍锁定关闭（TASK-0003-AUDIT-R7），外发前请人工复核 IPv6 地址。\n\n" +
              $"「是」= 打开文件   |   「否」= 复制路径   |   「取消」= 关闭";

        var ans = MessageBox.Show(
            this,
            msg,
            _vm.IsEnglishUi ? "Shareable Copy Ready" : "分享副本已生成",
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Information);

        if (ans == MessageBoxResult.Yes)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(savedPath) { UseShellExecute = true }); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, _vm.Ui.DiagExportShareBtn, MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
        else if (ans == MessageBoxResult.No)
        {
            SafeCopyText(savedPath);
        }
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

    private void OnWindowPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.K && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
        {
            OpenGlobalSearch();
            e.Handled = true;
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

    private async void OnFullScanClick(object sender, RoutedEventArgs e) => await _vm.RunScanAsync(ScanMode.Full);
    private async void OnTargetedScanClick(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedNavIndex != 3)
        {
            _vm.PrepareTargetedScanScope();
            return;
        }
        await _vm.RunScanAsync(ScanMode.Targeted);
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
    private void OnOpenNcpaCplClick(object sender, RoutedEventArgs e) => OpenSystemUriOrTool("ncpa.cpl");
    private void OnEnableUnredactedAgentModeClick(object sender, RoutedEventArgs e) => _vm.EnableUnredactedAgentMode();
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
        MessageBox.Show(this, summary, d.Name, MessageBoxButton.OK,
            d.HasProblem ? MessageBoxImage.Warning : MessageBoxImage.Information);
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
}
