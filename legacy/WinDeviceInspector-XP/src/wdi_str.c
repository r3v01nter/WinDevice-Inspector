#include "wdi_str.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>
#include <wctype.h>

void wdi_sb_init(WdiStrBuf *b) {
    b->data = NULL;
    b->len = 0;
    b->cap = 0;
    b->truncated = 0;
}

void wdi_sb_free(WdiStrBuf *b) {
    if (b->data) free(b->data);
    b->data = NULL;
    b->len = 0;
    b->cap = 0;
    b->truncated = 0;
}

void wdi_sb_clear(WdiStrBuf *b) {
    b->len = 0;
    b->truncated = 0;
    if (b->data) b->data[0] = L'\0';
}

int wdi_sb_reserve(WdiStrBuf *b, size_t need) {
    if (need + 1 <= b->cap) return 1;
    size_t new_cap = b->cap ? b->cap : 256;
    while (new_cap < need + 1) {
        if (new_cap > (size_t)128 * 1024 * 1024) {
            b->truncated = 1;
            return 0;
        }
        new_cap *= 2;
    }
    wchar_t *p = (wchar_t *)realloc(b->data, new_cap * sizeof(wchar_t));
    if (!p) {
        b->truncated = 1;
        return 0;
    }
    b->data = p;
    b->cap = new_cap;
    return 1;
}

int wdi_sb_append_len(WdiStrBuf *b, const wchar_t *s, size_t n) {
    if (!s || n == 0) return 1;
    if (!wdi_sb_reserve(b, b->len + n)) return 0;
    memcpy(b->data + b->len, s, n * sizeof(wchar_t));
    b->len += n;
    b->data[b->len] = L'\0';
    return 1;
}

int wdi_sb_append(WdiStrBuf *b, const wchar_t *s) {
    if (!s) return 1;
    return wdi_sb_append_len(b, s, wcslen(s));
}

int wdi_sb_append_char(WdiStrBuf *b, wchar_t ch) {
    return wdi_sb_append_len(b, &ch, 1);
}

int wdi_sb_append_crlf(WdiStrBuf *b) {
    return wdi_sb_append_len(b, L"\r\n", 2);
}

int wdi_sb_appendf(WdiStrBuf *b, const wchar_t *fmt, ...) {
    wchar_t stack_buf[512];
    va_list ap, ap2;
    va_start(ap, fmt);
    va_copy(ap2, ap);
    int n = _vsnwprintf(stack_buf, sizeof(stack_buf) / sizeof(stack_buf[0]) - 1, fmt, ap);
    va_end(ap);
    if (n >= 0 && (size_t)n < sizeof(stack_buf) / sizeof(stack_buf[0]) - 1) {
        stack_buf[n] = L'\0';
        va_end(ap2);
        return wdi_sb_append_len(b, stack_buf, (size_t)n);
    }
    /* Larger dynamic buffer */
    size_t cap = 2048;
    while (cap <= 1024 * 1024) {
        wchar_t *tmp = (wchar_t *)malloc(cap * sizeof(wchar_t));
        if (!tmp) { va_end(ap2); return 0; }
        va_list ap3;
        va_copy(ap3, ap2);
        n = _vsnwprintf(tmp, cap - 1, fmt, ap3);
        va_end(ap3);
        if (n >= 0 && (size_t)n < cap - 1) {
            tmp[n] = L'\0';
            int ok = wdi_sb_append_len(b, tmp, (size_t)n);
            free(tmp);
            va_end(ap2);
            return ok;
        }
        free(tmp);
        cap *= 2;
    }
    va_end(ap2);
    b->truncated = 1;
    return 0;
}

const wchar_t *wdi_sb_cstr(const WdiStrBuf *b) {
    return b && b->data ? b->data : L"";
}

void wdi_wcopy(wchar_t *dst, size_t dst_cap, const wchar_t *src) {
    if (!dst || dst_cap == 0) return;
    if (!src) { dst[0] = L'\0'; return; }
    size_t i = 0;
    while (i + 1 < dst_cap && src[i]) {
        dst[i] = src[i];
        i++;
    }
    dst[i] = L'\0';
}

void wdi_wcopy_a(wchar_t *dst, size_t dst_cap, const char *src) {
    if (!dst || dst_cap == 0) return;
    if (!src || !src[0]) { dst[0] = L'\0'; return; }
    int n = MultiByteToWideChar(CP_ACP, 0, src, -1, dst, (int)dst_cap);
    if (n <= 0) {
        size_t i = 0;
        while (i + 1 < dst_cap && src[i]) {
            dst[i] = (wchar_t)(unsigned char)src[i];
            i++;
        }
        dst[i] = L'\0';
    } else {
        dst[dst_cap - 1] = L'\0';
    }
}

void wdi_wtrim(wchar_t *s) {
    if (!s) return;
    size_t len = wcslen(s);
    while (len > 0 && iswspace(s[len - 1])) {
        s[--len] = L'\0';
    }
    size_t start = 0;
    while (s[start] && iswspace(s[start])) start++;
    if (start > 0) {
        memmove(s, s + start, (len - start + 1) * sizeof(wchar_t));
    }
}

int wdi_wcontains_ci(const wchar_t *haystack, const wchar_t *needle) {
    if (!needle || !needle[0]) return 1;
    if (!haystack || !haystack[0]) return 0;
    size_t nlen = wcslen(needle);
    for (const wchar_t *p = haystack; *p; p++) {
        size_t i = 0;
        while (i < nlen && p[i] && towlower(p[i]) == towlower(needle[i])) i++;
        if (i == nlen) return 1;
    }
    return 0;
}

int wdi_wstreq_ci(const wchar_t *a, const wchar_t *b) {
    if (!a && !b) return 1;
    if (!a || !b) return 0;
    return _wcsicmp(a, b) == 0;
}

wchar_t *wdi_wstrdup(const wchar_t *s) {
    if (!s) s = L"";
    size_t n = wcslen(s);
    wchar_t *p = (wchar_t *)malloc((n + 1) * sizeof(wchar_t));
    if (!p) return NULL;
    memcpy(p, s, (n + 1) * sizeof(wchar_t));
    return p;
}

char *wdi_w_to_utf8(const wchar_t *w, size_t *out_len) {
    if (!w) w = L"";
    int need = WideCharToMultiByte(CP_UTF8, 0, w, -1, NULL, 0, NULL, NULL);
    if (need <= 0) return NULL;
    char *buf = (char *)malloc((size_t)need);
    if (!buf) return NULL;
    int got = WideCharToMultiByte(CP_UTF8, 0, w, -1, buf, need, NULL, NULL);
    if (got <= 0) { free(buf); return NULL; }
    if (out_len) *out_len = (size_t)(got - 1);
    return buf;
}

