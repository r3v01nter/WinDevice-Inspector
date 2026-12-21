# TASK-0004 仓库真实现状盘点（`TASK-0004-Repository-Inventory.md`）

- **任务编号**：`TASK-0004`（阶段 0：只读盘点与容量评估，未授予编码权）
- **盘点时间**：`2026-12-05`
- **目标仓库**：`r3v01nter/WinDevice-Inspector`
- **核验边界与诚实声明（关键）**：
  - 本次沙盒浏览器访问 `https://github.com/r3v01nter/WinDevice-Inspector` 与 `api.github.com` 均返回 `PERMISSION_DENIED`，且沙盒命令行无外网权限。
  - 因此，本盘点中**代码/测试/架构/交付证据部分**基于本会话已核验的 Stage C-R4、Stage D-R1、Stage E Expanded 及 AUDIT-R1~R6/R7(V6–V11) 完整本地构建基线（已知 `src/` 与 `tests/` 自 `c0ece264e1641ec20ca0e6eb0d2983edea504b5b` 以来未发生任何修改）；
  - 以下 8 个仓库在线文档因无法直连 GitHub，当前标注为 **`UNVERIFIED_IN_SANDBOX`（需进入阶段 1 前由用户上传或由 Antigravity 只读回传确认）**：
    1. `docs/完整设备诊断与报告导出需求.md`（确切 15 章官方标题与细粒度字段表）
    2. `docs/任务中心/README.md`
    3. `docs/任务中心/当前任务.md`
    4. `docs/任务中心/任务索引.md`
    5. `docs/任务中心/审查索引.md`
    6. `docs/任务中心/任务创建与推进规范.md`
    7. `docs/TECHNICAL_ARCHITECTURE.md`
    8. `AI_AGENT_GUIDE.md`

## 一、已知分支与提交基线

| 分支 | 已知最新确认 SHA | 状态说明 |
| :--- | :--- | :--- |
| `main` | `987930053c1d70eba797eba9057289c6c3c052c6` | 未触碰（远端实时值待 Antigravity `git rev-parse` 复核） |
| `delivery/TASK-0002-StageD-R1` | `60ac720e4bb5625240097b3c100633bb5edbba55` | Stage D-R1 隐私清理基线（父提交 `4e341f92`） |
| `delivery/TASK-0003-StageE-Expanded` | 代码基线 `3d68eac6b0e9527db2463fcf11ccdbfa5b37c01b`；文档基线 V10 `de0efc272b408dc9107af0d79cc188ea1cc451a7`（V11 提交 SHA 待实机复核） | 当前活跃研发分支；`src/` 与 `tests/` 自 `c0ece264` 起零变更 |

## 二、Solution、项目拓扑与技术栈现状

- **解决方案**：根目录 `WinDeviceInspector.sln`
- **技术栈**：C# / `.NET 10 LTS`（实机已验证 SDK `10.0.404` / Runtime `10.0.15`）/ WPF (`win-x64`) / 单文件便携发布（`WinDeviceInspector.exe` = `65,099,727` Bytes，未入 Git）
- **已验证构建与测试基线**：`dotnet build -c Release` `0` Warning / `0` Error；`dotnet test -c Release` **`39/39` Passed**（`Core.Tests 3/3`、`ReportingAndPersistence.Tests 11/11`、`Collectors.Tests 25/25`）。

