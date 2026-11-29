# TASK-0001 阶段 A｜R7 项目结构方案（完整设备诊断演进基线）

- **任务编号**：TASK-0001（阶段 A — R7 架构方案定点返修）
- **方案状态**：待独立审查与项目负责人批准（仅文档修订与任务中心追溯同步，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 基准分支与远端最新 `main` HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - R6 修订底稿来源：`delivery/TASK-0001-R6 @ 5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`
  - 前置审查依据：[REV-TASK-0001-R6 独立审查报告](../../../docs/reviews/TASK-0001_阶段A_R6_独立审查报告.md)（`R6-AUDIT-01` 与 `R6-AUDIT-02`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)、[docs/tasks/TASK-0001_阶段A_R7_返修任务书.md](../../../docs/tasks/TASK-0001_阶段A_R7_返修任务书.md)
- **范围边界声明**：本方案在 R6 基础上**仅针对 `R7-01`（聚合前置合法性契约 + 七级无损 `DiagnosticRank` 归约 + 扁平/分层一致性与封闭性证明）进行定点修订**（`R7-02` 同步在 `docs/reviews/`、`docs/tasks/` 与 `docs/任务中心/` 完成），保留 R6 已通过的 `R6-01` 及全部核心章节，**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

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
   - **层级 1（强虚拟/软件确认证据 `hasStrongVirtualEvidence`）**：命中 `KnownVirtualEnumerators`、或 `(HardwareIds ∪ CompatibleIds)` 含软件/虚拟模式（`ROOT\*`、`SWD\*`、`VMBUS\*`、`MS_*`、`*VIRTUAL*`、`LOOPBACK`、`DISPLAY\DEFAULT_MONITOR`、`QEMU*`、`VBOX*`、`VMWARE*`）及虚拟化厂商 PCI Vendor ID（`VEN_15AD`、`VEN_80EE`、`VEN_1414`、`VEN_1AF4`、`VEN_1B36`、`VEN_1234`、`VEN_5853`）、或 `ServiceName ∈ KnownVirtualServices`（`kdnic`、`tunnel`、`msrras`、`rdpdr`、`BasicDisplay`、`BasicRender`、`CompositeBus`、`swenum`、`vmbus`、`vmbusr`、`vm3dmp`、`vmwgfx`、`VBoxVideo`、`VBoxGuest`、`viostor`、`vioscsi`、`viogpudo`、`netkvm`、`pvscsi`、`vhdmp`、`spacedump`）、或 `ClassGuid ∈ KnownVirtualClassGuids`、或 `BusType ∈ KnownVirtualBusTypes`。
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

## 2. 双轴模型、前置合法性契约、七级无损归约与结合律证明（对应 R2-02 / R2-04 / R2-05 / R3-02 / R3-04 / R3-05 / R4-01 / R4-04 / R5-01 / R5-03 / R5-04 / R6-02 / R7-01）

### 2.1 三组正交枚举与聚合输入契约（定义于 `Core/Contracts/Status/`）

1. **轴一：`CollectionStatus`（7 态）**：`Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
2. **轴二：`DiagnosticFinding`（7 态）**：`Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
3. **辅助轴：`DataValidityStatus`（5 态）**：`Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`
4. **聚合输入子项记录（`ChildStatusEntry`）**：
   ```csharp
   public sealed record ChildStatusEntry(
       CollectionStatus CollectionStatus,
       DiagnosticFinding DiagnosticFinding,
       DataValidityStatus DataValidityStatus,
       IReadOnlyList<string> Warnings);
   ```

### 2.2 空事件查询语义与 `Normal` 正向成立条件（对应 `R3-02`）

- `ReliabilityEventCollector` 空结果默认 `Success` + `Valid` + **`Unknown`**（`NoMatchingEventsInQueryWindow`），严禁判 `Normal`；日志保留短于窗口标 `Suspect`/`Stale` + `Unknown`；无权限标 `PermissionDenied` + `Unavailable`。
- `Normal` 仅在设备在位、全部子源 `Success`、`ProblemCode == 0`、驱动正常、全部子项 `DataValidityStatus == Valid` 且无 `Abnormal`/`Warning` 时成立。

