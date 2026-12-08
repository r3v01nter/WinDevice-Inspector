# TASK-0005 最终自审报告 | Final Self-Audit

> 审计分级标准：`BLOCKER`（阻止发布）/ `MAJOR`（重要功能或安全问题）/ `MINOR`（一般缺陷）/ `NOT VERIFIED`（尚未验证）/ `PASS`（有证据证明通过）。
> 以下为 R2 缺陷闭环后在 Windows 11 主机完成真实编译、测试、发布与实机验证的更新状态。

## 1. 分级汇总（R2 闭环后实测）
- **BLOCKER**：`0`
- **MAJOR**：`0`
- **MINOR**：`0`
- **NOT VERIFIED**：
  1. Windows 安全桌面交互式 UAC 同意（管理员提权路径）与 UAC 拒绝（Win32 `1223` 降级路径）需用户本人双击 EXE 按 `TASK-0005-Manual-Acceptance-Guide.md` 完成最终人工验收。
  2. GitHub Release Asset 在线上传因当前环境 `gh` CLI 凭证已失效（`gh auth status` 返回 keyring token invalid）尚未上传至远端 Release 页（本地发布产物 `WinDeviceInspector.exe` 与完整 `SHA256SUMS.txt` 已就绪）。
- **PASS（静态检查 + 85/85 自动化测试 + Win11 实机运行已确认）**：
  - **B-01（历史路径安全）**：`LocalScanHistoryStore` 对 `PortableRoot` 至目标路径逐级校验 `ReparsePoint`，结合 `CreateFileW` / `GetFinalPathNameByHandleW` 与句柄级 TOCTOU 防护，覆盖读取、删除、索引重建与 `ReportDiffEngine.SafeLoadLines`；真实 NTFS Junction 越界测试通过。
  - **M-01 / m-02（运行库错误透传与日期语义）**：`RuntimeEnvironmentScanner` 返回 `RuntimeScanOutcome(Items, Status, Errors)`，消除空 catch、传播取消，并将文件/目录回退时间戳明确标注为 `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`。
  - **M-01B（新增采集器错误证据）**：`SystemHealthAndStartupProbe`、`CrashAndDumpProbe`、`NativeCfgMgr32Client`（PCIe Link）保留错误与状态语义，`PendingReboot` / `Minidump` / `WER` 不再把读取失败混同为“无异常”；UI 与报告中 `svc.ExitCode == null` 显示为 `未知/未提供`（`Unknown`），不再伪造 `0`。
  - **m-01（Diff 序列差异）**：`ReportDiffEngine.ComputeLineDiff` 采用保留行序与重复次数的 LCS 差异算法，`SafeLoadLines` 对缺失/无权限/损坏编码优雅提示。
  - **m-03（只读边界文案）**：统一为“系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件”。
  - `AllowIpv6AutoRedaction` 在服务层、配置持久化层与 UI 层三重锁定关闭。

## 2. 本机执行后自审更新区（已实测回填）
- **验证主机环境**：`DESKTOP-H8FIMHM`（Windows 11 OS Build `26300`, `X64` / `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`）
- **Release 构建**：`PASS` — `dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，`0` Warnings / `0` Errors（见 `DELIVERY/TASK-0005/logs/build-release.log`）。
- **全量测试结果**：`PASS` — `dotnet test WinDeviceInspector.sln -c Release --no-build --logger trx`，Total=`85`, Passed=`85`, Failed=`0`, Skipped=`0`（`Core: 7/7`、`ReportingAndPersistence: 35/35`、`Collectors: 43/43`，见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/*.trx`）。
- **便携版单文件 EXE 实机校验**：`PASS` — `WinDeviceInspector.exe`（`65,409,634` bytes，构建时间 `2026-12-08 22:39:26 +08:00`，SHA-256 `5FAB58F5C1E13B45B8B09CEF27170E0FFB868FC397E1ABD36DBC46B73511EE32`）实机校验通过（见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）：`TREE_ITEMS=15`（含「启动与系统健康」`SYSTEM_HEALTH_GRID_ROWS=29`）、`OVERVIEW_HEADERS=[项目, 描述 / 检测值]`、`TARGETED_PREP_NO_MODAL=True`、`DIAG_CHECKBOXES=13 (BadPrefix=0)`、`DIAG_ROWS=13`、`RUNTIMES_COUNT=70`、`CH08_FALSE_ERR=False`、全面扫描 `191,574` B TXT 与脱敏副本 `192,642` B（原 SHA-256 不变）、`ExitCode=0`。
