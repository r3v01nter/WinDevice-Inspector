# TASK-0001 阶段 A｜R4 架构方案定点返修任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R4（阶段 A 定点返修）
- **任务类型**：阶段 A 架构方案返修（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R4 文件、执行静态校验并留存输出证据、推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展独立审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R3`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R3 @ 31a690b1e4de6f5b9ea42b9b90e4d24a034f7f7b`；结论：需修订，不通过；阶段 B 继续未授权）
- **基准分支**：`main`（执行时以远端最新 `main` HEAD 为准，并在回执中记录完整 40 位 SHA；不得从过期基线盲目开分支）
- **专用交付分支**：`delivery/TASK-0001-R4`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，不覆盖 R1/R2/R3）
- **R3 修订底稿来源**：`delivery/TASK-0001-R3 @ 31a690b1e4de6f5b9ea42b9b90e4d24a034f7f7b` 或已归档的 `DELIVERY/ARCHIVE/TASK-0001/R3/`（以仓库最新实际路径为准）

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R3` 独立审计回执，R3 已通过或基本满足 JSON 示例一致性、空事件采用 `Success + Unknown`、49 种状态组合列全、依赖图无环以及守住阶段 A 边界等要求；但仍存在 **4 项定点缺陷（`R3-AUDIT-01` 至 `R3-AUDIT-04`）**，导致聚合规则、在位未知分类、物理/虚拟派生判定及规范化上下文分支尚未达到可直接编码的确定性标准。

本轮 R4 **仅处理以下 4 项审计问题（`R4-01` 至 `R4-04`）及静态校验输出留痕**，**不重写已通过章节，不扩大范围，不创建代码或工程文件，不启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`docs/tasks/TASK-0001_阶段A_R4_返修任务书.md`（若尚未合入 `main`，由项目负责人先放入 `docs/tasks/` 或随本轮交付核验可见性）
2. R3 独立审查报告：`REV-TASK-0001-R3`（如已归档则读取 `DELIVERY/ARCHIVE/TASK-0001/R3/REVIEW_REPORT.md`）
3. R3 原始交付底稿（三份 R3 文件）：
   - `TASK-0001_阶段A_R3_项目结构方案.md`
   - `TASK-0001_阶段A_R3_项目依赖图.mmd`
   - `TASK-0001_阶段A_R3_完成回执.md`
4. 协作红线参考（仅核对分支与门禁）：`AI_AGENT_GUIDE.md`、`docs/任务中心/当前任务.md`

---

## 3. 必须完成的四项定点返修内容

### R4-01｜补齐四层级 `CollectionStatus` 与 `DiagnosticFinding` 完整聚合规则（对应 `R3-AUDIT-01`，高）

**问题根因**：R3 第 2.3.2 节对全失败/受阻混合状态仅列出 `Failed > PermissionDenied > Unavailable`，遗漏了 `Unsupported + Skipped`、`Unsupported + Unavailable`、`PermissionDenied + Skipped`、`Failed + Unsupported` 等组合；`DiagnosticFinding` 聚合也未覆盖全部失败状态混合。

必须完成：
1. **完整的 `CollectionStatus` 7 态聚合决策表**：给出适用于任意非空子集（含 1 个或多个状态）的**完整确定性聚合函数**，明确覆盖以下全部 5 类输入：
   - 全部 `Success` → `Success`；
   - 全部为同一种非成功状态（`Failed` / `PermissionDenied` / `Unavailable` / `Unsupported` / `Skipped` / `Partial`）→ 对应状态；
   - **成功与任意非成功混合**，或**输入中包含 `Partial` 的嵌套聚合** → `Partial`；
   - **不同非成功/受阻状态混合**（零 `Success`、零 `Partial`）：必须覆盖全部 5 种非成功状态（`Failed`、`PermissionDenied`、`Unavailable`、`Unsupported`、`Skipped`）的**完整全序优先级**，显式列出 `Unsupported + Skipped`、`Unsupported + Unavailable`、`PermissionDenied + Skipped`、`Failed + Unsupported` 等典型组合的唯一输出；
   - 空子集（无采集项）边界处理（如 `Skipped` 或 `Unavailable`，不得返回 `Success`）。
2. **完整的 `DiagnosticFinding` 7 态聚合优先级与边界条件**：给出覆盖全部 7 种结论（`Abnormal`、`Warning`、`CollectionFailed`、`Unavailable`、`Unsupported`、`Unknown`、`Normal`）的全序优先级及边界规则，明确：
   - 严禁因某个子项为 `Normal` 就把整个设备或整次扫描判定为 `Normal`（仅当全部适用子项均为 `Normal` 且 `CollectionStatus == Success` 时，上级才可聚合为 `Normal`）；
   - 明确不同失败/受限/未知结论混合时的唯一输出。
3. **逐层差异说明**：明确 **L2（设备层）、L3（采集器/类别层）、L4（整次扫描层）** 是否共用完全一致的聚合函数；若某层存在特化规则（例如 L4 整次扫描如何汇总跨采集器结果），必须逐层单独列出。
4. **合成测试矩阵**：补充参数化聚合测试用例，保证上述全部混合场景与嵌套 `Partial` 场景均有唯一、可预测断言。

### R4-02｜拆分未知在位状态与确认非在位未分类（对应 `R3-AUDIT-02`，中）

**问题根因**：R3 将 `isPresent == null` 直接放入 `UnclassifiedNonPresent`，把“系统未提供可靠在位状态”与“已确认不在位但无法区分历史/隐藏”混为一桶。

必须完成：
1. **显式拆分状态桶**：将 `isPresent == null` 独立为 **`PresenceUnknown`**（或语义等价且无歧义的独立枚举值），与确认不在位时的 **`UnclassifiedNonPresent`**（`isPresent == false` 但无法区分隐藏/历史）严格分离。
2. **完整性统计与恒等式更新**：
   - 在 `CollectionCompleteness` 中单独新增 `presenceUnknownCount` 计数项；
   - 明确规定 `PresenceUnknown` **计入 `totalEnumeratedDevices`**，但**严禁计入 `presentDevicesTotal`**（也不混入 `hiddenOrHistoricalCount` 或 `unclassifiedNonPresentCount`）；
   - 同步更新 Schema 定义、分类决策树与 JSON 合成示例（确保示例计数恒等式 100% 自洽）。
3. **补充边界合成测试**：增加 `isPresent == null`、`isPresent == false`、`isHidden == null`、`isPresent == null && ProblemCode == 45` 等组合测试断言。

### R4-03｜补全物理/虚拟设备的确定性派生判定算法（对应 `R3-AUDIT-03`，中）

**问题根因**：R3 分类决策树依赖 `isVirtualOrSoftware`，但仅给出枚举器前缀示例，未定义如何从多个 Windows 原始属性确定性派生，也未定义字段冲突时的降级策略。

必须完成：
1. **确定性字段来源与判定优先级**：明确规定用于判定物理/虚拟设备的全部 Windows 可观测字段（如枚举器前缀 `PCI\`/`USB\`/`NVMe\`/`ROOT\`/`SWD\`/`UMB\`、`HardwareIds`、`CompatibleIds`、`ServiceName`、`ClassGuid`、`BusType`）及自上而下的确定性判定顺序。
2. **三态结果区分（取代模糊二态）**：明确区分三类结果：
   - **已确认物理设备**（`ConfirmedPhysical`）
   - **已确认软件/虚拟设备**（`ConfirmedVirtualOrSoftware`）
   - **无法判断来源**（`OriginUnknown` / 未分类）
3. **冲突与证据不足降级规则**：明确规定当不同字段证据相互冲突（例如总线前缀与 `HardwareIds`/`ServiceName` 结论相反）或关键字段缺失（缺失 `HardwareIds`、未知枚举器）时，**必须降级为 `OriginUnknown` / 未分类并附诊断警告，严禁猜测**；同时明确其在“全部当前设备”及完整性统计中的落位。
4. **补充合成测试**：增加冲突字段、未知枚举器、缺失 `HardwareIds` 及已知虚拟/物理设备样本的合成测试断言。

### R4-04｜补齐 7×7 `Must Normalize` 规范化上下文条件（对应 `R3-AUDIT-04`，中）

**问题根因**：R3 中 `Success + Unavailable` 等 `Must Normalize` 组合存在多个可能目标（如 `Unavailable + Unavailable` vs `Success + Unknown`），仅靠两个枚举值无法唯一确定目标状态。

必须完成：
1. **定义 `StatusNormalizer` 必读上下文输入**：明确列出规范化器必须读取的结构化上下文对象（例如 `reasonCode`、`sourceType`、`recordCount`、`isQueryEmpty`、`exceptionCategory`、`dataValidityStatus`）。
2. **唯一互斥的条件分支**：针对 7×7 表中**全部 9 种（或修订后全部）`Must Normalize` 组合**，逐一给出无歧义、互斥的条件分支，使任意合法上下文输入都能映射到**唯一确定**的目标 `(CollectionStatus, DiagnosticFinding)`（例如明确区分 `Success + Unavailable` 在 `reasonCode == DataMissing` 时映为 `Unavailable + Unavailable`，在 `reasonCode == NoMatchingEventsInQueryWindow` 时映为 `Success + Unknown`）。
3. **上下文缺失或冲突时的统一安全降级**：明确当上下文缺失、`reasonCode` 未识别或 `reasonCode` 与原始状态冲突时的统一安全降级策略（例如降级为 `Unknown` 或 `CollectionFailed` 并记录结构化警告，**绝不允许降级为 `Normal`**）。
4. **补充参数化测试**：在测试矩阵中增加上下文缺失、`reasonCode` 冲突、双目标分支验证及目标状态合法性复检测试。

---

## 4. 严格约束与禁止事项（红线）

- **仅限三份 R4 架构文档**：严禁创建或修改任何 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁启动阶段 B**：阶段 B 继续保持未授权状态。
- **严禁修改正式仓库基线文档**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md` 或历史归档。
- **严禁替负责人拍板**：不得擅自批准 `C-02`（Persistence 边界）或 `.sln` 文件位置，保留对比并维持待负责人决定状态。
- **Git 红线**：严禁直接推送 `main`、强推、重写历史、删除历史交付或自行合并 PR。

