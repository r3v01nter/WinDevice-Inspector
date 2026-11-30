# TASK-0001 阶段 A｜R8 架构方案定点返修任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R8（阶段 A 定点返修）
- **任务类型**：阶段 A 架构方案返修 + 任务中心追溯补齐（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R8 方案文件、补齐 R7 完整 SHA 与审查报告追溯记录，并推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展独立审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R7`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R7 @ 6a92bee5d05fbff4090e64f3785834aa93aaaee9`，基线 `324a75e7462eeb043b4db8152f4dc8612435ba89`；结论：不通过，需 R8 定点修订；阶段 B 继续未授权）
- **基准分支**：`main`（执行时基于远端最新 `main` HEAD 创建分支，并在回执中记录 `git rev-parse HEAD`、父提交与 `git merge-base HEAD origin/main` 的完整 40 位 SHA）
- **专用交付分支**：`delivery/TASK-0001-R8`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，**保留 R1–R7 历史交付，绝不覆盖**）
- **R7 修订底稿来源**：`delivery/TASK-0001-R7 @ 6a92bee5d05fbff4090e64f3785834aa93aaaee9`

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R7` 独立审查回执，R7 已通过 40 种准入域门禁、七级基础映射、R6 物理来源分类及 R6 SHA/报告追溯；唯一高优先级阻断项为 `Finalize` 对 `Partial` 的额外降级规则（`aggCs == Partial && maxRank <= 4 => Unknown`），导致 `Success + Normal` 与 `Failed + CollectionFailed`（及 `PermissionDenied` / `Unavailable` / `Unsupported`）混合时丢失原始失败语义。

本轮 R8 **仅处理以下 3 项定点任务（`R8-01` 至 `R8-03`）**，保留 R7 全部已通过章节，**不扩大范围，不创建源码/工程/脚本/测试项目，不修改正式技术架构和产品基线文档，不启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`TASK-0001_阶段A_R8_返修任务书.md`
2. R7 独立审查回执：`REV-TASK-0001-R7`
3. R7 原始交付底稿（来自 `delivery/TASK-0001-R7 @ 6a92bee5d05fbff4090e64f3785834aa93aaaee9`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_项目依赖图.mmd`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_完成回执.md`
   - `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`

---

## 3. 必须完成的三项定点返修内容

### R8-01｜修复合法混合输入下的诊断信息丢失，重新确定 `Partial` 聚合语义（对应 `R7-AUDIT-01` 要求 1–4，高）

**问题根因**：R7 第 2.3.2、2.3.3 节因 `Partial + {CollectionFailed, Unavailable, Unsupported}` 不在原 12 种 `Allowed` 矩阵中，在 `Finalize` 中增加了 `aggCs == Partial && maxRank <= 4 => Unknown` 的强行降级规则，导致 `Success + Normal` 与 `Failed + CollectionFailed` 混合后变为 `Partial + Unknown`，原始采集失败信息被静默丢弃。

必须完成：
1. **显式对比两种修复方案并选定其一**：
   - **方案 A（推荐）：扩展 7×7 合法矩阵，将 `(Partial, CollectionFailed)`、`(Partial, Unavailable)`、`(Partial, Unsupported)` 正式纳入 `Allowed`，彻底删除 `Finalize` 中 `maxRank <= 4 => Unknown` 的有损降级规则**（同时保持 `(Partial, Normal)` 严格为 `Forbidden`）。采用方案 A 时，须同步更新 7×7 全部 49 种组合表的分类统计（确保 `Allowed + Forbidden + Must Normalize == 49`）、更新合法三元组准入域总数，并核验 `StatusNormalizer` 规则无冲突。
   - **方案 B（备选）：维持原 12 种 `Allowed` 不变，将聚合输出拆分为独立的“健康诊断结论”与“采集失败/受限摘要”双维度**。
   - 必须在方案中完整写出方案 A 与方案 B 的利弊对比及最终选型理由，确保**采集失败/权限受限/不支持信息在 `Success` 与非成功子项混合时绝不被无条件降级为 `Unknown`**。
2. **明确聚合输出如何保留原始子项失败信息**：除主聚合状态不再丢失 `CollectionFailed`/`Unavailable`/`Unsupported` 外，明确规定当更高严重度（如 `Abnormal` / `Warning`）与 `CollectionFailed` 并存时，聚合结果仍通过结构化子项计数/失败摘要（如 `CollectionCompleteness` / `childFailureCounts` / `warnings`）完整保留原始子项失败信息，不得静默吞掉。

### R8-02｜补充语义无损性测试，并重新验证聚合数学性质（对应 `R7-AUDIT-01` 要求 5–7，高）

必须完成：
1. **补充四类关键混合组合测试用例与唯一断言**：
   - `Success + Normal + Valid` 混合 `Failed + CollectionFailed + Unverified` → 输出保留 `CollectionFailed`（绝不为 `Unknown` 或 `Normal`）；
   - `Success + Normal + Valid` 混合 `PermissionDenied + Unavailable + Unverified` → 输出保留 `Unavailable`（绝不为 `Unknown` 或 `Normal`）；
   - `Success + Normal + Valid` 混合 `Unavailable + Unavailable + Unverified` → 输出保留 `Unavailable`；
   - `Success + Normal + Valid` 混合 `Unsupported + Unsupported + Unverified` → 输出保留 `Unsupported`。
2. **重新验证四项数学性质（须在更新后的准入域与规则下完整复验）**：
   - **封闭性（Closure）**：任意合法子项集合聚合结果仍属于新准入域；
   - **交换律（Commutativity）**与**全排列不变性（Permutation Invariance）**；
   - **结合律（Associativity）**：扁平聚合与任意多层嵌套分组聚合严格恒等。
3. **新增独立的“语义无损性断言（Semantic Losslessness Assertions）”**：明确区分“合法性校验”与“无损性校验”——专门断言当输入集合不含 `Abnormal`/`Warning` 但包含 `CollectionFailed`（或 `Unavailable`/`Unsupported`）时，聚合输出的 `DiagnosticFinding` **必须精确等于输入中的最高非正常等级**，绝不能被 `Finalize` 降级为 `Unknown`。

### R8-03｜补齐 R7 完整 Commit SHA 与审查报告的任务中心追溯记录（对应 `R7-AUDIT-02`，低）

必须完成（全部提交在专用交付分支 `delivery/TASK-0001-R8` 上，**保留 R3–R7 全部历史记录，绝不覆盖旧轮次**）：
1. **归入 `REV-TASK-0001-R7` 审查报告**：将项目负责人提供的 `REV-TASK-0001-R7` 独立审查回执原文（一字不改）存入 `docs/reviews/TASK-0001_阶段A_R7_独立审查报告.md`。
2. **同步更新三份任务中心文件**：
   - `docs/任务中心/当前任务.md`：补全 R7 完整 40 位 Commit SHA `6a92bee5d05fbff4090e64f3785834aa93aaaee9`、`REV-TASK-0001-R7` 不通过结论，并更新当前轮次为 `R8`（指向 `docs/tasks/TASK-0001_阶段A_R8_返修任务书.md` 与 `delivery/TASK-0001-R8`）；
   - `docs/任务中心/任务索引.md`：补全 R7 完整 Commit SHA `6a92bee5d05fbff4090e64f3785834aa93aaaee9` 与 R8 追溯条目；
   - `docs/任务中心/审查索引.md`：新增 `REV-TASK-0001-R7` 记录，填写 R7 完整 Commit SHA `6a92bee5d05fbff4090e64f3785834aa93aaaee9`、结论“不通过”及路径 `docs/reviews/TASK-0001_阶段A_R7_独立审查报告.md`。
3. **归入 R8 任务书原件**：将本任务书放入 `docs/tasks/TASK-0001_阶段A_R8_返修任务书.md`（不得提前虚构 R8 自身 Commit SHA）。

---

## 4. 严格约束与禁止事项（红线）

- **仅限 R8 方案与追溯文件**：严禁创建 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁修改正式架构与产品基线文档**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md`。
- **严禁替负责人拍板**：不得决定 `C-02`（Persistence 边界）或 `.sln` 位置，不得启动阶段 B。
- **严禁覆盖历史轮次**：保留 R1–R7 全部历史交付与记录。
- **Git 红线**：严禁合并 R7 分支、严禁推送 `main`、强推、重写历史或自行合并 PR。

