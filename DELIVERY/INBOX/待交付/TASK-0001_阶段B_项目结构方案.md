# TASK-0001 阶段 B｜项目结构方案（R2 修订版·严格对齐 R16/R17 与技术架构原文）

- **项目名称**：WinDevice-Inspector
- **任务编号**：TASK-0001（阶段 B 规划基线 R2）
- **状态**：**待 ChatGPT 独立复审（阶段 B 尚未获得编码执行授权；本轮未创建任何 `.sln`/`.csproj`/C# 文件）**
- **唯一权威依据**：
  - `docs/TECHNICAL_ARCHITECTURE.md`（`main`）
  - `docs/完整设备诊断与报告导出需求.md`（`main`）
  - `TASK-0001_阶段A_R16_项目结构方案.md`（`delivery/TASK-0001-R17` 分支，完整八桶分类与三层来源算法）
  - `TASK-0001_阶段A_R17_状态模型校验脚本.py` 及已通过独立审计的 `R17-DOC-FIX`
- **已生效的负责人架构批准（绝不退回待审批状态）**：
  1. **`C-02` 已批准**：独立建立 **`WinDeviceInspector.Persistence`** 项目（`src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj`）。
  2. **`.sln` 位置已批准**：解决方案文件置于仓库根目录 **`WinDeviceInspector.sln`**。
  3. **既有已确认决策**：`C-01 = A`（完整 Schema v1）、`C-03 = A`（PowerShell 7 与 Windows PowerShell 5.1 双版本支持并实测）、`D-05`（中文管理文档 + 英文代码/API/JSON 字段）、`D-07 = A`（原始 JSON 导出前强制敏感度警告，取消不弹窗不写文件，原始证据绝不静默脱敏）。

---

## 1. R17 冻结枚举、秩表与核心状态模型（恢复 `B-01`，绝对不可变）

严格恢复 `docs/TECHNICAL_ARCHITECTURE.md` 与 R17 校验脚本冻结的 7×7×5 正交三轴枚举、秩表与约束，**严禁改名或改动语义**：

### 1.1 三组冻结正交枚举与秩映射

1. **轴一：`CollectionStatus`（采集执行状态，7 态）**
   - 枚举值：**`Success`** | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
   - `NON_SUCCESS_RANK` 严格全序（用于 `oplus()` 与 `ChildFailureSummary` 状态折叠）：
     `Failed = 5` > `PermissionDenied = 4` > `Unavailable = 3` > `Unsupported = 2` > `Skipped = 1`
2. **轴二：`DiagnosticFinding`（诊断结论，7 态）与基础诊断秩 `DIAG_RANK`（`BaseRank`）**
   - `Normal = 0`
   - `Unknown = 1`
   - `Unsupported = 2`
   - `Unavailable = 3`
   - `CollectionFailed = 4`
   - `Warning = 5`
   - `Abnormal = 6`
3. **轴三：`DataValidityStatus`（数据有效性，5 级严格全序 `VAL_RANK`）与 `ValidityFloorRank`**
   - `Valid = 0` → `ValidityFloorRank(0) = 0`（`Normal`）
   - `Unverified = 1` → `ValidityFloorRank(1) = 1`（`Unknown`）
   - `Stale = 2` → `ValidityFloorRank(2) = 5`（`Warning`）
   - `Suspect = 3` → `ValidityFloorRank(3) = 5`（`Warning`）
   - `OutOfRange = 4` → `ValidityFloorRank(4) = 5`（`Warning`）

