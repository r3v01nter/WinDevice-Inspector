#include "wdi_collect.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <wchar.h>

/* ---------------- Runtimes & Toolchains ---------------- */
static void add_runtime(WdiSnapshot *s, const wchar_t *cat, const wchar_t *name,
                        const wchar_t *ver, const wchar_t *arch,
                        const wchar_t *dt, const wchar_t *ds,
                        const wchar_t *loc, const wchar_t *src) {
    WdiRuntimeItem *r = WDI_PUSH(s->runtimes, s->runtime_count, s->runtime_cap, WdiRuntimeItem);
    if (!r) return;
    wdi_wcopy(r->category, 48, cat);
    wdi_wcopy(r->name, 160, name);
    wdi_wcopy(r->version, 64, ver);
    wdi_wcopy(r->arch, 16, arch);
    wdi_wcopy(r->date_text, 32, dt);
    wdi_wcopy(r->date_source, 48, ds);
    wdi_wcopy(r->location, MAX_PATH, loc);
    wdi_wcopy(r->source, 64, src);
}

static void scan_uninstall_runtimes(WdiSnapshot *s, REGSAM view_flag, const wchar_t *arch_label) {
    HKEY hk = NULL;
    const wchar_t *sub = L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall";
    if (RegOpenKeyExW(HKEY_LOCAL_MACHINE, sub, 0, KEY_READ | view_flag, &hk) != ERROR_SUCCESS) return;
    wchar_t keyname[160];
    for (DWORD i = 0; RegEnumKeyW(hk, i, keyname, 160) == ERROR_SUCCESS; i++) {
        wchar_t full[320];
        _snwprintf(full, 320, L"%s\\%s", sub, keyname);
        wchar_t dname[160] = L"";
        if (!wdi_reg_read_str(HKEY_LOCAL_MACHINE, full, L"DisplayName", view_flag, dname, 160)) continue;
        int match = wdi_wcontains_ci(dname, L"Visual C++") ||
                    wdi_wcontains_ci(dname, L".NET") ||
                    wdi_wcontains_ci(dname, L"WebView2") ||
                    wdi_wcontains_ci(dname, L"DirectX") ||
                    wdi_wcontains_ci(dname, L"Java") ||
                    wdi_wcontains_ci(dname, L"Python") ||
                    wdi_wcontains_ci(dname, L"Node.js") ||
                    wdi_wcontains_ci(dname, L"Git") ||
                    wdi_wcontains_ci(dname, L"Vulkan") ||
                    wdi_wcontains_ci(dname, L"OpenAL");
        if (!match) continue;
        wchar_t ver[64] = L"", dt[32] = L"", loc[MAX_PATH] = L"";
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, full, L"DisplayVersion", view_flag, ver, 64);
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, full, L"InstallDate", view_flag, dt, 32);
        wdi_reg_read_str(HKEY_LOCAL_MACHINE, full, L"InstallLocation", view_flag, loc, MAX_PATH);
        const wchar_t *cat = wdi_wcontains_ci(dname, L"Visual C++") ? L"VC++ Redist" :
                           (wdi_wcontains_ci(dname, L".NET") ? L".NET" :
                           (wdi_wcontains_ci(dname, L"WebView2") ? L"WebView2" :
                           (wdi_wcontains_ci(dname, L"Python") || wdi_wcontains_ci(dname, L"Node") || wdi_wcontains_ci(dname, L"Git") || wdi_wcontains_ci(dname, L"Java") ? L"Toolchain" : L"Runtime")));
        add_runtime(s, cat, dname, ver[0] ? ver : L"Unknown", arch_label,
                    dt[0] ? dt : L"Unknown",
                    dt[0] ? L"Registry:InstallDate" : L"Unknown",
                    loc, L"HKLM\\Uninstall");
    }
    RegCloseKey(hk);
}

