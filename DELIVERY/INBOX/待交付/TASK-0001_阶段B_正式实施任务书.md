# TASK-0001｜阶段 B 正式实施任务书（R2 修订版·待 ChatGPT 独立复审与负责人授权）

- **项目名称**：WinDevice-Inspector（`https://github.com/r3v01nter/WinDevice-Inspector`）
- **任务编号**：TASK-0001（阶段 B — Phase 1 首个可运行垂直切片）
- **当前状态**：**待独立复审（阶段 B 尚未获得编码执行授权；本轮严禁创建 `.sln`/`.csproj`/C# 文件）**
- **起草方**：Google Gemini（规划与阶段 B 前期代码预编写方）
- **独立审查与调度方**：ChatGPT
- **本机真机验证方**：Antigravity（Windows 11 x64）
- **最终决策方**：项目负责人

---

## 1. 任务前置状态与已生效决策

### 1.1 阶段 A 已通过基线
- `REV-TASK-0001-R17`：R17 核心算法与状态模型静态审查通过。
- `R17-DOC-FIX`：通过 ChatGPT 独立审计，阶段 A 核心技术返修与文档补正完成。
- 权威技术基准：`docs/TECHNICAL_ARCHITECTURE.md`（`main`）、`docs/完整设备诊断与报告导出需求.md`（`main`）及 `TASK-0001_阶段A_R16_项目结构方案.md`（`delivery/TASK-0001-R17` 分支）。

### 1.2 项目负责人已批准的架构决定（已生效，绝不退回待决）
1. **`C-02` 已批准**：独立建立 **`WinDeviceInspector.Persistence`** 项目（`src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj`）。
2. **`.sln` 位置已批准**：**`WinDeviceInspector.sln`** 置于仓库根目录。
3. **既有锁定决策**：`C-01 = A`（完整 Schema v1，`schemaVersion = "1.0"`）、`C-03 = A`（PowerShell 7 与 Windows PowerShell 5.1 双版本支持并实测）、`D-05`（中文管理文档 / 英文代码与契约）、`D-07 = A`（原始 JSON 导出前强制敏感度警告，取消不弹窗不写文件，原始证据绝不静默脱敏）。

### 1.3 不可违反的 17 条项目硬红线（核对要点）
- C# / .NET 10 LTS / WPF，首发 Windows 11 x64；PowerShell 仅作受控只读子进程。
- 本地优先存储（`%LOCALAPPDATA%`）；严禁遥测、自动上传、云同步或自动连接在线 AI。
- 严禁自动修复、修改驱动、写注册表或静默提权（`app.manifest` 强制 `requestedExecutionLevel="asInvoker"`）。
- 严禁应用启动扫描、后台/计划/空闲扫描或未经确认自动重试；每次扫描须用户主动触发并显式确认（披露范围、目的、敏感度、权限），点取消绝不启动采集子进程。
- 原始证据绝不静默脱敏；导出原始 JSON 前强制提示敏感度，点取消不打开 `SaveFileDialog`、不写任何文件。

---

## 2. Phase 1 最小可运行垂直切片范围（严格隔离 Phase 2–4）

