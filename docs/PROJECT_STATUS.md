# Project Status — WinDevice Inspector

- Repository: https://github.com/r3v01nter/WinDevice-Inspector
- Default branch: `main`
- Status snapshot: 2026-12-04
- Product baseline: owner-confirmed scope in [完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md).
- Current work: product baseline and repository documentation reconciliation.
- Implementation authorization: **Not granted by this documentation update**.
- Build/test and Windows device validation: no new execution performed by this update.

## Current product direction
Offline-first and USB-portable Windows diagnostics; manual full or focused scans; default UAC request with normal-permission fallback; read-only collection; comprehensive current PnP/device inventory; precise current storage, network, Windows configuration, power and security data; targeted relevant event evidence; one fixed-structure bilingual TXT report with Ctrl+F support.

The first chapter is a computer overview and current hardware environment. Device details remain comprehensive; other modules collect data with diagnostic value rather than dumping everything available.

## Report baseline
- First release: TXT only.
- Chinese and English labels appear together in the same report.
- Fixed section order, field labels, report index and report-local identifiers.
- Preserve original system names, IDs, error messages, Provider, Event ID and timestamps.
- UTF-8 with BOM; CRLF; readable in Notepad, Word, macOS and mobile text viewers.
- Full scan: one full report; focused scan: corresponding topic report.
- Default output: USB drive `Reports` folder.
- No first-release JSON/XLSX/HTML/PDF/ZIP report package.

## Engineering decisions retained as starting points
- C# / .NET 10 LTS / WPF; Windows 11 x64 initial target.
- Root-level `WinDeviceInspector.sln` location was previously approved.
- Separate `WinDeviceInspector.Persistence` project boundary was previously approved.
- Existing Stage B R4 plan passed an independent static review as a historical planning baseline.

These decisions do not prove the old plan supports the updated product scope. Report architecture, data contracts, collection modules, permissions, portability, tests and old R4 boundaries require an explicit impact review before new implementation authorization.

## Status boundaries
| Item | Current status |
|---|---|
| Updated product requirements | Owner-confirmed direction documented |
| Repository documentation reconciliation | Updated in this change |
| Technical feasibility / architecture impact review | Pending |
| Revised implementation task brief | Pending |
| New implementation authorization | Not granted |
| Build / automated tests / Windows device validation | Not run by this documentation update |
| Final product acceptance | Not started |

Historical task reviews, delivery records and archived files remain preserved. A prior static review result remains a historical fact and is not retroactively rewritten.
