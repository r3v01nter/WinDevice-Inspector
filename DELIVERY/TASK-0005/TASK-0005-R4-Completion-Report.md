# TASK-0005-R4 完成报告 | Completion Report (R4 历史记录)

> 历史记录说明：本文件保留 R4 补丁轮（基线 `0864bd35ee9678fa003a5cfa7ea23d403c8eb048`、`91/91` 测试、`v1.0.0-task0005-r4-patch`）的历史归档；当前最新闭环状态请以 `TASK-0005-R5-Completion-Report.md` 与 `v1.0.0-task0005-r5-rc` 为准。

## 1. 基线、代码提交与最终证据提交说明
- **工作分支**：`delivery/TASK-0005-Final-Completion`
- **R4 初始基线 HEAD**：`d1a97c77f0282514001f29b3511b44942351e239`
- **此前 R4 初版 Pre-release 标签提交**：`c8eef9f69ff34b4c0426c371f4c80bb0573f8e7d`（R4 首版源码与 EXE）；随后 `4697192abbd12f0707cc5b64a57672bcd8fb19b4` 补充提权 Symlink 与 UAC 策略证据。
- **本轮 R4 补丁源码与最终交付提交**：在 `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs` 与 `tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0005R4SecurityTests.cs` 完成句柄级 TOCTOU 闭环与并发测试，并重新构建发布 R4 补丁 EXE（`78b2a2...f88`）同步更新 GitHub Pre-release `v1.0.0-task0005-r4`（最终提交 SHA 见本轮完成回执）。

## 2. 本轮修改文件清单
- `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`：新增 `OpenOrCreateSafeDirectoryHandleInsideRoot`、`OpenOrCreateRelativeNt`（`ntdll.dll!NtCreateFile` + `OBJECT_ATTRIBUTES.RootDirectory`）及 `TryRenameOpenHandleInDirectory`（`ntdll.dll!NtSetInformationFile(..., FileRenameInformation = 10)`）；`TryWriteAllBytesAtomicallyInsideRoot` 全程持有 `dirHandle` 与未关闭的 `tmpHandle`，通过 `RandomAccess.Write` + `FlushFileBuffers` 直接写入并句柄原子替换，消除路径重解析与关闭前重命名 TOCTOU 窗口。
- `tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0005R4SecurityTests.cs`：新增 2 项并发 TOCTOU 竞争测试（`ConcurrentRace_ParentDirectory_Swap_During_AtomicWrite_Never_Touches_ExternalSentinel`、`ConcurrentRace_TempFile_And_TargetFile_Swap_Never_Touches_ExternalSentinel`）。
- `DELIVERY/TASK-0005/` 文档与最新实测日志：`build-release.log`、`test-release.log`、`publish-release.log`、`symlink-elevated-test.log`、`live-win11-verification.log`、`uac-manual-acceptance.log`、`logs/test-results/*.trx`、全部报告与 `SHA256SUMS.txt`。

## 3. Junction、Symbolic Link、TOCTOU 与并发竞争测试结果
| 测试项目 | 用例名称 | 执行结果 | 说明 |
| :--- | :--- | :--- | :--- |
| `.wdi_history` 真实 NTFS Junction 越界 | `HistoryDir_NtfsJunction_Escape_IsRejected_And_ExternalSentinel_Unchanged` | `PASS` | 读写与重建均拒绝，外部哨兵不变 |
| `.wdi_history` 与 `index.json` Symbolic Link 越界 | `HistoryDir_And_IndexFile_Symlink_Escape_AreRejected_WhenSymlinkSupported` | `PASS`（提权复测） | 管理员提权下实测 `mklink /D` 与 `mklink` 均 `ExitCode=0` 并拦截通过（`task0005-r4_Symlink_Elevated.trx` `6/6`） |
| 原子临时文件、损坏备份目标替换与前缀相似路径 | `AtomicTemp_And_CorruptBackup_And_PrefixSimilarPath_AreBlocked` | `PASS` | 均被拒绝，外部哨兵不变 |
| 合法 `PortableRoot` 历史全生命周期 | `Valid_InRoot_History_Lifecycle_Works_EndToEnd` | `PASS` | 保存、加载、损坏重建、Diff 与删除正常 |
| 并发父目录 Junction 切换竞争（40 轮） | `ConcurrentRace_ParentDirectory_Swap_During_AtomicWrite_Never_Touches_ExternalSentinel` | `PASS` | 并发切换 `.wdi_history` 为 Junction 时外部哨兵 SHA-256 100% 不变 |
| 并发临时文件与目标文件替换竞争（40 轮） | `ConcurrentRace_TempFile_And_TargetFile_Swap_Never_Touches_ExternalSentinel` | `PASS` | 并发抢占临时/目标文件名时外部哨兵 SHA-256 100% 不变 |

## 4. 外部哨兵文件前后校验结果
- 所有越界与并发竞争测试均在 `PortableRoot` 外部创建唯一内容哨兵文件，并在执行前/后核验字节长度、完整文本内容与 SHA-256，全部保持 **100% 一致**。

## 5. 全部测试项目统计（R4 最终补丁实测）
见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r4_*.trx`：
- `WinDeviceInspector.Core.Tests`：Total=`7`, Passed=`7`, Failed=`0`, Skipped=`0`
- `WinDeviceInspector.ReportingAndPersistence.Tests`：Total=`41`, Passed=`41`, Failed=`0`, Skipped=`0`
- `WinDeviceInspector.Collectors.Tests`：Total=`43`, Passed=`43`, Failed=`0`, Skipped=`0`
- **合计**：Total=`91`, Passed=`91`, Failed=`0`, Skipped=`0`（另提权 Symlink 子集 `task0005-r4_Symlink_Elevated.trx`：`6/6`）

## 6. Release 构建结果
- 命令：`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`
- 结果：`0 个警告, 0 个错误`（见 `DELIVERY/TASK-0005/logs/build-release.log`）。

## 7. UAC 同意/拒绝实际验收状态（严格修正）
- **管理员权限重新启动（静默批准策略下）**：`PASS`（`Launcher PID=22488 -> Active Window PID=20104`, `Elevated Re-launch=True`）。
- **UAC 用户同意交互（点击“是”）**：`NOT VERIFIED`（本机 `ConsentPromptBehaviorAdmin=0` 不弹出 UAC 确认框）。
- **UAC 用户拒绝 / Win32 `1223`（点击“否”）**：`NOT VERIFIED`（本机 `ConsentPromptBehaviorAdmin=0` 不弹出 UAC 确认框）。

## 8. 实机验证主机身份
- Antigravity 本地 Windows 11 实机环境（已脱敏为 `<HOST>`，Windows 11 OS Build `26300`, `X64`, `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`），详见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`。

## 9. 最终 R4 补丁 EXE 产物与 Pre-release 信息
- **文件名**：`WinDeviceInspector.exe`
- **大小**：`65,413,192` bytes
- **SHA-256**：`78b2a2c95e50a75c7849fb699f2f251e1f52994707399cf3a4eb2c836ce21f88`
- **Pre-release**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.0.0-task0005-r4`（Pre-release 候选包，非正式稳定版）

## 10. 未解决问题与 `NOT VERIFIED` 项
1. **V-09（UAC 用户同意交互与 UAC 用户拒绝 / Win32 `1223`）**：`NOT VERIFIED`（本机 Windows UAC 策略为 `ConsentPromptBehaviorAdmin=0`“从不通知”，不修改用户主机安全策略的前提下如实保留 `NOT VERIFIED`）。
