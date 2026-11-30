# TASK-0001 阶段 A｜R7 架构方案定点返修任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R7（阶段 A 定点返修）
- **任务类型**：阶段 A 架构方案返修 + 任务中心追溯补齐（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R7 方案文件、补齐 R6 SHA 与审查报告追溯记录，并推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展独立审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R6`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R6 @ 5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`，基线 `324a75e7462eeb043b4db8152f4dc8612435ba89`；结论：不通过，需 R7 定点修订；阶段 B 继续未授权）
- **基准分支**：`main`（执行时基于远端最新 `main` HEAD 创建分支，并在回执中记录 `git rev-parse HEAD`、父提交与 `git merge-base HEAD origin/main` 的完整 40 位 SHA）
- **专用交付分支**：`delivery/TASK-0001-R7`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，**保留 R1–R6 历史交付，绝不覆盖**）
- **R6 修订底稿来源**：`delivery/TASK-0001-R6 @ 5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R6` 独立审查回执，`R6-01`（物理来源分类防误判与 `BusReportedHardware`）及此前全部核心门禁均已通过；仅剩 **2 项定点问题（`R6-AUDIT-01` 与 `R6-AUDIT-02`）**。

本轮 R7 **仅处理以下 2 项问题（`R7-01` 与 `R7-02`）**，保留 R6 全部已通过章节，**不扩大范围，不创建源码/工程/脚本/测试项目，不修改正式技术架构和产品基线文档，不启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`TASK-0001_阶段A_R7_返修任务书.md`
2. R6 独立审查回执：`REV-TASK-0001-R6`
3. R6 原始交付底稿（来自 `delivery/TASK-0001-R6 @ 5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_项目依赖图.mmd`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_完成回执.md`
   - `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`

---

## 3. 必须完成的两项定点返修内容

### R7-01｜修复三元聚合诊断严重度信息丢失与结合律证明问题（对应 `R6-AUDIT-01`，高）

**问题根因**：R6 第 2.3.2 节虽定义了七级 `DiagnosticRank`，但实际 `EffectivePosRank` 仅使用 `{0, 1, 5, 6}`，把多个不同诊断状态压缩为同一 Rank（例如若输入出现 `Success + CollectionFailed + Valid`，会被压缩为 Rank 1 并最终输出 `Unknown`，丢失原始 `CollectionFailed` 语义）。

必须完成：
1. **明确聚合函数的前置合法性契约（Pre-Aggregation Contract）**：
   - 明确规定 `AggregateDiagnosticFinding`（及 `AggregateCollectionStatus`）**只接受已完成规范化且属于 7×7 表中 12 种 `Allowed` 合法组合的 `ChildStatusEntry`**；
   - 若直接传入 `Forbidden` 组合（如 `Success + CollectionFailed`、`Failed + Normal`）或未经 `StatusNormalizer` 处理的 `Must Normalize` 组合，聚合函数必须在入口处**严格抛出契约异常（`ArgumentException`）拒绝执行**，绝不允许非法三元组静默进入归约或降级失真。
2. **建立无损七级全序归约（Zero-Loss 7-Level Rank）**：
   - 废除将 7 级压缩为 `{0, 1, 5, 6}` 的做法，对全部 7 种 `DiagnosticFinding` 使用**严格 1-to-1 无损秩（Rank 0..6）**：
     - `6`：`Abnormal`
     - `5`：`Warning`（当子项 `DataValidityStatus ∈ {Suspect, OutOfRange, Stale}` 时，其有效性下限秩为 `5`）
     - `4`：`CollectionFailed`
     - `3`：`Unavailable`
     - `2`：`Unsupported`
     - `1`：`Unknown`（当子项 `DataValidityStatus == Unverified` 时，其有效性下限秩为 `1`）
     - `0`：`Normal`（仅当 `DiagnosticFinding == Normal && DataValidityStatus == Valid && CollectionStatus == Success` 时成立）
   - 定义单子项有效秩：`EffectiveRank(e) = max(BaseRank(e.DiagnosticFinding), ValidityFloorRank(e.DataValidityStatus))`，再将最终最大秩 `maxRank` **无损反查回对应枚举**，保证 `CollectionFailed`（4）、`Unavailable`（3）、`Unsupported`（2）在任何合法输入下均不会丢失或塌缩为 `Unknown`（1）。
3. **严格证明扁平聚合与分层聚合的一致性（交换律 + 结合律）**：
   - 明确分层聚合（L1 → L2 → L3 → L4）向上传递完整的三元状态 `(AggCollectionStatus, AggDiagnosticFinding, AggDataValidityStatus)`，其中 `AggDataValidityStatus` 同样按全序 `max` 归约（`OutOfRange / Suspect / Stale` > `Unverified` > `Valid`）；
   - 给出数学推导证明：在全序 `max` 下，对任意合法输入集合，`Agg(e1, e2, e3, e4)` 与任意嵌套分组 `Agg(Agg(e1, e2), Agg(e3, e4))` 及任意输入排列在 `CollectionStatus`、`DiagnosticFinding` 与 `DataValidityStatus` 三个维度上**严格恒等**，且中间层产物本身仍是 12 种 `Allowed` 合法组合之一（封闭性，不会触发下一层入口异常）。
4. **补充针对性组合测试**：在测试矩阵中新增：
   - `CollectionFailed`、`Unavailable`、`Unsupported` 分别与 `Normal`、`Unknown`、`Warning`、`Abnormal` 及非 `Valid` 混合的合法组合断言（证明不丢失级别）；
   - 非法组合（如 `Success + CollectionFailed + Valid`）直接调用聚合函数触发契约异常的拒绝测试；
   - 扁平聚合 vs 多层嵌套分组聚合的恒等性 + 全排列顺序无关性测试。

### R7-02｜补齐 R6 完整 Commit SHA 与审查报告的任务中心追溯记录（对应 `R6-AUDIT-02`，中）

**问题根因**：R6 的任务中心仅记录分支名，未写入完整 40 位 Commit SHA `5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`，且 `REV-TASK-0001-R6` 审查报告尚无仓库内可访问路径。

必须完成（全部在专用交付分支 `delivery/TASK-0001-R7` 上提交，**保留 R3–R6 全部历史记录，绝不覆盖旧轮次**）：
1. **建立 `REV-TASK-0001-R6` 仓库可访问路径**：将项目负责人提供的 `REV-TASK-0001-R6` 独立审查回执原文（一字不改）保存至 `docs/reviews/TASK-0001_阶段A_R6_独立审查报告.md`（同时注明 R6 原始交付尚未归档、保留在历史分支）。
2. **同步更新三份任务中心文件**：
   - `docs/任务中心/当前任务.md`：记录 R6 分支 `delivery/TASK-0001-R6`、完整 40 位 Commit SHA `5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed` 与 `REV-TASK-0001-R6` 不通过结论，并更新当前处理轮次为 `R7`（指向 `docs/tasks/TASK-0001_阶段A_R7_返修任务书.md` 与 `delivery/TASK-0001-R7`）；
   - `docs/任务中心/任务索引.md`：补全 R6 完整 Commit SHA `5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed` 及 R7 追溯条目；
   - `docs/任务中心/审查索引.md`：补全 `REV-TASK-0001-R6` 对应的 R6 完整 Commit SHA `5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed`、不通过结论及可访问链接 `docs/reviews/TASK-0001_阶段A_R6_独立审查报告.md`。
3. **归入 R7 任务书原件**：将本任务书放入 `docs/tasks/TASK-0001_阶段A_R7_返修任务书.md`（不得在提交前虚构 R7 自身尚未产生的 Commit SHA）。

---

## 4. 严格约束与禁止事项（红线）

- **仅限 R7 方案与追溯文件**：严禁创建 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁修改正式架构与产品基线文档**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md`。
- **严禁替负责人拍板**：不得决定 `C-02`（Persistence 边界）或 `.sln` 位置，不得启动阶段 B。
- **严禁覆盖历史轮次**：保留 R1–R6 全部历史交付与记录。
- **Git 红线**：严禁合并 R6 分支、严禁推送 `main`、强推、重写历史或自行合并 PR。

