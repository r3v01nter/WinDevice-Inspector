# TASK-0001 阶段 A｜R6 项目结构方案（完整设备诊断演进基线）

- **任务编号**：TASK-0001（阶段 A — R6 架构方案定点返修）
- **方案状态**：待独立审查与项目负责人批准（仅文档修订与任务中心追溯同步，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 基准分支与远端最新 `main` HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - R5 修订底稿来源：`delivery/TASK-0001-R5 @ 10f28bc974d2d96c80cf2d7425b4d689eab05c8a`
  - 前置审查依据：`REV-TASK-0001-R5`（`R5-AUDIT-01` 至 `R5-AUDIT-03`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)、[docs/tasks/TASK-0001_阶段A_R6_返修任务书.md](../../../docs/tasks/TASK-0001_阶段A_R6_返修任务书.md)
- **范围边界声明**：本方案在 R5 基础上**仅针对 `R6-01`（杜绝虚拟设备误判物理来源）与 `R6-02`（多子项三元有效性聚合与顺序无关性）进行定点返修**（`R6-03` 同步在 `docs/tasks/` 与 `docs/任务中心/` 完成），保留 R5 全部已通过章节，**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

---

## 1. 全量 PnP 设备架构、三层来源证据分级与 8 桶确定性分类（对应 R2-01 / R3-03 / R4-02 / R4-03 / R5-02 / R6-01）

### 1.1 前置去重与 `DeviceOriginClassifier` 三层证据分级算法（对应 `R6-01`）

1. **前置去重规则（`NormalizedUpperInstancePath`）**：
   - 采集到的所有设备记录必须先以 `InstancePath.Trim().ToUpperInvariant()`（规范化大写 `PNPDeviceID`）作为全局唯一去重键合并去重；
   - 若同一 `InstancePath` 在多源枚举中重复出现，保留字段最完整的一条主记录；若存在属性冲突，在 `warnings[]` 中记录 `DuplicateInstancePathMerged`。

2. **严格区分“硬件总线启发式特征”与“独立物理实体确认”（`DeviceOrigin` 四态枚举）**：
   > **核心铁律（`R6-01`）**：`ClassGuid`、`ServiceName`、`BusType`、`PCI\VEN_*` 仅代表系统上报的设备类别、驱动服务或总线挂接启发式特征。虚拟机模拟 PCI 设备、虚拟显示适配器（使用 `Display` 类 GUID）及虚拟磁盘/模拟 SCSI 控制器均可呈现相同字段；**严禁仅凭“未检出虚拟信号 + 具备硬件总线特征”就输出 `ConfirmedPhysical`**。宁可保留 `BusReportedHardware` 或 `OriginUnknown`，也绝不为了提高分类覆盖率而把虚拟设备误判为物理设备。

   - `ConfirmedPhysical`（已确认物理设备，`isVirtualOrSoftware = false`）：**仅当**存在独立物理实体锚点（`hasIndependentPhysicalAnchor == true`）且无强虚拟证据时允许输出；
   - `BusReportedHardware`（总线特征上报设备，`isVirtualOrSoftware = null`）：仅代表系统按硬件总线/类别启发式特征上报，**不代表已证明物理实体**（Windows 用户态只读 PnP 查询无法排除模拟硬件时的保守语义标签）；
   - `ConfirmedVirtualOrSoftware`（已确认软件/虚拟设备，`isVirtualOrSoftware = true`）：命中强虚拟/软件证据且无矛盾独立物理锚点；
   - `OriginUnknown`（无法判断来源，`isVirtualOrSoftware = null`）：缺失前置元数据、强证据与独立锚点冲突、或零有效来源信号。

