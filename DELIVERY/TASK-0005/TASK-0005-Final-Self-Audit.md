# TASK-0005 最终自审报告 | Final Self-Audit (R4)

> 审计分级标准：`BLOCKER`（阻止发布）/ `MAJOR`（重要功能或安全问题）/ `MINOR`（一般缺陷）/ `NOT VERIFIED`（尚未验证）/ `PASS`（有证据证明通过）。
> 以下为 R4 闭环整改后在 Windows 11 主机完成编译、89 项测试、单文件发布与实机验证的更新状态。

## 1. 分级汇总（R4 闭环后实测）
- **BLOCKER**：`0`
- **MAJOR**：`0`
- **MINOR**：`0`
- **NOT VERIFIED**：
  1. **V-09（UAC 同意与拒绝交互路径）**：受 Windows 安全桌面隔离限制未自动化点选；用户虽口头确认曾手动点击验收，但缺少独立时间戳与 Win32 `1223` / 提权状态留档证据，依据 R4 规范统一标为 `NOT VERIFIED`，不宣称已完整留档通过。
  2. **V-02 子项（实时 Symbolic Link 越界创建测试）**：本机非提权账户未授予 `SeCreateSymbolicLinkPrivilege`（`mklink /D` 与 `mklink` 均返回权限不足，`ExitCode=1`），故 `HistoryDir_And_IndexFile_Symlink_Escape_AreRejected_WhenSymlinkSupported` 在 `UnauthorizedAccessException` 分支提前返回；代码层已通过 `FileAttributes.ReparsePoint` + `FILE_FLAG_OPEN_REPARSE_POINT` + `GetFinalPathNameByHandleW` 对 Junction 与 Symlink 一视同仁，但本机实机 Symlink 创建本身标为 `NOT VERIFIED`。
- **PASS（静态检查 + 89/89 自动化测试 + Win11 实机运行已确认）**：
  - **R4 BLOCKER（历史索引与存储全路径安全）**：`LocalScanHistoryStore` 已将 `.wdi_history` 目录创建/打开/枚举、`index.json` 读取/原子写入（`CreateFileW(CREATE_NEW | FILE_FLAG_OPEN_REPARSE_POINT)` + 句柄 `GetFinalPathNameByHandleW` + `Flush(true)` + 目标复核 + `MoveFileExW`）、损坏索引隔离备份（`TryQuarantineCorruptIndexInsideRoot`）及 `Reports/*.txt` 全部纳入统一安全访问层，失败即拒绝并返回 `SecurityRejected = true`。`Task0005R4SecurityTests`（4 项）实测真实 NTFS Junction 越界、临时文件替换、损坏备份目标替换与前缀相似路径均被拦截且外部哨兵 SHA-256 保持不变，合法根目录内生命周期正常。
  - **M-01 / m-02（运行库错误透传与日期语义）**：`RuntimeEnvironmentScanner` 返回 `RuntimeScanOutcome(Items, Status, Errors)`，消除空 catch、传播取消，并将文件/目录回退时间戳明确标注为 `FileLastWriteTime (Reference)` / `DirLastWriteTime (Reference)`。
  - **M-01B（新增采集器错误证据）**：`SystemHealthAndStartupProbe`、`CrashAndDumpProbe`、`NativeCfgMgr32Client`（PCIe Link）保留错误与状态语义，`PendingReboot` / `Minidump` / `WER` 不再把读取失败混同为“无异常”；UI 与报告中 `svc.ExitCode == null` 显示为 `未知/未提供`（`Unknown`），不再伪造 `0`。
  - **m-01（Diff 序列差异）**：`ReportDiffEngine.ComputeLineDiff` 采用保留行序与重复次数的 LCS 差异算法，`SafeLoadLines` 对缺失/无权限/损坏编码优雅提示。
  - **m-03（只读边界文案）**：统一为“系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件”。
  - `AllowIpv6AutoRedaction` 在服务层、配置持久化层与 UI 层三重锁定关闭。

## 2. 本机执行后自审更新区（已实测回填）
- **验证主机环境**：`<HOST>`（Windows 11 OS Build `26300`, `X64` / `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`）
- **Release 构建**：`PASS` — `dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，`0` Warnings / `0` Errors（见 `DELIVERY/TASK-0005/logs/build-release.log`）。
- **全量测试结果**：`PASS` — `dotnet test WinDeviceInspector.sln -c Release --no-build --logger trx`，Total=`89`, Passed=`89`, Failed=`0`, Skipped=`0`（`Core: 7/7`、`ReportingAndPersistence: 39/39`、`Collectors: 43/43`，见 `DELIVERY/TASK-0005/logs/test-release.log` 与 `DELIVERY/TASK-0005/logs/test-results/task0005-r4_*.trx`）。
- **便携版单文件 EXE 实机校验**：`PASS` — `WinDeviceInspector.exe`（`65,411,642` bytes，构建时间 `2026-12-09 20:38:31 +08:00`，SHA-256 `F8B3EEF99FD557E77C225F682ED9DCC034D576E21A3E109BED8C9255D162BFC6`）已发布至 GitHub Pre-release（`v1.0.0-task0005-r4`，非正式稳定版）；实机校验通过（见 `DELIVERY/TASK-0005/evidence/live-win11-verification.log`）：`TREE_ITEMS=15`（含「启动与系统健康」`SYSTEM_HEALTH_GRID_ROWS=29`）、`OVERVIEW_HEADERS=[项目, 描述 / 检测值]`、`TARGETED_PREP_NO_MODAL=True`、`DIAG_CHECKBOXES=13 (BadPrefix=0)`、`DIAG_ROWS=13`、`RUNTIMES_COUNT=70`、`CH08_FALSE_ERR=False`、全面扫描 `192,819` B TXT 与脱敏副本 `193,396` B（`RawUnchanged=True`）、`ExitCode=0`。
