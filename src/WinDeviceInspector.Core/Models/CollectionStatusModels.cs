namespace WinDeviceInspector.Core.Models;

/// <summary>
/// 需求总纲第 6 节规定的严格八态采集状态枚举（不包含第九态）：
/// NotRun 统一承载 NotRun/Skipped 语义，并通过 ModuleExecutionResult.NotRunReason 区分具体原因。
/// 枚举 0 值固定为 NotRun（避免默认初始化伪装为 Success）；快照持久化使用 JsonStringEnumConverter（按名称序列化），向后兼容。
/// </summary>
public enum CollectionItemStatus
{
    NotRun = 0,
    Success = 1,
    Partial = 2,
    PermissionDenied = 3,
    Unsupported = 4,
    Unavailable = 5,
    Failed = 6,
    NotFound = 7
}

public enum NotRunReason
{
    None = 0,
    SkippedByTargetedFilter = 1,
    NotImplementedInCurrentVersion = 2,
    CancelledBeforeStart = 3,
    DependencyNotRun = 4,
    SkippedByScanTier = 5
}

public enum ExecutionPrivilegeLevel
{
    StandardUser = 0,
    Administrator = 1
}

public enum ScanMode
{
    Full = 0,
    Targeted = 1,
    Fast = 2,
    Deep = 3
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