3. **Windows 原始字段的三层证据分级（`DeviceOriginClassifier.Classify`）**：
   - **输入可观测字段**：
     - 6 项 PnP 来源字段：`HardwareIds`、`CompatibleIds`、`EnumeratorPrefix`、`ServiceName`、`ClassGuid`、`BusType`；
     - 独立物理锚点上下文：`IsVirtualMachineGuest`（`bool?`）、`HasVerifiedPhysicalSlotOrFirmwareAnchor`（`bool`，仅当宿主机非虚拟化来宾且硬件与真实 SMBIOS Type 9 物理插槽/ACPI 固件端口/真实硬件 EDID 或非虚拟化控制器拓扑锚定关联时为 `true`；**Windows 用户态只读 PnP 枚举本身无法单独产生该锚点，缺省为 `false`**）。
   - **前置门禁表达式（公式、文字与第 7.2 节测试 100% 一致）**：
     ```text
     hasAnyDeviceId    = (HardwareIds.Count > 0) || (CompatibleIds.Count > 0)
     hasKnownBusOrEnum = (EnumeratorPrefix ∈ (KnownPhysicalEnumerators ∪ KnownVirtualEnumerators ∪ KnownNeutralEnumerators))
                         || (BusType ∈ (KnownPhysicalBusTypes ∪ KnownVirtualBusTypes))
     isGateBlocked     = !hasAnyDeviceId || !hasKnownBusOrEnum
     ```
     - 其中 `KnownPhysicalEnumerators = {"PCI", "USB", "NVME", "SATA", "IDE", "SCSI", "SAS", "HDAUDIO", "BTH", "BTHLE", "SD", "MONITOR"}`；
     - `KnownVirtualEnumerators = {"ROOT", "SWD", "HTREE", "UMB", "TSBUS", "RDPBUS", "VMBUS"}`；
     - `KnownNeutralEnumerators = {"ACPI"}`；
     - `KnownPhysicalBusTypes = {"PCIe", "PCI", "USB", "NVMe", "SATA", "SAS", "Bluetooth", "HDAudio", "SD", "Thunderbolt"}`；
     - `KnownVirtualBusTypes = {"Virtual", "Software", "VMBus", "TerminalServices", "RootEnumerated"}`。
   - **三层证据独立计算公式**：
     1. **层级 1：强虚拟/软件确认证据（`hasStrongVirtualEvidence`）**（任一命中即 `true`）：
        - `EnumeratorPrefix ∈ KnownVirtualEnumerators`
        - `OR` `(HardwareIds ∪ CompatibleIds)` 任一项匹配软件/虚拟模式（`ROOT\*`、`SWD\*`、`VMBUS\*`、`MS_*`、`*VIRTUAL*`、`LOOPBACK`、`DISPLAY\DEFAULT_MONITOR`、`QEMU*`、`VBOX*`、`VMWARE*`）或已知虚拟化厂商 PCI Vendor ID（VMware `VEN_15AD`、VirtualBox `VEN_80EE`、Hyper-V `VEN_1414`、QEMU/VirtIO `VEN_1AF4` / `VEN_1B36`、QEMU-VGA `VEN_1234`、Xen `VEN_5853`）
        - `OR` `ServiceName ∈ KnownVirtualServices`（`kdnic`、`tunnel`、`msrras`、`rdpdr`、`BasicDisplay`、`BasicRender`、`CompositeBus`、`swenum`、`vmbus`、`vmbusr`、`vm3dmp`、`vmwgfx`、`VBoxVideo`、`VBoxGuest`、`viostor`、`vioscsi`、`viogpudo`、`netkvm`、`pvscsi`、`vhdmp`、`spacedump`，忽略大小写）
        - `OR` `ClassGuid ∈ KnownVirtualClassGuids`（SoftwareDevice `{62f9c741-...}`、SoftwareComponent `{5c4c3332-...}`、PrintQueue `{1ed2bbf9-...}`、AudioEndpoint `{c166523c-...}`）
        - `OR` `BusType ∈ KnownVirtualBusTypes`
     2. **层级 2：独立物理实体证据（`hasIndependentPhysicalAnchor`）**：
        - `IsVirtualMachineGuest == false && HasVerifiedPhysicalSlotOrFirmwareAnchor == true`
        - *说明*：仅凭用户态只读 `Get-CimInstance` / PnP 查询字段**永远无法**满足本层级；任何仅含 `PCI\VEN_*`、`Display` ClassGuid、`ServiceName` 或 `BusType` 的记录均视为 `hasIndependentPhysicalAnchor == false`。
     3. **层级 3：仅总线/类别启发式特征（`hasBusHeuristicSignal`）**（任一命中即 `true`，**绝不单独升级为 `ConfirmedPhysical`**）：
        - `EnumeratorPrefix ∈ KnownPhysicalEnumerators`
        - `OR` `(HardwareIds ∪ CompatibleIds)` 匹配标准总线格式（`PCI\VEN_*`、`PCI\CC_*`、`USB\VID_*`、`USB\CLASS_*`、`NVME\*`、`HDAUDIO\FUNC_*`、`BTHENUM\*`）且未命中层级 1 虚拟化模式
        - `OR` `ServiceName ∈ KnownPhysicalServices`（`pci`、`usbhub3`、`USBXHCI`、`stornvme`、`storahci`、`nvlddmkm`、`amdkmdag`、`HDAudBus`、`BTHUSB`、`USBSTOR`）
        - `OR` `ClassGuid ∈ KnownPhysicalClassGuids`（Display `{4d36e968-...}`、DiskDrive `{4d36e967-...}`、SCSIAdapter `{4d36e97b-...}`、Monitor `{4d36e96e-...}`、USB `{36fc9e60-...}`、Bluetooth `{e0cbf06c-...}`；`Net`/`System` 为中性 GUID 不计入）
        - `OR` `BusType ∈ KnownPhysicalBusTypes`
   - **自上而下 6 步确定性判定顺序（唯一输出）**：
     1. **必填元数据缺失（`isGateBlocked == true`）** → **`OriginUnknown`**（`isVirtualOrSoftware = null`，警告 `InsufficientOriginMetadata`）
     2. **强证据冲突（`hasStrongVirtualEvidence && hasIndependentPhysicalAnchor`）** → **`OriginUnknown`**（`isVirtualOrSoftware = null`，警告 `ConflictingPhysicalVirtualSignals`）
     3. **已确认虚拟/软件（`hasStrongVirtualEvidence && !hasIndependentPhysicalAnchor`）** → **`ConfirmedVirtualOrSoftware`**（`isVirtualOrSoftware = true`；*注：虚拟 PCI/显示/磁盘同时具有层级 3 的 `PCI`/`Display`/`SCSIAdapter` 启发式是正常现象，不视作冲突，准确落入本步*）
     4. **已确认物理（`hasIndependentPhysicalAnchor && !hasStrongVirtualEvidence`）** → **`ConfirmedPhysical`**（`isVirtualOrSoftware = false`）
     5. **仅总线启发式上报（`hasBusHeuristicSignal && !hasIndependentPhysicalAnchor && !hasStrongVirtualEvidence`）** → **`BusReportedHardware`**（`isVirtualOrSoftware = null`，警告 `BusHeuristicOnlyWithoutPhysicalAnchor`，**严禁升格为 `ConfirmedPhysical`**）
     6. **零有效信号（`!hasBusHeuristicSignal && !hasIndependentPhysicalAnchor && !hasStrongVirtualEvidence`）** → **`OriginUnknown`**（`isVirtualOrSoftware = null`，警告 `NoDeterministicOriginSignal`）

