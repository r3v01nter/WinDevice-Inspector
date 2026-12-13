using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows.Media;
using WinDeviceInspector.App.Helpers;
using WinDeviceInspector.App.Localization;
using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;

namespace WinDeviceInspector.App.ViewModels;

public sealed class SelectableModuleItem : INotifyPropertyChanged
{
    private readonly Func<bool> _isEnglish;
    private readonly Action? _onSelectionChanged;
    private bool _isSelected = true;

    public SelectableModuleItem(
        string moduleId,
        int chapterNumber,
        string displayNameZh,
        string displayNameEn,
        Func<bool> isEnglish,
        Action? onSelectionChanged = null)
    {
        ModuleId = moduleId;
        ChapterNumber = chapterNumber;
        DisplayNameZh = displayNameZh;
        DisplayNameEn = displayNameEn;
        _isEnglish = isEnglish;
        _onSelectionChanged = onSelectionChanged;
    }

    public string ModuleId { get; }
    public int ChapterNumber { get; }
    public string DisplayNameZh { get; }
    public string DisplayNameEn { get; }

    public string ChapterTag => $"Ch{ChapterNumber:D2}";
    public string DisplayLabel => MainViewModel.CleanModuleDisplayName(_isEnglish() ? DisplayNameEn : DisplayNameZh);
    public string TooltipText => $"{ChapterTag} · {DisplayLabel}";

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
            _onSelectionChanged?.Invoke();
        }
    }

    public void NotifyLanguageChanged()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayLabel)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TooltipText)));
    }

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

public sealed record OverviewSummaryRow(
    ImageSource? Icon,
    string Field,
    string Value);

public sealed record MemoryDimmRow(
    string Slot,
    string Bank,
    string Manufacturer,
    string PartNumber,
    string Capacity,
    string SpeedMHz,
    string MemoryType);

public sealed record RuntimeGridRow(
    string Category,
    string Name,
    string Version,
    string Architecture,
    string InstallOrUpdateDate,
    string DateSource,
    string InstallLocation,
    string DataSource);

public sealed record StorageDiskRow(
    string Disk,
    string Model,
    string Bus,
    string Media,
    string Size,
    string Health,
    string TempC,
    string WearPct,
    string PowerOnHours,
    string PartitionStyle);

public sealed record SmartAttributeGridRow(
    string IdHex,
    string Name,
    string Current,
    string Worst,
    string Threshold,
    string RawValueDec,
    string RawValueHex,
    string RawValue,
    string ReferenceValue,
    string Status);

public sealed class StorageDiskCard : INotifyPropertyChanged
{
    private bool _isSelected;
    public required int DiskNumber { get; init; }
    public required string Model { get; init; }
    public required string CapacityText { get; init; }
    public required string HealthText { get; init; }
    public required string HealthKind { get; init; } // Healthy | Caution | Warning | Unknown
    public required string TempText { get; init; }
    public required string DriveLettersText { get; init; }
    public required string Firmware { get; init; }
    public required string SerialNumber { get; init; }
    public required string BusType { get; init; }
    public required string TransferMode { get; init; }
    public required string Standard { get; init; }
    public required string SupportedFeatures { get; init; }
    public required string PartitionStyle { get; init; }
    public required string RotationRate { get; init; }
    public required string HostReadsText { get; init; }
    public required string HostWritesText { get; init; }
    public required string PowerCyclesText { get; init; }
    public required string PowerOnHoursText { get; init; }
    public required string SmartSource { get; init; }
    public required string LimitationNote { get; init; }
    public required ImmutableArray<SmartAttributeGridRow> Attributes { get; init; }

    public string HeaderTitle => $"{Model} : {CapacityText}";
    public string ButtonTopLine => $"{HealthText}  {TempText}";
    public string ButtonBottomLine => string.IsNullOrWhiteSpace(DriveLettersText) || DriveLettersText == "-"
        ? $"Disk {DiskNumber}"
        : DriveLettersText;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class DeviceCategoryNode : INotifyPropertyChanged
{
    private bool _isExpanded;
    public required string CategoryName { get; init; }
    public ImageSource? ClassIcon { get; init; }
    public int DeviceCount { get; init; }
    public int ProblemCount { get; init; }
    public int DisabledCount { get; init; }
    public bool HasIssues => ProblemCount > 0 || DisabledCount > 0;
    public string DisplayLabel => ProblemCount > 0
        ? $"{CategoryName} ({DeviceCount} · !{ProblemCount})"
        : (DisabledCount > 0 ? $"{CategoryName} ({DeviceCount} · Off:{DisabledCount})" : $"{CategoryName} ({DeviceCount})");

    public ObservableCollection<DeviceInventoryRow> Children { get; } = [];

    public bool IsExpanded
    {
        get => _isExpanded;
        set
        {
            if (_isExpanded == value) return;
            _isExpanded = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed class NetworkAdapterRow : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string Status { get; init; }
    public required bool IsUp { get; init; }
    public required string InterfaceType { get; init; }
    public required string Mac { get; init; }
    public required string SpeedDisplay { get; init; }
    public required string DhcpDisplay { get; init; }
    public required string MtuDisplay { get; init; }
    public required string NetworkCategory { get; init; }
    public required string Manufacturer { get; init; }
    public required string DriverVersion { get; init; }
    public required string DriverDate { get; init; }
    public required string WlanSsid { get; init; }
    public required string WlanBssid { get; init; }
    public required string WlanProtocol { get; init; }
    public required string WlanSecurity { get; init; }
    public required string WlanBandChannel { get; init; }
    public required string WlanSignalDisplay { get; init; }
    public required bool IsWlanConnected { get; init; }
    public required string Ipv4 { get; init; }
    public required string Ipv6 { get; init; }
    public required string LinkLocalIpv6 { get; init; }
    public required string Ipv4Gateway { get; init; }
    public required string Ipv6Gateway { get; init; }
    public required string Ipv4Dns { get; init; }
    public required string Ipv6Dns { get; init; }
    public required string DnsSuffix { get; init; }
    public required string CardSubtitle { get; init; }
    public ImmutableArray<NetworkAdapterBindingInfo> Bindings { get; init; } = ImmutableArray<NetworkAdapterBindingInfo>.Empty;
    public ImmutableArray<NetworkAdapterAdvancedProperty> AdvancedProperties { get; init; } = ImmutableArray<NetworkAdapterAdvancedProperty>.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (_isSelected == value) return;
            _isSelected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
}

public sealed record NetworkPortRow(
    string Protocol,
    string LocalEndpoint,
    string RemoteEndpoint,
    string State,
    string PidText,
    string ProcessName,
    string ProcessPath);

public sealed record NetworkRouteRow(
    string Destination,
    string NextHop,
    string InterfaceIndexText,
    string MetricText);

public sealed record EventLogRow(
    string Topic,
    string TimeUtc,
    string Level,
    string Provider,
    string EventId,
    string Message);

public sealed record SystemHealthRow(
    string Category,
    string Name,
    string Status,
    string Detail,
    string Source);

public sealed record ModuleStatusRow(
    string ChapterLabel,
    string ModuleName,
    string StatusText,
    string StatusKind,
    string DurationText,
    int ErrorCount,
    string DataSource,
    string DetailSummary,
    string FullDetailsText);

public sealed record DeviceInventoryRow(
    string Name,
    ImageSource? ClassIcon,
    string Category,
    string StatusText,
    string StatusKind,
    string Manufacturer,
    string DriverSummary,
    string ErrorCodeText,
    string DataSource,
    string DeviceInstanceId,
    string HardwareIdSummary,
    string DriverDetailSummary,
    string ClassAndServiceSummary,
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
    private readonly List<RuntimeGridRow> _allRuntimes = [];
    private readonly List<NetworkPortRow> _allNetworkPorts = [];

    private CancellationTokenSource? _cts;
    private int _selectedNavIndex;
    private string _runtimeSearchText = string.Empty;
    private string _runtimeInventoryNote = string.Empty;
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
    private bool _autoElevateOnStartup = true;
    private DiagnosticScanSnapshot? _lastSnapshot;
    private byte[]? _lastRawBytes;
    private int _lastShareableRedactedCount;
    private int _lastHistoryCount;
    private bool _lastHistoryQuarantined;
    private ScanHistoryEntry? _selectedHistoryEntry;
    private ModuleStatusRow? _selectedModuleRow;
    private DeviceInventoryRow? _selectedDeviceRow;
    private StorageDiskCard? _selectedStorageDisk;
    private bool _isStorageTileMode;
    private bool _useHexSmartRaw;
    private bool _isDeviceTreeMode = true;
    private LoadedTxtChapter? _selectedReportChapter;
    private string _loadedReportBanner = string.Empty;
    private string _loadedReportMeta = string.Empty;
    private NetworkAdapterRow? _selectedNetworkAdapter;
    private string _portSearchText = string.Empty;
    private string _portStateFilter = "All";
    private string _networkProxySummary = "-";
    private string _networkVpnSummary = "-";
    private string _networkPortsNote = string.Empty;

    // Overview real-data fields (strictly empty before first scan — never fabricated)
    private bool _hasScanSnapshot;
    private string _overviewHostOs = string.Empty;
    private string _overviewCpu = "-";
    private string _overviewGpu = "-";
    private string _overviewMemory = "-";
    private string _overviewMotherboard = "-";
    private string _overviewStorage = "-";
    private string _overviewDisplayAudio = "-";
    private string _overviewChipsetBt = "-";
    private string _overviewNetwork = "-";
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
                .Select(c => new SelectableModuleItem(
                    c.ModuleId,
                    c.ChapterNumber,
                    c.DisplayNameZh,
                    c.DisplayNameEn,
                    () => IsEnglishUi,
                    NotifyModuleSelectionChanged)));
        ModuleStatusRows = new ObservableCollection<ModuleStatusRow>();
        FilteredDevices = new ObservableCollection<DeviceInventoryRow>();
        HistoryEntries = new ObservableCollection<ScanHistoryEntry>();
        OverviewRows = new ObservableCollection<OverviewSummaryRow>();
        MemoryDimmRows = new ObservableCollection<MemoryDimmRow>();
        FilteredRuntimes = new ObservableCollection<RuntimeGridRow>();
        StorageDiskRows = new ObservableCollection<StorageDiskRow>();
        StorageDiskCards = new ObservableCollection<StorageDiskCard>();
        SelectedDiskSmartRows = new ObservableCollection<SmartAttributeGridRow>();
        DeviceCategoryNodes = new ObservableCollection<DeviceCategoryNode>();
        NetworkAdapterRows = new ObservableCollection<NetworkAdapterRow>();
        EventLogRows = new ObservableCollection<EventLogRow>();
        SystemHealthRows = new ObservableCollection<SystemHealthRow>();
        PortFilterOptions =
        [
            new("All", "全部端口与连接", "All Ports & Connections", () => IsEnglishUi),
            new("LISTEN", "仅监听端口 (LISTEN)", "Listening Only", () => IsEnglishUi),
            new("ESTABLISHED", "已建立连接 (ESTABLISHED)", "Established Only", () => IsEnglishUi)
        ];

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

    /// <summary>
    /// Strips internal Stage-E IDs (E01..E99) from UI module labels while keeping backend collector contracts untouched.
    /// </summary>
    internal static string CleanModuleDisplayName(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName)) return string.Empty;
        var trimmed = rawName.Trim();
        if (trimmed.Length > 4 &&
            (trimmed[0] == 'E' || trimmed[0] == 'e') &&
            char.IsAsciiDigit(trimmed[1]) &&
            char.IsAsciiDigit(trimmed[2]) &&
            char.IsWhiteSpace(trimmed[3]))
        {
            trimmed = trimmed[4..].TrimStart();
        }
        return trimmed;
    }

