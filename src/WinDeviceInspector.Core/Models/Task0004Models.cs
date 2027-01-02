using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace WinDeviceInspector.Core.Models;

// ===================== Official 13-Prefix Object ID Registry (Ch5.4) =====================

public sealed record ObjectIdEntry(
    string ObjectId,
    string Prefix,
    int ChapterNumber,
    string IdentityKey,
    string DisplayLabel,
    ImmutableArray<string> CrossRefs);

public sealed class ObjectIdRegistry
{
    public static readonly ImmutableHashSet<string> OfficialPrefixes = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "SYS", "CPU", "GPU", "MB", "RAM", "DEV", "DRV", "DISK", "NET", "WIN", "PWR", "SEC", "EVT");

    private readonly Dictionary<string, ObjectIdEntry> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _identityToId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _counters = new(StringComparer.Ordinal);

    public IReadOnlyCollection<ObjectIdEntry> Entries => _byId.Values;

    public string Register(string prefix, int chapterNumber, string identityKey, string displayLabel, string? subPrefix = null, IEnumerable<string>? crossRefs = null)
    {
        if (!OfficialPrefixes.Contains(prefix))
            throw new ArgumentException($"Prefix '{prefix}' is not one of the 13 official prefixes.", nameof(prefix));

        var normKey = $"{prefix}|{subPrefix ?? string.Empty}|{identityKey}";
        if (_identityToId.TryGetValue(normKey, out var existing))
            return existing;

        var counterKey = subPrefix is null ? prefix : $"{prefix}-{subPrefix}";
        var next = _counters.TryGetValue(counterKey, out var cur) ? cur + 1 : 1;
        _counters[counterKey] = next;

        var pad = prefix is "DEV" or "DRV" or "EVT" ? 4 : 2;
        var id = subPrefix is null
            ? $"{prefix}-{next.ToString($"D{pad}")}"
            : $"{prefix}-{subPrefix}-{next.ToString($"D{pad}")}";

        var entry = new ObjectIdEntry(
            id,
            prefix,
            chapterNumber,
            identityKey,
            displayLabel,
            crossRefs is null ? ImmutableArray<string>.Empty : crossRefs.ToImmutableArray());

        _byId[id] = entry;
        _identityToId[normKey] = id;
        return id;
    }

    public string? FindByIdentity(string prefix, string identityKey, string? subPrefix = null)
    {
        var normKey = $"{prefix}|{subPrefix ?? string.Empty}|{identityKey}";
        return _identityToId.TryGetValue(normKey, out var id) ? id : null;
    }

    public bool TryGet(string objectId, out ObjectIdEntry? entry) => _byId.TryGetValue(objectId, out entry);
}

// ===================== Ch07 Drivers =====================

public sealed record DriverInventoryRecord
{
    public string? DeviceName { get; init; }
    public string? DeviceInstanceId { get; init; }
    public string? ClassName { get; init; }
    public string? DriverProvider { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDateRaw { get; init; }
    public string? InfName { get; init; }
    public string? ServiceName { get; init; }
    public bool? IsSigned { get; init; }
    public string? Signer { get; init; }
    public string? LinkedDevObjectId { get; init; }
}

public sealed record DriverSnapshotDto
{
    public ImmutableArray<DriverInventoryRecord> Drivers { get; init; } = ImmutableArray<DriverInventoryRecord>.Empty;
    public int SignedCount { get; init; }
    public int UnsignedCount { get; init; }
    public int UnknownSignatureCount { get; init; }
}

// ===================== Ch08 Storage & Disk Management =====================

public sealed record SmartAttributeEntry
{
    public required string IdHex { get; init; }
    public required string Name { get; init; }
    public byte? Current { get; init; }
    public byte? Worst { get; init; }
    public byte? Threshold { get; init; }
    public string RawValueText { get; init; } = "-";
    public string? RawHexText { get; init; }
    public string Status { get; init; } = "Normal";

