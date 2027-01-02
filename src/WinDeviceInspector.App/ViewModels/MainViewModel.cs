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
using WinDeviceInspector.Core.Classification;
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
    string Value,
    int TargetNavIndex = 0);

public sealed record MemoryDimmRow(
    string Slot,
    string Bank,
    string Manufacturer,
    string PartNumber,
    string Capacity,
    string SpeedMHz,
    string MemoryType,
    string FormFactor,
    string Voltage);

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
    string Status,
    string StatusDotKind = "Unknown",
    string StatusDotToolTip = "");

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
    public required string DataUsageDisplay { get; init; }
    public required bool IsFilterOrVirtualSubInterface { get; init; }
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

public sealed record DisplayTimingRow(
    string Axis,
    string Total,
    string Active,
    string FrontPorch,
    string SyncWidth,
    string Polarity);

public sealed class DisplayMonitorCard : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string HeaderTitle { get; init; }
    public required string CardSubtitle { get; init; }
    public required string FriendlyName { get; init; }
    public required string ConnectedGpuName { get; init; }
    public required string DesktopModeText { get; init; }
    public required string ActiveSignalModeText { get; init; }
    public required string RefreshRateText { get; init; }
    public required string ColorDepthText { get; init; }
    public required string HdrStatusText { get; init; }
    public required string OutputInterfaceText { get; init; }
    public required string PhysicalSizeText { get; init; }
    public required string EdidIdentityText { get; init; }
    public required string PixelClockText { get; init; }
    public required string ScanTypeText { get; init; }
    public required string SupportedModesText { get; init; }
    public required bool IsPrimary { get; init; }
    public required ImmutableArray<DisplayTimingRow> TimingRows { get; init; }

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

public sealed record EventLogRow(
    string Topic,
    string TimeUtc,
    string Level,
    string Provider,
    string EventId,
    string Message)
{
    public string MessagePreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Message)) return "-";
            var single = Message.Replace("\r\n", " ").Replace("\n", " ").Trim();
            return single.Length > 120 ? single[..120] + "..." : single;
        }
    }
}

public sealed class EventTopicCard : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string TopicKey { get; init; }
    public required string Title { get; init; }
    public required string CountBadge { get; init; }
    public required string Subtitle { get; init; }
    public required bool HasErrors { get; init; }
    public required ImmutableArray<EventLogRow> Events { get; init; }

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

public sealed record SystemHealthRow(
    string Category,
    string Name,
    string Status,
    string Detail,
    string Source)
{
    public string DetailPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(Detail)) return "-";
            var single = Detail.Replace("\r\n", " ").Replace("\n", " ").Trim();
            return single.Length > 120 ? single[..120] + "..." : single;
        }
    }
}

public sealed class SystemHealthTopicCard : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string TopicKey { get; init; }
    public required string Title { get; init; }
    public required string CountBadge { get; init; }
    public required string Subtitle { get; init; }
    public required ImmutableArray<SystemHealthRow> Rows { get; init; }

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

public sealed class AudioDeviceCard : INotifyPropertyChanged
{
    private bool _isSelected;
    public required string KindBadge { get; init; } // 播放输出 | 麦克风录音 | 声卡控制器
    public required string Name { get; init; }
    public required string Subtitle { get; init; }
    public required string Status { get; init; }
    public required string DefaultBadge { get; init; }
    public bool HasDefaultBadge => !string.IsNullOrWhiteSpace(DefaultBadge);
    public string DefaultBadgeDisplay => HasDefaultBadge ? DefaultBadge : "-";
    public required string FormatText { get; init; }
    public required string ManufacturerOrDriver { get; init; }
    public required string DeviceId { get; init; }
    public string DirectionKey { get; init; } = "Unknown"; // Render | Capture | Controller
    public string CategoryKey { get; init; } = nameof(AudioIconKind.UnknownAudio);
    public string ConnectionBusType { get; init; } = "-";
    public string ContainerId { get; init; } = "-";
    public string PnpInstanceId { get; init; } = "-";
    public string FormFactor { get; init; } = "-";
    public string PhysicalAssociation { get; init; } = "-";
    public string IconClassificationReason { get; init; } = "-";
    public string CollectionStatus { get; init; } = "Success";
    public ImageSource? DeviceIcon { get; init; }
    public string IconTooltip { get; init; } = string.Empty;

    public string FormatAndBusSummary =>
        string.IsNullOrWhiteSpace(ConnectionBusType) || ConnectionBusType == "-"
            ? FormatText
            : $"{FormatText} · {ConnectionBusType}";

