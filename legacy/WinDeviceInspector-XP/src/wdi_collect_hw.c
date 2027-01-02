#include "wdi_collect.h"
#include <setupapi.h>
#include <cfgmgr32.h>
#include <winioctl.h>
#include <mmsystem.h>
#include <objbase.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

/* ---------------- Helper: PCIe Link Formatting ---------------- */
void wdi_format_pcie_link(DWORD cur_speed, DWORD cur_width, DWORD max_speed, DWORD max_width,
                          int has_cs, int has_cw, int has_ms, int has_mw,
                          wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    out[0] = L'\0';
    if (!has_cs && !has_cw && !has_ms && !has_mw) return;

    wchar_t cg[16], mg[16], cw[16], mw[16];
    if (has_cs) _snwprintf(cg, 16, L"Gen%lu", (unsigned long)cur_speed); else wdi_wcopy(cg, 16, L"Gen?");
    if (has_ms) _snwprintf(mg, 16, L"Gen%lu", (unsigned long)max_speed); else wdi_wcopy(mg, 16, L"Gen?");
    if (has_cw) _snwprintf(cw, 16, L"%lu", (unsigned long)cur_width); else wdi_wcopy(cw, 16, L"?");
    if (has_mw) _snwprintf(mw, 16, L"%lu", (unsigned long)max_width); else wdi_wcopy(mw, 16, L"?");

    int down = (has_cs && has_ms && cur_speed < max_speed) ||
               (has_cw && has_mw && cur_width < max_width);
    if (has_ms || has_mw) {
        _snwprintf(out, out_cap, L"PCIe %s x%s (Max %s x%s)%s",
                   cg, cw, mg, mw, down ? L" [Downgraded]" : L"");
    } else {
        _snwprintf(out, out_cap, L"PCIe %s x%s", cg, cw);
    }
    out[out_cap - 1] = L'\0';
}

/* Dynamic CM_Get_DevNode_PropertyW (Vista+) for PCIe Link info */
typedef struct {
    GUID fmtid;
    ULONG pid;
} WDI_DEVPROPKEY;
typedef CONFIGRET (WINAPI *PFN_CM_Get_DevNode_PropertyW)(DEVINST, const WDI_DEVPROPKEY *, ULONG *, PBYTE, PULONG, ULONG);

static int query_devnode_u32_prop(DEVINST dev, const GUID *fmtid, ULONG pid, DWORD *out_val) {
    HMODULE cfg = GetModuleHandleW(L"cfgmgr32.dll");
    if (!cfg) cfg = LoadLibraryW(L"cfgmgr32.dll");
    if (!cfg) return 0;
    PFN_CM_Get_DevNode_PropertyW fn = (PFN_CM_Get_DevNode_PropertyW)(void *)GetProcAddress(cfg, "CM_Get_DevNode_PropertyW");
    if (!fn) return 0;
    WDI_DEVPROPKEY key;
    key.fmtid = *fmtid;
    key.pid = pid;
    ULONG ptype = 0, sz = sizeof(DWORD);
    BYTE buf[16];
    memset(buf, 0, sizeof(buf));
    if (fn(dev, &key, &ptype, buf, &sz, 0) == CR_SUCCESS && sz >= 4) {
        DWORD v = 0;
        memcpy(&v, buf, 4);
        *out_val = v;
        return 1;
    }
    return 0;
}

static void get_pcie_summary_for_inst(const wchar_t *instance_id, wchar_t *out, size_t out_cap) {
    out[0] = L'\0';
    if (!instance_id || !instance_id[0]) return;
    DEVINST dev = 0;
    if (CM_Locate_DevNodeW(&dev, (DEVINSTID_W)instance_id, CM_LOCATE_DEVNODE_NORMAL) != CR_SUCCESS)
        return;
    /* Microsoft devpkey.h: CurrentLinkSpeed=9, CurrentLinkWidth=10, MaxLinkSpeed=11, MaxLinkWidth=12 */
    static const GUID PCI_GUID = { 0x3ab22e31,0x8264,0x4b4e,{0x9a,0xf5,0xa8,0xd2,0xd8,0xe3,0x3e,0x62} };
    DWORD cs = 0, cw = 0, ms = 0, mw = 0;
    int hcs = query_devnode_u32_prop(dev, &PCI_GUID, 9, &cs);
    int hcw = query_devnode_u32_prop(dev, &PCI_GUID, 10, &cw);
    int hms = query_devnode_u32_prop(dev, &PCI_GUID, 11, &ms);
    int hmw = query_devnode_u32_prop(dev, &PCI_GUID, 12, &mw);
    wdi_format_pcie_link(cs, cw, ms, mw, hcs, hcw, hms, hmw, out, out_cap);
}

/* ---------------- SMBIOS Parser (Type 0/1/2/17) ---------------- */
static const char *smbios_get_str(const uint8_t *struct_start, size_t struct_len, size_t total_avail, uint8_t idx) {
    if (idx == 0) return "";
    size_t pos = struct_len;
    uint8_t cur = 1;
    while (pos < total_avail) {
        if (struct_start[pos] == 0) break;
        const char *s = (const char *)(struct_start + pos);
        size_t max_len = total_avail - pos;
        size_t slen = 0;
        while (slen < max_len && s[slen] != '\0') slen++;
        if (cur == idx) return s;
        pos += slen + 1;
        cur++;
    }
    return "";
}

int wdi_parse_smbios_table(const uint8_t *buf, size_t len, WdiSnapshot *snap) {
    if (!buf || len < 8 || !snap) return 0;
    size_t off = 0;
    int found = 0;
    while (off + 4 <= len) {
        uint8_t type = buf[off];
        uint8_t slen = buf[off + 1];
        if (slen < 4 || off + slen > len) break;
        const uint8_t *st = buf + off;
        size_t avail = len - off;

        /* Find end of string-set (double NUL) */
        size_t next = off + slen;
        while (next + 1 < len && !(buf[next] == 0 && buf[next + 1] == 0)) next++;
        if (next + 1 >= len) break;
        next += 2;

        if (type == 0 && slen >= 0x12) { /* BIOS Info */
            const char *v = smbios_get_str(st, slen, avail, st[4]);
            const char *ver = smbios_get_str(st, slen, avail, st[5]);
            const char *dt = smbios_get_str(st, slen, avail, st[8]);
            if (v[0] && !snap->basic.bios_vendor[0]) wdi_wcopy_a(snap->basic.bios_vendor, 96, v);
            if (ver[0] && !snap->basic.bios_version[0]) wdi_wcopy_a(snap->basic.bios_version, 96, ver);
            if (dt[0] && !snap->basic.bios_date[0]) wdi_wcopy_a(snap->basic.bios_date, 48, dt);
            found = 1;
        } else if (type == 1 && slen >= 0x08) { /* System Info */
            const char *mfr = smbios_get_str(st, slen, avail, st[4]);
            const char *prd = smbios_get_str(st, slen, avail, st[5]);
            const char *ser = smbios_get_str(st, slen, avail, st[7]);
            if (mfr[0]) wdi_wcopy_a(snap->basic.sys_manufacturer, 96, mfr);
            if (prd[0]) wdi_wcopy_a(snap->basic.sys_product, 96, prd);
            if (ser[0]) wdi_wcopy_a(snap->basic.sys_serial, 96, ser);
            found = 1;
        } else if (type == 2 && slen >= 0x08) { /* Baseboard */
            const char *mfr = smbios_get_str(st, slen, avail, st[4]);
            const char *prd = smbios_get_str(st, slen, avail, st[5]);
            const char *ver = smbios_get_str(st, slen, avail, st[6]);
            const char *ser = smbios_get_str(st, slen, avail, st[7]);
            if (mfr[0]) wdi_wcopy_a(snap->basic.mobo_vendor, 96, mfr);
            if (prd[0]) wdi_wcopy_a(snap->basic.mobo_product, 96, prd);
            if (ver[0]) wdi_wcopy_a(snap->basic.mobo_version, 64, ver);
            if (ser[0]) wdi_wcopy_a(snap->basic.mobo_serial, 96, ser);
            found = 1;
        } else if (type == 17 && slen >= 0x15) { /* Memory Device (DIMM) */
            uint16_t raw_size = (uint16_t)(st[0x0C] | (st[0x0D] << 8));
            if (raw_size != 0 && raw_size != 0xFFFF) {
                unsigned long long bytes = 0;
                if (raw_size == 0x7FFF && slen >= 0x20) {
                    uint32_t ext_mb = (uint32_t)st[0x1C] | ((uint32_t)st[0x1D] << 8) |
                                      ((uint32_t)st[0x1E] << 16) | ((uint32_t)st[0x1F] << 24);
                    bytes = (unsigned long long)(ext_mb & 0x7FFFFFFFu) * 1048576ULL;
                } else if (raw_size & 0x8000) {
                    bytes = (unsigned long long)(raw_size & 0x7FFFu) * 1024ULL;
                } else {
                    bytes = (unsigned long long)raw_size * 1048576ULL;
                }
                WdiDimmInfo *d = WDI_PUSH(snap->dimms, snap->dimm_count, snap->dimm_cap, WdiDimmInfo);
                if (d) {
                    d->capacity_bytes = bytes;
                    wdi_wcopy_a(d->slot, 48, smbios_get_str(st, slen, avail, st[0x10]));
                    wdi_wcopy_a(d->bank, 48, smbios_get_str(st, slen, avail, st[0x11]));
                    if (slen >= 0x1B) {
                        wdi_wcopy_a(d->manufacturer, 64, smbios_get_str(st, slen, avail, st[0x17]));
                        wdi_wcopy_a(d->serial, 64, smbios_get_str(st, slen, avail, st[0x18]));
                        wdi_wcopy_a(d->part_number, 64, smbios_get_str(st, slen, avail, st[0x1A]));
                        wdi_wtrim(d->manufacturer);
                        wdi_wtrim(d->part_number);
                    }
                    uint8_t mem_type = st[0x12];
                    const wchar_t *tname = L"Unknown";
                    switch (mem_type) {
                        case 0x12: tname = L"DDR"; break;
                        case 0x13: tname = L"DDR2"; break;
                        case 0x18: tname = L"DDR3"; break;
                        case 0x1A: tname = L"DDR4"; break;
                        case 0x1B: tname = L"LPDDR"; break;
                        case 0x1C: tname = L"LPDDR2"; break;
                        case 0x1D: tname = L"LPDDR3"; break;
                        case 0x1E: tname = L"LPDDR4"; break;
                        case 0x22: tname = L"DDR5"; break;
                        case 0x23: tname = L"LPDDR5"; break;
                        default: break;
                    }
                    wdi_wcopy(d->type_name, 32, tname);
                    if (slen >= 0x17) {
                        d->speed_mhz = (DWORD)(st[0x15] | (st[0x16] << 8));
                    }
                    if (slen >= 0x22) {
                        uint16_t cfg_spd = (uint16_t)(st[0x20] | (st[0x21] << 8));
                        if (cfg_spd > 0 && cfg_spd < 0xFFFF) d->speed_mhz = cfg_spd;
                    }
                    if (slen >= 0x28) {
                        uint16_t mv = (uint16_t)(st[0x26] | (st[0x27] << 8));
                        if (mv > 0 && mv < 10000) d->voltage_mv = mv;
                    }
                }
                found = 1;
            }
        } else if (type == 127) {
            break;
        }
        off = next;
    }
    return found;
}

