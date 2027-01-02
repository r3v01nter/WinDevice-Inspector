# 安全与隐私说明 | Security Policy

## 只读边界与本地写入范围

**WinDevice-Inspector** 坚持离线优先与只读采集原则：
- **系统采集只读**：不修改 Windows 注册表、服务、驱动或系统设置，不上传任何设备或遥测数据。
- **存储 IOCTL 访问权限与只读 CDB 不变式（`S1`）**：Windows 存储驱动对部分 ATA/SAT/SCSI 透传 IOCTL 要求句柄包含 `GENERIC_READ | GENERIC_WRITE` 访问掩码；本程序在协议层严格保持**只读 CDB 不变式**，仅发送健康日志/属性读取命令（NVMe Log Page 02h、ATA SMART READ DATA、SAT-16/SCSI LOG SENSE、INQUIRY VPD），**绝不发送**写扇区、格式化、TRIM、擦除或固件更新命令。
- **自身文件写入**：仅会根据用户主动操作，在用户选择的便携根目录下写入自身报告（`Reports\`）、脱敏分享副本（`Reports\Shareable\`）、历史索引和配置文件（`INI` / `JSON`）。
- **历史归档与 PII 例外台账**：`DELIVERY/` 目录为只读历史交付归档；仓库内不可避免保留的两份历史 `.trx` 静态例外及其治理状态见 [docs/PII_EXCEPTIONS.md](docs/PII_EXCEPTIONS.md)（是否重写历史属于仓库所有者决策项 `C06`）。
- **备用保存路径信任边界（`TryWriteNewFileAtomicallyInExplicitDirectory`）**：当主便携目录不可写并触发用户自选另存为目录时，保护**打开用户自选最终目录之后的句柄相对写入边界**（临时文件创建、`FlushFileBuffers`、同名碰撞不覆盖、`ReplaceIfExists = 0` 原子重命名及写后 `FileId` 核验），**严格拒绝最终目录本身或目标候选文件为 `ReparsePoint` / Junction / Symlink**，但允许其上层路径存在 OneDrive 等合法重定向父目录。
- **原始与分享隔离**：脱敏操作不会覆盖 `Reports\` 中的原始报告。
- **IPv6 自动脱敏门禁（`TASK-0003-AUDIT-R7`）**：未经完整独立审计前，IPv6 自动脱敏强制保持**锁定关闭**，分享网络报告前请手动检查其中的 IPv6 地址。

## 支持的版本

当前活跃维护版本（均位于唯一主分支 `main`）：
- 统一发布 **[v1.3.2](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2)**（含旗舰版 `WinDeviceInspector.exe` `.NET 10` WPF x64 与经典兼容版 `WinDeviceInspector-XP.exe` `v1.2.0-legacy-rc8` 原生 Win32 C11）

更早的 `rc1` / `rc2` / `v1.1.x` 仅作历史留档，不单独回移安全修复。

## 如何报告安全或隐私问题

请**不要**在公开 Issue 中粘贴以下未脱敏内容：
- 真实计算机名（Hostname）、Windows 用户名或本地个人路径
- 主板 / 磁盘 / 内存 / 显示器序列号
- 真实公网或局域网 IPv4 / IPv6、MAC 地址、Wi-Fi SSID / BSSID、代理凭据

报告途径：
1. 若涉及路径逃逸（Junction / Symlink / TOCTOU）、意外泄露敏感信息或权限绕过，请在 GitHub 仓库的 **Security → Report a vulnerability** 中私密提交（若当前仓库尚未开启 Private Vulnerability Reporting，请仅开一个**不含任何真实设备信息或漏洞利用细节**的简短 Issue，请求维护者提供私密沟通渠道）；
2. 请附上：软件版本、EXE `SHA-256`、Windows 版本/Build、权限模式（管理员/标准用户）、最小复现步骤与脱敏后的错误提示。

## 文件完整性校验

所有 Release 资产均附带 `SHA256SUMS.txt`。在未配备商业代码签名证书期间，请务必在运行前使用 PowerShell 核对：

```powershell
Get-FileHash .\WinDeviceInspector-XP.exe -Algorithm SHA256
```
