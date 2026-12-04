using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Display;

/// <summary>
/// E03 显示器与显示连接信息采集器。
/// 严格分离当前活动显示模式与 EDID 硬件信息；EDID 缺失不自动认定为故障。
/// </summary>
public sealed class DisplayInfoCollector : IDiagnosticCollectorModule
{
    private readonly IDisplayQueryClient _displayClient;

    public DisplayInfoCollector(IDisplayQueryClient displayClient)
    {
        _displayClient = displayClient;
    }

    public string ModuleId => "display_info";
    public int ChapterNumber => 8;
    public string DisplayNameZh => "E03 显示器与显示连接";
    public string DisplayNameEn => "E03 Displays & Display Connections";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;

        var outcome = await _displayClient.QueryDisplaysAsync(DefaultTimeout, cancellationToken).ConfigureAwait(false);
        var dto = new DisplaySnapshotDto
        {
            Displays = outcome.Displays,
            ConnectedCount = outcome.Displays.Count(d => d.IsConnected == true),
            VirtualDisplayCount = outcome.Displays.Count(d => d.IsVirtualDisplay)
        };

        var status = !outcome.Succeeded
            ? CollectionItemStatus.Failed
            : outcome.Displays.Length == 0
                ? CollectionItemStatus.NotFound
                : outcome.PartialData
                    ? CollectionItemStatus.PartialSuccess
                    : CollectionItemStatus.Success;

        var execState = outcome.BackgroundWorkerStillRunning
            ? (status == CollectionItemStatus.Failed ? "DetachedBackgroundWorkerStillRunning" : "CompletedWithDetachedCimWorker")
            : outcome.AnyTimedOut
                ? (status == CollectionItemStatus.Failed ? "TimedOut" : "CompletedWithTimeout")
                : (status == CollectionItemStatus.Failed ? "Faulted" : "Completed");

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = @"User32 (EnumDisplayDevicesW, EnumDisplaySettingsExW) + root\wmi (WmiMonitorID, WmiMonitorConnectionParams)",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = execState,
            ParsedData = dto,
            Errors = outcome.Errors,
            Notes = outcome.Notes
        };
    }
}