wchar_t *wdi_utf8_to_w(const char *s, size_t s_len, size_t *out_len) {
    if (!s || s_len == 0) {
        wchar_t *e = wdi_wstrdup(L"");
        if (out_len) *out_len = 0;
        return e;
    }
    /* Skip UTF-8 BOM */
    if (s_len >= 3 && (unsigned char)s[0] == 0xEF && (unsigned char)s[1] == 0xBB && (unsigned char)s[2] == 0xBF) {
        s += 3;
        s_len -= 3;
    }
    int need = MultiByteToWideChar(CP_UTF8, 0, s, (int)s_len, NULL, 0);
    if (need <= 0) {
        /* Fallback to ACP for legacy ANSI reports on XP */
        need = MultiByteToWideChar(CP_ACP, 0, s, (int)s_len, NULL, 0);
        if (need <= 0) return NULL;
        wchar_t *buf = (wchar_t *)malloc(((size_t)need + 1) * sizeof(wchar_t));
        if (!buf) return NULL;
        int got = MultiByteToWideChar(CP_ACP, 0, s, (int)s_len, buf, need);
        if (got < 0) got = 0;
        buf[got] = L'\0';
        if (out_len) *out_len = (size_t)got;
        return buf;
    }
    wchar_t *buf = (wchar_t *)malloc(((size_t)need + 1) * sizeof(wchar_t));
    if (!buf) return NULL;
    int got = MultiByteToWideChar(CP_UTF8, 0, s, (int)s_len, buf, need);
    if (got < 0) got = 0;
    buf[got] = L'\0';
    if (out_len) *out_len = (size_t)got;
    return buf;
}

void wdi_fmt_bytes(unsigned long long bytes, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    if (bytes >= 1000000000000ULL)
        _snwprintf(out, out_cap, L"%.2f TB (%.2f TiB)", bytes / 1e12, bytes / 1099511627776.0);
    else if (bytes >= 1000000000ULL)
        _snwprintf(out, out_cap, L"%.1f GB (%.1f GiB)", bytes / 1e9, bytes / 1073741824.0);
    else if (bytes >= 1048576ULL)
        _snwprintf(out, out_cap, L"%.1f MiB", bytes / 1048576.0);
    else if (bytes >= 1024ULL)
        _snwprintf(out, out_cap, L"%.1f KiB", bytes / 1024.0);
    else
        _snwprintf(out, out_cap, L"%I64u B", bytes);
    out[out_cap - 1] = L'\0';
}

static int is_digit_w(wchar_t c) { return c >= L'0' && c <= L'9'; }

void wdi_fmt_dmtf_date(const wchar_t *raw, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    if (!raw || !raw[0]) { out[0] = L'\0'; return; }
    size_t len = wcslen(raw);
    if (len >= 14 && (len == 14 || raw[14] == L'.')) {
        int digits = 1;
        for (int i = 0; i < 14; i++) {
            if (!is_digit_w(raw[i])) { digits = 0; break; }
        }
        if (digits) {
            int month = (raw[4] - L'0') * 10 + (raw[5] - L'0');
            int day = (raw[6] - L'0') * 10 + (raw[7] - L'0');
            if (month >= 1 && month <= 12 && day >= 1 && day <= 31) {
                if (wcsncmp(raw + 8, L"000000", 6) == 0) {
                    _snwprintf(out, out_cap, L"%.4s-%.2s-%.2s", raw, raw + 4, raw + 6);
                    out[out_cap - 1] = L'\0';
                    return;
                }
                const wchar_t *tz = NULL;
                for (size_t i = 14; i < len; i++) {
                    if (raw[i] == L'+' || raw[i] == L'-') { tz = raw + i; break; }
                }
                if (tz && is_digit_w(tz[1])) {
                    int off = _wtoi(tz + 1);
                    _snwprintf(out, out_cap, L"%.4s-%.2s-%.2s %.2s:%.2s:%.2s (%c%02d:%02d)",
                               raw, raw + 4, raw + 6, raw + 8, raw + 10, raw + 12,
                               tz[0], off / 60, off % 60);
                } else {
                    _snwprintf(out, out_cap, L"%.4s-%.2s-%.2s %.2s:%.2s:%.2s",
                               raw, raw + 4, raw + 6, raw + 8, raw + 10, raw + 12);
                }
                out[out_cap - 1] = L'\0';
                return;
            }
        }
    }
    wdi_wcopy(out, out_cap, raw);
}

void wdi_fmt_filetime_local(const FILETIME *ft, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    if (!ft || (ft->dwLowDateTime == 0 && ft->dwHighDateTime == 0)) {
        out[0] = L'\0';
        return;
    }
    FILETIME lft;
    SYSTEMTIME st;
    if (FileTimeToLocalFileTime(ft, &lft) && FileTimeToSystemTime(&lft, &st)) {
        _snwprintf(out, out_cap, L"%04u-%02u-%02u %02u:%02u:%02u",
                   st.wYear, st.wMonth, st.wDay, st.wHour, st.wMinute, st.wSecond);
        out[out_cap - 1] = L'\0';
    } else {
        out[0] = L'\0';
    }
}

void wdi_fmt_sys_time_iso(const SYSTEMTIME *st, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0 || !st) return;
    _snwprintf(out, out_cap, L"%04u.%02u.%02u-%02u.%02u.%02u",
               st->wYear, st->wMonth, st->wDay, st->wHour, st->wMinute, st->wSecond);
    out[out_cap - 1] = L'\0';
}

void wdi_normalize_os_product_name(const wchar_t *raw_prod, DWORD build_num, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    if (!raw_prod || !raw_prod[0]) { out[0] = L'\0'; return; }
    if (build_num >= 22000 && _wcsnicmp(raw_prod, L"Windows 10", 10) == 0) {
        _snwprintf(out, out_cap, L"Windows 11%s (Registry: %s)", raw_prod + 10, raw_prod);
        out[out_cap - 1] = L'\0';
        return;
    }
    wdi_wcopy(out, out_cap, raw_prod);
}