### 1.2 冻结核心代数与四方一致性约束（R13–R17 100% 保真）
- **`oplus()` 全序语义（R17-01）**：`Success` 与任意非 `Success` 合成返回 `Partial`；不同非成功状态合成返回 `NON_SUCCESS_RANK` 较大者。单测必须包含**独立硬编码的 49 格真值表**（严禁由被测函数动态生成）、全部 20 组非成功有序混合对及 343 组三元组代数性质断言。
- **`StatusNormalizer`（R13/R14-01）**：覆盖全部 245 组三元组（51 个合法三元组 Allowed / 194 个拒绝三元组 Rejected），双入口 5 字段结果对象幂等、保留 `OriginalDataValidityStatus`、去重 `Warnings`。
- **`ChildFailureSummary` 四方交叉一致性（R17-02，约束 A–E）**：记录 6 种叶子计数（`successCount`、`failedCount`、`permissionDeniedCount`、`unavailableCount`、`unsupportedCount`、`skippedCount`）+ `maxDiagnosticRank` + `maxDataValidityRank`，对象级聚合与 JSON 反序列化共用同一校验函数（保留既有 10 条递归规则不放宽）：
  - **约束 A**：`maxDiagnosticRank >= MinReqDiagRank(s)`（含 `skippedCount > 0 => >= 1 [Unknown]`，`unsupportedCount > 0 => >= 2`，`permissionDeniedCount/unavailableCount > 0 => >= 3`，`failedCount > 0 => >= 4`）。
  - **约束 B**：`maxDataValidityRank >= MinReqValidityRank(s)`（任一非成功叶子计数 > 0 => `>= 1 [Unverified]`）。
  - **约束 C**：`maxDiagnosticRank >= ValidityFloorRank(maxDataValidityRank)`。
  - **约束 D**：若 `maxDiagnosticRank == 0`，则必同时满足 `nonSuccessCount == 0` 且 `maxDataValidityRank == 0`。
  - **约束 E**：`outer.CollectionStatus == RecomputeCollectionStatusFromCounts(s)` 且 `DIAG_RANK[outer.DiagnosticFinding] >= maxDiagnosticRank` 且 `VAL_RANK[outer.DataValidityStatus] >= maxDataValidityRank`。
- **R16 两层非循环分类**：完整保留 Layer 1 `PureCtx(v)`（23 项谓词）与 Layer 2 `P1..P24`（24 分类无重叠、无空洞、无空类）非循环分类测试。

---

## 2. PnP 设备三层来源分类与八桶在位分类（恢复 `B-02`）

严格恢复 `docs/TECHNICAL_ARCHITECTURE.md` 与 `TASK-0001_阶段A_R16_项目结构方案.md` 中的**三层 `DeviceOriginClassifier`** 与**八桶 `DevicePresenceBucket`**，以规范化大写 `InstancePath`（`PNPDeviceID`）作为全局唯一去重键：

### 2.1 三层来源证据分级（`DeviceOriginClassifier`）
1. **第一层：强虚拟/软件确认证据**（高优先级排除虚拟网卡、虚拟显示、软件打印、`ROOT\*`/`SWD\*` 等软件/虚拟/逻辑设备 → `ConfirmedVirtualOrSoftware`）。
2. **第二层：独立物理实体锚点**（仅当具备可核验的独立物理实体锚点时，才允许判定为 `ConfirmedPhysical`，严防虚拟机 PCI/显示/磁盘被误判为物理设备）。
3. **第三层：总线/类别启发式证据**（仅命中硬件总线/类别特征上报但缺乏独立物理实体锚点时，产出 **`BusReportedHardware`**）。
   - **强制防误判约束**：`BusReportedHardware` **只能表示按硬件总线特征上报，绝不能升级或冒充 `ConfirmedPhysical`**；当不同字段证据冲突或零有效信号时，保守降级为 **`OriginUnknown`** 并附结构化诊断警告，严禁猜测。

### 2.2 八桶 `DevicePresenceBucket` 完整定义（互不重叠）

