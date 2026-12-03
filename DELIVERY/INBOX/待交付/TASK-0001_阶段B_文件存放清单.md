# TASK-0001 阶段 B｜规划基线 R2 文件存放清单与覆盖策略

- **任务编号**：TASK-0001（阶段 B 规划基线 R2）
- **提交分支**：`delivery/TASK-0001-StageB-Plan`（基于 R1 HEAD `9791e953a1456765312ff8c1e90f703475aed95f` 追加提交）
- **统一投递目录**：`DELIVERY/INBOX/待交付/`
- **交付压缩包**：`TASK-0001_StageB_Planning_R2_Delivery.zip`（共 **7 份平面文件**：更新 R1 既有 6 份规划文件 + 新增 1 份 R2 逐项修订对照表）

## 一、本批 R2 文件逐一存放对照表（共 7 份）

| 序号 | 文件名（统一放入 `DELIVERY/INBOX/待交付/`） | R2 变更类型 | 字节数 | SHA-256 | 审后正式目标路径（供 ChatGPT 审后归位） | 是否覆盖历史归档原件 |
| :---: | :--- | :---: | :---: | :--- | :--- | :---: |
| 1 | `TASK-0001_阶段B_正式实施任务书.md` | 更新（`M`） | 9865 | `87f351c21e622793977602dc097e013d59333395e0138082bca05165eb4b50b3` | `docs/tasks/TASK-0001_阶段B_正式实施任务书.md` | **否**（绝不覆盖旧任务书与 R17） |
| 2 | `TASK-0001_阶段B_项目结构方案.md` | 更新（`M`） | 17187 | `46587cff37896994f3f75e41fe2ab911aa60f394fef18ada87b082bff740c548` | `docs/architecture/TASK-0001_阶段B_项目结构方案.md` | **否**（绝不覆盖 R16/R17 方案） |
| 3 | `TASK-0001_阶段B_项目依赖图.mmd` | 更新（`M`） | 6147 | `a01e905c3add4f5274128a6ae96c9833cee58bd4c8d254fb48ef97c0b45a28e6` | `docs/architecture/TASK-0001_阶段B_项目依赖图.mmd` | **否**（绝不覆盖 R16/R17 依赖图） |
| 4 | `TASK-0001_阶段B_R2_修订对照表.md` | 新增（`A`） | 4602 | `5d13ee73e4ab5b20b9c3e4c7744b4c17d43a220b9d8a908b5ab4bfdbf1703d86` | 留在 `DELIVERY/INBOX/待交付/`（审后归档至 `DELIVERY/ARCHIVE/TASK-0001/StageB-Plan/`） | **否**（新增独立对照表） |
| 5 | `TASK-0001_阶段B_任务中心更新建议.md` | 更新（`M`） | 844 | `2576dcf125478119b309c1c2dacfb4621e6d3915c1e2a061fd4f4bb8ff762efe` | 留在 `DELIVERY/INBOX/待交付/`（本轮不更新正式任务中心，待审后由 ChatGPT 统一同步） | **否** |
| 6 | `TASK-0001_阶段B_规划自检回执.md` | 更新（`M`） | 2449 | `79a9597c7afde6806638733aa638c5df92c95b2363274d8e4dba5fb0d54ffcc0` | 留在 `DELIVERY/INBOX/待交付/`（审后归档至 `DELIVERY/ARCHIVE/TASK-0001/StageB-Plan/`） | **否** |
| 7 | `TASK-0001_阶段B_文件存放清单.md` | 更新（`M`） | 见提交哈希 | 见提交哈希 | 留在 `DELIVERY/INBOX/待交付/`（审后归档至 `DELIVERY/ARCHIVE/TASK-0001/StageB-Plan/`） | **否** |

## 二、严禁触碰的受保护边界确认

- 本轮未创建任何 `.sln`、`.csproj`、`.cs`、`.xaml`、`.ps1` 或预备代码包。
- 本轮未修改 `main`、未更新 `docs/任务中心/` 正式文件、未清空 `DELIVERY/INBOX/待交付/`、未覆盖 R16/R17 或旧版任务书。