/* ================= Pure C FIPS 180-4 SHA-256 ================= */
static const uint32_t SHA256_K[64] = {
    0x428a2f98u,0x71374491u,0xb5c0fbcfu,0xe9b5dba5u,0x3956c25bu,0x59f111f1u,0x923f82a4u,0xab1c5ed5u,
    0xd807aa98u,0x12835b01u,0x243185beu,0x550c7dc3u,0x72be5d74u,0x80deb1feu,0x9bdc06a7u,0xc19bf174u,
    0xe49b69c1u,0xefbe4786u,0x0fc19dc6u,0x240ca1ccu,0x2de92c6fu,0x4a7484aau,0x5cb0a9dcu,0x76f988dau,
    0x983e5152u,0xa831c66du,0xb00327c8u,0xbf597fc7u,0xc6e00bf3u,0xd5a79147u,0x06ca6351u,0x14292967u,
    0x27b70a85u,0x2e1b2138u,0x4d2c6dfcu,0x53380d13u,0x650a7354u,0x766a0abbu,0x81c2c92eu,0x92722c85u,
    0xa2bfe8a1u,0xa81a664bu,0xc24b8b70u,0xc76c51a3u,0xd192e819u,0xd6990624u,0xf40e3585u,0x106aa070u,
    0x19a4c116u,0x1e376c08u,0x2748774cu,0x34b0bcb5u,0x391c0cb3u,0x4ed8aa4au,0x5b9cca4fu,0x682e6ff3u,
    0x748f82eeu,0x78a5636fu,0x84c87814u,0x8cc70208u,0x90befffau,0xa4506cebu,0xbef9a3f7u,0xc67178f2u
};

#define ROR32(x, n) (((x) >> (n)) | ((x) << (32 - (n))))

static void sha256_transform(WdiSha256Ctx *ctx, const uint8_t data[64]) {
    uint32_t m[64];
    for (int i = 0, j = 0; i < 16; i++, j += 4) {
        m[i] = ((uint32_t)data[j] << 24) | ((uint32_t)data[j + 1] << 16) |
               ((uint32_t)data[j + 2] << 8) | ((uint32_t)data[j + 3]);
    }
    for (int i = 16; i < 64; i++) {
        uint32_t s0 = ROR32(m[i - 15], 7) ^ ROR32(m[i - 15], 18) ^ (m[i - 15] >> 3);
        uint32_t s1 = ROR32(m[i - 2], 17) ^ ROR32(m[i - 2], 19) ^ (m[i - 2] >> 10);
        m[i] = m[i - 16] + s0 + m[i - 7] + s1;
    }
    uint32_t a = ctx->state[0], b = ctx->state[1], c = ctx->state[2], d = ctx->state[3];
    uint32_t e = ctx->state[4], f = ctx->state[5], g = ctx->state[6], h = ctx->state[7];
    for (int i = 0; i < 64; i++) {
        uint32_t S1 = ROR32(e, 6) ^ ROR32(e, 11) ^ ROR32(e, 25);
        uint32_t ch = (e & f) ^ ((~e) & g);
        uint32_t t1 = h + S1 + ch + SHA256_K[i] + m[i];
        uint32_t S0 = ROR32(a, 2) ^ ROR32(a, 13) ^ ROR32(a, 22);
        uint32_t maj = (a & b) ^ (a & c) ^ (b & c);
        uint32_t t2 = S0 + maj;
        h = g; g = f; f = e; e = d + t1;
        d = c; c = b; b = a; a = t1 + t2;
    }
    ctx->state[0] += a; ctx->state[1] += b; ctx->state[2] += c; ctx->state[3] += d;
    ctx->state[4] += e; ctx->state[5] += f; ctx->state[6] += g; ctx->state[7] += h;
}

void wdi_sha256_init(WdiSha256Ctx *ctx) {
    ctx->datalen = 0;
    ctx->bitlen = 0;
    ctx->state[0] = 0x6a09e667u; ctx->state[1] = 0xbb67ae85u;
    ctx->state[2] = 0x3c6ef372u; ctx->state[3] = 0xa54ff53au;
    ctx->state[4] = 0x510e527fu; ctx->state[5] = 0x9b05688cu;
    ctx->state[6] = 0x1f83d9abu; ctx->state[7] = 0x5be0cd19u;
}

void wdi_sha256_update(WdiSha256Ctx *ctx, const uint8_t *data, size_t len) {
    for (size_t i = 0; i < len; i++) {
        ctx->data[ctx->datalen++] = data[i];
        if (ctx->datalen == 64) {
            sha256_transform(ctx, ctx->data);
            ctx->bitlen += 512;
            ctx->datalen = 0;
        }
    }
}

void wdi_sha256_final(WdiSha256Ctx *ctx, uint8_t digest[32]) {
    size_t i = ctx->datalen;
    if (ctx->datalen < 56) {
        ctx->data[i++] = 0x80;
        while (i < 56) ctx->data[i++] = 0x00;
    } else {
        ctx->data[i++] = 0x80;
        while (i < 64) ctx->data[i++] = 0x00;
        sha256_transform(ctx, ctx->data);
        memset(ctx->data, 0, 56);
    }
    ctx->bitlen += (uint64_t)ctx->datalen * 8ULL;
    for (int k = 0; k < 8; k++) {
        ctx->data[63 - k] = (uint8_t)(ctx->bitlen >> (k * 8));
    }
    sha256_transform(ctx, ctx->data);
    for (int k = 0; k < 4; k++) {
        for (int j = 0; j < 8; j++) {
            digest[j * 4 + k] = (uint8_t)((ctx->state[j] >> (24 - k * 8)) & 0xFFu);
        }
    }
}

void wdi_sha256_hex_buf(const uint8_t *data, size_t len, wchar_t out_hex[65]) {
    static const wchar_t HEX[] = L"0123456789abcdef";
    WdiSha256Ctx ctx;
    uint8_t dig[32];
    wdi_sha256_init(&ctx);
    if (data && len > 0) wdi_sha256_update(&ctx, data, len);
    wdi_sha256_final(&ctx, dig);
    for (int i = 0; i < 32; i++) {
        out_hex[i * 2] = HEX[(dig[i] >> 4) & 0xF];
        out_hex[i * 2 + 1] = HEX[dig[i] & 0xF];
    }
    out_hex[64] = L'\0';
}

