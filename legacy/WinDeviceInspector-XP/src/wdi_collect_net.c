#include <winsock2.h>
#include <ws2tcpip.h>
#include <windows.h>
#include <iphlpapi.h>
#include <tlhelp32.h>
#include <psapi.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "wdi_collect.h"

/* Process lookup helper for TCP/UDP PID -> name & path (XP safe) */
typedef BOOL (WINAPI *PFN_QueryFullProcessImageNameW)(HANDLE, DWORD, LPWSTR, PDWORD);

static void lookup_pid_info(DWORD pid, wchar_t *name_out, size_t name_cap,
                            wchar_t *path_out, size_t path_cap) {
    name_out[0] = L'\0';
    path_out[0] = L'\0';
    if (pid == 0) { wdi_wcopy(name_out, name_cap, L"System Idle"); return; }
    if (pid == 4) { wdi_wcopy(name_out, name_cap, L"System"); return; }

    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap != INVALID_HANDLE_VALUE) {
        PROCESSENTRY32W pe; pe.dwSize = sizeof(pe);
        if (Process32FirstW(snap, &pe)) {
            do {
                if (pe.th32ProcessID == pid) {
                    wdi_wcopy(name_out, name_cap, pe.szExeFile);
                    break;
                }
            } while (Process32NextW(snap, &pe));
        }
        CloseHandle(snap);
    }

    HANDLE hp = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, FALSE, pid);
    if (!hp) hp = OpenProcess(PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, FALSE, pid);
    if (hp) {
        HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
        PFN_QueryFullProcessImageNameW qf = k32
            ? (PFN_QueryFullProcessImageNameW)(void *)GetProcAddress(k32, "QueryFullProcessImageNameW")
            : NULL;
        DWORD sz = (DWORD)path_cap;
        if (qf && qf(hp, 0, path_out, &sz)) {
            /* ok */
        } else {
            GetModuleFileNameExW(hp, NULL, path_out, (DWORD)path_cap);
        }
        CloseHandle(hp);
    }
}

static const wchar_t *tcp_state_name(DWORD st) {
    switch (st) {
        case MIB_TCP_STATE_CLOSED:     return L"CLOSED";
        case MIB_TCP_STATE_LISTEN:     return L"LISTENING";
        case MIB_TCP_STATE_SYN_SENT:   return L"SYN_SENT";
        case MIB_TCP_STATE_SYN_RCVD:   return L"SYN_RCVD";
        case MIB_TCP_STATE_ESTAB:      return L"ESTABLISHED";
        case MIB_TCP_STATE_FIN_WAIT1:  return L"FIN_WAIT1";
        case MIB_TCP_STATE_FIN_WAIT2:  return L"FIN_WAIT2";
        case MIB_TCP_STATE_CLOSE_WAIT: return L"CLOSE_WAIT";
        case MIB_TCP_STATE_CLOSING:    return L"CLOSING";
        case MIB_TCP_STATE_LAST_ACK:   return L"LAST_ACK";
        case MIB_TCP_STATE_TIME_WAIT:  return L"TIME_WAIT";
        case MIB_TCP_STATE_DELETE_TCB: return L"DELETE_TCB";
        default: return L"UNKNOWN";
    }
}

static void fmt_ipv4(DWORD addr_net, wchar_t *out, size_t cap) {
    uint8_t b[4]; memcpy(b, &addr_net, 4);
    _snwprintf(out, cap, L"%u.%u.%u.%u", b[0], b[1], b[2], b[3]);
    out[cap - 1] = L'\0';
}

static void append_ip_sockaddr(wchar_t *dst, size_t dst_cap, const SOCKADDR *sa) {
    if (!sa) return;
    wchar_t tmp[96] = L"";
    if (sa->sa_family == AF_INET) {
        const struct sockaddr_in *in4 = (const struct sockaddr_in *)sa;
        fmt_ipv4(in4->sin_addr.S_un.S_addr, tmp, 96);
    } else if (sa->sa_family == AF_INET6) {
        const struct sockaddr_in6 *in6 = (const struct sockaddr_in6 *)sa;
        const uint16_t *w = (const uint16_t *)&in6->sin6_addr;
        _snwprintf(tmp, 96, L"%x:%x:%x:%x:%x:%x:%x:%x",
                   ntohs(w[0]), ntohs(w[1]), ntohs(w[2]), ntohs(w[3]),
                   ntohs(w[4]), ntohs(w[5]), ntohs(w[6]), ntohs(w[7]));
    }
    if (!tmp[0]) return;
    if (wdi_wcontains_ci(dst, tmp)) return;
    size_t len = wcslen(dst);
    _snwprintf(dst + len, dst_cap - len, L"%s%s", len ? L", " : L"", tmp);
    dst[dst_cap - 1] = L'\0';
}

