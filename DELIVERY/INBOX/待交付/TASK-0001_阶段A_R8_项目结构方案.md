# TASK-0001 阶段 A｜R8 项目结构方案（完整设备诊断演进基线）

- **任务编号**：TASK-0001（阶段 A — R8 架构方案定点返修）
- **方案状态**：待独立审查与项目负责人批准（仅文档修订与任务中心追溯同步，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 基准分支与远端最新 `main` HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - R7 修订底稿来源：`delivery/TASK-0001-R7 @ 6a92bee5d05fbff4090e64f3785834aa93aaaee9`
  - 前置审查依据：[REV-TASK-0001-R7 独立审查报告](../../../docs/reviews/TASK-0001_阶段A_R7_独立审查报告.md)（`R7-AUDIT-01`、`R7-AUDIT-02`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)、[docs/tasks/TASK-0001_阶段A_R8_返修任务书.md](../../../docs/tasks/TASK-0001_阶段A_R8_返修任务书.md)
- **范围边界声明**：本方案在 R7 基础上**仅针对 `R8-01`（对比方案 A/B 并采纳方案 A 消除 `Partial` 诊断信息丢失 + 保留子项失败摘要）与 `R8-02`（补齐四类混合测试、复验数学性质并新增独立语义无损性断言）进行定点修订**（`R8-03` 同步在 `docs/reviews/`、`docs/tasks/` 与 `docs/任务中心/` 完成），保留 R7 全部已通过章节，**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

---

## 1. 全量 PnP 设备架构、三层来源证据分级与 8 桶确定性分类（R6-01 已审查通过，完整保留）

### 1.1 前置去重与 `DeviceOriginClassifier` 三层证据分级算法

1. **前置去重规则（`NormalizedUpperInstancePath`）**：
   - 采集到的所有设备记录必须先以 `InstancePath.Trim().ToUpperInvariant()`（规范化大写 `PNPDeviceID`）作为全局唯一去重键合并去重；
   - 若同一 `InstancePath` 在多源枚举中重复出现，保留字段最完整的一条主记录；若存在属性冲突，在 `warnings[]` 中记录 `DuplicateInstancePathMerged`。

2. **严格区分“硬件总线启发式特征”与“独立物理实体确认”（`DeviceOrigin` 四态枚举）**：
   - `ConfirmedPhysical`（已确认物理设备，`isVirtualOrSoftware = false`）：**仅当**存在独立物理实体锚点（`hasIndependentPhysicalAnchor == true`）且无强虚拟证据时允许输出；
   - `BusReportedHardware`（总线特征上报设备，`isVirtualOrSoftware = null`）：仅代表系统按硬件总线/类别启发式特征上报，**不代表已证明物理实体**；
   - `ConfirmedVirtualOrSoftware`（已确认软件/虚拟设备，`isVirtualOrSoftware = true`）：命中强虚拟/软件证据且无矛盾独立物理锚点；
   - `OriginUnknown`（无法判断来源，`isVirtualOrSoftware = null`）：缺失前置元数据、强证据与独立锚点冲突、或零有效来源信号。

3. **前置门禁与三层证据独立计算公式（与第 7.2 节测试 100% 一致）**：
   - **前置门禁表达式**：
     ```text
     hasAnyDeviceId    = (HardwareIds.Count > 0) || (CompatibleIds.Count > 0)
     hasKnownBusOrEnum = (EnumeratorPrefix ∈ (KnownPhysicalEnumerators ∪ KnownVirtualEnumerators ∪ KnownNeutralEnumerators))
                         || (BusType ∈ (KnownPhysicalBusTypes ∪ KnownVirtualBusTypes))
     isGateBlocked     = !hasAnyDeviceId || !hasKnownBusOrEnum
     ```
     - `KnownPhysicalEnumerators = {"PCI", "USB", "NVME", "SATA", "IDE", "SCSI", "SAS", "HDAUDIO", "BTH", "BTHLE", "SD", "MONITOR"}`；
     - `KnownVirtualEnumerators = {"ROOT", "SWD", "HTREE", "UMB", "TSBUS", "RDPBUS", "VMBUS"}`；
     - `KnownNeutralEnumerators = {"ACPI"}`；
     - `KnownPhysicalBusTypes = {"PCIe", "PCI", "USB", "NVMe", "SATA", "SAS", "Bluetooth", "HDAudio", "SD", "Thunderbolt"}`；
     - `KnownVirtualBusTypes = {"Virtual", "Software", "VMBus", "TerminalServices", "RootEnumerated"}`。
   - **层级 1（强虚拟/软件确认证据 `hasStrongVirtualEvidence`）**：命中 `KnownVirtualEnumerators`、或 `(HardwareIds ∪ CompatibleIds)` 含软件/虚拟模式（`ROOT\*`、`SWD\*`、`VMBUS\*`、`MS_*`、`*VIRTUAL*`、`LOOPBACK`、`DISPLAY\DEFAULT_MONITOR`、`QEMU*`、`VBOX*`、`VMWARE*`）及虚拟化厂商 PCI Vendor ID（`VEN_15AD`、`VEN_80EE`、`VEN_1414`、`VEN_1AF4`、`VEN_1B36`、`VEN_1234`、`VEN_5853`）、或 `ServiceName ∈ KnownVirtualServices`、或 `ClassGuid ∈ KnownVirtualClassGuids`、或 `BusType ∈ KnownVirtualBusTypes`。
   - **层级 2（独立物理实体证据 `hasIndependentPhysicalAnchor`）**：`IsVirtualMachineGuest == false && HasVerifiedPhysicalSlotOrFirmwareAnchor == true`（仅凭用户态只读 `Get-CimInstance`/PnP 字段永不满足）。
   - **层级 3（总线/类别启发式特征 `hasBusHeuristicSignal`）**：命中 `KnownPhysicalEnumerators`、标准总线 ID 格式、`KnownPhysicalServices`、`KnownPhysicalClassGuids`（Display/DiskDrive/SCSIAdapter/Monitor/USB/Bluetooth）或 `KnownPhysicalBusTypes`。
   - **6 步判定顺序**：① `isGateBlocked` → `OriginUnknown`；② `hasStrongVirtualEvidence && hasIndependentPhysicalAnchor` → `OriginUnknown`；③ `hasStrongVirtualEvidence` → `ConfirmedVirtualOrSoftware`；④ `hasIndependentPhysicalAnchor` → `ConfirmedPhysical`；⑤ `hasBusHeuristicSignal` → `BusReportedHardware`；⑥ 零有效信号 → `OriginUnknown`。