int wdi_sha256_hex_file(const wchar_t *path, wchar_t out_hex[65]) {
    static const wchar_t HEX[] = L"0123456789abcdef";
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                           NULL, OPEN_EXISTING, FILE_FLAG_SEQUENTIAL_SCAN, NULL);
    if (h == INVALID_HANDLE_VALUE) { out_hex[0] = L'\0'; return 0; }
    WdiSha256Ctx ctx;
    wdi_sha256_init(&ctx);
    uint8_t buf[16384];
    DWORD got = 0;
    BOOL ok = TRUE;
    while ((ok = ReadFile(h, buf, sizeof(buf), &got, NULL)) && got > 0) {
        wdi_sha256_update(&ctx, buf, got);
    }
    CloseHandle(h);
    if (!ok) { out_hex[0] = L'\0'; return 0; }
    uint8_t dig[32];
    wdi_sha256_final(&ctx, dig);
    for (int i = 0; i < 32; i++) {
        out_hex[i * 2] = HEX[(dig[i] >> 4) & 0xF];
        out_hex[i * 2 + 1] = HEX[dig[i] & 0xF];
    }
    out_hex[64] = L'\0';
    return 1;
}

/* ================= Path & ReparsePoint Safety ================= */
static void normalize_full_path(const wchar_t *in, wchar_t *out, size_t out_cap) {
    wchar_t tmp[MAX_PATH * 2];
    DWORD n = GetFullPathNameW(in, MAX_PATH * 2, tmp, NULL);
    if (n == 0 || n >= MAX_PATH * 2) {
        wdi_wcopy(out, out_cap, in);
    } else {
        /* Strip \\?\ prefix for comparison */
        const wchar_t *p = tmp;
        if (_wcsnicmp(p, L"\\\\?\\UNC\\", 8) == 0) {
            _snwprintf(out, out_cap, L"\\\\%s", p + 8);
            out[out_cap - 1] = L'\0';
        } else if (_wcsnicmp(p, L"\\\\?\\", 4) == 0) {
            wdi_wcopy(out, out_cap, p + 4);
        } else {
            wdi_wcopy(out, out_cap, p);
        }
    }
    for (size_t i = 0; out[i]; i++) {
        if (out[i] == L'/') out[i] = L'\\';
    }
    size_t len = wcslen(out);
    while (len > 3 && out[len - 1] == L'\\') out[--len] = L'\0';

    /* Expand 8.3 short segments (e.g. from GetTempPathW) so root & GetFinalPathNameByHandleW match
       even when the target leaf file/subdirectory does not exist yet. */
    wchar_t probe[MAX_PATH * 2], long_buf[MAX_PATH * 2];
    wdi_wcopy(probe, MAX_PATH * 2, out);
    DWORD ln = GetLongPathNameW(probe, long_buf, MAX_PATH * 2);
    if (ln > 0 && ln < MAX_PATH * 2) {
        wdi_wcopy(out, out_cap, long_buf);
    } else {
        size_t split = wcslen(probe);
        while (split > 3) {
            while (split > 3 && probe[split - 1] != L'\\') split--;
            if (split <= 3) break;
            size_t cut = split - 1;
            if (cut == 2 && probe[1] == L':') break;
            probe[cut] = L'\0';
            ln = GetLongPathNameW(probe, long_buf, MAX_PATH * 2);
            if (ln > 0 && ln < MAX_PATH * 2) {
                size_t slen = wcslen(out + cut);
                if ((size_t)ln + slen < out_cap) {
                    wchar_t combined[MAX_PATH * 2];
                    _snwprintf(combined, MAX_PATH * 2, L"%s%s", long_buf, out + cut);
                    combined[MAX_PATH * 2 - 1] = L'\0';
                    wdi_wcopy(out, out_cap, combined);
                }
                break;
            }
            split = cut;
        }
    }
    for (size_t i = 0; out[i]; i++) {
        if (out[i] == L'/') out[i] = L'\\';
    }
    len = wcslen(out);
    while (len > 3 && out[len - 1] == L'\\') out[--len] = L'\0';
}

int wdi_path_is_inside_root(const wchar_t *root_dir, const wchar_t *target_path) {
    if (!root_dir || !root_dir[0] || !target_path || !target_path[0]) return 0;
    wchar_t r[MAX_PATH * 2], t[MAX_PATH * 2];
    normalize_full_path(root_dir, r, MAX_PATH * 2);
    normalize_full_path(target_path, t, MAX_PATH * 2);
    size_t rlen = wcslen(r);
    if (rlen == 0) return 0;
    if (_wcsnicmp(t, r, rlen) != 0) return 0;
    if (t[rlen] == L'\0') return 1;
    if (r[rlen - 1] == L'\\') return 1;
    return t[rlen] == L'\\';
}

int wdi_path_has_reparse_in_chain(const wchar_t *root_dir, const wchar_t *target_path) {
    wchar_t r[MAX_PATH * 2], t[MAX_PATH * 2];
    normalize_full_path(root_dir, r, MAX_PATH * 2);
    normalize_full_path(target_path, t, MAX_PATH * 2);
    if (!wdi_path_is_inside_root(r, t)) return 1; /* Treat out-of-root as unsafe */

    DWORD ra = GetFileAttributesW(r);
    if (ra != INVALID_FILE_ATTRIBUTES && (ra & FILE_ATTRIBUTE_REPARSE_POINT)) return 1;

    size_t rlen = wcslen(r);
    wchar_t cur[MAX_PATH * 2];
    wdi_wcopy(cur, MAX_PATH * 2, r);
    const wchar_t *p = t + rlen;
    while (*p == L'\\') p++;
    while (*p) {
        size_t clen = wcslen(cur);
        if (clen > 0 && cur[clen - 1] != L'\\' && clen + 1 < MAX_PATH * 2) {
            cur[clen++] = L'\\';
            cur[clen] = L'\0';
        }
        while (*p && *p != L'\\' && clen + 1 < MAX_PATH * 2) {
            cur[clen++] = *p++;
        }
        cur[clen] = L'\0';
        DWORD attr = GetFileAttributesW(cur);
        if (attr != INVALID_FILE_ATTRIBUTES && (attr & FILE_ATTRIBUTE_REPARSE_POINT)) {
            return 1;
        }
        while (*p == L'\\') p++;
    }
    return 0;
}

typedef DWORD (WINAPI *PFN_GetFinalPathNameByHandleW)(HANDLE, LPWSTR, DWORD, DWORD);

