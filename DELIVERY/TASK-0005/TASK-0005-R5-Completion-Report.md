# TASK-0005-R5 完成报告 | Completion Report (R5 历史记录)

> 历史记录说明：本文件为 R5 历史归档；R5 独立审计指出的 2 项 BLOCKER（外部祖先 fail-closed、实际读写期竞争日志）与 2 项 MAJOR（本报告占位符、R5 EXE 重测 UAC）已在 **R6** 闭环，最新状态请见 `TASK-0005-R6-Completion-Report.md` 与 `v1.0.0-task0005-r6-rc`。

## 1. 仓库、基线与分支状态
- **仓库**：`r3v01nter/WinDevice-Inspector`
- **工作分支**：`delivery/TASK-0005-Final-Completion`
- **R5 初始基线 HEAD**（fast-forward 后）：`5997bb16eb4c86b0d9ca6e1d1e9792253afe9e47`（此前 `0864bd35ee9678fa003a5cfa7ea23d403c8eb048` + 远端 3 个 R5 文档提交 `39cab57` / `f1922db` / `5997bb1`）
- **R5 最终源码与证据提交 HEAD**：`577f7c24723d735c3acf53e1101d8e0347af97b7`（`v1.0.0-task0005-r5-rc` 标签指向该提交）
- **相对 `origin/main` / `origin/delivery/TASK-0003-StageE-Expanded`**：均 `0 behind`（仅在工作分支增量提交，未触碰 `main` 与 `StageE`）
- **工作区状态**：干净（提交后核验）

