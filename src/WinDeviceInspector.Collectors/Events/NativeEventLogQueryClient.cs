using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Events;

public sealed record EventLogQueryOutcome(
    CollectionItemStatus Status,
    TargetedEventsSnapshotDto Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    string ExecutionState = "Completed");

public interface IEventLogQueryClient
{
    Task<EventLogQueryOutcome> QueryTargetedTopicsAsync(int lookbackDays, int maxPerTopic, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

/// <summary>
/// 纯 Win32 wevtapi.dll 定向只读事件日志查询客户端（零额外 NuGet 依赖，仅查需求限定的 7 类近期事件，绝不导全量日志）。
/// </summary>
public sealed class NativeEventLogQueryClient : IEventLogQueryClient
{
    private const uint EvtQueryChannelPath = 0x1;
    private const uint EvtQueryReverseDirection = 0x200;
    private const uint EvtRenderEventXml = 1;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorNoMoreItems = 259;

    public static readonly (string Key, string Zh, string En, string Channel, string FilterExpr)[] OfficialSevenTopics =
    [
        ("disk_storage", "磁盘与存储错误", "Disk & Storage Errors", "System",
         "*[System[(Level=1 or Level=2 or Level=3) and (Provider[@Name='disk' or @Name='ntfs' or @Name='storahci' or @Name='stornvme' or @Name='volmgr' or @Name='partmgr']) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("pnp_driver", "PnP 设备与驱动加载", "PnP Devices & Driver Loading", "System",
         "*[System[(Level=1 or Level=2 or Level=3) and (Provider[@Name='Microsoft-Windows-Kernel-PnP' or @Name='Service Control Manager' or @Name='DriverFrameworks-UserMode']) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("network_adapter", "网络适配器事件", "Network Adapter Events", "System",
         "*[System[(Level=1 or Level=2 or Level=3) and (Provider[@Name='Microsoft-Windows-NDIS' or @Name='Tcpip' or @Name='Dhcp' or @Name='DNS Client Events']) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("vpn_failures", "VPN 近期连接失败", "Recent VPN Connection Failures", "Application",
         "*[System[(Level=1 or Level=2 or Level=3) and (Provider[@Name='RasClient']) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("boot_bugcheck_whea", "启动/意外关机/BugCheck/WHEA", "Boot, Unexpected Shutdown, BugCheck & WHEA", "System",
         "*[System[(Provider[@Name='Microsoft-Windows-Kernel-Power' or @Name='Microsoft-Windows-WER-SystemErrorReporting' or @Name='BugCheck' or @Name='Microsoft-Windows-WHEA-Logger']) and (EventID=41 or EventID=1001 or EventID=17 or EventID=18 or EventID=19 or EventID=20 or EventID=6008) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("defender_firewall", "Defender 与防火墙重要错误", "Defender & Firewall Errors", "Microsoft-Windows-Windows Defender/Operational",
         "*[System[(Level=1 or Level=2 or Level=3) and TimeCreated[timediff(@SystemTime) <= {MS}]]]"),
        ("windows_update", "Windows Update 安装与失败", "Windows Update Install & Failures", "System",
         "*[System[(Provider[@Name='Microsoft-Windows-WindowsUpdateClient']) and (Level=1 or Level=2 or Level=3 or EventID=20) and TimeCreated[timediff(@SystemTime) <= {MS}]]]")
    ];

    public Task<EventLogQueryOutcome> QueryTargetedTopicsAsync(int lookbackDays, int maxPerTopic, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return Task.Run(() => QueryAllCore(lookbackDays, maxPerTopic, cancellationToken), cancellationToken);
    }

    private static EventLogQueryOutcome QueryAllCore(int lookbackDays, int maxPerTopic, CancellationToken ct)
    {
        var ms = (long)Math.Clamp(lookbackDays, 1, 30) * 86_400_000L;
        var limit = Math.Clamp(maxPerTopic, 1, 50);
        var topics = new List<EventTopicQueryResult>();
        var errors = new List<CollectionErrorDetail>();
        int okTopics = 0, deniedTopics = 0;

        foreach (var (key, zh, en, channel, template) in OfficialSevenTopics)
        {
            ct.ThrowIfCancellationRequested();
            var xpath = template.Replace("{MS}", ms.ToString());
            var qHandle = EvtQuery(IntPtr.Zero, channel, xpath, EvtQueryChannelPath | EvtQueryReverseDirection);
            if (qHandle == IntPtr.Zero)
            {
                var err = Marshal.GetLastWin32Error();
                var st = NativeErrorClassifier.ClassifyWin32Code(err);
                if (st == CollectionItemStatus.PermissionDenied) deniedTopics++;
                var note = st switch
                {
                    CollectionItemStatus.PermissionDenied => $"Access denied querying channel '{channel}' (Win32={err}).",
                    CollectionItemStatus.NotFound => $"Channel '{channel}' unavailable or not found (Win32={err}).",
                    _ => $"EvtQuery failed on '{channel}' (Win32={err})."
                };
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"EventLog:{channel}",
                    ErrorCode = $"WIN32_{err}",
                    RawErrorMessage = note,
                    NativeErrorCode = err
                });
                topics.Add(new EventTopicQueryResult
                {
                    TopicKey = key, TopicNameZh = zh, TopicNameEn = en,
                    Channel = channel, XPathQuery = xpath, QueryStatus = st,
                    StatusNote = note, ReturnedCount = 0, MaxLimit = limit
                });
                continue;
            }

            try
            {
                var records = new List<DiagnosticEventRecord>();
                int renderFailures = 0;
                var batch = new IntPtr[Math.Min(limit, 16)];
                while (records.Count + renderFailures < limit)
                {
                    ct.ThrowIfCancellationRequested();
                    int toFetch = Math.Min(batch.Length, limit - (records.Count + renderFailures));
                    if (!EvtNext(qHandle, toFetch, batch, 2000, 0, out int returned))
                    {
                        var err = Marshal.GetLastWin32Error();
                        if (err != ErrorNoMoreItems)
                        {
                            errors.Add(new CollectionErrorDetail
                            {
                                DataSource = $"EventLog:{channel}",
                                ErrorCode = $"WIN32_{err}",
                                RawErrorMessage = $"EvtNext stopped on '{channel}' (Win32={err}).",
                                NativeErrorCode = err
                            });
                        }
                        break;
                    }
                    if (returned <= 0) break;

                    for (int i = 0; i < returned; i++)
                    {
                        try
                        {
                            var xml = RenderEventXml(batch[i]);
                            if (!string.IsNullOrWhiteSpace(xml))
                                records.Add(ParseXmlRecord(key, channel, xml));
                            else
                                renderFailures++;
                        }
                        finally
                        {
                            if (batch[i] != IntPtr.Zero) EvtClose(batch[i]);
                        }
                    }
                }

                if (renderFailures > 0)
                {
                    errors.Add(new CollectionErrorDetail
                    {
                        DataSource = $"EventLog:{channel}",
                        ErrorCode = "WIN32_EVT_RENDER_FAILED",
                        RawErrorMessage = $"Failed to render XML for {renderFailures} event(s) on '{channel}' (topic={key})."
                    });
                }

                okTopics++;
                var tStatus = renderFailures > 0
                    ? CollectionItemStatus.Partial
                    : (records.Count == 0 ? CollectionItemStatus.NotFound : CollectionItemStatus.Success);
                var noteParts = new List<string>
                {
                    records.Count == 0
                        ? "Zero matching events rendered in lookback window."
                        : $"Returned {records.Count} recent events (cap={limit})."
                };
                if (renderFailures > 0)
                    noteParts.Add($"RenderFailures={renderFailures} (incomplete event XML).");
                if (string.Equals(key, "defender_firewall", StringComparison.Ordinal))
                    noteParts.Add("Scope: Windows Defender Operational channel only; Windows Firewall channel is not queried separately.");
                topics.Add(new EventTopicQueryResult
                {
                    TopicKey = key, TopicNameZh = zh, TopicNameEn = en,
                    Channel = channel, XPathQuery = xpath, QueryStatus = tStatus,
                    StatusNote = string.Join(" ", noteParts),
                    ReturnedCount = records.Count, MaxLimit = limit,
                    Events = records.ToImmutableArray()
                });
            }
            finally
            {
                EvtClose(qHandle);
            }
        }

        var overall = okTopics == OfficialSevenTopics.Length
            ? CollectionItemStatus.Success
            : (okTopics > 0 ? CollectionItemStatus.Partial : (deniedTopics > 0 ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed));

        var mdOutcome = CrashAndDumpProbe.QueryMinidumps(ct: ct);
        var werOutcome = CrashAndDumpProbe.QueryWerCrashes(ct: ct);
        errors.AddRange(mdOutcome.Errors);
        errors.AddRange(werOutcome.Errors);
        if (errors.Count > 0 && overall == CollectionItemStatus.Success)
            overall = CollectionItemStatus.Partial;

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(mdOutcome.Note)) notes.Add(mdOutcome.Note);
        if (!string.IsNullOrWhiteSpace(werOutcome.Note)) notes.Add(werOutcome.Note);