/* Dynamic GetSystemFirmwareTable (Windows Server 2003 / XP x64 / Vista / 7 / 10 / 11) */
typedef UINT (WINAPI *PFN_GetSystemFirmwareTable)(DWORD, DWORD, PVOID, DWORD);
typedef void (WINAPI *PFN_GetNativeSystemInfo)(LPSYSTEM_INFO);
typedef BOOL (WINAPI *PFN_GlobalMemoryStatusEx)(LPMEMORYSTATUSEX);
typedef BOOL (WINAPI *PFN_GetFirmwareType)(DWORD *);

void wdi_collect_basic_cpu_mobo(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    DWORD cn_len = 64;
    if (!GetComputerNameW(s->basic.computer_name, &cn_len))
        wdi_wcopy(s->basic.computer_name, 64, L"UNKNOWN-HOST");

    WdiOsVersion ov;
    wdi_get_real_os_version(&ov);
    s->basic.os_major = ov.major;
    s->basic.os_minor = ov.minor;
    s->basic.os_build = ov.build;
    wdi_wcopy(s->basic.os_csd, 128, ov.csd);
    wdi_wcopy(s->basic.os_arch, 24, ov.is_64bit_os ? L"x64 (64-bit)" : L"x86 (32-bit)");

    REGSAM v64 = ov.is_64bit_os ? KEY_WOW64_64KEY : 0;
    wchar_t raw_prod[160] = L"";
    if (!wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                          L"ProductName", v64, raw_prod, 160)) {
        _snwprintf(raw_prod, 160, L"Microsoft Windows %lu.%lu (Build %lu)",
                   (unsigned long)ov.major, (unsigned long)ov.minor, (unsigned long)ov.build);
    }
    wdi_normalize_os_product_name(raw_prod, ov.build, s->basic.os_product, 160);
    if (!wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                          L"DisplayVersion", v64, s->basic.os_display_ver, 48)) {
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                         L"ReleaseId", v64, s->basic.os_display_ver, 48);
    }
    wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                       L"UBR", v64, &s->basic.os_ubr);

    DWORD inst_ts = 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows NT\\CurrentVersion",
                           L"InstallDate", v64, &inst_ts) && inst_ts > 0) {
        ULONGLONG ull = ((ULONGLONG)inst_ts + 11644473600ULL) * 10000000ULL;
        FILETIME ft; ft.dwLowDateTime = (DWORD)ull; ft.dwHighDateTime = (DWORD)(ull >> 32);
        wdi_fmt_filetime_local(&ft, s->basic.os_install_date, 48);
    }

    TIME_ZONE_INFORMATION tzi;
    if (GetTimeZoneInformation(&tzi) != TIME_ZONE_ID_INVALID) {
        wdi_wcopy(s->basic.timezone_name, 96, tzi.StandardName);
    }
    GetLocaleInfoW(LOCALE_USER_DEFAULT, 0x0000005c /* LOCALE_SNAME (Vista+) */, s->basic.locale_name, 64);
    if (!s->basic.locale_name[0]) {
        GetLocaleInfoW(LOCALE_USER_DEFAULT, LOCALE_SABBREVLANGNAME, s->basic.locale_name, 64);
    }

    /* Uptime via XP-safe GetTickCount (note: wraps every 49.7 days on XP) */
    DWORD ticks = GetTickCount();
    DWORD secs = ticks / 1000;
    DWORD days = secs / 86400;
    DWORD hrs = (secs % 86400) / 3600;
    DWORD mins = (secs % 3600) / 60;
    _snwprintf(s->basic.uptime_text, 64, L"%lud %02luh %02lum",
               (unsigned long)days, (unsigned long)hrs, (unsigned long)mins);
    FILETIME ft_now; GetSystemTimeAsFileTime(&ft_now);
    ULONGLONG now_ull = ((ULONGLONG)ft_now.dwHighDateTime << 32) | ft_now.dwLowDateTime;
    ULONGLONG boot_ull = now_ull - (ULONGLONG)ticks * 10000ULL;
    FILETIME ft_boot; ft_boot.dwLowDateTime = (DWORD)boot_ull; ft_boot.dwHighDateTime = (DWORD)(boot_ull >> 32);
    wdi_fmt_filetime_local(&ft_boot, s->basic.boot_time_text, 48);

    /* CPU from Registry (works identically on Win2000 / XP / Vista / 7 / 10 / 11) */
    wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0",
                     L"ProcessorNameString", 0, s->basic.cpu_name, 128);
    wdi_wtrim(s->basic.cpu_name);
    wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0",
                     L"VendorIdentifier", 0, s->basic.cpu_vendor, 48);
    wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0",
                     L"Identifier", 0, s->basic.cpu_identifier, 128);
    wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\CentralProcessor\\0",
                       L"~MHz", 0, &s->basic.cpu_mhz);
    if (!s->basic.cpu_name[0]) wdi_wcopy(s->basic.cpu_name, 128, s->basic.cpu_identifier);

    SYSTEM_INFO si; memset(&si, 0, sizeof(si));
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    PFN_GetNativeSystemInfo pGnsi = k32 ? (PFN_GetNativeSystemInfo)(void *)GetProcAddress(k32, "GetNativeSystemInfo") : NULL;
    if (pGnsi) pGnsi(&si); else GetSystemInfo(&si);
    s->basic.cpu_logical_cores = si.dwNumberOfProcessors;

    /* Memory status (GlobalMemoryStatusEx dynamic with XP/2000 safe fallback) */
    PFN_GlobalMemoryStatusEx pGmse = k32 ? (PFN_GlobalMemoryStatusEx)(void *)GetProcAddress(k32, "GlobalMemoryStatusEx") : NULL;
    MEMORYSTATUSEX msx; memset(&msx, 0, sizeof(msx)); msx.dwLength = sizeof(msx);
    if (pGmse && pGmse(&msx)) {
        s->basic.ram_total_bytes = msx.ullTotalPhys;
        s->basic.ram_avail_bytes = msx.ullAvailPhys;
        s->basic.mem_load_percent = msx.dwMemoryLoad;
    } else {
        MEMORYSTATUS ms; memset(&ms, 0, sizeof(ms)); ms.dwLength = sizeof(ms);
        GlobalMemoryStatus(&ms);
        s->basic.ram_total_bytes = ms.dwTotalPhys;
        s->basic.ram_avail_bytes = ms.dwAvailPhys;
        s->basic.mem_load_percent = ms.dwMemoryLoad;
    }

    /* Firmware Mode (Vista+ / Win8+) */
    PFN_GetFirmwareType pFw = k32 ? (PFN_GetFirmwareType)(void *)GetProcAddress(k32, "GetFirmwareType") : NULL;
    DWORD fw_type = 0;
    if (pFw && pFw(&fw_type)) {
        wdi_wcopy(s->basic.firmware_mode, 32, fw_type == 2 ? L"UEFI" : (fw_type == 1 ? L"Legacy BIOS" : L"Unknown"));
    } else {
        wdi_wcopy(s->basic.firmware_mode, 32, ov.major <= 5 ? L"Legacy BIOS (XP)" : L"Unknown");
    }

    /* SMBIOS raw table (dynamic; works on XP x64/2003/Vista/7/10/11) */
    int smbios_ok = 0;
    PFN_GetSystemFirmwareTable pGsft = k32 ? (PFN_GetSystemFirmwareTable)(void *)GetProcAddress(k32, "GetSystemFirmwareTable") : NULL;
    if (pGsft) {
        DWORD sz = pGsft(0x52534D42u /* 'RSMB' */, 0, NULL, 0);
        if (sz > 8 && sz < 1024 * 1024) {
            uint8_t *buf = (uint8_t *)malloc(sz);
            if (buf) {
                DWORD got = pGsft(0x52534D42u /* 'RSMB' */, 0, buf, sz);
                if (got > 8) {
                    /* RawSMBIOSData header is 8 bytes */
                    uint32_t tbl_len = (uint32_t)buf[4] | ((uint32_t)buf[5] << 8) |
                                       ((uint32_t)buf[6] << 16) | ((uint32_t)buf[7] << 24);
                    if (tbl_len > got - 8) tbl_len = got - 8;
                    smbios_ok = wdi_parse_smbios_table(buf + 8, tbl_len, s);
                }
                free(buf);
            }
        }
    }

    /* Fallback Registry BIOS keys (works on 32-bit Windows XP!) */
    if (!s->basic.mobo_vendor[0])
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\BIOS", L"BaseBoardManufacturer", 0, s->basic.mobo_vendor, 96);
    if (!s->basic.mobo_product[0])
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\BIOS", L"BaseBoardProduct", 0, s->basic.mobo_product, 96);
    if (!s->basic.bios_vendor[0])
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\BIOS", L"BIOSVendor", 0, s->basic.bios_vendor, 96);
    if (!s->basic.bios_version[0]) {
        if (!wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\BIOS", L"BIOSVersion", 0, s->basic.bios_version, 96)) {
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System", L"SystemBiosVersion", 0, s->basic.bios_version, 96);
        }
    }
    if (!s->basic.bios_date[0]) {
        if (!wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System\\BIOS", L"BIOSReleaseDate", 0, s->basic.bios_date, 48)) {
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"HARDWARE\\DESCRIPTION\\System", L"SystemBiosDate", 0, s->basic.bios_date, 48);
        }
    }

    /* Record module statuses for Ch01, Ch02, Ch04, Ch05 */
    s->modules[0].status = WDI_ST_SUCCESS;
    wdi_wcopy(s->modules[0].source, 128, L"RtlGetVersion + Registry + Kernel32");
    s->modules[1].status = s->basic.cpu_name[0] ? WDI_ST_SUCCESS : WDI_ST_PARTIAL;
    wdi_wcopy(s->modules[1].source, 128, L"Registry(CentralProcessor\\0) + GetNativeSystemInfo");
    s->modules[3].status = (s->basic.mobo_product[0] || s->basic.bios_version[0]) ? (smbios_ok ? WDI_ST_SUCCESS : WDI_ST_PARTIAL) : WDI_ST_UNAVAILABLE;
    wdi_wcopy(s->modules[3].source, 128, smbios_ok ? L"GetSystemFirmwareTable(RSMB) + Registry" : L"Registry(System\\BIOS)");
    s->modules[4].status = s->dimm_count > 0 ? WDI_ST_SUCCESS : (s->basic.ram_total_bytes > 0 ? WDI_ST_PARTIAL : WDI_ST_FAILED);
    wdi_wcopy(s->modules[4].source, 128, s->dimm_count > 0 ? L"SMBIOS Type17 + GlobalMemoryStatusEx" : L"GlobalMemoryStatusEx (SMBIOS unavailable on 32-bit XP)");
}