| 序号 | 分类桶（`DevicePresenceBucket`） | 判定条件（在位状态 × 来源分级） | 是否计入当前在位主数 | 说明与防误报边界 |
| :---: | :--- | :--- | :---: | :--- |
| 1 | **`PresenceUnknown`** | `isPresent == null` | **否**（仅计入 `totalEnumeratedDevices`） | 系统未提供可靠在位状态；不混入当前在位或非在位桶 |
| 2 | **`PresentPhysical`** | `isPresent == true` 且 `ConfirmedPhysical` | **是** | 具备独立物理实体锚点的当前在位物理设备 |
| 3 | **`PresentBusReportedHardware`** | `isPresent == true` 且 `BusReportedHardware` | **是（单列子计数）** | 仅具总线/类别特征上报，绝不与 `PresentPhysical` 混计 |
| 4 | **`PresentVirtualOrLogical`** | `isPresent == true` 且 `ConfirmedVirtualOrSoftware` | **是（单列子计数）** | 确认在位的虚拟/软件/逻辑设备 |
| 5 | **`PresentUnclassified`** | `isPresent == true` 且 `OriginUnknown` | **是（单列子计数）** | 当前在位但来源证据不足或存在信号冲突，附诊断警告 |
| 6 | **`HistoricalDisconnected`** | `isPresent == false` 且具历史曾连接/断开特征（如 `Code 45`） | **否** | 历史离线设备，绝不因 `Code 45` 误报当前设备 `Abnormal` |
| 7 | **`HiddenOrNonPresent`** | `isPresent == false` 且属系统隐藏非在位设备 | **否** | 单独归入隐藏/历史视图，不与当前故障混报 |
| 8 | **`UnclassifiedNonPresent`** | `isPresent == false` 且无法可靠区分隐藏或历史 | **否** | 保守落位，不强行归入 `HistoricalDisconnected` 或 `HiddenOrNonPresent` |

---

## 3. Schema v1 冻结顶层契约（恢复 `B-03`）

严格以 `docs/TECHNICAL_ARCHITECTURE.md` 原 Schema v1 冻结定义为唯一基准：**`schemaVersion` 锁定为 `"1.0"`**（绝不擅自扩展为三位版本号），**完整保留全部 18 个顶层字段原名与契约语义**，禁止用新字段名替换或遗漏旧字段：

| 序号 | 顶层字段名 | Phase 1 状态 | 契约说明 |
| :---: | :--- | :---: | :--- |
| 1 | `schemaVersion` | **必填（固定 `"1.0"`）** | 主次版本号，遵循既有演进规则（次版本增量仅追加可选字段，不破坏旧字段） |
| 2 | `scanId` | **必填** | 单次扫描唯一 GUID |
| 3 | `collectedAtUtc` | **必填** | ISO-8601 UTC 采集时间 |
| 4 | `timeZoneId` | **必填** | 本机时区标识 |
| 5 | `computerName` | **必填（可空）** | 不可用时置 `null` 并通过状态字段标注 `Unavailable`，绝不伪造 |
| 6 | `applicationVersion` | **必填** | 应用版本号 |
| 7 | `collectorVersion` | **必填** | 采集器版本号 |
| 8 | `runtimeEnvironment` | **必填** | 实际执行的 PowerShell Edition/Version 与 `isAdministrator` 权限级别 |
| 9 | `categories[]` | **必填（6 项 Phase 1 类别）** | 逐类摘要：含 `id`、`name`、`collectionStatus`、`diagnosticFinding`、`dataValidityStatus`、`childFailureSummary`、`source`、`collectedAtUtc`、`durationMs`、`queryParameters`、`warnings`、`data` |
| 10 | `devices[]` | **必填** | 全量 PnP 设备清单（每项含 `presenceBucket` 八桶值与三层来源判定结果） |
| 11 | `drivers[]` | **必填** | 签名驱动表（与 `devices[].driverRefId` 关联） |
| 12 | `interfacesAndBuses[]` | **Phase 1 置空数组 `[]`** | Phase 2 启用；Phase 1 在 `collectionGaps[]` 显式记为 `Skipped` + `Unknown` |
| 13 | `sensors[]` | **Phase 1 置空数组 `[]`** | Phase 2–3 启用；Phase 1 在 `collectionGaps[]` 显式记为 `Skipped` + `Unknown` |
| 14 | `storageHealth[]` | **Phase 1 置空数组 `[]`** | Phase 2 启用；Phase 1 在 `collectionGaps[]` 显式记为 `Skipped` + `Unknown` |
| 15 | `systemEvents[]` | **Phase 1 置空数组 `[]`** | Phase 3 启用；Phase 1 在 `collectionGaps[]` 显式记为 `Skipped` + `Unknown` |
| 16 | `collectionGaps[]` | **必填** | 汇总全部 `Failed`/`PermissionDenied`/`Unsupported`/`Unavailable`/`Skipped` 缺口与原因 |
| 17 | `rawEvidenceRefs[]` | **必填** | 复杂原始字段与大块诊断文本的稳定 ID 引用索引 |
| 18 | `completeness` | **必填** | 采集完整性统计对象（含八桶计数恒等式、`collectionStatusCounts` 与 `diagnosticFindingCounts`） |

