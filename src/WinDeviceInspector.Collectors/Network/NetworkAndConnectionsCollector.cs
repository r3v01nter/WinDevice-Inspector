using System.Collections.Immutable;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Network;

public sealed class NetworkAndConnectionsCollector : IDiagnosticCollectorModule
{
    private readonly INetworkQueryClient _client;

    public NetworkAndConnectionsCollector(INetworkQueryClient client)
    {
        _client = client;
        if (client is NativeNetworkQueryClient native)
            native.SetModuleTimeoutIfNotOverridden(DefaultTimeout);
    }

    public string ModuleId => "network_diag";
    public int ChapterNumber => 10;
    public string DisplayNameZh => "网络与当前连接";
    public string DisplayNameEn => "Network & Current Connections";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var res = await _client.QueryNetworkAsync(privilege, cancellationToken).ConfigureAwait(false);
        var ended = DateTimeOffset.UtcNow;
        var count = res.Snapshot.Adapters.Length + res.Snapshot.ConnectionsAndListeners.Length;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = res.Status,
            DataSource = "IPHelper+WinHTTP+Win32_IP4RouteTable",
            StartedAtUtc = started,
            EndedAtUtc = ended,
            Privilege = privilege,
            ExecutionState = res.ExecutionState,
            ParsedData = res.Snapshot,
            MatchedCount = count,
            Errors = res.Errors,
            Notes = ImmutableArray.Create("NOTE:NETWORK_READONLY_NO_PACKET_CAPTURE_NO_EXTERNAL_SCAN"),
            EvidenceSources = ImmutableArray.Create(new EvidenceSourceRecord
            {
                ApiName = "iphlpapi.dll + winhttp.dll + NetworkInterface",
                QueryTarget = "Adapters/Routes/Proxy/TCPv4/UDPv4/VPN",
                PrivilegeUsed = privilege,
                StartedAtUtc = started,
                DurationMs = (long)(ended - started).TotalMilliseconds,
                RecordCount = count
            })
        };
    }
}
