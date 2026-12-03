# TASK-0001 阶段 B 规划基线｜R2–R3 逐项修订对照表（覆盖 `B-01`–`B-04` 与 `B-03-A`/`B-03-B`）

- **R1 审计基线**：HEAD `9791e953a1456765312ff8c1e90f703475aed95f`（基准 `main`：`980ecd90103e618d16e1d8aca52086a307de1964`）→ R2 解决了 `B-01`、`B-02`、`B-04`
- **R2 审计基线**：HEAD `3a97ff026aed57432920ac2fc5b93b0604fa098a`（父提交 `9791e953a1456765312ff8c1e90f703475aed95f`）→ R3 定点解决剩余内部契约 `B-03-A` 与 `B-03-B`

## 一、R3 定点修订对照表（针对 R2 审计剩余阻断 `B-03-A` 与 `B-03-B`）

| 审计编号 | R2 原误写/省略定义 | `docs/TECHNICAL_ARCHITECTURE.md` 冻结原定义 | R3 修订结果 | 依据文件位置 |
| :---: | :--- | :--- | :--- | :--- |
| **`B-03-A`** | `categories[]` 字段说明误写为 `dataValidityStatus`，未逐一列出 Category/Item/Device/Sensor 的完整有效性字段 | 全部相关对象统一使用 **`validityStatus`**，并保留 **`originalDataValidityStatus`** 的归一化前原始值语义 | 在结构方案第 3.2 节、实施任务书第 3 节与依赖图中彻底移除该错误字段名，逐对象锁定 `validityStatus` 与 `originalDataValidityStatus` | `docs/TECHNICAL_ARCHITECTURE.md`（`main`） |
| **`B-03-B`** | `completeness` 仅概括为 `collectionStatusCounts` 与 `diagnosticFindingCounts`，缺失 7 组完整映射及守恒关系 | 完整包含 `countingMethod`、`totalEnumeratedDevices`、`presenceUnknownCount`、`presentDevicesTotal`（在位四桶）、`nonPresentDevicesTotal`（非在位三桶）、`totalCategories`、`totalSensorMetrics`、`collectionGapsCount`，以及 **7 组计数映射**（`deviceCollectionStatusCounts`、`deviceDiagnosticFindingCounts`、`categoryCollectionStatusCounts`、`categoryDiagnosticFindingCounts`、`sensorValidityCounts`、`sensorCollectionStatusCounts`、`sensorDiagnosticFindingCounts`）与全部守恒恒等式 | 在结构方案第 3.3 节、实施任务书第 3–4 节与依赖图中逐字段恢复全部总量、7 组映射与 7 条守恒方程，并纳入 `Core.Tests` 强制断言 | `docs/TECHNICAL_ARCHITECTURE.md`（`main`） |

## 二、R2 已通过项汇总（保持不变）

| 审计编号 | R2 修订与通过结果 | 依据文件位置 |
| :---: | :--- | :--- |
| **`B-01`** | 已恢复 `CollectionStatus.Success`（7 态）、`DiagnosticFinding`（`Normal(0)`..`Abnormal(6)`）、`DataValidityStatus`（`Valid(0)`..`OutOfRange(4)`）、`oplus()` 49 格与约束 A–E（**R2 已通过**） | `docs/TECHNICAL_ARCHITECTURE.md`；R17 校验脚本 |
| **`B-02`** | 已恢复三层 `DeviceOriginClassifier`、八桶 `DevicePresenceBucket` 与 `BusReportedHardware` 防误判硬约束（**R2 已通过**） | `docs/TECHNICAL_ARCHITECTURE.md`；`TASK-0001_阶段A_R16_项目结构方案.md` |
| **`B-04`** | 已统一 Phase 1 为 6 个采集类别 = 6 个 `ICategoryCollector` = 6 个 DTO 并明确单类失败隔离（**R2 已通过**） | `docs/完整设备诊断与报告导出需求.md`；结构方案第 4 节 |
| **负责人决策** | 继续保持已批准状态：独立 `WinDeviceInspector.Persistence` 项目 + 仓库根目录 `WinDeviceInspector.sln` | 项目负责人明确批准 |
