using System.Collections.Immutable;
using System.Diagnostics;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Network;

public sealed record NetworkQueryOutcome(
    CollectionItemStatus Status,
    NetworkSnapshotDto Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    string ExecutionState = "Completed");

public interface INetworkQueryClient
{
    Task<NetworkQueryOutcome> QueryNetworkAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

/// <summary>
/// 只读网络配置、WLAN 射频、适配器绑定与高级属性、代理、当前活动连接/监听端口（TCP/UDP v4+v6）与 VPN 当前状态采集客户端（绝不抓包、绝不扫外网）。
/// </summary>
public sealed class NativeNetworkQueryClient : INetworkQueryClient
{
    private const int AfInet = 2;
    private const int AfInet6 = 23;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const uint WlanIntfOpcodeCurrentConnection = 7;
    private const uint WlanIntfOpcodeChannelNumber = 8;

    private sealed record WlanLiveDetails(
        string? Ssid,
        string? Bssid,
        string? Protocol,
        string? Security,
        string? BandChannel,
        int? RxMbps,
        int? TxMbps,
        int? SignalPercent);

    private sealed record AdapterDriverMeta(
        string? Manufacturer,
        string? DriverVersion,
        string? DriverDateRaw);

    private sealed class TimeoutTracker
    {
        public bool AnyTimedOut { get; set; }
        public bool AnyDetached { get; set; }
    }

    private readonly INativeSystemQueryClient _cimClient;
    private TimeSpan _defaultTimeout;
    private readonly bool _hasExplicitTimeout;

    public NativeNetworkQueryClient(INativeSystemQueryClient? cimClient = null, TimeSpan? defaultTimeout = null)
    {
        _cimClient = cimClient ?? new WindowsCimSystemQueryClient();
        _hasExplicitTimeout = defaultTimeout is { TotalMilliseconds: > 0 };
        _defaultTimeout = _hasExplicitTimeout ? defaultTimeout!.Value : TimeSpan.FromSeconds(15);
    }

    internal void SetModuleTimeoutIfNotOverridden(TimeSpan timeout)
    {
        if (!_hasExplicitTimeout && timeout > TimeSpan.Zero)
            _defaultTimeout = timeout;
    }

    public Task<NetworkQueryOutcome> QueryNetworkAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        => QueryCoreAsync(privilege, cancellationToken);

