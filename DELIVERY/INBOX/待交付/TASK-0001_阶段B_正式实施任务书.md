# TASK-0001｜阶段 B 正式实施任务书（规划提交版·待 ChatGPT 独立审查与负责人授权）

- **项目名称**：WinDevice-Inspector（`https://github.com/r3v01nter/WinDevice-Inspector`）
- **任务编号**：TASK-0001（阶段 B — Phase 1 首个可运行垂直切片）
- **当前状态**：**待独立审查（阶段 B 尚未获得编码执行授权；本轮严禁创建 `.sln`/`.csproj`/C# 文件）**
- **起草方**：Google Gemini（规划与阶段 B 前期代码预编写方）
- **独立审查与调度方**：ChatGPT
- **本机真机验证方**：Antigravity（Windows 11 x64）
- **最终决策方**：项目负责人

---

## 1. 任务前置状态与已生效决策

### 1.1 已通过的阶段 A 前置条件
- `REV-TASK-0001-R17`：R17 核心算法与状态模型（`R17-01` `oplus()` 全序与 49 格校验、`R17-02` `ChildFailureSummary` 四方一致性、R13–R16 历史回归）已通过独立审计。
- `R17-DOC-FIX`：已通过 ChatGPT 独立审计，阶段 A 核心技术返修与文档补正闭环完成。

### 1.2 项目负责人已批准的架构决定（已生效，不再重提待决）
1. **`C-02` 已批准**：独立建立 **`WinDeviceInspector.Persistence`** 项目（`src/WinDeviceInspector.Persistence/WinDeviceInspector.Persistence.csproj`）。
2. **`.sln` 位置已批准**：**`WinDeviceInspector.sln`** 置于仓库根目录。
3. **既有锁定决策**：`C-01 = A`（完整 Schema v1）、`C-03 = A`（PowerShell 7 与 Windows PowerShell 5.1 双版本支持并实测）、`D-05`（中文管理文档 / 英文代码与契约）、`D-07 = A`（原始 JSON 导出前强制敏感度警告，取消不弹窗不写文件，零静默脱敏）。

### 1.3 不可违反的 17 条项目硬红线（摘要核对）
- C# / .NET 10 LTS / WPF，首发 Windows 11 x64；PowerShell 仅作为受控只读子进程。
- 本地优先存储（`%LOCALAPPDATA%`）；严禁遥测、自动上传、云同步或自动连接在线 AI。
- 严禁自动修复、修改驱动、写注册表或静默提权（WPF `app.manifest` 强制 `requestedExecutionLevel="asInvoker"`）。
- 严禁应用启动扫描、后台常驻扫描、计划任务扫描、空闲扫描或未经确认自动重试；每次扫描均须用户主动触发并显式确认（披露范围、目的、敏感度、权限），点击取消绝不启动采集子进程。
- 原始证据绝不静默脱敏；导出原始 JSON 前强制提示敏感度，取消则不打开 `SaveFileDialog`、不写入任何文件。

---

## 2. Phase 1 最小可运行垂直切片范围与严禁越界清单