typedef ULONG (WINAPI *PFN_GetAdaptersAddresses)(ULONG, ULONG, PVOID, PIP_ADAPTER_ADDRESSES, PULONG);
typedef DWORD (WINAPI *PFN_GetExtendedTcpTable)(PVOID, PDWORD, BOOL, ULONG, int, ULONG);
typedef DWORD (WINAPI *PFN_GetExtendedUdpTable)(PVOID, PDWORD, BOOL, ULONG, int, ULONG);

typedef struct {
    DWORD dwState;
    DWORD dwLocalAddr;
    DWORD dwLocalPort;
    DWORD dwRemoteAddr;
    DWORD dwRemotePort;
    DWORD dwOwningPid;
} WDI_MIB_TCPROW_OWNER_PID;
typedef struct { DWORD dwNumEntries; WDI_MIB_TCPROW_OWNER_PID table[1]; } WDI_MIB_TCPTABLE_OWNER_PID;

typedef struct {
    DWORD dwLocalAddr;
    DWORD dwLocalPort;
    DWORD dwOwningPid;
} WDI_MIB_UDPROW_OWNER_PID;
typedef struct { DWORD dwNumEntries; WDI_MIB_UDPROW_OWNER_PID table[1]; } WDI_MIB_UDPTABLE_OWNER_PID;

static int contains_any_ci(const wchar_t *hay, const wchar_t *const *needles) {
    if (!hay || !hay[0]) return 0;
    for (int i = 0; needles[i]; i++) {
        if (wdi_wcontains_ci(hay, needles[i])) return 1;
    }
    return 0;
}

int wdi_is_virtual_or_filter_adapter(DWORD if_type, const wchar_t *name, const wchar_t *desc, const wchar_t *status) {
    if (if_type == 24 || if_type == 53 || if_type == 131) return 1;
    if (status && wdi_wstreq_ci(status, L"NotPresent")) return 1;
    static const wchar_t *const NOISE[] = {
        L"Virtual", L"Filter", L"QoS", L"Packet Scheduler", L"WFP",
        L"LightWeight", L"Kernel Debug", L"\x5185\x6838\x8C03\x8BD5\x5668", /* 内核调试器 */
        L"Npcap", L"WinPcap", L"TAP", L"Wintun", L"Meta",
        L"Loopback", L"WAN Miniport", L"Hyper-V", L"Native MAC",
        NULL
    };
    if (contains_any_ci(name, NOISE) || contains_any_ci(desc, NOISE)) return 1;
    if (name && (wdi_wcontains_ci(name, L"\x672C\x5730\x8FDE\x63A5*") || /* 本地连接* */
                 wdi_wcontains_ci(name, L"Local Area Connection*"))) {
        return 1;
    }
    return 0;
}

static const wchar_t *map_if_type(DWORD t) {
    switch (t) {
        case 6:  return L"Ethernet";
        case 23: return L"PPP";
        case 24: return L"Loopback";
        case 53: return L"Virtual/Tunnel";
        case 71: return L"Wi-Fi (802.11)";
        case 131: return L"Tunnel";
        default: return L"Other";
    }
}

