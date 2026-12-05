# TASK-0003-AUDIT-R2｜Git 历史隐私暴露风险说明与可选处理方案

- **仓库**：`https://github.com/r3v01nter/WinDevice-Inspector`（当前为 Public）
- **分支**：`delivery/TASK-0003-StageE-Expanded`（及历史 `delivery/TASK-0002-StageD-R1`）

## 一、历史暴露事实（如实披露）
在执行本轮 `TASK-0003-AUDIT-R2` 清理前，未经脱敏的真实机报告曾进入以下公开 Git 提交历史：
1. `delivery/TASK-0003-StageE-Expanded`：
   - `5c4b3e15a6be8b8c2671ac83c479e0e347a89f29`（首次入库 `stageE_delivery_docs/live_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_232215_606_57dfe1de.txt` 与 `WDI_FullScan_...txt`）
   - `27bc873f1902956f20731c9672d591636860c3a2`（继承上述两份文件，并新增初版脱敏副本）
2. `delivery/TASK-0002-StageD-R1`：
   - `a045d02b7b070f6d7e3e80ac65eb34bc48c3f528` 及 `4e341f92cd37e97eb36aa794ce8618da38187434`（含 `stageD_delivery_docs/usb_acceptance_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt`）

**重要声明**：本轮通过常规新提交（`git rm`）将未脱敏报告从当前分支工作树中移除，**仅保证当前及后续最新树不再包含原始隐私信息，绝不等于已清除 Git 历史对象中的旧版本数据**。严格遵守任务书第 2.4 条，本轮未执行任何 `force push`、`rebase`、`filter-repo` 或仓库可见性修改。

## 二、后续可选处理方案（待项目负责人明确批准后再执行）
| 方案 | 操作方式 | 优点 | 影响与风险 |
| :--- | :--- | :--- | :--- |
| **方案 A（最推荐、零历史破坏）** | 在 GitHub 仓库 Settings 中将仓库临时或长期设为 **Private** | 立即阻断外部公开访问所有历史提交，无需改写任何 SHA，不破坏审计基线 | 外部公开链接需授权查看 |
| **方案 B（彻底清除公开历史）** | 本地使用 `git filter-repo --invert-paths` 删除历史敏感文件并 `git push --force` 全部受影响分支，同时联系 GitHub 清理缓存 | 公开历史中不再保留原始文件 blob | **会改写所有历史 Commit SHA**，使 Stage D-R1 / Stage E 审计回执中的旧 SHA 失效；协作环境需重新 clone |
| **方案 C（接受现状仅保新树洁净）** | 保持仓库 Public 与历史不变，后续所有提交严格使用脱敏副本 | 不影响任何历史引用 | 旧 Commit 仍可通过历史 SHA 访问原始硬件与主机名信息 |
