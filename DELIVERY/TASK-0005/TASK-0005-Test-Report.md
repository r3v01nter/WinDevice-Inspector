# TASK-0005 自动化测试与实机验证报告 (R4)

## 1. 自动化测试覆盖结构（R4 闭环后实测）
本次在 R3（85 项）基础上新增 **R4 全路径安全与 TOCTOU 防护** 单元测试（`Task0005R4SecurityTests.cs` 4 项），全量实测总计 **89 项**（`Core: 7` + `ReportingAndPersistence: 39` + `Collectors: 43`）：
- **`WinDeviceInspector.Core.Tests`（7 项）**：8 态模型、原生错误分类、对象 ID 13 前缀注册表、原始证据结构。
- **`WinDeviceInspector.Collectors.Tests`（43 项）**：
  - 原有 `ScanEngine`、Ch01–Ch14 采集器、超时/取消与降级回归测试。
  - `Task0005R2ProbeDiagnosticsTests.cs`（4 项）：`RuntimeEnvironmentScanner` 日期来源区分（`Registry:InstallDate` vs `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`）、取消传播与 `PermissionDenied` 错误采集；`CrashAndDumpProbe` 区分 `NotFound` 与 `Success` 并解析 `.dmp` / `Report.wer`；`SystemHealthAndStartupProbe` PATH 多版本冲突检测、待重启状态与 `NativeCfgMgr32Client` PCIe 边界。
- **`WinDeviceInspector.ReportingAndPersistence.Tests`（39 项）**：
  - 原有双语报告渲染、脱敏策略、IPv6 硬门禁、`UserSettingsStore`、`InMemorySafeLogger`、`Task0005R2SecurityAndDiffTests.cs`（3 项）。
  - **新增 `Task0005R4SecurityTests.cs`（4 项）**：
    1. `HistoryDir_NtfsJunction_Escape_IsRejected_And_ExternalSentinel_Unchanged`：`.wdi_history` 被替换为指向外部目录的真实 NTFS Junction，读写与重建均拒绝（`SecurityRejected = true`），外部哨兵文件长度、内容与 SHA-256 前后一致。
    2. `HistoryDir_And_IndexFile_Symlink_Escape_AreRejected_WhenSymlinkSupported`：已在管理员提权环境下实测创建真实目录及 `index.json` Symbolic Link（`mklink /D` 与 `mklink` 均 `ExitCode=0`）并拦截通过，外部哨兵文件未受任何变更（见 `logs/symlink-elevated-test.log` 与 `logs/test-results/task0005-r4_Symlink_Elevated.trx`）。
    3. `AtomicTemp_And_CorruptBackup_And_PrefixSimilarPath_AreBlocked`：预置越界临时文件、损坏索引备份目标、前缀相似路径（`PortableRoot_evil`），均被拦截且外部哨兵文件未被触及。
    4. `Valid_InRoot_History_Lifecycle_Works_EndToEnd`：合法 `PortableRoot` 内保存报告、加载索引、重建损坏索引、读取 Diff、删除历史全流程通过。

## 2. 本机执行结果（已实测回填）
- **测试机器环境**：`<HOST>` ｜ Windows 11（OS Build `26300`, `X64`）
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（win-x64）
- **Release 编译结果**：`0` Warnings / `0` Errors（`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，日志见 `DELIVERY/TASK-0005/logs/build-release.log`）
- **xUnit 分项目实测统计**（日志见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r4_*.trx`）：
  - `WinDeviceInspector.Core.Tests`：Total=`7`, Passed=`7`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：Total=`39`, Passed=`39`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.Collectors.Tests`：Total=`43`, Passed=`43`, Failed=`0`, Skipped=`0`
  - **合计**：Total=`89`, Passed=`89`, Failed=`0`, Skipped=`0`
- **Windows 实机自动化校验**：运行发布的 `WinDeviceInspector.exe --no-auto-elevate` 验证 15 项树状节点、纯文本菜单与工具栏、专项扫描先跳转勾选不误弹窗、全面扫描 + 15 章 UTF-8 BOM + CRLF 报告导出（`192,819` B）、脱敏分享副本（`193,396` B）保持原文件 SHA-256 不变及正常退出 `ExitCode=0`（脱敏日志见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）。
- **未验证项（NOT VERIFIED）**：
  1. UAC 拒绝（Win32 `1223` 降级路径）：UAC 同意提权路径已实测通过（见 `evidence/uac-manual-acceptance.log`），但本机系统策略 `ConsentPromptBehaviorAdmin=0`（从不通知）导致系统静默放行提权且不弹出 UAC 选择框，故 Win32 `1223` 拒绝交互维持 `NOT VERIFIED`。
