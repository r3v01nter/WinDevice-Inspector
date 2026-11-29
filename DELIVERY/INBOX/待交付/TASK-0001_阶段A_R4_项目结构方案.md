# TASK-0001 阶段 A｜R4 项目结构方案（完整设备诊断演进基线）

- **任务编号**：TASK-0001（阶段 A — R4 架构方案定点返修）
- **方案状态**：待独立审查与项目负责人批准（仅文档修订，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 基准分支与远端最新 `main` HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - R3 修订底稿来源：`delivery/TASK-0001-R3 @ 31a690b1e4de6f5b9ea42b9b90e4d24a034f7f7b`
  - 前置审查依据：`REV-TASK-0001-R3`（`R3-AUDIT-01` 至 `R3-AUDIT-04`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)
- **范围边界声明**：本方案在 R3 基础上**仅针对 `R4-01` 至 `R4-04`（对应 `R3-AUDIT-01` 至 `R3-AUDIT-04`）进行定点返修**，保留 R3 已通过章节，**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

---

## 1. 全量 PnP 设备架构、三态来源派生与 7 桶确定性分类（对应 R2-01 / R3-03 / R4-02 / R4-03）

### 1.1 前置去重与 `DeviceOriginClassifier` 物理/虚拟三态派生算法（对应 `R4-03`）

1. **前置去重规则（`NormalizedUpperInstancePath`）**：
   - 采集到的所有设备记录必须先以 `InstancePath.Trim().ToUpperInvariant()`（规范化大写 `PNPDeviceID`）作为全局唯一去重键合并去重；
   - 若同一 `InstancePath` 在多源枚举中重复出现，保留字段最完整的一条主记录；若存在属性冲突，在 `warnings[]` 中记录 `DuplicateInstancePathMerged`。

2. **物理/虚拟设备三态派生（`DeviceOrigin` 枚举）**：
   - `ConfirmedPhysical`（已确认物理设备，`isVirtualOrSoftware = false`）
   - `ConfirmedVirtualOrSoftware`（已确认软件/虚拟设备，`isVirtualOrSoftware = true`）
   - `OriginUnknown`（无法判断来源，`isVirtualOrSoftware = null`，严禁猜测）

