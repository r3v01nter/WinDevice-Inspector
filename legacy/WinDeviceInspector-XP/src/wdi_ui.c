#include "wdi_ui.h"
#include "wdi_collect.h"
#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <shellapi.h>
#include <objbase.h>
#include <windowsx.h>

static WNDPROC g_orig_btn_proc = NULL;
static WNDPROC g_orig_hdr_proc = NULL;
static int g_sort_col = -1;
static int g_sort_asc = 1;
static HWND g_sort_lv = NULL;

static int CALLBACK lv_cmp_rows(LPARAM idx1, LPARAM idx2, LPARAM col_param) {
    int col = (int)col_param;
    wchar_t a[256] = L"", b[256] = L"";
    ListView_GetItemText(g_sort_lv, (int)idx1, col, a, 256);
    ListView_GetItemText(g_sort_lv, (int)idx2, col, b, 256);
    /* Numeric compare when both cells start with digits and contain only digits/spaces/ms */
    wchar_t *ea = NULL, *eb = NULL;
    int da = (a[0] >= L'0' && a[0] <= L'9');
    int db = (b[0] >= L'0' && b[0] <= L'9');
    int cmp = 0;
    if (da && db) {
        double va = wcstod(a, &ea);
        double vb = wcstod(b, &eb);
        if (ea && eb && (ea[0] == L'\0' || wcscmp(ea, L" ms") == 0 || wcscmp(ea, L"ms") == 0) &&
            (eb[0] == L'\0' || wcscmp(eb, L" ms") == 0 || wcscmp(eb, L"ms") == 0)) {
            cmp = (va < vb) ? -1 : ((va > vb) ? 1 : 0);
        } else {
            cmp = _wcsicmp(a, b);
        }
    } else {
        cmp = _wcsicmp(a, b);
    }
    return g_sort_asc ? cmp : -cmp;
}

/* Dynamic light-mode helpers (Win10 1903+/Win11 only; zero static imports, 100% XP-safe!) */
static int try_force_light_app_mode(void) {
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    if (ov.major < 10 || ov.build < 18362) return 0;
    HMODULE uxt = LoadLibraryW(L"uxtheme.dll");
    if (!uxt) return 0;
    typedef int (WINAPI *PFN_SetPreferredAppMode)(int);
    typedef void (WINAPI *PFN_RefreshImmersive)(void);
    typedef void (WINAPI *PFN_FlushMenuThemes)(void);
    PFN_SetPreferredAppMode fn_mode = (PFN_SetPreferredAppMode)(void *)GetProcAddress(uxt, MAKEINTRESOURCEA(135));
    PFN_RefreshImmersive fn_refresh = (PFN_RefreshImmersive)(void *)GetProcAddress(uxt, MAKEINTRESOURCEA(104));
    PFN_FlushMenuThemes fn_flush = (PFN_FlushMenuThemes)(void *)GetProcAddress(uxt, MAKEINTRESOURCEA(136));
    int ok = 0;
    if (fn_mode) { fn_mode(3 /* ForceLight */); ok = 1; }
    if (fn_refresh) fn_refresh();
    if (fn_flush) fn_flush();
    return ok;
}

static void try_disable_dark_titlebar(HWND hwnd) {
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    if (ov.major < 10 || ov.build < 17763) return;
    HMODULE dwm = LoadLibraryW(L"dwmapi.dll");
    if (!dwm) return;
    typedef HRESULT (WINAPI *PFN_DwmSetWindowAttribute)(HWND, DWORD, LPCVOID, DWORD);
    PFN_DwmSetWindowAttribute fn = (PFN_DwmSetWindowAttribute)(void *)GetProcAddress(dwm, "DwmSetWindowAttribute");
    if (fn) {
        BOOL dark = FALSE;
        fn(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, &dark, sizeof(dark));
        if (ov.build < 18985) fn(hwnd, 19, &dark, sizeof(dark));
    }
    FreeLibrary(dwm);
}

static void try_allow_dark_for_window(HWND hw, BOOL allow) {
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    if (ov.major < 10 || ov.build < 18362) return;
    HMODULE uxt = LoadLibraryW(L"uxtheme.dll");
    if (!uxt) return;
    typedef BOOL (WINAPI *PFN_AllowDarkModeForWindow)(HWND, BOOL);
    PFN_AllowDarkModeForWindow fn = (PFN_AllowDarkModeForWindow)(void *)GetProcAddress(uxt, MAKEINTRESOURCEA(133));
    if (fn) fn(hw, allow);
    FreeLibrary(uxt);
}

static void try_set_ctrl_theme(HWND hw, const wchar_t *app_name, const wchar_t *id_list) {
    HMODULE uxt = LoadLibraryW(L"uxtheme.dll");
    if (!uxt) return;
    typedef HRESULT (WINAPI *PFN_SetWindowTheme)(HWND, LPCWSTR, LPCWSTR);
    PFN_SetWindowTheme fn = (PFN_SetWindowTheme)(void *)GetProcAddress(uxt, "SetWindowTheme");
    if (fn) fn(hw, app_name, id_list);
    FreeLibrary(uxt);
}

void wdi_ui_expand_long_path(const wchar_t *in, wchar_t out[MAX_PATH]) {
    if (!in || !in[0]) { out[0] = L'\0'; return; }
    DWORD n = GetLongPathNameW(in, out, MAX_PATH);
    if (n == 0 || n >= MAX_PATH) wdi_wcopy(out, MAX_PATH, in);
}

static void init_dpi_metrics(WdiApp *app) {
    HDC dc = GetDC(NULL);
    int dpi = dc ? GetDeviceCaps(dc, LOGPIXELSY) : 96;
    if (dc) ReleaseDC(NULL, dc);
    if (dpi < 96) dpi = 96;
    if (dpi > 288) dpi = 288;
    app->dpi = dpi;
    app->splitter_w = wdi_s(app, 5);
}

static HFONT create_best_ui_font(int dpi, int pt_size, int bold) {
    int h = -MulDiv(pt_size, dpi, 72);
    static const wchar_t *CANDS[] = { L"Microsoft YaHei UI", L"Microsoft YaHei", L"SimSun", L"Tahoma", NULL };
    for (int i = 0; CANDS[i]; i++) {
        HFONT f = CreateFontW(h, 0, 0, 0, bold ? FW_SEMIBOLD : FW_NORMAL, FALSE, FALSE, FALSE,
                              DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                              CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, CANDS[i]);
        if (f) return f;
    }
    return (HFONT)GetStockObject(DEFAULT_GUI_FONT);
}

static void measure_font_metrics(WdiApp *app) {
    HDC dc = GetDC(app->hwnd_main);
    int fh = wdi_s(app, 14);
    if (dc) {
        HFONT of = (HFONT)SelectObject(dc, app->font_ui);
        TEXTMETRICW tm;
        if (GetTextMetricsW(dc, &tm)) {
            fh = tm.tmHeight + tm.tmExternalLeading;
        }
        SelectObject(dc, of);
        ReleaseDC(app->hwnd_main, dc);
    }
    app->font_h = fh;
    app->row_h  = fh + wdi_s(app, 8);
    app->btn_h  = fh + wdi_s(app, 10);
    app->hdr_h  = fh + wdi_s(app, 14);
    app->tb_h   = app->btn_h + wdi_s(app, 10);
    app->st_h   = fh + wdi_s(app, 12);
    app->card_h = fh * 2 + wdi_s(app, 18);
    if (app->row_h < wdi_s(app, 22)) app->row_h = wdi_s(app, 22);
    if (app->btn_h < wdi_s(app, 24)) app->btn_h = wdi_s(app, 24);
    if (app->tb_h  < wdi_s(app, 34)) app->tb_h  = wdi_s(app, 34);
    if (app->st_h  < wdi_s(app, 26)) app->st_h  = wdi_s(app, 26);
    if (app->card_h < wdi_s(app, 52)) app->card_h = wdi_s(app, 52);
}

int wdi_measure_btn_w(WdiApp *app, HWND hwnd_btn, int bold, int min_px96) {
    int min_w = wdi_s(app, min_px96);
    if (!hwnd_btn) return min_w;
    wchar_t text[160];
    GetWindowTextW(hwnd_btn, text, 160);
    if (!text[0]) return min_w;
    HDC dc = GetDC(hwnd_btn);
    int w = min_w;
    if (dc) {
        HFONT of = (HFONT)SelectObject(dc, bold ? app->font_bold : app->font_ui);
        SIZE sz = { 0, 0 };
        if (GetTextExtentPoint32W(dc, text, (int)wcslen(text), &sz)) {
            w = sz.cx + wdi_s(app, 24);
        }
        SelectObject(dc, of);
        ReleaseDC(hwnd_btn, dc);
    }
    return w > min_w ? w : min_w;
}

void wdi_ui_autofit_last_col(HWND lv) {
    if (!lv || !IsWindow(lv)) return;
    HWND hdr = ListView_GetHeader(lv);
    int cols = hdr ? Header_GetItemCount(hdr) : 0;
    if (cols <= 0) return;
    RECT rc; GetClientRect(lv, &rc);
    /* ClientRect already excludes any active vertical scrollbar — fill exact width! */
    int avail = rc.right;
    if (avail < 120) return;
    int used = 0;
    for (int i = 0; i < cols - 1; i++) used += ListView_GetColumnWidth(lv, i);
    int dpi = 96;
    HDC dc = GetDC(lv);
    if (dc) { dpi = GetDeviceCaps(dc, LOGPIXELSY); ReleaseDC(lv, dc); }
    if (dpi < 96) dpi = 96;
    int min_last = MulDiv(98, dpi, 96);
    int min_floor = MulDiv(122, dpi, 96);
    if (used + min_last > avail && cols >= 2) {
        int excess = (used + min_last) - avail;
        for (int pass = 0; pass < 4 && excess > 0; pass++) {
            int widest_i = -1, widest_w = 0;
            for (int i = 0; i < cols - 1; i++) {
                int cw = ListView_GetColumnWidth(lv, i);
                if (cw > widest_w) { widest_w = cw; widest_i = i; }
            }
            if (widest_i < 0 || widest_w <= min_floor) break;
            int cut = widest_w - min_floor;
            if (cut > excess) cut = excess;
            ListView_SetColumnWidth(lv, widest_i, widest_w - cut);
            used -= cut;
            excess -= cut;
        }
    }
    int remain = avail - used;
    if (remain < min_last) remain = min_last;
    ListView_SetColumnWidth(lv, cols - 1, remain);
}

void wdi_ui_sync_detail_scroll(WdiApp *app) {
    if (!app || !app->hwnd_detail_wrap || !IsWindowVisible(app->hwnd_detail_wrap)) return;
    RECT rc; GetClientRect(app->hwnd_detail_wrap, &rc);
    int ch = rc.bottom - rc.top;
    int line_h = app->font_h > 0 ? app->font_h : 16;
    int visible_lines = (ch - 4) / line_h;
    if (visible_lines < 1) visible_lines = 1;
    int total_lines = (int)SendMessageW(app->hwnd_detail_wrap, EM_GETLINECOUNT, 0, 0);
    ShowScrollBar(app->hwnd_detail_wrap, SB_VERT, total_lines > visible_lines);
}

void wdi_ui_set_detail_text(WdiApp *app, const wchar_t *text) {
    if (!app || !app->hwnd_detail_wrap) return;
    SetWindowTextW(app->hwnd_detail_wrap, text ? text : L"");
    wdi_ui_sync_detail_scroll(app);
}

void wdi_ui_update_settings_scroll(WdiApp *app) {
    if (!app || !app->hwnd_set_panel || !IsWindow(app->hwnd_set_panel)) return;
    RECT rc; GetClientRect(app->hwnd_set_panel, &rc);
    int page = rc.bottom > 1 ? rc.bottom : 1;
    int max_scroll = app->set_content_h > page ? app->set_content_h - page : 0;
    if (app->set_scroll_y > max_scroll) app->set_scroll_y = max_scroll;
    if (app->set_scroll_y < 0) app->set_scroll_y = 0;

    SCROLLINFO si; memset(&si, 0, sizeof(si));
    si.cbSize = sizeof(si);
    si.fMask = SIF_RANGE | SIF_PAGE | SIF_POS;
    si.nMin = 0;
    si.nMax = app->set_content_h > 0 ? app->set_content_h - 1 : 0;
    si.nPage = (UINT)page;
    si.nPos = app->set_scroll_y;
    SetScrollInfo(app->hwnd_set_panel, SB_VERT, &si, TRUE);
    ShowScrollBar(app->hwnd_set_panel, SB_VERT, max_scroll > 0);
}

