# TASK-0001 阶段 B｜项目结构方案（正式基线·已纳入负责人批准决策）

- **项目名称**：WinDevice-Inspector
- **任务编号**：TASK-0001（阶段 B 规划基线）
- **状态**：**待 ChatGPT 独立审查（阶段 B 尚未获得编码执行授权；未创建任何 `.sln`/`.csproj`/C# 文件）**
- **依据基准**：`docs/完整设备诊断与报告导出需求.md`、`docs/TECHNICAL_ARCHITECTURE.md`、R17 最终冻结方案（`delivery/TASK-0001-R17 @ 2d780f3a6a57c4160ed51e6b963a5b09ee135cce`）及已通过审计的 `R17-DOC-FIX`
- **已生效的负责人架构批准（不再作为待决项）**：
  1. **`C-02` 已批准**：独立建立 **`WinDeviceInspector.Persistence`** 项目（`src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj`）。
  2. **`.sln` 位置已批准**：解决方案文件置于仓库根目录 **`WinDeviceInspector.sln`**。
  3. **已确认既有决策**：`C-01 = A`（完整 Schema v1）、`C-03 = A`（PowerShell 7 与 Windows PowerShell 5.1 双版本支持并实测）、`D-05`（中文管理文档 + 英文代码/API/JSON 字段）、`D-07 = A`（原始 JSON 导出前强制敏感度警告，取消不弹窗不写文件，原始证据绝不静默脱敏）。

---

## 1. 完整产品需求核对与分阶段落位总表（Phase 1–4）

对照 `docs/完整设备诊断与报告导出需求.md`、`docs/TECHNICAL_ARCHITECTURE.md` 与 R17 方案，将全部 11 大产品能力域与分阶段实现边界锁定如下，**严禁将 Phase 2–4 功能提前塞入 Phase 1 首个垂直切片**：

| 能力域 | 完整产品需求要点 | Phase 1（阶段 B 首版最小垂直切片） | Phase 2–4（后续阶段演进，Phase 1 仅在 Schema v1 预留扩展槽位） |
| :--- | :--- | :--- | :--- |
| **1. 完整设备枚举** | 全量 PnP 设备清单、四桶分类防重、`PresenceUnknown` 与 `BusReportedHardware` 防虚拟机误判 | **必须实现**：全量 PnP 只读枚举 + `DeviceCatalog` 四桶分类与防误判模型 | Phase 2 扩展外设拓扑层级与设备属性深挖 |
| **2. 硬件信息** | OS、整机厂商/型号、CPU、主板/BIOS、内存、GPU、物理磁盘与逻辑卷、网络适配器 | **必须实现**：8 类核心只读硬件与系统基础信息采集，单类失败不丢弃其余类别 | Phase 2 补充存储 SMART/NVMe 健康细项与主板细粒度资产 |
| **3. 驱动信息** | 已签名驱动版本、日期、签名者、INF、Provider、设备 ProblemCode | **必须实现**：关联 PnP 设备的只读驱动版本/日期/签名者/问题码采集 | Phase 2 补充驱动冲突与历史变更比对 |
| **4. 接口与总线** | PCI/PCIe、USB 控制器与端口、显示输出、存储总线、无线/蓝牙总线 | **仅契约预留 + 基础 PnP 总线字段**（`BusReportedHardware` / 枚举器前缀） | **Phase 2 实现**：独立 `InterfaceAndBusCollector` 深度枚举 |
| **5. 传感器** | 温度、风扇、电压、热区（仅限安全只读途径，禁止内核驱动注入） | **仅契约预留**（绝不在 Phase 1 引入传感器采集器或第三方驱动） | **Phase 2–3 实现**：受控只读 WMI/CIM 热区采集 + `Diagnostics` 离群校验 |
| **6. 系统事件** | Windows 事件日志、WHEA、Kernel-Power、驱动崩溃时间线 | **仅契约预留**（Phase 1 不创建 `Diagnostics` 项目，不采事件日志） | **Phase 3 实现**：`ReliabilityEventCollector` + `WinDeviceInspector.Diagnostics` |
| **7. 电源信息（可行范围内）** | 电池状态（台式机标 `Unsupported`/`Unavailable`）、电源计划、最近启动时间、AC/DC 状态 | **可行只读摘要**：OS 最近启动时间 + 基础电源/电池存在性只读查询（无电池台式机明确标 `Unsupported` 而非报错） | Phase 2 补充详细电池损耗/唤醒源只读报告 |
| **8. 诊断状态模型** | 7×7×5 正交三轴、`StatusNormalizer`(245→51)、`oplus()`、`ChildFailureSummary`、双秩与约束 A–E、`PureCtx(v)`/`P1..P24` | **必须 100% 完整冻结实现**：全部核心状态代数与校验规则完整落地于 `Core` 与 `Core.Tests` | 后续阶段全部复用同一冻结状态机，零破坏变更 |
| **9. 采集完整性** | 统计各类别/各设备成功、部分成功、跳过、权限不足、不支持、不可用、失败计数与覆盖率 | **必须实现**：`CollectionCompleteness` 模型与界面完整性摘要展示 | Phase 4 映射至 XLSX 完整性汇总表与 HTML 总览 |
| **10. 本地历史** | `%LOCALAPPDATA%` 本地优先历史记录、原子读写、损坏容错、查看历史不触发新扫描 | **必须实现**：独立 `WinDeviceInspector.Persistence` 落地原子 JSON 历史存取与损坏隔离 | Phase 3–4 支持历史两次扫描差异对比 |
| **11. 隐私保护与导出** | 零遥测/零自动上传/零在线 AI；扫描前显式确认；导出前敏感度警告；原始证据零静默脱敏；零静默提权 | **必须实现**：`app.manifest` `asInvoker`、扫描确认门禁、原始 JSON 导出敏感度警告门禁（`D-07=A`） | Phase 4 落地 `WinDeviceInspector.Reporting`（四件套 ZIP、11 表 XLSX、HTML、AI 说明、分享前真实预览与逐字段可选脱敏副本） |

