> **产品基线更新提示（2026-12-04）**：本文件其余章节记录此前 Stage B-Plan R4 所采用的工程起点、项目边界和技术方案。负责人已更新产品方向，当前权威要求见[完整设备诊断与报告导出需求](完整设备诊断与报告导出需求.md)：首版报告改为双语 TXT；不做 CPU/GPU 实时传感器监控；网络以当前状态为主；事件采用定向采集；全面 PnP 设备枚举和 Windows 设置/电源/安全诊断继续保留。**因此，本文件中的 JSON/XLSX/HTML/ZIP 报告流水线、传感器采集范围、事件全量/宽时间窗设计及相关 Schema/阶段安排均须在新的技术影响评估中逐项核对。** 本提示不自动修改或撤销 R4 历史审查结论，也不授权编码。未经评估和负责人批准，不得把本文件旧章节直接当作最新实施规格。

# Technical Architecture — WinDevice Inspector

- Status: Existing accepted starting architecture; reconciliation with the 2026-12-04 product baseline is pending.
- Target baseline: C# / .NET 10 LTS / WPF / Windows 11 x64.

## 1. Architecture goals
- Keep the application maintainable as a Windows-first desktop utility.
- Separate presentation, scan orchestration, data contracts, collectors, persistence, diagnostics, and report generation.
- Make collection read-only, explicit, cancellable, observable, and independently testable.
- Preserve source evidence and uncertainty instead of inventing missing values.
- Enumerate all current PnP devices and capture available hardware/interface state, with explicit completeness accounting.
- Reconcile report-generation architecture to the current TXT-first bilingual product baseline before implementation.
- Keep scan data local unless the user deliberately exports it.

## 2. Existing approved solution layout and phase boundaries

The Stage B-Plan R4 baseline passed independent static review. The Project Lead previously approved the standalone Persistence project and repository-root solution location. These are historical architecture decisions, not implementation authorization. Their compatibility with the latest product scope must be confirmed in the pending impact review.
