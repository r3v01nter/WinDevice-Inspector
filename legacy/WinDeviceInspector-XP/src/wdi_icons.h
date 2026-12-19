#ifndef WDI_ICONS_H
#define WDI_ICONS_H

#include <windows.h>
#include <commctrl.h>

enum {
    WDI_ICO_COMPUTER = 0,
    WDI_ICO_SUMMARY,
    WDI_ICO_RUNTIME,
    WDI_ICO_DIAG,
    WDI_ICO_WARNING,
    WDI_ICO_HEALTH,
    WDI_ICO_MEMORY,
    WDI_ICO_DEVICES,
    WDI_ICO_DISK,
    WDI_ICO_DISPLAY,
    WDI_ICO_AUDIO,
    WDI_ICO_NET,
    WDI_ICO_REPORT,
    WDI_ICO_HISTORY,
    WDI_ICO_SETTINGS,
    WDI_ICO_ADMIN,
    WDI_ICO_USER,
    WDI_ICO_CPU,
    WDI_ICO_GPU,
    WDI_ICO_USB,
    WDI_ICO_COUNT
};

typedef struct {
    HIMAGELIST iml16;
    HICON h16[WDI_ICO_COUNT];
    int icon_sz;
} WdiIconSet;

void wdi_icons_init(WdiIconSet *set, int icon_sz);
void wdi_icons_free(WdiIconSet *set);

#endif /* WDI_ICONS_H */
