#!/usr/bin/env python3
"""Static PE32 import/allowlist audit for WinDeviceInspector-XP (Windows XP SP3 5.01 x86).

NOTE: Static import/DLL allowlist auditing CANNOT prove runtime compatibility on
Windows XP SP3 (e.g., API semantics, CPU SSE2 availability, or driver behavior).
"""
import re
import subprocess
import sys

# Tight allowlist of genuine Windows XP SP3 system DLLs allowed as static imports.
ALLOWED_XP_DLLS = {
    "advapi32.dll", "cfgmgr32.dll", "comctl32.dll", "comdlg32.dll", "gdi32.dll",
    "iphlpapi.dll", "kernel32.dll", "msvcrt.dll", "netapi32.dll", "ntdll.dll",
    "ole32.dll", "oleaut32.dll", "powrprof.dll", "psapi.dll", "rpcrt4.dll",
    "secur32.dll", "setupapi.dll", "shell32.dll", "shlwapi.dll", "user32.dll",
    "version.dll", "winmm.dll", "winspool.drv", "ws2_32.dll",
}

# Verified symbol-level allowlist for core XP SP3 runtime DLLs (any unlisted Vista+/unknown API fails).
ALLOWED_XP_SYMBOLS = {
    "advapi32.dll": {
        "AllocateAndInitializeSid", "CheckTokenMembership", "CloseEventLog", "CloseServiceHandle",
        "EnumServicesStatusExW", "FreeSid", "GetTokenInformation", "GetUserNameW", "OpenEventLogW",
        "OpenProcessToken", "OpenSCManagerW", "OpenServiceW", "QueryServiceConfigW", "ReadEventLogW",
        "RegCloseKey", "RegEnumKeyW", "RegEnumValueW", "RegOpenKeyExW", "RegQueryValueExW",
    },
    "kernel32.dll": {
        "CloseHandle", "CreateDirectoryW", "CreateFileW", "CreateThread", "CreateToolhelp32Snapshot",
        "DeleteCriticalSection", "DeleteFileW", "DeviceIoControl", "EnterCriticalSection",
        "FileTimeToLocalFileTime", "FileTimeToSystemTime", "FindClose", "FindFirstFileW", "FindNextFileW",
        "FlushFileBuffers", "FreeLibrary", "GetCommandLineW", "GetComputerNameW", "GetCurrentProcess",
        "GetCurrentProcessId", "GetDiskFreeSpaceExW", "GetDriveTypeW", "GetEnvironmentVariableW",
        "GetFileAttributesExW", "GetFileAttributesW", "GetFileInformationByHandle", "GetFileSizeEx",
        "GetFullPathNameW", "GetLastError", "GetLocalTime", "GetLocaleInfoW", "GetLogicalDriveStringsW",
        "GetLongPathNameW", "GetModuleFileNameW", "GetModuleHandleA", "GetModuleHandleW",
        "GetPrivateProfileIntW", "GetPrivateProfileStringW", "GetProcAddress", "GetStartupInfoA",
        "GetSystemDirectoryW", "GetSystemInfo", "GetSystemPowerStatus", "GetSystemTimeAsFileTime",
        "GetTickCount", "GetTimeZoneInformation", "GetVersionExW", "GetVolumeInformationW",
        "GetWindowsDirectoryW", "GlobalAlloc", "GlobalLock", "GlobalMemoryStatus", "GlobalUnlock",
        "InitializeCriticalSection", "IsDBCSLeadByte", "LeaveCriticalSection", "LoadLibraryW",
        "LocalFree", "MoveFileExW", "MulDiv", "MultiByteToWideChar", "OpenProcess", "Process32FirstW",
        "Process32NextW", "ReadFile", "SetFilePointerEx", "SetUnhandledExceptionFilter", "Sleep",
        "TlsGetValue", "VirtualProtect", "VirtualQuery", "WaitForSingleObject", "WideCharToMultiByte",
        "WriteFile", "WritePrivateProfileSectionW", "WritePrivateProfileStringW",
    },
    "psapi.dll": {"GetModuleFileNameExW"},
    "shell32.dll": {
        "CommandLineToArgvW", "ExtractIconExW", "SHBrowseForFolderW", "SHGetPathFromIDListW", "ShellExecuteW",
    },
    "msvcrt.dll": {
        "__getmainargs", "__lc_codepage", "__p___initenv", "__p___mb_cur_max", "__p__acmdln",
        "__p__commode", "__p__fmode", "__p__iob", "__set_app_type", "__setusermatherr", "_amsg_exit",
        "_cexit", "_errno", "_initterm", "_snprintf", "_snwprintf", "_vsnwprintf", "_wcsicmp",
        "_wcsnicmp", "_wtoi", "abort", "atexit", "calloc", "exit", "fflush", "fprintf", "free",
        "iswctype", "localeconv", "malloc", "memcpy", "memmove", "memset", "qsort", "realloc",
        "setvbuf", "signal", "strlen", "strncmp", "towlower", "vfprintf", "wcschr", "wcscmp",
        "wcscspn", "wcslen", "wcsncmp", "wcsrchr", "wcsspn", "wcsstr",
    },
}

