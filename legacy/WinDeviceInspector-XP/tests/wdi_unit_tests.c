#include "wdi_str.h"
#include "wdi_model.h"
#include "wdi_collect.h"
#include "wdi_report.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int g_pass = 0, g_fail = 0;

#define EXPECT(cond, name) do { \
    if (cond) { g_pass++; printf("[PASS] %s\n", name); } \
    else { g_fail++; printf("[FAIL] %s (line %d)\n", name, __LINE__); } \
} while (0)

static void test_sha256(void) {
    wchar_t hex[65];
    wdi_sha256_hex_buf((const uint8_t *)"", 0, hex);
    EXPECT(wcscmp(hex, L"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855") == 0, "SHA-256 empty NIST vector");
    wdi_sha256_hex_buf((const uint8_t *)"abc", 3, hex);
    EXPECT(wcscmp(hex, L"ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") == 0, "SHA-256 'abc' NIST vector");
}

static void test_dmtf_and_os_norm(void) {
    wchar_t out[160];
    wdi_fmt_dmtf_date(L"20261215085345.689455-300", out, 160);
    EXPECT(wcscmp(out, L"2026-12-15 08:53:45 (-05:00)") == 0, "DMTF negative offset");
    wdi_fmt_dmtf_date(L"20230310000000.000000+000", out, 160);
    EXPECT(wcscmp(out, L"2023-03-10") == 0, "DMTF date-only");
    wdi_fmt_dmtf_date(L"20060621000000.******+***", out, 160);
    EXPECT(wcscmp(out, L"2006-06-21") == 0, "DMTF wildcard");
    wdi_fmt_dmtf_date(L"123456789012345", out, 160);
    EXPECT(wcscmp(out, L"123456789012345") == 0, "DMTF rejects non-date digits");

    wdi_normalize_os_product_name(L"Windows 10 Home China", 22621, out, 160);
    EXPECT(wcscmp(out, L"Windows 11 Home China (Registry: Windows 10 Home China)") == 0, "Win11 ProductName normalization");
    wdi_normalize_os_product_name(L"Windows 10 Home", 19045, out, 160);
    EXPECT(wcscmp(out, L"Windows 10 Home") == 0, "Win10 stays Win10");
}

static void test_pcie_link(void) {
    wchar_t out[96];
    wdi_format_pcie_link(4, 8, 4, 8, 1, 1, 1, 1, out, 96);
    EXPECT(wcscmp(out, L"PCIe Gen4 x8 (Max Gen4 x8)") == 0, "PCIe Gen4 x8 not downgraded or Gen8");
    wdi_format_pcie_link(1, 16, 4, 16, 1, 1, 1, 1, out, 96);
    EXPECT(wcscmp(out, L"PCIe Gen1 x16 (Max Gen4 x16) [Downgraded]") == 0, "PCIe genuine downgrade");
}

static void test_edid_parser(void) {
    uint8_t edid[128]; memset(edid, 0, sizeof(edid));
    uint8_t hdr[8] = { 0x00,0xFF,0xFF,0xFF,0xFF,0xFF,0xFF,0x00 };
    memcpy(edid, hdr, 8);
    /* PNP ID "DEL" -> D=4, E=5, L=12 */
    uint16_t mid = (4 << 10) | (5 << 5) | 12;
    edid[8] = (uint8_t)(mid >> 8); edid[9] = (uint8_t)(mid & 0xFF);
    edid[16] = 12; edid[17] = 34; /* W12/2024 */
    edid[21] = 60; edid[22] = 34; /* 60x34 cm */
    /* Detailed timing: 148.5 MHz = 14850 * 10kHz, 1920x1080 + blanking 280x45 */
    uint8_t *t = edid + 54;
    t[0] = 14850 & 0xFF; t[1] = 14850 >> 8;
    t[2] = 1920 & 0xFF; t[3] = 280 & 0xFF; t[4] = ((1920 >> 8) << 4) | (280 >> 8);
    t[5] = 1080 & 0xFF; t[6] = 45 & 0xFF;  t[7] = ((1080 >> 8) << 4) | (45 >> 8);
    t[8] = 88; t[9] = 44; t[10] = (4 << 4) | 5; t[17] = 0x1E;
    /* Model name descriptor 0xFC */
    uint8_t *m = edid + 72;
    m[3] = 0xFC;
    memcpy(m + 5, "TEST-U2723QE\n", 13);

    WdiDisplayInfo di; memset(&di, 0, sizeof(di));
    EXPECT(wdi_parse_edid_block(edid, sizeof(edid), &di) == 1, "EDID valid block parsed");
    EXPECT(wcscmp(di.edid_mfr, L"DEL") == 0, "EDID PNP mfr DEL");
    EXPECT(wcscmp(di.edid_model, L"TEST-U2723QE") == 0, "EDID model descriptor");
    EXPECT(di.pixel_clock_khz == 148500 && di.h_active == 1920 && di.v_active == 1080, "EDID timing 1920x1080 148.5MHz");
}