---

## 4. Phase 1 采集类别与模块 1:1 统一清单（修复 `B-04`，零凑数）

严格对齐任务书、结构方案、目录树与依赖图，Phase 1 收敛为 **6 个高内聚 `ICategoryCollector` 模块**（每个模块精确对应 1 个采集类别与 1 个 DTO，不为了凑数拆出多余采集器），完整覆盖首版需求并保持 Phase 2–4 严格隔离：

| 序号 | 类别 ID | 采集器模块（`Collectors/Categories/`） | 负责采集范围（严格只读） | 对应 DTO（`Core/Contracts/Schema/`） | 落位区块与单类失败隔离方式 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 1 | `system_os` | `SystemAndOsCollector` | OS 版本/Build/架构/安装日期/最近启动时间；整机厂商/型号/系统类型；主板厂商与产品、BIOS 版本与日期；可行只读电源/电池摘要（无电池台式机标 `Unsupported`） | `SystemAndOsSummaryDto` | 写入 `categories[system_os]`；单类超时/异常仅将本类标为 `Failed`/`Partial` 并写 `collectionGaps[]`，不影响其余 5 类 |
| 2 | `compute_memory` | `ComputeAndMemoryCollector` | CPU 名称/核心数/逻辑处理器数；物理内存总量与系统可提供的内存模块信息 | `ComputeAndMemoryDto` | 写入 `categories[compute_memory]`；内存模块缺失时降级为 `Partial`，不丢弃 CPU 与总内存 |
| 3 | `graphics_display` | `GraphicsAndDisplayCollector` | GPU 名称、驱动版本、驱动日期（可用时） | `GraphicsAdapterDto[]` | 写入 `categories[graphics_display]`；单适配器字段缺失记警告，不阻断整体扫描 |
| 4 | `storage_inventory` | `StorageInventoryCollector` | 物理磁盘、逻辑卷、容量、盘符、文件系统与可用空间（不含 Phase 2 的原始 SMART/NVMe） | `StorageInventoryDto` | 写入 `categories[storage_inventory]`；物理盘或卷查询单侧失败降级 `Partial` 并写缺口 |
| 5 | `network_adapters` | `NetworkAdapterCollector` | 网络适配器、链路状态、MAC、链路速度及 IP/DNS 配置（附敏感数据类别标注） | `NetworkAdapterDto[]` | 写入 `categories[network_adapters]`；单网卡异常独立隔离并记录 `warnings[]` |
| 6 | `pnp_and_drivers` | `PnpAndDriverCollector` | 全量 PnP 设备只读枚举 + 三层 `DeviceOriginClassifier` 判定 + 八桶 `DevicePresenceBucket` 分类 + 关联已签名驱动信息（版本/日期/签名者/INF/ProblemCode） | `PnpAndDriverCollectionDto` | 写入 `categories[pnp_and_drivers]`、`devices[]` 与 `drivers[]`；权限不足或部分属性缺失按双轴模型准确降级并计入 `completeness` |