    private async Task<NetworkQueryOutcome> QueryCoreAsync(ExecutionPrivilegeLevel privilege, CancellationToken ct)
    {
        var deadlineUtc = DateTimeOffset.UtcNow + _defaultTimeout;
        var timeoutTracker = new TimeoutTracker();
        var errors = new List<CollectionErrorDetail>();
        var adapters = new List<NetworkAdapterInfo>();
        var routes = new List<NetworkRouteInfo>();
        var conns = new List<ActiveConnectionInfo>();
        var vpns = new List<VpnConnectionInfo>();
        bool anySuccess = false;

        // Pre-query CIM StandardCimv2 metadata (timeout-isolated with shared deadline deduction)
        var cimDriverMeta = await QueryStandardCimv2AdapterMetaAsync(_cimClient, deadlineUtc, timeoutTracker, errors, ct).ConfigureAwait(false);
        var cimNetCategories = await QueryConnectionProfilesAsync(_cimClient, deadlineUtc, timeoutTracker, errors, ct).ConfigureAwait(false);
        var cimBindings = await QueryAdapterBindingsAsync(_cimClient, deadlineUtc, timeoutTracker, errors, ct).ConfigureAwait(false);
        var cimAdvanced = await QueryAdapterAdvancedPropertiesAsync(_cimClient, deadlineUtc, timeoutTracker, errors, ct).ConfigureAwait(false);
        var wlanByGuid = QueryWlanLiveDetails(errors, ct);

        // 1. Network Adapters (managed IP Helper wrapper + CIM + WLAN)
        try
        {
            ct.ThrowIfCancellationRequested();
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                anySuccess = true;
                var ipProps = nic.GetIPProperties();
                var ipv4 = ipProps.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.Address.ToString()).ToImmutableArray();
                var ipv6 = ipProps.UnicastAddresses
                    .Where(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6)
                    .Select(a => a.Address.ToString()).ToImmutableArray();
                var gws = ipProps.GatewayAddresses.Select(g => g.Address.ToString()).ToImmutableArray();
                var dns = ipProps.DnsAddresses.Select(d => d.ToString()).ToImmutableArray();
                int? ifIndex = null;
                bool? dhcp = null;
                int? mtu = null;
                try
                {
                    var v4p = ipProps.GetIPv4Properties();
                    ifIndex = v4p.Index;
                    dhcp = v4p.IsDhcpEnabled;
                    mtu = v4p.Mtu;
                }
                catch { }

                if (!ifIndex.HasValue)
                {
                    try
                    {
                        var v6p = ipProps.GetIPv6Properties();
                        ifIndex = v6p.Index;
                        mtu ??= v6p.Mtu;
                    }
                    catch { }
                }

                var macBytes = nic.GetPhysicalAddress().GetAddressBytes();
                var macStr = macBytes.Length == 6 ? string.Join(":", macBytes.Select(b => b.ToString("X2"))) : null;

                long? bytesRx = null;
                long? bytesTx = null;
                try
                {
                    var stats = nic.GetIPStatistics();
                    if (stats.BytesReceived > 0 || stats.BytesSent > 0)
                    {
                        bytesRx = stats.BytesReceived;
                        bytesTx = stats.BytesSent;
                    }
                }
                catch { }

                bool isFilterSub = IsFilterSubInterface(nic.Name, nic.Description);

                cimDriverMeta.TryGetValue(nic.Name, out var drvMeta);
                if (drvMeta is null && !string.IsNullOrWhiteSpace(nic.Description))
                    cimDriverMeta.TryGetValue(nic.Description, out drvMeta);

                string? netCategory = null;
                if (ifIndex.HasValue)
                    cimNetCategories.TryGetValue(ifIndex.Value, out netCategory);

                var bindings = cimBindings.TryGetValue(nic.Name, out var bList)
                    ? bList.ToImmutableArray()
                    : ImmutableArray<NetworkAdapterBindingInfo>.Empty;

                var advProps = cimAdvanced.TryGetValue(nic.Name, out var aList)
                    ? aList.ToImmutableArray()
                    : ImmutableArray<NetworkAdapterAdvancedProperty>.Empty;

                WlanLiveDetails? wlan = null;
                if (Guid.TryParse(nic.Id, out var nicGuid))
                    wlanByGuid.TryGetValue(nicGuid, out wlan);

                adapters.Add(new NetworkAdapterInfo
                {
                    Name = nic.Name,
                    Description = nic.Description,
                    InterfaceType = nic.NetworkInterfaceType.ToString(),
                    OperationalStatus = nic.OperationalStatus.ToString(),
                    MacAddress = macStr,
                    SpeedBitsPerSecond = nic.Speed > 0 ? nic.Speed : null,
                    InterfaceIndex = ifIndex,
                    DhcpEnabled = dhcp,
                    Mtu = mtu,
                    DnsSuffix = string.IsNullOrWhiteSpace(ipProps.DnsSuffix) ? null : ipProps.DnsSuffix,
                    NetworkCategory = netCategory,
                    Manufacturer = drvMeta?.Manufacturer,
                    DriverVersion = drvMeta?.DriverVersion,
                    DriverDateRaw = drvMeta?.DriverDateRaw,
                    BytesReceived = bytesRx,
                    BytesSent = bytesTx,
                    IsFilterOrVirtualSubInterface = isFilterSub,
                    WlanSsid = wlan?.Ssid,
                    WlanBssid = wlan?.Bssid,
                    WlanProtocol = wlan?.Protocol,
                    WlanSecurity = wlan?.Security,
                    WlanBandChannel = wlan?.BandChannel,
                    WlanRxMbps = wlan?.RxMbps,
                    WlanTxMbps = wlan?.TxMbps,
                    WlanSignalPercent = wlan?.SignalPercent,
                    Ipv4Addresses = ipv4,
                    Ipv6Addresses = ipv6,
                    Gateways = gws,
                    DnsServers = dns,
                    Bindings = bindings,
                    AdvancedProperties = advProps
                });

                // Detect active VPN/PPP/Tunnel interfaces without touching third-party private databases
                if (nic.OperationalStatus == OperationalStatus.Up &&
                    (nic.NetworkInterfaceType is NetworkInterfaceType.Ppp or NetworkInterfaceType.Tunnel ||
                     nic.Description.Contains("VPN", StringComparison.OrdinalIgnoreCase) ||
                     nic.Description.Contains("WireGuard", StringComparison.OrdinalIgnoreCase) ||
                     nic.Description.Contains("TAP-Windows", StringComparison.OrdinalIgnoreCase) ||
                     nic.Description.Contains("Wintun", StringComparison.OrdinalIgnoreCase)))
                {
                    vpns.Add(new VpnConnectionInfo
                    {
                        Name = nic.Name,
                        ConnectionStatus = nic.OperationalStatus.ToString(),
                        InterfaceDescription = nic.Description,
                        AssignedIps = ipv4.Concat(ipv6).ToImmutableArray(),
                        DnsServers = dns
                    });
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Network:GetAllNetworkInterfaces", ex));
        }

        // 2. IPv4 Routes (CIM Win32_IP4RouteTable, capped at 128 entries, timeout-isolated)
        ct.ThrowIfCancellationRequested();
        var routeRes = await QueryCimTableAsync(
            _cimClient,
            @"\\.\root\cimv2",
            "Win32_IP4RouteTable",
            ["Destination", "Mask", "NextHop", "InterfaceIndex", "Metric1"],
            "Network:Win32_IP4RouteTable",
            deadlineUtc,
            timeoutTracker,
            errors,
            ct,
            remainingSubqueries: 1).ConfigureAwait(false);
        if (routeRes is { Succeeded: true })
        {
            int rCount = 0;
            foreach (var obj in routeRes.Rows)
            {
                if (rCount++ >= 128) break;
                routes.Add(new NetworkRouteInfo
                {
                    DestinationPrefix = $"{(obj.TryGetValue("Destination", out var dst) ? dst : null)}/{(obj.TryGetValue("Mask", out var msk) ? msk : null)}",
                    NextHop = obj.TryGetValue("NextHop", out var nh) ? nh?.ToString() : null,
                    InterfaceIndex = obj.TryGetValue("InterfaceIndex", out var iiObj) && int.TryParse(iiObj?.ToString(), out var ii) ? ii : null,
                    RouteMetric = obj.TryGetValue("Metric1", out var rmObj) && int.TryParse(rmObj?.ToString(), out var rm) ? rm : null
                });
            }
        }
        else if (routeRes?.Error is { } rEx)
        {
            errors.Add(MakeErr("Network:Win32_IP4RouteTable", rEx));
        }

        // 3. System Proxy (HKCU Internet Settings) + WinHTTP Proxy (winhttp.dll)
        var proxy = QueryProxy(errors);

        // 4. Current TCP/UDP Connections & Listeners with PID (iphlpapi.dll v4+v6)
        var connStatus = QueryTcpUdpConnections(conns, errors, ct);

        // 5. Windows Firewall Profile Status (Read-Only Registry)
        var (fwDomain, fwPrivate, fwPublic) = QueryFirewallProfiles();

        // 6. Active Hosts file mappings (Read-Only)
        var hostsEntries = QueryHostsEntries();

        // Sort Connections: ESTABLISHED first so active remote endpoints appear at the top!
        var sortedConns = conns
            .OrderBy(c => ConnectionSortOrder(c.State))
            .ThenBy(c => c.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(c => c.LocalEndpoint, StringComparer.Ordinal)
            .ToImmutableArray();

        var dto = new NetworkSnapshotDto
        {
            Adapters = adapters.ToImmutableArray(),
            Routes = routes.ToImmutableArray(),
            Proxy = proxy,
            ConnectionsAndListeners = sortedConns,
            VpnConnections = vpns.ToImmutableArray(),
            ConnectionsStatus = connStatus,
            VpnStatus = vpns.Count > 0 ? CollectionItemStatus.Success : CollectionItemStatus.NotFound,
            FirewallDomainEnabled = fwDomain,
            FirewallPrivateEnabled = fwPrivate,
            FirewallPublicEnabled = fwPublic,
            HostsEntries = hostsEntries
        };

        var overall = anySuccess
            ? (errors.Count == 0 && !timeoutTracker.AnyTimedOut ? CollectionItemStatus.Success : CollectionItemStatus.Partial)
            : CollectionItemStatus.Failed;
        var execState = timeoutTracker.AnyDetached
            ? "DetachedBackgroundWorkerStillRunning"
            : (timeoutTracker.AnyTimedOut ? "SubqueryTimedOut" : "Completed");

        return new NetworkQueryOutcome(overall, dto, errors.ToImmutableArray(), execState);
    }

    private static int ConnectionSortOrder(string? state) => state switch
    {
        "ESTABLISHED" => 0,
        "SYN_SENT" or "SYN_RCVD" => 1,
        "CLOSE_WAIT" or "FIN_WAIT1" or "FIN_WAIT2" => 2,
        "TIME_WAIT" => 3,
        "LISTEN" => 4,
        _ => 5
    };

    private static ImmutableArray<string> QueryHostsEntries()
    {
        try
        {
            var hostsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"drivers\etc\hosts");
            if (!File.Exists(hostsPath)) return ImmutableArray<string>.Empty;
            var list = ImmutableArray.CreateBuilder<string>();
            foreach (var raw in File.ReadLines(hostsPath))
            {
                var line = raw.Trim();
                if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
                var hashIdx = line.IndexOf('#');
                if (hashIdx > 0) line = line[..hashIdx].Trim();
                if (!string.IsNullOrWhiteSpace(line))
                {
                    list.Add(line);
                    if (list.Count >= 64) break;
                }
            }
            return list.ToImmutable();
        }
        catch
        {
            return ImmutableArray<string>.Empty;
        }
    }