3. **可观测 Windows 字段与确定性判定顺序（`DeviceOriginClassifier.Classify`）**：
   - **输入可观测字段**：
     - `EnumeratorPrefix`：从规范化 `InstancePath` 首段提取（首个 `\` 前），例如物理总线集合 `{"PCI", "USB", "NVME", "SATA", "IDE", "SCSI", "SAS", "HDAUDIO", "BTH", "BTHLE", "SD", "MONITOR"}` vs 虚拟/软件总线集合 `{"ROOT", "SWD", "HTREE", "UMB", "TSBUS", "RDPBUS", "VMBUS"}`；
     - `HardwareIds[]` 与 `CompatibleIds[]`：如硬件 ID（含 `VEN_` / `VID_` / `DEV_` 等）vs 虚拟/软件模式（`ROOT\*`、`SWD\*`、`VMBUS\*`、`MS_*`、`*VIRTUAL*`、`LOOPBACK`）；
     - `ServiceName`：已知软件/虚拟驱动白名单（`kdnic`、`tunnel`、`msrras`、`rdpdr`、`BasicDisplay`、`BasicRender`、`CompositeBus`、`swenum`）vs 硬件总线/功能驱动；
     - `ClassGuid` 与 `BusType`：软件组件/虚拟类 GUID vs 显式物理总线类型（`PCIe`、`USB`、`NVMe`、`SATA`、`SAS`、`Bluetooth`、`HDAudio`）。
   - **独立信号计算**：
     - `hasVirtualSignal = (EnumeratorPrefix ∈ 虚拟/软件集合) || (HardwareIds/CompatibleIds 匹配虚拟/软件模式) || (ServiceName ∈ 已知软件/虚拟驱动白名单)`；
     - `hasPhysicalSignal = (EnumeratorPrefix ∈ 物理总线集合 且 HardwareIds 非空且含标准硬件厂商/设备标识) || (BusType ∈ 显式物理总线类型)`。
   - **自上而下确定性判定顺序（严格按序，命中即终止）**：
     1. **缺失关键证据门禁**：若 `(HardwareIds 为空 && CompatibleIds 为空)` OR `(EnumeratorPrefix 未知/为空 && BusType 为空)` → 返回 **`OriginUnknown`**，置 `isVirtualOrSoftware = null`，附警告 `InsufficientOriginMetadata`（**即使前缀看似硬件或虚拟，缺 `HardwareIds` 或未知枚举器一律不得猜测**）；
     2. **信号冲突降级门禁**：若 `hasVirtualSignal == true && hasPhysicalSignal == true`（例如 `USB\`/`PCI\` 前缀但 `HardwareIds`/`ServiceName` 指向虚拟适配器，或 `BusType` 与 `EnumeratorPrefix` 结论相反）→ 返回 **`OriginUnknown`**，置 `isVirtualOrSoftware = null`，附警告 `ConflictingPhysicalVirtualSignals`；
     3. **已确认虚拟/软件**：若 `hasVirtualSignal == true && hasPhysicalSignal == false` → 返回 **`ConfirmedVirtualOrSoftware`**，置 `isVirtualOrSoftware = true`；
     4. **已确认物理**：若 `hasPhysicalSignal == true && hasVirtualSignal == false` → 返回 **`ConfirmedPhysical`**，置 `isVirtualOrSoftware = false`；
     5. **默认兜底**：两侧信号均不充分（例如普通 `ACPI\` 设备无明确物理 `BusType` 亦无虚拟签名）→ 返回 **`OriginUnknown`**，置 `isVirtualOrSoftware = null`，附警告 `InsufficientOriginMetadata`。

### 1.2 确定性 7 桶分类决策树（拆分 `PresenceUnknown` 与 `UnclassifiedNonPresent`，对应 `R4-02`）

严格拆分 **`PresenceUnknown`（在位状态未知，`isPresent == null`）** 与 **`UnclassifiedNonPresent`（已确认不在位 `isPresent == false`，但无法区分隐藏或历史断开）**，形成 **7 个严格互斥** 的分类桶（`DevicePresenceBucket`）：

| 优先级 | 目标分类桶（`DevicePresenceBucket`） | 确定性判定条件（严格按序求值，命中即终止） | 是否计入 `presentDevicesTotal`（“全部当前设备”主数） | 完整性归属与防误报规则 |
| :---: | :--- | :--- | :---: | :--- |
| **1** | **`PresenceUnknown`** | `isPresent == null`（系统接口未返回可靠的在位布尔值） | **严禁计入** | 计入 `totalEnumeratedDevices` 与独立 `presenceUnknownCount`；**不混入 `presentDevicesTotal`、`hiddenOrHistorical` 或 `unclassifiedNonPresentCount`**；即使同时存在 `ProblemCode == 45` 仍落入本桶并附警告 `MissingPresenceMetadata` |
| **2** | `PresentPhysical` | `isPresent == true` 且 `deviceOrigin == ConfirmedPhysical` | **计入**（计入 `presentDevicesTotal` 与 `presentPhysicalCount`） | 主故障排查对象；`ProblemCode != 0` 按规则评为 `Abnormal` 或 `Warning` |
| **3** | `PresentVirtualOrLogical` | `isPresent == true` 且 `deviceOrigin == ConfirmedVirtualOrSoftware` | **计入总数，单列子计数**（计入 `presentDevicesTotal` 与 `presentVirtualCount`） | 在总览与完整度中显式拆分“物理 vs 虚拟/逻辑”，防止虚高 |
| **4** | `PresentUnclassified` | `isPresent == true` 且 `deviceOrigin == OriginUnknown`（冲突或证据不足） | **计入总数，单列子计数**（计入 `presentDevicesTotal` 与 `presentUnclassifiedCount`） | 严禁猜测物理或虚拟；保留 `deviceOrigin = OriginUnknown` 与原始字段并附来源警告 |
| **5** | `HistoricalDisconnected` | `isPresent == false` 且满足任一历史断开特征：`problemCode == 45` OR `lastRemovalDateUtc != null` OR（`lastArrivalDateUtc != null` 且非 `ROOT\`/`SWD\` 隐藏系统节点） | **不计入** | **优先于 `HiddenOrNonPresent` 判定**，彻底消除与隐藏桶的重叠；绝不因 `Code 45` 触发当前设备 `Abnormal` |
| **6** | `HiddenOrNonPresent` | `isPresent == false` 且未命中第 5 步，且满足：`isHidden == true`（如 `DN_NO_SHOW_IN_DM`）OR 属 `ROOT\`/`SWD\` 系统非在位节点 | **不计入** | 单独归入“隐藏与历史设备”视图/工作表，绝不与当前故障混报 |
| **7** | `UnclassifiedNonPresent` | `isPresent == false` 且不满足第 5、6 步（`isPresent` 已确认为 `false`，但关键字段缺失导致无法区分隐藏与历史） | **不计入** | 计入 `unclassifiedNonPresentCount` 与 `nonPresentDevicesTotal`；保留原始可空属性（`isHidden` 等）并附警告 `InsufficientFieldsForNonPresentClassification` |

> **关键不变量**：`presentDevicesTotal` 仅包含 `isPresent == true` 的三桶（`PresentPhysical`、`PresentVirtualOrLogical`、`PresentUnclassified`）。所有 `isPresent == false` 设备归入 `nonPresentDevicesTotal`；所有 `isPresent == null` 设备归入独立 `presenceUnknownCount`，绝不污染当前设备主数或非在位统计。

### 1.3 逐设备字段落位（`Core/Contracts/Devices/DeviceRecord.cs`）

- **稳定标识与拓扑**：`deviceId`、`instancePath`、`parentInstancePath`（可空；非空时必须指向 `deviceCatalog.devices[]` 中存在的 `instancePath`）、`childDeviceIds[]`（必须全部指向 `deviceCatalog.devices[]` 中存在的 `deviceId`）。
- **硬件与总线标识**：`hardwareIds[]`、`compatibleIds[]`、`deviceClass`、`classGuid`、`busType`、`interfacePath`、`serviceName`。
- **显示与分类属性**：`name`、`friendlyName`、`manufacturer`、`isPresent`（`bool?`）、`isHidden`（`bool?`）、`deviceOrigin`（`DeviceOrigin`：`ConfirmedPhysical` / `ConfirmedVirtualOrSoftware` / `OriginUnknown`）、`isVirtualOrSoftware`（`bool?`，由 `deviceOrigin` 严格派生）、`presenceBucket`（`DevicePresenceBucket` 7 态）。
- **状态、时间与问题代码**：`pnpStatus`、`problemCode`（`int?`）、`problemDescription`、`lastArrivalDateUtc`（`string?`）、`lastRemovalDateUtc`（`string?`）。
- **驱动关联**：`driverRefId`（可空；非空时必须指向 `drivers[]` 中的 `driverRefId`）及可选内联摘要 `driverSummary`。
- **双轴评估与证据引用**：`collectionStatus`、`diagnosticFinding`、`validityStatus`、`warnings[]`、`rawEvidenceRefId`（必须指向 `rawEvidenceRefs[]`）。

---

## 2. 双轴模型、四层级完整聚合算法、上下文规范化与 7×7 规则表（对应 R2-02 / R2-04 / R2-05 / R3-02 / R3-04 / R3-05 / R4-01 / R4-04）

### 2.1 三组正交枚举（定义于 `Core/Contracts/Status/`）

1. **轴一：`CollectionStatus`（采集执行状态，7 态）**：`Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
2. **轴二：`DiagnosticFinding`（诊断结论，7 态）**：`Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
3. **辅助轴：`DataValidityStatus`（数据有效性/可疑标记，含 `warnings[]`）**：`Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`

### 2.2 空事件查询语义与 `Normal` 正向成立条件（对应 `R3-02`）

1. **空事件查询**：`ReliabilityEventCollector` 查询成功但返回 `0` 条记录时，`CollectionStatus = Success` + `DataValidityStatus = Valid` + **`DiagnosticFinding = Unknown`**（`reasonCode: "NoMatchingEventsInQueryWindow"`），**严禁设为 `Normal`**。若日志保留期短于查询窗口，`DataValidityStatus = Suspect`（或 `Stale`）+ `Unknown` + `EventLogRetentionShorterThanQueryWindow`；无权访问标 `PermissionDenied` + `Unavailable`。
2. **`Normal` 正向成立条件**：仅当目标当前在位（`isPresent == true`）、全部必需采集子源均 `CollectionStatus == Success`（非 `Partial`）、`ProblemCode == 0`、驱动状态正常（如适用）、`DataValidityStatus == Valid`，且无任何 `Abnormal` / `Warning` 证据时，才允许输出 `Normal`。

### 2.3 四层级 `CollectionStatus` 与 `DiagnosticFinding` 完整确定性聚合函数（对应 `R4-01`）

#### 2.3.1 `AggregateCollectionStatus(IReadOnlyCollection<CollectionStatus> children, bool isExplicitlySkipped = false)`
适用于**全部 $2^7 - 1 = 127$ 种非空状态子集**及空子集边界：

| 输入分类 | 输入状态特征 | 唯一输出 | 典型组合示例与说明 |
| :--- | :--- | :---: | :--- |
| **0. 阶段跳过** | `isExplicitlySkipped == true` | **`Skipped`** | 如 Phase 1 阶段门禁显式跳过 Phase 2–3 采集器 |
| **1. 空子集边界** | `children.Count == 0` 且 `!isExplicitlySkipped` | **`Unavailable`** | **严禁返回 `Success`**；附警告 `EmptyAggregationInput` |
| **2. 单元素** | `children.Count == 1` | **`children[0]`** | 原样返回全部 7 态中的任意单态 |
| **3. 全同类** | `children` 中仅含 1 种唯一状态 `S` | **`S`** | 全 `Success`→`Success`；全 `Partial`→`Partial`；全 `Failed`→`Failed` 等 |
| **4. 含 `Partial` 或成败混合** | `children` 含 `Partial`，**或**（含 `Success` 且同时含至少 1 个非 `Success` 状态） | **`Partial`** | `Success+Failed`→`Partial`；`Success+Skipped`→`Partial`；`Partial+Failed`（嵌套 `Partial`）→`Partial`；`Partial+Success`→`Partial` |
| **5. 纯非成功混合** | 零 `Success`、零 `Partial`，含 $\ge 2$ 种不同非成功状态 | **按全序优先级取最高者**：<br/>`Failed` (5) > `PermissionDenied` (4) > `Unavailable` (3) > `Unsupported` (2) > `Skipped` (1) | • `Unsupported + Skipped` → **`Unsupported`**<br/>• `Unsupported + Unavailable` → **`Unavailable`**<br/>• `PermissionDenied + Skipped` → **`PermissionDenied`**<br/>• `Failed + Unsupported` → **`Failed`**<br/>• `PermissionDenied + Unavailable + Skipped` → **`PermissionDenied`**<br/>• `Failed + PermissionDenied + Unavailable + Unsupported + Skipped` → **`Failed`** |

#### 2.3.2 `AggregateDiagnosticFinding(IReadOnlyCollection<DiagnosticFinding> children, CollectionStatus aggregatedCollectionStatus)`
严格以全序优先级及 `aggregatedCollectionStatus` 闭环边界求值，保证任意合法子项组合的输出均落入 7×7 表的 12 个 `Allowed` 组合之内：

1. **空子集边界（`children.Count == 0`）**：
   - `aggregatedCollectionStatus == Skipped` → `Unknown`；`Unsupported` → `Unsupported`；`Failed` → `CollectionFailed`；其余 → `Unavailable`（**严禁返回 `Normal`**）。
2. **最高严重度优先（适用存在 `Success`/`Partial` 子项时）**：
   - 步 1：若任一子项为 **`Abnormal`** → **`Abnormal`**（绝不被 `Normal`、`Partial` 或其他失败项掩盖）；
   - 步 2：否则若任一子项为 **`Warning`** → **`Warning`**；
3. **非成功整体收敛门禁（当 `aggregatedCollectionStatus ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}`，即零 `Success`、零 `Partial` 时）**：
   - 步 3：按 `aggregatedCollectionStatus` 唯一收敛，确保不同失败混合与 7×7 表 100% 自洽：
     - `Failed` → **`CollectionFailed`**（覆盖 `CollectionFailed + Unavailable`、`CollectionFailed + Unsupported`、`CollectionFailed + Unknown`）
     - `PermissionDenied` → **`Unavailable`**（覆盖 `Unavailable + Unknown`、`Unavailable + Unsupported`）
     - `Unavailable` → **`Unavailable`**（覆盖 `Unavailable + Unsupported`、`Unavailable + Unknown`）
     - `Unsupported` → **`Unsupported`**（覆盖 `Unsupported + Unknown`）
     - `Skipped` → **`Unknown`**
4. **成功/部分成功内部收敛（当 `aggregatedCollectionStatus ∈ {Success, Partial}` 且无 `Abnormal`/`Warning` 时）**：
   - 步 4：仅当 **`aggregatedCollectionStatus == Success` 且 全部子项均为 `Normal`（且均满足 `DataValidityStatus == Valid`）** → **`Normal`**（**严禁因单个子项 `Normal` 就把混合或 `Partial` 实体判为 `Normal`**）；
   - 步 5：否则（`aggregatedCollectionStatus == Partial`，或 `Normal` 与 `Unknown` 混合，或全 `Unknown`）→ **`Unknown`**。

> **典型 `Partial` 示例（对应 `dev-synth-003`）**：NVMe 控制器 PnP 枚举为 `(Success, Normal)`，SMART 透传为 `(PermissionDenied, Unavailable)` → `AggregateCollectionStatus = Partial`，`AggregateDiagnosticFinding = Unknown`（步 5），输出 `(Partial, Unknown)`。

#### 2.3.3 四层级（L1–L4）归属与逐层特化规则

| 层级 | 聚合对象 | 是否共用核心聚合函数 | 逐层特化规则与禁止推断 |
| :---: | :--- | :---: | :--- |
| **L1** | 数据项/指标层 | 叶子节点（不聚合） | 单次执行输出经 `StatusNormalizer` 映射为 12 个 `Allowed` 状态之一 |
| **L2** | 设备层 | **共用**核心函数 | 输入为该设备绑定的全部适用探针（PnP、驱动、接口、传感器、存储、关联事件）。特化：**非在位/未知在位设备（`isPresent != true`）保留自身 L2 状态供“隐藏与历史设备”视图展示，但不向 L3/L4 传播 `Abnormal`/`Warning`** |
| **L3** | 采集器/类别层 | **共用**核心函数 | 若阶段门禁跳过（如 Phase 1 跳过 Phase 2–3），传入 `isExplicitlySkipped = true` 直接输出 `(Skipped, Unknown)`；否则聚合该类别全部在位项（对 PnP 类别仅将 `isPresent == true` 设备纳入故障严重度提升，非在位仅计数不报当前故障） |
| **L4** | 整次扫描层 | **共用**核心函数 | 聚合全部 `categories[]`。特化：Phase 1 下已启用类别 `Success` 与未启用类别 `Skipped` 混合时，L4 `CollectionStatus` 必然为 **`Partial`**；`DiagnosticFinding` 仅在无 `Abnormal`/`Warning` 且存在 `Partial`/`Skipped` 时为 **`Unknown`**（绝不判 `Normal`） |

### 2.4 `StatusNormalizer` 上下文契约与全部 9 项 `Must Normalize` 互斥分支（对应 `R4-04`）

#### 2.4.1 必读结构化上下文（`StatusNormalizationContext`）
`StatusNormalizer.Normalize(CollectionStatus rawStatus, DiagnosticFinding rawFinding, StatusNormalizationContext? context)` 必须读取以下上下文输入：
- `reasonCode`（`NormalizationReasonCode`）：`None` | `DataMissing` | `NoMatchingEventsInQueryWindow` | `EventLogRetentionTruncated` | `PartialCollectionIncomplete` | `UnsupportedByTargetOrOs` | `AccessDenied` | `ExecutionErrorOrTimeout` | `StageSkippedByPhaseGate` | `AggregatedNonSuccess`
- `sourceType`（`DataSourceType`）：`PnpDevice` | `Driver` | `HardwareInventory` | `InterfaceAndBus` | `Sensor` | `StorageHealth` | `ReliabilityEvent` | `Aggregate`
- `recordCount`（`int?`）与 `isQueryEmpty`（`bool`）
- `exceptionCategory`（`CollectorExceptionCategory`）：`None` | `Timeout` | `ProcessCrash` | `MalformedJson` | `AccessDenied` | `UnsupportedPlatform` | `NotFound`
- `dataValidityStatus`（`DataValidityStatus`）：`Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`

#### 2.4.2 全部 9 种 `Must Normalize` 组合的唯一互斥条件分支

> **统一安全降级红线**：当 `context == null`、`reasonCode` 未识别、或 `reasonCode`/`exceptionCategory` 与原始状态冲突时，**绝不允许降级为 `Normal`**；必须按表第 3 列统一降级为 `Unknown`、`Unavailable` 或 `CollectionFailed` 并写入结构化警告。

| 序号 | 原始 `Must Normalize` 组合 | 正常上下文互斥条件分支（唯一目标输出） | 上下文缺失或冲突时的统一安全降级（附结构化警告） |
| :---: | :--- | :--- | :--- |
| **1** | **`(Success, Unavailable)`** | • **分支 1A**（`reasonCode ∈ {NoMatchingEventsInQueryWindow, EventLogRetentionTruncated}` **OR** (`sourceType == ReliabilityEvent && isQueryEmpty && exceptionCategory == None`)）→ **`(Success, Unknown)`** + 警告 `NormalizedEmptyEventQueryToUnknown`<br/>• **分支 1B**（`reasonCode == DataMissing` **OR** `exceptionCategory == NotFound` **OR** (`sourceType != ReliabilityEvent && isQueryEmpty`)）→ **`(Unavailable, Unavailable)`** + 警告 `NormalizedMissingDataToUnavailable` | • 上下文缺失 / `reasonCode == None` → **`(Success, Unknown)`**（警告 `NormalizationContextMissing`）<br/>• 冲突（如 `exceptionCategory ∈ {Timeout, ProcessCrash, MalformedJson}` 或 `reasonCode == ExecutionErrorOrTimeout`）→ **`(Failed, CollectionFailed)`**（警告 `NormalizationContextConflict`）；若 `AccessDenied` → **`(PermissionDenied, Unavailable)`** |
| **2** | **`(Partial, Normal)`** | • 任意一致部分成功上下文（`reasonCode ∈ {PartialCollectionIncomplete, None}` 且 `exceptionCategory == None`）→ **`(Partial, Unknown)`** + 警告 `NormalizedPartialNormalToUnknown` | • 上下文缺失 → **`(Partial, Unknown)`**（`NormalizationContextMissing`）<br/>• 冲突（存在致命执行错误或权限异常标签）→ **`(Partial, Unknown)`**（`NormalizationContextConflict`，绝不输出 `Normal`） |
| **3** | **`(Unsupported, Unavailable)`** | • `reasonCode == UnsupportedByTargetOrOs` **OR** `exceptionCategory == UnsupportedPlatform` → **`(Unsupported, Unsupported)`** + 警告 `NormalizedUnsupportedFinding` | • 上下文缺失 → **`(Unsupported, Unsupported)`**（`NormalizationContextMissing`）<br/>• 冲突（如 `ExecutionErrorOrTimeout` / `AccessDenied`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **4** | **`(Unsupported, Unknown)`** | • `reasonCode ∈ {UnsupportedByTargetOrOs, AggregatedNonSuccess}` **OR** `exceptionCategory == UnsupportedPlatform` → **`(Unsupported, Unsupported)`** + 警告 `NormalizedUnsupportedFinding` | • 上下文缺失 → **`(Unsupported, Unsupported)`**（`NormalizationContextMissing`）<br/>• 冲突（如 `ExecutionErrorOrTimeout` / `AccessDenied`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **5** | **`(Unavailable, Unknown)`** | • `reasonCode ∈ {DataMissing, AggregatedNonSuccess}` **OR** `exceptionCategory == NotFound` → **`(Unavailable, Unavailable)`** + 警告 `NormalizedUnavailableFinding` | • 上下文缺失 → **`(Unavailable, Unavailable)`**（`NormalizationContextMissing`）<br/>• 冲突（如 `ExecutionErrorOrTimeout`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **6** | **`(PermissionDenied, Unknown)`** | • `reasonCode ∈ {AccessDenied, AggregatedNonSuccess}` **OR** `exceptionCategory == AccessDenied` → **`(PermissionDenied, Unavailable)`** + 警告 `NormalizedPermissionDeniedFinding` | • 上下文缺失 → **`(PermissionDenied, Unavailable)`**（`NormalizationContextMissing`）<br/>• 冲突（如 `ExecutionErrorOrTimeout`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **7** | **`(Failed, Unavailable)`** | • `reasonCode ∈ {ExecutionErrorOrTimeout, AggregatedNonSuccess}` **OR** `exceptionCategory ∈ {Timeout, ProcessCrash, MalformedJson}` → **`(Failed, CollectionFailed)`** + 警告 `NormalizedFailedFinding` | • 上下文缺失 → **`(Failed, CollectionFailed)`**（`NormalizationContextMissing`）<br/>• 冲突（任意非 `Failed` 类矛盾 `reasonCode`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **8** | **`(Failed, Unknown)`** | • `reasonCode ∈ {ExecutionErrorOrTimeout, AggregatedNonSuccess}` **OR** `exceptionCategory ∈ {Timeout, ProcessCrash, MalformedJson}` → **`(Failed, CollectionFailed)`** + 警告 `NormalizedFailedFinding` | • 上下文缺失 → **`(Failed, CollectionFailed)`**（`NormalizationContextMissing`）<br/>• 冲突（任意非 `Failed` 类矛盾 `reasonCode`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |
| **9** | **`(Skipped, Unavailable)`** | • `reasonCode ∈ {StageSkippedByPhaseGate, AggregatedNonSuccess}` → **`(Skipped, Unknown)`** + 警告 `NormalizedSkippedFinding` | • 上下文缺失 → **`(Skipped, Unknown)`**（`NormalizationContextMissing`）<br/>• 冲突（如 `ExecutionErrorOrTimeout`）→ **`(Failed, CollectionFailed)`**（`NormalizationContextConflict`） |

### 2.5 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05`）