- **Phase 2–4 能力明确隔离（Phase 1 严禁提前塞入）**：`interfacesAndBuses[]`（Phase 2）、`sensors[]`（Phase 2–3）、`storageHealth[]`（Phase 2）、`systemEvents[]`（Phase 3，`WinDeviceInspector.Diagnostics`）及四件套报告包/11 表 XLSX/HTML/ZIP/脱敏副本（Phase 4，`WinDeviceInspector.Reporting`）。

---

## 5. 仓库根目录与 Phase 1 工程目录拓扑（已固化根目录 `.sln` 与独立 `Persistence`）

```text
WinDevice-Inspector/
├── WinDeviceInspector.sln                                    # [已批准] 位于仓库根目录，仅纳管 Phase 1 共 6 个项目
├── Directory.Build.props                                     # 统一 .NET 10、Nullable=enable、ImplicitUsings
├── .editorconfig                                             # 统一 UTF-8 无 BOM（C#/JSON）、代码风格
├── src/
│   ├── WinDeviceInspector.Core/                              # [net10.0] 纯类库（零 WPF、零 Win32、零磁盘 I/O）
│   │   ├── Contracts/Status/                                 # CollectionStatus(7), DiagnosticFinding(7), DataValidityStatus(5), ChildFailureSummary
│   │   ├── Contracts/Devices/                                # DeviceRecord, DevicePresenceBucket(8桶), DeviceOriginResult(三层)
│   │   ├── Contracts/Schema/                                 # ScanReport(schemaVersion="1.0", 18顶层字段), 6个Phase 1 DTOs, Completeness
│   │   ├── Contracts/Gates/                                  # ScanScopeDisclosure, ExportSensitivityNotice
│   │   ├── Classification/                                   # DeviceOriginClassifier(三层), DeviceBucketAssigner(八桶)
│   │   ├── Normalization/                                    # StatusNormalizer(245->51), OplusAlgebra(49格), ChildFailureValidator(约束A-E), PureCtxClassifier(23谓词/P1..P24)
│   │   ├── Interfaces/                                       # IPowerShellRunner, ICategoryCollector, ICollectionOrchestrator, IScanConfirmationGate, IExportConfirmationGate, IScanHistoryStore, IRawEvidenceExporter, IStatusNormalizer
│   │   └── Serialization/                                    # SchemaV1JsonSerializerOptions (camelCase, UTF-8 中文往返)
│   ├── WinDeviceInspector.Collectors/                        # [net10.0-windows] 只读子进程采集层（仅引用 Core）
│   │   ├── PowerShell/                                       # ProcessPowerShellRunner (pwsh.exe / powershell.exe, UTF-8 无 BOM, 超时取消杀进程树)
│   │   ├── Scripts/                                          # 纯只读采集脚本（含红线静态校验）
│   │   ├── Categories/                                       # 6 个 ICategoryCollector（与第 4 节 1:1 严格对应）
│   │   └── Orchestration/                                    # CollectionOrchestrator（先过 IScanConfirmationGate，单类失败隔离，登记 Phase 2-3 Skipped 缺口）
│   ├── WinDeviceInspector.Persistence/                       # [net10.0] [已批准独立项目]（仅引用 Core，严禁引用 Collectors/App）
│   │   ├── History/                                          # LocalAppDataScanHistoryStore（%LOCALAPPDATA% 原子读写、损坏文件隔离）
│   │   └── Export/                                           # RawJsonEvidenceExporter（经由 IExportConfirmationGate，D-07=A 零静默脱敏）
│   └── WinDeviceInspector.App/                               # [net10.0-windows / WPF] 组合根（引用 Core/Collectors/Persistence）
│       ├── app.manifest                                      # 强制 requestedExecutionLevel="asInvoker"（零静默提权）
│       ├── ViewModels/ & Views/                              # 空状态首页、扫描确认弹窗、进度取消、结果与完整性、历史浏览、导出敏感度弹窗
└── tests/
    ├── WinDeviceInspector.Core.Tests/                        # [net10.0 / xUnit] 引用 Core + Persistence
    └── WinDeviceInspector.Collectors.Tests/                  # [net10.0-windows / xUnit] 引用 Core + Collectors
```
