<p align="center">
  <img src="docs/images/banner.svg" alt="WinDevice-Inspector — Offline Portable Read-Only Windows Device Inspector" width="100%" />
</p>

<p align="center">
  <strong>Offline-First · Portable USB-Ready · Read-Only System Collection · Fixed 15-Chapter Bilingual TXT Report · One-Click Shareable Redaction</strong>
</p>

<p align="center">
  <a href="#version-chooser">Versions</a> ·
  <a href="#ui-preview">UI Preview</a> ·
  <a href="#5-minute-quick-start">Quick Start</a> ·
  <a href="#15-chapter-report-structure">15 Chapters</a> ·
  <a href="#read-only-boundary--privacy">Privacy & Security</a> ·
  <a href="#faq">FAQ</a> ·
  <a href="legacy/WinDeviceInspector-XP/README.md">XP Edition Docs</a> ·
  <a href="README.md">简体中文</a>
</p>

---

## What is WinDevice-Inspector?

**WinDevice-Inspector** is an offline-first, portable Windows hardware and system diagnostic utility designed for everyday users, PC builders, and troubleshooting workflows.

- **Everything in one place**: Collect CPU, GPU, RAM, motherboard/BIOS, storage SMART, display EDID, audio endpoints, network adapters/WLAN/ports, runtimes, startup items, security posture, and crash evidence in one read-only scan.
- **Tiered scan targets (honest performance)**: Offers `Fast` (target `<= 800 ms`), `Full` (target `<= 3 s`), and `Deep` presets with 4-stage timing (`Startup / Elevation / Collection / Save`). Physical-host median timings are `NOT VERIFIED` until benchmarked on the target machine.
- **No auto-update by design**: Strictly offline and portable — download new builds manually from GitHub Releases and verify `SHA256SUMS.txt`.
- **Human- & AI-friendly output**: Generates a deterministic 15-chapter UTF-8 BOM CRLF `.txt` report for fast `Ctrl+F`, in-app import viewing, order/duplicate-sensitive LCS Diff, and one-click AI brief copy.
- **Unaltered real data for owner inspection**: **Live UI views and raw `.txt` reports preserve 100% real public IPv4/IPv6 addresses and hardware identifiers** with zero automatic redaction. Redaction runs only when you explicitly click "Export Shareable Copy" with those toggles enabled.
- **Truly portable**: Zero installer, zero telemetry/upload, zero Windows system setting modifications. Copy it to a folder or USB stick; delete the folder to remove it completely.

> **Current Release (`Latest`)**: **[v1.3.2](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2)** provides both standalone executables: **Flagship `WinDeviceInspector.exe`** (`.NET 10` WPF, Win10/11 x64, `~62.6 MiB`) and **Legacy XP Edition `WinDeviceInspector-XP.exe`** (native Win32 C11 `v1.2.0-legacy-rc8`, `XP SP3 – Win11`, `~384 KiB`).

## Repository Layout

| Path | Purpose |
| :--- | :--- |
| [`src/`](src/) | Flagship `.NET 10` WPF source code (6 layered projects) |
| [`legacy/WinDeviceInspector-XP/`](legacy/WinDeviceInspector-XP/) | Legacy native Win32 C11 source and tests |
| [`tests/`](tests/) | Automated unit tests (`Core` / `Collectors` / `ReportingAndPersistence` / `App`) |
| [`scripts/`](scripts/) | Doc link, SVG, and strict repo-wide PII/secret validator |
| [`.github/`](.github/) | CI workflows (ephemeral TRX Artifacts), Dependabot, PR/Issue templates, `CODEOWNERS` |
| [`docs/PII_EXCEPTIONS.md`](docs/PII_EXCEPTIONS.md) | Exact path + Git blob SHA ledger for owner-retained historical TRX artifacts |
| [`DELIVERY/`](DELIVERY/) | Historical task & delivery records (kept read-only for traceability; not code) |

---

## Version Chooser

```mermaid
flowchart LR
    Start(["Pick your Windows environment"]) --> Q1{"OS version?"}
    Q1 -- "Windows 10 / 11 (x64)" --> Q2{"Preference?"}
    Q1 -- "Windows XP SP3 / Vista / 7 / 8" --> Legacy["Download Legacy XP Edition<br/>WinDeviceInspector-XP.exe (v1.2.0-legacy-rc8)<br/>(Native Win32 · ~384 KiB · Zero deps)"]
    Q2 -- "Full modern UI & features" --> Flagship["Download Flagship (Recommended)<br/>WinDeviceInspector.exe (v1.3.2)<br/>(.NET 10 WPF · Portable)"]
    Q2 -- "Tiny binary, instant start, older PC" --> Legacy
```