`ScanReportValidator` 与 `StatusNormalizer` 对 `CollectionStatus`（7 态）× `DiagnosticFinding`（7 态）全部 **49 种组合**执行确定性判定：**Allowed（12 种）**、**Forbidden / Must Reject（28 种）**、**Must Normalize（9 种，全部须按 2.4.2 节上下文分支规范化后方可进入 `ScanReport`）**：

| `CollectionStatus` \ `DiagnosticFinding` | `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown` |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`Success`** | **Allowed**<br/>（仅限正向健康证据+`Valid`） | **Allowed**<br/>（如 `Code 22` 或离群警告） | **Allowed**<br/>（如 `Code 43`、WHEA 致命错） | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（见 2.4.2 项 #1：区分 `Success+Unknown` vs `Unavailable+Unavailable`） | **Allowed**<br/>（如空事件查询 `NoMatchingEventsInQueryWindow`） |
| **`Partial`** | **Must Normalize**<br/>（见 2.4.2 项 #2 → `Partial+Unknown`） | **Allowed**<br/>（成功子项含 `Warning`） | **Allowed**<br/>（成功子项含 `Abnormal`） | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed**<br/>（部分成功无异常，其余失败/受限） |
| **`Unsupported`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（见 2.4.2 项 #3 → `Unsupported+Unsupported`） | **Must Normalize**<br/>（见 2.4.2 项 #4 → `Unsupported+Unsupported`） |
| **`Unavailable`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（见 2.4.2 项 #5 → `Unavailable+Unavailable`） |
| **`PermissionDenied`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（见 2.4.2 项 #6 → `PermissionDenied+Unavailable`） |
| **`Failed`** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Forbidden** | **Must Normalize**<br/>（见 2.4.2 项 #7 → `Failed+CollectionFailed`） | **Must Normalize**<br/>（见 2.4.2 项 #8 → `Failed+CollectionFailed`） |
| **`Skipped`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（见 2.4.2 项 #9 → `Skipped+Unknown`） | **Allowed** |

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01 / R4-02 / R4-03）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）与 R3 结构保持一致，并同步以下 R4 增量字段：
- `deviceCatalog.bucketCounts` 与 `completeness` 新增 `presenceUnknownCount` 与 `nonPresentDevicesTotal`（严禁将 `PresenceUnknown` 计入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`）；
- `deviceCatalog.devices[]` 每台设备显式携带 `deviceOrigin`（`ConfirmedPhysical` / `ConfirmedVirtualOrSoftware` / `OriginUnknown`）与 7 态 `presenceBucket`。

### 3.2 纯合成数据示例（覆盖 7 桶、三态来源、`Partial`、空事件与全引用/计数闭环）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000004",
  "collectedAtUtc": "2026-11-29T12:00:00Z",
  "timeZoneId": "UTC",
  "computerName": "SYNTH-WORKSTATION-01",
  "applicationVersion": "0.1.0-alpha",
  "collectorVersion": "1.0.0",
  "runtimeEnvironment": {
    "powerShellEdition": "Core",
    "powerShellVersion": "7.4.6",
    "isAdministrator": false
  },
  "categories": [
    {
      "id": "pnp-devices",
      "name": "PnP Devices & Drivers",
      "collectionStatus": "Partial",
      "diagnosticFinding": "Abnormal",
      "source": "PnpDeviceCollector",
      "collectedAtUtc": "2026-11-29T12:00:01Z",
      "durationMs": 125,
      "queryParameters": { "includeNonPresent": true },
      "queryResultMetadata": { "enumeratedCount": 7 },
      "warnings": ["Partial: dev-synth-003 and dev-synth-006 returned Partial"]
    },
    {
      "id": "storage-health",
      "name": "Storage SMART & NVMe Health",
      "collectionStatus": "Partial",
      "diagnosticFinding": "Unknown",
      "source": "SensorAndHealthCollector",
      "collectedAtUtc": "2026-11-29T12:00:02Z",
      "durationMs": 45,
      "queryParameters": { "smartPassthrough": true },
      "queryResultMetadata": { "succeededTargets": 0, "deniedTargets": 1 },
      "warnings": ["Partial: PnP storage enumeration succeeded, SMART passthrough denied"]
    },
    {
      "id": "reliability-events",
      "name": "System Reliability Events",
      "collectionStatus": "Success",
      "diagnosticFinding": "Unknown",
      "source": "ReliabilityEventCollector",
      "collectedAtUtc": "2026-11-29T12:00:03Z",
      "durationMs": 60,
      "queryParameters": { "windowStartUtc": "2026-11-22T12:00:00Z", "windowEndUtc": "2026-11-29T12:00:00Z" },
      "queryResultMetadata": { "eventCount": 0, "reasonCode": "NoMatchingEventsInQueryWindow" },
      "warnings": ["No matching events in query window; does not prove hardware or driver health"]
    }
  ],
  "deviceCatalog": {
    "deduplicationKey": "NormalizedUpperInstancePath",
    "bucketCounts": {
      "presentPhysical": 3,
      "presentVirtualOrLogical": 1,
      "presentUnclassified": 1,
      "hiddenOrNonPresent": 0,
      "historicalDisconnected": 1,
      "unclassifiedNonPresent": 0,
      "presenceUnknown": 1
    },
    "devices": [
      {
        "deviceId": "dev-synth-001",
        "instancePath": "PCI\\VEN_8086&DEV_0001\\SYNTH_ROOT",
        "hardwareIds": ["PCI\\VEN_8086&DEV_0001"],
        "parentInstancePath": null,
        "childDeviceIds": ["dev-synth-002", "dev-synth-003"],
        "deviceClass": "System",
        "name": "Synthetic PCIe Root Complex",
        "deviceOrigin": "ConfirmedPhysical",
        "presenceBucket": "PresentPhysical",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": false,
        "problemCode": 0,
        "driverRefId": "drv-synth-pci",
        "collectionStatus": "Success",
        "diagnosticFinding": "Normal",
        "validityStatus": "Valid",
        "warnings": [],
        "rawEvidenceRefId": "raw-dev-synth-001"
      },
      {
        "deviceId": "dev-synth-002",
        "instancePath": "PCI\\VEN_10DE&DEV_0000\\SYNTH_GPU_01",
        "hardwareIds": ["PCI\\VEN_10DE&DEV_0000"],
        "parentInstancePath": "PCI\\VEN_8086&DEV_0001\\SYNTH_ROOT",
        "childDeviceIds": [],
        "deviceClass": "Display",
        "name": "Synthetic GPU Adapter",
        "deviceOrigin": "ConfirmedPhysical",
        "presenceBucket": "PresentPhysical",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": false,
        "problemCode": 43,
        "driverRefId": "drv-synth-gpu",
        "collectionStatus": "Success",
        "diagnosticFinding": "Abnormal",
        "validityStatus": "Valid",
        "warnings": ["Device reported Problem Code 43"],
        "rawEvidenceRefId": "raw-dev-synth-002"
      },
      {
        "deviceId": "dev-synth-003",
        "instancePath": "PCI\\VEN_144D&DEV_A808\\SYNTH_NVME_01",
        "hardwareIds": ["PCI\\VEN_144D&DEV_A808"],
        "parentInstancePath": "PCI\\VEN_8086&DEV_0001\\SYNTH_ROOT",
        "childDeviceIds": [],
        "deviceClass": "SCSIAdapter",
        "name": "Synthetic NVMe Controller",
        "deviceOrigin": "ConfirmedPhysical",
        "presenceBucket": "PresentPhysical",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": false,
        "problemCode": 0,
        "driverRefId": "drv-synth-nvme",
        "collectionStatus": "Partial",
        "diagnosticFinding": "Unknown",
        "validityStatus": "Unverified",
        "warnings": ["PnP enumeration succeeded; SMART passthrough returned PermissionDenied"],
        "rawEvidenceRefId": "raw-dev-synth-003"
      },
      {
        "deviceId": "dev-synth-004",
        "instancePath": "SWD\\MSRRAS\\SYNTH_VNIC_01",
        "hardwareIds": ["SWD\\MSRRAS"],
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "Net",
        "name": "Synthetic Virtual Network Adapter",
        "deviceOrigin": "ConfirmedVirtualOrSoftware",
        "presenceBucket": "PresentVirtualOrLogical",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": true,
        "problemCode": 0,
        "driverRefId": "drv-synth-vnic",
        "collectionStatus": "Success",
        "diagnosticFinding": "Normal",
        "validityStatus": "Valid",
        "warnings": [],
        "rawEvidenceRefId": "raw-dev-synth-004"
      },
      {
        "deviceId": "dev-synth-005",
        "instancePath": "USB\\VID_0000&PID_0001\\SYNTH_USB_HIST",
        "hardwareIds": ["USB\\VID_0000&PID_0001"],
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "DiskDrive",
        "name": "Synthetic Historical USB Drive",
        "deviceOrigin": "ConfirmedPhysical",
        "presenceBucket": "HistoricalDisconnected",
        "isPresent": false,
        "isHidden": false,
        "isVirtualOrSoftware": false,
        "problemCode": 45,
        "lastRemovalDateUtc": "2026-11-20T08:30:00Z",
        "driverRefId": null,
        "collectionStatus": "Success",
        "diagnosticFinding": "Unknown",
        "validityStatus": "Valid",
        "warnings": ["Historical disconnected device (Code 45); excluded from current-device fault counts"],
        "rawEvidenceRefId": "raw-dev-synth-005"
      },
      {
        "deviceId": "dev-synth-006",
        "instancePath": "UNKNOWN_ENUM\\SYNTH_NO_PRESENCE\\0001",
        "hardwareIds": [],
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "Unknown",
        "name": "Synthetic Presence-Unknown Node",
        "deviceOrigin": "OriginUnknown",
        "presenceBucket": "PresenceUnknown",
        "isPresent": null,
        "isHidden": null,
        "isVirtualOrSoftware": null,
        "problemCode": 45,
        "driverRefId": null,
        "collectionStatus": "Partial",
        "diagnosticFinding": "Unknown",
        "validityStatus": "Unverified",
        "warnings": ["MissingPresenceMetadata: isPresent is null despite ProblemCode 45; excluded from presentDevicesTotal", "InsufficientOriginMetadata"],
        "rawEvidenceRefId": "raw-dev-synth-006"
      },
      {
        "deviceId": "dev-synth-007",
        "instancePath": "ACPI\\SYNTH_DEV\\0001",
        "hardwareIds": ["ACPI\\SYNTH_DEV"],
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "System",
        "name": "Synthetic Ambiguous ACPI Node",
        "deviceOrigin": "OriginUnknown",
        "presenceBucket": "PresentUnclassified",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": null,
        "problemCode": 0,
        "driverRefId": null,
        "collectionStatus": "Success",
        "diagnosticFinding": "Unknown",
        "validityStatus": "Valid",
        "warnings": ["InsufficientOriginMetadata: cannot reliably determine physical vs virtual; counted in presentDevicesTotal as PresentUnclassified"],
        "rawEvidenceRefId": "raw-dev-synth-007"
      }
    ]
  },
  "drivers": [
    {
      "driverRefId": "drv-synth-pci",
      "infName": "synth_pci.inf",
      "provider": "Synthetic Vendor",
      "version": "10.0.0.1",
      "driverDateUtc": "2026-01-15T00:00:00Z",
      "isSigned": true,
      "boundDeviceIds": ["dev-synth-001"]
    },
    {
      "driverRefId": "drv-synth-gpu",
      "infName": "synth_gpu.inf",
      "provider": "Synthetic Graphics",
      "version": "31.0.0.1",
      "driverDateUtc": "2026-06-01T00:00:00Z",
      "isSigned": true,
      "boundDeviceIds": ["dev-synth-002"]
    },
    {
      "driverRefId": "drv-synth-nvme",
      "infName": "synth_nvme.inf",
      "provider": "Synthetic Storage",
      "version": "10.0.0.2",
      "driverDateUtc": "2026-03-10T00:00:00Z",
      "isSigned": true,
      "boundDeviceIds": ["dev-synth-003"]
    },
    {
      "driverRefId": "drv-synth-vnic",
      "infName": "synth_vnic.inf",
      "provider": "Synthetic Net",
      "version": "10.0.0.3",
      "driverDateUtc": "2026-02-20T00:00:00Z",
      "isSigned": true,
      "boundDeviceIds": ["dev-synth-004"]
    }
  ],
  "interfacesAndBuses": [
    {
      "interfaceId": "bus-synth-001",
      "deviceId": "dev-synth-002",
      "busType": "PCIe",
      "linkStatus": "Gen4x16",
      "collectionStatus": "Success",
      "diagnosticFinding": "Normal",
      "rawEvidenceRefId": "raw-bus-synth-001"
    }
  ],
  "sensors": [
    {
      "sensorId": "sns-synth-gpu-temp",
      "deviceId": "dev-synth-002",
      "metric": "Temperature",
      "value": -273.0,
      "unit": "C",
      "source": "SyntheticThermalProvider",
      "collectedAtUtc": "2026-11-29T12:00:01Z",
      "readMethod": "CIM:SyntheticThermalProbe",
      "validityCheck": { "status": "OutOfRange", "reason": "Value below physical operating floor" },
      "referenceThresholdBasis": "Expected operating range 0..115 C",
      "collectionStatus": "Success",
      "diagnosticFinding": "Warning",
      "rawEvidenceRefId": "raw-sns-synth-001"
    }
  ],
  "storageHealth": [
    {
      "storageId": "stor-synth-001",
      "deviceId": "dev-synth-003",
      "protocol": "NVMe",
      "collectionStatus": "PermissionDenied",
      "diagnosticFinding": "Unavailable",
      "reason": "Raw SMART passthrough requires elevated privileges",
      "rawEvidenceRefId": "raw-stor-synth-001"
    }
  ],
  "systemEvents": [],
  "collectionGaps": [
    {
      "area": "StorageHealth.NVMeSmart",
      "deviceId": "dev-synth-003",
      "collectionStatus": "PermissionDenied",
      "diagnosticFinding": "Unavailable",
      "reason": "Raw SMART passthrough requires elevated privileges",
      "rawEvidenceRefId": "raw-stor-synth-001"
    }
  ],
  "rawEvidenceRefs": [
    { "rawEvidenceRefId": "raw-dev-synth-001", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-002", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-003", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-004", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-005", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-006", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-dev-synth-007", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-bus-synth-001", "source": "InterfaceAndBusCollector", "payloadType": "SyntheticBusRecord" },
    { "rawEvidenceRefId": "raw-sns-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticSensorRecord" },
    { "rawEvidenceRefId": "raw-stor-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticStorageGap" }
  ],
  "completeness": {
    "countingMethod": "NormalizedUpperInstancePath_SplitPresentOriginAndExcludeNonPresentOrUnknownFromCurrentTotal",
    "totalEnumeratedDevices": 7,
    "presentDevicesTotal": 5,
    "presentPhysicalCount": 3,
    "presentVirtualCount": 1,
    "presentUnclassifiedCount": 1,
    "nonPresentDevicesTotal": 1,
    "hiddenOrNonPresentCount": 0,
    "historicalDisconnectedCount": 1,
    "unclassifiedNonPresentCount": 0,
    "presenceUnknownCount": 1,
    "deviceCollectionStatusCounts": {
      "Success": 5,
      "Partial": 2,
      "Unsupported": 0,
      "Unavailable": 0,
      "PermissionDenied": 0,
      "Failed": 0,
      "Skipped": 0
    },
    "deviceDiagnosticFindingCounts": {
      "Normal": 2,
      "Warning": 0,
      "Abnormal": 1,
      "CollectionFailed": 0,
      "Unsupported": 0,
      "Unavailable": 0,
      "Unknown": 4
    },
    "totalCategories": 3,
    "categoryCollectionStatusCounts": {
      "Success": 1,
      "Partial": 2,
      "Unsupported": 0,
      "Unavailable": 0,
      "PermissionDenied": 0,
      "Failed": 0,
      "Skipped": 0
    },
    "categoryDiagnosticFindingCounts": {
      "Normal": 0,
      "Warning": 0,
      "Abnormal": 1,
      "CollectionFailed": 0,
      "Unsupported": 0,
      "Unavailable": 0,
      "Unknown": 2
    },
    "totalSensorMetrics": 1,
    "sensorValidityCounts": {
      "Valid": 0,
      "Suspect": 0,
      "OutOfRange": 1,
      "Stale": 0,
      "Unverified": 0
    },
    "sensorCollectionStatusCounts": {
      "Success": 1,
      "Partial": 0,
      "Unsupported": 0,
      "Unavailable": 0,
      "PermissionDenied": 0,
      "Failed": 0,
      "Skipped": 0
    },
    "sensorDiagnosticFindingCounts": {
      "Normal": 0,
      "Warning": 1,
      "Abnormal": 0,
      "CollectionFailed": 0,
      "Unsupported": 0,
      "Unavailable": 0,
      "Unknown": 0
    },
    "collectionGapsCount": 1
  }
}
```