void wdi_collect_network(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    int got_adapters = 0;

    /* Dynamic GetAdaptersAddresses (XP SP1+ / Vista / 7 / 10 / 11; supports IPv4 + IPv6!) */
    HMODULE iph = GetModuleHandleW(L"iphlpapi.dll");
    if (!iph) iph = LoadLibraryW(L"iphlpapi.dll");
    PFN_GetAdaptersAddresses pGaa = iph
        ? (PFN_GetAdaptersAddresses)(void *)GetProcAddress(iph, "GetAdaptersAddresses")
        : NULL;

    if (pGaa) {
        ULONG buf_len = 16384;
        PIP_ADAPTER_ADDRESSES addrs = (PIP_ADAPTER_ADDRESSES)malloc(buf_len);
        if (addrs) {
            ULONG flags = GAA_FLAG_INCLUDE_PREFIX | 0x0080 /* GAA_FLAG_INCLUDE_GATEWAYS */ | 0x0100 /* GAA_FLAG_INCLUDE_ALL_INTERFACES */;
            ULONG rc = pGaa(AF_UNSPEC, flags, NULL, addrs, &buf_len);
            if (rc == ERROR_BUFFER_OVERFLOW) {
                free(addrs);
                addrs = (PIP_ADAPTER_ADDRESSES)malloc(buf_len);
                if (addrs) rc = pGaa(AF_UNSPEC, flags, NULL, addrs, &buf_len);
            }
            if (addrs && rc == NO_ERROR) {
                for (PIP_ADAPTER_ADDRESSES p = addrs; p && !*cancel; p = p->Next) {
                    WdiNetAdapter *na = WDI_PUSH(s->adapters, s->adapter_count, s->adapter_cap, WdiNetAdapter);
                    if (!na) break;
                    got_adapters = 1;
                    wdi_wcopy(na->name, 128, p->FriendlyName);
                    wdi_wcopy(na->desc, 160, p->Description);
                    wdi_wcopy(na->type_name, 32, map_if_type(p->IfType));
                    wdi_wcopy(na->status, 24,
                              p->OperStatus == IfOperStatusUp ? L"Up" :
                              (p->OperStatus == IfOperStatusDown ? L"Down" :
                              (p->OperStatus == IfOperStatusNotPresent ? L"NotPresent" : L"Other")));
                    na->mtu = (p->Mtu > 0 && p->Mtu < 1000000) ? p->Mtu : 0;
                    na->dhcp_enabled = (p->Flags & IP_ADAPTER_DHCP_ENABLED) ? 1 : 0;
                    if (p->PhysicalAddressLength == 6) {
                        _snwprintf(na->mac, 32, L"%02X:%02X:%02X:%02X:%02X:%02X",
                                   p->PhysicalAddress[0], p->PhysicalAddress[1], p->PhysicalAddress[2],
                                   p->PhysicalAddress[3], p->PhysicalAddress[4], p->PhysicalAddress[5]);
                    }
                    na->is_virtual_or_filter = wdi_is_virtual_or_filter_adapter(p->IfType, na->name, na->desc, na->status);
                    for (PIP_ADAPTER_UNICAST_ADDRESS u = p->FirstUnicastAddress; u; u = u->Next) {
                        if (u->Address.lpSockaddr->sa_family == AF_INET)
                            append_ip_sockaddr(na->ipv4, 160, u->Address.lpSockaddr);
                        else if (u->Address.lpSockaddr->sa_family == AF_INET6)
                            append_ip_sockaddr(na->ipv6, 220, u->Address.lpSockaddr);
                    }
                    for (PIP_ADAPTER_DNS_SERVER_ADDRESS d = p->FirstDnsServerAddress; d; d = d->Next) {
                        append_ip_sockaddr(na->dns, 160, d->Address.lpSockaddr);
                    }
                    /* Link speed & rx/tx bytes via GetIfEntry (XP safe!) */
                    MIB_IFROW ifr; memset(&ifr, 0, sizeof(ifr));
                    ifr.dwIndex = p->IfIndex;
                    if (GetIfEntry(&ifr) == NO_ERROR) {
                        na->speed_bps = ifr.dwSpeed;
                        na->rx_bytes = ifr.dwInOctets;
                        na->tx_bytes = ifr.dwOutOctets;
                    }
                }
            }
            if (addrs) free(addrs);
        }
    }

    /* Supplement gateways via GetAdaptersInfo (works on Win2000 / XP / Win7 / 10 / 11!) */
    ULONG ilen = 16384;
    PIP_ADAPTER_INFO info = (PIP_ADAPTER_INFO)malloc(ilen);
    if (info) {
        DWORD rc = GetAdaptersInfo(info, &ilen);
        if (rc == ERROR_BUFFER_OVERFLOW) {
            free(info); info = (PIP_ADAPTER_INFO)malloc(ilen);
            if (info) rc = GetAdaptersInfo(info, &ilen);
        }
        if (info && rc == NO_ERROR) {
            for (PIP_ADAPTER_INFO p = info; p; p = p->Next) {
                wchar_t desc_w[160]; wdi_wcopy_a(desc_w, 160, p->Description);
                wchar_t gw_w[64]; wdi_wcopy_a(gw_w, 64, p->GatewayList.IpAddress.String);
                if (gw_w[0] && wcscmp(gw_w, L"0.0.0.0") != 0) {
                    int matched = 0;
                    for (size_t i = 0; i < s->adapter_count; i++) {
                        if (wdi_wstreq_ci(s->adapters[i].desc, desc_w)) {
                            if (!s->adapters[i].gateway[0]) wdi_wcopy(s->adapters[i].gateway, 160, gw_w);
                            matched = 1;
                            break;
                        }
                    }
                    if (!matched && !got_adapters) {
                        WdiNetAdapter *na = WDI_PUSH(s->adapters, s->adapter_count, s->adapter_cap, WdiNetAdapter);
                        if (na) {
                            wdi_wcopy(na->name, 128, desc_w);
                            wdi_wcopy(na->desc, 160, desc_w);
                            wdi_wcopy(na->gateway, 160, gw_w);
                            wdi_wcopy_a(na->ipv4, 160, p->IpAddressList.IpAddress.String);
                            wdi_wcopy(na->status, 24, L"Up");
                            na->dhcp_enabled = p->DhcpEnabled ? 1 : 0;
                        }
                    }
                }
            }
        }
        if (info) free(info);
    }

    /* Active TCP / UDP connections (dynamic GetExtendedTcpTable XP SP2+ / Vista+, fallback GetTcpTable) */
    PFN_GetExtendedTcpTable pTcp = iph ? (PFN_GetExtendedTcpTable)(void *)GetProcAddress(iph, "GetExtendedTcpTable") : NULL;
    PFN_GetExtendedUdpTable pUdp = iph ? (PFN_GetExtendedUdpTable)(void *)GetProcAddress(iph, "GetExtendedUdpTable") : NULL;
    if (pTcp) {
        DWORD sz = 0;
        pTcp(NULL, &sz, TRUE, AF_INET, 5 /* TCP_TABLE_OWNER_PID_ALL */, 0);
        if (sz > 0 && sz < 8 * 1024 * 1024) {
            WDI_MIB_TCPTABLE_OWNER_PID *tbl = (WDI_MIB_TCPTABLE_OWNER_PID *)malloc(sz);
            if (tbl && pTcp(tbl, &sz, TRUE, AF_INET, 5, 0) == NO_ERROR) {
                DWORD limit = tbl->dwNumEntries > 400 ? 400 : tbl->dwNumEntries;
                for (DWORD i = 0; i < limit && !*cancel; i++) {
                    WDI_MIB_TCPROW_OWNER_PID *r = &tbl->table[i];
                    WdiNetConn *c = WDI_PUSH(s->conns, s->conn_count, s->conn_cap, WdiNetConn);
                    if (!c) break;
                    wdi_wcopy(c->proto, 8, L"TCP");
                    wchar_t la[32], ra[32];
                    fmt_ipv4(r->dwLocalAddr, la, 32);
                    fmt_ipv4(r->dwRemoteAddr, ra, 32);
                    _snwprintf(c->local_ep, 64, L"%s:%u", la, ntohs((u_short)r->dwLocalPort));
                    _snwprintf(c->remote_ep, 64, L"%s:%u", ra, ntohs((u_short)r->dwRemotePort));
                    wdi_wcopy(c->state, 24, tcp_state_name(r->dwState));
                    c->pid = r->dwOwningPid;
                    lookup_pid_info(c->pid, c->proc_name, 64, c->proc_path, MAX_PATH);
                }
            }
            if (tbl) free(tbl);
        }
    } else {
        DWORD sz = 0;
        GetTcpTable(NULL, &sz, TRUE);
        if (sz > 0 && sz < 4 * 1024 * 1024) {
            PMIB_TCPTABLE tbl = (PMIB_TCPTABLE)malloc(sz);
            if (tbl && GetTcpTable(tbl, &sz, TRUE) == NO_ERROR) {
                DWORD limit = tbl->dwNumEntries > 200 ? 200 : tbl->dwNumEntries;
                for (DWORD i = 0; i < limit; i++) {
                    WdiNetConn *c = WDI_PUSH(s->conns, s->conn_count, s->conn_cap, WdiNetConn);
                    if (!c) break;
                    wdi_wcopy(c->proto, 8, L"TCP");
                    wchar_t la[32], ra[32];
                    fmt_ipv4(tbl->table[i].dwLocalAddr, la, 32);
                    fmt_ipv4(tbl->table[i].dwRemoteAddr, ra, 32);
                    _snwprintf(c->local_ep, 64, L"%s:%u", la, ntohs((u_short)tbl->table[i].dwLocalPort));
                    _snwprintf(c->remote_ep, 64, L"%s:%u", ra, ntohs((u_short)tbl->table[i].dwRemotePort));
                    wdi_wcopy(c->state, 24, tcp_state_name(tbl->table[i].dwState));
                }
            }
            if (tbl) free(tbl);
        }
    }

    if (pUdp) {
        DWORD sz = 0;
        pUdp(NULL, &sz, TRUE, AF_INET, 1 /* UDP_TABLE_OWNER_PID */, 0);
        if (sz > 0 && sz < 4 * 1024 * 1024) {
            WDI_MIB_UDPTABLE_OWNER_PID *tbl = (WDI_MIB_UDPTABLE_OWNER_PID *)malloc(sz);
            if (tbl && pUdp(tbl, &sz, TRUE, AF_INET, 1, 0) == NO_ERROR) {
                DWORD limit = tbl->dwNumEntries > 200 ? 200 : tbl->dwNumEntries;
                for (DWORD i = 0; i < limit && !*cancel; i++) {
                    WdiNetConn *c = WDI_PUSH(s->conns, s->conn_count, s->conn_cap, WdiNetConn);
                    if (!c) break;
                    wdi_wcopy(c->proto, 8, L"UDP");
                    wchar_t la[32]; fmt_ipv4(tbl->table[i].dwLocalAddr, la, 32);
                    _snwprintf(c->local_ep, 64, L"%s:%u", la, ntohs((u_short)tbl->table[i].dwLocalPort));
                    wdi_wcopy(c->remote_ep, 64, L"*:*");
                    wdi_wcopy(c->state, 24, L"LISTENING");
                    c->pid = tbl->table[i].dwOwningPid;
                    lookup_pid_info(c->pid, c->proc_name, 64, c->proc_path, MAX_PATH);
                }
            }
            if (tbl) free(tbl);
        }
    }

    /* Proxy & Firewall (XP + Vista/7/10/11 registry keys) */
    DWORD pe = 0;
    if (wdi_reg_read_dword(HKEY_CURRENT_USER,
            L"Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings",
            L"ProxyEnable", 0, &pe)) {
        s->sys_proxy_enabled = pe ? 1 : 0;
    }
    wdi_reg_read_str(HKEY_CURRENT_USER,
        L"Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings",
        L"ProxyServer", 0, s->sys_proxy_server, 160);

    DWORD fw_val = 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Services\\SharedAccess\\Parameters\\FirewallPolicy\\DomainProfile", L"EnableFirewall", 0, &fw_val))
        s->fw_domain = fw_val ? 1 : 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Services\\SharedAccess\\Parameters\\FirewallPolicy\\StandardProfile", L"EnableFirewall", 0, &fw_val))
        s->fw_private = fw_val ? 1 : 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Services\\SharedAccess\\Parameters\\FirewallPolicy\\PublicProfile", L"EnableFirewall", 0, &fw_val))
        s->fw_public = fw_val ? 1 : 0;

    /* Count active hosts entries (read-only) */
    wchar_t sysdir[MAX_PATH], hosts[MAX_PATH];
    if (GetSystemDirectoryW(sysdir, MAX_PATH)) {
        _snwprintf(hosts, MAX_PATH, L"%s\\drivers\\etc\\hosts", sysdir);
        wchar_t *ht = NULL; size_t hlen = 0;
        if (wdi_read_text_file_auto(hosts, &ht, &hlen, NULL) && ht) {
            int cnt = 0;
            wchar_t *tok_ctx = NULL;
            wchar_t *line = wcstok(ht, L"\r\n", &tok_ctx);
            while (line) {
                wdi_wtrim(line);
                if (line[0] && line[0] != L'#') cnt++;
                line = wcstok(NULL, L"\r\n", &tok_ctx);
            }
            s->hosts_entry_count = cnt;
            free(ht);
        }
    }

    /* Dynamic WLAN enrichment via wlanapi.dll (XP SP3+ / Vista / Win7 / Win10 / Win11; zero static import) */
    HMODULE wlan = LoadLibraryW(L"wlanapi.dll");
    if (wlan) {
        typedef DWORD (WINAPI *PFN_WlanOpen)(DWORD, PVOID, PDWORD, PHANDLE);
        typedef DWORD (WINAPI *PFN_WlanClose)(HANDLE, PVOID);
        typedef DWORD (WINAPI *PFN_WlanFree)(PVOID);
        typedef DWORD (WINAPI *PFN_WlanEnum)(HANDLE, PVOID, PVOID *);
        typedef DWORD (WINAPI *PFN_WlanQuery)(HANDLE, const GUID *, DWORD, PVOID, PDWORD, PVOID *, PVOID);
        typedef struct { GUID guid; WCHAR desc[256]; DWORD state; } WDI_WLAN_IF;
        typedef struct { DWORD num; DWORD idx; WDI_WLAN_IF items[1]; } WDI_WLAN_LIST;
        typedef struct { ULONG len; UCHAR ssid[32]; } WDI_DOT11_SSID;
        typedef struct { WDI_DOT11_SSID ssid; DWORD bss; UCHAR bssid[6]; UCHAR pad[2]; DWORD phy; ULONG phy_idx; ULONG signal; ULONG rx; ULONG tx; } WDI_WLAN_ASSOC;
        typedef struct { DWORD state; DWORD mode; WCHAR profile[256]; WDI_WLAN_ASSOC assoc; } WDI_WLAN_CONN;

        PFN_WlanOpen pOpen = (PFN_WlanOpen)(void *)GetProcAddress(wlan, "WlanOpenHandle");
        PFN_WlanClose pClose = (PFN_WlanClose)(void *)GetProcAddress(wlan, "WlanCloseHandle");
        PFN_WlanFree pFree = (PFN_WlanFree)(void *)GetProcAddress(wlan, "WlanFreeMemory");
        PFN_WlanEnum pEnum = (PFN_WlanEnum)(void *)GetProcAddress(wlan, "WlanEnumInterfaces");
        PFN_WlanQuery pQuery = (PFN_WlanQuery)(void *)GetProcAddress(wlan, "WlanQueryInterface");
        HANDLE hwlan = NULL; DWORD neg = 0;
        if (pOpen && pClose && pFree && pEnum && pQuery && pOpen(2, NULL, &neg, &hwlan) == ERROR_SUCCESS && hwlan) {
            WDI_WLAN_LIST *wlist = NULL;
            if (pEnum(hwlan, NULL, (PVOID *)&wlist) == ERROR_SUCCESS && wlist) {
                for (DWORD wi = 0; wi < wlist->num; wi++) {
                    if (wlist->items[wi].state != 1 /* wlan_interface_state_connected */) continue;
                    DWORD sz = 0; WDI_WLAN_CONN *wc = NULL;
                    if (pQuery(hwlan, &wlist->items[wi].guid, 7 /* current_connection */, NULL, &sz, (PVOID *)&wc, NULL) == ERROR_SUCCESS && wc) {
                        for (size_t ai = 0; ai < s->adapter_count; ai++) {
                            if (wdi_wcontains_ci(s->adapters[ai].desc, wlist->items[wi].desc) ||
                                wdi_wcontains_ci(wlist->items[wi].desc, s->adapters[ai].desc)) {
                                char sa[36]; size_t sl = wc->assoc.ssid.len > 32 ? 32 : wc->assoc.ssid.len;
                                memcpy(sa, wc->assoc.ssid.ssid, sl); sa[sl] = '\0';
                                wdi_wcopy_a(s->adapters[ai].wlan_ssid, 64, sa);
                                _snwprintf(s->adapters[ai].wlan_bssid, 32, L"%02X:%02X:%02X:%02X:%02X:%02X",
                                           wc->assoc.bssid[0], wc->assoc.bssid[1], wc->assoc.bssid[2],
                                           wc->assoc.bssid[3], wc->assoc.bssid[4], wc->assoc.bssid[5]);
                                s->adapters[ai].wlan_signal = (int)wc->assoc.signal;
                                s->adapters[ai].wlan_rx_mbps = (int)(wc->assoc.rx / 1000);
                                s->adapters[ai].wlan_tx_mbps = (int)(wc->assoc.tx / 1000);
                                const wchar_t *ph = wc->assoc.phy == 10 ? L"Wi-Fi 6 (802.11ax)" :
                                                    (wc->assoc.phy == 8 ? L"Wi-Fi 5 (802.11ac)" :
                                                    (wc->assoc.phy == 7 ? L"Wi-Fi 4 (802.11n)" : L"802.11"));
                                wdi_wcopy(s->adapters[ai].wlan_phy, 32, ph);
                                break;
                            }
                        }
                        pFree(wc);
                    }
                }
                pFree(wlist);
            }
            pClose(hwlan, NULL);
        }
        FreeLibrary(wlan);
    }

    s->modules[9].status = s->adapter_count > 0 ? WDI_ST_SUCCESS : WDI_ST_PARTIAL;
    wdi_wcopy(s->modules[9].source, 128, L"IPHLPAPI(Dynamic) + WLAN(Dynamic) + Toolhelp32 + Registry");
}
