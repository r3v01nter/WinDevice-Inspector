# TASK-0001 阶段 B｜项目结构方案（R3 修订版·完整对齐 Schema v1 内部契约与 Completeness 守恒）

- **项目名称**：WinDevice-Inspector
- **任务编号**：TASK-0001（阶段 B 规划基线 R3）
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

## 1. R17 冻结枚举、秩表与核心状态模型（`B-01` 已通过，保持不变）

1. **轴一：`CollectionStatus`（7 态）**：`Success` | `Partial` | `Unsupported` | `Unavailable` | `PermissionDenied` | `Failed` | `Skipped`；`NON_SUCCESS_RANK` 全序：`Failed = 5 > PermissionDenied = 4 > Unavailable = 3 > Unsupported = 2 > Skipped = 1`。
2. **轴二：`DiagnosticFinding`（7 态）与 `DIAG_RANK`（`BaseRank`）**：`Normal = 0`、`Unknown = 1`、`Unsupported = 2`、`Unavailable = 3`、`CollectionFailed = 4`、`Warning = 5`、`Abnormal = 6`。
3. **轴三：`DataValidityStatus`（5 级严格全序 `VAL_RANK`）与 `ValidityFloorRank`**：
   - `Valid = 0` → `ValidityFloorRank(0) = 0`（`Normal`）
   - `Unverified = 1` → `ValidityFloorRank(1) = 1`（`Unknown`）
   - `Stale = 2` → `ValidityFloorRank(2) = 5`（`Warning`）
   - `Suspect = 3` → `ValidityFloorRank(3) = 5`（`Warning`）
   - `OutOfRange = 4` → `ValidityFloorRank(4) = 5`（`Warning`）
4. **核心代数与四方一致性（R13–R17 100% 保真）**：
   - `oplus()` 独立硬编码 49 格真值表、20 组非成功有序混合对、343 组三元组代数性质。
   - `StatusNormalizer`：全 245 域（51 Allowed / 194 Rejected），双入口 5 字段结果对象幂等、保留 **`originalDataValidityStatus`**、去重 `warnings[]`。
   - `ChildFailureSummary` 四方交叉一致性（6 种叶子计数 + `maxDiagnosticRank` + `maxDataValidityRank` + 约束 A–E，对象层与 JSON 反序列化共用同一校验函数，保留 10 条递归规则不放宽）。
   - R16 两层非循环分类：`PureCtx(v)`（23 谓词）与 `P1..P24`（24 分类无重叠、无空洞、无空类）。

---

## 2. PnP 设备三层来源分类与八桶在位分类（`B-02` 已通过，保持不变）

- **三层 `DeviceOriginClassifier`**：第一层强虚拟/软件确认证据（`ConfirmedVirtualOrSoftware`）；第二层独立物理实体锚点（`ConfirmedPhysical`）；第三层总线/类别启发式证据（`BusReportedHardware`，**严禁升级或冒充 `ConfirmedPhysical`**）；冲突或零有效信号降级为 `OriginUnknown` + 警告。
- **八桶 `DevicePresenceBucket`**：
  1. `PresenceUnknown`（`isPresent == null`；独立计数，不计入当前在位或非在位）
  2. `PresentPhysical`（`isPresent == true` 且 `ConfirmedPhysical`）
  3. `PresentBusReportedHardware`（`isPresent == true` 且 `BusReportedHardware`）
  4. `PresentVirtualOrLogical`（`isPresent == true` 且 `ConfirmedVirtualOrSoftware`）
  5. `PresentUnclassified`（`isPresent == true` 且 `OriginUnknown`）
  6. `HistoricalDisconnected`（`isPresent == false` 且历史离线如 `Code 45`）
  7. `HiddenOrNonPresent`（`isPresent == false` 且系统隐藏非在位）
  8. `UnclassifiedNonPresent`（`isPresent == false` 且无法可靠区分隐藏/历史）

---

## 3. Schema v1 完整冻结契约（修复 `B-03-A` 与 `B-03-B`）

