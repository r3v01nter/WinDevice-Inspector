# TASK-0004 仓库真实现状与证据审计 V2（`TASK-0004-Repository-Inventory-V2.md`）

- **版本**：V2（新增版本，保留 V1 原文件 `TASK-0004-Repository-Inventory.md` 不覆盖）
- **生成日期**：`2026-12-05`
- **依据分支与基线 HEAD**：`delivery/TASK-0003-StageE-Expanded` @ `43fa67ffa433b473c8062bd976e5135dd98ee0b5`（任务书 V2 已核验 HEAD）
- **执行角色**：Gemini（纯只读分析与文档产出；未修改任何源码/测试/脚本，未运行构建或测试）
- **证据状态**：代码/测试文件清单依据已核验 Stage D/E 本地构建基线；远端 GitHub 实时读取在本沙盒受平台策略阻断（详见第二节）；历史构建/真机数据均标注原始提交 SHA 与独立验证机角色，**对当前 HEAD `43fa67ff` 统一标注 `UNVERIFIED_ON_CURRENT_HEAD`**。
- **与 V1 主要差异**：(1) 实时复测 GitHub 访问权限并如实记录精确报错；(2) 建立独立“证据审计索引表”，区分用户日常主机（无 .NET SDK）与独立验证机 `DESKTOP-H8FIMHM`；(3) 不再将历史提交的构建/测试通过自动转移到当前 HEAD；(4) 补全全部现有源码类、DTO 与 xUnit 测试方法级清单。

## 一、分支、HEAD 与提交关系核验

| 项目 | 数值 / 状态 | 证据来源与状态 |
| :--- | :--- | :--- |
| 目标分支 | `delivery/TASK-0003-StageE-Expanded` | 任务书 V2 第 2 节已核验 |
| 任务书发布时 HEAD | `43fa67ffa433b473c8062bd976e5135dd98ee0b5` | 任务书 V2 第 2 节已核验（上传阶段 0 五份材料） |
| 历史父链（已确认节点） | `3d68eac6` (R6) → `c739de20` (R7-V6) → `ea53a42e` (R7-V7) → `fde75956` (R7-V8) → `314c544d` (R7-V9) → `de0efc27` (R7-V10) → `V11` → `43fa67ff` | `43fa67ff` 的直接父提交 SHA、精确提交时间与 `git diff --stat` 在本沙盒无法直连 GitHub 复核，标注 **`UNVERIFIED_IN_SANDBOX`**（需 Antigravity 在本机只读执行 `git show --stat 43fa67ffa433b473c8062bd976e5135dd98ee0b5` 补证） |
| `main` 分支 | 已知历史基线 `987930053c1d70eba797eba9057289c6c3c052c6` | 未触碰；实时值待 Antigravity 只读 `git rev-parse origin/main` 复核 |
| 阶段 0 对代码区影响 | `src/`、`tests/`、脚本、`.sln`、`.csproj`、工作流配置均为 **0 修改** | 仅涉及 `DELIVERY/INBOX/待交付/` 文档 |

## 二、权威文档实时读取状态（第 3 节 12 项清单）

本轮执行时对 GitHub 进行了实时只读测试：
- `web_browser_agent:actuate` 访问 `https://github.com/r3v01nter/WinDevice-Inspector` 与 `https://api.github.com/repos/r3v01nter/WinDevice-Inspector` → 返回 **`PERMISSION_DENIED`**；
- `google:browse` 访问 `raw.githubusercontent.com` → 返回 **`POLICY_DECISION_DENY`**；
- `execute_bash` 沙盒无外网权限。

以下如实逐条记录 12 项文档的实际访问状态，**绝不编造未读文件的内容或 Blob SHA**：

