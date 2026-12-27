#ifndef WDI_MODEL_H
#define WDI_MODEL_H

#include <windows.h>
#include <stdint.h>
#include "wdi_str.h"

/* 8-State Model matching main WinDevice-Inspector */
typedef enum {
    WDI_ST_SUCCESS = 0,
    WDI_ST_PARTIAL = 1,
    WDI_ST_PERMISSION_DENIED = 2,
    WDI_ST_UNSUPPORTED = 3,
    WDI_ST_UNAVAILABLE = 4,
    WDI_ST_FAILED = 5,
    WDI_ST_NOT_FOUND = 6,
    WDI_ST_NOT_RUN = 7
} WdiStatus;

const wchar_t *wdi_status_name(WdiStatus s, int is_en);

#define WDI_CHAPTER_COUNT 15
#define WDI_LEGACY_VERSION L"1.2.0-legacy-rc8"

typedef struct {
    wchar_t source[128];
    wchar_t code[48];
    wchar_t message[256];
} WdiError;

typedef struct {
    int chapter;            /* 1..15 */
    wchar_t id[48];
    wchar_t name_zh[64];
    wchar_t name_en[64];
    wchar_t source[128];
    WdiStatus status;
    DWORD duration_ms;
    int error_count;
    wchar_t note[256];
} WdiModuleResult;

typedef struct {
    wchar_t computer_name[64];
    wchar_t os_product[160];
    wchar_t os_display_ver[48];
    wchar_t os_arch[24];
    wchar_t os_csd[128];
    DWORD os_major, os_minor, os_build, os_ubr;
    wchar_t os_install_date[48];
    wchar_t uptime_text[64];
    wchar_t boot_time_text[48];
    wchar_t timezone_name[96];
    wchar_t locale_name[64];

    wchar_t cpu_name[128];
    wchar_t cpu_vendor[48];
    wchar_t cpu_identifier[128];
    DWORD cpu_mhz;
    DWORD cpu_logical_cores;

    wchar_t mobo_vendor[96];
    wchar_t mobo_product[96];
    wchar_t mobo_version[64];
    wchar_t mobo_serial[96];
    wchar_t bios_vendor[96];
    wchar_t bios_version[96];
    wchar_t bios_date[48];
    wchar_t sys_manufacturer[96];
    wchar_t sys_product[96];
    wchar_t sys_serial[96];
    wchar_t firmware_mode[32];

    unsigned long long ram_total_bytes;
    unsigned long long ram_avail_bytes;
    DWORD mem_load_percent;
} WdiBasicInfo;

typedef struct {
    wchar_t slot[48];
    wchar_t bank[48];
    wchar_t manufacturer[64];
    wchar_t part_number[64];
    wchar_t serial[64];
    wchar_t type_name[32];
    unsigned long long capacity_bytes;
    DWORD speed_mhz;
    DWORD voltage_mv;
} WdiDimmInfo;

typedef struct {
    wchar_t name[160];
    wchar_t vendor[96];
    wchar_t driver_ver[64];
    wchar_t driver_date[48];
    wchar_t inf_name[64];
    wchar_t pnp_id[200];
    wchar_t video_processor[96];
    wchar_t dac_type[64];
    wchar_t pcie_link[96];
    unsigned long long vram_bytes;
    int is_virtual;
    DWORD problem_code;
} WdiGpuInfo;

typedef struct {
    wchar_t name[160];
    wchar_t class_name[64];
    wchar_t class_guid[48];
    wchar_t manufacturer[96];
    wchar_t service[64];
    wchar_t driver_ver[64];
    wchar_t driver_date[48];
    wchar_t inf_name[64];
    wchar_t instance_id[220];
    wchar_t hardware_id[220];
    DWORD status_flags;
    DWORD problem_code;
    int is_usb;
    int is_audio;
    int is_bt;
} WdiPnpDevice;

typedef struct {
    uint8_t id;
    wchar_t name[80];
    int has_cur_worst_thr;
    uint8_t cur;
    uint8_t worst;
    uint8_t thr;
    uint64_t raw;
    wchar_t raw_text[80];
    wchar_t reference[80];
    wchar_t status[24]; /* Normal / Caution / Warning */
} WdiSmartAttr;

