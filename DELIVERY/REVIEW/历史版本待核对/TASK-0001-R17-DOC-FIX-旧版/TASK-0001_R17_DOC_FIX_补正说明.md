# TASK-0001-R17-DOC-FIX｜补正说明

- **项目**：WinDevice-Inspector
- **任务编号**：TASK-0001（阶段 A — R17-DOC-FIX）
- **编制方**：Gemini（独立完成文档与安全脚本补正包，零 Antigravity 额度消耗）
- **补正依据**：ChatGPT `REV-TASK-0001-R17` 独立审计回执（`AUDIT-R17-DOC-01`、`AUDIT-R17-DOC-02`）及 `TASK-0001-R17-DOC-FIX` 补正任务书
- **核心算法声明**：本轮**未修改、未重写**已通过静态审查的 `R17-01`（`oplus()` 全序与 49 格表）与 `R17-02`（`ChildFailureSummary` 四方交叉一致性）核心算法及 `TASK-0001_阶段A_R17_状态模型校验脚本.py`。

## 一、针对 `AUDIT-R17-DOC-01` 的补正措施

1. **严格区分并保留两版任务书**：
   - **原始标准版**：保留于 `docs/tasks/TASK-0001_阶段A_R17_返修任务书.md`（不覆盖、不伪装）。
   - **实现细则增强版**：正式单独归档于 `docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`，并在文首加入显式版本关系声明（注明派生自原始标准版、不替代原始任务书）。
2. **统一 `0..4` 五级有效性全序与 `ValidityFloorRank` 规则**：
   - 将增强版第 3 节约束 C 与第 5.4 节参考代码全部修正为与 `docs/TECHNICAL_ARCHITECTURE.md`、R17 架构方案及 R17 校验脚本一致的 **`0..4` 五级严格全序**：`Valid(0) < Unverified(1) < Stale(2) < Suspect(3) < OutOfRange(4)`；
   - 明确 `ValidityFloorRank`：`rank 0 -> 0`、`rank 1 -> 1`、`rank 2/3/4 -> 5 (Warning)`，绝不压缩为 `0..2`。
3. **三方一致性核对结果**：
   - `TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`、`TASK-0001_阶段A_R17_项目结构方案.md`、`docs/TECHNICAL_ARCHITECTURE.md` 与 `TASK-0001_阶段A_R17_状态模型校验脚本.py` 在五级有效性顺序、`ValidityFloorRank`、`NonSuccessRank`、49 格运算表、双秩下界及四方交叉校验约束上已 100% 对齐。

## 二、针对 `AUDIT-R17-DOC-02` 的补正措施

1. 在 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md` 末尾无损追加《五、R17 Git 追溯与文档补正记录》，完整保留原回执全部 9 项验证证据与原样 `stdout`。
2. 明确写入并区分两组 Git SHA：
   - **R17 原始技术交付提交**：HEAD `2d780f3a6a57c4160ed51e6b963a5b09ee135cce`、父提交 `987930053c1d70eba797eba9057289c6c3c052c6`、merge-base `987930053c1d70eba797eba9057289c6c3c052c6`；
   - **R17-DOC-FIX 补正提交**：由本地执行提交后真实取得并自动回填，绝不预先猜测或伪造。

## 三、针对 `apply_r17_doc_fix.ps1` 的安全重构

提供重构版 `apply_r17_doc_fix_safe.ps1`，完整修复原脚本三项风险：切分支前先用 `git show` 从 `cb22ac56db651922b6907dea9b4ad53b2a99668c` 提取至独立临时目录并校验 SHA-256；切换前核验工作区洁净；切换后严格断言分支名与 `HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce`；写入前先做存在性检查与哈希比对，禁用无保护的 `Expand-Archive -Force`；遇错即停且绝不自动回滚用户已有文件。