    private static bool IsFilterSubInterface(string? name, string? desc)
    {
        var n = name ?? string.Empty;
        var d = desc ?? string.Empty;
        return n.Contains("WFP Native MAC Layer", StringComparison.OrdinalIgnoreCase)
            || n.Contains("QoS Packet Scheduler", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Virtual WiFi Filter", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Native WiFi Filter", StringComparison.OrdinalIgnoreCase)
            || n.Contains("WFP 802.3 MAC Layer", StringComparison.OrdinalIgnoreCase)
            || n.Contains("内核调试器", StringComparison.OrdinalIgnoreCase)
            || n.Contains("Kernel Debug", StringComparison.OrdinalIgnoreCase)
            || d.Contains("WFP Native MAC Layer", StringComparison.OrdinalIgnoreCase)
            || d.Contains("QoS Packet Scheduler", StringComparison.OrdinalIgnoreCase)
            || d.Contains("Filter Driver", StringComparison.OrdinalIgnoreCase)
            || d.Contains("WFP 802.3 MAC Layer", StringComparison.OrdinalIgnoreCase);
    }

    private static (bool? Domain, bool? Private, bool? Public) QueryFirewallProfiles()
    {
        static bool? ReadProfile(string subKey)
        {
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\SharedAccess\Parameters\FirewallPolicy\{subKey}", false);
                if (k?.GetValue("EnableFirewall") is int v) return v != 0;
            }
            catch { }
            return null;
        }
        return (ReadProfile("DomainProfile"), ReadProfile("StandardProfile"), ReadProfile("PublicProfile"));
    }