/* ---------------- Helper: Read GPU Registry Class Properties ---------------- */
static unsigned long long read_gpu_vram_from_class_key(const wchar_t *driver_key) {
    if (!driver_key || !driver_key[0]) return 0;
    wchar_t path[256];
    _snwprintf(path, 256, L"SYSTEM\\CurrentControlSet\\Control\\Class\\%s", driver_key);
    path[255] = L'\0';
    HKEY hk = NULL;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, path, 0, KEY_READ, &hk) != ERROR_SUCCESS) return 0;
    unsigned long long res = 0;
    DWORD type = 0, cb = 16;
    uint8_t buf[16]; memset(buf, 0, sizeof(buf));
    if (RegQueryValueExW(hk, L"HardwareInformation.qwMemorySize", NULL, &type, buf, &cb) == ERROR_SUCCESS && cb >= 8) {
        memcpy(&res, buf, 8);
    }
    if (res == 0) {
        cb = 16; memset(buf, 0, sizeof(buf));
        if (RegQueryValueExW(hk, L"HardwareInformation.MemorySize", NULL, &type, buf, &cb) == ERROR_SUCCESS && cb >= 4) {
            uint32_t v32 = 0; memcpy(&v32, buf, 4);
            res = v32;
        }
    }
    RegCloseKey(hk);
    return res;
}

static void get_dev_reg_str(HDEVINFO hdev, PSP_DEVINFO_DATA did, DWORD prop, wchar_t *out, size_t out_cap) {
    out[0] = L'\0';
    DWORD type = 0, cb = 0;
    SetupDiGetDeviceRegistryPropertyW(hdev, did, prop, &type, NULL, 0, &cb);
    if (cb == 0 || cb > 8192) return;
    wchar_t *tmp = (wchar_t *)calloc(cb + 4, 1);
    if (!tmp) return;
    if (SetupDiGetDeviceRegistryPropertyW(hdev, did, prop, &type, (PBYTE)tmp, cb, NULL)) {
        if (type == REG_MULTI_SZ) {
            wdi_wcopy(out, out_cap, tmp); /* First hardware ID / entry */
        } else if (type == REG_SZ || type == REG_EXPAND_SZ) {
            wdi_wcopy(out, out_cap, tmp);
        }
    }
    free(tmp);
}

void wdi_collect_gpus(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    static const GUID GUID_DISPLAY = { 0x4d36e968,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    HDEVINFO hdev = SetupDiGetClassDevsW(&GUID_DISPLAY, NULL, NULL, DIGCF_PRESENT);
    if (hdev == INVALID_HANDLE_VALUE) {
        s->modules[2].status = WDI_ST_FAILED;
        wdi_snapshot_add_error(s, L"SetupDi:Display", L"SETUPDI_FAIL", L"SetupDiGetClassDevsW failed");
        return;
    }
    SP_DEVINFO_DATA did; did.cbSize = sizeof(did);
    for (DWORD i = 0; !*cancel && SetupDiEnumDeviceInfo(hdev, i, &did); i++) {
        WdiGpuInfo *g = WDI_PUSH(s->gpus, s->gpu_count, s->gpu_cap, WdiGpuInfo);
        if (!g) break;
        get_dev_reg_str(hdev, &did, SPDRP_FRIENDLYNAME, g->name, 160);
        if (!g->name[0]) get_dev_reg_str(hdev, &did, SPDRP_DEVICEDESC, g->name, 160);
        get_dev_reg_str(hdev, &did, SPDRP_MFG, g->vendor, 96);
        SetupDiGetDeviceInstanceIdW(hdev, &did, g->pnp_id, 200, NULL);

        wchar_t drv_key[128] = L"";
        get_dev_reg_str(hdev, &did, SPDRP_DRIVER, drv_key, 128);
        if (drv_key[0]) {
            wchar_t cls[256];
            _snwprintf(cls, 256, L"SYSTEM\\CurrentControlSet\\Control\\Class\\%s", drv_key);
            cls[255] = L'\0';
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"DriverVersion", 0, g->driver_ver, 64);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"DriverDate", 0, g->driver_date, 48);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"InfPath", 0, g->inf_name, 64);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"HardwareInformation.ChipType", 0, g->video_processor, 96);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"HardwareInformation.DacType", 0, g->dac_type, 64);
            g->vram_bytes = read_gpu_vram_from_class_key(drv_key);
        }
        g->is_virtual = (wdi_wcontains_ci(g->name, L"Virtual") ||
                         wdi_wcontains_ci(g->name, L"Parsec") ||
                         wdi_wcontains_ci(g->name, L"Indirect") ||
                         wdi_wcontains_ci(g->name, L"Basic Display") ||
                         wdi_wcontains_ci(g->pnp_id, L"ROOT\\"));
        if (!g->is_virtual) {
            get_pcie_summary_for_inst(g->pnp_id, g->pcie_link, 96);
        }
        ULONG status_f = 0, prob = 0;
        if (CM_Get_DevNode_Status(&status_f, &prob, did.DevInst, 0) == CR_SUCCESS) {
            g->problem_code = prob;
        }
    }
    SetupDiDestroyDeviceInfoList(hdev);
    s->modules[2].status = s->gpu_count > 0 ? WDI_ST_SUCCESS : WDI_ST_NOT_FOUND;
    wdi_wcopy(s->modules[2].source, 128, L"SetupDi(Display) + Registry(qwMemorySize) + CfgMgr32");
}

/* ---------------- PnP Device Manager & Drivers ---------------- */
void wdi_collect_pnp_and_drivers(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    HDEVINFO hdev = SetupDiGetClassDevsW(NULL, NULL, NULL, DIGCF_ALLCLASSES | DIGCF_PRESENT);
    if (hdev == INVALID_HANDLE_VALUE) {
        s->modules[5].status = WDI_ST_FAILED;
        s->modules[6].status = WDI_ST_FAILED;
        wdi_snapshot_add_error(s, L"SetupDi:AllClasses", L"SETUPDI_FAIL", L"Failed to enumerate PnP devices");
        return;
    }
    SP_DEVINFO_DATA did; did.cbSize = sizeof(did);
    for (DWORD i = 0; !*cancel && SetupDiEnumDeviceInfo(hdev, i, &did); i++) {
        WdiPnpDevice *d = WDI_PUSH(s->pnp, s->pnp_count, s->pnp_cap, WdiPnpDevice);
        if (!d) break;
        get_dev_reg_str(hdev, &did, SPDRP_FRIENDLYNAME, d->name, 160);
        if (!d->name[0]) get_dev_reg_str(hdev, &did, SPDRP_DEVICEDESC, d->name, 160);
        get_dev_reg_str(hdev, &did, SPDRP_CLASS, d->class_name, 64);
        get_dev_reg_str(hdev, &did, SPDRP_CLASSGUID, d->class_guid, 48);
        get_dev_reg_str(hdev, &did, SPDRP_MFG, d->manufacturer, 96);
        get_dev_reg_str(hdev, &did, SPDRP_SERVICE, d->service, 64);
        get_dev_reg_str(hdev, &did, SPDRP_HARDWAREID, d->hardware_id, 220);
        SetupDiGetDeviceInstanceIdW(hdev, &did, d->instance_id, 220, NULL);
        if (!d->name[0]) wdi_wcopy(d->name, 160, d->instance_id);

        wchar_t drv_key[128] = L"";
        get_dev_reg_str(hdev, &did, SPDRP_DRIVER, drv_key, 128);
        if (drv_key[0]) {
            wchar_t cls[256];
            _snwprintf(cls, 256, L"SYSTEM\\CurrentControlSet\\Control\\Class\\%s", drv_key);
            cls[255] = L'\0';
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"DriverVersion", 0, d->driver_ver, 64);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"DriverDate", 0, d->driver_date, 48);
            wdi_reg_read_str(HKEY_LOCAL_MACHINE, cls, L"InfPath", 0, d->inf_name, 64);
        }
        ULONG sf = 0, pb = 0;
        if (CM_Get_DevNode_Status(&sf, &pb, did.DevInst, 0) == CR_SUCCESS) {
            d->status_flags = sf;
            d->problem_code = pb;
        }
        d->is_usb = wdi_wcontains_ci(d->class_name, L"USB") || _wcsnicmp(d->instance_id, L"USB\\", 4) == 0;
        d->is_audio = wdi_wstreq_ci(d->class_name, L"MEDIA") || wdi_wstreq_ci(d->class_name, L"AudioEndpoint");
        d->is_bt = wdi_wcontains_ci(d->class_name, L"Bluetooth") || _wcsnicmp(d->instance_id, L"BTH", 3) == 0;
    }
    SetupDiDestroyDeviceInfoList(hdev);
    s->modules[5].status = s->pnp_count > 0 ? WDI_ST_SUCCESS : WDI_ST_NOT_FOUND;
    wdi_wcopy(s->modules[5].source, 128, L"SetupDiGetClassDevsW(ALLCLASSES) + CfgMgr32");
    s->modules[6].status = s->pnp_count > 0 ? WDI_ST_SUCCESS : WDI_ST_NOT_FOUND;
    wdi_wcopy(s->modules[6].source, 128, L"Registry(Control\\Class\\<DriverKey>)");
}

/* ---------------- ATA SMART Decoder (512-byte Read Data Table) ---------------- */
static const wchar_t *ata_attr_name(uint8_t id, const wchar_t **out_ref) {
    *out_ref = L"-";
    switch (id) {
        case 0x01: *out_ref = L"应尽量为 0 (低错率)"; return L"读取错误率 (Read Error Rate)";
        case 0x02: *out_ref = L"参考项"; return L"吞吐性能 (Throughput Performance)";
        case 0x03: *out_ref = L"参考项 (HDD 起转耗时)"; return L"起转时间 (Spin-Up Time)";
        case 0x04: *out_ref = L"累计参考"; return L"启停计数 (Start/Stop Count)";
        case 0x05: *out_ref = L"应为 0 (>0 存在重映射扇区)"; return L"重映射扇区计数 (Reallocated Sectors)";
        case 0x07: *out_ref = L"参考项"; return L"寻道错误率 (Seek Error Rate)";
        case 0x09: *out_ref = L"累计使用小时"; return L"通电时间 (Power-On Hours)";
        case 0x0A: *out_ref = L"应为 0"; return L"起转重试次数 (Spin Retry Count)";
        case 0x0C: *out_ref = L"累计参考"; return L"通电次数 (Power Cycle Count)";
        case 0xB8: *out_ref = L"应为 0"; return L"端到端错误 (End-to-End Error)";
        case 0xBB: *out_ref = L"应为 0"; return L"不可纠正错误 (Reported Uncorrectable)";
        case 0xBC: *out_ref = L"应尽量为 0"; return L"命令超时 (Command Timeout)";
        case 0xBE: *out_ref = L"正常 < 50°C"; return L"气流温度 (Airflow Temperature)";
        case 0xC0: *out_ref = L"越低越好"; return L"断电磁头收回 (Unsafe Shutdown)";
        case 0xC1: *out_ref = L"累计参考"; return L"磁头加载循环 (Load/Unload Cycle)";
        case 0xC2: *out_ref = L"HDD < 50 °C / SSD < 60 °C"; return L"温度 (Temperature)";
        case 0xC3: *out_ref = L"参考项"; return L"硬件 ECC 恢复 (ECC Recovered)";
        case 0xC4: *out_ref = L"应为 0"; return L"重映射事件计数 (Reallocation Events)";
        case 0xC5: *out_ref = L"应为 0 (>0 待定坏道)"; return L"当前待映射扇区 (Pending Sectors)";
        case 0xC6: *out_ref = L"应为 0 (>0 脱机不可修复)"; return L"脱机不可纠正扇区 (Uncorrectable)";
        case 0xC7: *out_ref = L"应为 0 (>0 多为线材/接口不良)"; return L"UDMA CRC 错误 (CRC Error Count)";
        case 0xE7: *out_ref = L"剩余寿命参考"; return L"SSD 寿命剩余 (SSD Life Left)";
        case 0xF1: *out_ref = L"累计写入"; return L"主机总写入 (Total LBAs Written)";
        case 0xF2: *out_ref = L"累计读取"; return L"主机总读取 (Total LBAs Read)";
        default:   *out_ref = L"厂商自定义属性"; return L"厂商属性 (Vendor Specific)";
    }
}