---

## 5. 交付文件与分支要求（Antigravity 执行）

在专用交付分支 **`delivery/TASK-0001-R7`** 中提交：

1. **三份完整 R7 交付文件**（平面放入 `DELIVERY/INBOX/待交付/`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_项目依赖图.mmd`（保持与方案 100% 一致）
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R7_完成回执.md`（记录 `git rev-parse HEAD`、父提交、`git merge-base HEAD origin/main`、静态自检真实 stdout 与 `Not run` 清单）
2. **任务中心追溯文件**（按 `R7-02`）：
   - `docs/tasks/TASK-0001_阶段A_R7_返修任务书.md`
   - `docs/reviews/TASK-0001_阶段A_R6_独立审查报告.md`
   - 更新后的 `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`（保留 R4/R5/R6 任务书原件完整存在）

推送 `delivery/TASK-0001-R7` 后立即停止，向项目负责人汇报分支名、完整 Commit SHA、文件清单与自检回执，等待负责人明确触发 ChatGPT 开展 R7 独立审查。

---

## 6. 验收自检清单

- [ ] `R7-01`：聚合入口严格拒绝非法/未规范化组合，七级 `DiagnosticRank` 无损归约（保留 `CollectionFailed`/`Unavailable`/`Unsupported`），严格证明扁平 vs 分层一致与中间层封闭性，含对应组合与拒绝测试。
- [ ] `R7-02`：三份任务中心文件均已补齐 R6 完整 Commit SHA `5a76d687fbd08f2ef5b71e7f803fe49d790bb9ed` 与 `REV-TASK-0001-R6` 不通过结论，`docs/reviews/TASK-0001_阶段A_R6_独立审查报告.md` 可访问，R3–R6 历史完整保留。
- [ ] 零源码/工程文件混入、未改正式技术架构文档、未代批 `C-02` 与 `.sln` 位置、未推 `main`、未启动阶段 B。
