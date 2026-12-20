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
        ? L"WinDevice-Inspector Legacy (v1.2.0-legacy-rc3)\r\n"
          L"Native Win32 C11 · PE32 i686 · Windows XP SP3 / Vista / Win7 / Win10 / Win11\r\n"
          L"Zero .NET / Zero external runtime dependency.\r\n\r\n"
          L"- Read-Only System Collection: Never modifies Windows system settings;\r\n"
          L"  writes only its own reports, shareable copies, and settings INI per user action.\r\n"
          L"- Offline Portable First: Never uploads telemetry or device data.\r\n"
          L"- Honest 8-State Model: Success / Partial / PermissionDenied / Unsupported /\r\n"
          L"  Unavailable / Failed / NotFound / NotRun.\r\n"
          L"- Privacy Isolation: Raw TXT reports remain unmodified;\r\n"
          L"  IPv6 auto-redaction remains permanently locked OFF (TASK-0003-AUDIT-R7)."
        : L"WinDevice-Inspector 兼容版 (v1.2.0-legacy-rc3)\r\n"
          L"纯原生 Win32 C11 · PE32 i686 · 支持 Windows XP SP3 / Vista / Win7 / Win10 / Win11\r\n"
          L"零 .NET 运行库依赖，单文件便携直接运行。\r\n\r\n"
          L"• 系统采集只读：不修改 Windows 系统设置；\r\n"
          L"  软件仅会根据用户操作写入自身报告、分享副本和便携配置文件。\r\n"
          L"• 离线便携优先：支持任意目录或 U 盘运行，绝不联网上传数据。\r\n"
          L"• 八态诚实汇报：严格区分 Success / Partial / PermissionDenied / Unsupported /\r\n"
          L"  Unavailable / Failed / NotFound / NotRun。\r\n"
          L"• 隐私隔离保护：原始 TXT 永不被覆盖；\r\n"
          L"  IPv6 自动脱敏严格锁定关闭（遵循 TASK-0003-AUDIT-R7 安全门禁）。";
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