---

## 5. 交付文件与分支要求（Antigravity 执行）

在专用交付分支 **`delivery/TASK-0001-R8`** 中提交：

1. **三份完整 R8 交付文件**（平面放入 `DELIVERY/INBOX/待交付/`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_项目依赖图.mmd`（保持与方案 100% 一致）
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R8_完成回执.md`（记录 `git rev-parse HEAD`、父提交、`git merge-base HEAD origin/main`、静态自检真实 stdout 与 `Not run` 清单）
2. **任务中心追溯文件**（按 `R8-03`）：
   - `docs/tasks/TASK-0001_阶段A_R8_返修任务书.md`
   - `docs/reviews/TASK-0001_阶段A_R7_独立审查报告.md`
   - 更新后的 `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`（保留 R4–R7 任务书及 R6 审查报告完整存在）

推送 `delivery/TASK-0001-R8` 后立即停止，向项目负责人汇报分支名、完整 Commit SHA、文件清单与自检回执，等待负责人明确触发 ChatGPT 开展 R8 独立审查。

---

## 6. 验收自检清单

- [ ] `R8-01`：完成方案 A/B 对比并彻底消除 `Partial` 下 `CollectionFailed`/`Unavailable`/`Unsupported` 降级为 `Unknown` 的信息丢失，7×7 表与准入域计数 100% 自洽，且高严重度并存时仍保留子项失败摘要。
- [ ] `R8-02`：补齐四类 `Success` 混合失败/受限/不支持测试、重新验证封闭性/交换律/结合律/全排列不变性，并新增独立语义无损性断言。
- [ ] `R8-03`：三份任务中心文件均已补齐 R7 完整 SHA `6a92bee5d05fbff4090e64f3785834aa93aaaee9` 与 `REV-TASK-0001-R7` 不通过结论，`docs/reviews/TASK-0001_阶段A_R7_独立审查报告.md` 可访问，R3–R7 历史完整保留。
- [ ] 零源码/工程文件混入、未改正式技术架构文档、未代批 `C-02` 与 `.sln` 位置、未推 `main`、未启动阶段 B。
