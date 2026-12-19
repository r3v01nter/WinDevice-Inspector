#include "wdi_ui.h"
#include "wdi_collect.h"
#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <shellapi.h>
#include <objbase.h>
#include <windowsx.h>

#define TOOLBAR_H 32
#define STATUS_H  26
#define SPLITTER_W 5

static HFONT create_best_ui_font(int pt_size, int bold) {
    HDC dc = GetDC(NULL);
    int logy = dc ? GetDeviceCaps(dc, LOGPIXELSY) : 96;
    if (dc) ReleaseDC(NULL, dc);
    int h = -MulDiv(pt_size, logy, 72);
    static const wchar_t *CANDS[] = { L"Microsoft YaHei UI", L"Microsoft YaHei", L"SimSun", L"Tahoma", NULL };
    for (int i = 0; CANDS[i]; i++) {
        HFONT f = CreateFontW(h, 0, 0, 0, bold ? FW_SEMIBOLD : FW_NORMAL, FALSE, FALSE, FALSE,
                              DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                              CLEARTYPE_QUALITY, DEFAULT_PITCH | FF_SWISS, CANDS[i]);
        if (f) return f;
    }
    return (HFONT)GetStockObject(DEFAULT_GUI_FONT);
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
    rc.top = rc.bottom - STATUS_H;
    InvalidateRect(app->hwnd_main, &rc, TRUE);
}

