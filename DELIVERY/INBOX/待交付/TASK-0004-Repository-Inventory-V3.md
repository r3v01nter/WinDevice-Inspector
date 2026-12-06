# TASK-0004 仓库真实现状与事实复核 V3（`TASK-0004-Repository-Inventory-V3.md`）

- **版本**：V3（新增版本；V1、V2 原始交付文件全部保留不覆盖）
- **生成日期**：`2026-12-06`
- **依据分支与基线 HEAD**：`delivery/TASK-0003-StageE-Expanded` @ `521249b6670f3d3732ef5d2d831f4f3453ed753a`（父提交 `878181543d3b9b2c8021da1e0fa2a12190fccdcf`；`main` @ `215e85896ccac224d264d2bc555221dec0a2a104` 未触碰）
- **授权状态**：阶段 0 只读核验与文档补正；**未授予任何源码编码、测试执行、构建、发布或真机探针授权**。
- **事实来源标注规范**：本文件对每项事实严格区分：`[V2审计已实证]`（ChatGPT 直接读取当前 HEAD `521249b` 确认）、`[本地构建基线实提]`（从本沙盒存档的 Stage D-R1/Stage E/AUDIT-R1 源码实提，已知 `src/` 与 `tests/` 自 `c0ece264` 以来零变更）、`[历史提交记录]`（旧提交在独立验证机的历史回执，不转移至当前 HEAD）、`[未找到]`、`[当前无法验证]`。

## 一、Git 基线与提交状态复核

| 核验项 | 事实值 | 来源标注 |
| :--- | :--- | :--- |
| 目标分支 | `delivery/TASK-0003-StageE-Expanded` | `[V2审计已实证]` |
| 本任务发布基线 HEAD | `521249b6670f3d3732ef5d2d831f4f3453ed753a` | `[V2审计已实证]` |
| 直接父提交 (`HEAD^`) | `878181543d3b9b2c8021da1e0fa2a12190fccdcf` | `[V2审计已实证]` |
| 祖父提交 (`HEAD^^`) | `43fa67ffa433b473c8062bd976e5135dd98ee0b5`（含 5 份 V1 原件） | `[V2审计已实证]` |
| 远端 `origin/main` | `215e85896ccac224d264d2bc555221dec0a2a104`（未触碰） | `[V2审计已实证]` |
| V2 提交变更范围 | 仅新增 6 份 V2 `.md`（276 行新增，0 删除；V1 原件完好；`src/`/`tests/` 零改动） | `[V2审计已实证]` |
| 提交前动态检查要求 | Antigravity 推送 V3 前必须先执行 `git rev-parse HEAD` 确认实际最新 HEAD，不得假定仍停留在 `521249b` | 流程约束 |

## 二、核心纠偏：UAC 启动自提权与拒绝降级现状（修正 V2 误判）

V2 曾误写“缺启动自提权 + UAC 拒绝降级闭环”，经对照 `521249b` 实际源码与本地 `MainViewModel.cs` / `MainWindow.xaml.cs` / `ScanEngine.cs` 逐行核验，**真实状态如下**：

1. **已存在的真实代码实现（`[V2审计已实证]` + `[本地构建基线实提]`）**：
   - `src/WinDeviceInspector.App/app.manifest`：当前为 `asInvoker`（支持拒绝 UAC 后不终止进程）。
   - `src/WinDeviceInspector.App/Startup/ElevationBootstrapper.cs`：定义 `ElevationStatus.UserDeclinedUac` 与 `ErrorCancelled = 1223`，使用 `ProcessStartInfo(UseShellExecute = true, Verb = "runas")` 发起自提权，捕获 `Win32Exception` 且 `NativeErrorCode == 1223` 返回 `UserDeclinedUac`。
   - `src/WinDeviceInspector.App/App.xaml.cs`：`OnStartup` 在提权子进程启动成功时退出原进程，否则继续构造主窗口。
   - `src/WinDeviceInspector.App/Views/MainWindow.xaml.cs`：将 `ElevationAttemptResult` 传入 `MainViewModel`，并已实现 `ConfirmScanAsync(ScanMode, ExecutionPrivilegeLevel, CancellationToken)` 扫描前只读确认弹窗。
   - `src/WinDeviceInspector.App/ViewModels/MainViewModel.cs`（L42, L54, L87–97）：实际持有 `_elevationResult`，并通过 `ElevationBanner` 属性向 WPF 界面展示 `AlreadyElevated` / `UserDeclinedUac`（`"StandardUser (UAC Declined - Degraded Mode)"`） / `LaunchFailed` 横幅。
2. **已实证的真实代码缺口（`[本地构建基线实提]`）**：
   - 核查 `ScanEngine.cs`（L36, L69, L159, L185, L219, L241）与 `ScanSnapshotModels.cs`（`DiagnosticScanSnapshot`）：`ScanEngine` 仅接收 `ExecutionPrivilegeLevel privilege`（`Administrator` / `StandardUser`），**未接收 `ElevationAttemptResult`**；`DiagnosticScanSnapshot` 亦无 `ElevationStatus` 或 `UacDeclined` 字段。
   - **结论**：UAC 拒绝降级信息目前仅止步于 WPF UI `ElevationBanner`，**尚未传递进入 `DiagnosticScanSnapshot` 与最终 TXT 报告**。