static void test_ata_smart_decoder(void) {
    uint8_t tbl[512]; memset(tbl, 0, sizeof(tbl));
    /* Attr 0: 0x05 Reallocated Sectors = 3 */
    tbl[2 + 0] = 0x05; tbl[2 + 3] = 99; tbl[2 + 4] = 99; tbl[2 + 5] = 3;
    /* Attr 1: 0x09 POH = 1234 */
    tbl[14 + 0] = 0x09; tbl[14 + 3] = 95; tbl[14 + 4] = 95; tbl[14 + 5] = 0xD2; tbl[14 + 6] = 0x04;
    /* Attr 2: 0xC2 Temp = 38C */
    tbl[26 + 0] = 0xC2; tbl[26 + 3] = 62; tbl[26 + 4] = 55; tbl[26 + 5] = 38;

    WdiDiskInfo dk; memset(&dk, 0, sizeof(dk));
    EXPECT(wdi_decode_ata_smart_table(tbl, &dk) == 1, "ATA SMART table parsed");
    EXPECT(dk.attr_count == 3, "ATA SMART 3 attributes decoded");
    EXPECT(dk.has_poh && dk.power_on_hours == 1234, "ATA SMART POH=1234");
    EXPECT(dk.has_temp && dk.temp_c == 38, "ATA SMART Temp=38C");
    EXPECT(wcscmp(dk.attrs[0].status, L"Warning") == 0, "ATA SMART 0x05 > 0 flagged Warning");
    free(dk.attrs);
}

static void test_wer_parser(void) {
    wchar_t app[96], mod[96], code[48];
    wdi_parse_wer_text(L"EventType=APPCRASH\r\nSig[0].Name=Application Name\r\nSig[0].Value=Demo.exe\r\nSig[3].Name=Fault Module Name\r\nSig[3].Value=ntdll.dll\r\nSig[6].Name=Exception Code\r\nSig[6].Value=c0000005\r\n",
                       app, 96, mod, 96, code, 48);
    EXPECT(wcscmp(app, L"Demo.exe") == 0 && wcscmp(mod, L"ntdll.dll") == 0 && wcscmp(code, L"c0000005") == 0, "WER semantic EN parse");
    wdi_parse_wer_text(L"EventType=BlueScreen\r\nSig[0].Name=BugCheck\r\nSig[0].Value=0x9F\r\n", app, 96, mod, 96, code, 48);
    EXPECT(wcscmp(code, L"0x9F") == 0, "WER no double 0x0x prefix");
    wdi_parse_wer_folder_fallback(L"Kernel_117_abcd", app, 96, code, 48);
    EXPECT(wcscmp(code, L"0x117") == 0, "WER folder fallback Kernel_117");
}

