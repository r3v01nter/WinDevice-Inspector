using System.Collections.Immutable;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Engine;

public sealed class ScanEngine : IScanEngine
{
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
                    Notes = ImmutableArray.Create("Targeted scan: module not selected.")
                });
                continue;
            }

            cancellationToken.ThrowIfCancellationRequested();
            progress?.Report(new ScanProgressUpdate(collector.ModuleId, collector.DisplayNameZh, completed, total, "Collecting"));

            var modStart = DateTimeOffset.UtcNow;
            using var timeoutCts = new CancellationTokenSource(collector.DefaultTimeout);
            using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

            try
            {
                var res = await collector.CollectAsync(privilege, linkedCts.Token).ConfigureAwait(false);
                results.Add(res);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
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
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = collector.ModuleId,
                        ErrorCode = "MODULE_TIMEOUT",
                        RawErrorMessage = $"Module exceeded timeout of {collector.DefaultTimeout.TotalSeconds:F1}s.",
                        ExceptionType = nameof(TimeoutException)
                    })
                });
            }
            catch (Exception ex)
            {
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
}