FORBIDDEN_DLL_PATTERNS = [
    r"^ucrtbase\.dll$",
    r"^api-ms-win-.*",
    r"^vcruntime\d+.*\.dll$",
    r"^msvcp\d+.*\.dll$",
    r"^msvcr(?!t\.dll)\d+.*\.dll$",
    r"^libwinpthread.*",
    r"^libgcc_s_.*",
    r"^libstdc\+\+.*",
    r"^bcrypt\.dll$",
    r"^shcore\.dll$",
    r"^wlanapi\.dll$",
    r"^dwmapi\.dll$",
    r"^wevtapi\.dll$",
    r"^mmdevapi\.dll$",
    r"^propsys\.dll$",
]

FORBIDDEN_IMPORTS = {
    # Vista+ Kernel32
    "GetTickCount64",
    "InitializeConditionVariable",
    "SleepConditionVariableCS",
    "SleepConditionVariableSRW",
    "WakeConditionVariable",
    "WakeAllConditionVariable",
    "InitializeSRWLock",
    "AcquireSRWLockExclusive",
    "AcquireSRWLockShared",
    "ReleaseSRWLockExclusive",
    "ReleaseSRWLockShared",
    "InitOnceExecuteOnce",
    "InitOnceBeginInitialize",
    "InitOnceComplete",
    "GetFinalPathNameByHandleW",
    "GetFinalPathNameByHandleA",
    "QueryFullProcessImageNameW",
    "QueryFullProcessImageNameA",
    "GetSystemFirmwareTable",
    "GetLogicalProcessorInformation",
    "GetLogicalProcessorInformationEx",
    "GetProductInfo",
    "SetFileInformationByHandle",
    "GetFileInformationByHandleEx",
    "CreateSymbolicLinkW",
    "CreateSymbolicLinkA",
    "LocaleNameToLCID",
    "LCIDToLocaleName",
    "GetThreadUILanguage",
    "GetUserDefaultLocaleName",
    "K32GetModuleFileNameExW",
    "K32GetProcessImageFileNameW",
    "K32EnumProcesses",
    # Vista+ Advapi32
    "RegGetValueW",
    "RegGetValueA",
    "RegDeleteTreeW",
    # Vista+ Shell32
    "SHGetStockIconInfo",
    "SHGetKnownFolderPath",
    "SHCreateItemFromParsingName",
    # Vista+ User32 / DPI
    "SetProcessDPIAware",
    "SetProcessDpiAwarenessContext",
    "SetThreadDpiAwarenessContext",
    "GetDpiForMonitor",
    "GetDpiForWindow",
    "GetDpiForSystem",
    "AddClipboardFormatListener",
    # XP SP2+ / Vista+ IPHLPAPI (must be dynamically loaded for widest XP safety)
    "GetExtendedTcpTable",
    "GetExtendedUdpTable",
    "GetIfTable2",
    "GetIfEntry2",
    # Vista+ PowrProf
    "PowerGetActiveScheme",
    "PowerReadFriendlyName",
    # MSVCR80+/Vista+ CRT functions missing from Windows XP SP3 msvcrt.dll
    "wcstok_s",
    "strtok_s",
    "strnlen",
    "wcsnlen",
    "memcpy_s",
    "memmove_s",
    "strcpy_s",
    "wcscpy_s",
    "strncpy_s",
    "wcsncpy_s",
    "sprintf_s",
    "swprintf_s",
    "_snwprintf_s",
    "_vsnwprintf_s",
    "fopen_s",
    "_wfopen_s",
    "_mktime64",
    "_gmtime64_s",
    "_localtime64_s",
    "_wsplitpath_s",
    "__iob_func",
}


