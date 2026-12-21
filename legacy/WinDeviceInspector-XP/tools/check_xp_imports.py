#!/usr/bin/env python3
"""Verify that a compiled PE32 binary is genuinely compatible with Windows XP SP3 (5.01 x86)."""
import re
import subprocess
import sys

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


def main():
    if len(sys.argv) < 3:
        print("Usage: check_xp_imports.py <objdump> <exe>")
        return 2
    objdump, exe = sys.argv[1], sys.argv[2]
    out = subprocess.check_output([objdump, "-f", "-p", exe], text=True, errors="replace")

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

    dlls = re.findall(r"DLL Name:\s*(\S+)", out)
    for dll in dlls:
        dl = dll.lower()
        for pat in FORBIDDEN_DLL_PATTERNS:
            if re.match(pat, dl):
                errors.append(f"Forbidden DLL static import: {dll}")

    # Parse imported symbol names from Binutils objdump -p output:
    # e.g. "	00036514  <none>  0000  AllocateAndInitializeSid"
    syms = set()
    cur_dll = None
    dll_syms = {}
    for line in out.splitlines():
        md = re.match(r"^\s*DLL Name:\s*(\S+)", line)
        if md:
            cur_dll = md.group(1)
            dll_syms.setdefault(cur_dll, [])
            continue
        ms = re.match(r"^\s+[0-9a-fA-F]+\s+(?:<none>|[0-9]+)\s+[0-9a-fA-F]+\s+(\S+)\s*$", line)
        if ms and cur_dll:
            sym = ms.group(1)
            syms.add(sym)
            dll_syms[cur_dll].append(sym)
    bad_syms = sorted(syms & FORBIDDEN_IMPORTS)
    for sym in bad_syms:
        errors.append(f"Forbidden Vista+/non-XP static API import: {sym}")

    if len(syms) == 0:
        errors.append("Audit parsed 0 imported symbols (regex mismatch!)")

    print(f"XP_AUDIT: {exe}")
    print(f"  SubsystemVersion: {maj_sub}.{min_sub}")
    print(f"  Static DLLs ({len(dlls)}): {', '.join(dlls)}")
    print(f"  Static Symbols checked: {len(syms)}")
    for d in sorted(dll_syms):
        if d.lower() in ("msvcrt.dll", "kernel32.dll", "advapi32.dll", "psapi.dll", "shell32.dll"):
            print(f"    [{d}] ({len(dll_syms[d])}): {', '.join(sorted(dll_syms[d]))}")
    if errors:
        print("  STATUS: FAIL")
        for e in errors:
            print(f"    [ERR] {e}")
        return 1
    print("  STATUS: PASS (genuine PE32 i386 Windows XP 5.01 imports)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
