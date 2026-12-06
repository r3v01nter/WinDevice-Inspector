using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Interfaces;

/// <summary>
/// 唯一统一的诊断采集器接口（在既有 IDiagnosticCollectorModule 上增量演进，绝不引入平行重复接口）。
/// </summary>
public interface IDiagnosticCollectorModule
{
    string ModuleId { get; }
    int ChapterNumber { get; }
    string DisplayNameZh { get; }
    string DisplayNameEn { get; }
    TimeSpan DefaultTimeout { get; }
    Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

public interface ISafeLogger
{
    void Log(string level, string category, string message);
}

public interface IScanConfirmationGate
{
    Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

public interface IScanEngine
{
    Task<ScanRunOutcome> ExecuteAsync(
        ScanMode mode,
        IReadOnlySet<string>? selectedModuleIds,
        ExecutionPrivilegeLevel privilege,
        string portableRoot,
        string softwareVersion,
        IProgress<ScanProgressUpdate>? progress,
        CancellationToken cancellationToken,
        ElevationAttemptSummary? elevationSummary = null);
}

public sealed record ScanRunOutcome(bool CancelledByUser, DiagnosticScanSnapshot? Snapshot);

public interface ITxtReportGenerator
{
    string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language);
    byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language);
}

public interface IReportRedactionService
{
    ReportRedactionResult CreateShareableRedactedCopy(
        byte[] rawUtf8BomCrlfBytes,
        DiagnosticScanSnapshot snapshot,
        RedactionPolicy policy);
}

public interface IPortableReportStore
{
    PortablePathInfo ResolvePortablePaths(string[] commandLineArgs, string? processPath, string? baseDirectory);
    Task<ReportSaveResult> SaveReportAsync(
        PortablePathInfo paths,
        string fileName,
        byte[] contentBytes,
        Func<string, string, Task<string?>> fallbackPathPrompt,
        CancellationToken cancellationToken);
}

public interface ILocalScanHistoryStore
{
    Task<ScanHistoryLoadResult> LoadHistoryAsync(PortablePathInfo paths, CancellationToken cancellationToken);
    Task RecordSavedReportAsync(PortablePathInfo paths, ScanHistoryEntry entry, CancellationToken cancellationToken);
    Task<bool> DeleteHistoryEntryAsync(PortablePathInfo paths, string relativeReportPath, bool deleteTxtFile, CancellationToken cancellationToken);
}
