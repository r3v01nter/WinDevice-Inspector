# TASK-0005 安全与隐私保护报告 (R6)

## 1. 只读采集边界声明
- **系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件。**
- 所有硬件与系统采集模块（含 `powrprof.dll`、`cfgmgr32.dll`、`wevtapi.dll`、`DeviceIoControl(FSCTL_IS_VOLUME_DIRTY)` 与 `Registry.*.OpenSubKey(..., writable: false)`）均仅使用只读接口。
- 无联网遥测上传、无后台常驻服务、无自动注册开机自启动、无系统修复写入行为。

## 2. 原始报告与脱敏分享副本严格隔离
- 原始 TXT 报告始终写入 `<PortableRoot>/Reports/`，脱敏分享副本写入独立子目录 `<PortableRoot>/Reports/Shareable/` 且文件名前缀 `SHAREABLE_`。
- `ReportRedactionService` 绝不修改传入的原始字节数组；自动化与实机测试均验证导出前后原始字节 SHA-256 完全一致。
- 支持用户在「选项设置」独立开关 6 项脱敏策略（主机名、路径/用户名、序列号、MAC、IPv4、PnP 实例后缀）并持久化至本地 `.wdi_config/settings.json`；环境变量预览中的代理 URL 凭据（`user:pass@`）自动屏蔽。

## 3. TASK-0003-AUDIT-R7 IPv6 安全门禁
- 无论通过 UI、配置文件还是 API 调用方传入 `AllowIpv6AutoRedaction = true`，`ReportRedactionService` 与 `UserSettingsStore` 均**强制保持关闭（`false`）**。
- 设置中心对应勾选框明确灰显禁用并展示 `IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)`；分享副本头部亦显式附带中英双语人工复核警告。

## 4. 本地历史与全路径安全（R4 统一安全访问层）
- `LocalScanHistoryStore` 对 `PortableRoot` 至目标路径的每一级目录与最终文件校验 `FileAttributes.ReparsePoint`（统一覆盖 NTFS Junction 与 Symbolic Link），并通过 Win32 `CreateFileW(..., FILE_FLAG_OPEN_REPARSE_POINT)` + `GetFinalPathNameByHandleW` 校验真实物理路径（规范化 `\\?\` / `\\?\UNC\` 与目录分隔符、大小写不敏感、边界防前缀相似误判）仍在允许根目录内。
- R4 已消除 `LoadOrRebuildCore()` 与 `WriteIndexAtomic()` 的直接路径绕过：
  - `.wdi_history` 目录创建、打开与枚举统一经 `EnsureSafeDirectoryInsideRoot` / `IsExistingDirectorySafeInsideRoot`；
  - `index.json` 读取与原子写入（`TryWriteAllBytesAtomicallyInsideRoot`）持有已校验父目录句柄 `dirHandle`，以 `NtCreateFile(RootDirectory = dirHandle, FILE_CREATE | FILE_OPEN_REPARSE_POINT)` 创建临时文件并保持句柄打开，通过 `RandomAccess.Write` + `FlushFileBuffers` 直接写入未关闭的句柄，复核目标后经 `NtSetInformationFile(tmpHandle, FileRenameInformation, RootDirectory = dirHandle)` 原子替换（零关闭前重命名、零路径字符串重解析）；
  - 损坏索引隔离备份（`TryQuarantineCorruptIndexInsideRoot`）与索引重建均经过同等安全校验，越界即返回 `SecurityRejected = true`；
  - 报告读取、删除、枚举及 `ReportDiffEngine.SafeLoadLines` 复用同一安全层。
- **验证边界说明**：真实 NTFS Junction、实时目录/文件 Symbolic Link（管理员提权复测，`mklink /D` 与 `mklink` 均 `ExitCode=0`，见 `logs/symlink-elevated-test.log`）、原子临时文件替换、损坏备份替换、前缀相似路径、2 项并发目录/文件竞争测试、实际读写期目录防移动/外部祖先无法锁定 fail-closed（`R6_B01`）/Flush 失败注入测试（`logs/directory-move-security.log`）均已实测通过，外部哨兵 SHA-256 100% 不变。
- `InMemorySafeLogger` 自动脱敏日志中的本地路径、MAC、IPv4、序列号及 IPv6 样字符串。