void wdi_ui_copy_clipboard(HWND hwnd, const wchar_t *text) {
    if (!text) return;
    if (!OpenClipboard(hwnd)) return;
    EmptyClipboard();
    size_t bytes = (wcslen(text) + 1) * sizeof(wchar_t);
    HGLOBAL hg = GlobalAlloc(GMEM_MOVEABLE, bytes);
    if (hg) {
        void *p = GlobalLock(hg);
        if (p) { memcpy(p, text, bytes); GlobalUnlock(hg); }
        SetClipboardData(CF_UNICODETEXT, hg);
    }
    CloseClipboard();
}

void wdi_ui_set_status(WdiApp *app, const wchar_t *msg, int pct) {
    wdi_wcopy(app->status_text, 256, msg ? msg : L"");
    if (pct >= 0 && pct <= 100) {
        app->progress_pct = pct;
        if (app->hwnd_progress) SendMessageW(app->hwnd_progress, PBM_SETPOS, pct, 0);
    }
    RECT rc; GetClientRect(app->hwnd_main, &rc);
    rc.top = rc.bottom - app->st_h;
    InvalidateRect(app->hwnd_main, &rc, FALSE);
}

void wdi_ui_update_badge(WdiApp *app) {
    if (!app->has_snap) {
        wdi_wcopy(app->badge_text, 256, wdi_ui_t(app, L"尚未加载扫描报告", L"No report loaded"));
    } else {
        const wchar_t *mode = app->snap.is_imported_report
            ? wdi_ui_t(app, L"外部导入", L"Imported")
            : (wdi_wcontains_ci(app->snap.mode_name, L"Targeted")
               ? wdi_ui_t(app, L"专项扫描", L"Targeted")
               : wdi_ui_t(app, L"全面扫描", L"FullScan"));
        const wchar_t *priv = app->snap.is_elevated
            ? wdi_ui_t(app, L"管理员", L"Admin")
            : wdi_ui_t(app, L"标准用户", L"Standard");
        _snwprintf(app->badge_text, 256, L"%s · %s · %s [%s]",
                   app->snap.basic.computer_name[0] ? app->snap.basic.computer_name : L"REPORT",
                   app->snap.started_local[0] ? app->snap.started_local : L"-",
                   mode, priv);
    }
    if (app->hwnd_tb_badge) {
        SetWindowTextW(app->hwnd_tb_badge, app->badge_text);
        InvalidateRect(app->hwnd_tb_badge, NULL, TRUE);
    }
}

void wdi_ui_rebuild_menu(WdiApp *app) {
    HMENU old = GetMenu(app->hwnd_main);
    HMENU mbar = CreateMenu();
    HMENU mf = CreatePopupMenu();
    AppendMenuW(mf, MF_STRING, IDM_FILE_IMPORT, wdi_ui_t(app, L"导入/读取报告文件 (.txt)(&I)...", L"&Import / Read Report (.txt)..."));
    AppendMenuW(mf, MF_STRING, IDM_FILE_OPEN_REPORTS, wdi_ui_t(app, L"打开报告目录(&O)", L"&Open Reports Folder"));
    AppendMenuW(mf, MF_SEPARATOR, 0, NULL);
    AppendMenuW(mf, MF_STRING, IDM_FILE_EXIT, wdi_ui_t(app, L"退出(&X)", L"E&xit"));

    HMENU ms = CreatePopupMenu();
    AppendMenuW(ms, MF_STRING | (app->is_scanning ? MF_GRAYED : 0), IDM_SCAN_FULL, wdi_ui_t(app, L"全面扫描(&F)", L"&Full Scan"));
    AppendMenuW(ms, MF_STRING | (app->is_scanning ? MF_GRAYED : 0), IDM_SCAN_TARGETED, wdi_ui_t(app, L"专项扫描(&T)", L"&Targeted Scan"));
    AppendMenuW(ms, MF_STRING | (app->is_scanning ? 0 : MF_GRAYED), IDM_SCAN_CANCEL, wdi_ui_t(app, L"取消扫描(&C)", L"&Cancel Scan"));

    HMENU mt = CreatePopupMenu();
    AppendMenuW(mt, MF_STRING, IDM_TOOLS_EXPORT_SHARE, wdi_ui_t(app, L"导出分享副本(&E)", L"&Export Shareable Copy"));
    AppendMenuW(mt, MF_STRING, IDM_TOOLS_REFRESH_HIST, wdi_ui_t(app, L"刷新历史(&R)", L"&Refresh History"));
    AppendMenuW(mt, MF_STRING, IDM_TOOLS_COPY_BRIEF, wdi_ui_t(app, L"复制 AI 简报(&B)", L"Copy AI &Brief"));
    AppendMenuW(mt, MF_SEPARATOR, 0, NULL);
    AppendMenuW(mt, MF_STRING, IDM_TOOLS_GLOBAL_SEARCH, wdi_ui_t(app, L"全局搜索(&F)...\tCtrl+K", L"Global Search(&F)...\tCtrl+K"));
    AppendMenuW(mt, MF_SEPARATOR, 0, NULL);
    AppendMenuW(mt, MF_STRING, IDM_TOOLS_PREFS, wdi_ui_t(app, L"选项设置(&P)", L"&Preferences"));
    if (!wdi_is_process_elevated())
        AppendMenuW(mt, MF_STRING, IDM_TOOLS_ELEVATE, wdi_ui_t(app, L"以管理员身份重启(&A)", L"Restart as &Administrator"));

    HMENU mh = CreatePopupMenu();
    AppendMenuW(mh, MF_STRING, IDM_HELP_ABOUT, wdi_ui_t(app, L"关于 WinDevice-Inspector(&A)", L"&About WinDevice-Inspector"));

    AppendMenuW(mbar, MF_POPUP, (UINT_PTR)mf, wdi_ui_t(app, L"文件(&F)", L"&File"));
    AppendMenuW(mbar, MF_POPUP, (UINT_PTR)ms, wdi_ui_t(app, L"扫描(&S)", L"&Scan"));
    AppendMenuW(mbar, MF_POPUP, (UINT_PTR)mt, wdi_ui_t(app, L"工具(&T)", L"&Tools"));
    AppendMenuW(mbar, MF_POPUP, (UINT_PTR)mh, wdi_ui_t(app, L"帮助(&H)", L"&Help"));
    SetMenu(app->hwnd_main, mbar);
    if (old) DestroyMenu(old);
}

static HTREEITEM tv_add(HWND tv, HTREEITEM parent, const wchar_t *text, int img, int page_id) {
    TVINSERTSTRUCTW tvi; memset(&tvi, 0, sizeof(tvi));
    tvi.hParent = parent;
    tvi.hInsertAfter = TVI_LAST;
    tvi.item.mask = TVIF_TEXT | TVIF_IMAGE | TVIF_SELECTEDIMAGE | TVIF_PARAM;
    tvi.item.pszText = (LPWSTR)text;
    tvi.item.iImage = img;
    tvi.item.iSelectedImage = img;
    tvi.item.lParam = (LPARAM)page_id;
    return TreeView_InsertItem(tv, &tvi);
}

static void tv_select_page(HWND tv, HTREEITEM h, int target_page) {
    while (h) {
        TVITEMW it; memset(&it, 0, sizeof(it));
        it.mask = TVIF_PARAM; it.hItem = h;
        if (TreeView_GetItem(tv, &it) && (int)it.lParam == target_page) {
            TreeView_SelectItem(tv, h);
            return;
        }
        HTREEITEM child = TreeView_GetChild(tv, h);
        if (child) tv_select_page(tv, child, target_page);
        h = TreeView_GetNextSibling(tv, h);
    }
}