### 3.3 版本演进与兼容策略

- **次版本增量演进（`1.0` → `1.1` → `1.2`）**：仅允许新增可选属性或新枚举扩展项，绝不删除或修改已有字段语义。Phase 1 产出 `1.0` 时，尚未启用的 Phase 2–3 区块（如 `sensors`、`systemEvents`）明确置空数组并在 `collectionGaps` / `categories[]` 标为 `Skipped` + `Unknown`。
- **主版本升级（`2.0`）**：仅在发生结构性破坏变更时递增主版本，并通过 `Core` 中的 `IScanSchemaReader` / 版本分发反序列化器兼容读取历史 `1.x` 本地扫描记录。
- **反序列化容错与契约校验**：JSON 反序列化默认忽略未知新增字段；`ScanReportValidator` 严格校验必填字段、UTC ISO-8601 时间格式、跨对象引用完整性、49 组合法性规则及禁止将密钥/任意命令文本写入 `queryParameters`。

---

## 4. 采集器与 Diagnostics 边界（对应 R2-04 / R3-02）

### 4.1 采集器模块拆分（`WinDeviceInspector.Collectors`）

`WinDeviceInspector.Collectors` 仅依赖 `Core`，内部按单一职责拆分为 6 个可独立单元测试的采集模块（共享受控 `IPowerShellRunner`）：

