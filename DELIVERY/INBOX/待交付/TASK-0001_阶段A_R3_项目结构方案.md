# TASK-0001 阶段 A｜R3 项目结构方案（完整设备诊断演进基线）

- **任务编号**：TASK-0001（阶段 A — R3 架构方案定点返修）
- **方案状态**：待独立审查与项目负责人批准（仅文档修订，未创建或修改任何 `.sln`、`.csproj`、源码、脚本或测试项目，未进入阶段 B）
- **核验基准**：
  - 任务书基准提交：`324a75e7462eeb043b4db8152f4dc8612435ba89`（`clear reviewed TASK-0001 R2 inbox file`）
  - 本次读取 `main` 最新 HEAD：`324a75e7462eeb043b4db8152f4dc8612435ba89`
  - 前置审查依据：[DELIVERY/ARCHIVE/TASK-0001/R2/REVIEW_REPORT.md](../../ARCHIVE/TASK-0001/R2/REVIEW_REPORT.md)（`REV-TASK-0001-R2`）
  - 依据文档：[docs/完整设备诊断与报告导出需求.md](../../../docs/完整设备诊断与报告导出需求.md)、[docs/TECHNICAL_ARCHITECTURE.md](../../../docs/TECHNICAL_ARCHITECTURE.md)、[docs/PRODUCT_REQUIREMENTS.md](../../../docs/PRODUCT_REQUIREMENTS.md)、[docs/ROADMAP.md](../../../docs/ROADMAP.md)
- **范围边界声明**：本方案在**架构与数据契约层面**全面承接完整设备诊断与四件套报告包（JSON/XLSX/HTML/AI 分析说明 ZIP）的长期产品目标，并在 R2 基础上定点修复 `R2-01` 至 `R2-05`（对应 `R3-01` 至 `R3-05`）；**严格维持 `TASK-0001` 阶段 B 仅实现最小垂直切片的授权边界**，不追溯扩大 Phase 1 编码范围，亦不替项目负责人裁决 C-02 或 `.sln` 位置。

---

## 1. 全量 PnP 设备架构与确定性分类算法（对应 R2-01 / R3-03）

R3 维持“通用全量 PnP 设备目录 + 多维视图分组”架构，并针对 `R3-03` 补充**严格互斥、可代码化复现的确定性分类优先级算法**与降级落位规则。

### 1.1 去重与确定性四桶分类决策树（`Core/Contracts/Devices/`）

1. **前置去重规则（`NormalizedUpperInstancePath`）**：
   - 采集到的所有设备记录必须先以 `InstancePath.Trim().ToUpperInvariant()`（规范化大写 `PNPDeviceID`）作为全局唯一去重键合并去重；
   - 若同一 `InstancePath` 在多源枚举中重复出现，保留字段最完整的一条主记录；若存在属性冲突，在 `warnings[]` 中记录 `DuplicateInstancePathMerged`。

