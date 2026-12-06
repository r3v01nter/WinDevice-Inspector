# TASK-0004 架构差异与影响评估（`TASK-0004-Architecture-Impact.md`）

- **对比基线**：旧 R4 规划（Stage B/C-R4）& 当前 Stage E 代码基线（`3d68eac6`） vs `TASK-0004` V1 总任务书要求。

## 一、核心架构差异矩阵

| 维度 | 旧 R4 / 当前 Stage E 现状 | TASK-0004 V1 当前要求 | 架构影响级别 | 推荐处理方案 |
| :--- | :--- | :--- | :---: | :--- |
| **1. 报告章节数与语言排版** | 当前 `BilingualTxtReportGenerator.cs` 为**固定 14 章、单语切换**（生成纯中文 TXT **或** 纯英文 TXT） | **一份中英文并列、固定 15 章、可 Ctrl+F 的 TXT 文件**（UTF-8 BOM + CRLF + 统一对象编号 + 目录索引） | **高（需拍板 D1）** | 保持统一内部快照模型 `DiagnosticScanSnapshot` 作为唯一事实源；将主渲染器升级为固定 15 章中英文并列输出（待核对 `docs/完整设备诊断与报告导出需求.md` 第 15 章官方定义），原单语渲染能力可退为可选模式或移除 |
| **2. 报告导出格式范围** | 旧 R4 含 JSON/XLSX/HTML/ZIP 四件套；Stage D/E 已收口为纯 TXT | 首版**仅交付 TXT**，严禁擅自加入 XLSX/HTML/ZIP/PDF；JSON 如用于内部持久化/测试交换须说明用户可见性与必要性 | **中（需拍板 D3）** | 首版用户可见导出文件**仅限 `.txt`**；若启用本地扫描历史，仅在隐藏/专用内部目录以只读元数据索引或内部 JSON 缓存（用户默认只看 TXT，不把 JSON 作为交付报告） |
| **3. 统一对象编号与跨章引用** | Stage E 无全局对象 ID，各章节独立列出条目 | 统一对象编号（如 `GPU-01`、`DISK-01`、`VOL-01`、`NIC-01`、`PNP-0001`、`EVT-0001`）与跨章节引用（如磁盘↔卷↔BitLocker↔事件） | **中高** | 在 `WinDeviceInspector.Core` 增加确定性 `ObjectIdRegistry`，在采集完成后、渲染前一次性分配，确保跨章节引用 100% 一致且可 Ctrl+F 跳转 |
| **4. 采集状态枚举对齐** | 当前 `CollectionItemStatus` 有 7 态（`Success`, `PartialSuccess`, `Failed`, `AccessDenied`, `Unsupported`, `NotFound`, `NotExecuted`） | 要求 8 态：`Success`, `Partial`, `PermissionDenied`, `Unsupported`, `Unavailable`, `Failed`, `NotFound`, `NotRun/Skipped`，且严格与设备自身状态分离 | **中** | 在 `Core` 统一扩展并补齐 `Unavailable`（设备/驱动未暴露）与 `NotRun/Skipped` 语义映射，确保所有新旧采集器使用同一枚举 |
| **5. 权限与 UAC 行为** | 当前便携版以 `asInvoker` 启动，检测权限后提示 | **默认请求管理员权限**，拒绝 UAC 后可降级普通用户继续运行并记录权限缺口 | **高（需拍板 D2）** | Windows `requireAdministrator` 清单在用户点击“否”时会直接终止进程无法降级！若要支持“默认请求提权 + 拒绝 UAC 降级”，必须保持 `asInvoker` 清单并在启动时主动拉起 `runas` 自提权，捕获 `ERROR_CANCELLED (1223)` 后平滑降级普通用户并标记 `UacDeclinedStandardUser` |
| **6. 技术采集路线** | Stage B 曾考虑 PowerShell；Stage D/E 已全面转向纯 .NET 10 Win32 P/Invoke + COM + 线程隔离 CIM | 优先 Windows 原生接口、无第三方监控软件、无内核驱动、离线便携 | **低（已对齐）** | 继续坚持纯 .NET 原生 Win32/COM/CIM/`EventLogReader` 路线（零外部进程启动开销、抗 PowerShell 执行策略干扰、完全离线便携） |
| **7. 隐私脱敏与 TASK-0003 门禁** | 当前仅在外部 Python 脚本验证脱敏；App 内无脱敏与分享副本导出 | 原始证据与分享副本严格隔离、导出前用户确认；TASK-0003 IPv6 脱敏通过前必须关闭或标 `NOT VERIFIED` | **高（需拍板 D4）** | 在 `Core`/`Persistence` 建立 `IReportRedactionService` 隔离接口与 `RedactionPolicy`；基础版本默认关闭自动 IPv6 脱敏（或显式标注 `IPv6 Redaction: NOT VERIFIED - Disabled Pending TASK-0003`），原始报告永不被覆盖 |
| **8. 工程拓扑与 Persistence 边界** | 6 源码项目 + 3 测试项目，`Persistence` 独立且零引用 `Collectors`/`Engine` | 不擅自改变 solution 位置或 `Persistence` 项目决策 | **低（严格保留）** | **100% 保留现有 6+3 项目拓扑**，不新增多余 `.csproj`，不破坏 `Persistence` 独立边界 |
| **9. 传感器与电气供电边界** | Stage E 已禁测 PSU 纹波/功耗/实时温度 | 明确不做 CPU/GPU 实时温/功/频/扇监控；SMART 区分“设备报告值”与“校准测量值” | **低（已对齐）** | 在 WP-D SMART 输出中显式标注 `SourceType = DeviceReportedRawValue (Uncalibrated)` |

## 二、对现有代码库的具体改造点（不推倒重写）

- **`WinDeviceInspector.Core`**：扩展统一契约（`ObjectIdRegistry`、补齐 `Unavailable` 状态、新增 WP-D/E/F 的不可变 DTO、新增 `IReportRedactionService` 与 `ISafeLogger` 抽象）。
- **`WinDeviceInspector.Engine`**：升级调度器支持可控并发度（`SemaphoreSlim`）+ 仍保持单模块独立超时与取消隔离 + 新增 UAC 降级上下文传递。
- **`WinDeviceInspector.Collectors`**：保留并增强现有 7 个采集器（WP-B/C/E-Power），新增 5 大采集目录（`Storage/`、`Network/`、`WindowsSystem/`、`Security/`、`Events/`）。
- **`WinDeviceInspector.Reporting.Txt`**：基于统一 `DiagnosticScanSnapshot` 升级为固定 15 章双语并列渲染器 + 统一对象编号索引。
- **`WinDeviceInspector.Persistence`**：保留便携 TXT 落盘，新增 `LocalScanHistoryStore`（只读加载、损坏隔离、不触发扫描）与原始/分享副本目录隔离。
- **`WinDeviceInspector.App`**：增强 WPF 界面（扫描前范围/隐私确认、导航栏、历史查看、关于/设置、启动自提权与拒绝 UAC 降级）。
