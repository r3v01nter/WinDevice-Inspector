# TASK-0005 最终自审报告 | Final Self-Audit (R5)

> 审计分级标准：`BLOCKER`（阻止发布）/ `MAJOR`（重要功能或安全问题）/ `MINOR`（一般缺陷）/ `NOT VERIFIED`（尚未验证）/ `PASS`（有证据证明通过）。
> 以下为 R5 目录句柄移动安全闭环后在 Windows 11 主机完成编译、95 项测试、单文件发布与实机验证的更新状态。

## 1. 分级汇总（R5 闭环后实测）
- **BLOCKER**：`0`
- **MAJOR**：`0`
- **MINOR**：`0`
- **NOT VERIFIED**：
  1. **V-09（UAC 用户同意交互与 UAC 用户拒绝 / Win32 `1223` 交互路径）**：管理员权限自动重启动在静默策略下 `PASS`（`Launcher PID=22488 -> Active Window PID=20104`）；但本机系统策略 `ConsentPromptBehaviorAdmin = 0`（从不通知），系统不弹出 UAC 同意/拒绝确认框，因此 **UAC 用户同意交互** 与 **UAC 用户拒绝 / Win32 `1223`** 均如实保持 `NOT VERIFIED`（见 `evidence/uac-manual-acceptance.log`）。
- **PASS（静态检查 + 95/95 自动化测试 + Win11 实机运行已确认）**：
  - **R5 目录句柄移动安全与 Flush 失败处理**：`LocalScanHistoryStore` 通过 `SafeDirectoryChainHandle` 从驱动器根至 `PortableRoot` 与目标目录全程持有句柄（`PortableRoot` 及内部子目录禁止 `FILE_SHARE_DELETE`）并记录/复核 `FILE_ID_INFO` 与 `GetFinalPathNameByHandleW`；`FlushFileBuffers` 返回值与 `GetLastWin32Error()` 严格校验、失败中止重命名并清理临时文件；替换后复核目录链与目标身份。`Task0005R5DirectoryMoveTests`（`R5_T01`/`R5_T02`/`R5_T03`/`R5_T05` 4/4，同步屏障实测 `MoveFileExW` 返回 `Win32=32`）与 `Task0005R4SecurityTests`（含提权 Symlink `6/6`）全部通过。
  - **M-01 / m-02（运行库错误透传与日期语义）**：`RuntimeEnvironmentScanner` 返回 `RuntimeScanOutcome(Items, Status, Errors)`，消除空 catch、传播取消，并将文件/目录回退时间戳明确标注为 `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`。
  - **M-01B（新增采集器错误证据）**：`SystemHealthAndStartupProbe`、`CrashAndDumpProbe`、`NativeCfgMgr32Client`（PCIe Link）保留错误与状态语义，`PendingReboot` / `Minidump` / `WER` 不再把读取失败混同为“无异常”；UI 与报告中 `svc.ExitCode == null` 显示为 `未知/未提供`（`Unknown`），不再伪造 `0`。
  - **m-01（Diff 序列差异）**：`ReportDiffEngine.ComputeLineDiff` 采用保留行序与重复次数的 LCS 差异算法，`SafeLoadLines` 对缺失/无权限/损坏编码优雅提示。
  - **m-03（只读边界文案）**：统一为“系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件”。
  - `AllowIpv6AutoRedaction` 在服务层、配置持久化层与 UI 层三重锁定关闭。

## 2. 本机执行后自审更新区（已实测回填）
- **验证主机环境**：`<HOST>`（Windows 11 OS Build `26300`, `X64` / `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`）
- **Release 构建**：`PASS` — `dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，`0` Warnings / `0` Errors（见 `DELIVERY/TASK-0005/logs/build-release.log`）。
- **全量测试结果**：`PASS` — `dotnet test WinDeviceInspector.sln -c Release --no-build --logger trx`，Total=`95`, Passed=`95`, Failed=`0`, Skipped=`0`（`Core: 7/7`、`ReportingAndPersistence: 45/45`、`Collectors: 43/43`，见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r5_*.trx`）。
- **便携版单文件 EXE 实机校验**：`PASS` — `WinDeviceInspector.exe`（`65,416,422` bytes，构建时间 `2026-12-09 23:01:26 +08:00`，SHA-256 `FDB32FB42AB4FAD42B0FAC25A8C3CCAE35C89940E06FC18D3E98E93C8296FED4`）已发布至 GitHub Pre-release（`v1.0.0-task0005-r5-rc`，非正式稳定版）；实机校验通过（见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）。
