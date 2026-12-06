using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using WinDeviceInspector.App.Localization;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.ViewModels;

public sealed class SelectableModuleItem : INotifyPropertyChanged
{
    private readonly Func<bool> _isEnglish;
    private bool _isSelected = true;

    public SelectableModuleItem(string moduleId, int chapterNumber, string displayNameZh, string displayNameEn, Func<bool> isEnglish)
    {
        ModuleId = moduleId;
        ChapterNumber = chapterNumber;
        DisplayNameZh = displayNameZh;
        DisplayNameEn = displayNameEn;
        _isEnglish = isEnglish;
    }

    public string ModuleId { get; }
    public int ChapterNumber { get; }
    public string DisplayNameZh { get; }
    public string DisplayNameEn { get; }
    public string DisplayLabel => $"[Ch{ChapterNumber:D2}] {(_isEnglish() ? DisplayNameEn : DisplayNameZh)}";

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected == value) return; _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
    }

    public void NotifyLanguageChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayLabel)));

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class LocalizedOption<T> : INotifyPropertyChanged
{
    private readonly Func<bool> _isEnglish;

    public LocalizedOption(T value, string labelZh, string labelEn, Func<bool> isEnglish)
    {
        Value = value;
        LabelZh = labelZh;
        LabelEn = labelEn;
        _isEnglish = isEnglish;
    }

    public T Value { get; }
    public string LabelZh { get; }
    public string LabelEn { get; }
    public string Display => _isEnglish() ? LabelEn : LabelZh;

    public void NotifyLanguageChanged() =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Display)));

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record ModuleStatusRow(
    string ChapterLabel,
    string ModuleName,
    string StatusText,
    string DurationText,
    int ErrorCount,
    string DataSource);