---

## 5. 交付文件、校验留痕与分支要求（Antigravity 执行）

### 5.1 必须交付的三份完整 R4 文件（不覆盖 R1/R2/R3）

在专用交付分支 `delivery/TASK-0001-R4` 中，将以下三份完整、自包含文件直接平面放入 **`DELIVERY/INBOX/待交付/`**：

1. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R4_项目结构方案.md`
2. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R4_项目依赖图.mmd`（如有节点/枚举更新须与方案 100% 同步）
3. `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R4_完成回执.md`

### 5.2 静态校验与可独立复验留痕要求（回应 `REV-TASK-0001-R3` 第五节）

1. **必须留存真实校验输出**：Antigravity 执行静态校验（合成 JSON 语法与跨引用/计数恒等式校验、49 组合完整表校验、7 态聚合规则完备性校验、Mermaid 节点一致性校验）后，**必须在 `TASK-0001_阶段A_R4_完成回执.md` 中完整附上实际执行的校验命令/关键断言摘要与原始 stdout 输出**，不得仅口头宣称“Python 校验通过”。
2. **未执行项如实标 `Not run`**：`dotnet build`、`dotnet test`、Windows 11 x64 实机采集测试、PowerShell 7/5.1 集成测试均须如实标为 `Not run`。
3. **确保 R4 任务书在仓库可核验**：开分支前检查 `docs/tasks/TASK-0001_阶段A_R4_返修任务书.md` 是否已由负责人合入 `main`；若尚未合入，提醒负责人先归位或按负责人明确指示处理，确保 ChatGPT 审查时可直接读取本任务书。

