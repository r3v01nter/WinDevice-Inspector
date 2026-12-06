namespace WinDeviceInspector.Core.Models;

/// <summary>
/// 需求总纲第 6 节规定的严格八态采集状态枚举（不包含第九态）：
/// NotRun 统一承载 NotRun/Skipped 语义，并通过 ModuleExecutionResult.NotRunReason 区分具体原因。
/// </summary>
public enum CollectionItemStatus
{
    Success = 0,
    Partial = 1,
    PermissionDenied = 2,
    Unsupported = 3,
    Unavailable = 4,
    Failed = 5,
    NotFound = 6,
    NotRun = 7
}

public enum NotRunReason
{
    None = 0,
    SkippedByTargetedFilter = 1,
    NotImplementedInCurrentVersion = 2,
    CancelledBeforeStart = 3,
    DependencyNotRun = 4
}

public enum ExecutionPrivilegeLevel
{
    StandardUser = 0,
    Administrator = 1
}

public enum ScanMode
{
    Full = 0,
    Targeted = 1
}

public enum ReportLanguage
{
    /// <summary>首版主格式：中英文并列（固定 15 章）。</summary>
    BilingualZhEn = 0,
    ZhCn = 1,
    EnUs = 2
}

public sealed record ElevationAttemptSummary
{
    public required string StatusName { get; init; }
    public required bool IsElevated { get; init; }
    public bool UacDeclined { get; init; }
    public int? NativeErrorCode { get; init; }
    public int? HResult { get; init; }
    public string? ErrorMessage { get; init; }

    public static ElevationAttemptSummary Unknown(ExecutionPrivilegeLevel privilege) => new()
    {
        StatusName = privilege == ExecutionPrivilegeLevel.Administrator ? "AlreadyElevated" : "StandardUserUnverifiedElevation",
        IsElevated = privilege == ExecutionPrivilegeLevel.Administrator,
        UacDeclined = false
    };
}

public sealed record CollectionErrorDetail
{
    public required string DataSource { get; init; }
    public required string ErrorCode { get; init; }
    public required string RawErrorMessage { get; init; }
    public string? ExceptionType { get; init; }
    public int? HResult { get; init; }
    public int? NativeErrorCode { get; init; }
    public string? StackTrace { get; init; }
    public string ErrorStage { get; init; } = "Collect";
}
