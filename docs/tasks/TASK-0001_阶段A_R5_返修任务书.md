# TASK-0001 阶段 A｜R5 架构方案定点返修任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R5（阶段 A 定点返修）
- **任务类型**：阶段 A 架构方案返修（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R5 文件、执行静态校验并推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展独立审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R4`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R4 @ c13a007e79ad52d3755c0b9f1f297f96ee690efb`；结论：不通过，需 R5 定点修订；阶段 B 继续未授权）
- **基准分支**：`main`（执行时基于远端最新 `main` HEAD 创建分支，并在回执中记录 `git rev-parse HEAD` 与 `git merge-base HEAD origin/main` 的完整 40 位 SHA）
- **专用交付分支**：`delivery/TASK-0001-R5`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，**保留 R4 原始交付，不覆盖历史轮次**）
- **R4 修订底稿来源**：`delivery/TASK-0001-R4 @ c13a007e79ad52d3755c0b9f1f297f96ee690efb`（三份 R4 交付文件）

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R4` 独立审计回执，R4 已通过 `PresenceUnknown` 与 `UnclassifiedNonPresent` 拆分、7 台合成设备计数恒等式、空事件 `Success + Unknown`、49 组合完整列表、10 节点无环依赖图及阶段 A 边界约束；但仍检出 **4 项定点逻辑缺陷（`R4-AUDIT-01` 至 `R4-AUDIT-04`）**。

本轮 R5 **仅处理以下 4 项问题（`R5-01` 至 `R5-04`）**，保留 R4 全部已通过章节，**不扩大范围，不创建源码/工程/脚本/测试项目，不修改正式技术架构文档，不启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`TASK-0001_阶段A_R5_返修任务书.md`
2. R4 独立审计回执：`REV-TASK-0001-R4`（如已归档则读取对应归档路径）
3. R4 原始交付底稿（来自 `delivery/TASK-0001-R4 @ c13a007e79ad52d3755c0b9f1f297f96ee690efb`）：
   - `TASK-0001_阶段A_R4_项目结构方案.md`
   - `TASK-0001_阶段A_R4_项目依赖图.mmd`
   - `TASK-0001_阶段A_R4_完成回执.md`
4. 协作红线参考（仅核对分支与门禁）：`AI_AGENT_GUIDE.md`、`docs/任务中心/当前任务.md`

---

## 3. 必须完成的四项定点返修内容

### R5-01｜聚合函数补齐 `DataValidityStatus` 输入与非 `Valid` 阻断规则（对应 `R4-AUDIT-01`，高）

**问题根因**：R4 第 2.3.2 节定义 `AggregateDiagnosticFinding(IReadOnlyCollection<DiagnosticFinding> children, CollectionStatus aggregatedCollectionStatus)`，却要求所有子项满足 `DataValidityStatus == Valid` 才能判为 `Normal`；函数签名未传入 `DataValidityStatus`，导致实现者无法执行该校验。

必须完成：
1. **修正聚合函数输入签名**：定义包含三元状态的完整子项结构（例如 `ChildStatusEntry(CollectionStatus CollectionStatus, DiagnosticFinding DiagnosticFinding, DataValidityStatus DataValidityStatus)`），使 `AggregateDiagnosticFinding` 与 `AggregateCollectionStatus` 可直接读取每个子项的 `DataValidityStatus`。
2. **明确非 `Valid` 子项对聚合结论的确定性影响**：逐一规定当任一子项的 `DataValidityStatus` 为 `Suspect`、`OutOfRange`、`Stale` 或 `Unverified` 时的聚合结果：
   - 任何包含非 `Valid` 子项的集合**严禁聚合为 `Normal`**（即使所有子项的 `DiagnosticFinding` 均为 `Normal` 且 `CollectionStatus == Success`）；
   - 明确各非 `Valid` 状态的最低严重度映射（例如：`Suspect` / `OutOfRange` / `Stale` 至少抬升至 `Warning`；`Unverified` 至少降级/抬升至 `Unknown`，若其他子项已存在更严重的 `Abnormal` 或 `CollectionFailed` 则保留更高严重度）。
3. **补充合成测试断言**：增加“全部子项 `DiagnosticFinding == Normal` 但混入 1 个 `Suspect` / `OutOfRange` / `Stale` / `Unverified` 子项”的参数化测试，证明**任何非 `Valid` 子项都绝不可能被聚合为 `Normal`**。

### R5-02｜统一 `DeviceOriginClassifier` 门禁表达式、6 字段参与规则与测试断言（对应 `R4-AUDIT-02`，高）

**问题根因**：R4 第 1.1 节的布尔门禁 `(HardwareIds 为空 && CompatibleIds 为空) OR (EnumeratorPrefix 未知/为空 && BusType 为空)` 与同节文字及第 7.2 节测试要求（“缺少 HardwareIds 一律降级”“未知枚举器一律降级”）自相矛盾；且 `ClassGuid` 列入输入字段却未写入 `hasVirtualSignal` / `hasPhysicalSignal` 的实际计算公式。

必须完成：
1. **三处 100% 统一**：统一门禁布尔表达式、正文文字解释与第 7.2 节测试矩阵断言，严禁出现“代码公式用 `&&`、文字与测试写单一缺失即降级”的矛盾（明确选定单一严格且自洽的门禁表达式并三处同步）。
2. **明确全部 6 个字段的参与公式**：明确定义 `HardwareIds`、`CompatibleIds`、`EnumeratorPrefix`、`ServiceName`、`ClassGuid`、`BusType` 各自如何参与前置门禁、`hasPhysicalSignal` 与 `hasVirtualSignal` 的计算（`ClassGuid` 必须明确写入公式规则，例如列明已知软件/虚拟类 GUID 集合与物理总线/硬件类 GUID 规则，或显式说明其精确判定逻辑，不得悬空）。
3. **五类输入给出唯一结果**：对以下 5 种边界分别给出唯一确定的输出：
   - 必填字段缺失（命中前置门禁 → `OriginUnknown`）
   - 单一有效物理或虚拟信号（→ 对应 `ConfirmedPhysical` / `ConfirmedVirtualOrSoftware`）
   - 多信号一致（→ 对应已确认来源）
   - 多信号冲突（`hasPhysicalSignal && hasVirtualSignal` → `OriginUnknown` + 冲突警告）
   - 零有效信号（`!hasPhysicalSignal && !hasVirtualSignal` → `OriginUnknown`）
4. **补充边界合成测试**：覆盖 `HardwareIds` 为空但 `CompatibleIds` 非空、`EnumeratorPrefix` 未知但 `BusType` 已知、`ClassGuid` 命中/冲突、多信号冲突等全部边界，确保测试预期与门禁公式完全一致。

### R5-03｜消除 `StatusNormalizer` 全部 9 项 `Must Normalize` 的条件交集（对应 `R4-AUDIT-03`，高）

**问题根因**：R4 第 2.4.2 节对 `(Success, Unavailable)` 的分支 1A 与 1B 存在交集（例如 `sourceType = PnpDevice && reasonCode = NoMatchingEventsInQueryWindow && isQueryEmpty = true` 同时满足 1A 和 1B，分别指向 `(Success, Unknown)` 与 `(Unavailable, Unavailable)`）。

必须完成：
1. **将 `(Success, Unavailable)` 的 1A、1B 改为严格互斥**：在分支条件中强制绑定 `sourceType` 与 `reasonCode` 的互斥域，例如：
   - 分支 1A 仅匹配事件日志域（如 `sourceType == EventLog && reasonCode ∈ {NoMatchingEventsInQueryWindow, EventLogRetentionTruncated}`）；
   - 分支 1B 仅匹配非事件数据缺失域（如 `sourceType != EventLog && (reasonCode == DataMissing || exceptionCategory == NotFound)`）；
   - 跨源矛盾组合（如 `sourceType == PnpDevice && reasonCode == NoMatchingEventsInQueryWindow`）**既不命中 1A 也不命中 1B**，直接落入冲突安全降级分支并记录上下文冲突警告。
2. **逐项复核全部 9 项 `Must Normalize` 组合**：对 7×7 表中的全部 9 项 `Must Normalize` 逐一检查子分支条件交集与未覆盖输入，确保每一项内部所有条件分支**两两互斥（`Branch_i ∩ Branch_j == ∅`）**；若存在优先级匹配，必须显式写出 `else if` 顺序与前置冲突拦截规则。
3. **统一安全降级**：对无法唯一判定或存在上下文冲突的输入，规定统一安全降级输出（如 `(CollectionStatus.Failed, DiagnosticFinding.CollectionFailed)` 或 `(rawCollectionStatus, DiagnosticFinding.Unknown)`，具体按规则写死），**严禁输出 `Normal`**。
4. **补充互斥性自动化测试断言**：在测试矩阵中明确增加互斥性检验，证明**任意上下文输入在全部 9 项规则中最多命中 1 个正常分支**，且跨源冲突/缺失上下文均落入安全降级且绝不输出 `Normal`。

### R5-04｜明确 `AggregateCollectionStatus` 中 `isExplicitlySkipped` 的输入约束（对应 `R4-AUDIT-04`，中）

**问题根因**：R4 将 `isExplicitlySkipped == true` 置于最高优先级，即使 `children` 非空也会直接返回 `Skipped`，可能掩盖已经实际执行产生的成功或失败证据。

必须完成：
1. **明确前置输入契约**：明确规定 `isExplicitlySkipped == true` 时必须满足 `children.Count == 0`（真正显式跳过执行时不得存在已执行的子项结果）。
2. **明确冲突输入的处理规则**：当 `isExplicitlySkipped == true && children.Count > 0` 同时出现时，**严禁返回 `Skipped` 覆盖子项证据**——必须明确采用以下二选一的唯一规则（推荐规则 A）：
   - **规则 A（契约层严格拒绝）**：直接抛出 `ArgumentException` / 返回契约校验错误，拒绝非法输入；
   - **规则 B（容错层保护证据）**：忽略 `isExplicitlySkipped`，按非空 `children` 正常聚合状态，并附加 `ContractConflictWarning`。
3. **补充冲突输入合成测试**：覆盖 `isExplicitlySkipped = true` 搭配 `[Failed]`、`[PermissionDenied]`、`[Success]` 等非空子项的测试断言，证明真实失败证据绝不会被 `Skipped` 覆盖。

---

## 4. 严格约束与禁止事项（红线）

- **仅修订三份 R5 文档**：严禁创建或修改任何 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁启动阶段 B**：阶段 B 继续保持未授权状态。
- **严禁修改正式仓库基线文档**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md` 或历史归档。
- **严禁替负责人拍板**：不得擅自批准 `C-02`（Persistence 边界）或 `.sln` 位置，继续保留待负责人决定状态。
- **不覆盖历史轮次**：保留 R4 原始交付，不得覆盖 R1/R2/R3/R4。
- **Git 红线**：严禁直接推送 `main`、强推、重写历史或自行合并 PR。

