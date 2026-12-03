# TASK-0001-R17-DOC-FIX｜修订文件清单与落位标注

- **任务编号**：TASK-0001（阶段 A — R17-DOC-FIX）
- **投递方式**：项目负责人将本批全部 **7 份平面文件** 直接手动上传至 `delivery/TASK-0001-R17-DOC-FIX` 分支（基于 `delivery/TASK-0001-R17 @ 2d780f3a6a57c4160ed51e6b963a5b09ee135cce` 创建）的唯一交付入口 **`DELIVERY/INBOX/待交付/`**；后续由 ChatGPT 独立审查并按下方“建议正式归位路径”整理归档。

## 一、本批上传文件总表（共 7 份平面文件，全部直接拖入 `DELIVERY/INBOX/待交付/`）

| 序号 | 文件名（先统一放入 `DELIVERY/INBOX/待交付/`） | 建议正式归位路径（供 GPT 审核整理） | 操作性质 | 说明 |
| :---: | :--- | :--- | :---: | :--- |
| 1 | `TASK-0001_R17_DOC_FIX_补正说明.md` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | 交付件 1 | 说明 `AUDIT-R17-DOC-01`、`AUDIT-R17-DOC-02` 与脚本安全修复要点 |
| 2 | `TASK-0001_R17_DOC_FIX_修订文件清单.md` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | 交付件 2 | 本清单（含全部文件的当前投递位置与最终归位标注） |
| 3 | `TASK-0001_R17_DOC_FIX_安全脚本验证记录.md` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | 交付件 3 | 记录沙盒静态安全检查结果，Windows 本地运行如实标 `Not run` |
| 4 | `TASK-0001_R17_DOC_FIX_完成回执.md` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | 交付件 4 | 记录 R17 原始交付组 40 位 SHA、补正提交来源说明与 `Not run` 清单 |
| 5 | `TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md` | **`docs/tasks/TASK-0001_阶段A_R17_返修任务书_实现细则增强版.md`** | 新增归档 | 已修正为 `0..4` 五级有效性全序并附版本关系声明；**绝不覆盖**原始标准版 `docs/tasks/TASK-0001_阶段A_R17_返修任务书.md` |
| 6 | `TASK-0001_阶段A_R17_完成回执_补正追加块.md` | **无损追加至 `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_完成回执.md` 末尾** | 无损追加内容 | 补齐 R17 原始交付 SHA 组与补正分支说明，完整保留原回执 9 项验证证据与原样 stdout |
| 7 | `apply_r17_doc_fix_safe.ps1` | `DELIVERY/INBOX/待交付/apply_r17_doc_fix_safe.ps1`（替代旧 `apply_r17_doc_fix.ps1`） | 安全重构脚本 | 落实任务书第五节全部 9 项安全规则（先 `git show` 提取校验、断言 HEAD、禁用 `Expand-Archive -Force`、不自动回滚） |

## 二、明确保留不动的文件（零越界核验）

- `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R17_项目结构方案.md`、`项目依赖图.mmd`、`状态模型校验脚本.py`（核心算法零修改，保留 R17 原件）
- `docs/tasks/TASK-0001_阶段A_R17_返修任务书.md`（保留原始标准版，严禁以增强版覆盖）
- `docs/reviews/TASK-0001_阶段A_R16_ChatGPT独立审计报告.md`（保留完整原文）
- R1–R16 全部历史交付与 `main` 上的 `cb22ac56db651922b6907dea9b4ad53b2a99668c`（均不删除、不回滚、不覆盖）
- 无任何新增 `.sln`、`.csproj`、C# 源码、PowerShell 采集脚本或应用测试项目。