| 采集模块 | 职责范围 | 落地阶段 | 失败/权限降级与 PS 7/5.1 策略 |
| :--- | :--- | :---: | :--- |
| `PnpDeviceCollector` | 全量 PnP 设备枚举、父子拓扑、硬件 ID、Problem Code、在位/隐藏/来源原始字段 | Phase 1 起步，Phase 2 深化 | 只读 `Get-CimInstance` / PnP 查询；PS 7 & 5.1 双兼容 |
| `DriverCollector` | 签名驱动清单、版本/日期/提供商与设备绑定 | Phase 1 | 单项缺失标 `Unavailable`，不阻断其他设备 |
| `HardwareInventoryCollector` | OS、CPU、GPU、内存、主板、BIOS、磁盘/逻辑卷 | Phase 1 | 显存/序列号不可读标 `Unavailable`/`Unknown` |
| `InterfaceAndBusCollector` | PCI/PCIe 链路、USB、SATA/NVMe 控制器、网卡、音频、显示接口状态 | Phase 2 | 缺特定 cmdlet 时回退标准 CIM，不支持标 `Unsupported` |
| `SensorAndHealthCollector` | 受支持的传感器（含完整元数据与有效性）及 SMART/NVMe 存储健康 | Phase 2 | 非管理员受限标 `PermissionDenied`，硬件不支持标 `Unsupported` |
| `ReliabilityEventCollector` | PnP/Kernel-Power/BugCheck/WHEA/PCIe/存储/GPU/USB/网络/音频事件及 RAC/WER | Phase 3 | 必须记录精确查询窗口；**空结果默认 `Success` + `Unknown`（`NoMatchingEventsInQueryWindow`），严禁判为 `Normal`**；通道无权限标 `PermissionDenied` + `Unavailable` |