| 序号 | 仓库路径 | 本沙盒实时读取结果 | 说明与补证方式 |
| :---: | :--- | :--- | :--- |
| 1 | `docs/完整设备诊断与报告导出需求.md` | `POLICY_DENY_IN_SANDBOX`（未直读原文） | 第 5.3 节固定 15 章官方标题已由任务书 V2 第 4 节权威给出；细粒度条款号待 Antigravity 只读回传 `git show HEAD:docs/完整设备诊断与报告导出需求.md` 补齐 |
| 2–6 | `docs/任务中心/{README,当前任务,任务索引,审查索引,任务创建与推进规范}.md` | `POLICY_DENY_IN_SANDBOX` | 未擅自修改任务中心任何文件；Blob SHA 与当前指针待 Antigravity 只读回传 |
| 7 | `docs/TECHNICAL_ARCHITECTURE.md` | `POLICY_DENY_IN_SANDBOX` | 仅对照沙盒内已存档的 Stage C-R4 `docs/05_新架构设计文档.md`（160 行）；差异待回传复核 |
| 8 | `AI_AGENT_GUIDE.md` | `POLICY_DENY_IN_SANDBOX` | 待 Antigravity 只读回传确认有无新约束 |
| 9 | `docs/tasks/TASK-0004_基础版本集中开发总任务书_V1.md` | **已完整读取**（用户本会话上传附件） | 已对照全部 14 节与任务书 V2 核对 |
| 10 | TASK-0001 Stage B/C-R4 规划及审查材料 | **已读取本地完整存档**（`task0002_stagec_r4/` 22 个文件 + `stageb_precode/` 52 个文件） | 已核对 6+3 拓扑、Persistence 独立性、便携规范与旧 14 章模板 |
| 11 | TASK-0003-AUDIT-R7 V6–V11 设计与审查材料 | **已完整读取**（本地 V6–V11 原文 + ChatGPT 第 6–10 轮独立审查结论） | V11 尚未通过独立审查（`P_authoritative` 需独立权威来源证明），门禁冻结 |
| 12 | 阶段 0 原始五份材料（`DELIVERY/INBOX/待交付/TASK-0004-*.md`） | **已完整读取**（本会话生成原件） | 全部保留不覆盖；差异见 `TASK-0004-Stage0-Correction-Summary-V2.md` |

## 三、Solution、项目、源码与测试清单（真实文件路径级）

- **Solution**：`WinDeviceInspector.sln`（根目录，6 源码项目 + 3 xUnit 测试项目；`Persistence` 独立且零引用 `Collectors`/`Engine`）。
- **已弃用旧骨架（未并入主线，不可混用）**：`stageb_precode/` 中的 `ProcessPowerShellRunner`、`SchemaV1JsonSerializerOptions` 与 `LocalAppDataScanHistoryStore`（旧 PowerShell + JSON 路线）。
- **门禁冻结资产**：`stageE_delivery_docs/scripts/sanitize_and_verify_stagee_report.py`（R6 基线 `R6-ipaddress-v2`）与 `TASK-0003-AUDIT-R7` V6–V11 文档。

| 项目 | 现有真实源文件（已核验路径） | 核心类型 / DTO / 能力 |
| :--- | :--- | :--- |
| `WinDeviceInspector.Core` | `Models/ScanSnapshotModels.cs`、`Models/StageEDiagnosticModels.cs` | `DiagnosticScanSnapshot`、`ModuleExecutionResult`、`BasicSystemSnapshotDto`、`GpuSnapshotDto`、`PnpDevicesSnapshotDto`、`DisplaySnapshotDto`、`AudioSnapshotDto`、`UsbTopologySnapshotDto`、`PowerAndBatterySnapshotDto`、`PortablePathInfo`、`ReportSaveResult` |
| `WinDeviceInspector.Engine` | `ScanEngine.cs`（283 行） | `ScanEngine`（全面/专项扫描、进度事件、取消令牌、单模块超时后台线程诚实隔离、异常隔离） |
| `WinDeviceInspector.Collectors` | `SystemInfo/BasicSystemAndHardwareCollector.cs`、`WindowsCimSystemQueryClient.cs`、`INativeSystemQueryClient.cs`；`Gpu/GpuInfoCollector.cs`；`Pnp/PnpDevicesAndDriversCollector.cs`；`Usb/UsbTopologyCollector.cs`；`Display/DisplayInfoCollector.cs`；`Audio/AudioDevicesAndEndpointsCollector.cs`；`Power/PowerAndBatteryCollector.cs`；`Native/Native{CfgMgr32,Display,CoreAudio,Power}Client.cs` | 7 个采集器 + 4 个原生 Win32/COM 客户端 + 1 个多行线程隔离 CIM 客户端；**缺失**：`Storage/`、`Network/`、`WindowsSystem/`、`Security/`、`Events/` |
| `WinDeviceInspector.Reporting.Txt` | `BilingualTxtReportGenerator.cs`（457 行） | 当前为 **14 章单语 TXT**（UTF-8 BOM + CRLF）；尚未升级为固定 15 章中英文并列、统一对象编号与目录索引 |
| `WinDeviceInspector.Persistence` | `PortableReportStore.cs`（200 行） | 便携根目录落盘、降级路径、冲突重命名；尚无本地扫描历史与原始/分享副本隔离 |
| `WinDeviceInspector.App` | `Views/MainWindow.xaml(.cs)`、`ViewModels/MainViewModel.cs`（214 行） | `MainViewModel`、`SelectableModuleItem`；尚无范围/敏感确认弹窗、导航/设置/关于/历史页、UAC 拒绝降级 |
| `WinDeviceInspector.Core.Tests` | 基础 Core 单元测试（历史报告 3 用例；源码未在本地 StageE 增量包内，需 Antigravity 核对） | 状态：`UNVERIFIED_ON_CURRENT_HEAD` |
| `WinDeviceInspector.Collectors.Tests` | `ScanEngineTimeoutAndCancellationTests.cs`（5 用例）、`StageECollectorsTests.cs`（8 用例）、`StageEAuditRegressionTests.cs`（10 用例）+ 历史 Stage D 用例 | 23 个已精确核对方法名（详见追踪矩阵 V2） |
| `WinDeviceInspector.ReportingAndPersistence.Tests` | `TxtAndPortableStoreTests.cs`（11 用例） | 11 个已精确核对方法名（UTF-8 BOM、CRLF、冲突重命名、降级写、专项扫描等） |