---

## 2. 仓库根目录与 Phase 1 工程目录拓扑（已固化根目录 `.sln` 与独立 `Persistence`）

```text
WinDevice-Inspector/
├── WinDeviceInspector.sln                                    # [已批准] 位于仓库根目录，仅纳管 Phase 1 共 6 个项目
├── Directory.Build.props                                     # 统一 .NET 10、Nullable=enable、ImplicitUsings
├── .editorconfig                                             # 统一 UTF-8 无 BOM（C#/JSON）、代码风格
├── src/
│   ├── WinDeviceInspector.Core/                              # [net10.0] 纯领域模型、冻结状态代数、Schema v1、门禁与核心接口
│   │   ├── WinDeviceInspector.Core.csproj
│   │   ├── Contracts/
│   │   │   ├── Status/                                       # CollectionStatus(7), DiagnosticFinding(7), DataValidityStatus(5), ChildFailureSummary
│   │   │   ├── Devices/                                      # DeviceCatalog(四桶), DeviceRecord, PresenceUnknown, BusReportedHardware
│   │   │   ├── Schema/                                       # ScanSnapshotV1, CategoryResultV1, CollectionCompleteness, Hardware/Driver/Power DTOs
│   │   │   └── Gates/                                        # ScanScopeDisclosure, ExportSensitivityNotice
│   │   ├── Normalization/                                    # StatusNormalizer(245->51, 双入口5字段幂等), OplusAlgebra(49格), PureCtxClassifier(23谓词/P1..P24), ChildFailureValidator(约束A-E)
│   │   ├── Interfaces/                                       # IPowerShellRunner, ICategoryCollector, ICollectionOrchestrator, IScanConfirmationGate, IExportConfirmationGate, IScanHistoryStore, IRawEvidenceExporter
│   │   └── Serialization/                                    # SchemaV1JsonSerializerOptions (camelCase, 枚举契约, UTF-8 中文往返)
│   ├── WinDeviceInspector.Collectors/                        # [net10.0-windows] 受控只读 PowerShell 子进程采集层
│   │   ├── WinDeviceInspector.Collectors.csproj
│   │   ├── PowerShell/                                       # ProcessPowerShellRunner (pwsh.exe / powershell.exe, UTF-8 无 BOM, 超时取消杀进程树)
│   │   ├── Scripts/                                          # 纯只读采集脚本（含红线静态校验）
│   │   ├── Categories/                                       # OS/System/Hardware/PnpCatalog/Driver/Network/PowerSummary 采集器
│   │   └── Orchestration/                                    # CollectionOrchestrator（强制经由 IScanConfirmationGate，单类失败隔离）
│   ├── WinDeviceInspector.Persistence/                       # [net10.0] [已批准独立项目] 本地历史与原始 JSON 导出
│   │   ├── WinDeviceInspector.Persistence.csproj
│   │   ├── History/                                          # LocalAppDataScanHistoryStore（原子临时文件替换写入、损坏文件隔离跳过）
│   │   └── Export/                                           # RawJsonEvidenceExporter（经由 IExportConfirmationGate，D-07=A 零静默脱敏）
│   └── WinDeviceInspector.App/                               # [net10.0-windows / UseWPF=true] WPF 桌面端组合根
│       ├── WinDeviceInspector.App.csproj
│       ├── app.manifest                                      # 强制 requestedExecutionLevel="asInvoker"（零静默提权）
│       ├── App.xaml / App.xaml.cs                            # 组合根 DI 装配（启动零扫描）
│       ├── ViewModels/                                       # MainViewModel, ScanConfirmViewModel, HistoryViewModel, ExportConfirmViewModel
│       └── Views/                                            # MainWindow, ScanConfirmationDialog, ExportSensitivityDialog
└── tests/
    ├── WinDeviceInspector.Core.Tests/                        # [net10.0 / xUnit] 纯合成数据单测（Core + Persistence 临时目录测试）
    │   └── WinDeviceInspector.Core.Tests.csproj
    └── WinDeviceInspector.Collectors.Tests/                  # [net10.0-windows / xUnit] Runner 离线桩测试 + PS 7/5.1 真机集成测试
        └── WinDeviceInspector.Collectors.Tests.csproj
```