int wdi_decode_ata_smart_table(const uint8_t data512[512], WdiDiskInfo *disk) {
    if (!data512 || !disk) return 0;
    int count = 0;
    for (int i = 0; i < 30; i++) {
        const uint8_t *e = data512 + 2 + i * 12;
        uint8_t id = e[0];
        if (id == 0) continue;
        uint8_t cur = e[3];
        uint8_t worst = e[4];
        uint64_t raw = 0;
        for (int b = 0; b < 6; b++) raw |= ((uint64_t)e[5 + b]) << (b * 8);

        WdiSmartAttr *a = WDI_PUSH(disk->attrs, disk->attr_count, disk->attr_cap, WdiSmartAttr);
        if (!a) break;
        a->id = id;
        a->has_cur_worst_thr = 1;
        a->cur = cur;
        a->worst = worst;
        a->thr = 0;
        a->raw = raw;
        const wchar_t *ref = L"-";
        wdi_wcopy(a->name, 80, ata_attr_name(id, &ref));
        wdi_wcopy(a->reference, 80, ref);
        wdi_wcopy(a->status, 24, L"Normal");

        if (id == 0x09) {
            unsigned long long poh = (unsigned long long)(raw & 0xFFFFFFFFULL);
            disk->has_poh = 1;
            disk->power_on_hours = poh;
            _snwprintf(a->raw_text, 80, L"%I64u h", poh);
        } else if (id == 0x0C) {
            disk->has_cycles = 1;
            disk->power_cycles = (unsigned long long)raw;
            _snwprintf(a->raw_text, 80, L"%I64u", (unsigned long long)raw);
        } else if (id == 0xC2 || id == 0xBE) {
            int tc = (int)(raw & 0xFF);
            if (tc > 0 && tc < 120) {
                disk->has_temp = 1;
                disk->temp_c = tc;
                _snwprintf(a->raw_text, 80, L"%d °C", tc);
                if (tc >= 60) wdi_wcopy(a->status, 24, L"Warning");
                else if (tc >= 50) wdi_wcopy(a->status, 24, L"Caution");
            } else {
                _snwprintf(a->raw_text, 80, L"%I64u", (unsigned long long)raw);
            }
        } else if (id == 0xE7) {
            if (cur <= 100) {
                disk->has_health = 1;
                disk->health_pct = cur;
            }
            _snwprintf(a->raw_text, 80, L"%u%%", (unsigned)cur);
        } else {
            _snwprintf(a->raw_text, 80, L"%I64u", (unsigned long long)raw);
            if ((id == 0x05 || id == 0xC5 || id == 0xC6 || id == 0xBB) && raw > 0) {
                wdi_wcopy(a->status, 24, L"Warning");
            } else if (id == 0xC7 && raw > 0) {
                wdi_wcopy(a->status, 24, L"Caution");
            }
        }
        a->raw_text[79] = L'\0';
        count++;
    }
    return count > 0;
}

#ifndef IOCTL_STORAGE_QUERY_PROPERTY
#define IOCTL_STORAGE_QUERY_PROPERTY 0x002D1400
#endif
#ifndef SMART_RCV_DRIVE_DATA
#define SMART_RCV_DRIVE_DATA 0x0007C088
#endif
#ifndef FSCTL_IS_VOLUME_DIRTY
#define FSCTL_IS_VOLUME_DIRTY 0x00090078
#endif

typedef struct {
    DWORD PropertyId;
    DWORD QueryType;
    BYTE AdditionalParameters[1];
} WDI_STORAGE_PROPERTY_QUERY;

typedef struct {
    DWORD Version;
    DWORD Size;
    BYTE DeviceType;
    BYTE DeviceTypeModifier;
    BOOLEAN RemovableMedia;
    BOOLEAN CommandQueueing;
    DWORD VendorIdOffset;
    DWORD ProductIdOffset;
    DWORD ProductRevisionOffset;
    DWORD SerialNumberOffset;
    DWORD BusType;
    DWORD RawPropertiesLength;
    BYTE RawDeviceProperties[1];
} WDI_STORAGE_DEVICE_DESCRIPTOR;

static const wchar_t *map_bus_type(DWORD bt) {
    switch (bt) {
        case 1: return L"SCSI";
        case 2: return L"ATAPI";
        case 3: return L"ATA/IDE";
        case 7: return L"USB";
        case 8: return L"RAID";
        case 10: return L"SAS";
        case 11: return L"SATA";
        case 17: return L"NVMe";
        default: return L"Unknown";
    }
}

static int try_nvme_health_log(HANDLE h, WdiDiskInfo *disk) {
    const int attempts[4][2] = { {49, 0}, {49, -1}, {50, 0}, {50, -1} };
    uint8_t in_buf[560];
    uint8_t out_buf[560];
    const size_t log_off = 48;
    for (int k = 0; k < 4; k++) {
        memset(in_buf, 0, sizeof(in_buf));
        memset(out_buf, 0, sizeof(out_buf));
        uint32_t prop_id = (uint32_t)attempts[k][0];
        uint32_t sub_val = (uint32_t)attempts[k][1];
        uint32_t proto_nvme = 3, dt_log = 2, req_smart = 2, pdo = 40, pdl = 512;
        memcpy(in_buf + 0, &prop_id, 4);
        memcpy(in_buf + 8, &proto_nvme, 4);
        memcpy(in_buf + 12, &dt_log, 4);
        memcpy(in_buf + 16, &req_smart, 4);
        memcpy(in_buf + 20, &sub_val, 4);
        memcpy(in_buf + 24, &pdo, 4);
        memcpy(in_buf + 28, &pdl, 4);
        DWORD ret = 0;
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, in_buf, sizeof(in_buf),
                            out_buf, sizeof(out_buf), &ret, NULL) && ret >= log_off + 200) {
            uint16_t tk = 0; memcpy(&tk, out_buf + log_off + 1, 2);
            if (tk == 0 && out_buf[log_off + 3] == 0 && out_buf[log_off + 5] == 0) continue;

            uint8_t cw = out_buf[log_off + 0];
            uint8_t spare = out_buf[log_off + 3];
            uint8_t spare_thr = out_buf[log_off + 4];
            uint8_t pct_used = out_buf[log_off + 5];
            uint64_t read_u = 0, write_u = 0, cycles = 0, poh = 0, unsafe = 0, media_err = 0;
            memcpy(&read_u, out_buf + log_off + 32, 8);
            memcpy(&write_u, out_buf + log_off + 48, 8);
            memcpy(&cycles, out_buf + log_off + 112, 8);
            memcpy(&poh, out_buf + log_off + 128, 8);
            memcpy(&unsafe, out_buf + log_off + 144, 8);
            memcpy(&media_err, out_buf + log_off + 160, 8);

            if (tk >= 200 && tk <= 450) { disk->has_temp = 1; disk->temp_c = (int)tk - 273; }
            disk->has_health = 1;
            disk->health_pct = pct_used <= 100 ? (100 - (int)pct_used) : 0;
            disk->has_poh = 1; disk->power_on_hours = poh;
            disk->has_cycles = 1; disk->power_cycles = cycles;
            wdi_wcopy(disk->smart_source, 64, L"DeviceIoControl:NVMeHealthLog");
            disk->smart_status = WDI_ST_SUCCESS;

            #define ADD_NVME_ATTR(aid, aname, araw, atxt, aref, ast) do { \
                WdiSmartAttr *na = WDI_PUSH(disk->attrs, disk->attr_count, disk->attr_cap, WdiSmartAttr); \
                if (na) { na->id = (aid); na->has_cur_worst_thr = 0; na->raw = (araw); \
                    wdi_wcopy(na->name, 80, (aname)); wdi_wcopy(na->raw_text, 80, (atxt)); \
                    wdi_wcopy(na->reference, 80, (aref)); wdi_wcopy(na->status, 24, (ast)); } } while (0)

            wchar_t tbuf[80];
            _snwprintf(tbuf, 80, L"%u", cw); ADD_NVME_ATTR(0x01, L"严重警告标志 (Critical Warning)", cw, tbuf, L"应为 0", cw ? L"Warning" : L"Normal");
            _snwprintf(tbuf, 80, L"%d °C (%u K)", disk->temp_c, tk); ADD_NVME_ATTR(0x02, L"综合温度 (Composite Temp)", tk, tbuf, L"SSD < 60 °C (≥70 告警)", disk->temp_c >= 70 ? L"Warning" : (disk->temp_c >= 60 ? L"Caution" : L"Normal"));
            _snwprintf(tbuf, 80, L"%u%%", spare); ADD_NVME_ATTR(0x03, L"可用备用空间 (Available Spare)", spare, tbuf, L"≥ 阈值", spare < spare_thr ? L"Warning" : L"Normal");
            _snwprintf(tbuf, 80, L"%u%%", pct_used); ADD_NVME_ATTR(0x05, L"已用寿命 (Percentage Used)", pct_used, tbuf, L"< 90% (健康度 ≥10%)", pct_used >= 90 ? L"Warning" : L"Normal");
            _snwprintf(tbuf, 80, L"%I64u (%.1f GB)", (unsigned long long)read_u, read_u * 512000.0 / 1e9); ADD_NVME_ATTR(0x06, L"总计读取 (Data Units Read)", read_u, tbuf, L"累计参考", L"Normal");
            _snwprintf(tbuf, 80, L"%I64u (%.1f GB)", (unsigned long long)write_u, write_u * 512000.0 / 1e9); ADD_NVME_ATTR(0x07, L"总计写入 (Data Units Written)", write_u, tbuf, L"累计参考", L"Normal");
            _snwprintf(tbuf, 80, L"%I64u", (unsigned long long)cycles); ADD_NVME_ATTR(0x0B, L"通电次数 (Power Cycles)", cycles, tbuf, L"累计参考", L"Normal");
            _snwprintf(tbuf, 80, L"%I64u h", (unsigned long long)poh); ADD_NVME_ATTR(0x0C, L"通电时间 (Power-On Hours)", poh, tbuf, L"累计参考", L"Normal");
            _snwprintf(tbuf, 80, L"%I64u", (unsigned long long)unsafe); ADD_NVME_ATTR(0x0D, L"不安全关机 (Unsafe Shutdowns)", unsafe, tbuf, L"越低越好", L"Normal");
            _snwprintf(tbuf, 80, L"%I64u", (unsigned long long)media_err); ADD_NVME_ATTR(0x0E, L"介质错误 (Media Errors)", media_err, tbuf, L"应为 0", media_err ? L"Warning" : L"Normal");
            #undef ADD_NVME_ATTR
            return 1;
        }
    }
    return 0;
}