    public string DiagnosticCopyText =>
        $"Device: {Name}\r\n" +
        $"Direction/Kind: {KindBadge} ({DirectionKey})\r\n" +
        $"Status: {Status} | Collection: {CollectionStatus}\r\n" +
        $"Default Role: {(HasDefaultBadge ? DefaultBadge : "None")}\r\n" +
        $"Format: {FormatText}\r\n" +
        $"Bus/FormFactor: {ConnectionBusType} / {FormFactor}\r\n" +
        $"Controller/Source: {ManufacturerOrDriver}\r\n" +
        $"Physical Association: {PhysicalAssociation}\r\n" +
        $"Endpoint/Device ID: {DeviceId}\r\n" +
        $"PnP Instance ID: {PnpInstanceId}\r\n" +
        $"Container ID: {ContainerId}";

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

public sealed record AudioPeripheralRow(
    string Bucket,
    string Kind,
    string Name,
    string Status,
    string SpecOrSpeed,
    string ManufacturerOrFormat,
    string DeviceId)
{
    public string DeviceIdPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DeviceId)) return "-";
            return DeviceId.Length > 48 ? DeviceId[..48] + "..." : DeviceId;
        }
    }
}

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
    private PortablePathInfo _paths;
    private readonly string _defaultReportsDirectory;
    private RedactionPolicy _persistedRedactionPolicy = new();
    private bool _unredactedSessionOnly;
    private int _lastShareableDisabledCount;
    private readonly ExecutionPrivilegeLevel _privilege;
    private readonly ElevationAttemptResult _elevationResult;
    private readonly Func<string, string, Task<string?>> _fallbackPrompt;
    private readonly Func<string, string, Task<bool>> _confirmDialog;
    private readonly Action<bool> _applyThemeCallback;

    private readonly List<DeviceInventoryRow> _allDevices = [];
    private readonly List<RuntimeGridRow> _allRuntimes = [];
    private readonly List<NetworkPortRow> _allNetworkPorts = [];
    private readonly List<NetworkAdapterRow> _allNetworkAdapters = [];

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
    private string _lastRawSha256Full = string.Empty;
    private bool _isSettingsDirty;
    private bool _isImportedExternalReport;
    private string _memorySummaryText = string.Empty;
    private string _runtimeCategoryFilter = "All";
    private string _eventSearchText = string.Empty;
    private string _healthSearchText = string.Empty;
    private bool _healthIssuesOnly;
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
    private string _activeContextBadgeText = string.Empty;
    private NetworkAdapterRow? _selectedNetworkAdapter;
    private bool _showVirtualNetworkAdapters;
    private bool _filterPortsBySelectedAdapter;
    private string _portSearchText = string.Empty;
    private string _portStateFilter = "All";
    private string _networkProxySummary = "-";
    private string _networkVpnSummary = "-";
    private string _networkFirewallSummary = "-";
    private string _networkHostsAndRouteSummary = "-";
    private string _networkPortsNote = string.Empty;
    private string _attentionSummaryHeader = string.Empty;
    private NetworkPortRow? _selectedNetworkPort;
    private EventLogRow? _selectedEventLogRow;
    private string _eventLogSummaryText = string.Empty;
    private EventTopicCard? _selectedEventTopicCard;
    private SystemHealthRow? _selectedSystemHealthRow;
    private SystemHealthTopicCard? _selectedSystemHealthTopicCard;
    private string _systemHealthSummaryText = string.Empty;
    private AudioDeviceCard? _selectedAudioDeviceCard;
    private AudioPeripheralRow? _selectedAudioPeripheralRow;
    private DefaultAudioSummary _defaultPlaybackSummary = AudioPageOrganizer.Organize(null).DefaultPlayback;
    private DefaultAudioSummary _defaultRecordingSummary = AudioPageOrganizer.Organize(null).DefaultRecording;
    private ImageSource? _defaultPlaybackIcon = NativeSystemIconProvider.GetAudioIcon(AudioIconKind.UnknownAudio);
    private ImageSource? _defaultRecordingIcon = NativeSystemIconProvider.GetAudioIcon(AudioIconKind.UnknownAudio);
    private OverviewSummaryRow? _selectedOverviewRow;
    private int _audioGridColumns = 3;
    private string _activePlaybackHeaderText = "0 个";
    private string _activeRecordingHeaderText = "0 个";
    private string _disabledAudioHeaderText = "已禁用设备 (0)";
    private string _disconnectedAudioHeaderText = "已断开 / 不存在的端点 (0)";
    private string _unknownAudioHeaderText = "无法识别或状态未知的端点 (0)";
    private string _audioControllersHeaderText = "声卡控制器与驱动 (0)";
    private string _peripheralsHeaderText = "USB 与鼠标 / 键盘 / HID 外设 (0)";
    private DisplayMonitorCard? _selectedDisplayMonitor;
    private string _audioDefaultSummaryText = "-";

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
        _defaultReportsDirectory = paths.ReportsDirectory;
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
    internal static string FormatHostTransferSummary(double? gbValue, ImmutableArray<SmartAttributeEntry> attrs, string fallbackIdHex, bool isEnglish)
    {
        if (gbValue is double gb)
            return SmartAttributeEntry.FormatGbAutoUnit(gb);
        var raw = attrs.FirstOrDefault(a => string.Equals(a.IdHex, fallbackIdHex, StringComparison.OrdinalIgnoreCase))?.RawValueText;
        if (!string.IsNullOrWhiteSpace(raw) && raw != "-")
        {
            if (raw.Contains("LBA", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("GB", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("TB", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("PB", StringComparison.OrdinalIgnoreCase) ||
                raw.Contains("EB", StringComparison.OrdinalIgnoreCase))
                return raw;
            return isEnglish ? $"{raw} (raw)" : $"{raw} (原始)";
        }
        return "-";
    }

    internal static string ResolveSmartDotKind(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "normal" or "healthy" or "ok" => "Normal",
        "warning" or "critical" or "error" or "bad" or "fail" or "failed" => "Warning",
        "caution" => "Caution",
        _ => "Unknown"
    };

    internal static string BuildSmartDotToolTip(string dotKind, string referenceValue, bool isEnglish)
    {
        string suffix = string.IsNullOrWhiteSpace(referenceValue) ? string.Empty : (isEnglish ? $" — {referenceValue}" : $"：{referenceValue}");
        return dotKind switch
        {
            "Normal" => (isEnglish ? "Normal (within reference)" : "正常（符合参考标准）") + suffix,
            "Warning" => (isEnglish ? "Warning (overheat, low life, or error count)" : "异常告警（温度偏高、寿命偏低或存在错误）") + suffix,
            "Caution" => (isEnglish ? "Caution (attention recommended)" : "注意 / 偏高（建议留意）") + suffix,
            _ => (isEnglish ? "Unknown / unavailable status" : "未知 / 无法确认状态") + suffix
        };
    }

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
    public ObservableCollection<NetworkAdapterRow> ConnectedNetworkAdapters { get; } = new();
    public ObservableCollection<NetworkAdapterRow> OtherNetworkAdapters { get; } = new();
    public ObservableCollection<NetworkAdapterBindingInfo> SelectedAdapterBindings { get; } = new();
    public ObservableCollection<NetworkAdapterAdvancedProperty> SelectedAdapterAdvancedProps { get; } = new();
    public ObservableCollection<NetworkPortRow> FilteredNetworkPorts { get; } = new();
    public ObservableCollection<NetworkRouteRow> NetworkRouteRows { get; } = new();
    public ObservableCollection<DisplayMonitorCard> DisplayMonitorCards { get; } = new();
    public ObservableCollection<DisplayTimingRow> SelectedDisplayTimingRows { get; } = new();
    public ObservableCollection<EventTopicCard> EventTopicCards { get; } = new();
    public ObservableCollection<EventLogRow> FilteredEventLogRows { get; } = new();
    public ObservableCollection<SystemHealthTopicCard> SystemHealthTopicCards { get; } = new();
    public ObservableCollection<SystemHealthRow> FilteredSystemHealthRows { get; } = new();
    private readonly List<AudioDeviceCard> _allActivePlaybackCards = new();
    private readonly List<AudioDeviceCard> _allActiveRecordingCards = new();
    private readonly List<AudioDeviceCard> _allDisabledAudioCards = new();
    private readonly List<AudioDeviceCard> _allDisconnectedAudioCards = new();
    private readonly List<AudioDeviceCard> _allUnknownAudioCards = new();
    private readonly List<AudioDeviceCard> _allAudioControllerCards = new();
    private string _audioSearchQuery = string.Empty;
    private string _audioDirectionFilter = "All";
    private string _audioStateFilter = "All";
    private string _audioCategoryFilter = "All";
    private string _audioFilterStatusText = string.Empty;
    private string _audioStatisticsText = string.Empty;
    private bool _hasAudioScanAttempted;

    public ObservableCollection<AudioDeviceCard> AudioDeviceCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> ActivePlaybackCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> ActiveRecordingCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> DisabledAudioCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> DisconnectedAudioCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> UnknownAudioCards { get; } = new();
    public ObservableCollection<AudioDeviceCard> AudioControllerCards { get; } = new();
    public ObservableCollection<AudioPeripheralRow> FilteredAudioPeripheralRows { get; } = new();

    public string AudioSearchQuery
    {
        get => _audioSearchQuery;
        set
        {
            var next = value ?? string.Empty;
            if (_audioSearchQuery == next) return;
            _audioSearchQuery = next;
            OnPropertyChanged();
            ApplyAudioFilters();
        }
    }

    public string AudioDirectionFilter
    {
        get => _audioDirectionFilter;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "All" : value;
            if (_audioDirectionFilter == next) return;
            _audioDirectionFilter = next;
            OnPropertyChanged();
            ApplyAudioFilters();
        }
    }

    public string AudioStateFilter
    {
        get => _audioStateFilter;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "All" : value;
            if (_audioStateFilter == next) return;
            _audioStateFilter = next;
            OnPropertyChanged();
            ApplyAudioFilters();
        }
    }

    public string AudioCategoryFilter
    {
        get => _audioCategoryFilter;
        set
        {
            var next = string.IsNullOrWhiteSpace(value) ? "All" : value;
            if (_audioCategoryFilter == next) return;
            _audioCategoryFilter = next;
            OnPropertyChanged();
            ApplyAudioFilters();
        }
    }

    public string AudioFilterStatusText
    {
        get => _audioFilterStatusText;
        private set { if (_audioFilterStatusText != value) { _audioFilterStatusText = value; OnPropertyChanged(); } }
    }

    public string AudioStatisticsText
    {
        get => _audioStatisticsText;
        private set { if (_audioStatisticsText != value) { _audioStatisticsText = value; OnPropertyChanged(); } }
    }

    public void ClearAudioFilters()
    {
        _audioSearchQuery = string.Empty;
        _audioDirectionFilter = "All";
        _audioStateFilter = "All";
        _audioCategoryFilter = "All";
        OnPropertyChanged(nameof(AudioSearchQuery));
        OnPropertyChanged(nameof(AudioDirectionFilter));
        OnPropertyChanged(nameof(AudioStateFilter));
        OnPropertyChanged(nameof(AudioCategoryFilter));
        ApplyAudioFilters();
    }

    private void ApplyAudioFilters()
    {
        bool Matches(AudioDeviceCard c)
        {
            if (_audioDirectionFilter != "All" && !string.Equals(c.DirectionKey, _audioDirectionFilter, StringComparison.OrdinalIgnoreCase))
                return false;
            if (_audioStateFilter != "All")
            {
                if (_audioStateFilter == "Disconnected")
                {
                    if (!string.Equals(c.Status, "Unplugged", StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(c.Status, "NotPresent", StringComparison.OrdinalIgnoreCase))
                        return false;
                }
                else if (!string.Equals(c.Status, _audioStateFilter, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }
            if (_audioCategoryFilter != "All" && !string.Equals(c.CategoryKey, _audioCategoryFilter, StringComparison.OrdinalIgnoreCase))
                return false;
            if (!string.IsNullOrWhiteSpace(_audioSearchQuery))
            {
                var q = _audioSearchQuery.Trim();
                bool hit = c.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.DeviceId.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.ManufacturerOrDriver.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.ConnectionBusType.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                           c.KindBadge.Contains(q, StringComparison.OrdinalIgnoreCase);
                if (!hit) return false;
            }
            return true;
        }

        static void Sync(ObservableCollection<AudioDeviceCard> target, List<AudioDeviceCard> source, Func<AudioDeviceCard, bool> pred)
        {
            target.Clear();
            foreach (var item in source)
            {
                if (pred(item)) target.Add(item);
            }
        }

        Sync(ActivePlaybackCards, _allActivePlaybackCards, Matches);
        Sync(ActiveRecordingCards, _allActiveRecordingCards, Matches);
        Sync(DisabledAudioCards, _allDisabledAudioCards, Matches);
        Sync(DisconnectedAudioCards, _allDisconnectedAudioCards, Matches);
        Sync(UnknownAudioCards, _allUnknownAudioCards, Matches);
        Sync(AudioControllerCards, _allAudioControllerCards, Matches);

        ActivePlaybackHeaderText = T($"共 {ActivePlaybackCards.Count} 个可用播放端点", $"{ActivePlaybackCards.Count} active playback endpoint(s)");
        ActiveRecordingHeaderText = T($"共 {ActiveRecordingCards.Count} 个可用录音端点", $"{ActiveRecordingCards.Count} active recording endpoint(s)");
        DisabledAudioHeaderText = T($"已禁用设备（{DisabledAudioCards.Count}）", $"Disabled Devices ({DisabledAudioCards.Count})");
        DisconnectedAudioHeaderText = T($"已断开 / 不存在的端点（{DisconnectedAudioCards.Count}）", $"Disconnected / NotPresent Endpoints ({DisconnectedAudioCards.Count})");
        UnknownAudioHeaderText = T($"无法识别或状态未知的端点（{UnknownAudioCards.Count}）", $"Unknown State Endpoints ({UnknownAudioCards.Count})");
        AudioControllersHeaderText = T($"声卡控制器与驱动（{AudioControllerCards.Count}）", $"Audio Controllers & Drivers ({AudioControllerCards.Count})");

        int totalEndpoints = _allActivePlaybackCards.Count + _allActiveRecordingCards.Count +
                             _allDisabledAudioCards.Count + _allDisconnectedAudioCards.Count + _allUnknownAudioCards.Count;
        int visibleEndpoints = ActivePlaybackCards.Count + ActiveRecordingCards.Count +
                               DisabledAudioCards.Count + DisconnectedAudioCards.Count + UnknownAudioCards.Count;

        if (!_hasAudioScanAttempted)
        {
            AudioFilterStatusText = T("尚未扫描音频设备（只读筛选将在扫描后启用）", "Not scanned yet");
        }
        else if (totalEndpoints == 0)
        {
            AudioFilterStatusText = T("当前快照未采集到音频端点（请检查系统音频服务或权限）", "No audio endpoints in current snapshot");
        }
        else if (visibleEndpoints == 0)
        {
            AudioFilterStatusText = T($"筛选结果为空（共 {totalEndpoints} 个端点被过滤，点击清除筛选恢复）", $"No matching endpoints ({totalEndpoints} filtered out)");
        }
        else
        {
            AudioFilterStatusText = T($"显示 {visibleEndpoints} / {totalEndpoints} 个端点（仅基于当前只读快照）", $"Showing {visibleEndpoints} / {totalEndpoints} endpoint(s) (read-only snapshot)");
        }
    }
    public ObservableCollection<string> OverviewAttentionItems { get; } = new();
    public ObservableCollection<OverviewAttentionLink> OverviewAttentionLinks { get; } = new();
    public sealed record OverviewAttentionLink(string Text, int TargetNavIndex);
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
            if (_filterPortsBySelectedAdapter) ApplyPortFilter();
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
    public string NetworkFirewallSummary { get => _networkFirewallSummary; private set { if (_networkFirewallSummary != value) { _networkFirewallSummary = value; OnPropertyChanged(); } } }
    public string NetworkHostsAndRouteSummary { get => _networkHostsAndRouteSummary; private set { if (_networkHostsAndRouteSummary != value) { _networkHostsAndRouteSummary = value; OnPropertyChanged(); } } }
    public string AttentionSummaryHeader { get => _attentionSummaryHeader; private set { if (_attentionSummaryHeader != value) { _attentionSummaryHeader = value; OnPropertyChanged(); } } }
    public bool HasAttentionItems => OverviewAttentionItems.Count > 0;
    public string NetworkPortsNote { get => _networkPortsNote; private set { if (_networkPortsNote != value) { _networkPortsNote = value; OnPropertyChanged(); } } }
    public string OtherNetworkAdaptersHeader => T($"未连接 / 虚拟 / 筛选器接口 ({OtherNetworkAdapters.Count} 项 · 点击展开)", $"Disconnected / Virtual / Filter Interfaces ({OtherNetworkAdapters.Count} · Click to expand)");

    public NetworkPortRow? SelectedNetworkPort
    {
        get => _selectedNetworkPort;
        set
        {
            if (Equals(_selectedNetworkPort, value)) return;
            _selectedNetworkPort = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedNetworkPortDetail));
        }
    }

    public string SelectedNetworkPortDetail => _selectedNetworkPort is { } p
        ? $"{p.Protocol}  |  {p.State}  |  本地: {p.LocalEndpoint}  →  远程: {p.RemoteEndpoint}\n进程: {p.ProcessName} (PID {p.PidText})  |  路径: {p.ProcessPath}"
        : T("点击上方任意端口或连接行，可在此查看完整进程路径与端点详情。", "Select any port or connection row above to view full process path & endpoint details.");

    public EventLogRow? SelectedEventLogRow
    {
        get => _selectedEventLogRow;
        set
        {
            if (Equals(_selectedEventLogRow, value)) return;
            _selectedEventLogRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedEventLogDetail));
        }
    }

    public string SelectedEventLogDetail => _selectedEventLogRow is { } ev
        ? $"[{ev.Topic}] {ev.TimeUtc}  |  {ev.Level}  |  来源: {ev.Provider}  |  Event ID: {ev.EventId}\n\n{ev.Message}"
        : T("点击上方任意事件记录，可在此展开查看完整错误描述与堆栈。", "Select any event row above to inspect the full message.");

    public string EventLogSummaryText { get => _eventLogSummaryText; private set { if (_eventLogSummaryText != value) { _eventLogSummaryText = value; OnPropertyChanged(); } } }

    public string EventSearchText
    {
        get => _eventSearchText;
        set
        {
            if (_eventSearchText == value) return;
            _eventSearchText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasEventSearchText));
            ApplyEventFilter();
        }
    }
    public bool HasEventSearchText => !string.IsNullOrEmpty(_eventSearchText);
    public void ClearEventSearch() => EventSearchText = string.Empty;

    private void ApplyEventFilter()
    {
        FilteredEventLogRows.Clear();
        if (_selectedEventTopicCard is not null)
        {
            var q = _eventSearchText?.Trim() ?? string.Empty;
            foreach (var ev in _selectedEventTopicCard.Events)
            {
                if (!string.IsNullOrEmpty(q) &&
                    !ev.Level.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !ev.Provider.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !ev.EventId.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !ev.Message.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                FilteredEventLogRows.Add(ev);
            }
        }
        SelectedEventLogRow = FilteredEventLogRows.FirstOrDefault();
    }

    public EventTopicCard? SelectedEventTopicCard
    {
        get => _selectedEventTopicCard;
        set
        {
            if (ReferenceEquals(_selectedEventTopicCard, value)) return;
            _selectedEventTopicCard = value;
            foreach (var c in EventTopicCards)
                c.IsSelected = ReferenceEquals(c, value);
            ApplyEventFilter();
            OnPropertyChanged();
        }
    }

    public void SelectEventTopicCard(EventTopicCard? card)
    {
        if (card is not null) SelectedEventTopicCard = card;
    }

    public SystemHealthRow? SelectedSystemHealthRow
    {
        get => _selectedSystemHealthRow;
        set
        {
            if (Equals(_selectedSystemHealthRow, value)) return;
            _selectedSystemHealthRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedSystemHealthDetail));
        }
    }

    public string SelectedSystemHealthDetail => _selectedSystemHealthRow is { } row
        ? $"[{row.Category}] {row.Name}  |  状态: {row.Status}  |  来源: {row.Source}\n\n{row.Detail}"
        : T("点击上方任意健康/启动项记录，可在此展开查看完整路径、命令或状态详情。", "Select any row above to inspect the full path, command, or status detail.");

    public string SystemHealthSummaryText
    {
        get => _systemHealthSummaryText;
        private set
        {
            if (_systemHealthSummaryText == value) return;
            _systemHealthSummaryText = value;
            OnPropertyChanged();
        }
    }

    public string HealthSearchText
    {
        get => _healthSearchText;
        set
        {
            if (_healthSearchText == value) return;
            _healthSearchText = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasHealthSearchText));
            ApplySystemHealthFilter();
        }
    }
    public bool HasHealthSearchText => !string.IsNullOrEmpty(_healthSearchText);
    public void ClearHealthSearch() => HealthSearchText = string.Empty;

    public bool HealthIssuesOnly
    {
        get => _healthIssuesOnly;
        set
        {
            if (_healthIssuesOnly == value) return;
            _healthIssuesOnly = value;
            OnPropertyChanged();
            ApplySystemHealthFilter();
        }
    }

    private void ApplySystemHealthFilter()
    {
        FilteredSystemHealthRows.Clear();
        if (_selectedSystemHealthTopicCard is not null)
        {
            var q = _healthSearchText?.Trim() ?? string.Empty;
            foreach (var r in _selectedSystemHealthTopicCard.Rows)
            {
                if (_healthIssuesOnly)
                {
                    bool isIssue = r.Status.Contains("Warn", StringComparison.OrdinalIgnoreCase) ||
                                   r.Status.Contains("Fail", StringComparison.OrdinalIgnoreCase) ||
                                   r.Status.Contains("Error", StringComparison.OrdinalIgnoreCase) ||
                                   r.Status.Contains("Pending", StringComparison.OrdinalIgnoreCase) ||
                                   r.Status.Contains("Conflict", StringComparison.OrdinalIgnoreCase) ||
                                   r.Status.Contains("警") || r.Status.Contains("异") || r.Status.Contains("待重启") || r.Status.Contains("冲突");
                    if (!isIssue) continue;
                }
                if (!string.IsNullOrEmpty(q) &&
                    !r.Category.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !r.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !r.Status.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !r.Detail.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !r.Source.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                FilteredSystemHealthRows.Add(r);
            }
        }
        SelectedSystemHealthRow = FilteredSystemHealthRows.FirstOrDefault();
    }

    public SystemHealthTopicCard? SelectedSystemHealthTopicCard
    {
        get => _selectedSystemHealthTopicCard;
        set
        {
            if (ReferenceEquals(_selectedSystemHealthTopicCard, value)) return;
            _selectedSystemHealthTopicCard = value;
            foreach (var c in SystemHealthTopicCards)
                c.IsSelected = ReferenceEquals(c, value);
            ApplySystemHealthFilter();
            OnPropertyChanged();
        }
    }

    public void SelectSystemHealthTopicCard(SystemHealthTopicCard? card)
    {
        if (card is not null) SelectedSystemHealthTopicCard = card;
    }

    public AudioDeviceCard? SelectedAudioDeviceCard
    {
        get => _selectedAudioDeviceCard;
        set
        {
            if (ReferenceEquals(_selectedAudioDeviceCard, value)) return;
            _selectedAudioDeviceCard = value;
            foreach (var c in AudioDeviceCards)
                c.IsSelected = ReferenceEquals(c, value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedAudioDeviceCard));
        }
    }

    public bool HasSelectedAudioDeviceCard => _selectedAudioDeviceCard is not null;

    public DefaultAudioSummary DefaultPlaybackSummary
    {
        get => _defaultPlaybackSummary;
        private set
        {
            if (!Equals(_defaultPlaybackSummary, value))
            {
                _defaultPlaybackSummary = value;
                DefaultPlaybackIcon = NativeSystemIconProvider.GetAudioIcon(value.IconKind);
                OnPropertyChanged();
            }
        }
    }

    public DefaultAudioSummary DefaultRecordingSummary
    {
        get => _defaultRecordingSummary;
        private set
        {
            if (!Equals(_defaultRecordingSummary, value))
            {
                _defaultRecordingSummary = value;
                DefaultRecordingIcon = NativeSystemIconProvider.GetAudioIcon(value.IconKind);
                OnPropertyChanged();
            }
        }
    }

    public ImageSource? DefaultPlaybackIcon
    {
        get => _defaultPlaybackIcon;
        private set { if (!ReferenceEquals(_defaultPlaybackIcon, value)) { _defaultPlaybackIcon = value; OnPropertyChanged(); } }
    }

    public ImageSource? DefaultRecordingIcon
    {
        get => _defaultRecordingIcon;
        private set { if (!ReferenceEquals(_defaultRecordingIcon, value)) { _defaultRecordingIcon = value; OnPropertyChanged(); } }
    }

    public OverviewSummaryRow? SelectedOverviewRow
    {
        get => _selectedOverviewRow;
        set { if (!Equals(_selectedOverviewRow, value)) { _selectedOverviewRow = value; OnPropertyChanged(); } }
    }

    public int AudioGridColumns
    {
        get => _audioGridColumns;
        set { if (_audioGridColumns != value) { _audioGridColumns = value; OnPropertyChanged(); } }
    }

    public string ActivePlaybackHeaderText { get => _activePlaybackHeaderText; private set { if (_activePlaybackHeaderText != value) { _activePlaybackHeaderText = value; OnPropertyChanged(); } } }
    public string ActiveRecordingHeaderText { get => _activeRecordingHeaderText; private set { if (_activeRecordingHeaderText != value) { _activeRecordingHeaderText = value; OnPropertyChanged(); } } }
    public string DisabledAudioHeaderText { get => _disabledAudioHeaderText; private set { if (_disabledAudioHeaderText != value) { _disabledAudioHeaderText = value; OnPropertyChanged(); } } }
    public string DisconnectedAudioHeaderText { get => _disconnectedAudioHeaderText; private set { if (_disconnectedAudioHeaderText != value) { _disconnectedAudioHeaderText = value; OnPropertyChanged(); } } }
    public string UnknownAudioHeaderText { get => _unknownAudioHeaderText; private set { if (_unknownAudioHeaderText != value) { _unknownAudioHeaderText = value; OnPropertyChanged(); } } }
    public string AudioControllersHeaderText { get => _audioControllersHeaderText; private set { if (_audioControllersHeaderText != value) { _audioControllersHeaderText = value; OnPropertyChanged(); } } }
    public string PeripheralsHeaderText { get => _peripheralsHeaderText; private set { if (_peripheralsHeaderText != value) { _peripheralsHeaderText = value; OnPropertyChanged(); } } }

    public void SelectAudioDeviceCard(AudioDeviceCard? card)
    {
        if (card is not null) SelectedAudioDeviceCard = card;
    }

    public AudioPeripheralRow? SelectedAudioPeripheralRow
    {
        get => _selectedAudioPeripheralRow;
        set
        {
            if (Equals(_selectedAudioPeripheralRow, value)) return;
            _selectedAudioPeripheralRow = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(SelectedAudioPeripheralDetail));
        }
    }

    public string SelectedAudioPeripheralDetail => _selectedAudioPeripheralRow is { } row
        ? $"[{row.Kind}] {row.Name}  |  状态: {row.Status}\n规格/速率/驱动: {row.SpecOrSpeed}  |  厂商: {row.ManufacturerOrFormat}\n设备标识 (ID): {row.DeviceId}"
        : T("点击上方任意 USB / 鼠标 / 键盘外设，可在此查看完整 VID_PID 与实例 ID。", "Select any USB / Mouse / Keyboard row above to inspect full VID_PID and instance ID.");

    public bool ShowVirtualNetworkAdapters
    {
        get => _showVirtualNetworkAdapters;
        set
        {
            if (_showVirtualNetworkAdapters == value) return;
            _showVirtualNetworkAdapters = value;
            OnPropertyChanged();
            ApplyNetworkAdapterFilter();
        }
    }

    public bool FilterPortsBySelectedAdapter
    {
        get => _filterPortsBySelectedAdapter;
        set
        {
            if (_filterPortsBySelectedAdapter == value) return;
            _filterPortsBySelectedAdapter = value;
            OnPropertyChanged();
            ApplyPortFilter();
        }
    }

    public DisplayMonitorCard? SelectedDisplayMonitor
    {
        get => _selectedDisplayMonitor;
        set
        {
            if (ReferenceEquals(_selectedDisplayMonitor, value)) return;
            _selectedDisplayMonitor = value;
            foreach (var c in DisplayMonitorCards)
                c.IsSelected = ReferenceEquals(c, value);
            SelectedDisplayTimingRows.Clear();
            if (value is not null)
            {
                foreach (var r in value.TimingRows)
                    SelectedDisplayTimingRows.Add(r);
            }
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedDisplayMonitor));
            OnPropertyChanged(nameof(ShowDisplayEmptyHint));
            OnPropertyChanged(nameof(SelectedDisplayHasNoTimings));
        }
    }

    public bool HasSelectedDisplayMonitor => _selectedDisplayMonitor is not null;
    public bool ShowDisplayEmptyHint => DisplayMonitorCards.Count == 0;
    public bool SelectedDisplayHasNoTimings => _selectedDisplayMonitor is not null && SelectedDisplayTimingRows.Count == 0;
    public void SelectDisplayMonitor(DisplayMonitorCard? card)
    {
        if (card is not null) SelectedDisplayMonitor = card;
        OnPropertyChanged(nameof(SelectedDisplayHasNoTimings));
    }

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
            OnPropertyChanged(nameof(HasSelectedDiskSmartNotice));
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
    public bool SelectedDiskHasNormalizedColumns =>
        HasSelectedStorageDisk &&
        !string.Equals(SelectedStorageDisk?.BusType, "NVMe", StringComparison.OrdinalIgnoreCase) &&
        SelectedDiskSmartRows.Count(r => r.Current != "-" || r.Worst != "-" || r.Threshold != "-") >= 2;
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
    public bool HasSelectedDiskSmartNotice => !string.IsNullOrWhiteSpace(SelectedDiskSmartNotice);
    public string SelectedDiskSmartNotice
    {
        get
        {
            if (SelectedStorageDisk is not { } d)
                return string.Empty;

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(d.LimitationNote))
                parts.Add(FormatSmartLimitationNote(d.LimitationNote, IsEnglishUi));

            if (d.SmartSource.Contains("LOG_SENSE", StringComparison.OrdinalIgnoreCase) &&
                (d.HealthKind == "Unknown" || string.Equals(d.HealthText, "未知", StringComparison.OrdinalIgnoreCase)))
            {
                parts.Add(T(
                    "说明：SAS/SCSI LOG SENSE 协议本身不返回百分比健康度，因此健康度显示未知/N/A 属于正常现象；已读出的温度、通电时间与次数为真实硬件回报。",
                    "Note: SCSI LOG SENSE does not expose percentage health, so N/A health is expected; reported temperature, POH, and cycle counters are genuine hardware values."));
            }
            else if (d.SmartSource.Contains("AccessDenied", StringComparison.OrdinalIgnoreCase) ||
                     d.SmartSource.Contains("PermissionDenied", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(T(
                    "说明：当前权限无法读取物理盘 SMART，请右键「以管理员身份运行」后重试。",
                    "Note: Physical drive SMART requires Administrator privileges. Re-run as Administrator and retry."));
            }
            else if (d.SmartSource.Contains("StorageDeviceTemperatureProperty", StringComparison.OrdinalIgnoreCase))
            {
                parts.Add(T(
                    "说明：当前 USB 硬盘盒桥接芯片仅暴露温度传感器，未透传完整 SMART 属性表。",
                    "Note: This USB bridge only exposes a temperature sensor and does not pass through full SMART attributes."));
            }
            else if (d.Attributes.IsEmpty && parts.Count == 0)
            {
                parts.Add(T(
                    "说明：该磁盘控制器未返回 SMART 属性表（可能是 RAID/VMD 驱动如 iaStorVD 或 USB 桥接限制，并不代表磁盘损坏）。",
                    "Note: Controller did not return SMART attributes (may be RAID/VMD miniport such as iaStorVD or USB bridge limitation; does not indicate drive failure)."));
            }

            return string.Join(" ", parts);
        }
    }

    public event Action<string, int, bool, int>? ShareableExportCompleted;

    public void ApplyGlobalSearchSelection(int targetNavIndex, string? keyword)
    {
        SelectedNavIndex = targetNavIndex;
        if (string.IsNullOrWhiteSpace(keyword))
            return;

        var needle = keyword.Trim();
        switch (targetNavIndex)
        {
            case 2:
                RuntimeSearchText = needle;
                break;
            case 4:
                DeviceSearchText = needle;
                break;
            case 5:
                var disk = StorageDiskCards.FirstOrDefault(d =>
                    d.Model.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    d.DriveLettersText.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    d.SmartSource.Contains(needle, StringComparison.OrdinalIgnoreCase));
                if (disk is not null)
                {
                    IsStorageTileMode = false;
                    SelectedStorageDisk = disk;
                }
                break;
            case 6:
                PortSearchText = needle;
                break;
            case 7:
                foreach (var topic in EventTopicCards)
                {
                    var ev = topic.Events.FirstOrDefault(r =>
                        r.Provider.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        r.Message.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        r.Topic.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        r.EventId.Contains(needle, StringComparison.OrdinalIgnoreCase));
                    if (ev is not null)
                    {
                        SelectedEventTopicCard = topic;
                        SelectedEventLogRow = ev;
                        break;
                    }
                }
                break;
            case 11:
                foreach (var card in SystemHealthTopicCards)
                {
                    var row = card.Rows.FirstOrDefault(r =>
                        r.Name.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        r.Detail.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                        r.Category.Contains(needle, StringComparison.OrdinalIgnoreCase));
                    if (row is not null)
                    {
                        SelectedSystemHealthTopicCard = card;
                        SelectedSystemHealthRow = row;
                        break;
                    }
                }
                break;
            case 12:
                var disp = DisplayMonitorCards.FirstOrDefault(m =>
                    m.HeaderTitle.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    m.FriendlyName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    m.ConnectedGpuName.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    m.CardSubtitle.Contains(needle, StringComparison.OrdinalIgnoreCase) ||
                    m.EdidIdentityText.Contains(needle, StringComparison.OrdinalIgnoreCase));
                if (disp is not null)
                    SelectedDisplayMonitor = disp;
                break;
            case 13:
                AudioSearchQuery = needle;
                break;
        }
    }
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

    internal static bool TryResolveSafeReportsDirectoryInsideRoot(
        string portableRoot,
        string? candidateDir,
        bool createIfMissing,
        out string? safeFullDir,
        out string? errorReason)
    {
        safeFullDir = null;
        errorReason = null;
        if (string.IsNullOrWhiteSpace(candidateDir))
        {
            errorReason = "Directory path is empty.";
            return false;
        }
        try
        {
            var fullRoot = Path.GetFullPath(portableRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var trimmed = candidateDir.Trim();
            // Resolve relative paths strictly against PortableRoot (never process CWD).
            var combined = Path.IsPathRooted(trimmed) ? trimmed : Path.Combine(fullRoot, trimmed);
            var fullCandidate = Path.GetFullPath(combined).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!fullCandidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                errorReason = "Reports directory must be a dedicated subfolder inside PortableRoot (not outside root and not PortableRoot itself).";
                return false;
            }
            var relDir = Path.GetRelativePath(fullRoot, fullCandidate);
            if (!LocalScanHistoryStore.IsSafeCustomReportsRelativeDir(relDir))
            {
                errorReason = "Reports directory cannot be PortableRoot itself or internal .wdi_config / .wdi_history directories.";
                return false;
            }
            if (createIfMissing)
            {
                if (!LocalScanHistoryStore.EnsureSafeDirectoryInsideRoot(fullRoot, relDir, out safeFullDir, out errorReason))
                    return false;
                return true;
            }
            // When loading persisted settings, accept an in-root non-reserved path even if the leaf folder
            // temporarily does not exist, as long as NO existing segment along the path is a ReparsePoint.
            var cursor = fullRoot;
            foreach (var seg in relDir.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
            {
                cursor = Path.Combine(cursor, seg);
                if (File.Exists(cursor) || Directory.Exists(cursor) || Path.Exists(cursor))
                {
                    if ((File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0)
                    {
                        errorReason = $"Blocked: segment '{seg}' is a ReparsePoint/Junction/Symlink.";
                        return false;
                    }
                    if (!Directory.Exists(cursor))
                    {
                        errorReason = $"Blocked: segment '{seg}' is not a directory.";
                        return false;
                    }
                }
            }
            safeFullDir = fullCandidate;
            return true;
        }
        catch (Exception ex)
        {
            errorReason = ex.Message;
            return false;
        }
    }

    internal static bool TryValidateSafeTxtReportToOpen(
        string? candidatePath,
        string? portableRoot,
        bool requireInsideRoot,
        out string? safeFullPath,
        out string? errorReason,
        string? reportsDirectory = null)
    {
        safeFullPath = null;
        errorReason = null;
        if (string.IsNullOrWhiteSpace(candidatePath))
        {
            errorReason = "Report path is empty.";
            return false;
        }
        if (requireInsideRoot)
        {
            if (string.IsNullOrWhiteSpace(portableRoot))
            {
                errorReason = "PortableRoot is unavailable.";
                return false;
            }
            string relPath;
            if (Path.IsPathRooted(candidatePath))
            {
                var fullRoot = Path.GetFullPath(portableRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var fullCandidate = Path.GetFullPath(candidatePath);
                if (!fullCandidate.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                {
                    errorReason = "Blocked: report path escapes PortableRoot.";
                    return false;
                }
                relPath = Path.GetRelativePath(fullRoot, fullCandidate);
            }
            else
            {
                relPath = candidatePath;
            }
            var effectivePaths = new PortablePathInfo
            {
                PortableRoot = portableRoot,
                ReportsDirectory = string.IsNullOrWhiteSpace(reportsDirectory)
                    ? Path.Combine(portableRoot, "Reports")
                    : reportsDirectory,
                SourceDescription = "Validate"
            };
            if (!LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(relPath, effectivePaths))
            {
                errorReason = "Blocked: only .txt files under the configured reports directory are allowed.";
                return false;
            }
            var resolved = LocalScanHistoryStore.ResolveSafePathInsideRoot(portableRoot, relPath);
            if (resolved is null)
            {
                errorReason = "Blocked: path traversal or ReparsePoint detected.";
                return false;
            }
            if (!LocalScanHistoryStore.IsSafeTextFileToOpen(resolved, out errorReason))
                return false;
            safeFullPath = resolved;
            return true;
        }

        if (!LocalScanHistoryStore.IsSafeTextFileToOpen(candidatePath, out errorReason))
            return false;
        safeFullPath = Path.GetFullPath(candidatePath);
        return true;
    }

    public void SetCustomReportsDirectory(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return;
        if (!TryResolveSafeReportsDirectoryInsideRoot(_paths.PortableRoot, dir, createIfMissing: true, out var safeFull, out var reason) ||
            string.IsNullOrWhiteSpace(safeFull))
        {
            SettingsStatusNote = T(
                $"已拒绝该报告输出目录：{reason}",
                $"Reports directory rejected: {reason}");
            StatusMessage = SettingsStatusNote;
            return;
        }
        var prevDir = _paths.ReportsDirectory;
        _paths = _paths with { ReportsDirectory = safeFull };
        OnPropertyChanged(nameof(ReportsDirDisplay));
        bool saved = SaveSettings();
        bool changed = !string.Equals(prevDir, safeFull, StringComparison.OrdinalIgnoreCase);
        var migrateNote = changed
            ? T("（旧目录中的历史报告未自动迁移。）", " (Existing reports in the previous folder are NOT migrated automatically.)")
            : string.Empty;
        StatusMessage = saved
            ? T($"报告输出目录已更改并保存：{safeFull}{migrateNote}", $"Reports directory updated & saved: {safeFull}{migrateNote}")
            : T($"报告输出目录已切换（仅当前会话生效，配置保存失败）：{SettingsStatusNote}{migrateNote}", $"Reports directory updated for this session only (save failed): {SettingsStatusNote}{migrateNote}");
    }

    public void ResetDefaultReportsDirectory()
    {
        _paths = _paths with { ReportsDirectory = _defaultReportsDirectory };
        OnPropertyChanged(nameof(ReportsDirDisplay));
        bool saved = SaveSettings();
        StatusMessage = saved
            ? T($"已恢复默认报告目录并保存：{_defaultReportsDirectory}", $"Restored & saved default reports directory: {_defaultReportsDirectory}")
            : T($"已恢复默认报告目录（仅当前会话生效，配置保存失败）：{SettingsStatusNote}", $"Restored default reports directory for this session only (save failed): {SettingsStatusNote}");
    }
    public string SettingsPathDisplay => UserSettingsStore.GetSettingsFilePath(_paths);
    public string SoftwareVersionDisplay => App.GetApplicationVersion();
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
        ? T("当前状态：全量无脱敏（Agent 完整诊断模式）— 含真实 IP/MAC/主机名/序列号/代理信息与本地路径，请勿直接公开发布。",
            "Current Mode: FULL UNREDACTED (AI Agent Diagnostic Mode) — Contains real IPs, MACs, hostnames, serials, proxy info & paths; do NOT publish publicly.")
        : T("当前状态：隐私保护模式 — 生成「分享副本」时按下方勾选项自动脱敏（原始报告始终完整保留）。",
            "Current Mode: Privacy Protected — Shareable copies redact checked items below (raw reports always stay unredacted).");

    public string Ipv6GateNotice => IsEnglishUi
        ? "IPv6 Auto-Redaction: Disabled (IPv6 addresses remain unredacted; please review manually before sharing)"
        : "IPv6 自动脱敏：当前已关闭（IPv6 地址暂保留原值，分享前请人工复核）";

    internal static string FormatSmartLimitationNote(string note, bool isEnglish)
    {
        if (isEnglish || string.IsNullOrWhiteSpace(note))
            return note;

        if (note.Contains("Skipped USB SMART pass-through per user setting", StringComparison.OrdinalIgnoreCase))
            return "已按用户设置跳过外接 USB 硬盘盒 SMART 透传。";
        if (note.Contains("NoMedia or 0-byte disk placeholder", StringComparison.OrdinalIgnoreCase))
            return "已自动跳过 SMART 透传（检测到 NoMedia 或 0 字节空盘位）。";
        if (note.Contains("SAT Pass-Through", StringComparison.OrdinalIgnoreCase) && note.Contains("LOG SENSE", StringComparison.OrdinalIgnoreCase))
            return "已通过 USB/SCSI SAT 透传读取 ATA SMART，缺失字段已通过 SCSI LOG SENSE（0Dh/15h/2Fh/0Eh 页）补全。";
        if (note.Contains("SAT Pass-Through", StringComparison.OrdinalIgnoreCase))
            return "已通过 USB/SCSI SAT 透传读取 ATA SMART 属性。";
        if (note.Contains("SMART_RCV_DRIVE_DATA", StringComparison.OrdinalIgnoreCase))
            return "已通过 SMART_RCV_DRIVE_DATA 读取 ATA SMART 属性。";
        if (note.Contains("NVMe SMART / Health Information Log", StringComparison.OrdinalIgnoreCase))
            return "已通过 DeviceIoControl 读取 NVMe SMART / 健康信息日志（Log Page 02h）。";
        if (note.Contains("SCSI/SAS LOG SENSE", StringComparison.OrdinalIgnoreCase))
            return "已通过 SCSI Pass-Through 读取 SAS/SCSI LOG SENSE 日志（0Dh/15h/2Fh/0Eh 页）。";
        if (note.Contains("exposed temperature only", StringComparison.OrdinalIgnoreCase))
            return "该 USB 桥接仅返回温度传感器数据（完整 SMART 属性不可用）。";
        if (note.Contains("did not pass through SMART counters", StringComparison.OrdinalIgnoreCase))
            return "USB 桥接或 RAID 控制器未透传 SMART 计数。";
        if (note.Contains("require elevated access", StringComparison.OrdinalIgnoreCase))
            return "SMART 可靠性计数不可用，或需要管理员权限读取。";
        if (note.Contains("AccessDenied (Win32=5)", StringComparison.OrdinalIgnoreCase))
            return "访问被拒绝（Win32=5，请右键以管理员身份运行）。";
        return note;
    }

    internal static string FormatDiskCapacityDisplay(ulong sizeBytes)
    {
        double gb = sizeBytes / (1000.0 * 1000.0 * 1000.0);
        return gb >= 1000.0 ? $"{gb / 1000.0:F2} TB ({gb:F1} GB)" : $"{gb:F1} GB";
    }

    internal static string FormatSmartReferenceValue(string idHex, string name, string? busType, bool isEnglish = false)
    {
        bool isNvme = string.Equals(busType, "NVMe", StringComparison.OrdinalIgnoreCase);
        return idHex.ToUpperInvariant() switch
        {
            "01" when isNvme => isEnglish ? "Should be 0 (non-zero = alert)" : "应为 0 (非 0 告警)",
            "01" => isEnglish ? "Should be 0 (some vendors encode raw)" : "应为 0 (部分厂商为内部编码，参考阈值)",
            "02" when isNvme => isEnglish ? "Normal < 50°C (≥ 70°C alert)" : "正常 < 50°C (≥ 70°C 告警)",
            "03" when isNvme => isEnglish ? "≥ threshold (usually 100%)" : "≥ 阈值 (通常 100%)",
            "04" when isNvme => isEnglish ? "Spare warning threshold" : "备用空间警戒线",
            "04" => isEnglish ? "Start/stop counter (info)" : "启停周期累计 (仅参考)",
            "05" when isNvme => isEnglish ? "< 90% (health ≥ 10%)" : "< 90% (健康度 ≥ 10%)",
            "05" => isEnglish ? "Should be 0 (> 0 = reallocated)" : "应为 0 (> 0 存在重映射坏道)",
            "0A" when isNvme => isEnglish ? "Cumulative busy time (info)" : "累计使用统计 (仅参考)",
            "0A" => isEnglish ? "Should be 0 (> 0 = spin retry)" : "应为 0 (> 0 留意供电/电机)",
            "09" or "0B" or "0C" or "06" or "07" or "08" or "15" => isEnglish ? "Cumulative stat (info)" : "累计使用统计 (仅参考)",
            "0D" when isNvme => isEnglish ? "Unsafe shutdowns (lower better)" : "异常掉电累计 (越低越好)",
            "0D" => isEnglish ? "Normal < 50°C (≥ 60°C high)" : "正常 < 50°C (≥ 60°C 偏高)",
            "0E" when isNvme => isEnglish ? "Should be 0 (> 0 = media err)" : "应为 0 (> 0 介质错误)",
            "0E" => isEnglish ? "Cycle counter (info)" : "启停周期累计 (仅参考)",
            "0F" when isNvme => isEnglish ? "Error log entries (info)" : "错误日志累计 (仅参考)",
            "10" or "11" when isNvme => isEnglish ? "Should be 0 min" : "应为 0 min",
            "BE" or "C2" or "T1" => isEnglish ? "Normal < 50°C (≥ 60°C high)" : "正常 < 50°C (≥ 60°C 偏高)",
            "C1" => isEnglish ? "Load/unload count (rated ~300–600k)" : "磁头归位累计 (常见额定 30–60 万次)",
            "C5" or "C6" or "BB" => isEnglish ? "Should be 0 (> 0 = bad sectors)" : "应为 0 (> 0 存在坏扇区)",
            "C7" => isEnglish ? "Should be 0 (> 0 = check cable/port)" : "应为 0 (> 0 检查线材/接口)",
            "C8" => isEnglish ? "Should be 0 (watch rising trend)" : "应为 0 (异常增长需排查)",
            "E7" => isEnglish ? "Higher better (≤ 10% near EOL)" : "越大越好 (≤ 10% 寿命将尽)",
            "F1" or "F2" => isEnglish ? "Est. from logical sector (bridge may vary)" : "按逻辑扇区估算 (部分桥接为单位私有)",
            "2F" => isEnglish ? "ASC=0x00 is normal" : "ASC=0x00 为正常",
            _ when name.Contains("Uncorrected", StringComparison.OrdinalIgnoreCase) => isEnglish ? "Should be 0 (> 0 = uncorrected)" : "应为 0 (> 0 存在未校正错误)",
            _ => isEnglish ? "Compare Cur / Thresh" : "参考当前/阈值"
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
            OnPropertyChanged(nameof(IsDisplayVisible));
            OnPropertyChanged(nameof(IsAudioPeripheralsVisible));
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
    public bool IsDisplayVisible => _selectedNavIndex == 12;
    public bool IsAudioPeripheralsVisible => _selectedNavIndex == 13;

    public bool IsImportedExternalReport
    {
        get => _isImportedExternalReport;
        private set
        {
            if (_isImportedExternalReport == value) return;
            _isImportedExternalReport = value;
            OnPropertyChanged();
        }
    }

    public string ActiveContextBadgeText
    {
        get => string.IsNullOrEmpty(_activeContextBadgeText)
            ? T("未扫描 / 未加载报告", "No Scan / Report Loaded")
            : _activeContextBadgeText;
        private set
        {
            if (_activeContextBadgeText == value) return;
            _activeContextBadgeText = value;
            OnPropertyChanged();
        }
    }

    public string AudioDefaultSummaryText
    {
        get => _audioDefaultSummaryText;
        private set
        {
            if (_audioDefaultSummaryText == value) return;
            _audioDefaultSummaryText = value;
            OnPropertyChanged();
        }
    }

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
    public bool CanOpenLastRaw => !string.IsNullOrWhiteSpace(_lastSavedPath) &&
                                  string.Equals(Path.GetExtension(_lastSavedPath), ".txt", StringComparison.OrdinalIgnoreCase) &&
                                  File.Exists(_lastSavedPath);
    public bool CanOpenLastShareable => !string.IsNullOrWhiteSpace(_lastShareablePath) &&
                                        string.Equals(Path.GetExtension(_lastShareablePath), ".txt", StringComparison.OrdinalIgnoreCase) &&
                                        File.Exists(_lastShareablePath);

    public int ProgressPercent { get => _progressPercent; private set { if (_progressPercent != value) { _progressPercent = value; OnPropertyChanged(); } } }
    public string CurrentModuleLabel { get => _currentModuleLabel; private set { if (_currentModuleLabel != value) { _currentModuleLabel = value; OnPropertyChanged(); } } }
    public string StatusMessage { get => _statusMessage; private set { if (_statusMessage != value) { _statusMessage = value; OnPropertyChanged(); } } }
    public string LastSavedPath { get => _lastSavedPath; private set { if (_lastSavedPath != value) { _lastSavedPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanOpenLastRaw)); } } }
    public string LastRawFileName { get => _lastRawFileName; private set { if (_lastRawFileName != value) { _lastRawFileName = value; OnPropertyChanged(); } } }
    public string LastRawMeta { get => _lastRawMeta; private set { if (_lastRawMeta != value) { _lastRawMeta = value; OnPropertyChanged(); } } }
    public string LastRawSha256Short { get => _lastRawSha256Short; private set { if (_lastRawSha256Short != value) { _lastRawSha256Short = value; OnPropertyChanged(); } } }
    public string LastRawSha256Full => _lastRawSha256Full;
    public string MemorySummaryText { get => _memorySummaryText; private set { if (_memorySummaryText != value) { _memorySummaryText = value; OnPropertyChanged(); } } }
    public string BuildAllMemoryCopyText()
    {
        if (MemoryDimmRows.Count == 0) return string.Empty;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(MemorySummaryText);
        sb.AppendLine();
        foreach (var m in MemoryDimmRows)
            sb.AppendLine($"{m.Slot} | {m.Bank} | {m.Manufacturer} | {m.PartNumber} | {m.Capacity} | {m.SpeedMHz} MHz | {m.MemoryType} | {m.FormFactor} | {m.Voltage}");
        return sb.ToString();
    }

    public string RuntimeCategoryFilter
    {
        get => _runtimeCategoryFilter;
        set
        {
            if (_runtimeCategoryFilter == value || string.IsNullOrWhiteSpace(value)) return;
            _runtimeCategoryFilter = value;
            OnPropertyChanged();
            ApplyRuntimeFilter();
        }
    }

    public int SelectIssueModulesOnly()
    {
        if (_lastSnapshot is null) return 0;
        var issueIds = _lastSnapshot.ModuleResults
            .Where(r => r.Status != CollectionItemStatus.Success)
            .Select(r => r.ModuleId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        int count = 0;
        foreach (var m in Modules)
        {
            bool pick = issueIds.Contains(m.ModuleId);
            m.IsSelected = pick;
            if (pick) count++;
        }
        OnPropertyChanged(nameof(ModuleScopeHeaderText));
        return count;
    }

    public bool IsSettingsDirty
    {
        get => _isSettingsDirty;
        private set
        {
            if (_isSettingsDirty == value) return;
            _isSettingsDirty = value;
            OnPropertyChanged();
        }
    }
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
    public bool RedactHostname { get => _redactHostname; set { if (_redactHostname != value) { _redactHostname = value; IsSettingsDirty = true; OnPropertyChanged(); } } }
    public bool RedactUsernameAndPaths { get => _redactUsernameAndPaths; set { if (_redactUsernameAndPaths != value) { _redactUsernameAndPaths = value; IsSettingsDirty = true; OnPropertyChanged(); } } }
    public bool RedactSerialNumbers { get => _redactSerialNumbers; set { if (_redactSerialNumbers != value) { _redactSerialNumbers = value; IsSettingsDirty = true; OnPropertyChanged(); } } }
    public bool RedactMacAddresses { get => _redactMacAddresses; set { if (_redactMacAddresses != value) { _redactMacAddresses = value; IsSettingsDirty = true; OnPropertyChanged(); } } }
    public bool RedactIpv4Addresses { get => _redactIpv4Addresses; set { if (_redactIpv4Addresses != value) { _redactIpv4Addresses = value; IsSettingsDirty = true; OnPropertyChanged(); } } }
    public bool RedactPnpUniqueInstances { get => _redactPnpUniqueInstances; set { if (_redactPnpUniqueInstances != value) { _redactPnpUniqueInstances = value; IsSettingsDirty = true; OnPropertyChanged(); } } }

    public DiagnosticScanSnapshot? CurrentSnapshot => _lastSnapshot;

    private bool _skipUsbSmartPassThrough;

    public bool AutoElevateOnStartup
    {
        get => _autoElevateOnStartup;
        set { if (_autoElevateOnStartup != value) { _autoElevateOnStartup = value; IsSettingsDirty = true; OnPropertyChanged(); } }
    }

    public bool SkipUsbSmartPassThrough
    {
        get => _skipUsbSmartPassThrough;
        set { if (_skipUsbSmartPassThrough != value) { _skipUsbSmartPassThrough = value; IsSettingsDirty = true; OnPropertyChanged(); } }
    }

    public ReportLanguage Language
    {
        get => _language;
        set { if (_language != value) { _language = value; IsSettingsDirty = true; OnPropertyChanged(); } }
    }

    public string ThemeMode
    {
        get => _themeMode;
        set
        {
            if (_themeMode == value || string.IsNullOrWhiteSpace(value)) return;
            _themeMode = value;
            IsSettingsDirty = true;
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
        OnPropertyChanged(nameof(SmartRawFormatButtonText));
        OnPropertyChanged(nameof(StorageLayoutToggleText));
        OnPropertyChanged(nameof(SelectedDiskSmartNotice));
        OnPropertyChanged(nameof(OtherNetworkAdaptersHeader));
        OnPropertyChanged(nameof(Ipv6GateNotice));
        OnPropertyChanged(nameof(SelectedModuleDetailLine));

        if (_lastSnapshot is not null)
        {
            PopulateUiFromSnapshot(_lastSnapshot);
            if (_lastRawBytes is not null && !string.IsNullOrWhiteSpace(_lastSavedPath))
                UpdateRawReportMetadata(_lastSnapshot, _lastRawBytes, _lastSavedPath);
            if (!string.IsNullOrWhiteSpace(_lastShareablePath))
                UpdateShareableMetadata(_lastShareablePath, _lastShareableRedactedCount, _lastShareableDisabledCount);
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
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.TabOverviewIcon, Ui.CardHostOs, OverviewHostOs, 3));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.CpuIcon, Ui.CardCpu, OverviewCpu, 3));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.GpuIcon, Ui.CardGpu, OverviewGpu, 12));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SystemBoardIcon, Ui.CardMemory, OverviewMemory, 1));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SystemBoardIcon, Ui.CardMotherboard, OverviewMotherboard, 4));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.DiskIcon, Ui.CardStorage, OverviewStorage, 5));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.AudioIcon, Ui.CardDisplayAudio, OverviewDisplayAudio, 13));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.UsbIcon, Ui.CardChipsetBt, OverviewChipsetBt, 4));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.NetIcon, Ui.CardNetwork, OverviewNetwork, 6));
        OverviewRows.Add(new OverviewSummaryRow(NativeSystemIconProvider.SecurityIcon, Ui.CardPowerSecurity, OverviewPowerSecurity, 11));
        OverviewRows.Add(new OverviewSummaryRow(
            NativeSystemIconProvider.RuntimeIcon,
            Ui.CardRuntimes,
            HasScanSnapshot
                ? T($"已检出 {runtimeCount} 项 (VC++ / .NET / WebView2 / DirectX / Toolchain)", $"{runtimeCount} detected (VC++ / .NET / WebView2 / DirectX / Toolchain)")
                : "-",
            2));
    }

    private void LoadPersistedSettings()
    {
        var loaded = _settingsStore.Load(_paths);
        _themeMode = loaded.ThemeMode;
        _uiLanguage = loaded.UiLanguage;
        _language = loaded.ReportLanguage;
        _autoElevateOnStartup = loaded.AutoElevateOnStartup;
        _skipUsbSmartPassThrough = loaded.SkipUsbSmartPassThrough;
        var loadedPolicy = loaded.ToRedactionPolicy();
        if (BuildDisabledRedactionItems(loadedPolicy, isEnglish: true).Count == 6)
        {
            // Never silently boot into all-off unredacted mode across restarts.
            _persistedRedactionPolicy = new RedactionPolicy();
            _unredactedSessionOnly = false;
            _redactHostname = true;
            _redactUsernameAndPaths = true;
            _redactSerialNumbers = true;
            _redactMacAddresses = true;
            _redactIpv4Addresses = true;
            _redactPnpUniqueInstances = true;
            SettingsStatusNote = T(
                "检测到配置中 6 项脱敏开关全部关闭，启动时已自动恢复默认隐私保护策略。",
                "Persisted config had all 6 privacy toggles disabled; restored default privacy protection on startup.");
        }
        else
        {
            _persistedRedactionPolicy = loadedPolicy;
            _redactHostname = loaded.RedactHostname;
            _redactUsernameAndPaths = loaded.RedactUsernameAndPaths;
            _redactSerialNumbers = loaded.RedactSerialNumbers;
            _redactMacAddresses = loaded.RedactMacAddresses;
            _redactIpv4Addresses = loaded.RedactIpv4Addresses;
            _redactPnpUniqueInstances = loaded.RedactPnpUniqueInstances;
        }
        if (!string.IsNullOrWhiteSpace(loaded.CustomReportsDirectory))
        {
            if (TryResolveSafeReportsDirectoryInsideRoot(_paths.PortableRoot, loaded.CustomReportsDirectory, createIfMissing: false, out var safeCustom, out _) &&
                !string.IsNullOrWhiteSpace(safeCustom))
            {
                _paths = _paths with { ReportsDirectory = safeCustom };
                OnPropertyChanged(nameof(ReportsDirDisplay));
            }
            else
            {
                SettingsStatusNote = T(
                    "已忽略不安全或超出便携根目录的自定义报告目录，恢复使用默认 Reports 目录。",
                    "Ignored unsafe or out-of-root custom reports directory; using default Reports folder.");
            }
        }
        _applyThemeCallback(string.Equals(_themeMode, "SoftDark", StringComparison.OrdinalIgnoreCase));
        Ui.SetLanguage(string.Equals(_uiLanguage, "EnUs", StringComparison.OrdinalIgnoreCase));
        foreach (var m in Modules) m.NotifyLanguageChanged();
        foreach (var o in DeviceFilterOptions) o.NotifyLanguageChanged();
        foreach (var o in UiLanguageOptions) o.NotifyLanguageChanged();
        foreach (var o in ThemeOptions) o.NotifyLanguageChanged();
        foreach (var o in ReportLanguageOptions) o.NotifyLanguageChanged();
        OnPropertyChanged(nameof(ModuleScopeHeaderText));
    }

    public bool SaveSettings() => SaveSettings(allowPersistUnredacted: false);

    internal bool SaveSettings(bool allowPersistUnredacted)
    {
        bool guardUnredacted = (_unredactedSessionOnly || IsUnredactedAgentMode) && !allowPersistUnredacted;
        var policyToSave = guardUnredacted ? _persistedRedactionPolicy : BuildRedactionPolicy();
        var dto = new UserAppSettings
        {
            ThemeMode = ThemeMode,
            UiLanguage = UiLanguage,
            ReportLanguage = Language,
            AutoElevateOnStartup = AutoElevateOnStartup,
            SkipUsbSmartPassThrough = SkipUsbSmartPassThrough,
            RedactHostname = policyToSave.RedactHostname,
            RedactUsernameAndPaths = policyToSave.RedactUsernameAndPaths,
            RedactSerialNumbers = policyToSave.RedactSerialNumbers,
            RedactMacAddresses = policyToSave.RedactMacAddresses,
            RedactIpv4Addresses = policyToSave.RedactIpv4Addresses,
            RedactPnpUniqueInstances = policyToSave.RedactPnpUniqueInstances,
            AllowIpv6AutoRedaction = false,
            CustomReportsDirectory = string.Equals(_paths.ReportsDirectory, _defaultReportsDirectory, StringComparison.OrdinalIgnoreCase) ? null : _paths.ReportsDirectory
        };

        var result = _settingsStore.Save(_paths, dto);
        if (result.Succeeded)
        {
            if (!guardUnredacted)
            {
                _persistedRedactionPolicy = policyToSave;
                _unredactedSessionOnly = false;
            }
            IsSettingsDirty = guardUnredacted;
            SettingsStatusNote = guardUnredacted
                ? T($"其余设置已保存；全量无脱敏仅当前会话生效，未写入配置：{result.SettingsFilePath}", $"Other settings saved; unredacted mode kept session-only and NOT saved: {result.SettingsFilePath}")
                : T($"设置已保存至本地便携配置：{result.SettingsFilePath}", $"Settings saved: {result.SettingsFilePath}");
            return true;
        }
        SettingsStatusNote = T($"设置保存失败（当前会话仍生效）：{result.ErrorMessage}", $"Save failed (active this session): {result.ErrorMessage}");
        return false;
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

    public async Task EnableUnredactedAgentModeAsync()
    {
        var ok = await _confirmDialog(
            T("确认开启全量无脱敏模式", "Confirm Unredacted Mode"),
            T(
                "此操作将关闭全部 6 项隐私脱敏开关（计算机名、本地/UNC 路径与用户名、序列号、MAC、IPv4、PnP 实例后缀）：\n" +
                "• 仅当前会话生效，不会自动写入便携配置（重启后恢复已保存策略）。\n" +
                "• 导出副本会尽力脱敏已知凭据/令牌/代理密码/SSID 模式，且将标记为 UNREDACTED_ 未脱敏副本。\n\n是否继续？",
                "This turns OFF all 6 privacy redaction toggles (Hostname, Paths/User, Serials, MAC, IPv4, PnP suffixes):\n" +
                "• Active for the current session only (NOT silently saved to disk; restarting restores saved policy).\n" +
                "• Exported copies scrub known credential/token/proxy password/SSID patterns best-effort and will be labeled UNREDACTED_.\n\nContinue?"));
        if (!ok) return;

        RedactHostname = false;
        RedactUsernameAndPaths = false;
        RedactSerialNumbers = false;
        RedactMacAddresses = false;
        RedactIpv4Addresses = false;
        RedactPnpUniqueInstances = false;
        _unredactedSessionOnly = true;
        OnPropertyChanged(nameof(IsUnredactedAgentMode));
        OnPropertyChanged(nameof(RedactionModeSummary));
        SettingsStatusNote = T(
            "已在当前会话开启「全量无脱敏模式」（未自动保存至磁盘，后续保存其他设置也不会将其写入磁盘）。",
            "Enabled FULL UNREDACTED mode for this session only (subsequent saves will NOT persist all-off redaction).");
    }

    public void RestoreDefaultRedaction()
    {
        _unredactedSessionOnly = false;
        _persistedRedactionPolicy = new RedactionPolicy();
        RedactHostname = true;
        RedactUsernameAndPaths = true;
        RedactSerialNumbers = true;
        RedactMacAddresses = true;
        RedactIpv4Addresses = true;
        RedactPnpUniqueInstances = true;
        bool saved = SaveSettings();
        OnPropertyChanged(nameof(IsUnredactedAgentMode));
        OnPropertyChanged(nameof(RedactionModeSummary));
        SettingsStatusNote = saved
            ? T("已恢复默认隐私脱敏策略并保存。", "Restored & saved default privacy redaction policy.")
            : T($"已恢复默认隐私脱敏策略（仅当前会话生效，保存失败）：{SettingsStatusNote}", $"Restored default privacy policy for this session only (save failed): {SettingsStatusNote}");
    }

    public void SelectAllModules() { foreach (var m in Modules) m.IsSelected = true; NotifyModuleSelectionChanged(); }
    public void ClearAllModules() { foreach (var m in Modules) m.IsSelected = false; NotifyModuleSelectionChanged(); }

    public void OpenReportsFolder()
    {
        try
        {
            if (!TryResolveSafeReportsDirectoryInsideRoot(_paths.PortableRoot, _paths.ReportsDirectory, createIfMissing: true, out var safeDir, out var reason) ||
                string.IsNullOrWhiteSpace(safeDir))
            {
                StatusMessage = T($"已拒绝打开报告目录：{reason}", $"Blocked opening reports folder: {reason}");
                return;
            }
            Process.Start(new ProcessStartInfo { FileName = safeDir, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"无法打开报告目录：{ex.Message}", $"Failed to open reports folder: {ex.Message}");
        }
    }

    public void OpenLastRawReport()
    {
        if (!TryValidateSafeTxtReportToOpen(_lastSavedPath, _paths.PortableRoot, requireInsideRoot: false, out var safePath, out var reason) ||
            string.IsNullOrWhiteSpace(safePath))
        {
            StatusMessage = T($"已拒绝打开原始报告：{reason}", $"Blocked opening raw report: {reason}");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = safePath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"打开原始报告失败：{ex.Message}", $"Failed to open raw report: {ex.Message}");
        }
    }

    public void OpenLastShareableReport()
    {
        if (!TryValidateSafeTxtReportToOpen(_lastShareablePath, _paths.PortableRoot, requireInsideRoot: false, out var safePath, out var reason) ||
            string.IsNullOrWhiteSpace(safePath))
        {
            StatusMessage = T($"已拒绝打开导出副本：{reason}", $"Blocked opening exported copy: {reason}");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = safePath, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"打开导出副本失败：{ex.Message}", $"Failed to open exported copy: {ex.Message}");
        }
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
                LastScanSnapshotStore.TrySaveCompanionForReport(_paths, save.SavedFilePath, outcome.Snapshot, out _);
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
        _lastRawSha256Full = sha;
        LastRawFileName = Path.GetFileName(savedPath);
        LastRawSha256Short = T($"SHA-256 前缀：{sha[..16]}...", $"SHA-256 Prefix: {sha[..16]}...");
        LastRawMeta = T(
            $"模式：{snap.ScanMode} · 大小：{rawBytes.Length:N0} B · 时间：{snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · 原始证据受保护",
            $"Mode: {snap.ScanMode} · Size: {rawBytes.Length:N0} B · Ended: {snap.EndedAtLocal:yyyy-MM-dd HH:mm:ss} · Raw Evidence Protected");
    }

    private void UpdateShareableMetadata(string savedPath, int redactedCount, int disabledToggleCount = 0)
    {
        var fname = Path.GetFileName(savedPath);
        LastShareableMeta = disabledToggleCount switch
        {
            6 => T(
                $"已导出未脱敏诊断副本（非脱敏分享件）：{fname} · 仅强制脱敏凭据/SSID {redactedCount} 处 · IPv6 自动脱敏=DISABLED",
                $"Exported UNREDACTED Copy (NOT shareable redacted): {fname} · Credentials/SSID scrubbed {redactedCount} · IPv6 Auto-Redaction=DISABLED"),
            > 0 => T(
                $"已导出部分脱敏副本（{disabledToggleCount}/6 项开关已关闭）：{fname} · 替换 {redactedCount} 处敏感项 · IPv6 自动脱敏=DISABLED",
                $"Exported Partially Redacted Copy ({disabledToggleCount}/6 disabled): {fname} · Redacted {redactedCount} items · IPv6 Auto-Redaction=DISABLED"),
            _ => T(
                $"已导出脱敏分享副本：{fname} · 替换 {redactedCount} 处敏感项 · IPv6 自动脱敏=DISABLED",
                $"Exported Shareable Redacted Copy: {fname} · Redacted {redactedCount} items · IPv6 Auto-Redaction=DISABLED")
        };
    }

    private void PopulateUiFromSnapshot(DiagnosticScanSnapshot snap)
    {
        HasScanSnapshot = true;

        var modeText = snap.ScanMode switch
        {
            ScanMode.Full => T("全面扫描", "Full Scan"),
            ScanMode.Fast => T("快速扫描", "Fast Scan"),
            ScanMode.Deep => T("深度扫描", "Deep Scan"),
            _ => T("专项扫描", "Targeted Scan")
        };
        var privText = _privilege == ExecutionPrivilegeLevel.Administrator ? T("管理员", "Admin") : T("标准用户", "Standard");
        IsImportedExternalReport = false;
        ActiveContextBadgeText = T(
            $"{snap.ComputerName} · {snap.StartedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} · {modeText} [{privText} · 未脱敏原件]",
            $"{snap.ComputerName} · {snap.StartedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} · {modeText} [{privText} · Raw]");

        var basic = snap.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var gpu = snap.ModuleResults.Select(r => r.ParsedData).OfType<GpuSnapshotDto>().FirstOrDefault();
        var storage = snap.ModuleResults.Select(r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
        var pnp = snap.ModuleResults.Select(r => r.ParsedData).OfType<PnpDevicesSnapshotDto>().FirstOrDefault();
        var drv = snap.ModuleResults.Select(r => r.ParsedData).OfType<DriverSnapshotDto>().FirstOrDefault();
        var display = snap.ModuleResults.Select(r => r.ParsedData).OfType<DisplaySnapshotDto>().FirstOrDefault();
        var audio = snap.ModuleResults.Select(r => r.ParsedData).OfType<AudioSnapshotDto>().FirstOrDefault();
        var usb = snap.ModuleResults.Select(r => r.ParsedData).OfType<UsbTopologySnapshotDto>().FirstOrDefault();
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
            ulong totalMemBytes = 0;
            uint maxMhz = 0;
            foreach (var m in basic.MemoryModules)
            {
                if (m.CapacityBytes is ulong cap) totalMemBytes += cap;
                uint mhz = m.ConfiguredClockSpeedMhz ?? m.SpeedMhz ?? 0;
                if (mhz > maxMhz) maxMhz = mhz;
                MemoryDimmRows.Add(new MemoryDimmRow(
                    Slot: m.DeviceLocator ?? "-",
                    Bank: m.BankLabel ?? "-",
                    Manufacturer: m.Manufacturer ?? "-",
                    PartNumber: m.PartNumber ?? "-",
                    Capacity: m.CapacityBytes is ulong b ? $"{b / (1024.0 * 1024 * 1024):F1} GB" : "-",
                    SpeedMHz: (m.ConfiguredClockSpeedMhz ?? m.SpeedMhz)?.ToString() ?? "-",
                    MemoryType: m.MemoryTypeLabel ?? "-",
                    FormFactor: m.FormFactorLabel ?? "-",
                    Voltage: m.ConfiguredVoltageMv.HasValue ? $"{m.ConfiguredVoltageMv.Value / 1000.0:0.00} V" : "-"));
            }
            string totalText = totalMemBytes > 0 ? $"{totalMemBytes / (1024.0 * 1024 * 1024):F1} GB" : "-";
            string speedText = maxMhz > 0 ? $"{maxMhz} MHz" : "-";
            MemorySummaryText = T(
                $"已插 {MemoryDimmRows.Count} 条 · 合计容量 {totalText} · 最高速率 {speedText}",
                $"{MemoryDimmRows.Count} DIMM(s) populated · Total {totalText} · Max {speedText}");
        }
        else
        {
            MemorySummaryText = string.Empty;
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

        int? prevDiskNum = _selectedStorageDisk?.DiskNumber;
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
                    var refVal = FormatSmartReferenceValue(a.IdHex, a.Name, d.BusType, IsEnglishUi);
                    var dotKind = ResolveSmartDotKind(a.Status);
                    var dotTip = BuildSmartDotToolTip(dotKind, refVal, IsEnglishUi);
                    return new SmartAttributeGridRow(
                        a.IdHex,
                        a.Name,
                        a.Current?.ToString() ?? "-",
                        a.Worst?.ToString() ?? "-",
                        a.Threshold?.ToString() ?? "-",
                        dec,
                        hex,
                        _useHexSmartRaw ? hex : dec,
                        refVal,
                        a.Status,
                        dotKind,
                        dotTip);
                }).ToImmutableArray();

                StorageDiskCards.Add(new StorageDiskCard
                {
                    DiskNumber = d.DiskNumber ?? 0,
                    Model = d.Model ?? d.FriendlyName ?? $"Disk {d.DiskNumber}",
                    CapacityText = d.SizeBytes is ulong sb ? FormatDiskCapacityDisplay(sb) : "-",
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
                    HostReadsText = FormatHostTransferSummary(d.Smart.HostReadsGb, d.Smart.Attributes, "F2", IsEnglishUi),
                    HostWritesText = FormatHostTransferSummary(d.Smart.HostWritesGb, d.Smart.Attributes, "F1", IsEnglishUi),
                    PowerCyclesText = d.Smart.PowerCycles is ulong pc ? $"{pc:N0}" : "-",
                    PowerOnHoursText = d.Smart.PowerOnHours is ulong poh ? $"{poh:N0} h" : "-",
                    SmartSource = d.Smart.SmartSource ?? d.Smart.CollectionStatus.ToString(),
                    LimitationNote = d.Smart.LimitationNote ?? string.Empty,
                    Attributes = smartRows
                });
            }
        }
        SelectedStorageDisk = (prevDiskNum.HasValue
            ? StorageDiskCards.FirstOrDefault(c => c.DiskNumber == prevDiskNum.Value)
            : null) ?? StorageDiskCards.FirstOrDefault();
        OnPropertyChanged(nameof(ShowStorageEmptyHint));

        _allNetworkAdapters.Clear();
        NetworkAdapterRows.Clear();
        _allNetworkPorts.Clear();
        FilteredNetworkPorts.Clear();
        NetworkRouteRows.Clear();
        if (net is not null)
        {
            foreach (var a in net.Adapters.OrderByDescending(x => string.Equals(x.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase)).ThenBy(x => x.IsFilterOrVirtualSubInterface).ThenBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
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

                string dataUsageStr = (a.BytesReceived.HasValue || a.BytesSent.HasValue)
                    ? $"接收 {FormatBytesHuman(a.BytesReceived ?? 0)} / 发送 {FormatBytesHuman(a.BytesSent ?? 0)}"
                    : "-";

                bool isWlan = !string.IsNullOrWhiteSpace(a.WlanSsid);
                bool isUp = string.Equals(a.OperationalStatus, "Up", StringComparison.OrdinalIgnoreCase);
                var subtitle = isWlan
                    ? $"{a.WlanSsid} · {(a.Ipv4Addresses.FirstOrDefault() ?? "-")}"
                    : $"{(isUp ? "已连接" : (a.OperationalStatus ?? "-"))} · {(a.Ipv4Addresses.FirstOrDefault() ?? "-")}";

                _allNetworkAdapters.Add(new NetworkAdapterRow
                {
                    Name = a.Name ?? a.Description ?? "-",
                    Description = a.Description ?? "-",
                    Status = a.OperationalStatus ?? "-",
                    IsUp = isUp,
                    InterfaceType = isWlan ? (a.WlanProtocol ?? "WLAN") : (a.InterfaceType ?? "-"),
                    Mac = a.MacAddress ?? "-",
                    SpeedDisplay = speedStr,
                    DataUsageDisplay = dataUsageStr,
                    IsFilterOrVirtualSubInterface = a.IsFilterOrVirtualSubInterface,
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

            static string FwText(bool? b) => b switch { true => "开启", false => "关闭", null => "未知" };
            NetworkFirewallSummary = $"防火墙状态：域={FwText(net.FirewallDomainEnabled)} · 专用={FwText(net.FirewallPrivateEnabled)} · 公用={FwText(net.FirewallPublicEnabled)}";

            var defRoutes = net.Routes
                .Where(r => string.Equals(r.DestinationPrefix, "0.0.0.0/0.0.0.0", StringComparison.OrdinalIgnoreCase) || string.Equals(r.DestinationPrefix, "0.0.0.0/0", StringComparison.OrdinalIgnoreCase))
                .OrderBy(r => r.RouteMetric ?? int.MaxValue)
                .Take(3)
                .Select(r =>
                {
                    var nicName = net.Adapters.FirstOrDefault(a => a.InterfaceIndex == r.InterfaceIndex)?.Name ?? $"If#{r.InterfaceIndex}";
                    return $"{nicName}→{r.NextHop}(Metric {r.RouteMetric})";
                })
                .ToList();
            var defRouteText = defRoutes.Count > 0 ? string.Join(" | ", defRoutes) : T("无默认路由", "None");
            var hostsText = net.HostsEntries.IsEmpty ? T("无自定义映射", "Default (no custom mappings)") : $"{net.HostsEntries.Length} 条 ({string.Join(", ", net.HostsEntries.Take(4))})";
            NetworkHostsAndRouteSummary = $"默认路由优先级: {defRouteText}  |  Hosts: {hostsText}";
        }
        ApplyNetworkAdapterFilter();
        ApplyPortFilter();

        DisplayMonitorCards.Clear();
        if (display is not null)
        {
            int idx = 1;
            foreach (var d in display.Displays)
            {
                var resText = (d.CurrentWidthPx.HasValue && d.CurrentHeightPx.HasValue)
                    ? $"{d.CurrentWidthPx} × {d.CurrentHeightPx}, {d.RefreshRateHz?.ToString() ?? "?"} Hz"
                    : "-";
                var deskText = (d.DesktopEffectiveWidthPx.HasValue && d.DesktopEffectiveHeightPx.HasValue)
                    ? $"{d.DesktopEffectiveWidthPx} × {d.DesktopEffectiveHeightPx}, {d.RefreshRateHz?.ToString() ?? "?"} Hz"
                    : resText;
                var sigText = (d.ActiveSignalWidthPx.HasValue && d.ActiveSignalHeightPx.HasValue)
                    ? $"{d.ActiveSignalWidthPx} × {d.ActiveSignalHeightPx}, {(d.ActiveSignalRefreshHz?.ToString("0.##") ?? d.RefreshRateHz?.ToString() ?? "?")} Hz"
                    : resText;
                var timings = ImmutableArray.CreateBuilder<DisplayTimingRow>();
                if (d.HTotal.HasValue && d.CurrentWidthPx.HasValue)
                {
                    timings.Add(new DisplayTimingRow(
                        "水平 (Horizontal)",
                        d.HTotal.Value.ToString(),
                        d.CurrentWidthPx.Value.ToString(),
                        d.HFrontPorch?.ToString() ?? "-",
                        d.HSyncWidth?.ToString() ?? "-",
                        d.HPolarity ?? "-"));
                }
                if (d.VTotal.HasValue && d.CurrentHeightPx.HasValue)
                {
                    timings.Add(new DisplayTimingRow(
                        "垂直 (Vertical)",
                        d.VTotal.Value.ToString(),
                        d.CurrentHeightPx.Value.ToString(),
                        d.VFrontPorch?.ToString() ?? "-",
                        d.VSyncWidth?.ToString() ?? "-",
                        d.VPolarity ?? "-"));
                }

                var friendly = d.MonitorFriendlyName ?? d.DisplayDeviceName ?? $"Display {idx}";
                var diagText = d.DiagonalInches.HasValue ? $"{d.DiagonalInches:0.0} 英寸 ({d.PhysicalWidthCm}×{d.PhysicalHeightCm} cm)" : "-";
                var bpcText = d.BitsPerColorChannel.HasValue
                    ? $"{d.BitsPerColorChannel} 位色深 (RGB · {(d.ColorDepthBits?.ToString() ?? "32")} bpp)"
                    : (d.ColorDepthBits.HasValue ? $"{d.ColorDepthBits} bpp" : "-");

                DisplayMonitorCards.Add(new DisplayMonitorCard
                {
                    HeaderTitle = $"显示器 {idx}: {friendly}{(d.IsPrimary ? " (主显示器)" : "")}",
                    CardSubtitle = $"{resText} · {d.VideoOutputTechnologyRaw ?? "Display"}",
                    FriendlyName = friendly,
                    ConnectedGpuName = d.ConnectedGpuName ?? "-",
                    DesktopModeText = deskText,
                    ActiveSignalModeText = sigText,
                    RefreshRateText = d.RefreshRateHz.HasValue ? $"{d.RefreshRateHz} Hz ({d.Orientation ?? "Landscape"})" : "-",
                    ColorDepthText = bpcText,
                    HdrStatusText = d.HdrStatus ?? "NotAvailable",
                    OutputInterfaceText = d.VideoOutputTechnologyRaw ?? "-",
                    PhysicalSizeText = diagText,
                    EdidIdentityText = $"{d.EdidManufacturerId ?? "-"} / {d.EdidProductId ?? "-"} · SN: {d.EdidSerialNumber ?? "-"} ({d.EdidManufactureYear?.ToString() ?? "?"}W{d.EdidManufactureWeek?.ToString() ?? "?"})",
                    PixelClockText = d.PixelClockKHz.HasValue ? $"{d.PixelClockKHz} KHz" : "-",
                    ScanTypeText = d.ScanType ?? "-",
                    SupportedModesText = d.SupportedModesSummary ?? "-",
                    IsPrimary = d.IsPrimary,
                    TimingRows = timings.ToImmutable()
                });
                idx++;
            }
        }
        SelectedDisplayMonitor = DisplayMonitorCards.FirstOrDefault();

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
            foreach (var stTask in winSys.ScheduledTasks)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Scheduled Task",
                    Name: stTask.Name,
                    Status: stTask.State,
                    Detail: $"{stTask.TaskPath} | {stTask.ActionSummary ?? "-"}",
                    Source: stTask.Author ?? "TaskScheduler"));
            }
            foreach (var hk in winSys.HijackAuditItems)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Hijack / Hook Audit",
                    Name: hk.Name,
                    Status: "Flagged",
                    Detail: $"{hk.Category}: {hk.Value}",
                    Source: hk.Location));
            }
            foreach (var upd in winSys.RecentUpdateTimeline)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Update / Driver Timeline",
                    Name: upd.Title,
                    Status: upd.DateText,
                    Detail: upd.ResultText,
                    Source: upd.Source));
            }
            if (winSys.ScheduledTasksFailedCount > 0 || winSys.ScheduledTasksStatus != CollectionItemStatus.Success)
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Scheduled Task",
                    Name: "TaskScheduler Probe Status",
                    Status: winSys.ScheduledTasksStatus.ToString(),
                    Detail: $"Enumerated={winSys.ScheduledTasks.Length} | Failed={winSys.ScheduledTasksFailedCount}",
                    Source: "Schedule.Service"));
            }
            if (!string.IsNullOrWhiteSpace(winSys.PagefileSummary))
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Infrastructure Health",
                    Name: "Pagefile",
                    Status: winSys.PagefileStatus.ToString(),
                    Detail: winSys.PagefileSummary!,
                    Source: "Registry/Filesystem"));
            }
            if (!string.IsNullOrWhiteSpace(winSys.HiberfilSummary))
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Infrastructure Health",
                    Name: "Hiberfil / Fast Startup",
                    Status: winSys.HiberfilStatus.ToString(),
                    Detail: winSys.HiberfilSummary!,
                    Source: "Filesystem/Power"));
            }
            if (!string.IsNullOrWhiteSpace(winSys.EfiPartitionSummary))
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Infrastructure Health",
                    Name: "EFI System Partition",
                    Status: winSys.EfiPartitionStatus.ToString(),
                    Detail: winSys.EfiPartitionSummary!,
                    Source: "MSFT_Partition(GPT)"));
            }
            if (!string.IsNullOrWhiteSpace(winSys.LastWakeSourceText))
            {
                SystemHealthRows.Add(new SystemHealthRow(
                    Category: "Infrastructure Health",
                    Name: "Last Wake Source",
                    Status: winSys.LastWakeSourceStatus.ToString(),
                    Detail: winSys.LastWakeSourceText!,
                    Source: "wevtapi:Power-Troubleshooter"));
            }
        }

        AudioDeviceCards.Clear();
        _allActivePlaybackCards.Clear();
        _allActiveRecordingCards.Clear();
        _allDisabledAudioCards.Clear();
        _allDisconnectedAudioCards.Clear();
        _allUnknownAudioCards.Clear();
        _allAudioControllerCards.Clear();
        _hasAudioScanAttempted = audio is not null;

        var orgAudio = AudioPageOrganizer.Organize(audio, IsEnglishUi);
        DefaultPlaybackSummary = orgAudio.DefaultPlayback;
        DefaultRecordingSummary = orgAudio.DefaultRecording;
        AudioStatisticsText = orgAudio.Statistics.StatisticsNote;
        AudioDefaultSummaryText = T(
            $"默认播放: {orgAudio.DefaultPlayback.DeviceName} ({orgAudio.DefaultPlayback.Status})  |  默认录音: {orgAudio.DefaultRecording.DeviceName} ({orgAudio.DefaultRecording.Status})",
            $"Default Playback: {orgAudio.DefaultPlayback.DeviceName} ({orgAudio.DefaultPlayback.Status})  |  Default Recording: {orgAudio.DefaultRecording.DeviceName} ({orgAudio.DefaultRecording.Status})");

        AudioDeviceCard MakeAudioCard(OrganizedAudioEndpointItem ep)
        {
            var kindText = ep.Direction == "Render"
                ? T("播放输出", "Playback")
                : (ep.Direction == "Capture" ? T("麦克风录音", "Recording") : T("未知方向", "Unknown"));
            var colStatus = ep.EndpointState.StartsWith("StateQueryFailed", StringComparison.OrdinalIgnoreCase)
                ? "Partial"
                : "Success";
            var card = new AudioDeviceCard
            {
                KindBadge = kindText,
                Name = ep.FriendlyName,
                Subtitle = string.IsNullOrEmpty(ep.DefaultBadge) ? ep.EndpointState : $"{ep.DefaultBadge} · {ep.EndpointState}",
                Status = ep.EndpointState,
                DefaultBadge = ep.DefaultBadge,
                FormatText = ep.FormatText,
                ManufacturerOrDriver = ep.DriverOrSource != "-" ? ep.DriverOrSource : kindText,
                DeviceId = ep.EndpointId,
                DirectionKey = ep.Direction,
                CategoryKey = ep.IconKind.ToString(),
                ConnectionBusType = ep.ConnectionBusType ?? "-",
                ContainerId = ep.ContainerId ?? "-",
                PnpInstanceId = ep.PnpInstanceId ?? "-",
                FormFactor = ep.FormFactor ?? "-",
                PhysicalAssociation = ep.PhysicalDeviceAssociation,
                IconClassificationReason = $"{ep.IconClassificationConfidence}: {ep.IconClassificationReason}",
                CollectionStatus = colStatus,
                DeviceIcon = NativeSystemIconProvider.GetAudioIcon(ep.IconKind),
                IconTooltip = $"{ep.IconKind} ({ep.IconClassificationConfidence}: {ep.IconClassificationReason})"
            };
            AudioDeviceCards.Add(card);
            return card;
        }

        foreach (var ep in orgAudio.ActivePlayback) _allActivePlaybackCards.Add(MakeAudioCard(ep));
        foreach (var ep in orgAudio.ActiveRecording) _allActiveRecordingCards.Add(MakeAudioCard(ep));
        foreach (var ep in orgAudio.DisabledEndpoints) _allDisabledAudioCards.Add(MakeAudioCard(ep));
        foreach (var ep in orgAudio.DisconnectedEndpoints) _allDisconnectedAudioCards.Add(MakeAudioCard(ep));
        foreach (var ep in orgAudio.UnknownEndpoints) _allUnknownAudioCards.Add(MakeAudioCard(ep));

        foreach (var c in orgAudio.Controllers)
        {
            var ctrlCard = new AudioDeviceCard
            {
                KindBadge = T("声卡控制器", "Controller"),
                Name = c.Name ?? "-",
                Subtitle = c.DeviceStatusRaw ?? "-",
                Status = c.DeviceStatusRaw ?? "-",
                DefaultBadge = string.Empty,
                FormatText = c.DriverDateRaw ?? "-",
                ManufacturerOrDriver = $"{c.Manufacturer ?? "-"} (v{c.DriverVersion ?? "-"})",
                DeviceId = c.PnpInstanceId ?? "-",
                DirectionKey = "Controller",
                CategoryKey = nameof(AudioIconKind.AudioController),
                PnpInstanceId = c.PnpInstanceId ?? "-",
                PhysicalAssociation = T("声卡控制器本体", "Audio Controller"),
                IconClassificationReason = "Authoritative: AudioController",
                CollectionStatus = c.ProblemCode.HasValue && c.ProblemCode.Value != 0 ? "Partial" : "Success",
                DeviceIcon = NativeSystemIconProvider.GetAudioIcon(AudioIconKind.AudioController),
                IconTooltip = "AudioController"
            };
            AudioDeviceCards.Add(ctrlCard);
            _allAudioControllerCards.Add(ctrlCard);
        }

        ApplyAudioFilters();

        SelectedAudioDeviceCard = ActivePlaybackCards.FirstOrDefault()
            ?? ActiveRecordingCards.FirstOrDefault()
            ?? AudioDeviceCards.FirstOrDefault();

        FilteredAudioPeripheralRows.Clear();
        if (usb is not null)
        {
            foreach (var u in usb.Devices)
            {
                var vidPid = (!string.IsNullOrWhiteSpace(u.VendorId) || !string.IsNullOrWhiteSpace(u.ProductId))
                    ? $"VID_{u.VendorId ?? "?"} & PID_{u.ProductId ?? "?"} ({u.DeviceInstanceId ?? "-"})"
                    : u.DeviceInstanceId ?? "-";
                var speedDisplay = string.IsNullOrWhiteSpace(u.ProtocolOrSpeedInfo)
                    ? "-"
                    : (string.IsNullOrWhiteSpace(u.ProtocolHintIsInferredNote)
                        ? u.ProtocolOrSpeedInfo
                        : $"{u.ProtocolOrSpeedInfo} [{u.ProtocolHintIsInferredNote}]");
                FilteredAudioPeripheralRows.Add(new AudioPeripheralRow(
                    Bucket: "USB",
                    Kind: "USB",
                    Name: u.Name ?? "-",
                    Status: u.ConnectionState ?? "-",
                    SpecOrSpeed: speedDisplay,
                    ManufacturerOrFormat: u.Manufacturer ?? "-",
                    DeviceId: vidPid));
            }
        }
        if (pnp is not null)
        {
            foreach (var d in pnp.Devices.Where(x =>
                string.Equals(x.ClassName, "Mouse", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x.ClassName, "Keyboard", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(x.ClassName, "HIDClass", StringComparison.OrdinalIgnoreCase)))
            {
                FilteredAudioPeripheralRows.Add(new AudioPeripheralRow(
                    Bucket: "HID",
                    Kind: d.ClassName ?? "HID",
                    Name: d.Name ?? "-",
                    Status: d.DeviceStatusRaw ?? "-",
                    SpecOrSpeed: d.ProblemCode is > 0 ? $"ProblemCode={d.ProblemCode}" : (d.DriverVersion ?? "OK"),
                    ManufacturerOrFormat: d.Manufacturer ?? "-",
                    DeviceId: d.DeviceInstanceId ?? "-"));
            }
        }
        PeripheralsHeaderText = T($"USB 与鼠标 / 键盘 / HID 外设（{FilteredAudioPeripheralRows.Count}）", $"USB, Mouse, Keyboard & HID Peripherals ({FilteredAudioPeripheralRows.Count})");
        SelectedAudioPeripheralRow = FilteredAudioPeripheralRows.FirstOrDefault();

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

        if (pwr is not null && !pwr.DevicePowerPolicies.IsEmpty)
        {
            int powerOffCount = pwr.DevicePowerPolicies.Count(x => x.AllowPowerOff == true);
            int wakeCount = pwr.DevicePowerPolicies.Count(x => x.AllowWake == true);
            SystemHealthRows.Add(new SystemHealthRow(
                Category: "Device Power Policy",
                Name: $"设备电源管理策略 ({pwr.DevicePowerPolicies.Length} 台设备)",
                Status: "Recorded",
                Detail: $"允许系统关闭以节能: {powerOffCount} 项 | 允许唤醒计算机: {wakeCount} 项",
                Source: "root\\wmi (MSPower_DeviceEnable/WakeEnable)"));
        }

        SystemHealthTopicCards.Clear();
        FilteredSystemHealthRows.Clear();
        if (SystemHealthRows.Count > 0)
        {
            string BucketFor(string cat)
            {
                if (cat is "Pending Reboot" or "Infrastructure Health") return T("待重启与基础健康", "Reboot & Infra");
                if (cat.StartsWith("Startup", StringComparison.OrdinalIgnoreCase) || cat == "Scheduled Task") return T("启动项与计划任务", "Startup & Tasks");
                if (cat == "3rd-Party Auto Service") return T("第三方自启服务", "3rd-Party Services");
                if (cat == "Hijack / Hook Audit") return T("劫持与注入审计", "Hijack Audits");
                if (cat == "Update / Driver Timeline") return T("更新与驱动时间线", "Updates & Drivers");
                if (cat is "PATH Conflict" or "Env Flag") return T("PATH 与环境变量", "PATH & Env");
                return T("崩溃 / PCIe / 电源", "Crash / PCIe / Power");
            }

            SystemHealthTopicCards.Add(new SystemHealthTopicCard
            {
                TopicKey = "__ALL__",
                Title = T("全部项目", "All Items"),
                CountBadge = $"{SystemHealthRows.Count} 项",
                Subtitle = string.Join(" · ", SystemHealthRows.GroupBy(x => BucketFor(x.Category)).Select(g => $"{g.Key}:{g.Count()}").Take(3)),
                Rows = SystemHealthRows.ToImmutableArray()
            });
            foreach (var grp in SystemHealthRows.GroupBy(x => BucketFor(x.Category)))
            {
                var list = grp.ToImmutableArray();
                SystemHealthTopicCards.Add(new SystemHealthTopicCard
                {
                    TopicKey = grp.Key,
                    Title = grp.Key,
                    CountBadge = $"{list.Length} 项",
                    Subtitle = string.Join(" · ", list.GroupBy(x => x.Status).Select(g => $"{g.Key}:{g.Count()}").Take(3)),
                    Rows = list
                });
            }
        }
        SelectedSystemHealthTopicCard = SystemHealthTopicCards.FirstOrDefault();
        SystemHealthSummaryText = SystemHealthRows.Count > 0
            ? T($"共采集 {SystemHealthRows.Count} 项启动与系统健康数据（点击上方分类卡片筛选，点击任意行可在底部查看完整路径/命令）", $"Collected {SystemHealthRows.Count} system health items (click category card to filter).")
            : T("尚未采集启动与系统健康数据。", "No startup or system health data collected yet.");

        SelectedEventLogRow = EventLogRows.FirstOrDefault();
        EventTopicCards.Clear();
        FilteredEventLogRows.Clear();
        if (EventLogRows.Count > 0)
        {
            EventTopicCards.Add(new EventTopicCard
            {
                TopicKey = "__ALL__",
                Title = T("全部事件", "All Events"),
                CountBadge = $"{EventLogRows.Count} 条",
                Subtitle = string.Join(" · ", EventLogRows.GroupBy(x => x.Level).Select(g => $"{g.Key}:{g.Count()}")),
                HasErrors = EventLogRows.Any(x => x.Level.Contains("Crit", StringComparison.OrdinalIgnoreCase) || x.Level.Contains("Err", StringComparison.OrdinalIgnoreCase) || x.Level.Contains("Crash", StringComparison.OrdinalIgnoreCase)),
                Events = EventLogRows.ToImmutableArray()
            });
            foreach (var grp in EventLogRows.GroupBy(x => x.Topic))
            {
                var list = grp.ToImmutableArray();
                EventTopicCards.Add(new EventTopicCard
                {
                    TopicKey = grp.Key,
                    Title = grp.Key,
                    CountBadge = $"{list.Length} 条",
                    Subtitle = string.Join(" · ", list.GroupBy(x => x.Level).Select(g => $"{g.Key}:{g.Count()}")),
                    HasErrors = list.Any(x => x.Level.Contains("Crit", StringComparison.OrdinalIgnoreCase) || x.Level.Contains("Err", StringComparison.OrdinalIgnoreCase) || x.Level.Contains("Crash", StringComparison.OrdinalIgnoreCase)),
                    Events = list
                });
            }
        }
        SelectedEventTopicCard = EventTopicCards.FirstOrDefault();
        EventLogSummaryText = EventLogRows.Count > 0
            ? T($"共采集 {EventLogRows.Count} 条系统错误与定向事件记录（点击上方主题卡片筛选，双击任意事件查看完整详情）", $"Collected {EventLogRows.Count} event records (click topic card to filter, double-click any row for details)")
            : T("未发现近期严重系统错误或定向事件记录。", "No recent critical system errors or targeted events found.");

        // Cross-Module Health & Anomaly Summary (Strictly factual observations across collected chapters)
        OverviewAttentionItems.Clear();
        OverviewAttentionLinks.Clear();
        void AddAttention(string text, int targetNav)
        {
            OverviewAttentionItems.Add(text);
            OverviewAttentionLinks.Add(new OverviewAttentionLink(text, targetNav));
        }
        if (pnp is not null)
        {
            foreach (var prob in pnp.Devices.Where(d => d.ProblemCode is > 0).Take(5))
                AddAttention(T($"[设备异常] {prob.Name} (ProblemCode={prob.ProblemCode})", $"[Device Problem] {prob.Name} (Code={prob.ProblemCode})"), 4);
        }
        if (storage is not null)
        {
            foreach (var dk in storage.PhysicalDisks)
            {
                if (dk.Smart.TemperatureCelsiusDeviceReported is >= 55)
                    AddAttention(T($"[磁盘温度偏高] {dk.Model}: {dk.Smart.TemperatureCelsiusDeviceReported}°C", $"[Disk High Temp] {dk.Model}: {dk.Smart.TemperatureCelsiusDeviceReported}°C"), 5);
                var health = dk.Smart.DeviceReportedHealthStatus ?? dk.DeviceReportedHealth;
                if (!string.IsNullOrWhiteSpace(health) && !health.Contains("Good", StringComparison.OrdinalIgnoreCase) && !health.Contains("Healthy", StringComparison.OrdinalIgnoreCase) && !health.Contains("Unknown", StringComparison.OrdinalIgnoreCase))
                    AddAttention(T($"[磁盘健康异常] {dk.Model}: {health}", $"[Disk Health] {dk.Model}: {health}"), 5);
            }
            foreach (var v in storage.Volumes.Where(v => v.IsDirty == true))
                AddAttention(T($"[卷脏位标记] {v.DriveLetter ?? v.VolumePath} 存在 Dirty Bit，建议重启自检", $"[Volume Dirty Bit] {v.DriveLetter ?? v.VolumePath} is marked dirty"), 5);
        }
        if (winSys?.PendingReboot?.IsRebootPending == true)
            AddAttention(T("[系统待重启] 检测到 Windows 更新或组件安装待重启信号", "[Pending Reboot] Windows reboot pending signal detected"), 11);
        if (events is not null && !events.Minidumps.IsEmpty)
            AddAttention(T($"[蓝屏转储] 检测到 {events.Minidumps.Length} 个 Minidump 崩溃转储文件", $"[BSOD Minidumps] Found {events.Minidumps.Length} dump file(s)"), 7);
        if (events is not null && !events.WerCrashes.IsEmpty)
            AddAttention(T($"[应用崩溃] 检测到 {events.WerCrashes.Length} 条 WER 崩溃记录", $"[WER Crashes] Found {events.WerCrashes.Length} crash report(s)"), 7);

        AttentionSummaryHeader = OverviewAttentionItems.Count > 0
            ? T($"跨模块体检关注项（共 {OverviewAttentionItems.Count} 项显性异常）", $"Cross-Module Attention Items ({OverviewAttentionItems.Count} findings)")
            : T("跨模块体检：未发现显性硬件报错、磁盘高温或蓝屏记录", "Cross-Module Health: No explicit hardware errors, disk overheat, or BSOD found");
        OnPropertyChanged(nameof(HasAttentionItems));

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
        var cat = _runtimeCategoryFilter ?? "All";
        foreach (var item in _allRuntimes)
        {
            if (!string.Equals(cat, "All", StringComparison.OrdinalIgnoreCase) &&
                !item.Category.Contains(cat, StringComparison.OrdinalIgnoreCase) &&
                !item.Name.Contains(cat, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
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

        HashSet<string>? adapterIps = null;
        if (_filterPortsBySelectedAdapter && _selectedNetworkAdapter is not null)
        {
            adapterIps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void AddIps(string? raw)
            {
                if (string.IsNullOrWhiteSpace(raw) || raw == "-") return;
                foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var ip = part.Split('/')[0].Split('%')[0].Trim();
                    if (!string.IsNullOrEmpty(ip)) adapterIps.Add(ip);
                }
            }
            AddIps(_selectedNetworkAdapter.Ipv4);
            AddIps(_selectedNetworkAdapter.Ipv6);
            AddIps(_selectedNetworkAdapter.LinkLocalIpv6);
        }

        foreach (var p in _allNetworkPorts)
        {
            if (adapterIps is not null)
            {
                bool ipMatch = adapterIps.Any(ip => p.LocalEndpoint.Contains(ip, StringComparison.OrdinalIgnoreCase));
                if (!ipMatch) continue;
            }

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

        if (_filterPortsBySelectedAdapter && _selectedNetworkAdapter is not null)
        {
            NetworkPortsNote = T(
                $"已按网卡 [{_selectedNetworkAdapter.Name}] IP 筛选：{FilteredNetworkPorts.Count} / {_allNetworkPorts.Count} 条",
                $"Filtered by [{_selectedNetworkAdapter.Name}] IPs: {FilteredNetworkPorts.Count} / {_allNetworkPorts.Count}");
        }
        else
        {
            NetworkPortsNote = T(
                $"全机所有接口连接汇总：{FilteredNetworkPorts.Count} / {_allNetworkPorts.Count} 条（勾选左侧可按选中网卡 IP 筛选）",
                $"All host interfaces: {FilteredNetworkPorts.Count} / {_allNetworkPorts.Count} active ports (check left to filter by adapter)");
        }
    }

    private void ApplyNetworkAdapterFilter()
    {
        var prevName = _selectedNetworkAdapter?.Name;
        NetworkAdapterRows.Clear();
        ConnectedNetworkAdapters.Clear();
        OtherNetworkAdapters.Clear();

        foreach (var a in _allNetworkAdapters)
        {
            if (a.IsUp && !a.IsFilterOrVirtualSubInterface)
            {
                ConnectedNetworkAdapters.Add(a);
                NetworkAdapterRows.Add(a);
            }
            else
            {
                if (_showVirtualNetworkAdapters || !a.IsFilterOrVirtualSubInterface)
                {
                    OtherNetworkAdapters.Add(a);
                    NetworkAdapterRows.Add(a);
                }
            }
        }
        OnPropertyChanged(nameof(OtherNetworkAdaptersHeader));
        SelectedNetworkAdapter = (prevName is not null ? NetworkAdapterRows.FirstOrDefault(x => x.Name == prevName) : null)
            ?? ConnectedNetworkAdapters.FirstOrDefault()
            ?? NetworkAdapterRows.FirstOrDefault();
    }

    private static string FormatBytesHuman(long bytes)
    {
        if (bytes >= 1_073_741_824L) return $"{bytes / 1_073_741_824.0:0.00} GB";
        if (bytes >= 1_048_576L) return $"{bytes / 1_048_576.0:0.0} MB";
        if (bytes >= 1024L) return $"{bytes / 1024.0:0.0} KB";
        return $"{bytes} B";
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

    internal static List<string> BuildDisabledRedactionItems(RedactionPolicy policy, bool isEnglish)
    {
        var disabled = new List<string>();
        if (!policy.RedactHostname) disabled.Add(isEnglish ? "Hostname" : "计算机名");
        if (!policy.RedactUsernameAndPaths) disabled.Add(isEnglish ? "Username & Paths" : "用户名与路径");
        if (!policy.RedactSerialNumbers) disabled.Add(isEnglish ? "Serial Numbers" : "硬件序列号");
        if (!policy.RedactMacAddresses) disabled.Add(isEnglish ? "MAC Addresses" : "MAC 地址");
        if (!policy.RedactIpv4Addresses) disabled.Add(isEnglish ? "IPv4 Addresses" : "IPv4 地址");
        if (!policy.RedactPnpUniqueInstances) disabled.Add(isEnglish ? "PnP Instance Suffixes" : "PnP 实例后缀");
        return disabled;
    }

    internal static string BuildExportedCopyFileName(DiagnosticScanSnapshot snap, ReportLanguage language, RedactionPolicy policy)
    {
        int disabledCount = BuildDisabledRedactionItems(policy, isEnglish: true).Count;
        var prefix = disabledCount switch
        {
            6 => "UNREDACTED_",
            > 0 => "PARTIAL_REDACTED_",
            _ => "SHAREABLE_"
        };
        return prefix + BuildHumanReportFileName(snap, language, includeHostname: false);
    }

    public async Task ExportShareableCopyAsync()
    {
        if (!CanExportShareable || _lastSnapshot is null || _lastRawBytes is null) return;

        var policy = BuildRedactionPolicy();
        var disabled = BuildDisabledRedactionItems(policy, IsEnglishUi);
        bool isUnredactedCopy = disabled.Count == 6;
        var disabledLine = disabled.Count == 0
            ? T("已开启全部 6 项隐私脱敏开关。", "All 6 privacy redaction toggles are ENABLED.")
            : T($"当前已关闭以下脱敏项：{string.Join("、", disabled)}", $"DISABLED privacy toggles: {string.Join(", ", disabled)}");

        var ok = await _confirmDialog(
            isUnredactedCopy
                ? T("导出未脱敏副本确认（高风险）", "Confirm UNREDACTED Copy Export")
                : T("导出脱敏分享副本确认", "Confirm Shareable Redacted Export"),
            T(
                $"原始报告将保持原样不被覆盖。\n{disabledLine}\n" +
                "已知凭据/密钥/代理密码/SSID 模式会尽力脱敏；当前版本暂不自动脱敏 IPv6 地址，外发前请人工复核。\n\n是否继续？",
                $"The raw report will remain unmodified.\n{disabledLine}\n" +
                "Known credential/secret/proxy password/SSID patterns are scrubbed best-effort. IPv6 auto-redaction is disabled; review manually before sharing.\n\nContinue?"));
        if (!ok) return;

        if (isUnredactedCopy)
        {
            var confirmSecond = await _confirmDialog(
                T("二次确认：未脱敏副本", "Second Confirmation: UNREDACTED Copy"),
                T(
                    "您正在导出「UNREDACTED_ 未脱敏诊断副本」，而非脱敏分享件！\n文件将保留真实计算机名、本地路径、序列号、MAC、IPv4 与 PnP 实例后缀。\n\n确认继续导出未脱敏副本？",
                    "You are exporting an UNREDACTED diagnostic copy (prefix: UNREDACTED_), NOT a redacted shareable copy!\nReal hostname, paths, serials, MAC, IPv4, and PnP suffixes will remain visible.\n\nConfirm exporting unredacted copy?"));
            if (!confirmSecond) return;
        }

        var res = _redactor.CreateShareableRedactedCopy(_lastRawBytes, _lastSnapshot, policy);
        var shareName = BuildExportedCopyFileName(_lastSnapshot, _language, policy);
        var sharePaths = _paths with { ReportsDirectory = Path.Combine(_paths.ReportsDirectory, "Shareable") };
        var save = await _store.SaveReportAsync(sharePaths, shareName, res.RedactedUtf8BomCrlfBytes, _fallbackPrompt, CancellationToken.None);
        if (save.Succeeded && !string.IsNullOrWhiteSpace(save.SavedFilePath))
        {
            LastShareablePath = save.SavedFilePath;
            _lastShareableRedactedCount = res.RedactedCounts.Values.Sum();
            _lastShareableDisabledCount = disabled.Count;
            UpdateShareableMetadata(save.SavedFilePath, _lastShareableRedactedCount, _lastShareableDisabledCount);
            StatusMessage = disabled.Count switch
            {
                6 => T($"未脱敏副本已生成（原始报告未改动）：{save.SavedFilePath}", $"UNREDACTED copy saved (raw unchanged): {save.SavedFilePath}"),
                > 0 => T($"部分脱敏副本已生成（{disabled.Count}/6 项已关闭）：{save.SavedFilePath}", $"Partially redacted copy saved ({disabled.Count}/6 disabled): {save.SavedFilePath}"),
                _ => T($"分享副本已生成（原始报告未改动）：{save.SavedFilePath}", $"Shareable copy saved (raw unchanged): {save.SavedFilePath}")
            };
            await RefreshHistoryAsync();
            ShareableExportCompleted?.Invoke(save.SavedFilePath, _lastShareableRedactedCount, isUnredactedCopy, disabled.Count);
        }
        else
        {
            StatusMessage = T($"导出副本保存失败：{save.FailureReason}", $"Export save failed: {save.FailureReason}");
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

        var companion = updateOverview ? LastScanSnapshotStore.TryLoadCompanionForTxtReport(_paths, filePath) : null;
        if (companion is not null)
        {
            _lastSnapshot = companion;
            PopulateUiFromSnapshot(companion);
            ApplyLoadedTxtToReader(report, updateOverview: false);
            LoadedReportBanner = T(
                $"已完整交互还原报告 · 计算机: {report.ComputerName} · 时间: {report.StartedLocal} · 模式: {report.ScanMode} · 文件: {report.FileName}",
                $"Restored Full Interactive Report · Host: {report.ComputerName} · Time: {report.StartedLocal} · Mode: {report.ScanMode} · File: {report.FileName}");
            StatusMessage = LoadedReportBanner;
        }
        else
        {
            ApplyLoadedTxtToReader(report, updateOverview);
            if (updateOverview)
            {
                ClearInteractiveCollectionsForPlainTxtImport();
                LoadedReportBanner = T(
                    $"已导入纯文本报告（无伴随交互快照）· 已同步系统概述并清空旧缓存，请在「报告中心」浏览完整 15 章 · 文件: {report.FileName}",
                    $"Imported Plain-Text Report (no companion snapshot) · Overview updated & stale cache cleared; read all 15 chapters in Reports · File: {report.FileName}");
                StatusMessage = LoadedReportBanner;
            }
        }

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

        bool isRedacted = report.FileName.Contains("Shareable", StringComparison.OrdinalIgnoreCase) ||
                          report.FullText.Contains("[REDACTED", StringComparison.OrdinalIgnoreCase);
        var redactionLabel = isRedacted ? T("已脱敏", "Redacted") : T("未脱敏原件", "Raw");
        var modeLabel = report.ScanMode.Contains("Full", StringComparison.OrdinalIgnoreCase)
            ? T("全面扫描", "Full Scan")
            : (report.ScanMode.Contains("Fast", StringComparison.OrdinalIgnoreCase)
                ? T("快速扫描", "Fast Scan")
                : (report.ScanMode.Contains("Deep", StringComparison.OrdinalIgnoreCase)
                    ? T("深度扫描", "Deep Scan")
                    : (report.ScanMode.Contains("Targeted", StringComparison.OrdinalIgnoreCase) ? T("专项扫描", "Targeted Scan") : report.ScanMode)));
        var shortTime = DateTimeOffset.TryParse(report.StartedLocal, out var dto)
            ? dto.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss")
            : (report.StartedLocal.Length > 19 ? report.StartedLocal[..19] : report.StartedLocal);
        IsImportedExternalReport = true;
        ActiveContextBadgeText = $"{report.ComputerName} · {shortTime} · {modeLabel} [{redactionLabel}]";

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

    public string BuildAiDiagnosticBriefText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("# WinDevice-Inspector AI Diagnostic Brief");
        sb.AppendLine($"- **Host / OS**: {OverviewHostOs}");
        sb.AppendLine($"- **CPU**: {OverviewCpu}");
        sb.AppendLine($"- **GPU**: {OverviewGpu}");
        sb.AppendLine($"- **RAM**: {OverviewMemory}");
        sb.AppendLine($"- **Board / BIOS**: {OverviewMotherboard}");
        sb.AppendLine($"- **Storage Summary**: {OverviewStorage}");
        sb.AppendLine($"- **Display / Audio**: {OverviewDisplayAudio}");
        sb.AppendLine($"- **Network**: {OverviewNetwork}");
        sb.AppendLine($"- **Power / Security**: {OverviewPowerSecurity}");
        sb.AppendLine($"- **Scan Summary**: {OverviewLastScanSummary}");
        sb.AppendLine();

        if (OverviewAttentionItems.Count > 0)
        {
            sb.AppendLine("## Attention Items");
            foreach (var item in OverviewAttentionItems.Take(15))
                sb.AppendLine($"- {item}");
            sb.AppendLine();
        }

        if (StorageDiskCards.Count > 0)
        {
            sb.AppendLine("## Storage & SMART");
            foreach (var d in StorageDiskCards)
                sb.AppendLine($"- {d.HeaderTitle}: {d.HealthText} | {d.TempText} | {d.BusType} | {d.TransferMode} | Volumes: {d.DriveLettersText}");
            sb.AppendLine();
        }

        if (ConnectedNetworkAdapters.Count > 0)
        {
            sb.AppendLine("## Connected Network Adapters");
            foreach (var n in ConnectedNetworkAdapters.Take(8))
                sb.AppendLine($"- {n.Name} ({n.InterfaceType}, {n.SpeedDisplay}): IPv4={n.Ipv4} | GW={n.Ipv4Gateway} | DNS={n.Ipv4Dns}");
            sb.AppendLine($"- Proxy: {NetworkProxySummary}");
            sb.AppendLine($"- VPN: {NetworkVpnSummary}");
            sb.AppendLine($"- Firewall: {NetworkFirewallSummary}");
            sb.AppendLine();
        }

        if (EventLogRows.Count > 0)
        {
            sb.AppendLine("## Top Recent Errors / Events (Max 8)");
            foreach (var ev in EventLogRows.Take(8))
                sb.AppendLine($"- [{ev.Level}] {ev.TimeUtc} | {ev.Provider} (ID={ev.EventId}): {ev.MessagePreview}");
            sb.AppendLine();
        }

        if (SystemHealthRows.Count > 0)
        {
            sb.AppendLine("## System Health & Audits");
            foreach (var h in SystemHealthRows.Where(r =>
                r.Category is "Pending Reboot" or "Hijack / Hook Audit" or "Infrastructure Health" or "PCIe Link" or "PATH Conflict" or "BSOD Minidump" or "WER Crash").Take(15))
            {
                sb.AppendLine($"- [{h.Category}] {h.Name} ({h.Status}): {h.DetailPreview}");
            }
            var schedCount = SystemHealthRows.Count(r => r.Category == "Scheduled Task");
            var updCount = SystemHealthRows.Count(r => r.Category == "Update / Driver Timeline");
            if (schedCount > 0 || updCount > 0)
                sb.AppendLine($"- Additional Health Items: {schedCount} enabled non-MS scheduled tasks, {updCount} recent update/driver timeline entries.");
            sb.AppendLine();
        }

        if (DisplayMonitorCards.Count > 0 || AudioDeviceCards.Count > 0)
        {
            sb.AppendLine("## Display & Audio");
            foreach (var m in DisplayMonitorCards)
                sb.AppendLine($"- Monitor: {m.HeaderTitle} | GPU={m.ConnectedGpuName} | {m.OutputInterfaceText}");
            if (DefaultPlaybackSummary.IsSet || DefaultRecordingSummary.IsSet)
                sb.AppendLine($"- Audio Defaults: Playback={DefaultPlaybackSummary.DeviceName} ({DefaultPlaybackSummary.Status}) | Recording={DefaultRecordingSummary.DeviceName} ({DefaultRecordingSummary.Status})");
            sb.AppendLine();
        }

        var problemDevs = _allDevices.Where(d => d.HasProblem).Take(10).ToList();
        if (problemDevs.Count > 0 || _allRuntimes.Count > 0)
        {
            sb.AppendLine("## Devices & Runtimes");
            if (_allRuntimes.Count > 0)
                sb.AppendLine($"- Detected Runtimes & Toolchains: {_allRuntimes.Count} items");
            foreach (var pd in problemDevs)
                sb.AppendLine($"- [Device Problem] {pd.Name} ({pd.Category}): {pd.ErrorCodeText} | Driver={pd.DriverSummary}");
            sb.AppendLine();
        }

        return sb.ToString();
    }

    private void ClearInteractiveCollectionsForPlainTxtImport()
    {
        _lastSnapshot = null;
        _lastRawBytes = null;
        _allDevices.Clear();
        FilteredDevices.Clear();
        DeviceCategoryNodes.Clear();
        SelectedDeviceRow = null;
        _allRuntimes.Clear();
        FilteredRuntimes.Clear();
        MemoryDimmRows.Clear();
        int? prevDiskNum = _selectedStorageDisk?.DiskNumber;
        StorageDiskRows.Clear();
        StorageDiskCards.Clear();
        SelectedDiskSmartRows.Clear();
        SelectedStorageDisk = null;
        _allNetworkAdapters.Clear();
        NetworkAdapterRows.Clear();
        ConnectedNetworkAdapters.Clear();
        OtherNetworkAdapters.Clear();
        SelectedNetworkAdapter = null;
        _allNetworkPorts.Clear();
        FilteredNetworkPorts.Clear();
        NetworkRouteRows.Clear();
        DisplayMonitorCards.Clear();
        SelectedDisplayTimingRows.Clear();
        SelectedDisplayMonitor = null;
        EventLogRows.Clear();
        EventTopicCards.Clear();
        FilteredEventLogRows.Clear();
        SelectedEventTopicCard = null;
        SelectedEventLogRow = null;
        SystemHealthRows.Clear();
        SystemHealthTopicCards.Clear();
        FilteredSystemHealthRows.Clear();
        SelectedSystemHealthTopicCard = null;
        SelectedSystemHealthRow = null;
        AudioDeviceCards.Clear();
        _allActivePlaybackCards.Clear();
        _allActiveRecordingCards.Clear();
        _allDisabledAudioCards.Clear();
        _allDisconnectedAudioCards.Clear();
        _allUnknownAudioCards.Clear();
        _allAudioControllerCards.Clear();
        _hasAudioScanAttempted = false;
        ApplyAudioFilters();
        AudioStatisticsText = string.Empty;
        SelectedAudioDeviceCard = null;
        FilteredAudioPeripheralRows.Clear();
        SelectedAudioPeripheralRow = null;
        OverviewAttentionItems.Clear();
        OverviewAttentionLinks.Clear();
        MemorySummaryText = string.Empty;
        ModuleStatusRows.Clear();
        DefaultPlaybackSummary = AudioPageOrganizer.Organize(null, IsEnglishUi).DefaultPlayback;
        DefaultRecordingSummary = AudioPageOrganizer.Organize(null, IsEnglishUi).DefaultRecording;
    }

    public void CopyAudioDetailValue(string label, string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value == "-")
        {
            StatusMessage = T($"当前设备没有可复制的 {label}。", $"No {label} available to copy.");
            return;
        }
        try
        {
            System.Windows.Clipboard.SetText(value);
            StatusMessage = T($"已复制 {label} 到剪贴板。", $"Copied {label} to clipboard.");
        }
        catch (Exception ex)
        {
            StatusMessage = T($"剪贴板复制失败：{ex.Message}", $"Clipboard copy failed: {ex.Message}");
        }
    }

    public void CopyAiBriefToClipboard()
    {
        if (!HasScanSnapshot && OverviewRows.Count == 0)
        {
            StatusMessage = T("尚未执行扫描，无法生成 AI 诊断简报。", "No scan data available to build AI diagnostic brief.");
            return;
        }
        var brief = BuildAiDiagnosticBriefText();
        try
        {
            System.Windows.Clipboard.SetText(brief);
            StatusMessage = T(
                $"已复制 AI 诊断简报到剪贴板（{brief.Length} 字符，可直接粘贴给 AI 分析）",
                $"Copied AI diagnostic brief to clipboard ({brief.Length} chars).");
        }
        catch (Exception ex)
        {
            StatusMessage = T($"复制剪贴板失败：{ex.Message}", $"Clipboard copy failed: {ex.Message}");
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
        if (loaded.Status is not (HistoryLoadStatus.Success or HistoryLoadStatus.NotFound) || loaded.SecurityRejected)
        {
            HistoryStatusNote = T(
                $"历史记录加载受阻 ({loaded.Status})：{loaded.Note ?? "安全策略或读取失败"}",
                $"History load blocked ({loaded.Status}): {loaded.Note ?? "Security or I/O failure"}");
            StatusMessage = HistoryStatusNote;
        }
        else
        {
            UpdateHistoryStatusNote(_lastHistoryCount, _lastHistoryQuarantined);
            StatusMessage = T($"已刷新本地历史索引：共 {_lastHistoryCount} 条记录", $"Refreshed local history: {_lastHistoryCount} entries.");
        }
        OnPropertyChanged(nameof(CanCompareHistory));
    }

    public bool CanCompareHistory => HistoryEntries.Count >= 2;

    public string? ResolveHistoryFilePath(ScanHistoryEntry? entry)
    {
        if (entry is null) return null;
        return TryValidateSafeTxtReportToOpen(entry.RelativeReportPath, _paths.PortableRoot, requireInsideRoot: true, out var safeFull, out _, _paths.ReportsDirectory)
            ? safeFull
            : null;
    }

    private void UpdateHistoryStatusNote(int count, bool quarantined)
    {
        HistoryStatusNote = quarantined
            ? T($"检测到损坏历史索引并已自动隔离重建（{count} 条）", $"Corrupt index quarantined and rebuilt ({count} entries).")
            : T($"共 {count} 条本地历史（双击记录可直接打开 TXT，只读浏览绝不触发扫描）", $"{count} local history entries (double-click any entry to open TXT; strictly read-only).");
    }

    public void OpenSelectedHistoryTxt()
    {
        if (SelectedHistoryEntry is null) return;
        if (!TryValidateSafeTxtReportToOpen(SelectedHistoryEntry.RelativeReportPath, _paths.PortableRoot, requireInsideRoot: true, out var safeFull, out var reason, _paths.ReportsDirectory) ||
            string.IsNullOrWhiteSpace(safeFull))
        {
            StatusMessage = T($"已拒绝打开历史条目：{reason}", $"Blocked opening history entry: {reason}");
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo { FileName = safeFull, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StatusMessage = T($"打开历史报告失败：{ex.Message}", $"Failed to open history report: {ex.Message}");
        }
    }

    public void LocateSelectedHistoryInExplorer()
    {
        if (SelectedHistoryEntry is null) return;
        if (!TryValidateSafeTxtReportToOpen(SelectedHistoryEntry.RelativeReportPath, _paths.PortableRoot, requireInsideRoot: true, out var safeFull, out var reason, _paths.ReportsDirectory) ||
            string.IsNullOrWhiteSpace(safeFull))
        {
            StatusMessage = T($"已拒绝定位历史条目：{reason}", $"Blocked locating history entry: {reason}");
            return;
        }
        try
        {
            var winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (string.IsNullOrWhiteSpace(winDir) || !Path.IsPathRooted(winDir))
            {
                StatusMessage = T("定位文件失败：系统目录不可用。", "Locate file failed: Windows directory unavailable.");
                return;
            }
            var explorerExe = Path.Combine(winDir, "explorer.exe");
            Process.Start(new ProcessStartInfo
            {
                FileName = explorerExe,
                Arguments = $"/select,\"{safeFull}\"",
                UseShellExecute = false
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

    internal static string BuildHumanReportFileName(DiagnosticScanSnapshot snap, ReportLanguage language, bool includeHostname = false)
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

        var ts = snap.StartedAtLocal.ToString("yyyy.MM.dd-HH.mm.ss");

        string scopeLabel;
        if (snap.ScanMode == ScanMode.Full)
        {
            scopeLabel = "FullScan";
        }
        else if (snap.ScanMode == ScanMode.Fast)
        {
            scopeLabel = "FastScan";
        }
        else if (snap.ScanMode == ScanMode.Deep)
        {
            scopeLabel = "DeepScan";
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

        if (includeHostname)
        {
            var host = SanitizeAscii(snap.ComputerName);
            return $"{host} {scopeLabel} {ts}.txt";
        }
        return $"{scopeLabel} {ts}.txt";
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