void wdi_ui_update_badge(WdiApp *app) {
    if (!app->has_snap) {
        wdi_wcopy(app->badge_text, 256, wdi_ui_t(app, L"尚未加载扫描报告", L"No report loaded"));
    } else {
        const wchar_t *mode = app->snap.is_imported_report
            ? wdi_ui_t(app, L"外部导入报告", L"Imported Report")
            : app->snap.mode_name;
        const wchar_t *priv = app->snap.is_elevated
            ? wdi_ui_t(app, L"管理员", L"Admin")
            : wdi_ui_t(app, L"标准用户", L"Standard");
        _snwprintf(app->badge_text, 256, L"%s · %s · %s [%s]",
                   app->snap.basic.computer_name[0] ? app->snap.basic.computer_name : L"REPORT",
                   app->snap.started_local[0] ? app->snap.started_local : L"-",
                   mode, priv);
    }
    if (app->hwnd_tb_badge) SetWindowTextW(app->hwnd_tb_badge, app->badge_text);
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

void wdi_ui_rebuild_tree(WdiApp *app) {
    HWND tv = app->hwnd_tree;
    if (!tv) return;
    SendMessageW(tv, WM_SETREDRAW, FALSE, 0);
    TreeView_DeleteAllItems(tv);

    HTREEITEM g1 = tv_add(tv, TVI_ROOT, wdi_ui_t(app, L"计算机", L"Computer"), WDI_ICO_COMPUTER, -1);
    HTREEITEM p0 = tv_add(tv, g1, wdi_ui_t(app, L"系统概述", L"Summary"), WDI_ICO_SUMMARY, PAGE_OVERVIEW);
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

    if (app->current_page == PAGE_OVERVIEW && p0) TreeView_SelectItem(tv, p0);
    SendMessageW(tv, WM_SETREDRAW, TRUE, 0);
    InvalidateRect(tv, NULL, TRUE);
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
    wdi_ui_update_badge(app);
    SetWindowTextW(app->hwnd_main, wdi_ui_t(app,
        L"WinDevice-Inspector 兼容版 · 离线便携只读设备诊断工具 (XP SP3 - Win11)",
        L"WinDevice-Inspector Legacy · Offline Portable Diagnostic (XP SP3 - Win11)"));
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
    wdi_pages_show_current(app);
    wdi_ui_layout(app);
    InvalidateRect(app->hwnd_main, NULL, TRUE);
}

void wdi_ui_layout(WdiApp *app) {
    RECT rc; GetClientRect(app->hwnd_main, &rc);
    int w = rc.right, h = rc.bottom;
    if (w < 400 || h < 300) return;

    /* Toolbar buttons */
    int tx = 6;
    static const int TB_W_ZH[7] = { 74, 74, 48, 96, 96, 74, 90 };
    static const int TB_W_EN[7] = { 72, 92, 56, 112, 102, 102, 92 };
    for (int i = 0; i < 7; i++) {
        int bw = app->settings.ui_lang_en ? TB_W_EN[i] : TB_W_ZH[i];
        MoveWindow(app->hwnd_tb_btn[i], tx, 4, bw, 24, TRUE);
        tx += bw + 4;
        if (i == 2 || i == 4 || i == 5) tx += 7; /* separator space */
    }
    int lang_w = 64;
    MoveWindow(app->hwnd_tb_lang, w - lang_w - 6, 4, lang_w, 24, TRUE);
    int badge_x = tx + 6;
    int badge_w = (w - lang_w - 14) - badge_x;
    if (badge_w > 60) {
        ShowWindow(app->hwnd_tb_badge, SW_SHOW);
        MoveWindow(app->hwnd_tb_badge, badge_x, 6, badge_w, 20, TRUE);
    } else {
        ShowWindow(app->hwnd_tb_badge, SW_HIDE);
    }

    /* Split tree + right pane */
    int top = TOOLBAR_H + 5;
    int pane_h = h - top - STATUS_H - 5;
    if (app->splitter_x < 160) app->splitter_x = 160;
    if (app->splitter_x > w - 320) app->splitter_x = w - 320;
    MoveWindow(app->hwnd_tree, 5, top, app->splitter_x, pane_h, TRUE);

    int rx = 5 + app->splitter_x + SPLITTER_W;
    int rw = w - rx - 5;
    wdi_pages_layout_current(app, rx, top, rw, pane_h);

    /* Status bar progress */
    MoveWindow(app->hwnd_progress, 122, h - STATUS_H + 6, 110, 14, TRUE);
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

static void draw_toolbar_btn(WdiApp *app, const DRAWITEMSTRUCT *dis) {
    HDC hdc = dis->hDC;
    RECT rc = dis->rcItem;
    int enabled = !(dis->itemState & ODS_DISABLED);
    int pressed = (dis->itemState & ODS_SELECTED);
    int hover = (app->hover_tb_id == (int)dis->CtlID);

    COLORREF bg = pressed ? RGB(0xCC, 0xE4, 0xF7) : (hover && enabled ? RGB(0xE5, 0xF1, 0xFB) : RGB(0xF0, 0xF0, 0xF0));
    HBRUSH br = CreateSolidBrush(bg);
    FillRect(hdc, &rc, br);
    DeleteObject(br);
    if ((hover || pressed) && enabled) {
        HPEN pen = CreatePen(PS_SOLID, 1, pressed ? RGB(0x00, 0x54, 0x99) : RGB(0x00, 0x78, 0xD7));
        HPEN op = (HPEN)SelectObject(hdc, pen);
        HBRUSH ob = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
        Rectangle(hdc, rc.left, rc.top, rc.right, rc.bottom);
        SelectObject(hdc, ob); SelectObject(hdc, op);
        DeleteObject(pen);
    }
    wchar_t text[128]; GetWindowTextW(dis->hwndItem, text, 128);
    SetBkMode(hdc, TRANSPARENT);
    SetTextColor(hdc, enabled ? RGB(0x11, 0x11, 0x11) : RGB(0x90, 0x90, 0x90));
    HFONT of = (HFONT)SelectObject(hdc, (dis->CtlID == IDC_TB_FULL_SCAN || dis->CtlID == IDC_TB_LANG_SWITCH) ? app->font_bold : app->font_ui);
    DrawTextW(hdc, text, -1, (LPRECT)&rc, DT_CENTER | DT_VCENTER | DT_SINGLELINE);
    SelectObject(hdc, of);
}

static WNDPROC g_orig_btn_proc = NULL;

static LRESULT CALLBACK ToolbarBtnSubclassProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(GetParent(hwnd), GWLP_USERDATA);
    int id = GetDlgCtrlID(hwnd);
    if (msg == WM_MOUSEMOVE && app) {
        if (app->hover_tb_id != id) {
            app->hover_tb_id = id;
            TRACKMOUSEEVENT tme; tme.cbSize = sizeof(tme); tme.dwFlags = TME_LEAVE;
            tme.hwndTrack = hwnd; tme.dwHoverTime = 0;
            TrackMouseEvent(&tme);
            InvalidateRect(hwnd, NULL, FALSE);
        }
    } else if (msg == WM_MOUSELEAVE && app) {
        if (app->hover_tb_id == id) {
            app->hover_tb_id = 0;
            InvalidateRect(hwnd, NULL, FALSE);
        }
    }
    return CallWindowProcW(g_orig_btn_proc, hwnd, msg, wp, lp);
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

static LRESULT CALLBACK MainWndProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    WdiApp *app = (WdiApp *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    switch (msg) {
        case WM_CREATE: {
            CREATESTRUCTW *cs = (CREATESTRUCTW *)lp;
            app = (WdiApp *)cs->lpCreateParams;
            app->hwnd_main = hwnd;
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, (LONG_PTR)app);

            app->font_ui = create_best_ui_font(9, 0);
            app->font_bold = create_best_ui_font(9, 1);
            app->font_small = create_best_ui_font(8, 0);
            app->font_mono = CreateFontW(-12, 0, 0, 0, FW_NORMAL, FALSE, FALSE, FALSE,
                                         DEFAULT_CHARSET, OUT_DEFAULT_PRECIS, CLIP_DEFAULT_PRECIS,
                                         DEFAULT_QUALITY, FIXED_PITCH | FF_MODERN, L"Consolas");
            app->br_canvas = CreateSolidBrush(RGB(0xF0, 0xF0, 0xF0));
            app->br_white = CreateSolidBrush(RGB(0xFF, 0xFF, 0xFF));
            app->br_subtle = CreateSolidBrush(RGB(0xF7, 0xF7, 0xF7));
            app->pen_border = CreatePen(PS_SOLID, 1, RGB(0xC8, 0xC8, 0xC8));
            app->pen_sunken = CreatePen(PS_SOLID, 1, RGB(0x82, 0x87, 0x90));
            app->pen_accent = CreatePen(PS_SOLID, 1, RGB(0x00, 0x78, 0xD7));
            wdi_icons_init(&app->icons);

            /* Toolbar buttons (subclassed for smooth Win32 hover highlight) */
            for (int i = 0; i < 7; i++) {
                app->hwnd_tb_btn[i] = CreateWindowExW(0, L"BUTTON", L"",
                    WS_CHILD | WS_VISIBLE | BS_OWNERDRAW, 0, 0, 80, 24,
                    hwnd, (HMENU)(INT_PTR)(IDC_TB_FULL_SCAN + i), app->hinst, NULL);
                WNDPROC prev = (WNDPROC)SetWindowLongPtrW(app->hwnd_tb_btn[i], GWLP_WNDPROC, (LONG_PTR)ToolbarBtnSubclassProc);
                if (!g_orig_btn_proc) g_orig_btn_proc = prev;
            }
            app->hwnd_tb_badge = CreateWindowExW(0, L"STATIC", L"",
                WS_CHILD | WS_VISIBLE | SS_CENTERIMAGE | SS_ENDELLIPSIS | SS_CENTER,
                0, 0, 240, 20, hwnd, (HMENU)IDC_TB_CTX_BADGE, app->hinst, NULL);
            SendMessageW(app->hwnd_tb_badge, WM_SETFONT, (WPARAM)app->font_small, TRUE);
            app->hwnd_tb_lang = CreateWindowExW(0, L"BUTTON", L"⇄ EN",
                WS_CHILD | WS_VISIBLE | BS_OWNERDRAW, 0, 0, 64, 24,
                hwnd, (HMENU)IDC_TB_LANG_SWITCH, app->hinst, NULL);
            SetWindowLongPtrW(app->hwnd_tb_lang, GWLP_WNDPROC, (LONG_PTR)ToolbarBtnSubclassProc);

            /* Left AIDA64 TreeView */
            app->hwnd_tree = CreateWindowExW(WS_EX_CLIENTEDGE, WC_TREEVIEWW, L"",
                WS_CHILD | WS_VISIBLE | TVS_HASLINES | TVS_HASBUTTONS | TVS_LINESATROOT | TVS_SHOWSELALWAYS | TVS_FULLROWSELECT,
                0, 0, 220, 400, hwnd, (HMENU)IDC_NAV_TREE, app->hinst, NULL);
            SendMessageW(app->hwnd_tree, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            TreeView_SetImageList(app->hwnd_tree, app->icons.iml16, TVSIL_NORMAL);
            TreeView_SetItemHeight(app->hwnd_tree, 22);

            /* Shared Right Pane Controls */
            app->hwnd_list1 = CreateWindowExW(0, WC_LISTVIEWW, L"",
                WS_CHILD | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS | WS_BORDER,
                0, 0, 400, 300, hwnd, (HMENU)IDC_LIST_PRIMARY, app->hinst, NULL);
            SendMessageW(app->hwnd_list1, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            ListView_SetExtendedListViewStyle(app->hwnd_list1, LVS_EX_FULLROWSELECT | LVS_EX_GRIDLINES | LVS_EX_DOUBLEBUFFER);

            app->hwnd_search = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"",
                WS_CHILD | ES_AUTOHSCROLL, 0, 0, 240, 24, hwnd, (HMENU)IDC_EDIT_SEARCH, app->hinst, NULL);
            SendMessageW(app->hwnd_search, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            app->hwnd_btn_clear = CreateWindowExW(0, L"BUTTON", L"Clear",
                WS_CHILD | BS_PUSHBUTTON, 0, 0, 64, 24, hwnd, (HMENU)IDC_BTN_CLEAR_SEARCH, app->hinst, NULL);
            SendMessageW(app->hwnd_btn_clear, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            app->hwnd_chk_opt1 = CreateWindowExW(0, L"BUTTON", L"",
                WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 260, 22, hwnd, (HMENU)IDC_CHK_OPTION1, app->hinst, NULL);
            SendMessageW(app->hwnd_chk_opt1, WM_SETFONT, (WPARAM)app->font_ui, TRUE);

            app->hwnd_detail = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"",
                WS_CHILD | WS_VSCROLL | WS_HSCROLL | ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL | ES_AUTOHSCROLL,
                0, 0, 400, 120, hwnd, (HMENU)IDC_EDIT_DETAIL, app->hinst, NULL);
            SendMessageW(app->hwnd_detail, WM_SETFONT, (WPARAM)app->font_mono, TRUE);

            for (int i = 0; i < 6; i++) {
                app->hwnd_btn_act[i] = CreateWindowExW(0, L"BUTTON", L"",
                    WS_CHILD | BS_PUSHBUTTON, 0, 0, 100, 24, hwnd, (HMENU)(INT_PTR)(IDC_BTN_ACTION1 + i), app->hinst, NULL);
                SendMessageW(app->hwnd_btn_act[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            }
            for (int i = 0; i < WDI_CHAPTER_COUNT; i++) {
                app->hwnd_ch_chk[i] = CreateWindowExW(0, L"BUTTON", L"",
                    WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 180, 20, hwnd, (HMENU)(INT_PTR)(IDC_CHK_CH_BASE + i), app->hinst, NULL);
                SendMessageW(app->hwnd_ch_chk[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);
                SendMessageW(app->hwnd_ch_chk[i], BM_SETCHECK, BST_CHECKED, 0);
            }

            /* Settings controls */
            app->hwnd_set_uicombo = CreateWindowExW(0, L"COMBOBOX", L"", WS_CHILD | CBS_DROPDOWNLIST, 0, 0, 160, 100, hwnd, (HMENU)IDC_SET_UI_LANG, app->hinst, NULL);
            SendMessageW(app->hwnd_set_uicombo, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_set_uicombo, CB_ADDSTRING, 0, (LPARAM)L"界面: 简体中文");
            SendMessageW(app->hwnd_set_uicombo, CB_ADDSTRING, 0, (LPARAM)L"UI: English");

            app->hwnd_set_repcombo = CreateWindowExW(0, L"COMBOBOX", L"", WS_CHILD | CBS_DROPDOWNLIST, 0, 0, 190, 100, hwnd, (HMENU)IDC_SET_REPORT_LANG, app->hinst, NULL);
            SendMessageW(app->hwnd_set_repcombo, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"报告: 简体中文 (ZH)");
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"Report: English (EN)");
            SendMessageW(app->hwnd_set_repcombo, CB_ADDSTRING, 0, (LPARAM)L"报告: 双语对照 (ZH/EN)");

            app->hwnd_set_autoelev = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 320, 22, hwnd, (HMENU)IDC_SET_AUTO_ELEVATE, app->hinst, NULL);
            SendMessageW(app->hwnd_set_autoelev, WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            for (int i = 0; i < 7; i++) {
                app->hwnd_set_red[i] = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_AUTOCHECKBOX, 0, 0, 380, 22, hwnd, (HMENU)(INT_PTR)(IDC_SET_RED_HOST + i), app->hinst, NULL);
                SendMessageW(app->hwnd_set_red[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);
            }
            app->hwnd_set_btn_unred = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_PUSHBUTTON, 0, 0, 280, 26, hwnd, (HMENU)IDC_SET_BTN_UNREDACTED, app->hinst, NULL);
            app->hwnd_set_btn_restred = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_PUSHBUTTON, 0, 0, 180, 26, hwnd, (HMENU)IDC_SET_BTN_RESTORE_RED, app->hinst, NULL);
            app->hwnd_set_edit_root = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"", WS_CHILD | ES_AUTOHSCROLL, 0, 0, 320, 24, hwnd, (HMENU)IDC_SET_EDIT_PORTABLE, app->hinst, NULL);
            app->hwnd_set_btn_browse = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_PUSHBUTTON, 0, 0, 88, 24, hwnd, (HMENU)IDC_SET_BTN_BROWSE_DIR, app->hinst, NULL);
            app->hwnd_set_btn_reset = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_PUSHBUTTON, 0, 0, 86, 24, hwnd, (HMENU)IDC_SET_BTN_RESET_DIR, app->hinst, NULL);
            app->hwnd_set_btn_save = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_DEFPUSHBUTTON, 0, 0, 140, 28, hwnd, (HMENU)IDC_SET_BTN_SAVE, app->hinst, NULL);
            app->hwnd_set_btn_elev = CreateWindowExW(0, L"BUTTON", L"", WS_CHILD | BS_PUSHBUTTON, 0, 0, 190, 28, hwnd, (HMENU)IDC_SET_BTN_ELEVATE, app->hinst, NULL);
            app->hwnd_set_lbl_rep = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | SS_ENDELLIPSIS, 0, 0, 400, 20, hwnd, (HMENU)IDC_SET_LBL_REPORTS, app->hinst, NULL);
            app->hwnd_set_lbl_ini = CreateWindowExW(0, L"STATIC", L"", WS_CHILD | SS_ENDELLIPSIS, 0, 0, 400, 20, hwnd, (HMENU)IDC_SET_LBL_SETTINGS, app->hinst, NULL);
            HWND set_f[] = { app->hwnd_set_btn_unred, app->hwnd_set_btn_restred, app->hwnd_set_edit_root, app->hwnd_set_btn_browse, app->hwnd_set_btn_reset, app->hwnd_set_btn_save, app->hwnd_set_btn_elev, app->hwnd_set_lbl_rep, app->hwnd_set_lbl_ini };
            for (size_t i = 0; i < sizeof(set_f) / sizeof(set_f[0]); i++) SendMessageW(set_f[i], WM_SETFONT, (WPARAM)app->font_ui, TRUE);

            app->hwnd_progress = CreateWindowExW(0, PROGRESS_CLASSW, L"", WS_CHILD | WS_VISIBLE | PBS_SMOOTH,
                0, 0, 110, 14, hwnd, (HMENU)IDC_MAIN_PROGRESS, app->hinst, NULL);
            SendMessageW(app->hwnd_progress, PBM_SETRANGE, 0, MAKELPARAM(0, 100));

            wdi_ui_rebuild_menu(app);
            wdi_ui_rebuild_tree(app);
            wdi_ui_update_toolbar_texts(app);
            wdi_ui_refresh_history(app, 0);
            wdi_ui_switch_page(app, PAGE_OVERVIEW);
            if (app->history_count > 0) {
                wchar_t msg_init[256];
                _snwprintf(msg_init, 256, app->settings.ui_lang_en
                    ? L"Ready · Found %u history report(s) (latest: %s)"
                    : L"就绪 · 检测到 %u 份历史报告（最新: %s）· 未自动后台扫描",
                    (unsigned)app->history_count, app->history[0].filename);
                wdi_wcopy(app->badge_text, 256, app->history[0].filename);
                SetWindowTextW(app->hwnd_tb_badge, app->badge_text);
                wdi_ui_set_status(app, msg_init, 0);
            } else {
                wdi_ui_set_status(app, wdi_ui_t(app, L"就绪 · 只读模式，不会自动后台扫描", L"Ready · Read-only mode, no startup auto-scan"), 0);
            }
            return 0;
        }
        case WM_GETMINMAXINFO: {
            MINMAXINFO *mm = (MINMAXINFO *)lp;
            mm->ptMinTrackSize.x = 880;
            mm->ptMinTrackSize.y = 560;
            return 0;
        }
        case WM_SIZE:
            if (app) wdi_ui_layout(app);
            return 0;
        case WM_DRAWITEM: {
            const DRAWITEMSTRUCT *dis = (const DRAWITEMSTRUCT *)lp;
            if (!app || !dis) break;
            if (dis->CtlID >= IDC_CARD_BASE && dis->CtlID < IDC_CARD_BASE + WDI_MAX_CARDS) {
                wdi_pages_draw_card(app, dis);
                return TRUE;
            }
            if ((dis->CtlID >= IDC_TB_FULL_SCAN && dis->CtlID <= IDC_TB_COPY_BRIEF) || dis->CtlID == IDC_TB_LANG_SWITCH) {
                draw_toolbar_btn(app, dis);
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
                /* Toolbar bottom line */
                HPEN op = (HPEN)SelectObject(hdc, app->pen_border);
                MoveToEx(hdc, 0, TOOLBAR_H, NULL); LineTo(hdc, rc.right, TOOLBAR_H);
                /* Toolbar vertical separators */
                for (int i = 0; i < 7; i++) {
                    if (i == 2 || i == 4 || i == 5) {
                        RECT br; GetWindowRect(app->hwnd_tb_btn[i], &br);
                        MapWindowPoints(NULL, hwnd, (LPPOINT)&br, 2);
                        MoveToEx(hdc, br.right + 5, 7, NULL); LineTo(hdc, br.right + 5, 25);
                    }
                }
                /* Right sunken white pane border */
                int rx = 5 + app->splitter_x + SPLITTER_W;
                int ry = TOOLBAR_H + 5;
                int rh = rc.bottom - ry - STATUS_H - 5;
                RECT rr = { rx, ry, rc.right - 5, ry + rh };
                FillRect(hdc, &rr, app->br_white);
                SelectObject(hdc, app->pen_sunken);
                HBRUSH ob = (HBRUSH)SelectObject(hdc, GetStockObject(NULL_BRUSH));
                Rectangle(hdc, rr.left, rr.top, rr.right, rr.bottom);
                SelectObject(hdc, ob);
                SelectObject(hdc, op);
                wdi_pages_paint_header(app, hdc, rr);

                /* Bottom status bar */
                RECT st = { 0, rc.bottom - STATUS_H, rc.right, rc.bottom };
                FillRect(hdc, &st, app->br_canvas);
                SelectObject(hdc, app->pen_border);
                MoveToEx(hdc, 0, st.top, NULL); LineTo(hdc, rc.right, st.top);
                int elev = wdi_is_process_elevated();
                DrawIconEx(hdc, 8, st.top + 5, app->icons.h16[elev ? WDI_ICO_ADMIN : WDI_ICO_USER], 16, 16, 0, NULL, DI_NORMAL);
                SetBkMode(hdc, TRANSPARENT);
                SetTextColor(hdc, elev ? RGB(0x00, 0x5A, 0x9E) : RGB(0x4A, 0x4A, 0x4A));
                HFONT of = (HFONT)SelectObject(hdc, app->font_bold);
                RECT pr = { 28, st.top, 118, st.bottom };
                DrawTextW(hdc, elev ? wdi_ui_t(app, L"管理员模式", L"Administrator") : wdi_ui_t(app, L"标准用户", L"StandardUser"),
                          -1, &pr, DT_LEFT | DT_VCENTER | DT_SINGLELINE);
                SelectObject(hdc, app->font_small);
                SetTextColor(hdc, RGB(0x22, 0x22, 0x22));
                int mid_right = rc.right - 260;
                if (mid_right < 300) mid_right = rc.right - 10;
                RECT mr = { 242, st.top, mid_right, st.bottom };
                DrawTextW(hdc, app->status_text, -1, &mr, DT_LEFT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
                if (rc.right >= 640) {
                    SetTextColor(hdc, RGB(0x60, 0x60, 0x60));
                    RECT pathr = { mid_right + 8, st.top, rc.right - 8, st.bottom };
                    DrawTextW(hdc, app->settings.portable_root, -1, &pathr, DT_RIGHT | DT_VCENTER | DT_SINGLELINE | DT_END_ELLIPSIS);
                }
                SelectObject(hdc, of);
            }
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_LBUTTONDOWN: {
            if (!app) break;
            int x = GET_X_LPARAM(lp), y = GET_Y_LPARAM(lp);
            int sx = 5 + app->splitter_x;
            if (x >= sx - 2 && x <= sx + SPLITTER_W + 2 && y >= TOOLBAR_H) {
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
                app->splitter_x = x - 5;
                wdi_ui_layout(app);
                InvalidateRect(hwnd, NULL, TRUE);
                return 0;
            }
            int sx = 5 + app->splitter_x;
            if (x >= sx - 2 && x <= sx + SPLITTER_W + 2 && y >= TOOLBAR_H)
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
            if (nm->idFrom == IDC_NAV_TREE && nm->code == TVN_SELCHANGEDW) {
                NMTREEVIEWW *nt = (NMTREEVIEWW *)lp;
                int pg = (int)nt->itemNew.lParam;
                if (pg >= 0 && pg < PAGE_COUNT && pg != app->current_page) {
                    app->search_text[0] = L'\0';
                    SetWindowTextW(app->hwnd_search, L"");
                    wdi_ui_switch_page(app, pg);
                }
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == LVN_ITEMCHANGED) {
                NMLISTVIEW *lv = (NMLISTVIEW *)lp;
                if (lv->uNewState & LVIS_SELECTED) wdi_pages_on_list_select(app, app->hwnd_list1, lv->iItem);
            } else if (nm->idFrom == IDC_LIST_PRIMARY && nm->code == NM_DBLCLK) {
                NMITEMACTIVATE *ia = (NMITEMACTIVATE *)lp;
                wdi_pages_on_list_dblclick(app, app->hwnd_list1, ia->iItem);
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
            if (id == IDM_SCAN_TARGETED || id == IDC_TB_TARGETED_SCAN) { wdi_ui_switch_page(app, PAGE_DIAGNOSTICS); return 0; }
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
            if (id == IDM_TOOLS_PREFS) { wdi_ui_switch_page(app, PAGE_SETTINGS); return 0; }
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
                wchar_t sm[256];
                _snwprintf(sm, 256, app->settings.ui_lang_en
                    ? L"Scan complete (%lu ms) · Saved: %s"
                    : L"扫描完成 (%lu ms) · 原始报告已保存: %s",
                    (unsigned long)app->snap.total_duration_ms, app->snap.last_report_path);
                wdi_ui_set_status(app, sm, 100);
            } else {
                wdi_ui_set_status(app, wdi_ui_t(app, L"扫描已取消", L"Scan canceled"), 0);
            }
            return 0;
        }
        case WM_DESTROY:
            if (app) {
                if (app->is_scanning) {
                    InterlockedExchange(&app->cancel_flag, 1);
                    if (app->scan_thread) { WaitForSingleObject(app->scan_thread, 5000); CloseHandle(app->scan_thread); }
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

int wdi_ui_run(HINSTANCE hinst, int nCmdShow, const wchar_t *exe_dir, const wchar_t *override_root) {
    CoInitializeEx(NULL, COINIT_APARTMENTTHREADED);
    INITCOMMONCONTROLSEX icc; icc.dwSize = sizeof(icc);
    icc.dwICC = ICC_TREEVIEW_CLASSES | ICC_LISTVIEW_CLASSES | ICC_PROGRESS_CLASS | ICC_BAR_CLASSES;
    InitCommonControlsEx(&icc);

    WdiApp *app = (WdiApp *)calloc(1, sizeof(WdiApp));
    app->hinst = hinst;
    app->splitter_x = 228;
    wdi_wcopy(app->exe_dir, MAX_PATH, exe_dir);
    wdi_settings_load(&app->settings, exe_dir);
    if (override_root && override_root[0]) wdi_wcopy(app->settings.portable_root, MAX_PATH, override_root);
    wdi_snapshot_init(&app->snap, app->settings.portable_root);

    WNDCLASSEXW wc; memset(&wc, 0, sizeof(wc));
    wc.cbSize = sizeof(wc);
    wc.lpfnWndProc = MainWndProc;
    wc.hInstance = hinst;
    wc.hIcon = LoadIconW(hinst, MAKEINTRESOURCEW(IDI_APP_ICON));
    wc.hIconSm = (HICON)LoadImageW(hinst, MAKEINTRESOURCEW(IDI_APP_ICON), IMAGE_ICON, 16, 16, LR_DEFAULTCOLOR);
    wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
    wc.hbrBackground = (HBRUSH)(COLOR_BTNFACE + 1);
    wc.lpszClassName = L"WinDeviceInspectorLegacyMain";
    RegisterClassExW(&wc);

    HWND hw = CreateWindowExW(0, wc.lpszClassName,
        L"WinDevice-Inspector 兼容版 · 离线便携只读设备诊断工具 (XP SP3 - Win11)",
        WS_OVERLAPPEDWINDOW | WS_CLIPCHILDREN,
        CW_USEDEFAULT, CW_USEDEFAULT, 1180, 740,
        NULL, NULL, hinst, app);
    if (!hw) { free(app); CoUninitialize(); return 1; }
    ShowWindow(hw, nCmdShow);
    UpdateWindow(hw);

    MSG msg;
    while (GetMessageW(&msg, NULL, 0, 0) > 0) {
        TranslateMessage(&msg);
        DispatchMessageW(&msg);
    }
    free(app);
    CoUninitialize();
    return 0;
}
