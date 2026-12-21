# TASK-0004 阶段 0 集中补正总览 V2（`TASK-0004-Stage0-Correction-Summary-V2.md`）

- **版本**：V2（新增总览文档，不覆盖 V1 任务书及原始五份阶段 0 文件）
- **生成日期**：`2026-12-05`
- **依据分支与 HEAD**：`delivery/TASK-0003-StageE-Expanded` @ `43fa67ffa433b473c8062bd976e5135dd98ee0b5`
- **授权声明**：本轮仅完成阶段 0 只读补正与六倍工作量规划。**未修改任何产品代码、测试或脚本，未运行构建/测试/真机操作，尚未获得阶段 1 或阶段 2 编码授权**。

## 一、对 V1 阶段 0 材料全部 8 项问题的逐条补正对照

| 原 V1 缺陷（任务书 V2 第 2.1 节） | V2 补正落点与结论 |
| :--- | :--- |
| 1. 沿用过时 `UNVERIFIED_IN_SANDBOX` 声明 | 已在 `Repository-Inventory-V2.md` 第二节实时复测并如实记录沙盒精确报错（`web_browser_agent` `PERMISSION_DENIED`、`google:browse` `POLICY_DECISION_DENY`），绝不伪装已读，同时给出 Antigravity 只读补录命令 |
| 2. 历史构建/测试/EXE 数据未标明来源机器与提交，易误读为本轮已验证 | 已在 `Repository-Inventory-V2.md` 第四节建立完整证据审计索引，明确标注历史提交 SHA 与**独立验证机 `DESKTOP-H8FIMHM`**，对当前 HEAD `43fa67ff` 一律标为 `UNVERIFIED_ON_CURRENT_HEAD` |
| 3. 未区分用户日常主机（无 .NET SDK）与独立验证机 | 已明确区分两台机器角色，且**不要求**用户日常主机安装 .NET SDK |
| 4. 需求追踪仅到需求域级，缺少逐章逐字段追踪 | 已在 `Requirements-Traceability-V2.md` 完成固定 15 章逐章字段组、真实类/DTO/测试方法名、API、权限、敏感项与四维分项状态追踪，并另建 10 项横向需求追踪表 |
| 5. 误将固定 15 章定义列为待负责人拍板（原 D1） | 已在 `Architecture-Impact-V2.md` 纠正为“A 类：已由需求明确”，不再向负责人重复拍板 |
| 6. 过时要求用户重传需求文件 | 已在 `Authorization-Checklist-V2.md` 删除该过时要求，改为由 Antigravity 本地只读核验回传 Blob SHA |
| 7. 工作量估算将文件数/测试数写得过死 | 已在 `Workload-Plan-V2.md` 改为区间估算并明确六倍是批次组织目标，绝不以文件数/测试数/额度作为验收标准；补齐保守/推荐六倍/激进三档方案 |
| 8. 建议从旧提交 `3d68eac6` 切分支可能丢历史 | 已在 `Architecture-Impact-V2.md` 纠正为默认从最新完整 HEAD 创建新分支 `delivery/TASK-0004-BaseVersion` |

## 二、本轮新增六份 V2 交付文件索引

1. `DELIVERY/INBOX/待交付/TASK-0004-Repository-Inventory-V2.md`：仓库现状、12 项文档实时读取状态、代码/测试路径清单与历史/当前证据审计索引。
2. `DELIVERY/INBOX/待交付/TASK-0004-Requirements-Traceability-V2.md`：第 5.3 节固定 15 章逐章字段级追踪矩阵 + 10 项横向需求追踪表。
3. `DELIVERY/INBOX/待交付/TASK-0004-Architecture-Impact-V2.md`：架构事项四分类重整与真正未决 Q1–Q3 分析。
4. `DELIVERY/INBOX/待交付/TASK-0004-Workload-Plan-V2.md`：WP-A~H 依赖拓扑、文件所有权防冲突规则、三档六倍容量方案与动态扩缩/回滚策略。
5. `DELIVERY/INBOX/待交付/TASK-0004-Authorization-Checklist-V2.md`：Q1–Q3 拍板表、Antigravity 只读补证命令与第 10 节 15 项自检表。
6. `DELIVERY/INBOX/待交付/TASK-0004-Stage0-Correction-Summary-V2.md`：本总览文档与任务中心更新建议。

## 三、任务中心文档更新建议（未经授权不擅自改写）

- 建议在负责人审核通过阶段 0 V2 材料后，再统一更新 `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md` 与 `docs/任务中心/审查索引.md`，登记 `TASK-0004` 阶段 0 V2 交付路径与 ChatGPT 独立审计结论；本轮严格保持任务中心原文件 0 修改。
- 建议下一阶段先获负责人确认 Q1–Q3 并完成 ChatGPT 独立审计后，再启动阶段 1（公共契约冻结）与推荐六倍方案的批次 1 开发。
