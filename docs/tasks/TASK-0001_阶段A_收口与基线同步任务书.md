# TASK-0001 阶段 A｜收口与正式技术架构同步任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001（阶段 A 收口与基线同步）
- **任务类型**：阶段 A 审查报告入库 + `docs/TECHNICAL_ARCHITECTURE.md` 正式同步 + 任务中心收口（**仅文档与基线同步，尚未授权阶段 B 编码**）
- **执行方**：Antigravity（Gemini 4 Hydrogen Extra High）
- **最终决策者**：项目负责人
- **前置通过依据**：`REV-TASK-0001-R16`（审查对象：`delivery/TASK-0001-R16 @ 347611e0720d297df5294c25fdbd8cd0ae9900cc`，技术审查结论：**通过**）
- **基准来源**：以 `delivery/TASK-0001-R16 @ 347611e0720d297df5294c25fdbd8cd0ae9900cc`（及其基线 `main @ 324a75e7462eeb043b4db8152f4dc8612435ba89`）为工作底稿
- **专用交付分支**：`delivery/TASK-0001-StageA-Close`（**严禁直接推送 `main` 或自行合并 PR**）

---

## 1. 任务目标

在项目负责人明确拍板 `C-02` 与 `.sln` 位置并正式发布阶段 B 编码任务书之前，先把阶段 A 已经通过的 R16 架构成果收口并同步到正式技术架构文档，扫清阶段 B 开工前的全部文档前置障碍：

1. **R16 审查报告入库**：将随包附带的 `TASK-0001_阶段A_R16_独立审查报告.md` 原样存入 `docs/reviews/TASK-0001_阶段A_R16_独立审查报告.md`。
2. **同步更新 `docs/TECHNICAL_ARCHITECTURE.md`**：基于已通过的 `TASK-0001_阶段A_R16_项目结构方案.md` 与 `docs/完整设备诊断与报告导出需求.md`，补齐此前审计检出的同步缺口：
   - 第 2 节（Solution layout）：明确 Phase 1 与后续 Phase 3 (`Diagnostics`) / Phase 4 (`Reporting`) 模块边界与依赖红线，同步 `Reporting` 为四件套（`完整诊断数据.json`、`设备状态清单.xlsx`、`诊断总览报告.html`、`AI分析说明.md` + `ZipArchive`）；**保留 `C-02`（Persistence 边界）与 `.sln` 位置为“待负责人最终批准”标记，不得代批**；
   - 第 4 节（Diagnostic Status）：升级为**双轴状态模型**（`CollectionStatus` 7 态 + `DiagnosticFinding` 7 态 + `DataValidityStatus` 5 态）、51 种准入三元组、245 → 51 规范化总函数（含双入口五字段幂等、两层非循环 `PureCtx(v)`/`EC-C8` 与 `P1..P24` 全局优先级）以及无损七级聚合与 `ChildFailureSummary` 递归一致性规则；
   - 第 6–7 节（Data Sources & Schema）：补齐通用全量 PnP 四桶分类（含 `PresenceUnknown` 与 `BusReportedHardware` 防误判语义）、传感器必需元数据（单位/来源/时间/方法/有效性/阈值依据）、`CollectionCompleteness` 统计与 Schema v1 演进策略；
   - 第 8 节（Export & Reporting）：同步四件套 ZIP 报告包、11 表 XLSX 规划及统一导出前隐私提示与取消门禁（原始证据原件与可选脱敏副本分离）。
3. **本地复跑校验脚本并更新任务中心**：
   - 在本分支运行 `python DELIVERY/INBOX/待交付/TASK-0001_阶段A_R16_状态模型校验脚本.py` 确认全部断言 `Exit Code 0`；
   - 更新 `docs/任务中心/当前任务.md`、`任务索引.md`、`审查索引.md` 与 `开发变更记录.md`（仅在合适条目记录）：补齐 R16 完整 SHA **`347611e0720d297df5294c25fdbd8cd0ae9900cc`**、`REV-TASK-0001-R16` 通过结论及报告路径，标明阶段 A 已技术通过、等待项目负责人最终验收并拍板 `C-02` 与 `.sln` 位置后启动阶段 B。

---

## 2. 严格约束与禁止事项（红线）

- **严禁提前编码**：不得创建 `.sln`、`.csproj`、C# 源码、PowerShell 采集脚本或应用测试项目，不得启动阶段 B。
- **严禁代批未决项**：不得替项目负责人决定 `C-02`（Persistence 独立项目 vs 并入 `Core`）或 `.sln` 文件位置，不得决定 `D-01`（许可证）或提前创建 `ADR-0002`。
- **严禁覆盖历史归档**：完整保留 R1–R16 历史任务书、审查报告与原始交付。
- **Git 红线**：仅推送至专用分支 `delivery/TASK-0001-StageA-Close`，严禁直接推送 `main`、强推或自行合并 PR。

---

## 3. 交付与停止条件

推送 `delivery/TASK-0001-StageA-Close` 后立即停止，并向项目负责人汇报：
1. 分支名、完整 40 位 Commit SHA 及相对 `main` 的变更文件清单；
2. `TASK-0001_阶段A_R16_状态模型校验脚本.py` 复跑退出码与 stdout 摘要；
3. `docs/TECHNICAL_ARCHITECTURE.md` 同步修改章节摘要；
4. 提醒项目负责人确认合并分支并拍板 `C-02` 与 `.sln` 位置，以便正式发布阶段 B 编码任务书。
