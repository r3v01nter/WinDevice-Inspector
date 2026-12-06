using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.ViewModels;

public sealed class SelectableModuleItem : INotifyPropertyChanged
{
    private bool _isSelected = true;

    public SelectableModuleItem(string moduleId, int chapterNumber, string displayNameZh, string displayNameEn)
    {
        ModuleId = moduleId;
        ChapterNumber = chapterNumber;
        DisplayNameZh = displayNameZh;
        DisplayNameEn = displayNameEn;
    }

    public string ModuleId { get; }
    public int ChapterNumber { get; }
    public string DisplayNameZh { get; }
    public string DisplayNameEn { get; }
    public string DisplayLabel => $"[Ch{ChapterNumber:D2}] {DisplayNameZh} | {DisplayNameEn}";

    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected == value) return; _isSelected = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected))); }
    }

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
    private string _currentModuleLabel = "尚未启动扫描 | Ready";
    private string _statusMessage = "就绪 — 点击「全面扫描」或「专项扫描」开始只读诊断 | Ready";
    private string _lastSavedPath = string.Empty;
    private string _lastRawFileName = "尚未生成 | None";
    private string _lastRawMeta = "请先执行扫描以生成原始只读 TXT 报告。";
    private string _lastRawSha256Short = "-";
    private string _lastShareablePath = string.Empty;
    private string _lastShareableMeta = "尚未导出脱敏分享副本（原始报告始终保持独立完整）。";
    private string _historyFilter = string.Empty;
    private string _historyStatusNote = string.Empty;
    private string _deviceSearchText = string.Empty;
    private string _deviceFilterMode = "All";
    private string _deviceInventoryNote = "请先执行包含 PnP 设备模块的扫描以查看真实设备清单。";
    private string _settingsStatusNote = string.Empty;
    private ReportLanguage _language = ReportLanguage.BilingualZhEn;
    private string _themeMode = "Light";
    private DiagnosticScanSnapshot? _lastSnapshot;
    private byte[]? _lastRawBytes;
    private ScanHistoryEntry? _selectedHistoryEntry;

    // Overview real-data fields (strictly empty before first scan — never fabricated)
    private bool _hasScanSnapshot;
    private string _overviewHostOs = "尚未扫描 | Not Scanned Yet";
    private string _overviewCpu = "-";
    private string _overviewGpu = "-";
    private string _overviewMemory = "-";
    private string _overviewMotherboard = "-";
    private string _overviewStorage = "-";
    private string _overviewChipsetBt = "-";
    private string _overviewPowerSecurity = "-";
    private string _overviewLastScanSummary = "首次启动尚未执行扫描。本工具严格只读，不会在启动时自动扫描。";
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
                .Select(c => new SelectableModuleItem(c.ModuleId, c.ChapterNumber, c.DisplayNameZh, c.DisplayNameEn)));
        ModuleStatusRows = new ObservableCollection<ModuleStatusRow>();
        FilteredDevices = new ObservableCollection<DeviceInventoryRow>();
        HistoryEntries = new ObservableCollection<ScanHistoryEntry>();

        LoadPersistedSettings();
    }

    public ObservableCollection<SelectableModuleItem> Modules { get; }
    public ObservableCollection<ModuleStatusRow> ModuleStatusRows { get; }
    public ObservableCollection<DeviceInventoryRow> FilteredDevices { get; }
    public ObservableCollection<ScanHistoryEntry> HistoryEntries { get; }

    public string[] DeviceFilterModes { get; } = ["All", "ProblemOnly", "PresentOnly", "DisabledOnly"];
    public string[] ThemeModes { get; } = ["Light", "SoftDark"];
    public ReportLanguage[] AvailableLanguages { get; } = [ReportLanguage.BilingualZhEn, ReportLanguage.ZhCn, ReportLanguage.EnUs];

    public string PortableRootDisplay => _paths.PortableRoot;
    public string ReportsDirDisplay => _paths.ReportsDirectory;
    public string SettingsPathDisplay => UserSettingsStore.GetSettingsFilePath(_paths);
    public string SoftwareVersionDisplay => "1.0.0 (TASK-0005 Release)";
    public string Ipv6GateNotice => "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)";

    public string PrivilegePillText => _privilege == ExecutionPrivilegeLevel.Administrator
        ? "管理员模式 | Administrator"
        : (_elevationResult.Status == ElevationStatus.UserDeclinedUac
            ? "普通用户（UAC 已拒绝）"
            : "普通用户 | StandardUser");

    public string ElevationBanner => _elevationResult.Status switch
    {
        ElevationStatus.AlreadyElevated => $"当前权限：管理员 (Administrator) · 便携根目录：{_paths.PortableRoot}",
        ElevationStatus.UserDeclinedUac => $"当前权限：普通用户（已拒绝 UAC，部分受限项如 SMART/BitLocker/TPM 将诚实标注 PermissionDenied）",
        ElevationStatus.LaunchFailed or ElevationStatus.ProcessPathUnavailable => $"当前权限：普通用户（提权启动失败：{_elevationResult.ErrorMessage}）",
        _ => $"当前权限：{_privilege} ({_elevationResult.Status}) · 报告目录：{_paths.ReportsDirectory}"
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
        set { if (_deviceFilterMode != value) { _deviceFilterMode = value; OnPropertyChanged(); ApplyDeviceFilter(); } }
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

    private void LoadPersistedSettings()
    {
        var loaded = _settingsStore.Load(_paths);
        _themeMode = loaded.ThemeMode;
        _language = loaded.ReportLanguage;
        _redactHostname = loaded.RedactHostname;
        _redactUsernameAndPaths = loaded.RedactUsernameAndPaths;
        _redactSerialNumbers = loaded.RedactSerialNumbers;
        _redactMacAddresses = loaded.RedactMacAddresses;
        _redactIpv4Addresses = loaded.RedactIpv4Addresses;
        _redactPnpUniqueInstances = loaded.RedactPnpUniqueInstances;
        _applyThemeCallback(string.Equals(_themeMode, "SoftDark", StringComparison.OrdinalIgnoreCase));
    }

    public void SaveSettings()
    {
        var dto = new UserAppSettings
        {
            ThemeMode = ThemeMode,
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
            ? $"设置已保存至本地便携配置 | Settings saved: {result.SettingsFilePath}"
            : $"设置保存失败（当前会话仍生效）| Save failed: {result.ErrorMessage}";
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
            StatusMessage = $"无法打开报告目录 | Failed to open reports folder: {ex.Message}";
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
                StatusMessage = "请至少选择一个专项模块 | Please select at least one module.";
                return;
            }
        }

        SelectedNavIndex = 1; // Switch to Diagnostics Center for live progress
        IsBusy = true;
        ProgressPercent = 0;
        CurrentModuleLabel = "等待确认并初始化采集器... | Waiting for confirmation...";
        StatusMessage = "正在等待用户确认只读扫描... | Waiting for scan confirmation...";
        ModuleStatusRows.Clear();
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<ScanProgressUpdate>(u =>
            {
                ProgressPercent = u.TotalCount > 0 ? Math.Min(99, (int)Math.Round(100.0 * u.CompletedCount / u.TotalCount)) : 0;
                CurrentModuleLabel = $"[{u.CompletedCount}/{u.TotalCount}] {u.DisplayName} ({u.StatusText})";
                StatusMessage = $"正在只读采集：{u.DisplayName} ({u.CompletedCount}/{u.TotalCount})";
            });

            var outcome = await _engine.ExecuteAsync(
                mode, selected, _privilege, _paths.PortableRoot, SoftwareVersionDisplay,
                progress, _cts.Token, BuildElevationSummary());

            if (outcome.CancelledByUser || outcome.Snapshot is null)
            {
                CurrentModuleLabel = "扫描已取消 | Cancelled";
                StatusMessage = "扫描已取消 | Scan cancelled.";
                return;
            }

            _lastSnapshot = outcome.Snapshot;
            PopulateUiFromSnapshot(outcome.Snapshot);

            var fileName = _generator.BuildFileName(outcome.Snapshot, _language);
            _lastRawBytes = _generator.GenerateUtf8BomCrlfBytes(outcome.Snapshot, _language);

            var save = await _store.SaveReportAsync(_paths, fileName, _lastRawBytes, _fallbackPrompt, _cts.Token);
            ProgressPercent = 100;
            CurrentModuleLabel = $"扫描完成（耗时 {outcome.Snapshot.DurationMs} ms）| Completed";

            if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
            {
                var sha = Convert.ToHexString(SHA256.HashData(_lastRawBytes)).ToLowerInvariant();
                LastSavedPath = save.SavedFilePath;
                LastRawFileName = Path.GetFileName(save.SavedFilePath);
                LastRawSha256Short = sha[..16] + "...";
                LastRawMeta = $"模式：{outcome.Snapshot.ScanMode} · 大小：{_lastRawBytes.Length:N0} B · 时间：{outcome.Snapshot.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 原始证据受保护";
                StatusMessage = $"原始报告已保存 | Raw report saved: {save.SavedFilePath}";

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
                StatusMessage = $"保存失败 | Save failed: {save.FailureReason}";
            }
        }
        catch (ScanOperationCanceledException ex)
        {
            CurrentModuleLabel = $"已取消 ({ex.ActualExecutionState})";
            StatusMessage = $"扫描已取消 ({ex.ActualExecutionState}) | {ex.Message}";
        }
        catch (OperationCanceledException)
        {
            CurrentModuleLabel = "扫描已取消 | Cancelled";
            StatusMessage = "扫描已取消 | Scan cancelled.";
        }
        catch (Exception ex)
        {
            CurrentModuleLabel = "扫描发生异常 | Error";
            StatusMessage = $"扫描异常 | Scan error: {ex.Message}";
        }
        finally
        {
            _cts?.Dispose();
            _cts = null;
            IsBusy = false;
        }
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

        OverviewHostOs = $"{snap.ComputerName} · {basic?.OsCaption ?? "OS 未采集"} (Build {basic?.OsBuildNumber ?? "?"})";
        OverviewCpu = basic?.CpuName is not null
            ? $"{basic.CpuName} ({basic.CpuCores?.ToString() ?? "?"}C / {basic.CpuLogicalProcessors?.ToString() ?? "?"}T)"
            : "未采集 | Not Collected";
        OverviewGpu = gpu is not null && !gpu.Adapters.IsEmpty
            ? string.Join(" / ", gpu.Adapters.Select(a => a.Name ?? "GPU").Take(2))
            : "未采集 | Not Collected";
        OverviewMemory = basic?.TotalPhysicalMemoryBytes is ulong memBytes
            ? $"{memBytes / (1024.0 * 1024 * 1024):F1} GB ({basic.MemoryModules.Length} DIMMs)"
            : "未采集 | Not Collected";
        OverviewMotherboard = basic is not null
            ? $"{basic.BaseboardManufacturer ?? "?"} {basic.BaseboardProduct ?? "?"} · BIOS {basic.BiosVersion ?? "?"} ({basic.FirmwareType ?? "?"})"
            : "未采集 | Not Collected";
        OverviewStorage = storage is not null
            ? $"{storage.PhysicalDisks.Length} 块物理磁盘 · {storage.Volumes.Length} 个卷"
            : "未采集 | Not Collected";
        OverviewChipsetBt = $"芯片组：{basic?.ChipsetSummary ?? "未采集"} | 蓝牙：{basic?.BluetoothSummary ?? "未采集"}";
        OverviewPowerSecurity = $"电源计划：{pwr?.ActivePowerPlanName ?? "未采集"} ({pwr?.PowerSettings.Length ?? 0} 项子设置) | SecureBoot={sec?.SecureBootEnabled?.ToString() ?? "未知"} · TPM={sec?.TpmEnabled?.ToString() ?? "未知"}";

        StatSuccessCount = snap.ModuleResults.Count(m => m.Status == CollectionItemStatus.Success);
        StatPartialCount = snap.ModuleResults.Count(m => m.Status == CollectionItemStatus.Partial);
        StatIssueCount = snap.ModuleResults.Count(m => m.Status is CollectionItemStatus.Failed or CollectionItemStatus.PermissionDenied or CollectionItemStatus.Unavailable or CollectionItemStatus.Unsupported);
        StatNotRunCount = snap.ModuleResults.Count(m => m.Status is CollectionItemStatus.NotRun or CollectionItemStatus.NotFound);
        OverviewLastScanSummary = $"最近扫描：{snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 模式：{snap.ScanMode} · 耗时：{snap.DurationMs} ms · 成功 {StatSuccessCount} / 部分 {StatPartialCount} / 受限或异常 {StatIssueCount} / 未执行 {StatNotRunCount}";

        ModuleStatusRows.Clear();
        foreach (var m in snap.ModuleResults.OrderBy(x => x.ChapterNumber).ThenBy(x => x.ModuleId, StringComparer.Ordinal))
        {
            ModuleStatusRows.Add(new ModuleStatusRow(
                $"Ch{m.ChapterNumber:D2}",
                $"{m.DisplayNameZh} | {m.DisplayNameEn}",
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
            DeviceInventoryNote = "本次扫描未包含 PnP 设备模块（Ch06）。";
        }
    }

    private void ApplyDeviceFilter()
    {
        FilteredDevices.Clear();
        if (_allDevices.Count == 0)
        {
            DeviceInventoryNote = "尚未采集 PnP 设备数据。";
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

        DeviceInventoryNote = $"显示 {FilteredDevices.Count} / {_allDevices.Count} 台 PnP 设备（支持搜索名称/类别/厂商/驱动）";
    }

    public async Task ExportShareableCopyAsync()
    {
        if (!CanExportShareable || _lastSnapshot is null || _lastRawBytes is null) return;

        var ok = await _confirmDialog(
            "导出脱敏分享副本确认 | Confirm Shareable Export",
            "原始报告将保持原样不被覆盖。\n注意：受 TASK-0003-AUDIT-R7 安全门禁限制，自动 IPv6 脱敏当前处于关闭状态（NOT VERIFIED），分享前请人工复核 IPv6 信息。\n\n是否继续生成独立分享副本？");
        if (!ok) return;

        var policy = BuildRedactionPolicy();
        var res = _redactor.CreateShareableRedactedCopy(_lastRawBytes, _lastSnapshot, policy);
        var shareName = "SHAREABLE_" + _generator.BuildFileName(_lastSnapshot, _language);
        var sharePaths = _paths with { ReportsDirectory = Path.Combine(_paths.ReportsDirectory, "Shareable") };
        var save = await _store.SaveReportAsync(sharePaths, shareName, res.RedactedUtf8BomCrlfBytes, _fallbackPrompt, CancellationToken.None);
        if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
        {
            LastShareablePath = save.SavedFilePath;
            var totalRedacted = res.RedactedCounts.Values.Sum();
            LastShareableMeta = $"已导出独立分享副本：{Path.GetFileName(save.SavedFilePath)} · 替换 {totalRedacted} 处敏感项 · IPv6 自动脱敏=DISABLED";
            StatusMessage = $"分享副本已生成（原始报告未改动）| Shareable copy saved: {save.SavedFilePath}";
            await RefreshHistoryAsync();
        }
        else
        {
            StatusMessage = $"分享副本保存失败 | Shareable save failed: {save.FailureReason}";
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
        HistoryStatusNote = loaded.CorruptIndexQuarantined
            ? $"检测到损坏历史索引并已自动隔离重建（{loaded.Entries.Length} 条）| Corrupt index quarantined & rebuilt."
            : $"共 {loaded.Entries.Length} 条本地历史（只读浏览，绝不触发新扫描）| {loaded.Entries.Length} entries (read-only).";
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
        var ok = await _confirmDialog("删除历史记录 | Delete History", $"确认删除历史条目及对应 TXT 文件？\n{SelectedHistoryEntry.FileName}");
        if (!ok) return;
        await _historyStore.DeleteHistoryEntryAsync(_paths, SelectedHistoryEntry.RelativeReportPath, deleteTxtFile: true, CancellationToken.None);
        await RefreshHistoryAsync();
    }

    public void CancelScan() => _cts?.Cancel();

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