| 项目（6 源码 + 3 测试） | 职责与边界 | 当前代码完成度与真实状态 |
| :--- | :--- | :--- |
| `src/WinDeviceInspector.Core` | 领域模型、接口、状态枚举、Stage E 模型 | **已实现基础版**：含 `ScanSnapshotModels.cs`（110 行）、`StageEDiagnosticModels.cs`（218 行）；缺少存储/网络/系统/安全/事件 DTO、统一对象 ID 与 8 态完整映射 |
| `src/WinDeviceInspector.Engine` | 扫描协调、并发/串行调度、超时/取消/故障隔离 | **已实现核心骨架**：`ScanEngine.cs`（283 行），支持全面/专项扫描、超时后台线程诚实隔离、取消、进度回调；缺少 UAC 降级上下文与多模块真并行调度压测 |
| `src/WinDeviceInspector.Collectors` | Windows 原生 Win32/COM/CIM 只读采集器 | **已完成 7/12 主题**：已实现基础系统（Ch01/02/04/05）、GPU（Ch03）、PnP/驱动（Ch06.1）、USB 拓扑（Ch06.2）、显示器（Ch08.1）、音频 Core Audio（Ch08.2）、电源/电池基础（Ch11）；**未实现**存储/SMART、网络/代理/VPN/端口、Windows 设置/服务、安全、事件日志 |
| `src/WinDeviceInspector.Reporting.Txt` | TXT 报告生成器 | **已实现 14 章单语版**：`BilingualTxtReportGenerator.cs`（457 行），UTF-8 BOM + CRLF；**需升级**为 15 章中英文并列、统一对象编号、目录索引、Ctrl+F 关键词与隐私脱敏隔离接口 |
| `src/WinDeviceInspector.Persistence` | 便携落盘存储（独立项目，零引用 `Collectors`/`Engine`） | **已实现便携保存**：`PortableReportStore.cs`（200 行），支持 EXE 同目录保存、降级路径、冲突重命名；**未实现**只读本地扫描历史、损坏记录隔离、原始/脱敏双副本隔离 |
| `src/WinDeviceInspector.App` | WPF 桌面客户端 | **已实现基础主窗口**：`MainWindow.xaml`（60 行）、`MainViewModel.cs`（214 行），支持全面/专项 CheckBox、取消、进度、保存；**未实现**扫描前范围确认/敏感信息提示、导航/设置/关于页、历史查看页、UAC 默认提权与拒绝降级 |
| `tests/WinDeviceInspector.Core.Tests` | Core 单元测试 | 3/3 通过；需随新契约、对象 ID、8 态模型大幅扩充 |
| `tests/WinDeviceInspector.Collectors.Tests` | 采集器与引擎测试 | 25/25 通过（含超时取消测试 + Stage E 回归测试）；需补充存储/网络/系统/安全/事件全部测试 |
| `tests/WinDeviceInspector.ReportingAndPersistence.Tests` | 报告与持久化测试 | 11/11 通过；需补充 15 章并列双语、隐私隔离、本地历史、便携只读失败测试 |

## 三、现有源码与可复用资产盘点

- **可直接复用的高质量原生客户端（4 个 Win32/COM + 1 个多行隔离 CIM）**：
  - `NativeCfgMgr32Client.cs`（139 行）— PnP 节点状态、`ProblemCode`、父子关系
  - `NativeDisplayClient.cs`（348 行）— `QueryDisplayConfig` + EDID
  - `NativeCoreAudioClient.cs`（382 行）— Core Audio COM 只读枚举（37 端点实机交叉验证通过）
  - `NativePowerClient.cs`（376 行）— 电源方案与电池状态（`BatteryFlag == 255` 已修复）
  - `WindowsCimSystemQueryClient.cs`（190 行）— 线程隔离只读 CIM 查询
- **历史旧骨架资产（`stageb_precode`，已弃用/未合并，仅作参考不可直接混用）**：含旧 PowerShell Runner 与 JSON Schema V1 骨架；当前 Stage D/E 已确立纯 .NET 原生 Win32/COM/CIM 路线（零 PowerShell 依赖，启动更快且更便携）。
- **独立安全专项资产**：`stageE_delivery_docs/scripts/sanitize_and_verify_stagee_report.py`（R6 基线 `R6-ipaddress-v2`）与 `DELIVERY/INBOX/待交付/TASK-0003-AUDIT-R7/TASK-0003-AUDIT-R7-Technical-Design-V6~V11.md`（独立门禁，**不得**混入主产品宣称已通过）。

## 四、整体实际完成度估算（按基础版本功能面）

- **按模块/功能点综合估算**：当前仓库已完成基础版本目标工作量的 **约 38%–42%**（其中：工程骨架与便携落盘 ~65%、基础硬件与音视频/USB/PnP ~65%、电源 ~45%、存储 0%、网络/VPN/端口 0%、Windows 设置/服务 0%、安全 0%、事件日志 0%、15 章双语报告与历史/隐私隔离 ~35%、全矩阵自动化与真机测试 ~25%）。
- **完成态诚实标注**：已有 7 个采集模块达到“Windows 11 真机验证通过（除 E03-07/E05-01 待复验）”，其余新增模块均为“未设计/未编码”。
