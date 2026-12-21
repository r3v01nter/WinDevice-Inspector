#ifndef WDI_RESOURCE_H
#define WDI_RESOURCE_H

#define IDI_APP_ICON            101
#define IDR_MAIN_MENU           102

/* Menu Commands */
#define IDM_FILE_IMPORT         1001
#define IDM_FILE_OPEN_REPORTS   1002
#define IDM_FILE_EXIT           1003

#define IDM_SCAN_FULL           1101
#define IDM_SCAN_TARGETED       1102
#define IDM_SCAN_CANCEL         1103

#define IDM_TOOLS_EXPORT_SHARE  1201
#define IDM_TOOLS_REFRESH_HIST  1202
#define IDM_TOOLS_COPY_BRIEF    1203
#define IDM_TOOLS_PREFS         1204
#define IDM_TOOLS_ELEVATE       1205
#define IDM_TOOLS_GLOBAL_SEARCH 1206

#define IDM_HELP_ABOUT          1301

/* Toolbar Buttons */
#define IDC_TB_FULL_SCAN        2001
#define IDC_TB_TARGETED_SCAN    2002
#define IDC_TB_CANCEL           2003
#define IDC_TB_EXPORT_SHARE     2004
#define IDC_TB_OPEN_REPORTS     2005
#define IDC_TB_REFRESH_HIST     2006
#define IDC_TB_COPY_BRIEF       2007
#define IDC_TB_CTX_BADGE        2008
#define IDC_TB_LANG_SWITCH      2009

/* Main Split Layout */
#define IDC_NAV_TREE            2100
#define IDC_MAIN_PROGRESS       2101
#define IDC_MAIN_STATUS         2102

/* Page Header & Shared Controls */
#define IDC_LIST_PRIMARY        2200
#define IDC_LIST_SECONDARY      2201
#define IDC_EDIT_SEARCH         2202
#define IDC_BTN_CLEAR_SEARCH    2203
#define IDC_EDIT_DETAIL         2204
#define IDC_COMBO_FILTER1       2205
#define IDC_COMBO_FILTER2       2206
#define IDC_COMBO_FILTER3       2207
#define IDC_CHK_OPTION1         2208
#define IDC_CHK_OPTION2         2209
#define IDC_BTN_ACTION1         2210
#define IDC_BTN_ACTION2         2211
#define IDC_BTN_ACTION3         2212
#define IDC_BTN_ACTION4         2213
#define IDC_BTN_ACTION5         2214
#define IDC_BTN_ACTION6         2215

/* Targeted Scan Checkboxes (15 chapters) */
#define IDC_CHK_CH_BASE         2300

/* Settings Controls */
#define IDC_SET_UI_LANG         2401
#define IDC_SET_REPORT_LANG     2402
#define IDC_SET_AUTO_ELEVATE    2403
#define IDC_SET_RED_HOST        2404
#define IDC_SET_RED_PATH        2405
#define IDC_SET_RED_SERIAL      2406
#define IDC_SET_RED_MAC         2407
#define IDC_SET_RED_IPV4        2408
#define IDC_SET_RED_PNP         2409
#define IDC_SET_RED_IPV6_LOCK   2410
#define IDC_SET_BTN_UNREDACTED  2411
#define IDC_SET_BTN_RESTORE_RED 2412
#define IDC_SET_EDIT_PORTABLE   2413
#define IDC_SET_BTN_BROWSE_DIR  2414
#define IDC_SET_BTN_RESET_DIR   2415
#define IDC_SET_BTN_SAVE        2416
#define IDC_SET_BTN_ELEVATE     2417
#define IDC_SET_LBL_REPORTS     2418
#define IDC_SET_LBL_SETTINGS    2419

/* Dynamic Selector Cards (Storage / Display / Audio / Network / Memory / Events) */
#define IDC_CARD_BASE           2600
#define IDC_CARD_MAX            2699

/* Audio Copy / Quick Buttons */
#define IDC_AUD_BTN_COPY_NAME   2701
#define IDC_AUD_BTN_COPY_ID     2702
#define IDC_AUD_BTN_COPY_FMT    2703
#define IDC_AUD_BTN_COPY_FULL   2704

/* Custom App Messages */
#define WM_APP_SCAN_PROGRESS    (WM_APP + 10)
#define WM_APP_SCAN_DONE        (WM_APP + 11)

/* Tree Page IDs (matching main app logically) */
#define PAGE_OVERVIEW           0
#define PAGE_RUNTIMES           1
#define PAGE_DIAGNOSTICS        2
#define PAGE_EVENTS             3
#define PAGE_HEALTH             4
#define PAGE_MEMORY             5
#define PAGE_DEVICES            6
#define PAGE_STORAGE            7
#define PAGE_DISPLAYS           8
#define PAGE_AUDIO              9
#define PAGE_NETWORK            10
#define PAGE_REPORTS            11
#define PAGE_HISTORY            12
#define PAGE_SETTINGS           13
#define PAGE_COUNT              14

/* Context Menu IDs */
#define IDM_CTX_COPY_NAME       3001
#define IDM_CTX_COPY_ID         3002
#define IDM_CTX_COPY_ROW        3003
#define IDM_CTX_LOCATE          3004
#define IDM_CTX_VIEW_DETAIL     3005

#endif /* WDI_RESOURCE_H */