static int try_ata_smart_read(HANDLE h, WdiDiskInfo *disk) {
    /* SENDCMDINPARAMS packed (33 bytes) -> SMART_RCV_DRIVE_DATA -> SENDCMDOUTPARAMS + 512 data */
    uint8_t in_buf[36]; memset(in_buf, 0, sizeof(in_buf));
    uint32_t c_len = 512; memcpy(in_buf, &c_len, 4);
    in_buf[4] = 0xD0; /* bFeaturesReg = READ_ATTRIBUTES */
    in_buf[5] = 0x01; /* bSectorCountReg */
    in_buf[6] = 0x01; /* bSectorNumberReg */
    in_buf[7] = 0x4F; /* bCylLowReg */
    in_buf[8] = 0xC2; /* bCylHighReg */
    in_buf[9] = 0xA0; /* bDriveHeadReg */
    in_buf[10] = 0xB0; /* bCommandReg = SMART_CMD */

    uint8_t out_buf[512 + 32]; memset(out_buf, 0, sizeof(out_buf));
    DWORD ret = 0;
    if (DeviceIoControl(h, SMART_RCV_DRIVE_DATA, in_buf, 33, out_buf, sizeof(out_buf), &ret, NULL) && ret >= 16 + 512) {
        if (wdi_decode_ata_smart_table(out_buf + 16, disk)) {
            wdi_wcopy(disk->smart_source, 64, L"DeviceIoControl:SMART_RCV_DRIVE_DATA");
            disk->smart_status = WDI_ST_SUCCESS;
            return 1;
        }
    }
    return 0;
}

/* ================= SAT-16 (0x85) & SCSI LOG SENSE (0x4D) for USB/SAS Bridges ================= */
#define WDI_IOCTL_SCSI_PASS_THROUGH_DIRECT 0x0004D014u

typedef struct {
    USHORT Length;
    UCHAR  ScsiStatus;
    UCHAR  PathId;
    UCHAR  TargetId;
    UCHAR  Lun;
    UCHAR  CdbLength;
    UCHAR  SenseInfoLength;
    UCHAR  DataIn;
    ULONG  DataTransferLength;
    ULONG  TimeOutValue;
    PVOID  DataBuffer;
    ULONG  SenseInfoOffset;
    UCHAR  Cdb[16];
} WDI_SPTD;

typedef struct {
    WDI_SPTD spt;
    ULONG    filler;
    UCHAR    sense[32];
} WDI_SPTD_WITH_SENSE;

int wdi_decode_scsi_log_temp(const uint8_t *buf, size_t len, int *out_temp_c) {
    if (!buf || !out_temp_c || len < 4) return 0;
    if ((buf[0] & 0x3Fu) != 0x0D) return 0;
    size_t page_len = ((size_t)buf[2] << 8) | buf[3];
    size_t limit = (4 + page_len < len) ? (4 + page_len) : len;
    size_t pos = 4;
    while (pos + 4 <= limit) {
        uint16_t pcode = ((uint16_t)buf[pos] << 8) | buf[pos + 1];
        size_t plen = buf[pos + 3];
        if (pos + 4 + plen > limit) break;
        if (pcode == 0x0000 && plen >= 2) {
            uint8_t t = buf[pos + 5];
            if (t > 0 && t <= 120) { *out_temp_c = (int)t; return 1; }
        }
        pos += 4 + plen;
    }
    return 0;
}

int wdi_decode_scsi_log_cycles(const uint8_t *buf, size_t len, unsigned long long *out_cycles) {
    if (!buf || !out_cycles || len < 4) return 0;
    if ((buf[0] & 0x3Fu) != 0x0E) return 0;
    size_t page_len = ((size_t)buf[2] << 8) | buf[3];
    size_t limit = (4 + page_len < len) ? (4 + page_len) : len;
    size_t pos = 4;
    while (pos + 4 <= limit) {
        uint16_t pcode = ((uint16_t)buf[pos] << 8) | buf[pos + 1];
        size_t plen = buf[pos + 3];
        if (pos + 4 + plen > limit) break;
        if (pcode == 0x0004 && plen >= 4) {
            unsigned long long val = 0;
            for (size_t i = 0; i < 4; i++) val = (val << 8) | buf[pos + 4 + i];
            *out_cycles = val;
            return 1;
        }
        pos += 4 + plen;
    }
    return 0;
}

int wdi_decode_scsi_log_poh(const uint8_t *buf, size_t len, unsigned long long *out_hours) {
    if (!buf || !out_hours || len < 4) return 0;
    if ((buf[0] & 0x3Fu) != 0x15) return 0;
    size_t page_len = ((size_t)buf[2] << 8) | buf[3];
    size_t limit = (4 + page_len < len) ? (4 + page_len) : len;
    size_t pos = 4;
    while (pos + 4 <= limit) {
        uint16_t pcode = ((uint16_t)buf[pos] << 8) | buf[pos + 1];
        size_t plen = buf[pos + 3];
        if (pos + 4 + plen > limit) break;
        if (pcode == 0x0000 && plen >= 4) {
            unsigned long long mins = 0;
            for (size_t i = 0; i < 4; i++) mins = (mins << 8) | buf[pos + 4 + i];
            *out_hours = mins / 60ULL;
            return 1;
        }
        pos += 4 + plen;
    }
    return 0;
}

static int sptd_exec(HANDLE h, const uint8_t *cdb, uint8_t cdb_len, uint8_t *data_buf, DWORD data_len,
                     uint8_t *out_sense_key, uint8_t *out_asc, uint8_t *out_ascq) {
    WDI_SPTD_WITH_SENSE sws; memset(&sws, 0, sizeof(sws));
    sws.spt.Length = (USHORT)sizeof(WDI_SPTD);
    sws.spt.CdbLength = cdb_len;
    sws.spt.SenseInfoLength = sizeof(sws.sense);
    sws.spt.DataIn = 1 /* SCSI_IOCTL_DATA_IN */;
    sws.spt.DataTransferLength = data_len;
    sws.spt.TimeOutValue = 10;
    sws.spt.DataBuffer = data_buf;
    sws.spt.SenseInfoOffset = (ULONG)offsetof(WDI_SPTD_WITH_SENSE, sense);
    memcpy(sws.spt.Cdb, cdb, cdb_len);
    DWORD ret = 0;
    BOOL ok = DeviceIoControl(h, WDI_IOCTL_SCSI_PASS_THROUGH_DIRECT,
                              &sws, sizeof(sws), &sws, sizeof(sws), &ret, NULL);
    if (!ok) return 0;
    if (sws.spt.ScsiStatus != 0) {
        if (out_sense_key) *out_sense_key = (uint8_t)(sws.sense[2] & 0x0Fu);
        if (out_asc) *out_asc = sws.sense[12];
        if (out_ascq) *out_ascq = sws.sense[13];
        return 0;
    }
    return 1;
}

static int try_sat_ata_smart(HANDLE h, WdiDiskInfo *disk, wchar_t sense_note[48]) {
    uint8_t cdb[16]; memset(cdb, 0, sizeof(cdb));
    cdb[0] = 0x85; /* ATA PASS-THROUGH (16) */
    cdb[1] = 0x08; /* Protocol = PIO Data-In (4 << 1) */
    cdb[2] = 0x0E; /* T_DIR=1, BYTE_BLOCK=1, T_LENGTH=2 */
    cdb[4] = 0xD0; /* ATA SMART READ DATA feature */
    cdb[6] = 0x01; /* Sector count = 1 */
    cdb[10] = 0x4F;
    cdb[12] = 0xC2;
    cdb[14] = 0xB0; /* ATA SMART command */
    uint8_t data[512]; memset(data, 0, sizeof(data));
    uint8_t sk = 0, asc = 0, ascq = 0;
    if (sptd_exec(h, cdb, 16, data, sizeof(data), &sk, &asc, &ascq)) {
        if (wdi_decode_ata_smart_table(data, disk)) {
            wdi_wcopy(disk->smart_source, 64, L"SAT-16:ATA_PASS_THROUGH(0x85)");
            disk->smart_status = WDI_ST_SUCCESS;
            return 1;
        }
    } else if (sk || asc || ascq) {
        _snwprintf(sense_note, 48, L"Sense %02X/%02X/%02X", sk, asc, ascq);
    }
    return 0;
}

static int try_scsi_log_sense(HANDLE h, WdiDiskInfo *disk, wchar_t sense_note[48]) {
    int got_any = 0;
    static const uint8_t PAGES[3] = { 0x0D, 0x0E, 0x15 };
    for (int i = 0; i < 3; i++) {
        uint8_t cdb[10]; memset(cdb, 0, sizeof(cdb));
        cdb[0] = 0x4D; /* LOG SENSE */
        cdb[2] = (uint8_t)(0x40u | PAGES[i]); /* Current cumulative values */
        cdb[7] = 0x00; cdb[8] = 0x80; /* 128 bytes */
        uint8_t buf[128]; memset(buf, 0, sizeof(buf));
        uint8_t sk = 0, asc = 0, ascq = 0;
        if (!sptd_exec(h, cdb, 10, buf, sizeof(buf), &sk, &asc, &ascq)) {
            if (!sense_note[0] && (sk || asc || ascq))
                _snwprintf(sense_note, 48, L"Sense %02X/%02X/%02X", sk, asc, ascq);
            continue;
        }
        if (PAGES[i] == 0x0D && !disk->has_temp) {
            int t = 0;
            if (wdi_decode_scsi_log_temp(buf, sizeof(buf), &t)) {
                disk->has_temp = 1; disk->temp_c = t; got_any = 1;
            }
        } else if (PAGES[i] == 0x0E && !disk->has_cycles) {
            unsigned long long cyc = 0;
            if (wdi_decode_scsi_log_cycles(buf, sizeof(buf), &cyc)) {
                disk->has_cycles = 1; disk->power_cycles = cyc; got_any = 1;
            }
        } else if (PAGES[i] == 0x15 && !disk->has_poh) {
            unsigned long long hrs = 0;
            if (wdi_decode_scsi_log_poh(buf, sizeof(buf), &hrs)) {
                disk->has_poh = 1; disk->power_on_hours = hrs; got_any = 1;
            }
        }
    }
    if (got_any) {
        if (disk->smart_source[0]) {
            wchar_t merged[64];
            _snwprintf(merged, 64, L"%s + LOG_SENSE", disk->smart_source);
            merged[63] = L'\0';
            wdi_wcopy(disk->smart_source, 64, merged);
        } else {
            wdi_wcopy(disk->smart_source, 64, L"SCSI:LOG_SENSE(0x4D)");
        }
        disk->smart_status = (disk->has_temp && disk->has_health && disk->has_poh && disk->has_cycles)
            ? WDI_ST_SUCCESS : WDI_ST_PARTIAL;
        return 1;
    }
    return 0;
}