### 2.3 前置合法性契约、七级无损归约与扁平/分层一致证明（对应 `R7-01`）

#### 2.3.1 前置合法性契约（Pre-Aggregation Contract — 入口严格拒绝非法输入）
`AggregateCollectionStatus` 与 `AggregateDiagnosticFinding`（以及统一归约入口 `AggregateEntries(children, isExplicitlySkipped)`）在**入口处**强制执行以下三项前置校验，任何违规立即抛出 `ArgumentException`，**绝不允许非法或未规范化三元组静默进入归约**：

1. **跳过标志互斥契约（`R5-04` 规则 A）**：若 `isExplicitlySkipped == true && children.Count > 0`，立即抛出 `ArgumentException("ConflictingSkipFlagWithExecutedChildren")`。
2. **7×7 合法组合契约（`R7-01` 项 1）**：集合中的每一项 `e` 必须先经 `StatusNormalizer` 规范化，其 `(e.CollectionStatus, e.DiagnosticFinding)` **必须属于第 2.5 节 12 种 `Allowed` 合法组合之一**；若直接传入 `Forbidden` 组合（如 `Success + CollectionFailed`、`Failed + Normal`）或未规范化的 `Must Normalize` 组合（如 `Success + Unavailable`、`Partial + Normal`），入口处**立即抛出 `ArgumentException("InvalidOrUnnormalizedChildEntry")`**。
3. **非成功采集有效性契约（`R7-01` 项 1）**：对于采集未产生有效数据读数的非成功子项（`e.CollectionStatus ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}`），其 `e.DataValidityStatus` **必须为 `Unverified`**（任何非 `Unverified` 的非成功三元组必须先在上游修正或由入口立即抛出 `ArgumentException("NonSuccessCollectionStatusRequiresUnverifiedValidity")` 拒绝）。

> **准入域定义（共 40 种合法三元组 `AdmittedTriples`）**：
> - `Success` × `{Normal, Unknown, Warning, Abnormal}` × `{Valid, Unverified, Stale, Suspect, OutOfRange}`（20 种）
> - `Partial` × `{Unknown, Warning, Abnormal}` × `{Valid, Unverified, Stale, Suspect, OutOfRange}`（15 种）
> - `{Failed+CollectionFailed, PermissionDenied+Unavailable, Unavailable+Unavailable, Unsupported+Unsupported, Skipped+Unknown}` × `{Unverified}`（5 种）
> - 以上合计 **40 种**合法准入三元组；**`Success + CollectionFailed + Valid` 等不在准入域内的输入在入口处即被直接拒绝，绝不会进入归约计算**。

#### 2.3.2 无损七级全序归约（Zero-Loss 7-Level Rank）
废除“将 7 级压缩为 `{0, 1, 5, 6}`”的旧做法，使用严格 1-to-1 全序秩（Rank `0..6`）：

1. **七级诊断秩映射（`BaseRank` 1-to-1 双射，支持无损反查 `RankToFinding`）**：
   - `6` ↔ `Abnormal`
   - `5` ↔ `Warning`
   - `4` ↔ `CollectionFailed`
   - `3` ↔ `Unavailable`
   - `2` ↔ `Unsupported`
   - `1` ↔ `Unknown`
   - `0` ↔ `Normal`
2. **数据有效性最低下限秩（`ValidityFloorRank`）**：
   - `OutOfRange` / `Suspect` / `Stale` → **`5`**（最低抬升至 `Warning`）
   - `Unverified` → **`1`**（最低阻断至 `Unknown`，严禁输出 `Normal`）
   - `Valid` → **`0`**