static int verify_handle_final_path(HANDLE h, const wchar_t *root_dir) {
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    if (!k32) return 1;
    PFN_GetFinalPathNameByHandleW fn = (PFN_GetFinalPathNameByHandleW)(void *)GetProcAddress(k32, "GetFinalPathNameByHandleW");
    if (!fn) return 1; /* Windows XP: API absent; pre-open chain reparse check already ran */
    wchar_t final_buf[MAX_PATH * 2];
    DWORD n = fn(h, final_buf, MAX_PATH * 2, 0);
    if (n == 0 || n >= MAX_PATH * 2) return 0;
    return wdi_path_is_inside_root(root_dir, final_buf);
}

int wdi_safe_open_read_file_in_root(const wchar_t *root_dir, const wchar_t *target_path,
                                    HANDLE *out_handle, wchar_t *err_buf, size_t err_cap) {
    if (out_handle) *out_handle = INVALID_HANDLE_VALUE;
    if (!wdi_path_is_inside_root(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: path escapes portable root");
        return 0;
    }
    if (wdi_path_has_reparse_in_chain(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: Junction/Symlink (ReparsePoint) detected in path chain");
        return 0;
    }
    HANDLE h = CreateFileW(target_path, GENERIC_READ, FILE_SHARE_READ,
                           NULL, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (h == INVALID_HANDLE_VALUE) {
        _snwprintf(err_buf, err_cap, L"Open failed (Win32=%lu)", GetLastError());
        err_buf[err_cap - 1] = L'\0';
        return 0;
    }
    BY_HANDLE_FILE_INFORMATION info;
    if (!GetFileInformationByHandle(h, &info) || (info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) {
        CloseHandle(h);
        wdi_wcopy(err_buf, err_cap, L"Blocked: opened target is a ReparsePoint");
        return 0;
    }
    if (!verify_handle_final_path(h, root_dir)) {
        CloseHandle(h);
        wdi_wcopy(err_buf, err_cap, L"Blocked: final handle path escapes portable root");
        return 0;
    }
    if (out_handle) *out_handle = h;
    else CloseHandle(h);
    return 1;
}

typedef BOOL (WINAPI *PFN_SetFileInformationByHandle)(HANDLE, int, LPVOID, DWORD);

int wdi_safe_delete_file_in_root(const wchar_t *root_dir, const wchar_t *target_path,
                                 wchar_t *err_buf, size_t err_cap) {
    if (err_buf && err_cap) err_buf[0] = L'\0';
    if (!wdi_path_is_inside_root(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: path escapes portable root");
        return 0;
    }
    if (wdi_path_has_reparse_in_chain(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: Junction/Symlink (ReparsePoint) detected in path chain");
        return 0;
    }

    /* Vista+: open with DELETE access & delete directly via handle (zero close-then-delete TOCTOU!). */
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    PFN_SetFileInformationByHandle pSetInfo = k32
        ? (PFN_SetFileInformationByHandle)(void *)GetProcAddress(k32, "SetFileInformationByHandle")
        : NULL;
    if (pSetInfo) {
        HANDLE h = CreateFileW(target_path, DELETE | FILE_READ_ATTRIBUTES,
                               FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE,
                               NULL, OPEN_EXISTING, FILE_FLAG_OPEN_REPARSE_POINT, NULL);
        if (h == INVALID_HANDLE_VALUE) {
            DWORD e = GetLastError();
            _snwprintf(err_buf, err_cap, L"Open for delete failed (Win32=%lu)", e);
            err_buf[err_cap - 1] = L'\0';
            return 0;
        }
        BY_HANDLE_FILE_INFORMATION info;
        if (!GetFileInformationByHandle(h, &info) || (info.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) {
            CloseHandle(h);
            wdi_wcopy(err_buf, err_cap, L"Blocked: opened target is a ReparsePoint");
            return 0;
        }
        if (!verify_handle_final_path(h, root_dir)) {
            CloseHandle(h);
            wdi_wcopy(err_buf, err_cap, L"Blocked: final handle path escapes portable root");
            return 0;
        }
        unsigned char disp = 1; /* FILE_DISPOSITION_INFO.DeleteFile = TRUE */
        BOOL ok = pSetInfo(h, 4 /* FileDispositionInfo */, &disp, 1);
        DWORD e = ok ? 0 : GetLastError();
        CloseHandle(h);
        if (!ok) {
            _snwprintf(err_buf, err_cap, L"Delete-by-handle failed (Win32=%lu)", e);
            err_buf[err_cap - 1] = L'\0';
            return 0;
        }
        return 1;
    }

    /* Windows XP fallback (no SetFileInformationByHandle): verify handle, re-check chain, DeleteFileW */
    HANDLE h = INVALID_HANDLE_VALUE;
    if (!wdi_safe_open_read_file_in_root(root_dir, target_path, &h, err_buf, err_cap)) {
        return 0;
    }
    CloseHandle(h);
    if (wdi_path_has_reparse_in_chain(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: ReparsePoint appeared before delete");
        return 0;
    }
    if (!DeleteFileW(target_path)) {
        _snwprintf(err_buf, err_cap, L"Delete failed (Win32=%lu)", GetLastError());
        err_buf[err_cap - 1] = L'\0';
        return 0;
    }
    return 1;
}

void wdi_sanitize_filename_token(const wchar_t *in, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    if (!in || !in[0]) { wdi_wcopy(out, out_cap, L"UNKNOWN-HOST"); return; }
    size_t j = 0;
    for (size_t i = 0; in[i] && j + 1 < out_cap; i++) {
        wchar_t c = in[i];
        if (c == L'\\' || c == L'/' || c == L':' || c == L'*' || c == L'?' ||
            c == L'"' || c == L'<' || c == L'>' || c == L'|' || iswspace(c) || c < 32) {
            out[j++] = L'_';
        } else {
            out[j++] = c;
        }
    }
    out[j] = L'\0';
    if (j == 0) wdi_wcopy(out, out_cap, L"UNKNOWN-HOST");
}

/* ================= Registry Helpers ================= */
int wdi_reg_read_str(HKEY root, const wchar_t *subkey, const wchar_t *value_name,
                     REGSAM view_flag, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return 0;
    out[0] = L'\0';
    HKEY hk = NULL;
    LONG rc = RegOpenKeyExW(root, subkey, 0, KEY_READ | view_flag, &hk);
    if (rc != ERROR_SUCCESS && view_flag != 0) {
        rc = RegOpenKeyExW(root, subkey, 0, KEY_READ, &hk);
    }
    if (rc != ERROR_SUCCESS || !hk) return 0;

    DWORD type = 0;
    DWORD cb = (DWORD)((out_cap - 1) * sizeof(wchar_t));
    rc = RegQueryValueExW(hk, value_name, NULL, &type, (LPBYTE)out, &cb);
    RegCloseKey(hk);
    if (rc != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ && type != REG_MULTI_SZ)) {
        out[0] = L'\0';
        return 0;
    }
    size_t chars = cb / sizeof(wchar_t);
    if (chars >= out_cap) chars = out_cap - 1;
    out[chars] = L'\0';
    if (type == REG_MULTI_SZ) {
        /* Join embedded nulls with "; " */
        for (size_t i = 0; i + 1 < chars; i++) {
            if (out[i] == L'\0') {
                if (out[i + 1] == L'\0') break;
                out[i] = L';';
            }
        }
    }
    wdi_wtrim(out);
    return 1;
}

int wdi_reg_read_dword(HKEY root, const wchar_t *subkey, const wchar_t *value_name,
                       REGSAM view_flag, DWORD *out_val) {
    if (!out_val) return 0;
    *out_val = 0;
    HKEY hk = NULL;
    LONG rc = RegOpenKeyExW(root, subkey, 0, KEY_READ | view_flag, &hk);
    if (rc != ERROR_SUCCESS && view_flag != 0) {
        rc = RegOpenKeyExW(root, subkey, 0, KEY_READ, &hk);
    }
    if (rc != ERROR_SUCCESS || !hk) return 0;
    DWORD type = 0, val = 0, cb = sizeof(val);
    rc = RegQueryValueExW(hk, value_name, NULL, &type, (LPBYTE)&val, &cb);
    RegCloseKey(hk);
    if (rc != ERROR_SUCCESS || type != REG_DWORD) return 0;
    *out_val = val;
    return 1;
}

/* ================= Real OS Version & Elevation ================= */
typedef LONG (WINAPI *PFN_RtlGetVersion)(PRTL_OSVERSIONINFOW);
typedef BOOL (WINAPI *PFN_IsWow64Process)(HANDLE, PBOOL);

void wdi_get_real_os_version(WdiOsVersion *out) {
    memset(out, 0, sizeof(*out));
    OSVERSIONINFOW ovi;
    memset(&ovi, 0, sizeof(ovi));
    ovi.dwOSVersionInfoSize = sizeof(ovi);

    HMODULE ntdll = GetModuleHandleW(L"ntdll.dll");
    PFN_RtlGetVersion pRtl = ntdll ? (PFN_RtlGetVersion)(void *)GetProcAddress(ntdll, "RtlGetVersion") : NULL;
    if (pRtl && pRtl((PRTL_OSVERSIONINFOW)&ovi) == 0) {
        out->major = ovi.dwMajorVersion;
        out->minor = ovi.dwMinorVersion;
        out->build = ovi.dwBuildNumber;
        out->platform_id = ovi.dwPlatformId;
        wdi_wcopy(out->csd, 128, ovi.szCSDVersion);
    } else if (GetVersionExW(&ovi)) {
        out->major = ovi.dwMajorVersion;
        out->minor = ovi.dwMinorVersion;
        out->build = ovi.dwBuildNumber;
        out->platform_id = ovi.dwPlatformId;
        wdi_wcopy(out->csd, 128, ovi.szCSDVersion);
    }

    BOOL wow64 = FALSE;
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    PFN_IsWow64Process pWow = k32 ? (PFN_IsWow64Process)(void *)GetProcAddress(k32, "IsWow64Process") : NULL;
    if (pWow && pWow(GetCurrentProcess(), &wow64) && wow64) {
        out->is_64bit_os = 1;
    } else {
        out->is_64bit_os = (sizeof(void *) == 8);
    }
}

int wdi_is_process_elevated(void) {
    /* On XP, check Administrators group membership; on Vista+, check TokenElevation (20) */
    WdiOsVersion ov;
    wdi_get_real_os_version(&ov);
    HANDLE tok = NULL;
    if (!OpenProcessToken(GetCurrentProcess(), TOKEN_QUERY, &tok)) return 0;

    int elevated = 0;
    if (ov.major >= 6) {
        DWORD val = 0, cb = 0;
        if (GetTokenInformation(tok, (TOKEN_INFORMATION_CLASS)20 /* TokenElevation */, &val, sizeof(val), &cb)) {
            elevated = (val != 0);
        }
    } else {
        SID_IDENTIFIER_AUTHORITY ntAuth = SECURITY_NT_AUTHORITY;
        PSID adminSid = NULL;
        if (AllocateAndInitializeSid(&ntAuth, 2, SECURITY_BUILTIN_DOMAIN_RID,
                                     DOMAIN_ALIAS_RID_ADMINS, 0, 0, 0, 0, 0, 0, &adminSid)) {
            BOOL isMember = FALSE;
            if (CheckTokenMembership(NULL, adminSid, &isMember)) {
                elevated = isMember ? 1 : 0;
            }
            FreeSid(adminSid);
        }
    }
    CloseHandle(tok);
    return elevated;
}

static void compute_sha256_bom_utf8(const uint8_t *bom, const char *u8, size_t u8len, wchar_t out_sha256[65]) {
    WdiSha256Ctx ctx;
    uint8_t dig[32];
    static const wchar_t HEX[] = L"0123456789abcdef";
    wdi_sha256_init(&ctx);
    wdi_sha256_update(&ctx, bom, 3);
    if (u8len > 0) wdi_sha256_update(&ctx, (const uint8_t *)u8, u8len);
    wdi_sha256_final(&ctx, dig);
    for (int i = 0; i < 32; i++) {
        out_sha256[i * 2] = HEX[(dig[i] >> 4) & 0xF];
        out_sha256[i * 2 + 1] = HEX[dig[i] & 0xF];
    }
    out_sha256[64] = L'\0';
}

int wdi_write_utf8_bom_file(const wchar_t *path, const wchar_t *text, wchar_t out_sha256[65]) {
    size_t u8len = 0;
    char *u8 = wdi_w_to_utf8(text, &u8len);
    if (!u8) return 0;
    HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
    if (h == INVALID_HANDLE_VALUE) { free(u8); return 0; }
    static const uint8_t BOM[3] = { 0xEF, 0xBB, 0xBF };
    DWORD written = 0;
    BOOL ok = WriteFile(h, BOM, 3, &written, NULL) && written == 3;
    if (ok && u8len > 0) {
        size_t pos = 0;
        while (pos < u8len) {
            DWORD chunk = (u8len - pos > 65536) ? 65536u : (DWORD)(u8len - pos);
            if (!WriteFile(h, u8 + pos, chunk, &written, NULL) || written != chunk) { ok = FALSE; break; }
            pos += chunk;
        }
    }
    if (ok && !FlushFileBuffers(h)) ok = FALSE;
    CloseHandle(h);
    if (ok && out_sha256) compute_sha256_bom_utf8(BOM, u8, u8len, out_sha256);
    free(u8);
    return ok ? 1 : 0;
}

int wdi_write_utf8_bom_file_atomic_in_root(const wchar_t *root_dir, const wchar_t *target_path,
                                            const wchar_t *text, wchar_t out_sha256[65],
                                            wchar_t *err_buf, size_t err_cap) {
    if (err_buf && err_cap) err_buf[0] = L'\0';
    if (!wdi_path_is_inside_root(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: output path escapes portable root");
        return 0;
    }
    if (wdi_path_has_reparse_in_chain(root_dir, target_path)) {
        wdi_wcopy(err_buf, err_cap, L"Blocked: Junction/Symlink (ReparsePoint) detected in output path chain");
        return 0;
    }

    size_t u8len = 0;
    char *u8 = wdi_w_to_utf8(text, &u8len);
    if (!u8) {
        wdi_wcopy(err_buf, err_cap, L"UTF-8 encoding failed");
        return 0;
    }

    wchar_t tmp_path[MAX_PATH];
    static LONG g_tmp_seq = 0;
    LONG seq = InterlockedIncrement(&g_tmp_seq);
    _snwprintf(tmp_path, MAX_PATH, L"%s.wdi_tmp.%lu.%lu.%ld",
               target_path, (unsigned long)GetCurrentProcessId(), (unsigned long)GetTickCount(), seq);
    tmp_path[MAX_PATH - 1] = L'\0';
    if (wcslen(tmp_path) >= MAX_PATH - 2) {
        /* Shorter fallback temp name if target path is near MAX_PATH */
        wchar_t dir[MAX_PATH]; wdi_wcopy(dir, MAX_PATH, target_path);
        wchar_t *sl = wcsrchr(dir, L'\\');
        if (sl) *sl = L'\0';
        _snwprintf(tmp_path, MAX_PATH, L"%s\\~w%lu_%ld.tmp", dir, (unsigned long)GetCurrentProcessId(), seq);
        tmp_path[MAX_PATH - 1] = L'\0';
    }
    if (!wdi_path_is_inside_root(root_dir, tmp_path) || wdi_path_has_reparse_in_chain(root_dir, tmp_path)) {
        free(u8);
        wdi_wcopy(err_buf, err_cap, L"Blocked: temp path escapes root or contains ReparsePoint");
        return 0;
    }

    HANDLE h = CreateFileW(tmp_path, GENERIC_WRITE | GENERIC_READ | DELETE, 0, NULL, CREATE_NEW,
                           FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (h == INVALID_HANDLE_VALUE) {
        /* Fallback for filesystems/modes denying DELETE on CREATE_NEW */
        h = CreateFileW(tmp_path, GENERIC_WRITE | GENERIC_READ, 0, NULL, CREATE_NEW,
                        FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    }
    if (h == INVALID_HANDLE_VALUE) {
        DWORD e = GetLastError();
        free(u8);
        _snwprintf(err_buf, err_cap, L"Create temp file failed (Win32=%lu)", e);
        err_buf[err_cap - 1] = L'\0';
        return 0;
    }
    BY_HANDLE_FILE_INFORMATION ti;
    if (!GetFileInformationByHandle(h, &ti) || (ti.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT) ||
        !verify_handle_final_path(h, root_dir)) {
        CloseHandle(h);
        free(u8);
        wdi_wcopy(err_buf, err_cap, L"Blocked: temp file handle escapes portable root or is ReparsePoint");
        return 0;
    }

    static const uint8_t BOM[3] = { 0xEF, 0xBB, 0xBF };
    DWORD written = 0, io_err = 0;
    BOOL ok = WriteFile(h, BOM, 3, &written, NULL) && written == 3;
    if (!ok) io_err = GetLastError();
    if (ok && u8len > 0) {
        size_t pos = 0;
        while (pos < u8len) {
            DWORD chunk = (u8len - pos > 65536) ? 65536u : (DWORD)(u8len - pos);
            if (!WriteFile(h, u8 + pos, chunk, &written, NULL) || written != chunk) {
                io_err = GetLastError(); ok = FALSE; break;
            }
            pos += chunk;
        }
    }
    if (ok && !FlushFileBuffers(h)) { io_err = GetLastError(); ok = FALSE; }

    if (!ok) {
        CloseHandle(h);
        DeleteFileW(tmp_path);
        free(u8);
        _snwprintf(err_buf, err_cap, L"Write/flush temp file failed (Win32=%lu)", io_err);
        err_buf[err_cap - 1] = L'\0';
        return 0;
    }

    if (wdi_path_has_reparse_in_chain(root_dir, target_path) || wdi_path_has_reparse_in_chain(root_dir, tmp_path)) {
        CloseHandle(h);
        DeleteFileW(tmp_path);
        free(u8);
        wdi_wcopy(err_buf, err_cap, L"Blocked: ReparsePoint appeared before atomic replace");
        return 0;
    }

    /* Vista+: rename via exclusively held temp handle (FileRenameInfo = 3) to close close-then-move TOCTOU! */
    int renamed = 0;
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    PFN_SetFileInformationByHandle pSetInfo = k32
        ? (PFN_SetFileInformationByHandle)(void *)GetProcAddress(k32, "SetFileInformationByHandle")
        : NULL;
    if (pSetInfo) {
        typedef struct {
            BOOL   ReplaceIfExists;
            HANDLE RootDirectory;
            DWORD  FileNameLength;
            WCHAR  FileName[1];
        } WDI_FILE_RENAME_INFO;
        size_t tlen = wcslen(target_path);
        size_t ri_sz = offsetof(WDI_FILE_RENAME_INFO, FileName) + (tlen + 1) * sizeof(WCHAR);
        WDI_FILE_RENAME_INFO *ri = (WDI_FILE_RENAME_INFO *)calloc(1, ri_sz);
        if (ri) {
            ri->ReplaceIfExists = FALSE;
            ri->RootDirectory = NULL;
            ri->FileNameLength = (DWORD)(tlen * sizeof(WCHAR));
            memcpy(ri->FileName, target_path, (tlen + 1) * sizeof(WCHAR));
            if (pSetInfo(h, 3 /* FileRenameInfo */, ri, (DWORD)ri_sz)) {
                if (verify_handle_final_path(h, root_dir)) {
                    renamed = 1;
                }
            }
            free(ri);
        }
    }
    CloseHandle(h);

    if (!renamed) {
        if (wdi_path_has_reparse_in_chain(root_dir, target_path) || wdi_path_has_reparse_in_chain(root_dir, tmp_path)) {
            DeleteFileW(tmp_path);
            free(u8);
            wdi_wcopy(err_buf, err_cap, L"Blocked: ReparsePoint appeared before fallback replace");
            return 0;
        }
        if (!MoveFileExW(tmp_path, target_path, MOVEFILE_WRITE_THROUGH)) {
            DWORD e = GetLastError();
            DeleteFileW(tmp_path);
            free(u8);
            _snwprintf(err_buf, err_cap, L"Atomic replace failed (Win32=%lu)", e);
            err_buf[err_cap - 1] = L'\0';
            return 0;
        }
    }
    if (out_sha256) compute_sha256_bom_utf8(BOM, u8, u8len, out_sha256);
    free(u8);
    return 1;
}

int wdi_read_text_file_from_handle(HANDLE h, wchar_t **out_text, size_t *out_len, DWORD *out_err) {
    if (out_text) *out_text = NULL;
    if (out_len) *out_len = 0;
    if (out_err) *out_err = 0;
    if (!h || h == INVALID_HANDLE_VALUE) {
        if (out_err) *out_err = ERROR_INVALID_HANDLE;
        return 0;
    }
    LARGE_INTEGER zero; zero.QuadPart = 0;
    SetFilePointerEx(h, zero, NULL, FILE_BEGIN);
    LARGE_INTEGER li;
    if (!GetFileSizeEx(h, &li) || li.QuadPart < 0 || li.QuadPart > 32 * 1024 * 1024) {
        if (out_err) *out_err = ERROR_FILE_TOO_LARGE;
        return 0;
    }
    size_t sz = (size_t)li.QuadPart;
    char *raw = (char *)malloc(sz + 2);
    if (!raw) { if (out_err) *out_err = ERROR_NOT_ENOUGH_MEMORY; return 0; }
    size_t pos = 0;
    while (pos < sz) {
        DWORD chunk = (sz - pos > 65536) ? 65536u : (DWORD)(sz - pos);
        DWORD got = 0;
        if (!ReadFile(h, raw + pos, chunk, &got, NULL)) {
            if (out_err) *out_err = GetLastError();
            free(raw);
            return 0;
        }
        if (got == 0) break;
        pos += got;
    }
    raw[pos] = '\0';
    raw[pos + 1] = '\0';
    wchar_t *w = wdi_utf8_to_w(raw, pos, out_len);
    free(raw);
    if (!w) {
        if (out_err) *out_err = ERROR_NO_UNICODE_TRANSLATION;
        return 0;
    }
    if (out_text) *out_text = w;
    else free(w);
    return 1;
}

int wdi_read_text_file_auto(const wchar_t *path, wchar_t **out_text, size_t *out_len, DWORD *out_err) {
    if (out_text) *out_text = NULL;
    if (out_len) *out_len = 0;
    if (out_err) *out_err = 0;
    HANDLE h = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE,
                           NULL, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL | FILE_FLAG_OPEN_REPARSE_POINT, NULL);
    if (h == INVALID_HANDLE_VALUE) {
        if (out_err) *out_err = GetLastError();
        return 0;
    }
    BY_HANDLE_FILE_INFORMATION fi;
    if (!GetFileInformationByHandle(h, &fi) || (fi.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) {
        CloseHandle(h);
        if (out_err) *out_err = ERROR_ACCESS_DENIED;
        return 0;
    }
    int ok = wdi_read_text_file_from_handle(h, out_text, out_len, out_err);
    CloseHandle(h);
    return ok;
}

void wdi_format_win32_error(DWORD err, int is_en, wchar_t *out, size_t out_cap) {
    if (!out || out_cap == 0) return;
    switch (err) {
        case ERROR_FILE_NOT_FOUND:
            _snwprintf(out, out_cap, is_en ? L"File not found (Win32=2)" : L"\x627E\x4E0D\x5230\x6307\x5B9A\x6587\x4EF6 (Win32=2)");
            break;
        case ERROR_PATH_NOT_FOUND:
            _snwprintf(out, out_cap, is_en ? L"Directory or path not found (Win32=3)" : L"\x627E\x4E0D\x5230\x6307\x5B9A\x76EE\x5F55\x6216\x8DEF\x5F84 (Win32=3)");
            break;
        case ERROR_ACCESS_DENIED:
            _snwprintf(out, out_cap, is_en ? L"Access denied — check permissions or run as Administrator (Win32=5)" : L"\x8BBF\x95EE\x88AB\x62D2\x7EDD\xFF0C\x8BF7\x68C0\x67E5\x6743\x9650\x6216\x4EE5\x7BA1\x7406\x5458\x8EAB\x4EFD\x8FD0\x884C (Win32=5)");
            break;
        case ERROR_SHARING_VIOLATION:
            _snwprintf(out, out_cap, is_en ? L"File is in use by another program (Win32=32)" : L"\x6587\x4EF6\x6B63\x88AB\x5176\x4ED6\x7A0B\x5E8F\x5360\x7528\xFF0C\x8BF7\x5148\x5173\x95ED\x540E\x91CD\x8BD5 (Win32=32)");
            break;
        case ERROR_FILE_TOO_LARGE:
            _snwprintf(out, out_cap, is_en ? L"File exceeds 32 MiB safe read limit (Win32=223)" : L"\x6587\x4EF6\x8D85\x8FC7 32 MiB \x5B89\x5168\x8BFB\x53D6\x4E0A\x9650 (Win32=223)");
            break;
        case ERROR_NO_UNICODE_TRANSLATION:
            _snwprintf(out, out_cap, is_en ? L"Unsupported text encoding (Win32=1113)" : L"\x6587\x672C\x7F16\x7801\x65E0\x6CD5\x8BC6\x522B (Win32=1113)");
            break;
        default:
            _snwprintf(out, out_cap, is_en ? L"File operation failed (Win32=%lu)" : L"\x6587\x4EF6\x64CD\x4F5C\x5931\x8D25 (Win32=%lu)", (unsigned long)err);
            break;
    }
    out[out_cap - 1] = L'\0';
}
