# WinDevice Inspector

**Windows 综合设备与系统诊断工具｜离线优先｜便携运行｜只读采集｜中英文 TXT 报告**

WinDevice Inspector 是面向 Windows 11 x64 的综合设备与系统诊断工具。它通过 Windows 原生 API、PnP、WMI、Core Audio 和系统配置接口采集硬件、驱动、存储、网络、音频、系统健康及相关错误证据，并生成便于人工阅读和交给 AI 分析的本地报告。

**产品原则：全面覆盖、精准采集、真实呈现、简洁报告。**

- **只读**：不自动修复、不修改驱动、注册表、服务或系统配置。
- **离线优先**：扫描与报告生成在本地完成，不自动上传扫描数据。
- **用户主动**：扫描由用户手动发起。
- **证据优先**：保留数据来源、状态、错误码；不根据缺失数据猜测原因。
- **隐私可控**：原始报告与脱敏分享副本分开，默认脱敏并允许调整。
- **兼容性诚实**：不支持、未采集、权限不足、读取失败和未发现明确区分。

## 当前状态

当前仓库处于 **v1.2.0 候选版本与持续质量整改阶段**。TASK-0008 已提交代码并进入独立审计；真实交互式桌面多 DPI 截图与 UAC 人工验证仍未完成。候选版本不等同正式稳定版，不能据此宣称已完成所有 Windows 环境验收。

当前工作入口：[TASK-0009 仓库结构整合与残余缺陷闭环](DELIVERY/TASK-0009/README.md)。

## 主要功能

- **系统概览**：Windows 环境、CPU、GPU、主板、内存、存储、网络、显示器和音频摘要。
- **PnP 设备**：设备枚举、设备身份、状态、驱动和可读取的父子/控制器关系。
- **存储诊断**：物理磁盘、SMART/NVMe SMART、分区、卷和相关设备信息。
- **网络诊断**：网卡、IP、DNS、DHCP、路由、代理、VPN 当前状态、连接与监听端口。
- **音频与外设**：播放/录音端点、设备状态、默认角色、格式、设备类别与关联信息。
- **Windows 系统健康**：启动项、计划任务、系统设置、错误事件和有限的相关时间线证据。
- **本地报告与历史**：纯文本 TXT 报告、本地扫描历史与对比、AI 诊断简报复制。
- **中英文界面**：提供中文与英文 UI/报告支持；具体模块覆盖以当前构建为准。

## 技术栈

- C# / .NET 10
- WPF
- Windows 原生 API、PnP、WMI、Core Audio
- xUnit 自动化测试
- GitHub 任务分支与独立审计交付流程

## 仓库结构

| 路径 | 职责 |
|---|---|
| `src/WinDeviceInspector.Core` | 核心模型、规则和不依赖 Windows UI 的逻辑 |
| `src/WinDeviceInspector.Engine` | 扫描编排与执行引擎 |
| `src/WinDeviceInspector.Collectors` | Windows 系统、硬件与设备数据采集 |
| `src/WinDeviceInspector.Reporting.Txt` | TXT 报告生成 |
| `src/WinDeviceInspector.Persistence` | 本地历史、索引和文件安全访问 |
| `src/WinDeviceInspector.App` | WPF 桌面应用与 UI |
| `tests/` | 按核心逻辑、采集器、报告/持久化和应用层划分的测试 |
| `docs/` | 产品需求、架构、任务中心和审查记录 |
| `DELIVERY/` | 任务书、交付收件区、审查和归档 |

当前使用一个根 solution：`WinDeviceInspector.sln`。Solution 是项目集合；Project 是独立编译单元；Git Branch 是代码历史指针。项目数量、分支数量与最终发布的 EXE 数量不是同一个概念。不要为了减少项目数量而破坏合理的职责分层。

## 构建与测试

在安装 .NET 10 SDK 的 Windows 环境中：

```powershell
dotnet restore WinDeviceInspector.sln
dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false
dotnet test WinDeviceInspector.sln -c Release --no-build
```

实际构建结果以当前提交的原始日志和 TRX 为准。不要把单个测试项目的 TRX 当作全量测试结果。

## 从这里开始

- [中文任务中心](docs/任务中心/README.md)
- [当前任务指针](docs/任务中心/当前任务.md)
- [交付中心](DELIVERY/README.md)
- [AI 协作指南](AI_AGENT_GUIDE.md)
- [技术架构](docs/TECHNICAL_ARCHITECTURE.md)
- [文档索引](docs/README.md)
- [产品需求总纲](docs/完整设备诊断与报告导出需求.md)
- [仓库结构地图（TASK-0009）](docs/ARCHITECTURE/REPOSITORY_STRUCTURE.md)

## 协作与发布规则

- 项目负责人确认需求、授权执行、检查交付文件并进行最终验收。
- Google/Gemini 负责调研、方案和主要实现；Antigravity 按任务书执行本机工作。
- ChatGPT 负责独立审计、核对代码与证据，不以执行者自审替代独立审查。
- 每轮使用专用任务分支；不强推、不重写历史。
- 未经明确授权，不合并 `main`、不发布正式稳定版、不删除历史分支。
- 上传完成不等于审计通过；未通过材料保留原样返修。

## License

当前仓库尚未确认开源许可证。许可证确定前，不应假定第三方拥有复用、修改或再分发代码的授权。