static void test_redaction_and_ipv6_lock(void) {
    WdiSettings cfg; wdi_settings_default(&cfg, L"C:\\WDI");
    WdiSnapshot s; wdi_snapshot_init(&s, L"C:\\WDI");
    wdi_wcopy(s.basic.computer_name, 64, L"HOST-ALPHA");
    WdiStrBuf out; wdi_sb_init(&out);
    wdi_redact_text(L"Host=HOST-ALPHA IPv4=192.168.1.21 Loop=127.0.0.1 MAC=AA:BB:CC:DD:EE:FF IPv6=240e:3b5:d0ba:1::a",
                    &cfg, &s, &out);
    const wchar_t *r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"HOST-ALPHA") == NULL && wcsstr(r, L"[REDACTED_HOST]") != NULL, "Redacts hostname");
    EXPECT(wcsstr(r, L"192.168.1.21") == NULL && wcsstr(r, L"[REDACTED_IPV4]") != NULL, "Redacts IPv4");
    EXPECT(wcsstr(r, L"127.0.0.1") != NULL, "Preserves loopback 127.0.0.1");
    EXPECT(wcsstr(r, L"AA:BB:CC:DD:EE:FF") == NULL && wcsstr(r, L"[REDACTED_MAC]") != NULL, "Redacts MAC");
    EXPECT(wcsstr(r, L"240e:3b5:d0ba:1::a") != NULL, "IPv6 preserved verbatim (TASK-0003-AUDIT-R7)");

    /* Generic multi-user path + PnP unique instance suffix redaction */
    cfg.redact_paths = 1;
    cfg.redact_pnp = 1;
    wdi_redact_text(L"A=C:\\Users\\AliceSmith\\Docs\\x.txt B=C:\\Users\\Public\\keep.txt C=PCI\\VEN_1002&DEV_73DF\\4&1234ABCD&0&0019 D=240e:abcd::1",
                    &cfg, &s, &out);
    r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"AliceSmith") == NULL && wcsstr(r, L"C:\\Users\\[USER]\\Docs\\x.txt") != NULL, "Redacts arbitrary user profile path");
    EXPECT(wcsstr(r, L"C:\\Users\\Public\\keep.txt") != NULL, "Preserves Public user directory");
    EXPECT(wcsstr(r, L"4&1234ABCD&0&0019") == NULL && wcsstr(r, L"PCI\\VEN_1002&DEV_73DF\\[REDACTED_PNP_ID]") != NULL, "Redacts PnP unique instance suffix");
    EXPECT(wcsstr(r, L"240e:abcd::1") != NULL, "IPv6 still preserved with redact_pnp enabled");

    /* Custom PortableRoot outside \Users\ must also be redacted when redact_paths=1 */
    WdiSnapshot sp; wdi_snapshot_init(&sp, L"D:\\PrivateFolder\\OwnerTools");
    wdi_redact_text(L"PortableRoot: D:\\PrivateFolder\\OwnerTools", &cfg, &sp, &out);
    r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"PrivateFolder") == NULL && wcsstr(r, L"[REDACTED_PORTABLE_ROOT]") != NULL, "Redacts custom PortableRoot outside Users");

    cfg.redact_pnp = 0;
    wdi_redact_text(L"PCI\\VEN_1002&DEV_73DF\\4&1234ABCD&0&0019", &cfg, &s, &out);
    EXPECT(wcsstr(wdi_sb_cstr(&out), L"4&1234ABCD&0&0019") != NULL, "Preserves PnP suffix when redact_pnp=0");

    /* DIMM & EDID display serial redaction */
    WdiDimmInfo *dm = WDI_PUSH(s.dimms, s.dimm_count, s.dimm_cap, WdiDimmInfo);
    if (dm) wdi_wcopy(dm->serial, 64, L"DIMM-SN-998877");
    WdiDisplayInfo *dp = WDI_PUSH(s.displays, s.display_count, s.display_cap, WdiDisplayInfo);
    if (dp) wdi_wcopy(dp->edid_serial, 48, L"MON-SN-554433");
    cfg.redact_serials = 1;
    wdi_redact_text(L"D=DIMM-SN-998877 M=MON-SN-554433 V6=240e:abcd::1", &cfg, &s, &out);
    r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"DIMM-SN-998877") == NULL && wcsstr(r, L"MON-SN-554433") == NULL && wcsstr(r, L"240e:abcd::1") != NULL,
           "Redacts DIMM & EDID monitor serials while preserving IPv6");
    cfg.redact_serials = 0;
    wdi_redact_text(L"D=DIMM-SN-998877 M=MON-SN-554433", &cfg, &s, &out);
    r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"DIMM-SN-998877") != NULL && wcsstr(r, L"MON-SN-554433") != NULL,
           "Preserves DIMM & EDID serials when redact_serials=0");

    /* Word-boundary safety + SSID + proxy cred + version-number IPv4 preservation */
    cfg.redact_hostname = 1;
    cfg.redact_paths = 1;
    cfg.redact_mac = 1;
    cfg.redact_ipv4 = 1;
    wdi_redact_text(L"Windows 11 USB DriverVersion: 15.6.5.199 WLAN SSID=CorpNet Proxy=http://bob:pw9@proxy:8080 User=AliceLee",
                    &cfg, &s, &out);
    r = wdi_sb_cstr(&out);
    EXPECT(wcsstr(r, L"Windows 11") != NULL && wcsstr(r, L"USB") != NULL, "Does not corrupt Windows/USB tokens");
    EXPECT(wcsstr(r, L"15.6.5.199") != NULL, "Preserves driver version quad from IPv4 redaction");
    EXPECT(wcsstr(r, L"CorpNet") == NULL && wcsstr(r, L"[REDACTED_SSID]") != NULL, "Redacts Wi-Fi SSID");
    EXPECT(wcsstr(r, L"pw9") == NULL && wcsstr(r, L"[REDACTED_CRED]@") != NULL, "Redacts proxy URL credentials");
    EXPECT(wcsstr(r, L"AliceLee") == NULL && wcsstr(r, L"User=[USER]") != NULL, "Redacts User= KV field");

    wdi_sb_free(&out);
    wdi_snapshot_free(&s);
}

static void test_lcs_diff(void) {
    WdiStrBuf d; wdi_sb_init(&d);
    int add = 0, rem = 0, unc = 0;
    wdi_diff_texts(L"A\r\nB\r\nB\r\nC", L"A\r\nB\r\nC", &d, &add, &rem, &unc);
    EXPECT(add == 0 && rem == 1 && unc == 3, "Diff detects duplicate count reduction (not HashSet)");

    wdi_diff_texts(L"A\r\nB\r\nC", L"A\r\nC\r\nB", &d, &add, &rem, &unc);
    EXPECT(add == 1 && rem == 1 && unc == 2, "Diff detects line reordering");

    wdi_diff_texts(L"\xFEFFSame1\r\nSame2", L"Same1\r\nSame2", &d, &add, &rem, &unc);
    EXPECT(add == 0 && rem == 0 && unc == 2, "Diff handles UTF-8 BOM identical files");
    wdi_sb_free(&d);
}