### 1.2 确定性 8 桶分类决策树（对应 `R4-02` / `R6-01`）

将当前在位设备进一步细分，**仅** `deviceOrigin == ConfirmedPhysical` 的在位设备进入 `PresentPhysical`，缺少独立物理锚点的硬件总线设备单独落入 `PresentBusReportedHardware`（计入 `presentDevicesTotal` 但明确不冒充已确认物理设备）：

| 优先级 | 目标分类桶（`DevicePresenceBucket`） | 确定性判定条件（严格按序求值，命中即终止） | 是否计入 `presentDevicesTotal` | 完整性归属与防误报规则 |
| :---: | :--- | :--- | :---: | :--- |
| **1** | **`PresenceUnknown`** | `isPresent == null` | **严禁计入** | 计入 `totalEnumeratedDevices` 与独立 `presenceUnknownCount`；不混入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`；附警告 `MissingPresenceMetadata` |
| **2** | `PresentPhysical` | `isPresent == true` 且 `deviceOrigin == ConfirmedPhysical` | **计入**（`presentPhysicalCount`） | 仅限通过层级 2 物理锚点验证的设备 |
| **3** | **`PresentBusReportedHardware`** | `isPresent == true` 且 `deviceOrigin == BusReportedHardware` | **计入总数，单列子计数**（`presentBusReportedHardwareCount`） | 仅表示按总线启发式上报、未证明物理实体，绝不冒充 `ConfirmedPhysical` |
| **4** | `PresentVirtualOrLogical` | `isPresent == true` 且 `deviceOrigin == ConfirmedVirtualOrSoftware` | **计入总数，单列子计数**（`presentVirtualCount`） | 涵盖 `ROOT\`/`SWD\` 及 VirtIO/VMware/VBox/Hyper-V 模拟设备 |
| **5** | `PresentUnclassified` | `isPresent == true` 且 `deviceOrigin == OriginUnknown` | **计入总数，单列子计数**（`presentUnclassifiedCount`） | 冲突、缺证据或零信号设备；保留原始字段与来源警告 |
| **6** | `HistoricalDisconnected` | `isPresent == false` 且（`problemCode == 45` OR `lastRemovalDateUtc != null` OR（`lastArrivalDateUtc != null` 且非 `ROOT\`/`SWD\`）） | **不计入** | 优先于 `HiddenOrNonPresent`；绝不因 `Code 45` 触发当前设备 `Abnormal` |
| **7** | `HiddenOrNonPresent` | `isPresent == false` 且未命中第 6 步，且（`isHidden == true` OR 属 `ROOT\`/`SWD\`） | **不计入** | 归入“隐藏与历史设备”视图/工作表 |
| **8** | `UnclassifiedNonPresent` | `isPresent == false` 且不满足第 6、7 步 | **不计入** | 计入 `unclassifiedNonPresentCount` 与 `nonPresentDevicesTotal` |

### 1.3 逐设备字段落位（`Core/Contracts/Devices/DeviceRecord.cs`）

- **稳定标识与拓扑**：`deviceId`、`instancePath`、`parentInstancePath`（可空）、`childDeviceIds[]`。
- **6 项来源输入与物理锚点**：`enumeratorPrefix`、`hardwareIds[]`、`compatibleIds[]`、`serviceName`、`classGuid`、`busType`、`hasIndependentPhysicalAnchor`（`bool`）。
- **显示与分类属性**：`deviceClass`、`name`、`friendlyName`、`manufacturer`、`isPresent`（`bool?`）、`isHidden`（`bool?`）、`deviceOrigin`（`DeviceOrigin` 4 态）、`isVirtualOrSoftware`（`bool?`，由 `deviceOrigin` 派生）、`presenceBucket`（`DevicePresenceBucket` 8 态）。
- **状态、时间、驱动与证据引用**：`pnpStatus`、`problemCode`、`problemDescription`、`lastArrivalDateUtc`、`lastRemovalDateUtc`、`driverRefId`、`collectionStatus`、`diagnosticFinding`、`validityStatus`、`warnings[]`、`rawEvidenceRefId`。

---

## 2. 双轴模型、可交换/可结合 Fold-Reduce 三元聚合、互斥上下文规范化与 7×7 规则表（对应 R2-02 / R2-04 / R2-05 / R3-02 / R3-04 / R3-05 / R4-01 / R4-04 / R5-01 / R5-03 / R5-04 / R6-02）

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

### 2.3 多子项三元有效性统一 Fold/Reduce 聚合规范（交换律 + 结合律，对应 `R5-01` / `R5-04` / `R6-02`）

#### 2.3.1 前置跳过契约（`isExplicitlySkipped`，规则 A）
- `isExplicitlySkipped == true` 时强制要求 `children.Count == 0`（输出 `(Skipped, Unknown, Unverified)`）；若 `isExplicitlySkipped == true && children.Count > 0`，立即抛出 `ArgumentException`（`ConflictingSkipFlagWithExecutedChildren`），严禁掩盖真实子项证据；`isExplicitlySkipped == false && children.Count == 0` 返回 `(Unavailable, Unavailable, Unverified)` + 警告 `EmptyAggregationInput`。

#### 2.3.2 统一“诊断结论 × 数据有效性 × `Partial`”严重度秩与 Fold/Reduce 定义
为确保**任意数量（$N \ge 1$）子项**在**任意输入顺序（交换律）**和**任意嵌套分组（结合律）**下输出绝对唯一，定义单一确定性 `Reduce` 状态 `AggAccumulator(AggCollectionStatus, MaxDiagnosticRank, WorstValidity, Warnings)`：

1. **三个严格全序 / 半格合并算子**：
   - **`CollectionStatus` 合并半格算子 `⊕`**（满足交换律 `a ⊕ b == b ⊕ a` 与结合律 `(a ⊕ b) ⊕ c == a ⊕ (b ⊕ c)`）：
     - 若 `a == b` → `a`；
     - 若 `a == Partial || b == Partial` 或（`Success` 与任意非 `Success` 相遇）→ **`Partial`**；
     - 其余纯非成功相遇取全序最高者：`Failed (5) > PermissionDenied (4) > Unavailable (3) > Unsupported (2) > Skipped (1)`。
   - **诊断结论严重度秩 `DiagnosticRank`（严格全序）与 `DataValidityStatus` 最低严重度下限映射**：
     - 基础 `DiagnosticFinding` 秩：`Abnormal (6) > Warning (5) > CollectionFailed (4) > Unavailable (3) > Unsupported (2) > Unknown (1) > Normal (0)`；
     - 非 `Valid` 数据有效性最低下限（`ValidityFloor`）：
       - `OutOfRange` / `Suspect` / `Stale` → 最低抬升下限 **`5`（`Warning`）**；
       - `Unverified` → 最低下限 **`1`（`Unknown`）**（阻断 `Normal`，不掩盖更高严重的 `Abnormal` 或 `Warning`）；
       - `Valid` → **`0`（`Normal`）**。
     - 单子项提升后位置严重度贡献 `EffectivePosRank(c)`（取值 `{0, 1, 5, 6}`，结合律 `max` 合并）：
       - `c.DiagnosticFinding == Abnormal` → **`6`**
       - `else if c.DiagnosticFinding == Warning || c.DataValidityStatus ∈ {OutOfRange, Suspect, Stale}` → **`5`**
       - `else if c.CollectionStatus != Success || c.DiagnosticFinding != Normal || c.DataValidityStatus == Unverified` → **`1`**
       - `else`（即 `Success + Normal + Valid`）→ **`0`**
   - **`DataValidityStatus` 合并全序算子 `maxValidity`**（严格全序，满足交换律与结合律）：
     `OutOfRange (4) > Suspect (3) > Stale (2) > Unverified (1) > Valid (0)`
   - **`Warnings` 合并算子**：按字符串去重并按字典序排序合并（`SortedSet<string>` 并集，严格满足交换律与结合律）。

2. **Fold/Reduce 最终映射（`Finalize(acc) -> ChildStatusEntry`）**：
   - 步 1：若 `acc.MaxPosRank == 6` → `DiagnosticFinding = Abnormal`（若 `acc.AggCollectionStatus` 原本为非成功，有效输入下必含 `Success`/`Partial` 子项故 `AggCollectionStatus` 必为 `Success` 或 `Partial`）
   - 步 2：否则若 `acc.AggCollectionStatus ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` → 按 `AggCollectionStatus` 唯一收敛为 `{CollectionFailed, Unavailable, Unavailable, Unsupported, Unknown}`（与 7×7 合法表 100% 闭环）
   - 步 3：否则若 `acc.MaxPosRank == 5` → **`DiagnosticFinding = Warning`**
   - 步 4：否则若 `acc.AggCollectionStatus == Partial || acc.MaxPosRank == 1 || acc.WorstValidity != Valid` → **`DiagnosticFinding = Unknown`**
   - 步 5：否则（`AggCollectionStatus == Success && MaxPosRank == 0 && WorstValidity == Valid`）→ **`DiagnosticFinding = Normal`**

   > **嵌套结合律验证**：`Finalize(Reduce(A))` 本身仍是合法 `ChildStatusEntry`，将其再次作为子项传入上级 `Reduce` 时：`AggCollectionStatus` 半格同态保持、`EffectivePosRank` 映射后取 `max` 保持不变、`WorstValidity` 取 `max` 保持不变、`Warnings` 取有序并集保持不变。因此**扁平聚合与任意树形分层聚合（L1→L2→L3→L4）结果绝对一致，且与输入排列顺序完全无关**。

#### 2.3.3 全部 6 组关键混合场景的唯一确定输出（对应 `R6-02` 项 2）

| 序号 | 混合输入场景 | `CollectionStatus`（示例均具 `Success` 或 `Partial`） | 聚合 `DataValidityStatus` | 唯一 `DiagnosticFinding` 输出 | 确定性推导依据 |
| :---: | :--- | :---: | :---: | :---: | :--- |
| **1** | **`Suspect + Unverified`** | `Success`（或 `Partial`） | **`Suspect`** | **`Warning`** | `Suspect` 下限为 `Warning (5)` > `Unverified (1)`；步 3 命中，`maxValidity(Suspect(3), Unverified(1)) = Suspect` |
| **2** | **`OutOfRange + Unverified`** | `Success`（或 `Partial`） | **`OutOfRange`** | **`Warning`** | `OutOfRange` 下限为 `Warning (5)` > `Unverified (1)`；步 3 命中，`maxValidity(OutOfRange(4), Unverified(1)) = OutOfRange` |
| **3** | **`Stale + Warning`** | `Success`（或 `Partial`） | **`Stale`** | **`Warning`** | `Stale` 与显式 `Warning` 同属 `Rank = 5`；步 3 命中，`maxValidity(Stale(2), Valid(0)) = Stale` |
| **4** | **`Partial + Warning`** | **`Partial`** | 视子项取 `maxValidity` | **`Warning`** | 含 `Partial` 必得 `Partial`；显式 `Warning (5)` 在步 3 保留，绝不因 `Partial` 被降为 `Unknown` |
| **5** | **`Partial + Unverified + Abnormal`** | **`Partial`** | `Unverified`（或更严重异常） | **`Abnormal`** | `Abnormal (6)` 在步 1 最高优先保留，绝不被 `Partial` 或 `Unverified` 掩盖 |
| **6** | **`Suspect + OutOfRange + Stale + Unverified`**（4 项混合） | `Success`（或 `Partial`） | **`OutOfRange`** | **`Warning`** | `MaxPosRank = 5` 命中步 3 得 `Warning`；`maxValidity(3,4,2,1) = OutOfRange (4)`；全部 4 类异常警告并集保留 |

### 2.4 `StatusNormalizer` 上下文契约与全部 9 项严格互斥分支（对应 `R5-03`）

- 维持 R5 第 2.4 节完全互斥设计：`StatusNormalizationContext` 含 `reasonCode`、`sourceType`、`recordCount`、`isQueryEmpty`、`exceptionCategory`、`dataValidityStatus`；全部 9 项 `Must Normalize` 均具备两两互斥正常分支（如 `(Success, Unavailable)` 强制绑定 `sourceType == EventLog` vs `sourceType != EventLog`）、缺失上下文分支与冲突安全降级分支，永不输出 `Normal`。

### 2.5 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05`）