- **受控 PowerShell 7 & 5.1 双版本 Runner（C-03）**：优先探测 `pwsh.exe`（PS 7），回退 `powershell.exe`（PS 5.1）；强制 `-NoProfile`、固定随包只读脚本、UTF-8、stdout 纯 JSON 与 stderr 诊断分离、超时与取消终止子进程树；不修改机器级 ExecutionPolicy、不静默提权、不拼接任意命令，并记录实际运行的 PowerShell 版本。

### 4.2 `WinDeviceInspector.Diagnostics` 边界（Phase 3 触发创建）

- **依赖方向**：`Diagnostics` **仅依赖 `Core`**，**严禁依赖 `Collectors`、`Persistence` 或 `App`**。
- **核心职责**：只读消费 `Core` 的不可变 `ScanReport`，执行事件时间线规范化、跨源证据关联、传感器离群值校验、四层级聚合与双轴 `DiagnosticFinding` 综合评估。
- **硬安全约束**：`Diagnostics` 在类型依赖上完全接触不到 `IPowerShellRunner` 或 `IDeviceCollector`，**绝不可能启动扫描或修改系统**。

---

## 5. Reporting 与统一报告包架构（对应 R2-05）

### 5.1 模块边界与数据流

- **Phase 1（`TASK-0001` 阶段 B）**：仅实现原始 JSON 导出（由 `Core` 导出协调器 + `Persistence` 文件写出器完成），**暂不创建 `WinDeviceInspector.Reporting` 项目**。
- **Phase 4 触发创建 `WinDeviceInspector.Reporting`**：仅依赖 `Core`（及只读消费 `Diagnostics` 输出），严禁依赖 `App` 或 `Collectors`。
- **统一数据流**：
  `ScanReport（只读快照）` → `[可选：用户逐项勾选后的 RedactedReportCopy，绝不修改原件]` → 并行/顺序生成四件套：
  1. `JsonReportWriter` → `完整诊断数据.json`
  2. `XlsxWorkbookBuilder` → `设备状态清单.xlsx`
  3. `HtmlOverviewRenderer` → `诊断总览报告.html`
  4. `AiAnalysisGuideBuilder` → `AI分析说明.md`
  → `ReportPackageBundler` → 统一打包输出用户选定路径的 `.zip` 报告包。

### 5.2 `设备状态清单.xlsx` 工作表规划（共 11 张表）