static void test_smbios_parser(void) {
    uint8_t buf[128]; memset(buf, 0, sizeof(buf));
    /* Type 2 Baseboard: len=8, mfr=1, prod=2, ver=3, ser=4 */
    size_t p = 0;
    buf[p++] = 2; buf[p++] = 8; buf[p++] = 1; buf[p++] = 0;
    buf[p++] = 1; buf[p++] = 2; buf[p++] = 3; buf[p++] = 4;
    const char *s2 = "ASUSTeK\0FX507\0Rev1\0SN12345\0";
    memcpy(buf + p, s2, 27); p += 27; buf[p++] = 0;
    /* Type 17 DIMM: len=0x28, 16384 MB DDR5 @ 5600 MHz, 1100 mV */
    size_t t17 = p;
    buf[t17 + 0] = 17; buf[t17 + 1] = 0x28;
    buf[t17 + 0x0C] = 0x00; buf[t17 + 0x0D] = 0x40; /* 16384 MB */
    buf[t17 + 0x10] = 1; buf[t17 + 0x11] = 2;
    buf[t17 + 0x12] = 0x22; /* DDR5 */
    buf[t17 + 0x15] = 4800 & 0xFF; buf[t17 + 0x16] = 4800 >> 8;
    buf[t17 + 0x17] = 3; buf[t17 + 0x18] = 4; buf[t17 + 0x1A] = 5;
    buf[t17 + 0x20] = 5600 & 0xFF; buf[t17 + 0x21] = 5600 >> 8;
    buf[t17 + 0x26] = 1100 & 0xFF; buf[t17 + 0x27] = 1100 >> 8;
    p += 0x28;
    const char *s17 = "DIMM-A\0CH0\0Samsung\0MEMSN\0M425R2GA3\0";
    memcpy(buf + p, s17, 35); p += 35; buf[p++] = 0;
    buf[p++] = 127; buf[p++] = 4; buf[p++] = 0; buf[p++] = 0; buf[p++] = 0; buf[p++] = 0;

    WdiSnapshot sn; wdi_snapshot_init(&sn, L"C:\\WDI");
    EXPECT(wdi_parse_smbios_table(buf, p, &sn) == 1, "SMBIOS table parsed");
    EXPECT(wcscmp(sn.basic.mobo_vendor, L"ASUSTeK") == 0 && wcscmp(sn.basic.mobo_product, L"FX507") == 0, "SMBIOS Type 2 baseboard");
    EXPECT(sn.dimm_count == 1 && sn.dimms[0].speed_mhz == 5600 && sn.dimms[0].voltage_mv == 1100, "SMBIOS Type 17 DDR5 5600MHz 1100mV");
    wdi_snapshot_free(&sn);
}

