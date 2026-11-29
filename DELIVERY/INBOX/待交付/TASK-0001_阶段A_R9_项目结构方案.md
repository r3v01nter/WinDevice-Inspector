# TASK-0001 阶段 A｜R9 项目结构方案（完整设备诊断演进基线 — 最终收口版）

- **任务编号**：TASK-0001（阶段 A — R9 架构方案最终定点返修）
- **方案状态**：待最终独立审查与项目负责人批准（仅文档修订与任务中心追溯同步，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 基准分支与远端最新 `main` HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - R8 修订底稿来源：`delivery/TASK-0001-R8 @ 9d5c164b01435c0c91601ba12b60faab3d4f6e62`
  - 前置审查依据：[REV-TASK-0001-R8 独立审查报告](../../../docs/reviews/TASK-0001_阶段A_R8_独立审查报告.md)（`R8-AUDIT-01`、`R8-AUDIT-02`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)、[docs/tasks/TASK-0001_阶段A_R9_返修任务书.md](../../../docs/tasks/TASK-0001_阶段A_R9_返修任务书.md)
- **范围边界声明**：本方案在 R8 基础上**仅针对 `R9-01`（`CollectionStatus` 运算符 `⊕` 完整算法、49 格 7×7 运算表、四类边界语义及半格证明）与 `R9-02`（`ChildFailureSummary` 叶子初始化、防重复计数合并、`Partial` 缺嵌套摘要拒绝、`HasMaskedFailureUnderHigherSeverity` 纯函数无损重算及 3/4 层嵌套与全排列测试）进行定点修订**（任务中心追溯链同步在 `docs/reviews/`、`docs/tasks/` 与 `docs/任务中心/` 完成），保留 R8 全部已通过章节，**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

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
   - **层级 1（强虚拟/软件确认证据 `hasStrongVirtualEvidence`）**：命中 `KnownVirtualEnumerators`、`ROOT\*`/`SWD\*`/`VMBUS\*`/`MS_*`/`*VIRTUAL*`/`LOOPBACK`/`QEMU*`/`VBOX*`/`VMWARE*`、虚拟化 PCI Vendor ID（`VEN_15AD`/`VEN_80EE`/`VEN_1414`/`VEN_1AF4`/`VEN_1B36`/`VEN_1234`/`VEN_5853`）、`KnownVirtualServices`、`KnownVirtualClassGuids` 或 `KnownVirtualBusTypes`。
   - **层级 2（独立物理实体证据 `hasIndependentPhysicalAnchor`）**：`IsVirtualMachineGuest == false && HasVerifiedPhysicalSlotOrFirmwareAnchor == true`（仅凭用户态只读 `Get-CimInstance`/PnP 字段永不满足）。
   - **层级 3（总线/类别启发式特征 `hasBusHeuristicSignal`）**：命中 `KnownPhysicalEnumerators`、标准总线 ID 格式、`KnownPhysicalServices`、`KnownPhysicalClassGuids` 或 `KnownPhysicalBusTypes`。
   - **6 步判定顺序**：① `isGateBlocked` → `OriginUnknown`；② `hasStrongVirtualEvidence && hasIndependentPhysicalAnchor` → `OriginUnknown`；③ `hasStrongVirtualEvidence` → `ConfirmedVirtualOrSoftware`；④ `hasIndependentPhysicalAnchor` → `ConfirmedPhysical`；⑤ `hasBusHeuristicSignal` → `BusReportedHardware`；⑥ 零有效信号 → `OriginUnknown`。

### 1.2 确定性 8 桶分类决策树