static void scan_path_tools(WdiSnapshot *s) {
    wchar_t path_env[8192];
    DWORD n = GetEnvironmentVariableW(L"PATH", path_env, 8192);
    if (n == 0 || n >= 8192) return;
    static const wchar_t *TOOLS[] = { L"python.exe", L"node.exe", L"git.exe", L"pwsh.exe", L"gcc.exe", L"java.exe", L"dotnet.exe", NULL };
    int seen[8] = {0};
    wchar_t *dir_ctx = NULL;
    wchar_t *dir = wcstok(path_env, L";", &dir_ctx);
    while (dir) {
        wdi_wtrim(dir);
        if (dir[0]) {
            for (int t = 0; TOOLS[t]; t++) {
                wchar_t cand[MAX_PATH];
                _snwprintf(cand, MAX_PATH, L"%s\\%s", dir, TOOLS[t]);
                cand[MAX_PATH - 1] = L'\0';
                WIN32_FILE_ATTRIBUTE_DATA fad;
                if (GetFileAttributesExW(cand, GetFileExInfoStandard, &fad) &&
                    !(fad.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY)) {
                    int is_stub = wdi_wcontains_ci(cand, L"\\Microsoft\\WindowsApps\\");
                    wchar_t dt[32] = L"";
                    wdi_fmt_filetime_local(&fad.ftLastWriteTime, dt, 32);
                    wchar_t label[96];
                    if (is_stub)
                        _snwprintf(label, 96, L"%s Alias (WindowsApps Stub)", TOOLS[t]);
                    else if (seen[t])
                        _snwprintf(label, 96, L"%s (Shadowed in PATH)", TOOLS[t]);
                    else
                        _snwprintf(label, 96, L"%s (PATH Effective)", TOOLS[t]);
                    add_runtime(s, is_stub ? L"AppAlias" : L"CLI Tool",
                                label,
                                is_stub ? L"Store Alias (not installed)" : L"Detected",
                                L"-", dt[0] ? dt : L"Unknown",
                                L"FileLastWriteTime(Ref)", cand, L"PATH");
                    if (seen[t]) {
                        WdiHealthItem *hi = WDI_PUSH(s->health, s->health_count, s->health_cap, WdiHealthItem);
                        if (hi) {
                            wdi_wcopy(hi->category, 32, L"PathConflict");
                            wdi_wcopy(hi->name, 128, TOOLS[t]);
                            wdi_wcopy(hi->status, 32, L"Duplicate");
                            wdi_wcopy(hi->summary, 320, cand);
                            wdi_wcopy(hi->source, 128, L"Env:PATH");
                        }
                    }
                    seen[t] = 1;
                }
            }
        }
        dir = wcstok(NULL, L";", &dir_ctx);
    }
}