void wdi_collect_storage_and_smart(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    int any_denied = 0, any_ok = 0;
    for (int n = 0; n < 32 && !*cancel; n++) {
        int disk_denied = 0;
        wchar_t path[64];
        _snwprintf(path, 64, L"\\\\.\\PhysicalDrive%d", n);
        HANDLE h = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                               NULL, OPEN_EXISTING, 0, NULL);
        if (h == INVALID_HANDLE_VALUE) {
            DWORD err = GetLastError();
            if (err == ERROR_ACCESS_DENIED) {
                disk_denied = 1;
                any_denied = 1;
                h = CreateFileW(path, 0, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
            }
            if (h == INVALID_HANDLE_VALUE) continue;
        }
        any_ok = 1;
        WdiDiskInfo *dk = WDI_PUSH(s->disks, s->disk_count, s->disk_cap, WdiDiskInfo);
        if (!dk) { CloseHandle(h); break; }
        dk->disk_number = n;
        dk->smart_status = WDI_ST_UNAVAILABLE;
        wdi_wcopy(dk->media_type, 24, L"Fixed");
        wdi_wcopy(dk->bus_type, 32, L"Unknown");
        wdi_wcopy(dk->partition_style, 24, L"Unknown");

        /* Geometry / Capacity */
        DISK_GEOMETRY_EX geom; memset(&geom, 0, sizeof(geom));
        DWORD ret = 0;
        if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_GEOMETRY_EX, NULL, 0, &geom, sizeof(geom), &ret, NULL)) {
            dk->size_bytes = (unsigned long long)geom.DiskSize.QuadPart;
        }

        /* Drive Layout (MBR / GPT) */
        uint8_t layout_buf[4096]; memset(layout_buf, 0, sizeof(layout_buf));
        if (DeviceIoControl(h, IOCTL_DISK_GET_DRIVE_LAYOUT_EX, NULL, 0, layout_buf, sizeof(layout_buf), &ret, NULL) && ret >= 8) {
            DWORD pstyle = 0; memcpy(&pstyle, layout_buf, 4);
            wdi_wcopy(dk->partition_style, 24, pstyle == 1 ? L"GPT" : (pstyle == 0 ? L"MBR" : L"RAW"));
        }

        /* StorageDeviceProperty */
        WDI_STORAGE_PROPERTY_QUERY q; memset(&q, 0, sizeof(q));
        uint8_t desc_buf[1024]; memset(desc_buf, 0, sizeof(desc_buf));
        if (DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, &q, sizeof(q), desc_buf, sizeof(desc_buf), &ret, NULL) &&
            ret >= sizeof(WDI_STORAGE_DEVICE_DESCRIPTOR)) {
            WDI_STORAGE_DEVICE_DESCRIPTOR *dd = (WDI_STORAGE_DEVICE_DESCRIPTOR *)desc_buf;
            char model_a[160] = "";
            size_t mpos = 0;
            if (dd->VendorIdOffset && dd->VendorIdOffset < ret) {
                size_t avail = (size_t)(ret - dd->VendorIdOffset);
                if (avail > 60) avail = 60;
                int w = _snprintf(model_a + mpos, sizeof(model_a) - mpos, "%.*s ", (int)avail, (const char *)desc_buf + dd->VendorIdOffset);
                if (w > 0) mpos = ((size_t)w < sizeof(model_a) - mpos) ? mpos + (size_t)w : sizeof(model_a) - 1;
            }
            if (dd->ProductIdOffset && dd->ProductIdOffset < ret && mpos + 1 < sizeof(model_a)) {
                size_t avail = (size_t)(ret - dd->ProductIdOffset);
                if (avail > 80) avail = 80;
                _snprintf(model_a + mpos, sizeof(model_a) - mpos, "%.*s", (int)avail, (const char *)desc_buf + dd->ProductIdOffset);
            }
            model_a[sizeof(model_a) - 1] = '\0';
            wdi_wcopy_a(dk->model, 128, model_a); wdi_wtrim(dk->model);
            if (dd->ProductRevisionOffset && dd->ProductRevisionOffset < ret) {
                wdi_wcopy_a(dk->firmware, 48, (const char *)desc_buf + dd->ProductRevisionOffset); wdi_wtrim(dk->firmware);
            }
            if (dd->SerialNumberOffset && dd->SerialNumberOffset < ret) {
                wdi_wcopy_a(dk->serial, 96, (const char *)desc_buf + dd->SerialNumberOffset); wdi_wtrim(dk->serial);
            }
            wdi_wcopy(dk->bus_type, 32, map_bus_type(dd->BusType));
            if (dd->BusType == 17 || wdi_wcontains_ci(dk->model, L"SSD") || wdi_wcontains_ci(dk->model, L"NVMe"))
                wdi_wcopy(dk->media_type, 24, L"SSD");
        }
        if (!dk->model[0]) _snwprintf(dk->model, 128, L"PhysicalDrive%d", n);

        /* SMART: NVMe -> ATA -> SAT-16 (USB bridge) + SCSI LOG SENSE enrichment (SAS enclosure) */
        if (!try_nvme_health_log(h, dk) && !try_ata_smart_read(h, dk)) {
            wchar_t snote[48] = L"";
            int sat_ok = try_sat_ata_smart(h, dk, snote);
            int ls_ok = 0;
            if (!sat_ok || !dk->has_temp || !dk->has_poh || !dk->has_cycles) {
                ls_ok = try_scsi_log_sense(h, dk, snote);
            }
            if (sat_ok || ls_ok) {
                dk->smart_status = (dk->has_temp && dk->has_health && dk->has_poh && dk->has_cycles)
                    ? WDI_ST_SUCCESS : WDI_ST_PARTIAL;
            } else {
                dk->smart_status = disk_denied ? WDI_ST_PERMISSION_DENIED : WDI_ST_UNSUPPORTED;
                if (disk_denied) {
                    wdi_wcopy(dk->smart_source, 64, L"PermissionDenied (Run as Admin)");
                } else if (snote[0]) {
                    _snwprintf(dk->smart_source, 64, L"Unsupported/USB (%s)", snote);
                } else {
                    wdi_wcopy(dk->smart_source, 64, L"Unsupported/RAID/USB Bridge");
                }
            }
        }
        CloseHandle(h);
    }

    /* Enumerate Volumes & map drive letters onto PhysicalDisks */
    wchar_t drives[512]; memset(drives, 0, sizeof(drives));
    DWORD dlen = GetLogicalDriveStringsW(511, drives);
    for (wchar_t *p = drives; dlen > 0 && *p && !*cancel; p += wcslen(p) + 1) {
        UINT dt = GetDriveTypeW(p);
        if (dt != DRIVE_FIXED && dt != DRIVE_REMOVABLE) continue;
        WdiVolumeInfo *v = WDI_PUSH(s->volumes, s->vol_count, s->vol_cap, WdiVolumeInfo);
        if (!v) break;
        v->is_dirty = -1;
        _snwprintf(v->drive_letter, 16, L"%.2s", p);
        GetVolumeInformationW(p, v->label, 96, NULL, NULL, NULL, v->fs_name, 32);
        ULARGE_INTEGER avail, total, freeb;
        if (GetDiskFreeSpaceExW(p, &avail, &total, &freeb)) {
            v->total_bytes = total.QuadPart;
            v->free_bytes = freeb.QuadPart;
        }
        /* Dirty bit (GENERIC_READ required on NTFS!) */
        wchar_t vol_dev[32]; _snwprintf(vol_dev, 32, L"\\\\.\\C:"); vol_dev[4] = p[0];
        HANDLE hv = CreateFileW(vol_dev, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                NULL, OPEN_EXISTING, 0, NULL);
        if (hv != INVALID_HANDLE_VALUE) {
            DWORD flags = 0, ret = 0;
            if (DeviceIoControl(hv, FSCTL_IS_VOLUME_DIRTY, NULL, 0, &flags, 4, &ret, NULL) && ret >= 4) {
                v->is_dirty = (flags & 1) ? 1 : 0;
            } else {
                DWORD de = GetLastError();
                if (de == ERROR_ACCESS_DENIED) {
                    wchar_t ec[32], em[128];
                    _snwprintf(ec, 32, L"Win32=%lu", (unsigned long)de);
                    _snwprintf(em, 128, L"Volume %s FSCTL_IS_VOLUME_DIRTY access denied", v->drive_letter);
                    wdi_snapshot_add_error(s, vol_dev, ec, em);
                }
            }
            CloseHandle(hv);
        } else {
            DWORD de = GetLastError();
            if (de == ERROR_ACCESS_DENIED) {
                wchar_t ec[32], em[128];
                _snwprintf(ec, 32, L"Win32=%lu", (unsigned long)de);
                _snwprintf(em, 128, L"Volume %s open for Dirty Bit denied (Run as Admin)", v->drive_letter);
                wdi_snapshot_add_error(s, vol_dev, ec, em);
            }
        }
        /* Map drive letter -> PhysicalDisk even without Admin using 0-access metadata handle */
        HANDLE hm = CreateFileW(vol_dev, 0, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                                NULL, OPEN_EXISTING, 0, NULL);
        if (hm != INVALID_HANDLE_VALUE) {
            uint8_t ext[512]; memset(ext, 0, sizeof(ext));
            DWORD ret = 0;
            if (DeviceIoControl(hm, 0x00560000 /* IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS */, NULL, 0, ext, sizeof(ext), &ret, NULL) && ret >= 16) {
                DWORD disk_num = 0; memcpy(&disk_num, ext + 8, 4);
                for (size_t k = 0; k < s->disk_count; k++) {
                    if (s->disks[k].disk_number == (int)disk_num) {
                        size_t cur_l = wcslen(s->disks[k].drive_letters);
                        _snwprintf(s->disks[k].drive_letters + cur_l, 64 - cur_l, L"%s%s",
                                   cur_l ? L" " : L"", v->drive_letter);
                    }
                }
            }
            CloseHandle(hm);
        }
    }

    if (any_ok) {
        s->modules[7].status = (any_denied && s->disk_count > 0 && s->disks[0].smart_status == WDI_ST_PERMISSION_DENIED)
            ? WDI_ST_PARTIAL : WDI_ST_SUCCESS;
    } else if (any_denied) {
        s->modules[7].status = WDI_ST_PERMISSION_DENIED;
    } else {
        s->modules[7].status = WDI_ST_NOT_FOUND;
    }
    wdi_wcopy(s->modules[7].source, 128, L"DeviceIoControl(Geometry/Layout/NVMe/ATA SMART) + Volumes");
}

/* ---------------- Full 128-byte EDID Parser ---------------- */
int wdi_parse_edid_block(const uint8_t *edid, size_t len, WdiDisplayInfo *out) {
    if (!edid || len < 128 || !out) return 0;
    static const uint8_t HDR[8] = { 0x00,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0x00 };
    if (memcmp(edid, HDR, 8) != 0) return 0;
    out->has_edid = 1;

    uint16_t mid = (uint16_t)((edid[8] << 8) | edid[9]);
    out->edid_mfr[0] = (wchar_t)('A' + ((mid >> 10) & 0x1F) - 1);
    out->edid_mfr[1] = (wchar_t)('A' + ((mid >> 5) & 0x1F) - 1);
    out->edid_mfr[2] = (wchar_t)('A' + (mid & 0x1F) - 1);
    out->edid_mfr[3] = L'\0';

    int week = edid[16], year = 1990 + edid[17];
    _snwprintf(out->edid_date, 24, L"W%02d/%04d", week, year);

    if (edid[21] > 0 && edid[22] > 0) {
        _snwprintf(out->phys_size, 32, L"%u x %u cm", edid[21], edid[22]);
    }

    for (int d = 0; d < 4; d++) {
        const uint8_t *b = edid + 54 + d * 18;
        if (b[0] == 0 && b[1] == 0 && b[2] == 0) {
            if (b[3] == 0xFC || b[3] == 0xFF) {
                char txt[14]; memcpy(txt, b + 5, 13); txt[13] = '\0';
                for (int c = 12; c >= 0 && (txt[c] == '\n' || txt[c] == '\r' || txt[c] == ' '); c--) txt[c] = '\0';
                if (b[3] == 0xFC) wdi_wcopy_a(out->edid_model, 64, txt);
                else wdi_wcopy_a(out->edid_serial, 48, txt);
            }
        } else if (out->pixel_clock_khz == 0) {
            int pclk = (int)(b[0] | (b[1] << 8)) * 10;
            int ha = b[2] | ((b[4] & 0xF0) << 4);
            int hb = b[3] | ((b[4] & 0x0F) << 8);
            int va = b[5] | ((b[7] & 0xF0) << 4);
            int vb = b[6] | ((b[7] & 0x0F) << 8);
            int hfp = b[8] | ((b[11] & 0xC0) << 2);
            int hsw = b[9] | ((b[11] & 0x30) << 4);
            int vfp = ((b[10] >> 4) & 0x0F) | ((b[11] & 0x0C) << 2);
            int vsw = (b[10] & 0x0F) | ((b[11] & 0x03) << 4);
            out->pixel_clock_khz = pclk;
            out->h_active = ha; out->h_blank = hb; out->h_fp = hfp; out->h_sync = hsw;
            out->v_active = va; out->v_blank = vb; out->v_fp = vfp; out->v_sync = vsw;
            int hp = (b[17] & 0x02) ? 1 : 0;
            int vp = (b[17] & 0x04) ? 1 : 0;
            _snwprintf(out->polarity, 32, L"H:%s / V:%s", hp ? L"+" : L"-", vp ? L"+" : L"-");
            _snwprintf(out->timing_summary, 160,
                       L"%dx%d (Total %dx%d) · PClk %.2f MHz",
                       ha, va, ha + hb, va + vb, pclk / 1000.0);
        }
    }
    return 1;
}

