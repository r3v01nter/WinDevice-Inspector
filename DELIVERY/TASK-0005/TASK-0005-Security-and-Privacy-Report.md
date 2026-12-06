# TASK-0005 安全与隐私保护报告

## 1. 绝对只读与零系统修改保证
- 所有采集模块（含新增 `NativePowerClient` 的 `PowerReadACValueIndex` / `PowerReadDCValueIndex` 与 `Registry.LocalMachine.OpenSubKey(..., writable: false)`）均经过静态检查，**零写入 API**，绝不修改电源计划、注册表、驱动、防火墙或任何 Windows 系统设置。
- 零联网上传逻辑、零后台常驻服务、零开机自启动、零自动修复。

## 2. 原始报告与脱敏分享副本严格隔离
- 原始 TXT 报告始终写入 `<PortableRoot>/Reports/`，脱敏分享副本写入独立子目录 `<PortableRoot>/Reports/Shareable/` 且文件名前缀 `SHAREABLE_`。
- `ReportRedactionService` 绝不修改传入的原始字节数组；自动化测试已验证导出前后原始字节 SHA-256 完全一致。
- 支持用户在设置中心独立开关 6 项脱敏策略（主机名、路径/用户名、序列号、MAC、IPv4、PnP 实例后缀）并持久化至本地 `.wdi_config/settings.json`。

## 3. TASK-0003-AUDIT-R7 IPv6 安全门禁
- 无论通过 UI、配置文件还是 API 调用方传入 `AllowIpv6AutoRedaction = true`，`ReportRedactionService` 与 `UserSettingsStore` 均**强制保持关闭（`false`）**。
- 设置中心对应勾选框明确灰显禁用并展示 `IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)`；分享副本头部亦显式附带中英双语人工复核警告。

## 4. 本地历史与日志安全
- `LocalScanHistoryStore.ResolveSafePathInsideRoot` 拦截所有绝对路径及 `..` 路径穿越请求，禁止访问或删除便携根目录以外任何文件。
- 历史索引 `.wdi_history/index.json` 损坏时自动隔离备份为 `corrupt_index_*.json` 并从 `Reports/*.txt` 重建，绝不删除有效 TXT 报告。
- `InMemorySafeLogger` 自动脱敏日志中的本地路径、MAC、IPv4、序列号及 IPv6 样字符串。
