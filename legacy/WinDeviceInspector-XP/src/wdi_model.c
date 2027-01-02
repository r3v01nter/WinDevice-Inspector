#include "wdi_model.h"
#include <stdlib.h>
#include <string.h>
#include <stdio.h>

const wchar_t *wdi_status_name(WdiStatus s, int is_en) {
    switch (s) {
        case WDI_ST_SUCCESS:           return is_en ? L"Success" : L"\x6210\x529F";
        case WDI_ST_PARTIAL:           return is_en ? L"Partial" : L"\x90E8\x5206\x6210\x529F";
        case WDI_ST_PERMISSION_DENIED: return is_en ? L"PermissionDenied" : L"\x6743\x9650\x4E0D\x8DB3";
        case WDI_ST_UNSUPPORTED:       return is_en ? L"Unsupported" : L"\x4E0D\x652F\x6301";
        case WDI_ST_UNAVAILABLE:       return is_en ? L"Unavailable" : L"\x4E0D\x53EF\x83B7\x53D6";
        case WDI_ST_FAILED:            return is_en ? L"Failed" : L"\x67E5\x8BE2\x5931\x8D25";
        case WDI_ST_NOT_FOUND:         return is_en ? L"NotFound" : L"\x672A\x627E\x5230";
        case WDI_ST_NOT_RUN:           return is_en ? L"NotRun" : L"\x672A\x6267\x884C";
        default:                       return L"Unknown";
    }
}

void *wdi_arr_push(void **arr, size_t *count, size_t *cap, size_t elem_size) {
    if (*count >= *cap) {
        size_t new_cap = *cap ? (*cap * 2) : 16;
        void *p = realloc(*arr, new_cap * elem_size);
        if (!p) return NULL;
        *arr = p;
        *cap = new_cap;
    }
    unsigned char *slot = (unsigned char *)(*arr) + (*count) * elem_size;
    memset(slot, 0, elem_size);
    (*count)++;
    return slot;
}

static const struct {
    int ch;
    const wchar_t *id;
    const wchar_t *zh;
    const wchar_t *en;
} CH_DEFS[WDI_CHAPTER_COUNT] = {
    {  1, L"basic_system",       L"\x8BA1\x7B97\x673A\x6982\x8FF0",               L"Computer Overview" },
    {  2, L"cpu_info",           L"\x5904\x7406\x5668 (CPU)",                      L"Processor (CPU)" },
    {  3, L"gpu_info",           L"\x56FE\x5F62\x5904\x7406\x5668 (GPU)",          L"Graphics (GPU)" },
    {  4, L"mobo_bios",          L"\x4E3B\x677F\x4E0E BIOS/SMBIOS",                L"Motherboard & BIOS" },
    {  5, L"memory_dimm",        L"\x5185\x5B58\x6A21\x5757 (RAM)",                L"Memory (DIMM)" },
    {  6, L"pnp_devices",        L"PnP \x8BBE\x5907\x7BA1\x7406\x5668",            L"PnP Device Manager" },
    {  7, L"drivers",            L"\x9A71\x52A8\x7A0B\x5E8F\x4FE1\x606F",          L"Signed Drivers" },
    {  8, L"storage_smart",      L"\x5B58\x50A8\x4E0E SMART",                      L"Storage & SMART" },
    {  9, L"display_audio",      L"\x663E\x793A\x5668\x4E0E\x97F3\x9891",          L"Displays & Audio" },
    { 10, L"network_links",      L"\x7F51\x7EDC\x4E0E\x8FDE\x63A5",                L"Network & Connections" },
    { 11, L"runtimes_health",    L"\x7CFB\x7EDF\x914D\x7F6E/\x8FD0\x884C\x5E93/\x5065\x5EB7", L"System, Runtimes & Health" },
    { 12, L"power_battery",      L"\x7535\x6E90\x4E0E\x7535\x6C60",                L"Power & Battery" },
    { 13, L"windows_security",   L"Windows \x5B89\x5168\x72B6\x6001",              L"Windows Security" },
    { 14, L"events_crashes",     L"\x7CFB\x7EDF\x9519\x8BEF\x4E8B\x4EF6\x4E0E\x8F6C\x50A8", L"Events & Crash Dumps" },
    { 15, L"coverage_summary",   L"\x91C7\x96C6\x5B8C\x6574\x6027\x4E0E\x6765\x6E90", L"Coverage & Sources" },
};