- 维持 R5 第 2.5 节完整 7×7 规则表：`Allowed`（12 种）、`Forbidden`（28 种）、`Must Normalize`（9 种，全部按第 2.4 节互斥规范化后进入 `ScanReport`）。

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01 / R4-02 / R5-02 / R6-01）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）与 R5 保持一致，并在 `deviceCatalog.bucketCounts` 与 `completeness` 中按 **8 桶**显式增列 `presentBusReportedHardwareCount`，同时在每台设备记录中增列 `hasIndependentPhysicalAnchor` 字段，确保“物理锚点已验证”与“仅总线启发式上报”可被独立审计核验。

### 3.2 纯合成数据示例（覆盖 8 桶、三层物理/虚拟证据、虚拟 PCI 显示设备防误判、`Partial`、空事件与全引用/计数闭环）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000006",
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

### 4.1 采集器模块拆分（`WinDeviceInspector.Collectors`）

`WinDeviceInspector.Collectors` 仅依赖 `Core`，内部按单一职责拆分为 6 个可独立单元测试的采集模块（共享受控 `IPowerShellRunner`）：

| 采集模块 | 职责范围 | 落地阶段 | 失败/权限降级与 PS 7/5.1 策略 |
| :--- | :--- | :---: | :--- |
| `PnpDeviceCollector` | 全量 PnP 设备枚举、父子拓扑、6 项来源字段、Problem Code、在位/隐藏状态 | Phase 1 起步，Phase 2 深化 | 只读 `Get-CimInstance` / PnP 查询；PS 7 & 5.1 双兼容 |
| `DriverCollector` | 签名驱动清单、版本/日期/提供商与设备绑定 | Phase 1 | 单项缺失标 `Unavailable`，不阻断其他设备 |
| `HardwareInventoryCollector` | OS、CPU、GPU、内存、主板、BIOS、磁盘/逻辑卷 | Phase 1 | 显存/序列号不可读标 `Unavailable`/`Unknown` |
| `InterfaceAndBusCollector` | PCI/PCIe 链路、USB、SATA/NVMe 控制器、网卡、音频、显示接口状态 | Phase 2 | 缺特定 cmdlet 时回退标准 CIM，不支持标 `Unsupported` |
| `SensorAndHealthCollector` | 受支持的传感器（含完整元数据与有效性）及 SMART/NVMe 存储健康 | Phase 2 | 非管理员受限标 `PermissionDenied`，硬件不支持标 `Unsupported` |
| `ReliabilityEventCollector` | PnP/Kernel-Power/BugCheck/WHEA/PCIe/存储/GPU/USB/网络/音频事件及 RAC/WER | Phase 3 | 必须记录精确查询窗口；**空结果默认 `Success` + `Unknown`（`NoMatchingEventsInQueryWindow`），严禁判为 `Normal`**；通道无权限标 `PermissionDenied` + `Unavailable` |