| 序号 | 工作表名 | 行粒度与核心内容 | 复杂字段保真策略 |
| :---: | :--- | :--- | :--- |
| 1 | `诊断总览` | 扫描元信息、双轴状态统计、关键异常与警告摘要、完整性 KPI | 标注本次报告是“原始证据”还是“脱敏副本” |
| 2 | `全部当前设备` | **每个当前在位设备严格一行**（区分 `PresentPhysical` / `PresentVirtualOrLogical` / `PresentUnclassified`） | 含稳定 `deviceId` 与 `rawEvidenceRefId`，关联 `完整诊断数据.json`，**绝不静默丢弃复杂字段** |
| 3 | `异常设备` | 全部 `DiagnosticFinding == Abnormal` 设备明细 | 附 `ProblemCode`、错误释义与关联驱动 |
| 4 | `警告设备` | 全部 `DiagnosticFinding == Warning` 设备与可疑指标 | 注明警告原因与有效性检查结果 |
| 5 | `隐藏与历史设备` | 全部 `HiddenOrNonPresent`、`HistoricalDisconnected`、`UnclassifiedNonPresent` 与 `PresenceUnknown` 设备 | 独立成表，注明不计入当前设备主数与故障统计 |
| 6 | `驱动清单` | 全部签名驱动（INF、提供商、版本、日期、签名状态、绑定设备 ID） | 通过 `driverRefId` 与设备表双向关联 |
| 7 | `接口与总线` | PCI/PCIe、USB、SATA/NVMe、网络、音频、显示控制器与链路状态 | 保留原始速率/状态与不支持说明 |
| 8 | `传感器与健康` | 传感器读数（数值、单位、来源、时间、方法、有效性、阈值依据）+ SMART/NVMe | 离群值显式标 `OutOfRange`/`Suspect` |
| 9 | `系统事件` | 按时间线排序的可靠性与错误事件 | 顶部写明精确查询起止 UTC 时间、事件条数与空查询提示 |
| 10 | `采集失败与无法检测` | 全部 `Failed`/`PermissionDenied`/`Unsupported`/`Unavailable`/`Skipped` 项 | 逐项列出原因与权限/环境说明 |
| 11 | `采集完整性` | 设备枚举总数、统计口径（含 `presenceUnknownCount`）、各采集器耗时、各粒度双轴覆盖率统计 | 满足“全部汇报”原则 |

### 5.3 XLSX 与 ZIP 库候选评估（仅建议，本轮不新增生产依赖）

| 类别 | 候选库 | 许可证 | 维护与生态 | 体积与依赖 | .NET 10 兼容与可测试性 | 评估建议 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **ZIP** | **`System.IO.Compression.ZipArchive`**（BCL 内置） | MIT（.NET 官方） | 官方长期维护 | **零额外体积/依赖** | 原生支持，内存流测试极简 | **强烈推荐（无需第三方库）** |
| **XLSX** | **`ClosedXML`** | MIT | 社区极活跃，API 直观 | 中等（依赖 `DocumentFormat.OpenXml`） | 支持多表、冻窗、表头、自动列宽，内存流校验方便 | **Phase 4 首选候选** |
| **XLSX** | `DocumentFormat.OpenXml` | MIT（微软官方） | 官方维护 | 轻量 | 性能高但样式/表格手写繁琐、代码维护成本高 | 备选（极度追求低依赖时考虑） |
| **XLSX** | `MiniExcel` | Apache-2.0 | 活跃 | 小巧、流式低内存 | 适合大数据导出，但多表精细排版与表头样式能力弱于 ClosedXML | 备选（仅极简表格需求时考虑） |
| **XLSX** | `EPPlus` | Polyform Noncommercial / 商业许可 | 活跃 | 中等 | 存在非 MIT 商用许可限制 | **明确排除** |

*(注：本轮阶段 A 仅提出技术选型建议，不引入任何第三方生产依赖；实际引入须待 Phase 4 正式立项并由项目负责人批准。)*

---

## 6. 隐私与导出门禁（对应 R2-06）

在 `Core/Export/` 定义统一门禁 `IReportExportCoordinator` 与 `IExportConsentGate`，同时覆盖 **Phase 1 原始 JSON 导出（D-07）** 与 **Phase 4 统一 ZIP 报告包导出**：

1. **导出前统一提示**：无论导出单份原始 JSON 还是四件套 ZIP，在打开系统 `SaveFileDialog` 之前，必须先弹出一次明确的隐私风险提示，列出可能包含的敏感信息（计算机名、设备序列号、MAC/IP、用户名、路径、设备/系统元数据及事件日志）。
2. **取消绝对门禁**：用户点击取消时，协调器立即返回 `ExportResult.Canceled`，**绝不打开保存对话框、绝不创建临时文件、绝不调用任何文件写出或 ZIP 打包逻辑**。
3. **原始证据与脱敏分享副本严格分离**：
   - **原始证据报告（Raw Evidence）**：默认原样保留 100% 真实证据，**严禁静默删改或自动脱敏字段**；
   - **可选脱敏分享副本（Redacted Share Copy，Phase 4）**：仅当用户主动选择“生成脱敏分享副本”、逐项勾选排除字段并核对真实内容预览后，才基于只读快照生成独立脱敏副本，绝不覆盖原始历史文件。

---

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01 至 R3-05 / R4-01 至 R4-04）

### 7.1 `CollectionCompleteness` 统计口径闭环（粒度、分母与恒等校验）

`CollectionCompleteness` 严格按三种互斥粒度分别计数，绝不混用分母：

