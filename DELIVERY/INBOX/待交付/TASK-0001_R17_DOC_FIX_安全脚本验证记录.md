# TASK-0001-R17-DOC-FIX｜安全脚本验证记录（R3 修订版）

- **目标脚本**：`DELIVERY/INBOX/待交付/apply_r17_doc_fix_safe.ps1`
- **修订后 SHA-256**：`f47c96f4f496ed299655ddf7df0c8eadedae9909c0af3567f1deae922ea75eca`
- **对应审计项**：`REV-TASK-0001-R17-DOC-FIX-R2` → `SCRIPT-01`、`SCRIPT-02`、`SCRIPT-03`
- **验证环境**：Gemini Linux 沙盒（仅执行静态规则与代码结构校验；无 Windows 11 / PowerShell 运行时）

## 一、本轮 R3 定点修复核验（静态检查 — Pass）

| 序号 | 审计项与安全规则核验项 | 结果 | 核验依据 |
| :---: | :--- | :---: | :--- |
| 1 | **`SCRIPT-01`：严格锁定源提交** | **Pass** | 脚本硬锁定 `$LockedSourceDocFixCommit = "394430bb9310c6feafac75166bf30b1f20067e85"`，任何传入参数与该值不等时第 0 步立即 `throw` 终止，同时锁定目标分支与目标 R17 HEAD |
| 2 | **`SCRIPT-02`：修复 DryRun 分支与 HEAD 校验** | **Pass** | `-DryRun` 模式下强制比对当前分支与 HEAD；若不等于 `delivery/TASK-0001-R17 @ 2d780f3a6a57c4160ed51e6b963a5b09ee135cce` 立即报错停止，绝不在错误分支/HEAD 上继续模拟或输出成功 |
| 3 | **`SCRIPT-03`：回执追加区块完整性验证** | **Pass** | 若目标回执已含补正标记，提取从标记起至末尾的完整区块并与预期补正文本执行精确字符串比对（`-cne`）与 UTF-8 SHA-256 比对，不完整或不一致立即抛错拦截 |
| 4 | 切分支前字节级提取并强制比对预期 SHA-256 | **Pass** | `Export-GitBlobExact` 提取新版增强版任务书（预期 `6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1`）与补正追加块（预期 `f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510`），不匹配立即停止 |
| 5 | 工作区洁净检查、禁止无条件覆盖与强制覆盖解压 | **Pass** | `git status --porcelain` 非空即停；`Safe-CopyNewOrCompare` 写入前比对哈希；静态扫描确认无强制覆盖解压 |
| 6 | 失败即停且不自动回滚用户已有文件 | **Pass** | 全程 `$ErrorActionPreference = "Stop"`，静态扫描确认无 `git reset` / `git checkout --` |
| 7 | 语法结构与编码检查 | **Pass** | 大括号成对平衡，保存为 UTF-8 BOM + CRLF 兼容 PowerShell 5.1 与 PowerShell 7 |

## 二、Windows 实际运行项（Not run — 如实声明）

- **Windows 11 本地独立临时克隆副本实跑 `apply_r17_doc_fix_safe.ps1`（含 `-DryRun` 与正式运行）**：**Not run**（当前为 Linux 沙盒，且按审查要求本轮不提前执行补正脚本）。
- **`dotnet build` / `dotnet test` / PowerShell 7 & 5.1 真机采集测试**：**Not run**（阶段 A 纯文档范围，阶段 B 未授权）。