严格以 `docs/TECHNICAL_ARCHITECTURE.md` 原 Schema v1 冻结定义为唯一基准：**`schemaVersion` 锁定为 `"1.0"`**，完整保留 18 个顶层字段、全部子对象原始有效性字段名及 `CollectionCompleteness` 全部内部字段与守恒恒等式。

### 3.1 顶层 18 字段契约（固定保留原名）

| 序号 | 顶层字段名 | Phase 1 状态 | 说明 |
| :---: | :--- | :---: | :--- |
| 1 | `schemaVersion` | 必填（固定 `"1.0"`） | 次版本演进仅允许新增可选字段，绝不删除或改名既有字段 |
| 2 | `scanId` | 必填 | 单次扫描唯一 GUID |
| 3 | `collectedAtUtc` | 必填 | ISO-8601 UTC 时间 |
| 4 | `timeZoneId` | 必填 | 本机时区标识 |
| 5 | `computerName` | 必填（可空） | 不可用时置 `null` 并标注状态 `Unavailable` |
| 6 | `applicationVersion` | 必填 | 应用版本号 |
| 7 | `collectorVersion` | 必填 | 采集器版本号 |
| 8 | `runtimeEnvironment` | 必填 | 实际 PowerShell Edition/Version 与 `isAdministrator` |
| 9 | `categories[]` | 必填（6 项） | 逐类摘要对象（见 3.2 节逐字段契约） |
| 10 | `devices[]` | 必填 | 全量 PnP 设备清单（见 3.2 节逐字段契约） |
| 11 | `drivers[]` | 必填 | 签名驱动表（与 `devices[].driverRefId` 关联） |
| 12 | `interfacesAndBuses[]` | Phase 1 置 `[]` | Phase 2 启用；Phase 1 在 `collectionGaps[]` 记 `Skipped` + `Unknown` |
| 13 | `sensors[]` | Phase 1 置 `[]` | Phase 2–3 启用；Phase 1 在 `collectionGaps[]` 记 `Skipped` + `Unknown`（见 3.2 节） |
| 14 | `storageHealth[]` | Phase 1 置 `[]` | Phase 2 启用；Phase 1 在 `collectionGaps[]` 记 `Skipped` + `Unknown` |
| 15 | `systemEvents[]` | Phase 1 置 `[]` | Phase 3 启用；Phase 1 在 `collectionGaps[]` 记 `Skipped` + `Unknown` |
| 16 | `collectionGaps[]` | 必填 | 汇总全部 `Failed`/`PermissionDenied`/`Unsupported`/`Unavailable`/`Skipped` 缺口 |
| 17 | `rawEvidenceRefs[]` | 必填 | 复杂原始字段与大块诊断文本的稳定 ID 引用索引 |
| 18 | `completeness` | 必填 | `CollectionCompleteness` 完整统计对象（见 3.3 节完整契约与守恒方程） |

### 3.2 子对象有效性字段统一核验（修复 `B-03-A`：严格恢复 `validityStatus` 与 `originalDataValidityStatus`）

对照 `docs/TECHNICAL_ARCHITECTURE.md`，**全部 Category / Item / Device / Sensor / CollectionGap 对象的 JSON 有效性字段统一严格使用 `validityStatus`（与归一化保留字段 `originalDataValidityStatus`），严禁改名为其他名称**：