### 1.2 确定性 8 桶分类决策树（对应 `R4-02` / `R6-01`）

| 优先级 | 目标分类桶（`DevicePresenceBucket`） | 确定性判定条件（严格按序求值，命中即终止） | 是否计入 `presentDevicesTotal` | 完整性归属与防误报规则 |
| :---: | :--- | :--- | :---: | :--- |
| **1** | **`PresenceUnknown`** | `isPresent == null` | **严禁计入** | 计入 `totalEnumeratedDevices` 与独立 `presenceUnknownCount`；不混入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`；附警告 `MissingPresenceMetadata` |
| **2** | `PresentPhysical` | `isPresent == true` 且 `deviceOrigin == ConfirmedPhysical` | **计入**（`presentPhysicalCount`） | 仅限通过层级 2 物理锚点验证的设备 |
| **3** | `PresentBusReportedHardware` | `isPresent == true` 且 `deviceOrigin == BusReportedHardware` | **计入总数，单列子计数**（`presentBusReportedHardwareCount`） | 仅表示按总线启发式上报、未证明物理实体，绝不冒充 `ConfirmedPhysical` |
| **4** | `PresentVirtualOrLogical` | `isPresent == true` 且 `deviceOrigin == ConfirmedVirtualOrSoftware` | **计入总数，单列子计数**（`presentVirtualCount`） | 涵盖 `ROOT\`/`SWD\` 及 VirtIO/VMware/VBox/Hyper-V 模拟设备 |
| **5** | `PresentUnclassified` | `isPresent == true` 且 `deviceOrigin == OriginUnknown` | **计入总数，单列子计数**（`presentUnclassifiedCount`） | 冲突、缺证据或零信号设备；保留原始字段与来源警告 |
| **6** | `HistoricalDisconnected` | `isPresent == false` 且（`problemCode == 45` OR `lastRemovalDateUtc != null` OR（`lastArrivalDateUtc != null` 且非 `ROOT\`/`SWD\`）） | **不计入** | 优先于 `HiddenOrNonPresent`；绝不因 `Code 45` 触发当前设备 `Abnormal` |
| **7** | `HiddenOrNonPresent` | `isPresent == false` 且未命中第 6 步，且（`isHidden == true` OR 属 `ROOT\`/`SWD\`） | **不计入** | 归入“隐藏与历史设备”视图/工作表 |
| **8** | `UnclassifiedNonPresent` | `isPresent == false` 且不满足第 6、7 步 | **不计入** | 计入 `unclassifiedNonPresentCount` 与 `nonPresentDevicesTotal` |

### 1.3 逐设备字段落位（`Core/Contracts/Devices/DeviceRecord.cs`）

- 涵盖 `deviceId`、`instancePath`、`parentInstancePath`、`childDeviceIds[]`、6 项来源输入与 `hasIndependentPhysicalAnchor`、`deviceClass`、`name`、`friendlyName`、`manufacturer`、`isPresent`、`isHidden`、`deviceOrigin`、`isVirtualOrSoftware`、`presenceBucket`、`pnpStatus`、`problemCode`、`problemDescription`、`lastArrivalDateUtc`、`lastRemovalDateUtc`、`driverRefId`、`collectionStatus`、`diagnosticFinding`、`validityStatus`、`warnings[]`、`rawEvidenceRefId`。

---

## 2. 双轴模型、方案 A 无损七级归约、失败摘要保真与 7×7 矩阵（对应 R2-02 / R2-04 / R2-05 / R3-02 / R3-04 / R3-05 / R4-01 / R4-04 / R5-01 / R5-03 / R5-04 / R6-02 / R7-01 / R8-01 / R8-02）

### 2.1 三组正交枚举与聚合输入/输出契约（定义于 `Core/Contracts/Status/`）

1. **轴一：`CollectionStatus`（7 态）**：`Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
2. **轴二：`DiagnosticFinding`（7 态）**：`Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
3. **辅助轴：`DataValidityStatus`（5 态）**：`Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`
4. **聚合输入子项记录（`ChildStatusEntry`）与含失败摘要的聚合输出（`AggregationResult`，对应 `R8-01` 项 2）**：
   ```csharp
   public sealed record ChildFailureSummary(
       int CollectionFailedCount,
       int UnavailableCount,
       int UnsupportedCount,
       int PermissionDeniedCount,
       int SkippedCount,
       bool HasMaskedFailureUnderHigherSeverity);

   public sealed record ChildStatusEntry(
       CollectionStatus CollectionStatus,
       DiagnosticFinding DiagnosticFinding,
       DataValidityStatus DataValidityStatus,
       IReadOnlyList<string> Warnings,
       ChildFailureSummary? NestedFailureSummary = null);

   public sealed record AggregationResult(
       CollectionStatus CollectionStatus,
       DiagnosticFinding DiagnosticFinding,
       DataValidityStatus DataValidityStatus,
       IReadOnlyList<string> Warnings,
       ChildFailureSummary ChildFailureSummary);
   ```
   - **子项失败信息保真规则（`R8-01` 项 2）**：
     - 除主聚合 `DiagnosticFinding` 在无更高严重度时直接无损保留 `CollectionFailed` / `Unavailable` / `Unsupported` 外，当更高严重度（`Abnormal` 或 `Warning`）与 `CollectionFailed` / `Unavailable` / `Unsupported` / `PermissionDenied` / `Skipped` 并存时，`ChildFailureSummary` 累加统计全部原始非成功子项计数并置 **`HasMaskedFailureUnderHigherSeverity = true`**，同时同步保留 `Warnings[]`、`CollectionCompleteness` 与 `collectionGaps[]` 明细，**任何子项失败信息绝不被静默吞掉**。
     - 将 `AggregationResult` 转为上级 `ChildStatusEntry` 时，携带 `NestedFailureSummary = result.ChildFailureSummary`，使多层级汇总（L1→L2→L3→L4）精确累加原始失败计数（满足结合律与交换律）。

### 2.2 空事件查询语义与 `Normal` 正向成立条件（对应 `R3-02`）

- `ReliabilityEventCollector` 空结果默认 `Success` + `Valid` + **`Unknown`**（`NoMatchingEventsInQueryWindow`），严禁判 `Normal`；日志保留短于窗口标 `Suspect`/`Stale` + `Unknown`；无权限标 `PermissionDenied` + `Unavailable`。
- `Normal` 仅在设备在位、全部子源 `Success`、`ProblemCode == 0`、驱动正常、全部子项 `DataValidityStatus == Valid` 且无 `Abnormal`/`Warning` 时成立。

### 2.3 `Partial` 聚合方案对比选型、前置契约与零降级七级无损归约（对应 `R8-01` / `R8-02`）

#### 2.3.1 方案 A vs 方案 B 明确对比与选型理由（`R8-01` 项 1）

| 对比维度 | **方案 A（选定，推荐）：扩展 7×7 合法矩阵 + 删除 `Finalize` 有损降级** | **方案 B（备选，不采纳）：保持 12 种 `Allowed` + 拆分健康与失败双输出字段** |
| :--- | :--- | :--- |
| **核心改动** | 将 `(Partial, CollectionFailed)`、`(Partial, Unavailable)`、`(Partial, Unsupported)` 正式纳入第 2.5 节 `Allowed` 矩阵（`15 Allowed / 25 Forbidden / 9 Must Normalize`），**彻底删除 `aggCs == Partial && maxRank <= 4 => Unknown` 降级分支**，保持 `(Partial, Normal)` 为 `Must Normalize`（聚合入口仍拒绝）。 | 维持原 12 种 `Allowed` 不变，把聚合输出拆分为独立的“健康诊断结论”与“采集失败/受限摘要”两个主字段。 |
| **语义无损性** | 主字段 `DiagnosticFinding` 直接无损保留 `CollectionFailed` / `Unavailable` / `Unsupported`；与更高严重度并存时再通过 `ChildFailureSummary` 完整留存子项失败计数。 | 单看 `DiagnosticFinding` 仍会退化为 `Unknown`，必须额外检查第二字段才能感知采集失败。 |
| **Schema v1 兼容性** | **100% 兼容**：`ScanReport` 的 `categories[].diagnosticFinding`、`devices[].diagnosticFinding` 与 `completeness` 统计无需破坏现有契约结构。 | 需破坏性修改所有消费端（UI 徽章、XLSX 11 张工作表、HTML 总览、完整性计数）以同时判读双主字段。 |
| **数学优雅性** | `Finalize` 彻底退化为纯粹的 1-to-1 反查 `RankToFinding[maxRank]`，**零特例分支**，结合律与无损性同时天然成立。 | 需维护跨双字段的组合结合律与展示层合并规则。 |
| **最终选型** | **选定方案 A**（彻底根除 R7 信息丢失，兼顾 Schema v1 与零特例数学完备性） | 不采纳（仅作方案论证留档） |

#### 2.3.2 前置合法性契约（Pre-Aggregation Contract — 更新至 55 种准入三元组）
1. **跳过标志互斥契约（`R5-04` 规则 A）**：`isExplicitlySkipped == true && children.Count > 0` 立即抛出 `ArgumentException("ConflictingSkipFlagWithExecutedChildren")`。
2. **7×7 合法组合契约**：每一项 `e` 的 `(e.CollectionStatus, e.DiagnosticFinding)` 必须属于第 2.5 节 **15 种 `Allowed`** 合法组合之一；任何 `Forbidden`（25 种，如 `Success + CollectionFailed`、`Failed + Normal`）或未规范化 `Must Normalize`（9 种，如 `Partial + Normal`、`Success + Unavailable`）在入口处**立即抛出 `ArgumentException("InvalidOrUnnormalizedChildEntry")`**。
3. **非成功采集有效性契约**：`e.CollectionStatus ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` 时，`e.DataValidityStatus` **必须为 `Unverified`**（否则抛 `ArgumentException("NonSuccessCollectionStatusRequiresUnverifiedValidity")`）。

> **更新后准入域（共 55 种合法准入三元组 `AdmittedTriples`）**：
> - `Success` × `{Normal, Unknown, Warning, Abnormal}` × `{Valid, Unverified, Stale, Suspect, OutOfRange}`（20 种）
> - `Partial` × **`{Unknown, Unsupported, Unavailable, CollectionFailed, Warning, Abnormal}`** × `{Valid, Unverified, Stale, Suspect, OutOfRange}`（**30 种**，新增 `CollectionFailed`/`Unavailable`/`Unsupported` 各 5 种）
> - `{Failed+CollectionFailed, PermissionDenied+Unavailable, Unavailable+Unavailable, Unsupported+Unsupported, Skipped+Unknown}` × `{Unverified}`（5 种）
> - 合计 **$20 + 30 + 5 = 55$ 种**准入合法三元组（其余 $245 - 55 = 190$ 种全部在入口严格抛出 `ArgumentException` 拒绝）。

#### 2.3.3 零降级七级无损归约（彻底删除 `Partial` 有损降级）
1. **七级诊断秩双射（`BaseRank` ↔ `RankToFinding`）**：`Abnormal (6)` > `Warning (5)` > `CollectionFailed (4)` > `Unavailable (3)` > `Unsupported (2)` > `Unknown (1)` > `Normal (0)`。
2. **有效性下限秩（`ValidityFloorRank`）**：`OutOfRange / Suspect / Stale` → `5`；`Unverified` → `1`；`Valid` → `0`。
3. **单子项有效秩**：`EffectiveRank(e) = max(BaseRank(e.DiagnosticFinding), ValidityFloorRank(e.DataValidityStatus))`。
4. **纯无损 `Finalize`（已删除 R7 的 `aggCs == Partial && maxRank <= 4 => Unknown` 分支）**：
   - 空集合边界：`isExplicitlySkipped == true` → `(Skipped, Unknown, Unverified)`；`false` → `(Unavailable, Unavailable, Unverified)` + `EmptyAggregationInput`。
   - 非空集合：
     - `aggCs = ⊕_{e ∈ children} e.CollectionStatus`
     - `maxRank = max_{e ∈ children} EffectiveRank(e)`
     - **`aggDf = RankToFinding[maxRank]`**（**无条件 1-to-1 无损反查，绝不降级为 `Unknown`**！）
     - `worstValidity = max_{e ∈ children}`（`OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)`）
     - `warnings` = 去重排序并集；`childFailureSummary` = 各非成功计数累加 + `HasMaskedFailureUnderHigherSeverity = (maxRank >= 5) && (CollectionFailedCount + UnavailableCount + UnsupportedCount + PermissionDeniedCount + SkippedCount > 0)`。

#### 2.3.4 封闭性、交换律、结合律与语义无损性四重数学证明（`R8-02` 项 2–3）
1. **封闭性证明**：
   - 若 `aggCs == Success`：所有子项均 `Success`，`maxRank ∈ {0, 1, 5, 6}` → `(Success, RankToFinding[maxRank]) ∈ Allowed`（20 种 `Success` 准入域内）；
   - 若 `aggCs == Partial`：必至少存在 1 个 `Partial` 或非 `Success` 子项，故 `maxRank >= 1`（**绝对不可能得到 `maxRank == 0` 即 `(Partial, Normal)`**！），因此 `(Partial, RankToFinding[maxRank]) ∈ Partial × {Unknown, Unsupported, Unavailable, CollectionFailed, Warning, Abnormal}` **100% 属于 15 种 `Allowed` 及 55 种准入域**；
   - 若 `aggCs ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}`：所有子项均属这五类非成功态（且全 `Unverified`），`BaseRank` 与 `CS_PRIO` 同构，输出必为对应的 5 种非成功准入三元组之一。
2. **交换律与结合律证明**：
   - 取消 `Partial` 特例降级后，聚合函数完全等价于四个纯结合/交换单群（Monoid）的直积：$M = (CS, \oplus) \times (\{0..6\}, \max) \times (DV, \max) \times (2^{\text{Warnings}}, \cup) \times (\mathbb{N}^5, +)$，其中 `Finalize` 为同态投影！因此**扁平聚合与任意多层嵌套树聚合在全部 5 个维度上严格恒等，且与任意输入排列顺序完全无关**。
3. **语义无损性证明（Semantic Losslessness）**：
   - 当输入不含 `Abnormal(6)`/`Warning(5)`（且无 `OutOfRange`/`Suspect`/`Stale`）时，`maxRank` 严格等于输入子项中 `BaseRank` 的最大值（`0..4`），`RankToFinding[maxRank]` 1-to-1 精确还原最高非正常等级（`CollectionFailed(4)` / `Unavailable(3)` / `Unsupported(2)` 绝不会降级为 `Unknown(1)`）；
   - 当存在 `Abnormal(6)` 或 `Warning(5)` 掩盖较低失败等级时，`ChildFailureSummary` 完整保留全部子项失败计数且置 `HasMaskedFailureUnderHigherSeverity = true`。

#### 2.3.5 关键混合场景唯一输出（含 `R8-02` 四类必测组合与 R6-02 组合）

| 序号 | 混合输入场景 | 聚合 `CollectionStatus` | 聚合 `DataValidityStatus` | 唯一 `DiagnosticFinding` | 保留语义说明 |
| :---: | :--- | :---: | :---: | :---: | :--- |
| **1** | `Success+Normal+Valid` 混 `Failed+CollectionFailed+Unverified` | **`Partial`** | `Unverified` | **`CollectionFailed`** | **无损保留 `CollectionFailed`（绝不为 `Unknown`）** |
| **2** | `Success+Normal+Valid` 混 `PermissionDenied+Unavailable+Unverified` | **`Partial`** | `Unverified` | **`Unavailable`** | **无损保留 `Unavailable`（绝不为 `Unknown`）** |
| **3** | `Success+Normal+Valid` 混 `Unavailable+Unavailable+Unverified` | **`Partial`** | `Unverified` | **`Unavailable`** | **无损保留 `Unavailable`** |
| **4** | `Success+Normal+Valid` 混 `Unsupported+Unsupported+Unverified` | **`Partial`** | `Unverified` | **`Unsupported`** | **无损保留 `Unsupported`（绝不为 `Unknown`）** |
| **5** | `Suspect+Unverified`（全 `Success`） | `Success` | `Suspect` | **`Warning`** | `max(5, 1) = 5` → `Warning` |
| **6** | `OutOfRange+Unverified`（全 `Success`） | `Success` | `OutOfRange` | **`Warning`** | `max(5, 1) = 5` → `Warning` |
| **7** | `Stale+Warning`（全 `Success`） | `Success` | `Stale` | **`Warning`** | `max(5, 5) = 5` → `Warning` |
| **8** | `Partial+Unknown` 混 `Success+Warning` | **`Partial`** | 视子项取 `max` | **`Warning`** | `maxRank = 5` 保留 `Warning` |
| **9** | `Partial+CollectionFailed+Unverified` 混 `Success+Abnormal+Valid` | **`Partial`** | `Unverified` | **`Abnormal`** | 主结论保留 `Abnormal`，且 **`ChildFailureSummary.CollectionFailedCount == 1`、`HasMaskedFailureUnderHigherSeverity == true`** |
| **10** | `Suspect+OutOfRange+Stale+Unverified`（4 项混合） | `Success` | `OutOfRange` | **`Warning`** | `maxRank = 5`，`maxValidity = OutOfRange` |

### 2.4 `StatusNormalizer` 上下文契约与全部 9 项严格互斥分支（对应 `R5-03`）

- 维持 R5–R7 第 2.4 节完全互斥设计：`StatusNormalizationContext` 含 `reasonCode`、`sourceType`、`recordCount`、`isQueryEmpty`、`exceptionCategory`、`dataValidityStatus`；全部 9 项 `Must Normalize` 均具备两两互斥正常分支（`(Success, Unavailable)` 强制绑定 `sourceType == EventLog` vs `sourceType != EventLog`；`(Partial, Normal)` 仅当上下文无子项失败明细时规范化为 `(Partial, Unknown)`，有子项明细时走第 2.3 节无损聚合），永不输出 `Normal`，与第 2.5 节新矩阵零冲突。

### 2.5 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05` / `R8-01`）

