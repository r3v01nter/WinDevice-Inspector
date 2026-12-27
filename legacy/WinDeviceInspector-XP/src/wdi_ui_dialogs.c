#include "wdi_ui.h"
#include "wdi_report.h"
#include <commdlg.h>
#include <shlobj.h>
#include <stdio.h>
#include <stdlib.h>

typedef struct {
    const wchar_t *content;
    HFONT font_mono;
    HWND hwnd_edit;
    HWND hwnd_copy;
    HWND hwnd_close;
} TextDlgData;

static LRESULT CALLBACK TextDlgProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    TextDlgData *d = (TextDlgData *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    switch (msg) {
        case WM_CREATE: {
            CREATESTRUCTW *cs = (CREATESTRUCTW *)lp;
            d = (TextDlgData *)cs->lpCreateParams;
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, (LONG_PTR)d);
            d->hwnd_edit = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", d->content ? d->content : L"",
                                           WS_CHILD | WS_VISIBLE | WS_VSCROLL | WS_HSCROLL |
                                           ES_MULTILINE | ES_READONLY | ES_AUTOVSCROLL | ES_AUTOHSCROLL,
                                           10, 10, 680, 400, hwnd, (HMENU)101, cs->hInstance, NULL);
            if (d->font_mono) SendMessageW(d->hwnd_edit, WM_SETFONT, (WPARAM)d->font_mono, TRUE);
            d->hwnd_copy = CreateWindowExW(0, L"BUTTON", L"Copy All", WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON,
                                           10, 420, 100, 26, hwnd, (HMENU)102, cs->hInstance, NULL);
            d->hwnd_close = CreateWindowExW(0, L"BUTTON", L"Close", WS_CHILD | WS_VISIBLE | BS_DEFPUSHBUTTON,
                                            590, 420, 100, 26, hwnd, (HMENU)103, cs->hInstance, NULL);
            if (d->font_mono) {
                SendMessageW(d->hwnd_copy, WM_SETFONT, (WPARAM)GetStockObject(DEFAULT_GUI_FONT), TRUE);
                SendMessageW(d->hwnd_close, WM_SETFONT, (WPARAM)GetStockObject(DEFAULT_GUI_FONT), TRUE);
            }
            return 0;
        }
        case WM_SIZE: {
            int w = LOWORD(lp), h = HIWORD(lp);
            if (d && d->hwnd_edit) {
                MoveWindow(d->hwnd_edit, 8, 8, w - 16, h - 50, TRUE);
                MoveWindow(d->hwnd_copy, 8, h - 34, 100, 26, TRUE);
                MoveWindow(d->hwnd_close, w - 108, h - 34, 100, 26, TRUE);
            }
            return 0;
        }
        case WM_COMMAND:
            if (LOWORD(wp) == 102 && d && d->content) wdi_ui_copy_clipboard(hwnd, d->content);
            else if (LOWORD(wp) == 103 || LOWORD(wp) == IDCANCEL) DestroyWindow(hwnd);
            return 0;
        case WM_CLOSE:
            DestroyWindow(hwnd);
            return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

void wdi_dlg_text_viewer(WdiApp *app, const wchar_t *title, const wchar_t *content) {
    static int reg = 0;
    if (!reg) {
        WNDCLASSW wc; memset(&wc, 0, sizeof(wc));
        wc.lpfnWndProc = TextDlgProc;
        wc.hInstance = app->hinst;
        wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
        wc.hbrBackground = (HBRUSH)(COLOR_BTNFACE + 1);
        wc.lpszClassName = L"WdiLegacyTextDlg";
        RegisterClassW(&wc);
        reg = 1;
    }
    TextDlgData *d = (TextDlgData *)calloc(1, sizeof(TextDlgData));
    d->content = content;
    d->font_mono = app->font_mono;
    HWND hw = CreateWindowExW(WS_EX_DLGMODALFRAME, L"WdiLegacyTextDlg", title,
                              WS_OVERLAPPEDWINDOW | WS_VISIBLE,
                              CW_USEDEFAULT, CW_USEDEFAULT, 760, 520,
                              app->hwnd_main, NULL, app->hinst, d);
    if (!hw) { free(d); return; }
    EnableWindow(app->hwnd_main, FALSE);
    MSG msg;
    while (IsWindow(hw) && GetMessageW(&msg, NULL, 0, 0)) {
        if (!IsDialogMessageW(hw, &msg)) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }
    EnableWindow(app->hwnd_main, TRUE);
    SetForegroundWindow(app->hwnd_main);
    free(d);
}