typedef struct {
    int disk_number;
    wchar_t model[128];
    wchar_t serial[96];
    wchar_t firmware[48];
    wchar_t bus_type[32];
    wchar_t media_type[24];
    wchar_t partition_style[24];
    wchar_t drive_letters[64];
    unsigned long long size_bytes;
    int has_temp;
    int temp_c;
    int has_health;
    int health_pct;
    int has_poh;
    unsigned long long power_on_hours;
    int has_cycles;
    unsigned long long power_cycles;
    wchar_t smart_source[64];
    WdiStatus smart_status;
    WdiSmartAttr *attrs;
    size_t attr_count;
    size_t attr_cap;
} WdiDiskInfo;

typedef struct {
    wchar_t drive_letter[16];
    wchar_t volume_path[80];
    wchar_t label[96];
    wchar_t fs_name[32];
    unsigned long long total_bytes;
    unsigned long long free_bytes;
    int is_dirty; /* -1 unknown, 0 clean, 1 dirty */
} WdiVolumeInfo;

typedef struct {
    wchar_t display_name[64];
    wchar_t monitor_name[128];
    wchar_t gpu_name[128];
    wchar_t edid_mfr[16];
    wchar_t edid_model[64];
    wchar_t edid_serial[48];
    wchar_t edid_date[24];
    wchar_t phys_size[32];
    wchar_t timing_summary[160];
    int width_px, height_px, bpp, refresh_hz;
    int scale_pct; /* -1 unavailable */
    int is_primary, is_connected;
    int h_active, h_blank, h_fp, h_sync;
    int v_active, v_blank, v_fp, v_sync;
    int pixel_clock_khz;
    wchar_t polarity[32];
    int has_edid;
} WdiDisplayInfo;

typedef struct {
    wchar_t name[160];
    wchar_t endpoint_id[160];
    wchar_t direction[16]; /* Render / Capture / Controller */
    wchar_t state[24];     /* Active / Disabled / Unplugged / NotPresent / Unknown */
    wchar_t form_factor[48];
    wchar_t bus[32];
    wchar_t driver_or_ctrl[128];
    wchar_t format_text[64];
    int is_default_play;
    int is_default_rec;
    int is_default_comm;
} WdiAudioItem;

typedef struct {
    wchar_t name[128];
    wchar_t desc[160];
    wchar_t type_name[32];
    wchar_t status[24];
    wchar_t mac[32];
    wchar_t ipv4[160];
    wchar_t ipv6[220];
    wchar_t gateway[160];
    wchar_t dns[160];
    unsigned long long speed_bps;
    DWORD mtu;
    int dhcp_enabled; /* -1 unknown, 0 no, 1 yes */
    int is_virtual_or_filter;
    unsigned long long rx_bytes;
    unsigned long long tx_bytes;
    wchar_t wlan_ssid[64];
    wchar_t wlan_bssid[32];
    wchar_t wlan_phy[32];
    int wlan_signal;
    int wlan_rx_mbps;
    int wlan_tx_mbps;
} WdiNetAdapter;

typedef struct {
    wchar_t proto[8];
    wchar_t local_ep[64];
    wchar_t remote_ep[64];
    wchar_t state[24];
    DWORD pid;
    wchar_t proc_name[64];
    wchar_t proc_path[MAX_PATH];
} WdiNetConn;

typedef struct {
    wchar_t category[48];
    wchar_t name[160];
    wchar_t version[64];
    wchar_t arch[16];
    wchar_t date_text[32];
    wchar_t date_source[48];
    wchar_t location[MAX_PATH];
    wchar_t source[64];
} WdiRuntimeItem;

typedef struct {
    wchar_t category[32]; /* Startup / AutoService / PendingReboot / PathConflict / EnvFlag / Infra */
    wchar_t name[128];
    wchar_t status[32];
    wchar_t summary[320];
    wchar_t source[128];
} WdiHealthItem;

typedef struct {
    wchar_t topic[32];
    wchar_t channel[32];
    wchar_t time_text[32];
    wchar_t level[24];
    wchar_t provider[96];
    DWORD event_id;
    DWORD record_id;
    wchar_t message[512];
} WdiEventItem;

