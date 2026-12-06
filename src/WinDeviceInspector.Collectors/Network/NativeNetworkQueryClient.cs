using System.Collections.Immutable;
using System.Diagnostics;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using Microsoft.Win32;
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
/// 只读网络配置、代理、当前活动连接/监听端口与 VPN 当前状态采集客户端（绝不抓包、绝不扫外网、绝不探测其他主机）。
/// </summary>
public sealed class NativeNetworkQueryClient : INetworkQueryClient
{
    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;

    public Task<NetworkQueryOutcome> QueryNetworkAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return Task.Run(() => QueryCore(privilege, cancellationToken), cancellationToken);
    }

    private static NetworkQueryOutcome QueryCore(ExecutionPrivilegeLevel privilege, CancellationToken ct)
    {
        var errors = new List<CollectionErrorDetail>();
        var adapters = new List<NetworkAdapterInfo>();
        var routes = new List<NetworkRouteInfo>();
        var conns = new List<ActiveConnectionInfo>();
        var vpns = new List<VpnConnectionInfo>();
        bool anySuccess = false;

        // 1. Network Adapters (managed IP Helper wrapper)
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
                try
                {
                    var v4p = ipProps.GetIPv4Properties();
                    ifIndex = v4p.Index;
                    dhcp = v4p.IsDhcpEnabled;
                }
                catch { }

                var macBytes = nic.GetPhysicalAddress().GetAddressBytes();
                var macStr = macBytes.Length == 6 ? string.Join(":", macBytes.Select(b => b.ToString("X2"))) : null;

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
                    Ipv4Addresses = ipv4,
                    Ipv6Addresses = ipv6,
                    Gateways = gws,
                    DnsServers = dns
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

        // 2. IPv4 Routes (CIM Win32_IP4RouteTable, capped at 64 entries)
        try
        {
            ct.ThrowIfCancellationRequested();
            using var rSearcher = new ManagementObjectSearcher("SELECT Destination, Mask, NextHop, InterfaceIndex, Metric1 FROM Win32_IP4RouteTable");
            int rCount = 0;
            foreach (ManagementBaseObject obj in rSearcher.Get())
            {
                if (rCount++ >= 64) break;
                routes.Add(new NetworkRouteInfo
                {
                    DestinationPrefix = $"{obj["Destination"]}/{obj["Mask"]}",
                    NextHop = obj["NextHop"]?.ToString(),
                    InterfaceIndex = int.TryParse(obj["InterfaceIndex"]?.ToString(), out var ii) ? ii : null,
                    RouteMetric = int.TryParse(obj["Metric1"]?.ToString(), out var rm) ? rm : null
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Network:Win32_IP4RouteTable", ex));
        }

        // 3. System Proxy (HKCU Internet Settings) + WinHTTP Proxy (winhttp.dll)
        var proxy = QueryProxy(errors);

        // 4. Current TCP/UDP Connections & Listeners with PID (iphlpapi.dll, capped at 128)
        var connStatus = QueryTcpUdpConnections(conns, errors, ct);

        var dto = new NetworkSnapshotDto
        {
            Adapters = adapters.ToImmutableArray(),
            Routes = routes.ToImmutableArray(),
            Proxy = proxy,
            ConnectionsAndListeners = conns.ToImmutableArray(),
            VpnConnections = vpns.ToImmutableArray(),
            ConnectionsStatus = connStatus,
            VpnStatus = vpns.Count > 0 ? CollectionItemStatus.Success : CollectionItemStatus.NotFound
        };

        var overall = anySuccess
            ? (errors.Count == 0 ? CollectionItemStatus.Success : CollectionItemStatus.Partial)
            : CollectionItemStatus.Failed;

        return new NetworkQueryOutcome(overall, dto, errors.ToImmutableArray());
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
        try
        {
            int size = 0;
            _ = GetExtendedTcpTable(IntPtr.Zero, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
            if (size > 0)
            {
                var buf = Marshal.AllocHGlobal(size);
                try
                {
                    uint ret = GetExtendedTcpTable(buf, ref size, false, AfInet, TcpTableOwnerPidAll, 0);
                    if (ret == 0)
                    {
                        int count = Marshal.ReadInt32(buf);
                        var rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();
                        var ptr = IntPtr.Add(buf, 4);
                        for (int i = 0; i < Math.Min(count, 96); i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                            var (pName, pPath, pStatus) = ResolveProcessInfo((int)row.owningPid);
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
                }
                finally { Marshal.FreeHGlobal(buf); }
            }

            int uSize = 0;
            _ = GetExtendedUdpTable(IntPtr.Zero, ref uSize, false, AfInet, UdpTableOwnerPid, 0);
            if (uSize > 0)
            {
                var buf = Marshal.AllocHGlobal(uSize);
                try
                {
                    uint ret = GetExtendedUdpTable(buf, ref uSize, false, AfInet, UdpTableOwnerPid, 0);
                    if (ret == 0)
                    {
                        int count = Marshal.ReadInt32(buf);
                        var rowSize = Marshal.SizeOf<MIB_UDPROW_OWNER_PID>();
                        var ptr = IntPtr.Add(buf, 4);
                        for (int i = 0; i < Math.Min(count, 32); i++)
                        {
                            ct.ThrowIfCancellationRequested();
                            var row = Marshal.PtrToStructure<MIB_UDPROW_OWNER_PID>(IntPtr.Add(ptr, i * rowSize));
                            var (pName, pPath, pStatus) = ResolveProcessInfo((int)row.owningPid);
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
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return conns.Count > 0 ? CollectionItemStatus.Success : CollectionItemStatus.NotFound;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            errors.Add(MakeErr("Network:iphlpapi.GetExtendedTcpUdpTable", ex));
            return NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
        }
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
    private struct MIB_UDPROW_OWNER_PID { public uint localAddr, localPort, owningPid; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINHTTP_PROXY_INFO { public uint dwAccessType; public IntPtr lpszProxy; public IntPtr lpszProxyBypass; }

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
