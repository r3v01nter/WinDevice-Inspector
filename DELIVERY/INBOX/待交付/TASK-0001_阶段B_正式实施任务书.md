# TASK-0001｜阶段 B 正式实施任务书（R4 修订版·待 ChatGPT 独立复审与负责人授权）

- **项目名称**：WinDevice-Inspector（`https://github.com/r3v01nter/WinDevice-Inspector`）
- **任务编号**：TASK-0001（阶段 B — Phase 1 首个可运行垂直切片）
- **当前状态**：**待独立复审（阶段 B 尚未获得编码执行授权；本轮严禁创建 `.sln`/`.csproj`/C# 文件）**
- **起草方**：Google Gemini（规划与阶段 B 前期代码预编写方）
- **独立审查与调度方**：ChatGPT
- **本机真机验证方**：Antigravity（Windows 11 x64）
- **最终决策方**：项目负责人

---

## 1. 任务前置状态与已生效决策

1. **阶段 A 基线**：`REV-TASK-0001-R17` 与 `R17-DOC-FIX` 已通过独立审计；权威基准为 `docs/TECHNICAL_ARCHITECTURE.md`（`main`，含第 7.2 节）、`docs/完整设备诊断与报告导出需求.md`（`main`）及 `TASK-0001_阶段A_R16_项目结构方案.md`（`delivery/TASK-0001-R17` 分支）。
2. **负责人已批准决策（绝不退回待决）**：
   - **`C-02` 已批准**：独立建立 **`WinDeviceInspector.Persistence`** 项目。
   - **`.sln` 位置已批准**：**`WinDeviceInspector.sln`** 置于仓库根目录。
   - **既有锁定决策**：`C-01 = A`（完整 Schema v1，`schemaVersion = "1.0"`）、`C-03 = A`（PowerShell 7 & Windows PowerShell 5.1 双版本支持并实测）、`D-05`（中文管理文档 / 英文代码契约）、`D-07 = A`（原始 JSON 导出前强制敏感度警告，取消不弹窗不写文件，零静默脱敏）。
3. **17 条项目硬红线**：C#/.NET 10 LTS/WPF、Windows 11 x64、PowerShell 只读子进程、`%LOCALAPPDATA%` 本地优先、零遥测/自动上传/在线 AI、零自动修复/改驱动/写注册表、强制 `app.manifest` `requestedExecutionLevel="asInvoker"`、零启动/后台/计划/空闲/未确认重试扫描、扫描前显式确认且取消零子进程、导出前敏感度警告且取消零写文件。

---

## 2. Phase 1 最小可运行垂直切片范围（严格隔离 Phase 2–4）

- **9 步端到端主链路**：空状态首页启动零扫描 → 点 `Start Quick Collection` → 显式扫描确认弹窗（披露范围/目的/敏感度/权限）→ 点取消零子进程启动 / 点确认执行 **6 个 Phase 1 采集器**（`SystemAndOsCollector`、`ComputeAndMemoryCollector`、`GraphicsAndDisplayCollector`、`StorageInventoryCollector`、`NetworkAdapterCollector`、`PnpAndDriverCollector`，支持 `pwsh.exe` 与 `powershell.exe` UTF-8 无 BOM、单类失败隔离、超时取消杀进程树）→ 独立 `WinDeviceInspector.Persistence` 原子保存至 `%LOCALAPPDATA%` → 浏览历史零新扫描且损坏隔离 → 原始 JSON 导出先弹敏感度警告（`D-07 = A`），取消不弹窗不写文件，确认后原样写出未脱敏 Schema v1 JSON。
- **Phase 2–4 严禁提前塞入**：不创建 `WinDeviceInspector.Diagnostics`（Phase 3）与 `WinDeviceInspector.Reporting`（Phase 4）；`interfacesAndBuses[]`、`sensors[]`、`storageHealth[]`、`systemEvents[]` 在 Phase 1 置空数组 `[]` 并在 `collectionGaps[]` 记为 `area` + `collectionStatus = Skipped` + `diagnosticFinding = Unknown` + `reason`。

---

## 3. 冻结核心模型、Schema v1 内部契约与核心接口

1. **R17 冻结状态模型（绝对不可修改）**：
   - `CollectionStatus`（7 态）：`Success`、`Partial`、`Unsupported`、`Unavailable`、`PermissionDenied`、`Failed`、`Skipped`；`NON_SUCCESS_RANK`：`Failed(5) > PermissionDenied(4) > Unavailable(3) > Unsupported(2) > Skipped(1)`。
   - `DiagnosticFinding`（7 态）与 `DIAG_RANK`：`Normal(0)`、`Unknown(1)`、`Unsupported(2)`、`Unavailable(3)`、`CollectionFailed(4)`、`Warning(5)`、`Abnormal(6)`。
   - `DataValidityStatus`（5 级 `VAL_RANK`）：`Valid(0) < Unverified(1) < Stale(2) < Suspect(3) < OutOfRange(4)`；`ValidityFloorRank(0)=0`、`ValidityFloorRank(1)=1`、`ValidityFloorRank(2|3|4)=5`。
   - 完整实现 49 格独立 `oplus()` 真值表、343 组三元组、245 域（51 合法 / 194 拒绝）`StatusNormalizer`（双入口 5 字段幂等，保留 `originalDataValidityStatus`）、`ChildFailureSummary` 约束 A–E 与 R16 `PureCtx(v)`（23 谓词）/`P1..P24`。
