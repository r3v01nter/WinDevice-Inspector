# TASK-0005 安全与隐私保护报告

## 1. 只读采集边界声明
- **系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件。**
- 所有硬件与系统采集模块（含 `powrprof.dll`、`cfgmgr32.dll`、`wevtapi.dll`、`DeviceIoControl(FSCTL_IS_VOLUME_DIRTY)` 与 `Registry.*.OpenSubKey(..., writable: false)`）均仅使用只读接口。
- 无联网遥测上传、无后台常驻服务、无自动注册开机自启动、无系统修复写入行为。

## 2. 原始报告与脱敏分享副本严格隔离
- 原始 TXT 报告始终写入 `<PortableRoot>/Reports/`，脱敏分享副本写入独立子目录 `<PortableRoot>/Reports/Shareable/` 且文件名前缀 `SHAREABLE_`。
- `ReportRedactionService` 绝不修改传入的原始字节数组；自动化测试已验证导出前后原始字节 SHA-256 完全一致。
- 支持用户在「选项设置」独立开关 6 项脱敏策略（主机名、路径/用户名、序列号、MAC、IPv4、PnP 实例后缀）并持久化至本地 `.wdi_config/settings.json`；环境变量预览中的代理 URL 凭据（`user:pass@`）自动屏蔽。

## 3. TASK-0003-AUDIT-R7 IPv6 安全门禁
- 无论通过 UI、配置文件还是 API 调用方传入 `AllowIpv6AutoRedaction = true`，`ReportRedactionService` 与 `UserSettingsStore` 均**强制保持关闭（`false`）**。
- 设置中心对应勾选框明确灰显禁用并展示 `IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)`；分享副本头部亦显式附带中英双语人工复核警告。

## 4. 本地历史与路径安全（B-01 NTFS Junction/Symlink + TOCTOU 防护）
- `LocalScanHistoryStore.ResolveSafePathInsideRoot` 对 `PortableRoot` 至目标路径的每一级目录与最终文件校验 `FileAttributes.ReparsePoint`，并通过 Win32 `CreateFileW` + `GetFinalPathNameByHandleW` 校验真实物理路径仍在允许根目录内。
- 报告读取（`TryReadAllBytesInsideRoot`）、历史删除（`TryDeleteFileInsideRoot`）、索引重建（`EnumerateFilesSafely`）以及 `ReportDiffEngine.SafeLoadLines` 均复用同一安全策略与句柄级 TOCTOU 防护，拒绝一切符号链接/连接点越界访问。
- 历史索引 `.wdi_history/index.json` 损坏时自动隔离备份为 `corrupt_index_*.json` 并从合法 `Reports/*.txt` 重建，绝不删除有效 TXT 报告。
- `InMemorySafeLogger` 自动脱敏日志中的本地路径、MAC、IPv4、序列号及 IPv6 样字符串。
