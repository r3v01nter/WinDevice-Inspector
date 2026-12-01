# TASK-0001-R17-DOC-FIX｜安全脚本验证记录（R4 修订版）

- **目标脚本**：`DELIVERY/INBOX/待交付/apply_r17_doc_fix_safe.ps1`
- **修订后 SHA-256**：`8ee7a3213746b3fdf163379ede6dbaafcb25af4785a5a916f56fd0a945345486`
- **对应审计项**：`REV-TASK-0001-R17-DOC-FIX-R3` → `SCRIPT-03`（单项定点修复）
- **正式补正区块预期 UTF-8 SHA-256**（起点 `## 五、R17 Git 追溯与文档补正记录`）：`208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`
- **验证环境**：Gemini Linux 沙盒（静态规则检查 + 基于真实 R1 补正追加块文件的 4 类场景逻辑仿真验证；无 Windows 11 / PowerShell 运行时）

## 一、SCRIPT-03 四类场景验证结果（沙盒逻辑仿真 — Pass）

| 场景类别 | 输入构造（基于真实 R1 追加块文件） | 预期行为 | 实测结果 | 原有 9 项证据与 stdout |
| :---: | :--- | :--- | :---: | :---: |
| **1. 首次追加** | 不含补正标记的原始完成回执 + 真实 R1 补正追加文件 | 仅提取并追加起点为 `## 五、R17 Git 追溯与文档补正记录` 的正式区块，不带说明头与分隔线 | **Pass**（区块 SHA-256 精确等于 `208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`） | 完整保留 |
| **2. 完整重复执行** | 对“首次追加”后的完成回执再次执行 | 提取目标回执正式区块并与预期正式区块比对，文本与 UTF-8 SHA-256 双重一致后安全跳过 | **Pass**（`SKIP_EXACT_MATCH`，文件零改动） | 完整保留 |
| **3. 截断拦截** | 截断已追加补正区块末尾 30 字符 | 检测到文本与 SHA-256 不一致，立即抛错拦截，不静默跳过也不覆盖 | **Pass**（`BLOCKED_MISMATCH`） | 完整保留 |
| **4. 篡改拦截** | 篡改已追加补正区块内 Commit SHA 末位字符（`e`→`f`） | 检测到文本与 SHA-256 不一致，立即抛错拦截，不静默跳过也不覆盖 | **Pass**（`BLOCKED_MISMATCH`） | 完整保留 |

## 二、既有安全规则静态复核（Pass）

- **`SCRIPT-01`**：硬锁定 `$LockedSourceDocFixCommit = "394430bb9310c6feafac75166bf30b1f20067e85"`，拒绝任意其他源提交。
- **`SCRIPT-02`**：`-DryRun` 与正式执行均强制断言 `delivery/TASK-0001-R17 @ 2d780f3a6a57c4160ed51e6b963a5b09ee135cce`，错误分支/HEAD 立即报错停止。
- **其余安全边界**：工作区洁净检查、字节级提取并强制比对内置文件 SHA-256、禁止无条件覆盖、无强制覆盖解压、失败即停且无 `git reset`/`git checkout --` 自动回滚、UTF-8 BOM + CRLF 编码、大括号平衡。

## 三、Windows 实际运行项（Not run — 如实声明）

- **Windows 11 本地独立临时克隆副本实跑 `apply_r17_doc_fix_safe.ps1`（含 `-DryRun` 与正式运行）**：**Not run**（当前为 Linux 沙盒，且按审查要求本轮禁止提前执行安全补正脚本）。
- **`dotnet build` / `dotnet test` / PowerShell 7 & 5.1 真机采集测试**：**Not run**（阶段 A 未放行，阶段 B 未授权）。
