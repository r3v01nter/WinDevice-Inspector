# TASK-0001-R17-DOC-FIX｜安全脚本验证记录

- **目标脚本**：`apply_r17_doc_fix_safe.ps1`（针对原 `apply_r17_doc_fix.ps1` 三项风险的安全重构版）
- **验证环境**：Gemini Linux 沙盒（静态规则与代码校验；无 Windows 11 / PowerShell 运行时）

## 一、已完成验证项（Gemini 沙盒静态与逻辑校验 — Pass）

| 序号 | 安全规则核验项（对应任务书第五节） | 结果 | 核验依据 |
| :---: | :--- | :---: | :--- |
| 1 | 切分支前使用 `git show` 从 `cb22ac56db651922b6907dea9b4ad53b2a99668c` 提取至独立临时目录 | **Pass** | 脚本先执行 `git cat-file -e` + `git show` 提取至 `%TEMP%\wdi_r17_fix_*` |
| 2 | 临时目录文件存在性与 SHA-256 校验 | **Pass** | 逐一执行 `Test-Path` 与 `Get-FileHash -Algorithm SHA256` |
| 3 | 切换分支前核验工作区洁净 | **Pass** | 执行 `git status --porcelain`，非空立即抛错终止 |
| 4 | 切换后严格断言分支名与 `HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce` | **Pass** | 显式校验 `$actualBranch` 与 `$actualHead`，不等即停 |
| 5 | 写入前先检查存在性并比对哈希，禁止无条件覆盖 | **Pass** | `Safe-CopyNewOrCompare` 仅在目标不存在时写入，存在且内容不同立即拦截 |
| 6 | 禁用无保护的 `Expand-Archive -Force` | **Pass** | 静态扫描确认无任何带 `-Force` 的 `Expand-Archive` 调用 |
| 7 | 失败即停且不自动回滚用户已有文件 | **Pass** | 全程 `$ErrorActionPreference = "Stop"`，无 `git reset`/`git checkout --` |
| 8 | 增强版任务书第 5.4 节 `0..4` 有效性全序与 `ValidityFloorRank(2|3|4)==5` | **Pass** | Python 沙盒实测 49 格表、343 组三元组、Skipped 伪造反例拒绝及 `2/3/4 -> 5` 全部通过（Exit Code 0） |

## 二、未执行项（Not run — 如实声明，严禁伪造）

- **Windows 本地独立临时克隆副本执行 `apply_r17_doc_fix_safe.ps1`**：**Not run**（当前为非 Windows 沙盒，未访问本地 Git 工作区；如后续需实际运行该脚本，须在受控临时克隆副本中先以 `-DryRun` 实测）。
- **`dotnet build` / `dotnet test` / Windows 11 实机采集 / PowerShell 7 & 5.1 集成测试**：**Not run**（阶段 A 纯文档范围）。