- **受控 PowerShell 7 & 5.1 双版本 Runner（C-03）**：优先探测 `pwsh.exe`（PS 7），回退 `powershell.exe`（PS 5.1）；强制 `-NoProfile`、固定随包只读脚本、UTF-8、stdout 纯 JSON 与 stderr 诊断分离、超时与取消终止子进程树；不修改机器级 ExecutionPolicy、不静默提权、不拼接任意命令，并记录实际运行的 PowerShell 版本。

### 4.2 `WinDeviceInspector.Diagnostics` 边界（Phase 3 触发创建）

- **依赖方向**：`Diagnostics` **仅依赖 `Core`**，**严禁依赖 `Collectors`、`Persistence` 或 `App`**；接触不到 `IPowerShellRunner` 或 `IDeviceCollector`，**绝不可能启动扫描或修改系统**。

---

## 5. Reporting 与统一报告包架构（对应 R2-05）

### 5.1 模块边界与数据流

- **Phase 1**：仅实现原始 JSON 导出（由 `Core` 导出协调器 + `Persistence` 文件写出器完成），**暂不创建 `WinDeviceInspector.Reporting`**。
- **Phase 4 触发创建 `WinDeviceInspector.Reporting`**：仅依赖 `Core`（及只读消费 `Diagnostics` 输出），严禁依赖 `App` 或 `Collectors`。四件套输出：`完整诊断数据.json`、`设备状态清单.xlsx`、`诊断总览报告.html`、`AI分析说明.md` → `ZipArchive` 打包。

