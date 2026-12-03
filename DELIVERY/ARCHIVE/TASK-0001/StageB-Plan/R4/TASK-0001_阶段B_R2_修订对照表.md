# TASK-0001 阶段 B 规划基线｜R2–R4 逐项修订对照表

- **历史提交链**：基准 `main` `980ecd90103e618d16e1d8aca52086a307de1964` → R1 `9791e953a1456765312ff8c1e90f703475aed95f` → R2 `3a97ff026aed57432920ac2fc5b93b0604fa098a` → R3 `552b9c61a6d81e359b24fbec8fa500d57a224090` → R4（本轮）

## 一、R4 定点修订对照表（针对 R3 审计剩余 2 项）

| 审计编号 | R3 原偏差定义 | `docs/TECHNICAL_ARCHITECTURE.md` 冻结原定义 | R4 修订结果 | 依据文件位置 |
| :---: | :--- | :--- | :--- | :--- |
| **`B-03-A`** | 结构方案第 3.2 节总述与任务书声称 `CollectionGap` 与其他 4 类一样同时具备 `validityStatus` 和 `originalDataValidityStatus`，但字段表未列 `originalDataValidityStatus`，造成内部自相矛盾 | 仅 **4 类进入状态规范化的业务对象**（`Category`、`Item`、`Device`、`Sensor`）同时具备 `validityStatus` 与 `originalDataValidityStatus`；`CollectionGap`（`collectionGaps[]`）为缺口汇总条目（`area`、`collectionStatus`、`diagnosticFinding`、`reason`），**不定义 `originalDataValidityStatus`** | 在结构方案第 3.2 节、实施任务书第 3 节、依赖图与自检回执中统一收口适用边界：明确 4 类对象含双字段、`CollectionGap` 不定义 `originalDataValidityStatus`，不擅自创造新 Schema 字段 | `docs/TECHNICAL_ARCHITECTURE.md`（`main`） |
| **`B-03-B`** | 结构方案第 3.3 节在位四桶子计数与守恒方程误写为 `presentVirtualOrLogicalCount` | `docs/TECHNICAL_ARCHITECTURE.md` 第 7.2 节冻结字段名为 **`presentVirtualCount`**（统计 `PresentVirtualOrLogical` 桶） | 全文恢复冻结字段名 **`presentVirtualCount`**，并在结构方案、任务书、依赖图与自检回执中同步更新在位四桶守恒方程：`presentDevicesTotal == presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount` | `docs/TECHNICAL_ARCHITECTURE.md` 第 7.2 节（`main`） |

## 二、R2–R3 已通过项汇总（保持不变）

| 审计编号 | 已通过内容摘要 | 依据文件位置 |
| :---: | :--- | :--- |
| **`B-01`** | R17 冻结 7×7×5 枚举（`Success`、`Normal(0)`..`Abnormal(6)`、`Valid(0)`..`OutOfRange(4)`）、`oplus()` 49 格与约束 A–E | `docs/TECHNICAL_ARCHITECTURE.md`；R17 校验脚本 |
| **`B-02`** | 三层 `DeviceOriginClassifier`、八桶 `DevicePresenceBucket` 与 `BusReportedHardware` 防误判硬约束 | `docs/TECHNICAL_ARCHITECTURE.md`；`TASK-0001_阶段A_R16_项目结构方案.md` |
| **`B-03`（其他已通过项）** | `schemaVersion = "1.0"`、18 个顶层字段、7 组计数映射、7 条守恒方程及总量字段 | `docs/TECHNICAL_ARCHITECTURE.md` |
| **`B-04`** | Phase 1 统一 6 个采集类别 = 6 个 `ICategoryCollector` = 6 个 DTO 与单类失败隔离 | `docs/完整设备诊断与报告导出需求.md`；结构方案第 4 节 |
| **负责人批准决策** | 独立 `WinDeviceInspector.Persistence` 项目 + 仓库根目录 `WinDeviceInspector.sln` | 项目负责人明确批准 |
