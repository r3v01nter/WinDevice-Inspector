# TASK-0003-AUDIT-R4｜Git 历史隐私暴露风险说明与分支树清理状态

- **仓库**：`https://github.com/r3v01nter/WinDevice-Inspector`（当前仍为 Public）
- **涉及分支**：`delivery/TASK-0002-StageD-R1` 与 `delivery/TASK-0003-StageE-Expanded`

## 一、当前分支树状态 vs 旧提交历史（严格区分）
1. **当前分支树已清理**：
   - `delivery/TASK-0003-StageE-Expanded` 当前树已通过正常 `git rm` 移除 `stageE_delivery_docs/live_evidence/` 及 `stageD_delivery_docs/usb_acceptance_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt`。
   - `delivery/TASK-0002-StageD-R1` 当前树已通过正常 `git rm` 移除 `stageD_delivery_docs/usb_acceptance_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt`。
   - 上述原始报告均仅保留在用户本地，未修改任何原始字节；Stage D 原始报告本地 SHA-256 为 `877147c2e729f2c0a88fe1d409f1d858a1cfeed11b6636c15be66454ad4b2195`。
2. **旧提交历史仍可访问（Git 历史未被清除）**：
   - 原始报告曾进入以下历史提交：`a045d02b7b070f6d7e3e80ac65eb34bc48c3f528`、`4e341f92cd37e97eb36aa794ce8618da38187434`（Stage D-R1）、`5c4b3e15a6be8b8c2671ac83c479e0e347a89f29`、`27bc873f1902956f20731c9672d591636860c3a2`（Stage E）。
   - **重要声明**：正常提交 `git rm` 仅清除当前最新树中的文件，**不等于清除 Git 历史对象**。本轮严格遵守要求，未执行 `force push`、`rebase`、`filter-repo`，未修改 `main`，未更改仓库 Public/Private 状态。

## 二、后续彻底清除历史或更改可见性方案（由项目负责人另行决定）
- **方案 A（推荐、零破坏）**：在 GitHub Settings 将仓库设为 Private。
- **方案 B（改写历史）**：经负责人明确批准后使用 `git filter-repo` 删除历史敏感 blob 并协调全分支 force-push（会改变历史 SHA）。
- **方案 C（保持现状）**：接受旧提交历史已存在事实，保持当前及后续分支树零原始隐私报告。
