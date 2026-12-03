# WinDevice Inspector

**Windows 设备与系统可靠性诊断工具｜用户主动扫描｜本地报告｜AI 辅助分析**

WinDevice Inspector 是一个面向 Windows 11 的桌面诊断软件项目。目标是把分散在设备管理器、硬件信息、驱动、接口/总线、传感器、系统事件和可靠性记录中的证据，整理成可审查、可追溯、可交给 AI 分析的统一报告。

> **当前项目状态（2026-12-04）**：仓库基础与协作流程已建立；TASK-0001 阶段 A R17 核心技术静态审查通过，R17-DOC-FIX R6 文档补正门禁通过；阶段 B 规划基线 R4 通过独立静态审查。负责人已批准独立 `WinDeviceInspector.Persistence` 项目和仓库根目录 `WinDeviceInspector.sln`。**阶段 B 编码尚未授权，预备代码 ZIP 尚未生成，编译/测试和 Windows 真机验证均未执行。** 当前状态以[中文任务中心](docs/任务中心/README.md)为准。

## 从这里开始

- [中文任务中心](docs/任务中心/README.md)：项目当前任务、任务索引与审查历史
- [当前任务指针](docs/任务中心/当前任务.md)：唯一当前主线状态与下一道门禁
- [交付中心](DELIVERY/README.md)：唯一收件入口、审查暂存、归档与模板
- [AI 智能体统一入口](AI_AGENT_GUIDE.md)：所有参与项目的 AI 必须先读
- [协作工作流](docs/工作流/README.md)：负责人、Gemini、Antigravity、ChatGPT 的分工
- [完整设备诊断与报告导出需求](docs/完整设备诊断与报告导出需求.md)：已确认产品范围
- [文档索引](docs/README.md)：产品、架构、路线图与工程文档入口

## 产品目标

- 全面枚举 Windows 当前可识别的 PnP 设备，并清楚区分实体、总线报告、虚拟/逻辑、历史/隐藏及无法分类设备。
- 汇总 CPU、主板/BIOS、内存、GPU、显示器、存储、网络、音频、USB、蓝牙、驱动、接口/总线及系统可靠性证据。
- 读取受系统/硬件接口支持的传感器与存储健康信息；无法读取时明确报告缺口，不猜测、不伪造。
- 分别呈现正常、警告、异常、未知、不可用、权限不足和采集失败等状态。
- 保留采集来源、时间、原始证据、警告、失败原因和完整性计数。
- 本地保存扫描历史；用户主动导出完整或专项诊断报告。
- 目标报告包为 ZIP，包含规范 JSON、设备状态 XLSX、HTML 总览和自包含 AI 分析说明。

## 安全与隐私原则

- 不在启动、后台、定时或空闲时自动扫描。
- 每次扫描前明确展示范围、用途和敏感信息类别，并由用户主动确认。
- 采集只读；不自动修复系统，不安装/更新/禁用/卸载驱动。
- 不自动上传、遥测或连接在线 AI 服务。
- 导出前允许用户检查实际内容并决定分享范围。
- 未知、不可用和采集失败不得伪装成正常。

## 技术方向

| 项目 | 当前基线 |
|---|---|
| 平台 | Windows 11 x64 |
| 桌面框架 | C# / .NET 10 LTS / WPF |
| 解决方案 | 仓库根目录 `WinDeviceInspector.sln`（负责人已批准） |
| 核心项目 | `WinDeviceInspector.Core` |
| 持久化 | 独立 `WinDeviceInspector.Persistence`（负责人已批准） |
| 采集 | 受控、只读 PowerShell 子进程；兼容 PowerShell 7 与 Windows PowerShell 5.1 |
| 数据 | Schema v1、双维状态与采集完整性 |
| 报告 | JSON + XLSX + HTML + AI 分析说明 ZIP |

## 当前开发门禁

1. Stage B-Plan R4 规划基线已通过独立静态审查，六份原始文件与回执保存在 [R4 归档](DELIVERY/ARCHIVE/TASK-0001/StageB-Plan/R4/)。
2. 下一步需负责人明确授权 Gemini 生成未运行预备代码包 `TASK-0001_StageB_PreCode_Draft_NotRun.zip`。
3. ChatGPT 完成预备代码静态审查后，负责人再单独决定是否授权 Antigravity 在 Windows 11 真机编译、测试和运行。
4. 任何核心状态模型、`oplus()`、`ChildFailureSummary`、Schema 或安全边界变更，必须停止并重新审查。
5. 任务编号、审查结论、验证状态和最终验收分别记录；不得混为一谈。

## 仓库结构

- `DELIVERY/`：交付中心（INBOX / REVIEW / ARCHIVE / TEMPLATES）
- `docs/任务中心/`：中文任务管理入口、当前任务、任务索引和审查索引
- `docs/tasks/`：自包含任务书
- `docs/reviews/`：项目级审查记录
- `docs/decisions/`：已确认架构决策
- `src/`：正式应用与库项目（按授权逐步创建）
- `tests/`：自动化测试与合成测试数据

## 协作规则

- **项目负责人**：确认需求、审批任务书、授权执行、手动上传交付物并作最终验收。
- **Google/Gemini**：需求分析、规划、任务书、获授权的代码产出与自检回执。
- **Antigravity**：按授权承担本地工程操作、Windows 编译测试和真机验证；不默认承担所有规划或编码。
- **ChatGPT**：独立技术审查、返修意见、状态索引与交付归档；不替负责人授权，不把自检当作独立验证。

## License

尚未选择许可证。在正式添加许可证前，不应假定代码可被复用、修改或再分发。