## 四、构建、测试与真机证据审计索引（严禁转移旧提交结果到当前 HEAD）

> **机器角色严格区分**：用户日常开发电脑此前报告**未安装 .NET SDK**（不得要求为补文档安装 SDK）；下列历史构建与真机数据均来自**独立验证机（主机名已脱敏，原测试机 `DESKTOP-H8FIMHM`）**的历史提交，**绝不等于**在当前 HEAD `43fa67ff` 或用户日常主机上已验证。

| 证据项 | 历史对应提交 SHA | 执行机器角色与环境 | 证据文件 / 记录位置 | 对历史提交状态 | 对当前 HEAD `43fa67ff` 状态 | 补证方法 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| Release 构建 (`0` Warn/Err) | `27bc873f` / `c0ece264`（AUDIT-R1/R2） | **独立验证机**（Win11 `10.0.26300`，.NET SDK `10.0.404` / Runtime `10.0.15`） | `stageE_delivery_docs/TASK-0003_StageE_按标执行记录与最终回执.md`（仓库内） | 历史已记录（Exit 0） | **`UNVERIFIED_ON_CURRENT_HEAD`** | 阶段 2/3 获授权后由 Antigravity 在独立验证机执行 `dotnet build -c Release` |
| xUnit 自动化测试 (`39/39`) | `27bc873f` / `c0ece264` | **独立验证机**（同上） | 同上（Core 3 + ReportingAndPersistence 11 + Collectors 25） | 历史已记录（Exit 0） | **`UNVERIFIED_ON_CURRENT_HEAD`** | 获授权后执行 `dotnet test -c Release` 并留存 `.trx` 日志 |
| 单文件便携 EXE (`65,099,727` B) | `27bc873f` | **独立验证机**（同上） | SHA-256 `d7b22c22...`（二进制未入 Git） | 历史已记录 | **`UNVERIFIED_ON_CURRENT_HEAD`** | 阶段 3 获授权后重新 `dotnet publish` 并输出 SHA-256 |
| Stage E 真机全面扫描 | `ae40bbbf` / `c0ece264` / `22ebb519` | **独立验证机**（Win11 `10.0.26300`） | `stageE_delivery_docs/live_evidence_sanitized/`（ZhCn/EnUs 脱敏报告） | 49 项矩阵：32 PASS / 2 NOT VERIFIED (`E03-07`, `E05-01`) / 11 NOT RUN / 4 N/A | **`UNVERIFIED_ON_CURRENT_HEAD`** | 阶段 3 按 16 类真机矩阵重新实测 |
| Python IPv6 脱敏测试 (`13/13`) | `3d68eac6`（AUDIT-R6） | **独立验证机**（Python 3） | `r6_ipv6_e2e_unittest_output.txt`（仅验证 R6，不代表 R7 通过） | R6 已记录；R7 门禁冻结 | **`GATE_FROZEN`** | 独立完成 TASK-0003-AUDIT-R7 审查与实测 |