public sealed record DeviceInventoryRow(
    string Name,
    string Category,
    string StatusText,
    string Manufacturer,
    string DriverSummary,
    string ErrorCodeText,
    string DataSource,
    bool IsPresent,
    bool IsDisabled,
    bool HasProblem);

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly IScanEngine _engine;
    private readonly ITxtReportGenerator _generator;
    private readonly IReportRedactionService _redactor;
    private readonly IPortableReportStore _store;
    private readonly ILocalScanHistoryStore _historyStore;
    private readonly UserSettingsStore _settingsStore;
    private readonly PortablePathInfo _paths;
    private readonly ExecutionPrivilegeLevel _privilege;
    private readonly ElevationAttemptResult _elevationResult;
    private readonly Func<string, string, Task<string?>> _fallbackPrompt;
    private readonly Func<string, string, Task<bool>> _confirmDialog;
    private readonly Action<bool> _applyThemeCallback;

    private readonly List<DeviceInventoryRow> _allDevices = [];

    private CancellationTokenSource? _cts;
    private int _selectedNavIndex;
    private bool _isBusy;
    private int _progressPercent;
    private string _currentModuleLabel = string.Empty;
    private string _statusMessage = string.Empty;
    private string _lastSavedPath = string.Empty;
    private string _lastRawFileName = string.Empty;
    private string _lastRawMeta = string.Empty;
    private string _lastRawSha256Short = "-";
    private string _lastShareablePath = string.Empty;
    private string _lastShareableMeta = string.Empty;
    private string _historyFilter = string.Empty;
    private string _historyStatusNote = string.Empty;
    private string _deviceSearchText = string.Empty;
    private string _deviceFilterMode = "All";
    private string _deviceInventoryNote = string.Empty;
    private string _settingsStatusNote = string.Empty;
    private ReportLanguage _language = ReportLanguage.BilingualZhEn;
    private string _themeMode = "Light";
    private string _uiLanguage = "ZhCn";
    private DiagnosticScanSnapshot? _lastSnapshot;
    private byte[]? _lastRawBytes;
    private int _lastShareableRedactedCount;
    private int _lastHistoryCount;
    private bool _lastHistoryQuarantined;
    private ScanHistoryEntry? _selectedHistoryEntry;

    // Overview real-data fields (strictly empty before first scan — never fabricated)
    private bool _hasScanSnapshot;
    private string _overviewHostOs = string.Empty;
    private string _overviewCpu = "-";
    private string _overviewGpu = "-";
    private string _overviewMemory = "-";
    private string _overviewMotherboard = "-";
    private string _overviewStorage = "-";
    private string _overviewChipsetBt = "-";
    private string _overviewPowerSecurity = "-";
    private string _overviewLastScanSummary = string.Empty;
    private int _statSuccessCount;
    private int _statPartialCount;
    private int _statIssueCount;
    private int _statNotRunCount;

    // Interactive RedactionPolicy toggles (IPv6 hard-disabled per TASK-0003-AUDIT-R7)
    private bool _redactHostname = true;
    private bool _redactUsernameAndPaths = true;
    private bool _redactSerialNumbers = true;
    private bool _redactMacAddresses = true;
    private bool _redactIpv4Addresses = true;
    private bool _redactPnpUniqueInstances = true;

    public MainViewModel(
        IScanEngine engine,
        ITxtReportGenerator generator,
        IReportRedactionService redactor,
        IPortableReportStore store,
        ILocalScanHistoryStore historyStore,
        UserSettingsStore settingsStore,
        PortablePathInfo paths,
        ExecutionPrivilegeLevel privilege,
        ElevationAttemptResult elevationResult,
        IEnumerable<IDiagnosticCollectorModule> collectors,
        Func<string, string, Task<string?>> fallbackPrompt,
        Func<string, string, Task<bool>> confirmDialog,
        Action<bool> applyThemeCallback)
    {
        _engine = engine;
        _generator = generator;
        _redactor = redactor;
        _store = store;
        _historyStore = historyStore;
        _settingsStore = settingsStore;
        _paths = paths;
        _privilege = privilege;
        _elevationResult = elevationResult;
        _fallbackPrompt = fallbackPrompt;
        _confirmDialog = confirmDialog;
        _applyThemeCallback = applyThemeCallback;

        Modules = new ObservableCollection<SelectableModuleItem>(
            collectors.OrderBy(c => c.ChapterNumber).ThenBy(c => c.ModuleId, StringComparer.Ordinal)
                .Select(c => new SelectableModuleItem(c.ModuleId, c.ChapterNumber, c.DisplayNameZh, c.DisplayNameEn, () => IsEnglishUi)));
        ModuleStatusRows = new ObservableCollection<ModuleStatusRow>();
        FilteredDevices = new ObservableCollection<DeviceInventoryRow>();
        HistoryEntries = new ObservableCollection<ScanHistoryEntry>();

        DeviceFilterOptions =
        [
            new("All", "全部设备", "All Devices", () => IsEnglishUi),
            new("ProblemOnly", "仅异常设备", "Problems Only", () => IsEnglishUi),
            new("PresentOnly", "仅已连接", "Present Only", () => IsEnglishUi),
            new("DisabledOnly", "仅已禁用", "Disabled Only", () => IsEnglishUi)
        ];
        UiLanguageOptions =
        [
            new("ZhCn", "简体中文", "Simplified Chinese", () => IsEnglishUi),
            new("EnUs", "English", "English", () => IsEnglishUi)
        ];
        ThemeOptions =
        [
            new("Light", "浅色 (Light)", "Light", () => IsEnglishUi),
            new("SoftDark", "柔和暗色 (SoftDark)", "Soft Dark", () => IsEnglishUi)
        ];
        ReportLanguageOptions =
        [
            new(ReportLanguage.BilingualZhEn, "中英双语 (推荐)", "Bilingual (Zh + En)", () => IsEnglishUi),
            new(ReportLanguage.ZhCn, "仅简体中文", "Chinese Only", () => IsEnglishUi),
            new(ReportLanguage.EnUs, "仅英文", "English Only", () => IsEnglishUi)
        ];

        LoadPersistedSettings();
        ResetLocalizedPlaceholderTexts();
    }

    public UiLocalizer Ui { get; } = new();
    public bool IsEnglishUi => Ui.IsEnglish;

    public ObservableCollection<SelectableModuleItem> Modules { get; }
    public ObservableCollection<ModuleStatusRow> ModuleStatusRows { get; }
    public ObservableCollection<DeviceInventoryRow> FilteredDevices { get; }
    public ObservableCollection<ScanHistoryEntry> HistoryEntries { get; }

    public LocalizedOption<string>[] DeviceFilterOptions { get; }
    public LocalizedOption<string>[] UiLanguageOptions { get; }
    public LocalizedOption<string>[] ThemeOptions { get; }
    public LocalizedOption<ReportLanguage>[] ReportLanguageOptions { get; }

    public string PortableRootDisplay => _paths.PortableRoot;
    public string ReportsDirDisplay => _paths.ReportsDirectory;
    public string SettingsPathDisplay => UserSettingsStore.GetSettingsFilePath(_paths);
    public string SoftwareVersionDisplay => IsEnglishUi ? "v1.0.0 (TASK-0005 Release)" : "v1.0.0（TASK-0005 正式版）";
    public string Ipv6GateNotice => IsEnglishUi
        ? "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)"
        : "IPv6 自动脱敏门禁：已禁用（DISABLED · 待 TASK-0003-AUDIT-R7 审查通过前锁定关闭）";

    private string T(string zh, string en) => IsEnglishUi ? en : zh;

    public string PrivilegePillText => _privilege == ExecutionPrivilegeLevel.Administrator
        ? T("管理员模式", "Administrator")
        : (_elevationResult.Status == ElevationStatus.UserDeclinedUac
            ? T("普通用户（UAC 已拒绝）", "StandardUser (UAC Declined)")
            : T("普通用户", "StandardUser"));

    public string ElevationBanner => _elevationResult.Status switch
    {
        ElevationStatus.AlreadyElevated => T(
            $"当前权限：管理员 · 便携根目录：{_paths.PortableRoot}",
            $"Privilege: Administrator · Portable Root: {_paths.PortableRoot}"),
        ElevationStatus.UserDeclinedUac => T(
            "当前权限：普通用户（已拒绝 UAC，受限项如 SMART/BitLocker/TPM 将诚实标注 PermissionDenied）",
            "Privilege: StandardUser (UAC Declined; restricted items like SMART/BitLocker/TPM report PermissionDenied)"),
        ElevationStatus.LaunchFailed or ElevationStatus.ProcessPathUnavailable => T(
            $"当前权限：普通用户（提权启动失败：{_elevationResult.ErrorMessage}）",
            $"Privilege: StandardUser (Elevation failed: {_elevationResult.ErrorMessage})"),
        _ => T(
            $"当前权限：{_privilege} ({_elevationResult.Status}) · 报告目录：{_paths.ReportsDirectory}",
            $"Privilege: {_privilege} ({_elevationResult.Status}) · Reports: {_paths.ReportsDirectory}")
    };

    // Navigation state (0..6)
    public int SelectedNavIndex
    {
        get => _selectedNavIndex;
        set
        {
            if (_selectedNavIndex == value) return;
            _selectedNavIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOverviewVisible));
            OnPropertyChanged(nameof(IsDiagnosticsVisible));
            OnPropertyChanged(nameof(IsDevicesVisible));
            OnPropertyChanged(nameof(IsReportsVisible));
            OnPropertyChanged(nameof(IsHistoryVisible));
            OnPropertyChanged(nameof(IsSettingsVisible));
            OnPropertyChanged(nameof(IsAboutVisible));
        }
    }

    public bool IsOverviewVisible => _selectedNavIndex == 0;
    public bool IsDiagnosticsVisible => _selectedNavIndex == 1;
    public bool IsDevicesVisible => _selectedNavIndex == 2;
    public bool IsReportsVisible => _selectedNavIndex == 3;
    public bool IsHistoryVisible => _selectedNavIndex == 4;
    public bool IsSettingsVisible => _selectedNavIndex == 5;
    public bool IsAboutVisible => _selectedNavIndex == 6;

    public bool IsBusy { get => _isBusy; private set { if (_isBusy != value) { _isBusy = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanStart)); OnPropertyChanged(nameof(CanExportShareable)); OnPropertyChanged(nameof(CanOpenLastRaw)); } } }
    public bool CanStart => !IsBusy;
    public bool CanExportShareable => !IsBusy && _lastSnapshot is not null && _lastRawBytes is not null;
    public bool CanOpenLastRaw => !string.IsNullOrWhiteSpace(_lastSavedPath) && File.Exists(_lastSavedPath);
    public bool CanOpenLastShareable => !string.IsNullOrWhiteSpace(_lastShareablePath) && File.Exists(_lastShareablePath);

    public int ProgressPercent { get => _progressPercent; private set { if (_progressPercent != value) { _progressPercent = value; OnPropertyChanged(); } } }
    public string CurrentModuleLabel { get => _currentModuleLabel; private set { if (_currentModuleLabel != value) { _currentModuleLabel = value; OnPropertyChanged(); } } }
    public string StatusMessage { get => _statusMessage; private set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } } }
    public string LastSavedPath { get => _lastSavedPath; private set { if (_lastSavedPath != value) { _lastSavedPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanOpenLastRaw)); } } }
    public string LastRawFileName { get => _lastRawFileName; private set { if (_lastRawFileName != value) { _lastRawFileName = value; OnPropertyChanged(); } } }
    public string LastRawMeta { get => _lastRawMeta; private set { if (_lastRawMeta != value) { _lastRawMeta = value; OnPropertyChanged(); } } }
    public string LastRawSha256Short { get => _lastRawSha256Short; private set { if (_lastRawSha256Short != value) { _lastRawSha256Short = value; OnPropertyChanged(); } } }
    public string LastShareablePath { get => _lastShareablePath; private set { if (_lastShareablePath != value) { _lastShareablePath = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanOpenLastShareable)); } } }
    public string LastShareableMeta { get => _lastShareableMeta; private set { if (_lastShareableMeta != value) { _lastShareableMeta = value; OnPropertyChanged(); } } }
    public string HistoryStatusNote { get => _historyStatusNote; private set { if (_historyStatusNote != value) { _historyStatusNote = value; OnPropertyChanged(); } } }
    public string DeviceInventoryNote { get => _deviceInventoryNote; private set { if (_deviceInventoryNote != value) { _deviceInventoryNote = value; OnPropertyChanged(); } } }
    public string SettingsStatusNote { get => _settingsStatusNote; private set { if (_settingsStatusNote != value) { _settingsStatusNote = value; OnPropertyChanged(); } } }

    public string HistoryFilter
    {
        get => _historyFilter;
        set { if (_historyFilter != value) { _historyFilter = value; OnPropertyChanged(); _ = RefreshHistoryAsync(); } }
    }

    public string DeviceSearchText
    {
        get => _deviceSearchText;
        set { if (_deviceSearchText != value) { _deviceSearchText = value; OnPropertyChanged(); ApplyDeviceFilter(); } }
    }

    public string DeviceFilterMode
    {
        get => _deviceFilterMode;
        set { if (_deviceFilterMode != value && !string.IsNullOrWhiteSpace(value)) { _deviceFilterMode = value; OnPropertyChanged(); ApplyDeviceFilter(); } }
    }

    public ScanHistoryEntry? SelectedHistoryEntry { get => _selectedHistoryEntry; set { if (_selectedHistoryEntry != value) { _selectedHistoryEntry = value; OnPropertyChanged(); } } }

    // Overview bound properties
    public bool HasScanSnapshot { get => _hasScanSnapshot; private set { if (_hasScanSnapshot != value) { _hasScanSnapshot = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowOverviewEmptyState)); } } }
    public bool ShowOverviewEmptyState => !HasScanSnapshot;
    public string OverviewHostOs { get => _overviewHostOs; private set { if (_overviewHostOs != value) { _overviewHostOs = value; OnPropertyChanged(); } } }
    public string OverviewCpu { get => _overviewCpu; private set { if (_overviewCpu != value) { _overviewCpu = value; OnPropertyChanged(); } } }
    public string OverviewGpu { get => _overviewGpu; private set { if (_overviewGpu != value) { _overviewGpu = value; OnPropertyChanged(); } } }
    public string OverviewMemory { get => _overviewMemory; private set { if (_overviewMemory != value) { _overviewMemory = value; OnPropertyChanged(); } } }
    public string OverviewMotherboard { get => _overviewMotherboard; private set { if (_overviewMotherboard != value) { _overviewMotherboard = value; OnPropertyChanged(); } } }
    public string OverviewStorage { get => _overviewStorage; private set { if (_overviewStorage != value) { _overviewStorage = value; OnPropertyChanged(); } } }
    public string OverviewChipsetBt { get => _overviewChipsetBt; private set { if (_overviewChipsetBt != value) { _overviewChipsetBt = value; OnPropertyChanged(); } } }
    public string OverviewPowerSecurity { get => _overviewPowerSecurity; private set { if (_overviewPowerSecurity != value) { _overviewPowerSecurity = value; OnPropertyChanged(); } } }
    public string OverviewLastScanSummary { get => _overviewLastScanSummary; private set { if (_overviewLastScanSummary != value) { _overviewLastScanSummary = value; OnPropertyChanged(); } } }
    public int StatSuccessCount { get => _statSuccessCount; private set { if (_statSuccessCount != value) { _statSuccessCount = value; OnPropertyChanged(); } } }
    public int StatPartialCount { get => _statPartialCount; private set { if (_statPartialCount != value) { _statPartialCount = value; OnPropertyChanged(); } } }
    public int StatIssueCount { get => _statIssueCount; private set { if (_statIssueCount != value) { _statIssueCount = value; OnPropertyChanged(); } } }
    public int StatNotRunCount { get => _statNotRunCount; private set { if (_statNotRunCount != value) { _statNotRunCount = value; OnPropertyChanged(); } } }

    // Settings bound properties
    public bool RedactHostname { get => _redactHostname; set { if (_redactHostname != value) { _redactHostname = value; OnPropertyChanged(); } } }
    public bool RedactUsernameAndPaths { get => _redactUsernameAndPaths; set { if (_redactUsernameAndPaths != value) { _redactUsernameAndPaths = value; OnPropertyChanged(); } } }
    public bool RedactSerialNumbers { get => _redactSerialNumbers; set { if (_redactSerialNumbers != value) { _redactSerialNumbers = value; OnPropertyChanged(); } } }
    public bool RedactMacAddresses { get => _redactMacAddresses; set { if (_redactMacAddresses != value) { _redactMacAddresses = value; OnPropertyChanged(); } } }
    public bool RedactIpv4Addresses { get => _redactIpv4Addresses; set { if (_redactIpv4Addresses != value) { _redactIpv4Addresses = value; OnPropertyChanged(); } } }
    public bool RedactPnpUniqueInstances { get => _redactPnpUniqueInstances; set { if (_redactPnpUniqueInstances != value) { _redactPnpUniqueInstances = value; OnPropertyChanged(); } } }

    public ReportLanguage Language
    {
        get => _language;
        set { if (_language != value) { _language = value; OnPropertyChanged(); } }
    }

    public string ThemeMode
    {
        get => _themeMode;
        set
        {
            if (_themeMode == value || string.IsNullOrWhiteSpace(value)) return;
            _themeMode = value;
            OnPropertyChanged();
            _applyThemeCallback(string.Equals(_themeMode, "SoftDark", StringComparison.OrdinalIgnoreCase));
        }
    }

    public string UiLanguage
    {
        get => _uiLanguage;
        set
        {
            var normalized = UserSettingsStore.NormalizeUiLanguage(value);
            if (_uiLanguage == normalized) return;
            _uiLanguage = normalized;
            OnPropertyChanged();
            ApplyUiLanguageState();
        }
    }

    public void ToggleUiLanguage() =>
        UiLanguage = string.Equals(_uiLanguage, "EnUs", StringComparison.OrdinalIgnoreCase) ? "ZhCn" : "EnUs";

    private void ApplyUiLanguageState()
    {
        Ui.SetLanguage(string.Equals(_uiLanguage, "EnUs", StringComparison.OrdinalIgnoreCase));
        foreach (var m in Modules) m.NotifyLanguageChanged();
        foreach (var o in DeviceFilterOptions) o.NotifyLanguageChanged();
        foreach (var o in UiLanguageOptions) o.NotifyLanguageChanged();
        foreach (var o in ThemeOptions) o.NotifyLanguageChanged();
        foreach (var o in ReportLanguageOptions) o.NotifyLanguageChanged();

        OnPropertyChanged(nameof(IsEnglishUi));
        OnPropertyChanged(nameof(PrivilegePillText));
        OnPropertyChanged(nameof(ElevationBanner));
        OnPropertyChanged(nameof(SoftwareVersionDisplay));
        OnPropertyChanged(nameof(Ipv6GateNotice));

        if (_lastSnapshot is not null)
        {
            PopulateUiFromSnapshot(_lastSnapshot);
            if (_lastRawBytes is not null && !string.IsNullOrWhiteSpace(_lastSavedPath))
                UpdateRawReportMetadata(_lastSnapshot, _lastRawBytes, _lastSavedPath);
            if (!string.IsNullOrWhiteSpace(_lastShareablePath))
                UpdateShareableMetadata(_lastShareablePath, _lastShareableRedactedCount);
            else
                LastShareableMeta = T("尚未导出脱敏分享副本（原始报告始终保持独立完整）。", "No shareable redacted copy exported yet (raw report stays intact).");

            if (!IsBusy)
            {
                CurrentModuleLabel = T($"扫描完成（耗时 {_lastSnapshot.DurationMs} ms）", $"Completed ({_lastSnapshot.DurationMs} ms)");
                StatusMessage = !string.IsNullOrWhiteSpace(_lastSavedPath)
                    ? T($"原始报告已保存：{_lastSavedPath}", $"Raw report saved: {_lastSavedPath}")
                    : T("就绪", "Ready");
            }
        }
        else
        {
            ResetLocalizedPlaceholderTexts();
        }

        UpdateHistoryStatusNote(_lastHistoryCount, _lastHistoryQuarantined);
        if (!string.IsNullOrEmpty(SettingsStatusNote)) SettingsStatusNote = string.Empty;
    }

    private void ResetLocalizedPlaceholderTexts()
    {
        CurrentModuleLabel = T("尚未启动扫描", "Ready to Scan");
        StatusMessage = T("就绪 — 点击「全面扫描」或「专项扫描」开始只读诊断", "Ready — Click Full Scan or Targeted Scan to begin");
        LastRawFileName = T("尚未生成", "None Generated");
        LastRawMeta = T("请先执行扫描以生成原始只读 TXT 报告。", "Run a scan first to generate the raw read-only TXT report.");
        LastShareableMeta = T("尚未导出脱敏分享副本（原始报告始终保持独立完整）。", "No shareable redacted copy exported yet (raw report stays intact).");
        DeviceInventoryNote = T("请先执行包含 PnP 设备模块的扫描以查看真实设备清单。", "Run a scan including PnP devices to inspect the device inventory.");
        OverviewHostOs = T("尚未扫描", "Not Scanned Yet");
        OverviewLastScanSummary = T(
            "首次启动尚未执行扫描。本工具严格只读，不会在启动时自动扫描。",
            "No scan run yet. This tool is strictly read-only and never scans automatically on startup.");
    }

    private void LoadPersistedSettings()
    {
        var loaded = _settingsStore.Load(_paths);
        _themeMode = loaded.ThemeMode;
        _uiLanguage = loaded.UiLanguage;
        _language = loaded.ReportLanguage;
        _redactHostname = loaded.RedactHostname;
        _redactUsernameAndPaths = loaded.RedactUsernameAndPaths;
        _redactSerialNumbers = loaded.RedactSerialNumbers;
        _redactMacAddresses = loaded.RedactMacAddresses;
        _redactIpv4Addresses = loaded.RedactIpv4Addresses;
        _redactPnpUniqueInstances = loaded.RedactPnpUniqueInstances;
        _applyThemeCallback(string.Equals(_themeMode, "SoftDark", StringComparison.OrdinalIgnoreCase));
        Ui.SetLanguage(string.Equals(_uiLanguage, "EnUs", StringComparison.OrdinalIgnoreCase));
        foreach (var m in Modules) m.NotifyLanguageChanged();
        foreach (var o in DeviceFilterOptions) o.NotifyLanguageChanged();
        foreach (var o in UiLanguageOptions) o.NotifyLanguageChanged();
        foreach (var o in ThemeOptions) o.NotifyLanguageChanged();
        foreach (var o in ReportLanguageOptions) o.NotifyLanguageChanged();
    }

    public void SaveSettings()
    {
        var dto = new UserAppSettings
        {
            ThemeMode = ThemeMode,
            UiLanguage = UiLanguage,
            ReportLanguage = Language,
            RedactHostname = RedactHostname,
            RedactUsernameAndPaths = RedactUsernameAndPaths,
            RedactSerialNumbers = RedactSerialNumbers,
            RedactMacAddresses = RedactMacAddresses,
            RedactIpv4Addresses = RedactIpv4Addresses,
            RedactPnpUniqueInstances = RedactPnpUniqueInstances,
            AllowIpv6AutoRedaction = false
        };

        var result = _settingsStore.Save(_paths, dto);
        SettingsStatusNote = result.Succeeded
            ? T($"设置已保存至本地便携配置：{result.SettingsFilePath}", $"Settings saved: {result.SettingsFilePath}")
            : T($"设置保存失败（当前会话仍生效）：{result.ErrorMessage}", $"Save failed (active this session): {result.ErrorMessage}");
    }

    public RedactionPolicy BuildRedactionPolicy() => new()
    {
        RedactHostname = RedactHostname,
        RedactUsernameAndPaths = RedactUsernameAndPaths,
        RedactSerialNumbers = RedactSerialNumbers,
        RedactMacAddresses = RedactMacAddresses,
        RedactIpv4Addresses = RedactIpv4Addresses,
        RedactPnpUniqueInstances = RedactPnpUniqueInstances,
        AllowIpv6AutoRedaction = false
    };

    public void SelectAllModules() { foreach (var m in Modules) m.IsSelected = true; }
    public void ClearAllModules() { foreach (var m in Modules) m.IsSelected = false; }

    public void OpenReportsFolder()
    {
        try
        {
            Directory.CreateDirectory(_paths.ReportsDirectory);
            Process.Start(new ProcessStartInfo { FileName = _paths.ReportsDirectory, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"无法打开报告目录：{ex.Message}", $"Failed to open reports folder: {ex.Message}");
        }
    }

    public void OpenLastRawReport()
    {
        if (CanOpenLastRaw)
            Process.Start(new ProcessStartInfo { FileName = _lastSavedPath, UseShellExecute = true });
    }

    public void OpenLastShareableReport()
    {
        if (CanOpenLastShareable)
            Process.Start(new ProcessStartInfo { FileName = _lastShareablePath, UseShellExecute = true });
    }

    public ElevationAttemptSummary BuildElevationSummary() => new()
    {
        StatusName = _elevationResult.Status.ToString(),
        IsElevated = _privilege == ExecutionPrivilegeLevel.Administrator,
        UacDeclined = _elevationResult.Status == ElevationStatus.UserDeclinedUac,
        NativeErrorCode = _elevationResult.NativeErrorCode,
        HResult = _elevationResult.HResult,
        ErrorMessage = _elevationResult.ErrorMessage
    };

    public async Task RunScanAsync(ScanMode mode)
    {
        if (IsBusy) return;
        IReadOnlySet<string>? selected = null;
        if (mode == ScanMode.Targeted)
        {
            selected = Modules.Where(m => m.IsSelected).Select(m => m.ModuleId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (selected.Count == 0)
            {
                StatusMessage = T("请至少选择一个专项模块。", "Please select at least one module.");
                return;
            }
        }

        SelectedNavIndex = 1; // Switch to Diagnostics Center for live progress
        IsBusy = true;
        ProgressPercent = 0;
        CurrentModuleLabel = T("等待确认并初始化采集器...", "Waiting for confirmation...");
        StatusMessage = T("正在等待用户确认只读扫描...", "Waiting for scan confirmation...");
        ModuleStatusRows.Clear();
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<ScanProgressUpdate>(u =>
            {
                ProgressPercent = u.TotalCount > 0 ? Math.Min(99, (int)Math.Round(100.0 * u.CompletedCount / u.TotalCount)) : 0;
                CurrentModuleLabel = $"[{u.CompletedCount}/{u.TotalCount}] {u.DisplayName} ({u.StatusText})";
                StatusMessage = T($"正在只读采集：{u.DisplayName} ({u.CompletedCount}/{u.TotalCount})", $"Collecting read-only: {u.DisplayName} ({u.CompletedCount}/{u.TotalCount})");
            });

            var outcome = await _engine.ExecuteAsync(
                mode, selected, _privilege, _paths.PortableRoot, SoftwareVersionDisplay,
                progress, _cts.Token, BuildElevationSummary());

            if (outcome.CancelledByUser || outcome.Snapshot is null)
            {
                CurrentModuleLabel = T("扫描已取消", "Scan Cancelled");
                StatusMessage = T("扫描已取消。", "Scan cancelled.");
                return;
            }

            _lastSnapshot = outcome.Snapshot;
            PopulateUiFromSnapshot(outcome.Snapshot);

            var fileName = _generator.BuildFileName(outcome.Snapshot, _language);
            _lastRawBytes = _generator.GenerateUtf8BomCrlfBytes(outcome.Snapshot, _language);

            var save = await _store.SaveReportAsync(_paths, fileName, _lastRawBytes, _fallbackPrompt, _cts.Token);
            ProgressPercent = 100;
            CurrentModuleLabel = T($"扫描完成（耗时 {outcome.Snapshot.DurationMs} ms）", $"Completed ({outcome.Snapshot.DurationMs} ms)");

            if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
            {
                var sha = Convert.ToHexString(SHA256.HashData(_lastRawBytes)).ToLowerInvariant();
                LastSavedPath = save.SavedFilePath;
                UpdateRawReportMetadata(outcome.Snapshot, _lastRawBytes, save.SavedFilePath);
                StatusMessage = T($"原始报告已保存：{save.SavedFilePath}", $"Raw report saved: {save.SavedFilePath}");

                var rel = Path.GetRelativePath(_paths.PortableRoot, save.SavedFilePath);
                await _historyStore.RecordSavedReportAsync(_paths, new ScanHistoryEntry
                {
                    ScanId = outcome.Snapshot.ScanId.ToString("D"),
                    RelativeReportPath = rel,
                    FileName = Path.GetFileName(save.SavedFilePath),
                    CreatedAtUtc = outcome.Snapshot.EndedAtUtc,
                    ScanModeText = outcome.Snapshot.ScanMode.ToString(),
                    PrivilegeText = outcome.Snapshot.Privilege.ToString(),
                    Sha256Hex = sha,
                    ByteLength = _lastRawBytes.Length,
                    IsShareableCopy = false
                }, CancellationToken.None);
                await RefreshHistoryAsync();
            }
            else
            {
                StatusMessage = T($"保存失败：{save.FailureReason}", $"Save failed: {save.FailureReason}");
            }
        }
        catch (ScanOperationCanceledException ex)
        {
            CurrentModuleLabel = T($"已取消 ({ex.ActualExecutionState})", $"Cancelled ({ex.ActualExecutionState})");
            StatusMessage = T($"扫描已取消 ({ex.ActualExecutionState})：{ex.Message}", $"Scan cancelled ({ex.ActualExecutionState}): {ex.Message}");
        }
        catch (OperationCanceledException)
        {
            CurrentModuleLabel = T("扫描已取消", "Scan Cancelled");
            StatusMessage = T("扫描已取消。", "Scan cancelled.");
        }
        catch (Exception ex)
        {
            CurrentModuleLabel = T("扫描发生异常", "Scan Error");
            StatusMessage = T($"扫描异常：{ex.Message}", $"Scan error: {ex.Message}");
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
    }

    private void UpdateRawReportMetadata(DiagnosticScanSnapshot snap, byte[] rawBytes, string savedPath)
    {
        var sha = Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant();
        LastRawFileName = Path.GetFileName(savedPath);
        LastRawSha256Short = T($"SHA-256 前缀：{sha[..16]}...", $"SHA-256 Prefix: {sha[..16]}...");
        LastRawMeta = T(
            $"模式：{snap.ScanMode} · 大小：{rawBytes.Length:N0} B · 时间：{snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 原始证据受保护",
            $"Mode: {snap.ScanMode} · Size: {rawBytes.Length:N0} B · Ended: {snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · Raw Evidence Protected");
    }

    private void UpdateShareableMetadata(string savedPath, int redactedCount)
    {
        LastShareableMeta = T(
            $"已导出独立分享副本：{Path.GetFileName(savedPath)} · 替换 {redactedCount} 处敏感项 · IPv6 自动脱敏=DISABLED",
            $"Exported Shareable Copy: {Path.GetFileName(savedPath)} · Redacted {redactedCount} items · IPv6 Auto-Redaction=DISABLED");
    }

    private void PopulateUiFromSnapshot(DiagnosticScanSnapshot snap)
    {
        HasScanSnapshot = true;

        var basic = snap.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var gpu = snap.ModuleResults.Select(r => r.ParsedData).OfType<GpuSnapshotDto>().FirstOrDefault();
        var storage = snap.ModuleResults.Select(r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
        var pnp = snap.ModuleResults.Select(r => r.ParsedData).OfType<PnpDevicesSnapshotDto>().FirstOrDefault();
        var drv = snap.ModuleResults.Select(r => r.ParsedData).OfType<DriverSnapshotDto>().FirstOrDefault();
        var pwr = snap.ModuleResults.Select(r => r.ParsedData).OfType<PowerAndBatterySnapshotDto>().FirstOrDefault();
        var sec = snap.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSecuritySnapshotDto>().FirstOrDefault();

        OverviewHostOs = $"{snap.ComputerName} · {basic?.OsCaption ?? T("OS 未采集", "OS Not Collected")} (Build {basic?.OsBuildNumber ?? "?"})";
        OverviewCpu = basic?.CpuName is not null
            ? $"{basic.CpuName} ({basic.CpuCores?.ToString() ?? "?"}C / {basic.CpuLogicalProcessors?.ToString() ?? "?"}T)"
            : T("未采集", "Not Collected");
        OverviewGpu = gpu is not null && !gpu.Adapters.IsEmpty
            ? string.Join(" / ", gpu.Adapters.Select(a => a.Name ?? "GPU").Take(2))
            : T("未采集", "Not Collected");
        OverviewMemory = basic?.TotalPhysicalMemoryBytes is ulong memBytes
            ? $"{memBytes / (1024.0 * 1024 * 1024):F1} GB ({basic.MemoryModules.Length} DIMMs)"
            : T("未采集", "Not Collected");
        OverviewMotherboard = basic is not null
            ? $"{basic.BaseboardManufacturer ?? "?"} {basic.BaseboardProduct ?? "?"} · BIOS {basic.BiosVersion ?? "?"} ({basic.FirmwareType ?? "?"})"
            : T("未采集", "Not Collected");
        OverviewStorage = storage is not null
            ? T($"{storage.PhysicalDisks.Length} 块物理磁盘 · {storage.Volumes.Length} 个卷", $"{storage.PhysicalDisks.Length} Physical Disks · {storage.Volumes.Length} Volumes")
            : T("未采集", "Not Collected");
        OverviewChipsetBt = T(
            $"芯片组：{basic?.ChipsetSummary ?? "未采集"} | 蓝牙：{basic?.BluetoothSummary ?? "未采集"}",
            $"Chipset: {basic?.ChipsetSummary ?? "Not Collected"} | Bluetooth: {basic?.BluetoothSummary ?? "Not Collected"}");
        OverviewPowerSecurity = T(
            $"电源计划：{pwr?.ActivePowerPlanName ?? "未采集"} ({pwr?.PowerSettings.Length ?? 0} 项子设置) | SecureBoot={sec?.SecureBootEnabled?.ToString() ?? "未知"} · TPM={sec?.TpmEnabled?.ToString() ?? "未知"}",
            $"Power Plan: {pwr?.ActivePowerPlanName ?? "Not Collected"} ({pwr?.PowerSettings.Length ?? 0} settings) | SecureBoot={sec?.SecureBootEnabled?.ToString() ?? "Unknown"} · TPM={sec?.TpmEnabled?.ToString() ?? "Unknown"}");

        StatSuccessCount = snap.ModuleResults.Count(m => m.Status == CollectionItemStatus.Success);
        StatPartialCount = snap.ModuleResults.Count(m => m.Status == CollectionItemStatus.Partial);
        StatIssueCount = snap.ModuleResults.Count(m => m.Status is CollectionItemStatus.Failed or CollectionItemStatus.PermissionDenied or CollectionItemStatus.Unavailable or CollectionItemStatus.Unsupported);
        StatNotRunCount = snap.ModuleResults.Count(m => m.Status is CollectionItemStatus.NotRun or CollectionItemStatus.NotFound);
        OverviewLastScanSummary = T(
            $"最近扫描：{snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 模式：{snap.ScanMode} · 耗时：{snap.DurationMs} ms · 成功 {StatSuccessCount} / 部分 {StatPartialCount} / 受限或异常 {StatIssueCount} / 未执行 {StatNotRunCount}",
            $"Latest Scan: {snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · Mode: {snap.ScanMode} · Duration: {snap.DurationMs} ms · Success {StatSuccessCount} / Partial {StatPartialCount} / Issues {StatIssueCount} / NotRun {StatNotRunCount}");

        ModuleStatusRows.Clear();
        foreach (var m in snap.ModuleResults.OrderBy(x => x.ChapterNumber).ThenBy(x => x.ModuleId, StringComparer.Ordinal))
        {
            ModuleStatusRows.Add(new ModuleStatusRow(
                $"Ch{m.ChapterNumber:D2}",
                IsEnglishUi ? m.DisplayNameEn : m.DisplayNameZh,
                m.NotRunReason != NotRunReason.None ? $"{m.Status} ({m.NotRunReason})" : m.Status.ToString(),
                $"{m.DurationMs} ms",
                m.Errors.Length,
                m.DataSource));
        }

        // Populate Device Inventory from PnP + Driver cross-lookup
        _allDevices.Clear();
        var drvLookup = new Dictionary<string, DriverInventoryRecord>(StringComparer.OrdinalIgnoreCase);
        if (drv is not null)
        {
            foreach (var d in drv.Drivers)
            {
                if (!string.IsNullOrWhiteSpace(d.DeviceInstanceId) && !drvLookup.ContainsKey(d.DeviceInstanceId))
                    drvLookup[d.DeviceInstanceId] = d;
            }
        }

        if (pnp is not null)
        {
            foreach (var d in pnp.Devices)
            {
                DriverInventoryRecord? matchedDrv = null;
                if (!string.IsNullOrWhiteSpace(d.DeviceInstanceId))
                    drvLookup.TryGetValue(d.DeviceInstanceId, out matchedDrv);

                var drvVer = matchedDrv?.DriverVersion ?? d.DriverVersion;
                var drvProv = matchedDrv?.DriverProvider ?? d.DriverProvider;
                var drvSummary = !string.IsNullOrWhiteSpace(drvVer) ? $"{drvProv ?? "?"} ({drvVer})" : (drvProv ?? "-");
                var statusText = d.ProblemCode is int pc and > 0
                    ? $"Problem ({pc})"
                    : (d.IsDisabled ? "Disabled" : (d.IsPresent == true ? "Present" : (d.IsPresent == false ? "NonPresent" : "Unknown")));

                _allDevices.Add(new DeviceInventoryRow(
                    Name: d.Name ?? "(Unnamed Device)",
                    Category: d.Category,
                    StatusText: statusText,
                    Manufacturer: d.Manufacturer ?? "-",
                    DriverSummary: drvSummary,
                    ErrorCodeText: d.ProblemCode?.ToString() ?? "None",
                    DataSource: "CfgMgr32 + CIM",
                    IsPresent: d.IsPresent == true,
                    IsDisabled: d.IsDisabled,
                    HasProblem: d.ProblemCode is > 0));
            }
            ApplyDeviceFilter();
        }
        else
        {
            FilteredDevices.Clear();
            DeviceInventoryNote = T("本次扫描未包含 PnP 设备模块（Ch06）。", "Current scan did not include the PnP Devices module (Ch06).");
        }
    }

    private void ApplyDeviceFilter()
    {
        FilteredDevices.Clear();
        if (_allDevices.Count == 0)
        {
            DeviceInventoryNote = T("尚未采集 PnP 设备数据。", "No PnP device inventory collected yet.");
            return;
        }

        var q = _deviceSearchText?.Trim() ?? string.Empty;
        foreach (var item in _allDevices)
        {
            bool modeMatch = _deviceFilterMode switch
            {
                "ProblemOnly" => item.HasProblem,
                "PresentOnly" => item.IsPresent,
                "DisabledOnly" => item.IsDisabled,
                _ => true
            };
            if (!modeMatch) continue;

            if (!string.IsNullOrEmpty(q) &&
                !item.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Category.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Manufacturer.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.DriverSummary.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            FilteredDevices.Add(item);
        }

        DeviceInventoryNote = T(
            $"显示 {FilteredDevices.Count} / {_allDevices.Count} 台 PnP 设备（支持搜索名称/类别/厂商/驱动）",
            $"Showing {FilteredDevices.Count} / {_allDevices.Count} PnP devices (filter by name, category, manufacturer, or driver)");
    }

    public async Task ExportShareableCopyAsync()
    {
        if (!CanExportShareable || _lastSnapshot is null || _lastRawBytes is null) return;

        var ok = await _confirmDialog(
            T("导出脱敏分享副本确认", "Confirm Shareable Redacted Export"),
            T(
                "原始报告将保持原样不被覆盖。\n注意：受 TASK-0003-AUDIT-R7 安全门禁限制，自动 IPv6 脱敏当前处于关闭状态（NOT VERIFIED），分享前请人工复核 IPv6 信息。\n\n是否继续生成独立分享副本？",
                "The raw report will remain unmodified.\nNotice: IPv6 Auto-Redaction is DISABLED per TASK-0003-AUDIT-R7 (NOT VERIFIED). Please review IPv6 values manually before sharing.\n\nContinue exporting shareable copy?"));
        if (!ok) return;

        var policy = BuildRedactionPolicy();
        var res = _redactor.CreateShareableRedactedCopy(_lastRawBytes, _lastSnapshot, policy);
        var shareName = "SHAREABLE_" + _generator.BuildFileName(_lastSnapshot, _language);
        var sharePaths = _paths with { ReportsDirectory = Path.Combine(_paths.ReportsDirectory, "Shareable") };
        var save = await _store.SaveReportAsync(sharePaths, shareName, res.RedactedUtf8BomCrlfBytes, _fallbackPrompt, CancellationToken.None);
        if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
        {
            LastShareablePath = save.SavedFilePath;
            _lastShareableRedactedCount = res.RedactedCounts.Values.Sum();
            UpdateShareableMetadata(save.SavedFilePath, _lastShareableRedactedCount);
            StatusMessage = T($"分享副本已生成（原始报告未改动）：{save.SavedFilePath}", $"Shareable copy saved (raw unchanged): {save.SavedFilePath}");
            await RefreshHistoryAsync();
        }
        else
        {
            StatusMessage = T($"分享副本保存失败：{save.FailureReason}", $"Shareable save failed: {save.FailureReason}");
        }
    }

    public async Task RefreshHistoryAsync()
    {
        var loaded = await _historyStore.LoadHistoryAsync(_paths, CancellationToken.None);
        HistoryEntries.Clear();
        var filter = _historyFilter?.Trim() ?? string.Empty;
        foreach (var entry in loaded.Entries)
        {
            if (string.IsNullOrEmpty(filter) ||
                entry.FileName.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                entry.ScanModeText.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                entry.PrivilegeText.Contains(filter, StringComparison.OrdinalIgnoreCase))
            {
                HistoryEntries.Add(entry);
            }
        }
        _lastHistoryCount = loaded.Entries.Length;
        _lastHistoryQuarantined = loaded.CorruptIndexQuarantined;
        UpdateHistoryStatusNote(_lastHistoryCount, _lastHistoryQuarantined);
    }

    private void UpdateHistoryStatusNote(int count, bool quarantined)
    {
        HistoryStatusNote = quarantined
            ? T($"检测到损坏历史索引并已自动隔离重建（{count} 条）", $"Corrupt index quarantined and rebuilt ({count} entries).")
            : T($"共 {count} 条本地历史（只读浏览，绝不触发新扫描）", $"{count} local history entries (read-only browsing, never triggers a scan).");
    }

    public void OpenSelectedHistoryTxt()
    {
        if (SelectedHistoryEntry is null) return;
        var full = LocalScanHistoryStore.ResolveSafePathInsideRoot(_paths.PortableRoot, SelectedHistoryEntry.RelativeReportPath);
        if (full is not null && File.Exists(full))
            Process.Start(new ProcessStartInfo { FileName = full, UseShellExecute = true });
    }

    public async Task DeleteSelectedHistoryAsync()
    {
        if (SelectedHistoryEntry is null) return;
        var ok = await _confirmDialog(
            T("删除历史记录确认", "Delete History Entry"),
            T($"确认删除历史条目及对应 TXT 文件？\n{SelectedHistoryEntry.FileName}", $"Delete history entry and its TXT report file?\n{SelectedHistoryEntry.FileName}"));
        if (!ok) return;
        await _historyStore.DeleteHistoryEntryAsync(_paths, SelectedHistoryEntry.RelativeReportPath, deleteTxtFile: true, CancellationToken.None);
        await RefreshHistoryAsync();
    }

    public void CancelScan() => _cts?.Cancel();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