3. **单子项无损有效秩与合并算子**：
   - 单子项有效秩：**`EffectiveRank(e) = max(BaseRank(e.DiagnosticFinding), ValidityFloorRank(e.DataValidityStatus))`**（取值严格保留全部分级 `0..6`，`CollectionFailed(4)`、`Unavailable(3)`、`Unsupported(2)` 绝不塌缩为 `1`）；
   - **`CollectionStatus` 合并半格算子 `⊕`**：同态合并（`a == b`→`a`；含 `Partial` 或 `Success+非Success`→`Partial`；其余取 `Failed(5) > PermissionDenied(4) > Unavailable(3) > Unsupported(2) > Skipped(1)`）；
   - **最大诊断秩**：`maxRank = max_{e ∈ children} EffectiveRank(e)`；
   - **最差有效性**：`worstValidity = max_{e ∈ children}`（全序 `OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)`）；
   - **聚合警告**：`warnings = SortedSet<string>` 去重排序并集。
4. **最终无损反查与 `Partial` 契约封闭出口（`Finalize`）**：
   - **空集合边界**：`isExplicitlySkipped == true` → `(Skipped, Unknown, Unverified)`；`isExplicitlySkipped == false` → `(Unavailable, Unavailable, Unverified)` + `EmptyAggregationInput`。
   - **非空集合**：
     - 若 `aggCs == Partial` **且** `maxRank <= 4`（例如 `Success+Normal` 与 `Failed+CollectionFailed` 混合得到 `aggCs = Partial`、`maxRank = 4`）：依据 7×7 契约表，`(Partial, CollectionFailed/Unavailable/Unsupported/Normal)` 均属非法，`(Partial, Unknown)` 为唯一合法未决态，故 **`aggDf = Unknown`**（不破坏 `Partial` 语义且保证封闭）；
     - **否则（涵盖全部 `aggCs ∈ {Success, Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` 及 `maxRank >= 5`）**：**严格执行无损 1-to-1 反查 `aggDf = RankToFinding[maxRank]`**：
       - `Failed(5)` + `Unsupported(2)` → `aggCs = Failed`，`maxRank = max(4, 2) = 4` → **`CollectionFailed`**（无损保留 `4`）；
       - `PermissionDenied(3)` + `Skipped(1)` → `aggCs = PermissionDenied`，`maxRank = max(3, 1) = 3` → **`Unavailable`**（无损保留 `3`）；
       - `Unavailable(3)` + `Unsupported(2)` → `aggCs = Unavailable`，`maxRank = max(3, 2) = 3` → **`Unavailable`**（无损保留 `3`）；
       - `Unsupported(2)` + `Skipped(1)` → `aggCs = Unsupported`，`maxRank = max(2, 1) = 2` → **`Unsupported`**（无损保留 `2`，绝不塌缩为 `Unknown`）；
       - `Success` 混合 `Suspect`/`OutOfRange`/`Stale` → `maxRank = 5` → **`Warning`**；
       - `Success` 全 `Normal + Valid` → `maxRank = 0` → **`Normal`**。

#### 2.3.3 扁平聚合与分层聚合一致性（交换律 + 结合律 + 封闭性）数学证明
对于任意合法准入输入集合 $E = \{e_1, e_2, \dots, e_n\} \subseteq \text{AdmittedTriples}$：

1. **封闭性证明（Closure）**：
   - 若 `aggCs == Success`：所有子项均为 `Success`，故 `EffectiveRank(e_i) ∈ {0, 1, 5, 6}`，反查得 `aggDf ∈ {Normal, Unknown, Warning, Abnormal}`，均属 `Allowed` 且进入 40 种准入域；
   - 若 `aggCs == Partial`：`maxRank >= 5` 得 `Warning/Abnormal`，`maxRank <= 4` 收敛为 `Unknown`，故 `(Partial, aggDf) ∈ {(Partial, Unknown), (Partial, Warning), (Partial, Abnormal)} ⊆ Allowed` 且进入准入域；
   - 若 `aggCs ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}`：所有子项均属这五种非成功态（且全为 `Unverified`），`BaseRank` 与 `CS_PRIO` 同构（`Failed↔4, PermissionDenied/Unavailable↔3, Unsupported↔2, Skipped↔1`），`ValidityFloorRank(Unverified) == 1 <= BaseRank`，故 `maxRank` 与 `aggCs` 一一对应到 `{CollectionFailed, Unavailable, Unsupported, Unknown}`，均属 `Allowed` 且 `worstValidity == Unverified`，**100% 仍在 40 种准入域内，绝不会触发上一层入口契约异常**。
