using System.Collections.Immutable;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Events;

public sealed class TargetedEventsCollector : IDiagnosticCollectorModule
{
    private readonly IEventLogQueryClient _client;

    public TargetedEventsCollector(IEventLogQueryClient client) => _client = client;

    public string ModuleId => "system_events";
    public int ChapterNumber => 14;
    public string DisplayNameZh => "定向错误与事件记录";
    public string DisplayNameEn => "Relevant Errors & Event Records";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var res = await _client.QueryTargetedTopicsAsync(lookbackDays: 7, maxPerTopic: 25, privilege, cancellationToken).ConfigureAwait(false);
        var ended = DateTimeOffset.UtcNow;
        var totalEvents = res.Snapshot.Topics.Sum(t => t.ReturnedCount);

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = res.Status,
            DataSource = "Win32:wevtapi.dll(EvtQuery)",
            StartedAtUtc = started,
            EndedAtUtc = ended,
            Privilege = privilege,
            ExecutionState = res.ExecutionState,
            ParsedData = res.Snapshot,
            MatchedCount = totalEvents,
            Errors = res.Errors,
            Notes = ImmutableArray.Create("NOTE:TARGETED_7_TOPICS_ONLY_NO_FULL_EVENTLOG_DUMP", "NOTE:NO_CAUSALITY_INFERENCE_FROM_TIMESTAMPS"),
            EvidenceSources = ImmutableArray.Create(new EvidenceSourceRecord
            {
                ApiName = "wevtapi.dll:EvtQuery/EvtNext/EvtRender",
                QueryTarget = "7 targeted diagnostic topics (7-day window, max 25/topic)",
                PrivilegeUsed = privilege,
                StartedAtUtc = started,
                DurationMs = (long)(ended - started).TotalMilliseconds,
                RecordCount = totalEvents
            })
        };
    }
}
