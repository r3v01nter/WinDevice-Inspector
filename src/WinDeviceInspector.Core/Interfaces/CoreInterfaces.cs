using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Interfaces;

public interface IDiagnosticCollectorModule
{
    string ModuleId { get; }
    int ChapterNumber { get; }
    string DisplayNameZh { get; }
    string DisplayNameEn { get; }
    TimeSpan DefaultTimeout { get; }
    Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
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
        CancellationToken cancellationToken);
}

public sealed record ScanRunOutcome(bool CancelledByUser, DiagnosticScanSnapshot? Snapshot);

public interface ITxtReportGenerator
{
    string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language);
    byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language);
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