2. **交换律证明（Permutation Invariance）**：
   - `⊕`（半格并）、`max(EffectiveRank)`、`max(ValidityOrder)` 及 `SortedSet` 并集均为满足 $f(x, y) = f(y, x)$ 的交换二元算子，故任意排列 $\pi(E)$ 输出严格恒等。
3. **结合律证明（Flat `Agg(e1,e2,e3,e4)` == Hierarchical `Agg(Agg(e1,e2), Agg(e3,e4))`）**：
   - 在 `⊕` 与 `max` 结合律下，中间层摘要 $(cs, maxRank, worstValidity)$ 对平铺归约严格同态；唯一发生值调整的场景是局部子组出现 `cs_A == Partial` 且 `maxRank_A <= 4` 时将 `maxRank_A` 置为 `1`（`Unknown`）。
   - 然而一旦某子组 $A$ 达到 `cs_A == Partial`，由 `Partial ⊕ anything == Partial` 可知整个父集合 $A \cup B$ 的状态必仍为 `Partial`：
     - 若另一子组 $B$ 的 `maxRank_B <= 4`，则无论 `maxRank_A` 保持原值还是已映射为 `1`，合并后的 `max(maxRank_A', maxRank_B) <= 4`，在 `Partial` 出口均一致收敛为 `Unknown`；
     - 若另一子组 $B$ 的 `maxRank_B >= 5`（`Warning` 或 `Abnormal`），则 `max(1, maxRank_B) == max(maxRank_A, maxRank_B) == maxRank_B`，均一致输出 `Warning` 或 `Abnormal`。
   - 综上，**任意分组树与扁平聚合在 `CollectionStatus`、`DiagnosticFinding`、`DataValidityStatus` 与 `Warnings` 上严格恒等**。

#### 2.3.4 关键混合场景唯一确定输出（R6-02 + R7-01 扩展核验）

| 序号 | 混合输入场景 | `CollectionStatus` | 聚合 `DataValidityStatus` | 唯一 `DiagnosticFinding` | 无损秩推导依据 |
| :---: | :--- | :---: | :---: | :---: | :--- |
| **1** | `Suspect + Unverified` | `Success`（或 `Partial`） | `Suspect` | **`Warning`** | `max(5, 1) = 5` → `Warning` |
| **2** | `OutOfRange + Unverified` | `Success`（或 `Partial`） | `OutOfRange` | **`Warning`** | `max(5, 1) = 5` → `Warning` |
| **3** | `Stale + Warning` | `Success`（或 `Partial`） | `Stale` | **`Warning`** | `max(5, 5) = 5` → `Warning` |
| **4** | `Partial + Warning` | **`Partial`** | 视子项取 `max` | **`Warning`** | `maxRank = 5` 保留 `Warning` |
| **5** | `Partial + Unverified + Abnormal` | **`Partial`** | `Unverified` | **`Abnormal`** | `maxRank = 6` 保留 `Abnormal` |
| **6** | `Suspect + OutOfRange + Stale + Unverified` | `Success`（或 `Partial`） | `OutOfRange` | **`Warning`** | `maxRank = 5`，`maxValidity = OutOfRange` |
| **7** | `Failed(CollectionFailed) + Unsupported(Unsupported)` | **`Failed`** | `Unverified` | **`CollectionFailed`** | `max(4, 2) = 4` → 无损反查 `CollectionFailed` |
| **8** | `Unavailable(Unavailable) + Skipped(Unknown)` | **`Unavailable`** | `Unverified` | **`Unavailable`** | `max(3, 1) = 3` → 无损反查 `Unavailable` |
| **9** | `Unsupported(Unsupported) + Skipped(Unknown)` | **`Unsupported`** | `Unverified` | **`Unsupported`** | `max(2, 1) = 2` → 无损反查 `Unsupported`（不塌缩为 `Unknown`） |

### 2.4 `StatusNormalizer` 上下文契约与全部 9 项严格互斥分支（对应 `R5-03`）

