# TASK-0002｜Stage C-R3 定点技术返修交付包

- **项目名称**：WinDevice-Inspector（`https://github.com/r3v01nter/WinDevice-Inspector`）
- **任务编号**：TASK-0002（Stage C-R3 定点技术修正）
- **历史追溯链**：R1 (`19ecb8000e857698d909ff5666d103eaca806699`) → R2 (`3d404cad470c31368542edd6ba8724e44d8e91d9`) → **R3（分支 `delivery/TASK-0002-StageC-R3`，完整保留 R1 与 R2 历史目录，零覆盖）**
- **性质**：定点技术修正（`R2-01` 至 `R2-06`），保留 R2 便携优先架构、6 源码 + 3 测试项目划分、双语 14 章 TXT 报告方向与 Stage D 便携基础路线。
- **当前状态**：**待 ChatGPT 独立审查；未启动正式大规模编码；未修改 `main`；所有 Windows 真机测试仍标 `Not run`**。

## 本轮 6 项定点修正速览
1. **`R2-01`**：修正 TPM 返回码（`0x80284001` 为 `TBS_E_INTERNAL_ERROR` → `Failed`，`0x80284012` 为 `TBS_E_ACCESS_DENIED` → `AccessDenied`）、`ERROR_NOT_ALL_ASSIGNED(1300)` 上下文判定、按 API 文档独立解释并附权威 Microsoft Learn 来源（`docs/08_采集状态与错误模型.md`）。
2. **`R2-02`**：确立默认管理员权限策略（`asInvoker` + 启动检测 + 默认主动 UAC 提权 + 拒绝 UAC 后普通权限降级继续运行 + 保留 U 盘路径与报告路径；同步更新 `01`、`03`、`05`、`10`、`17`、`18`）。
3. **`R2-03`**：严格区分“查询成功零匹配（`Success` + `MatchedCount = 0`）”与“日志源不存在（`NotFound`）”等 6 种事件状态（同步更新 `07`、`08`、`templates/09_TXT报告模板.txt`）。
4. **`R2-04`**：按 6 个独立维度重写 Windows 版本与生命周期矩阵，区分 `.NET 10` 运行时支持与 Windows 自身安全生命周期（同步更新 `02`、`05`、`18`）。
5. **`R2-05`**：强化 `RawEvidencePayload` / `RawEvidenceField` 不可变字节（`ImmutableArray<byte>`）、真正空值 vs 数据不可用区分、序列化/反序列化规则与解析失败保留行为，提供可落地 C# 类型设计（`docs/07_数据模型设计.md`）。
6. **`R2-06`**：区分软件自身写入、Windows OS 痕迹与 `.NET` 单文件自解压缓存，改为进程级监控验证范围（`docs/17_StageD_便携基础程序验收标准.md`、`docs/18_便携版运行测试矩阵.md`）。