static void test_path_safety(void) {
    EXPECT(wdi_path_is_inside_root(L"C:\\Temp\\WDI", L"C:\\Temp\\WDI\\Reports\\a.txt") == 1, "Legit child path allowed");
    EXPECT(wdi_path_is_inside_root(L"C:\\Temp\\WDI", L"C:\\Temp\\WDI2\\evil.txt") == 0, "Prefix-confusion path rejected");
    EXPECT(wdi_path_is_inside_root(L"C:\\Temp\\WDI", L"C:\\Temp\\WDI\\..\\outside.txt") == 0, "Traversal '..' path rejected");

    /* Real NTFS Junction escape test */
    wchar_t tmp[MAX_PATH];
    if (GetTempPathW(MAX_PATH, tmp) > 0) {
        wchar_t base[MAX_PATH], root[MAX_PATH], ext[MAX_PATH], sentinel[MAX_PATH], junc[MAX_PATH], via_junc[MAX_PATH], cmd[MAX_PATH * 2];
        _snwprintf(base, MAX_PATH, L"%swdi_xp_jtest_%lu", tmp, (unsigned long)GetTickCount());
        _snwprintf(root, MAX_PATH, L"%s\\Root", base);
        _snwprintf(ext, MAX_PATH, L"%s\\Outside", base);
        _snwprintf(sentinel, MAX_PATH, L"%s\\sentinel.txt", ext);
        _snwprintf(junc, MAX_PATH, L"%s\\Reports", root);
        _snwprintf(via_junc, MAX_PATH, L"%s\\sentinel.txt", junc);
        CreateDirectoryW(base, NULL);
        CreateDirectoryW(root, NULL);
        CreateDirectoryW(ext, NULL);
        wchar_t sha_before[65] = L"", sha_after[65] = L"";
        wdi_write_utf8_bom_file(sentinel, L"SAFE_SENTINEL_DATA_DO_NOT_TOUCH", sha_before);

        _snwprintf(cmd, MAX_PATH * 2, L"/c mklink /J \"%s\" \"%s\" >nul 2>&1", junc, ext);
        STARTUPINFOW si; PROCESS_INFORMATION pi;
        memset(&si, 0, sizeof(si)); si.cb = sizeof(si);
        memset(&pi, 0, sizeof(pi));
        wchar_t comspec[MAX_PATH] = L"cmd.exe";
        GetEnvironmentVariableW(L"COMSPEC", comspec, MAX_PATH);
        if (CreateProcessW(comspec, cmd, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
            WaitForSingleObject(pi.hProcess, 5000);
            CloseHandle(pi.hProcess); CloseHandle(pi.hThread);
        }
        DWORD ja = GetFileAttributesW(junc);
        if (ja != INVALID_FILE_ATTRIBUTES && (ja & FILE_ATTRIBUTE_REPARSE_POINT)) {
            HANDLE h = INVALID_HANDLE_VALUE; wchar_t err[256] = L"";
            int open_ok = wdi_safe_open_read_file_in_root(root, via_junc, &h, err, 256);
            if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
            int del_ok = wdi_safe_delete_file_in_root(root, via_junc, err, 256);
            wchar_t dummy_sha[65] = L"";
            int wr_ok = wdi_write_utf8_bom_file_atomic_in_root(root, via_junc, L"EVIL", dummy_sha, err, 256);
            WdiSettings scfg; wdi_settings_default(&scfg, root);
            WdiSnapshot ssnap; wdi_snapshot_init(&ssnap, root);
            wdi_wcopy(ssnap.basic.computer_name, 64, L"TESTHOST");
            int sh_ok = wdi_save_shareable_report(&ssnap, &scfg, err);
            wdi_snapshot_free(&ssnap);
            EXPECT(open_ok == 0, "Real NTFS Junction open blocked");
            EXPECT(del_ok == 0, "Real NTFS Junction delete blocked");
            EXPECT(wr_ok == 0, "Real NTFS Junction atomic write blocked");
            EXPECT(sh_ok == 0, "Real NTFS Junction shareable report blocked");
            EXPECT(wdi_sha256_hex_file(sentinel, sha_after) == 1 && wcscmp(sha_before, sha_after) == 0, "External sentinel SHA-256 untouched");
            RemoveDirectoryW(junc);
        }

        /* Legit atomic write, direct-handle read, and delete-by-handle inside root */
        wchar_t legit_dir[MAX_PATH], legit_file[MAX_PATH], legit_sha[65] = L"", lerr[256] = L"";
        _snwprintf(legit_dir, MAX_PATH, L"%s\\Reports", root);
        _snwprintf(legit_file, MAX_PATH, L"%s\\legit.txt", legit_dir);
        CreateDirectoryW(legit_dir, NULL);
        int aw_ok = wdi_write_utf8_bom_file_atomic_in_root(root, legit_file, L"HELLO_ATOMIC_UTF8", legit_sha, lerr, 256);
        if (!aw_ok) printf("  [diag] atomic write err: %ls\n", lerr);
        EXPECT(aw_ok == 1, "Atomic write succeeds inside portable root");
        HANDLE lh = INVALID_HANDLE_VALUE; wchar_t *ltxt = NULL; size_t llen = 0; DWORD le = 0;
        int l_open = wdi_safe_open_read_file_in_root(root, legit_file, &lh, lerr, 256);
        int l_read = l_open ? wdi_read_text_file_from_handle(lh, &ltxt, &llen, &le) : 0;
        if (lh != INVALID_HANDLE_VALUE) CloseHandle(lh);
        EXPECT(l_open == 1 && l_read == 1 && ltxt && wcscmp(ltxt, L"HELLO_ATOMIC_UTF8") == 0,
               "Direct-handle read returns exact UTF-8 BOM content");
        if (ltxt) free(ltxt);
        EXPECT(wdi_safe_delete_file_in_root(root, legit_file, lerr, 256) == 1 && GetFileAttributesW(legit_file) == INVALID_FILE_ATTRIBUTES,
               "Safe delete-by-handle removes legit file");
        RemoveDirectoryW(legit_dir);

        DeleteFileW(sentinel);
        RemoveDirectoryW(ext);
        RemoveDirectoryW(root);
        RemoveDirectoryW(base);
    }
}

static void test_error_formatting(void) {
    wchar_t msg[160];
    wdi_format_win32_error(ERROR_ACCESS_DENIED, 1, msg, 160);
    EXPECT(wcsstr(msg, L"Access denied") != NULL && wcsstr(msg, L"5") != NULL, "Human-readable ERROR_ACCESS_DENIED (EN)");
    wdi_format_win32_error(ERROR_SHARING_VIOLATION, 0, msg, 160);
    EXPECT(wcsstr(msg, L"32") != NULL, "Human-readable ERROR_SHARING_VIOLATION (ZH)");
}

static void test_net_filter(void) {
    EXPECT(wdi_is_virtual_or_filter_adapter(6, L"\x4EE5\x592A\x7F51", L"Realtek PCIe GbE Family Controller", L"Up") == 0, "Physical Ethernet kept visible");
    EXPECT(wdi_is_virtual_or_filter_adapter(71, L"WLAN", L"Intel(R) Wi-Fi 6E AX211", L"Up") == 0, "Physical WLAN kept visible");
    EXPECT(wdi_is_virtual_or_filter_adapter(6, L"\x4EE5\x592A\x7F51-QoS Packet Scheduler-0000", L"QoS Packet Scheduler", L"Up") == 1, "QoS Packet Scheduler filtered");
    EXPECT(wdi_is_virtual_or_filter_adapter(6, L"\x4EE5\x592A\x7F51(\x5185\x6838\x8C03\x8BD5\x5668)", L"Microsoft Kernel Debug Network Adapter", L"Up") == 1, "Kernel Debug adapter filtered");
    EXPECT(wdi_is_virtual_or_filter_adapter(6, L"\x4EE5\x592A\x7F51 2", L"USB GbE Adapter", L"NotPresent") == 1, "NotPresent adapter filtered");
    EXPECT(wdi_is_virtual_or_filter_adapter(53, L"Meta", L"Meta Tunnel", L"Up") == 1, "Meta Tunnel (IfType 53) filtered");
    EXPECT(wdi_is_virtual_or_filter_adapter(24, L"Loopback Pseudo-Interface 1", L"Software Loopback", L"Up") == 1, "Loopback filtered");
}

static void test_settings_persistence_and_symlink(void) {
    wchar_t tmp[MAX_PATH];
    if (GetTempPathW(MAX_PATH, tmp) == 0) return;
    wchar_t base[MAX_PATH], exe_dir[MAX_PATH], custom_root[MAX_PATH], ext_dir[MAX_PATH];
    _snwprintf(base, MAX_PATH, L"%swdi_xp_cfg_%lu", tmp, (unsigned long)GetTickCount());
    _snwprintf(exe_dir, MAX_PATH, L"%s\\AppDir", base);
    _snwprintf(custom_root, MAX_PATH, L"%s\\CustomRoot", base);
    _snwprintf(ext_dir, MAX_PATH, L"%s\\Outside", base);
    CreateDirectoryW(base, NULL);
    CreateDirectoryW(exe_dir, NULL);
    CreateDirectoryW(custom_root, NULL);
    CreateDirectoryW(ext_dir, NULL);

    /* Custom PortableRoot persistence across simulated restart */
    WdiSettings s1; wdi_settings_default(&s1, exe_dir);
    wdi_wcopy(s1.portable_root, MAX_PATH, custom_root);
    s1.redact_pnp = 0;
    s1.report_lang = 2;
    EXPECT(wdi_settings_save(&s1, exe_dir) == 1, "Settings save succeeds for custom PortableRoot");
    WdiSettings s2;
    EXPECT(wdi_settings_load(&s2, exe_dir) == 1 && _wcsicmp(s2.portable_root, custom_root) == 0 && s2.redact_pnp == 0 && s2.report_lang == 2,
           "Settings reload remembers custom PortableRoot via exe_dir bootstrap INI");
    wchar_t bootstrap_ini[MAX_PATH];
    _snwprintf(bootstrap_ini, MAX_PATH, L"%s\\wdi_legacy_settings.ini", exe_dir);
    bootstrap_ini[MAX_PATH - 1] = L'\0';
    wchar_t *btxt = NULL; size_t blen = 0; DWORD berr = 0;
    int bread = wdi_read_text_file_auto(bootstrap_ini, &btxt, &blen, &berr);
    EXPECT(bread == 1 && btxt && wcsstr(btxt, L"PortableRoot=") != NULL &&
           wcsstr(btxt, L"[Redaction]") == NULL && wcsstr(btxt, L"[Report]") == NULL && wcsstr(btxt, L"[UI]") == NULL,
           "Bootstrap exe_dir INI stores PortableRoot only (C11 no full duplicate)");
    if (btxt) free(btxt);

    /* XP-B8 & C10: Raw report warning banner, no hostname in filenames, WdiStrBuf.truncated default 0 */
    WdiStrBuf rpt; wdi_sb_init(&rpt);
    EXPECT(rpt.truncated == 0, "WdiStrBuf.truncated initializes to 0 (C10)");
    WdiSnapshot rsnap; wdi_snapshot_init(&rsnap, custom_root);
    wdi_wcopy(rsnap.basic.computer_name, 64, L"HOST-SECRET-99");
    wdi_wcopy(rsnap.mode_name, 32, L"FullScan");
    wdi_wcopy(rsnap.started_local, 48, L"2027.01.02-12.00.00");
    wdi_generate_txt_report(&rsnap, 0, &rpt);
    EXPECT(wcsncmp(wdi_sb_cstr(&rpt), L"[RAW UNREDACTED REPORT", 22) == 0, "Raw report line-1 warning banner present (XP-B8)");
    wchar_t rerr[256] = L"";
    int rs_ok = wdi_save_raw_report(&rsnap, &s1, rerr);
    EXPECT(rs_ok == 1 && wcsstr(rsnap.last_report_path, L"HOST-SECRET-99") == NULL, "Raw report filename omits hostname (XP-B8)");
    int sh_ok = wdi_save_shareable_report(&rsnap, &s1, rerr);
    EXPECT(sh_ok == 1 && wcsstr(rsnap.last_share_path, L"HOST-SECRET-99") == NULL, "Shareable report filename omits hostname (XP-B8)");
    if (rsnap.last_report_path[0]) DeleteFileW(rsnap.last_report_path);
    if (rsnap.last_share_path[0]) DeleteFileW(rsnap.last_share_path);
    wdi_sb_free(&rpt);
    wdi_snapshot_free(&rsnap);
    wchar_t rep_dir[MAX_PATH], share_dir[MAX_PATH];
    _snwprintf(rep_dir, MAX_PATH, L"%s\\Reports", custom_root); rep_dir[MAX_PATH - 1] = L'\0';
    _snwprintf(share_dir, MAX_PATH, L"%s\\Reports\\Shareable", custom_root); share_dir[MAX_PATH - 1] = L'\0';
    RemoveDirectoryW(share_dir);
    RemoveDirectoryW(rep_dir);

    /* Attempt real Symbolic Link escape test (file & directory) */
    wchar_t sentinel[MAX_PATH], sym_file[MAX_PATH], sym_dir[MAX_PATH], cmd[MAX_PATH * 2];
    _snwprintf(sentinel, MAX_PATH, L"%s\\sentinel.txt", ext_dir);
    _snwprintf(sym_file, MAX_PATH, L"%s\\sym_sentinel.txt", custom_root);
    _snwprintf(sym_dir, MAX_PATH, L"%s\\SymReports", custom_root);
    wchar_t sha_before[65] = L"", sha_after[65] = L"";
    wdi_write_utf8_bom_file(sentinel, L"SYMLINK_SENTINEL_UNTOUCHED", sha_before);

    wchar_t comspec[MAX_PATH] = L"cmd.exe";
    GetEnvironmentVariableW(L"COMSPEC", comspec, MAX_PATH);
    STARTUPINFOW si; PROCESS_INFORMATION pi;
    memset(&si, 0, sizeof(si)); si.cb = sizeof(si); memset(&pi, 0, sizeof(pi));
    _snwprintf(cmd, MAX_PATH * 2, L"/c mklink \"%s\" \"%s\" >nul 2>&1", sym_file, sentinel);
    if (CreateProcessW(comspec, cmd, NULL, NULL, FALSE, CREATE_NO_WINDOW, NULL, NULL, &si, &pi)) {
        WaitForSingleObject(pi.hProcess, 5000);
        CloseHandle(pi.hProcess); CloseHandle(pi.hThread);
    }
    DWORD fa = GetFileAttributesW(sym_file);
    if (fa != INVALID_FILE_ATTRIBUTES && (fa & FILE_ATTRIBUTE_REPARSE_POINT)) {
        HANDLE h = INVALID_HANDLE_VALUE; wchar_t err[256] = L"", dummy_sha[65] = L"";
        int op = wdi_safe_open_read_file_in_root(custom_root, sym_file, &h, err, 256);
        if (h != INVALID_HANDLE_VALUE) CloseHandle(h);
        int dl = wdi_safe_delete_file_in_root(custom_root, sym_file, err, 256);
        int wr = wdi_write_utf8_bom_file_atomic_in_root(custom_root, sym_file, L"OVERWRITE", dummy_sha, err, 256);
        EXPECT(op == 0 && dl == 0 && wr == 0, "Real file Symbolic Link blocked (open/delete/atomic-write)");
        EXPECT(wdi_sha256_hex_file(sentinel, sha_after) == 1 && wcscmp(sha_before, sha_after) == 0,
               "File Symbolic Link external sentinel SHA-256 untouched");
        DeleteFileW(sym_file);
    } else {
        printf("[SKIP] Real file Symbolic Link NOT VERIFIED (privilege not granted in current session)\n");
    }

    wchar_t ini1[MAX_PATH], ini2[MAX_PATH];
    _snwprintf(ini1, MAX_PATH, L"%s\\wdi_legacy_settings.ini", exe_dir);
    _snwprintf(ini2, MAX_PATH, L"%s\\wdi_legacy_settings.ini", custom_root);
    DeleteFileW(ini1); DeleteFileW(ini2);
    DeleteFileW(sentinel);
    RemoveDirectoryW(sym_dir);
    RemoveDirectoryW(ext_dir);
    RemoveDirectoryW(custom_root);
    RemoveDirectoryW(exe_dir);
    RemoveDirectoryW(base);
}

static void test_global_search(void) {
    WdiSnapshot sn; wdi_snapshot_init(&sn, L"C:\\WDI");
    wdi_wcopy(sn.basic.cpu_name, 128, L"AMD Ryzen 5 7500F");
    WdiDiskInfo *dk = WDI_PUSH(sn.disks, sn.disk_count, sn.disk_cap, WdiDiskInfo);
    if (dk) { wdi_wcopy(dk->model, 128, L"Samsung SSD 980"); wdi_wcopy(dk->bus_type, 32, L"NVMe"); }
    WdiDisplayInfo *dp = WDI_PUSH(sn.displays, sn.display_count, sn.display_cap, WdiDisplayInfo);
    if (dp) { wdi_wcopy(dp->edid_model, 64, L"UP27RA"); }
    WdiAudioItem *au = WDI_PUSH(sn.audio, sn.audio_count, sn.audio_cap, WdiAudioItem);
    if (au) { wdi_wcopy(au->name, 160, L"Realtek HD Audio"); wdi_wcopy(au->state, 24, L"Active"); }

    WdiSearchHit hits[16];
    EXPECT(wdi_global_search(&sn, L"", 1, hits, 16) == 0, "Global search empty query returns 0");
    size_t n1 = wdi_global_search(&sn, L"ryzen", 1, hits, 16);
    EXPECT(n1 == 1 && hits[0].page_id == 0, "Global search matches CPU -> Overview (case-insensitive)");
    size_t n2 = wdi_global_search(&sn, L"samsung", 1, hits, 16);
    EXPECT(n2 == 1 && hits[0].page_id == 7 && hits[0].item_index == 0, "Global search matches Disk -> Storage index 0");
    size_t n3 = wdi_global_search(&sn, L"up27ra", 1, hits, 16);
    EXPECT(n3 == 1 && hits[0].page_id == 8 && hits[0].item_index == 0, "Global search matches Display -> Displays index 0");
    size_t n4 = wdi_global_search(&sn, L"realtek", 1, hits, 16);
    EXPECT(n4 == 1 && hits[0].page_id == 9 && hits[0].item_index == 0, "Global search matches Audio -> Audio index 0");
    EXPECT(wdi_global_search(&sn, L"NO_SUCH_DEVICE_XYZ", 1, hits, 16) == 0, "Global search misses cleanly");
    wdi_snapshot_free(&sn);
}

static void test_scsi_log_sense_decoders(void) {
    /* Page 0x0D Temperature: param 0x0000 len 2, temp = 37C */
    uint8_t p0d[10] = { 0x0D, 0x00, 0x00, 0x06, 0x00, 0x00, 0x00, 0x02, 0x00, 37 };
    int tc = 0;
    EXPECT(wdi_decode_scsi_log_temp(p0d, sizeof(p0d), &tc) == 1 && tc == 37, "SCSI LOG SENSE 0x0D temp = 37C");
    EXPECT(wdi_decode_scsi_log_temp(p0d, 3, &tc) == 0, "SCSI LOG SENSE rejects truncated buffer");

    /* Page 0x0E Start-Stop Cycle Counter: param 0x0004 len 4, value = 0x0000012C (300) */
    uint8_t p0e[12] = { 0x0E, 0x00, 0x00, 0x08, 0x00, 0x04, 0x00, 0x04, 0x00, 0x00, 0x01, 0x2C };
    unsigned long long cyc = 0;
    EXPECT(wdi_decode_scsi_log_cycles(p0e, sizeof(p0e), &cyc) == 1 && cyc == 300, "SCSI LOG SENSE 0x0E cycles = 300");

    /* Page 0x15 Background Scan POH: param 0x0000 len 4, 60000 minutes = 1000 hours */
    uint8_t p15[12] = { 0x15, 0x00, 0x00, 0x08, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0xEA, 0x60 };
    unsigned long long hrs = 0;
    EXPECT(wdi_decode_scsi_log_poh(p15, sizeof(p15), &hrs) == 1 && hrs == 1000, "SCSI LOG SENSE 0x15 POH = 1000h");
}

int main(void) {
    test_sha256();
    test_dmtf_and_os_norm();
    test_pcie_link();
    test_edid_parser();
    test_ata_smart_decoder();
    test_wer_parser();
    test_redaction_and_ipv6_lock();
    test_lcs_diff();
    test_smbios_parser();
    test_path_safety();
    test_net_filter();
    test_error_formatting();
    test_settings_persistence_and_symlink();
    test_global_search();
    test_scsi_log_sense_decoders();
    printf("SUMMARY: %d passed, %d failed\n", g_pass, g_fail);
    return g_fail == 0 ? 0 : 1;
}
