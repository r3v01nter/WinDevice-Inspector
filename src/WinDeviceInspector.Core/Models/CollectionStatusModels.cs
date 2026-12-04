namespace WinDeviceInspector.Core.Models;

public enum CollectionItemStatus
{
    Success = 0,
    PartialSuccess = 1,
    Failed = 2,
    AccessDenied = 3,
    Unsupported = 4,
    NotFound = 5,
    NotExecuted = 6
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
    ZhCn = 0,
    EnUs = 1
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