void wdi_collect_runtimes(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    scan_uninstall_runtimes(s, ov.is_64bit_os ? KEY_WOW64_64KEY : 0, ov.is_64bit_os ? L"x64" : L"x86");
    if (ov.is_64bit_os) scan_uninstall_runtimes(s, KEY_WOW64_32KEY, L"x86");

    /* .NET Framework 4.x release check */
    DWORD rel = 0;
    wchar_t ver4[64] = L"";
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v4\\Full", L"Release", 0, &rel)) {
        const wchar_t *map = rel >= 533320 ? L"4.8.1" : (rel >= 528040 ? L"4.8" : (rel >= 461808 ? L"4.7.2" : (rel >= 461308 ? L"4.7.1" : (rel >= 460798 ? L"4.7" : (rel >= 394802 ? L"4.6.2" : L"4.5+")))));
        _snwprintf(ver4, 64, L"%s (Release %lu)", map, (unsigned long)rel);
        add_runtime(s, L".NET Framework", L"Microsoft .NET Framework 4.x", ver4, L"x86/x64", L"Unknown", L"Unknown", L"Registry", L"NDP\\v4\\Full");
    }
    wchar_t v2[64] = L"";
    if (wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v2.0.50727", L"Version", 0, v2, 64))
        add_runtime(s, L".NET Framework", L"Microsoft .NET Framework 2.0", v2, L"-", L"Unknown", L"Unknown", L"Registry", L"NDP\\v2.0");
    wchar_t v35[64] = L"";
    if (wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\NET Framework Setup\\NDP\\v3.5", L"Version", 0, v35, 64))
        add_runtime(s, L".NET Framework", L"Microsoft .NET Framework 3.5", v35, L"-", L"Unknown", L"Unknown", L"Registry", L"NDP\\v3.5");
    wchar_t dxv[64] = L"";
    if (wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\DirectX", L"Version", 0, dxv, 64))
        add_runtime(s, L"DirectX", L"Microsoft DirectX Runtime", dxv, L"-", L"Unknown", L"Unknown", L"Registry", L"HKLM\\DirectX");

    scan_path_tools(s);
    s->modules[10].status = WDI_ST_SUCCESS;
    wdi_wcopy(s->modules[10].source, 128, L"Registry(Uninstall/NDP/DirectX/Run) + Services + PATH");
}

/* ---------------- Startup & System Health ---------------- */
static void scan_run_key(WdiSnapshot *s, HKEY root, const wchar_t *sub, REGSAM view, const wchar_t *scope) {
    HKEY hk = NULL;
    if (RegOpenKeyExW(root, sub, 0, KEY_READ | view, &hk) != ERROR_SUCCESS) return;
    wchar_t vname[160], data[512];
    for (DWORD i = 0; ; i++) {
        DWORD vn = 160, dn = sizeof(data), type = 0;
        LONG rc = RegEnumValueW(hk, i, vname, &vn, NULL, &type, (LPBYTE)data, &dn);
        if (rc != ERROR_SUCCESS) break;
        if (type != REG_SZ && type != REG_EXPAND_SZ) continue;
        data[511] = L'\0';
        WdiHealthItem *hi = WDI_PUSH(s->health, s->health_count, s->health_cap, WdiHealthItem);
        if (!hi) break;
        wdi_wcopy(hi->category, 32, L"Startup");
        wdi_wcopy(hi->name, 128, vname);
        wdi_wcopy(hi->status, 32, scope);
        wdi_wcopy(hi->summary, 320, data);
        wdi_wcopy(hi->source, 128, sub);
    }
    RegCloseKey(hk);
}

void wdi_collect_health_and_startup(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    scan_run_key(s, HKEY_CURRENT_USER, L"Software\\Microsoft\\Windows\\CurrentVersion\\Run", 0, L"HKCU Run");
    scan_run_key(s, HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", ov.is_64bit_os ? KEY_WOW64_64KEY : 0, L"HKLM Run");
    if (ov.is_64bit_os)
        scan_run_key(s, HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Run", KEY_WOW64_32KEY, L"HKLM Run32");

    /* Pending Reboot check — distinguish genuine absence (2/3) from access/read errors! */
    int pr = 0;
    DWORD pr_err = 0;
    wchar_t pfr[256] = L"";
    if (wdi_reg_read_str(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Control\\Session Manager", L"PendingFileRenameOperations", 0, pfr, 256) && pfr[0]) pr = 1;
    HKEY hk = NULL;
    LONG rc1 = RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Component Based Servicing\\RebootPending", 0, KEY_READ, &hk);
    if (rc1 == ERROR_SUCCESS) { pr = 1; RegCloseKey(hk); }
    else if (rc1 != ERROR_FILE_NOT_FOUND && rc1 != ERROR_PATH_NOT_FOUND && pr_err == 0) pr_err = (DWORD)rc1;
    LONG rc2 = RegOpenKeyExW(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\WindowsUpdate\\Auto Update\\RebootRequired", 0, KEY_READ, &hk);
    if (rc2 == ERROR_SUCCESS) { pr = 1; RegCloseKey(hk); }
    else if (rc2 != ERROR_FILE_NOT_FOUND && rc2 != ERROR_PATH_NOT_FOUND && pr_err == 0) pr_err = (DWORD)rc2;
    if (!pr && pr_err != 0) pr = -1;
    s->pending_reboot = pr;
    WdiHealthItem *prh = WDI_PUSH(s->health, s->health_count, s->health_cap, WdiHealthItem);
    if (prh) {
        wdi_wcopy(prh->category, 32, L"PendingReboot");
        wdi_wcopy(prh->name, 128, L"System Pending Reboot");
        if (pr == 1) {
            wdi_wcopy(prh->status, 32, L"Pending");
            wdi_wcopy(prh->summary, 320, L"CBS / WindowsUpdate / PendingFileRenameOperations detected");
        } else if (pr == -1) {
            wdi_wcopy(prh->status, 32, pr_err == ERROR_ACCESS_DENIED ? L"PermissionDenied" : L"Unknown");
            _snwprintf(prh->summary, 320, L"Registry probe failed (Win32=%lu) — cannot confirm no pending reboot", (unsigned long)pr_err);
            wchar_t ec[32]; _snwprintf(ec, 32, L"Win32=%lu", (unsigned long)pr_err);
            wdi_snapshot_add_error(s, L"Registry(CBS/WU PendingReboot)", ec, prh->summary);
        } else {
            wdi_wcopy(prh->status, 32, L"None");
            wdi_wcopy(prh->summary, 320, L"No pending reboot marker found");
        }
        wdi_wcopy(prh->source, 128, L"Registry(SessionManager/CBS/WU)");
    }

    /* Non-Microsoft Auto Services (XP-safe EnumServicesStatusExW) */
    SC_HANDLE scm = OpenSCManagerW(NULL, NULL, SC_MANAGER_ENUMERATE_SERVICE);
    if (scm) {
        DWORD needed = 0, cnt = 0, resume = 0;
        EnumServicesStatusExW(scm, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL,
                              NULL, 0, &needed, &cnt, &resume, NULL);
        if (needed > 0 && needed < 4 * 1024 * 1024) {
            BYTE *buf = (BYTE *)malloc(needed);
            if (buf && EnumServicesStatusExW(scm, SC_ENUM_PROCESS_INFO, SERVICE_WIN32, SERVICE_STATE_ALL,
                                             buf, needed, &needed, &cnt, &resume, NULL)) {
                ENUM_SERVICE_STATUS_PROCESSW *arr = (ENUM_SERVICE_STATUS_PROCESSW *)buf;
                int added = 0;
                for (DWORD i = 0; i < cnt && added < 80 && !*cancel; i++) {
                    SC_HANDLE hs = OpenServiceW(scm, arr[i].lpServiceName, SERVICE_QUERY_CONFIG);
                    if (!hs) continue;
                    BYTE cbuf[2048]; DWORD cneed = 0;
                    if (QueryServiceConfigW(hs, (LPQUERY_SERVICE_CONFIGW)cbuf, sizeof(cbuf), &cneed)) {
                        LPQUERY_SERVICE_CONFIGW qsc = (LPQUERY_SERVICE_CONFIGW)cbuf;
                        if (qsc->dwStartType == SERVICE_AUTO_START &&
                            qsc->lpBinaryPathName &&
                            !wdi_wcontains_ci(qsc->lpBinaryPathName, L"\\Windows\\system32\\svchost.exe") &&
                            !wdi_wcontains_ci(qsc->lpBinaryPathName, L"\\Windows\\System32\\")) {
                            WdiHealthItem *si = WDI_PUSH(s->health, s->health_count, s->health_cap, WdiHealthItem);
                            if (si) {
                                wdi_wcopy(si->category, 32, L"AutoService");
                                wdi_wcopy(si->name, 128, arr[i].lpServiceName);
                                wdi_wcopy(si->status, 32, arr[i].ServiceStatusProcess.dwCurrentState == SERVICE_RUNNING ? L"Running" : L"Stopped");
                                _snwprintf(si->summary, 320, L"%s | ExitCode=%lu | %s",
                                           arr[i].lpDisplayName ? arr[i].lpDisplayName : L"",
                                           (unsigned long)arr[i].ServiceStatusProcess.dwWin32ExitCode,
                                           qsc->lpBinaryPathName);
                                wdi_wcopy(si->source, 128, L"SCM:EnumServicesStatusExW");
                                added++;
                            }
                        }
                    }
                    CloseServiceHandle(hs);
                }
            }
            if (buf) free(buf);
        }
        CloseServiceHandle(scm);
    }

    /* Key Env Flags */
    static const wchar_t *ENVS[] = { L"HTTP_PROXY", L"HTTPS_PROXY", L"ALL_PROXY", L"NO_PROXY", L"JAVA_HOME", L"DOTNET_ROOT", L"GOROOT", L"PYTHONPATH", NULL };
    for (int i = 0; ENVS[i]; i++) {
        wchar_t val[256];
        DWORD len = GetEnvironmentVariableW(ENVS[i], val, 256);
        if (len > 0 && len < 256) {
            WdiHealthItem *ei = WDI_PUSH(s->health, s->health_count, s->health_cap, WdiHealthItem);
            if (ei) {
                wdi_wcopy(ei->category, 32, L"EnvFlag");
                wdi_wcopy(ei->name, 128, ENVS[i]);
                wdi_wcopy(ei->status, 32, L"Set");
                wdi_wcopy(ei->summary, 320, val);
                wdi_wcopy(ei->source, 128, L"Process Environment");
            }
        }
    }
}

/* ---------------- Power & Battery ---------------- */
typedef DWORD (WINAPI *PFN_PowerGetActiveScheme)(HKEY, GUID **);
typedef DWORD (WINAPI *PFN_PowerReadFriendlyName)(HKEY, const GUID *, const GUID *, const GUID *, PUCHAR, LPDWORD);

void wdi_collect_power(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    SYSTEM_POWER_STATUS sps; memset(&sps, 0, sizeof(sps));
    if (GetSystemPowerStatus(&sps)) {
        wdi_wcopy(s->power_ac_dc, 32, sps.ACLineStatus == 1 ? L"AC Online" : (sps.ACLineStatus == 0 ? L"Battery (DC)" : L"Unknown"));
        if (sps.BatteryFlag == 255) wdi_wcopy(s->battery_presence, 32, L"Unknown");
        else if (sps.BatteryFlag & 128) wdi_wcopy(s->battery_presence, 32, L"NotPresent");
        else wdi_wcopy(s->battery_presence, 32, L"Present");
        s->battery_pct = (sps.BatteryLifePercent <= 100) ? (int)sps.BatteryLifePercent : -1;
    }

    HMODULE pp = LoadLibraryW(L"powrprof.dll");
    if (pp) {
        PFN_PowerGetActiveScheme pGet = (PFN_PowerGetActiveScheme)(void *)GetProcAddress(pp, "PowerGetActiveScheme");
        PFN_PowerReadFriendlyName pName = (PFN_PowerReadFriendlyName)(void *)GetProcAddress(pp, "PowerReadFriendlyName");
        GUID *scheme = NULL;
        if (pGet && pName && pGet(NULL, &scheme) == ERROR_SUCCESS && scheme) {
            DWORD sz = 192;
            BYTE buf[192]; memset(buf, 0, sizeof(buf));
            if (pName(NULL, scheme, NULL, NULL, buf, &sz) == ERROR_SUCCESS) {
                wdi_wcopy(s->power_plan, 96, (const wchar_t *)buf);
            }
            LocalFree(scheme);
        }
        FreeLibrary(pp);
    }
    if (!s->power_plan[0]) wdi_wcopy(s->power_plan, 96, L"Legacy/Unavailable");
    s->modules[11].status = WDI_ST_SUCCESS;
    wdi_wcopy(s->modules[11].source, 128, L"GetSystemPowerStatus + PowrProf(Dynamic)");
}

/* ---------------- Security ---------------- */
void wdi_collect_security(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    WdiOsVersion ov; wdi_get_real_os_version(&ov);
    DWORD lua = 0, cp = 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", L"EnableLUA", 0, &lua))
        s->uac_enabled = lua ? 1 : 0;
    else if (ov.major <= 5)
        s->uac_enabled = -1; /* XP has no UAC */
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Policies\\System", L"ConsentPromptBehaviorAdmin", 0, &cp)) {
        s->uac_has_consent = 1;
        s->uac_consent_prompt = cp;
    }
    DWORD hvci = 0;
    if (ov.major >= 10 &&
        wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SYSTEM\\CurrentControlSet\\Control\\DeviceGuard\\Scenarios\\HypervisorEnforcedCodeIntegrity", L"Enabled", 0, &hvci)) {
        s->hvci_state = hvci ? 1 : 0;
    } else {
        s->hvci_state = -1;
    }
    DWORD rtp_dis = 0;
    if (wdi_reg_read_dword(HKEY_LOCAL_MACHINE, L"SOFTWARE\\Microsoft\\Windows Defender\\Real-Time Protection", L"DisableRealtimeMonitoring", 0, &rtp_dis))
        s->defender_rtp = rtp_dis ? 0 : 1;
    s->modules[12].status = (ov.major <= 5) ? WDI_ST_PARTIAL : WDI_ST_SUCCESS;
    wdi_wcopy(s->modules[12].source, 128, ov.major <= 5 ? L"Registry (UAC/HVCI/TPM unsupported on XP)" : L"Registry(UAC/Firewall/Defender/HVCI)");
}

/* ---------------- WER Parser (semantic Sig[i].Name matching) ---------------- */
void wdi_parse_wer_text(const wchar_t *text, wchar_t *app, size_t app_cap,
                        wchar_t *mod, size_t mod_cap, wchar_t *code, size_t code_cap) {
    app[0] = L'\0'; mod[0] = L'\0'; code[0] = L'\0';
    if (!text) return;
    wchar_t *dup = wdi_wstrdup(text);
    if (!dup) return;
    wchar_t sig_name[12][64]; wchar_t sig_val[12][128];
    memset(sig_name, 0, sizeof(sig_name));
    memset(sig_val, 0, sizeof(sig_val));
    wchar_t evt_type[64] = L"";
    wchar_t *line_ctx = NULL;
    wchar_t *line = wcstok(dup, L"\r\n", &line_ctx);
    while (line) {
        wchar_t *eq = wcschr(line, L'=');
        if (eq) {
            *eq = L'\0';
            wchar_t *k = line, *v = eq + 1;
            wdi_wtrim(k); wdi_wtrim(v);
            if (_wcsicmp(k, L"EventType") == 0) wdi_wcopy(evt_type, 64, v);
            else if (_wcsicmp(k, L"AppName") == 0 && !app[0]) wdi_wcopy(app, app_cap, v);
            else if (_wcsnicmp(k, L"Sig[", 4) == 0) {
                int idx = _wtoi(k + 4);
                if (idx >= 0 && idx < 12) {
                    if (wdi_wcontains_ci(k, L".Name")) wdi_wcopy(sig_name[idx], 64, v);
                    else if (wdi_wcontains_ci(k, L".Value")) wdi_wcopy(sig_val[idx], 128, v);
                }
            }
        }
        line = wcstok(NULL, L"\r\n", &line_ctx);
    }
    for (int i = 0; i < 12; i++) {
        if (!sig_name[i][0] || !sig_val[i][0]) continue;
        if (!app[0] && (wdi_wcontains_ci(sig_name[i], L"Application Name") || wdi_wcontains_ci(sig_name[i], L"\x5E94\x7528\x540D\x79F0")))
            wdi_wcopy(app, app_cap, sig_val[i]);
        else if (!mod[0] && (wdi_wcontains_ci(sig_name[i], L"Fault Module Name") || wdi_wcontains_ci(sig_name[i], L"\x6545\x969C\x6A21\x5757\x540D\x79F0")))
            wdi_wcopy(mod, mod_cap, sig_val[i]);
        else if (!code[0] && (wdi_wcontains_ci(sig_name[i], L"Exception Code") || wdi_wcontains_ci(sig_name[i], L"\x5F02\x5E38\x4EE3\x7801")))
            wdi_wcopy(code, code_cap, sig_val[i]);
        else if (!code[0] && (_wcsicmp(sig_name[i], L"Code") == 0 || wdi_wcontains_ci(sig_name[i], L"BugCheck"))) {
            if (_wcsnicmp(sig_val[i], L"0x", 2) == 0) wdi_wcopy(code, code_cap, sig_val[i]);
            else _snwprintf(code, code_cap, L"0x%s", sig_val[i]);
        }
    }
    if (!app[0] && evt_type[0]) wdi_wcopy(app, app_cap, evt_type);
    free(dup);
}

void wdi_parse_wer_folder_fallback(const wchar_t *folder, wchar_t *app, size_t app_cap,
                                   wchar_t *code, size_t code_cap) {
    app[0] = L'\0'; code[0] = L'\0';
    if (!folder || !folder[0]) return;
    if (_wcsnicmp(folder, L"Kernel_", 7) == 0 || _wcsnicmp(folder, L"BlueScreen_", 11) == 0) {
        int is_k = (_wcsnicmp(folder, L"Kernel_", 7) == 0);
        const wchar_t *p = folder + (is_k ? 7 : 11);
        wchar_t tok[32] = L"";
        size_t i = 0; while (p[i] && p[i] != L'_' && i < 31) { tok[i] = p[i]; i++; } tok[i] = L'\0';
        wdi_wcopy(app, app_cap, is_k ? L"LiveKernelEvent (Folder)" : L"BlueScreen (Folder)");
        if (_wcsnicmp(tok, L"0x", 2) == 0) wdi_wcopy(code, code_cap, tok);
        else _snwprintf(code, code_cap, L"0x%s", tok);
    } else if (_wcsnicmp(folder, L"AppCrash_", 9) == 0) {
        const wchar_t *p = folder + 9;
        wchar_t tok[96] = L"";
        size_t i = 0; while (p[i] && p[i] != L'_' && i < 95) { tok[i] = p[i]; i++; } tok[i] = L'\0';
        if (tok[0]) _snwprintf(app, app_cap, L"%s (from folder)", tok);
    }
}

static void scan_legacy_event_log(WdiSnapshot *s, const wchar_t *channel, int max_items, volatile LONG *cancel) {
    HANDLE hl = OpenEventLogW(NULL, channel);
    if (!hl) {
        DWORD err = GetLastError();
        if (err == ERROR_ACCESS_DENIED)
            wdi_snapshot_add_error(s, channel, L"PermissionDenied", L"OpenEventLogW denied");
        return;
    }
    BYTE buf[32768];
    DWORD read = 0, needed = 0;
    int added = 0;
    int scanned = 0;
    while (!*cancel && added < max_items && scanned < 1500 &&
           ReadEventLogW(hl, EVENTLOG_BACKWARDS_READ | EVENTLOG_SEQUENTIAL_READ, 0,
                         buf, sizeof(buf), &read, &needed)) {
        BYTE *ptr = buf;
        while (ptr < buf + read && added < max_items && scanned < 1500) {
            EVENTLOGRECORD *rec = (EVENTLOGRECORD *)ptr;
            scanned++;
            if (rec->EventType == EVENTLOG_ERROR_TYPE || rec->EventType == EVENTLOG_WARNING_TYPE) {
                DWORD eid = rec->EventID & 0xFFFF;
                const wchar_t *src = (const wchar_t *)(ptr + sizeof(EVENTLOGRECORD));
                const wchar_t *topic = L"System";
                int interesting = (rec->EventType == EVENTLOG_ERROR_TYPE);
                if (wdi_wcontains_ci(src, L"BugCheck") || eid == 41 || eid == 1001 || eid == 6008) { topic = L"BSOD/Power"; interesting = 1; }
                else if (wdi_wcontains_ci(src, L"Disk") || wdi_wcontains_ci(src, L"ntfs") || wdi_wcontains_ci(src, L"stornvme") || wdi_wcontains_ci(src, L"atapi")) { topic = L"Disk/Storage"; interesting = 1; }
                else if (wdi_wcontains_ci(src, L"Display") || wdi_wcontains_ci(src, L"amdkmd") || wdi_wcontains_ci(src, L"nvlddmkm") || eid == 4101) { topic = L"GPU/Display"; interesting = 1; }
                else if (wdi_wcontains_ci(src, L"Application Error") || eid == 1000 || eid == 1002) { topic = L"AppCrash"; interesting = 1; }
                if (interesting) {
                    WdiEventItem *ev = WDI_PUSH(s->events, s->event_count, s->event_cap, WdiEventItem);
                    if (!ev) break;
                    wdi_wcopy(ev->topic, 32, topic);
                    wdi_wcopy(ev->channel, 32, channel);
                    wdi_wcopy(ev->provider, 96, src);
                    wdi_wcopy(ev->level, 24, rec->EventType == EVENTLOG_ERROR_TYPE ? L"Error" : L"Warning");
                    ev->event_id = eid;
                    ev->record_id = rec->RecordNumber;
                    ULONGLONG ull = ((ULONGLONG)rec->TimeGenerated + 11644473600ULL) * 10000000ULL;
                    FILETIME ft; ft.dwLowDateTime = (DWORD)ull; ft.dwHighDateTime = (DWORD)(ull >> 32);
                    wdi_fmt_filetime_local(&ft, ev->time_text, 32);
                    /* Join insertion strings as raw preview */
                    wchar_t msg[512] = L"";
                    if (rec->NumStrings > 0 && rec->StringOffset < rec->Length) {
                        const wchar_t *sp = (const wchar_t *)(ptr + rec->StringOffset);
                        for (WORD si = 0; si < rec->NumStrings && si < 6; si++) {
                            size_t sl = wcslen(sp);
                            if (sl > 0) {
                                size_t cur = wcslen(msg);
                                _snwprintf(msg + cur, 512 - cur, L"%s%s", cur ? L" | " : L"", sp);
                            }
                            sp += sl + 1;
                            if ((const BYTE *)sp >= ptr + rec->Length) break;
                        }
                    }
                    wdi_wcopy(ev->message, 512, msg[0] ? msg : L"(See Event Viewer for localized template)");
                    added++;
                }
            }
            ptr += rec->Length;
        }
    }
    CloseEventLog(hl);
}

void wdi_collect_events_and_dumps(WdiSnapshot *s, volatile LONG *cancel) {
    if (*cancel) return;
    scan_legacy_event_log(s, L"System", 50, cancel);
    scan_legacy_event_log(s, L"Application", 40, cancel);

    /* Minidump enumeration */
    wchar_t win_dir[MAX_PATH], pat[MAX_PATH];
    GetWindowsDirectoryW(win_dir, MAX_PATH);
    _snwprintf(pat, MAX_PATH, L"%s\\Minidump\\*.dmp", win_dir);
    WIN32_FIND_DATAW fd;
    HANDLE hf = FindFirstFileW(pat, &fd);
    if (hf == INVALID_HANDLE_VALUE) {
        DWORD err = GetLastError();
        if (err == ERROR_ACCESS_DENIED) s->minidump_status = WDI_ST_PERMISSION_DENIED;
        else if (err == ERROR_PATH_NOT_FOUND || err == ERROR_FILE_NOT_FOUND) s->minidump_status = WDI_ST_NOT_FOUND;
        else s->minidump_status = WDI_ST_FAILED;
    } else {
        s->minidump_status = WDI_ST_SUCCESS;
        do {
            s->minidump_count++;
            WdiEventItem *ev = WDI_PUSH(s->events, s->event_count, s->event_cap, WdiEventItem);
            if (ev) {
                wdi_wcopy(ev->topic, 32, L"Minidump");
                wdi_wcopy(ev->channel, 32, L"FileSystem");
                wdi_wcopy(ev->level, 24, L"CrashDump");
                wdi_wcopy(ev->provider, 96, fd.cFileName);
                wdi_fmt_filetime_local(&fd.ftLastWriteTime, ev->time_text, 32);
                wchar_t szb[48]; wdi_fmt_bytes(((unsigned long long)fd.nFileSizeHigh << 32) | fd.nFileSizeLow, szb, 48);
                _snwprintf(ev->message, 512, L"%s\\Minidump\\%s (%s)", win_dir, fd.cFileName, szb);
            }
        } while (FindNextFileW(hf, &fd) && s->minidump_count < 20);
        FindClose(hf);
    }

    /* WER ReportArchive (Vista+); DrWatson check on XP */
    wchar_t pd[MAX_PATH], wer_pat[MAX_PATH];
    if (GetEnvironmentVariableW(L"ProgramData", pd, MAX_PATH) > 0) {
        _snwprintf(wer_pat, MAX_PATH, L"%s\\Microsoft\\Windows\\WER\\ReportArchive\\*", pd);
        HANDLE hw = FindFirstFileW(wer_pat, &fd);
        if (hw == INVALID_HANDLE_VALUE) {
            DWORD err = GetLastError();
            s->wer_status = (err == ERROR_ACCESS_DENIED) ? WDI_ST_PERMISSION_DENIED : WDI_ST_NOT_FOUND;
        } else {
            s->wer_status = WDI_ST_SUCCESS;
            do {
                if (!(fd.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) || fd.cFileName[0] == L'.') continue;
                s->wer_count++;
                if (s->wer_count <= 20) {
                    wchar_t app[96] = L"", mod[96] = L"", code[48] = L"";
                    wchar_t rwer[MAX_PATH];
                    _snwprintf(rwer, MAX_PATH, L"%s\\Microsoft\\Windows\\WER\\ReportArchive\\%s\\Report.wer", pd, fd.cFileName);
                    wchar_t *wt = NULL; size_t wlen = 0;
                    if (wdi_read_text_file_auto(rwer, &wt, &wlen, NULL) && wt) {
                        wdi_parse_wer_text(wt, app, 96, mod, 96, code, 48);
                        free(wt);
                    }
                    if (!app[0]) wdi_parse_wer_folder_fallback(fd.cFileName, app, 96, code, 48);
                    WdiEventItem *ev = WDI_PUSH(s->events, s->event_count, s->event_cap, WdiEventItem);
                    if (ev) {
                        wdi_wcopy(ev->topic, 32, L"WER");
                        wdi_wcopy(ev->channel, 32, L"WER");
                        wdi_wcopy(ev->level, 24, L"Crash");
                        wdi_wcopy(ev->provider, 96, app[0] ? app : fd.cFileName);
                        wdi_fmt_filetime_local(&fd.ftLastWriteTime, ev->time_text, 32);
                        _snwprintf(ev->message, 512, L"Code=%s | Module=%s | Folder=%s",
                                   code[0] ? code : L"-", mod[0] ? mod : L"-", fd.cFileName);
                    }
                }
            } while (FindNextFileW(hw, &fd));
            FindClose(hw);
        }
    } else {
        s->wer_status = WDI_ST_UNSUPPORTED;
    }

    s->modules[13].status = WDI_ST_SUCCESS;
    wdi_wcopy(s->modules[13].source, 128, L"advapi32:ReadEventLogW + Minidump + WER/DrWatson");
}
