using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Power;

/// <summary>
/// E06 Windows 电源配置与电池状态采集器。
/// 台式机明确无电池时记录 BatteryPresence=NotPresent 且模块为 Success；
/// 无法确认状态或查询失败时保留 Unknown 与原生错误，绝不误报正常。
/// </summary>
public sealed class PowerAndBatteryCollector : IDiagnosticCollectorModule
{
    private readonly IPowerQueryClient _powerClient;

    public PowerAndBatteryCollector(IPowerQueryClient powerClient)
    {
        _powerClient = powerClient;
    }

    public string ModuleId => "power_battery";
    public int ChapterNumber => 11;
    public string DisplayNameZh => "E06 Windows 电源配置与电池状态";
    public string DisplayNameEn => "E06 Windows Power & Battery Status";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;

        var outcome = await _powerClient.QueryPowerAndBatteryAsync(DefaultTimeout, cancellationToken).ConfigureAwait(false);
        var status = !outcome.Succeeded
            ? CollectionItemStatus.Failed
            : outcome.Errors.Length > 0
                ? CollectionItemStatus.PartialSuccess
                : CollectionItemStatus.Success;

        var execState = outcome.BackgroundWorkerStillRunning
            ? (outcome.Succeeded ? "CompletedWithDetachedCimWorker" : "DetachedBackgroundWorkerStillRunning")
            : outcome.AnyTimedOut
                ? (outcome.Succeeded ? "CompletedWithTimeout" : "TimedOut")
                : (outcome.Succeeded ? "Completed" : "Faulted");

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = @"PowerManagement API (powrprof.dll, GetSystemPowerStatus) + CIMv2 (Win32_Battery) + root\wmi (BatteryCycleCount)",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = execState,
            ParsedData = outcome.Snapshot,
            Errors = outcome.Errors,
            Notes = outcome.Notes
        };
    }
}