        return new EventLogQueryOutcome(
            overall,
            new TargetedEventsSnapshotDto
            {
                LookbackDays = lookbackDays,
                MaxPerTopic = limit,
                Topics = topics.ToImmutableArray(),
                Minidumps = mdOutcome.Items,
                WerCrashes = werOutcome.Items,
                MinidumpQueryStatus = mdOutcome.Status,
                WerQueryStatus = werOutcome.Status,
                CrashProbeNote = notes.Count > 0 ? string.Join(" | ", notes) : null
            },
            errors.ToImmutableArray());
    }

    private static string? RenderEventXml(IntPtr evtHandle)
    {
        EvtRender(IntPtr.Zero, evtHandle, EvtRenderEventXml, 0, IntPtr.Zero, out int bufUsed, out _);
        if (Marshal.GetLastWin32Error() != ErrorInsufficientBuffer || bufUsed <= 0 || bufUsed > 262144)
            return null;
        var ptr = Marshal.AllocHGlobal(bufUsed);
        try
        {
            if (!EvtRender(IntPtr.Zero, evtHandle, EvtRenderEventXml, bufUsed, ptr, out _, out _))
                return null;
            return Marshal.PtrToStringUni(ptr);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
    }

    private static DiagnosticEventRecord ParseXmlRecord(string topicKey, string channel, string xml)
    {
        try
        {
            var doc = XDocument.Parse(xml);
            XNamespace ns = doc.Root?.GetDefaultNamespace() ?? XNamespace.None;
            var sys = doc.Root?.Element(ns + "System");
            var provider = sys?.Element(ns + "Provider")?.Attribute("Name")?.Value;
            int? eventId = int.TryParse(sys?.Element(ns + "EventID")?.Value, out var eid) ? eid : null;
            long? recId = long.TryParse(sys?.Element(ns + "EventRecordID")?.Value, out var rid) ? rid : null;
            var lvlRaw = sys?.Element(ns + "Level")?.Value;
            var lvl = lvlRaw switch { "1" => "Critical", "2" => "Error", "3" => "Warning", "4" => "Information", _ => lvlRaw };
            DateTimeOffset? ts = DateTimeOffset.TryParse(sys?.Element(ns + "TimeCreated")?.Attribute("SystemTime")?.Value, out var dt) ? dt.ToUniversalTime() : null;
            var dataNodes = doc.Root?.Element(ns + "EventData")?.Elements(ns + "Data")
                .Select(d => d.Attribute("Name")?.Value is { Length: > 0 } n ? $"{n}={d.Value}" : d.Value)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToArray();
            var msg = dataNodes is { Length: > 0 } ? string.Join("; ", dataNodes) : xml[..Math.Min(xml.Length, 400)];

            return new DiagnosticEventRecord
            {
                TopicKey = topicKey, Channel = channel, ProviderName = provider,
                EventId = eventId, LevelName = lvl, RecordId = recId,
                TimeCreatedUtc = ts, MessageRaw = msg
            };
        }
        catch
        {
            return new DiagnosticEventRecord
            {
                TopicKey = topicKey, Channel = channel, MessageRaw = xml[..Math.Min(xml.Length, 400)]
            };
        }
    }

    [DllImport("wevtapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr EvtQuery(IntPtr session, string path, string query, uint flags);

    [DllImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtNext(IntPtr resultSet, int eventArraySize, [Out] IntPtr[] eventArray, int timeout, uint flags, out int returned);

    [DllImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtRender(IntPtr context, IntPtr fragment, uint flags, int bufferSize, IntPtr buffer, out int bufferUsed, out int propertyCount);

    [DllImport("wevtapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EvtClose(IntPtr handle);
}
