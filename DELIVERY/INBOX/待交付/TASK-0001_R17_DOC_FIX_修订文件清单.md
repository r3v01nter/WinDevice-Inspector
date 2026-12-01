# TASK-0001-R17-DOC-FIX｜修订文件清单与落位标注（R6 最终追溯补正版）

- **任务编号**：TASK-0001（阶段 A — R17-DOC-FIX R6 纯文档追溯补正）
- **提交分支**：`delivery/TASK-0001-R17-DOC-FIX`（基于 R5 HEAD `932dca803fd6d8d386f0ab6b422e21fd8ec8585a` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`

## 一、本轮 R6 修订文件表（严格仅 3 份文档，更新 `DELIVERY/INBOX/待交付/` 中对应文件）

| 序号 | 文件名（统一放入 `DELIVERY/INBOX/待交付/`） | 字节数 | SHA-256 | 变更说明 | 建议审后归位路径 |
| :---: | :--- | :---: | :--- | :--- | :--- |
| 1 | `TASK-0001_R17_DOC_FIX_完成回执.md` | 4567 | `8e4980f8bb12fa22df8071cac16d72b66f20456b2a3e47810794ebde9df6fa2d` | 落实 `FIX-01`：补齐 R5 HEAD（`932dca803fd6d8d386f0ab6b422e21fd8ec8585a`）、R5 父提交（`e88e3ade6715066733d6160134daa0c017ce4398`）与 R5 merge-base（`e88e3ade6715066733d6160134daa0c017ce4398`） | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 2 | `TASK-0001_R17_DOC_FIX_安全脚本验证记录.md` | 2938 | `c90ffcc0643c8a0790dfd6b597db2fc13bc82687bbb0e5e434b65ddf2d66ee74` | 同步标注定稿脚本（R5 `932dca803fd6d8d386f0ab6b422e21fd8ec8585a`）已通过 `SCRIPT-01`–`SCRIPT-04` 静态审查，Windows 运行仍如实标 `Not run` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 3 | `TASK-0001_R17_DOC_FIX_修订文件清单.md` | 见提交哈希 | 见提交哈希 | 本清单：汇总 R6 修订 3 份文档与保持不变的 4 份文件（含 R5 定稿脚本）完整落位与 SHA-256 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |

## 二、保持不变的 4 份已通过文件（位于 `DELIVERY/INBOX/待交付/`）

| 序号 | 文件名 | 定稿提交 | 字节数 | SHA-256 | 建议审后归位路径 |
| :---: | :--- | :---: | :---: | :--- | :--- |
| 4 | `apply_r17_doc_fix_safe.ps1` | R5 (`932dca80`) | 17890 | `09dcfdeed99215a9bddc42cb294facb73e4b2fe279b1f64d2f108d0c1df94b73` | 留在 `DELIVERY/INBOX/待交付/`（审后归档，R6 零修改） |
| 5 | `TASK-0001_R17_DOC_FIX_补正说明.md` | R1 (`394430bb`) | 3130 | `abb83457fd9b4d4a7408d9135423ebbaf6531f024d553ae2992e3725a24ae3b0` | 审后按轮次归档至 `DELIVERY/ARCHIVE/` |
| 6 | `TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md` | R1 (`394430bb`) | 18531 | `6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1` | 审后新增归位至 `docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`（绝不覆盖原始标准版） |
| 7 | `TASK-0001_阶段A_R17_完成回执_补正追加块.md` | R1 (`394430bb`) | 1841 | `f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510` | 审后提取其正式区块（`208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`）严格无损追加至 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md` 末尾 |

## 三、明确保留不动的文件（零越界核验）

- `DELIVERY/INBOX/待交付/apply_r17_doc_fix_safe.ps1`（本轮严禁修改）、`README.md` 及 R17 原始交付 4 件、`docs/tasks/TASK-0001_阶段A_R17_返修任务书.md`
- `main` 分支及其 `cb22ac56db651922b6907dea9b4ad53b2a99668c`、`DELIVERY/REVIEW/` 历史副本及 R1–R5 全部历史提交
- 未提前执行补正脚本，未启动阶段 B，无任何新增工程源码文件。
