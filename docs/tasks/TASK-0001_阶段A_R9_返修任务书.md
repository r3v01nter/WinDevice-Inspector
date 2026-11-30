# TASK-0001 阶段 A｜R9 架构方案定点返修任务书（最终收口轮）

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R9（阶段 A 最终定点返修）
- **任务类型**：阶段 A 架构方案返修 + 任务中心追溯同步（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R9 方案文件、同步 R8 SHA 与审查报告追溯记录，并推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展最终阶段 A 审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R8`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R8 @ 9d5c164b01435c0c91601ba12b60faab3d4f6e62`，基线 `324a75e7462eeb043b4db8152f4dc8612435ba89`；结论：不通过，要求 R9 定点修订；阶段 B 仍未授权）
- **基准分支**：`main`（执行时基于远端最新 `main` HEAD 创建分支，并在回执中记录 `git rev-parse HEAD`、父提交与 `git merge-base HEAD origin/main` 的完整 40 位 SHA）
- **专用交付分支**：`delivery/TASK-0001-R9`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，**保留 R1–R8 历史交付，绝不覆盖**）
- **R8 修订底稿来源**：`delivery/TASK-0001-R8 @ 9d5c164b01435c0c91601ba12b60faab3d4f6e62`

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R8` 独立审查回执，R8 已通过 15/25/9 矩阵扩展、55 种准入三元组、删除有损降级、`ChildFailureSummary` 保留方向及全部阶段 A 边界约束；仅余 **2 项数学/算法定义待补齐（`R8-AUDIT-01` 与 `R8-AUDIT-02`）**。

本轮 R9 **仅处理以下 2 项定点问题（`R9-01` 与 `R9-02`）及必要的 R8/R9 追溯同步**，保留 R8 全部已通过章节，**严禁扩大任务范围，严禁创建代码或工程文件，严禁修改正式技术架构文档，严禁启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`TASK-0001_阶段A_R9_返修任务书.md`
2. R8 独立审查回执：`REV-TASK-0001-R8`
3. R8 原始交付底稿（来自 `delivery/TASK-0001-R8 @ 9d5c164b01435c0c91601ba12b60faab3d4f6e62`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_项目依赖图.mmd`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_完成回执.md`
   - `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`

---

## 3. 必须完成的两项定点返修内容

### R9-01｜补齐 `CollectionStatus` 七态聚合运算符 `⊕` 的完整定义、7×7 运算表与代数证明（对应 `R8-AUDIT-01`，高）

**问题根因**：R8 第 2.3.3、2.3.4 节仅写出符号 `aggCs = ⊕(children.CollectionStatus)` 与 `CS_PRIO`，未给出 `⊕` 的完整运算定义与 7×7 两两组合表，导致 `Success + Partial`、`Partial + Failed`、`PermissionDenied + Unavailable`、`Skipped` 混合以及空集合/嵌套边界无法独立复现。

必须完成：
1. **明确 `⊕` 的完整确定性算法与全序优先级**：
   - 显式规定 5 种非成功/非部分状态的全序优先级：`Failed (5) > PermissionDenied (4) > Unavailable (3) > Unsupported (2) > Skipped (1)`；
   - 给出二元运算符 `a ⊕ b` 的全部 4 条封闭规则：
     - 幂等性：`x ⊕ x = x`；
     - 顶元吸收：若 `a == Partial || b == Partial`，结果为 `Partial`；
     - 成功与非成功混合：若 `(a == Success && b != Success)` 或 `(b == Success && a != Success)`，结果为 `Partial`；
     - 非成功两两混合：若 `a, b ∈ {Failed, PermissionDenied, Unavailable, Unsupported, Skipped}` 且 `a != b`，取上述全序优先级较高者。
2. **打印完整的 7×7 两两组合表（49 格全填，无省略）**：明确列出 `Success`、`Partial`、`Failed`、`PermissionDenied`、`Unavailable`、`Unsupported`、`Skipped` 两两运算的唯一结果，直接可查 `Success ⊕ Partial`、`Partial ⊕ Failed`、`PermissionDenied ⊕ Unavailable`、`Skipped ⊕ 任意状态` 等全部组合。
3. **明确 4 类边界语义**：
   - **空集合（`children.Count == 0`）**：`isExplicitlySkipped == true` 返回 `Skipped`；`isExplicitlySkipped == false` 抛出契约异常 `ArgumentException`（与 R5-04 严格一致）；
   - **单元素（`children.Count == 1`）**：原样返回唯一子项的 `CollectionStatus`；
   - **多元素（`children.Count >= 2`）**：对子项依次左折叠 `Aggregate((a, b) => a ⊕ b)`；
   - **嵌套聚合**：多层嵌套直接以子聚合结果的 `CollectionStatus` 参与上层 `⊕` 运算。
4. **可独立复现的数学证明**：分情况（含 `Partial` / 含 `Success` 与非 `Success` 混合 / 全 `Success` / 全属 5 态非成功全序集）严格证明 `⊕` 构成有顶元 `Partial` 的交换、结合、幂等半格（Join-Semilattice），满足**封闭性、交换律与结合律**（全部 $7^3 = 343$ 组三元组合无反例），并确认与现有 55 种合法三元组准入域及 15/25/9 矩阵零冲突。

### R9-02｜补齐 `ChildFailureSummary` 叶子初始化、递归合并、去重边界与多层嵌套无损性验证（对应 `R8-AUDIT-02`，高）

**问题根因**：R8 未完整定义从叶子节点到父节点的统一归约算法，未明确叶子初始化、`Partial` 子项计数依据、`NestedFailureSummary == null` 处理、防重复计数边界以及 `HasMaskedFailureUnderHigherSeverity` 的跨层传播规则。

必须完成：
1. **叶子节点初始化规则（L1 原子节点）**：
   - 明确叶子节点满足 `NestedFailureSummary == null`，其摘要严格按自身 `CollectionStatus` 初始化为单叶计数向量（`FailedCount`、`PermissionDeniedCount`、`UnavailableCount`、`UnsupportedCount`、`SkippedCount`、`SuccessCount` 中对应项为 `1`，其余为 `0`，`TotalLeafCount = 1`）。
2. **`Partial` 子项与 `NestedFailureSummary` 的严格契约（杜绝模糊与重复计数）**：
   - 明确 `Partial` 只能来源于聚合复合节点，**必须携带非空的 `NestedFailureSummary`**；若出现 `CollectionStatus == Partial && NestedFailureSummary == null` 的非法输入，聚合入口必须严格抛出 `ArgumentException` 拒绝（若未来允许外部不透明 `Partial` 叶子，须明确单列 `OpaquePartialLeafCount` 字段并禁止与子摘要混算——**二选一写死，推荐严格拒绝规则**）；
   - **防重复计数铁律**：父节点合并直接子项 `c` 时，若 `c.NestedFailureSummary != null`，**仅累加 `c.NestedFailureSummary` 中的叶子计数向量，严禁再把 `c` 自身的 `CollectionStatus` 计为 1 次**；若 `c.NestedFailureSummary == null`，则先按叶子规则初始化再累加。
3. **`HasMaskedFailureUnderHigherSeverity` 的确定性无损计算规则**：
   - 明确该布尔值**不依赖易失真的跨层简单 `OR` 传播**，而是在每一层归约完成后，由本层最终聚合得到的 `aggFinding` 与累加后的 `ChildFailureSummary` 计数向量**纯函数确定性重算**：
     - 令 `maxFailureRankInSummary` 为摘要中非零失败/受限计数对应的最高秩（`FailedCount > 0 => 4`、`PermissionDeniedCount > 0 || UnavailableCount > 0 => 3`、`UnsupportedCount > 0 => 2`，否则 `0`）；
     - 当且仅当 `maxFailureRankInSummary > 0 && EffectiveRank(aggFinding) > maxFailureRankInSummary` 时，`HasMaskedFailureUnderHigherSeverity = true`，否则为 `false`（例如 `Abnormal`[6] 或 `Warning`[5] 压过 `FailedCount > 0`[4] 时为 `true`；若 `aggFinding == CollectionFailed`[4]，未发生掩盖，为 `false`）。
   - **证明扁平与多层嵌套严格恒等**：因计数向量满足整数加法交换律/结合律，`aggFinding` 满足全序 `max` 交换律/结合律，故纯函数派生的 `HasMaskedFailureUnderHigherSeverity` 及全部摘要字段在任意 3 层、4 层嵌套与扁平聚合下**数学上严格相等**，且对任意子项排列完全不变。
4. **补充三层与四层嵌套混合测试**：在测试矩阵中新增至少 1 组三层嵌套与 1 组四层嵌套的混合场景（含 `Abnormal`/`Warning` 掩盖深层 `Failed`/`PermissionDenied`/`Unsupported` 以及无掩盖对照场景），断言全部摘要字段、计数总和、`HasMaskedFailureUnderHigherSeverity` 在扁平聚合、多层嵌套聚合及子项全排列下 100% 一致，并补充 `Partial` 缺少 `NestedFailureSummary` 的拒绝测试。

---

## 4. 顺带维护的任务中心追溯同步（保持不断链）

在 `delivery/TASK-0001-R9` 分支内顺带补齐 R8/R9 追溯记录（不扩大架构范围，保留 R3–R8 全部历史）：
1. 将 `REV-TASK-0001-R8` 独立审查回执原文存入 `docs/reviews/TASK-0001_阶段A_R8_独立审查报告.md`；
2. 将本任务书存入 `docs/tasks/TASK-0001_阶段A_R9_返修任务书.md`；
3. 在 `docs/任务中心/当前任务.md`、`任务索引.md`、`审查索引.md` 中补齐 R8 完整 40 位 Commit SHA **`9d5c164b01435c0c91601ba12b60faab3d4f6e62`**、`REV-TASK-0001-R8` 不通过结论及报告路径，并登记当前轮次 `R9`（分支 `delivery/TASK-0001-R9`，不提前虚构 R9 SHA）。

---

## 5. 严格约束与禁止事项（红线）

- **仅限 R9 方案与追溯文档**：严禁创建 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁修改正式架构与产品基线文档**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md`。
- **严禁替负责人拍板**：不得决定 `C-02`（Persistence 边界）或 `.sln` 位置，不得启动阶段 B。
- **严禁覆盖历史轮次**：保留 R1–R8 全部历史交付与记录。
- **Git 红线**：严禁合并 R8 分支、严禁推送 `main`、强推、重写历史或自行合并 PR。