---

## 6. 停止条件与验收标准

- Antigravity 推送 `delivery/TASK-0001-R4` 并输出分支名、完整 Commit SHA、文件清单与完整静态校验回执后**立即停止**，不得自行触发 ChatGPT 审查或进入阶段 B。
- 仅当项目负责人明确触发 ChatGPT 审查且 **R4 审查通过**，随后由负责人单独批准 `C-02`、`.sln` 位置并安排完成 `docs/TECHNICAL_ARCHITECTURE.md` 同步后，才可另行发布阶段 B 正式编码任务书。

### 验收自检清单
- [ ] `R4-01`：`CollectionStatus` 7 态与 `DiagnosticFinding` 7 态聚合规则完备无盲区，L2/L3/L4 明确，含混合失败与嵌套 `Partial` 测试。
- [ ] `R4-02`：`PresenceUnknown` 与 `UnclassifiedNonPresent` 彻底拆分，完整性统计恒等式与 JSON 示例逐项自洽。
- [ ] `R4-03`：物理/虚拟三态派生算法与字段优先级确定，冲突与缺失证据安全降级，含合成测试。
- [ ] `R4-04`：`StatusNormalizer` 必读上下文与全部 `Must Normalize` 唯一条件分支完备，含缺失/冲突降级与参数化测试。
- [ ] 回执中包含真实可复验的静态校验输出、`main` 基线完整 SHA，且未执行项如实标 `Not run`。
- [ ] 零源码/工程文件混入、未改正式架构文档、未代批 `C-02` 与 `.sln` 位置、未推 `main`。
