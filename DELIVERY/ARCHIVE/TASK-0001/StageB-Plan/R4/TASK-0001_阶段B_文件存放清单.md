# TASK-0001 阶段 B｜规划基线 R4 文件存放清单与覆盖策略

- **任务编号**：TASK-0001（阶段 B 规划基线 R4 定点修订，仅处理 `B-03-A` `CollectionGap` 边界与 `B-03-B` `presentVirtualCount`）
- **提交分支**：`delivery/TASK-0001-StageB-Plan`（基于 R3 HEAD `552b9c61a6d81e359b24fbec8fa500d57a224090` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`
- **交付压缩包**：`TASK-0001_StageB_Planning_R4_Delivery.zip`（共 **6 份平面更新文件**；`TASK-0001_阶段B_任务中心更新建议.md` 保持 R2 原样不动）

## 一、本批 R4 更新文件表（共 6 份，更新 `DELIVERY/INBOX/待交付/` 对应文件）

| 序号 | 文件名（位于 `DELIVERY/INBOX/待交付/`） | R4 变更类型 | 字节数 | SHA-256 | 审后正式目标路径 | 是否覆盖历史归档原件 |
| :---: | :--- | :---: | :---: | :--- | :--- | :---: |
| 1 | `TASK-0001_阶段B_正式实施任务书.md` | 更新（`M`） | 8891 | `0521bedc0c0eff93d6f2f9c716dcbf291a67b61729cd46481df689f1029e989c` | `docs/tasks/TASK-0001_阶段B_正式实施任务书.md` | **否** |
| 2 | `TASK-0001_阶段B_项目结构方案.md` | 更新（`M`） | 15936 | `72d998e9195bd8e2202e082ad61888e0792289375fbdb114edb8f9eaa2109cd1` | `docs/architecture/TASK-0001_阶段B_项目结构方案.md` | **否** |
| 3 | `TASK-0001_阶段B_项目依赖图.mmd` | 更新（`M`） | 6566 | `43923dadb85245c7c6eaa8168dfa737c4783e5ed1a39650cf3737ab754f37d42` | `docs/architecture/TASK-0001_阶段B_项目依赖图.mmd` | **否** |
| 4 | `TASK-0001_阶段B_R2_修订对照表.md` | 更新（`M`） | 3084 | `89534410d4d263025b051f789f5c51b5a5b94b4f13f76a64f090611517e8d659` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |
| 5 | `TASK-0001_阶段B_规划自检回执.md` | 更新（`M`） | 2821 | `38c98c4b900f9d28a4d2c07c8fa8d41944fddc3a4c2d907eaffb400253b4e130` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |
| 6 | `TASK-0001_阶段B_文件存放清单.md` | 更新（`M`） | 见提交哈希 | 见提交哈希 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |

## 二、保持不变文件与零越界声明

- `DELIVERY/INBOX/待交付/TASK-0001_阶段B_任务中心更新建议.md`（SHA-256：`2576dcf125478119b309c1c2dacfb4621e6d3915c1e2a061fd4f4bb8ff762efe`）保持不变；本轮不更新正式任务中心，不创建任何工程源码或预备代码包，不修改 `main`。
