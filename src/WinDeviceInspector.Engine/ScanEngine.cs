using System.Collections.Immutable;
using System.Diagnostics;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Engine;

public sealed class ScanEngine : IScanEngine
{
    private static readonly TimeSpan CancellationGraceWindow = TimeSpan.FromMilliseconds(50);

    private static readonly (string ModuleId, int Chapter, string Zh, string En)[] PlannedFutureModules =
    [
        ("gpu_info", 3, "显卡信息（Stage E 计划实现）", "GPU Information (Planned Stage E)"),
        ("pnp_devices_drivers", 6, "设备与驱动（Stage E 计划实现）", "Devices & Drivers (Planned Stage E)"),
        ("storage_disks", 7, "存储与磁盘管理（Stage F 计划实现）", "Storage & Disk Management (Planned Stage F)"),
        ("display_audio", 8, "显示器与音频（Stage E 计划实现）", "Display & Audio (Planned Stage E)"),
        ("network_diag", 9, "网络配置（Stage F P0 计划实现）", "Network Configuration (Planned Stage F P0)"),
        ("windows_settings", 10, "Windows 系统设置（Stage G 计划实现）", "Windows Configuration (Planned Stage G)"),
        ("power_management", 11, "电源管理（Stage G 计划实现）", "Power Management (Planned Stage G)"),
        ("windows_security", 12, "Windows 安全（Stage G 计划实现）", "Windows Security (Planned Stage G)"),
        ("system_events", 13, "系统错误与事件记录（Stage G 计划实现）", "System Errors & Event Records (Planned Stage G)")
    ];

    private readonly IScanConfirmationGate _confirmationGate;
    private readonly IReadOnlyList<IDiagnosticCollectorModule> _collectors;

    public ScanEngine(
        IScanConfirmationGate confirmationGate,
        IEnumerable<IDiagnosticCollectorModule> collectors)
    {
        _confirmationGate = confirmationGate;
        _collectors = collectors.ToArray();
    }

