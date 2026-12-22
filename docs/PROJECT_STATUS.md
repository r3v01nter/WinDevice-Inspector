# Project Status — WinDevice-Inspector

- **Repository**: https://github.com/r3v01nter/WinDevice-Inspector (`PUBLIC`, `MIT License`)
- **Default branch**: `main`（唯一活跃主分支；同时承载旗舰版与兼容版）
- **Status snapshot**: `2026-12-22`（对应统一正式版 **`v1.3.2`**）
- **Dual CI**: `.github/workflows/dotnet-flagship-ci.yml` + `.github/workflows/legacy-xp-ci.yml`

## Current Implementation & Release Summary
| Track | Edition | Stack | Key Status |
|---|---|---|---|
| **Flagship** | `WinDeviceInspector.exe` (`v1.3.2`) | C# / `.NET 10` / WPF (`win-x64` self-contained single-file) | Fixed 15-chapter TXT report (`ZhCn` / `EnUs` / `BilingualZhEn`), handle-relative `PortableReportStore` & `LocalScanHistoryStore` (blocks NTFS Junction / Symlink / TOCTOU), hardened `ReportRedactionService` (field-level user/proxy-cred/extended-serial/SSID/PortableRoot), full `SoftDark` theme + all-XAML CI audit, `NoMedia`/0B guard & `--skip-usb-smart`, NVMe/ATA/SAT-16/SCSI LOG SENSE/RPM read-only probes |
| **Legacy XP** | `WinDeviceInspector-XP.exe` (`v1.2.0-legacy-rc8`) | Native Win32 C11 (`PE32 i386`, `5.01`) | Fixed 15-chapter TXT report, atomic root-scoped write & ReparsePoint checks, explicit `PortableRoot` redaction in shareable copies, static PE32 import audit (`268` symbols, zero Vista+ static deps), CI-pinned `w64devkit` toolchain |

## Security & Privacy Gate Status
- **IPv6 Auto-Redaction (`TASK-0003-AUDIT-R7`)**: **LOCKED DISABLED** across both editions until independent review completes. Shareable copies always emit an explicit warning banner.
- **Read-Only Collection**: Zero write/format/firmware CDBs issued; `GENERIC_READ | GENERIC_WRITE` is opened strictly as required by Windows storage port drivers for `SMART_RCV_DRIVE_DATA` (`0x0007C088`) and `IOCTL_SCSI_PASS_THROUGH_DIRECT` (`0x0004D014`).
- **Handle-Relative Persistence**: Both `LocalScanHistoryStore` and primary `PortableReportStore` writes (`Reports\` and `Reports\Shareable\`) hold delete-locked directory chains, reject `ReparsePoint`/Junction/Symlink segments, verify volume/FileId identity, flush before rename, and enforce `ReplaceIfExists = 0`.
- **Fallback Save Trust Boundary (`TryWriteNewFileAtomicallyInExplicitDirectory`)**: When primary storage fails and the user explicitly selects a fallback save directory, the handle-relative write boundary is enforced **after opening the user-selected final directory**—strictly rejecting the final directory itself or an existing target candidate file if it is a `ReparsePoint`/Junction/Symlink (with `ReplaceIfExists = 0` collision safety and post-rename `FileId` verification), while intentionally permitting redirected ancestor directories such as OneDrive.

## Remaining `NOT VERIFIED` Boundaries
- Physical or VM **Windows XP SP3** and **Windows 7** live execution of `WinDeviceInspector-XP.exe`.
- Multi-DPI (`100%` / `125%` / `150%`) and `SoftDark` desktop live screenshot re-audit after `v1.3.2`.
- Interactive UAC consent / decline (`Win32 1223`) flow.
- Pre-SSE2 CPUs (e.g., Pentium III).
- Vendor RAID / RST / VMD (`iaStorVD`) SMART pass-through.
- Commercial EV / SignPath open-source code signing certificate.

## Known Maintenance Debt (Optional Future Work)
- `MainViewModel.cs` (`~4.2k` lines) and `MainWindow.xaml` (`~2.8k` lines) remain monolithic; future splitting should proceed cleanly by responsibility (`Storage`, `Audio`, `History`, `GlobalSearch`, `Export`) rather than broad churn.

## Historical Snapshot
Prior to `v1.2.0` (`2026-12-04`), this file tracked the early Stage B-Plan R4 documentation reconciliation before implementation began. Historical task reviews and delivery artifacts remain archived in `DELIVERY/` and `docs/archive/`.