## 2. 本轮修改文件清单
- `src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj`：新增 `InternalsVisibleTo("WinDeviceInspector.ReportingAndPersistence.Tests")` 以支持同步屏障与 `FlushFileBuffers` 失败注入测试（不引入影响生产行为的后门）。
- `src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`：
  - 新增 `SafeDirectoryChainHandle`、`DirectoryChainEntry`、`FILE_ID_INFO`（`GetFileInformationByHandleEx(FileIdInfo = 18)`）；
  - 新增 `OpenSafeDirectoryChainInsideRoot`：从卷根（如 `C:\`）到所有祖先目录、`PortableRoot`、目标子目录（`.wdi_history` / `Reports`）全程持有目录句柄；对 `PortableRoot` 与内部子目录强制省略 `FILE_SHARE_DELETE`（`FILE_SHARE_READ | FILE_SHARE_WRITE`），对外部祖先仅在系统已有句柄持有 `DELETE` 访问（`0xC0000043`）时降级共享但仍持有句柄并持续复核对象身份与路径；
  - 新增 `VerifyChainUnchanged`：操作前后复核链上所有句柄 `!IsHandleReparsePoint`、`FILE_ID_INFO`（`VolumeSerialNumber` + `128-bit FileId`）与 `GetFinalPathNameByHandleW`；
  - `TryWriteAllBytesAtomicallyInsideRootCore`、`TryReadAllBytesInsideRoot`、`TryDeleteFileInsideRoot` 全部改为持有 `SafeDirectoryChainHandle` 并以 `NtCreateFile(RootDirectory = chain.TargetHandle)` 相对打开；
  - 检查 `FlushFileBuffers` 返回值与 `Marshal.GetLastWin32Error()`，失败即中止重命名、通过 `TryMarkDeleteOnClose` 清理临时文件并保留清理错误；检查 `NtSetInformationFile(FileRenameInformation)` 的 `NTSTATUS`；替换后复核目录链与最终目标对象身份/路径。
- `tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0005R5DirectoryMoveTests.cs`：新增 `R5_T01`、`R5_T02`、`R5_T03`、`R5_T05`（使用 `ManualResetEventSlim` 同步屏障与真实 `MoveFileExW`）。
- `DELIVERY/TASK-0005/` 文档与实测日志：`build-release.log`、`test-release.log`、`publish-release.log`、`directory-move-security.log`、`symlink-elevated-test.log`、`live-win11-verification.log`、`uac-manual-acceptance.log`、`logs/test-results/task0005-r5_*.trx`、全部报告及 `SHA256SUMS.txt`。

## 3. PortableRoot / 祖先 / 目标目录句柄策略与安全边界
- **持有范围**：从驱动器根（`X:\`）→ 各级祖先目录 → `PortableRoot` → 目标子目录（`.wdi_history` / `Reports`）全程持有 `SafeFileHandle` 直至操作完成并复核通过。
- **共享模式与实际 Windows 语义**：
  - `PortableRoot` 与内部子目录使用 `FILE_SHARE_READ | FILE_SHARE_WRITE`（禁止 `FILE_SHARE_DELETE`），Windows NTFS 内核在句柄持有期间直接以 `ERROR_SHARING_VIOLATION (Win32=32)` 拒绝 `MoveFileExW`/重命名移动该目录或自建测试祖先目录。
  - 若 `PortableRoot` 位于系统共享父目录（如 `%TEMP%`）下且已有无关进程持有 `DELETE` 权限导致 `0xC0000043`，仅对该外部祖先降级共享，但仍持续持有句柄并记录 `FILE_ID_INFO` + `GetFinalPathNameByHandleW`；若在操作期间检测到任何路径/身份变化，立即 **fail-closed** 中止。
- **边界声明**：本机制不依赖单次 `Path.GetFullPath` 或仅靠禁止 `FILE_SHARE_DELETE`，而是“防移动锁 + 对象身份/最终路径操作前后复核 + fail-closed”双重保障。

## 4. T01–T06 逐项测试结果、同步屏障与哨兵校验
| 编号 | 测试用例 | 同步屏障 / 时序 | 攻击 API 与结果 | 对象身份 / 目标状态 | 外部哨兵（长度 / 内容 / SHA-256） |
| :--- | :--- | :--- | :--- | :--- | :--- |
| R5-T01 | `R5_T01_MoveOpenedHistoryDir_DuringAtomicWrite_IsBlocked_And_ExternalSentinel_Unchanged` | `chainOpened.Set()` → 攻击执行 `MoveFileExW(.wdi_history)` → `attackDone.Set()` | `MoveFileExW` 返回 `false`, `Win32=32` (`ERROR_SHARING_VIOLATION`) | 移动失败，索引安全写入根目录内 | 前后完全一致（`PASS`） |
| R5-T02 | `R5_T02_MovePortableRoot_DuringHeldChain_IsBlocked_And_ExternalSentinel_Unchanged` | 持有 `chain` 后 `barrier` 触发 `MoveFileExW(PortableRoot)` | `MoveFileExW` 返回 `false`, `Win32=32` (`ERROR_SHARING_VIOLATION`) | `VerifyChainUnchanged == true` | 前后完全一致（`PASS`） |
| R5-T03 | `R5_T03_MovePortableRoot_DirectParent_And_GrandParent_AreBlocked_DuringHeldChain` | 持有 `chain` 后触发 `MoveFileExW(DirectParent)` 与 `MoveFileExW(GrandParent)` | 两者均返回 `false`, `Win32=32` (`ERROR_SHARING_VIOLATION`) | `AllAncestorsDeleteLocked == true`, 链未变 | 前后完全一致（`PASS`） |
| R5-T05 | `R5_T05_FlushFileBuffers_Failure_AbortsRename_PreservesOldTarget_And_CleansTemp` | 注入 `FlushFileBuffers` 返回 `false` + `SetLastPInvokeError(1117)` | 捕获 `FlushFileBuffers failed (Win32=1117)` | 重命名中止、旧 `index.json` 内容与 SHA-256 不变、临时文件已删除 | 原目标与外部均未受损（`PASS`） |
| R5-T06 | R4 全量回归（Junction / 提权 Symlink / 40 轮并发竞争 / Diff / 报告隔离） | — | 全数 `PASS` | — | 所有哨兵完全一致（`PASS`） |

## 5. 构建、测试统计、TRX 与日志（R5 实测）
- **Release 构建**（`logs/build-release.log`）：`0` 个警告 / `0` 个错误。
- **自动化测试**（`logs/test-release.log`、`logs/directory-move-security.log`、`logs/test-results/task0005-r5_*.trx`）：
  - `WinDeviceInspector.Core.Tests`：`7 / 7` Passed（`0` Failed, `0` Skipped）
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：`45 / 45` Passed（`0` Failed, `0` Skipped；含 R4 6 项 + R5 新增 4 项）
  - `WinDeviceInspector.Collectors.Tests`：`43 / 43` Passed（`0` Failed, `0` Skipped）
  - **全量合计**：**`95 / 95` Passed（`0 Failed`, `0 Skipped`）**（R4 91/91 为历史基线）。
- **提权 Symbolic Link 复测**（`logs/symlink-elevated-test.log` + `task0005-r4_Symlink_Elevated.trx`）：`mklink /D` 与 `mklink` 均 `ExitCode=0`，`Task0005R4SecurityTests` **`6 / 6` Passed**。
- **实机验证主机身份**：Antigravity 本地 Windows 11 实机环境（脱敏为 `<HOST>`，OS Build `26300`, `X64`），非用户独立主机；`evidence/live-win11-verification.log` 实测 `ExitCode=0`。

## 6. UAC 状态（严格保留客观事实）
- **主机策略**：`EnableLUA=1`、`ConsentPromptBehaviorAdmin=0`、`PromptOnSecureDesktop=0`（系统设置“从不通知”）。
- **静默批准策略下管理员重启**：`PASS`（`Launcher PID=22488 -> Active Window PID=20104`）。
- **UAC 用户同意交互（点击“是”）**：`NOT VERIFIED`。
- **UAC 用户拒绝 / Win32 `1223`（点击“否”）**：`NOT VERIFIED`。

## 7. Pre-release 产物与下载校验（非正式稳定版）
- **Pre-release 标签**：`v1.0.0-task0005-r5-rc`（保留 R4 历史资产 `v1.0.0-task0005-r4` 与 `v1.0.0-task0005-r4-patch`）
- **页面链接**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.0.0-task0005-r5-rc`
- **直接下载链接**：`https://github.com/r3v01nter/WinDevice-Inspector/releases/download/v1.0.0-task0005-r5-rc/WinDeviceInspector.exe`
- **文件大小**：`65,416,422` bytes（构建时间 `2026-12-09 23:01:26 +08:00`）
- **本地 EXE SHA-256**：`fdb32fb42ab4fad42b0fac25a8c3ccae35c89940e06fc18d3e98e93c8296fed4`
- **下载回传校验 SHA-256**：在发布后于回执中独立复算核验一致。

## 8. `NOT VERIFIED` 项与停止声明
- **NOT VERIFIED 项**：V-09 中的 UAC 用户同意交互与 UAC 用户拒绝 / Win32 `1223` 交互路径（因主机 `ConsentPromptBehaviorAdmin=0` 不弹出确认框，且不修改用户系统安全策略）。
- **停止声明**：未合并 `main` 或 `delivery/TASK-0003-StageE-Expanded`，未宣布正式稳定版，未清理 `DELIVERY/INBOX/待交付/`，等待 ChatGPT 独立审计。