typedef HRESULT (WINAPI *PFN_GetDpiForMonitor)(HMONITOR, int, UINT *, UINT *);

static int query_monitor_scale_pct(int x, int y) {
    HMONITOR hmon = MonitorFromPoint((POINT){ x, y }, MONITOR_DEFAULTTONULL);
    if (hmon) {
        HMODULE shcore = LoadLibraryW(L"shcore.dll");
        if (shcore) {
            PFN_GetDpiForMonitor fn = (PFN_GetDpiForMonitor)(void *)GetProcAddress(shcore, "GetDpiForMonitor");
            UINT dx = 0, dy = 0;
            if (fn && fn(hmon, 0 /* MDT_EFFECTIVE_DPI */, &dx, &dy) == S_OK && dx >= 48 && dx <= 960) {
                int pct = (int)((dx * 100 + 48) / 96);
                FreeLibrary(shcore);
                return pct;
            }
            FreeLibrary(shcore);
        }
    }
    HDC dc = GetDC(NULL);
    if (dc) {
        int dpi = GetDeviceCaps(dc, LOGPIXELSX);
        ReleaseDC(NULL, dc);
        if (dpi >= 48 && dpi <= 960) return (dpi * 100 + 48) / 96;
    }
    return -1;
}

static void read_monitor_edid_by_device_id(const wchar_t *dev_id, WdiDisplayInfo *out) {
    /* dev_id e.g. MONITOR\SAM0F98\{4d36e96e-...}\0001 -> match model_key AND instance if possible */
    if (!dev_id || !dev_id[0]) return;
    const wchar_t *p = _wcsnicmp(dev_id, L"MONITOR\\", 8) == 0 ? dev_id + 8 : dev_id;
    wchar_t model_key[64] = L"", inst_hint[32] = L"";
    size_t i = 0;
    while (p[i] && p[i] != L'\\' && i < 63) { model_key[i] = p[i]; i++; }
    model_key[i] = L'\0';
    if (!model_key[0]) return;
    const wchar_t *last_sl = wcsrchr(p, L'\\');
    if (last_sl && last_sl[1]) wdi_wcopy(inst_hint, 32, last_sl + 1);

    wchar_t base[256];
    _snwprintf(base, 256, L"SYSTEM\\CurrentControlSet\\Enum\\DISPLAY\\%s", model_key);
    base[255] = L'\0';
    HKEY hk = NULL;
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, base, 0, KEY_READ, &hk) != ERROR_SUCCESS) return;
    wchar_t sub[128];
    int parsed_any = 0;
    for (int pass = 0; pass < 2 && !parsed_any; pass++) {
        for (DWORD idx = 0; RegEnumKeyW(hk, idx, sub, 128) == ERROR_SUCCESS; idx++) {
            /* Pass 0 prefers matching trailing instance token; pass 1 falls back to first readable EDID */
            if (pass == 0 && inst_hint[0] && !wdi_wcontains_ci(sub, inst_hint)) continue;
            wchar_t ep[384];
            _snwprintf(ep, 384, L"%s\\%s\\Device Parameters", base, sub);
            ep[383] = L'\0';
            HKEY hdp = NULL;
            if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, ep, 0, KEY_READ, &hdp) == ERROR_SUCCESS) {
                uint8_t edid[256]; DWORD cb = sizeof(edid), type = 0;
                if (RegQueryValueExW(hdp, L"EDID", NULL, &type, edid, &cb) == ERROR_SUCCESS && cb >= 128) {
                    if (wdi_parse_edid_block(edid, cb, out)) {
                        RegCloseKey(hdp);
                        parsed_any = 1;
                        break;
                    }
                }
                RegCloseKey(hdp);
            }
        }
    }
    RegCloseKey(hk);
}

void wdi_collect_displays(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    DISPLAY_DEVICEW dd; memset(&dd, 0, sizeof(dd)); dd.cb = sizeof(dd);
    for (DWORD i = 0; !*cancel && EnumDisplayDevicesW(NULL, i, &dd, 0); i++) {
        if (!(dd.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP)) continue;
        WdiDisplayInfo *di = WDI_PUSH(s->displays, s->display_count, s->display_cap, WdiDisplayInfo);
        if (!di) break;
        di->is_connected = 1;
        di->is_primary = (dd.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) ? 1 : 0;
        di->scale_pct = -1;
        wdi_wcopy(di->display_name, 64, dd.DeviceName);
        wdi_wcopy(di->gpu_name, 128, dd.DeviceString);

        DISPLAY_DEVICEW mon; memset(&mon, 0, sizeof(mon)); mon.cb = sizeof(mon);
        if (EnumDisplayDevicesW(dd.DeviceName, 0, &mon, 0)) {
            wdi_wcopy(di->monitor_name, 128, mon.DeviceString);
            read_monitor_edid_by_device_id(mon.DeviceID, di);
            if (di->edid_model[0]) wdi_wcopy(di->monitor_name, 128, di->edid_model);
        }
        if (!di->monitor_name[0]) wdi_wcopy(di->monitor_name, 128, L"Generic PnP Monitor");

        DEVMODEW dm; memset(&dm, 0, sizeof(dm)); dm.dmSize = sizeof(dm);
        if (EnumDisplaySettingsW(dd.DeviceName, ENUM_CURRENT_SETTINGS, &dm)) {
            di->width_px = (int)dm.dmPelsWidth;
            di->height_px = (int)dm.dmPelsHeight;
            di->bpp = (int)dm.dmBitsPerPel;
            di->refresh_hz = (int)dm.dmDisplayFrequency;
            di->scale_pct = query_monitor_scale_pct(dm.dmPosition.x + 1, dm.dmPosition.y + 1);
        }
    }
    s->modules[8].status = s->display_count > 0 ? WDI_ST_SUCCESS : WDI_ST_NOT_FOUND;
    wdi_wcopy(s->modules[8].source, 128, L"EnumDisplayDevices + Registry(EDID) + GetDpiForMonitor/GetDeviceCaps");
}

/* ---------------- Audio: Pure-C MMDeviceAPI COM (Vista+) + winmm fallback (XP) ---------------- */
typedef struct { GUID fmtid; DWORD pid; } WDI_PROPKEY;
typedef struct WDI_IPropertyStore WDI_IPropertyStore;
typedef struct WDI_IMMDevice WDI_IMMDevice;
typedef struct WDI_IMMDeviceCollection WDI_IMMDeviceCollection;
typedef struct WDI_IMMDeviceEnumerator WDI_IMMDeviceEnumerator;

typedef struct {
    HRESULT (STDMETHODCALLTYPE *QueryInterface)(WDI_IPropertyStore *, REFIID, void **);
    ULONG   (STDMETHODCALLTYPE *AddRef)(WDI_IPropertyStore *);
    ULONG   (STDMETHODCALLTYPE *Release)(WDI_IPropertyStore *);
    HRESULT (STDMETHODCALLTYPE *GetCount)(WDI_IPropertyStore *, DWORD *);
    HRESULT (STDMETHODCALLTYPE *GetAt)(WDI_IPropertyStore *, DWORD, WDI_PROPKEY *);
    HRESULT (STDMETHODCALLTYPE *GetValue)(WDI_IPropertyStore *, const WDI_PROPKEY *, PROPVARIANT *);
} WDI_IPropertyStoreVtbl;
struct WDI_IPropertyStore { WDI_IPropertyStoreVtbl *lpVtbl; };

typedef struct {
    HRESULT (STDMETHODCALLTYPE *QueryInterface)(WDI_IMMDevice *, REFIID, void **);
    ULONG   (STDMETHODCALLTYPE *AddRef)(WDI_IMMDevice *);
    ULONG   (STDMETHODCALLTYPE *Release)(WDI_IMMDevice *);
    HRESULT (STDMETHODCALLTYPE *Activate)(WDI_IMMDevice *, REFIID, DWORD, PROPVARIANT *, void **);
    HRESULT (STDMETHODCALLTYPE *OpenPropertyStore)(WDI_IMMDevice *, DWORD, WDI_IPropertyStore **);
    HRESULT (STDMETHODCALLTYPE *GetId)(WDI_IMMDevice *, LPWSTR *);
    HRESULT (STDMETHODCALLTYPE *GetState)(WDI_IMMDevice *, DWORD *);
} WDI_IMMDeviceVtbl;
struct WDI_IMMDevice { WDI_IMMDeviceVtbl *lpVtbl; };

typedef struct {
    HRESULT (STDMETHODCALLTYPE *QueryInterface)(WDI_IMMDeviceCollection *, REFIID, void **);
    ULONG   (STDMETHODCALLTYPE *AddRef)(WDI_IMMDeviceCollection *);
    ULONG   (STDMETHODCALLTYPE *Release)(WDI_IMMDeviceCollection *);
    HRESULT (STDMETHODCALLTYPE *GetCount)(WDI_IMMDeviceCollection *, UINT *);
    HRESULT (STDMETHODCALLTYPE *Item)(WDI_IMMDeviceCollection *, UINT, WDI_IMMDevice **);
} WDI_IMMDeviceCollectionVtbl;
struct WDI_IMMDeviceCollection { WDI_IMMDeviceCollectionVtbl *lpVtbl; };

typedef struct {
    HRESULT (STDMETHODCALLTYPE *QueryInterface)(WDI_IMMDeviceEnumerator *, REFIID, void **);
    ULONG   (STDMETHODCALLTYPE *AddRef)(WDI_IMMDeviceEnumerator *);
    ULONG   (STDMETHODCALLTYPE *Release)(WDI_IMMDeviceEnumerator *);
    HRESULT (STDMETHODCALLTYPE *EnumAudioEndpoints)(WDI_IMMDeviceEnumerator *, int, DWORD, WDI_IMMDeviceCollection **);
    HRESULT (STDMETHODCALLTYPE *GetDefaultAudioEndpoint)(WDI_IMMDeviceEnumerator *, int, int, WDI_IMMDevice **);
} WDI_IMMDeviceEnumeratorVtbl;
struct WDI_IMMDeviceEnumerator { WDI_IMMDeviceEnumeratorVtbl *lpVtbl; };