void wdi_snapshot_init(WdiSnapshot *s, const wchar_t *portable_root) {
    memset(s, 0, sizeof(*s));
    s->battery_pct = -1;
    s->fw_domain = -1; s->fw_private = -1; s->fw_public = -1;
    s->uac_enabled = -1; s->hvci_state = -1; s->defender_rtp = -1;
    s->pending_reboot = -1;
    s->minidump_status = WDI_ST_NOT_RUN;
    s->wer_status = WDI_ST_NOT_RUN;
    wdi_wcopy(s->portable_root, MAX_PATH, portable_root);
    for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
        s->modules[i].chapter = CH_DEFS[i].ch;
        wdi_wcopy(s->modules[i].id, 48, CH_DEFS[i].id);
        wdi_wcopy(s->modules[i].name_zh, 64, CH_DEFS[i].zh);
        wdi_wcopy(s->modules[i].name_en, 64, CH_DEFS[i].en);
        s->modules[i].status = WDI_ST_NOT_RUN;
    }
}

void wdi_snapshot_free(WdiSnapshot *s) {
    if (!s) return;
    if (s->disks) {
        for (size_t i = 0; i < s->disk_count; i++) {
            if (s->disks[i].attrs) free(s->disks[i].attrs);
        }
        free(s->disks);
    }
    if (s->errors) free(s->errors);
    if (s->dimms) free(s->dimms);
    if (s->gpus) free(s->gpus);
    if (s->pnp) free(s->pnp);
    if (s->volumes) free(s->volumes);
    if (s->displays) free(s->displays);
    if (s->audio) free(s->audio);
    if (s->adapters) free(s->adapters);
    if (s->conns) free(s->conns);
    if (s->runtimes) free(s->runtimes);
    if (s->health) free(s->health);
    if (s->events) free(s->events);
    if (s->imported_text) free(s->imported_text);
    memset(s, 0, sizeof(*s));
}

void wdi_snapshot_add_error(WdiSnapshot *s, const wchar_t *src, const wchar_t *code, const wchar_t *msg) {
    if (!s) return;
    WdiError *e = WDI_PUSH(s->errors, s->error_count, s->error_cap, WdiError);
    if (!e) return;
    wdi_wcopy(e->source, 128, src ? src : L"Unknown");
    wdi_wcopy(e->code, 48, code ? code : L"ERR");
    wdi_wcopy(e->message, 256, msg ? msg : L"");
}

void wdi_settings_default(WdiSettings *cfg, const wchar_t *exe_dir) {
    memset(cfg, 0, sizeof(*cfg));
    cfg->ui_lang_en = 0;
    cfg->report_lang = 0; /* ZH */
    cfg->auto_elevate = 0;
    cfg->redact_hostname = 1;
    cfg->redact_paths = 1;
    cfg->redact_serials = 1;
    cfg->redact_mac = 1;
    cfg->redact_ipv4 = 1;
    cfg->redact_pnp = 1;
    wdi_wcopy(cfg->portable_root, MAX_PATH, exe_dir ? exe_dir : L".");
}

static void settings_ini_path(const wchar_t *root, wchar_t out[MAX_PATH]) {
    _snwprintf(out, MAX_PATH, L"%s\\wdi_legacy_settings.ini", root);
    out[MAX_PATH - 1] = L'\0';
}

static void load_settings_fields_from_ini(WdiSettings *cfg, const wchar_t *ini) {
    cfg->ui_lang_en = GetPrivateProfileIntW(L"UI", L"LangEn", cfg->ui_lang_en, ini) ? 1 : 0;
    cfg->report_lang = GetPrivateProfileIntW(L"Report", L"Lang", cfg->report_lang, ini);
    if (cfg->report_lang < 0 || cfg->report_lang > 2) cfg->report_lang = 0;
    cfg->auto_elevate = GetPrivateProfileIntW(L"App", L"AutoElevate", cfg->auto_elevate, ini) ? 1 : 0;
    cfg->redact_hostname = GetPrivateProfileIntW(L"Redaction", L"Hostname", cfg->redact_hostname, ini) ? 1 : 0;
    cfg->redact_paths = GetPrivateProfileIntW(L"Redaction", L"Paths", cfg->redact_paths, ini) ? 1 : 0;
    cfg->redact_serials = GetPrivateProfileIntW(L"Redaction", L"Serials", cfg->redact_serials, ini) ? 1 : 0;
    cfg->redact_mac = GetPrivateProfileIntW(L"Redaction", L"Mac", cfg->redact_mac, ini) ? 1 : 0;
    cfg->redact_ipv4 = GetPrivateProfileIntW(L"Redaction", L"Ipv4", cfg->redact_ipv4, ini) ? 1 : 0;
    cfg->redact_pnp = GetPrivateProfileIntW(L"Redaction", L"Pnp", cfg->redact_pnp, ini) ? 1 : 0;
}

