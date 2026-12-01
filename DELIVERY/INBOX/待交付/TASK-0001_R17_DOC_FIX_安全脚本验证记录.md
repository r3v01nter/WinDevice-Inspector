# TASK-0001-R17-DOC-FIX｜安全脚本验证记录（R2 修订版）

- **目标脚本**：`DELIVERY/INBOX/待交付/apply_r17_doc_fix_safe.ps1`
- **修订后 SHA-256**：`884330746558c7bbaa6a9d8f90b2b64524c984af617e6e09f21af5fe762d6783`
- **对应审计项**：`REV-TASK-0001-R17-DOC-FIX` → `FIX-01`
- **验证环境**：Gemini Linux 沙盒（仅执行静态规则与代码结构校验；无 Windows 11 / PowerShell 运行时）

## 一、本轮 FIX-01 定点修复核验（静态检查 — Pass）

| 序号 | 审计要求与安全规则核验项 | 结果 | 核验依据 |
| :---: | :--- | :---: | :--- |
| 1 | 仅使用本轮 DOC-FIX 新交付的增强版任务书与回执补正追加块 | **Pass** | 默认 `$SourceDocFixCommit = "394430bb9310c6feafac75166bf30b1f20067e85"`，提取路径改为 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md` 与 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执_补正追加块.md` |
| 2 | 彻底切断旧提交 `cb22ac56...` 作为正式补正来源 | **Pass** | 脚本不再引用 `cb22ac56...` 作为源提交，且第 0 步显式拦截任何以 `cb22ac56` 开头的源提交参数 |
| 3 | 对每个提取文件执行 SHA-256 与明确预期值的实际比较 | **Pass** | 使用 `Export-GitBlobExact` 字节级提取后，逐一比对 `$actualSha -ne $expectedSha`（增强版预期 `6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1`；追加块预期 `f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510`），不匹配立即抛错终止 |
| 4 | 切分支前核验工作区洁净 | **Pass** | 执行 `git status --porcelain`，非空立即终止 |
| 5 | 切换后严格断言分支名与 `HEAD == 2d780f3a6a57c4160ed51e6b963a5b09ee135cce` | **Pass** | 显式校验 `$actualBranch` 与 `$actualHead`，不等即停 |
| 6 | 禁止无条件覆盖与强制覆盖解压 | **Pass** | `Safe-CopyNewOrCompare` 写入前比对目标存在性与哈希；静态扫描确认无任何 `Expand-Archive -Force` |
| 7 | 失败即停且不自动回滚用户已有文件 | **Pass** | 全程 `$ErrorActionPreference = "Stop"`，静态扫描确认无 `git reset` / `git checkout --` |
| 8 | 语法结构与编码检查 | **Pass** | 大括号成对平衡、无语法截断，保存为 UTF-8 BOM + CRLF 以兼容 PowerShell 5.1 与 PowerShell 7 |

## 二、Windows 实际运行项（Not run — 如实声明）

- **Windows 11 本地独立临时克隆副本实跑 `apply_r17_doc_fix_safe.ps1`（含 `-DryRun` 与正式运行）**：**Not run**（当前为 Linux 沙盒，且按审查要求本轮不提前执行补正脚本）。
- **`dotnet build` / `dotnet test` / PowerShell 7 & 5.1 真机采集测试**：**Not run**（阶段 A 纯文档范围，阶段 B 未授权）。