| 优先级 | 目标分类桶（`DevicePresenceBucket`） | 确定性判定条件（严格按序求值，命中即终止） | 是否计入 `presentDevicesTotal` | 完整性归属与防误报规则 |
| :---: | :--- | :--- | :---: | :--- |
| **1** | **`PresenceUnknown`** | `isPresent == null` | **严禁计入** | 计入 `totalEnumeratedDevices` 与独立 `presenceUnknownCount`；不混入当前或非在位计数 |
| **2** | `PresentPhysical` | `isPresent == true` 且 `deviceOrigin == ConfirmedPhysical` | **计入** | 仅限通过层级 2 物理锚点验证的设备 |
| **3** | `PresentBusReportedHardware` | `isPresent == true` 且 `deviceOrigin == BusReportedHardware` | **计入总数，单列子计数** | 仅表示按总线启发式上报，绝不冒充 `ConfirmedPhysical` |
| **4** | `PresentVirtualOrLogical` | `isPresent == true` 且 `deviceOrigin == ConfirmedVirtualOrSoftware` | **计入总数，单列子计数** | 涵盖 `ROOT\`/`SWD\` 及 VirtIO/VMware/VBox/Hyper-V 模拟设备 |
| **5** | `PresentUnclassified` | `isPresent == true` 且 `deviceOrigin == OriginUnknown` | **计入总数，单列子计数** | 冲突、缺证据或零信号设备；保留原始字段与警告 |
| **6** | `HistoricalDisconnected` | `isPresent == false` 且（`problemCode == 45` OR `lastRemovalDateUtc != null` OR（`lastArrivalDateUtc != null` 且非 `ROOT\`/`SWD\`）） | **不计入** | 优先于 `HiddenOrNonPresent`；绝不因 `Code 45` 触发当前 `Abnormal` |
| **7** | `HiddenOrNonPresent` | `isPresent == false` 且未命中第 6 步，且（`isHidden == true` OR 属 `ROOT\`/`SWD\`） | **不计入** | 归入“隐藏与历史设备”视图/工作表 |
| **8** | `UnclassifiedNonPresent` | `isPresent == false` 且不满足第 6、7 步 | **不计入** | 计入 `unclassifiedNonPresentCount` 与 `nonPresentDevicesTotal` |

### 1.3 逐设备字段落位（`Core/Contracts/Devices/DeviceRecord.cs`）

- 涵盖 `deviceId`、`instancePath`、`parentInstancePath`、`childDeviceIds[]`、6 项来源输入与 `hasIndependentPhysicalAnchor`、`deviceClass`、`name`、`friendlyName`、`manufacturer`、`isPresent`、`isHidden`、`deviceOrigin`、`isVirtualOrSoftware`、`presenceBucket`、`pnpStatus`、`problemCode`、`problemDescription`、`lastArrivalDateUtc`、`lastRemovalDateUtc`、`driverRefId`、`collectionStatus`、`diagnosticFinding`、`validityStatus`、`warnings[]`、`childFailureSummary`（复合设备可选）、`rawEvidenceRefId`。

---

## 2. 双轴模型、`⊕` 完整算法与 49 格表、`ChildFailureSummary` 递归归约与 7×7 矩阵（对应 R2-02–R9-02）

### 2.1 三组正交枚举与聚合输入/输出契约（定义于 `Core/Contracts/Status/`）

1. **轴一：`CollectionStatus`（7 态）**：`Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
2. **轴二：`DiagnosticFinding`（7 态）**：`Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
3. **辅助轴：`DataValidityStatus`（5 态）**：`Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`
4. **聚合输入子项记录与输出契约（`ChildFailureSummary` 字段严格对齐 `R9-02`）**：
   ```csharp
   public sealed record ChildFailureSummary(
       int SuccessCount,
       int FailedCount,
       int PermissionDeniedCount,
       int UnavailableCount,
       int UnsupportedCount,
       int SkippedCount,
       int TotalLeafCount,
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

### 2.2 空事件查询语义与 `Normal` 正向成立条件（对应 `R3-02`）

- `ReliabilityEventCollector` 空结果默认 `Success` + `Valid` + **`Unknown`**（`NoMatchingEventsInQueryWindow`），严禁判 `Normal`；日志保留短于窗口标 `Suspect`/`Stale` + `Unknown`；无权限标 `PermissionDenied` + `Unavailable`。
- `Normal` 仅在设备在位、全部子源 `Success`、`ProblemCode == 0`、驱动正常、全部子项 `DataValidityStatus == Valid` 且无 `Abnormal`/`Warning` 时成立。

### 2.3 `CollectionStatus` 运算符 `⊕` 完整定义、49 格表与边界语义（对应 `R9-01`）

#### 2.3.1 `a ⊕ b` 完整确定性算法与全序优先级
1. **5 态非成功/非部分全序优先级（`NonSuccessRank`）**：
   `Failed (5) > PermissionDenied (4) > Unavailable (3) > Unsupported (2) > Skipped (1)`
2. **二元运算符 `a ⊕ b` 的全部 4 条封闭规则（互斥且完备）**：
   - **规则 1（幂等性）**：若 `a == b`，则 `a ⊕ b = a`；
   - **规则 2（顶元吸收）**：否则若 `a == Partial || b == Partial`，则 `a ⊕ b = Partial`；
   - **规则 3（成功与非成功混合）**：否则若 `a == Success || b == Success`（因规则 1 已排除双方同为 `Success`，此时必为一方 `Success`、另一方非 `Success`），则 `a ⊕ b = Partial`；
   - **规则 4（非成功两两混合）**：否则 `a, b ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` 且 `a != b`，取 `NonSuccessRank` 较高者（`NonSuccessRank(a) > NonSuccessRank(b) ? a : b`）。

#### 2.3.2 完整 7×7 两两组合运算表（49 格全填，无省略）

| `a \ b` | `Success` | `Partial` | `Failed` | `PermissionDenied` | `Unavailable` | `Unsupported` | `Skipped` |
| :--- | :---: | :---: | :---: | :---: | :---: | :---: | :---: |
| **`Success`** | `Success` | `Partial` | `Partial` | `Partial` | `Partial` | `Partial` | `Partial` |
| **`Partial`** | `Partial` | `Partial` | `Partial` | `Partial` | `Partial` | `Partial` | `Partial` |
| **`Failed`** | `Partial` | `Partial` | `Failed` | `Failed` | `Failed` | `Failed` | `Failed` |
| **`PermissionDenied`** | `Partial` | `Partial` | `Failed` | `PermissionDenied` | `PermissionDenied` | `PermissionDenied` | `PermissionDenied` |
| **`Unavailable`** | `Partial` | `Partial` | `Failed` | `PermissionDenied` | `Unavailable` | `Unavailable` | `Unavailable` |
| **`Unsupported`** | `Partial` | `Partial` | `Failed` | `PermissionDenied` | `Unavailable` | `Unsupported` | `Unsupported` |
| **`Skipped`** | `Partial` | `Partial` | `Failed` | `PermissionDenied` | `Unavailable` | `Unsupported` | `Skipped` |

#### 2.3.3 `CollectionStatus` 集合聚合的四类边界语义（与 R5-04 严格一致）
1. **空集合（`children.Count == 0`）**：
   - 当 `isExplicitlySkipped == true` 时：返回 `CollectionStatus = Skipped`（`DiagnosticFinding = Unknown`、`DataValidityStatus = Unverified`、`SkippedCount = 1, TotalLeafCount = 1`）；
   - 当 `isExplicitlySkipped == false` 时：**立即抛出契约异常 `ArgumentException("EmptyAggregationChildrenWithoutExplicitSkip")`**，绝不返回 `Success`。
2. **单元素（`children.Count == 1`）**：通过前置契约校验后，原样返回唯一子项 `children[0].CollectionStatus`。
3. **多元素（`children.Count >= 2`）**：对已校验子项的 `CollectionStatus` 依次执行左折叠 `children.Select(c => c.CollectionStatus).Aggregate((a, b) => a ⊕ b)`。
4. **嵌套聚合**：多层嵌套直接以子聚合结果 `AggregationResult.CollectionStatus` 作为上级 `ChildStatusEntry.CollectionStatus` 参与上层 `⊕` 折叠。

#### 2.3.4 `⊕` 构成有顶元半格的数学证明（封闭性、幂等性、交换律、结合律）
设集合 $S = \{\text{Success}, \text{Partial}, \text{Failed}, \text{PermissionDenied}, \text{Unavailable}, \text{Unsupported}, \text{Skipped}\}$：
1. **封闭性**：4 条规则覆盖 $S \times S$ 全部 49 个有序对，输出值均属于 $S$；在 55 准入域与 15/25/9 矩阵下，当 `aggCs == Success` 时必全子项为 `Success`；当 `aggCs == Partial` 时必含 `Partial` 或 `Success + 非Success`（`EffectiveRank >= 1`，永不落入 `Partial + Normal`）；当 `aggCs` 属 5 态非成功时，全子项属非成功且 `NonSuccessRank` 与 `BaseRank` 同序。故与 55 准入域及 15/25/9 矩阵 **零冲突**。
2. **幂等性与交换律**：由规则 1 得 $x \oplus x = x$；规则 2–4 对 $a, b$ 完全对称，故 $a \oplus b = b \oplus a$（上表主对角线对称）。
3. **结合律（$(a \oplus b) \oplus c = a \oplus (b \oplus c)$，全 $7^3 = 343$ 组无反例）**：
   - **情况 1（$\{a, b, c\}$ 中含 `Partial`）**：由规则 2，任意出现 `Partial` 的嵌套均立即吸收为 `Partial`，两边结果均为 `Partial`。
   - **情况 2（不含 `Partial`，且 $\{a, b, c\}$ 中同时含 `Success` 与至少 1 个非 `Success`）**：
     - 若 $a, b$ 含 `Success` 与非 `Success`，则 $a \oplus b = \text{Partial}$，再与 $c$ 运算仍为 `Partial`；
     - 若 $a = b = \text{Success}$ 且 $c \neq \text{Success}$，则 $(a \oplus b) \oplus c = \text{Success} \oplus c = \text{Partial}$，且 $a \oplus (b \oplus c) = \text{Success} \oplus \text{Partial} = \text{Partial}$；
     - 若 $a, b \neq \text{Success}$ 且 $c = \text{Success}$，则 $a \oplus b$ 仍属非 `Success`（规则 4 封闭于 5 态子集），故 $(a \oplus b) \oplus \text{Success} = \text{Partial}$，且 $a \oplus (b \oplus \text{Success}) = a \oplus \text{Partial} = \text{Partial}$。两边恒为 `Partial`。
   - **情况 3（全为 `Success`）**：由幂等性两边均为 `Success`。
   - **情况 4（$a, b, c$ 全属 5 态非成功全序集）**：由规则 4，$x \oplus y = \arg\max_{\text{NonSuccessRank}}(x, y)$，全序最大值运算符满足 $(a \oplus b) \oplus c = a \oplus (b \oplus c) = \arg\max(a, b, c)$。
   综上，$(S, \oplus)$ 为以 `Partial` 为顶元（吸收元）的有限交换结合幂等半格（Join-Semilattice）。

---

### 2.4 `ChildFailureSummary` 完整递归归约、防重边界与七级无损聚合（对应 `R8-01` / `R8-02` / `R9-02`）

#### 2.4.1 前置合法性契约（Pre-Aggregation Contract — 严格拒绝规则）
聚合入口在执行归约前对集合与每个子项 `c` 执行以下 5 条强校验，违规立即抛出 `ArgumentException`：
1. **空集合非显式跳过**：`!isExplicitlySkipped && children.Count == 0` → `ArgumentException("EmptyAggregationChildrenWithoutExplicitSkip")`。
2. **显式跳过含子项冲突**：`isExplicitlySkipped && children.Count > 0` → `ArgumentException("ConflictingSkipFlagWithExecutedChildren")`。
3. **7×7 合法组合（55 准入域）**：`(c.CollectionStatus, c.DiagnosticFinding)` 必须属于第 2.6 节 **15 种 `Allowed`** 之一，否则抛 `ArgumentException("InvalidOrUnnormalizedChildEntry")`。
4. **非成功采集有效性**：`c.CollectionStatus ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` 时，`c.DataValidityStatus` 必须为 `Unverified`，否则抛 `ArgumentException("NonSuccessCollectionStatusRequiresUnverifiedValidity")`。
5. **`Partial` 与 `NestedFailureSummary` 严格契约（`R9-02` 项 2，选定严格拒绝规则）**：
   - **`CollectionStatus.Partial` 只能由复合聚合节点产生，必须携带非空 `c.NestedFailureSummary`**；若 `c.CollectionStatus == CollectionStatus.Partial && c.NestedFailureSummary == null`，入口**立即抛出 `ArgumentException("PartialChildRequiresNonNullNestedFailureSummary")`**（绝不猜算或赋虚拟计数）；
   - 若 `c.NestedFailureSummary != null`，强制校验内部计数自洽：`s.TotalLeafCount >= 1` 且 `s.TotalLeafCount == s.SuccessCount + s.FailedCount + s.PermissionDeniedCount + s.UnavailableCount + s.UnsupportedCount + s.SkippedCount`（及非负校验），否则抛出 `ArgumentException("InvalidNestedFailureSummaryCounts")`。

#### 2.4.2 叶子节点初始化与防重复计数父节点合并规则（`R9-02` 项 1–2）
1. **叶子节点初始化函数 `InitLeafSummary(CollectionStatus cs)`**（当 `c.NestedFailureSummary == null` 时调用，此时由前置契约保证 `cs != Partial`）：
   - `Success` → `(1, 0, 0, 0, 0, 0, TotalLeafCount: 1, false)`
   - `Failed` → `(0, 1, 0, 0, 0, 0, TotalLeafCount: 1, false)`
   - `PermissionDenied` → `(0, 0, 1, 0, 0, 0, TotalLeafCount: 1, false)`
   - `Unavailable` → `(0, 0, 0, 1, 0, 0, TotalLeafCount: 1, false)`
   - `Unsupported` → `(0, 0, 0, 0, 1, 0, TotalLeafCount: 1, false)`
   - `Skipped` → `(0, 0, 0, 0, 0, 1, TotalLeafCount: 1, false)`
2. **防重复计数父节点合并规则（`ExtractCountVector(c)`）**：
   - 若 `c.NestedFailureSummary != null`：**仅提取并逐分量累加 `c.NestedFailureSummary` 中的 6 个叶子计数及 `TotalLeafCount`，严禁再将 `c` 自身的 `c.CollectionStatus` 计为 1 次**；
   - 若 `c.NestedFailureSummary == null`：先调用 `InitLeafSummary(c.CollectionStatus)` 初始化为单叶向量再累加。

#### 2.4.3 诊断严重度无损归约与 `HasMaskedFailureUnderHigherSeverity` 纯函数无损重算（`R9-02` 项 3）
1. **七级诊断秩双射（`BaseRank` ↔ `RankToFinding`）**：`Abnormal (6)` > `Warning (5)` > `CollectionFailed (4)` > `Unavailable (3)` > `Unsupported (2)` > `Unknown (1)` > `Normal (0)`。
2. **有效性下限秩**：`OutOfRange / Suspect / Stale` → `5`；`Unverified` → `1`；`Valid` → `0`。
3. **主聚合结果计算**：
   - `aggCs = children.Select(c => c.CollectionStatus).Aggregate((a, b) => a ⊕ b)`
   - `maxRank = max_{c ∈ children} max(BaseRank(c.DiagnosticFinding), ValidityFloorRank(c.DataValidityStatus))`
   - `aggDf = RankToFinding[maxRank]`（无条件 1-to-1 无损反查）
   - `worstValidity = max_{c ∈ children}`（`OutOfRange(4) > Suspect(3) > Stale(2) > Unverified(1) > Valid(0)`）
   - `warnings = SortedSet<string>` 去重排序并集
   - `summedCounts` = 对所有直接子项 `ExtractCountVector(c)` 按整数加法累加
4. **`HasMaskedFailureUnderHigherSeverity` 纯函数确定性重算（不依赖跨层 `OR` 传播）**：
   - 在每一层归约结束时，根据本层最终 `aggDf` 与累加后的 `summedCounts` **纯函数重算**：
     ```text
     maxFailureRankInSummary =
         if summedCounts.FailedCount > 0                                    then 4
         else if summedCounts.PermissionDeniedCount > 0
              || summedCounts.UnavailableCount > 0                          then 3
         else if summedCounts.UnsupportedCount > 0                          then 2
         else                                                                    0

     hasMasked = (maxFailureRankInSummary > 0) && (BaseRank(aggDf) > maxFailureRankInSummary)
     ```
   - **典型判定示例**：
     - `Success+Abnormal`（6）混合 `Failed`（`FailedCount=1` → 秩 4）：`6 > 4` → **`true`**；
     - `Success+Warning`（5）混合 `Unsupported`（`UnsupportedCount=1` → 秩 2）：`5 > 2` → **`true`**；
     - `Success+Normal`（0）混合 `Failed`（`aggDf = CollectionFailed`[4]，秩 4）：`4 > 4` 不成立 → **`false`**（未发生掩盖，因 `CollectionFailed` 已直接作为主结论透出）；
     - 3 层/4 层嵌套中：即使某深层子树出现掩盖（局部 `true`）或未掩盖（局部 `false`），在父层重算时只读取 `summedCounts` 与父层最终 `aggDf`，**绝不发生跨层布尔传播失真**！

#### 2.4.4 任意多层嵌套 vs 扁平聚合恒等证明（`R9-02` 项 3）
因：① 仅在唯一叶子层产生一次单叶计数向量，中间复合层严格只传递其 `NestedFailureSummary` 而不重复计数，整数加法满足交换律与结合律，故**任意 3 层、4 层嵌套分组树后的 `summedCounts`（含 `TotalLeafCount`）与将全部叶子扁平归约的结果数学上严格相等**；② `aggDf` 与 `aggCs`、`worstValidity` 均由结合交换运算 `max` 与 `⊕` 决定；③ `HasMaskedFailureUnderHigherSeverity` 是 `(aggDf, summedCounts)` 的纯函数。因此**任意树形分层与扁平聚合及任意子项排列在 `AggregationResult` 的全部字段上 100% 严格相等**。

### 2.5 `StatusNormalizer` 上下文契约与全部 9 项严格互斥分支（对应 `R5-03`）

- 维持 R5–R8 第 2.4 节完全互斥设计：`StatusNormalizationContext` 含 `reasonCode`、`sourceType`、`recordCount`、`isQueryEmpty`、`exceptionCategory`、`dataValidityStatus`；全部 9 项 `Must Normalize` 均具备两两互斥正常分支、缺失上下文分支与冲突安全降级分支，永不输出 `Normal`。

### 2.6 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05` / `R8-01`）

`ScanReportValidator` 与 `StatusNormalizer` 对 `CollectionStatus`（7 态）× `DiagnosticFinding`（7 态）全部 **49 种组合**执行确定性判定：**Allowed（15 种）**、**Forbidden（25 种）**、**Must Normalize（9 种）**（$15 + 25 + 9 = 49$）：

| `CollectionStatus` \ `DiagnosticFinding` | `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown` |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`Success`** | **Allowed**<br/>（仅限全 `Valid` 正向健康证据） | **Allowed**<br/>（如 `Code 22` 或非 `Valid` 警示） | **Allowed**<br/>（如 `Code 43`、WHEA 致命错） | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（见 2.5 节项 #1：互斥分流） | **Allowed**<br/>（如空事件查询 `NoMatchingEventsInQueryWindow`） |
| **`Partial`** | **Must Normalize**<br/>（见 2.5 节项 #2 → `Partial+Unknown`） | **Allowed**<br/>（成功子项含 `Warning`/非 `Valid`） | **Allowed**<br/>（成功子项含 `Abnormal`） | **Allowed**<br/>（部分成功+子项采集失败） | **Allowed**<br/>（部分成功+子项不支持） | **Allowed**<br/>（部分成功+子项受限/不可用） | **Allowed**<br/>（部分成功+跳过/未决） |
| **`Unsupported`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #3 → `Unsupported+Unsupported`） | **Must Normalize**<br/>（项 #4 → `Unsupported+Unsupported`） |
| **`Unavailable`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #5 → `Unavailable+Unavailable`） |
| **`PermissionDenied`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Must Normalize**<br/>（项 #6 → `PermissionDenied+Unavailable`） |
| **`Failed`** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed** | **Forbidden** | **Must Normalize**<br/>（项 #7 → `Failed+CollectionFailed`） | **Must Normalize**<br/>（项 #8 → `Failed+CollectionFailed`） |
| **`Skipped`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Must Normalize**<br/>（项 #9 → `Skipped+Unknown`） | **Allowed** |

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01 / R4-02 / R5-02 / R6-01 / R8-01 / R9-02）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）与 R8 结构一致，复合设备（`dev-synth-003`、`dev-synth-006`）与类别（`categories[0..1]`）均按第 2.4 节 `ChildFailureSummary` 完整Schema（`successCount`, `failedCount`, `permissionDeniedCount`, `unavailableCount`, `unsupportedCount`, `skippedCount`, `totalLeafCount`, `hasMaskedFailureUnderHigherSeverity`）严格对账。

### 3.2 纯合成数据示例（覆盖 8 桶、防误判、`Partial + Unavailable`、`ChildFailureSummary` 跨层严格累加与全引用/计数闭环）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000009",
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
        "successCount": 8,
        "failedCount": 0,
        "permissionDeniedCount": 1,
        "unavailableCount": 0,
        "unsupportedCount": 0,
        "skippedCount": 1,
        "totalLeafCount": 10,
        "hasMaskedFailureUnderHigherSeverity": true
      },
      "warnings": ["Partial: 8 devices aggregated from 10 leaves (dev-synth-003 PermissionDenied masked under Abnormal)"]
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
      "queryResultMetadata": { "succeededTargets": 1, "deniedTargets": 1 },
      "childFailureSummary": {
        "successCount": 1,
        "failedCount": 0,
        "permissionDeniedCount": 1,
        "unavailableCount": 0,
        "unsupportedCount": 0,
        "skippedCount": 0,
        "totalLeafCount": 2,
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
      "childFailureSummary": {
        "successCount": 1,
        "failedCount": 0,
        "permissionDeniedCount": 0,
        "unavailableCount": 0,
        "unsupportedCount": 0,
        "skippedCount": 0,
        "totalLeafCount": 1,
        "hasMaskedFailureUnderHigherSeverity": false
      },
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
        "childFailureSummary": {
          "successCount": 1,
          "failedCount": 0,
          "permissionDeniedCount": 1,
          "unavailableCount": 0,
          "unsupportedCount": 0,
          "skippedCount": 0,
          "totalLeafCount": 2,
          "hasMaskedFailureUnderHigherSeverity": false
        },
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
        "childFailureSummary": {
          "successCount": 1,
          "failedCount": 0,
          "permissionDeniedCount": 0,
          "unavailableCount": 0,
          "unsupportedCount": 0,
          "skippedCount": 1,
          "totalLeafCount": 2,
          "hasMaskedFailureUnderHigherSeverity": false
        },
        "warnings": ["MissingPresenceMetadata: isPresent is null despite ProblemCode 45; excluded from presentDevicesTotal", "InsufficientOriginMetadata", "Presence property probe Skipped"],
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

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01–R9-02）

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
| **全部 49 种组合校验（15/25/9）与互斥上下文**（`R3-05` + `R4-04` + `R5-03` + `R8-01`） | **Phase 1 必测** | `Core.Tests` | `[Theory]` 遍历全部 49 种组合；9 项 `Must Normalize` 两两互斥且永不为 `Normal` |
| **`⊕` 七态运算符 49 格全表、空/单/多/嵌套与 343 组结合律**（`R9-01`） | **Phase 1 必测** | `Core.Tests` | ① `[Theory]` 遍历第 2.3.2 节全部 **49 格** `a ⊕ b` 与表 100% 一致（含 `Success⊕Partial=Partial`、`Partial⊕Failed=Partial`、`PermissionDenied⊕Unavailable=PermissionDenied`、`Skipped⊕x=x`）；② `children=[]` 且 `!isExplicitlySkipped` 抛 `ArgumentException`，`isExplicitlySkipped=true` 返 `Skipped`；③ 全 $7^3 = 343$ 组三元组验证 $(a \oplus b) \oplus c == a \oplus (b \oplus c)$ 与 $a \oplus b == b \oplus a$ |
| **四类混合无损断言、`ChildFailureSummary` 防重与 3/4 层嵌套 vs 扁平全排列测试**（`R8-02` + `R9-02`） | **Phase 1 必测** | `Core.Tests` | ① **入口拒绝测试**：55 准入 / 190 拒收；`Partial` 缺 `NestedFailureSummary` 抛 `ArgumentException("PartialChildRequiresNonNullNestedFailureSummary")`；非空子项+`isExplicitlySkipped=true` 抛 `ArgumentException`；② **语义无损性断言**：四类 `Success` 混合失败/受限/不支持组合输出精确保留 `CollectionFailed`/`Unavailable`/`Unsupported`；③ **3 层嵌套混合测试**（`L1→L2→L3`：含深层 `Failed` + `PermissionDenied` + `Unsupported` 被上层 `Abnormal` 掩盖，以及另一组无掩盖仅 `CollectionFailed` 对照组）；④ **4 层嵌套混合测试**（`L1→L2→L3→L4`：多叶子跨 4 层分组，含 `Warning`/`Suspect` 掩盖 `Unsupported` 与无掩盖对照组）；⑤ 断言 3 层/4 层嵌套、扁平归约及全部子项排列（`Permutations`）在 `CollectionStatus`、`DiagnosticFinding`、`DataValidityStatus`、`SuccessCount`..`TotalLeafCount`（绝不重复计数复合节点）及 `HasMaskedFailureUnderHigherSeverity`（纯函数重算，绝不跨层失真传播）上 **100% 严格相等** |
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

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R9_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog`（8 桶分类 + 三层证据 `DeviceOriginClassifier`）、`BusReportedHardware` 与 `ConfirmedPhysical` 严格分离、完整 `⊕` 半格算子、55 准入三元组契约 + 零降级七级无损归约 + `ChildFailureSummary` 防重递归归约、`HasMaskedFailureUnderHigherSeverity` 纯函数重算、15/25/9 49 组合 `ScanReportValidator` + 互斥 `StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、门禁与核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 与互斥上下文、343 组 `⊕` 半格校验、55 准入 / `Partial` 缺嵌套摘要拒收、独立语义无损性断言、`ChildFailureSummary` 3/4 层嵌套 vs 扁平全排列测试、虚拟设备防误判、`PresenceUnknown`、Schema v1 闭环、历史容错与导出门禁 |
| `WinDeviceInspector.Collectors.Tests` | Phase 1 | `net10.0-windows` | PnP/ProblemCode 解析、畸形 JSON/stderr、PS 7 & 5.1 双版本集成测试、超时取消杀进程树 |
| `WinDeviceInspector.Diagnostics.Tests` | Phase 3 触发 | `net10.0` | 事件时间线规范化与跨源证据关联单元测试 |
| `WinDeviceInspector.Reporting.Tests` | Phase 4 触发 | `net10.0` | 11 表 XLSX、HTML、四件套 ZIP 完整性及脱敏不改原件单元测试 |

### 8.1 C-02 与 `.sln` 位置对比（保留待负责人批准）

- **C-02（Persistence 边界）**：方案 1（推荐：独立 `WinDeviceInspector.Persistence`）vs 方案 2（备选：并入 `WinDeviceInspector.Core/Persistence/`），待项目负责人批准。
- **`.sln` 位置**：位置 A（推荐：仓库根目录 `WinDeviceInspector.sln`）vs 位置 B（备选：`src/WinDeviceInspector.sln`），待项目负责人批准。

> **审批声明**：上述 **C-02** 与 **`.sln` 位置**均严格留待项目负责人最终批准。本方案仅作技术论证，不构成批准决定，亦未启动阶段 B。