### 5.2 `设备状态清单.xlsx` 工作表规划（共 11 张表）

| 序号 | 工作表名 | 行粒度与核心内容 | 复杂字段保真策略 |
| :---: | :--- | :--- | :--- |
| 1 | `诊断总览` | 扫描元信息、双轴状态统计、关键异常与警告摘要、完整性 KPI | 标注“原始证据”或“脱敏副本” |
| 2 | `全部当前设备` | **每个当前在位设备严格一行**（区分 `PresentPhysical` / `PresentBusReportedHardware` / `PresentVirtualOrLogical` / `PresentUnclassified`） | 含稳定 `deviceId` 与 `rawEvidenceRefId`，关联 `完整诊断数据.json` |
| 3 | `异常设备` | 全部 `DiagnosticFinding == Abnormal` 设备明细 | 附 `ProblemCode`、错误释义与关联驱动 |
| 4 | `警告设备` | 全部 `DiagnosticFinding == Warning` 设备与可疑指标 | 注明警告原因与有效性检查结果 |
| 5 | `隐藏与历史设备` | 全部 `HiddenOrNonPresent`、`HistoricalDisconnected`、`UnclassifiedNonPresent` 与 `PresenceUnknown` 设备 | 独立成表，注明不计入当前设备主数与故障统计 |
| 6 | `驱动清单` | 全部签名驱动 | 通过 `driverRefId` 与设备表双向关联 |
| 7 | `接口与总线` | 接口与总线链路状态 | 保留原始速率/状态与不支持说明 |
| 8 | `传感器与健康` | 传感器读数 + SMART/NVMe | 离群值显式标 `OutOfRange`/`Suspect` |
| 9 | `系统事件` | 按时间线排序的可靠性与错误事件 | 顶部写明精确查询起止 UTC 时间、事件条数与空查询提示 |
| 10 | `采集失败与无法检测` | 全部非 `Success` 项 | 逐项列出原因与权限/环境说明 |
| 11 | `采集完整性` | 设备枚举总数、8 桶统计口径（含 `presentBusReportedHardwareCount` 与 `presenceUnknownCount`）、各采集器耗时与覆盖率 | 满足“全部汇报”原则 |