static void get_default_ep_id(WDI_IMMDeviceEnumerator *en, int flow, int role, wchar_t out[160]) {
    out[0] = L'\0';
    WDI_IMMDevice *dev = NULL;
    if (en->lpVtbl->GetDefaultAudioEndpoint(en, flow, role, &dev) == S_OK && dev) {
        LPWSTR id = NULL;
        if (dev->lpVtbl->GetId(dev, &id) == S_OK && id) {
            wdi_wcopy(out, 160, id);
            CoTaskMemFree(id);
        }
        dev->lpVtbl->Release(dev);
    }
}

static const wchar_t *map_mm_state(DWORD st) {
    if (st == 1) return L"Active";
    if (st == 2) return L"Disabled";
    if (st == 4) return L"NotPresent";
    if (st == 8) return L"Unplugged";
    return L"Unknown";
}

static const wchar_t *map_form_factor(DWORD ff) {
    switch (ff) {
        case 1: return L"Speakers";
        case 2: return L"LineLevel";
        case 3: return L"Headphones";
        case 4: return L"Microphone";
        case 5: return L"Headset";
        case 6: return L"Handset";
        case 8: return L"SPDIF";
        case 9: return L"HDMI/DisplayPort";
        default: return L"AudioEndpoint";
    }
}

static int try_collect_mmdevice_audio(WdiSnapshot *s, volatile LONG *cancel) {
    static const GUID CLSID_MMDevEnum = { 0xbcde0395,0xe52f,0x467c,{0x8e,0x3d,0xc4,0x57,0x92,0x91,0x69,0x2e} };
    static const GUID IID_IMMDevEnum  = { 0xa95664d2,0x9614,0x4f35,{0xa7,0x46,0xde,0x8d,0xb6,0x36,0x17,0xe6} };
    static const WDI_PROPKEY PK_FRIENDLY = { { 0xa45c254e,0xdf1c,0x4efd,{0x80,0x20,0x67,0xd1,0x46,0xa8,0x50,0xe0} }, 14 };
    static const WDI_PROPKEY PK_FORMFAC  = { { 0x1da5d803,0xd492,0x4edd,{0x8c,0x23,0xe0,0xc0,0xff,0xee,0x7f,0x0e} }, 0 };
    static const WDI_PROPKEY PK_FMT      = { { 0xf19f064d,0x082c,0x4e27,{0xbc,0x73,0x68,0x82,0xa1,0xbb,0x8e,0x4c} }, 0 };

    WDI_IMMDeviceEnumerator *en = NULL;
    if (CoCreateInstance(&CLSID_MMDevEnum, NULL, CLSCTX_ALL, &IID_IMMDevEnum, (void **)&en) != S_OK || !en)
        return 0; /* Windows XP: class not registered -> fall back to winmm */

    wchar_t def_play[160], def_rec[160], def_cplay[160], def_crec[160];
    get_default_ep_id(en, 0 /* eRender */, 0 /* eConsole */, def_play);
    get_default_ep_id(en, 1 /* eCapture */, 0 /* eConsole */, def_rec);
    get_default_ep_id(en, 0 /* eRender */, 2 /* eCommunications */, def_cplay);
    get_default_ep_id(en, 1 /* eCapture */, 2 /* eCommunications */, def_crec);

    int added = 0;
    for (int flow = 0; flow < 2 && !*cancel; flow++) {
        WDI_IMMDeviceCollection *col = NULL;
        if (en->lpVtbl->EnumAudioEndpoints(en, flow, 0x0F /* DEVICE_STATEMASK_ALL */, &col) != S_OK || !col)
            continue;
        UINT cnt = 0;
        col->lpVtbl->GetCount(col, &cnt);
        for (UINT i = 0; i < cnt && !*cancel; i++) {
            WDI_IMMDevice *dev = NULL;
            if (col->lpVtbl->Item(col, i, &dev) != S_OK || !dev) continue;
            WdiAudioItem *a = WDI_PUSH(s->audio, s->audio_count, s->audio_cap, WdiAudioItem);
            if (!a) { dev->lpVtbl->Release(dev); break; }
            added++;
            wdi_wcopy(a->direction, 16, flow == 0 ? L"Render" : L"Capture");
            DWORD st = 0;
            if (dev->lpVtbl->GetState(dev, &st) == S_OK) wdi_wcopy(a->state, 24, map_mm_state(st));
            LPWSTR id = NULL;
            if (dev->lpVtbl->GetId(dev, &id) == S_OK && id) {
                wdi_wcopy(a->endpoint_id, 160, id);
                CoTaskMemFree(id);
            }
            if (flow == 0) {
                a->is_default_play = def_play[0] && wdi_wstreq_ci(a->endpoint_id, def_play);
                a->is_default_comm = def_cplay[0] && wdi_wstreq_ci(a->endpoint_id, def_cplay);
            } else {
                a->is_default_rec = def_rec[0] && wdi_wstreq_ci(a->endpoint_id, def_rec);
                a->is_default_comm = def_crec[0] && wdi_wstreq_ci(a->endpoint_id, def_crec);
            }
            WDI_IPropertyStore *ps = NULL;
            if (dev->lpVtbl->OpenPropertyStore(dev, STGM_READ, &ps) == S_OK && ps) {
                PROPVARIANT pv;
                PropVariantInit(&pv);
                if (ps->lpVtbl->GetValue(ps, &PK_FRIENDLY, &pv) == S_OK && pv.vt == VT_LPWSTR && pv.pwszVal)
                    wdi_wcopy(a->name, 160, pv.pwszVal);
                PropVariantClear(&pv);

                PropVariantInit(&pv);
                if (ps->lpVtbl->GetValue(ps, &PK_FORMFAC, &pv) == S_OK && pv.vt == VT_UI4)
                    wdi_wcopy(a->form_factor, 48, map_form_factor(pv.ulVal));
                PropVariantClear(&pv);

                PropVariantInit(&pv);
                if (ps->lpVtbl->GetValue(ps, &PK_FMT, &pv) == S_OK && pv.vt == VT_BLOB &&
                    pv.blob.cbSize >= sizeof(WAVEFORMATEX) && pv.blob.pBlobData) {
                    const WAVEFORMATEX *wf = (const WAVEFORMATEX *)pv.blob.pBlobData;
                    if (wf->nSamplesPerSec > 0)
                        _snwprintf(a->format_text, 64, L"%luHz/%ubit/%uch",
                                   (unsigned long)wf->nSamplesPerSec,
                                   (unsigned)wf->wBitsPerSample,
                                   (unsigned)wf->nChannels);
                }
                PropVariantClear(&pv);
                ps->lpVtbl->Release(ps);
            }
            if (!a->name[0]) wdi_wcopy(a->name, 160, a->endpoint_id);
            wdi_wcopy(a->driver_or_ctrl, 128, L"MMDeviceAPI (Core Audio COM)");
            dev->lpVtbl->Release(dev);
        }
        col->lpVtbl->Release(col);
    }
    en->lpVtbl->Release(en);
    return added > 0;
}

void wdi_collect_audio(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    /* Controllers from SetupDi MEDIA class */
    static const GUID GUID_MEDIA = { 0x4d36e96c,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    HDEVINFO hdev = SetupDiGetClassDevsW(&GUID_MEDIA, NULL, NULL, DIGCF_PRESENT);
    if (hdev != INVALID_HANDLE_VALUE) {
        SP_DEVINFO_DATA did; did.cbSize = sizeof(did);
        for (DWORD i = 0; !*cancel && SetupDiEnumDeviceInfo(hdev, i, &did); i++) {
            WdiAudioItem *a = WDI_PUSH(s->audio, s->audio_count, s->audio_cap, WdiAudioItem);
            if (!a) break;
            get_dev_reg_str(hdev, &did, SPDRP_FRIENDLYNAME, a->name, 160);
            if (!a->name[0]) get_dev_reg_str(hdev, &did, SPDRP_DEVICEDESC, a->name, 160);
            SetupDiGetDeviceInstanceIdW(hdev, &did, a->endpoint_id, 160, NULL);
            get_dev_reg_str(hdev, &did, SPDRP_MFG, a->driver_or_ctrl, 128);
            wdi_wcopy(a->direction, 16, L"Controller");
            wdi_wcopy(a->state, 24, L"Active");
            wdi_wcopy(a->bus, 32, wdi_wcontains_ci(a->endpoint_id, L"USB") ? L"USB" : L"PCI/HDA");
        }
        SetupDiDestroyDeviceInfoList(hdev);
    }

    /* Prefer MMDeviceAPI on Vista/Win7/Win10/Win11 (untruncated names + Disabled/Unplugged/NotPresent + DefaultComm!) */
    int used_mmdev = try_collect_mmdevice_audio(s, cancel);
    if (!used_mmdev) {
        /* Fallback: winmm.dll (native Windows XP) */
        UINT n_out = waveOutGetNumDevs();
        for (UINT i = 0; i < n_out && !*cancel; i++) {
            WAVEOUTCAPSW wc; memset(&wc, 0, sizeof(wc));
            if (waveOutGetDevCapsW(i, &wc, sizeof(wc)) == MMSYSERR_NOERROR) {
                WdiAudioItem *a = WDI_PUSH(s->audio, s->audio_count, s->audio_cap, WdiAudioItem);
                if (!a) break;
                wdi_wcopy(a->name, 160, wc.szPname);
                _snwprintf(a->endpoint_id, 160, L"winmm:waveOut:%u", i);
                wdi_wcopy(a->direction, 16, L"Render");
                wdi_wcopy(a->state, 24, L"Active");
                a->is_default_play = (i == 0);
                _snwprintf(a->format_text, 64, L"%uch (winmm)", wc.wChannels);
                wdi_wcopy(a->driver_or_ctrl, 128, L"winmm.dll (XP fallback)");
            }
        }
        UINT n_in = waveInGetNumDevs();
        for (UINT i = 0; i < n_in && !*cancel; i++) {
            WAVEINCAPSW wc; memset(&wc, 0, sizeof(wc));
            if (waveInGetDevCapsW(i, &wc, sizeof(wc)) == MMSYSERR_NOERROR) {
                WdiAudioItem *a = WDI_PUSH(s->audio, s->audio_count, s->audio_cap, WdiAudioItem);
                if (!a) break;
                wdi_wcopy(a->name, 160, wc.szPname);
                _snwprintf(a->endpoint_id, 160, L"winmm:waveIn:%u", i);
                wdi_wcopy(a->direction, 16, L"Capture");
                wdi_wcopy(a->state, 24, L"Active");
                a->is_default_rec = (i == 0);
                _snwprintf(a->format_text, 64, L"%uch (winmm)", wc.wChannels);
                wdi_wcopy(a->driver_or_ctrl, 128, L"winmm.dll (XP fallback)");
            }
        }
    }
    if (s->audio_count > 0 && s->modules[8].status != WDI_ST_SUCCESS) {
        s->modules[8].status = WDI_ST_PARTIAL;
    }
    wdi_wcopy(s->modules[8].source, 128,
              used_mmdev ? L"EnumDisplayDevices + EDID + DPI + MMDeviceAPI"
                         : L"EnumDisplayDevices + EDID + DPI + winmm(XP)");
}