    public async Task<ScanRunOutcome> ExecuteAsync(
        ScanMode mode,
        IReadOnlySet<string>? selectedModuleIds,
        ExecutionPrivilegeLevel privilege,
        string portableRoot,
        string softwareVersion,
        IProgress<ScanProgressUpdate>? progress,
        CancellationToken cancellationToken)
    {
        var confirmed = await _confirmationGate.ConfirmScanAsync(mode, privilege, cancellationToken).ConfigureAwait(false);
        if (!confirmed)
            return new ScanRunOutcome(CancelledByUser: true, Snapshot: null);

        var startedLocal = DateTimeOffset.Now;
        var startedUtc = startedLocal.ToUniversalTime();
        var results = new List<ModuleExecutionResult>();
        int completed = 0;
        int total = _collectors.Count;

        foreach (var collector in _collectors)
        {
            if (mode == ScanMode.Targeted && selectedModuleIds is not null && !selectedModuleIds.Contains(collector.ModuleId))
            {
                var nowUtc = DateTimeOffset.UtcNow;
                results.Add(new ModuleExecutionResult
                {
                    ModuleId = collector.ModuleId,
                    ChapterNumber = collector.ChapterNumber,
                    DisplayNameZh = collector.DisplayNameZh,
                    DisplayNameEn = collector.DisplayNameEn,
                    Status = CollectionItemStatus.NotExecuted,
                    DataSource = "ScanEngine",
                    StartedAtUtc = nowUtc,
                    EndedAtUtc = nowUtc,
                    Privilege = privilege,
                    ExecutionState = "SkippedByTargetedFilter",
                    Notes = ImmutableArray.Create("Targeted scan: module not selected.")
                });
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ScanProgressUpdate(collector.ModuleId, collector.DisplayNameZh, completed, total, "Collecting"));

            var modStart = DateTimeOffset.UtcNow;
            var sw = Stopwatch.StartNew();
            using var timeoutCts = new CancellationTokenSource(collector.DefaultTimeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            // Isolate each collector execution on a dedicated LongRunning background task so
            // synchronous/blocking native or WMI calls NEVER occupy the WPF UI thread and
            // NEVER defeat ScanEngine timeout/cancellation semantics.
            var moduleTask = Task.Factory.StartNew(
                () => collector.CollectAsync(privilege, linkedCts.Token),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default).Unwrap();

            try
            {
                var res = await moduleTask.WaitAsync(linkedCts.Token).ConfigureAwait(false);
                sw.Stop();
                results.Add(res.ExecutionState is null ? res with { ExecutionState = "Completed" } : res);
            }
            catch (ScanOperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException ex) when (cancellationToken.IsCancellationRequested)
            {
                await Task.WhenAny(moduleTask, Task.Delay(CancellationGraceWindow)).ConfigureAwait(false);
                sw.Stop();
                var innerDetached = await FindInnerDetachedExceptionAsync(ex, moduleTask).ConfigureAwait(false);
                var stillRunning = innerDetached is not null || !moduleTask.IsCompleted;
                if (!moduleTask.IsCompleted)
                {
                    ObserveDetachedFaults(moduleTask);
                }

                var actualState = stillRunning
                    ? "DetachedBackgroundWorkerStillRunning"
                    : "CooperativelyCancelled";
                var innerDetail = innerDetached is not null ? $" Inner: {innerDetached.Message}" : string.Empty;
                var cancelMsg = stillRunning
                    ? $"User cancelled scan while module '{collector.ModuleId}' was running ({sw.ElapsedMilliseconds} ms elapsed), but the isolated background worker did not respond to cancellation and remains detached/running (not falsely marked as stopped).{innerDetail}"
                    : $"User cancelled scan during module '{collector.ModuleId}' after {sw.ElapsedMilliseconds} ms; worker stopped cooperatively.";

                throw new ScanOperationCanceledException(
                    cancelMsg,
                    collector.ModuleId,
                    stillRunning,
                    actualState,
                    sw.ElapsedMilliseconds,
                    cancellationToken);
            }
            catch (OperationCanceledException ex)
            {
                await Task.WhenAny(moduleTask, Task.Delay(CancellationGraceWindow)).ConfigureAwait(false);
                sw.Stop();
                var innerDetached = await FindInnerDetachedExceptionAsync(ex, moduleTask).ConfigureAwait(false);
                var stillRunning = innerDetached is not null || !moduleTask.IsCompleted;
                if (!moduleTask.IsCompleted)
                {
                    ObserveDetachedFaults(moduleTask);
                }

                var actualState = stillRunning
                    ? "DetachedBackgroundWorkerStillRunning"
                    : "CooperativelyStoppedAfterTimeout";
                var innerDetail = innerDetached is not null ? $" Inner: {innerDetached.Message}" : string.Empty;
                var rawTimeoutMessage = stillRunning
                    ? $"Module '{collector.ModuleId}' exceeded timeout of {collector.DefaultTimeout.TotalSeconds:F2}s (elapsed {sw.ElapsedMilliseconds} ms). Isolated background worker did not respond to cancellation and remains detached/running in background; not falsely marked as cancelled.{innerDetail}"
                    : $"Module '{collector.ModuleId}' exceeded timeout of {collector.DefaultTimeout.TotalSeconds:F2}s (elapsed {sw.ElapsedMilliseconds} ms) and stopped cooperatively.{innerDetail}";

                results.Add(new ModuleExecutionResult
                {
                    ModuleId = collector.ModuleId,
                    ChapterNumber = collector.ChapterNumber,
                    DisplayNameZh = collector.DisplayNameZh,
                    DisplayNameEn = collector.DisplayNameEn,
                    Status = CollectionItemStatus.Failed,
                    DataSource = "ScanEngine:Timeout",
                    StartedAtUtc = modStart,
                    EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = privilege,
                    ExecutionState = actualState,
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = collector.ModuleId,
                        ErrorCode = stillRunning ? "MODULE_TIMEOUT_DETACHED" : "MODULE_TIMEOUT",
                        RawErrorMessage = rawTimeoutMessage,
                        ExceptionType = nameof(TimeoutException)
                    }),
                    Notes = ImmutableArray.Create($"ExecutionState={actualState}; ElapsedMs={sw.ElapsedMilliseconds}")
                });
            }
            catch (Exception ex)
            {
                sw.Stop();
                var mapped = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
                results.Add(new ModuleExecutionResult
                {
                    ModuleId = collector.ModuleId,
                    ChapterNumber = collector.ChapterNumber,
                    DisplayNameZh = collector.DisplayNameZh,
                    DisplayNameEn = collector.DisplayNameEn,
                    Status = mapped,
                    DataSource = collector.ModuleId,
                    StartedAtUtc = modStart,
                    EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = privilege,
                    ExecutionState = "Faulted",
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = collector.ModuleId,
                        ErrorCode = "UNHANDLED_MODULE_EXCEPTION",
                        RawErrorMessage = ex.Message,
                        ExceptionType = ex.GetType().FullName,
                        HResult = ex.HResult,
                        StackTrace = ex.StackTrace
                    })
                });
            }

            completed++;
            progress?.Report(new ScanProgressUpdate(collector.ModuleId, collector.DisplayNameZh, completed, total, "Done"));
        }

        // Unimplemented Stage E-G chapters MUST explicitly be marked NotExecuted (never Success!)
        var executedChapters = results.Select(r => r.ChapterNumber).ToHashSet();
        var stamp = DateTimeOffset.UtcNow;
        foreach (var (mid, ch, zh, en) in PlannedFutureModules)
        {
            if (executedChapters.Contains(ch)) continue;
            results.Add(new ModuleExecutionResult
            {
                ModuleId = mid,
                ChapterNumber = ch,
                DisplayNameZh = zh,
                DisplayNameEn = en,
                Status = CollectionItemStatus.NotExecuted,
                DataSource = "NotImplementedInStageD",
                StartedAtUtc = stamp,
                EndedAtUtc = stamp,
                Privilege = privilege,
                ExecutionState = "NotImplementedInStageD",
                Notes = ImmutableArray.Create("Stage D MVP scope: collector not implemented yet; explicitly marked NotExecuted.")
            });
        }

        var endedLocal = DateTimeOffset.Now;
        var basicDto = results.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var hostName = !string.IsNullOrWhiteSpace(basicDto?.ComputerName) ? basicDto.ComputerName : Environment.MachineName;

        var snapshot = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = mode,
            ComputerName = hostName,
            SoftwareVersion = softwareVersion,
            StartedAtLocal = startedLocal,
            EndedAtLocal = endedLocal,
            TimeZoneId = TimeZoneInfo.Local.Id,
            UtcOffset = startedLocal.Offset,
            StartedAtUtc = startedUtc,
            EndedAtUtc = endedLocal.ToUniversalTime(),
            Privilege = privilege,
            PortableRoot = portableRoot,
            ModuleResults = results.ToImmutableArray()
        };

        return new ScanRunOutcome(CancelledByUser: false, Snapshot: snapshot);
    }

    private static async Task<ScanOperationCanceledException?> FindInnerDetachedExceptionAsync(Exception caughtEx, Task moduleTask)
    {
        if (caughtEx is ScanOperationCanceledException direct && direct.UnderlyingWorkerStillRunning)
            return direct;
        if (caughtEx.InnerException is ScanOperationCanceledException nested && nested.UnderlyingWorkerStillRunning)
            return nested;

        // In .NET TPL, an async method throwing any OperationCanceledException subclass transitions
        // the Task to TaskStatus.Canceled (IsCanceled=true, IsFaulted=false, Exception=null).
        // Awaiting the already-completed task is required to unwrap the stored ScanOperationCanceledException.
        if (moduleTask.IsCompleted)
        {
            try
            {
                await moduleTask.ConfigureAwait(false);
            }
            catch (ScanOperationCanceledException soc) when (soc.UnderlyingWorkerStillRunning)
            {
                return soc;
            }
            catch
            {
                // Observed cooperative cancellation or non-detached exception.
            }
        }

        return null;
    }

    private static void ObserveDetachedFaults(Task task)
    {
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