    public UiLocalizer Ui { get; } = new();
    public bool IsEnglishUi => Ui.IsEnglish;

    public ObservableCollection<SelectableModuleItem> Modules { get; }
    public ObservableCollection<ModuleStatusRow> ModuleStatusRows { get; }
    public ObservableCollection<DeviceInventoryRow> FilteredDevices { get; }
    public ObservableCollection<ScanHistoryEntry> HistoryEntries { get; }
    public ObservableCollection<OverviewSummaryRow> OverviewRows { get; }
    public ObservableCollection<MemoryDimmRow> MemoryDimmRows { get; }
    public ObservableCollection<RuntimeGridRow> FilteredRuntimes { get; }
    public ObservableCollection<StorageDiskRow> StorageDiskRows { get; }
    public ObservableCollection<StorageDiskCard> StorageDiskCards { get; }
    public ObservableCollection<SmartAttributeGridRow> SelectedDiskSmartRows { get; }
    public ObservableCollection<DeviceCategoryNode> DeviceCategoryNodes { get; }
    public ObservableCollection<NetworkAdapterRow> NetworkAdapterRows { get; }
    public ObservableCollection<NetworkAdapterBindingInfo> SelectedAdapterBindings { get; } = new();
    public ObservableCollection<NetworkAdapterAdvancedProperty> SelectedAdapterAdvancedProps { get; } = new();
    public ObservableCollection<NetworkPortRow> FilteredNetworkPorts { get; } = new();
    public ObservableCollection<NetworkRouteRow> NetworkRouteRows { get; } = new();
    public LocalizedOption<string>[] PortFilterOptions { get; }