    public static string FormatGbAutoUnit(double gb)
    {
        if (gb >= 1_000_000_000.0) return $"{gb / 1_000_000_000.0:F2} EB";
        if (gb >= 1_000_000.0) return $"{gb / 1_000_000.0:F2} PB";
        if (gb >= 1_000.0) return $"{gb / 1_000.0:F2} TB";
        return $"{gb:F0} GB";
    }
}

public sealed record SmartHealthInfo
{
    public CollectionItemStatus CollectionStatus { get; init; } = CollectionItemStatus.Unavailable;
    public string CalibrationType { get; init; } = "DeviceReportedUncalibrated";
    public string? DeviceReportedHealthStatus { get; init; }
    public int? HealthPercent { get; init; }
    public int? TemperatureCelsiusDeviceReported { get; init; }
    public int? WearPercentDeviceReported { get; init; }
    public ulong? PowerOnHours { get; init; }
    public ulong? PowerCycles { get; init; }
    public ulong? UnsafeShutdowns { get; init; }
    public ulong? MediaErrors { get; init; }
    public double? HostReadsGb { get; init; }
    public double? HostWritesGb { get; init; }
    public ulong? ReadErrorsUncorrected { get; init; }
    public ulong? WriteErrorsUncorrected { get; init; }
    public string? SmartSource { get; init; }
    public string? LimitationNote { get; init; }
    public ImmutableArray<SmartAttributeEntry> Attributes { get; init; } = ImmutableArray<SmartAttributeEntry>.Empty;
}

public sealed record PhysicalDiskInfo
{
    public int? DiskNumber { get; init; }
    public string? FriendlyName { get; init; }
    public string? Manufacturer { get; init; }
    public string? Model { get; init; }
    public string? SerialNumber { get; init; }
    public string? FirmwareVersion { get; init; }
    public string? BusType { get; init; }
    public string? MediaType { get; init; }
    public string? PartitionStyle { get; init; }
    public ulong? SizeBytes { get; init; }
    public uint? LogicalSectorSize { get; init; }
    public string? DriveLetters { get; init; }
    public string? TransferModeText { get; init; }
    public string? StandardText { get; init; }
    public string? SupportedFeaturesText { get; init; }
    public string? RotationRateText { get; init; }
    public string? WindowsDiskOperationalStatus { get; init; }
    public string? DeviceReportedHealth { get; init; }
    public string? SoftwareReferenceCategory { get; init; }
    public bool IsOfflineOrReadOnly { get; init; }
    public SmartHealthInfo Smart { get; init; } = new();
}

public sealed record DiskPartitionInfo
{
    public int? DiskNumber { get; init; }
    public int? PartitionNumber { get; init; }
    public string? PartitionTypeLabel { get; init; }
    public string? DriveLetter { get; init; }
    public ulong? OffsetBytes { get; init; }
    public ulong? SizeBytes { get; init; }
    public bool? IsHidden { get; init; }
    public bool? IsBoot { get; init; }
    public bool? IsSystem { get; init; }
    public string? GptTypeGuid { get; init; }
}

public sealed record StorageVolumeInfo
{
    public string? VolumePath { get; init; }
    public string? DriveLetter { get; init; }
    public string? FileSystemLabel { get; init; }
    public string? FileSystemType { get; init; }
    public ulong? SizeBytes { get; init; }
    public ulong? SizeRemainingBytes { get; init; }
    public string? VolumeMountState { get; init; }
    public string? FileSystemAccessState { get; init; }
    public bool? IsDirty { get; init; }
    public string? HealthStatus { get; init; }
}

public sealed record BitLockerVolumeStatus
{
    public string? DriveLetterOrPath { get; init; }
    public CollectionItemStatus QueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public string? ProtectionStatus { get; init; }
    public string? ConversionStatus { get; init; }
    public string? EncryptionMethod { get; init; }
    public string? LockStatus { get; init; }
    public string? Note { get; init; }
}

public sealed record StorageSnapshotDto
{
    public ImmutableArray<PhysicalDiskInfo> PhysicalDisks { get; init; } = ImmutableArray<PhysicalDiskInfo>.Empty;
    public ImmutableArray<DiskPartitionInfo> Partitions { get; init; } = ImmutableArray<DiskPartitionInfo>.Empty;
    public ImmutableArray<StorageVolumeInfo> Volumes { get; init; } = ImmutableArray<StorageVolumeInfo>.Empty;
    public ImmutableArray<BitLockerVolumeStatus> BitLockerVolumes { get; init; } = ImmutableArray<BitLockerVolumeStatus>.Empty;
    public ImmutableArray<string> UnallocatedSpaceNotes { get; init; } = ImmutableArray<string>.Empty;
}

// ===================== Ch10 Network & Current Connections =====================

public sealed record NetworkAdapterBindingInfo(
    string DisplayName,
    string? ComponentId,
    bool Enabled);

public sealed record NetworkAdapterAdvancedProperty(
    string DisplayName,
    string DisplayValue,
    string? RegistryKeyword);

public sealed record NetworkAdapterInfo
{
    public string? Name { get; init; }
    public string? Description { get; init; }
    public string? InterfaceType { get; init; }
    public string? OperationalStatus { get; init; }
    public string? MacAddress { get; init; }
    public long? SpeedBitsPerSecond { get; init; }
    public int? InterfaceIndex { get; init; }
    public bool? DhcpEnabled { get; init; }
    public int? Mtu { get; init; }
    public string? DnsSuffix { get; init; }
    public string? NetworkCategory { get; init; }
    public string? Manufacturer { get; init; }
    public string? DriverVersion { get; init; }
    public string? DriverDateRaw { get; init; }
    public long? BytesReceived { get; init; }
    public long? BytesSent { get; init; }
    public bool IsFilterOrVirtualSubInterface { get; init; }
    public string? WlanSsid { get; init; }
    public string? WlanBssid { get; init; }
    public string? WlanProtocol { get; init; }
    public string? WlanSecurity { get; init; }
    public string? WlanBandChannel { get; init; }
    public int? WlanRxMbps { get; init; }
    public int? WlanTxMbps { get; init; }
    public int? WlanSignalPercent { get; init; }
    public ImmutableArray<string> Ipv4Addresses { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> Ipv6Addresses { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> Gateways { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> DnsServers { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<NetworkAdapterBindingInfo> Bindings { get; init; } = ImmutableArray<NetworkAdapterBindingInfo>.Empty;
    public ImmutableArray<NetworkAdapterAdvancedProperty> AdvancedProperties { get; init; } = ImmutableArray<NetworkAdapterAdvancedProperty>.Empty;
}

public sealed record NetworkRouteInfo
{
    public string? DestinationPrefix { get; init; }
    public string? NextHop { get; init; }
    public int? InterfaceIndex { get; init; }
    public int? RouteMetric { get; init; }
}

public sealed record ProxyConfigInfo
{
    public CollectionItemStatus SystemProxyStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? SystemProxyEnabled { get; init; }
    public string? SystemProxyServer { get; init; }
    public string? SystemProxyBypass { get; init; }
    public string? AutoConfigUrl { get; init; }
    public CollectionItemStatus WinHttpProxyStatus { get; init; } = CollectionItemStatus.Unavailable;
    public string? WinHttpProxyServer { get; init; }
    public string? WinHttpProxyBypass { get; init; }
}

public sealed record ActiveConnectionInfo
{
    public required string Protocol { get; init; }
    public string? LocalEndpoint { get; init; }
    public string? RemoteEndpoint { get; init; }
    public string? State { get; init; }
    public int? ProcessId { get; init; }
    public string? ProcessName { get; init; }
    public string? ProcessPath { get; init; }
    public CollectionItemStatus ProcessPathStatus { get; init; } = CollectionItemStatus.Unavailable;
}

public sealed record VpnConnectionInfo
{
    public string? Name { get; init; }
    public string? ConnectionStatus { get; init; }
    public string? RemoteServerOrNode { get; init; }
    public string? InterfaceDescription { get; init; }
    public ImmutableArray<string> AssignedIps { get; init; } = ImmutableArray<string>.Empty;
    public ImmutableArray<string> DnsServers { get; init; } = ImmutableArray<string>.Empty;
}

public sealed record NetworkSnapshotDto
{
    public ImmutableArray<NetworkAdapterInfo> Adapters { get; init; } = ImmutableArray<NetworkAdapterInfo>.Empty;
    public ImmutableArray<NetworkRouteInfo> Routes { get; init; } = ImmutableArray<NetworkRouteInfo>.Empty;
    public ProxyConfigInfo Proxy { get; init; } = new();
    public ImmutableArray<ActiveConnectionInfo> ConnectionsAndListeners { get; init; } = ImmutableArray<ActiveConnectionInfo>.Empty;
    public ImmutableArray<VpnConnectionInfo> VpnConnections { get; init; } = ImmutableArray<VpnConnectionInfo>.Empty;
    public ImmutableArray<DiagnosticEventRecord> RecentVpnFailures { get; init; } = ImmutableArray<DiagnosticEventRecord>.Empty;
    public CollectionItemStatus ConnectionsStatus { get; init; } = CollectionItemStatus.Unavailable;
    public CollectionItemStatus VpnStatus { get; init; } = CollectionItemStatus.NotRun;
    public bool? FirewallDomainEnabled { get; init; }
    public bool? FirewallPrivateEnabled { get; init; }
    public bool? FirewallPublicEnabled { get; init; }
    public ImmutableArray<string> HostsEntries { get; init; } = ImmutableArray<string>.Empty;
}

// ===================== Ch11 Windows System Settings =====================

public sealed record InstalledHotfixInfo
{
    public string? HotFixId { get; init; }
    public string? Description { get; init; }
    public string? InstalledOnRaw { get; init; }
}

public sealed record KeyServiceStatusInfo
{
    public required string ServiceName { get; init; }
    public string? DisplayName { get; init; }
    public string? RunState { get; init; }
    public string? StartType { get; init; }
    public CollectionItemStatus QueryStatus { get; init; } = CollectionItemStatus.Unavailable;
}

public sealed record DiagnosticPolicyItem
{
    public required string Name { get; init; }
    public string? Value { get; init; }
    public string? SourcePath { get; init; }
    public CollectionItemStatus Status { get; init; } = CollectionItemStatus.Unavailable;
}

public sealed record RuntimeEnvironmentItem
{
    public required string Category { get; init; }
    public required string Name { get; init; }
    public string? Version { get; init; }
    public string? Architecture { get; init; }
    public string? InstallOrUpdateDate { get; init; }
    public string? DateSource { get; init; }
    public string? InstallLocation { get; init; }
    public required string DataSource { get; init; }
}

public sealed record StartupEntryItem
{
    public required string Scope { get; init; }
    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string Location { get; init; }
    public required string DataSource { get; init; }
}

public sealed record NonMicrosoftServiceItem
{
    public required string ServiceName { get; init; }
    public required string DisplayName { get; init; }
    public string? State { get; init; }
    public string? StartMode { get; init; }
    public uint? ExitCode { get; init; }
    public string? BinaryPath { get; init; }
    public required string DataSource { get; init; }
}

public sealed record PendingRebootStatus
{
    public bool IsRebootPending { get; init; }
    public ImmutableArray<string> Signals { get; init; } = ImmutableArray<string>.Empty;
    public int PendingFileRenameCount { get; init; }
    public CollectionItemStatus Status { get; init; } = CollectionItemStatus.Unavailable;
    public required string DataSource { get; init; }
}

public sealed record PathConflictItem
{
    public required string ToolName { get; init; }
    public required string EffectivePath { get; init; }
    public ImmutableArray<string> ShadowedPaths { get; init; } = ImmutableArray<string>.Empty;
}

public sealed record EnvVariableFlagItem
{
    public required string Name { get; init; }
    public required string Status { get; init; }
    public string? ValuePreview { get; init; }
}

public sealed record ScheduledTaskItem(
    string Name,
    string TaskPath,
    string State,
    string? Author,
    string? ActionSummary);

public sealed record HijackAuditItem(
    string Category,
    string Name,
    string Value,
    string Location);

public sealed record UpdateTimelineItem(
    string DateText,
    string Title,
    string ResultText,
    string Source);

public sealed record WindowsSystemSnapshotDto
{
    public string? CultureName { get; init; }
    public string? UiLanguageName { get; init; }
    public string? GeoRegionName { get; init; }
    public string? TimeZoneId { get; init; }
    public string? DisplayVersion { get; init; }
    public string? ProductName { get; init; }
    public string? CurrentBuildNumber { get; init; }
    public string? Ubr { get; init; }
    public ImmutableArray<InstalledHotfixInfo> RecentHotfixes { get; init; } = ImmutableArray<InstalledHotfixInfo>.Empty;
    public ImmutableArray<KeyServiceStatusInfo> KeyServices { get; init; } = ImmutableArray<KeyServiceStatusInfo>.Empty;
    public ImmutableArray<DiagnosticPolicyItem> Policies { get; init; } = ImmutableArray<DiagnosticPolicyItem>.Empty;
    public ImmutableArray<RuntimeEnvironmentItem> RuntimesAndEnvironments { get; init; } = ImmutableArray<RuntimeEnvironmentItem>.Empty;
    public ImmutableArray<StartupEntryItem> StartupItems { get; init; } = ImmutableArray<StartupEntryItem>.Empty;
    public ImmutableArray<NonMicrosoftServiceItem> NonMicrosoftAutoServices { get; init; } = ImmutableArray<NonMicrosoftServiceItem>.Empty;
    public PendingRebootStatus? PendingReboot { get; init; }
    public ImmutableArray<PathConflictItem> PathConflicts { get; init; } = ImmutableArray<PathConflictItem>.Empty;
    public ImmutableArray<EnvVariableFlagItem> EnvFlags { get; init; } = ImmutableArray<EnvVariableFlagItem>.Empty;
    public ImmutableArray<ScheduledTaskItem> ScheduledTasks { get; init; } = ImmutableArray<ScheduledTaskItem>.Empty;
    public ImmutableArray<HijackAuditItem> HijackAuditItems { get; init; } = ImmutableArray<HijackAuditItem>.Empty;
    public ImmutableArray<UpdateTimelineItem> RecentUpdateTimeline { get; init; } = ImmutableArray<UpdateTimelineItem>.Empty;
    public string? PagefileSummary { get; init; }
    public CollectionItemStatus PagefileStatus { get; init; } = CollectionItemStatus.NotRun;
    public string? HiberfilSummary { get; init; }
    public CollectionItemStatus HiberfilStatus { get; init; } = CollectionItemStatus.NotRun;
    public string? EfiPartitionSummary { get; init; }
    public CollectionItemStatus EfiPartitionStatus { get; init; } = CollectionItemStatus.NotRun;
    public string? LastWakeSourceText { get; init; }
    public CollectionItemStatus LastWakeSourceStatus { get; init; } = CollectionItemStatus.NotRun;
    public CollectionItemStatus ScheduledTasksStatus { get; init; } = CollectionItemStatus.NotRun;
    public int ScheduledTasksFailedCount { get; init; }
}

// ===================== Ch12 Power Settings Extension =====================

public sealed record PowerSettingItem
{
    public required string SettingNameZh { get; init; }
    public required string SettingNameEn { get; init; }
    public string? AcValueText { get; init; }
    public string? DcValueText { get; init; }
    public CollectionItemStatus QueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public string? Source { get; init; }
}

// ===================== Ch13 Windows Security =====================

public sealed record FirewallProfileInfo
{
    public required string ProfileName { get; init; }
    public bool? Enabled { get; init; }
    public CollectionItemStatus QueryStatus { get; init; } = CollectionItemStatus.Unavailable;
}

public sealed record WindowsSecuritySnapshotDto
{
    public CollectionItemStatus DefenderStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? DefenderAntivirusEnabled { get; init; }
    public bool? DefenderRealTimeProtectionEnabled { get; init; }
    public string? DefenderSignatureVersion { get; init; }
    public string? DefenderSignatureUpdatedRaw { get; init; }
    public ImmutableArray<FirewallProfileInfo> FirewallProfiles { get; init; } = ImmutableArray<FirewallProfileInfo>.Empty;
    public CollectionItemStatus TpmQueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? TpmPresent { get; init; }
    public bool? TpmEnabled { get; init; }
    public string? TpmSpecVersion { get; init; }
    public CollectionItemStatus SecureBootQueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? SecureBootEnabled { get; init; }
    public CollectionItemStatus UacQueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? UacEnabled { get; init; }
    public string? UacConsentPromptBehavior { get; init; }
    public CollectionItemStatus HvciQueryStatus { get; init; } = CollectionItemStatus.Unavailable;
    public bool? HvciEnabled { get; init; }
    public ImmutableArray<BitLockerVolumeStatus> BitLockerSummary { get; init; } = ImmutableArray<BitLockerVolumeStatus>.Empty;
    public ImmutableArray<KeyServiceStatusInfo> SecurityServices { get; init; } = ImmutableArray<KeyServiceStatusInfo>.Empty;
}

// ===================== Ch14 Targeted Recent Events =====================

public sealed record DiagnosticEventRecord
{
    public required string TopicKey { get; init; }
    public required string Channel { get; init; }
    public string? ProviderName { get; init; }
    public int? EventId { get; init; }
    public string? LevelName { get; init; }
    public long? RecordId { get; init; }
    public DateTimeOffset? TimeCreatedUtc { get; init; }
    public string? MessageRaw { get; init; }
}

public sealed record EventTopicQueryResult
{
    public required string TopicKey { get; init; }
    public required string TopicNameZh { get; init; }
    public required string TopicNameEn { get; init; }
    public required string Channel { get; init; }
    public required string XPathQuery { get; init; }
    public required CollectionItemStatus QueryStatus { get; init; }
    public string? StatusNote { get; init; }
    public int ReturnedCount { get; init; }
    public int MaxLimit { get; init; }
    public ImmutableArray<DiagnosticEventRecord> Events { get; init; } = ImmutableArray<DiagnosticEventRecord>.Empty;
}

public sealed record MinidumpSummaryItem
{
    public required string FileName { get; init; }
    public required string FullPath { get; init; }
    public long SizeBytes { get; init; }
    public DateTimeOffset LastWriteUtc { get; init; }
}

public sealed record WerCrashSummaryItem
{
    public required string ReportName { get; init; }
    public string? AppName { get; init; }
    public string? ExceptionCode { get; init; }
    public string? FaultModule { get; init; }
    public DateTimeOffset? EventTimeUtc { get; init; }
}

public sealed record TargetedEventsSnapshotDto
{
    public int LookbackDays { get; init; } = 7;
    public int MaxPerTopic { get; init; } = 25;
    public ImmutableArray<EventTopicQueryResult> Topics { get; init; } = ImmutableArray<EventTopicQueryResult>.Empty;
    public ImmutableArray<MinidumpSummaryItem> Minidumps { get; init; } = ImmutableArray<MinidumpSummaryItem>.Empty;
    public ImmutableArray<WerCrashSummaryItem> WerCrashes { get; init; } = ImmutableArray<WerCrashSummaryItem>.Empty;
    public CollectionItemStatus MinidumpQueryStatus { get; init; } = CollectionItemStatus.NotRun;
    public CollectionItemStatus WerQueryStatus { get; init; } = CollectionItemStatus.NotRun;
    public string? CrashProbeNote { get; init; }
}

// ===================== Privacy Redaction & Local History =====================

public sealed record RedactionPolicy
{
    public bool RedactHostname { get; init; } = true;
    public bool RedactUsernameAndPaths { get; init; } = true;
    public bool RedactSerialNumbers { get; init; } = true;
    public bool RedactMacAddresses { get; init; } = true;
    public bool RedactIpv4Addresses { get; init; } = true;
    public bool RedactPnpUniqueInstances { get; init; } = true;
    /// <summary>
    /// TASK-0003-AUDIT-R7 安全门禁：独立审查通过前严禁启用自动 IPv6 脱敏。
    /// </summary>
    public bool AllowIpv6AutoRedaction { get; init; } = false;
}

public sealed record ReportRedactionResult
{
    public required byte[] RedactedUtf8BomCrlfBytes { get; init; }
    public required bool Ipv6AutoRedactionEnabled { get; init; }
    public required string Ipv6GateStatus { get; init; }
    public required string WarningBanner { get; init; }
    public ImmutableDictionary<string, int> RedactedCounts { get; init; } = ImmutableDictionary<string, int>.Empty;
}

public sealed record ScanHistoryEntry
{
    public required string ScanId { get; init; }
    public required string RelativeReportPath { get; init; }
    public required string FileName { get; init; }
    public required DateTimeOffset CreatedAtUtc { get; init; }
    public required string ScanModeText { get; init; }
    public required string PrivilegeText { get; init; }
    public required string Sha256Hex { get; init; }
    public long ByteLength { get; init; }
    public bool IsShareableCopy { get; init; }
}

public enum HistoryLoadStatus
{
    NotFound = 0,
    Success = 1,
    SecurityRejected = 2,
    PermissionDenied = 3,
    IoFailure = 4,
    Cancelled = 5,
    Partial = 6
}

public sealed record ScanHistoryLoadResult
{
    public ImmutableArray<ScanHistoryEntry> Entries { get; init; } = ImmutableArray<ScanHistoryEntry>.Empty;
    public HistoryLoadStatus Status { get; init; } = HistoryLoadStatus.NotFound;
    public int FailedFileCount { get; init; }
    public bool IndexRebuiltFromTxt { get; init; }
    public bool CorruptIndexQuarantined { get; init; }
    public bool SecurityRejected { get; init; }
    public string? QuarantinePath { get; init; }
    public string? Note { get; init; }
}

// ===================== No-PII Safe Logger =====================

public sealed record SafeLogEntry(DateTimeOffset TimestampUtc, string Level, string Category, string SanitizedMessage);

public sealed class InMemorySafeLogger : WinDeviceInspector.Core.Interfaces.ISafeLogger
{
    private static readonly Regex WinPathRe = new(@"[A-Za-z]:\\[^\s|""']+", RegexOptions.Compiled);
    private static readonly Regex MacRe = new(@"\b(?:[0-9A-Fa-f]{2}[:-]){5}[0-9A-Fa-f]{2}\b", RegexOptions.Compiled);
    private static readonly Regex Ipv4Re = new(@"\b(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)\b", RegexOptions.Compiled);
    private static readonly Regex Ipv6LikeRe = new(@"\b[0-9A-Fa-f]{0,4}:[0-9A-Fa-f:]{1,38}\b", RegexOptions.Compiled);
    private static readonly Regex SerialKvRe = new(@"(Serial(?:Number)?\s*[:=]\s*)([^\s|,;]+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public const int MaxEntries = 2000;
    private readonly object _gate = new();
    private readonly Queue<SafeLogEntry> _entries = new();
    private int _droppedCount;

    public int DroppedCount
    {
        get { lock (_gate) return _droppedCount; }
    }

    public IReadOnlyList<SafeLogEntry> Entries
    {
        get { lock (_gate) return _entries.ToArray(); }
    }

    public void Log(string level, string category, string message)
    {
        var safe = ScrubPii(message);
        lock (_gate)
        {
            while (_entries.Count >= MaxEntries)
            {
                _entries.Dequeue();
                _droppedCount++;
            }
            _entries.Enqueue(new SafeLogEntry(DateTimeOffset.UtcNow, level, category, safe));
        }
    }

    public static string ScrubPii(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var s = WinPathRe.Replace(input, "<REDACTED_PATH>");
        s = SerialKvRe.Replace(s, "$1<REDACTED_SERIAL>");
        s = MacRe.Replace(s, "<REDACTED_MAC>");
        s = Ipv4Re.Replace(s, "<REDACTED_IP>");
        s = Ipv6LikeRe.Replace(s, m => m.Value.Count(c => c == ':') >= 2 ? "<REDACTED_IPV6_LOG>" : m.Value);
        return s;
    }
}
