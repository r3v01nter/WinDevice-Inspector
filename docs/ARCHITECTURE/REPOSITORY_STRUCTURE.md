# 仓库结构地图

本文件是 TASK-0009 期间建立的结构说明入口。具体项目职责、引用关系和源码数量必须以当前分支的 `.sln`、`.csproj`、源码引用及构建结果核实；本表先记录当前可见的项目边界。

## Solution / Project / Branch

- **Solution（解决方案）**：Visual Studio 的项目集合文件，本仓库当前根目录只有一个主要 solution：`WinDeviceInspector.sln`。
- **Project（项目）**：独立编译单元。当前 solution 包含 6 个生产项目和 4 个测试项目。
- **Branch（分支）**：Git 历史引用，不是另一份运行时程序集，也不是“另一个解决方案”。历史任务分支用于追溯，不应全部合并。

## 生产项目

| 项目 | 当前项目文件 | 预期职责（须结合源码核验） |
|---|---|---|
| Core | `src/WinDeviceInspector.Core` | 核心模型、分类与纯逻辑 |
| Engine | `src/WinDeviceInspector.Engine` | 扫描执行与编排 |
| Collectors | `src/WinDeviceInspector.Collectors` | Windows API / WMI / PnP / CoreAudio 采集 |
| Reporting.Txt | `src/WinDeviceInspector.Reporting.Txt` | TXT 报告生成 |
| Persistence | `src/WinDeviceInspector.Persistence` | 本地历史、索引和安全文件访问 |
| App | `src/WinDeviceInspector.App` | WPF UI、ViewModel、应用组合 |

## 测试项目

| 项目 | 覆盖方向 |
|---|---|
| Core.Tests | Core 逻辑与模型 |
| Collectors.Tests | Windows 采集器 |
| ReportingAndPersistence.Tests | 报告与历史持久化 |
| App.Tests | WPF App 层辅助逻辑和 UI/图标可靠性 |

## 分层原则

1. Core 不依赖 WPF、Windows API 或 App。
2. Collectors 将平台数据映射为 Core 模型，不承担 UI 排版。
3. Engine 编排采集器，不重复实现底层系统采集。
4. Reporting.Txt 负责报告格式，不直接操纵 UI。
5. Persistence 负责本地保存/历史索引及其安全边界。
6. App 组合上述模块并呈现用户界面。
7. 合并项目前必须证明职责重叠、依赖简化和测试收益；不能只为了减少项目数量合并。
