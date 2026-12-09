# TASK-0005 自动化测试与实机验证报告 (R6)

## 1. 自动化测试覆盖结构（R6 闭环后实测）
本次在 R5（95 项，历史基线）基础上新增 **`R6_B01` 外部祖先无法锁定 fail-closed** 并升级实际读写期竞争屏障，全量实测总计 **96 项**（`Core: 7` + `ReportingAndPersistence: 46` + `Collectors: 43`）：
- **`WinDeviceInspector.Core.Tests`（7 项）**：8 态模型、原生错误分类、对象 ID 13 前缀注册表、原始证据结构。
- **`WinDeviceInspector.Collectors.Tests`（43 项）**：
  - 原有 `ScanEngine`、Ch01–Ch14 采集器、超时/取消与降级回归测试。
  - `Task0005R2ProbeDiagnosticsTests.cs`（4 项）：`RuntimeEnvironmentScanner` 日期来源区分（`Registry:InstallDate` vs `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`）、取消传播与 `PermissionDenied` 错误采集；`CrashAndDumpProbe` 区分 `NotFound` 与 `Success` 并解析 `.dmp` / `Report.wer`；`SystemHealthAndStartupProbe` PATH 多版本冲突检测、待重启状态与 `NativeCfgMgr32Client` PCIe 边界。
- **`WinDeviceInspector.ReportingAndPersistence.Tests`（46 项）**：
  - 原有双语报告渲染、脱敏策略、IPv6 硬门禁、`UserSettingsStore`、`InMemorySafeLogger`、`Task0005R2SecurityAndDiffTests.cs`（3 项）、`Task0005R4SecurityTests.cs`（6 项，含提权 Symlink `6/6` 与 2 项并发竞争测试）。
  - **`Task0005R5DirectoryMoveTests.cs`（5 项，详见 `logs/directory-move-security.log`）**：
    1. `R5_T01_MoveOpenedHistoryDir_DuringActualWrite_IsBlocked_And_ExternalSentinel_Unchanged`（实际写入期同步屏障 + `MoveFileExW` 返回 `Win32=32`）
    2. `R5_T02_MovePortableRoot_DuringHeldChainAndReadWrite_IsBlocked_And_ExternalSentinel_Unchanged`（实际读取期同步屏障 + `MoveFileExW` 返回 `Win32=32`）
    3. `R5_T03_MovePortableRoot_DirectParent_And_GrandParent_AreBlocked_DuringHeldChainAndWrite`（持有链+写入期锁父/祖父目录，返回 `Win32=32`）
    4. `R6_B01_ExternalAncestor_CannotBeDeleteLocked_FailsClosed_And_SentinelUnchanged`（外部祖先冲突 `DELETE` 句柄时写/读/删/加载全链路 fail-closed `0xC0000043`）
    5. `R5_T05_FlushFileBuffers_Failure_AbortsRename_PreservesOldTarget_And_CleansTemp`（注入 `Win32=1117`，旧目标不变、临时文件清理）

## 2. 本机执行结果（已实测回填）
- **测试机器环境**：`<HOST>` ｜ Windows 11（OS Build `26300`, `X64`）
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（win-x64）
- **Release 编译结果**：`0` Warnings / `0` Errors（`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，日志见 `DELIVERY/TASK-0005/logs/build-release.log`）
- **xUnit 分项目实测统计**（日志见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r6_*.trx`）：
  - `WinDeviceInspector.Core.Tests`：Total=`7`, Passed=`7`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：Total=`46`, Passed=`46`, Failed=`0`, Skipped=`0`
  - `WinDeviceInspector.Collectors.Tests`：Total=`43`, Passed=`43`, Failed=`0`, Skipped=`0`
  - **合计**：Total=`96`, Passed=`96`, Failed=`0`, Skipped=`0`
- **Windows 实机自动化校验**：运行发布的 `WinDeviceInspector.exe --no-auto-elevate` 验证 15 项树状节点、纯文本菜单与工具栏、专项扫描先跳转勾选不误弹窗、全面扫描 + 15 章 UTF-8 BOM + CRLF 报告导出、脱敏分享副本保持原文件 SHA-256 不变及正常退出 `ExitCode=0`（脱敏日志见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）。
- **未验证项（NOT VERIFIED）**：
  1. UAC 用户同意交互与 UAC 用户拒绝（Win32 `1223`）路径：静默批准策略下管理员重启已实测（`evidence/uac-manual-acceptance.log`），但本机系统策略 `ConsentPromptBehaviorAdmin=0`（从不通知）不弹出安全桌面选择框，故交互式同意与拒绝（`1223`）均维持 `NOT VERIFIED`。
