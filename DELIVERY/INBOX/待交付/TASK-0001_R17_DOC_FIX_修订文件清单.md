# TASK-0001-R17-DOC-FIX｜修订文件清单与落位标注（R4 修订版）

- **任务编号**：TASK-0001（阶段 A — R17-DOC-FIX R4 单项定点修复）
- **提交分支**：`delivery/TASK-0001-R17-DOC-FIX`（基于 R3 HEAD `75b2c804aa6fd56d022c3232f7168059dd4cac15` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`

## 一、本轮 R4 定点修订文件表（共 4 份，更新 `DELIVERY/INBOX/待交付/` 中对应文件）

| 序号 | 文件名（统一放入 `DELIVERY/INBOX/待交付/`） | 字节数 | SHA-256 | 变更说明 | 建议审后归位路径 |
| :---: | :--- | :---: | :--- | :--- | :--- |
| 1 | `apply_r17_doc_fix_safe.ps1` | 15210 | `8ee7a3213746b3fdf163379ede6dbaafcb25af4785a5a916f56fd0a945345486` | 修复 `SCRIPT-03`：从追加文件提取起点为 `## 五、R17 Git 追溯与文档补正记录` 的正式区块并校验 SHA-256（`208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`），首次仅追加正式区块、重复执行精确比对正式区块 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 2 | `TASK-0001_R17_DOC_FIX_安全脚本验证记录.md` | 3044 | `a46c10778f4a1500a6d4b4dbd321b5b77114339f050dec9c716eb470f8f55e89` | 补齐 `SCRIPT-03` 四类场景（首次追加、完整重复执行、截断、篡改）沙盒验证记录，区分静态/仿真（`Pass`）与 Windows 实际运行（`Not run`） | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 3 | `TASK-0001_R17_DOC_FIX_完成回执.md` | 3448 | `4c8540724da217bef5e2cf2f97cd42b419535217f6739cc6007ae0dcc2690283` | 补齐 R3 真实 HEAD（`75b2c804aa6fd56d022c3232f7168059dd4cac15`）与父提交（`f94a60cfc23b47371147e9d2301e0af08678e533`）并记录 R4 单项修复 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |
| 4 | `TASK-0001_R17_DOC_FIX_修订文件清单.md` | 见提交哈希 | 见提交哈希 | 本清单：汇总 R4 修订 4 份文件与 R1 保持不变 3 份文件的完整落位与 SHA-256 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） |

## 二、R1（`394430bb9310c6feafac75166bf30b1f20067e85`）已验证且保持不变的 3 份文件

| 序号 | 文件名（位于 `DELIVERY/INBOX/待交付/`） | 字节数 | SHA-256 | 建议审后归位路径 |
| :---: | :--- | :---: | :--- | :--- |
| 5 | `TASK-0001_R17_DOC_FIX_补正说明.md` | 3130 | `abb83457fd9b4d4a7408d9135423ebbaf6531f024d553ae2992e3725a24ae3b0` | 审后按轮次归档至 `DELIVERY/ARCHIVE/` |
| 6 | `TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md` | 18531 | `6cc8a5121db2381e07cf915c63f553306e05f37d96a7eb7e1962dd694f74e1a1` | 审后新增归位至 `docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`（绝不覆盖原始标准版） |
| 7 | `TASK-0001_阶段A_R17_完成回执_补正追加块.md` | 1841 | `f4ded8f8d27451cb4b48906649254429daa4402dfb4c2b6e64574056792ca510` | 审后提取其正式区块（`208ea9f5ab54432d76bb4903b476fe3d4de3eb8b3460e0f208fbc9a4eabe0d53`）无损追加至 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md` 末尾 |

## 三、明确保留不动的文件（零越界核验）

- `DELIVERY/INBOX/待交付/` 中的 `README.md` 及 R17 原始交付 4 件、`docs/tasks/TASK-0001_阶段A_R17_返修任务书.md`（原始标准版）
- `main` 分支及其 `cb22ac56db651922b6907dea9b4ad53b2a99668c`、`DELIVERY/REVIEW/` 历史副本及 R1/R2/R3 历史提交
- 未提前执行补正脚本，未启动阶段 B，无任何新增工程源码文件。