### 2.1 Phase 1 必须打通的端到端主链路（9 步）
1. WPF 应用启动显示空状态首页；**启动与读取历史绝不触发任何系统采集**。
2. 用户点击 `Start Quick Collection`。
3. 弹出显式扫描确认窗口，清晰披露采集范围、目的、可能涉及的敏感数据类别与权限要求。
4. 用户点“取消”时立即返回首页，**绝不创建或启动 PowerShell 子进程**；用户点“确认开始”后进入采集。
5. 通过受控只读 PowerShell 子进程（支持 `pwsh.exe` 与 `powershell.exe`，UTF-8 无 BOM 输出）执行首轮只读采集（OS/整机/CPU/主板与 BIOS/内存/GPU/物理磁盘与逻辑卷/网络适配器/全量 PnP 设备与四桶分类/驱动摘要/可行只读电源摘要），单类失败或权限不足仅影响该类别并准确映射双轴状态与 `CollectionCompleteness`，绝不丢弃其余成功结果。
6. 采集过程展示进度并支持用户取消（取消时终止子进程树）。
7. 完成后通过独立 `WinDeviceInspector.Persistence` 原子保存至 `%LOCALAPPDATA%\WinDeviceInspector\History\`。
8. 用户可在界面浏览并打开任意历史快照，**绝不触发新扫描**；损坏历史文件安全隔离提示，不导致应用崩溃。
9. 用户点击原始 JSON 导出时，先弹出敏感度警告（`D-07 = A`）：点击取消绝不打开 `SaveFileDialog`、不写任何文件；点击确认后再弹出保存框并原样写出未脱敏的 Schema v1 原始 JSON。

### 2.2 明确排除在 Phase 1 之外的内容（严禁提前塞入）
- **不创建** `WinDeviceInspector.Diagnostics` 与 `WinDeviceInspector.Reporting` 项目。
- **不实现** Windows 事件日志深度关联、传感器离群诊断引擎（Phase 3）。
- **不实现** 11 表 `设备状态清单.xlsx`、`诊断总览报告.html`、`AI分析说明.md`、四件套 ZIP 打包与分享前逐字段脱敏副本（Phase 4）。
- **不实现** 安装包/便携版正式分发打包（归属 `D-06` 后续打包轮次）。

---

## 3. 接口契约、Schema v1 与核心实现要求

### 3.1 核心接口契约（定义于 `WinDeviceInspector.Core/Interfaces/`）
| 接口名 | 职责 | 关键约束 |
| :--- | :--- | :--- |
| `IPowerShellRunner` | 执行只读 PowerShell 子进程 | 抽象可离线桩测；强制 UTF-8 无 BOM 解码；支持 `pwsh.exe` / `powershell.exe` 切换、超时控制、`CancellationToken` 终止进程树 |
| `IScanConfirmationGate` | 扫描前显式确认门禁 | 采集编排器强制先调此门禁；返回 `false` 时严禁调用任何采集器或 `IPowerShellRunner` |
| `ICategoryCollector` | 单类别只读采集器契约 | 返回 `CategoryResultV1`（含 `CollectionStatus`、`DiagnosticFinding`、`DataValidityStatus`、`ChildFailureSummary`、`DurationMs`、`QueryParameters`） |
| `ICollectionOrchestrator` | 扫描编排器 | 单类异常/超时/权限不足隔离捕获并映射为冻结状态，聚合 `CollectionCompleteness` |
| `IScanHistoryStore` | 本地历史存取（`Persistence` 实现） | 原子写入（临时文件 + 替换）、列表排序、损坏 JSON 隔离返回诊断条目而非抛未处理异常 |
| `IExportConfirmationGate` | 原始 JSON 导出敏感度确认门禁 | `D-07 = A`；返回 `false` 时严禁弹出 `SaveFileDialog` 或调用文件写出 |
| `IRawEvidenceExporter` | 原始 JSON 写出（`Persistence` 实现） | 严格保留原始证据不静默脱敏，UTF-8 无 BOM 写出合法 Schema v1 JSON |
| `IStatusNormalizer` | R13–R17 冻结状态规范化与一致性校验器 | 完整实现 245→51、双入口 5 字段幂等、`oplus()`、四方交叉一致性（约束 A–E）与 `PureCtx(v)`/`P1..P24` |

### 3.2 Schema v1 顶层契约与编码规范
- **必备顶层字段（`C-01 = A`）**：`schemaVersion`（`"1.0.0"`）、`scanId`、`collectedAtUtc`、`timeZoneId`、`computerName`、`applicationVersion`、`collectorVersion`、`collectionCompleteness`、`deviceCatalog`、`categories`（每项含 `durationMs`、`queryParameters`、三轴状态与 `childFailureSummary`）。
- **UTF-8 与 JSON 契约**：PowerShell 子进程标准输出强制 UTF-8 无 BOM（同时显式处理 Windows PowerShell 5.1 与 PowerShell 7 编码差异）；`System.Text.Json` 统一 `JsonNamingPolicy.CamelCase` 与 Schema v1 枚举序列化规则；**必须通过中文往返序列化与反序列化兼容性测试实测字节结果**。

---

## 4. 双阶段执行调度与交付验收规范

遵循已确认的《TASK-0001｜阶段 B 前期协作策略调整与开发调度任务书（ChatGPT 修订版）》及最终补充条款：

### 4.1 阶段 B-Pre：Gemini 预备代码包交付与 ChatGPT 静态审查
待本任务书通过 ChatGPT 审查且项目负责人发出**正式编码授权**后，Google Gemini 生成唯一压缩包 **`TASK-0001_StageB_PreCode_Draft_NotRun.zip`**，由项目负责人直接上传 ChatGPT 对话进行静态审查（无需为中转强推 GitHub）：
- **包内结构**：
  1. 完整正式工程目录树（根目录 `WinDeviceInspector.sln` + 6 个项目 + `Directory.Build.props` + `.editorconfig` + `app.manifest`）。
  2. 根目录 **`PRECODE_MANIFEST.md`**：强制包含 **8 列字段**（`文件路径`、`文件名称`、`文件类型`、`文件大小(字节)`、`SHA-256`、`对应模块`、`验证状态`、`备注`）。
  3. 根目录 **`SHA256SUMS.txt`**：全量文件标准 `sha256  relative/path` 校验表，可供脚本一键核验。
- **`Not run` 强制声明要求**：
  - 凡涉及 `dotnet build`、`dotnet test`、PowerShell 7/5.1 真机采集、WPF 启动与交互的条目，一律如实标注 **`Not run`**，严禁将 Linux 沙盒静态检查冒充为 Windows 编译或运行通过。
- **Phase 1 xUnit 单元测试强制覆盖清单**：
  1. `WinDeviceInspector.Core.Tests`：独立硬编码 49 格 `oplus()` 断言、343 组三元组代数检验、`ChildFailureSummary` 约束 A–E、R16 `Skipped` 负向 JSON 反例、L2–L4 多层递归扁平一致性、245 域规范化 + 双入口 5 字段幂等 + `OriginalDataValidityStatus` 保留 + `Warnings` 去重、R16 `PureCtx(v)` 23 项谓词与 `P1..P24` 无重叠/无空洞/边界冲突测试、中文 UTF-8 往返与 JSON 反序列化兼容测试、扫描确认取消门禁、导出确认取消门禁、临时目录本地历史原子读写与损坏容错测试。
  2. `WinDeviceInspector.Collectors.Tests`：`IPowerShellRunner` 离线桩测试（**至少覆盖全部 9 种场景**：正常退出、超时、非零退出码、`PermissionDenied`、`Unavailable`、`CancellationToken` 取消、输出为空、输出包含中文、PowerShell 单对象与数组输出差异）、只读安全红线静态扫描测试、`app.manifest` `asInvoker` 静态断言测试，以及 Windows 11 双版本（PS 7 & PS 5.1）真机集成测试。

### 4.2 阶段 B-R1：Antigravity Windows 11 真机编译、有限纠错与实测验收
仅在 Gemini 预备代码包通过 ChatGPT 静态审查并获得项目负责人真机实施授权后，由 Antigravity 在本地 Windows 11 x64 环境于专用分支 **`delivery/TASK-0001-StageB-R1`** 执行：
1. **必跑验证命令与项目**：
   - 环境与编译：`dotnet --info`、`dotnet build .\WinDeviceInspector.sln -c Release`
   - 单元测试：`dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`
   - PowerShell 双版本实测：分别实测 **PowerShell 7（`pwsh.exe`）** 与 **Windows PowerShell 5.1（`powershell.exe`）** 只读采集、UTF-8 中文输出与超时取消。
   - WPF 实机交互验证：应用启动无自动扫描 → 空状态首页 → 点击扫描弹出确认框 → 点取消零子进程启动 → 点确认执行扫描并展示结果与完整性 → 本地历史保存与重新打开无新扫描 → 原始 JSON 导出先弹敏感度警告 → 点取消不弹保存框不写文件 → 点确认成功导出原始 JSON。
2. **必交真机证据（8 类）**：SDK 信息、编译完整日志、单测完整日志、PS 7 & PS 5.1 实测输出、WPF 交互验证记录、已知问题、有限修复记录、最终 Git Commit SHA（未运行项仍标 `Not run`）。
3. **Antigravity 有限纠错边界（严格执行）**：
   - 允许直接修复：缺失 `using`、可空引用注解、XAML 绑定小笔误、不改架构的 NuGet 版本适配、PS 5.1/7 输出判空容错、局部编译与资源释放小问题。
   - 预警暂停阈值：累计改动 **> 10 个文件** 或非自动生成代码净变更 **> 150 行** 时必须暂停并向 ChatGPT 提交说明。
   - **绝对停止条件（0 行容忍）**：严禁自行修改 `Core` 状态转移、`oplus()` 全序、`ChildFailureSummary` 约束 A–E、Schema v1 字段、17 条安全红线、测试断言删减/弱化、`C-02` 依赖拓扑或其他冻结契约；触及即回退 Gemini 与 ChatGPT 重评。

### 4.3 最终验收标准
只有同时满足：(1) `delivery/TASK-0001-StageB-R1` 全部真实编译、单测、PS 7/5.1 与 WPF 实测通过且无安全红线违规；(2) ChatGPT 出具阶段 B 独立审查通过回执；(3) 项目负责人最终确认，阶段 B 方可标记为“验收通过”并进入归档。
