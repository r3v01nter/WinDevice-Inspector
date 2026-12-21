#include "wdi_collect.h"
#include <objbase.h>
#include <stdio.h>

static void run_mod(WdiSnapshot *s, int idx, uint32_t mask, volatile LONG *cancel,
                    WdiProgressFn prog, void *user, int pct, void (*fn)(WdiSnapshot *, volatile LONG *)) {
    if (*cancel) {
        s->modules[idx].status = WDI_ST_NOT_RUN;
        wdi_wcopy(s->modules[idx].note, 256, L"Canceled");
        return;
    }
    if (!(mask & (1u << idx))) {
        s->modules[idx].status = WDI_ST_NOT_RUN;
        return;
    }
    if (prog) prog(idx + 1, pct, s->modules[idx].name_zh, user);
    DWORD t0 = GetTickCount();
    fn(s, cancel);
    s->modules[idx].duration_ms = GetTickCount() - t0;
    if (*cancel && s->modules[idx].status == WDI_ST_NOT_RUN) {
        wdi_wcopy(s->modules[idx].note, 256, L"Canceled");
    }
}

int wdi_run_scan(WdiSnapshot *snap, uint32_t chapter_mask, const wchar_t *mode_name,
                 volatile LONG *cancel, WdiProgressFn progress, void *user) {
    DWORD total_t0 = GetTickCount();
    SYSTEMTIME st_start, st_end;
    GetLocalTime(&st_start);
    wdi_fmt_sys_time_iso(&st_start, snap->started_local, 48);
    wdi_wcopy(snap->mode_name, 32, mode_name ? mode_name : L"FullScan");
    snap->is_elevated = wdi_is_process_elevated();

    /* Generate GUID ScanId */
    GUID gid;
    if (CoCreateGuid(&gid) == S_OK) {
        _snwprintf(snap->scan_id, 40,
                   L"%08lx-%04x-%04x-%02x%02x-%02x%02x%02x%02x%02x%02x",
                   (unsigned long)gid.Data1, gid.Data2, gid.Data3,
                   gid.Data4[0], gid.Data4[1], gid.Data4[2], gid.Data4[3],
                   gid.Data4[4], gid.Data4[5], gid.Data4[6], gid.Data4[7]);
        snap->scan_id_ok = 1;
    }

    if ((chapter_mask & ((1u << 0) | (1u << 1) | (1u << 3) | (1u << 4))) && !*cancel) {
        if (progress) progress(1, 5, L"OS / CPU / Motherboard / SMBIOS", user);
        DWORD t0 = GetTickCount();
        wdi_collect_basic_cpu_mobo(snap, cancel);
        DWORD dt = GetTickCount() - t0;
        snap->modules[0].duration_ms = dt;
        snap->modules[1].duration_ms = dt;
        snap->modules[3].duration_ms = dt;
        snap->modules[4].duration_ms = dt;
    }
    run_mod(snap, 2, chapter_mask, cancel, progress, user, 18, wdi_collect_gpus);
    if ((chapter_mask & ((1u << 5) | (1u << 6))) && !*cancel) {
        if (progress) progress(6, 28, L"PnP Devices & Drivers", user);
        DWORD t0 = GetTickCount();
        wdi_collect_pnp_and_drivers(snap, cancel);
        snap->modules[5].duration_ms = GetTickCount() - t0;
        snap->modules[6].duration_ms = snap->modules[5].duration_ms;
    }
    run_mod(snap, 7, chapter_mask, cancel, progress, user, 42, wdi_collect_storage_and_smart);
    if ((chapter_mask & (1u << 8)) && !*cancel) {
        if (progress) progress(9, 55, L"Displays / EDID / Audio", user);
        DWORD t0 = GetTickCount();
        wdi_collect_displays(snap, cancel);
        wdi_collect_audio(snap, cancel);
        snap->modules[8].duration_ms = GetTickCount() - t0;
    }
    run_mod(snap, 9, chapter_mask, cancel, progress, user, 68, wdi_collect_network);
    if ((chapter_mask & (1u << 10)) && !*cancel) {
        if (progress) progress(11, 78, L"Runtimes & Startup Health", user);
        DWORD t0 = GetTickCount();
        wdi_collect_runtimes(snap, cancel);
        wdi_collect_health_and_startup(snap, cancel);
        snap->modules[10].duration_ms = GetTickCount() - t0;
    }
    run_mod(snap, 11, chapter_mask, cancel, progress, user, 84, wdi_collect_power);
    run_mod(snap, 12, chapter_mask, cancel, progress, user, 89, wdi_collect_security);
    run_mod(snap, 13, chapter_mask, cancel, progress, user, 94, wdi_collect_events_and_dumps);

    snap->modules[14].status = WDI_ST_SUCCESS;
    wdi_wcopy(snap->modules[14].source, 128, L"Internal Aggregation");
    snap->total_duration_ms = GetTickCount() - total_t0;
    GetLocalTime(&st_end);
    wdi_fmt_sys_time_iso(&st_end, snap->ended_local, 48);
    if (progress) progress(15, 100, *cancel ? L"Canceled" : L"Done", user);
    return *cancel ? 0 : 1;
}