| 所属对象 | 必备状态与有效性字段（逐字段锁定） | 其余核心字段 |
| :--- | :--- | :--- |
| **`categories[]`（Category）** | `collectionStatus`、`diagnosticFinding`、**`validityStatus`**、**`originalDataValidityStatus`**、`childFailureSummary`、`warnings[]` | `id`、`name`、`source`、`collectedAtUtc`、`durationMs`、`queryParameters`、`data` |
| **分类下明细项（Item）** | `collectionStatus`、`diagnosticFinding`、**`validityStatus`**、**`originalDataValidityStatus`**、`warnings[]` | 对应 DTO 业务字段及 `rawEvidenceRefId`（可选） |
| **`devices[]`（Device）** | `collectionStatus`、`diagnosticFinding`、**`validityStatus`**、**`originalDataValidityStatus`**、`warnings[]` | `deviceId`、`instancePath`、`hardwareIds[]`、`compatibleIds[]`、`parentInstancePath`、`childDeviceIds[]`、`deviceClass`、`classGuid`、`busType`、`interfacePath`、`serviceName`、`name`、`friendlyName`、`manufacturer`、`isPresent`、`isHidden`、`originClassification`、`presenceBucket`、`pnpStatus`、`problemCode`、`problemDescription`、`driverRefId`、`driverSummary`、`rawEvidenceRefId` |
| **`sensors[]`（Sensor，Phase 2–3）** | `collectionStatus`、`diagnosticFinding`、**`validityStatus`**、**`originalDataValidityStatus`**、`validityCheck`、`warnings[]` | `sensorId`、`deviceId`、`metric`、`value`、`unit`、`source`、`collectedAtUtc`、`readMethod`、`referenceThresholdBasis` |
| **`collectionGaps[]`（Gap）** | `collectionStatus`、`diagnosticFinding`、**`validityStatus`** | `area`、`reason` |

- **语义保留**：`validityStatus` 表示经 `StatusNormalizer` 规范化后的当前 5 级有效性（`Valid`/`Unverified`/`Stale`/`Suspect`/`OutOfRange`）；**`originalDataValidityStatus`** 严格保留进入归一化前的原始 5 级有效性值，保障 R14-01 双入口 5 字段结果对象幂等。

### 3.3 `CollectionCompleteness`（`completeness`）完整内部契约与守恒恒等式（修复 `B-03-B`）

完整恢复 `docs/TECHNICAL_ARCHITECTURE.md` 中的全部总量字段、八桶独立计数、**7 组计数映射**、统计口径与守恒关系，不得简化或合并替换：

#### A. 元数据与总量 / 八桶计数字段
- `countingMethod`（字符串，显式声明统计口径，如八桶拆分与独立 `PresenceUnknown` 口径）
- `totalEnumeratedDevices`（枚举到的全部 PnP 设备总数）
- **独立未知在位计数**：`presenceUnknownCount`（对应 `PresenceUnknown`）
- **当前在位计数与 4 桶子计数**：`presentDevicesTotal`、`presentPhysicalCount`、`presentBusReportedHardwareCount`、`presentVirtualOrLogicalCount`、`presentUnclassifiedCount`
- **非在位计数与 3 桶子计数**：`nonPresentDevicesTotal`、`historicalDisconnectedCount`、`hiddenOrNonPresentCount`、`unclassifiedNonPresentCount`
- **类别、传感器与缺口总量**：`totalCategories`（Phase 1 固定为 6）、`totalSensorMetrics`（Phase 1 为 0）、`collectionGapsCount`

#### B. 全部 7 组计数映射（原名逐一锁定）
1. `deviceCollectionStatusCounts`（`Dictionary<CollectionStatus, int>`）
2. `deviceDiagnosticFindingCounts`（`Dictionary<DiagnosticFinding, int>`）
3. `categoryCollectionStatusCounts`（`Dictionary<CollectionStatus, int>`）
4. `categoryDiagnosticFindingCounts`（`Dictionary<DiagnosticFinding, int>`）
5. `sensorValidityCounts`（`Dictionary<DataValidityStatus, int>`）
6. `sensorCollectionStatusCounts`（`Dictionary<CollectionStatus, int>`）
7. `sensorDiagnosticFindingCounts`（`Dictionary<DiagnosticFinding, int>`）

#### C. 强制守恒恒等式（xUnit 必须逐条断言）
1. **总枚举设备八桶守恒**：`totalEnumeratedDevices == presenceUnknownCount + presentDevicesTotal + nonPresentDevicesTotal`
2. **当前在位四桶守恒**：`presentDevicesTotal == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualOrLogicalCount + presentUnclassifiedCount`（`presenceUnknownCount` 严禁混入 `presentDevicesTotal` 或 `nonPresentDevicesTotal`）
3. **非在位三桶守恒**：`nonPresentDevicesTotal == historicalDisconnectedCount + hiddenOrNonPresentCount + unclassifiedNonPresentCount`
4. **设备双轴映射守恒**：`sum(deviceCollectionStatusCounts) == totalEnumeratedDevices` 且 `sum(deviceDiagnosticFindingCounts) == totalEnumeratedDevices`
5. **类别双轴映射守恒**：`sum(categoryCollectionStatusCounts) == totalCategories` 且 `sum(categoryDiagnosticFindingCounts) == totalCategories`
6. **传感器三轴映射守恒**：`sum(sensorValidityCounts) == totalSensorMetrics`、`sum(sensorCollectionStatusCounts) == totalSensorMetrics` 且 `sum(sensorDiagnosticFindingCounts) == totalSensorMetrics`
7. **缺口总数守恒**：`collectionGapsCount == collectionGaps.Length`