void wdi_dlg_about(WdiApp *app) {
    const wchar_t *msg = app->settings.ui_lang_en
        ? L"WinDevice-Inspector Legacy (v" WDI_LEGACY_VERSION L")\r\n"
          L"Native Win32 C11 · PE32 i686 · Windows XP SP3 / Vista / Win7 / Win10 / Win11\r\n"
          L"Zero .NET / Zero external runtime dependency.\r\n\r\n"
          L"- Read-Only System Collection: Never modifies Windows system settings;\r\n"
          L"  writes only its own reports, shareable copies, and settings INI per user action.\r\n"
          L"- Offline Portable First: Never uploads telemetry or device data.\r\n"
          L"- Honest 8-State Model: Success / Partial / PermissionDenied / Unsupported /\r\n"
          L"  Unavailable / Failed / NotFound / NotRun.\r\n"
          L"- Privacy Isolation: Raw TXT reports remain unmodified;\r\n"
          L"  IPv6 addresses are currently not auto-redacted; review manually before sharing."
        : L"WinDevice-Inspector 兼容版 (v" WDI_LEGACY_VERSION L")\r\n"
          L"纯原生 Win32 C11 · PE32 i686 · 支持 Windows XP SP3 / Vista / Win7 / Win10 / Win11\r\n"
          L"零 .NET 运行库依赖，单文件便携直接运行。\r\n\r\n"
          L"• 系统采集只读：不修改 Windows 系统设置；\r\n"
          L"  软件仅会根据用户操作写入自身报告、分享副本和便携配置文件。\r\n"
          L"• 离线便携优先：支持任意目录或 U 盘运行，绝不联网上传数据。\r\n"
          L"• 八态诚实汇报：严格区分 Success / Partial / PermissionDenied / Unsupported /\r\n"
          L"  Unavailable / Failed / NotFound / NotRun。\r\n"
          L"• 隐私隔离保护：原始 TXT 永不被覆盖；\r\n"
          L"  当前版本暂不自动脱敏 IPv6 地址，分享前请人工复核。";
    MessageBoxW(app->hwnd_main, msg, wdi_ui_t(app, L"关于 WinDevice-Inspector 兼容版", L"About WinDevice-Inspector Legacy"),
                MB_OK | MB_ICONINFORMATION);
}

int wdi_dlg_browse_folder(HWND owner, const wchar_t *title, wchar_t out_dir[MAX_PATH]) {
    BROWSEINFOW bi; memset(&bi, 0, sizeof(bi));
    bi.hwndOwner = owner;
    bi.lpszTitle = title;
    bi.ulFlags = BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE;
    PIDLIST_ABSOLUTE pidl = SHBrowseForFolderW(&bi);
    if (!pidl) return 0;
    BOOL ok = SHGetPathFromIDListW(pidl, out_dir);
    CoTaskMemFree(pidl);
    return ok ? 1 : 0;
}

static int pick_txt_file(HWND owner, const wchar_t *init_dir, const wchar_t *title, wchar_t out_path[MAX_PATH]) {
    out_path[0] = L'\0';
    OPENFILENAMEW ofn; memset(&ofn, 0, sizeof(ofn));
    ofn.lStructSize = sizeof(ofn);
    ofn.hwndOwner = owner;
    ofn.lpstrFilter = L"Text Reports (*.txt)\0*.txt\0All Files (*.*)\0*.*\0";
    ofn.lpstrFile = out_path;
    ofn.nMaxFile = MAX_PATH;
    ofn.lpstrInitialDir = init_dir;
    ofn.lpstrTitle = title;
    ofn.Flags = OFN_FILEMUSTEXIST | OFN_PATHMUSTEXIST | OFN_HIDEREADONLY;
    return GetOpenFileNameW(&ofn) ? 1 : 0;
}