void wdi_ui_rebuild_tree(WdiApp *app) {
    HWND tv = app->hwnd_tree;
    if (!tv) return;
    SendMessageW(tv, WM_SETREDRAW, FALSE, 0);
    TreeView_DeleteAllItems(tv);

    HTREEITEM g1 = tv_add(tv, TVI_ROOT, wdi_ui_t(app, L"计算机", L"Computer"), WDI_ICO_COMPUTER, -1);
    tv_add(tv, g1, wdi_ui_t(app, L"系统概述", L"Summary"), WDI_ICO_SUMMARY, PAGE_OVERVIEW);
    tv_add(tv, g1, wdi_ui_t(app, L"运行库与工具链", L"Runtimes & Toolchains"), WDI_ICO_RUNTIME, PAGE_RUNTIMES);
    TreeView_Expand(tv, g1, TVE_EXPAND);

    HTREEITEM g2 = tv_add(tv, TVI_ROOT, wdi_ui_t(app, L"系统诊断", L"System Diagnostics"), WDI_ICO_DIAG, -1);
    tv_add(tv, g2, wdi_ui_t(app, L"诊断扫描中心", L"Diagnostics"), WDI_ICO_DIAG, PAGE_DIAGNOSTICS);
    tv_add(tv, g2, wdi_ui_t(app, L"系统错误事件", L"Event Logs"), WDI_ICO_WARNING, PAGE_EVENTS);
    tv_add(tv, g2, wdi_ui_t(app, L"启动与系统健康", L"Startup & Health"), WDI_ICO_HEALTH, PAGE_HEALTH);
    TreeView_Expand(tv, g2, TVE_EXPAND);

    HTREEITEM g3 = tv_add(tv, TVI_ROOT, wdi_ui_t(app, L"硬件设备", L"Hardware Devices"), WDI_ICO_DEVICES, -1);
    tv_add(tv, g3, wdi_ui_t(app, L"内存模块", L"Memory (DIMM)"), WDI_ICO_MEMORY, PAGE_MEMORY);
    tv_add(tv, g3, wdi_ui_t(app, L"PnP 设备管理器", L"Device Manager"), WDI_ICO_DEVICES, PAGE_DEVICES);
    tv_add(tv, g3, wdi_ui_t(app, L"存储与 SMART", L"Storage & SMART"), WDI_ICO_DISK, PAGE_STORAGE);
    tv_add(tv, g3, wdi_ui_t(app, L"显示器与屏幕", L"Displays & Monitors"), WDI_ICO_DISPLAY, PAGE_DISPLAYS);
    tv_add(tv, g3, wdi_ui_t(app, L"音频与外设", L"Audio & Peripherals"), WDI_ICO_AUDIO, PAGE_AUDIO);
    tv_add(tv, g3, wdi_ui_t(app, L"网络与连接", L"Network & Links"), WDI_ICO_NET, PAGE_NETWORK);
    TreeView_Expand(tv, g3, TVE_EXPAND);

    HTREEITEM g4 = tv_add(tv, TVI_ROOT, wdi_ui_t(app, L"报告与维护", L"Reports & Maintenance"), WDI_ICO_REPORT, -1);
    tv_add(tv, g4, wdi_ui_t(app, L"报告中心", L"Reports"), WDI_ICO_REPORT, PAGE_REPORTS);
    tv_add(tv, g4, wdi_ui_t(app, L"历史记录与对比", L"History & Diff"), WDI_ICO_HISTORY, PAGE_HISTORY);
    tv_add(tv, g4, wdi_ui_t(app, L"选项设置", L"Preferences"), WDI_ICO_SETTINGS, PAGE_SETTINGS);
    TreeView_Expand(tv, g4, TVE_EXPAND);

    tv_select_page(tv, TreeView_GetRoot(tv), app->current_page);
    SendMessageW(tv, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(tv, NULL, TRUE);
}

void wdi_ui_jump_to_result(WdiApp *app, int page_id, int item_index, const wchar_t *filter_text) {
    if (!app || page_id < 0 || page_id >= PAGE_COUNT) return;
    if (item_index >= 0) {
        if (page_id == PAGE_MEMORY && item_index < (int)app->snap.dimm_count) app->selected_dimm = item_index;
        else if (page_id == PAGE_STORAGE && item_index < (int)app->snap.disk_count) app->selected_disk = item_index;
        else if (page_id == PAGE_DISPLAYS && item_index < (int)app->snap.display_count) app->selected_display = item_index;
        else if (page_id == PAGE_AUDIO && item_index < (int)app->snap.audio_count) app->selected_audio = item_index;
        else if (page_id == PAGE_NETWORK && item_index < (int)app->snap.adapter_count) app->selected_adapter = item_index;
    }
    if (filter_text && (page_id == PAGE_DEVICES || page_id == PAGE_AUDIO || page_id == PAGE_RUNTIMES || page_id == PAGE_EVENTS || page_id == PAGE_HEALTH)) {
        wdi_wcopy(app->search_text, 128, filter_text);
        app->suppress_notify++;
        if (app->hwnd_search) SetWindowTextW(app->hwnd_search, filter_text);
        app->suppress_notify--;
    } else {
        app->search_text[0] = L'\0';
        app->suppress_notify++;
        if (app->hwnd_search) SetWindowTextW(app->hwnd_search, L"");
        app->suppress_notify--;
    }
    if (app->hwnd_tree) tv_select_page(app->hwnd_tree, TreeView_GetRoot(app->hwnd_tree), page_id);
    wdi_ui_switch_page(app, page_id);
}

void wdi_ui_update_toolbar_texts(WdiApp *app) {
    const wchar_t *zh[7] = { L"全面扫描", L"专项扫描", L"取消", L"导出分享副本", L"打开报告目录", L"刷新历史", L"复制 AI 简报" };
    const wchar_t *en[7] = { L"Full Scan", L"Targeted Scan", L"Cancel", L"Export Shareable", L"Reports Folder", L"Refresh History", L"Copy AI Brief" };
    for (int i = 0; i < 7; i++) {
        if (app->hwnd_tb_btn[i]) {
            SetWindowTextW(app->hwnd_tb_btn[i], app->settings.ui_lang_en ? en[i] : zh[i]);
            InvalidateRect(app->hwnd_tb_btn[i], NULL, TRUE);
        }
    }
    EnableWindow(app->hwnd_tb_btn[0], !app->is_scanning);
    EnableWindow(app->hwnd_tb_btn[1], !app->is_scanning);
    EnableWindow(app->hwnd_tb_btn[2], app->is_scanning);
    if (app->hwnd_tb_lang) {
        SetWindowTextW(app->hwnd_tb_lang, app->settings.ui_lang_en ? L"⇄ 中文" : L"⇄ EN");
        InvalidateRect(app->hwnd_tb_lang, NULL, TRUE);
    }
    if (app->hwnd_search) {
        SendMessageW(app->hwnd_search, 0x1501 /* EM_SETCUEBANNER */, FALSE,
                     (LPARAM)(app->settings.ui_lang_en ? L"Search name / ID..." : L"\x641C\x7D22\x540D\x79F0 / ID..."));
    }
    wdi_ui_update_badge(app);
    SetWindowTextW(app->hwnd_main, wdi_ui_t(app,
        L"WinDevice-Inspector 兼容版 · 离线便携只读设备诊断工具 (XP SP3 - Win11)",
        L"WinDevice-Inspector Legacy · Offline Portable Diagnostic (XP SP3 - Win11)"));
    wdi_ui_layout(app);
}

void wdi_ui_refresh_history(WdiApp *app, int notify) {
    if (app->history) { free(app->history); app->history = NULL; app->history_count = 0; }
    wdi_scan_history(app->settings.portable_root, &app->history, &app->history_count);
    if (app->current_page == PAGE_HISTORY) { wdi_pages_show_current(app); wdi_ui_layout(app); }
    if (notify) {
        wchar_t msg[128];
        _snwprintf(msg, 128, app->settings.ui_lang_en ? L"Refreshed history: %u report(s)" : L"已刷新本地历史索引：共 %u 条记录",
                   (unsigned)app->history_count);
        wdi_ui_set_status(app, msg, app->progress_pct);
    }
}

void wdi_ui_switch_page(WdiApp *app, int page_id) {
    if (page_id < 0 || page_id >= PAGE_COUNT) return;
    app->current_page = page_id;
    if (page_id == PAGE_SETTINGS) app->set_scroll_y = 0;
    wdi_pages_show_current(app);
    wdi_ui_layout(app);
    InvalidateRect(app->hwnd_main, NULL, TRUE);
}

void wdi_ui_layout(WdiApp *app) {
    RECT rc; GetClientRect(app->hwnd_main, &rc);
    int w = rc.right, h = rc.bottom;
    if (w < 300 || h < 200) return;

    int pad = wdi_s(app, 6);
    int sep_gap = wdi_s(app, 9);
    int btn_y = (app->tb_h - app->btn_h) / 2;
    int tx = pad;

    /* Dynamically measured toolbar buttons — NEVER clip or collide at any DPI! */
    int lang_w = wdi_measure_btn_w(app, app->hwnd_tb_lang, 1, 62);
    int lang_x = w - lang_w - pad;
    MoveWindow(app->hwnd_tb_lang, lang_x, btn_y, lang_w, app->btn_h, TRUE);

    for (int i = 0; i < 7; i++) {
        int bw = wdi_measure_btn_w(app, app->hwnd_tb_btn[i], i == 0, 46);
        if (tx + bw > lang_x - pad) {
            ShowWindow(app->hwnd_tb_btn[i], SW_HIDE);
        } else {
            ShowWindow(app->hwnd_tb_btn[i], SW_SHOW);
            MoveWindow(app->hwnd_tb_btn[i], tx, btn_y, bw, app->btn_h, TRUE);
            tx += bw + wdi_s(app, 3);
            if (i == 2 || i == 4 || i == 5) tx += sep_gap;
        }
    }

    int badge_x = tx + wdi_s(app, 4);
    int badge_w = (lang_x - wdi_s(app, 8)) - badge_x;
    if (badge_w >= wdi_s(app, 110)) {
        ShowWindow(app->hwnd_tb_badge, SW_SHOW);
        MoveWindow(app->hwnd_tb_badge, badge_x, btn_y + wdi_s(app, 2), badge_w, app->btn_h - wdi_s(app, 4), TRUE);
    } else {
        ShowWindow(app->hwnd_tb_badge, SW_HIDE);
    }

    /* Split tree + right pane */
    int top = app->tb_h + wdi_s(app, 5);
    int pane_h = h - top - app->st_h - wdi_s(app, 5);
    int min_tree = wdi_s(app, 175), max_tree = w - wdi_s(app, 360);
    if (max_tree < min_tree) max_tree = min_tree;
    if (app->splitter_x < min_tree) app->splitter_x = min_tree;
    if (app->splitter_x > max_tree) app->splitter_x = max_tree;
    MoveWindow(app->hwnd_tree, wdi_s(app, 5), top, app->splitter_x, pane_h, TRUE);

    int rx = wdi_s(app, 5) + app->splitter_x + app->splitter_w;
    int rw = w - rx - wdi_s(app, 5);
    wdi_pages_layout_current(app, rx, top, rw, pane_h);

    /* Status bar progress bar: visible ONLY during active scan! */
    if (app->hwnd_progress) {
        if (app->is_scanning) {
            int prog_h = wdi_s(app, 12);
            ShowWindow(app->hwnd_progress, SW_SHOW);
            MoveWindow(app->hwnd_progress, wdi_s(app, 126), h - app->st_h + (app->st_h - prog_h) / 2, wdi_s(app, 116), prog_h, TRUE);
        } else {
            ShowWindow(app->hwnd_progress, SW_HIDE);
        }
    }

    /* Auto-fit last column of visible ListView, sync edit scrollbars, & keep selected TreeView node visible! */
    if (IsWindowVisible(app->hwnd_list1)) wdi_ui_autofit_last_col(app->hwnd_list1);
    if (IsWindowVisible(app->hwnd_detail_wrap)) wdi_ui_sync_detail_scroll(app);
    if (app->hwnd_tree) {
        HTREEITEM hsel = TreeView_GetSelection(app->hwnd_tree);
        if (hsel) TreeView_EnsureVisible(app->hwnd_tree, hsel);
    }
}

/* ---------------- Async Scan Worker ---------------- */
static void scan_prog_cb(int ch, int pct, const wchar_t *msg, void *user) {
    WdiApp *app = (WdiApp *)user;
    wchar_t *copy = wdi_wstrdup(msg ? msg : L"");
    if (!PostMessageW(app->hwnd_main, WM_APP_SCAN_PROGRESS, (WPARAM)MAKEWPARAM(ch, pct), (LPARAM)copy)) {
        free(copy);
    }
}

static DWORD WINAPI ScanThreadProc(LPVOID param) {
    WdiApp *app = (WdiApp *)param;
    CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    WdiSnapshot *ns = (WdiSnapshot *)calloc(1, sizeof(WdiSnapshot));
    wdi_snapshot_init(ns, app->settings.portable_root);
    int ok = wdi_run_scan(ns, app->pending_chapter_mask, app->pending_mode_name,
                          &app->cancel_flag, scan_prog_cb, app);
    if (ok) {
        wchar_t err[256] = L"";
        wdi_save_raw_report(ns, &app->settings, err);
    }
    CoUninitialize();
    PostMessageW(app->hwnd_main, WM_APP_SCAN_DONE, (WPARAM)ok, (LPARAM)ns);
    return 0;
}

void wdi_ui_start_scan(WdiApp *app, uint32_t mask, const wchar_t *mode_name) {
    if (app->is_scanning) return;
    app->is_scanning = 1;
    app->cancel_flag = 0;
    app->pending_chapter_mask = mask;
    wdi_wcopy(app->pending_mode_name, 32, mode_name);
    wdi_ui_rebuild_menu(app);
    wdi_ui_update_toolbar_texts(app);
    wdi_ui_set_status(app, wdi_ui_t(app, L"正在执行只读系统扫描...", L"Running read-only system scan..."), 2);
    app->scan_thread = CreateThread(NULL, 0, ScanThreadProc, app, 0, NULL);
    if (!app->scan_thread) {
        app->is_scanning = 0;
        wdi_ui_update_toolbar_texts(app);
        wdi_ui_set_status(app, L"Failed to start worker thread", 0);
    }
}

/* ---------------- Classic Light Owner-Draw Controls (immune to dark/HC mismatches!) ---------------- */
static LRESULT CALLBACK BtnHoverSubclassProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(GetParent(hwnd), GWLP_USERDATA);
    int id = GetDlgCtrlID(hwnd);
    if (msg == WM_MOUSEMOVE && app) {
        if (app->hover_ctl_id != id) {
            app->hover_ctl_id = id;
            TRACKMOUSEEVENT tme; tme.cbSize = sizeof(tme); tme.dwFlags = TME_LEAVE;
            tme.hwndTrack = hwnd; tme.dwHoverTime = 0;
            TrackMouseEvent(&tme);
            InvalidateRect(hwnd, NULL, FALSE);
        }
    } else if (msg == WM_MOUSELEAVE && app) {
        if (app->hover_ctl_id == id) {
            app->hover_ctl_id = 0;
            InvalidateRect(hwnd, NULL, FALSE);
        }
    }
    return CallWindowProcW(g_orig_btn_proc, hwnd, msg, wp, lp);
}

static void subclass_btn(HWND hw) {
    WNDPROC prev = (WNDPROC)SetWindowLongPtrW(hw, GWLP_WNDPROC, (LONG_PTR)BtnHoverSubclassProc);
    if (!g_orig_btn_proc) g_orig_btn_proc = prev;
}