### 2.1 Phase 1 端到端主链路（9 步）
1. WPF 启动显示空状态首页；启动与浏览历史绝不触发系统采集。
2. 用户点击 `Start Quick Collection`。
3. 弹出显式扫描确认窗口（披露范围、目的、敏感数据类别、权限要求）。
4. 用户点“取消”直接返回，**绝不创建或启动 PowerShell 子进程**；点“确认”进入采集。
5. 通过受控只读 PowerShell 子进程（支持 `pwsh.exe` 与 `powershell.exe`，UTF-8 无 BOM）执行 **6 个 Phase 1 采集器模块**（`SystemAndOsCollector`、`ComputeAndMemoryCollector`、`GraphicsAndDisplayCollector`、`StorageInventoryCollector`、`NetworkAdapterCollector`、`PnpAndDriverCollector`），单类失败严格隔离并写入 `collectionGaps[]`，绝不丢弃其余成功类别。
6. 采集过程展示进度并支持取消（取消时终止子进程树）。
7. 完成后经由独立 `WinDeviceInspector.Persistence` 原子保存至 `%LOCALAPPDATA%\WinDeviceInspector\History\`。
8. 用户可在界面浏览并打开任意历史快照，绝不触发新扫描；损坏历史文件安全隔离提示。
9. 用户点击原始 JSON 导出时先弹敏感度警告（`D-07 = A`）：取消不弹保存框、不写文件；确认后原样写出未脱敏的 Schema v1（`schemaVersion = "1.0"`）JSON。

### 2.2 明确排除在 Phase 1 之外的功能（严禁提前塞入）
- 不创建 `WinDeviceInspector.Diagnostics`（Phase 3）与 `WinDeviceInspector.Reporting`（Phase 4）。
- 不实现 `interfacesAndBuses[]` / `storageHealth[]`（Phase 2）、`sensors[]`（Phase 2–3）、`systemEvents[]`（Phase 3）采集器——Phase 1 统一在 Schema v1 中保留空数组 `[]` 并在 `collectionGaps[]` 标为 `CollectionStatus.Skipped` + `DiagnosticFinding.Unknown` + `DataValidityStatus.Unverified`。
- 不实现 11 表 XLSX、HTML、AI 说明、四件套 ZIP 打包与可选脱敏副本（Phase 4）。

---

## 3. 冻结核心模型、Schema v1 与接口契约

1. **R17 冻结状态模型（绝对不可修改）**：
   - `CollectionStatus`（7 态）：`Success`、`Partial`、`Unsupported`、`Unavailable`、`PermissionDenied`、`Failed`、`Skipped`；`NON_SUCCESS_RANK`：`Failed(5) > PermissionDenied(4) > Unavailable(3) > Unsupported(2) > Skipped(1)`。
   - `DiagnosticFinding`（7 态）与 `DIAG_RANK`：`Normal(0)`、`Unknown(1)`、`Unsupported(2)`、`Unavailable(3)`、`CollectionFailed(4)`、`Warning(5)`、`Abnormal(6)`。
   - `DataValidityStatus`（5 级 `VAL_RANK`）：`Valid(0) < Unverified(1) < Stale(2) < Suspect(3) < OutOfRange(4)`；`ValidityFloorRank(0)=0`、`ValidityFloorRank(1)=1`、`ValidityFloorRank(2|3|4)=5`。
   - 完整落地 49 格独立 `oplus()` 真值表、343 组三元组、245 域（51 合法 / 194 拒绝）`StatusNormalizer`（双入口 5 字段幂等）、`ChildFailureSummary` 约束 A–E 与 R16 `PureCtx(v)`（23 谓词）/`P1..P24`。
2. **PnP 三层来源分类与八桶分类**：完整实现 `DeviceOriginClassifier`（强虚拟/软件确认证据、独立物理实体锚点、总线/类别启发式证据；`BusReportedHardware` 严禁升级为 `ConfirmedPhysical`）与全部 8 个 `DevicePresenceBucket`（`PresenceUnknown`、`PresentPhysical`、`PresentBusReportedHardware`、`PresentVirtualOrLogical`、`PresentUnclassified`、`HistoricalDisconnected`、`HiddenOrNonPresent`、`UnclassifiedNonPresent`）。
3. **Schema v1 顶层契约（18 字段完整保留）**：`schemaVersion`（`"1.0"`）、`scanId`、`collectedAtUtc`、`timeZoneId`、`computerName`、`applicationVersion`、`collectorVersion`、`runtimeEnvironment`、`categories[]`、`devices[]`、`drivers[]`、`interfacesAndBuses[]`、`sensors[]`、`storageHealth[]`、`systemEvents[]`、`collectionGaps[]`、`rawEvidenceRefs[]`、`completeness`。
4. **UTF-8 与 JSON 契约**：PowerShell 标准输出强制 UTF-8 无 BOM（显式兼容 PS 5.1 与 PS 7 编码差异）；JSON 属性采用驼峰命名并与 Schema v1 枚举一致；必须通过中文往返序列化与反序列化兼容性测试。
5. **核心接口（定义于 `Core/Interfaces/`）**：`IPowerShellRunner`、`IScanConfirmationGate`、`ICategoryCollector`（6 个 Phase 1 实现）、`ICollectionOrchestrator`、`IScanHistoryStore`、`IExportConfirmationGate`、`IRawEvidenceExporter`、`IStatusNormalizer`。

---

## 4. 双阶段执行调度与验收标准

### 4.1 阶段 B-Pre：Gemini 预备代码包交付与 ChatGPT 静态审查
待本 R2 规划包通过 ChatGPT 复审且项目负责人正式发出编码授权后，Google Gemini 生成唯一压缩包 **`TASK-0001_StageB_PreCode_Draft_NotRun.zip`**（由项目负责人直接上传 ChatGPT 对话进行静态审查）：
- **包内必备**：正式工程目录树（根目录 `WinDeviceInspector.sln` + 6 个项目 + `app.manifest` `asInvoker`）、**8 列字段 `PRECODE_MANIFEST.md`**（文件路径、文件名称、文件类型、文件大小、SHA-256、对应模块、验证状态、备注）与 **`SHA256SUMS.txt`**。
- **`Not run` 声明要求**：所有编译、测试、PowerShell 与 WPF 运行项一律如实标 `Not run`。
- **xUnit 强制覆盖**：
  - `WinDeviceInspector.Core.Tests`：49 格独立 `oplus()`、343 组三元组、`ChildFailureSummary` 约束 A–E、R16 `Skipped` 负向 JSON 反例、L2–L4 递归扁平一致性、245 域（51 合法 / 194 拒绝）双入口 5 字段幂等、R16 `PureCtx(v)` 23 谓词与 `P1..P24`、八桶与三层分类防误判、Schema v1 18 顶层字段与中文往返测试、扫描/导出确认门禁、临时目录本地历史原子读写与损坏容错。
  - `WinDeviceInspector.Collectors.Tests`：`IPowerShellRunner` 9 类离线桩场景（正常退出、超时、非零退出码、`PermissionDenied`、`Unavailable`、`CancellationToken` 取消、空输出、中文输出、单对象与数组差异）、6 类采集器单类失败隔离、只读红线与 `asInvoker` 静态断言、以及 Windows 11 双版本（PS 7 & PS 5.1）真机集成测试。

### 4.2 阶段 B-R1：Antigravity Windows 11 真机验证与有限纠错边界
仅在静态审查通过并获负责人真机实施授权后，由 Antigravity 在专用分支 **`delivery/TASK-0001-StageB-R1`** 执行：
1. **必跑验证**：`dotnet --info`、`dotnet build .\WinDeviceInspector.sln -c Release`、`dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`、PowerShell 7 & Windows PowerShell 5.1 双版本实测、WPF 启动与完整交互（空状态 → 扫描确认与取消 → 采集与完整性 → 本地历史无新扫描 → 导出敏感度警告与取消/确认）。
2. **必交 8 类真实证据**：SDK 信息、编译日志、测试日志、双版本 PS 实测输出、WPF 运行证据、已知问题、有限修复记录、最终 Git SHA。
3. **有限纠错边界**：允许局部编译/空值/XAML 笔误/NuGet 小版本适配；累计改动 **> 10 个文件**或非自动生成代码净变更 **> 150 行**必须暂停上报；**0 行容忍绝对停止条件**：严禁擅改冻结枚举、`oplus()`、`ChildFailureSummary` 约束 A–E、八桶与三层分类、Schema v1 18 字段、17 条红线、测试断言或 `C-02` 依赖拓扑。
