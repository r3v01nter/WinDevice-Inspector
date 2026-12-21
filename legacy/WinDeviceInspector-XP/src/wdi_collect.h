#ifndef WDI_COLLECT_H
#define WDI_COLLECT_H

#include "wdi_model.h"

typedef void (*WdiProgressFn)(int chapter, int pct, const wchar_t *msg, void *user);

/* Pure parsers exposed for unit testing */
int wdi_parse_edid_block(const uint8_t *edid, size_t len, WdiDisplayInfo *out);
int wdi_decode_ata_smart_table(const uint8_t data512[512], WdiDiskInfo *disk);
int wdi_decode_scsi_log_temp(const uint8_t *buf, size_t len, int *out_temp_c);
int wdi_decode_scsi_log_cycles(const uint8_t *buf, size_t len, unsigned long long *out_cycles);
int wdi_decode_scsi_log_poh(const uint8_t *buf, size_t len, unsigned long long *out_hours);
void wdi_format_pcie_link(DWORD cur_speed, DWORD cur_width, DWORD max_speed, DWORD max_width,
                          int has_cs, int has_cw, int has_ms, int has_mw,
                          wchar_t *out, size_t out_cap);
int wdi_parse_smbios_table(const uint8_t *buf, size_t len, WdiSnapshot *snap);
void wdi_parse_wer_text(const wchar_t *text, wchar_t *app, size_t app_cap,
                        wchar_t *mod, size_t mod_cap, wchar_t *code, size_t code_cap);
void wdi_parse_wer_folder_fallback(const wchar_t *folder, wchar_t *app, size_t app_cap,
                                   wchar_t *code, size_t code_cap);
int  wdi_is_virtual_or_filter_adapter(DWORD if_type, const wchar_t *name, const wchar_t *desc, const wchar_t *status);

/* Hardware collectors (wdi_collect_hw.c) */
void wdi_collect_basic_cpu_mobo(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_gpus(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_pnp_and_drivers(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_storage_and_smart(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_displays(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_audio(WdiSnapshot *s, volatile LONG *cancel);

/* Network collectors (wdi_collect_net.c) */
void wdi_collect_network(WdiSnapshot *s, volatile LONG *cancel);

/* System / Runtimes / Health / Security / Events (wdi_collect_sys.c) */
void wdi_collect_runtimes(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_health_and_startup(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_power(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_security(WdiSnapshot *s, volatile LONG *cancel);
void wdi_collect_events_and_dumps(WdiSnapshot *s, volatile LONG *cancel);

/* Orchestrator (wdi_collect.c) */
int wdi_run_scan(WdiSnapshot *snap, uint32_t chapter_mask, const wchar_t *mode_name,
                 volatile LONG *cancel, WdiProgressFn progress, void *user);

#endif /* WDI_COLLECT_H */
