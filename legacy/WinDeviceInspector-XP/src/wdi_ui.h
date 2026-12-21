#ifndef WDI_UI_H
#define WDI_UI_H

#include <windows.h>
#include <commctrl.h>
#include "wdi_model.h"
#include "wdi_icons.h"
#include "resource.h"

#define WDI_MAX_CARDS 48

/* Classic Light AIDA64 / Windows Device Manager Palette (immune to dark/HC host mismatches) */
#define WDI_CLR_CANVAS      RGB(0xF0, 0xF0, 0xF0)
#define WDI_CLR_SURFACE     RGB(0xFF, 0xFF, 0xFF)
#define WDI_CLR_SUBTLE      RGB(0xF5, 0xF6, 0xF7)
#define WDI_CLR_BTN_BG      RGB(0xE6, 0xE6, 0xE6)
#define WDI_CLR_BTN_BORDER  RGB(0xAD, 0xAD, 0xAD)
#define WDI_CLR_HOVER_BG    RGB(0xE5, 0xF1, 0xFB)
#define WDI_CLR_PRESS_BG    RGB(0xCC, 0xE4, 0xF7)
#define WDI_CLR_SEL_BG      RGB(0xCC, 0xE8, 0xFF)
#define WDI_CLR_ACCENT      RGB(0x00, 0x78, 0xD7)
#define WDI_CLR_ACCENT_DK   RGB(0x00, 0x54, 0x99)
#define WDI_CLR_BORDER      RGB(0xC8, 0xC8, 0xC8)
#define WDI_CLR_SUNKEN      RGB(0x82, 0x87, 0x90)
#define WDI_CLR_TEXT        RGB(0x11, 0x11, 0x11)
#define WDI_CLR_TEXT_MUTED  RGB(0x50, 0x50, 0x50)
#define WDI_CLR_TEXT_DIS    RGB(0x8A, 0x8A, 0x8A)
#define WDI_CLR_HDR_BG      RGB(0xF3, 0xF3, 0xF3)

typedef struct {
    HWND hwnd;
    int page_id;
    int index;
    int is_selected;
    int has_dot;
    COLORREF dot_color;
    wchar_t line1[128];
    wchar_t line2[128];
} WdiCardItem;

typedef struct WdiApp {
    HINSTANCE hinst;
    HWND hwnd_main;
    HWND hwnd_tree;
    HWND hwnd_list1;
    HWND hwnd_list2;
    HWND hwnd_search;
    HWND hwnd_btn_clear;
    HWND hwnd_detail;
    HWND hwnd_detail_wrap;
    HWND hwnd_chk_opt1;
    HWND hwnd_chk_opt2;
    HWND hwnd_btn_act[6];
    HWND hwnd_progress;
    HWND hwnd_tb_btn[7];
    HWND hwnd_tb_badge;
    HWND hwnd_tb_lang;
    HWND hwnd_ch_chk[WDI_CHAPTER_COUNT];

    /* Settings scrollable container & controls */
    HWND hwnd_set_panel;
    int  set_scroll_y;
    int  set_content_h;
    HWND hwnd_set_uicombo, hwnd_set_repcombo, hwnd_set_autoelev;
    HWND hwnd_set_red[7]; /* 6 editable + 1 locked IPv6 */
    HWND hwnd_set_btn_unred, hwnd_set_btn_restred;
    HWND hwnd_set_edit_root, hwnd_set_btn_browse, hwnd_set_btn_reset, hwnd_set_btn_save, hwnd_set_btn_elev;
    HWND hwnd_set_lbl_path, hwnd_set_lbl_rep, hwnd_set_lbl_ini;

    /* Dynamic DPI & text-metric layout dimensions */
    int dpi;
    int font_h;
    int tb_h;
    int st_h;
    int hdr_h;
    int btn_h;
    int row_h;
    int card_h;
    int splitter_w;
    int initial_page;
    int hover_ctl_id;
    int report_wrap;
    int suppress_notify;
    int light_theme_ok;

    /* Dynamic clickable cards for Storage / Display / Audio / Memory / Network */
    WdiCardItem cards[WDI_MAX_CARDS];
    int card_count;

    HFONT font_ui;
    HFONT font_bold;
    HFONT font_small;
    HFONT font_mono;
    HBRUSH br_canvas;
    HBRUSH br_white;
    HBRUSH br_subtle;
    HPEN pen_border;
    HPEN pen_sunken;
    HPEN pen_accent;

    WdiIconSet icons;
    WdiSettings settings;
    WdiSnapshot snap;
    int has_snap;
    WdiHistoryEntry *history;
    size_t history_count;

    /* UI State */
    int current_page;
    int splitter_x;
    int dragging_splitter;
    int hover_tb_id;
    int smart_hex_mode;
    int net_show_virtual;
    int net_hide_timewait;
    int audio_show_inactive;
    int selected_disk;
    int selected_display;
    int selected_adapter;
    int selected_audio;
    int selected_dimm;
    wchar_t search_text[128];
    wchar_t status_text[256];
    wchar_t badge_text[256];
    wchar_t exe_dir[MAX_PATH];
    int progress_pct;
    int is_scanning;
    volatile LONG cancel_flag;
    HANDLE scan_thread;
    uint32_t pending_chapter_mask;
    wchar_t pending_mode_name[32];
} WdiApp;

