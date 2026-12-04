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

public sealed record ModuleExecutionResult
{
    public required string ModuleId { get; init; }
    public required int ChapterNumber { get; init; }
    public required string DisplayNameZh { get; init; }
    public required string DisplayNameEn { get; init; }
    public required CollectionItemStatus Status { get; init; }
    public required string DataSource { get; init; }
    public required DateTimeOffset StartedAtUtc { get; init; }
    public required DateTimeOffset EndedAtUtc { get; init; }
    public long DurationMs => Math.Max(0L, (long)(EndedAtUtc - StartedAtUtc).TotalMilliseconds);
    public required ExecutionPrivilegeLevel Privilege { get; init; }
    public string? ExecutionState { get; init; }
    public object? ParsedData { get; init; }
    public RawEvidencePayload RawPayload { get; init; } = new();
    public ImmutableArray<CollectionErrorDetail> Errors { get; init; } = ImmutableArray<CollectionErrorDetail>.Empty;
    public ImmutableArray<string> Notes { get; init; } = ImmutableArray<string>.Empty;
    public int? MatchedCount { get; init; }
}

public sealed record BasicSystemSnapshotDto
{
    public string? ComputerName { get; init; }
    public string? OsCaption { get; init; }
    public string? OsVersion { get; init; }
    public string? OsBuildNumber { get; init; }
    public string? OsArchitecture { get; init; }
    public string? CpuName { get; init; }
    public int? CpuCores { get; init; }
    public int? CpuLogicalProcessors { get; init; }
    public uint? CpuMaxClockMhz { get; init; }
    public ulong? TotalPhysicalMemoryBytes { get; init; }
    public string? BaseboardManufacturer { get; init; }
    public string? BaseboardProduct { get; init; }
    public string? BiosManufacturer { get; init; }
    public string? BiosVersion { get; init; }
    public string? BiosReleaseDateRaw { get; init; }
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
    public required string PortableRoot { get; init; }
    public ImmutableArray<ModuleExecutionResult> ModuleResults { get; init; } = ImmutableArray<ModuleExecutionResult>.Empty;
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
