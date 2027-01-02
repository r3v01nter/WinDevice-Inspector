@echo off
setlocal enabledelayedexpansion

set "SCRIPT_DIR=%~dp0"
if "%W64DEVKIT_BIN%"=="" (
    for %%I in (gcc.exe) do set "FOUND_GCC=%%~$PATH:I"
    if not "!FOUND_GCC!"=="" (
        for %%F in ("!FOUND_GCC!") do set "W64DEVKIT_BIN=%%~dpF"
        if "!W64DEVKIT_BIN:~-1!"=="\" set "W64DEVKIT_BIN=!W64DEVKIT_BIN:~0,-1!"
    )
)
if "%W64DEVKIT_BIN%"=="" (
    echo [ERROR] gcc.exe not found in PATH and W64DEVKIT_BIN is not set.
    echo         Download w64devkit x86 and run: set W64DEVKIT_BIN=C:\path\to\w64devkit\bin
    exit /b 1
)
if not exist "%W64DEVKIT_BIN%\gcc.exe" (
    echo [ERROR] gcc.exe not found in %W64DEVKIT_BIN%
    exit /b 1
)
set "PATH=%W64DEVKIT_BIN%;%PATH%"
set "CC=gcc"
set "WINDRES=windres"
set "OBJDUMP=objdump"

if not exist "%SCRIPT_DIR%build" mkdir "%SCRIPT_DIR%build"

echo [1/4] Compiling Win32 resources...
"%WINDRES%" -I "%SCRIPT_DIR%res" "%SCRIPT_DIR%res\app.rc" -O coff -o "%SCRIPT_DIR%build\app.res"
if errorlevel 1 exit /b 1

REM Note (C13): w64devkit-x86-2.12.1 runtime libraries are prebuilt with SSE2; passing -mno-sse2
REM here does not eliminate SSE2 from CRT/libgcc, so Pentium III (non-SSE2) remains unsupported.
set "CFLAGS=-std=c11 -O2 -Wall -Wextra -Wno-unused-parameter -march=i686 -mtune=generic -ffunction-sections -fdata-sections -D_WIN32_WINNT=0x0501 -DWINVER=0x0501 -DUNICODE -D_UNICODE -DWIN32_LEAN_AND_MEAN"
set "LDFLAGS=-mwindows -s -Wl,--gc-sections -Wl,--subsystem,windows:5.01 -Wl,--major-os-version,5 -Wl,--minor-os-version,1 -Wl,--large-address-aware"
set "LIBS=-lcomctl32 -lcomdlg32 -lsetupapi -ladvapi32 -lshell32 -lshlwapi -lole32 -loleaut32 -luuid -luser32 -lgdi32 -lwinmm -liphlpapi -lws2_32 -lpsapi"

echo [2/4] Building WinDeviceInspector-XP.exe (PE32 i686, Windows XP 5.01)...
"%CC%" %CFLAGS% ^
    -I "%SCRIPT_DIR%src" -I "%SCRIPT_DIR%res" ^
    "%SCRIPT_DIR%src\main.c" ^
    "%SCRIPT_DIR%src\wdi_str.c" ^
    "%SCRIPT_DIR%src\wdi_model.c" ^
    "%SCRIPT_DIR%src\wdi_icons.c" ^
    "%SCRIPT_DIR%src\wdi_collect.c" ^
    "%SCRIPT_DIR%src\wdi_collect_hw.c" ^
    "%SCRIPT_DIR%src\wdi_collect_sys.c" ^
    "%SCRIPT_DIR%src\wdi_collect_net.c" ^
    "%SCRIPT_DIR%src\wdi_report.c" ^
    "%SCRIPT_DIR%src\wdi_ui.c" ^
    "%SCRIPT_DIR%src\wdi_ui_pages.c" ^
    "%SCRIPT_DIR%src\wdi_ui_dialogs.c" ^
    "%SCRIPT_DIR%build\app.res" ^
    -o "%SCRIPT_DIR%build\WinDeviceInspector-XP.exe" %LDFLAGS% %LIBS%
if errorlevel 1 exit /b 1

echo [3/4] Building wdi_legacy_tests.exe...
"%CC%" -std=c11 -O2 -Wall -Wextra -Wno-unused-parameter -march=i686 -mtune=generic ^
    -D_WIN32_WINNT=0x0501 -DWINVER=0x0501 -DUNICODE -D_UNICODE -DWIN32_LEAN_AND_MEAN ^
    -I "%SCRIPT_DIR%src" ^
    "%SCRIPT_DIR%tests\wdi_unit_tests.c" ^
    "%SCRIPT_DIR%src\wdi_str.c" ^
    "%SCRIPT_DIR%src\wdi_model.c" ^
    "%SCRIPT_DIR%src\wdi_collect_hw.c" ^
    "%SCRIPT_DIR%src\wdi_collect_sys.c" ^
    "%SCRIPT_DIR%src\wdi_collect_net.c" ^
    "%SCRIPT_DIR%src\wdi_report.c" ^
    -o "%SCRIPT_DIR%build\wdi_legacy_tests.exe" ^
    -mconsole -s -Wl,--subsystem,console:5.01 -Wl,--major-os-version,5 -Wl,--minor-os-version,1 ^
    -lsetupapi -ladvapi32 -lshell32 -lshlwapi -lole32 -loleaut32 -luuid -luser32 -lgdi32 -lwinmm -liphlpapi -lws2_32 -lpsapi
if errorlevel 1 exit /b 1

echo [4/4] Auditing PE32 Windows XP static imports...
python "%SCRIPT_DIR%tools\check_xp_imports.py" "%W64DEVKIT_BIN%\%OBJDUMP%.exe" "%SCRIPT_DIR%build\WinDeviceInspector-XP.exe"
if errorlevel 1 exit /b 1

echo [DONE] Build and XP PE audit succeeded!
