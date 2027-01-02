#ifndef WDI_STR_H
#define WDI_STR_H

#include <windows.h>
#include <stddef.h>
#include <stdint.h>
#include <stdarg.h>

typedef struct {
    wchar_t *data;
    size_t len;
    size_t cap;
    int truncated;
} WdiStrBuf;

void wdi_sb_init(WdiStrBuf *b);
void wdi_sb_free(WdiStrBuf *b);
void wdi_sb_clear(WdiStrBuf *b);
int  wdi_sb_reserve(WdiStrBuf *b, size_t need);
int  wdi_sb_append(WdiStrBuf *b, const wchar_t *s);
int  wdi_sb_append_len(WdiStrBuf *b, const wchar_t *s, size_t n);
int  wdi_sb_append_char(WdiStrBuf *b, wchar_t ch);
int  wdi_sb_appendf(WdiStrBuf *b, const wchar_t *fmt, ...);
int  wdi_sb_append_crlf(WdiStrBuf *b);
const wchar_t *wdi_sb_cstr(const WdiStrBuf *b);

void wdi_wcopy(wchar_t *dst, size_t dst_cap, const wchar_t *src);
void wdi_wcopy_a(wchar_t *dst, size_t dst_cap, const char *src);
void wdi_wtrim(wchar_t *s);
int  wdi_wcontains_ci(const wchar_t *haystack, const wchar_t *needle);
int  wdi_wstreq_ci(const wchar_t *a, const wchar_t *b);
wchar_t *wdi_wstrdup(const wchar_t *s);

/* UTF-8 conversion helpers (caller frees returned buffer) */
char    *wdi_w_to_utf8(const wchar_t *w, size_t *out_len);
wchar_t *wdi_utf8_to_w(const char *s, size_t s_len, size_t *out_len);

/* Formatting helpers */
void wdi_fmt_bytes(unsigned long long bytes, wchar_t *out, size_t out_cap);
void wdi_fmt_dmtf_date(const wchar_t *raw, wchar_t *out, size_t out_cap);
void wdi_fmt_filetime_local(const FILETIME *ft, wchar_t *out, size_t out_cap);
void wdi_fmt_sys_time_iso(const SYSTEMTIME *st, wchar_t *out, size_t out_cap);
void wdi_normalize_os_product_name(const wchar_t *raw_prod, DWORD build_num, wchar_t *out, size_t out_cap);

/* Pure C FIPS 180-4 SHA-256 (zero bcrypt.dll dependency; works on XP SP3 - Win11) */
typedef struct {
    uint32_t state[8];
    uint64_t bitlen;
    uint8_t  data[64];
    size_t   datalen;
} WdiSha256Ctx;

void wdi_sha256_init(WdiSha256Ctx *ctx);
void wdi_sha256_update(WdiSha256Ctx *ctx, const uint8_t *data, size_t len);
void wdi_sha256_final(WdiSha256Ctx *ctx, uint8_t digest[32]);
void wdi_sha256_hex_buf(const uint8_t *data, size_t len, wchar_t out_hex[65]);
int  wdi_sha256_hex_file(const wchar_t *path, wchar_t out_hex[65]);

/* Path & ReparsePoint safety (XP safe, Vista+ GetFinalPathNameByHandleW dynamic upgrade) */
int  wdi_path_is_inside_root(const wchar_t *root_dir, const wchar_t *target_path);
int  wdi_path_has_reparse_in_chain(const wchar_t *root_dir, const wchar_t *target_path);
int  wdi_safe_open_read_file_in_root(const wchar_t *root_dir, const wchar_t *target_path, HANDLE *out_handle, wchar_t *err_buf, size_t err_cap);
int  wdi_safe_delete_file_in_root(const wchar_t *root_dir, const wchar_t *target_path, wchar_t *err_buf, size_t err_cap);
void wdi_sanitize_filename_token(const wchar_t *in, wchar_t *out, size_t out_cap);

/* Registry read-only helper (XP safe; checks WOW64 flag safely) */
int  wdi_reg_read_str(HKEY root, const wchar_t *subkey, const wchar_t *value_name, REGSAM view_flag, wchar_t *out, size_t out_cap);
int  wdi_reg_read_dword(HKEY root, const wchar_t *subkey, const wchar_t *value_name, REGSAM view_flag, DWORD *out_val);

/* OS version detection bypassing Windows 8.1+ GetVersionEx lie via RtlGetVersion */
typedef struct {
    DWORD major;
    DWORD minor;
    DWORD build;
    DWORD platform_id;
    wchar_t csd[128];
    int is_64bit_os;
} WdiOsVersion;

void wdi_get_real_os_version(WdiOsVersion *out);
int  wdi_is_process_elevated(void);
int  wdi_write_utf8_bom_file(const wchar_t *path, const wchar_t *text, wchar_t out_sha256[65]);
int  wdi_write_utf8_bom_file_atomic_in_root(const wchar_t *root_dir, const wchar_t *target_path,
                                            const wchar_t *text, wchar_t out_sha256[65],
                                            wchar_t *err_buf, size_t err_cap);
int  wdi_read_text_file_auto(const wchar_t *path, wchar_t **out_text, size_t *out_len, DWORD *out_err);
int  wdi_read_text_file_from_handle(HANDLE h, wchar_t **out_text, size_t *out_len, DWORD *out_err);
void wdi_format_win32_error(DWORD err, int is_en, wchar_t *out, size_t out_cap);

#endif /* WDI_STR_H */
