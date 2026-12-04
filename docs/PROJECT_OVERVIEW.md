# Project Overview — WinDevice Inspector

## Definition
An offline-first, USB-portable Windows diagnostic utility that comprehensively inventories current hardware/PnP devices, precisely collects relevant current system/storage/network/power/Windows/security evidence, and produces a fixed-structure bilingual TXT report.

## Product principles
- Comprehensive PnP/device enumeration; report simplicity must not reduce device coverage.
- Targeted collection elsewhere; current state first, relevant recent events only.
- Preserve actual values, original names, source, timestamps, errors and collection state.
- No unsupported root-cause inference.
- User-initiated, explicitly confirmed, read-only scans.
- Offline and portable; no third-party hardware-monitor dependency.
- One bilingual, fixed-section, Ctrl+F-searchable TXT report.
- Default masking of direct identifiers is adjustable; raw evidence and redacted copy remain separate.

## Scan journey
1. Open portable app; no automatic scan.
2. Choose full scan or focused module scan.
3. Review scope, purpose, privilege and sensitive-data notice.
4. Request administrator permission by default; if declined, continue where possible with normal permissions.
5. Run independent modules with progress, cancellation, bounded concurrency and per-module timeouts.
6. Preserve partial results and mark every unavailable/unsupported/denied/failed item.
7. Generate TXT report in USB drive Reports folder by default.
8. Open in Notepad, Word, macOS/mobile text tools, or manually share with an AI assistant.

## Product scope
Computer overview; CPU/GPU/motherboard/chipset/BIOS/memory; comprehensive current PnP and drivers; storage/SMART/partitions/volumes; current network/VPN/proxy/routes/connections; Control Panel and Windows settings; power management; Defender/Firewall/Security Center/TPM/Secure Boot/BitLocker/UAC/Core Isolation; targeted recent errors/events only.

See [完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md) for the authoritative scope.

## First-release report
TXT only. Chinese and English labels appear together; original technical identifiers remain unchanged. Fixed table of contents, section order, fields and report-local IDs; UTF-8 with BOM, CRLF; Ctrl+F support. Full scan yields one full report; focused scans yield topic reports.

## Non-goals
No CPU/GPU live sensor monitoring; no third-party monitor or custom kernel driver; no full event-log or registry dump; no VPN connection-history tracking; no repair/tuning; no online AI/telemetry/upload; no external network scan or packet capture; no first-release multi-format package.

## Technical baseline and current gate
C# / .NET 10 LTS / WPF / Windows 11 x64 and previously approved Persistence/solution boundaries remain engineering starting points. Stage B R4 passed historical independent static review but has not been reconciled with the updated product scope and TXT report design.

**Current gate:** technical feasibility and architecture impact review, followed by a revised plan and explicit owner authorization. No implementation/build/test/Windows validation is authorized by this overview.