typedef struct {
    int scan_id_ok;
    wchar_t scan_id[40];
    wchar_t mode_name[32];
    wchar_t started_local[48];
    wchar_t ended_local[48];
    DWORD total_duration_ms;
    int is_elevated;
    wchar_t portable_root[MAX_PATH];

    WdiModuleResult modules[WDI_CHAPTER_COUNT];
    WdiError *errors;
    size_t error_count, error_cap;

    WdiBasicInfo basic;
    WdiDimmInfo *dimms; size_t dimm_count, dimm_cap;
    WdiGpuInfo *gpus; size_t gpu_count, gpu_cap;
    WdiPnpDevice *pnp; size_t pnp_count, pnp_cap;
    WdiDiskInfo *disks; size_t disk_count, disk_cap;
    WdiVolumeInfo *volumes; size_t vol_count, vol_cap;
    WdiDisplayInfo *displays; size_t display_count, display_cap;
    WdiAudioItem *audio; size_t audio_count, audio_cap;
    WdiNetAdapter *adapters; size_t adapter_count, adapter_cap;
    WdiNetConn *conns; size_t conn_count, conn_cap;
    WdiRuntimeItem *runtimes; size_t runtime_count, runtime_cap;
    WdiHealthItem *health; size_t health_count, health_cap;
    WdiEventItem *events; size_t event_count, event_cap;

    /* Network / Power / Security summary flags */
    int sys_proxy_enabled;
    wchar_t sys_proxy_server[160];
    int fw_domain, fw_private, fw_public; /* -1 unknown, 0 off, 1 on */
    int hosts_entry_count;

    wchar_t power_ac_dc[32];
    wchar_t battery_presence[32];
    int battery_pct; /* -1 N/A */
    wchar_t power_plan[96];

    int uac_enabled; /* -1 unsupported/unknown, 0 off, 1 on */
    DWORD uac_consent_prompt;
    int uac_has_consent;
    int hvci_state; /* -1 unsupported/unavailable, 0 off, 1 on */
    int defender_rtp; /* -1 unavailable, 0 off, 1 on */
    int pending_reboot; /* -1 unknown, 0 no, 1 yes */
    int minidump_count;
    WdiStatus minidump_status;
    int wer_count;
    WdiStatus wer_status;
    wchar_t last_report_path[MAX_PATH];
    wchar_t last_report_sha256[65];
    wchar_t last_share_path[MAX_PATH];
    wchar_t last_share_sha256[65];
    int is_imported_report;
    wchar_t *imported_text;
} WdiSnapshot;

typedef struct {
    int ui_lang_en;       /* 0 = ZH, 1 = EN */
    int report_lang;      /* 0 = ZH, 1 = EN, 2 = Bilingual */
    int auto_elevate;     /* Vista+ only; default 0 on legacy XP build */
    int redact_hostname;
    int redact_paths;
    int redact_serials;
    int redact_mac;
    int redact_ipv4;
    int redact_pnp;
    /* IPv6 auto-redaction permanently locked OFF per TASK-0003-AUDIT-R7 */
    wchar_t portable_root[MAX_PATH];
} WdiSettings;

typedef struct {
    wchar_t filename[MAX_PATH];
    wchar_t full_path[MAX_PATH];
    wchar_t mode[32];
    wchar_t privilege[32];
    wchar_t time_utc[40];
    unsigned long long size_bytes;
    int has_shareable;
} WdiHistoryEntry;

void wdi_snapshot_init(WdiSnapshot *s, const wchar_t *portable_root);
void wdi_snapshot_free(WdiSnapshot *s);
void wdi_snapshot_add_error(WdiSnapshot *s, const wchar_t *src, const wchar_t *code, const wchar_t *msg);

void wdi_settings_default(WdiSettings *cfg, const wchar_t *exe_dir);
int  wdi_settings_load(WdiSettings *cfg, const wchar_t *exe_dir);
int  wdi_settings_save(const WdiSettings *cfg, const wchar_t *exe_dir);

/* Safe dynamic array push helpers */
void *wdi_arr_push(void **arr, size_t *count, size_t *cap, size_t elem_size);
#define WDI_PUSH(arr, cnt, cap, T) ((T *)wdi_arr_push((void **)&(arr), &(cnt), &(cap), sizeof(T)))

#endif /* WDI_MODEL_H */