    public NetworkAdapterRow? SelectedNetworkAdapter
    {
        get => _selectedNetworkAdapter;
        set
        {
            if (ReferenceEquals(_selectedNetworkAdapter, value)) return;
            _selectedNetworkAdapter = value;
            foreach (var a in NetworkAdapterRows)
                a.IsSelected = ReferenceEquals(a, value);
            SelectedAdapterBindings.Clear();
            SelectedAdapterAdvancedProps.Clear();
            if (value is not null)
            {
                foreach (var b in value.Bindings) SelectedAdapterBindings.Add(b);
                foreach (var p in value.AdvancedProperties) SelectedAdapterAdvancedProps.Add(p);
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedNetworkAdapter));
            OnPropertyChanged(nameof(ShowNetworkEmptyHint));
            OnPropertyChanged(nameof(SelectedAdapterIsWlan));
        }
    }

    public bool HasSelectedNetworkAdapter => _selectedNetworkAdapter is not null;
    public bool ShowNetworkEmptyHint => NetworkAdapterRows.Count == 0;
    public bool SelectedAdapterIsWlan => _selectedNetworkAdapter?.IsWlanConnected == true;

    public void SelectNetworkAdapter(NetworkAdapterRow? row)
    {
        if (row is not null) SelectedNetworkAdapter = row;
    }

    public string PortSearchText
    {
        get => _portSearchText;
        set
        {
            if (_portSearchText == value) return;
            _portSearchText = value;
            OnPropertyChanged();
            ApplyPortFilter();
        }
    }

    public string PortStateFilter
    {
        get => _portStateFilter;
        set
        {
            if (_portStateFilter == value) return;
            _portStateFilter = value;
            OnPropertyChanged();
            ApplyPortFilter();
        }
    }

    public string NetworkProxySummary { get => _networkProxySummary; private set { if (_networkProxySummary != value) { _networkProxySummary = value; OnPropertyChanged(); } } }
    public string NetworkVpnSummary { get => _networkVpnSummary; private set { if (_networkVpnSummary != value) { _networkVpnSummary = value; OnPropertyChanged(); } } }
    public string NetworkPortsNote { get => _networkPortsNote; private set { if (_networkPortsNote != value) { _networkPortsNote = value; OnPropertyChanged(); } } }

    public StorageDiskCard? SelectedStorageDisk
    {
        get => _selectedStorageDisk;
        set
        {
            if (ReferenceEquals(_selectedStorageDisk, value)) return;
            _selectedStorageDisk = value;
            foreach (var c in StorageDiskCards)
                c.IsSelected = ReferenceEquals(c, value);

            SelectedDiskSmartRows.Clear();
            if (value is not null)
            {
                foreach (var a in value.Attributes)
                    SelectedDiskSmartRows.Add(a with { RawValue = _useHexSmartRaw ? a.RawValueHex : a.RawValueDec });
            }

            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedStorageDisk));
            OnPropertyChanged(nameof(IsStorageDetailMode));
            OnPropertyChanged(nameof(ShowStorageEmptyHint));
            OnPropertyChanged(nameof(SelectedDiskHasNoSmartAttributes));
            OnPropertyChanged(nameof(SelectedDiskHasNormalizedColumns));
            OnPropertyChanged(nameof(SelectedDiskSmartNotice));
        }
    }

    public bool HasSelectedStorageDisk => SelectedStorageDisk is not null;
    public bool IsStorageTileMode
    {
        get => _isStorageTileMode;
        set
        {
            if (_isStorageTileMode == value) return;
            _isStorageTileMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsStorageDetailMode));
            OnPropertyChanged(nameof(StorageLayoutToggleText));
        }
    }
    public bool IsStorageDetailMode => !IsStorageTileMode && HasSelectedStorageDisk;
    public bool ShowStorageEmptyHint => StorageDiskCards.Count == 0;
    public bool SelectedDiskHasNoSmartAttributes => HasSelectedStorageDisk && SelectedDiskSmartRows.Count == 0;
    public bool SelectedDiskHasNormalizedColumns => HasSelectedStorageDisk && SelectedDiskSmartRows.Any(r => r.Current != "-" || r.Worst != "-" || r.Threshold != "-");
    public bool UseHexSmartRaw
    {
        get => _useHexSmartRaw;
        set
        {
            if (_useHexSmartRaw == value) return;
            _useHexSmartRaw = value;
            if (SelectedStorageDisk is not null)
            {
                SelectedDiskSmartRows.Clear();
                foreach (var a in SelectedStorageDisk.Attributes)
                    SelectedDiskSmartRows.Add(a with { RawValue = _useHexSmartRaw ? a.RawValueHex : a.RawValueDec });
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(SmartRawFormatButtonText));
        }
    }
    public string SmartRawFormatButtonText => UseHexSmartRaw
        ? T("原始值: 十六进制 (HEX)", "Raw: HEX")
        : T("原始值: 十进制 (DEC)", "Raw: DEC");
    public void ToggleSmartRawFormat() => UseHexSmartRaw = !UseHexSmartRaw;
    public string SelectedDiskSmartNotice => SelectedStorageDisk?.LimitationNote ?? string.Empty;
    public string StorageLayoutToggleText => IsStorageTileMode
        ? T("切换到单盘详情", "Disk Detail View")
        : T("切换到平铺总览", "Tile Overview");

    public bool IsDeviceTreeMode
    {
        get => _isDeviceTreeMode;
        set
        {
            if (_isDeviceTreeMode == value) return;
            _isDeviceTreeMode = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsDeviceFlatMode));
            OnPropertyChanged(nameof(DeviceViewToggleText));
        }
    }
    public bool IsDeviceFlatMode => !IsDeviceTreeMode;
    public string DeviceViewToggleText => IsDeviceTreeMode
        ? T("切换到扁平列表", "Flat List View")
        : T("切换到分类树", "Category Tree");

    public void SelectStorageDisk(StorageDiskCard? card)
    {
        if (card is null) return;
        SelectedStorageDisk = card;
        if (IsStorageTileMode)
            IsStorageTileMode = false;
    }

    public void ToggleStorageLayout() => IsStorageTileMode = !IsStorageTileMode;
    public void ToggleDeviceViewMode() => IsDeviceTreeMode = !IsDeviceTreeMode;
    public ObservableCollection<EventLogRow> EventLogRows { get; }
    public ObservableCollection<SystemHealthRow> SystemHealthRows { get; }
    public ObservableCollection<LoadedTxtChapter> ReportReaderChapters { get; } = new();

    public LocalizedOption<string>[] DeviceFilterOptions { get; }
    public LocalizedOption<string>[] UiLanguageOptions { get; }
    public LocalizedOption<string>[] ThemeOptions { get; }
    public LocalizedOption<ReportLanguage>[] ReportLanguageOptions { get; }

    public string ModuleScopeHeaderText
    {
        get
        {
            int selected = Modules.Count(m => m.IsSelected);
            return IsEnglishUi
                ? $"Modules (15 Ch · {selected}/{Modules.Count} Selected)"
                : $"模块范围 (15 章 · 已选 {selected}/{Modules.Count})";
        }
    }

    private void NotifyModuleSelectionChanged() => OnPropertyChanged(nameof(ModuleScopeHeaderText));

    public string PortableRootDisplay => _paths.PortableRoot;
    public string ReportsDirDisplay => _paths.ReportsDirectory;
    public string SettingsPathDisplay => UserSettingsStore.GetSettingsFilePath(_paths);
    public string SoftwareVersionDisplay => IsEnglishUi ? "v1.0.0 (TASK-0005 Release)" : "v1.0.0（TASK-0005 正式版）";
    public LoadedTxtChapter? SelectedReportChapter
    {
        get => _selectedReportChapter;
        set
        {
            if (_selectedReportChapter == value) return;
            _selectedReportChapter = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedReportChapterText));
        }
    }

    public string SelectedReportChapterText => _selectedReportChapter?.Content ?? Ui.ReportReaderEmptyHint;
    public bool HasLoadedReportReader => ReportReaderChapters.Count > 0;
    public string LoadedReportBanner { get => _loadedReportBanner; private set { if (_loadedReportBanner != value) { _loadedReportBanner = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasLoadedReportBanner)); } } }
    public bool HasLoadedReportBanner => !string.IsNullOrWhiteSpace(_loadedReportBanner);
    public string LoadedReportMeta { get => _loadedReportMeta; private set { if (_loadedReportMeta != value) { _loadedReportMeta = value; OnPropertyChanged(); } } }

    public bool IsUnredactedAgentMode =>
        !RedactHostname && !RedactUsernameAndPaths && !RedactSerialNumbers &&
        !RedactMacAddresses && !RedactIpv4Addresses && !RedactPnpUniqueInstances;

    public string RedactionModeSummary => IsUnredactedAgentMode
        ? T("当前状态：全量无脱敏（Agent 完整诊断模式）— 所有网络 IP/MAC/主机名/序列号/路径均完整保留，适合本机或交由 AI Agent 排查。",
            "Current Mode: FULL UNREDACTED (AI Agent Diagnostic Mode) — All network IPs, MACs, hostnames, serials & paths are preserved.")
        : T("当前状态：隐私保护模式 — 生成「分享副本」时按下方勾选项自动脱敏（原始报告始终完整保留）。",
            "Current Mode: Privacy Protected — Shareable copies redact checked items below (raw reports always stay unredacted).");

    public string Ipv6GateNotice => IsEnglishUi
        ? "IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)"
        : "IPv6 自动脱敏门禁：已禁用（DISABLED · 待 TASK-0003-AUDIT-R7 审查通过前锁定关闭）";

    private static string FormatSmartReferenceValue(string idHex, string name, string? busType)
    {
        bool isNvme = string.Equals(busType, "NVMe", StringComparison.OrdinalIgnoreCase);
        return idHex.ToUpperInvariant() switch
        {
            "01" when isNvme => "应为 0 (非 0 告警)",
            "02" when isNvme => "正常 < 50°C (≥ 70°C 告警)",
            "03" when isNvme => "≥ 阈值 (通常 100%)",
            "04" when isNvme => "备用空间警戒线",
            "05" when isNvme => "< 90% (健康度 ≥ 10%)",
            "05" => "应为 0 (> 0 存在重映射坏道)",
            "09" or "0B" or "0C" or "06" or "07" or "08" or "0A" or "15" or "F1" or "F2" => "累计使用统计 (仅参考)",
            "0D" when isNvme => "异常掉电累计 (越低越好)",
            "0D" => "正常 < 50°C (≥ 60°C 偏高)",
            "0E" when isNvme => "应为 0 (> 0 介质错误)",
            "0E" => "启停周期累计 (仅参考)",
            "0F" when isNvme => "错误日志累计 (仅参考)",
            "10" or "11" when isNvme => "应为 0 min",
            "BE" or "C2" or "T1" => "正常 < 50°C (≥ 60°C 偏高)",
            "C5" or "C6" or "BB" => "应为 0 (> 0 存在坏扇区)",
            "C7" => "应为 0 (> 0 检查线材/接口)",
            "E7" => "越大越好 (≤ 10% 寿命将尽)",
            "2F" => "ASC=0x00 为正常",
            _ when name.Contains("Uncorrected", StringComparison.OrdinalIgnoreCase) => "应为 0 (> 0 存在未校正错误)",
            _ => "参考当前/阈值"
        };
    }

    private string T(string zh, string en) => IsEnglishUi ? en : zh;

    public ImageSource? PrivilegeIcon => _privilege == ExecutionPrivilegeLevel.Administrator
        ? NativeSystemIconProvider.PrivilegeAdminIcon
        : NativeSystemIconProvider.PrivilegeUserIcon;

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

    // Navigation state (0..10 for AIDA64 TreeView sections)
    public int SelectedNavIndex
    {
        get => _selectedNavIndex;
        set
        {
            if (_selectedNavIndex == value) return;
            _selectedNavIndex = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOverviewVisible));
            OnPropertyChanged(nameof(IsMemoryVisible));
            OnPropertyChanged(nameof(IsRuntimesVisible));
            OnPropertyChanged(nameof(IsDiagnosticsVisible));
            OnPropertyChanged(nameof(IsDevicesVisible));
            OnPropertyChanged(nameof(IsStorageVisible));
            OnPropertyChanged(nameof(IsNetworkVisible));
            OnPropertyChanged(nameof(IsEventsVisible));
            OnPropertyChanged(nameof(IsReportsVisible));
            OnPropertyChanged(nameof(IsHistoryVisible));
            OnPropertyChanged(nameof(IsSettingsVisible));
            OnPropertyChanged(nameof(IsSystemHealthVisible));
        }
    }

    public bool IsOverviewVisible => _selectedNavIndex == 0;
    public bool IsMemoryVisible => _selectedNavIndex == 1;
    public bool IsRuntimesVisible => _selectedNavIndex == 2;
    public bool IsDiagnosticsVisible => _selectedNavIndex == 3;
    public bool IsDevicesVisible => _selectedNavIndex == 4;
    public bool IsStorageVisible => _selectedNavIndex == 5;
    public bool IsNetworkVisible => _selectedNavIndex == 6;
    public bool IsEventsVisible => _selectedNavIndex == 7;
    public bool IsReportsVisible => _selectedNavIndex == 8;
    public bool IsHistoryVisible => _selectedNavIndex == 9;
    public bool IsSettingsVisible => _selectedNavIndex == 10;
    public bool IsSystemHealthVisible => _selectedNavIndex == 11;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (_isBusy == value) return;
            _isBusy = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanStart));
            OnPropertyChanged(nameof(CanExportShareable));
            OnPropertyChanged(nameof(CanOpenLastRaw));
            OnPropertyChanged(nameof(CanDeleteHistory));
        }
    }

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
        set
        {
            if (_historyFilter == value) return;
            _historyFilter = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHistoryFilter));
            _ = RefreshHistoryAsync();
        }
    }

    public bool HasHistoryFilter => !string.IsNullOrEmpty(_historyFilter);
    public void ClearHistorySearch() => HistoryFilter = string.Empty;

    public string RuntimeSearchText
    {
        get => _runtimeSearchText;
        set
        {
            if (_runtimeSearchText == value) return;
            _runtimeSearchText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasRuntimeSearchText));
            ApplyRuntimeFilter();
        }
    }

    public bool HasRuntimeSearchText => !string.IsNullOrEmpty(_runtimeSearchText);
    public void ClearRuntimeSearch() => RuntimeSearchText = string.Empty;
    public string RuntimeInventoryNote { get => _runtimeInventoryNote; private set { if (_runtimeInventoryNote != value) { _runtimeInventoryNote = value; OnPropertyChanged(); } } }

    public string DeviceSearchText
    {
        get => _deviceSearchText;
        set
        {
            if (_deviceSearchText == value) return;
            _deviceSearchText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasDeviceSearchText));
            ApplyDeviceFilter();
        }
    }

    public bool HasDeviceSearchText => !string.IsNullOrEmpty(_deviceSearchText);
    public void ClearDeviceSearch() => DeviceSearchText = string.Empty;

    public string DeviceFilterMode
    {
        get => _deviceFilterMode;
        set { if (_deviceFilterMode != value && !string.IsNullOrWhiteSpace(value)) { _deviceFilterMode = value; OnPropertyChanged(); ApplyDeviceFilter(); } }
    }

    public ScanHistoryEntry? SelectedHistoryEntry
    {
        get => _selectedHistoryEntry;
        set
        {
            if (_selectedHistoryEntry == value) return;
            _selectedHistoryEntry = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedHistoryEntry));
            OnPropertyChanged(nameof(CanDeleteHistory));
        }
    }

    public bool HasSelectedHistoryEntry => _selectedHistoryEntry is not null;
    public bool CanDeleteHistory => !IsBusy && _selectedHistoryEntry is not null;

    public ModuleStatusRow? SelectedModuleRow
    {
        get => _selectedModuleRow;
        set
        {
            if (_selectedModuleRow == value) return;
            _selectedModuleRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedModuleRow));
            OnPropertyChanged(nameof(SelectedModuleDetailLine));
        }
    }

    public bool HasSelectedModuleRow => _selectedModuleRow is not null;

    public string SelectedModuleDetailLine => _selectedModuleRow is not null
        ? _selectedModuleRow.DetailSummary
        : Ui.DiagSelectedHint;

    public DeviceInventoryRow? SelectedDeviceRow
    {
        get => _selectedDeviceRow;
        set
        {
            if (_selectedDeviceRow == value) return;
            _selectedDeviceRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedDevice));
            OnPropertyChanged(nameof(ShowSelectedDeviceEmptyHint));
        }
    }

    public bool HasSelectedDevice => _selectedDeviceRow is not null;
    public bool ShowSelectedDeviceEmptyHint => _selectedDeviceRow is null;

    // Overview bound properties
    public bool HasScanSnapshot { get => _hasScanSnapshot; private set { if (_hasScanSnapshot != value) { _hasScanSnapshot = value; OnPropertyChanged(); OnPropertyChanged(nameof(ShowOverviewEmptyState)); } } }
    public bool ShowOverviewEmptyState => !HasScanSnapshot;
    public string OverviewHostOs { get => _overviewHostOs; private set { if (_overviewHostOs != value) { _overviewHostOs = value; OnPropertyChanged(); } } }
    public string OverviewCpu { get => _overviewCpu; private set { if (_overviewCpu != value) { _overviewCpu = value; OnPropertyChanged(); } } }
    public string OverviewGpu { get => _overviewGpu; private set { if (_overviewGpu != value) { _overviewGpu = value; OnPropertyChanged(); } } }
    public string OverviewMemory { get => _overviewMemory; private set { if (_overviewMemory != value) { _overviewMemory = value; OnPropertyChanged(); } } }
    public string OverviewMotherboard { get => _overviewMotherboard; private set { if (_overviewMotherboard != value) { _overviewMotherboard = value; OnPropertyChanged(); } } }
    public string OverviewStorage { get => _overviewStorage; private set { if (_overviewStorage != value) { _overviewStorage = value; OnPropertyChanged(); } } }
    public string OverviewDisplayAudio { get => _overviewDisplayAudio; private set { if (_overviewDisplayAudio != value) { _overviewDisplayAudio = value; OnPropertyChanged(); } } }
    public string OverviewChipsetBt { get => _overviewChipsetBt; private set { if (_overviewChipsetBt != value) { _overviewChipsetBt = value; OnPropertyChanged(); } } }
    public string OverviewNetwork { get => _overviewNetwork; private set { if (_overviewNetwork != value) { _overviewNetwork = value; OnPropertyChanged(); } } }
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

    public DiagnosticScanSnapshot? CurrentSnapshot => _lastSnapshot;

    public bool AutoElevateOnStartup
    {
        get => _autoElevateOnStartup;
        set { if (_autoElevateOnStartup != value) { _autoElevateOnStartup = value; OnPropertyChanged(); } }
    }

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
        OnPropertyChanged(nameof(ModuleScopeHeaderText));
        OnPropertyChanged(nameof(PrivilegePillText));
        OnPropertyChanged(nameof(ElevationBanner));
        OnPropertyChanged(nameof(SoftwareVersionDisplay));
        OnPropertyChanged(nameof(Ipv6GateNotice));
        OnPropertyChanged(nameof(SelectedModuleDetailLine));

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
        OverviewDisplayAudio = "-";
        OverviewNetwork = "-";
        OverviewLastScanSummary = T(
            "首次启动尚未执行扫描。本工具严格只读，不会在启动时自动扫描。",
            "No scan run yet. This tool is strictly read-only and never scans automatically on startup.");
        RuntimeInventoryNote = T("请先执行扫描以查看已安装的运行库及安装/更新日期。", "Run a scan to inspect installed runtimes and install/update dates.");
        RebuildOverviewRows(runtimeCount: 0);
    }

    private void RebuildOverviewRows(int runtimeCount)
    {
        OverviewRows.Clear();
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.TabOverviewIcon, Ui.CardHostOs, OverviewHostOs));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.CpuIcon, Ui.CardCpu, OverviewCpu));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.GpuIcon, Ui.CardGpu, OverviewGpu));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SystemBoardIcon, Ui.CardMemory, OverviewMemory));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SystemBoardIcon, Ui.CardMotherboard, OverviewMotherboard));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.DiskIcon, Ui.CardStorage, OverviewStorage));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.AudioIcon, Ui.CardDisplayAudio, OverviewDisplayAudio));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.UsbIcon, Ui.CardChipsetBt, OverviewChipsetBt));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.NetIcon, Ui.CardNetwork, OverviewNetwork));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SecurityIcon, Ui.CardPowerSecurity, OverviewPowerSecurity));
        OverviewRows.Add(new OverviewSummaryRow(
            NativeSystemIconProvider.RuntimeIcon,
            Ui.CardRuntimes,
            HasScanSnapshot
                ? T($"已检出 {runtimeCount} 项 (VC++ / .NET / WebView2 / DirectX / Toolchain)", $"{runtimeCount} detected (VC++ / .NET / WebView2 / DirectX / Toolchain)")
                : "-"));
    }

    private void LoadPersistedSettings()
    {
        var loaded = _settingsStore.Load(_paths);
        _themeMode = loaded.ThemeMode;
        _uiLanguage = loaded.UiLanguage;
        _language = loaded.ReportLanguage;
        _autoElevateOnStartup = loaded.AutoElevateOnStartup;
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
        OnPropertyChanged(nameof(ModuleScopeHeaderText));
    }

    public void SaveSettings()
    {
        var dto = new UserAppSettings
        {
            ThemeMode = ThemeMode,
            UiLanguage = UiLanguage,
            ReportLanguage = Language,
            AutoElevateOnStartup = AutoElevateOnStartup,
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

    public void EnableUnredactedAgentMode()
    {
        RedactHostname = false;
        RedactUsernameAndPaths = false;
        RedactSerialNumbers = false;
        RedactMacAddresses = false;
        RedactIpv4Addresses = false;
        RedactPnpUniqueInstances = false;
        SaveSettings();
        OnPropertyChanged(nameof(IsUnredactedAgentMode));
        OnPropertyChanged(nameof(RedactionModeSummary));
        SettingsStatusNote = T(
            "已开启「全量无脱敏（Agent 完整诊断模式）」并保存：所有网络/设备/路径信息均完整导出。",
            "Enabled & saved FULL UNREDACTED (AI Agent Diagnostic Mode): all network, device & path info preserved.");
    }

    public void RestoreDefaultRedaction()
    {
        RedactHostname = true;
        RedactUsernameAndPaths = true;
        RedactSerialNumbers = true;
        RedactMacAddresses = true;
        RedactIpv4Addresses = true;
        RedactPnpUniqueInstances = true;
        SaveSettings();
        OnPropertyChanged(nameof(IsUnredactedAgentMode));
        OnPropertyChanged(nameof(RedactionModeSummary));
        SettingsStatusNote = T(
            "已恢复默认隐私脱敏策略并保存。",
            "Restored & saved default privacy redaction policy.");
    }

    public void SelectAllModules() { foreach (var m in Modules) m.IsSelected = true; NotifyModuleSelectionChanged(); }
    public void ClearAllModules() { foreach (var m in Modules) m.IsSelected = false; NotifyModuleSelectionChanged(); }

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

    public void PrepareTargetedScanScope()
    {
        SelectedNavIndex = 3;
        StatusMessage = T(
            "请在左侧勾选需要专项扫描的模块，然后点击工具栏「专项扫描」开始。",
            "Select modules on the left, then click 'Targeted Scan' to start.");
    }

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
                SelectedNavIndex = 3;
                return;
            }
        }

        SelectedNavIndex = 3; // Switch to Diagnostics Center for live progress
        IsBusy = true;
        ProgressPercent = 0;
        CurrentModuleLabel = T("等待确认并初始化采集器...", "Waiting for confirmation...");
        StatusMessage = T("正在等待用户确认只读扫描...", "Waiting for scan confirmation...");
        ModuleStatusRows.Clear();
        SelectedModuleRow = null;
        _cts = new CancellationTokenSource();

        try
        {
            var progress = new Progress<ScanProgressUpdate>(u =>
            {
                ProgressPercent = u.TotalCount > 0 ? Math.Min(99, (int)Math.Round(100.0 * u.CompletedCount / u.TotalCount)) : 0;
                var cleanName = CleanModuleDisplayName(u.DisplayName);
                CurrentModuleLabel = $"{u.CompletedCount}/{u.TotalCount} · {cleanName} ({u.StatusText})";
                StatusMessage = T($"正在只读采集：{cleanName} ({u.CompletedCount}/{u.TotalCount})", $"Collecting read-only: {cleanName} ({u.CompletedCount}/{u.TotalCount})");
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
            LastScanSnapshotStore.TrySave(_paths, outcome.Snapshot, out _);

            var fileName = BuildHumanReportFileName(outcome.Snapshot, _language);
            _lastRawBytes = _generator.GenerateUtf8BomCrlfBytes(outcome.Snapshot, _language);

            var save = await _store.SaveReportAsync(_paths, fileName, _lastRawBytes, _fallbackPrompt, _cts.Token);
            ProgressPercent = 100;
            CurrentModuleLabel = T($"扫描完成（耗时 {outcome.Snapshot.DurationMs} ms）", $"Completed ({outcome.Snapshot.DurationMs} ms)");

            if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
            {
                var sha = Convert.ToHexString(SHA256.HashData(_lastRawBytes)).ToLowerInvariant();
                LastSavedPath = save.SavedFilePath;
                UpdateRawReportMetadata(outcome.Snapshot, _lastRawBytes, save.SavedFilePath);
                LoadTxtReportIntoReader(save.SavedFilePath, updateOverview: false);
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
        var display = snap.ModuleResults.Select(r => r.ParsedData).OfType<DisplaySnapshotDto>().FirstOrDefault();
        var audio = snap.ModuleResults.Select(r => r.ParsedData).OfType<AudioSnapshotDto>().FirstOrDefault();
        var net = snap.ModuleResults.Select(r => r.ParsedData).OfType<NetworkSnapshotDto>().FirstOrDefault();
        var pwr = snap.ModuleResults.Select(r => r.ParsedData).OfType<PowerAndBatterySnapshotDto>().FirstOrDefault();
        var sec = snap.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSecuritySnapshotDto>().FirstOrDefault();

        OverviewHostOs = $"{snap.ComputerName} · {basic?.OsCaption ?? T("OS 未采集", "OS Not Collected")} (Build {basic?.OsBuildNumber ?? "?"})";
        OverviewCpu = basic?.CpuName is not null
            ? $"{basic.CpuName} ({basic.CpuCores?.ToString() ?? "?"}C / {basic.CpuLogicalProcessors?.ToString() ?? "?"}T)"
            : T("未采集", "Not Collected");
        if (gpu is not null && !gpu.Adapters.IsEmpty)
        {
            var physical = gpu.Adapters.Where(a => !a.IsVirtualAdapter).Select(a => a.Name ?? "GPU").ToList();
            var virtualCount = gpu.Adapters.Count(a => a.IsVirtualAdapter);
            if (physical.Count > 0)
            {
                var physText = string.Join(" / ", physical);
                OverviewGpu = virtualCount > 0
                    ? T($"{physText}（另有 {virtualCount} 个虚拟显示适配器）", $"{physText} (+{virtualCount} virtual)")
                    : physText;
            }
            else
            {
                OverviewGpu = string.Join(" / ", gpu.Adapters.Select(a => a.Name ?? "GPU"));
            }
        }
        else
        {
            OverviewGpu = T("未采集", "Not Collected");
        }
        OverviewMemory = basic?.TotalPhysicalMemoryBytes is ulong memBytes
            ? $"{memBytes / (1024.0 * 1024 * 1024):F1} GB ({basic.MemoryModules.Length} DIMMs)"
            : T("未采集", "Not Collected");
        OverviewMotherboard = basic is not null
            ? $"{basic.BaseboardManufacturer ?? "?"} {basic.BaseboardProduct ?? "?"} · BIOS {basic.BiosVersion ?? "?"} ({basic.FirmwareType ?? "?"})"
            : T("未采集", "Not Collected");
        OverviewStorage = storage is not null
            ? T($"{storage.PhysicalDisks.Length} 块物理磁盘 · {storage.Volumes.Length} 个卷", $"{storage.PhysicalDisks.Length} Physical Disks · {storage.Volumes.Length} Volumes")
            : T("未采集", "Not Collected");

        string dispSummary = display is not null
            ? T($"{display.ConnectedCount} 台已连接显示器", $"{display.ConnectedCount} Connected Displays")
            : T("显示器未采集", "Display N/A");
        string audioSummary = audio is not null
            ? (audio.DefaultPlaybackEndpointName ?? T($"{audio.Endpoints.Length} 个音频端点", $"{audio.Endpoints.Length} Audio Endpoints"))
            : T("音频未采集", "Audio N/A");
        OverviewDisplayAudio = $"{dispSummary} | {audioSummary}";

        OverviewChipsetBt = T(
            $"芯片组：{basic?.ChipsetSummary ?? "未采集"} | 蓝牙：{basic?.BluetoothSummary ?? "未采集"}",
            $"Chipset: {basic?.ChipsetSummary ?? "Not Collected"} | Bluetooth: {basic?.BluetoothSummary ?? "Not Collected"}");

        if (net is not null)
        {
            var upCount = net.Adapters.Count(a => string.Equals(a.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase));
            var upNames = string.Join(", ", net.Adapters
                .Where(a => string.Equals(a.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase))
                .Select(a => a.Name ?? a.Description ?? "NIC")
                .Take(2));
            OverviewNetwork = T(
                $"{upCount}/{net.Adapters.Length} 个活跃网卡{(string.IsNullOrEmpty(upNames) ? "" : $" ({upNames})")} · VPN={net.VpnStatus}",
                $"{upCount}/{net.Adapters.Length} Up Adapters{(string.IsNullOrEmpty(upNames) ? "" : $" ({upNames})")} · VPN={net.VpnStatus}");
        }
        else
        {
            OverviewNetwork = T("未采集", "Not Collected");
        }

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

        var winSys = snap.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSystemSnapshotDto>().FirstOrDefault();
        var events = snap.ModuleResults.Select(r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();

        RebuildOverviewRows(winSys?.RuntimesAndEnvironments.Length ?? 0);

        MemoryDimmRows.Clear();
        if (basic is not null)
        {
            foreach (var m in basic.MemoryModules)
            {
                MemoryDimmRows.Add(new MemoryDimmRow(
                    Slot: m.DeviceLocator ?? "-",
                    Bank: m.BankLabel ?? "-",
                    Manufacturer: m.Manufacturer ?? "-",
                    PartNumber: m.PartNumber ?? "-",
                    Capacity: m.CapacityBytes is ulong b ? $"{b / (1024.0 * 1024 * 1024):F1} GB" : "-",
                    SpeedMHz: (m.ConfiguredClockSpeedMhz ?? m.SpeedMhz)?.ToString() ?? "-",
                    MemoryType: m.MemoryTypeLabel ?? "-"));
            }
        }

        _allRuntimes.Clear();
        if (winSys is not null)
        {
            foreach (var rt in winSys.RuntimesAndEnvironments)
            {
                _allRuntimes.Add(new RuntimeGridRow(
                    Category: rt.Category,
                    Name: rt.Name,
                    Version: rt.Version ?? "-",
                    Architecture: rt.Architecture ?? "-",
                    InstallOrUpdateDate: rt.InstallOrUpdateDate ?? "-",
                    DateSource: rt.DateSource ?? "-",
                    InstallLocation: rt.InstallLocation ?? "-",
                    DataSource: rt.DataSource));
            }
        }
        ApplyRuntimeFilter();

        StorageDiskRows.Clear();
        StorageDiskCards.Clear();
        if (storage is not null)
        {
            foreach (var d in storage.PhysicalDisks)
            {
                StorageDiskRows.Add(new StorageDiskRow(
                    Disk: d.DiskNumber?.ToString() ?? "-",
                    Model: d.Model ?? d.FriendlyName ?? "-",
                    Bus: d.BusType ?? "-",
                    Media: d.MediaType ?? "-",
                    Size: d.SizeBytes is ulong b ? $"{b / (1024.0 * 1024 * 1024):F1} GB" : "-",
                    Health: d.Smart.DeviceReportedHealthStatus ?? d.DeviceReportedHealth ?? "-",
                    TempC: d.Smart.TemperatureCelsiusDeviceReported?.ToString() ?? "-",
                    WearPct: d.Smart.WearPercentDeviceReported?.ToString() ?? "-",
                    PowerOnHours: d.Smart.PowerOnHours?.ToString() ?? "-",
                    PartitionStyle: d.PartitionStyle ?? "-"));

                var rawHealth = d.Smart.DeviceReportedHealthStatus ?? d.DeviceReportedHealth;
                var healthKind = rawHealth switch
                {
                    "Healthy" => "Healthy",
                    "Caution" => "Caution",
                    "Warning" or "Unhealthy" => "Warning",
                    _ => "Unknown"
                };
                var healthLabel = healthKind switch
                {
                    "Healthy" => d.Smart.HealthPercent is int hp ? T($"良好 ({hp}%)", $"Good ({hp}%)") : T("良好", "Good"),
                    "Caution" => d.Smart.HealthPercent is int hp ? T($"注意 ({hp}%)", $"Caution ({hp}%)") : T("注意", "Caution"),
                    "Warning" => d.Smart.HealthPercent is int hp ? T($"警告 ({hp}%)", $"Bad ({hp}%)") : T("警告", "Bad"),
                    _ => T("未知", "Unknown")
                };

                var smartRows = d.Smart.Attributes.Select(a =>
                {
                    var dec = a.RawValueText;
                    var hex = string.IsNullOrWhiteSpace(a.RawHexText) ? a.RawValueText : a.RawHexText;
                    return new SmartAttributeGridRow(
                        a.IdHex,
                        a.Name,
                        a.Current?.ToString() ?? "-",
                        a.Worst?.ToString() ?? "-",
                        a.Threshold?.ToString() ?? "-",
                        dec,
                        hex,
                        _useHexSmartRaw ? hex : dec,
                        FormatSmartReferenceValue(a.IdHex, a.Name, d.BusType),
                        a.Status);
                }).ToImmutableArray();

                StorageDiskCards.Add(new StorageDiskCard
                {
                    DiskNumber = d.DiskNumber ?? 0,
                    Model = d.Model ?? d.FriendlyName ?? $"Disk {d.DiskNumber}",
                    CapacityText = d.SizeBytes is ulong sb ? $"{sb / (1000.0 * 1000 * 1000):F1} GB" : "-",
                    HealthText = healthLabel,
                    HealthKind = healthKind,
                    TempText = d.Smart.TemperatureCelsiusDeviceReported is int tc ? $"{tc} °C" : "-- °C",
                    DriveLettersText = string.IsNullOrWhiteSpace(d.DriveLetters) ? "-" : d.DriveLetters,
                    Firmware = string.IsNullOrWhiteSpace(d.FirmwareVersion) ? "-" : d.FirmwareVersion,
                    SerialNumber = string.IsNullOrWhiteSpace(d.SerialNumber) ? "-" : d.SerialNumber,
                    BusType = string.IsNullOrWhiteSpace(d.BusType) ? "-" : d.BusType,
                    TransferMode = string.IsNullOrWhiteSpace(d.TransferModeText) ? (d.BusType ?? "-") : d.TransferModeText,
                    Standard = string.IsNullOrWhiteSpace(d.StandardText) ? "-" : d.StandardText,
                    SupportedFeatures = string.IsNullOrWhiteSpace(d.SupportedFeaturesText) ? "-" : d.SupportedFeaturesText,
                    PartitionStyle = string.IsNullOrWhiteSpace(d.PartitionStyle) ? "-" : d.PartitionStyle,
                    RotationRate = string.IsNullOrWhiteSpace(d.RotationRateText) ? "-" : d.RotationRateText,
                    HostReadsText = d.Smart.HostReadsGb is double rg ? $"{rg:F0} GB" : "-",
                    HostWritesText = d.Smart.HostWritesGb is double wg ? $"{wg:F0} GB" : "-",
                    PowerCyclesText = d.Smart.PowerCycles is ulong pc ? $"{pc:N0}" : "-",
                    PowerOnHoursText = d.Smart.PowerOnHours is ulong poh ? $"{poh:N0} h" : "-",
                    SmartSource = d.Smart.SmartSource ?? d.Smart.CollectionStatus.ToString(),
                    LimitationNote = d.Smart.LimitationNote ?? string.Empty,
                    Attributes = smartRows
                });
            }
        }
        SelectedStorageDisk = StorageDiskCards.FirstOrDefault();
        OnPropertyChanged(nameof(ShowStorageEmptyHint));

        NetworkAdapterRows.Clear();
        _allNetworkPorts.Clear();
        FilteredNetworkPorts.Clear();
        NetworkRouteRows.Clear();
        if (net is not null)
        {
            foreach (var a in net.Adapters.OrderByDescending(x => string.Equals(x.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                var v4Ips = a.Ipv4Addresses.IsEmpty ? "-" : string.Join(", ", a.Ipv4Addresses);
                var linkLocalV6 = a.Ipv6Addresses.Where(x => x.StartsWith("fe80:", StringComparison.OrdinalIgnoreCase)).ToList();
                var globalV6 = a.Ipv6Addresses.Where(x => !x.StartsWith("fe80:", StringComparison.OrdinalIgnoreCase)).ToList();
                var v4Gws = a.Gateways.Where(g => g.Contains('.')).ToList();
                var v6Gws = a.Gateways.Where(g => g.Contains(':')).ToList();
                var v4Dns = a.DnsServers.Where(d => d.Contains('.')).ToList();
                var v6Dns = a.DnsServers.Where(d => d.Contains(':')).ToList();

                string speedStr = (a.WlanRxMbps.HasValue || a.WlanTxMbps.HasValue)
                    ? $"{a.WlanRxMbps?.ToString() ?? "?"}/{a.WlanTxMbps?.ToString() ?? "?"} Mbps (Rx/Tx)"
                    : (a.SpeedBitsPerSecond is > 0 ? $"{a.SpeedBitsPerSecond.Value / 1_000_000} Mbps" : "-");

                bool isWlan = !string.IsNullOrWhiteSpace(a.WlanSsid);
                bool isUp = string.Equals(a.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase);
                var subtitle = isWlan
                    ? $"{a.WlanSsid} · {(a.Ipv4Addresses.FirstOrDefault() ?? "-")}"
                    : $"{(isUp ? "已连接" : (a.OperationalStatus ?? "-"))} · {(a.Ipv4Addresses.FirstOrDefault() ?? "-")}";

                NetworkAdapterRows.Add(new NetworkAdapterRow
                {
                    Name = a.Name ?? a.Description ?? "-",
                    Description = a.Description ?? "-",
                    Status = a.OperationalStatus ?? "-",
                    IsUp = isUp,
                    InterfaceType = isWlan ? (a.WlanProtocol ?? "WLAN") : (a.InterfaceType ?? "-"),
                    Mac = a.MacAddress ?? "-",
                    SpeedDisplay = speedStr,
                    DhcpDisplay = a.DhcpEnabled switch { true => T("自动 (DHCP)", "Automatic (DHCP)"), false => T("手动 (静态)", "Manual (Static)"), null => "-" },
                    MtuDisplay = a.Mtu?.ToString() ?? "-",
                    NetworkCategory = a.NetworkCategory ?? "-",
                    Manufacturer = a.Manufacturer ?? "-",
                    DriverVersion = a.DriverVersion ?? "-",
                    DriverDate = a.DriverDateRaw ?? "-",
                    WlanSsid = a.WlanSsid ?? "-",
                    WlanBssid = a.WlanBssid ?? "-",
                    WlanProtocol = a.WlanProtocol ?? "-",
                    WlanSecurity = a.WlanSecurity ?? "-",
                    WlanBandChannel = a.WlanBandChannel ?? "-",
                    WlanSignalDisplay = a.WlanSignalPercent.HasValue ? $"{a.WlanSignalPercent}%" : "-",
                    IsWlanConnected = isWlan,
                    Ipv4 = v4Ips,
                    Ipv6 = globalV6.Count > 0 ? string.Join(", ", globalV6) : "-",
                    LinkLocalIpv6 = linkLocalV6.Count > 0 ? string.Join(", ", linkLocalV6) : "-",
                    Ipv4Gateway = v4Gws.Count > 0 ? string.Join(", ", v4Gws) : "-",
                    Ipv6Gateway = v6Gws.Count > 0 ? string.Join(", ", v6Gws) : "-",
                    Ipv4Dns = v4Dns.Count > 0 ? string.Join(", ", v4Dns) : "-",
                    Ipv6Dns = v6Dns.Count > 0 ? string.Join(", ", v6Dns) : "-",
                    DnsSuffix = a.DnsSuffix ?? "-",
                    CardSubtitle = subtitle,
                    Bindings = a.Bindings,
                    AdvancedProperties = a.AdvancedProperties
                });
            }

            foreach (var c in net.ConnectionsAndListeners)
            {
                _allNetworkPorts.Add(new NetworkPortRow(
                    Protocol: c.Protocol,
                    LocalEndpoint: c.LocalEndpoint ?? "-",
                    RemoteEndpoint: c.RemoteEndpoint ?? "-",
                    State: c.State ?? "-",
                    PidText: c.ProcessId?.ToString() ?? "-",
                    ProcessName: c.ProcessName ?? "-",
                    ProcessPath: c.ProcessPath ?? "-"));
            }

            foreach (var r in net.Routes)
            {
                NetworkRouteRows.Add(new NetworkRouteRow(
                    Destination: r.DestinationPrefix ?? "-",
                    NextHop: r.NextHop ?? "-",
                    InterfaceIndexText: r.InterfaceIndex?.ToString() ?? "-",
                    MetricText: r.RouteMetric?.ToString() ?? "-"));
            }

            var sysProxyText = net.Proxy.SystemProxyEnabled == true
                ? $"{net.Proxy.SystemProxyServer ?? "Enabled"}{(string.IsNullOrWhiteSpace(net.Proxy.AutoConfigUrl) ? "" : $" | PAC={net.Proxy.AutoConfigUrl}")}"
                : T("未启用", "Disabled");
            var whProxyText = string.IsNullOrWhiteSpace(net.Proxy.WinHttpProxyServer) ? T("直连 (Direct)", "Direct") : net.Proxy.WinHttpProxyServer;
            NetworkProxySummary = T($"系统代理: {sysProxyText}  |  WinHTTP 代理: {whProxyText}", $"System Proxy: {sysProxyText}  |  WinHTTP: {whProxyText}");
            NetworkVpnSummary = net.VpnConnections.IsEmpty
                ? T("未检测到活动 VPN/隧道适配器", "No active VPN/Tunnel adapters detected")
                : string.Join(" ; ", net.VpnConnections.Select(v => $"{v.Name} ({v.InterfaceDescription})"));
        }
        SelectedNetworkAdapter = NetworkAdapterRows.FirstOrDefault();
        ApplyPortFilter();

        EventLogRows.Clear();
        SystemHealthRows.Clear();

        if (winSys is not null)
        {
            if (winSys.PendingReboot is { } pr)
            {
                var prName = pr.IsRebootPending
                    ? "Reboot Pending"
                    : (pr.Status == CollectionItemStatus.Success ? "No Pending Reboot" : "Reboot Check Incomplete");
                var prStatus = pr.Status != CollectionItemStatus.Success
                    ? pr.Status.ToString()
                    : (pr.IsRebootPending ? "ActionNeeded" : "Clean");
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Pending Reboot",
                    Name: prName,
                    Status: prStatus,
                    Detail: pr.Signals.IsEmpty ? (pr.Status == CollectionItemStatus.Success ? "None" : "Registry probe incomplete") : string.Join(", ", pr.Signals),
                    Source: pr.DataSource));
            }
            foreach (var pc in winSys.PathConflicts)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "PATH Conflict",
                    Name: pc.ToolName,
                    Status: "Shadowed",
                    Detail: $"Effective={pc.EffectivePath} | Shadowed={string.Join("; ", pc.ShadowedPaths)}",
                    Source: "PATH"));
            }
            foreach (var ef in winSys.EnvFlags)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Env Flag",
                    Name: ef.Name,
                    Status: ef.Status,
                    Detail: ef.ValuePreview ?? "-",
                    Source: "Environment"));
            }
            foreach (var st in winSys.StartupItems)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: $"Startup ({st.Scope})",
                    Name: st.Name,
                    Status: "Enabled",
                    Detail: st.Command,
                    Source: st.DataSource));
            }
            foreach (var svc in winSys.NonMicrosoftAutoServices)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "3rd-Party Auto Service",
                    Name: $"{svc.ServiceName} ({svc.DisplayName})",
                    Status: svc.State ?? "-",
                    Detail: $"Exit={svc.ExitCode?.ToString() ?? T("未知/未提供", "Unknown/NotProvided")} | {svc.BinaryPath}",
                    Source: svc.DataSource));
            }
        }

        if (gpu is not null)
        {
            foreach (var g in gpu.Adapters.Where(a => !string.IsNullOrWhiteSpace(a.PcieLinkSummary)))
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "PCIe Link",
                    Name: g.Name ?? "GPU",
                    Status: g.PcieLinkSummary!.Contains("Downgraded", StringComparison.OrdinalIgnoreCase) ? "Downgraded" : "Nominal",
                    Detail: g.PcieLinkSummary!,
                    Source: "CfgMgr32"));
            }
        }

        if (events is not null)
        {
            if (events.Minidumps.IsEmpty && events.MinidumpQueryStatus != CollectionItemStatus.Success)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "BSOD Minidump",
                    Name: "Minidump Probe",
                    Status: events.MinidumpQueryStatus.ToString(),
                    Detail: events.CrashProbeNote ?? "Directory absent or inaccessible",
                    Source: "Filesystem"));
            }
            foreach (var md in events.Minidumps)
            {
                var dumpMsg = $"Size={md.SizeBytes} B | Path={md.FullPath}";
                EventLogRows.Add(new EventLogRow(
                    Topic: "BSOD Minidump",
                    TimeUtc: md.LastWriteUtc.ToString("yyyy-MM-dd HH:mm:ss"),
                    Level: "CrashDump",
                    Provider: md.FileName,
                    EventId: "-",
                    Message: dumpMsg));
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "BSOD Minidump",
                    Name: md.FileName,
                    Status: "Found",
                    Detail: $"{md.LastWriteUtc:yyyy-MM-dd HH:mm:ss} UTC | {dumpMsg}",
                    Source: "Filesystem"));
            }
            foreach (var wc in events.WerCrashes)
            {
                var werMsg = $"App={wc.AppName ?? "-"} | Exception={wc.ExceptionCode ?? "-"} | Module={wc.FaultModule ?? "-"}";
                EventLogRows.Add(new EventLogRow(
                    Topic: "WER Crash",
                    TimeUtc: wc.EventTimeUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-",
                    Level: "AppCrash",
                    Provider: wc.AppName ?? wc.ReportName,
                    EventId: wc.ExceptionCode ?? "-",
                    Message: werMsg));
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "WER Crash",
                    Name: wc.AppName ?? wc.ReportName,
                    Status: wc.ExceptionCode ?? "Recorded",
                    Detail: werMsg,
                    Source: "WER ReportArchive"));
            }
            foreach (var t in events.Topics)
            {
                foreach (var ev in t.Events)
                {
                    EventLogRows.Add(new EventLogRow(
                        Topic: IsEnglishUi ? t.TopicNameEn : t.TopicNameZh,
                        TimeUtc: ev.TimeCreatedUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "-",
                        Level: ev.LevelName ?? "-",
                        Provider: ev.ProviderName ?? "-",
                        EventId: ev.EventId?.ToString() ?? "-",
                        Message: ev.MessageRaw ?? "-"));
                }
            }
        }

        ModuleStatusRows.Clear();
        foreach (var m in snap.ModuleResults.OrderBy(x => x.ChapterNumber).ThenBy(x => x.ModuleId, StringComparer.Ordinal))
        {
            var cleanName = CleanModuleDisplayName(IsEnglishUi ? m.DisplayNameEn : m.DisplayNameZh);
            var statusText = m.NotRunReason != NotRunReason.None ? $"{m.Status} ({m.NotRunReason})" : m.Status.ToString();
            var statusKind = m.Status switch
            {
                CollectionItemStatus.Success => "Success",
                CollectionItemStatus.Partial => "Partial",
                CollectionItemStatus.Failed or CollectionItemStatus.PermissionDenied => "Issue",
                _ => "Neutral"
            };
            var detailSummary = BuildModuleDetailSummary(m, cleanName, statusText);
            var fullDetails = BuildModuleFullDetailsText(m, cleanName, statusText);

            ModuleStatusRows.Add(new ModuleStatusRow(
                $"Ch{m.ChapterNumber:D2}",
                cleanName,
                statusText,
                statusKind,
                $"{m.DurationMs} ms",
                m.Errors.Length,
                m.DataSource,
                detailSummary,
                fullDetails));
        }

        SelectedModuleRow = ModuleStatusRows.FirstOrDefault(r => r.ErrorCount > 0) ?? ModuleStatusRows.FirstOrDefault();

        // Populate Device Inventory from PnP + Driver cross-lookup with Native Windows Device Manager Icons
        _allDevices.Clear();
        SelectedDeviceRow = null;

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
                var drvDate = matchedDrv?.DriverDateRaw ?? d.DriverDateRaw;
                var infName = matchedDrv?.InfName ?? d.InfName;
                var svcName = matchedDrv?.ServiceName ?? d.Service;

                var drvSummary = !string.IsNullOrWhiteSpace(drvVer) ? $"{drvProv ?? "?"} ({drvVer})" : (drvProv ?? "-");
                var statusText = d.ProblemCode is int pc and > 0
                    ? $"Problem ({pc})"
                    : (d.IsDisabled ? "Disabled" : (d.IsPresent == true ? "Present" : (d.IsPresent == false ? "NonPresent" : "Unknown")));
                var statusKind = d.ProblemCode is > 0
                    ? "Problem"
                    : (d.IsDisabled ? "Disabled" : "Normal");

                var hwIdSummary = !d.HardwareIds.IsEmpty
                    ? string.Join(" ; ", d.HardwareIds.Take(3))
                    : (!d.CompatibleIds.IsEmpty ? string.Join(" ; ", d.CompatibleIds.Take(2)) : "-");

                var signLabel = matchedDrv?.IsSigned switch
                {
                    true => T("已签名", "Signed"),
                    false => T("未签名", "Unsigned"),
                    null => string.Empty
                };
                var drvDetail = $"{drvSummary}" +
                                $"{(string.IsNullOrWhiteSpace(drvDate) ? string.Empty : $" · {drvDate}")}" +
                                $"{(string.IsNullOrWhiteSpace(infName) ? string.Empty : $" · INF: {infName}")}" +
                                $"{(string.IsNullOrWhiteSpace(signLabel) ? string.Empty : $" · {signLabel}")}";

                var classSummary = $"{d.ClassName ?? d.Category}" +
                                   $"{(string.IsNullOrWhiteSpace(d.ClassGuid) ? string.Empty : $" ({d.ClassGuid})")} · " +
                                   $"{T("服务", "Service")}: {(string.IsNullOrWhiteSpace(svcName) ? "-" : svcName)} · " +
                                   $"{T("状态", "State")}: {d.DeviceStatusRaw ?? statusText}";

                _allDevices.Add(new DeviceInventoryRow(
                    Name: d.Name ?? "(Unnamed Device)",
                    ClassIcon: NativeSystemIconProvider.GetDeviceClassIcon(d.ClassGuid, d.Category),
                    Category: d.Category,
                    StatusText: statusText,
                    StatusKind: statusKind,
                    Manufacturer: d.Manufacturer ?? "-",
                    DriverSummary: drvSummary,
                    ErrorCodeText: d.ProblemCode?.ToString() ?? "None",
                    DataSource: "CfgMgr32 + CIM",
                    DeviceInstanceId: string.IsNullOrWhiteSpace(d.DeviceInstanceId) ? "-" : d.DeviceInstanceId,
                    HardwareIdSummary: hwIdSummary,
                    DriverDetailSummary: drvDetail,
                    ClassAndServiceSummary: classSummary,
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

    private string BuildModuleDetailSummary(ModuleExecutionResult m, string cleanName, string statusText)
    {
        if (!m.Errors.IsEmpty)
        {
            var firstErr = m.Errors[0];
            return T(
                $"Ch{m.ChapterNumber:D2} {cleanName} [{statusText}] · 错误 {m.Errors.Length} 项：{firstErr.ErrorCode} ({firstErr.DataSource}) - {firstErr.RawErrorMessage}",
                $"Ch{m.ChapterNumber:D2} {cleanName} [{statusText}] · {m.Errors.Length} error(s): {firstErr.ErrorCode} ({firstErr.DataSource}) - {firstErr.RawErrorMessage}");
        }
        if (!m.Notes.IsEmpty)
        {
            return $"Ch{m.ChapterNumber:D2} {cleanName} ({statusText}) · {m.Notes[0]}";
        }
        return T(
            $"Ch{m.ChapterNumber:D2} {cleanName} · 状态={statusText} · 耗时={m.DurationMs} ms · 来源={m.DataSource}",
            $"Ch{m.ChapterNumber:D2} {cleanName} · Status={statusText} · Duration={m.DurationMs} ms · Source={m.DataSource}");
    }

    private string BuildModuleFullDetailsText(ModuleExecutionResult m, string cleanName, string statusText)
    {
        var lines = new List<string>
        {
            T($"章节：Ch{m.ChapterNumber:D2}", $"Chapter: Ch{m.ChapterNumber:D2}"),
            T($"模块名称：{cleanName}", $"Module: {cleanName}"),
            T($"状态：{statusText}", $"Status: {statusText}"),
            T($"耗时：{m.DurationMs} ms", $"Duration: {m.DurationMs} ms"),
            T($"数据来源：{m.DataSource}", $"Data Source: {m.DataSource}")
        };

        if (!m.Notes.IsEmpty)
        {
            lines.Add(string.Empty);
            lines.Add(T("补充说明：", "Notes:"));
            foreach (var n in m.Notes) lines.Add($"• {n}");
        }

        if (!m.Errors.IsEmpty)
        {
            lines.Add(string.Empty);
            lines.Add(T($"错误详情 ({m.Errors.Length})：", $"Errors ({m.Errors.Length}):"));
            foreach (var err in m.Errors)
                lines.Add($"• [{err.ErrorStage}] {err.ErrorCode} ({err.DataSource}): {err.RawErrorMessage}");
        }

        return string.Join(Environment.NewLine, lines);
    }

    private void ApplyRuntimeFilter()
    {
        FilteredRuntimes.Clear();
        if (_allRuntimes.Count == 0)
        {
            RuntimeInventoryNote = HasScanSnapshot
                ? T("未检出运行库记录。", "No runtime entries detected.")
                : T("请先执行扫描以查看已安装的运行库及安装/更新日期。", "Run a scan to inspect installed runtimes and install/update dates.");
            return;
        }

        var q = _runtimeSearchText?.Trim() ?? string.Empty;
        foreach (var item in _allRuntimes)
        {
            if (!string.IsNullOrEmpty(q) &&
                !item.Category.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.Version.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.InstallOrUpdateDate.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            FilteredRuntimes.Add(item);
        }

        RuntimeInventoryNote = T(
            $"显示 {FilteredRuntimes.Count} / {_allRuntimes.Count} 项运行库与工具链（含安装/更新日期）",
            $"Showing {FilteredRuntimes.Count} / {_allRuntimes.Count} runtimes & toolchains (with install/update dates)");
    }

    private void ApplyPortFilter()
    {
        FilteredNetworkPorts.Clear();
        var q = _portSearchText?.Trim() ?? string.Empty;
        foreach (var p in _allNetworkPorts)
        {
            bool stateOk = _portStateFilter switch
            {
                "LISTEN" => string.Equals(p.State, "LISTEN", StringComparison.OrdinalIgnoreCase),
                "ESTABLISHED" => string.Equals(p.State, "ESTABLISHED", StringComparison.OrdinalIgnoreCase),
                _ => true
            };
            if (!stateOk) continue;

            if (!string.IsNullOrEmpty(q) &&
                !p.Protocol.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !p.LocalEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !p.RemoteEndpoint.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !p.ProcessName.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !p.PidText.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            FilteredNetworkPorts.Add(p);
        }

        NetworkPortsNote = T(
            $"显示 {FilteredNetworkPorts.Count} / {_allNetworkPorts.Count} 个活动端口与连接（TCPv4/TCPv6/UDPv4/UDPv6）",
            $"Showing {FilteredNetworkPorts.Count} / {_allNetworkPorts.Count} active ports & connections");
    }

    private void ApplyDeviceFilter()
    {
        var prevInstanceId = _selectedDeviceRow?.DeviceInstanceId;
        FilteredDevices.Clear();
        if (_allDevices.Count == 0)
        {
            SelectedDeviceRow = null;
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
                !item.DriverSummary.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.HardwareIdSummary.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                !item.DeviceInstanceId.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            FilteredDevices.Add(item);
        }

        SelectedDeviceRow = prevInstanceId is not null
            ? FilteredDevices.FirstOrDefault(x => string.Equals(x.DeviceInstanceId, prevInstanceId, StringComparison.OrdinalIgnoreCase))
            : null;

        DeviceCategoryNodes.Clear();
        var grouped = FilteredDevices
            .GroupBy(d => string.IsNullOrWhiteSpace(d.Category) ? "Other" : d.Category, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var children = g.OrderByDescending(x => x.HasProblem).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
                var prob = children.Count(x => x.HasProblem);
                var dis = children.Count(x => x.IsDisabled);
                var node = new DeviceCategoryNode
                {
                    CategoryName = g.Key,
                    ClassIcon = children[0].ClassIcon,
                    DeviceCount = children.Count,
                    ProblemCount = prob,
                    DisabledCount = dis,
                    IsExpanded = !string.IsNullOrEmpty(q) || prob > 0 || dis > 0 ||
                                 g.Key is "Display" or "DiskDrive" or "Net" or "USB"
                };
                foreach (var c in children)
                    node.Children.Add(c);
                return node;
            })
            .OrderByDescending(n => n.ProblemCount > 0)
            .ThenByDescending(n => n.DisabledCount > 0)
            .ThenBy(n => n.CategoryName, StringComparer.OrdinalIgnoreCase);

        foreach (var node in grouped)
            DeviceCategoryNodes.Add(node);

        int probCount = _allDevices.Count(d => d.HasProblem);
        int disCount = _allDevices.Count(d => d.IsDisabled);
        DeviceInventoryNote = T(
            $"显示 {FilteredDevices.Count} / {_allDevices.Count} 台（异常 {probCount} · 禁用 {disCount}）",
            $"Showing {FilteredDevices.Count} / {_allDevices.Count} devices ({probCount} problems · {disCount} disabled)");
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
        var shareName = "SHAREABLE_" + BuildHumanReportFileName(_lastSnapshot, _language);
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

    public async Task InitializeOnStartupAsync()
    {
        await RefreshHistoryAsync();
        var cached = await Task.Run(() => LastScanSnapshotStore.TryLoad(_paths));
        if (cached is not null && !HasScanSnapshot)
        {
            _lastSnapshot = cached;
            PopulateUiFromSnapshot(cached);
            var latestTxt = await Task.Run(() => TxtReportReader.TryLoadLatestTxtReport(_paths.ReportsDirectory));
            if (latestTxt is not null)
                ApplyLoadedTxtToReader(latestTxt, updateOverview: false);

            LoadedReportBanner = T(
                $"自动恢复上次记录 · 计算机: {cached.ComputerName} · 时间: {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 模式: {cached.ScanMode}",
                $"Auto-Restored Last Record · Host: {cached.ComputerName} · Time: {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · Mode: {cached.ScanMode}");
            CurrentModuleLabel = T($"已加载上次缓存（{cached.ComputerName} · {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss}）", $"Loaded Cached Scan ({cached.ComputerName} · {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss})");
            StatusMessage = T($"已自动恢复上次扫描记录（{cached.ComputerName} · {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 只读缓存，未自动重新扫描）", $"Restored last scan cache ({cached.ComputerName} · {cached.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · read-only cache, no auto-scan).");
            return;
        }

        if (!HasScanSnapshot)
        {
            var latestTxt = await Task.Run(() => TxtReportReader.TryLoadLatestTxtReport(_paths.ReportsDirectory));
            if (latestTxt is not null)
                ApplyLoadedTxtToReader(latestTxt, updateOverview: true);
        }
    }

    public bool LoadTxtReportIntoReader(string filePath, bool updateOverview = true, bool switchToReportsTab = false)
    {
        if (!TxtReportReader.TryParseFile(filePath, out var report, out var err) || report is null)
        {
            StatusMessage = T($"读取报告失败：{err}", $"Failed to load report: {err}");
            return false;
        }

        ApplyLoadedTxtToReader(report, updateOverview);
        if (switchToReportsTab)
            SelectedNavIndex = 8;
        return true;
    }

    private void ApplyLoadedTxtToReader(LoadedTxtReport report, bool updateOverview)
    {
        ReportReaderChapters.Clear();
        ReportReaderChapters.Add(new LoadedTxtChapter(0, T("[00] 完整报告全文", "[00] Full Report Text"), report.FullText));
        foreach (var ch in report.Chapters)
            ReportReaderChapters.Add(ch);

        SelectedReportChapter = ReportReaderChapters.Count > 1 ? ReportReaderChapters[1] : ReportReaderChapters.FirstOrDefault();
        OnPropertyChanged(nameof(HasLoadedReportReader));

        var copyLabel = report.IsShareableRedacted ? T("分享脱敏副本", "Shareable Redacted") : T("完整原始报告", "Full Raw Report");
        LoadedReportMeta = T(
            $"计算机: {report.ComputerName} · 扫描时间: {report.StartedLocal} · 模式: {report.ScanMode} · 权限: {report.Privilege} · 类型: {copyLabel} · 文件: {report.FileName}",
            $"Host: {report.ComputerName} · Time: {report.StartedLocal} · Mode: {report.ScanMode} · Privilege: {report.Privilege} · Type: {copyLabel} · File: {report.FileName}");

        if (updateOverview)
        {
            HasScanSnapshot = true;
            OverviewHostOs = $"{report.ComputerName} · {report.OsSummary}";
            OverviewCpu = report.CpuSummary;
            OverviewGpu = report.GpuSummary;
            OverviewMotherboard = report.MotherboardSummary;
            OverviewMemory = report.MemorySummary;
            OverviewStorage = report.StorageSummary;
            OverviewDisplayAudio = report.DisplayAudioSummary;
            OverviewChipsetBt = report.ChipsetBtSummary;
            OverviewNetwork = report.NetworkSummary;
            OverviewPowerSecurity = report.PowerSecuritySummary;
            OverviewLastScanSummary = T(
                $"已读取报告：{report.ComputerName} · 扫描时间：{report.StartedLocal} · 模式：{report.ScanMode} · 文件：{report.FileName}",
                $"Loaded Report: {report.ComputerName} · Time: {report.StartedLocal} · Mode: {report.ScanMode} · File: {report.FileName}");
            LoadedReportBanner = OverviewLastScanSummary;
            RebuildOverviewRows(0);
            LastRawFileName = report.FileName;
            LastSavedPath = report.FilePath;
            LastRawMeta = LoadedReportMeta;
            CurrentModuleLabel = T($"已加载报告（{report.ComputerName} · {report.StartedLocal}）", $"Loaded Report ({report.ComputerName} · {report.StartedLocal})");
            StatusMessage = T($"已在软件内读取报告：{report.FileName}（{report.ComputerName} · {report.StartedLocal}）", $"Loaded report in app: {report.FileName} ({report.ComputerName} · {report.StartedLocal})");
        }
    }

    public async Task RefreshHistoryAsync()
    {
        var loaded = await _historyStore.LoadHistoryAsync(_paths, CancellationToken.None);
        var prevPath = _selectedHistoryEntry?.RelativeReportPath;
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
        SelectedHistoryEntry = prevPath is not null
            ? HistoryEntries.FirstOrDefault(e => string.Equals(e.RelativeReportPath, prevPath, StringComparison.OrdinalIgnoreCase))
            : null;
        _lastHistoryCount = loaded.Entries.Length;
        _lastHistoryQuarantined = loaded.CorruptIndexQuarantined;
        UpdateHistoryStatusNote(_lastHistoryCount, _lastHistoryQuarantined);
        OnPropertyChanged(nameof(CanCompareHistory));
    }

    public bool CanCompareHistory => HistoryEntries.Count >= 2;

    public string? ResolveHistoryFilePath(ScanHistoryEntry? entry) =>
        entry is null ? null : LocalScanHistoryStore.ResolveSafePathInsideRoot(_paths.PortableRoot, entry.RelativeReportPath);

    private void UpdateHistoryStatusNote(int count, bool quarantined)
    {
        HistoryStatusNote = quarantined
            ? T($"检测到损坏历史索引并已自动隔离重建（{count} 条）", $"Corrupt index quarantined and rebuilt ({count} entries).")
            : T($"共 {count} 条本地历史（双击记录可直接打开 TXT，只读浏览绝不触发扫描）", $"{count} local history entries (double-click any entry to open TXT; strictly read-only).");
    }

    public void OpenSelectedHistoryTxt()
    {
        if (SelectedHistoryEntry is null) return;
        var full = LocalScanHistoryStore.ResolveSafePathInsideRoot(_paths.PortableRoot, SelectedHistoryEntry.RelativeReportPath);
        if (full is not null && File.Exists(full))
            Process.Start(new ProcessStartInfo { FileName = full, UseShellExecute = true });
    }

    public void LocateSelectedHistoryInExplorer()
    {
        if (SelectedHistoryEntry is null) return;
        var full = LocalScanHistoryStore.ResolveSafePathInsideRoot(_paths.PortableRoot, SelectedHistoryEntry.RelativeReportPath);
        if (full is null || !File.Exists(full)) return;
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{full}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"定位文件失败：{ex.Message}", $"Locate file failed: {ex.Message}");
        }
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

    private string BuildHumanReportFileName(DiagnosticScanSnapshot snap, ReportLanguage language)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string SanitizeAscii(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "Unknown";
            var chars = s.Trim()
                .Select(c => c <= 127 && !invalid.Contains(c) ? c : '-')
                .ToArray();
            var cleaned = new string(chars).Trim('-');
            return string.IsNullOrWhiteSpace(cleaned) ? "Device" : cleaned;
        }

        var host = SanitizeAscii(snap.ComputerName);
        var ts = snap.StartedAtLocal.ToString("yyyy.MM.dd-HH.mm.ss");

        string scopeLabel;
        if (snap.ScanMode == ScanMode.Full)
        {
            scopeLabel = "FullScan";
        }
        else
        {
            var executed = snap.ModuleResults
                .Where(m => m.NotRunReason != NotRunReason.SkippedByTargetedFilter)
                .ToList();
            if (executed.Count == 1)
            {
                var modName = CleanModuleDisplayName(executed[0].DisplayNameEn);
                scopeLabel = $"{SanitizeAscii(modName)} TargetedScan";
            }
            else
            {
                scopeLabel = $"{executed.Count}-Module TargetedScan";
            }
        }

        return $"{host} {scopeLabel} {ts}.txt";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
