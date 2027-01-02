#include "wdi_ui.h"
#include "wdi_collect.h"
#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <shellapi.h>
#include <objbase.h>

static void get_exe_dir(wchar_t out[MAX_PATH]) {
    out[0] = L'\0';
    DWORD n = GetModuleFileNameW(NULL, out, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) { wdi_wcopy(out, MAX_PATH, L"."); return; }
    wchar_t *slash = wcsrchr(out, L'\\');
    if (slash) *slash = L'\0';
}

static int run_headless_scan_and_exit(const wchar_t *out_dir) {
    CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    WdiSettings cfg;
    wdi_settings_default(&cfg, out_dir);
    cfg.report_lang = 0; /* ZH */
    WdiSnapshot snap;
    wdi_snapshot_init(&snap, out_dir);
    volatile LONG cancel = 0;
    wdi_run_scan(&snap, 0x7FFFu, L"FullScan", &cancel, NULL, NULL);
    wchar_t err[256] = L"";
    int ok = wdi_save_raw_report(&snap, &cfg, err);
    /* Write concise non-PII diagnostic metrics for automated host verification */
    if (ok) {
        wchar_t meta[MAX_PATH];
        _snwprintf(meta, MAX_PATH, L"%s\\wdi_legacy_probe_summary.txt", out_dir);
        meta[MAX_PATH - 1] = L'\0';
        WdiStrBuf b; wdi_sb_init(&b);
        wdi_sb_appendf(&b, L"OS_BUILD=%lu\r\nOS_PRODUCT=%s\r\n", (unsigned long)snap.basic.os_build, snap.basic.os_product);
        wdi_sb_appendf(&b, L"CPU_CORES=%lu\r\nDIMMS=%u\r\nGPUS=%u\r\nPNP=%u\r\nDISKS=%u\r\nVOLS=%u\r\nDISPLAYS=%u\r\nAUDIO=%u\r\nADAPTERS=%u\r\nCONNS=%u\r\nRUNTIMES=%u\r\nHEALTH=%u\r\nEVENTS=%u\r\nMINIDUMPS=%d\r\nWER=%d\r\nDURATION_MS=%lu\r\n",
                       (unsigned long)snap.basic.cpu_logical_cores,
                       (unsigned)snap.dimm_count, (unsigned)snap.gpu_count, (unsigned)snap.pnp_count,
                       (unsigned)snap.disk_count, (unsigned)snap.vol_count, (unsigned)snap.display_count,
                       (unsigned)snap.audio_count, (unsigned)snap.adapter_count, (unsigned)snap.conn_count,
                       (unsigned)snap.runtime_count, (unsigned)snap.health_count, (unsigned)snap.event_count,
                       snap.minidump_count, snap.wer_count, (unsigned long)snap.total_duration_ms);
        if (snap.gpu_count > 0) {
            wdi_sb_appendf(&b, L"GPU0_VRAM_BYTES=%I64u\r\nGPU0_PCIE=%s\r\n",
                           snap.gpus[0].vram_bytes, snap.gpus[0].pcie_link);
        }
        if (snap.display_count > 0) {
            wdi_sb_appendf(&b, L"DSP0_EDID=%d\r\nDSP0_SCALE=%d\r\nDSP0_TIMING=%s\r\n",
                           snap.displays[0].has_edid, snap.displays[0].scale_pct, snap.displays[0].timing_summary);
        }
        wdi_sb_appendf(&b, L"REPORT_SHA256=%s\r\n", snap.last_report_sha256);
        wchar_t meta_err[256] = L"";
        if (!wdi_write_utf8_bom_file_atomic_in_root(out_dir, meta, wdi_sb_cstr(&b), NULL, meta_err, 256)) {
            ok = 0;
        }
        wdi_sb_free(&b);
    }
    wdi_snapshot_free(&snap);
    CoUninitialize();
    return ok ? 0 : 1;
}

int WINAPI WinMain(HINSTANCE hinst, HINSTANCE prev, LPSTR cmd_a, int show) {
    (void)prev; (void)cmd_a;
    wchar_t exe_dir[MAX_PATH];
    get_exe_dir(exe_dir);

    int argc = 0;
    LPWSTR *argv = CommandLineToArgvW(GetCommandLineW(), &argc);
    const wchar_t *override_root = NULL;
    const wchar_t *scan_out_dir = NULL;
    int initial_page = PAGE_OVERVIEW;
    if (argv) {
        for (int i = 1; i < argc; i++) {
            if (_wcsicmp(argv[i], L"--portable-root") == 0 && i + 1 < argc) {
                override_root = argv[++i];
            } else if (_wcsicmp(argv[i], L"--scan-and-exit") == 0 && i + 1 < argc) {
                scan_out_dir = argv[++i];
            } else if (_wcsicmp(argv[i], L"--page") == 0 && i + 1 < argc) {
                initial_page = _wtoi(argv[++i]);
                if (initial_page < 0 || initial_page >= PAGE_COUNT) initial_page = PAGE_OVERVIEW;
            }
        }
    }
    if (scan_out_dir) {
        int rc = run_headless_scan_and_exit(scan_out_dir);
        if (argv) LocalFree(argv);
        return rc;
    }

    int rc = wdi_ui_run(hinst, show, exe_dir, override_root, initial_page);
    if (argv) LocalFree(argv);
    return rc;
}
