# TASK-0005 自动化测试与实机验证报告

## 1. 自动化测试覆盖结构（R2 整改闭环后实测）
本次在既有测试基础上完成 **R1 缺陷闭环 + 5 类新增只读采集器** 单元测试补齐，实测总计 **85 项**（`Core: 7` + `ReportingAndPersistence: 35` + `Collectors: 43`）：
- **`WinDeviceInspector.Core.Tests`（7 项）**：8 态模型、原生错误分类、对象 ID 13 前缀注册表、原始证据结构。
- **`WinDeviceInspector.Collectors.Tests`（43 项）**：
  - 原有 `ScanEngine`、Ch01–Ch14 采集器、超时/取消与降级回归测试。
  - 新增 `Task0005R2ProbeDiagnosticsTests.cs`（4 项）：`RuntimeEnvironmentScanner` 日期来源区分（`Registry:InstallDate` vs `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`）、取消传播与 `PermissionDenied` 错误采集；`CrashAndDumpProbe` 区分 `NotFound` 与 `Success` 并解析 `.dmp` / `Report.wer`；`SystemHealthAndStartupProbe` PATH 多版本冲突检测、待重启状态与 `NativeCfgMgr32Client` PCIe 边界。
- **`WinDeviceInspector.ReportingAndPersistence.Tests`（35 项）**：
  - 原有双语报告渲染、脱敏策略、IPv6 硬门禁、`UserSettingsStore` 与 `InMemorySafeLogger`。
  - `BilingualReport_Renders_PcieLink_VolumeDirty_Startup_PendingReboot_PathConflicts_And_CrashDumps`（验证新字段输出及脱敏后不含用户目录路径）。
  - 新增 `Task0005R2SecurityAndDiffTests.cs`（3 项）：**真实 NTFS Junction 越界读取/删除/索引重建/Diff 拦截**；`ReportDiffEngine` 序列与重复行精确 Diff（完全相同、单行增删、重复行增减、行序交换、空行/4000 字符长行）；`SafeLoadLines` UTF-8 BOM/坏字节容错与缺失文件提示。

## 2. 本机执行结果（已实测回填）
- **测试机器环境**：`DESKTOP-H8FIMHM` ｜ Windows 11（OS Build `26300`, `X64`）
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（win-x64）
- **Release 编译结果**：`0` Warnings / `0` Errors（`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，日志见 `DELIVERY/TASK-0005/logs/build-release.log`）
- **xUnit 分项目实测统计**（日志见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/*.trx`）：
  - `WinDeviceInspector.Core.Tests`：Total=`7`, Passed=`7`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：Total=`35`, Passed=`35`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.Collectors.Tests`：Total=`43`, Passed=`43`, Failed=`0`, Skipped=`0`
  - **合计**：Total=`85`, Passed=`85`, Failed=`0`, Skipped=`0`
- **Windows 实机自动化校验**：运行发布的 `WinDeviceInspector.exe --no-auto-elevate` 验证 15 项树状节点（含「启动与系统健康」）、纯文本菜单与工具栏、专项扫描先跳转勾选不误弹窗、全面扫描 + 15 章 UTF-8 BOM + CRLF 报告导出、脱敏分享副本保持原文件 SHA-256 不变及正常退出（日志见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）。
- **未验证项（NOT VERIFIED）**：受 Windows 安全桌面隔离限制，交互式 UAC 同意（管理员提权路径）与 UAC 拒绝（Win32 `1223` 降级路径）需由用户按 `TASK-0005-Manual-Acceptance-Guide.md` 人工验收。