void wdi_dlg_compare_reports(WdiApp *app) {
    wchar_t rep_dir[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", app->settings.portable_root);
    wchar_t pa[MAX_PATH], pb[MAX_PATH];
    if (!pick_txt_file(app->hwnd_main, rep_dir, wdi_ui_t(app, L"选择第 1 份报告 (旧)", L"Select Report A (Base)"), pa)) return;
    if (!pick_txt_file(app->hwnd_main, rep_dir, wdi_ui_t(app, L"选择第 2 份报告 (新)", L"Select Report B (Compare)"), pb)) return;

    WdiStrBuf diff; wdi_sb_init(&diff);
    wchar_t err[256] = L"";
    int ok = 0;
    if (wdi_path_is_inside_root(app->settings.portable_root, pa) &&
        wdi_path_is_inside_root(app->settings.portable_root, pb)) {
        ok = wdi_diff_files_in_root(app->settings.portable_root, pa, pb, &diff, err);
    } else {
        /* External user-chosen files: still refuse ReparsePoint directly, read-only */
        wchar_t *ta = NULL, *tb = NULL; size_t la = 0, lb = 0; DWORD ea = 0, eb = 0;
        if (!wdi_read_text_file_auto(pa, &ta, &la, &ea))
            wdi_format_win32_error(ea, app->settings.ui_lang_en, err, 256);
        else if (!wdi_read_text_file_auto(pb, &tb, &lb, &eb)) {
            free(ta);
            wdi_format_win32_error(eb, app->settings.ui_lang_en, err, 256);
        } else {
            int add = 0, rem = 0, unc = 0;
            wdi_diff_texts(ta, tb, &diff, &add, &rem, &unc);
            wchar_t hdr[256];
            _snwprintf(hdr, 256, L"Diff Summary: +%d added, -%d removed, %d unchanged\r\n--------------------------------------------------------------------------------\r\n", add, rem, unc);
            WdiStrBuf full; wdi_sb_init(&full);
            wdi_sb_append(&full, hdr);
            wdi_sb_append(&full, wdi_sb_cstr(&diff));
            wdi_sb_free(&diff); diff = full;
            free(ta); free(tb);
            ok = 1;
        }
    }
    if (!ok) {
        MessageBoxW(app->hwnd_main, err[0] ? err : L"Diff failed", L"Diff Error", MB_OK | MB_ICONWARNING);
    } else {
        wdi_dlg_text_viewer(app, wdi_ui_t(app, L"报告对比结果 (顺序与重复敏感 LCS Diff)", L"Report Diff (Order- & Multiplicity-Aware LCS)"),
                            wdi_sb_cstr(&diff));
    }
    wdi_sb_free(&diff);
}

void wdi_dlg_import_report(WdiApp *app) {
    wchar_t rep_dir[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", app->settings.portable_root);
    wchar_t path[MAX_PATH];
    if (!pick_txt_file(app->hwnd_main, rep_dir, wdi_ui_t(app, L"导入/读取诊断报告 (.txt)", L"Import / Read Diagnostic Report (.txt)"), path)) return;

    wchar_t *txt = NULL; size_t len = 0; DWORD err = 0;
    if (!wdi_read_text_file_auto(path, &txt, &len, &err) || !txt) {
        wchar_t msg[256];
        wdi_format_win32_error(err, app->settings.ui_lang_en, msg, 256);
        MessageBoxW(app->hwnd_main, msg, wdi_ui_t(app, L"导入报告失败", L"Import Error"), MB_OK | MB_ICONWARNING);
        return;
    }
    if (app->snap.imported_text) free(app->snap.imported_text);
    app->snap.imported_text = txt;
    app->snap.is_imported_report = 1;
    wdi_wcopy(app->snap.last_report_path, MAX_PATH, path);
    wdi_sha256_hex_file(path, app->snap.last_report_sha256);
    app->has_snap = 1;
    wdi_ui_update_badge(app);
    wdi_ui_switch_page(app, PAGE_REPORTS);
    wdi_ui_set_status(app, wdi_ui_t(app, L"已导入外部 TXT 报告（只读查看）", L"Imported TXT report (read-only view)"), 100);
}

/* ---------------- Cross-Page Global Search Dialog (Ctrl+K) ---------------- */
typedef struct {
    WdiApp *app;
    HWND hwnd_edit;
    HWND hwnd_list;
    HWND hwnd_jump;
    HWND hwnd_close;
    WdiSearchHit hits[128];
    size_t hit_count;
    int jump_page;
    int jump_idx;
    wchar_t query[128];
} SearchDlgData;

static void search_dlg_refresh(SearchDlgData *d) {
    GetWindowTextW(d->hwnd_edit, d->query, 128);
    wdi_wtrim(d->query);
    ListView_DeleteAllItems(d->hwnd_list);
    d->hit_count = wdi_global_search(&d->app->snap, d->query, d->app->settings.ui_lang_en, d->hits, 128);
    for (size_t i = 0; i < d->hit_count; i++) {
        LVITEMW it; memset(&it, 0, sizeof(it));
        it.mask = LVIF_TEXT;
        it.iItem = (int)i;
        it.pszText = d->hits[i].module;
        int r = (int)SendMessageW(d->hwnd_list, LVM_INSERTITEMW, 0, (LPARAM)&it);
        LVITEMW s1; memset(&s1, 0, sizeof(s1)); s1.iSubItem = 1; s1.pszText = d->hits[i].title;
        SendMessageW(d->hwnd_list, LVM_SETITEMTEXTW, (WPARAM)r, (LPARAM)&s1);
        LVITEMW s2; memset(&s2, 0, sizeof(s2)); s2.iSubItem = 2; s2.pszText = d->hits[i].snippet;
        SendMessageW(d->hwnd_list, LVM_SETITEMTEXTW, (WPARAM)r, (LPARAM)&s2);
    }
    if (d->hit_count > 0) {
        ListView_SetItemState(d->hwnd_list, 0, LVIS_SELECTED | LVIS_FOCUSED, LVIS_SELECTED | LVIS_FOCUSED);
    }
    EnableWindow(d->hwnd_jump, d->hit_count > 0);
}

static LRESULT CALLBACK GlobalSearchDlgProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
    SearchDlgData *d = (SearchDlgData *)GetWindowLongPtrW(hwnd, GWLP_USERDATA);
    switch (msg) {
        case WM_CREATE: {
            CREATESTRUCTW *cs = (CREATESTRUCTW *)lp;
            d = (SearchDlgData *)cs->lpCreateParams;
            SetWindowLongPtrW(hwnd, GWLP_USERDATA, (LONG_PTR)d);
            int is_en = d->app->settings.ui_lang_en;
            d->hwnd_edit = CreateWindowExW(WS_EX_CLIENTEDGE, L"EDIT", L"",
                                           WS_CHILD | WS_VISIBLE | ES_AUTOHSCROLL | WS_TABSTOP,
                                           10, 10, 620, 26, hwnd, (HMENU)301, cs->hInstance, NULL);
            SendMessageW(d->hwnd_edit, WM_SETFONT, (WPARAM)d->app->font_ui, TRUE);
            SendMessageW(d->hwnd_edit, 0x1501 /* EM_SETCUEBANNER */, FALSE,
                         (LPARAM)(is_en ? L"Search CPU, GPU, disk, monitor, audio, network, PnP, runtime, event..."
                                        : L"\x641C\x7D22 CPU / GPU / \x78C1\x76D8 / \x663E\x793A\x5668 / \x97F3\x9891 / \x7F51\x7EDC / PnP / \x8FD0\x884C\x5E93 / \x4E8B\x4EF6..."));
            d->hwnd_list = CreateWindowExW(WS_EX_CLIENTEDGE, WC_LISTVIEWW, L"",
                                           WS_CHILD | WS_VISIBLE | LVS_REPORT | LVS_SINGLESEL | LVS_SHOWSELALWAYS | WS_TABSTOP,
                                           10, 44, 620, 290, hwnd, (HMENU)302, cs->hInstance, NULL);
            SendMessageW(d->hwnd_list, WM_SETFONT, (WPARAM)d->app->font_ui, TRUE);
            ListView_SetExtendedListViewStyle(d->hwnd_list, LVS_EX_FULLROWSELECT | LVS_EX_DOUBLEBUFFER);
            LVCOLUMNW col; memset(&col, 0, sizeof(col)); col.mask = LVCF_TEXT | LVCF_WIDTH;
            col.cx = 110; col.pszText = is_en ? L"Module" : L"\x6A21\x5757";
            SendMessageW(d->hwnd_list, LVM_INSERTCOLUMNW, 0, (LPARAM)&col);
            col.cx = 230; col.pszText = is_en ? L"Item" : L"\x547D\x4E2D\x9879";
            SendMessageW(d->hwnd_list, LVM_INSERTCOLUMNW, 1, (LPARAM)&col);
            col.cx = 260; col.pszText = is_en ? L"Detail" : L"\x6458\x8981";
            SendMessageW(d->hwnd_list, LVM_INSERTCOLUMNW, 2, (LPARAM)&col);

            d->hwnd_jump = CreateWindowExW(0, L"BUTTON", is_en ? L"Jump" : L"\x8DF3\x8F6C\x5B9A\x4F4D",
                                           WS_CHILD | WS_VISIBLE | BS_DEFPUSHBUTTON | WS_TABSTOP,
                                           420, 342, 100, 28, hwnd, (HMENU)IDOK, cs->hInstance, NULL);
            d->hwnd_close = CreateWindowExW(0, L"BUTTON", is_en ? L"Close" : L"\x5173\x95ED",
                                            WS_CHILD | WS_VISIBLE | BS_PUSHBUTTON | WS_TABSTOP,
                                            530, 342, 100, 28, hwnd, (HMENU)IDCANCEL, cs->hInstance, NULL);
            SendMessageW(d->hwnd_jump, WM_SETFONT, (WPARAM)d->app->font_ui, TRUE);
            SendMessageW(d->hwnd_close, WM_SETFONT, (WPARAM)d->app->font_ui, TRUE);
            EnableWindow(d->hwnd_jump, FALSE);
            SetFocus(d->hwnd_edit);
            return 0;
        }
        case WM_SIZE: {
            int w = LOWORD(lp), h = HIWORD(lp);
            if (d && d->hwnd_edit) {
                MoveWindow(d->hwnd_edit, 10, 10, w - 20, 26, TRUE);
                MoveWindow(d->hwnd_list, 10, 44, w - 20, h - 90, TRUE);
                MoveWindow(d->hwnd_jump, w - 220, h - 38, 100, 28, TRUE);
                MoveWindow(d->hwnd_close, w - 110, h - 38, 100, 28, TRUE);
            }
            return 0;
        }
        case WM_COMMAND:
            if (!d) break;
            if (LOWORD(wp) == 301 && HIWORD(wp) == EN_CHANGE) {
                search_dlg_refresh(d);
            } else if (LOWORD(wp) == IDOK) {
                int sel = ListView_GetNextItem(d->hwnd_list, -1, LVNI_SELECTED);
                if (sel >= 0 && (size_t)sel < d->hit_count) {
                    d->jump_page = d->hits[sel].page_id;
                    d->jump_idx = d->hits[sel].item_index;
                    DestroyWindow(hwnd);
                }
            } else if (LOWORD(wp) == IDCANCEL) {
                DestroyWindow(hwnd);
            }
            return 0;
        case WM_NOTIFY: {
            NMHDR *nm = (NMHDR *)lp;
            if (d && nm->idFrom == 302 && nm->code == NM_DBLCLK) {
                int sel = ListView_GetNextItem(d->hwnd_list, -1, LVNI_SELECTED);
                if (sel >= 0 && (size_t)sel < d->hit_count) {
                    d->jump_page = d->hits[sel].page_id;
                    d->jump_idx = d->hits[sel].item_index;
                    DestroyWindow(hwnd);
                }
            }
            break;
        }
        case WM_CLOSE:
            DestroyWindow(hwnd);
            return 0;
    }
    return DefWindowProcW(hwnd, msg, wp, lp);
}

void wdi_dlg_global_search(WdiApp *app) {
    if (!app) return;
    static int reg = 0;
    if (!reg) {
        WNDCLASSW wc; memset(&wc, 0, sizeof(wc));
        wc.lpfnWndProc = GlobalSearchDlgProc;
        wc.hInstance = app->hinst;
        wc.hCursor = LoadCursorW(NULL, IDC_ARROW);
        wc.hbrBackground = (HBRUSH)(COLOR_BTNFACE + 1);
        wc.lpszClassName = L"WdiGlobalSearchDlg";
        RegisterClassW(&wc);
        reg = 1;
    }
    SearchDlgData *d = (SearchDlgData *)calloc(1, sizeof(SearchDlgData));
    if (!d) return;
    d->app = app;
    d->jump_page = -1;
    d->jump_idx = -1;
    HWND hw = CreateWindowExW(WS_EX_DLGMODALFRAME, L"WdiGlobalSearchDlg",
                              wdi_ui_t(app, L"全局设备搜索 (Ctrl+K)", L"Global Device Search (Ctrl+K)"),
                              WS_OVERLAPPEDWINDOW | WS_VISIBLE,
                              CW_USEDEFAULT, CW_USEDEFAULT, 660, 420,
                              app->hwnd_main, NULL, app->hinst, d);
    if (!hw) { free(d); return; }
    EnableWindow(app->hwnd_main, FALSE);
    MSG msg;
    while (IsWindow(hw) && GetMessageW(&msg, NULL, 0, 0)) {
        if (!IsDialogMessageW(hw, &msg)) {
            TranslateMessage(&msg);
            DispatchMessageW(&msg);
        }
    }
    EnableWindow(app->hwnd_main, TRUE);
    SetForegroundWindow(app->hwnd_main);
    int jp = d->jump_page, ji = d->jump_idx;
    wchar_t q[128]; wdi_wcopy(q, 128, d->query);
    free(d);
    if (jp >= 0) wdi_ui_jump_to_result(app, jp, ji, q);
}