---

## 6. 交付文件与停止条件（Antigravity 执行）

在专用交付分支 **`delivery/TASK-0001-R9`** 中提交：

1. **三份完整 R9 交付文件**（平面放入 `DELIVERY/INBOX/待交付/`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R9_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R9_项目依赖图.mmd`（保持与方案 100% 一致）
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R9_完成回执.md`（记录 `git rev-parse HEAD`、父提交、`git merge-base HEAD origin/main`、静态自检断言与真实 stdout，注明属执行方自检，未执行项如实标 `Not run`）
2. **追溯文件**：`docs/tasks/TASK-0001_阶段A_R9_返修任务书.md`、`docs/reviews/TASK-0001_阶段A_R8_独立审查报告.md` 及同步后的三份任务中心文件。

推送 `delivery/TASK-0001-R9` 后立即停止并汇报分支名、完整 SHA 与清单，等待项目负责人明确触发 ChatGPT 开展最终阶段 A 审查。

---

## 7. 验收自检清单

- [ ] `R9-01`：给出 `CollectionStatus` 运算符 `⊕` 完整算法、49 格完整 7×7 运算表、空/单/多/嵌套边界语义、交换律/结合律/封闭性证明，且与 55 准入域及 15/25/9 矩阵零冲突。
- [ ] `R9-02`：给出 `ChildFailureSummary` 叶子初始化、防重复计数父节点合并、`Partial` 缺嵌套摘要处理、`HasMaskedFailureUnderHigherSeverity` 纯函数无损计算规则，以及 3 层/4 层嵌套与扁平一致性及全排列测试。
- [ ] 任务中心已补齐 R8 完整 SHA `9d5c164b01435c0c91601ba12b60faab3d4f6e62` 与 `REV-TASK-0001-R8` 报告路径，保留 R3–R8 历史。
- [ ] 零源码/工程文件混入、未改正式架构文档、未代批 `C-02` 与 `.sln` 位置、未推 `main`、未启动阶段 B。
