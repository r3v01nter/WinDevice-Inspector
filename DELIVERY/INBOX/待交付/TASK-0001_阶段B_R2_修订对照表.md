# TASK-0001 阶段 B 规划基线｜R2 逐项修订对照表（对应 R1 审计 `B-01`–`B-04`）

- **对应审查回执**：`TASK-0001 阶段 B 规划基线｜R1 独立审计回执`（审查 HEAD：`9791e953a1456765312ff8c1e90f703475aed95f`，基准 `main`：`980ecd90103e618d16e1d8aca52086a307de1964`）
- **修订原则**：100% 依据仓库冻结原文恢复定义，保留项目负责人已批准的独立 `WinDeviceInspector.Persistence` 项目与根目录 `WinDeviceInspector.sln`，不创建任何工程代码。

## 一、阻断问题逐项修订对照表

| 审计编号 | R1 原误写定义 | 仓库冻结原定义（权威基准） | R2 修订结果 | 依据文件位置 |
| :---: | :--- | :--- | :--- | :--- |
| **`B-01`** | `CollectionStatus` 将 `Success` 改为 `Succeeded`；`DiagnosticFinding` 误改为 `Normal/Info/Warning/Error/Critical/Unknown/NotApplicable` | `CollectionStatus` 7 态：**`Success`**/`Partial`/`Unsupported`/`Unavailable`/`PermissionDenied`/`Failed`/`Skipped`；`DiagnosticFinding` 7 态与 `DIAG_RANK`：**`Normal(0)`、`Unknown(1)`、`Unsupported(2)`、`Unavailable(3)`、`CollectionFailed(4)`、`Warning(5)`、`Abnormal(6)`**；`DataValidityStatus` 5 级 `VAL_RANK`：`Valid(0)`..`OutOfRange(4)` | 在结构方案第 1 节、实施任务书第 3 节与 Mermaid 依赖图中 100% 恢复 R17 冻结枚举名称、语义与双秩映射，保证 49 格 `oplus()`、51 合法三元组及约束 A–E 零偏差 | `docs/TECHNICAL_ARCHITECTURE.md`（`main`）；`DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_状态模型校验脚本.py`（`delivery/TASK-0001-R17`） |
| **`B-02`** | 仅保留 4 桶 `DeviceCatalog`，丢失 8 桶细分与三层 `DeviceOriginClassifier` | **八桶 `DevicePresenceBucket`**：1.`PresenceUnknown` 2.`PresentPhysical` 3.`PresentBusReportedHardware` 4.`PresentVirtualOrLogical` 5.`PresentUnclassified` 6.`HistoricalDisconnected` 7.`HiddenOrNonPresent` 8.`UnclassifiedNonPresent`；**三层 `DeviceOriginClassifier`**：强虚拟/软件确认证据、独立物理实体锚点、总线/类别启发式证据；`BusReportedHardware` 严禁升级为 `ConfirmedPhysical` | 在结构方案第 2 节、实施任务书第 3 节与 Mermaid 依赖图中完整恢复全部 8 桶定义、三层来源分级及 `BusReportedHardware` 防误判硬约束 | `docs/TECHNICAL_ARCHITECTURE.md`（`main`）；`TASK-0001_阶段A_R16_项目结构方案.md`（`delivery/TASK-0001-R17` 分支） |
| **`B-03`** | 使用 `schemaVersion = "1.0.0"`，用 `collectionCompleteness` / `deviceCatalog` 替换原顶层字段并遗漏多项区块 | **`schemaVersion = "1.0"`**，完整 18 个顶层契约字段：`schemaVersion`、`scanId`、`collectedAtUtc`、`timeZoneId`、`computerName`、`applicationVersion`、`collectorVersion`、`runtimeEnvironment`、`categories[]`、`devices[]`、`drivers[]`、`interfacesAndBuses[]`、`sensors[]`、`storageHealth[]`、`systemEvents[]`、`collectionGaps[]`、`rawEvidenceRefs[]`、`completeness` | 在结构方案第 3 节、实施任务书第 3 节与 Mermaid 依赖图中逐字段恢复全部 18 个顶层契约字段及 `schemaVersion = "1.0"`；Phase 2–3 未启用数组在 Phase 1 置空并登记 `collectionGaps[]` | `docs/TECHNICAL_ARCHITECTURE.md`（`main`） |
| **`B-04`** | 文字描述首版采集 8 类但目录树列出 7 个模块，数量与职责不对齐 | 要求统一 Phase 1 实际采集类别名称、数量、职责、DTO、失败隔离方式与依赖图标注，且不为了凑数新增无必要采集器 | 在结构方案第 4–5 节、实施任务书第 2.1 节与 Mermaid 依赖图中统一收敛为 **6 个高内聚 `ICategoryCollector` 模块**（`SystemAndOs`、`ComputeAndMemory`、`GraphicsAndDisplay`、`StorageInventory`、`NetworkAdapter`、`PnpAndDriver`），6 类别 = 6 模块 = 6 DTO 严格 1:1 对齐，并明确单类失败隔离 | `docs/完整设备诊断与报告导出需求.md`（`main`）；`TASK-0001_阶段B_项目结构方案.md` 第 4 节 |

## 二、已批准负责人决策保留确认（绝不回退为待审批）

| 决策编号 | 旧架构文档状态 | 项目负责人已批准决定 | R2 保留结果 |
| :---: | :--- | :--- | :--- |
| **`C-02`** | 旧 R16/架构文档曾标待审批 | **已批准**：独立建立 `WinDeviceInspector.Persistence` 项目 | 结构方案、实施任务书与 Mermaid 依赖图均锁定为独立已批准项目 |
| **`.sln` 位置** | 旧 R16/架构文档曾标待审批 | **已批准**：`WinDeviceInspector.sln` 置于仓库根目录 | 结构方案、实施任务书与 Mermaid 依赖图均锁定为根目录已批准路径 |
