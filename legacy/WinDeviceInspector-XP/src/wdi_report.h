#ifndef WDI_REPORT_H
#define WDI_REPORT_H

#include "wdi_model.h"

void wdi_generate_txt_report(const WdiSnapshot *s, int report_lang, WdiStrBuf *out);
void wdi_generate_ai_brief(const WdiSnapshot *s, int is_en, WdiStrBuf *out);
void wdi_redact_text(const wchar_t *src, const WdiSettings *cfg, const WdiSnapshot *s, WdiStrBuf *out);

int  wdi_save_raw_report(WdiSnapshot *s, const WdiSettings *cfg, wchar_t err_buf[256]);
int  wdi_save_shareable_report(WdiSnapshot *s, const WdiSettings *cfg, wchar_t err_buf[256]);

/* History scan inside <portable_root>\Reports */
int  wdi_scan_history(const wchar_t *portable_root, WdiHistoryEntry **out_list, size_t *out_count);

/* Order- and multiplicity-aware sequence diff (returns 0 on I/O error with err_buf filled) */
int  wdi_diff_texts(const wchar_t *text_a, const wchar_t *text_b, WdiStrBuf *out_diff,
                    int *out_added, int *out_removed, int *out_unchanged);
int  wdi_diff_files_in_root(const wchar_t *root_dir, const wchar_t *path_a, const wchar_t *path_b,
                            WdiStrBuf *out_diff, wchar_t err_buf[256]);

/* Cross-page in-memory global search (zero extra OS calls; XP-safe) */
typedef struct {
    int page_id;           /* Matches PAGE_* in resource.h */
    int item_index;        /* Card/item index or -1 */
    wchar_t module[32];
    wchar_t title[128];
    wchar_t snippet[192];
} WdiSearchHit;

size_t wdi_global_search(const WdiSnapshot *s, const wchar_t *query, int is_en,
                         WdiSearchHit *out_hits, size_t max_hits);

#endif /* WDI_REPORT_H */