- 维持 R5/R6 第 2.4 节完全互斥设计：`StatusNormalizationContext` 含 `reasonCode`、`sourceType`、`recordCount`、`isQueryEmpty`、`exceptionCategory`、`dataValidityStatus`；全部 9 项 `Must Normalize` 均具备两两互斥正常分支（如 `(Success, Unavailable)` 强制绑定 `sourceType == EventLog` vs `sourceType != EventLog`）、缺失上下文分支与冲突安全降级分支，永不输出 `Normal`。

### 2.5 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05`）

- 维持 R5/R6 第 2.5 节完整 7×7 规则表：`Allowed`（12 种）、`Forbidden`（28 种，**聚合入口与 `ScanReportValidator` 均直接拒绝**）、`Must Normalize`（9 种，**须先经 `StatusNormalizer` 规范化；未规范化直接传入聚合函数同样在入口抛 `ArgumentException` 拒绝**）。

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01 / R4-02 / R5-02 / R6-01）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）与 R6 结构完全一致：`deviceCatalog` 嵌套 `devices[]` 与 8 桶 `bucketCounts`；`completeness` 按设备/类别/传感器三种粒度分别统计；每台设备记录 6 个来源输入字段与 `hasIndependentPhysicalAnchor`。

### 3.2 纯合成数据示例（覆盖 8 桶、三层物理/虚拟证据、虚拟 PCI 显示防误判、`Partial`、空事件与全引用/计数闭环）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000007",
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
        "diagnosticFinding": "Unknown",
        "validityStatus": "Unverified",
        "warnings": ["BusHeuristicOnlyWithoutPhysicalAnchor", "PnP enumeration succeeded; SMART passthrough returned PermissionDenied"],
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

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01–R3-05 / R4-01–R4-04 / R5-01–R5-04 / R6-01–R6-02 / R7-01）

### 7.1 `CollectionCompleteness` 统计口径闭环

- **设备粒度**：`totalEnumeratedDevices == presentDevicesTotal + nonPresentDevicesTotal + presenceUnknownCount`；其中 `presentDevicesTotal == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount`，`nonPresentDevicesTotal == hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount`；状态计数之和严格等于 `totalEnumeratedDevices`。
- **类别与传感器粒度**：状态计数之和分别严格等于 `totalCategories` 与 `totalSensorMetrics`。

### 7.2 分阶段可执行测试矩阵（全部采用纯合成数据）

- **Phase 1 创建的测试项目**：`tests/WinDeviceInspector.Core.Tests/`（`net10.0`）与 `tests/WinDeviceInspector.Collectors.Tests/`（`net10.0-windows`）。