`ScanReportValidator` 与 `StatusNormalizer` 对 `CollectionStatus`（7 态）× `DiagnosticFinding`（7 态）全部 **49 种组合**执行确定性判定：**Allowed（15 种）**、**Forbidden（25 种）**、**Must Normalize（9 种）**（$15 + 25 + 9 = 49$）：

| `CollectionStatus` \ `DiagnosticFinding` | `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown` |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`Success`** | **Allowed**<br/>（仅限全 `Valid` 正向健康证据） | **Allowed**<br/>（如 `Code 22` 或非 `Valid` 警示） | **Allowed**<br/>（如 `Code 43`、WHEA 致命错） | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（见 2.4 节项 #1：互斥分流） | **Allowed**<br/>（如空事件查询 `NoMatchingEventsInQueryWindow`） |
| **`Partial`** | **Must Normalize**<br/>（见 2.4 节项 #2 → `Partial+Unknown`） | **Allowed**<br/>（成功子项含 `Warning`/非 `Valid`） | **Allowed**<br/>（成功子项含 `Abnormal`） | **Allowed**<br/>（**R8-01 新增**：部分成功+子项采集失败） | **Allowed**<br/>（**R8-01 新增**：部分成功+子项不支持） | **Allowed**<br/>（**R8-01 新增**：部分成功+子项受限/不可用） | **Allowed**<br/>（部分成功+跳过/未决） |
| **`Unsupported`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #3 → `Unsupported+Unsupported`） | **Must Normalize**<br/>（项 #4 → `Unsupported+Unsupported`） |
| **`Unavailable`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #5 → `Unavailable+Unavailable`） |
| **`PermissionDenied`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #6 → `PermissionDenied+Unavailable`） |
| **`Failed`** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Forbidden** | **Must Normalize**<br/>（项 #7 → `Failed+CollectionFailed`） | **Must Normalize**<br/>（项 #8 → `Failed+CollectionFailed`） |
| **`Skipped`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（项 #9 → `Skipped+Unknown`） | **Allowed** |

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01 / R4-02 / R5-02 / R6-01 / R8-01）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）与 R7 结构保持一致，并在 `categories[]` 与 `deviceCatalog.devices[]` 中支持可选/聚合 `childFailureSummary` 以在更高严重度掩盖时显式留存子项失败计数。注：示例 JSON 中同步将 `dev-synth-003`（PnP 成功 + SMART `PermissionDenied`）与 `storage-health` 类别的聚合结论由 R7 的 `Partial + Unknown` 修正为 R8 无损结论 **`Partial + Unavailable`**（并更新对应 `completeness` 计数，做到与第 2.3 节 100% 一致！）。