def audit_objdump_output(out: str, exe_label: str = "<input>"):
    """Parse objdump -f -p text and return (errors, maj_sub, min_sub, dlls, syms, delay_syms, dll_syms)."""
    errors = []
    if "pei-i386" not in out:
        errors.append("Binary is not PE32 i386 (required for Windows XP x86).")

    def find_ver(name):
        m = re.search(rf"{name}\s+([0-9]+)", out)
        return int(m.group(1)) if m else None

    maj_sub = find_ver("MajorSubsystemVersion")
    min_sub = find_ver("MinorSubsystemVersion")
    if (maj_sub, min_sub) != (5, 1):
        errors.append(f"SubsystemVersion is {maj_sub}.{min_sub}, expected 5.1 (Windows XP).")

    dlls = []
    syms = set()
    delay_syms = set()
    dll_syms = {}
    cur_dll = None
    in_delay_section = False

    for line in out.splitlines():
        if re.search(r"Delay Import", line, re.IGNORECASE):
            in_delay_section = True
            cur_dll = None
            continue
        if re.match(r"^(?:The Import Tables|The Export Tables|The Resource Table|The Exception Table|PE File Base Relocations|The Debug Directory)", line):
            if not re.search(r"Delay Import", line, re.IGNORECASE):
                in_delay_section = False
                cur_dll = None
            continue

        md = re.match(r"^\s*DLL Name:\s*(\S+)", line)
        if md:
            cur_dll = md.group(1)
            dlls.append(cur_dll)
            dll_syms.setdefault(cur_dll, [])
            continue

        # Binutils objdump -p delay import DLL header: "Name: foo.dll" or "	DLL: foo.dll"
        if in_delay_section:
            mdd = re.match(r"^\s*(?:DLL|Name):\s*(\S+\.dll|\S+\.drv)\s*$", line, re.IGNORECASE)
            if mdd:
                cur_dll = mdd.group(1)
                dlls.append(cur_dll)
                dll_syms.setdefault(cur_dll, [])
                continue

        ms = re.match(r"^\s+[0-9a-fA-F]+\s+(?:<none>|[0-9]+)\s+[0-9a-fA-F]+\s+(\S+)\s*$", line)
        if ms and cur_dll:
            sym = ms.group(1)
            syms.add(sym)
            if in_delay_section:
                delay_syms.add(sym)
            dll_syms[cur_dll].append(sym)

    seen_dlls = set()
    unique_dlls = []
    for dll in dlls:
        dl = dll.lower()
        if dl in seen_dlls:
            continue
        seen_dlls.add(dl)
        unique_dlls.append(dll)
        for pat in FORBIDDEN_DLL_PATTERNS:
            if re.match(pat, dl):
                errors.append(f"Forbidden DLL import: {dll}")
        if dl not in ALLOWED_XP_DLLS:
            errors.append(f"Unallowlisted non-XP/unexpected DLL import: {dll}")

    bad_syms = sorted(syms & FORBIDDEN_IMPORTS)
    for sym in bad_syms:
        kind = "delay-load" if sym in delay_syms else "static"
        errors.append(f"Forbidden Vista+/non-XP {kind} API import: {sym}")

    # Symbol-level allowlist enforcement on core XP runtime DLLs (catches unlisted Vista+ APIs like CancelIoEx!)
    for d, imported in dll_syms.items():
        dl = d.lower()
        allowed = ALLOWED_XP_SYMBOLS.get(dl)
        if allowed is not None:
            for sym in imported:
                if sym not in allowed:
                    errors.append(f"Unallowlisted symbol in {d}: {sym}")

    if len(syms) == 0:
        errors.append("Audit parsed 0 imported symbols (regex mismatch or stripped table!)")

    return errors, maj_sub, min_sub, unique_dlls, syms, delay_syms, dll_syms


