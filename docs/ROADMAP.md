# Roadmap — WinDevice-Inspector

> **状态更新（2026-12-22 · `v1.3.2`）**：原 Phase 0–5 中的核心产品功能已完成实现并收敛至 `main` 主分支（见 [PROJECT_STATUS.md](PROJECT_STATUS.md) 与 [CHANGELOG.md](../CHANGELOG.md)）。以下保留已完成里程碑与仍待推进的收尾/长期项。

## Completed Milestones (`v1.0` – `v1.3.2`)
- [x] **核心框架与只读主流程**：启动不扫描、手动全面/专项扫描、默认请求管理员权限并支持普通权限降级、取消、超时与模块故障隔离。
- [x] **全面硬件与环境采集**：PnP/设备管理器、CPU、GPU（含 PCIe 链路）、主板/BIOS、内存、显示器（EDID）、音频（分类与拓扑归组）、存储与 SMART（NVMe / ATA / USB-SAS `SAT-16 + LOG SENSE` / RPM / `LogicalSectorSize`）、网络（适配器/绑定/路由/代理/VPN/连接/端口）、运行库、Windows 配置/电源/安全状态与定向事件日志。
- [x] **双版本单文件发布**：现代旗舰版 `WinDeviceInspector.exe`（`.NET 10` WPF x64）与经典兼容版 `WinDeviceInspector-XP.exe`（原生 Win32 C11 `PE32 i386 5.01`）统一收敛至 `main` 并配置双 CI。
- [x] **安全、脱敏与路径加固（`v1.3.2`）**：
  - `PortableReportStore` 主报告与分享副本全面复用 `LocalScanHistoryStore` 句柄相对安全链（禁止跟随 Junction/Symlink、`ReplaceIfExists=0`）。
  - `ReportRedactionService` 补充代理 URL 凭据、独立用户字段、正斜杠路径、扩展序列号/服务标签、`SSID` 与 `PortableRoot` 规则；XP 版分享副本补齐 `PortableRoot` 脱敏。
  - **IPv6 自动脱敏继续按 `TASK-0003-AUDIT-R7` 锁定关闭。**
- [x] **UI/UX 与主题质量门禁（`v1.3.0` – `v1.3.2`）**：清除全生产 XAML 硬编码颜色/中文、`ModernTheme.xaml` 全面接入 `DynamicResource`（完整支持 `SoftDark`）、统一 `ClassicCardButtonStyle`、全局快捷键与右键复制、独立弹窗、`XamlQualityAuditTests` 全量遍历。
- [x] **CI 质量门禁**：NuGet 漏洞扫描、文档/链接/SVG/通用 PII 静态校验、固定 15 章报告结构校验与单文件发布演练。

## Still Open / `NOT VERIFIED`
- [ ] 在真实/虚拟机 **Windows XP SP3** 与 **Windows 7** 上完成 `WinDeviceInspector-XP.exe` 实机验收。
- [ ] 复核 `v1.3.2` 在 `100% / 125% / 150%` DPI 及 `SoftDark` 主题下的桌面实机截图。
- [ ] 实测交互式 UAC 同意/拒绝（`Win32 1223`）弹窗路径。
- [ ] 评估免费开源代码签名（如 SignPath）或商用 EV 签名。
- [ ]（可选 P2）按职责渐进拆分 `MainViewModel.cs` / `MainWindow.xaml`（不急于一次性重构）。
- [ ]（需独立审计）仅在完成独立安全审计后评估 `TASK-0003-AUDIT-R7`（IPv6 自动脱敏）。

## Explicitly Out of Scope
- 实时温度/功耗/电压/风扇动态监控、自定义内核驱动、全量 Event Viewer / 注册表导出、自动修复/改写系统设置、联网遥测/自动上传、数据包抓包。
