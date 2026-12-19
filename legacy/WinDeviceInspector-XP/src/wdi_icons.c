#include "wdi_icons.h"
#include <setupapi.h>
#include <shellapi.h>
#include <stdio.h>

static HICON load_class_icon(const GUID *g) {
    HICON hi = NULL;
    INT idx = 0;
    if (SetupDiLoadClassIcon(g, &hi, &idx) && hi) {
        HICON small_copy = (HICON)CopyImage(hi, IMAGE_ICON, 16, 16, LR_COPYFROMRESOURCE);
        if (!small_copy) small_copy = (HICON)CopyImage(hi, IMAGE_ICON, 16, 16, 0);
        DestroyIcon(hi);
        return small_copy;
    }
    return NULL;
}

static HICON load_dll_icon(const wchar_t *dll_name, int idx) {
    wchar_t sysdir[MAX_PATH], path[MAX_PATH];
    if (!GetSystemDirectoryW(sysdir, MAX_PATH)) return NULL;
    _snwprintf(path, MAX_PATH, L"%s\\%s", sysdir, dll_name);
    path[MAX_PATH - 1] = L'\0';
    HICON small = NULL;
    if (ExtractIconExW(path, idx, NULL, &small, 1) > 0 && small) {
        return small;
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

void wdi_icons_init(WdiIconSet *set) {
    memset(set, 0, sizeof(*set));
    set->iml16 = ImageList_Create(16, 16, ILC_COLOR32 | ILC_MASK, WDI_ICO_COUNT, 4);

    static const GUID GUID_DEVCLASS_SYS  = { 0x4d36e97d,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_CPU  = { 0x50127dc3,0x0f36,0x415e,{0xa6,0xcc,0x4c,0xb3,0xbe,0x91,0x0b,0x65} };
    static const GUID GUID_DEVCLASS_GPU  = { 0x4d36e968,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_MON  = { 0x4d36e96e,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_DISK = { 0x4d36e967,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_AUD  = { 0x4d36e96c,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_NET  = { 0x4d36e972,0xe325,0x11ce,{0xbf,0xc1,0x08,0x00,0x2b,0xe1,0x03,0x18} };
    static const GUID GUID_DEVCLASS_USB  = { 0x36fc9e60,0xc465,0x11cf,{0x80,0x56,0x44,0x45,0x53,0x54,0x00,0x00} };

    set->h16[WDI_ICO_COMPUTER] = fallback_ico(load_dll_icon(L"shell32.dll", 15), load_class_icon(&GUID_DEVCLASS_SYS));
    set->h16[WDI_ICO_SUMMARY]  = fallback_ico(load_dll_icon(L"shell32.dll", 15), load_class_icon(&GUID_DEVCLASS_SYS));
    set->h16[WDI_ICO_RUNTIME]  = fallback_ico(load_dll_icon(L"shell32.dll", 13), load_dll_icon(L"shell32.dll", 72));
    set->h16[WDI_ICO_DIAG]     = fallback_ico(load_dll_icon(L"shell32.dll", 22), load_dll_icon(L"shell32.dll", 21));
    set->h16[WDI_ICO_WARNING]  = fallback_ico(load_dll_icon(L"shell32.dll", 237), (HICON)CopyIcon(LoadIconW(NULL, IDI_WARNING)));
    set->h16[WDI_ICO_HEALTH]   = fallback_ico(load_dll_icon(L"shell32.dll", 165), load_class_icon(&GUID_DEVCLASS_SYS));
    set->h16[WDI_ICO_MEMORY]   = fallback_ico(load_class_icon(&GUID_DEVCLASS_SYS), load_dll_icon(L"shell32.dll", 12));
    set->h16[WDI_ICO_DEVICES]  = fallback_ico(load_class_icon(&GUID_DEVCLASS_SYS), load_dll_icon(L"shell32.dll", 12));
    set->h16[WDI_ICO_DISK]     = fallback_ico(load_class_icon(&GUID_DEVCLASS_DISK), load_dll_icon(L"shell32.dll", 8));
    set->h16[WDI_ICO_DISPLAY]  = fallback_ico(load_class_icon(&GUID_DEVCLASS_MON), load_class_icon(&GUID_DEVCLASS_GPU));
    set->h16[WDI_ICO_AUDIO]    = fallback_ico(load_class_icon(&GUID_DEVCLASS_AUD), load_dll_icon(L"shell32.dll", 168));
    set->h16[WDI_ICO_NET]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_NET), load_dll_icon(L"shell32.dll", 14));
    set->h16[WDI_ICO_REPORT]   = fallback_ico(load_dll_icon(L"shell32.dll", 70), load_dll_icon(L"shell32.dll", 1));
    set->h16[WDI_ICO_HISTORY]  = fallback_ico(load_dll_icon(L"shell32.dll", 249), load_dll_icon(L"shell32.dll", 238));
    set->h16[WDI_ICO_SETTINGS] = fallback_ico(load_dll_icon(L"shell32.dll", 21), load_dll_icon(L"shell32.dll", 165));
    set->h16[WDI_ICO_ADMIN]    = fallback_ico(load_dll_icon(L"imageres.dll", 73), load_dll_icon(L"shell32.dll", 44));
    set->h16[WDI_ICO_USER]     = fallback_ico(load_dll_icon(L"shell32.dll", 111), load_dll_icon(L"shell32.dll", 170));
    set->h16[WDI_ICO_CPU]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_CPU), load_class_icon(&GUID_DEVCLASS_SYS));
    set->h16[WDI_ICO_GPU]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_GPU), load_class_icon(&GUID_DEVCLASS_MON));
    set->h16[WDI_ICO_USB]      = fallback_ico(load_class_icon(&GUID_DEVCLASS_USB), load_class_icon(&GUID_DEVCLASS_SYS));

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