2. **可观测 Windows 字段与接口依据**：
   - 在位与隐藏状态：`DEVPKEY_Device_IsPresent`（或 `CM_Get_DevNode_Status` 返回状态码）、`DN_NO_SHOW_IN_DM` 标志、`isHidden`；
   - 历史连接与错误码：`ConfigManagerErrorCode`（如 `Code 45` = `CM_PROB_PHANTOM`，设备当前未连接）、`DEVPKEY_Device_InstallDate`、`DEVPKEY_Device_LastArrivalDate`、`DEVPKEY_Device_LastRemovalDate`；
   - 物理与虚拟/逻辑判别：`InstancePath` 枚举器前缀（`ROOT\`、`SWD\`、`HTREE\`、`UMB\` vs `PCI\`、`USB\`、`NVME\`、`HDAUDIO\`、`ACPI\` 等）、`HardwareIds[]`、`ServiceName`、`ClassGuid`。

3. **自上而下严格互斥的分类优先级算法（`DeviceBucketClassifier`）**：

| 优先级 | 目标分类桶（`DevicePresenceBucket`） | 确定性判定条件（严格按序求值，命中即终止） | 是否计入“全部当前设备”主数 | 防重与降级规则 |
| :---: | :--- | :--- | :---: | :--- |
| **1** | `UnclassifiedNonPresent`（在位状态未知分支） | `isPresent == null`（系统接口未返回可靠的在位布尔值） | **不计入** | 严禁猜测是否在位；保留原始可观测可空属性并附加警告 `MissingPresenceMetadata` |
| **2** | `PresentPhysical` | `isPresent == true` 且 `isVirtualOrSoftware == false`（硬件总线枚举且非已知纯软件/虚拟适配器） | **计入**（计入 `presentDevicesTotal` 与 `presentPhysicalCount`） | 主故障排查对象；`ProblemCode != 0` 按规则评为 `Abnormal` 或 `Warning` |
| **3** | `PresentVirtualOrLogical` | `isPresent == true` 且 `isVirtualOrSoftware == true`（如 `ROOT\*`、`SWD\*`、`HTREE\*`、`UMB\*` 或虚拟网卡/显示/软件打印） | **计入总数，单列子计数**（计入 `presentDevicesTotal` 与 `presentVirtualCount`） | 在总览与完整度中显式拆分“物理 vs 虚拟/逻辑”，防止虚高 |
| **4** | `PresentUnclassified` | `isPresent == true` 但 `isVirtualOrSoftware == null`（无法可靠区分物理或虚拟属性） | **计入总数，单列子计数**（计入 `presentDevicesTotal` 与 `presentUnclassifiedCount`） | 严禁强行归入物理或虚拟；保留原始属性并附警告 `AmbiguousPhysicalVsVirtual` |
| **5** | `HistoricalDisconnected` | `isPresent == false` 且满足任一历史断开特征：`problemCode == 45` OR `lastRemovalDateUtc != null` OR（`lastArrivalDateUtc != null` 且非 `ROOT\`/`SWD\` 隐藏系统节点） | **不计入** | **优先于 `HiddenOrNonPresent` 判定**，彻底消除与隐藏桶的重叠；绝不因 `Code 45` 触发当前设备 `Abnormal` |
| **6** | `HiddenOrNonPresent` | `isPresent == false` 且未命中第 5 步，且满足：`isHidden == true`（如 `DN_NO_SHOW_IN_DM`）OR 属 `ROOT\`/`SWD\` 系统非在位节点 | **不计入** | 单独归入“隐藏与历史设备”视图/工作表，绝不与当前故障混报 |
| **7** | `UnclassifiedNonPresent`（非在位属性不足分支） | `isPresent == false` 且不满足第 5、6 步（关键字段缺失，不足以可靠区分“隐藏”与“历史断开”） | **不计入** | 严禁强行归类；保留原始可空布尔属性（`isPresent`、`isHidden`、`isVirtualOrSoftware`）并附警告 `InsufficientFieldsForNonPresentClassification` |

> **关键不变量**：任意 `isPresent != true` 的设备（含 `HistoricalDisconnected`、`HiddenOrNonPresent`、`UnclassifiedNonPresent`）**一律不计入“全部当前设备”主数（`presentDevicesTotal`）**，从而确保历史设备或隐藏设备不会污染当前设备健康统计。

### 1.2 逐设备字段落位（`Core/Contracts/Devices/DeviceRecord.cs`）

- **稳定标识与拓扑**：`deviceId`（由规范化 `instancePath` 派生的稳定键）、`instancePath`（原始 `PNPDeviceID`）、`parentInstancePath`（可空；非空时必须指向 `deviceCatalog.devices[]` 中存在的 `instancePath`）、`childDeviceIds[]`（数组元素必须全部指向 `deviceCatalog.devices[]` 中存在的 `deviceId`）。
- **硬件与总线标识**：`hardwareIds[]`、`compatibleIds[]`、`deviceClass`、`classGuid`、`busType`、`interfacePath`、`serviceName`。
- **显示与分类属性**：`name`、`friendlyName`、`manufacturer`、`isPresent`（`bool?`）、`isHidden`（`bool?`）、`isVirtualOrSoftware`（`bool?`）、`presenceBucket`（`DevicePresenceBucket`）。
- **状态、时间与问题代码**：`pnpStatus`、`problemCode`（`int?`）、`problemDescription`、`lastArrivalDateUtc`（`string?`）、`lastRemovalDateUtc`（`string?`）。
- **驱动关联**：`driverRefId`（可空；非空时必须指向 `drivers[]` 中的 `driverRefId`）及可选内联摘要 `driverSummary`。
- **双轴评估与证据引用**：`collectionStatus`、`diagnosticFinding`、`validityStatus`、`warnings[]`、`rawEvidenceRefId`（必须指向 `rawEvidenceRefs[]`）。

---

## 2. 双轴模型、`Partial` 规则、四层级聚合与 7×7 合法性规则表（对应 R2-02 / R2-04 / R2-05 / R3-02 / R3-04 / R3-05）

### 2.1 三组正交枚举（定义于 `Core/Contracts/Status/`）

1. **轴一：`CollectionStatus`（采集执行状态，7 态）**
   `Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`
2. **轴二：`DiagnosticFinding`（诊断结论，7 态）**
   `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown`
3. **辅助轴：`DataValidityStatus`（数据有效性/可疑标记，含 `warnings[]`）**
   `Valid` | `Suspect` | `OutOfRange` | `Stale` | `Unverified`

### 2.2 空事件查询语义与 `Normal` 正向成立条件（对应 `R3-02`）

1. **空事件查询的禁止推断**：
   - `ReliabilityEventCollector` 在指定日志通道与时间窗口内查询成功但返回 `0` 条记录时，`CollectionStatus` 为 `Success`，但 **`DiagnosticFinding` 严禁设为 `Normal`**。
   - 默认标准映射为：`CollectionStatus = Success` + `DataValidityStatus = Valid` + **`DiagnosticFinding = Unknown`**，并在 `queryResultMetadata` 中附结构化说明 `reasonCode: "NoMatchingEventsInQueryWindow"`（表明仅说明查询窗口内未检出记录，不能证明硬件或驱动无故障）。
   - 若日志通道保留期短于查询窗口（日志截断/覆写），`DataValidityStatus` 降为 `Suspect`（或 `Stale`）并附警告 `EventLogRetentionShorterThanQueryWindow`，`DiagnosticFinding` 仍为 `Unknown`。
   - 若日志通道无权访问，映射为 `CollectionStatus = PermissionDenied` + `DataValidityStatus = Unverified` + `DiagnosticFinding = Unavailable`。

2. **`DiagnosticFinding = Normal` 的正向成立条件**：
   仅当同时满足以下全部适用条件时，才允许输出 `DiagnosticFinding = Normal`：
   - 目标设备当前在位（`isPresent == true`）且适用（非 `Skipped`/`Unsupported`）；
   - 所有必需采集子源均完整成功（`CollectionStatus == Success`，非 `Partial`）；
   - `ProblemCode == 0` 且 PnP 状态为 `OK`，已加载驱动状态正常（如适用）；
   - `DataValidityStatus == Valid`（无离群、过期、截断或未验证标记）；
   - 关联数据源中不存在任何 `Abnormal` 或 `Warning` 证据。

### 2.3 `Partial` 状态规则与四层级向上聚合规则（对应 `R3-04`）

#### 2.3.1 `CollectionStatus = Partial` 定义与混合示例
- **触发条件**：当某聚合实体（设备、采集器/类别或整次扫描）包含 $\ge 2$ 个子数据源/子项，且**至少 1 个**子项为 `Success`（或 `Partial`）**同时至少 1 个**子项为 `Failed`、`PermissionDenied`、`Unavailable`、`Unsupported` 或 `Skipped` 时，该实体 `CollectionStatus` 必须为 **`Partial`**。
- **对应的 `DiagnosticFinding` 推导规则**：
  - 若已成功子项中存在任意 `Abnormal` → 聚合为 **`Abnormal`**（绝不被部分失败掩盖）；
  - 否则若已成功子项中存在任意 `Warning` → 聚合为 **`Warning`**；
  - 否则（已成功子项为 `Normal`/`Unknown`，其余子项失败或受限）→ 聚合为 **`Unknown`**（**严禁判为 `Normal`**）。
- **典型混合示例（对应 `dev-synth-003`）**：
  一台当前在位的 NVMe 固态硬盘（`PresentPhysical`），其 PnP 枚举与驱动读取均成功（`ProblemCode = 0`，驱动已签名），但 `SensorAndHealthCollector` 调用底层 SMART/NVMe 透传接口时因非管理员权限返回 `PermissionDenied`。
  - 数据项 1（PnP + 驱动）：`Success` + `Valid` + `Normal`
  - 数据项 2（SMART 透传）：`PermissionDenied` + `Unverified` + `Unavailable`
  - **设备层聚合结果**：`CollectionStatus = Partial`，`DataValidityStatus = Unverified`，`DiagnosticFinding = Unknown`，`warnings = ["PnP enumeration succeeded; SMART passthrough returned PermissionDenied"]`。

#### 2.3.2 四层级状态归属与向上聚合优先级

| 层级 | 状态归属对象 | `CollectionStatus` 聚合规则 | `DiagnosticFinding` 聚合优先级（由高到低） | 强制禁止推断 |
| :---: | :--- | :--- | :--- | :--- |
| **L1** | **数据项/指标层**（单传感器、单 SMART、单事件查询） | 直接映射单次执行结果（无下级聚合） | 直接按单数据源规则映射（空事件查询 → `Unknown`） | 禁将空事件或失败判为 `Normal` |
| **L2** | **设备层**（聚合该设备的 PnP、驱动、接口、传感器、存储、事件） | 全 `Success` → `Success`；全同类非成功 → 该状态；混合成功与非成功 → **`Partial`**；全失败/受阻 → `Failed` > `PermissionDenied` > `Unavailable` | 1. 任一 `Abnormal` → `Abnormal`<br/>2. 任一 `Warning` → `Warning`<br/>3. 全失败 → `CollectionFailed`<br/>4. 混合完整度不足 → `Unknown`<br/>5. 全 `Unavailable` → `Unavailable`<br/>6. 全 `Unsupported` → `Unsupported`<br/>7. 仅全部子项 `Success` 且全 `Normal` + `Valid` → `Normal` | **严禁因 PnP 成功就掩盖 SMART 失败或把设备整体判为 `Normal`** |
| **L3** | **采集器/类别层**（聚合该采集器下的全部设备/记录） | 同 L2（任一成功 + 任一非成功 → `Partial`） | 同 L2（任一子项 `Abnormal` → 类别 `Abnormal`；存在 `Partial`/`Failed`/`PermissionDenied` 且无异常时 → `Unknown`） | 禁因部分设备正常而将整个类别标为 `Normal` |
| **L4** | **整次扫描层**（聚合全部 `categories[]`） | 同 L2（Phase 1 跳过 Phase 2–3 时，若已启用类别全 `Success` 且存在 `Skipped` 类别，Scan 级如实体现为 `Partial`） | 同 L2（任一类别 `Abnormal` → Scan `Abnormal`；存在 `Partial`/`Skipped` 且无异常时 → `Unknown`） | 禁因部分类别成功而将整次扫描判为 `Normal` |

### 2.4 完整 7×7 状态组合合法性规则表（共 49 种组合，对应 `R3-05`）

`ScanReportValidator` 与 `StatusNormalizer` 对 `CollectionStatus`（7 态）× `DiagnosticFinding`（7 态）全部 **49 种组合**执行以下确定性判定（分为三类：**Allowed（12 种）**、**Forbidden / Must Reject（28 种）**、**Must Normalize（9 种）**）：

- **`Allowed`（合法）**：`ScanReportValidator` 直接放行（`IsValid = true`）。
- **`Forbidden`（禁止/非法）**：语义矛盾，**`ScanReportValidator` 必须直接拒绝并报 `InvalidStatusCombination` 错误**。
- **`Must Normalize`（必须强制降级/映射）**：上游输入异常或证据不足时，`StatusNormalizer` 必须将其规范化为指定的 `Allowed` 目标组合并记录警告；若未经规范化直接进入 `ScanReportValidator`，同样拒绝报错。

| `CollectionStatus` \ `DiagnosticFinding` | `Normal` | `Warning` | `Abnormal` | `CollectionFailed` | `Unsupported` | `Unavailable` | `Unknown` |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **`Success`** | **Allowed**<br/>（仅限正向健康证据+`Valid`） | **Allowed**<br/>（如 `Code 22` 或离群警告） | **Allowed**<br/>（如 `Code 43`、WHEA 致命错） | **Forbidden**<br/>（采集成功与采集失败矛盾） | **Forbidden**<br/>（应设为 `Unsupported`） | **Must Normalize**<br/>→ 若实为缺失改 `Unavailable+Unavailable`；若为空查询改 `Success+Unknown` | **Allowed**<br/>（如空事件查询 `NoMatchingEventsInQueryWindow`） |
| **`Partial`** | **Must Normalize**<br/>→ `Partial + Unknown`（禁止部分成功判 `Normal`） | **Allowed**<br/>（成功子项含 `Warning`） | **Allowed**<br/>（成功子项含 `Abnormal`） | **Forbidden**<br/>（已有子项成功，禁标 `CollectionFailed`） | **Forbidden**<br/>（已有子项成功，禁标 `Unsupported`） | **Forbidden**<br/>（已有子项成功，应落为 `Unknown`） | **Allowed**<br/>（部分成功无异常，其余失败/受限） |
| **`Unsupported`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed**<br/>（标准映射：硬件/系统不支持） | **Must Normalize**<br/>→ `Unsupported + Unsupported` | **Must Normalize**<br/>→ `Unsupported + Unsupported` |
| **`Unavailable`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Allowed**<br/>（标准映射：目标存在但指标不可用） | **Must Normalize**<br/>→ `Unavailable + Unavailable` |
| **`PermissionDenied`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden**<br/>（权限被拒非采集崩溃） | **Forbidden** | **Allowed**<br/>（标准映射：权限不足） | **Must Normalize**<br/>→ `PermissionDenied + Unavailable` |
| **`Failed`** | **Forbidden** | **Forbidden** | **Forbidden**<br/>（超时/崩溃非硬件损坏） | **Allowed**<br/>（标准映射：超时/崩溃/畸形 JSON） | **Forbidden** | **Must Normalize**<br/>→ `Failed + CollectionFailed` | **Must Normalize**<br/>→ `Failed + CollectionFailed` |
| **`Skipped`** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Forbidden** | **Must Normalize**<br/>→ `Skipped + Unknown` | **Allowed**<br/>（标准映射：阶段未启用） |

> **计数核验**：`Allowed` = 12 种，`Forbidden` = 28 种，`Must Normalize` = 9 种；$12 + 28 + 9 = 49$ 种组合全覆盖，无遗漏、无自相矛盾。

---

## 3. 完整 Schema 与纯合成自洽示例（对应 R2-03 / R3-01）

### 3.1 完整证据数据模型顶层结构（`Core/Contracts/Schema/`）

顶层契约 `ScanReport`（`schemaVersion = "1.0"`）固定包含 C-01 要求的全部基础字段与扩展证据区块，**正文结构、JSON 示例与 `completeness` 计数口径 100% 一致**：

- **顶层元数据（Phase 1 必填）**：`schemaVersion`、`scanId`、`collectedAtUtc`、`timeZoneId`、`computerName`（不可用时按契约表达 `null` + `computerNameStatus: "Unavailable"`）、`applicationVersion`、`collectorVersion`、`runtimeEnvironment`。
- **核心证据区块（与示例顶层键名完全对齐）**：
  - `categories[]`（逐类摘要：`id`、`name`、`collectionStatus`、`diagnosticFinding`、`source`、`collectedAtUtc`、`durationMs`、`queryParameters`、`queryResultMetadata`、`warnings`）
  - `deviceCatalog`（**统一嵌套容器**，含 `deduplicationKey`、`bucketCounts` 与 `devices[]`）
  - `drivers[]`（签名驱动表，主键 `driverRefId`，含 `boundDeviceIds[]`）
  - `interfacesAndBuses[]`（接口与总线链路状态，含 `deviceId` 与 `rawEvidenceRefId`）
  - `sensors[]`（传感器读数，含 `sensorId`、`deviceId`、`value`、`unit`、`source`、`collectedAtUtc`、`readMethod`、`validityCheck`、`referenceThresholdBasis`、`collectionStatus`、`diagnosticFinding`、`rawEvidenceRefId`）
  - `storageHealth[]`（SMART / NVMe 健康指标，含 `deviceId`、`collectionStatus`、`diagnosticFinding`、`rawEvidenceRefId`）
  - `systemEvents[]`（系统可靠性时间线；无匹配事件时为空数组 `[]` 且由 `categories[]` 记录 `Success + Unknown` 与 `NoMatchingEventsInQueryWindow`）
  - `collectionGaps[]`（全部非 `Success` 缺口汇总，含 `deviceId`、`rawEvidenceRefId`）
  - `rawEvidenceRefs[]`（原始诊断载荷引用索引，主键 `rawEvidenceRefId`）
  - `completeness`（`CollectionCompleteness`：按 **设备 / 类别 / 传感器** 三种粒度分别统计，显式声明分母与恒等关系）

### 3.2 纯合成数据示例（100% 结构一致、引用可解析、计数逐项对账）

```json
{
  "schemaVersion": "1.0",
  "scanId": "00000000-0000-4000-8000-000000000003",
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
      "collectionStatus": "Success",
      "diagnosticFinding": "Abnormal",
      "source": "PnpDeviceCollector",
      "collectedAtUtc": "2026-11-29T12:00:01Z",
      "durationMs": 120,
      "queryParameters": { "includeNonPresent": true },
      "queryResultMetadata": { "enumeratedCount": 5 },
      "warnings": []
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
      "presentUnclassified": 0,
      "hiddenOrNonPresent": 0,
      "historicalDisconnected": 1,
      "unclassifiedNonPresent": 0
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
    { "rawEvidenceRefId": "raw-bus-synth-001", "source": "InterfaceAndBusCollector", "payloadType": "SyntheticBusRecord" },
    { "rawEvidenceRefId": "raw-sns-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticSensorRecord" },
    { "rawEvidenceRefId": "raw-stor-synth-001", "source": "SensorAndHealthCollector", "payloadType": "SyntheticStorageGap" }
  ],
  "completeness": {
    "countingMethod": "NormalizedUpperInstancePath_SplitPresentPhysicalAndVirtual_ExcludeNonPresentFromCurrentTotal",
    "totalEnumeratedDevices": 5,
    "presentDevicesTotal": 4,
    "presentPhysicalCount": 3,
    "presentVirtualCount": 1,
    "presentUnclassifiedCount": 0,
    "hiddenOrNonPresentCount": 0,
    "historicalDisconnectedCount": 1,
    "unclassifiedNonPresentCount": 0,
    "deviceCollectionStatusCounts": {
      "Success": 4,
      "Partial": 1,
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
      "Unknown": 2
    },
    "totalCategories": 3,
    "categoryCollectionStatusCounts": {
      "Success": 2,
      "Partial": 1,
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
| `PnpDeviceCollector` | 全量 PnP 设备枚举、父子拓扑、硬件 ID、Problem Code、在位/隐藏/虚拟可观测字段 | Phase 1 起步，Phase 2 深化 | 只读 `Get-CimInstance` / PnP 查询；PS 7 & 5.1 双兼容 |
| `DriverCollector` | 签名驱动清单、版本/日期/提供商与设备绑定 | Phase 1 | 单项缺失标 `Unavailable`，不阻断其他设备 |
| `HardwareInventoryCollector` | OS、CPU、GPU、内存、主板、BIOS、磁盘/逻辑卷 | Phase 1 | 显存/序列号不可读标 `Unavailable`/`Unknown` |
| `InterfaceAndBusCollector` | PCI/PCIe 链路、USB、SATA/NVMe 控制器、网卡、音频、显示接口状态 | Phase 2 | 缺特定 cmdlet 时回退标准 CIM，不支持标 `Unsupported` |
| `SensorAndHealthCollector` | 受支持的传感器（含完整元数据与有效性）及 SMART/NVMe 存储健康 | Phase 2 | 非管理员受限标 `PermissionDenied`，硬件不支持标 `Unsupported` |
| `ReliabilityEventCollector` | PnP/Kernel-Power/BugCheck/WHEA/PCIe/存储/GPU/USB/网络/音频事件及 RAC/WER | Phase 3 | 必须记录精确查询窗口；**空结果默认 `Success` + `Unknown`（`NoMatchingEventsInQueryWindow`），严禁判为 `Normal`**；通道无权限标 `PermissionDenied` + `Unavailable` |

- **受控 PowerShell 7 & 5.1 双版本 Runner（C-03）**：优先探测 `pwsh.exe`（PS 7），回退 `powershell.exe`（PS 5.1）；强制 `-NoProfile`、固定随包只读脚本、UTF-8、stdout 纯 JSON 与 stderr 诊断分离、超时与取消终止子进程树；不修改机器级 ExecutionPolicy、不静默提权、不拼接任意命令，并记录实际运行的 PowerShell 版本。

### 4.2 `WinDeviceInspector.Diagnostics` 边界（Phase 3 触发创建）

- **依赖方向**：`Diagnostics` **仅依赖 `Core`**，**严禁依赖 `Collectors`、`Persistence` 或 `App`**。
- **核心职责**：只读消费 `Core` 的不可变 `ScanReport`，执行事件时间线规范化、跨源证据关联（例如将设备 `Code 43` 与驱动版本及 WHEA/BugCheck 关联）、传感器离群值校验、四层级聚合与双轴 `DiagnosticFinding` 综合评估。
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
| 2 | `全部当前设备` | **每个当前在位设备严格一行**（区分物理/虚拟/未分类在位子标识） | 含稳定 `deviceId` 与 `rawEvidenceRefId`，关联 `完整诊断数据.json`，**绝不静默丢弃复杂字段** |
| 3 | `异常设备` | 全部 `DiagnosticFinding == Abnormal` 设备明细 | 附 `ProblemCode`、错误释义与关联驱动 |
| 4 | `警告设备` | 全部 `DiagnosticFinding == Warning` 设备与可疑指标 | 注明警告原因与有效性检查结果 |
| 5 | `隐藏与历史设备` | 全部 `HiddenOrNonPresent`、`HistoricalDisconnected` 与 `UnclassifiedNonPresent` 设备 | 独立成表，注明不计入当前设备故障统计 |
| 6 | `驱动清单` | 全部签名驱动（INF、提供商、版本、日期、签名状态、绑定设备 ID） | 通过 `driverRefId` 与设备表双向关联 |
| 7 | `接口与总线` | PCI/PCIe、USB、SATA/NVMe、网络、音频、显示控制器与链路状态 | 保留原始速率/状态与不支持说明 |
| 8 | `传感器与健康` | 传感器读数（数值、单位、来源、时间、方法、有效性、阈值依据）+ SMART/NVMe | 离群值显式标 `OutOfRange`/`Suspect` |
| 9 | `系统事件` | 按时间线排序的可靠性与错误事件 | 顶部写明精确查询起止 UTC 时间、事件条数与空查询提示 |
| 10 | `采集失败与无法检测` | 全部 `Failed`/`PermissionDenied`/`Unsupported`/`Unavailable`/`Skipped` 项 | 逐项列出原因与权限/环境说明 |
| 11 | `采集完整性` | 设备枚举总数、统计口径、各采集器耗时、各粒度双轴覆盖率统计 | 满足“全部汇报”原则 |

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

## 7. 采集完整性统计口径与可执行测试矩阵（对应 R2-07 / R3-01 至 R3-05）

### 7.1 `CollectionCompleteness` 统计口径闭环（粒度、分母与恒等校验）

`CollectionCompleteness` 严格按三种互斥粒度分别计数，绝不混用分母：

1. **设备粒度（分母：`totalEnumeratedDevices`，先按 `NormalizedUpperInstancePath` 去重）**：
   - 桶分布恒等式：`totalEnumeratedDevices == presentPhysicalCount + presentVirtualCount + presentUnclassifiedCount + hiddenOrNonPresentCount + historicalDisconnectedCount + unclassifiedNonPresentCount`
   - 当前设备主数：`presentDevicesTotal == presentPhysicalCount + presentVirtualCount + presentUnclassifiedCount`（非在位设备一律不计入）
   - 状态计数恒等式：`sum(deviceCollectionStatusCounts) == totalEnumeratedDevices` 且 `sum(deviceDiagnosticFindingCounts) == totalEnumeratedDevices`
2. **采集器/类别粒度（分母：`totalCategories == categories.Length`）**：
   - `sum(categoryCollectionStatusCounts) == totalCategories` 且 `sum(categoryDiagnosticFindingCounts) == totalCategories`
3. **传感器/指标粒度（分母：`totalSensorMetrics == sensors.Length`）**：
   - `sum(sensorValidityCounts) == totalSensorMetrics`、`sum(sensorCollectionStatusCounts) == totalSensorMetrics` 且 `sum(sensorDiagnosticFindingCounts) == totalSensorMetrics`

### 7.2 分阶段可执行测试矩阵（全部采用纯合成数据）

- **Phase 1 创建的测试项目**：`tests/WinDeviceInspector.Core.Tests/`（`net10.0`，纯单元测试）与 `tests/WinDeviceInspector.Collectors.Tests/`（`net10.0-windows`，解析单元测试 + PowerShell 7/5.1 双版本集成测试）。

| 测试维度 | 所属阶段 | 负责测试项目 | 可执行测试方式与核心验收断言 |
| :--- | :---: | :--- | :--- |
| 启动/首页/读历史不触发采集；取消确认不启动进程；服务层门禁不可绕过 | **Phase 1 必测** | `Core.Tests` | Fake `IDeviceCollector` 调用次数严格为 `0`；无确认令牌直接调编排器必被拦截 |
| **通用 PnP 确定性分类、重叠属性、缺字段降级与重复实例去重**（`R3-03`） | **Phase 1 必测** | `Core.Tests` + `Collectors.Tests` | ① 重复 `InstancePath`（大小写差异）去重为 1 条；② 重叠输入（`isPresent=false` + `isHidden=true` + `Code 45`）确定性落入 `HistoricalDisconnected`；③ 缺字段（`isPresent=null` 或无法区分隐藏/历史）落入 `UnclassifiedNonPresent` 并附警告、不计入 `presentDevicesTotal`；④ `Code 45` 不触发当前设备 `Abnormal`，`Code 43` 映为 `Success+Abnormal` |
| **全部 49 种 `CollectionStatus × DiagnosticFinding` 组合参数化校验**（`R3-05`） | **Phase 1 必测** | `Core.Tests` | 使用 `[Theory]` + `[MemberData]` 遍历全部 **49 种**组合：① 12 种 `Allowed` 组合断言 `ScanReportValidator.Validate().IsValid == true`；② 28 种 `Forbidden` 组合断言 `IsValid == false` 且包含 `InvalidStatusCombination`；③ 9 种 `Must Normalize` 组合断言 `StatusNormalizer` 精确降级为目标 `Allowed` 组合且原始未降级输入被 `ScanReportValidator` 拒绝 |
| **`Partial` 状态与四层级状态聚合规则**（`R3-04`） | **Phase 1 必测** | `Core.Tests` | 验证 L1→L2→L3→L4 聚合：① PnP 成功 + SMART `PermissionDenied` → 设备级 `Partial + Unknown`（禁止 `Normal`）；② 任一子项 `Abnormal` 不被上级成功项掩盖；③ `CollectionCompleteness` 三粒度分母与恒等式全部成立 |
| **空事件日志、受限通道、窗口无事件与日志保留不足**（`R3-02`） | **Phase 1 必测**（契约与规范化） / **Phase 3 实测**（日志采集） | `Core.Tests` + `Collectors.Tests` | ① 空日志（0 条）与窗口内无事件均断言 `Success + Unknown`（`NoMatchingEventsInQueryWindow`），**严禁为 `Normal`**；② 日志通道无权访问断言 `PermissionDenied + Unavailable`；③ 日志保留期短于查询窗口断言 `DataValidityStatus = Suspect/Stale` + `DiagnosticFinding = Unknown` + 截断警告 |
| Schema v1 契约校验、跨引用完整性、未知字段向后兼容、禁写密钥/命令文本 | **Phase 1 必测** | `Core.Tests` | 验证 `deviceId`/`driverRefId`/`parentInstancePath`/`rawEvidenceRefId` 全可解析；未知 JSON 字段反序列化不崩溃 |
| PowerShell 7（`pwsh.exe`）与 Windows PowerShell 5.1（`powershell.exe`）双版本实测 | **Phase 1 必测** | `Collectors.Tests` | 版本检测、实际版本记录、UTF-8、stdout/stderr 分离、超时/取消终止子进程树、非管理员降级 |
| 本地历史保存、读取、损坏 JSON 容错、打开历史不采集 | **Phase 1 必测** | `Core.Tests` | 隔离临时目录测试；损坏文件被隔离不崩溃 |
| 原始 JSON 导出前提示（继续 vs 取消路径）与原样保真 | **Phase 1 必测** | `Core.Tests` | 取消时 `SaveDialog` 与 `FileWriter` 调用次数均为 `0`；继续时输出未经脱敏修改 |
| 传感器离群/无效值检测与完整元数据校验 | **Phase 2 必测** | `Core.Tests` + `Collectors.Tests` | `-273°C` 等离群值标 `OutOfRange`+`Warning`，缺单位/来源/时间时校验报错 |
| SMART / NVMe 能力差异（NVMe/SATA/虚拟盘/无权限降级） | **Phase 2 必测** | `Collectors.Tests` | 权限不足标 `PermissionDenied`+`Unavailable`，不支持标 `Unsupported` |
| 事件时间线规范化与跨源证据关联（禁启动扫描） | **Phase 3 必测** | `Diagnostics.Tests` | 合成 WHEA/BugCheck/KP41 关联正确；项目引用图证明 `Diagnostics` 无法访问 `Collectors` |
| XLSX 11 表行数与 `deviceId` 一致性、HTML 渲染安全、ZIP 四件套完整性、脱敏副本不改原件 | **Phase 4 必测** | `Reporting.Tests` | 校验 11 张表存在、每个当前设备严格一行、ZIP 内四文件齐全且脱敏操作零修改原始快照 |

---

## 8. C-02（Persistence 边界）与 `.sln` 位置对比（对应 R2-08，待负责人批准）

### 8.0 解决方案项目与测试项目总览（与 `TASK-0001_阶段A_R3_项目依赖图.mmd` 节点严格一致）

| 项目全称 | 阶段 | 目标框架 | 核心职责 |
| :--- | :---: | :---: | :--- |
| `WinDeviceInspector.App` | Phase 1 | `net10.0-windows` (WPF) | 空状态首页、扫描确认弹窗、进度/取消、历史浏览、统一导出隐私提示与保存框、组合根装配 |
| `WinDeviceInspector.Core` | Phase 1 | `net10.0` | 全量 PnP `DeviceCatalog` 确定性分类树、双轴状态与四层级聚合、49 组合 `ScanReportValidator`/`StatusNormalizer`、Schema v1 契约、`CollectionCompleteness`、扫描与导出门禁、核心接口（零 WPF/磁盘 I/O 依赖） |
| `WinDeviceInspector.Collectors` | Phase 1 起步 | `net10.0-windows` | PS 7 & 5.1 双版本只读 Runner 与 6 大可独立测试采集模块 |
| `WinDeviceInspector.Persistence` | Phase 1（C-02 待批准） | `net10.0` | `LocalAppData` 扫描历史、原子 JSON 读写、损坏容错、原始证据 JSON 写出（若批准方案 2 则并入 `Core/Persistence`） |
| `WinDeviceInspector.Diagnostics` | Phase 3 触发 | `net10.0` | 事件时间线规范化、跨源证据关联、传感器离群校验与诊断结论综合（仅依赖 `Core`，严禁启动扫描） |
| `WinDeviceInspector.Reporting` | Phase 4 触发 | `net10.0` | 四件套报告包（JSON / 11 表 XLSX / HTML / AI 分析说明 / `ZipArchive`）与可选脱敏副本 |
| `WinDeviceInspector.Core.Tests` | Phase 1 | `net10.0` | 确认门禁、49 组合 `[Theory]` 矩阵、4 层聚合与 `Partial`、PnP 确定性分类/降级/去重、空/受限日志语义、Schema v1 自洽与完整性计数、历史容错与导出取消门禁 |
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