---

## 3. 各项目职责边界与依赖方向（与 `TASK-0001_阶段B_项目依赖图.mmd` 100% 一致）

1. **`WinDeviceInspector.Core`（`net10.0`）**
   - **职责**：纯领域模型、R13–R17 冻结状态机与校验器、Schema v1 序列化契约、扫描确认与导出确认门禁抽象、全部核心接口。
   - **依赖**：仅 BCL 与 `System.Text.Json`，**零 WPF、零 Win32、零文件系统 I/O、零对其他内部项目的引用**。
2. **`WinDeviceInspector.Collectors`（`net10.0-windows`）**
   - **职责**：受控只读 PowerShell 7（`pwsh.exe`）与 Windows PowerShell 5.1（`powershell.exe`）子进程调度、UTF-8 无 BOM 标准输出编码统一、超时与 `CancellationToken` 进程树终止、单对象与数组 JSON 归一化、8 类首版只读采集器与单类失败隔离编排。
   - **依赖**：仅引用 `WinDeviceInspector.Core`。
3. **`WinDeviceInspector.Persistence`（`net10.0`，负责人已批准独立项目）**
   - **职责**：`%LOCALAPPDATA%\WinDeviceInspector\History\` 扫描历史索引与快照的原子写入/读取、损坏 JSON 容错隔离、原始证据 JSON 导出（先过导出敏感度确认门禁，用户取消不弹保存框不写文件，原始证据零静默脱敏）。
   - **依赖**：仅引用 `WinDeviceInspector.Core`；**严禁引用 `Collectors` 或 `App`**，从编译期保证读取历史与导出数据绝无可能触发系统扫描。
4. **`WinDeviceInspector.App`（`net10.0-windows`，WPF）**
   - **职责**：应用组合根、空状态首页、扫描前显式确认弹窗（披露范围/目的/敏感度/权限）、进度展示与取消按钮、结果与采集完整性展示、历史列表浏览、原始 JSON 导出前敏感度提示与 `SaveFileDialog`。
   - **依赖**：引用 `Core`、`Collectors`、`Persistence`（仅在组合根装配）。
5. **测试项目**：
   - `WinDeviceInspector.Core.Tests`：引用 `Core`、`Persistence`（覆盖全部 R13–R17 状态代数、Schema v1 中文 UTF-8 往返、门禁契约与临时目录持久化容错）。
   - `WinDeviceInspector.Collectors.Tests`：引用 `Core`、`Collectors`（覆盖 `IPowerShellRunner` 9 类离线桩场景、只读红线静态校验、Windows 11 真机 PS 7 & PS 5.1 双版本测试）。
6. **后续阶段拆分触发条件（Phase 1 暂不创建）**：
   - `WinDeviceInspector.Diagnostics`：Phase 3 引入事件日志关联与传感器离群分析时创建（仅依赖 `Core`，严禁依赖 `Collectors`）。
   - `WinDeviceInspector.Reporting`：Phase 4 引入四件套报告包（11 表 XLSX、HTML、AI 说明、ZIP 与可选脱敏副本）时创建（仅依赖 `Core` 与可选 `Diagnostics`，严禁依赖 `App`/`Collectors`）。

---

## 4. R17 冻结核心算法与状态模型（绝对不可变规范）

阶段 B 编码实现必须 **100% 逐项保真** 阶段 A（R13–R17）已通过独立审计的全部数学与状态模型，**严禁擅自简化、改写或弱化**：

1. **三组正交枚举**：
   - `CollectionStatus`（7 态）：`Succeeded`、`Partial`、`Skipped`、`PermissionDenied`、`Unsupported`、`Unavailable`、`Failed`。
   - `DiagnosticFinding`（7 态）：`Normal`、`Info`、`Warning`、`Error`、`Critical`、`Unknown`、`NotApplicable`（基础诊断秩 `BaseRank` 严格沿用 R16/R17 冻结映射）。
   - `DataValidityStatus`（5 级严格全序 `VAL_RANK`）：`Valid = 0 < Unverified = 1 < Stale = 2 < Suspect = 3 < OutOfRange = 4`。
   - 有效性下限诊断秩映射：`ValidityFloorRank(0) = 0 [Normal]`、`ValidityFloorRank(1) = 1 [Unknown]`、`ValidityFloorRank(2 | 3 | 4) = 5 [Warning]`。
2. **`oplus()` 全序语义（R17-01）**：
   - `NON_SUCCESS_RANK` 严格锁定：`Failed = 5 > PermissionDenied = 4 > Unavailable = 3 > Unsupported = 2 > Skipped = 1`。
   - 不同非成功状态合成返回 `NON_SUCCESS_RANK` 较大者；单元测试必须包含**独立硬编码的 49 格真值表**（严禁由被测函数动态生成）、全部 20 组非成功有序混合对以及 343 组三元组代数性质（结合律/交换律/幂等律/单位元）断言。
3. **`ChildFailureSummary` 四方交叉一致性（R17-02，约束 A–E）**：
   - 记录 6 种叶子计数 + `MaxDiagnosticRank` + `MaxDataValidityRank`，对象级聚合与 JSON 反序列化共用同一校验函数，强制执行全部 5 条硬约束（保留原有 10 条递归规则不放宽）：
     - **约束 A**：`MaxDiagnosticRank >= MinReqDiagRank(s)`（含 `SkippedCount > 0 => >= 1`）。
     - **约束 B**：`MaxDataValidityRank >= MinReqValidityRank(s)`（任一非成功叶子计数 > 0 => `>= 1`）。
     - **约束 C**：`MaxDiagnosticRank >= ValidityFloorRank(MaxDataValidityRank)`。
     - **约束 D**：若 `MaxDiagnosticRank == 0`，则必同时满足 `NonSuccessCount == 0` 且 `MaxDataValidityRank == 0`。
     - **约束 E**：`Outer.CollectionStatus == RecomputeCollectionStatusFromCounts(s)` 且 `BaseRank(Outer.DiagnosticFinding) >= MaxDiagnosticRank` 且 `VAL_RANK(Outer.DataValidityStatus) >= MaxDataValidityRank`。
   - 单元测试必须包含 R16 原始 `Skipped` 伪造负向 JSON 反例以及 L2–L4 多层递归归约与扁平一致性断言。
4. **`StatusNormalizer` 与 R16 两层非循环分类**：
   - 覆盖全 245 域（51 Allowed / 194 Rejected）规范化，支持双入口 5 字段结果对象幂等、保留 `OriginalDataValidityStatus`、去重 `Warnings`。
   - 保留 R16 Layer 1 `PureCtx(v)`（23 项谓词）与 Layer 2 `P1..P24`（24 分类无重叠、无空洞、无空类）非循环分类测试。
