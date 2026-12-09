# TASK-0005-R6 完成报告 | Completion Report (外部祖先 fail-closed 与 R5 审计不足项闭环)

> 状态：**R6 安全闭环整改已完成，现已停止执行，等待 ChatGPT 独立审计（未合并 `main` 或 `StageE`，未宣布正式稳定版，未清理交付区）。**

## 1. 仓库、基线与分支状态
- **仓库**：`r3v01nter/WinDevice-Inspector`
- **工作分支**：`delivery/TASK-0005-Final-Completion`
- **R6 基线 HEAD**：`577f7c24723d735c3acf53e1101d8e0347af97b7`（对应 R5 历史标签 `v1.0.0-task0005-r5-rc`）
- **R6 源码、测试与实测日志提交 SHA**：`683db33f29907434787cb67b24036bac13ac0582`
- **本轮文档与 `SHA256SUMS.txt` 最终提交**：紧随 `683db33f29907434787cb67b24036bac13ac0582` 并作为 `v1.0.0-task0005-r6-rc` 标签目标提交
- **相对 `origin/main` / `origin/delivery/TASK-0003-StageE-Expanded`**：均 `0 behind`
- **工作区状态**：干净（提交后核验）

## 2. 本轮整改对应清单（R5-B01 / R5-B02 / R5-M01 / R5-M02）
1. **R5-B01（外部祖先目录无法锁定时强制 fail-closed）**：
   - 修改 `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs` 中的 `OpenSafeDirectoryChainInsideRoot()`：移除对外部祖先 `NTSTATUS=0xC0000043` 降级共享 `FILE_SHARE_DELETE` 的回退逻辑；驱动器根至 `PortableRoot` 与内部子目录的每一级祖先都必须以 `FILE_SHARE_READ | FILE_SHARE_WRITE`（禁止 `FILE_SHARE_DELETE`）打开，否则立即释放已开句柄并返回 `Cannot lock ancestor/root directory '...' against deletion/move (NTSTATUS=0x...); failing closed.`。
   - 读写、删除、索引加载与原子写入统一走 `OpenSafeDirectoryChainInsideRoot()`，外部祖先无法锁定时全链路 fail-closed（`SecurityRejected = true`）。
2. **R5-B02（实际读写期间竞争测试与完整竞争日志）**：
   - 改造 `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs` 新增 `duringWriteBeforeFlushBarrier`（在 `RandomAccess.Write` 写入后、`FlushFileBuffers` / `NtSetInformationFile` 前触发）与 `TryReadAllBytesInsideRootCore(..., duringReadBarrier)`（在文件句柄打开后、读取期间触发）。
   - 升级 `tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0005R5DirectoryMoveTests.cs`：
     - `R5_T01`：在实际写入期间触发 `MoveFileExW(.wdi_history)`，返回 `false` / `Win32=32`，写后回读一致、临时文件已清理；
     - `R5_T02`：在实际读取期间触发 `MoveFileExW(PortableRoot)`，返回 `false` / `Win32=32`，读取成功；
     - `R5_T03`：在持有链与实际写入期间触发 `MoveFileExW(DirectParent)` 与 `MoveFileExW(GrandParent)`，均返回 `false` / `Win32=32`，记录 `FILE_ID_INFO`；
     - `R6_B01_ExternalAncestor_CannotBeDeleteLocked_FailsClosed_And_SentinelUnchanged`：人为在外部祖先 `ExternalParent` 持有 `DELETE` 句柄制造无法锁定条件，验证原子写、读、删除与 `LoadHistoryAsync` 全部 fail-closed（`0xC0000043`、`SecurityRejected=true`），原报告与外部哨兵完好无损；
     - `R5_T05`：`FlushFileBuffers` 注入失败（`Win32=1117`）中止重命名、旧 `index.json` 不变、临时文件已清理。
   - 完整逐行时序与对象身份日志见 `DELIVERY/TASK-0005/logs/directory-move-security.log`。
