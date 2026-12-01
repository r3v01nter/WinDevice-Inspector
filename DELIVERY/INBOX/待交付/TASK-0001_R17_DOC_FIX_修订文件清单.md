# TASK-0001-R17-DOC-FIX｜修订文件清单与落位标注（R5 修订版）

- **任务编号**：TASK-0001（阶段 A — R17-DOC-FIX R5 单项定点修复）
- **提交分支**：`delivery/TASK-0001-R17-DOC-FIX`（基于 R4 HEAD `e88e3ade6715066733d6160134daa0c017ce4398` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`

## 一、本轮 R5 定点修订文件表（共 4 份，更新 `DELIVERY/INBOX/待交付/` 中对应文件）

| 序号 | 文件名（统一放入 `DELIVERY/INBOX/待交付/`） | 字节数 | SHA-256 | 变更说明 | 建议审后归位路径 |
| :---: | :--- | :---: | :--- | :--- | :--- |
| 1 | `apply_r17_doc_fix_safe.ps1` | 17890 | `09dcfdeed99215a9bddc42cb294facb73e4b2fe279b1f64d2f108d0c1df94b73` | 修复 `SCRIPT-04`：删除原始回执 `TrimEnd`，改用字节级无损前缀拼接并增加写入前/后原文前缀 SHA-256 一致性校验；保留全部已通过逻辑 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 2 | `TASK-0001_R17_DOC_FIX_安全脚本验证记录.md` | 2748 | `3bcfc744f427cbe3eb70b8707cf069eb134052832dbe27a5ac28a465c08e4a6c` | 补充 `SCRIPT-04` 三种末尾空白/换行场景的原文前缀字节级一致验证，区分沙盒仿真（`Pass`）与 Windows 实际运行（`Not run`） | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 3 | `TASK-0001_R17_DOC_FIX_完成回执.md` | 3430 | `ebfb5eac8f7ee5614adbfedaa7862c32651a8e6bff7a4a493e11a8f03778f57f` | 补齐 R4 真实 HEAD（`e88e3ade6715066733d6160134daa0c017ce4398`）与父提交（`75b2c804aa6fd56d022c3232f7168059dd4cac15`）并记录 R5 单项修复 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 4 | `TASK-0001_R17_DOC_FIX_修订文件清单.md` | 见提交哈希 | 见提交哈希 | 本清单：汇总 R5 修订 4 份文件与 R1 保持不变 3 份文件的完整落位与 SHA-256 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |

## 二、R1（`394430bb9310c6feafac75166bf30b1f20067e85`）已验证且保持不变的 3 份文件

| 序号 | 文件名（位于 `DELIVERY/INBOX/待交付/`） | 字节数 | SHA-256 | 建议审后归位路径 |
| :---: | :--- | :---: | :--- | :--- |
| 5 | `TASK-0001_R17_DOC_FIX_补正说明.md` | 3130 | `abb83457fd9b4d4a7408d9135423ebbaf6531f024d553ae2992e3725a24ae3b0` | 审后按轮次归档至 `DELIVERY/ARCHIVE/` |
| 6 | `TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md` | 18531 | `6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1` | 审后新增归位至 `docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`（绝不覆盖原始标准版） |
| 7 | `TASK-0001_阶段A_R17_完成回执_补正追加块.md` | 1841 | `f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510` | 审后提取其正式区块（`208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`）严格无损追加至 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md` 末尾 |

## 三、明确保留不动的文件（零越界核验）

- `DELIVERY/INBOX/待交付/` 中的 `README.md` 及 R17 原始交付 4 件、`docs/tasks/TASK-0001_阶段A_R17_返修任务书.md`（原始标准版）
- `main` 分支及其 `cb22ac56db651922b6907dea9b4ad53b2a99668c`、`DELIVERY/REVIEW/` 历史副本及 R1–R4 历史提交
- 未提前执行补正脚本，未启动阶段 B，无任何新增工程源码文件。