static void draw_classic_button(WdiApp *app, const DRAWITEMSTRUCT *dis, int is_toolbar, int is_bold) {
    HDC hdc = dis->hDC;
    RECT rc = dis->rcItem;
    int enabled = !(dis->itemState & ODS_DISABLED);
    int pressed = (dis->itemState & ODS_SELECTED);
    int hover   = (app->hover_ctl_id == (int)dis->CtlID);

    COLORREF bg = is_toolbar
        ? (pressed ? WDI_CLR_PRESS_BG : (hover && enabled ? WDI_CLR_HOVER_BG : WDI_CLR_CANVAS))
        : (pressed ? WDI_CLR_PRESS_BG : (hover && enabled ? WDI_CLR_HOVER_BG : WDI_CLR_BTN_BG));
    HBRUSH br = CreateSolidBrush(bg);
    FillRect(hdc, &rc, br);
    DeleteObject(br);

    if (!is_toolbar || ((hover || pressed) && enabled)) {
        COLORREF bcol = (pressed && enabled) ? WDI_CLR_ACCENT_DK
                      : ((hover && enabled) ? WDI_CLR_ACCENT
                      : (is_bold && enabled ? WDI_CLR_ACCENT : WDI_CLR_BTN_BORDER));
        HPEN pen = CreatePen(PS_SOLID, 1, bcol);
        HPEN op = (HPEN)SelectObject(hdc, pen);
        HBRUSH ob = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
        Rectangle(hdc, rc.left, rc.top, rc.right, rc.bottom);
        SelectObject(hdc, ob); SelectObject(hdc, op);
        DeleteObject(pen);
    }

    wchar_t text[160]; GetWindowTextW(dis->hwndItem, text, 160);
    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, enabled ? WDI_CLR_TEXT : WDI_CLR_TEXT_DIS);
    HFONT of = (HFONT)SelectObject(hdc, is_bold ? app->font_bold : app->font_ui);
    DrawTextW(hdc, text, -1, (LPRECT)&rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
    SelectObject(hdc, of);
}

static void show_list_context_menu(WdiApp *app, HWND lv, POINT pt_screen) {
    int sel = ListView_GetNextItem(lv, -1, LVNI_SELECTED);
    if (sel < 0) return;
    HMENU m = CreatePopupMenu();
    AppendMenuW(m, MF_STRING, IDM_CTX_COPY_NAME, wdi_ui_t(app, L"复制首列名称", L"Copy Column 1"));
    AppendMenuW(m, MF_STRING, IDM_CTX_COPY_ROW, wdi_ui_t(app, L"复制整行信息", L"Copy Full Row"));
    AppendMenuW(m, MF_SEPARATOR, 0, NULL);
    AppendMenuW(m, MF_STRING, IDM_CTX_VIEW_DETAIL, wdi_ui_t(app, L"查看完整详情", L"View Full Details"));
    int cmd = TrackPopupMenu(m, TPM_RETURNCMD | TPM_RIGHTBUTTON, pt_screen.x, pt_screen.y, 0, app->hwnd_main, NULL);
    DestroyMenu(m);
    if (cmd == IDM_CTX_COPY_NAME) {
        wchar_t b[512] = L""; ListView_GetItemText(lv, sel, 0, b, 512);
        wdi_ui_copy_clipboard(app->hwnd_main, b);
    } else if (cmd == IDM_CTX_COPY_ROW) {
        HWND hdr = ListView_GetHeader(lv);
        int cols = hdr ? Header_GetItemCount(hdr) : 1;
        WdiStrBuf sb; wdi_sb_init(&sb);
        for (int c = 0; c < cols; c++) {
            wchar_t b[512] = L""; ListView_GetItemText(lv, sel, c, b, 512);
            if (c > 0) wdi_sb_append(&sb, L" | ");
            wdi_sb_append(&sb, b);
        }
        wdi_ui_copy_clipboard(app->hwnd_main, wdi_sb_cstr(&sb));
        wdi_sb_free(&sb);
    } else if (cmd == IDM_CTX_VIEW_DETAIL) {
        wdi_pages_on_list_dblclick(app, lv, sel);
    }
}

static void try_disable_os_theme_on_ctrl(HWND hw) {
    /* CRITICAL: Both pszSubAppName AND pszSubIdList MUST be L"" (not NULL!) to genuinely disable OS theme! */
    try_allow_dark_for_window(hw, FALSE);
    try_set_ctrl_theme(hw, L"", L"");
}

static LRESULT CALLBACK CardWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    int slot = GetDlgCtrlID(hwnd) - IDC_CARD_BASE;
    switch (msg) {
        case WM_ERASEBKGND:
            return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC hdc = BeginPaint(hwnd, &ps);
            if (app) {
                RECT rc; GetClientRect(hwnd, &rc);
                wdi_pages_paint_card(app, slot, hdc, rc);
            }
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_PRINTCLIENT: {
            if (app && wp) {
                RECT rc; GetClientRect(hwnd, &rc);
                wdi_pages_paint_card(app, slot, (HDC)wp, rc);
                return 0;
            }
            break;
        }
        case WM_LBUTTONDOWN:
            if (app && slot >= 0 && slot < app->card_count && app->cards[slot].is_selected != 2) {
                SendMessageW(app->hwnd_main, WM_COMMAND, MAKEWPARAM(IDC_CARD_BASE + slot, BN_CLICKED), (LPARAM)hwnd);
                return 0;
            }
            break;
        case WM_SETCURSOR:
            if (app && slot >= 0 && slot < app->card_count && app->cards[slot].is_selected != 2) {
                SetCursor(LoadCursorW(NULL, IDC_HAND));
                return TRUE;
            }
            break;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

static LRESULT CALLBACK HeaderSubclassProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    if (msg == WM_ERASEBKGND) {
        HWND lv = GetParent(hwnd);
        HWND main_hw = lv ? GetParent(lv) : NULL;
        WdiApp *app = main_hw ? (WdiApp *)GetWindowLongPtrW(main_hw, GWLP_USERDATA) : NULL;
        if (app && app->br_subtle) {
            HDC hdc = (HDC)wp;
            RECT rc; GetClientRect(hwnd, &rc);
            FillRect(hdc, &rc, app->br_subtle);
            HPEN op = (HPEN)SelectObject(hdc, app->pen_border);
            MoveToEx(hdc, rc.left, rc.bottom - 1, NULL);
            LineTo(hdc, rc.right, rc.bottom - 1);
            SelectObject(hdc, op);
            return 1;
        }
    }
    return CallWindowProcW(g_orig_hdr_proc, hwnd, msg, wp, lp);
}

static LRESULT CALLBACK SettingsPanelProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    switch (msg) {
        case WM_ERASEBKGND:
            return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC hdc = BeginPaint(hwnd, &ps);
            if (app) {
                RECT rc; GetClientRect(hwnd, &rc);
                FillRect(hdc, &rc, app->br_white);
                wdi_pages_paint_settings(app, hdc, rc.right, app->set_scroll_y);
            }
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_CTLCOLORSTATIC:
        case WM_CTLCOLORBTN: {
            if (!app) break;
            HDC hdc = (HDC)wp;
            HWND ctl = (HWND)lp;
            SetTextColor(hdc, IsWindowEnabled(ctl) ? WDI_CLR_TEXT : RGB(0x55, 0x55, 0x55));
            SetBkColor(hdc, WDI_CLR_SURFACE);
            return (LRESULT)app->br_white;
        }
        case WM_CTLCOLOREDIT:
        case WM_CTLCOLORLISTBOX: {
            if (!app) break;
            HDC hdc = (HDC)wp;
            SetTextColor(hdc, WDI_CLR_TEXT);
            SetBkColor(hdc, WDI_CLR_SURFACE);
            return (LRESULT)app->br_white;
        }
        case WM_DRAWITEM: {
            const DRAWITEMSTRUCT *dis = (const DRAWITEMSTRUCT *)lp;
            if (app && dis) {
                draw_classic_button(app, dis, 0, dis->CtlID == IDC_SET_BTN_SAVE);
                return TRUE;
            }
            break;
        }
        case WM_COMMAND:
            if (app) return SendMessageW(app->hwnd_main, WM_COMMAND, wp, lp);
            break;
        case WM_VSCROLL: {
            if (!app) break;
            RECT rc; GetClientRect(hwnd, &rc);
            int page = rc.bottom > 1 ? rc.bottom : 1;
            int max_scroll = app->set_content_h > page ? app->set_content_h - page : 0;
            int ny = app->set_scroll_y;
            switch (LOWORD(wp)) {
                case SB_LINEUP:      ny -= wdi_s(app, 28); break;
                case SB_LINEDOWN:    ny += wdi_s(app, 28); break;
                case SB_PAGEUP:      ny -= page; break;
                case SB_PAGEDOWN:    ny += page; break;
                case SB_THUMBTRACK:
                case SB_THUMBPOSITION: ny = HIWORD(wp); break;
                case SB_TOP:         ny = 0; break;
                case SB_BOTTOM:      ny = max_scroll; break;
            }
            if (ny < 0) ny = 0;
            if (ny > max_scroll) ny = max_scroll;
            if (ny != app->set_scroll_y) {
                app->set_scroll_y = ny;
                app->set_content_h = wdi_pages_layout_settings_panel(app, rc.right, app->set_scroll_y);
                wdi_ui_update_settings_scroll(app);
                InvalidateRect(hwnd, NULL, TRUE);
            }
            return 0;
        }
        case WM_MOUSEWHEEL: {
            if (!app) break;
            int delta = GET_WHEEL_DELTA_WPARAM(wp);
            RECT rc; GetClientRect(hwnd, &rc);
            int page = rc.bottom > 1 ? rc.bottom : 1;
            int max_scroll = app->set_content_h > page ? app->set_content_h - page : 0;
            int ny = app->set_scroll_y - (delta / 120) * wdi_s(app, 42);
            if (ny < 0) ny = 0;
            if (ny > max_scroll) ny = max_scroll;
            if (ny != app->set_scroll_y) {
                app->set_scroll_y = ny;
                app->set_content_h = wdi_pages_layout_settings_panel(app, rc.right, app->set_scroll_y);
                wdi_ui_update_settings_scroll(app);
                InvalidateRect(hwnd, NULL, TRUE);
            }
            return 0;
        }
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

static int is_semantic_status_col(int page_id, int subitem) {
    if (page_id == PAGE_DIAGNOSTICS && subitem == 2) return 1;
    if (page_id == PAGE_STORAGE && subitem == 6) return 1;
    if (page_id == PAGE_STORAGE && subitem == 4) return 1;
    if (page_id == PAGE_AUDIO && subitem == 2) return 1;
    if (page_id == PAGE_NETWORK && subitem == 3) return 1;
    if (page_id == PAGE_HEALTH && subitem == 2) return 1;
    if (page_id == PAGE_EVENTS && subitem == 2) return 1;
    if (page_id == PAGE_DEVICES && subitem == 4) return 1;
    return 0;
}

static COLORREF semantic_status_color(const wchar_t *txt) {
    if (!txt || !txt[0]) return WDI_CLR_TEXT;
    if (wdi_wstreq_ci(txt, L"Normal") || wdi_wstreq_ci(txt, L"OK") ||
        wdi_wstreq_ci(txt, L"Active") || wdi_wstreq_ci(txt, L"Up") ||
        wdi_wstreq_ci(txt, L"Success") || wdi_wstreq_ci(txt, L"\x6210\x529F") ||
        wdi_wstreq_ci(txt, L"\x6B63\x5E38") || wdi_wstreq_ci(txt, L"\x826F\x597D") ||
        wdi_wstreq_ci(txt, L"Clean") || wdi_wstreq_ci(txt, L"LISTENING") ||
        wdi_wstreq_ci(txt, L"ESTABLISHED"))
        return RGB(0x10, 0x7C, 0x10);
    if (wdi_wstreq_ci(txt, L"Caution") || wdi_wstreq_ci(txt, L"Partial") ||
        wdi_wstreq_ci(txt, L"\x90E8\x5206") || wdi_wstreq_ci(txt, L"\x8B66\x544A") ||
        wdi_wcontains_ci(txt, L"Warning") || wdi_wstreq_ci(txt, L"Disabled") ||
        wdi_wstreq_ci(txt, L"CLOSE_WAIT") || wdi_wstreq_ci(txt, L"Pending"))
        return RGB(0x9A, 0x57, 0x00);
    if (wdi_wstreq_ci(txt, L"Failed") || wdi_wstreq_ci(txt, L"Error") ||
        wdi_wstreq_ci(txt, L"Critical") || wdi_wstreq_ci(txt, L"DIRTY") ||
        wdi_wstreq_ci(txt, L"\x5931\x8D25") || wdi_wstreq_ci(txt, L"\x9519\x8BEF") ||
        wdi_wstreq_ci(txt, L"PermissionDenied") || wdi_wstreq_ci(txt, L"\x6743\x9650\x4E0D\x8DB3"))
        return RGB(0xC4, 0x2B, 0x1C);
    if (wdi_wstreq_ci(txt, L"Unplugged") || wdi_wstreq_ci(txt, L"NotPresent") ||
        wdi_wstreq_ci(txt, L"Down") || wdi_wstreq_ci(txt, L"TIME_WAIT") ||
        wdi_wstreq_ci(txt, L"NotFound") || wdi_wstreq_ci(txt, L"NotRun"))
        return RGB(0x6E, 0x6E, 0x6E);
    return WDI_CLR_TEXT;
}

static HWND make_od_btn(WdiApp *app, HWND parent, int id) {
    HWND hw = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_OWNERDRAW | WS_TABSTOP,
                              0, 0, 100, 24, parent, (HMENU)(INT_PTR)id, app->hinst, NULL);
    subclass_btn(hw);
    return hw;
}