### 5.3 XLSX 与 ZIP 库候选评估（仅建议，本轮不新增生产依赖）

| 类别 | 候选库 | 许可证 | 评估建议 |
| :--- | :--- | :--- | :--- |
| **ZIP** | **`System.IO.Compression.ZipArchive`**（BCL 内置） | MIT | **强烈推荐（零额外依赖）** |
| **XLSX** | **`ClosedXML`** | MIT | **Phase 4 首选候选** |
| **XLSX** | `DocumentFormat.OpenXml` | MIT | 备选 |
| **XLSX** | `MiniExcel` | Apache-2.0 | 备选 |
| **XLSX** | `EPPlus` | Polyform Noncommercial / 商业许可 | **明确排除** |

---

## 6. 隐私与导出门禁（对应 R2-06）

- 导出前统一提示敏感信息风险；用户取消时立即返回 `ExportResult.Canceled`，**绝不打开保存框、绝不创建临时文件或写出数据**；原始证据默认 100% 原样保真，脱敏分享副本（Phase 4）独立生成、绝不改写原件。

---

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01–R3-05 / R4-01–R4-04 / R5-01–R5-04 / R6-01–R6-02）

### 7.1 `CollectionCompleteness` 统计口径闭环（粒度、分母与恒等校验）

1. **设备粒度（分母：`totalEnumeratedDevices`，先按 `NormalizedUpperInstancePath` 去重）**：
   - **8 桶分布恒等式**：
     `totalEnumeratedDevices == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount + hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount + presenceUnknownCount`
   - **三组互斥子集恒等式**：
     - 当前设备主数：`presentDevicesTotal == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount`（仅 `isPresent == true`）
     - 确认非在位总数：`nonPresentDevicesTotal == hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount`（仅 `isPresent == false`）
     - 未知在位独立计数：`presenceUnknownCount`（仅 `isPresent == null`，**严禁计入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`**）
     - 总量闭环：`totalEnumeratedDevices == presentDevicesTotal + nonPresentDevicesTotal + presenceUnknownCount`
   - **状态计数恒等式**：`sum(deviceCollectionStatusCounts) == totalEnumeratedDevices` 且 `sum(deviceDiagnosticFindingCounts) == totalEnumeratedDevices`
2. **采集器/类别粒度（分母：`totalCategories`）**：`sum(categoryCollectionStatusCounts) == totalCategories` 且 `sum(categoryDiagnosticFindingCounts) == totalCategories`
3. **传感器/指标粒度（分母：`totalSensorMetrics`）**：`sum(sensorValidityCounts) == sum(sensorCollectionStatusCounts) == sum(sensorDiagnosticFindingCounts) == totalSensorMetrics`

### 7.2 分阶段可执行测试矩阵（全部采用纯合成数据）

- **Phase 1 创建的测试项目**：`tests/WinDeviceInspector.Core.Tests/`（`net10.0`）与 `tests/WinDeviceInspector.Collectors.Tests/`（`net10.0-windows`）。

| 测试维度 | 所属阶段 | 负责测试项目 | 可执行测试方式与核心验收断言 |
| :--- | :---: | :--- | :--- |
| 启动/首页/读历史不触发采集；取消确认不启动进程；服务层门禁不可绕过 | **Phase 1 必测** | `Core.Tests` | Fake `IDeviceCollector` 调用次数严格为 `0`；无确认令牌直接调编排器必被拦截 |
| **PnP 8 桶分类、`PresenceUnknown` 拆分与去重**（`R3-03` + `R4-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | ① 重复 `InstancePath` 去重为 1 条；② 重叠输入（`isPresent=false` + `isHidden=true` + `Code 45`）落入 `HistoricalDisconnected`；③ `isPresent == null`、`(isPresent == null && Code 45)` 落入 `PresenceUnknown` 且严禁计入 `presentDevicesTotal`；④ `(isPresent == false && isHidden == null && 无 Code 45/移除时间)` 落入 `UnclassifiedNonPresent` |
| **防误判虚拟化与仿真设备 4 类必测边界**（`R5-02` + `R6-01`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | 严格同步第 1.1 节门禁与三层证据公式：① **虚拟机模拟 PCI 设备**（`PCI\VEN_1AF4` / `VEN_15AD` / `VEN_80EE` / `VEN_1414`）→ **`ConfirmedVirtualOrSoftware`**，而无物理锚点的通用模拟 PCI（`hasIndependentPhysicalAnchor=false`）→ **`BusReportedHardware`**（**绝不输出 `ConfirmedPhysical`**）；② **虚拟显示适配器**（带 `Display` ClassGuid + `BasicDisplay`/`vm3dmp`/`VBoxVideo`/`viogpudo`）→ **`ConfirmedVirtualOrSoftware`**（无虚拟服务且无物理锚点时仅得 `BusReportedHardware`）；③ **虚拟磁盘 / 模拟 SCSI 控制器**（`DiskDrive`/`SCSIAdapter` + `BusType=NVMe/SCSI` + `viostor`/`pvscsi`/`vhdmp`）→ **`ConfirmedVirtualOrSoftware`**（无物理锚点通用记录仅得 `BusReportedHardware`）；④ **证据不足未知设备**（缺 ID 或未知枚举器无 BusType，或中性 `ACPI` 零信号）→ **`OriginUnknown`**，绝不输出 `ConfirmedPhysical`；⑤ 仅当 `hasIndependentPhysicalAnchor == true` 且无虚拟证据时才允许输出 `ConfirmedPhysical` |
| **全部 49 种组合校验、9 项互斥分支与互斥性自动验证**（`R3-05` + `R4-04` + `R5-03`） | **Phase 1 必测** | `Core.Tests` | `[Theory]` 遍历全部 49 种组合；对全部 9 项 `Must Normalize` 校验 `Branch_i ∩ Branch_j == ∅`；`(Success, Unavailable)` 跨源冲突（`PnpDevice + NoMatchingEventsInQueryWindow`）落入冲突安全降级且永不为 `Normal` |
| **≥3 子项混合三元聚合、6 组关键组合与全排列/结合律不变性**（`R5-01` + `R5-04` + `R6-02`） | **Phase 1 必测** | `Core.Tests` | ① 覆盖全部 **6 组指定混合场景**（`Suspect+Unverified`→`Warning`/`Suspect`、`OutOfRange+Unverified`→`Warning`/`OutOfRange`、`Stale+Warning`→`Warning`/`Stale`、`Partial+Warning`→`Partial+Warning`、`Partial+Unverified+Abnormal`→`Partial+Abnormal`、`Suspect+OutOfRange+Stale+Unverified`→`Warning`/`OutOfRange`）；② **≥3 子项混合全排列测试（Permutation Invariance）**：对 3 项（6 种排列）与 4 项（24 种排列）混合输入打乱顺序后断言输出 `(CollectionStatus, DiagnosticFinding, DataValidityStatus, Warnings)` 100% 相同；③ **结合律分组测试**：验证 `Reduce([A, B, C]) == Reduce([Finalize(Reduce([A, B])), C])`；④ `isExplicitlySkipped=true` 搭配非空子项必抛 `ArgumentException` |
| **空事件日志、受限通道、窗口无事件与日志保留不足**（`R3-02`） | **Phase 1 必测** / **Phase 3 实测** | `Core.Tests` + `Collectors.Tests` | 空日志与窗口无事件断言 `Success + Unknown`（`NoMatchingEventsInQueryWindow`），严禁 `Normal`；受限通道断言 `PermissionDenied + Unavailable`；保留期短断言 `Suspect/Stale + Unknown` |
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

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R6_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog`（8 桶分类 + 三层证据 `DeviceOriginClassifier`）、`BusReportedHardware` 与 `ConfirmedPhysical` 严格分离、可交换/可结合 Fold-Reduce 三元聚合（L1–L4）+ `isExplicitlySkipped` 契约拒绝、49 组合 `ScanReportValidator` + 互斥上下文 `StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、扫描与导出门禁、核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 与 9 项互斥上下文分支、≥3 子项混合三元聚合与全排列/结合律不变性、虚拟 PCI/显示/磁盘防误判与 `BusReportedHardware` 降级、`PresenceUnknown` 拆分、空/受限日志语义、Schema v1 闭环、历史容错与导出取消门禁 |
| `WinDeviceInspector.Collectors.Tests` | Phase 1 | `net10.0-windows` | PnP/ProblemCode 解析、畸形 JSON/stderr、PS 7 & 5.1 双版本集成测试、超时取消杀进程树 |
| `WinDeviceInspector.Diagnostics.Tests` | Phase 3 触发 | `net10.0` | 事件时间线规范化与跨源证据关联单元测试 |
| `WinDeviceInspector.Reporting.Tests` | Phase 4 触发 | `net10.0` | 11 表 XLSX、HTML、四件套 ZIP 完整性及脱敏不改原件单元测试 |

### 8.1 C-02 与 `.sln` 位置对比（保留待负责人批准）

- **C-02（Persistence 边界）**：方案 1（推荐：独立 `WinDeviceInspector.Persistence`）vs 方案 2（备选：并入 `WinDeviceInspector.Core/Persistence/`），待项目负责人批准。
- **`.sln` 位置**：位置 A（推荐：仓库根目录 `WinDeviceInspector.sln`）vs 位置 B（备选：`src/WinDeviceInspector.sln`），待项目负责人批准。

> **审批声明**：上述 **C-02** 与 **`.sln` 位置**均严格留待项目负责人最终批准。本方案仅作技术论证，不构成批准决定，亦未启动阶段 B。