---

## 4. Phase 1 采集类别与模块 1:1 统一清单（`B-04` 已通过，保持不变）

| 序号 | 类别 ID | 采集器模块（`Collectors/Categories/`） | 负责采集范围（严格只读） | 对应 DTO（`Core/Contracts/Schema/`） | 单类失败隔离方式 |
| :---: | :--- | :--- | :--- | :--- | :--- |
| 1 | `system_os` | `SystemAndOsCollector` | OS 版本/Build/架构/安装日期/最近启动时间；整机厂商/型号/系统类型；主板与 BIOS；可行只读电源/电池摘要（无电池台式机标 `Unsupported`） | `SystemAndOsSummaryDto` | 独立异常/超时捕获，仅映射本类并写 `collectionGaps[]`，不影响其余 5 类 |
| 2 | `compute_memory` | `ComputeAndMemoryCollector` | CPU 名称/核心数/逻辑处理器数；物理内存总量及可用内存模块信息 | `ComputeAndMemoryDto` | 内存模块缺失降级 `Partial`，保留 CPU 与总内存 |
| 3 | `graphics_display` | `GraphicsAndDisplayCollector` | GPU 名称、驱动版本、驱动日期（可用时） | `GraphicsAdapterDto[]` | 单适配器缺失记警告，不阻断整体扫描 |
| 4 | `storage_inventory` | `StorageInventoryCollector` | 物理磁盘、逻辑卷、容量、盘符、文件系统与可用空间（不含 Phase 2 SMART/NVMe） | `StorageInventoryDto` | 物理盘或卷单侧失败降级 `Partial` 并记缺口 |
| 5 | `network_adapters` | `NetworkAdapterCollector` | 网络适配器、链路状态、MAC、链路速度及 IP/DNS 配置（敏感数据标注） | `NetworkAdapterDto[]` | 单网卡异常独立隔离并记录 `warnings[]` |
| 6 | `pnp_and_drivers` | `PnpAndDriverCollector` | 全量 PnP 枚举 + 三层 `DeviceOriginClassifier` + 八桶 `DevicePresenceBucket` + 签名驱动信息 | `PnpAndDriverCollectionDto` | 写入 `devices[]`、`drivers[]` 与本类摘要；权限不足按双轴降级并计入 `completeness` |

---

## 5. 仓库根目录与 Phase 1 工程目录拓扑（已固化根目录 `.sln` 与独立 `Persistence`）

```text
WinDevice-Inspector/
├── WinDeviceInspector.sln                                    # [已批准] 位于仓库根目录，仅纳管 Phase 1 共 6 个项目
├── Directory.Build.props / .editorconfig
├── src/
│   ├── WinDeviceInspector.Core/                              # [net10.0] 纯类库（零 WPF、零 Win32、零磁盘 I/O）
│   ├── WinDeviceInspector.Collectors/                        # [net10.0-windows] 6 个 ICategoryCollector + IPowerShellRunner（仅引用 Core）
│   ├── WinDeviceInspector.Persistence/                       # [net10.0] [已批准独立项目] 本地历史与原始 JSON 导出（仅引用 Core）
│   └── WinDeviceInspector.App/                               # [net10.0-windows / WPF] 组合根 + app.manifest (asInvoker)
└── tests/
    ├── WinDeviceInspector.Core.Tests/                        # [net10.0 / xUnit] Core + Persistence
    └── WinDeviceInspector.Collectors.Tests/                  # [net10.0-windows / xUnit] Core + Collectors
```
