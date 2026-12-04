# Product Requirements — WinDevice Inspector

**Current authority:** [完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md)  
**Baseline:** 2026-12-04 · Owner-confirmed direction · Technical impact review pending.

WinDevice Inspector is an offline-first, USB-portable Windows diagnostic utility. It performs user-initiated read-only scans, comprehensively enumerates current hardware/PnP devices, precisely collects relevant system configuration and diagnostic evidence, and produces a fixed-structure bilingual TXT report.

## Main scope
1. Computer overview: machine identity, Windows version/build, CPU, GPU, motherboard/chipset/BIOS, memory, disks, network adapters, displays, audio and important peripherals.
2. Comprehensive current PnP inventory: device names, original system names, Hardware IDs, Instance IDs, parent/child relationships, topology, driver metadata, raw device status and Problem Codes. Historical/hidden devices are classified separately.
3. Storage: physical disks, supported SMART/NVMe SMART, device-reported temperature/usage/error fields, controllers, partitions, volumes, file systems and mappings.
4. Network: current adapters, IP/DNS/DHCP/routes, proxy, current VPN connection/node, current sockets/listeners and associated processes. No VPN node-switch history.
5. Windows settings: relevant Control Panel/Settings values, display/locale/time configuration, key service states and system policies.
6. Power management: power plan, processor policy, sleep/hibernate, USB selective suspend, PCIe link-state power management, disk idle policy and available battery/UPS state.
7. Windows security: Defender, Firewall profiles/policies, Windows Security Center, TPM, Secure Boot, BitLocker, UAC, Core Isolation and update state where accessible.
8. Targeted recent event evidence only. No full Event Viewer export. VPN failure lookup targets the latest few relevant records (initial target 3–5); historical node switching is excluded.

## First-release report
- One bilingual Chinese/English TXT file, not separate duplicate language files.
- Fixed section order, fixed field layout, report index, report-local identifiers and Ctrl+F-friendly labels.
- Preserve original system names, IDs, error messages, Provider, Event ID and timestamps.
- UTF-8 with BOM, CRLF; readable in Notepad, Word, macOS and mobile text viewers.
- Full scan creates one full report; focused scan creates the corresponding topic report.
- Default output: USB drive `Reports` folder.
- Metadata: computer name, scan start/end, duration, target time-zone name, UTC offset and UTC timestamps.
- Default privacy masking is user-adjustable; raw evidence and redacted sharing copy remain distinct.

## Non-negotiable principles
Manual scan with explicit confirmation; default UAC request with normal-permission fallback; read-only operation; offline-first; comprehensive device collection but targeted collection elsewhere; no unsupported inference; preserve source/error/timestamp/status; separate reference values from actual data.

## Explicit exclusions
No CPU/GPU live temperature, power, voltage, fan or frequency monitoring; no full event-log dump; no full registry traversal; no VPN connection-history tracking; no external network scanning or packet capture; no automated remediation; no online AI, telemetry or automatic upload; no first-release Word/PDF/HTML/XLSX/ZIP report generation.

## Engineering and authorization
C# / .NET 10 LTS / WPF / Windows 11 x64 and previously approved project boundaries remain the existing engineering starting points. Stage B R4 is a historical independently reviewed planning baseline, not proof of compatibility with this updated scope. Complete a technical impact review and revised plan before new implementation authorization. This document does not authorize coding, builds, tests or device validation.