3. **四维状态严格分开标注**：
   - **代码实现**：基础闭环已有（缺快照与 TXT 报告传递链）；
   - **自动化测试**：`NONE`（仓库未发现专门 UAC 启动/拒绝测试）；
   - **当前 HEAD 构建**：`UNVERIFIED`；
   - **Windows 11 真机验证**：`UNVERIFIED`（管理员通过、普通用户拒绝 UAC、标准账户无提权凭据三场景待授权后实测）。

## 三、权威文档核验状态清单

| 仓库路径 | 本沙盒实时读取状态 | 真实事实依据 |
| :--- | :--- | :--- |
| `docs/完整设备诊断与报告导出需求.md` | `[当前无法验证]`（沙盒访问 GitHub 策略拒绝 `PERMISSION_DENIED` / `POLICY_DECISION_DENY`） | 第 5.3 节 15 章官方顺序、第 5.4 节 13 个对象前缀、第 6 节 8 态语义已由任务书 V2/V3 权威锚定；正文细粒度子条款待阶段 1 前由本地读取复核 |
| `docs/任务中心/{README,当前任务,任务索引,审查索引,任务创建与推进规范}.md`、`docs/TECHNICAL_ARCHITECTURE.md`、`AI_AGENT_GUIDE.md` | `[当前无法验证]`（同上，严禁编造原文） | Antigravity 在 `8781815` 已核对 `git ls-tree` 存在性；本轮零改动任务中心 |
| `TASK-0004` V1/V2/V3 任务书、Stage C-R4 存档、Stage D-R1/E 源码与测试、TASK-0003-AUDIT-R7 V6–V11 | `[本地构建基线实提]`（完整读取） | 全部类名、DTO 属性、采集器方法、测试方法名均逐行实提 |

## 四、项目拓扑、现有资产与代码/测试清单

- **Solution**：根目录 `WinDeviceInspector.sln`，**6 源码项目 + 3 xUnit 测试项目**（`Persistence` 独立且零引用 `Collectors`/`Engine`）。
- **已验证复用组件（不得误列为从零开发）**：
  - `WinDeviceInspector.Engine/ScanEngine.cs`：全面/专项扫描、进度回调、`CancellationToken`、单模块超时后台线程诚实隔离、异常隔离。
  - `WinDeviceInspector.Persistence/PortableReportStore.cs`：便携根目录解析、防覆盖冲突重命名、异常降级路径、取消写清理临时文件。
  - `WinDeviceInspector.Collectors/`：7 个已实现采集器（`BasicSystemAndHardwareCollector`、`GpuInfoCollector`、`PnpDevicesAndDriversCollector`、`UsbTopologyCollector`、`DisplayInfoCollector`、`AudioDevicesAndEndpointsCollector`、`PowerAndBatteryCollector`）+ 4 个 Win32/COM 客户端（`NativeCfgMgr32Client`、`NativeDisplayClient`、`NativeCoreAudioClient`、`NativePowerClient`）+ 1 个多行线程隔离 `WindowsCimSystemQueryClient`。
  - `WinDeviceInspector.Reporting.Txt/BilingualTxtReportGenerator.cs`：UTF-8 BOM + CRLF 14 章单语渲染（需重构升级为 15 章并列双语 + 统一对象编号）。
  - `WinDeviceInspector.App/`：`ElevationBootstrapper`、`MainWindow`（含 `ConfirmScanAsync`）、`MainViewModel`（含 `ElevationBanner` 与模块复选）。
- **未实现空白模块（明确标注 `NONE`）**：`Storage`（Ch08）、`Network`（Ch10）、`WindowsSystem`（Ch11）、`Security`（Ch13）、`Events`（Ch14）、独立 `Drivers` 章节模型（Ch07）、C# 侧隐私脱敏隔离接口与本地扫描历史。

## 五、历史构建/测试/真机证据审计索引（绝不转移至当前 HEAD）

> **机器角色区分**：用户日常开发主机未安装 .NET SDK（无需为文档任务安装）；以下历史证据均出自**独立验证机 `DESKTOP-H8FIMHM`** 的历史提交，在当前 HEAD `521249b` 上**一律标注 `UNVERIFIED`**。

| 证据项 | 历史提交 SHA | 执行机器与环境 | 证据位置 | 当前 HEAD `521249b` 状态 |
| :--- | :--- | :--- | :--- | :--- |
| Release 构建 (`0` Warn/Err) | `27bc873f` / `c0ece264` | 独立验证机 Win11 `10.0.26300` / .NET SDK `10.0.404` | `stageE_delivery_docs/TASK-0003_StageE_按标执行记录与最终回执.md` | `UNVERIFIED` |
| xUnit 自动化测试 (`39/39`) | `27bc873f` / `c0ece264` | 独立验证机（同上） | 同上（Core 3 + ReportingAndPersistence 11 + Collectors 25） | `UNVERIFIED` |
| 单文件便携 EXE (`65,099,727` B) | `27bc873f` | 独立验证机（同上） | SHA-256 `d7b22c22...`（未入 Git） | `UNVERIFIED` |
| Stage E 真机扫描与 49 项矩阵 | `ae40bbbf` / `22ebb519` | 独立验证机（同上） | `stageE_delivery_docs/live_evidence_sanitized/`（32 PASS / 2 NOT VERIFIED） | `UNVERIFIED` |
| TASK-0003 Python IPv6 脱敏 | `3d68eac6` (R6) / V6–V11 | 独立验证机（Python 3） | `r6_ipv6_e2e_unittest_output.txt`（仅 R6；R7 V11 门禁未通过） | `GATE_FROZEN` |
