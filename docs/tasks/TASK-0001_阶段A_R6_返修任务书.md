# TASK-0001 阶段 A｜R6 架构方案定点返修任务书

## 执行方 30 秒速读头（Quick Start Header）

- **任务编号**：TASK-0001
- **修订轮次**：R6（阶段 A 定点返修）
- **任务类型**：阶段 A 架构方案返修 + 任务中心追溯同步（**仅文档，严禁编码**）
- **当前状态**：待项目负责人审核批准并授权执行
- **任务书编制方**：Gemini 网页端（仅编制任务书，不直接实施）
- **指定实施与上传方**：Antigravity（Gemini 4 Hydrogen Extra High，按本任务书修订三份 R6 方案文件、补齐 R5/R6 任务书与任务中心追溯记录，并推送专用交付分支）
- **独立审查方**：ChatGPT GPT-6（**仅在项目负责人明确口头触发后**读取交付分支开展独立审查）
- **最终决策者**：项目负责人
- **前置审查依据**：`REV-TASK-0001-R5`（审查日期 `2026-11-29`，审查对象：`delivery/TASK-0001-R5 @ 10f28bc974d2d96c80cf2d7425b4d689eab05c8a`；结论：不通过，需 R6 定点修订；阶段 B 继续未授权）
- **基准分支**：`main`（执行时基于远端最新 `main` HEAD 创建分支，并在回执中记录 `git rev-parse HEAD`、父提交与 `git merge-base HEAD origin/main` 的完整 40 位 SHA）
- **专用交付分支**：`delivery/TASK-0001-R6`
- **唯一仓库交付入口**：`DELIVERY/INBOX/待交付/`（平面结构，不建任务专属子目录，**保留 R1–R5 历史交付，绝不覆盖**）
- **R5 修订底稿来源**：`delivery/TASK-0001-R5 @ 10f28bc974d2d96c80cf2d7425b4d689eab05c8a`

---

## 1. 任务目的与范围

根据 `REV-TASK-0001-R5` 独立审计回执，R5 已通过 `ChildStatusEntry` 三元输入、非 `Valid` 禁止聚合为 `Normal`、`isExplicitlySkipped` 冲突严格抛错、`StatusNormalizer` 互斥分支修复、49 组合完整表、空事件 `Success + Unknown`、`PresenceUnknown` 独立统计及阶段 A 边界约束。

本轮 R6 **仅处理以下 3 项定点问题（`R6-01` 至 `R6-03`）**，保留 R5 全部已通过章节，**不扩大范围，不创建源码/工程/脚本/测试项目，不修改正式技术架构文档，不启动阶段 B**。

---

## 2. 必读文件（严格限定范围，禁止全仓漫游）

1. 本任务书：`TASK-0001_阶段A_R6_返修任务书.md`
2. R5 独立审计回执：`REV-TASK-0001-R5`
3. R5 原始交付底稿（来自 `delivery/TASK-0001-R5 @ 10f28bc974d2d96c80cf2d7425b4d689eab05c8a`）：
   - `TASK-0001_阶段A_R5_项目结构方案.md`
   - `TASK-0001_阶段A_R5_项目依赖图.mmd`
   - `TASK-0001_阶段A_R5_完成回执.md`
4. 任务中心与协作红线：`docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`、`docs/任务中心/审查索引.md`、`AI_AGENT_GUIDE.md`

---

## 3. 必须完成的三项定点返修内容

### R6-01｜修正设备物理来源确认逻辑，杜绝虚拟设备误判（对应 `R5-AUDIT-01`，高）

**问题根因**：R5 第 1.1 节仅凭 `KnownPhysicalEnumerators`、`PCI\VEN_*`、`KnownPhysicalServices`、`KnownPhysicalClassGuids`、`KnownPhysicalBusTypes` 且“未检测到虚拟信号”就直接输出 `ConfirmedPhysical`。但虚拟机模拟 PCI 设备、虚拟显示适配器（使用 `Display` 类 GUID）及虚拟磁盘/模拟 SCSI 控制器均可呈现相同字段，“未检出虚拟信号”绝不等于“已确认物理来源”。