    private static async Task<CimMultiRowQueryOutcome?> QueryCimTableAsync(
        INativeSystemQueryClient cimClient,
        string ns,
        string cls,
        string[] props,
        string sourceLabel,
        DateTimeOffset deadlineUtc,
        TimeoutTracker tracker,
        List<CollectionErrorDetail> errors,
        CancellationToken ct,
        int remainingSubqueries)
    {
        ct.ThrowIfCancellationRequested();
        var rem = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries);
        if (rem <= TimeSpan.Zero)
        {
            tracker.AnyTimedOut = true;
            errors.Add(MakeTimeoutErr(sourceLabel, null, detached: false));
            return null;
        }
        var res = await cimClient.QueryClassRowsAsync(ns, cls, props, rem, ct).ConfigureAwait(false);
        if (res.TimedOut)
        {
            tracker.AnyTimedOut = true;
            if (res.BackgroundWorkerStillRunning) tracker.AnyDetached = true;
            errors.Add(MakeTimeoutErr(sourceLabel, res.Error, res.BackgroundWorkerStillRunning));
            return null;
        }
        return res;
    }

    private static CollectionErrorDetail MakeTimeoutErr(string src, Exception? ex, bool detached) => new()
    {
        DataSource = src,
        ErrorCode = detached ? "MODULE_TIMEOUT_DETACHED" : "SUBQUERY_TIMEOUT",
        RawErrorMessage = ex?.Message ?? $"Module deadline expired before executing {src}.",
        ExceptionType = ex?.GetType().FullName ?? nameof(TimeoutException)
    };

    private static async Task<Dictionary<string, AdapterDriverMeta>> QueryStandardCimv2AdapterMetaAsync(
        INativeSystemQueryClient cimClient, DateTimeOffset deadlineUtc, TimeoutTracker tracker, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var map = new Dictionary<string, AdapterDriverMeta>(StringComparer.OrdinalIgnoreCase);
        var res = await QueryCimTableAsync(
            cimClient,
            @"\\.\root\StandardCimv2",
            "MSFT_NetAdapter",
            ["Name", "InterfaceDescription", "DriverProvider", "DriverVersionString", "DriverDate"],
            "Network:MSFT_NetAdapter",
            deadlineUtc, tracker, errors, ct, remainingSubqueries: 5).ConfigureAwait(false);
        if (res is { Succeeded: true })
        {
            foreach (var obj in res.Rows)
            {
                var name = obj.TryGetValue("Name", out var n) ? n?.ToString() : null;
                var desc = obj.TryGetValue("InterfaceDescription", out var d) ? d?.ToString() : null;
                var meta = new AdapterDriverMeta(
                    obj.TryGetValue("DriverProvider", out var dp) ? dp?.ToString() : null,
                    obj.TryGetValue("DriverVersionString", out var dv) ? dv?.ToString() : null,
                    obj.TryGetValue("DriverDate", out var dd) ? dd?.ToString() : null);
                if (!string.IsNullOrWhiteSpace(name)) map[name] = meta;
                if (!string.IsNullOrWhiteSpace(desc)) map[desc] = meta;
            }
        }
        else if (res?.Error is { } ex)
        {
            errors.Add(MakeErr("Network:MSFT_NetAdapter", ex));
        }
        return map;
    }

    private static async Task<Dictionary<int, string>> QueryConnectionProfilesAsync(
        INativeSystemQueryClient cimClient, DateTimeOffset deadlineUtc, TimeoutTracker tracker, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var map = new Dictionary<int, string>();
        var res = await QueryCimTableAsync(
            cimClient,
            @"\\.\root\StandardCimv2",
            "MSFT_NetConnectionProfile",
            ["InterfaceIndex", "NetworkCategory"],
            "Network:MSFT_NetConnectionProfile",
            deadlineUtc, tracker, errors, ct, remainingSubqueries: 4).ConfigureAwait(false);
        if (res is { Succeeded: true })
        {
            foreach (var obj in res.Rows)
            {
                var idxRaw = obj.TryGetValue("InterfaceIndex", out var i) ? i?.ToString() : null;
                var catRaw = obj.TryGetValue("NetworkCategory", out var c) ? c?.ToString() : null;
                if (int.TryParse(idxRaw, out var idx) && uint.TryParse(catRaw, out var cat))
                {
                    map[idx] = cat switch
                    {
                        0 => "Public (公用)",
                        1 => "Private (专用)",
                        2 => "DomainAuthenticated (域)",
                        _ => cat.ToString()
                    };
                }
            }
        }
        else if (res?.Error is { } ex)
        {
            errors.Add(MakeErr("Network:MSFT_NetConnectionProfile", ex));
        }
        return map;
    }

    private static async Task<Dictionary<string, List<NetworkAdapterBindingInfo>>> QueryAdapterBindingsAsync(
        INativeSystemQueryClient cimClient, DateTimeOffset deadlineUtc, TimeoutTracker tracker, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var map = new Dictionary<string, List<NetworkAdapterBindingInfo>>(StringComparer.OrdinalIgnoreCase);
        var res = await QueryCimTableAsync(
            cimClient,
            @"\\.\root\StandardCimv2",
            "MSFT_NetAdapterBindingSettingData",
            ["Name", "DisplayName", "ComponentID", "Enabled"],
            "Network:MSFT_NetAdapterBindingSettingData",
            deadlineUtc, tracker, errors, ct, remainingSubqueries: 3).ConfigureAwait(false);
        if (res is { Succeeded: true })
        {
            foreach (var obj in res.Rows)
            {
                var name = obj.TryGetValue("Name", out var n) ? n?.ToString() : null;
                var disp = obj.TryGetValue("DisplayName", out var d) ? d?.ToString() : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(disp)) continue;
                var compId = obj.TryGetValue("ComponentID", out var cid) ? cid?.ToString() : null;
                var enabled = obj.TryGetValue("Enabled", out var en) && en is bool b && b;
                if (!map.TryGetValue(name, out var list))
                {
                    list = [];
                    map[name] = list;
                }
                list.Add(new NetworkAdapterBindingInfo(disp, compId, enabled));
            }
        }
        else if (res?.Error is { } ex)
        {
            errors.Add(MakeErr("Network:MSFT_NetAdapterBindingSettingData", ex));
        }
        return map;
    }

    private static async Task<Dictionary<string, List<NetworkAdapterAdvancedProperty>>> QueryAdapterAdvancedPropertiesAsync(
        INativeSystemQueryClient cimClient, DateTimeOffset deadlineUtc, TimeoutTracker tracker, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var map = new Dictionary<string, List<NetworkAdapterAdvancedProperty>>(StringComparer.OrdinalIgnoreCase);
        var res = await QueryCimTableAsync(
            cimClient,
            @"\\.\root\StandardCimv2",
            "MSFT_NetAdapterAdvancedPropertySettingData",
            ["Name", "DisplayName", "DisplayValue", "RegistryKeyword"],
            "Network:MSFT_NetAdapterAdvancedPropertySettingData",
            deadlineUtc, tracker, errors, ct, remainingSubqueries: 2).ConfigureAwait(false);
        if (res is { Succeeded: true })
        {
            foreach (var obj in res.Rows)
            {
                var name = obj.TryGetValue("Name", out var n) ? n?.ToString() : null;
                var disp = obj.TryGetValue("DisplayName", out var d) ? d?.ToString() : null;
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(disp)) continue;
                var val = obj.TryGetValue("DisplayValue", out var dv) ? dv?.ToString() ?? string.Empty : string.Empty;
                var kw = obj.TryGetValue("RegistryKeyword", out var rk) ? rk?.ToString() : null;
                if (!map.TryGetValue(name, out var list))
                {
                    list = [];
                    map[name] = list;
                }
                list.Add(new NetworkAdapterAdvancedProperty(disp, val, kw));
            }
        }
        else if (res?.Error is { } ex)
        {
            errors.Add(MakeErr("Network:MSFT_NetAdapterAdvancedPropertySettingData", ex));
        }
        return map;
    }

    private static Dictionary<Guid, WlanLiveDetails> QueryWlanLiveDetails(List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var map = new Dictionary<Guid, WlanLiveDetails>();
        IntPtr clientHandle = IntPtr.Zero;
        IntPtr ifListPtr = IntPtr.Zero;
        try
        {
            ct.ThrowIfCancellationRequested();
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out clientHandle) != 0)
                return map;

            if (WlanEnumInterfaces(clientHandle, IntPtr.Zero, out ifListPtr) != 0 || ifListPtr == IntPtr.Zero)
                return map;

            int numItems = Marshal.ReadInt32(ifListPtr);
            int infoSize = Marshal.SizeOf<WLAN_INTERFACE_INFO>();
            var itemPtr = IntPtr.Add(ifListPtr, 8);

            for (int i = 0; i < numItems; i++)
            {
                var info = Marshal.PtrToStructure<WLAN_INTERFACE_INFO>(IntPtr.Add(itemPtr, i * infoSize));
                if (info.isState != 1) continue; // 1 = wlan_interface_state_connected

                IntPtr connPtr = IntPtr.Zero;
                IntPtr chanPtr = IntPtr.Zero;
                try
                {
                    if (WlanQueryInterface(clientHandle, ref info.InterfaceGuid, WlanIntfOpcodeCurrentConnection,
                            IntPtr.Zero, out _, out connPtr, IntPtr.Zero) == 0 && connPtr != IntPtr.Zero)
                    {
                        var conn = Marshal.PtrToStructure<WLAN_CONNECTION_ATTRIBUTES>(connPtr);
                        int ssidLen = (int)Math.Min(conn.wlanAssociationAttributes.dot11Ssid.uSSIDLength, 32u);
                        string? ssid = ssidLen > 0
                            ? Encoding.UTF8.GetString(conn.wlanAssociationAttributes.dot11Ssid.ucSSID, 0, ssidLen)
                            : null;
                        string? bssid = conn.wlanAssociationAttributes.dot11Bssid is { Length: 6 } b
                            ? string.Join(":", b.Select(x => x.ToString("X2")))
                            : null;

                        int? channel = null;
                        if (WlanQueryInterface(clientHandle, ref info.InterfaceGuid, WlanIntfOpcodeChannelNumber,
                                IntPtr.Zero, out _, out chanPtr, IntPtr.Zero) == 0 && chanPtr != IntPtr.Zero)
                        {
                            channel = Marshal.ReadInt32(chanPtr);
                        }

                        string bandChan = channel switch
                        {
                            >= 1 and <= 14 => $"2.4 GHz (通道 {channel})",
                            >= 32 and <= 196 => $"5 GHz (通道 {channel})",
                            > 0 => $"通道 {channel}",
                            _ => "未知"
                        };

                        map[info.InterfaceGuid] = new WlanLiveDetails(
                            Ssid: ssid,
                            Bssid: bssid,
                            Protocol: MapPhyType(conn.wlanAssociationAttributes.dot11PhyType),
                            Security: MapAuthCipher(conn.wlanSecurityAttributes.dot11AuthAlgorithm, conn.wlanSecurityAttributes.dot11CipherAlgorithm),
                            BandChannel: bandChan,
                            RxMbps: conn.wlanAssociationAttributes.ulRxRate > 0 ? (int)(conn.wlanAssociationAttributes.ulRxRate / 1000) : null,
                            TxMbps: conn.wlanAssociationAttributes.ulTxRate > 0 ? (int)(conn.wlanAssociationAttributes.ulTxRate / 1000) : null,
                            SignalPercent: (int)conn.wlanAssociationAttributes.wlanSignalQuality);
                    }
                }
                finally
                {
                    if (connPtr != IntPtr.Zero) WlanFreeMemory(connPtr);
                    if (chanPtr != IntPtr.Zero) WlanFreeMemory(chanPtr);
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (DllNotFoundException)
        {
            // Server/headless SKU without wlanapi.dll — graceful ignore
        }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Network:wlanapi.WlanQueryInterface", ex));
        }
        finally
        {
            if (ifListPtr != IntPtr.Zero) WlanFreeMemory(ifListPtr);
            if (clientHandle != IntPtr.Zero) WlanCloseHandle(clientHandle, IntPtr.Zero);
        }
        return map;
    }

    private static string MapPhyType(uint phy) => phy switch
    {
        4 => "802.11a",
        5 => "802.11b",
        6 => "802.11g",
        7 => "Wi-Fi 4 (802.11n)",
        8 => "Wi-Fi 5 (802.11ac)",
        9 => "WiGig (802.11ad)",
        10 => "Wi-Fi 6 (802.11ax)",
        11 => "Wi-Fi 7 (802.11be)",
        _ => $"PHY-{phy}"
    };

    private static string MapAuthCipher(uint auth, uint cipher)
    {
        var a = auth switch
        {
            1 => "开放式 (Open)",
            2 => "共享密钥 (Shared)",
            3 => "WPA-企业",
            4 => "WPA-个人",
            6 => "WPA2-企业",
            7 => "WPA2-个人",
            9 => "WPA3-企业",
            10 => "WPA3-个人 (SAE)",
            11 => "OWE",
            _ => $"Auth-{auth}"
        };
        var c = cipher switch
        {
            0 => "无加密",
            2 => "TKIP",
            4 => "AES-CCMP",
            8 => "GCMP",
            9 => "GCMP-256",
            _ => $"Cipher-{cipher}"
        };
        return $"{a} ({c})";
    }

    private static ProxyConfigInfo QueryProxy(List<CollectionErrorDetail> errors)
    {
        var sysStatus = CollectionItemStatus.Unavailable;
        bool? sysEnabled = null;
        string? sysServer = null, sysBypass = null, autoUrl = null;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", writable: false);
            if (key is not null)
            {
                sysStatus = CollectionItemStatus.Success;
                sysEnabled = key.GetValue("ProxyEnable") is int pe ? pe != 0 : null;
                sysServer = key.GetValue("ProxyServer")?.ToString();
                sysBypass = key.GetValue("ProxyOverride")?.ToString();
                autoUrl = key.GetValue("AutoConfigURL")?.ToString();
            }
        }
        catch (Exception ex)
        {
            sysStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            errors.Add(MakeErr("Network:RegistryInternetSettingsProxy", ex));
        }

        var whStatus = CollectionItemStatus.Unavailable;
        string? whServer = null, whBypass = null;
        try
        {
            var info = new WINHTTP_PROXY_INFO();
            if (WinHttpGetDefaultProxyConfiguration(ref info))
            {
                whStatus = CollectionItemStatus.Success;
                whServer = info.lpszProxy != IntPtr.Zero ? Marshal.PtrToStringUni(info.lpszProxy) : null;
                whBypass = info.lpszProxyBypass != IntPtr.Zero ? Marshal.PtrToStringUni(info.lpszProxyBypass) : null;
                if (info.lpszProxy != IntPtr.Zero) GlobalFree(info.lpszProxy);
                if (info.lpszProxyBypass != IntPtr.Zero) GlobalFree(info.lpszProxyBypass);
            }
            else
            {
                whStatus = NativeErrorClassifier.ClassifyWin32Code(Marshal.GetLastWin32Error());
            }
        }
        catch (Exception ex)
        {
            whStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            errors.Add(MakeErr("Network:WinHttpGetDefaultProxyConfiguration", ex));
        }

        return new ProxyConfigInfo
        {
            SystemProxyStatus = sysStatus,
            SystemProxyEnabled = sysEnabled,
            SystemProxyServer = sysServer,
            SystemProxyBypass = sysBypass,
            AutoConfigUrl = autoUrl,
            WinHttpProxyStatus = whStatus,
            WinHttpProxyServer = whServer,
            WinHttpProxyBypass = whBypass
        };
    }

    private static CollectionItemStatus QueryTcpUdpConnections(List<ActiveConnectionInfo> conns, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        var procCache = new Dictionary<int, (string? Name, string? Path, CollectionItemStatus Status)>();
        (string? Name, string? Path, CollectionItemStatus Status) GetProc(int pid)
        {
            if (procCache.TryGetValue(pid, out var cached)) return cached;
            var resolved = ResolveProcessInfo(pid);
            procCache[pid] = resolved;
            return resolved;
        }

        int initialErrors = errors.Count;
        try
        {
            // TCPv4
            QueryTcpTableV4(conns, GetProc, errors, ct);
            // TCPv6
            QueryTcpTableV6(conns, GetProc, errors, ct);
            // UDPv4
            QueryUdpTableV4(conns, GetProc, errors, ct);
            // UDPv6
            QueryUdpTableV6(conns, GetProc, errors, ct);

            bool hadErrors = errors.Count > initialErrors;
            if (hadErrors)
                return conns.Count > 0 ? CollectionItemStatus.Partial : CollectionItemStatus.Failed;
            return conns.Count > 0 ? CollectionItemStatus.Success : CollectionItemStatus.NotFound;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Network:iphlpapi.GetExtendedTcpUdpTable", ex));
            return NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
        }
    }

    private const uint ErrorInsufficientBuffer = 122;
    private const int MaxTableRetries = 3;
    private const int MaxTcpRowsPerFamily = 1024;
    private const int MaxUdpRowsPerFamily = 256;

    private static IntPtr FetchIpHelperTableBuffer(
        string sourceName,
        Func<IntPtr, int, (uint Ret, int RequiredSize)> invoke,
        List<CollectionErrorDetail> errors,
        out int finalSize)
    {
        finalSize = 0;
        var (probeRet, size) = invoke(IntPtr.Zero, 0);
        if (probeRet != ErrorInsufficientBuffer && probeRet != 0)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = sourceName,
                ErrorCode = $"WIN32_{probeRet}",
                RawErrorMessage = $"{sourceName} size probe returned Win32={probeRet}.",
                NativeErrorCode = (int)probeRet
            });
            return IntPtr.Zero;
        }
        if (size <= 0) return IntPtr.Zero;

        for (int attempt = 0; attempt < MaxTableRetries; attempt++)
        {
            int allocSize = size;
            var buf = Marshal.AllocHGlobal(allocSize);
            var (ret, neededSize) = invoke(buf, allocSize);
            if (ret == 0)
            {
                finalSize = allocSize;
                return buf;
            }
            Marshal.FreeHGlobal(buf);
            if (ret == ErrorInsufficientBuffer && neededSize > allocSize && attempt < MaxTableRetries - 1)
            {
                size = neededSize;
                continue;
            }
            errors.Add(new CollectionErrorDetail
            {
                DataSource = sourceName,
                ErrorCode = $"WIN32_{ret}",
                RawErrorMessage = $"{sourceName} failed after {attempt + 1} attempt(s) (Win32={ret}).",
                NativeErrorCode = (int)ret
            });
            return IntPtr.Zero;
        }
        return IntPtr.Zero;
    }

    private static void RecordTruncationIfNeeded(string sourceName, int totalCount, int cap, List<CollectionErrorDetail> errors)
    {
        if (totalCount > cap)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = sourceName,
                ErrorCode = "TABLE_TRUNCATED",
                RawErrorMessage = $"{sourceName} reported {totalCount} entries; capped at {cap}."
            });
        }
    }

    private static void QueryTcpTableV4(
        List<ActiveConnectionInfo> conns,
        Func<int, (string? Name, string? Path, CollectionItemStatus Status)> getProc,
        List<CollectionErrorDetail> errors,
        CancellationToken ct)
    {
        const string src = "Network:GetExtendedTcpTable(IPv4)";
        var buf = FetchIpHelperTableBuffer(src, (ptr, sz) =>
        {
            int s = sz;
            var r = GetExtendedTcpTable(ptr, ref s, false, AfInet, TcpTableOwnerPidAll, 0);
            return (r, s);
        }, errors, out int allocSize);
        if (buf == IntPtr.Zero) return;
        try
        {
            if (allocSize < 4) return;
            int count = Marshal.ReadInt32(buf);
            var rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();
            int maxFit = Math.Max(0, (allocSize - 4) / rowSize);
            int take = Math.Min(Math.Min(count, maxFit), MaxTcpRowsPerFamily);
            RecordTruncationIfNeeded(src, count, MaxTcpRowsPerFamily, errors);
            var ptr = IntPtr.Add(buf, 4);
            for (int i = 0; i < take; i++)
            {
                ct.ThrowIfCancellationRequested();
                var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                var (pName, pPath, pStatus) = getProc((int)row.owningPid);
                conns.Add(new ActiveConnectionInfo
                {
                    Protocol = "TCPv4",
                    LocalEndpoint = $"{new IPAddress(row.localAddr)}:{ToPort(row.localPort)}",
                    RemoteEndpoint = $"{new IPAddress(row.remoteAddr)}:{ToPort(row.remotePort)}",
                    State = MapTcpState(row.state),
                    ProcessId = (int)row.owningPid,
                    ProcessName = pName,
                    ProcessPath = pPath,
                    ProcessPathStatus = pStatus
                });
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static void QueryTcpTableV6(
        List<ActiveConnectionInfo> conns,
        Func<int, (string? Name, string? Path, CollectionItemStatus Status)> getProc,
        List<CollectionErrorDetail> errors,
        CancellationToken ct)
    {
        const string src = "Network:GetExtendedTcpTable(IPv6)";
        var buf = FetchIpHelperTableBuffer(src, (ptr, sz) =>
        {
            int s = sz;
            var r = GetExtendedTcpTable(ptr, ref s, false, AfInet6, TcpTableOwnerPidAll, 0);
            return (r, s);
        }, errors, out int allocSize);
        if (buf == IntPtr.Zero) return;
        try
        {
            if (allocSize < 4) return;
            int count = Marshal.ReadInt32(buf);
            var rowSize = Marshal.SizeOf<MIB_TCP6ROW_OWNER_PID>();
            int maxFit = Math.Max(0, (allocSize - 4) / rowSize);
            int take = Math.Min(Math.Min(count, maxFit), MaxTcpRowsPerFamily);
            RecordTruncationIfNeeded(src, count, MaxTcpRowsPerFamily, errors);
            var ptr = IntPtr.Add(buf, 4);
            for (int i = 0; i < take; i++)
            {
                ct.ThrowIfCancellationRequested();
                var row = Marshal.PtrToStructure<MIB_TCP6ROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                var (pName, pPath, pStatus) = getProc((int)row.owningPid);
                var localIp = new IPAddress(row.localAddr, row.localScopeId);
                var remoteIp = new IPAddress(row.remoteAddr, row.remoteScopeId);
                conns.Add(new ActiveConnectionInfo
                {
                    Protocol = "TCPv6",
                    LocalEndpoint = $"[{localIp}]:{ToPort(row.localPort)}",
                    RemoteEndpoint = $"[{remoteIp}]:{ToPort(row.remotePort)}",
                    State = MapTcpState(row.state),
                    ProcessId = (int)row.owningPid,
                    ProcessName = pName,
                    ProcessPath = pPath,
                    ProcessPathStatus = pStatus
                });
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static void QueryUdpTableV4(
        List<ActiveConnectionInfo> conns,
        Func<int, (string? Name, string? Path, CollectionItemStatus Status)> getProc,
        List<CollectionErrorDetail> errors,
        CancellationToken ct)
    {
        const string src = "Network:GetExtendedUdpTable(IPv4)";
        var buf = FetchIpHelperTableBuffer(src, (ptr, sz) =>
        {
            int s = sz;
            var r = GetExtendedUdpTable(ptr, ref s, false, AfInet, UdpTableOwnerPid, 0);
            return (r, s);
        }, errors, out int allocSize);
        if (buf == IntPtr.Zero) return;
        try
        {
            if (allocSize < 4) return;
            int count = Marshal.ReadInt32(buf);
            var rowSize = Marshal.SizeOf<MIB_UDPROW_OWNER_PID>();
            int maxFit = Math.Max(0, (allocSize - 4) / rowSize);
            int take = Math.Min(Math.Min(count, maxFit), MaxUdpRowsPerFamily);
            RecordTruncationIfNeeded(src, count, MaxUdpRowsPerFamily, errors);
            var ptr = IntPtr.Add(buf, 4);
            for (int i = 0; i < take; i++)
            {
                ct.ThrowIfCancellationRequested();
                var row = Marshal.PtrToStructure<MIB_UDPROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                var (pName, pPath, pStatus) = getProc((int)row.owningPid);
                conns.Add(new ActiveConnectionInfo
                {
                    Protocol = "UDPv4",
                    LocalEndpoint = $"{new IPAddress(row.localAddr)}:{ToPort(row.localPort)}",
                    RemoteEndpoint = "*:*",
                    State = "LISTEN",
                    ProcessId = (int)row.owningPid,
                    ProcessName = pName,
                    ProcessPath = pPath,
                    ProcessPathStatus = pStatus
                });
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static void QueryUdpTableV6(
        List<ActiveConnectionInfo> conns,
        Func<int, (string? Name, string? Path, CollectionItemStatus Status)> getProc,
        List<CollectionErrorDetail> errors,
        CancellationToken ct)
    {
        const string src = "Network:GetExtendedUdpTable(IPv6)";
        var buf = FetchIpHelperTableBuffer(src, (ptr, sz) =>
        {
            int s = sz;
            var r = GetExtendedUdpTable(ptr, ref s, false, AfInet6, UdpTableOwnerPid, 0);
            return (r, s);
        }, errors, out int allocSize);
        if (buf == IntPtr.Zero) return;
        try
        {
            if (allocSize < 4) return;
            int count = Marshal.ReadInt32(buf);
            var rowSize = Marshal.SizeOf<MIB_UDP6ROW_OWNER_PID>();
            int maxFit = Math.Max(0, (allocSize - 4) / rowSize);
            int take = Math.Min(Math.Min(count, maxFit), MaxUdpRowsPerFamily);
            RecordTruncationIfNeeded(src, count, MaxUdpRowsPerFamily, errors);
            var ptr = IntPtr.Add(buf, 4);
            for (int i = 0; i < take; i++)
            {
                ct.ThrowIfCancellationRequested();
                var row = Marshal.PtrToStructure<MIB_UDP6ROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                var (pName, pPath, pStatus) = getProc((int)row.owningPid);
                var localIp = new IPAddress(row.localAddr, row.localScopeId);
                conns.Add(new ActiveConnectionInfo
                {
                    Protocol = "UDPv6",
                    LocalEndpoint = $"[{localIp}]:{ToPort(row.localPort)}",
                    RemoteEndpoint = "*:*",
                    State = "LISTEN",
                    ProcessId = (int)row.owningPid,
                    ProcessName = pName,
                    ProcessPath = pPath,
                    ProcessPathStatus = pStatus
                });
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static (string? Name, string? Path, CollectionItemStatus Status) ResolveProcessInfo(int pid)
    {
        if (pid <= 0) return ("SystemIdle", null, CollectionItemStatus.Unavailable);
        try
        {
            using var proc = Process.GetProcessById(pid);
            string? path = null;
            var status = CollectionItemStatus.Success;
            try { path = proc.MainModule?.FileName; }
            catch (Exception ex) { status = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex); }
            return (proc.ProcessName, path, path is not null ? CollectionItemStatus.Success : status);
        }
        catch (Exception ex)
        {
            return (null, null, NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex));
        }
    }

    private static int ToPort(uint rawPort) => (ushort)IPAddress.NetworkToHostOrder((short)(rawPort & 0xFFFF));
    private static string MapTcpState(uint s) => s switch
    {
        1 => "CLOSED", 2 => "LISTEN", 3 => "SYN_SENT", 4 => "SYN_RCVD", 5 => "ESTABLISHED",
        6 => "FIN_WAIT1", 7 => "FIN_WAIT2", 8 => "CLOSE_WAIT", 9 => "CLOSING", 10 => "LAST_ACK", 11 => "TIME_WAIT", _ => s.ToString()
    };

    private static CollectionErrorDetail MakeErr(string src, Exception ex) => new()
    {
        DataSource = src, ErrorCode = $"HResult_0x{ex.HResult:X8}", RawErrorMessage = ex.Message, ExceptionType = ex.GetType().FullName, HResult = ex.HResult
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID { public uint state, localAddr, localPort, remoteAddr, remotePort, owningPid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCP6ROW_OWNER_PID
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] localAddr;
        public uint localScopeId;
        public uint localPort;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] remoteAddr;
        public uint remoteScopeId;
        public uint remotePort;
        public uint state;
        public uint owningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_UDPROW_OWNER_PID { public uint localAddr, localPort, owningPid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_UDP6ROW_OWNER_PID
    {
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)] public byte[] localAddr;
        public uint localScopeId;
        public uint localPort;
        public uint owningPid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINHTTP_PROXY_INFO { public uint dwAccessType; public IntPtr lpszProxy; public IntPtr lpszProxyBypass; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_INTERFACE_INFO
    {
        public Guid InterfaceGuid;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strInterfaceDescription;
        public uint isState;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DOT11_SSID
    {
        public uint uSSIDLength;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] ucSSID;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WLAN_ASSOCIATION_ATTRIBUTES
    {
        public DOT11_SSID dot11Ssid;
        public uint dot11BssType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)] public byte[] dot11Bssid;
        public uint dot11PhyType;
        public uint uDot11PhyIndex;
        public uint wlanSignalQuality;
        public uint ulRxRate;
        public uint ulTxRate;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WLAN_SECURITY_ATTRIBUTES
    {
        [MarshalAs(UnmanagedType.Bool)] public bool bSecurityEnabled;
        [MarshalAs(UnmanagedType.Bool)] public bool bOneXEnabled;
        public uint dot11AuthAlgorithm;
        public uint dot11CipherAlgorithm;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WLAN_CONNECTION_ATTRIBUTES
    {
        public uint isState;
        public uint wlanConnectionMode;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string strProfileName;
        public WLAN_ASSOCIATION_ATTRIBUTES wlanAssociationAttributes;
        public WLAN_SECURITY_ATTRIBUTES wlanSecurityAttributes;
    }

    [DllImport("wlanapi.dll")]
    private static extern uint WlanOpenHandle(uint dwClientVersion, IntPtr pReserved, out uint pdwNegotiatedVersion, out IntPtr phClientHandle);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanCloseHandle(IntPtr hClientHandle, IntPtr pReserved);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanEnumInterfaces(IntPtr hClientHandle, IntPtr pReserved, out IntPtr ppInterfaceList);

    [DllImport("wlanapi.dll")]
    private static extern uint WlanQueryInterface(IntPtr hClientHandle, ref Guid pInterfaceGuid, uint OpCode, IntPtr pReserved, out uint pdwDataSize, out IntPtr ppData, IntPtr pWlanOpcodeValueType);

    [DllImport("wlanapi.dll")]
    private static extern void WlanFreeMemory(IntPtr pMemory);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(IntPtr pTcpTable, ref int dwOutBufLen, [MarshalAs(UnmanagedType.Bool)] bool sort, int ipVersion, int tblClass, uint reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedUdpTable(IntPtr pUdpTable, ref int dwOutBufLen, [MarshalAs(UnmanagedType.Bool)] bool sort, int ipVersion, int tblClass, uint reserved);

    [DllImport("winhttp.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WinHttpGetDefaultProxyConfiguration(ref WINHTTP_PROXY_INFO proxyInfo);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GlobalFree(IntPtr hMem);
}