2. **PnP 三层来源与八桶分类**：三层 `DeviceOriginClassifier`（`BusReportedHardware` 严禁升级为 `ConfirmedPhysical`）+ 八桶 `DevicePresenceBucket`（`PresenceUnknown`、`PresentPhysical`、`PresentBusReportedHardware`、`PresentVirtualOrLogical`、`PresentUnclassified`、`HistoricalDisconnected`、`HiddenOrNonPresent`、`UnclassifiedNonPresent`）。
3. **Schema v1 顶层与内部完整契约（`schemaVersion = "1.0"`）**：
   - 18 个顶层字段完整保留：`schemaVersion`、`scanId`、`collectedAtUtc`、`timeZoneId`、`computerName`、`applicationVersion`、`collectorVersion`、`runtimeEnvironment`、`categories[]`、`devices[]`、`drivers[]`、`interfacesAndBuses[]`、`sensors[]`、`storageHealth[]`、`systemEvents[]`、`collectionGaps[]`、`rawEvidenceRefs[]`、`completeness`。
   - **子对象有效性字段与 `CollectionGap` 边界（`B-03-A`）**：4 类经状态规范化的业务对象（**Category、Item、Device、Sensor**）统一使用 **`validityStatus`** 与 **`originalDataValidityStatus`**；**`CollectionGap`**（`collectionGaps[]`）为采集缺口汇总记录（`area`、`collectionStatus`、`diagnosticFinding`、`reason`），**不定义 `originalDataValidityStatus`**。
   - **`CollectionCompleteness` 内部契约与守恒（`B-03-B`）**：严格按 `docs/TECHNICAL_ARCHITECTURE.md` 第 7.2 节完整实现 `countingMethod`、`totalEnumeratedDevices`、`presenceUnknownCount`、`presentDevicesTotal`（`= presentPhysicalCount + presentBusReportedHardwareCount + presentVirtualCount + presentUnclassifiedCount`，其中 **`presentVirtualCount`** 对应 `PresentVirtualOrLogical` 桶）、`nonPresentDevicesTotal`（`= historicalDisconnectedCount + hiddenOrNonPresentCount + unclassifiedNonPresentCount`）、`totalCategories`、`totalSensorMetrics`、`collectionGapsCount`，以及全部 **7 组计数映射**（`deviceCollectionStatusCounts`、`deviceDiagnosticFindingCounts`、`categoryCollectionStatusCounts`、`categoryDiagnosticFindingCounts`、`sensorValidityCounts`、`sensorCollectionStatusCounts`、`sensorDiagnosticFindingCounts`）与 7 条守恒恒等式。
4. **UTF-8、JSON 与接口契约**：PowerShell 输出强制 UTF-8 无 BOM（兼容 PS 5.1/7）；JSON 驼峰命名 + 中文往返测试；核心接口：`IPowerShellRunner`、`IScanConfirmationGate`、`ICategoryCollector`（6 实现）、`ICollectionOrchestrator`、`IScanHistoryStore`、`IExportConfirmationGate`、`IRawEvidenceExporter`、`IStatusNormalizer`。

---

## 4. 双阶段执行调度与验收标准

### 4.1 阶段 B-Pre：Gemini 预备代码包交付与 ChatGPT 静态审查
待本 R4 规划包通过 ChatGPT 复审且负责人正式发出编码授权后，Gemini 产出 **`TASK-0001_StageB_PreCode_Draft_NotRun.zip`**（由负责人直接上传 ChatGPT 对话审查），内含正式工程目录树、8 列字段 `PRECODE_MANIFEST.md` 与 `SHA256SUMS.txt`，所有编译/测试/运行项一律标 **`Not run`**。
- **`WinDeviceInspector.Core.Tests` 强制覆盖**：49 格独立 `oplus()`、343 组三元组、`ChildFailureSummary` 约束 A–E、R16 `Skipped` 负向 JSON 反例、L2–L4 递归扁平一致性、245 域（51/194）双入口 5 字段幂等（`validityStatus` 与 `originalDataValidityStatus`）、R16 `PureCtx(v)`/`P1..P24`、八桶与三层分类防误判、Schema v1 18 顶层字段与 `CollectionCompleteness`（含 `presentVirtualCount`、7 组计数映射及 7 条守恒恒等式）断言、中文 UTF-8 往返、扫描/导出确认门禁、临时目录本地历史原子读写与损坏容错。
- **`WinDeviceInspector.Collectors.Tests` 强制覆盖**：`IPowerShellRunner` 9 类离线桩场景、6 类采集器单类失败隔离、只读红线与 `app.manifest` `asInvoker` 静态断言、以及 Windows 11 PS 7 & PS 5.1 真机集成测试。

### 4.2 阶段 B-R1：Antigravity Windows 11 真机验证与有限纠错边界
仅在静态审查通过并获负责人真机授权后，由 Antigravity 在 **`delivery/TASK-0001-StageB-R1`** 执行 `dotnet --info`、`dotnet build .\WinDeviceInspector.sln -c Release`、`dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`、PS 7 & PS 5.1 双版本实测与 WPF 完整交互，提交 8 类真实证据。有限纠错阈值：累计改动 **> 10 文件**或净变更 **> 150 行**暂停上报；**0 行容忍绝对停止条件**：严禁擅改冻结枚举、`oplus()`、`ChildFailureSummary`、八桶与三层分类、Schema v1（含 `validityStatus`/`originalDataValidityStatus` 与 `CollectionCompleteness`）、17 条红线、测试断言或 `C-02` 依赖拓扑。