static LRESULT CALLBACK MainWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    switch (msg) {
        case WM_CREATE: {
            CREATESTRUCTW *cs = (CREATESTRUCTW *)lp;
            app = (WdiApp *)cs->lpCreateParams;
            app->hwnd_main = hwnd;
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, (LONG_PTR)app);

            init_dpi_metrics(app);
            try_allow_dark_for_window(hwnd, FALSE);
            try_disable_dark_titlebar(hwnd);
            app->font_ui    = create_best_ui_font(app->dpi, 9, 0);
            app->font_bold  = create_best_ui_font(app->dpi, 9, 1);
            app->font_small = create_best_ui_font(app->dpi, 8, 0);
            app->font_mono  = CreateFontW(-MulDiv(9, app->dpi, 72), 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                                          DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                          CLEARTYPE_QUALITY, FIXED_PITCH | FF_MODERN, L"Consolas");
            measure_font_metrics(app);
            app->splitter_x = wdi_s(app, 224);

            app->br_canvas  = CreateSolidBrush(WDI_CLR_CANVAS);
            app->br_white   = CreateSolidBrush(WDI_CLR_SURFACE);
            app->br_subtle  = CreateSolidBrush(WDI_CLR_SUBTLE);
            app->pen_border = CreatePen(PS_SOLID, 1, WDI_CLR_BORDER);
            app->pen_sunken = CreatePen(PS_SOLID, 1, WDI_CLR_SUNKEN);
            app->pen_accent = CreatePen(PS_SOLID, 1, WDI_CLR_ACCENT);
            wdi_icons_init(&app->icons, wdi_s(app, 16));

            /* Toolbar owner-drawn buttons */
            for (int i = 0; i < 7; i++) {
                app->hwnd_tb_btn[i] = make_od_btn(app, hwnd, IDC_TB_FULL_SCAN + i);
                ShowWindow(app->hwnd_tb_btn[i], SW_SHOW);
            }
            app->hwnd_tb_badge = CreateWindowExW(0, L"STATIC", L"",
                WS_CHILD | WS_VISIBLE | SS_CENTERIMAGE | SS_ENDELLIPSIS | SS_CENTER,
                0, 0, 240, 20, hwnd, (HMENU)IDC_TB_CTX_BADGE, app->hinst, NULL);
            SendMessageW(app->hwnd_tb_badge, WM_SETFONT, (WPARAM)app->font_small, TRUE);
            app->hwnd_tb_lang = make_od_btn(app, hwnd, IDC_TB_LANG_SWITCH);
            ShowWindow(app->hwnd_tb_lang, SW_SHOW);

            /* Left AIDA64 TreeView: disable OS theme so custom-draw selection ALWAYS renders crisp light blue + black text! */
            app->hwnd_tree = CreateWindowExW(0, WC_TREEVIEWW, L"",
                WS_CHILD | WS_VISIBLE | WS_BORDER | TVS_HASLINES | TVS_HASBUTTONS | TVS_LINESATROOT | TVS_SHOWSELALWAYS | TVS_FULLROWSELECT,
                0, 0, 220, 400, hwnd, (HMENU)IDC_NAV_TREE, app->hinst, NULL);
            SendMessageW(app->hwnd_tree, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            TreeView_SetImageList(app->hwnd_tree, app->icons.iml16, TVSIL_NORMAL);
            TreeView_SetItemHeight(app->hwnd_tree, app->row_h + wdi_s(app, 2));
            TreeView_SetBkColor(app->hwnd_tree, WDI_CLR_SURFACE);
            TreeView_SetTextColor(app->hwnd_tree, WDI_CLR_TEXT);
            TreeView_SetLineColor(app->hwnd_tree, WDI_CLR_BORDER);
            try_disable_os_theme_on_ctrl(app->hwnd_tree);

            /* Primary ListView: disable OS dark theme so scrollbars, borders, and colors stay consistently light! */
            app->hwnd_list1 = CreateWindowExW(0, WC_LISTVIEWW, L"",
                WS_CHILD | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS | WS_BORDER,
                0, 0, 400, 300, hwnd, (HMENU)IDC_LIST_PRIMARY, app->hinst, NULL);
            SendMessageW(app->hwnd_list1, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            ListView_SetExtendedListViewStyle(app->hwnd_list1, LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER);
            ListView_SetBkColor(app->hwnd_list1, WDI_CLR_SURFACE);
            ListView_SetTextBkColor(app->hwnd_list1, WDI_CLR_SURFACE);
            ListView_SetTextColor(app->hwnd_list1, WDI_CLR_TEXT);
            try_disable_os_theme_on_ctrl(app->hwnd_list1);
            HWND hdr = ListView_GetHeader(app->hwnd_list1);
            if (hdr) {
                try_disable_os_theme_on_ctrl(hdr);
                WNDPROC prev_h = (WNDPROC)SetWindowLongPtrW(hdr, GWLP_WNDPROC, (LONG_PTR)HeaderSubclassProc);
                if (!g_orig_hdr_proc) g_orig_hdr_proc = prev_h;
            }

            app->hwnd_search = CreateWindowExW(0, L"EDIT", L"",
                WS_CHILD | WS_BORDER | ES_AUTOHSCROLL, 0, 0, 240, 24, hwnd, (HMENU)IDC_EDIT_SEARCH, app->hinst, NULL);
            SendMessageW(app->hwnd_search, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_search, EM_SETMARGINS, EC_LEFTMARGIN | EC_RIGHTMARGIN,
                         MAKELPARAM(wdi_s(app, 4), wdi_s(app, 4)));
            SendMessageW(app->hwnd_search, 0x1501 /* EM_SETCUEBANNER */, FALSE,
                         (LPARAM)(app->settings.ui_lang_en ? L"Search name / ID..." : L"\x641C\x7D22\x540D\x79F0 / ID..."));
            app->hwnd_btn_clear = make_od_btn(app, hwnd, IDC_BTN_CLEAR_SEARCH);
            app->hwnd_chk_opt1 = CreateWindowExW(0, L"BUTTON", L"",
                WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 260, 22, hwnd, (HMENU)IDC_CHK_OPTION1, app->hinst, NULL);
            SendMessageW(app->hwnd_chk_opt1, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            try_disable_os_theme_on_ctrl(app->hwnd_chk_opt1);
            app->hwnd_chk_opt2 = CreateWindowExW(0, L"BUTTON", L"",
                WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 200, 22, hwnd, (HMENU)IDC_CHK_OPTION2, app->hinst, NULL);
            SendMessageW(app->hwnd_chk_opt2, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            try_disable_os_theme_on_ctrl(app->hwnd_chk_opt2);

            /* Full report viewer (with horizontal + vertical scrollbars) */
            app->hwnd_detail = CreateWindowExW(0, L"EDIT", L"",
                WS_CHILD | WS_BORDER | WS_VSCROLL | WS_HSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL | ES_AUTOHSCROLL,
                0, 0, 400, 120, hwnd, (HMENU)IDC_EDIT_DETAIL, app->hinst, NULL);
            SendMessageW(app->hwnd_detail, WM_SETFONT, (WPARAM)app->font_mono, TRUE);
            try_disable_os_theme_on_ctrl(app->hwnd_detail);

            /* Compact summary detail box (word-wrapped, NO horizontal scrollbar, auto vertical scrollbar) */
            app->hwnd_detail_wrap = CreateWindowExW(0, L"EDIT", L"",
                WS_CHILD | WS_BORDER | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL,
                0, 0, 400, 100, hwnd, (HMENU)(IDC_EDIT_DETAIL + 50), app->hinst, NULL);
            SendMessageW(app->hwnd_detail_wrap, WM_SETFONT, (WPARAM)app->font_mono, TRUE);
            try_disable_os_theme_on_ctrl(app->hwnd_detail_wrap);

            for (int i = 0; i < 6; i++) app->hwnd_btn_act[i] = make_od_btn(app, hwnd, IDC_BTN_ACTION1 + i);
            for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
                app->hwnd_ch_chk[i] = CreateWindowExW(0, L"BUTTON", L"",
                    WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 180, 22, hwnd, (HMENU)(INT_PTR)(IDC_CHK_CH_BASE + i), app->hinst, NULL);
                SendMessageW(app->hwnd_ch_chk[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);
                SendMessageW(app->hwnd_ch_chk[i], BM_SETCHECK, BST_CHECKED, 0);
                try_disable_os_theme_on_ctrl(app->hwnd_ch_chk[i]);
            }

            /* Scrollable, clipped Settings panel (prevents ANY overlap onto status bar at narrow heights!) */
            app->hwnd_set_panel = CreateWindowExW(0, L"WdiSettingsPanel", L"",
                WS_CHILD | WS_VSCROLL | WS_CLIPCHILDREN, 0, 0, 600, 400, hwnd, (HMENU)2499, app->hinst, NULL);
            SetWindowLongPtrW(app->hwnd_set_panel, GWLP_USERDATA, (LONG_PTR)app);
            try_disable_os_theme_on_ctrl(app->hwnd_set_panel);
            HWND sp = app->hwnd_set_panel;

            /* Settings controls (children of scrollable panel!) */
            app->hwnd_set_uicombo = CreateWindowExW(0, L"COMBOBOX", L"", WS_CHILD | WS_VISIBLE | CBS_DROPDOWNLIST, 0, 0, 150, 160, sp, (HMENU)IDC_SET_UI_LANG, app->hinst, NULL);
            SendMessageW(app->hwnd_set_uicombo, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_set_uicombo, CB_ADDSTRING, 0, (LPARAM)L"\x7B80\x4F53\x4E2D\x6587");
            SendMessageW(app->hwnd_set_uicombo, CB_ADDSTRING, 0, (LPARAM)L"English");
            try_disable_os_theme_on_ctrl(app->hwnd_set_uicombo);

            app->hwnd_set_repcombo = CreateWindowExW(0, L"COMBOBOX", L"", WS_CHILD | WS_VISIBLE | CBS_DROPDOWNLIST, 0, 0, 190, 160, sp, (HMENU)IDC_SET_REPORT_LANG, app->hinst, NULL);
            SendMessageW(app->hwnd_set_repcombo, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"\x7B80\x4F53\x4E2D\x6587 (ZH)");
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"English (EN)");
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"\x53CC\x8BED\x5BF9\x7167 (ZH/EN)");
            try_disable_os_theme_on_ctrl(app->hwnd_set_repcombo);

            app->hwnd_set_autoelev = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | WS_VISIBLE | BS_AUTOCHECKBOX, 0, 0, 360, 24, sp, (HMENU)IDC_SET_AUTO_ELEVATE, app->hinst, NULL);
            SendMessageW(app->hwnd_set_autoelev, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            try_disable_os_theme_on_ctrl(app->hwnd_set_autoelev);
            for (int i = 0; i < 7; i++) {
                app->hwnd_set_red[i] = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | WS_VISIBLE | BS_AUTOCHECKBOX, 0, 0, 460, 24, sp, (HMENU)(INT_PTR)(IDC_SET_RED_HOST + i), app->hinst, NULL);
                SendMessageW(app->hwnd_set_red[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);
                try_disable_os_theme_on_ctrl(app->hwnd_set_red[i]);
            }
            app->hwnd_set_btn_unred   = make_od_btn(app, sp, IDC_SET_BTN_UNREDACTED);
            app->hwnd_set_btn_restred = make_od_btn(app, sp, IDC_SET_BTN_RESTORE_RED);
            ShowWindow(app->hwnd_set_btn_unred, SW_SHOW);
            ShowWindow(app->hwnd_set_btn_restred, SW_SHOW);
            app->hwnd_set_edit_root   = CreateWindowExW(0, L"EDIT", L"", WS_CHILD | WS_VISIBLE | WS_BORDER | ES_AUTOHSCROLL, 0, 0, 320, 24, sp, (HMENU)IDC_SET_EDIT_PORTABLE, app->hinst, NULL);
            SendMessageW(app->hwnd_set_edit_root, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            app->hwnd_set_btn_browse  = make_od_btn(app, sp, IDC_SET_BTN_BROWSE_DIR);
            app->hwnd_set_btn_reset   = make_od_btn(app, sp, IDC_SET_BTN_RESET_DIR);
            app->hwnd_set_btn_save    = make_od_btn(app, sp, IDC_SET_BTN_SAVE);
            app->hwnd_set_btn_elev    = make_od_btn(app, sp, IDC_SET_BTN_ELEVATE);
            ShowWindow(app->hwnd_set_btn_browse, SW_SHOW);
            ShowWindow(app->hwnd_set_btn_reset, SW_SHOW);
            ShowWindow(app->hwnd_set_btn_save, SW_SHOW);
            ShowWindow(app->hwnd_set_btn_elev, SW_SHOW);
            app->hwnd_set_lbl_path    = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_CENTERIMAGE, 0, 0, 400, 22, sp, (HMENU)2420, app->hinst, NULL);
            app->hwnd_set_lbl_rep     = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_CENTERIMAGE | SS_PATHELLIPSIS, 0, 0, 400, 22, sp, (HMENU)IDC_SET_LBL_REPORTS, app->hinst, NULL);
            app->hwnd_set_lbl_ini     = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | WS_VISIBLE | SS_CENTERIMAGE | SS_PATHELLIPSIS, 0, 0, 400, 22, sp, (HMENU)IDC_SET_LBL_SETTINGS, app->hinst, NULL);
            SendMessageW(app->hwnd_set_lbl_path, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_set_lbl_rep,  WM_SETFONT, (WPARAM)app->font_small, TRUE);
            SendMessageW(app->hwnd_set_lbl_ini,  WM_SETFONT, (WPARAM)app->font_small, TRUE);

            app->hwnd_progress = CreateWindowExW(0, PROGRESS_CLASSW, L"", WS_CHILD | PBS_SMOOTH,
                0, 0, 116, 12, hwnd, (HMENU)IDC_MAIN_PROGRESS, app->hinst, NULL);
            SendMessageW(app->hwnd_progress, PBM_SETRANGE, 0, MAKELPARAM(0, 100));
            try_disable_os_theme_on_ctrl(app->hwnd_progress);
            SendMessageW(app->hwnd_progress, PBM_SETBKCOLOR, 0, (LPARAM)RGB(0xE0, 0xE0, 0xE0));
            SendMessageW(app->hwnd_progress, PBM_SETBARCOLOR, 0, (LPARAM)WDI_CLR_ACCENT);

            app->current_page = app->initial_page;
            wdi_ui_rebuild_menu(app);
            wdi_ui_rebuild_tree(app);
            wdi_ui_update_toolbar_texts(app);
            wdi_ui_refresh_history(app, 0);
            wdi_ui_switch_page(app, app->current_page);
            if (app->history_count > 0) {
                wchar_t msg_init[256];
                _snwprintf(msg_init, 256, app->settings.ui_lang_en
                    ? L"Ready · Found %u history report(s) (latest: %s)"
                    : L"就绪 · 检测到 %u 份历史报告（最新: %s）· 未自动后台扫描",
                    (unsigned)app->history_count, app->history[0].filename);
                _snwprintf(app->badge_text, 256, app->settings.ui_lang_en
                    ? L"Latest History \x00B7 %s"
                    : L"\x6700\x65B0\x5386\x53F2 \x00B7 %s",
                    app->history[0].filename);
                wchar_t *dot = wcsrchr(app->badge_text, L'.');
                if (dot && _wcsicmp(dot, L".txt") == 0) *dot = L'\0';
                SetWindowTextW(app->hwnd_tb_badge, app->badge_text);
                wdi_ui_set_status(app, msg_init, 0);
            } else {
                wdi_ui_set_status(app, wdi_ui_t(app, L"就绪 · 只读模式，不会自动后台扫描", L"Ready · Read-only mode, no startup auto-scan"), 0);
            }
            return 0;
        }
        case WM_ERASEBKGND:
            return 1;
        case WM_CTLCOLORSTATIC:
        case WM_CTLCOLORBTN: {
            if (!app) break;
            HDC hdc = (HDC)wp;
            HWND ctl = (HWND)lp;
            SetTextColor(hdc, IsWindowEnabled(ctl) ? WDI_CLR_TEXT : WDI_CLR_TEXT_DIS);
            if (ctl == app->hwnd_tb_badge) {
                SetBkColor(hdc, WDI_CLR_SUBTLE);
                return (LRESULT)app->br_subtle;
            }
            SetBkColor(hdc, WDI_CLR_SURFACE);
            return (LRESULT)app->br_white;
        }
        case WM_CTLCOLOREDIT:
        case WM_CTLCOLORLISTBOX: {
            if (!app) break;
            HDC hdc = (HDC)wp;
            SetTextColor(hdc, WDI_CLR_TEXT);
            SetBkColor(hdc, WDI_CLR_SURFACE);
            return (LRESULT)app->br_white;
        }
        case WM_GETMINMAXINFO: {
            MINMAXINFO *mm = (MINMAXINFO *)lp;
            int d = app ? app->dpi : 96;
            mm->ptMinTrackSize.x = MulDiv(880, d, 96);
            mm->ptMinTrackSize.y = MulDiv(560, d, 96);
            return 0;
        }
        case WM_SIZE:
            if (app) {
                wdi_ui_layout(app);
                InvalidateRect(hwnd, NULL, FALSE);
            }
            return 0;
        case WM_DRAWITEM: {
            const DRAWITEMSTRUCT *dis = (const DRAWITEMSTRUCT *)lp;
            if (!app || !dis) break;
            if (dis->CtlID >= IDC_CARD_BASE && dis->CtlID < IDC_CARD_BASE + WDI_MAX_CARDS) {
                wdi_pages_draw_card(app, dis);
                return TRUE;
            }
            if (dis->CtlID >= IDC_TB_FULL_SCAN && dis->CtlID <= IDC_TB_COPY_BRIEF) {
                draw_classic_button(app, dis, 1, dis->CtlID == IDC_TB_FULL_SCAN);
                return TRUE;
            }
            if (dis->CtlID == IDC_TB_LANG_SWITCH) {
                draw_classic_button(app, dis, 1, 1);
                return TRUE;
            }
            if (dis->CtlID == IDC_BTN_CLEAR_SEARCH ||
                (dis->CtlID >= IDC_BTN_ACTION1 && dis->CtlID <= IDC_BTN_ACTION6) ||
                dis->CtlID == IDC_SET_BTN_UNREDACTED || dis->CtlID == IDC_SET_BTN_RESTORE_RED ||
                dis->CtlID == IDC_SET_BTN_BROWSE_DIR || dis->CtlID == IDC_SET_BTN_RESET_DIR ||
                dis->CtlID == IDC_SET_BTN_SAVE || dis->CtlID == IDC_SET_BTN_ELEVATE) {
                draw_classic_button(app, dis, 0, dis->CtlID == IDC_SET_BTN_SAVE);
                return TRUE;
            }
            break;
        }
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC hdc = BeginPaint(hwnd, &ps);
            if (app) {
                RECT rc; GetClientRect(hwnd, &rc);
                FillRect(hdc, &rc, app->br_canvas);

                /* Toolbar bottom border & vertical separators */
                HPEN op = (HPEN)SelectObject(hdc, app->pen_border);
                MoveToEx(hdc, 0, app->tb_h, NULL); LineTo(hdc, rc.right, app->tb_h);
                for (int i = 0; i < 7; i++) {
                    if ((i == 2 || i == 4 || i == 5) && IsWindowVisible(app->hwnd_tb_btn[i])) {
                        RECT br; GetWindowRect(app->hwnd_tb_btn[i], &br);
                        MapWindowPoints(NULL, hwnd, (LPPOINT)&br, 2);
                        MoveToEx(hdc, br.right + wdi_s(app, 6), br.top + 3, NULL);
                        LineTo(hdc, br.right + wdi_s(app, 6), br.bottom - 3);
                    }
                }
                /* Subtle border around context badge */
                if (IsWindowVisible(app->hwnd_tb_badge)) {
                    RECT bgr; GetWindowRect(app->hwnd_tb_badge, &bgr);
                    MapWindowPoints(NULL, hwnd, (LPPOINT)&bgr, 2);
                    InflateRect(&bgr, 1, 1);
                    HBRUSH ob = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
                    Rectangle(hdc, bgr.left, bgr.top, bgr.right, bgr.bottom);
                    SelectObject(hdc, ob);
                }

                /* Right sunken white pane */
                int rx = wdi_s(app, 5) + app->splitter_x + app->splitter_w;
                int ry = app->tb_h + wdi_s(app, 5);
                int rh = rc.bottom - ry - app->st_h - wdi_s(app, 5);
                RECT rr = { rx, ry, rc.right - wdi_s(app, 5), ry + rh };
                FillRect(hdc, &rr, app->br_white);
                SelectObject(hdc, app->pen_sunken);
                HBRUSH ob = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
                Rectangle(hdc, rr.left, rr.top, rr.right, rr.bottom);
                SelectObject(hdc, ob);
                SelectObject(hdc, op);
                wdi_pages_paint_header(app, hdc, rr);

                /* Bottom status bar */
                RECT st = { 0, rc.bottom - app->st_h, rc.right, rc.bottom };
                FillRect(hdc, &st, app->br_canvas);
                SelectObject(hdc, app->pen_border);
                MoveToEx(hdc, 0, st.top, NULL); LineTo(hdc, rc.right, st.top);
                int elev = wdi_is_process_elevated();
                int ico_sz = wdi_s(app, 16);
                DrawIconEx(hdc, wdi_s(app, 8), st.top + (app->st_h - ico_sz) / 2,
                           app->icons.h16[elev ? WDI_ICO_ADMIN : WDI_ICO_USER], ico_sz, ico_sz, 0, NULL, DI_NORMAL);
                SetBkMode(hdc, TRANSPARENT);
                SetTextColor(hdc, elev ? RGB(0x00, 0x5A, 0x9E) : WDI_CLR_TEXT_MUTED);
                HFONT of = (HFONT)SelectObject(hdc, app->font_bold);
                RECT pr = { wdi_s(app, 28), st.top, wdi_s(app, 122), st.bottom };
                DrawTextW(hdc, elev ? wdi_ui_t(app, L"管理员模式", L"Administrator") : wdi_ui_t(app, L"标准用户", L"StandardUser"),
                          -1, &pr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
                SelectObject(hdc, app->font_small);
                SetTextColor(hdc, WDI_CLR_TEXT);
                int mid_left = app->is_scanning ? wdi_s(app, 250) : wdi_s(app, 128);
                int mid_right = rc.right - wdi_s(app, 290);
                if (mid_right < mid_left + wdi_s(app, 120)) mid_right = rc.right - wdi_s(app, 10);
                RECT mr = { mid_left, st.top, mid_right, st.bottom };
                DrawTextW(hdc, app->status_text, -1, &mr, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
                if (rc.right >= wdi_s(app, 700)) {
                    wchar_t long_root[MAX_PATH];
                    wdi_ui_expand_long_path(app->settings.portable_root, long_root);
                    SetTextColor(hdc, WDI_CLR_TEXT_MUTED);
                    RECT pathr = { mid_right + wdi_s(app, 10), st.top, rc.right - wdi_s(app, 8), st.bottom };
                    DrawTextW(hdc, long_root, -1, &pathr, DT_RIGHT | DT_VCENTER | DT_SINGLELINE | DT_PATH_ELLIPSIS);
                }
                SelectObject(hdc, of);
            }
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_LBUTTONDOWN: {
            if (!app) break;
            int x = GET_X_LPARAM(lp), y = GET_Y_LPARAM(lp);
            int sx = wdi_s(app, 5) + app->splitter_x;
            if (x >= sx - 3 && x <= sx + app->splitter_w + 3 && y >= app->tb_h) {
                app->dragging_splitter = 1;
                SetCapture(hwnd);
                return 0;
            }
            break;
        }
        case WM_MOUSEMOVE: {
            if (!app) break;
            int x = GET_X_LPARAM(lp), y = GET_Y_LPARAM(lp);
            if (app->dragging_splitter) {
                app->splitter_x = x - wdi_s(app, 5);
                wdi_ui_layout(app);
                InvalidateRect(hwnd, NULL, FALSE);
                return 0;
            }
            int sx = wdi_s(app, 5) + app->splitter_x;
            if (x >= sx - 3 && x <= sx + app->splitter_w + 3 && y >= app->tb_h)
                SetCursor(LoadCursorW(NULL, IDC_SIZEWE));
            break;
        }
        case WM_LBUTTONUP:
            if (app && app->dragging_splitter) {
                app->dragging_splitter = 0;
                ReleaseCapture();
            }
            break;
        case WM_NOTIFY: {
            NMHDR *nm = (NMHDR *)lp;
            if (!app || !nm) break;
            /* Light classic ListView column header painting (immune to dark/HC black headers!) */
            if (nm->hwndFrom == ListView_GetHeader(app->hwnd_list1) && nm->code == NM_CUSTOMDRAW) {
                LPNMCUSTOMDRAW cd = (LPNMCUSTOMDRAW)lp;
                if (cd->dwDrawStage == CDDS_PREPAINT) {
                    RECT hr; GetClientRect(nm->hwndFrom, &hr);
                    FillRect(cd->hdc, &hr, app->br_subtle);
                    HPEN op = (HPEN)SelectObject(cd->hdc, app->pen_border);
                    MoveToEx(cd->hdc, hr.left, hr.bottom - 1, NULL);
                    LineTo(cd->hdc, hr.right, hr.bottom - 1);
                    SelectObject(cd->hdc, op);
                    return CDRF_NOTIFYITEMDRAW;
                }
                if (cd->dwDrawStage == CDDS_ITEMPREPAINT) {
                    FillRect(cd->hdc, &cd->rc, app->br_subtle);
                    HPEN op = (HPEN)SelectObject(cd->hdc, app->pen_border);
                    MoveToEx(cd->hdc, cd->rc.right - 1, cd->rc.top + 3, NULL);
                    LineTo(cd->hdc, cd->rc.right - 1, cd->rc.bottom - 3);
                    MoveToEx(cd->hdc, cd->rc.left, cd->rc.bottom - 1, NULL);
                    LineTo(cd->hdc, cd->rc.right, cd->rc.bottom - 1);
                    SelectObject(cd->hdc, op);
                    wchar_t htxt[128] = L"";
                    HDITEMW hdi; memset(&hdi, 0, sizeof(hdi));
                    hdi.mask = HDI_TEXT | HDI_FORMAT; hdi.pszText = htxt; hdi.cchTextMax = 128;
                    SendMessageW(nm->hwndFrom, HDM_GETITEMW, (WPARAM)cd->dwItemSpec, (LPARAM)&hdi);
                    SetBkMode(cd->hdc, TRANSPARENT);
                    SetTextColor(cd->hdc, WDI_CLR_TEXT);
                    HFONT of = (HFONT)SelectObject(cd->hdc, app->font_ui);
                    UINT align = (hdi.fmt & HDF_RIGHT) ? DT_RIGHT : DT_LEFT;
                    RECT tr = cd->rc; tr.left += wdi_s(app, 6); tr.right -= wdi_s(app, 6);
                    DrawTextW(cd->hdc, htxt, -1, &tr, align | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
                    SelectObject(cd->hdc, of);
                    return CDRF_SKIPDEFAULT;
                }
            }
            /* TreeView light selection highlight — explicitly repaint selected text so it can NEVER go white-on-white! */
            if (nm->idFrom == IDC_NAV_TREE && nm->code == NM_CUSTOMDRAW) {
                LPNMTVCUSTOMDRAW tvcd = (LPNMTVCUSTOMDRAW)lp;
                if (tvcd->nmcd.dwDrawStage == CDDS_PREPAINT) return CDRF_NOTIFYITEMDRAW;
                if (tvcd->nmcd.dwDrawStage == CDDS_ITEMPREPAINT) {
                    if (tvcd->nmcd.uItemState & CDIS_SELECTED) {
                        tvcd->clrText = WDI_CLR_TEXT;
                        tvcd->clrTextBk = WDI_CLR_SEL_BG;
                        return CDRF_NEWFONT | CDRF_NOTIFYPOSTPAINT;
                    }
                    tvcd->clrText = WDI_CLR_TEXT;
                    tvcd->clrTextBk = WDI_CLR_SURFACE;
                    return CDRF_NEWFONT;
                }
                if (tvcd->nmcd.dwDrawStage == CDDS_ITEMPOSTPAINT && (tvcd->nmcd.uItemState & CDIS_SELECTED)) {
                    HTREEITEM hItem = (HTREEITEM)tvcd->nmcd.dwItemSpec;
                    RECT ir = tvcd->nmcd.rc;
                    RECT tr = { 0 };
                    if (hItem && TreeView_GetItemRect(app->hwnd_tree, hItem, &tr, TRUE) && ir.right > ir.left && ir.bottom > ir.top) {
                        HBRUSH sbg = CreateSolidBrush(WDI_CLR_SEL_BG);
                        FillRect(tvcd->nmcd.hdc, &ir, sbg);
                        DeleteObject(sbg);
                        HPEN op = (HPEN)SelectObject(tvcd->nmcd.hdc, app->pen_accent);
                        HBRUSH ob = (HBRUSH)SelectObject(tvcd->nmcd.hdc, GetStockObject(NULL_BRUSH));
                        Rectangle(tvcd->nmcd.hdc, ir.left, ir.top, ir.right, ir.bottom);
                        SelectObject(tvcd->nmcd.hdc, ob);
                        SelectObject(tvcd->nmcd.hdc, op);

                        wchar_t itxt[128] = L"";
                        TVITEMW ti; memset(&ti, 0, sizeof(ti));
                        ti.mask = TVIF_TEXT | TVIF_IMAGE;
                        ti.hItem = hItem;
                        ti.pszText = itxt;
                        ti.cchTextMax = 128;
                        if (TreeView_GetItem(app->hwnd_tree, &ti)) {
                            int ico_sz = app->icons.icon_sz > 0 ? app->icons.icon_sz : wdi_s(app, 16);
                            int ix = tr.left - ico_sz - wdi_s(app, 3);
                            if (ix >= ir.left + 2 && ti.iImage >= 0 && ti.iImage < WDI_ICO_COUNT) {
                                DrawIconEx(tvcd->nmcd.hdc, ix, ir.top + ((ir.bottom - ir.top) - ico_sz) / 2,
                                           app->icons.h16[ti.iImage], ico_sz, ico_sz, 0, NULL, DI_NORMAL);
                            }
                            SetBkMode(tvcd->nmcd.hdc, TRANSPARENT);
                            SetTextColor(tvcd->nmcd.hdc, WDI_CLR_TEXT);
                            HFONT of = (HFONT)SelectObject(tvcd->nmcd.hdc, app->font_bold);
                            RECT draw_r = { tr.left + wdi_s(app, 2), ir.top, ir.right - wdi_s(app, 4), ir.bottom };
                            DrawTextW(tvcd->nmcd.hdc, itxt, -1, &draw_r, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
                            SelectObject(tvcd->nmcd.hdc, of);
                        }
                    }
                    return CDRF_DODEFAULT;
                }
            }
            /* ListView subtle horizontal dividers (populated rows only!), light selection, semantic colors */
            if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == NM_CUSTOMDRAW) {
                LPNMLVCUSTOMDRAW lvcd = (LPNMLVCUSTOMDRAW)lp;
                if (lvcd->nmcd.dwDrawStage == CDDS_PREPAINT) return CDRF_NOTIFYITEMDRAW;
                if (lvcd->nmcd.dwDrawStage == CDDS_ITEMPREPAINT) return CDRF_NOTIFYSUBITEMDRAW | CDRF_NOTIFYPOSTPAINT;
                if (lvcd->nmcd.dwDrawStage == (CDDS_ITEMPREPAINT | CDDS_SUBITEM)) {
                    int row = (int)lvcd->nmcd.dwItemSpec;
                    BOOL sel = (ListView_GetItemState(app->hwnd_list1, row, LVIS_SELECTED) & LVIS_SELECTED) != 0;
                    lvcd->clrTextBk = sel ? WDI_CLR_SEL_BG : ((row & 1) ? RGB(0xFA, 0xFB, 0xFC) : WDI_CLR_SURFACE);
                    lvcd->clrText = WDI_CLR_TEXT;
                    if (!sel && is_semantic_status_col(app->current_page, lvcd->iSubItem)) {
                        wchar_t stxt[64] = L"";
                        ListView_GetItemText(app->hwnd_list1, row, lvcd->iSubItem, stxt, 64);
                        lvcd->clrText = semantic_status_color(stxt);
                    }
                    return CDRF_NEWFONT;
                }
                if (lvcd->nmcd.dwDrawStage == CDDS_ITEMPOSTPAINT) {
                    RECT ir = { 0 };
                    ir.left = LVIR_BOUNDS;
                    if (SendMessageW(app->hwnd_list1, LVM_GETITEMRECT, (WPARAM)lvcd->nmcd.dwItemSpec, (LPARAM)&ir)) {
                        HPEN p = CreatePen(PS_SOLID, 1, RGB(0xEC, 0xEC, 0xEC));
                        HPEN op = (HPEN)SelectObject(lvcd->nmcd.hdc, p);
                        MoveToEx(lvcd->nmcd.hdc, ir.left, ir.bottom - 1, NULL);
                        LineTo(lvcd->nmcd.hdc, ir.right, ir.bottom - 1);
                        SelectObject(lvcd->nmcd.hdc, op);
                        DeleteObject(p);
                    }
                    return CDRF_DODEFAULT;
                }
            }
            if (nm->idFrom == IDC_NAV_TREE && nm->code == TVN_SELCHANGEDW) {
                NMTREEVIEWW *nt = (NMTREEVIEWW *)lp;
                int pg = (int)nt->itemNew.lParam;
                if (pg >= 0 && pg < PAGE_COUNT && pg != app->current_page) {
                    app->search_text[0] = L'\0';
                    app->suppress_notify++;
                    SetWindowTextW(app->hwnd_search, L"");
                    app->suppress_notify--;
                    wdi_ui_switch_page(app, pg);
                }
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == LVN_ITEMCHANGED) {
                NMLISTVIEW *lv = (NMLISTVIEW *)lp;
                if (lv->uNewState & LVIS_SELECTED) wdi_pages_on_list_select(app, app->hwnd_list1, lv->iItem);
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == NM_DBLCLK) {
                NMITEMACTIVATE *ia = (NMITEMACTIVATE *)lp;
                wdi_pages_on_list_dblclick(app, app->hwnd_list1, ia->iItem);
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == LVN_COLUMNCLICK) {
                NMLISTVIEW *lv = (NMLISTVIEW *)lp;
                if (g_sort_col == lv->iSubItem) g_sort_asc = !g_sort_asc;
                else { g_sort_col = lv->iSubItem; g_sort_asc = 1; }
                g_sort_lv = app->hwnd_list1;
                ListView_SortItemsEx(app->hwnd_list1, lv_cmp_rows, (LPARAM)lv->iSubItem);
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == NM_RCLICK) {
                POINT pt; GetCursorPos(&pt);
                show_list_context_menu(app, app->hwnd_list1, pt);
            }
            break;
        }
        case WM_COMMAND: {
            if (!app) break;
            WORD id = LOWORD(wp), code = HIWORD(wp);
            if (id == IDM_FILE_EXIT) { DestroyWindow(hwnd); return 0; }
            if (id == IDM_FILE_IMPORT) { wdi_dlg_import_report(app); return 0; }
            if (id == IDM_FILE_OPEN_REPORTS || id == IDC_TB_OPEN_REPORTS) {
                wchar_t rd[MAX_PATH]; _snwprintf(rd, MAX_PATH, L"%s\\Reports", app->settings.portable_root);
                CreateDirectoryW(app->settings.portable_root, NULL);
                CreateDirectoryW(rd, NULL);
                ShellExecuteW(hwnd, L"open", rd, NULL, NULL, SW_SHOW);
                return 0;
            }
            if (id == IDM_SCAN_FULL || id == IDC_TB_FULL_SCAN) { wdi_ui_start_scan(app, 0x7FFFu, L"FullScan"); return 0; }
            if (id == IDM_SCAN_TARGETED || id == IDC_TB_TARGETED_SCAN) {
                tv_select_page(app->hwnd_tree, TreeView_GetRoot(app->hwnd_tree), PAGE_DIAGNOSTICS);
                wdi_ui_switch_page(app, PAGE_DIAGNOSTICS);
                return 0;
            }
            if (id == IDM_SCAN_CANCEL || id == IDC_TB_CANCEL) {
                if (app->is_scanning) { InterlockedExchange(&app->cancel_flag, 1); wdi_ui_set_status(app, wdi_ui_t(app, L"正在取消...", L"Canceling..."), app->progress_pct); }
                return 0;
            }
            if (id == IDM_TOOLS_EXPORT_SHARE || id == IDC_TB_EXPORT_SHARE) {
                wchar_t err[256] = L"";
                if (wdi_save_shareable_report(&app->snap, &app->settings, err))
                    wdi_ui_set_status(app, wdi_ui_t(app, L"已导出脱敏分享副本", L"Exported shareable copy"), 100);
                else MessageBoxW(hwnd, err, L"Export", MB_OK | MB_ICONWARNING);
                return 0;
            }
            if (id == IDM_TOOLS_REFRESH_HIST || id == IDC_TB_REFRESH_HIST) { wdi_ui_refresh_history(app, 1); return 0; }
            if (id == IDM_TOOLS_COPY_BRIEF || id == IDC_TB_COPY_BRIEF) {
                WdiStrBuf br; wdi_sb_init(&br);
                wdi_generate_ai_brief(&app->snap, app->settings.ui_lang_en, &br);
                wdi_ui_copy_clipboard(hwnd, wdi_sb_cstr(&br));
                wdi_sb_free(&br);
                wdi_ui_set_status(app, wdi_ui_t(app, L"已复制 AI 简报到剪贴板", L"Copied AI brief to clipboard"), app->progress_pct);
                return 0;
            }
            if (id == IDM_TOOLS_GLOBAL_SEARCH) { wdi_dlg_global_search(app); return 0; }
            if (id == IDM_TOOLS_PREFS) {
                tv_select_page(app->hwnd_tree, TreeView_GetRoot(app->hwnd_tree), PAGE_SETTINGS);
                wdi_ui_switch_page(app, PAGE_SETTINGS);
                return 0;
            }
            if (id == IDM_TOOLS_ELEVATE) {
                wchar_t self[MAX_PATH]; GetModuleFileNameW(NULL, self, MAX_PATH);
                ShellExecuteW(hwnd, L"runas", self, NULL, app->exe_dir, SW_SHOW);
                return 0;
            }
            if (id == IDM_HELP_ABOUT) { wdi_dlg_about(app); return 0; }
            if (id == IDC_TB_LANG_SWITCH) {
                app->settings.ui_lang_en = !app->settings.ui_lang_en;
                wdi_ui_rebuild_menu(app);
                wdi_ui_rebuild_tree(app);
                wdi_ui_update_toolbar_texts(app);
                wdi_ui_switch_page(app, app->current_page);
                return 0;
            }
            wdi_pages_on_command(app, id, code, (HWND)lp);
            return 0;
        }
        case WM_APP_SCAN_PROGRESS: {
            wchar_t *msg_s = (wchar_t *)lp;
            int pct = HIWORD(wp);
            if (app) {
                wchar_t line[256];
                _snwprintf(line, 256, L"[%d/15] %s", LOWORD(wp), msg_s ? msg_s : L"");
                wdi_ui_set_status(app, line, pct);
            }
            if (msg_s) free(msg_s);
            return 0;
        }
        case WM_APP_SCAN_DONE: {
            int ok = (int)wp;
            WdiSnapshot *ns = (WdiSnapshot *)lp;
            if (app->scan_thread) { WaitForSingleObject(app->scan_thread, 2000); CloseHandle(app->scan_thread); app->scan_thread = NULL; }
            app->is_scanning = 0;
            if (ns) {
                wdi_snapshot_free(&app->snap);
                app->snap = *ns;
                free(ns);
                app->has_snap = 1;
            }
            wdi_ui_rebuild_menu(app);
            wdi_ui_update_toolbar_texts(app);
            wdi_ui_refresh_history(app, 0);
            wdi_ui_switch_page(app, app->current_page);
            if (ok) {
                const wchar_t *fname = wcsrchr(app->snap.last_report_path, L'\\');
                fname = fname ? fname + 1 : app->snap.last_report_path;
                wchar_t sm[256];
                _snwprintf(sm, 256, app->settings.ui_lang_en
                    ? L"Scan complete (%lu ms) \x00B7 Saved: %s"
                    : L"\x626B\x63CF\x5B8C\x6210 (%lu ms) \x00B7 \x5DF2\x4FDD\x5B58\x62A5\x544A: %s",
                    (unsigned long)app->snap.total_duration_ms, fname);
                wdi_ui_set_status(app, sm, 0);
            } else {
                wdi_ui_set_status(app, wdi_ui_t(app, L"扫描已取消", L"Scan canceled"), 0);
            }
            wdi_ui_layout(app);
            return 0;
        }
        case WM_DESTROY:
            if (app) {
                if (app->is_scanning) {
                    InterlockedExchange(&app->cancel_flag, 1);
                    if (app->scan_thread) {
                        WaitForSingleObject(app->scan_thread, 15000);
                        CloseHandle(app->scan_thread);
                        app->scan_thread = NULL;
                    }
                }
                wdi_icons_free(&app->icons);
                if (app->font_ui) DeleteObject(app->font_ui);
                if (app->font_bold) DeleteObject(app->font_bold);
                if (app->font_small) DeleteObject(app->font_small);
                if (app->font_mono) DeleteObject(app->font_mono);
                if (app->br_canvas) DeleteObject(app->br_canvas);
                if (app->br_white) DeleteObject(app->br_white);
                if (app->br_subtle) DeleteObject(app->br_subtle);
                if (app->pen_border) DeleteObject(app->pen_border);
                if (app->pen_sunken) DeleteObject(app->pen_sunken);
                if (app->pen_accent) DeleteObject(app->pen_accent);
                if (app->history) free(app->history);
                wdi_snapshot_free(&app->snap);
            }
            PostQuitMessage(0);
            return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

int wdi_ui_run(HINSTANCE hinst, int nCmdShow, const wchar_t *exe_dir, const wchar_t *override_root, int initial_page) {
    int light_ok = try_force_light_app_mode();
    CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    INITCOMMONCONTROLSEX icc; icc.dwSize = sizeof(icc);
    icc.dwICC = ICC_TREEVIEW_CLASSES | ICC_LISTVIEW_CLASSES | ICC_PROGRESS_CLASS | ICC_BAR_CLASSES;
    InitCommonControlsEx(&icc);

    WdiApp *app = (WdiApp *)calloc(1, sizeof(WdiApp));
    if (!app) { CoUninitialize(); return 1; }
    app->hinst = hinst;
    app->initial_page = initial_page;
    app->net_hide_timewait = 1;
    app->light_theme_ok = light_ok;
    wdi_wcopy(app->exe_dir, MAX_PATH, exe_dir);
    wdi_settings_load(&app->settings, exe_dir);
    if (override_root && override_root[0]) wdi_wcopy(app->settings.portable_root, MAX_PATH, override_root);
    wdi_snapshot_init(&app->snap, app->settings.portable_root);

    WNDCLASSEXW cardc; memset(&cardc, 0, sizeof(cardc));
    cardc.cbSize = sizeof(cardc);
    cardc.lpfnWndProc = CardWndProc;
    cardc.hInstance = hinst;
    cardc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    cardc.hbrBackground = NULL;
    cardc.lpszClassName = L"WdiCard";
    RegisterClassExW(&cardc);

    WNDCLASSEXW spc; memset(&spc, 0, sizeof(spc));
    spc.cbSize = sizeof(spc);
    spc.lpfnWndProc = SettingsPanelProc;
    spc.hInstance = hinst;
    spc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    spc.hbrBackground = CreateSolidBrush(WDI_CLR_SURFACE);
    spc.lpszClassName = L"WdiSettingsPanel";
    RegisterClassExW(&spc);

    WNDCLASSEXW wc; memset(&wc, 0, sizeof(wc));
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = MainWndProc;
    wc.hInstance = hinst;
    wc.hIcon = LoadIconW(hinst, MAKEINTRESOURCEW(IDI_APP_ICON));
    wc.hIconSm = (HICON)LoadImageW(hinst, MAKEINTRESOURCEW(IDI_APP_ICON), IMAGE_ICON, 16, 16, LR_DEFAULTCOLOR);
    wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    wc.hbrBackground = CreateSolidBrush(WDI_CLR_CANVAS);
    wc.lpszClassName = L"WinDeviceInspectorLegacyMain";
    RegisterClassExW(&wc);

    HDC dc = GetDC(NULL);
    int dpi = dc ? GetDeviceCaps(dc, LOGPIXELSY) : 96;
    if (dc) ReleaseDC(NULL, dc);
    RECT work = { 0, 0, 1280, 800 };
    SystemParametersInfoW(SPI_GETWORKAREA, 0, &work, 0);
    int win_w = MulDiv(1180, dpi, 96);
    int win_h = MulDiv(740, dpi, 96);
    if (win_w > work.right - work.left - 40) win_w = work.right - work.left - 40;
    if (win_h > work.bottom - work.top - 40) win_h = work.bottom - work.top - 40;
    int win_x = work.left + ((work.right - work.left) - win_w) / 2;
    int win_y = work.top + ((work.bottom - work.top) - win_h) / 2;

    HWND hw = CreateWindowExW(0, wc.lpszClassName,
        L"WinDevice-Inspector 兼容版 · 离线便携只读设备诊断工具 (XP SP3 - Win11)",
        WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN,
        win_x, win_y, win_w, win_h,
        NULL, NULL, hinst, app);
    if (!hw) { free(app); CoUninitialize(); return 1; }
    ShowWindow(hw, nCmdShow);
    UpdateWindow(hw);

    MSG msg;
    while (GetMessageW(&msg, NULL, 0, 0) > 0) {
        if (msg.message == WM_KEYDOWN && msg.wParam == 'K' && (GetKeyState(VK_CONTROL) & 0x8000)) {
            wdi_dlg_global_search(app);
            continue;
        }
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    free(app);
    CoUninitialize();
    return 0;
}
