#include "wdi_icons.h"
#include <setupapi.h>
#include <shellapi.h>
#include <stdio.h>

static HICON load_class_icon(const GUID *g, int target_sz) {
    HICON hi = NULL;
    INT idx = 0;
    if (SetupDiLoadClassIcon(g, &hi, &idx) && hi) {
        HICON sized = (HICON)CopyImage(hi, IMAGE_ICON, target_sz, target_sz, LR_COPYFROMRESOURCE);
        if (!sized) sized = (HICON)CopyImage(hi, IMAGE_ICON, target_sz, target_sz, 0);
        DestroyIcon(hi);
        return sized;
    }
    return NULL;
}

static HICON load_dll_icon(const wchar_t *dll_name, int idx, int target_sz) {
    wchar_t sysdir[MAX_PATH], path[MAX_PATH];
    if (!GetSystemDirectoryW(sysdir, MAX_PATH)) return NULL;
    _snwprintf(path, MAX_PATH, L"%s\\%s", sysdir, dll_name);
    path[MAX_PATH - 1] = L'\0';
    HICON big = NULL, small = NULL;
    if (ExtractIconExW(path, idx, &big, &small, 1) > 0) {
        HICON src = (target_sz >= 20 && big) ? big : (small ? small : big);
        if (src) {
            HICON sized = (HICON)CopyImage(src, IMAGE_ICON, target_sz, target_sz, 0);
            if (big) DestroyIcon(big);
            if (small) DestroyIcon(small);
            return sized;
        }
        if (big) DestroyIcon(big);
        if (small) DestroyIcon(small);
    }
    return NULL;
}

static HICON fallback_ico(HICON preferred, HICON fb) {
    if (preferred) {
        if (fb) DestroyIcon(fb);
        return preferred;
    }
    return fb ? fb : (HICON)CopyIcon(LoadIconW(NULL, IDI_APPLICATION));
}

void wdi_icons_init(WdiIconSet *set, int icon_sz) {
    memset(set, 0, sizeof(*set));
    if (icon_sz < 16) icon_sz = 16;
    if (icon_sz > 32) icon_sz = 32;
    set->icon_sz = icon_sz;
    set->iml16 = ImageList_Create(icon_sz, icon_sz, ILC_COLOR32 | ILC_MASK, WDI_ICO_COUNT, 4);

    static const GUID GUID_DEVCLASS_SYS  = { 0x4d36e97d,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_CPU  = { 0x50127dc3,0x0f36,0x415e,{0xa6,0xcc,0x4c,0xb3,0xbe,0x91,0x0b,0x65} };
    static const GUID GUID_DEVCLASS_GPU  = { 0x4d36e968,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_MON  = { 0x4d36e96e,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_DISK = { 0x4d36e967,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_AUD  = { 0x4d36e96c,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_NET  = { 0x4d36e972,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_USB  = { 0x36fc9e60,0xc465,0x11cf,{0x80,0x56,0x44,0x45,0x53,0x54,0x00,0x00} };

    set->h16[WDI_ICO_COMPUTER] = fallback_ico(load_dll_icon(L"shell32.dll", 15, icon_sz), load_class_icon(&GUID_DEVCLASS_SYS, icon_sz));
    set->h16[WDI_ICO_SUMMARY]  = fallback_ico(load_dll_icon(L"shell32.dll", 15, icon_sz), load_class_icon(&GUID_DEVCLASS_SYS, icon_sz));
    set->h16[WDI_ICO_RUNTIME]  = fallback_ico(load_dll_icon(L"shell32.dll", 13, icon_sz), load_dll_icon(L"shell32.dll", 72, icon_sz));
    set->h16[WDI_ICO_DIAG]     = fallback_ico(load_dll_icon(L"shell32.dll", 22, icon_sz), load_dll_icon(L"shell32.dll", 21, icon_sz));
    set->h16[WDI_ICO_WARNING]  = fallback_ico(load_dll_icon(L"shell32.dll", 237, icon_sz), (HICON)CopyIcon(LoadIconW(NULL, IDI_WARNING)));
    set->h16[WDI_ICO_HEALTH]   = fallback_ico(load_dll_icon(L"shell32.dll", 165, icon_sz), load_class_icon(&GUID_DEVCLASS_SYS, icon_sz));
    set->h16[WDI_ICO_MEMORY]   = fallback_ico(load_class_icon(&GUID_DEVCLASS_SYS, icon_sz), load_dll_icon(L"shell32.dll", 12, icon_sz));
    set->h16[WDI_ICO_DEVICES]  = fallback_ico(load_class_icon(&GUID_DEVCLASS_SYS, icon_sz), load_dll_icon(L"shell32.dll", 12, icon_sz));
    set->h16[WDI_ICO_DISK]     = fallback_ico(load_class_icon(&GUID_DEVCLASS_DISK, icon_sz), load_dll_icon(L"shell32.dll", 8, icon_sz));
    set->h16[WDI_ICO_DISPLAY]  = fallback_ico(load_class_icon(&GUID_DEVCLASS_MON, icon_sz), load_class_icon(&GUID_DEVCLASS_GPU, icon_sz));
    set->h16[WDI_ICO_AUDIO]    = fallback_ico(load_class_icon(&GUID_DEVCLASS_AUD, icon_sz), load_dll_icon(L"shell32.dll", 168, icon_sz));
    set->h16[WDI_ICO_NET]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_NET, icon_sz), load_dll_icon(L"shell32.dll", 14, icon_sz));
    set->h16[WDI_ICO_REPORT]   = fallback_ico(load_dll_icon(L"shell32.dll", 70, icon_sz), load_dll_icon(L"shell32.dll", 1, icon_sz));
    set->h16[WDI_ICO_HISTORY]  = fallback_ico(load_dll_icon(L"shell32.dll", 249, icon_sz), load_dll_icon(L"shell32.dll", 238, icon_sz));
    set->h16[WDI_ICO_SETTINGS] = fallback_ico(load_dll_icon(L"shell32.dll", 21, icon_sz), load_dll_icon(L"shell32.dll", 165, icon_sz));
    set->h16[WDI_ICO_ADMIN]    = fallback_ico(load_dll_icon(L"imageres.dll", 73, icon_sz), load_dll_icon(L"shell32.dll", 44, icon_sz));
    set->h16[WDI_ICO_USER]     = fallback_ico(load_dll_icon(L"imageres.dll", 74, icon_sz), load_dll_icon(L"shell32.dll", 170, icon_sz));
    set->h16[WDI_ICO_CPU]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_CPU, icon_sz), load_class_icon(&GUID_DEVCLASS_SYS, icon_sz));
    set->h16[WDI_ICO_GPU]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_GPU, icon_sz), load_class_icon(&GUID_DEVCLASS_MON, icon_sz));
    set->h16[WDI_ICO_USB]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_USB, icon_sz), load_class_icon(&GUID_DEVCLASS_SYS, icon_sz));

    for (int i = 0; i < WDI_ICO_COUNT; i++) {
        ImageList_AddIcon(set->iml16, set->h16[i]);
    }
}

void wdi_icons_free(WdiIconSet *set) {
    if (!set) return;
    if (set->iml16) { ImageList_Destroy(set->iml16); set->iml16 = NULL; }
    for (int i = 0; i < WDI_ICO_COUNT; i++) {
        if (set->h16[i]) { DestroyIcon(set->h16[i]); set->h16[i] = NULL; }
    }
}