必须完成：
1. **严格区分“硬件总线特征信号”与“物理来源确认”**：明确写出 `ClassGuid`、`ServiceName`、`BusType`、`PCI\VEN_*` 仅代表系统上报的设备类别/驱动服务/总线特征，**严禁仅凭这些字段无条件输出 `ConfirmedPhysical`**。
2. **明确 Windows 原始字段的证据分级**：将可观测字段清晰分为三层：
   - **强虚拟/软件确认证据**（例如 `ROOT\`、`SWD\`、`UMB\` 枚举器、已知虚拟化厂商 PCI Vendor ID 如 VMware `VEN_15AD` / VirtualBox `VEN_80EE` / Hyper-V `VEN_1414` / QEMU-VirtIO `VEN_1AF4` & `VEN_1B36`、已知虚拟显示/虚拟磁盘/虚拟网卡驱动服务与硬件 ID）→ 可判定为 `ConfirmedVirtualOrSoftware`；
   - **独立物理实体证据**（明确说明在 Windows 用户态只读 API 下，哪些原始字段能提供或不能提供独立可靠的物理证明，例如真实物理固件/ACPI/SMBIOS 插槽或非虚拟化硬件拓扑锚点）；
   - **仅总线/类别启发式特征**（一般 `PCI\VEN_*`、`Display` ClassGuid、常规 `ServiceName`/`BusType`）→ **不能独立升级为 `ConfirmedPhysical`**。
3. **修正枚举语义或保守降级（二选一写死，绝不把启发式包装成确定事实）**：
   - 若无法基于用户态只读数据源获得独立物理实体证明，必须调整枚举名称与分类语义（例如改为 `BusReportedHardware` / `HardwareBusAttached` 并明示“仅表示按硬件总线特征上报，不代表已证明物理实体”，或对缺乏独立物理锚点的设备保守保留为 `OriginUnknown`）；
   - 明确**宁可保留 `OriginUnknown` 也绝不为了提高分类覆盖率而把虚拟设备误判为物理设备**。
4. **补充虚拟化与仿真边界合成测试**：必须覆盖以下 4 类合成样本并给出明确断言：
   - 虚拟机模拟 PCI 设备（带 `PCI\VEN_1AF4` / `VEN_15AD` 或通用模拟 PCI 设备）
   - 虚拟显示适配器（带 `Display` ClassGuid）
   - 虚拟磁盘 / 模拟 SCSI 控制器（带 `DiskDrive`/`SCSIAdapter` 类与总线标识）
   - 证据不足的未知设备（必落入 `OriginUnknown` 或非确定类别，绝不输出 `ConfirmedPhysical`）。

### R6-02｜补齐多子项三元有效性聚合的完整组合规则与顺序无关性验证（对应 `R5-AUDIT-02`，中）

**问题根因**：R5 虽然纳入了 `DataValidityStatus` 并用两两组合验证了 3,600 组，但两两组合不能单独证明任意数量（≥3 项）混合子项的聚合唯一性及顺序无关性，且混合有效性异常时的最终结果规则不够显式。

必须完成：
1. **给出完整的“诊断结论 × 数据有效性 × `Partial`”统一优先级表**：定义明确、无歧义、可由单一确定性归约函数（Fold/Reduce）实现的严格全序优先级与保留规则，明确 `Abnormal`、`Warning`、`CollectionFailed`、`Unavailable`、`Unsupported`、`Unknown`、`Normal` 各自的严重度秩，以及 `Suspect`、`OutOfRange`、`Stale`、`Unverified` 如何映射到最低严重度下限。
2. **显式列出全部关键混合场景的唯一输出**：必须逐一给出以下 6 组混合组合的唯一确定结果及推导依据：
   - `Suspect + Unverified`
   - `OutOfRange + Unverified`
   - `Stale + Warning`
   - `Partial + Warning`
   - `Partial + Unverified + Abnormal`
   - 多个子项同时出现不同有效性异常（如 `Suspect + OutOfRange + Stale + Unverified`）
3. **证明顺序无关性（交换律）与多子项可扩展性**：明确规定聚合函数满足**交换律（输入顺序变化绝不改变输出）**与**结合律（嵌套分组聚合结果与扁平聚合一致）**，并同步规定如何保留最高严重度结论与聚合警告列表。
4. **补充三项及以上混合组合与全排列测试**：在测试矩阵中新增 ≥3 子项混合组合测试及输入全排列（Permutation Invariance）断言，验证任意打乱顺序输出完全一致。

### R6-03｜补齐 R5/R6 任务书归档与任务中心追溯链路（对应 `R5-AUDIT-03`，中）

**问题根因**：R5 分支中缺少 `docs/tasks/TASK-0001_阶段A_R5_返修任务书.md`，且 `docs/任务中心/当前任务.md` 仍停留在 R2 旧状态，导致独立审查无法从仓库直接追溯历次任务书与审计历史。

必须完成（全部在专用交付分支 `delivery/TASK-0001-R6` 上提交，**严禁直接推 `main`**）：
1. **归入正式任务书**：将 `TASK-0001_阶段A_R5_返修任务书.md`（来自本地暂存/项目负责人提供原件，如 R4 任务书亦未归档可一并补齐）与本 `TASK-0001_阶段A_R6_返修任务书.md` 完整放入 `docs/tasks/`，绝不篡改历史原件内容。
2. **同步更新任务中心追溯记录**：更新 `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`（及 `docs/任务中心/审查索引.md` 如适用），如实补齐：
   - R3（`delivery/TASK-0001-R3 @ 31a690b1e4de6f5b9ea42b9b90e4d24a034f7f7b`，`REV-TASK-0001-R3`，不通过）
   - R4（`delivery/TASK-0001-R4 @ c13a007e79ad52d3755c0b9f1f297f96ee690efb`，`REV-TASK-0001-R4`，不通过）
   - R5（`delivery/TASK-0001-R5 @ 10f28bc974d2d96c80cf2d7425b4d689eab05c8a`，`REV-TASK-0001-R5`，不通过）
   - 当前轮次：`R6`（指向 `docs/tasks/TASK-0001_阶段A_R6_返修任务书.md` 与 `delivery/TASK-0001-R6`，阶段 B 仍未授权）。
3. **确保双向可追溯**：从 `任务索引.md` 与 `当前任务.md` 出发，均能准确追溯到每轮任务书路径、交付分支、Commit SHA 与审计结论。

---

## 4. 严格约束与禁止事项（红线）

- **允许修改的文件范围**：仅限三份 R6 交付文件（放入 `DELIVERY/INBOX/待交付/`）、归入 `docs/tasks/` 的 R4/R5/R6 任务书原件，以及 `docs/任务中心/` 下的追溯索引文件（`当前任务.md`、`任务索引.md`、`审查索引.md`）。
- **严禁创建代码或工程文件**：不得创建 `.sln`、`.csproj`、C# 源码、PowerShell 脚本或测试项目。
- **严禁修改正式技术架构与产品基线**：不得修改 `docs/TECHNICAL_ARCHITECTURE.md`、`docs/PRODUCT_REQUIREMENTS.md`、`docs/完整设备诊断与报告导出需求.md`、`docs/ROADMAP.md`、`docs/decisions/ADR-0001-desktop-stack.md`。
- **严禁替负责人拍板**：不得决定 `C-02`（Persistence 边界）或 `.sln` 位置，不得启动阶段 B。
- **严禁覆盖历史轮次**：保留 R1–R5 全部历史交付与审查记录。
- **Git 红线**：严禁直接推送 `main`、强推、重写历史或自行合并 PR。

---

## 5. 交付文件与分支要求（Antigravity 执行）

在专用交付分支 **`delivery/TASK-0001-R6`** 中提交：

1. **三份完整 R6 交付文件**（平面放入 `DELIVERY/INBOX/待交付/`）：
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_项目结构方案.md`
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_项目依赖图.mmd`（如有枚举/节点变更须 100% 同步）
   - `DELIVERY/INBOX/待交付/TASK-0001_阶段A_R6_完成回执.md`（记录 `git rev-parse HEAD`、父提交、`git merge-base HEAD origin/main`、静态校验真实 stdout 与 `Not run` 清单）
2. **任务管理追溯文件**（按 `R6-03` 要求）：
   - `docs/tasks/TASK-0001_阶段A_R5_返修任务书.md`（及 R4 任务书原件，若本地已备）
   - `docs/tasks/TASK-0001_阶段A_R6_返修任务书.md`
   - 更新后的 `docs/任务中心/当前任务.md`、`docs/任务中心/任务索引.md`（及 `审查索引.md`）

推送 `delivery/TASK-0001-R6` 后立即停止，向项目负责人汇报分支名、完整 Commit SHA、文件清单与自检回执，等待负责人明确触发 ChatGPT 进行 R6 独立审查。

---

## 6. 验收自检清单

- [ ] `R6-01`：彻底区分硬件总线特征与物理来源确认，虚拟 PCI/显示/磁盘绝不误判为 `ConfirmedPhysical`，含 4 类虚拟/边界合成测试。
- [ ] `R6-02`：给出完整三元优先级表与 6 组指定混合组合的唯一输出，证明交换律/结合律并含 ≥3 子项混合与全排列测试。
- [ ] `R6-03`：R5/R6 任务书已归入 `docs/tasks/`，`当前任务.md` 与 `任务索引.md` 已同步 R3–R6 完整追溯链。
- [ ] 零源码/工程文件混入、未改正式技术架构文档、未覆盖 R1–R5、未代批 `C-02` 与 `.sln` 位置、未推 `main`、未启动阶段 B。
