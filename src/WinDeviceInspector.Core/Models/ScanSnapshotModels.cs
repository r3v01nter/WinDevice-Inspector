using System.Collections.Immutable;

namespace WinDeviceInspector.Core.Models;

public sealed class ScanOperationCanceledException : OperationCanceledException
{
    public ScanOperationCanceledException(
        string message,
        string moduleId,
        bool underlyingWorkerStillRunning,
        string actualExecutionState,
        long elapsedMs,
        CancellationToken token)
        : base(message, token)
    {
        ModuleId = moduleId;
        UnderlyingWorkerStillRunning = underlyingWorkerStillRunning;
        ActualExecutionState = actualExecutionState;
        ElapsedMs = elapsedMs;
    }

    public string ModuleId { get; }
    public bool UnderlyingWorkerStillRunning { get; }
    public string ActualExecutionState { get; }
    public long ElapsedMs { get; }
}

public sealed record EvidenceSourceRecord
{
    public required string ApiName { get; init; }
    public string? QueryTarget { get; init; }
    public required ExecutionPrivilegeLevel PrivilegeUsed { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public long DurationMs { get; init; }
    public int? RecordCount { get; init; }
    public string CalibrationType { get; init; } = "SystemReported";
}

public sealed record ModuleExecutionResult
{
    public required string ModuleId { get; init; }
    public required int ChapterNumber { get; init; }
    public required string DisplayNameZh { get; init; }
    public required string DisplayNameEn { get; init; }
    public required CollectionItemStatus Status { get; init; }
    public NotRunReason NotRunReason { get; init; } = NotRunReason.None;
    public required string DataSource { get; init; }
    public required DateTimeOffset StartedAtUtc { get; init; }
    public required DateTimeOffset EndedAtUtc { get; init; }
    public long DurationMs => Math.Max(0L, (long)(EndedAtUtc - StartedAtUtc).TotalMilliseconds);
    public required ExecutionPrivilegeLevel Privilege { get; init; }
    public ElevationAttemptSummary? ElevationSummary { get; init; }
    public string? ExecutionState { get; init; }
    public object? ParsedData { get; init; }
    public RawEvidencePayload RawPayload { get; init; } = new();
    public ImmutableArray<EvidenceSourceRecord> EvidenceSources { get; init; } = ImmutableArray<EvidenceSourceRecord>.Empty;
    public ImmutableDictionary<string, CollectionItemStatus> FieldStatuses { get; init; } = ImmutableDictionary<string, CollectionItemStatus>.Empty;
    public ImmutableArray<CollectionErrorDetail> Errors { get; init; } = ImmutableArray<CollectionErrorDetail>.Empty;
    public ImmutableArray<string> Notes { get; init; } = ImmutableArray<string>.Empty;
    public int? MatchedCount { get; init; }
}

public sealed record MemoryDimmInfo
{
    public string? DeviceLocator { get; init; }
    public string? BankLabel { get; init; }
    public string? Manufacturer { get; init; }
    public string? PartNumber { get; init; }
    public string? SerialNumber { get; init; }
    public ulong? CapacityBytes { get; init; }
    public uint? ConfiguredClockSpeedMhz { get; init; }
    public uint? SpeedMhz { get; init; }
    public string? MemoryTypeLabel { get; init; }
    public uint? ConfiguredVoltageMv { get; init; }
    public uint? MinVoltageMv { get; init; }
    public uint? MaxVoltageMv { get; init; }
    public string? FormFactorLabel { get; init; }
    public bool IsEmptySlot { get; init; }
}

public sealed record PcieSlotInfo
{
    public string? SlotDesignation { get; init; }
    public string? SlotType { get; init; }
    public string? DataBusWidth { get; init; }
    public string? CurrentUsage { get; init; }
    public string? SlotLength { get; init; }
    public string? BusAddress { get; init; }
    public string ReliabilityNote { get; init; } = "Firmware SMBIOS Type 9 (vendor tables may be incomplete or inaccurate)";
}

public sealed record BasicSystemSnapshotDto
{
    public string? ComputerName { get; init; }
    public string? OsCaption { get; init; }
    public string? OsVersion { get; init; }
    public string? OsBuildNumber { get; init; }
    public string? OsArchitecture { get; init; }
    public string? LastBootUpTimeRaw { get; init; }
    public string? UptimeText { get; init; }
    public string? CpuName { get; init; }
    public string? CpuManufacturer { get; init; }
    public string? CpuArchitecture { get; init; }
    public string? CpuSocket { get; init; }
    public int? CpuCores { get; init; }
    public int? CpuLogicalProcessors { get; init; }
    public uint? CpuMaxClockMhz { get; init; }
    public ulong? TotalPhysicalMemoryBytes { get; init; }
    public ulong? AvailablePhysicalMemoryBytes { get; init; }
    public int? MemorySlotCount { get; init; }
    public ImmutableArray<MemoryDimmInfo> MemoryModules { get; init; } = ImmutableArray<MemoryDimmInfo>.Empty;
    public ImmutableArray<MemoryDimmInfo> EmptyMemorySlots { get; init; } = ImmutableArray<MemoryDimmInfo>.Empty;
    public ImmutableArray<PcieSlotInfo> ExpansionSlots { get; init; } = ImmutableArray<PcieSlotInfo>.Empty;
    public string? SystemManufacturer { get; init; }
    public string? SystemModel { get; init; }
    public string? BaseboardManufacturer { get; init; }
    public string? BaseboardProduct { get; init; }
    public string? BaseboardVersion { get; init; }
    public string? BaseboardSerialNumber { get; init; }
    public string? BiosManufacturer { get; init; }
    public string? BiosVersion { get; init; }
    public string? BiosReleaseDateRaw { get; init; }
    public string? BiosSerialNumber { get; init; }
    public string? FirmwareType { get; init; }
    public string? ChipsetSummary { get; init; }
    public string? BluetoothSummary { get; init; }
    public ImmutableDictionary<string, CollectionItemStatus> FieldStatuses { get; init; } = ImmutableDictionary<string, CollectionItemStatus>.Empty;
}

public sealed record ScanStageTimings(
    long? StartupMs,
    long? ElevationMs,
    long? CollectionMs,
    long? SaveMs);

public static class ScanTierContext
{
    public static readonly AsyncLocal<ScanMode?> CurrentTier = new();
}

public sealed record DiagnosticScanSnapshot
{
    public required Guid ScanId { get; init; }
    public required ScanMode ScanMode { get; init; }
    public required string ComputerName { get; init; }
    public required string SoftwareVersion { get; init; }
    public required DateTimeOffset StartedAtLocal { get; init; }
    public required DateTimeOffset EndedAtLocal { get; init; }
    public long DurationMs => Math.Max(0L, (long)(EndedAtLocal - StartedAtLocal).TotalMilliseconds);
    public required string TimeZoneId { get; init; }
    public required TimeSpan UtcOffset { get; init; }
    public required DateTimeOffset StartedAtUtc { get; init; }
    public required DateTimeOffset EndedAtUtc { get; init; }
    public required ExecutionPrivilegeLevel Privilege { get; init; }
    public ElevationAttemptSummary? ElevationSummary { get; init; }
    public required string PortableRoot { get; init; }
    public ImmutableArray<ModuleExecutionResult> ModuleResults { get; init; } = ImmutableArray<ModuleExecutionResult>.Empty;
    public ObjectIdRegistry? ObjectIds { get; init; }
    public ScanStageTimings? StageTimings { get; init; }
    public string? CriticalPathModuleId { get; init; }
    public long? CriticalPathDurationMs { get; init; }
    public string? TierName { get; init; }
}

public sealed record PortablePathInfo
{
    public required string PortableRoot { get; init; }
    public required string ReportsDirectory { get; init; }
    public required string SourceDescription { get; init; }
}

public sealed record ReportSaveResult
{
    public required bool Succeeded { get; init; }
    public required bool UsedFallbackLocation { get; init; }
    public string? SavedFilePath { get; init; }
    public string? FailureReason { get; init; }
    public int? NativeErrorCode { get; init; }
    public bool RenamedDueToCollision { get; init; }
    public bool ConflictDetected { get; init; }
    public string? OriginalRequestedFileName { get; init; }
}

public sealed record ScanProgressUpdate(
    string ModuleId,
    string DisplayName,
    int CompletedCount,
    int TotalCount,
    string StatusText);