int wdi_settings_load(WdiSettings *cfg, const wchar_t *exe_dir) {
    wdi_settings_default(cfg, exe_dir);
    wchar_t exe_ini[MAX_PATH];
    settings_ini_path(exe_dir, exe_ini);
    if (GetFileAttributesW(exe_ini) == INVALID_FILE_ATTRIBUTES) return 0;

    wchar_t custom_root[MAX_PATH];
    if (GetPrivateProfileStringW(L"App", L"PortableRoot", L"", custom_root, MAX_PATH, exe_ini) > 0) {
        wdi_wtrim(custom_root);
        if (custom_root[0]) wdi_wcopy(cfg->portable_root, MAX_PATH, custom_root);
    }

    if (exe_dir && exe_dir[0] && _wcsicmp(exe_dir, cfg->portable_root) != 0) {
        wchar_t root_ini[MAX_PATH];
        settings_ini_path(cfg->portable_root, root_ini);
        if (GetFileAttributesW(root_ini) != INVALID_FILE_ATTRIBUTES) {
            load_settings_fields_from_ini(cfg, root_ini);
            return 1;
        }
    }
    load_settings_fields_from_ini(cfg, exe_ini);
    return 1;
}

static int ensure_dir_safe_for_ini(const wchar_t *root_dir, const wchar_t *ini) {
    if (!wdi_path_is_inside_root(root_dir, ini) || wdi_path_has_reparse_in_chain(root_dir, ini)) return 0;
    if (GetFileAttributesW(root_dir) == INVALID_FILE_ATTRIBUTES) {
        if (!CreateDirectoryW(root_dir, NULL)) {
            DWORD e = GetLastError();
            if (e != ERROR_ALREADY_EXISTS) return 0;
        }
    }
    return !wdi_path_has_reparse_in_chain(root_dir, ini);
}

static int write_bootstrap_root_ini_safe(const wchar_t *exe_dir, const wchar_t *portable_root) {
    if (!exe_dir || !exe_dir[0] || !portable_root || !portable_root[0]) return 0;
    wchar_t ini[MAX_PATH];
    settings_ini_path(exe_dir, ini);
    if (!ensure_dir_safe_for_ini(exe_dir, ini)) return 0;
    /* Keep only minimal [App] PortableRoot pointer in exe_dir; never duplicate full preferences/privacy flags (C11). */
    WritePrivateProfileSectionW(L"UI", NULL, ini);
    WritePrivateProfileSectionW(L"Report", NULL, ini);
    WritePrivateProfileSectionW(L"Redaction", NULL, ini);
    WritePrivateProfileSectionW(L"App", NULL, ini);
    if (wdi_path_has_reparse_in_chain(exe_dir, ini)) return 0;
    return WritePrivateProfileStringW(L"App", L"PortableRoot", portable_root, ini) ? 1 : 0;
}

static int write_settings_ini_safe(const wchar_t *root_dir, const WdiSettings *cfg) {
    if (!root_dir || !root_dir[0] || !cfg) return 0;
    wchar_t ini[MAX_PATH];
    settings_ini_path(root_dir, ini);
    if (!ensure_dir_safe_for_ini(root_dir, ini)) return 0;
    wchar_t buf[32];
    int ok = 1;
    _snwprintf(buf, 32, L"%d", cfg->ui_lang_en); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"UI", L"LangEn", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->report_lang); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Report", L"Lang", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->auto_elevate); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"App", L"AutoElevate", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_hostname); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Hostname", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_paths); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Paths", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_serials); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Serials", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_mac); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Mac", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_ipv4); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Ipv4", buf, ini);
    _snwprintf(buf, 32, L"%d", cfg->redact_pnp); buf[31] = L'\0'; ok &= WritePrivateProfileStringW(L"Redaction", L"Pnp", buf, ini);
    ok &= WritePrivateProfileStringW(L"App", L"PortableRoot", cfg->portable_root, ini);
    return ok ? 1 : 0;
}

int wdi_settings_save(const WdiSettings *cfg, const wchar_t *exe_dir) {
    if (!cfg || !cfg->portable_root[0]) return 0;
    int ok = write_settings_ini_safe(cfg->portable_root, cfg);
    if (exe_dir && exe_dir[0] && _wcsicmp(exe_dir, cfg->portable_root) != 0) {
        ok &= write_bootstrap_root_ini_safe(exe_dir, cfg->portable_root);
    }
    return ok ? 1 : 0;
}
