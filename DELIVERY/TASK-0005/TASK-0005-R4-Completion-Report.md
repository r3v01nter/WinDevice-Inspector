# TASK-0005-R4 完成报告 | Completion Report

> 状态：**R4 整改与证据闭环已完成，等待独立审计（未合并 `main`，未宣布正式稳定版）**。

## 1. 基线与最终提交信息
- **工作分支**：`delivery/TASK-0005-Final-Completion`
- **R4 基线 HEAD**：`d1a97c77f0282514001f29b3511b44942351e239`
- **R4 最终 HEAD**：将在本次提交并推送后于完成回执中附带精确 Commit SHA。

## 2. 本轮修改文件清单
- `.gitignore`：新增 `!DELIVERY/TASK-0005/**/*.log` 例外，修复 `*.log` 规则导致交付日志无法入库的问题。
- `src/WinDeviceInspector.Core/Models/Task0004Models.cs`：`ScanHistoryLoadResult` 新增 `bool SecurityRejected` 字段，拒绝伪装“成功为空”。
- `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`：将 `.wdi_history` 目录创建/打开/枚举、`index.json` 读取/原子写入、临时文件创建、损坏索引隔离备份及 `Reports/*.txt` 全部纳入统一 `ReparsePoint` + `CreateFileW(FILE_FLAG_OPEN_REPARSE_POINT)` + `GetFinalPathNameByHandleW` 安全访问层与句柄级 TOCTOU 防护。
- `tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0005R4SecurityTests.cs`：新增 4 项 R4 真实安全与哨兵校验测试。
- `DELIVERY/TASK-0005/` 文档与真实证据：`logs/build-release.log`、`logs/test-release.log`、`logs/publish-release.log`、`logs/test-results/task0005-r4_*.trx`、`evidence/live-win11-verification.log`、全部 6 份报告与 `SHA256SUMS.txt`、本完成报告。

## 3. Junction、Symbolic Link、TOCTOU 逐项测试结果
| 测试项目 | 用例名称 | 执行结果 | 说明 |
| :--- | :--- | :--- | :--- |
| `.wdi_history` 真实 NTFS Junction 越界 | `HistoryDir_NtfsJunction_Escape_IsRejected_And_ExternalSentinel_Unchanged` | `PASS` | 读写与重建均被拦截（`SecurityRejected=true`），外部哨兵未受损 |
| `.wdi_history` 与 `index.json` Symbolic Link 越界 | `HistoryDir_And_IndexFile_Symlink_Escape_AreRejected_WhenSymlinkSupported` | `NOT VERIFIED`（实机无权限跳过创建） | 本机非提权账户缺少 `SeCreateSymbolicLinkPrivilege`（`cmd /c mklink` 返回 `ExitCode=1`），测试触发 `UnauthorizedAccessException` 分支提前返回；代码层对所有 `FileAttributes.ReparsePoint` 统一拦截 |
| 原子临时文件、损坏备份目标替换与前缀相似路径 | `AtomicTemp_And_CorruptBackup_And_PrefixSimilarPath_AreBlocked` | `PASS` | 预置临时文件、`corrupt_index_*` 备份与 `PortableRoot_evil` 均被拒绝 |
| 合法 `PortableRoot` 历史全生命周期 | `Valid_InRoot_History_Lifecycle_Works_EndToEnd` | `PASS` | 保存、加载、损坏重建、Diff 与删除全部正常 |

## 4. 外部哨兵文件前后校验结果
- 所有越界测试用例均在 `PortableRoot` 外部创建唯一内容哨兵文件，并在执行前/后校验 **字节长度、完整文本内容与 SHA-256 哈希**。
- 在上述 3 项已触发拒绝路径的测试中，外部哨兵文件均保持 **100% 一致**，未被读取、覆盖、篡改或误删（测试清理阶段亦仅清理内部临时目录）。

## 5. 全部测试项目统计（R4 实测）
见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r4_*.trx`：
- `WinDeviceInspector.Core.Tests`：Total=`7`, Passed=`7`, Failed=`0`, Skipped=`0`
- `WinDeviceInspector.ReportingAndPersistence.Tests`：Total=`39`, Passed=`39`, Failed=`0`, Skipped=`0`
- `WinDeviceInspector.Collectors.Tests`：Total=`43`, Passed=`43`, Failed=`0`, Skipped=`0`
- **合计**：Total=`89`, Passed=`89`, Failed=`0`, Skipped=`0`

## 6. Release 构建结果
- 命令：`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`
- 结果：`0 个警告, 0 个错误`（见 `DELIVERY/TASK-0005/logs/build-release.log`）。

## 7. UAC 同意/拒绝实际验收状态
- **当前状态**：`NOT VERIFIED`。
- **原因**：受 Windows 安全桌面隔离限制未自动化点选；用户虽口头确认曾手动启动验收，但仓库中尚无独立带时间戳的 Win32 `1223` / 提权状态留档记录，依据 R4 规范如实保留 `NOT VERIFIED`。

## 8. 实机验证主机身份
- **主机身份**：Antigravity 本地 Windows 11 实机环境（已脱敏标记为 `<HOST>`，Windows 11 OS Build `26300`, `X64`, `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`），非用户个人独立远程主机。
- **实机日志**：`DELIVERY/TASK-0005/evidence/live-win11-verification.log`（`TREE_ITEMS=15`、`SYSTEM_HEALTH_GRID_ROWS=29`、`RUNTIMES_COUNT=70`、`CH08_FALSE_ERR=False`、`RawBytes=192819`、`ShareBytes=193396`、`RawUnchanged=True`、`ExitCode=0`）。

## 9. 最终 R4 EXE 产物与 Pre-release 信息
- **文件名**：`WinDeviceInspector.exe`
- **大小**：`65,411,642` bytes
- **SHA-256**：`F8B3EEF99FD557E77C225F682ED9DCC034D576E21A3E109BED8C9255D162BFC6`
- **Pre-release**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.0.0-task0005-r4`（Pre-release 候选包，非正式稳定版）

## 10. 未解决问题与 `NOT VERIFIED` 项
1. **V-09（UAC 同意与拒绝真实交互）**：`NOT VERIFIED`（缺少独立带时间戳的用户主机/安全桌面 Win32 `1223` 留档记录）。
2. **V-02 子项（本机实机创建 Symbolic Link 越界测试）**：`NOT VERIFIED`（本机非提权账户缺少 `SeCreateSymbolicLinkPrivilege`，需在开启开发者模式或提权环境下复测以取得实机 Symlink 证据）。