3. **R5-M01（清除占位符与文档一致性）**：
   - 修复 `TASK-0005-R5-Completion-Report.md` 中的占位符为真实 SHA `577f7c24723d735c3acf53e1101d8e0347af97b7`，并统一更新全套报告与 `SHA256SUMS.txt`。
4. **R5-M02（使用 R6 新版 EXE 重新核验 UAC）**：
   - 对 R6 新构建 EXE（`4dbcc7...b67`）在 `2026-12-09 23:40:31 +08:00` 重新实测，`Launcher PID=23160 -> Active Window PID=9136`（`Elevated Re-launch=True`），完整记录主机策略 `ConsentPromptBehaviorAdmin=0` 与 `PromptOnSecureDesktop=0`，继续如实将 UAC 用户同意交互及拒绝/`1223` 保留 `NOT VERIFIED`（见 `DELIVERY/TASK-0005/evidence/uac-manual-acceptance.log`）。

## 3. 构建、全量测试与实机验证统计（R6 实测）
- **Release 构建**（`logs/build-release.log`）：`0` 个警告 / `0` 个错误。
- **自动化测试**（`logs/test-release.log`、`logs/directory-move-security.log`、`logs/test-results/task0005-r6_*.trx`）：
  - `WinDeviceInspector.Core.Tests`：`7 / 7` Passed（`0` Failed, `0` Skipped）
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：`46 / 46` Passed（`0` Failed, `0` Skipped；含 R4 6 项 + R5/R6 目录移动与 fail-closed 5 项）
  - `WinDeviceInspector.Collectors.Tests`：`43 / 43` Passed（`0` Failed, `0` Skipped）
  - **全量合计**：**`96 / 96` Passed（`0 Failed`, `0 Skipped`）**
- **提权 Symbolic Link 复测**（`logs/symlink-elevated-test.log` + `task0005-r4_Symlink_Elevated.trx`）：`mklink /D` 与 `mklink` 均 `ExitCode=0`，`Task0005R4SecurityTests` **`6 / 6` Passed**。
- **Win11 实机校验**（`evidence/live-win11-verification.log`，Antigravity 本地脱敏主机 `<HOST>`）：`TREE_ITEMS=15`、`SYSTEM_HEALTH_GRID_ROWS=29`、`RUNTIMES_COUNT=70`、`CH08_FALSE_ERR=False`、`RawUnchanged=True`、`ExitCode=0`。

## 4. R6 候选 Pre-release 产物（保留历史资产）
- **Pre-release 标签**：`v1.0.0-task0005-r6-rc`（保留 `v1.0.0-task0005-r4`、`v1.0.0-task0005-r4-patch`、`v1.0.0-task0005-r5-rc`）
- **页面链接**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.0.0-task0005-r6-rc`
- **直接下载链接**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/download/v1.0.0-task0005-r6-rc/WinDeviceInspector.exe`
- **文件大小**：`65,416,546` bytes（构建时间 `2026-12-09 23:39:55 +08:00`）
- **本地 EXE SHA-256**：`4dbcc7474fe8cff87d2c86f7dd3cdec35fbd37fdce781a55c89326175b636b67`
- **下载回传校验 SHA-256**：将在上传后独立下载核验一致并在最终回执中给出。

## 5. `NOT VERIFIED` 项与停止声明
- **NOT VERIFIED**：V-09 中的 UAC 用户同意交互（点击“是”）与 UAC 用户拒绝 / Win32 `1223`（点击“否”），因主机 `ConsentPromptBehaviorAdmin=0` 不弹出确认框，且不修改用户系统安全策略。
- **停止声明**：未合并 `main` 或 `delivery/TASK-0003-StageE-Expanded`，未宣布正式稳定版，未清理 `DELIVERY/INBOX/待交付/`，等待 ChatGPT 独立审计。
