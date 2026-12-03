# TASK-0001 阶段 B｜规划基线 R3 文件存放清单与覆盖策略

- **任务编号**：TASK-0001（阶段 B 规划基线 R3 定点修订，仅处理 `B-03-A` 与 `B-03-B`）
- **提交分支**：`delivery/TASK-0001-StageB-Plan`（基于 R2 HEAD `3a97ff026aed57432920ac2fc5b93b0604fa098a` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`
- **交付压缩包**：`TASK-0001_StageB_Planning_R3_Delivery.zip`（共 **6 份平面更新文件**；`TASK-0001_阶段B_任务中心更新建议.md` 保持 R2 原样不动）

## 一、本批 R3 更新文件表（共 6 份，更新 `DELIVERY/INBOX/待交付/` 对应文件）

| 序号 | 文件名（位于 `DELIVERY/INBOX/待交付/`） | R3 变更类型 | 字节数 | SHA-256 | 审后正式目标路径 | 是否覆盖历史归档原件 |
| :---: | :--- | :---: | :---: | :--- | :--- | :---: |
| 1 | `TASK-0001_阶段B_正式实施任务书.md` | 更新（`M`） | 8364 | `276e55df1e2353237088aaaee0a94ed328b4278567d6e693949393cb13cd3eb3` | `docs/tasks/TASK-0001_阶段B_正式实施任务书.md` | **否** |
| 2 | `TASK-0001_阶段B_项目结构方案.md` | 更新（`M`） | 14735 | `65c8bb09937b6ddd872fa4610f4ecc823d6a0163583f7bd409d718ff119a417a` | `docs/architecture/TASK-0001_阶段B_项目结构方案.md` | **否** |
| 3 | `TASK-0001_阶段B_项目依赖图.mmd` | 更新（`M`） | 6304 | `7db4816bd2a52cea46dbc4cdd7bd6af46664124674dad5daf1e78429fc7766cf` | `docs/architecture/TASK-0001_阶段B_项目依赖图.mmd` | **否** |
| 4 | `TASK-0001_阶段B_R2_修订对照表.md` | 更新（`M`） | 3202 | `31e32d11db3d7063dbef3730f101c5413e635cf2ee06545940b36e5335dd5827` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |
| 5 | `TASK-0001_阶段B_规划自检回执.md` | 更新（`M`） | 2834 | `4b58d3414d983fb31b81b9b25862b657d2262cafa3da3f92c0288c33fc1b7788` | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |
| 6 | `TASK-0001_阶段B_文件存放清单.md` | 更新（`M`） | 见提交哈希 | 见提交哈希 | 留在 `DELIVERY/INBOX/待交付/`（审后归档） | **否** |

## 二、R2 保持不变的 1 份文件与零越界声明

- `DELIVERY/INBOX/待交付/TASK-0001_阶段B_任务中心更新建议.md`（SHA-256：`2576dcf125478119b309c1c2dacfb4621e6d3915c1e2a061fd4f4bb8ff762efe`）保持 R2 原样不动；本轮不更新正式任务中心，不创建任何工程源码或预备代码包，不修改 `main`。