/* Localization helper */
static inline const wchar_t *wdi_ui_t(const WdiApp *app, const wchar_t *zh, const wchar_t *en) {
    return app->settings.ui_lang_en ? en : zh;
}

/* DPI scaling & text width measurement helpers */
static inline int wdi_s(const WdiApp *app, int px96) {
    int d = (app && app->dpi > 0) ? app->dpi : 96;
    return MulDiv(px96, d, 96);
}
int  wdi_measure_btn_w(WdiApp *app, HWND hwnd_btn, int bold, int min_px96);
void wdi_ui_autofit_last_col(HWND lv);
void wdi_ui_expand_long_path(const wchar_t *in, wchar_t out[MAX_PATH]);
void wdi_ui_set_detail_text(WdiApp *app, const wchar_t *text);
void wdi_ui_sync_detail_scroll(WdiApp *app);
void wdi_ui_update_settings_scroll(WdiApp *app);

/* Main window & lifecycle (wdi_ui.c) */
int  wdi_ui_run(HINSTANCE hinst, int nCmdShow, const wchar_t *exe_dir, const wchar_t *override_root, int initial_page);
void wdi_ui_rebuild_menu(WdiApp *app);
void wdi_ui_rebuild_tree(WdiApp *app);
void wdi_ui_update_toolbar_texts(WdiApp *app);
void wdi_ui_update_badge(WdiApp *app);
void wdi_ui_set_status(WdiApp *app, const wchar_t *msg, int pct);
void wdi_ui_layout(WdiApp *app);
void wdi_ui_switch_page(WdiApp *app, int page_id);
void wdi_ui_jump_to_result(WdiApp *app, int page_id, int item_index, const wchar_t *filter_text);
void wdi_ui_start_scan(WdiApp *app, uint32_t mask, const wchar_t *mode_name);
void wdi_ui_copy_clipboard(HWND hwnd, const wchar_t *text);
void wdi_ui_refresh_history(WdiApp *app, int notify);

/* Page builder & refreshers (wdi_ui_pages.c) */
void wdi_pages_hide_all(WdiApp *app);
void wdi_pages_clear_cards(WdiApp *app);
void wdi_pages_show_current(WdiApp *app);
void wdi_pages_layout_current(WdiApp *app, int rx, int ry, int rw, int rh);
int  wdi_pages_layout_settings_panel(WdiApp *app, int width, int scroll_y);
void wdi_pages_paint_settings(WdiApp *app, HDC hdc, int width, int scroll_y);
void wdi_pages_on_command(WdiApp *app, WORD id, WORD code, HWND ctrl);
void wdi_pages_on_list_select(WdiApp *app, HWND hwnd_list, int row);
void wdi_pages_on_list_dblclick(WdiApp *app, HWND hwnd_list, int row);
void wdi_pages_draw_card(WdiApp *app, const DRAWITEMSTRUCT *dis);
void wdi_pages_paint_card(WdiApp *app, int slot, HDC hdc, RECT rc);
void wdi_pages_paint_header(WdiApp *app, HDC hdc, RECT rc_right);

/* Dialogs (wdi_ui_dialogs.c) */
void wdi_dlg_about(WdiApp *app);
void wdi_dlg_text_viewer(WdiApp *app, const wchar_t *title, const wchar_t *content);
int  wdi_dlg_browse_folder(HWND owner, const wchar_t *title, wchar_t out_dir[MAX_PATH]);
void wdi_dlg_compare_reports(WdiApp *app);
void wdi_dlg_import_report(WdiApp *app);
void wdi_dlg_global_search(WdiApp *app);

#endif /* WDI_UI_H */