### 3.2 纯合成数据示例（覆盖 8 桶、三层物理/虚拟证据、虚拟 PCI 显示防误判、`Partial + Unavailable` 无损保留、空事件与全引用/计数闭环）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000008",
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
      "durationMs": 130,
      "queryParameters": { "includeNonPresent": true },
      "queryResultMetadata": { "enumeratedCount": 8 },
      "childFailureSummary": {
        "collectionFailedCount": 0,
        "unavailableCount": 1,
        "unsupportedCount": 0,
        "permissionDeniedCount": 1,
        "skippedCount": 0,
        "hasMaskedFailureUnderHigherSeverity": true
      },
      "warnings": ["Partial: dev-synth-003 SMART PermissionDenied preserved via ChildFailureSummary under Abnormal"]
    },
    {
      "id": "storage-health",
      "name": "Storage SMART & NVMe Health",
      "collectionStatus": "Partial",
      "diagnosticFinding": "Unavailable",
      "source": "SensorAndHealthCollector",
      "collectedAtUtc": "2026-11-29T12:00:02Z",
      "durationMs": 45,
      "queryParameters": { "smartPassthrough": true },
      "queryResultMetadata": { "succeededTargets": 0, "deniedTargets": 1 },
      "childFailureSummary": {
        "collectionFailedCount": 0,
        "unavailableCount": 1,
        "unsupportedCount": 0,
        "permissionDeniedCount": 1,
        "skippedCount": 0,
        "hasMaskedFailureUnderHigherSeverity": false
      },
      "warnings": ["Partial: PnP storage enumeration succeeded, SMART passthrough denied (Unavailable preserved)"]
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
      "presentPhysical": 2,
      "presentBusReportedHardware": 1,
      "presentVirtualOrLogical": 2,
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
        "enumeratorPrefix": "PCI",
        "hardwareIds": ["PCI\\VEN_8086&DEV_0001"],
        "compatibleIds": [],
        "serviceName": "pci",
        "classGuid": "{4d36e97d-e325-11ce-bfc1-08002be10318}",
        "busType": "PCIe",
        "hasIndependentPhysicalAnchor": true,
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
        "enumeratorPrefix": "PCI",
        "hardwareIds": ["PCI\\VEN_10DE&DEV_0000"],
        "compatibleIds": ["PCI\\CC_0300"],
        "serviceName": "nvlddmkm",
        "classGuid": "{4d36e968-e325-11ce-bfc1-08002be10318}",
        "busType": "PCIe",
        "hasIndependentPhysicalAnchor": true,
        "parentInstancePath": "PCI\\VEN_8086&DEV_0001\\SYNTH_ROOT",
        "childDeviceIds": [],
        "deviceClass": "Display",
        "name": "Synthetic Physical GPU Adapter",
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
        "enumeratorPrefix": "PCI",
        "hardwareIds": ["PCI\\VEN_144D&DEV_A808"],
        "compatibleIds": [],
        "serviceName": "stornvme",
        "classGuid": "{4d36e97b-e325-11ce-bfc1-08002be10318}",
        "busType": "NVMe",
        "hasIndependentPhysicalAnchor": false,
        "parentInstancePath": "PCI\\VEN_8086&DEV_0001\\SYNTH_ROOT",
        "childDeviceIds": [],
        "deviceClass": "SCSIAdapter",
        "name": "Synthetic Unanchored NVMe Controller",
        "deviceOrigin": "BusReportedHardware",
        "presenceBucket": "PresentBusReportedHardware",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": null,
        "problemCode": 0,
        "driverRefId": "drv-synth-nvme",
        "collectionStatus": "Partial",
        "diagnosticFinding": "Unavailable",
        "validityStatus": "Unverified",
        "warnings": ["BusHeuristicOnlyWithoutPhysicalAnchor", "PnP enumeration succeeded; SMART passthrough returned PermissionDenied (Unavailable preserved)"],
        "rawEvidenceRefId": "raw-dev-synth-003"
      },
      {
        "deviceId": "dev-synth-004",
        "instancePath": "SWD\\MSRRAS\\SYNTH_VNIC_01",
        "enumeratorPrefix": "SWD",
        "hardwareIds": ["SWD\\MSRRAS"],
        "compatibleIds": [],
        "serviceName": "msrras",
        "classGuid": "{62f9c741-b25a-46ce-b54c-9bccce08b6f2}",
        "busType": "Software",
        "hasIndependentPhysicalAnchor": false,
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
        "enumeratorPrefix": "USB",
        "hardwareIds": ["USB\\VID_0000&PID_0001"],
        "compatibleIds": [],
        "serviceName": "USBSTOR",
        "classGuid": "{4d36e967-e325-11ce-bfc1-08002be10318}",
        "busType": "USB",
        "hasIndependentPhysicalAnchor": false,
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "DiskDrive",
        "name": "Synthetic Historical USB Drive",
        "deviceOrigin": "BusReportedHardware",
        "presenceBucket": "HistoricalDisconnected",
        "isPresent": false,
        "isHidden": false,
        "isVirtualOrSoftware": null,
        "problemCode": 45,
        "lastRemovalDateUtc": "2026-11-20T08:30:00Z",
        "driverRefId": null,
        "collectionStatus": "Success",
        "diagnosticFinding": "Unknown",
        "validityStatus": "Valid",
        "warnings": ["BusHeuristicOnlyWithoutPhysicalAnchor", "Historical disconnected device (Code 45); excluded from current-device fault counts"],
        "rawEvidenceRefId": "raw-dev-synth-005"
      },
      {
        "deviceId": "dev-synth-006",
        "instancePath": "UNKNOWN_ENUM\\SYNTH_NO_PRESENCE\\0001",
        "enumeratorPrefix": "UNKNOWN_ENUM",
        "hardwareIds": [],
        "compatibleIds": [],
        "serviceName": null,
        "classGuid": null,
        "busType": null,
        "hasIndependentPhysicalAnchor": false,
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
        "enumeratorPrefix": "ACPI",
        "hardwareIds": ["ACPI\\SYNTH_DEV"],
        "compatibleIds": [],
        "serviceName": null,
        "classGuid": "{4d36e97d-e325-11ce-bfc1-08002be10318}",
        "busType": null,
        "hasIndependentPhysicalAnchor": false,
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "System",
        "name": "Synthetic Neutral ACPI Node",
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
        "warnings": ["NoDeterministicOriginSignal: neutral ACPI node without physical/virtual evidence; counted in presentDevicesTotal as PresentUnclassified"],
        "rawEvidenceRefId": "raw-dev-synth-007"
      },
      {
        "deviceId": "dev-synth-008",
        "instancePath": "PCI\\VEN_1AF4&DEV_1050\\SYNTH_VIRTIO_GPU",
        "enumeratorPrefix": "PCI",
        "hardwareIds": ["PCI\\VEN_1AF4&DEV_1050"],
        "compatibleIds": ["PCI\\CC_0300"],
        "serviceName": "viogpudo",
        "classGuid": "{4d36e968-e325-11ce-bfc1-08002be10318}",
        "busType": "PCIe",
        "hasIndependentPhysicalAnchor": false,
        "parentInstancePath": null,
        "childDeviceIds": [],
        "deviceClass": "Display",
        "name": "Synthetic VirtIO Virtual Display Adapter",
        "deviceOrigin": "ConfirmedVirtualOrSoftware",
        "presenceBucket": "PresentVirtualOrLogical",
        "isPresent": true,
        "isHidden": false,
        "isVirtualOrSoftware": true,
        "problemCode": 0,
        "driverRefId": "drv-synth-viogpu",
        "collectionStatus": "Success",
        "diagnosticFinding": "Normal",
        "validityStatus": "Valid",
        "warnings": [],
        "rawEvidenceRefId": "raw-dev-synth-008"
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
    },
    {
      "driverRefId": "drv-synth-viogpu",
      "infName": "synth_viogpu.inf",
      "provider": "Synthetic VirtIO",
      "version": "1.0.0.1",
      "driverDateUtc": "2026-04-01T00:00:00Z",
      "isSigned": true,
      "boundDeviceIds": ["dev-synth-008"]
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
    { "rawEvidenceRefId": "raw-dev-synth-008", "source": "PnpDeviceCollector", "payloadType": "SyntheticPnpRecord" },
    { "rawEvidenceRefId": "raw-bus-synth-001", "source": "InterfaceAndBusCollector", "payloadType": "SyntheticBusRecord" },
    { "rawEvidenceRefId": "raw-sns-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticSensorRecord" },
    { "rawEvidenceRefId": "raw-stor-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticStorageGap" }
  ],
  "completeness": {
    "countingMethod": "NormalizedUpperInstancePath_SplitConfirmedPhysicalVsBusHeuristicVsVirtual_ExcludeNonPresentOrUnknownFromCurrentTotal",
    "totalEnumeratedDevices": 8,
    "presentDevicesTotal": 6,
    "presentPhysicalCount": 2,
    "presentBusReportedHardwareCount": 1,
    "presentVirtualCount": 2,
    "presentUnclassifiedCount": 1,
    "nonPresentDevicesTotal": 1,
    "hiddenOrNonPresentCount": 0,
    "historicalDisconnectedCount": 1,
    "unclassifiedNonPresentCount": 0,
    "presenceUnknownCount": 1,
    "deviceCollectionStatusCounts": {
      "Success": 6,
      "Partial": 2,
      "Unsupported": 0,
      "Unavailable": 0,
      "PermissionDenied": 0,
      "Failed": 0,
      "Skipped": 0
    },
    "deviceDiagnosticFindingCounts": {
      "Normal": 3,
      "Warning": 0,
      "Abnormal": 1,
      "CollectionFailed": 0,
      "Unsupported": 0,
      "Unavailable": 1,
      "Unknown": 3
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
      "Unavailable": 1,
      "Unknown": 1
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

- **次版本增量演进（`1.0` → `1.1` → `1.2`）**：仅允许新增可选属性或新枚举扩展项，绝不删除或修改已有字段语义。
- **主版本升级（`2.0`）**：仅在发生结构性破坏变更时递增主版本，并通过 `Core` 中的 `IScanSchemaReader` 兼容读取历史 `1.x` 记录。
- **反序列化容错与契约校验**：JSON 反序列化默认忽略未知新增字段；`ScanReportValidator` 严格校验必填字段、UTC ISO-8601 时间格式、跨对象引用完整性、49 组合法性规则及禁止将密钥/任意命令文本写入 `queryParameters`。

---

## 4. 采集器与 Diagnostics 边界（对应 R2-04 / R3-02）

- **`WinDeviceInspector.Collectors`**：仅依赖 `Core`，内部拆分为 `PnpDeviceCollector`、`DriverCollector`、`HardwareInventoryCollector`、`InterfaceAndBusCollector`、`SensorAndHealthCollector`、`ReliabilityEventCollector` 6 个模块；受控 PS 7 & 5.1 双版本只读 Runner（C-03）；`ReliabilityEventCollector` 空结果默认 `Success + Unknown`（`NoMatchingEventsInQueryWindow`），严禁判 `Normal`。
- **`WinDeviceInspector.Diagnostics`（Phase 3 触发创建）**：仅依赖 `Core`，严禁依赖 `Collectors`、`Persistence` 或 `App`，绝不可能启动扫描或修改系统。

---

## 5. Reporting 与统一报告包架构（对应 R2-05）

- **Phase 1**：仅原始 JSON 导出，暂不创建 `WinDeviceInspector.Reporting`。
- **Phase 4**：`WinDeviceInspector.Reporting` 仅依赖 `Core`（及只读 `Diagnostics` 输出），生成四件套 `完整诊断数据.json` + 11 张表 `设备状态清单.xlsx`（推荐 `ClosedXML`）+ `诊断总览报告.html` + `AI分析说明.md` 并以 BCL `ZipArchive` 打包（不新增未经批准生产依赖）。

---

## 6. 隐私与导出门禁（对应 R2-06）

- 导出前统一提示敏感信息风险；用户取消立即返回 `ExportResult.Canceled`，绝不打开保存框、绝不创建临时文件或写出数据；原始证据默认 100% 保真，脱敏分享副本（Phase 4）独立生成。

---

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01–R3-05 / R4-01–R4-04 / R5-01–R5-04 / R6-01–R6-02 / R7-01 / R8-01–R8-02）

### 7.1 `CollectionCompleteness` 统计口径闭环

- **设备粒度**：`totalEnumeratedDevices == presentDevicesTotal + nonPresentDevicesTotal + presenceUnknownCount`；状态计数之和严格等于 `totalEnumeratedDevices`。
- **类别与传感器粒度**：状态计数之和分别严格等于 `totalCategories` 与 `totalSensorMetrics`。

### 7.2 分阶段可执行测试矩阵（全部采用纯合成数据）

- **Phase 1 创建的测试项目**：`tests/WinDeviceInspector.Core.Tests/`（`net10.0`）与 `tests/WinDeviceInspector.Collectors.Tests/`（`net10.0-windows`）。

| 测试维度 | 所属阶段 | 负责测试项目 | 可执行测试方式与核心验收断言 |
| :--- | :---: | :--- | :--- |
| 启动/首页/读历史不触发采集；取消确认不启动进程；服务层门禁不可绕过 | **Phase 1 必测** | `Core.Tests` | Fake `IDeviceCollector` 调用次数严格为 `0`；无确认令牌直接调编排器必被拦截 |
| **PnP 8 桶分类、`PresenceUnknown` 拆分与去重**（`R3-03` + `R4-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | 重复 `InstancePath` 去重；重叠输入落入 `HistoricalDisconnected`；`isPresent == null` 落入 `PresenceUnknown` 并严禁计入 `presentDevicesTotal` |
| **防误判虚拟化与仿真设备 4 类必测边界**（`R5-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | 虚拟机模拟 PCI、虚拟显示、虚拟磁盘均得 `ConfirmedVirtualOrSoftware`；无物理锚点通用硬件得 `BusReportedHardware`；未知设备得 `OriginUnknown`，绝不误判 `ConfirmedPhysical` |
| **全部 49 种组合校验（15 Allowed / 25 Forbidden / 9 Must Normalize）与互斥上下文**（`R3-05` + `R4-04` + `R5-03` + `R8-01`） | **Phase 1 必测** | `Core.Tests` | `[Theory]` 遍历全部 49 种组合，确认 `(Partial, CollectionFailed/Unavailable/Unsupported)` 合法放行且 `(Partial, Normal)` 需规范化；9 项 `Must Normalize` 两两互斥且永不为 `Normal` |
| **四类 `Success` 混合失败/受限/不支持组合 + 独立语义无损性断言 + 数学性质复验**（`R8-01` + `R8-02`） | **Phase 1 必测** | `Core.Tests` | ① **四类必测混合组合**：<br/>• `Success+Normal+Valid` + `Failed+CollectionFailed+Unverified` → **`Partial + CollectionFailed`**（绝不为 `Unknown` 或 `Normal`）<br/>• `Success+Normal+Valid` + `PermissionDenied+Unavailable+Unverified` → **`Partial + Unavailable`**（绝不为 `Unknown` 或 `Normal`）<br/>• `Success+Normal+Valid` + `Unavailable+Unavailable+Unverified` → **`Partial + Unavailable`**<br/>• `Success+Normal+Valid` + `Unsupported+Unsupported+Unverified` → **`Partial + Unsupported`**<br/>② **独立语义无损性断言（Semantic Losslessness Assertions）**：显式区分“合法性校验”与“无损性校验”——对任意无 `Abnormal`/`Warning`（且无 `Suspect`/`OutOfRange`/`Stale`）的合法输入集，断言输出 `DiagnosticFinding == RankToFinding[maxBaseRank]`，绝不降级为 `Unknown`；③ **高严重度掩盖保真**：`Abnormal`/`Warning` 混入 `CollectionFailed` 时，`DiagnosticFinding` 保留 `Abnormal`/`Warning`，且 `ChildFailureSummary` 精确保留 `CollectionFailedCount >= 1` 与 `HasMaskedFailureUnderHigherSeverity == true`；④ **入口拒绝**：245 种中仅 55 种准入，其余 190 种及 `isExplicitlySkipped=true` 含子项必抛 `ArgumentException`；⑤ **四项数学性质**：在 55 准入域下复验 **封闭性**、**交换律**、**结合律**（扁平 vs 多层嵌套）与 **全排列不变性** |
| **空事件日志、受限通道、窗口无事件与日志保留不足**（`R3-02`） | **Phase 1 必测** / **Phase 3 实测** | `Core.Tests` + `Collectors.Tests` | 空日志与窗口无事件断言 `Success + Unknown`，严禁 `Normal` |
| Schema v1 契约校验、跨引用完整性、未知字段向后兼容、禁写密钥/命令文本 | **Phase 1 必测** | `Core.Tests` | 全引用可解析；8 桶与三粒度闭环恒等式成立 |
| PowerShell 7（`pwsh.exe`）与 Windows PowerShell 5.1（`powershell.exe`）双版本实测 | **Phase 1 必测** | `Collectors.Tests` | 双版本检测、UTF-8、stdout/stderr 分离、超时/取消杀进程树、非管理员降级 |
| 本地历史保存、读取、损坏 JSON 容错、打开历史不采集 | **Phase 1 必测** | `Core.Tests` | 隔离临时目录测试；损坏文件被隔离不崩溃 |
| 原始 JSON 导出前提示（继续 vs 取消路径）与原样保真 | **Phase 1 必测** | `Core.Tests` | 取消时 `SaveDialog` 与 `FileWriter` 调用次数均为 `0` |
| 传感器离群/无效值检测与完整元数据校验 | **Phase 2 必测** | `Core.Tests` + `Collectors.Tests` | `-273°C` 标 `OutOfRange + Warning` |
| SMART / NVMe 能力差异（NVMe/SATA/虚拟盘/无权限降级） | **Phase 2 必测** | `Collectors.Tests` | 权限不足标 `PermissionDenied + Unavailable`，不支持标 `Unsupported` |
| 事件时间线规范化与跨源证据关联（禁启动扫描） | **Phase 3 必测** | `Diagnostics.Tests` | 合成 WHEA/BugCheck/KP41 关联正确；严禁访问 `Collectors` |
| XLSX 11 表行数与 `deviceId` 一致性、HTML 渲染安全、ZIP 四件套完整性、脱敏副本不改原件 | **Phase 4 必测** | `Reporting.Tests` | 11 表齐全、当前设备严格一行、脱敏零修改原始快照 |

---

## 8. C-02（Persistence 边界）与 `.sln` 位置对比（对应 R2-08，待负责人批准）

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R8_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog`（8 桶分类 + 三层证据 `DeviceOriginClassifier`）、`BusReportedHardware` 与 `ConfirmedPhysical` 严格分离、前置 55 合法三元组契约 + 零降级七级无损归约 + `ChildFailureSummary`（L1–L4）、`isExplicitlySkipped` 契约拒绝 + 15/25/9 49 组合 `ScanReportValidator` + 互斥 `StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、扫描与导出门禁、核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 与 9 项互斥上下文、入口 55 准入/190 拒收、独立语义无损性断言、`ChildFailureSummary` 保真、55 域封闭性/结合律/全排列不变性、虚拟 PCI/显示/磁盘防误判与 `BusReportedHardware` 降级、`PresenceUnknown`、Schema v1 闭环、历史容错与导出门禁 |
| `WinDeviceInspector.Collectors.Tests` | Phase 1 | `net10.0-windows` | PnP/ProblemCode 解析、畸形 JSON/stderr、PS 7 & 5.1 双版本集成测试、超时取消杀进程树 |
| `WinDeviceInspector.Diagnostics.Tests` | Phase 3 触发 | `net10.0` | 事件时间线规范化与跨源证据关联单元测试 |
| `WinDeviceInspector.Reporting.Tests` | Phase 4 触发 | `net10.0` | 11 表 XLSX、HTML、四件套 ZIP 完整性及脱敏不改原件单元测试 |

### 8.1 C-02 与 `.sln` 位置对比（保留待负责人批准）

- **C-02（Persistence 边界）**：方案 1（推荐：独立 `WinDeviceInspector.Persistence`）vs 方案 2（备选：并入 `WinDeviceInspector.Core/Persistence/`），待项目负责人批准。
- **`.sln` 位置**：位置 A（推荐：仓库根目录 `WinDeviceInspector.sln`）vs 位置 B（备选：`src/WinDeviceInspector.sln`），待项目负责人批准。

> **审批声明**：上述 **C-02** 与 **`.sln` 位置**均严格留待项目负责人最终批准。本方案仅作技术论证，不构成批准决定，亦未启动阶段 B。