def run_self_test() -> int:
    clean_dump = """
file format pei-i386
MajorSubsystemVersion\t5
MinorSubsystemVersion\t1
The Import Tables:
\tDLL Name: KERNEL32.dll
\t00036510  <none>  0000  CreateFileW
\tDLL Name: msvcrt.dll
\t00036514  <none>  0000  _snwprintf
"""
    errs, *_ = audit_objdump_output(clean_dump, "synthetic_clean")
    assert not errs, f"Expected clean synthetic dump to pass, got: {errs}"

    bad_api_dump = clean_dump + "\t00036518  <none>  0000  GetTickCount64\n"
    errs, *_ = audit_objdump_output(bad_api_dump, "synthetic_vista_api")
    assert any("GetTickCount64" in e for e in errs), f"Expected GetTickCount64 failure, got: {errs}"

    bad_crt_dump = clean_dump + "\t00036518  <none>  0000  strnlen\n"
    errs, *_ = audit_objdump_output(bad_crt_dump, "synthetic_strnlen")
    assert any("strnlen" in e for e in errs), f"Expected strnlen failure, got: {errs}"

    bad_dll_dump = clean_dump + "\tDLL Name: bcrypt.dll\n\t00036520  <none>  0000  BCryptOpenAlgorithmProvider\n"
    errs, *_ = audit_objdump_output(bad_dll_dump, "synthetic_bcrypt")
    assert any("bcrypt.dll" in e.lower() for e in errs), f"Expected bcrypt.dll failure, got: {errs}"

    unallowlisted_dll_dump = clean_dump + "\tDLL Name: uxtheme.dll\n\t00036520  <none>  0000  SetWindowTheme\n"
    errs, *_ = audit_objdump_output(unallowlisted_dll_dump, "synthetic_unallowlisted_dll")
    assert any("Unallowlisted" in e and "uxtheme.dll" in e.lower() for e in errs), f"Expected allowlist failure, got: {errs}"

    delay_load_dump = clean_dump + """
The Delay Import Tables:
\tDLL Name: ADVAPI32.dll
\t00037000  <none>  0000  RegGetValueW
"""
    errs, *_ = audit_objdump_output(delay_load_dump, "synthetic_delay_load")
    assert any("delay-load" in e and "RegGetValueW" in e for e in errs), f"Expected delay-load failure, got: {errs}"

    # Unlisted Vista+ API NOT in legacy blacklist (CancelIoEx) must FAIL symbol-level allowlist!
    unlisted_vista_dump = clean_dump + "\t00036518  <none>  0000  CancelIoEx\n"
    errs, *_ = audit_objdump_output(unlisted_vista_dump, "synthetic_cancelioex")
    assert any("Unallowlisted symbol" in e and "CancelIoEx" in e for e in errs), f"Expected CancelIoEx allowlist failure, got: {errs}"

    print("SELF_TEST: PASS (7/7 negative/positive PE32 XP symbol-allowlist assertions)")
    return 0


def main():
    if len(sys.argv) == 2 and sys.argv[1] == "--self-test":
        return run_self_test()
    if len(sys.argv) < 3:
        print("Usage: check_xp_imports.py <objdump> <exe> | --self-test")
        return 2
    objdump, exe = sys.argv[1], sys.argv[2]
    out = subprocess.check_output([objdump, "-f", "-p", exe], text=True, errors="replace")
    errors, maj_sub, min_sub, dlls, syms, delay_syms, dll_syms = audit_objdump_output(out, exe)

    print(f"XP_AUDIT: {exe}")
    print(f"  SubsystemVersion: {maj_sub}.{min_sub}")
    print(f"  Imported DLLs ({len(dlls)}): {', '.join(dlls)}")
    print(f"  Imported Symbols checked: {len(syms)} (delay-load: {len(delay_syms)})")
    symbol_allowlisted = sum(1 for d in dll_syms if d.lower() in ALLOWED_XP_SYMBOLS)
    print(f"  Symbol-allowlisted DLLs: {symbol_allowlisted}/{len(dlls)} (core runtime); remaining {len(dlls) - symbol_allowlisted}/{len(dlls)}: DLL-allowlist + forbidden-API blacklist")
    for d in sorted(dll_syms):
        tag = "allowlist" if d.lower() in ALLOWED_XP_SYMBOLS else "blacklist"
        print(f"    [{d}] ({len(dll_syms[d])}, {tag}): {', '.join(sorted(dll_syms[d]))}")
    if errors:
        print("  STATUS: FAIL")
        for e in errors:
            print(f"    [ERR] {e}")
        return 1
    print(f"  STATUS: PASS (static PE32 i386 / 5.01 audit: {symbol_allowlisted}/{len(dlls)} DLLs symbol-allowlisted; runtime XP SP3 compatibility NOT VERIFIED)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