| 测试维度 | 所属阶段 | 负责测试项目 | 可执行测试方式与核心验收断言 |
| :--- | :---: | :--- | :--- |
| 启动/首页/读历史不触发采集；取消确认不启动进程；服务层门禁不可绕过 | **Phase 1 必测** | `Core.Tests` | Fake `IDeviceCollector` 调用次数严格为 `0`；无确认令牌直接调编排器必被拦截 |
| **PnP 8 桶分类、`PresenceUnknown` 拆分与去重**（`R3-03` + `R4-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | 重复 `InstancePath` 去重；重叠输入落入 `HistoricalDisconnected`；`isPresent == null` 落入 `PresenceUnknown` 并严禁计入 `presentDevicesTotal` |
| **防误判虚拟化与仿真设备 4 类必测边界**（`R5-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | 虚拟机模拟 PCI（`VEN_1AF4`/`VEN_15AD`）、虚拟显示（`Display` ClassGuid + `BasicDisplay`/`vm3dmp`/`viogpudo`）、虚拟磁盘/SCSI（`viostor`/`pvscsi`/`vhdmp`）均得 `ConfirmedVirtualOrSoftware`；无物理锚点通用硬件得 `BusReportedHardware`；未知设备得 `OriginUnknown`，绝不误判 `ConfirmedPhysical` |
| **全部 49 种组合校验、9 项互斥分支与互斥性自动验证**（`R3-05` + `R4-04` + `R5-03`） | **Phase 1 必测** | `Core.Tests` | `[Theory]` 遍历全部 49 种组合；9 项 `Must Normalize` 两两互斥且永不为 `Normal` |
| **入口非法组合拒收、七级无损归约与扁平/分层结合律测试**（`R7-01` + `R6-02` + `R5-01` + `R5-04`） | **Phase 1 必测** | `Core.Tests` | ① **入口契约拒绝测试**：直接传入 `(Success, CollectionFailed, Valid)`、`(Failed, Normal, Unverified)`、未规范化 `(Partial, Normal, Valid)`、以及非成功状态搭配非 `Unverified` 均必抛 `ArgumentException`；`isExplicitlySkipped=true` 搭配非空子项必抛 `ArgumentException`；② **七级无损级别保留测试**：`CollectionFailed`（`Failed+CollectionFailed+Unverified`）、`Unavailable`（`Unavailable+Unavailable+Unverified`）、`Unsupported`（`Unsupported+Unsupported+Unverified`）分别与 `Unknown`/`Warning`/`Abnormal`/`Normal`/非 `Valid` 混合，证明 `Failed+Unsupported`→`Failed+CollectionFailed`、`Unavailable+Skipped`→`Unavailable+Unavailable`、`Unsupported+Skipped`→`Unsupported+Unsupported` 绝不塌缩为 `Unknown`；③ **6 组混合有效性测试**：覆盖 `Suspect+Unverified`、`OutOfRange+Unverified`、`Stale+Warning`、`Partial+Warning`、`Partial+Unverified+Abnormal`、`Suspect+OutOfRange+Stale+Unverified`；④ **扁平 vs 多层嵌套分组恒等性 + 全排列测试**：对 $\ge 3$ 项与 4 项（24 种排列）混合输入证明 `Agg(e1,e2,e3,e4) == Agg(Agg(e1,e2), Agg(e3,e4))` 且任意中间结果均属 40 种准入合法三元组 |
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

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R7_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog`（8 桶分类 + 三层证据 `DeviceOriginClassifier`）、`BusReportedHardware` 与 `ConfirmedPhysical` 严格分离、前置 40 合法三元组契约校验 + 无损 7 级 `DiagnosticRank` 归约（L1–L4）、`isExplicitlySkipped` 契约拒绝 + 49 组合 `ScanReportValidator` + 互斥 `StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、扫描与导出门禁、核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 与 9 项互斥上下文分支、入口非法三元组拒收、7 级无损归约、扁平 vs 分层结合律/封闭性与全排列不变性、虚拟 PCI/显示/磁盘防误判与 `BusReportedHardware` 降级、`PresenceUnknown` 拆分、空/受限日志、Schema v1 闭环、历史容错与导出取消门禁 |
| `WinDeviceInspector.Collectors.Tests` | Phase 1 | `net10.0-windows` | PnP/ProblemCode 解析、畸形 JSON/stderr、PS 7 & 5.1 双版本集成测试、超时取消杀进程树 |
| `WinDeviceInspector.Diagnostics.Tests` | Phase 3 触发 | `net10.0` | 事件时间线规范化与跨源证据关联单元测试 |
| `WinDeviceInspector.Reporting.Tests` | Phase 4 触发 | `net10.0` | 11 表 XLSX、HTML、四件套 ZIP 完整性及脱敏不改原件单元测试 |

### 8.1 C-02 与 `.sln` 位置对比（保留待负责人批准）

- **C-02（Persistence 边界）**：方案 1（推荐：独立 `WinDeviceInspector.Persistence`）vs 方案 2（备选：并入 `WinDeviceInspector.Core/Persistence/`），待项目负责人批准。
- **`.sln` 位置**：位置 A（推荐：仓库根目录 `WinDeviceInspector.sln`）vs 位置 B（备选：`src/WinDeviceInspector.sln`），待项目负责人批准。

> **审批声明**：上述 **C-02** 与 **`.sln` 位置**均严格留待项目负责人最终批准。本方案仅作技术论证，不构成批准决定，亦未启动阶段 B。
