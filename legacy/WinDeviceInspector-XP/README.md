# WinDevice-Inspector Legacy (XP SP3 – Win11)

Native Win32 C11 (`PE32 i386`, `SubsystemVersion 5.01`) edition of WinDevice-Inspector designed to run on **Windows XP SP3, Vista, Windows 7, Windows 8/8.1, Windows 10, and Windows 11** with **zero `.NET` or external runtime dependencies**.

- **Branch**: `feat/legacy-xp-win32` (does not modify the flagship `.NET 10` app on `delivery/TASK-0008-audio-ui-refinement` or `main`).
- **UI**: Classic AIDA64 / Windows Device Manager Win32 layout mirroring the flagship app:
  - Pure-text Menu Bar (`文件/扫描/工具/帮助`)
  - Flat hover-highlighted Toolbar (`全面扫描`, `专项扫描`, `取消`, `导出分享副本`, `打开报告目录`, `刷新历史`, `复制 AI 简报`, active report badge, instant `⇄ EN` toggle)
  - Draggable Splitter + Left `SysTreeView32` with native `SetupDiLoadClassIcon` Device Manager icons (4 groups, 14 pages)
  - Interactive selector cards (`Memory`, `Storage & SMART` with DEC/HEX toggle, `Displays & EDID`, `Audio`, `Network`) + `SysListView32` grids with right-click copy & double-click detail popups
  - Bottom Status Bar with privilege badge (`管理员模式`/`标准用户`), progress bar, status message, and portable root path.

## Key Technical Highlights
- **Zero Vista+/UCRT static imports**: Verified by `tools/check_xp_imports.py` (240 symbols across 14 XP-era DLLs, `msvcrt.dll` only).
- **Dynamic Runtime Upgrades (no static link penalties)**:
  - `RtlGetVersion` (accurate Win8.1/10/11 versions)
  - `GetSystemFirmwareTable('RSMB')` (SMBIOS Type 0/1/2/17 DIMM parsing on 2003/XP x64/Vista+)
  - `CM_Get_DevNode_PropertyW` (PCIe link speed/width using correct PIDs `9/10/11/12` on Vista+)
  - `MMDeviceAPI` pure-C COM vtable (untruncated names, `Active`/`Disabled`/`Unplugged`/`NotPresent`, `DefaultPlay`/`DefaultRec`/`DefaultComm` on Vista+; seamless `winmm.dll` fallback on XP)
  - `GetAdaptersAddresses` + `GetExtendedTcpTable`/`GetExtendedUdpTable` + `wlanapi.dll` (SSID/PHY/Signal/Rate)
  - `GetDpiForMonitor` (per-monitor DPI on Win8.1+; `GetDeviceCaps` fallback on XP/7)
  - `PowerGetActiveScheme` / `GetFinalPathNameByHandleW`
- **Core Compatibility**:
  - Pure-C FIPS 180-4 SHA-256 (zero `bcrypt.dll`)
  - Full 128-byte EDID parser (PNP ID, model, physical size, Detailed Timing pixel clock/porches/polarity)
  - ATA `SMART_RCV_DRIVE_DATA` + NVMe Health Log (`PropertyId` 49/50, `NSID` 0/`0xFFFFFFFF`)
  - `advapi32:OpenEventLogW`/`ReadEventLogW` + `Minidump` + `WER` semantic parser
  - Order- and multiplicity-aware LCS Diff engine + Redaction engine with **IPv6 auto-redaction permanently locked OFF (`TASK-0003-AUDIT-R7`)**
  - ReparsePoint / NTFS Junction escape protection on portable report operations

## Build & Verify
```cmd
build.bat
build\wdi_legacy_tests.exe
```
Requires `w64devkit` (`i686-w64-mingw32`, GCC + windres + objdump) and Python 3 (for `tools/check_xp_imports.py`).

## Known Limitations (Honest Disclosure)
- **Physical/VM Windows XP SP3 & Windows 7 execution**: Not yet tested on live XP/Win7 machines (`NOT VERIFIED`); verified statically via PE32 `5.01` import audit and empirically on Windows 11 Build 26300.
- **SSE2 CRT**: `w64devkit-x86-2.12.1` builds its runtime with `-march=pentium4 -mfpmath=sse`, so CPUs older than Pentium 4 / Athlon 64 (e.g., Pentium III without SSE2) may not run the binary.
- **Audio fallback on XP**: `winmm.dll` truncates device names to 31 characters (`MAXPNAMELEN=32`); Vista+ uses `MMDeviceAPI` with full names.
- **Windows XP `GetTickCount`**: Uptime wraps every 49.7 days.
- **Windows XP `SetFileInformationByHandle`**: Absent on XP, so safe-delete re-checks ReparsePoint chain right before `DeleteFileW` rather than delete-by-handle.
- **Intel RST VMD (`iaStorVD.sys`)**: Proprietary vendor `IOCTL_SCSI_MINIPORT`/CSMI pass-through is intentionally not implemented.
- **UI Screenshots & DPI Manual QA**: GUI smoke test passed (`HWND` live & clean exit), while manual click-through across all 14 pages and 100%/125%/150% DPI remains `NOT VERIFIED`.