1. **设备粒度（分母：`totalEnumeratedDevices`，先按 `NormalizedUpperInstancePath` 去重）**：
   - **7 桶分布恒等式**：
     `totalEnumeratedDevices == presentPhysicalCount + presentVirtualCount + presentUnclassifiedCount + hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount + presenceUnknownCount`
   - **三组互斥子集恒等式**：
     - 当前设备主数：`presentDevicesTotal == presentPhysicalCount + presentVirtualCount + presentUnclassifiedCount`（仅 `isPresent == true`）
     - 确认非在位总数：`nonPresentDevicesTotal == hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount`（仅 `isPresent == false`）
     - 未知在位独立计数：`presenceUnknownCount`（仅 `isPresent == null`，**严禁计入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`**）
     - 总量闭环：`totalEnumeratedDevices == presentDevicesTotal + nonPresentDevicesTotal + presenceUnknownCount`
   - **状态计数恒等式**：`sum(deviceCollectionStatusCounts) == totalEnumeratedDevices` 且 `sum(deviceDiagnosticFindingCounts) == totalEnumeratedDevices`
2. **采集器/类别粒度（分母：`totalCategories == categories.Length`）**：
   - `sum(categoryCollectionStatusCounts) == totalCategories` 且 `sum(categoryDiagnosticFindingCounts) == totalCategories`
3. **传感器/指标粒度（分母：`totalSensorMetrics == sensors.Length`）**：
   - `sum(sensorValidityCounts) == totalSensorMetrics`、`sum(sensorCollectionStatusCounts) == totalSensorMetrics` 且 `sum(sensorDiagnosticFindingCounts) == totalSensorMetrics`

### 7.2 分阶段可执行测试矩阵（全部采用纯合成数据）

- **Phase 1 创建的测试项目**：`tests/WinDeviceInspector.Core.Tests/`（`net10.0`，纯单元测试）与 `tests/WinDeviceInspector.Collectors.Tests/`（`net10.0-windows`，解析单元测试 + PowerShell 7/5.1 双版本集成测试）。

| 测试维度 | 所属阶段 | 负责测试项目 | 可执行测试方式与核心验收断言 |
| :--- | :---: | :--- | :--- |
| 启动/首页/读历史不触发采集；取消确认不启动进程；服务层门禁不可绕过 | **Phase 1 必测** | `Core.Tests` | Fake `IDeviceCollector` 调用次数严格为 `0`；无确认令牌直接调编排器必被拦截 |
| **PnP 7 桶分类、`PresenceUnknown` 拆分与去重**（`R3-03` + `R4-02`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | ① 重复 `InstancePath` 去重为 1 条；② 重叠输入（`isPresent=false` + `isHidden=true` + `Code 45`）落入 `HistoricalDisconnected`；③ `isPresent == null`、`(isPresent == null && Code 45)` 落入 `PresenceUnknown` 并计入 `presenceUnknownCount`、严禁计入 `presentDevicesTotal`；④ `(isPresent == false && isHidden == null && 无 Code 45/移除时间)` 落入 `UnclassifiedNonPresent` |
| **物理/虚拟 `DeviceOriginClassifier` 三态派生**（`R4-03`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | ① 已知物理样本（`PCI\VEN_...`）→ `ConfirmedPhysical`；② 已知虚拟样本（`SWD\...` / `ROOT\...` / `kdnic`）→ `ConfirmedVirtualOrSoftware`；③ 冲突字段（`PCI\` 前缀 + `SWD\*` 硬件 ID 或虚拟 `ServiceName`）→ `OriginUnknown` + `ConflictingPhysicalVirtualSignals`；④ 未知枚举器或缺失 `HardwareIds` → `OriginUnknown` + `InsufficientOriginMetadata`（严禁猜测） |
| **全部 49 种组合校验与 9 种 `Must Normalize` 上下文分支**（`R3-05` + `R4-04`） | **Phase 1 必测** | `Core.Tests` | ① `[Theory]` 遍历全部 **49 种**组合（12 `Allowed` 接受、28 `Forbidden` 拒收、9 `Must Normalize` 原态拒收）；② 对全部 **9 种 `Must Normalize`** 测试正常互斥分支（如 `(Success, Unavailable)` 区分 `NoMatchingEventsInQueryWindow`→`Success+Unknown` vs `DataMissing`→`Unavailable+Unavailable`）、上下文缺失、未识别/冲突 `reasonCode` 安全降级，并复检目标态 100% 为 `Allowed` 且永不为 `Normal` |
| **7 态四层级完整聚合（含混合失败与嵌套 `Partial`）**（`R3-04` + `R4-01`） | **Phase 1 必测** | `Core.Tests` | ① 空子集禁止返回 `Success`；② 覆盖混合非成功（`Unsupported+Skipped`→`Unsupported`、`Unsupported+Unavailable`→`Unavailable`、`PermissionDenied+Skipped`→`PermissionDenied`、`Failed+Unsupported`→`Failed`）；③ 覆盖嵌套 `Partial`（`Partial+Success`、`Partial+Failed`→`Partial`）；④ `Normal` 仅当全 `Success` 且全 `Normal+Valid` 时成立；⑤ L2/L3/L4 逐层特化（历史设备不污染 L3/L4；Phase 1 含 `Skipped` 类别时 L4 为 `Partial`） |
| **空事件日志、受限通道、窗口无事件与日志保留不足**（`R3-02`） | **Phase 1 必测**（契约与规范化） / **Phase 3 实测** | `Core.Tests` + `Collectors.Tests` | ① 空日志（0 条）与窗口内无事件均断言 `Success + Unknown`（`NoMatchingEventsInQueryWindow`），严禁 `Normal`；② 无权访问断言 `PermissionDenied + Unavailable`；③ 保留期短于查询窗口断言 `Suspect/Stale` + `Unknown` + 截断警告 |
| Schema v1 契约校验、跨引用完整性、未知字段向后兼容、禁写密钥/命令文本 | **Phase 1 必测** | `Core.Tests` | 验证 `deviceId`/`driverRefId`/`parentInstancePath`/`rawEvidenceRefId` 全可解析；`completeness` 三粒度闭环恒等式成立 |
| PowerShell 7（`pwsh.exe`）与 Windows PowerShell 5.1（`powershell.exe`）双版本实测 | **Phase 1 必测** | `Collectors.Tests` | 版本检测、实际版本记录、UTF-8、stdout/stderr 分离、超时/取消终止子进程树、非管理员降级 |
| 本地历史保存、读取、损坏 JSON 容错、打开历史不采集 | **Phase 1 必测** | `Core.Tests` | 隔离临时目录测试；损坏文件被隔离不崩溃 |
| 原始 JSON 导出前提示（继续 vs 取消路径）与原样保真 | **Phase 1 必测** | `Core.Tests` | 取消时 `SaveDialog` 与 `FileWriter` 调用次数均为 `0`；继续时输出未经脱敏修改 |
| 传感器离群/无效值检测与完整元数据校验 | **Phase 2 必测** | `Core.Tests` + `Collectors.Tests` | `-273°C` 等离群值标 `OutOfRange`+`Warning`，缺单位/来源/时间时校验报错 |
| SMART / NVMe 能力差异（NVMe/SATA/虚拟盘/无权限降级） | **Phase 2 必测** | `Collectors.Tests` | 权限不足标 `PermissionDenied`+`Unavailable`，不支持标 `Unsupported` |
| 事件时间线规范化与跨源证据关联（禁启动扫描） | **Phase 3 必测** | `Diagnostics.Tests` | 合成 WHEA/BugCheck/KP41 关联正确；项目引用图证明 `Diagnostics` 无法访问 `Collectors` |
| XLSX 11 表行数与 `deviceId` 一致性、HTML 渲染安全、ZIP 四件套完整性、脱敏副本不改原件 | **Phase 4 必测** | `Reporting.Tests` | 校验 11 张表存在、每个当前设备严格一行、ZIP 内四文件齐全且脱敏操作零修改原始快照 |

---

## 8. C-02（Persistence 边界）与 `.sln` 位置对比（对应 R2-08，待负责人批准）

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R4_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog`（7 桶分类 + `DeviceOriginClassifier` 三态派生）、双轴 7 态全序聚合（L1–L4）、49 组合 `ScanReportValidator` + 上下文驱动 `StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、扫描与导出门禁、核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 与 9 项上下文规范化分支、7 态全序聚合（含混合失败与嵌套 `Partial`）、PnP 7 桶/`PresenceUnknown`/`OriginUnknown` 降级去重、空/受限日志语义、Schema v1 闭环校验、历史容错与导出取消门禁 |
| `WinDeviceInspector.Collectors.Tests` | Phase 1 | `net10.0-windows` | PnP/ProblemCode 解析、畸形 JSON/stderr、PS 7 & 5.1 双版本集成测试、超时取消杀进程树 |
| `WinDeviceInspector.Diagnostics.Tests` | Phase 3 触发 | `net10.0` | 事件时间线规范化与跨源证据关联单元测试 |
| `WinDeviceInspector.Reporting.Tests` | Phase 4 触发 | `net10.0` | 11 表 XLSX、HTML、四件套 ZIP 完整性及脱敏不改原件单元测试 |

### 8.1 C-02：完整产品目标下的 Persistence 边界对比

| 方案 | Phase 1 源码项目 | 优点 | 缺点 | 在完整产品目标下的适配度 |
| :--- | :--- | :--- | :--- | :--- |
| **方案 1（推荐）：独立 `WinDeviceInspector.Persistence`** | 4 个（`App`、`Core`、`Collectors`、`Persistence`） | `Core` 保持 100% 纯契约与双轴/完整性逻辑（零磁盘 I/O）；`Diagnostics` 与 `Reporting` 仅依赖 `Core`，天然与磁盘历史和采集隔离；后续接 D-06（便携/安装路径）无需重构 `Core` | Phase 1 多 1 个轻量 `.csproj`，需在 `ADR-0001` 补注确认 6 区域口径 | **高（推荐提交负责人批准）** |
| **方案 2（备选）：并入 `WinDeviceInspector.Core/Persistence/`** | 3 个（`App`、`Core`、`Collectors`） | Phase 1 `.csproj` 数量最少，不超出 `ADR-0001` 原五项目清单 | `Core` 混入文件系统 I/O 与路径逻辑；未来 Phase 2/5 扩展历史索引与双分发路径时仍需拆出独立项目，引发命名空间重构 | **中（可行备选）** |

### 8.2 解决方案文件（`.sln`）位置对比

| 方案 | 路径 | 优点 | 缺点 |
| :--- | :--- | :--- | :--- |
| **位置 A（推荐）：仓库根目录** | `WinDeviceInspector.sln` | 覆盖同级 `src/` 与 `tests/` 最自然；Visual Studio、Rider 及根目录 `dotnet build` / `dotnet test` 开箱即认，符合 .NET 主流工程规范 | 仓库根目录多 1 个 `.sln` 文件 |
| **位置 B（备选）：`src/` 目录内** | `src/WinDeviceInspector.sln` | 根目录更简洁 | `tests/` 位于 `../tests/` 跨级引用略不对称；命令行构建每次需显式指定 `src/WinDeviceInspector.sln` |

> **审批声明**：上述 **C-02（方案 1 vs 方案 2）** 与 **`.sln` 位置（根目录 vs `src/`）** 均严格留待项目负责人最终批准。本方案仅作技术论证，不构成批准决定，亦未启动阶段 B。