---

## 5. 交付文件、分支与可复验留痕要求（Antigravity 执行）

### 5.1 必须交付的三份完整 R5 文件

在专用交付分支 `delivery/TASK-0001-R5` 中，将以下三份完整、自包含文件平面放入 **`DELIVERY/INBOX/待交付/`**：

1. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R5_项目结构方案.md`
2. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R5_项目依赖图.mmd`
3. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R5_完成回执.md`

### 5.2 可独立复验留痕要求

1. **准确记录基线与父提交**：在 `TASK-0001_阶段A_R5_完成回执.md` 中同时记录 `git rev-parse HEAD`、`git rev-parse HEAD^`（父提交）与 `git merge-base HEAD origin/main` 的完整 40 位 SHA。
2. **如实标注静态校验性质与未执行项**：如执行本地静态校验，须在回执中附上关键断言与真实 stdout 输出，并明确注明“属执行方自检记录，不替代 ChatGPT 独立复验”；`dotnet build`、`dotnet test`、Windows 11 实机采集与 PowerShell 7/5.1 集成测试一律标为 `Not run`。
3. **停止门禁**：推送 `delivery/TASK-0001-R5` 并汇报分支名、完整 SHA 与文件清单后立即停止，等待项目负责人明确触发 ChatGPT 开展 R5 独立审查。

---

## 6. 验收自检清单

- [ ] `R5-01`：`AggregateDiagnosticFinding` 具备完整子项 `DataValidityStatus` 输入，明确非 `Valid` 影响规则，并有参数化测试证明非 `Valid` 永不聚合为 `Normal`。
- [ ] `R5-02`：`DeviceOriginClassifier` 的门禁布尔公式、6 字段（含 `ClassGuid`）计算规则、文字解释与测试断言三处 100% 一致。
- [ ] `R5-03`：全部 9 项 `Must Normalize` 的条件分支两两互斥无交集，跨源/缺失上下文统一安全降级且绝不输出 `Normal`，含互斥性测试。
- [ ] `R5-04`：`isExplicitlySkipped == true` 明确要求 `children.Count == 0`，冲突输入有唯一安全处理与测试，绝不吞掉真实失败证据。
- [ ] 零源码/工程文件混入、未改正式架构文档、未覆盖 R4、未代批 `C-02` 与 `.sln` 位置、未推 `main`、未启动阶段 B。