| Comparison | Flagship `WinDeviceInspector.exe` (Recommended) | Legacy XP `WinDeviceInspector-XP.exe` |
| :--- | :--- | :--- |
| **Download** | [v1.3.2 Release](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2) | [v1.3.2 Release](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2) |
| **Stack** | C# / `.NET 10` / WPF (x64) | Native Win32 C11 (`PE32 i386`, `5.01`) |
| **Supported OS** | Windows 10 / 11 x64 | Windows XP SP3 / Vista / 7 / 8 / 10 / 11 |
| **Size** | **`65,594,723 bytes` (`~62.6 MiB`)** exe | See Release `SHA256SUMS.txt` (`~384 KiB`) |
| **Dependencies** | Self-contained (no .NET install needed) | Zero (system `msvcrt.dll` only) |
| **Branch** | `main` | `main` (`legacy/WinDeviceInspector-XP/`) |
| **Verification** | `208/208` tests (incl. real `Reports\` & `Shareable\` NTFS Junction block, hardened redaction, full-app XAML/`SoftDark` audit, 15-chapter check) · 0 NuGet vulns · CI publish check | `v1.2.0-legacy-rc8`: adds custom `PortableRoot` redaction · XP import audit `PASS` (`268` syms) · CI tests (XP/Win7 live `NOT VERIFIED`) |

---

## UI Preview

### Flagship `.NET 10` WPF (`v1.2.1` Live Audited Shots)

> **Honest Note**: Flagship and Legacy screenshots below were captured on `v1.2.1` and `rc3` respectively; refreshed multi-DPI (`100%/125%/150%/200%`) captures for `v1.3.x` are pending.

| Empty-State Onboarding & Flexible Toolbar (150% DPI) | `Ctrl+K` Read-Only Global Search |
| :---: | :---: |
| ![Flagship Home](docs/images/flagship-home.png) | ![Flagship Search](docs/images/flagship-search.png) |

<p align="center">
  <b>About Dialog (Release Link + On-Demand Local SHA-256)</b><br/>
  <img src="docs/images/flagship-about.png" alt="Flagship About Dialog" width="520"/>
</p>

### Legacy XP Edition (150% DPI Full Module Gallery)

Live screenshots captured at 150% DPI. **All hostnames, usernames, serials, IPv4/IPv6 addresses, MACs, SSIDs, scan GUIDs, proxy ports, and local paths are redacted (`<HOST>`, `<USER>`, `<SERIAL>`, etc.) and audited (`ZERO PII LEAK - PASS`).**

| System Overview (Summary & double-click jump) | Diagnostics Center (15-chapter selector & status) |
| :---: | :---: |
| ![System Overview](docs/images/ui-overview.png) | ![Diagnostics Center](docs/images/ui-diagnostics.png) |
| **Storage & SMART (Colored status dot & standards)** | **Displays (Multi-monitor EDID & pixel clock/timing)** |
| ![Storage & SMART](docs/images/ui-storage.png) | ![Displays](docs/images/ui-displays.png) |
| **Audio & Peripherals (Default cards & filtering)** | **Network (Status dots, physical NICs & ports)** |
| ![Audio & Peripherals](docs/images/ui-audio.png) | ![Network](docs/images/ui-network.png) |
| **Report Center (Fixed 15-ch UTF-8 BOM preview)** | **Settings (Language, redaction & portable root)** |
| ![Report Center](docs/images/ui-reports.png) | ![Settings](docs/images/ui-settings.png) |

---

## 5-Minute Quick Start

```mermaid
flowchart TD
    S1["1. Download EXE & verify SHA-256<br/>Place in any writable folder or USB"] --> S2["2. Launch EXE<br/>(no silent background scan)"]
    S2 --> S3{"3. Choose scan mode"}
    S3 -- "Full checkup" --> S3A["Click 'Full Scan'<br/>Collects all 15 chapters"]
    S3 -- "Specific modules" --> S3B["Click 'Targeted Scan'<br/>Select modules & start"]
    S3A --> S4["4. Browse in left tree view<br/>Raw TXT saved to Reports/"]
    S3B --> S4
    S4 --> S5{"5. Share or compare?"}
    S5 -- "Quick AI summary" --> S5A["Click 'Copy AI Brief'"]
    S5 -- "Full report" --> S5B["Click 'Export Shareable'<br/>Creates separate redacted copy"]
    S5 -- "Before/After diff" --> S5C["History & Diff -> Sequence LCS Diff"]
```

1. **Verify integrity** (recommended):
   ```powershell
   Get-FileHash .\WinDeviceInspector-XP.exe -Algorithm SHA256
   Get-Content .\SHA256SUMS.txt
   ```
2. **Launch**: Double-click the EXE. It never scans silently on startup. Right-click *Run as administrator* (or use the UAC restart button in Settings) for deeper SMART, `Minidump`, Dirty Bit, and process-path access.
3. **Scan & browse**: Switch language anytime via the top-right `⇄ EN / ⇄ 中文` button, toggle `DEC / HEX` raw SMART values, filter virtual/filter adapters & `TIME_WAIT` connections, double-click rows for untruncated details, and right-click to copy cells or rows.
4. **Share safely**: Raw reports stay untouched under `Reports\`. Shareable redacted copies are written separately to `Reports\Shareable\`.

---

## 15-Chapter Report Structure

| Ch | Section | Key Data | Admin Benefit |
| :---: | :--- | :--- | :--- |
| `[01]` | Computer & OS | Hostname, OS version/Build/UBR, arch, install/boot time, uptime, timezone/locale | — |
| `[02]` | CPU | Model, vendor, identifier, logical threads, estimated clock | — |
| `[03]` | GPU | Model, vendor, VRAM, driver version/date/INF, PCIe link speed/width, virtual flag | Partial |
| `[04]` | Motherboard & BIOS | Baseboard vendor/model/version/serial, BIOS version/date, UEFI/Legacy | — |
| `[05]` | Memory (RAM) | Total/available/load, SMBIOS Type 17 DIMM slot, size, speed, voltage | — |
| `[06]` | PnP Devices | Active devices, class, manufacturer, problem code, instance & hardware IDs | — |
| `[07]` | Drivers | Installed driver versions, dates, INF filenames | — |
| `[08]` | Storage & SMART | Physical disks, bus/partition, drive letters, NVMe/ATA SMART, temp, POH, Dirty Bit | Recommended |
| `[09]` | Displays & Audio | Multi-monitor EDID (model/size/pixel clock/timing/H&V polarity/scale), audio endpoints | — |
| `[10]` | Network & Connections | Adapters, IPv4/IPv6/gateway/DNS, WLAN (SSID/PHY/signal/rate), TCP/UDP ports, proxy, firewall, hosts | More process paths |
| `[11]` | Runtimes & Health | VC++/.NET/WebView2/DirectX/toolchains, startup items, services, pending reboot, PATH conflicts | — |
| `[12]` | Power | AC/DC status, battery health/charge, power plan | — |
| `[13]` | Security | UAC, HVCI, Defender RTP, firewall profile states | Partial |
| `[14]` | Events & Crashes | Recent targeted Error/Warning events, Minidump count/status, WER crash parsing | Recommended |
| `[15]` | Coverage & Sources | 8-state status per chapter, duration, API source, field completeness & error evidence | — |

---

## Read-Only Boundary & Privacy

> **Accurate boundary statement**: System collection is read-only and never modifies Windows settings. The app writes only its own reports, shareable copies, local history index, and config files when triggered by user actions.

- **Raw vs. shareable isolation**: Redaction only writes to `Reports\Shareable\` and never overwrites `Reports\`.
- **IPv6 auto-redaction locked OFF (`TASK-0003-AUDIT-R7`)**: IPv6 addresses are preserved verbatim pending full independent audit; review network reports manually before sharing.
- **Portable-root path safety (`rc3`)**: Atomic writes (`Reports\` and `Reports\Shareable\`), handle-validated reads (diff & history preview), and Vista+ delete-by-handle reject NTFS Junction / ReparsePoint escapes. Supports arbitrary `C:\Users\<USER>\` path redaction and `redact_pnp` instance-suffix redaction.

### Eight-State Honesty Model

`Success` · `Partial` · `PermissionDenied` · `Unsupported` · `Unavailable` · `Failed` · `NotFound` · `NotRun` — unreadable or unsupported items are never disguised as "0 errors" or "healthy".

---

## FAQ

- **Does it need internet or .NET installed?** No. Both editions are offline self-contained executables; the XP edition depends only on native Windows system DLLs.
- **Why does SmartScreen warn?** Personal open-source builds lack a commercial EV code-signing certificate. Always verify `SHA-256` against `SHA256SUMS.txt` on the Release page.
- **What is `NOT VERIFIED` for the XP edition?** Live physical/VM Windows XP SP3 and Windows 7 execution, pre-SSE2 CPUs (e.g., Pentium III), `iaStorVD.sys` vendor miniport SMART passthrough, and interactive UAC consent/decline prompts.
- **How do I uninstall?** Delete the program folder.

---

## Build from Source

- **Legacy XP Edition (Win32 C11, `main` under `legacy/WinDeviceInspector-XP/`)**: Requires `w64devkit` (`i686-w64-mingw32`) and Python 3:
  ```cmd
  cd legacy\WinDeviceInspector-XP
  set W64DEVKIT_BIN=C:\path\to\w64devkit\bin
  build.bat
  build\wdi_legacy_tests.exe
  ```
- **Flagship Edition (`.NET 10` WPF, `main`)**: Run `dotnet test` / `dotnet publish` on Windows with `.NET 10 SDK`.

## Docs & Links

- [中文主页 (README.md)](README.md) · [XP Edition Guide](legacy/WinDeviceInspector-XP/README.md)
- [CHANGELOG.md](CHANGELOG.md) · [SECURITY.md](SECURITY.md) · [CONTRIBUTING.md](CONTRIBUTING.md)
- [Technical Architecture](docs/TECHNICAL_ARCHITECTURE.md) · [Product Requirements Summary](docs/PRODUCT_REQUIREMENTS.md)

## License

Licensed under the [MIT License](LICENSE).
