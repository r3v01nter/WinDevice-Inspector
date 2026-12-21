# TASK-0004 需求到代码与测试追踪矩阵（`TASK-0004-Requirements-Traceability.md`）

- **依据**：`TASK-0004_基础版本集中开发总任务书_V1.md` 第 4、5、8 节 + 本地已核验 Stage D/E 代码与测试基线（`docs/完整设备诊断与报告导出需求.md` 细粒度 15 章条款待在线/上传核对后在阶段 1 补全精确条款号）。
- **状态图例**：`[已实现+真机验证]` / `[部分实现]` / `[未实现]` / `[门禁冻结]`。

## 一、核心需求到工作包、现有代码与测试映射

| 需求域 | TASK-0004 核心要求 | 归属工作包 | 现有代码映射 | 现有测试映射 | 当前状态 | 主要缺口 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| 桌面程序与交互 | 启动/关闭、扫描范围确认、全面/专项扫描、导航、设置/关于 | WP-A | `MainWindow.xaml`、`MainViewModel.cs` | 手工真机启动通过 | `[部分实现]` | 缺扫描前范围与敏感提示弹窗、导航/设置/关于页、历史页 |
| 调度与容错 | 并行调度、进度、取消、单模块超时、故障隔离 | WP-A | `ScanEngine.cs` | `ScanEngineTimeoutAndCancellationTests.cs` | `[部分实现]` | 缺多模块并发调度压测与取消竞态测试 |
| 权限模型 | 默认请求管理员权限、拒绝 UAC 降级并记录缺口 | WP-A | `app.manifest`（待核对）、`ExecutionPrivilegeLevel` | 无 UAC 拒绝自动化测试 | `[部分实现]` | 需确认默认提权策略（见架构决策 D2）及标准用户/拒绝 UAC 实机闭环 |
| 统一日志 | 统一日志接口、严禁泄露原始敏感数据 | WP-A | 暂无独立无 PII 日志抽象 | 无 | `[未实现]` | 需在 Core/App 建立脱敏安全日志抽象与泄露检测测试 |
| 计算机总览与硬件 | 身份、OS/Build、启动时间、时区、CPU、GPU、主板、芯片组、BIOS、内存、显示器、音频、蓝牙、控制器 | WP-B | `BasicSystemAndHardwareCollector.cs`、`GpuInfoCollector.cs`、`DisplayInfoCollector.cs`、`AudioDevicesAndEndpointsCollector.cs` | `StageECollectorsTests.cs`、`StageEAuditRegressionTests.cs` | `[部分实现]` (~65%) | 缺启动时间、内存 DIMM 插槽明细、芯片组摘要、蓝牙摘要、字段级来源/状态细分 |
| PnP、拓扑与驱动 | 全量枚举、当前/隐藏/断开/虚拟分类、VID/PID、ProblemCode、Location Paths、驱动 INF/服务/签名、防重复计数 | WP-C | `PnpDevicesAndDriversCollector.cs`、`UsbTopologyCollector.cs`、`NativeCfgMgr32Client.cs` | `StageECollectorsTests.cs`、`StageEAuditRegressionTests.cs` | `[部分实现]` (~60%) | 缺 4 类设备显式分类、Location Paths、驱动 INF/服务/签名字段、严格跨节点去重测试 |
| 存储与磁盘管理 | 物理磁盘/接口/协议、SMART/NVMe SMART、GPT/MBR 分区（EFI/MSR/恢复/隐藏/未分配）、卷/文件系统/挂载点、BitLocker、四层状态分离 | WP-D | **无**（Ch07 当前标记 `NotExecuted`） | **无** | `[未实现]` (0%) | 全新开发：WMI/MSFT_Storage + Win32 `IOCTL_STORAGE_QUERY_PROPERTY` + BitLocker 查询 + USB 桥接/RAID 不可透传处理 |
| 网络与 VPN | 网卡/MAC/驱动、IPv4/IPv6/DNS/DHCP/网关/路由/指标、系统/WinHTTP 代理、TCP/UDP 连接与监听端口+PID/进程、VPN 当前连接/节点/DNS/路由+近期少量失败 | WP-E | **无**（Ch09 当前标记 `NotExecuted`） | **无** | `[未实现]` (0%) | 全新开发：IP Helper API (`GetAdaptersAddresses`/`GetExtendedTcpTable`/`GetExtendedUdpTable`) + WinHTTP/注册表代理 + RAS/VPN 状态与定向事件 |
| Windows 系统设置 | 地区/语言/时间/时区/显示设置、版本/Build/补丁、关键服务状态与启动类型、诊断相关策略 | WP-E | **无**（Ch10 当前标记 `NotExecuted`） | **无** | `[未实现]` (0%) | 全新开发：只读注册表/SCM 服务枚举/QFE 补丁只读查询 |
| 电源管理 | 电源计划、AC/DC 与电池、处理器最小/最大状态、睡眠/休眠/快速启动、USB 选择性暂停、PCIe 链路电源、硬盘关闭时间 | WP-E | `PowerAndBatteryCollector.cs`、`NativePowerClient.cs` | `StageECollectorsTests.cs`、`StageEAuditRegressionTests.cs` | `[部分实现]` (~45%) | 已有电源方案与电池；缺处理器百分比、快速启动、USB 暂停、PCIe ASPM、硬盘休眠等子项设置只读读取 |
| Windows 安全 | Defender 与病毒库、防火墙配置、TPM、Secure Boot、BitLocker、UAC、内核隔离/HVCI、安全中心服务 | WP-E | **无**（Ch12 当前标记 `NotExecuted`） | **无** | `[未实现]` (0%) | 全新开发：只读 SecurityCenter2/MSFT_MpComputerStatus/TPM/注册表/防火墙只读 API |
| 定向事件与错误证据 | 7 类定向近期事件（磁盘/PnP/网络/VPN 失败/启动关机 BugCheck WHEA/Defender 防火墙/Windows Update），区分无记录/不可用/拒绝/失败 | WP-F | **无**（Ch13 当前标记 `NotExecuted`） | **无** | `[未实现]` (0%) | 全新开发：`EventLogReader` 定向 XPath 时间窗口查询 + 上限截断 + 4 态区分 |
| 15 章双语 TXT 报告 | 固定 15 章中英文并列、统一对象编号、跨章引用、目录索引、Ctrl+F 关键词、UTF-8 BOM、CRLF、8 态采集状态 | WP-G | `BilingualTxtReportGenerator.cs`（当前 14 章单语） | `TxtAndPortableStoreTests.cs` | `[部分实现]` (~40%) | 需从 14 章单语重构/扩展为 15 章并列双语 + 统一对象 ID + 目录与关键词 |
| 隐私与脱敏隔离 | 原始与分享副本隔离、不静默覆盖、导出前敏感确认、TASK-0003 IPv6 独立门禁 | WP-G | 独立 Python 脚本（R6）；C# 侧暂无脱敏隔离接口 | Python 13 组（R6）；C# 侧无 | `[门禁冻结]` | C# 侧建隔离接口与导出确认；IPv6 自动脱敏保持关闭/标记 `NOT VERIFIED` 直至 TASK-0003 独立通过 |
| 本地扫描历史 | 保存/只读读取不触发新扫描、损坏记录隔离、删除不触发扫描 | WP-G | `PortableReportStore.cs`（仅写 TXT，无历史索引） | `TxtAndPortableStoreTests.cs` | `[部分实现]` (~20%) | 需架构决策 D3 确认本地历史存储介质与便携约束后再实现 |
| 集成与真机验证 | 16 类测试矩阵（含 U 盘便携、管理员/普通/拒绝 UAC、离线） | WP-H | 39 个 xUnit 测试 | 39/39 通过（仅覆盖现有 7 模块） | `[部分实现]` (~25%) | 需补齐至 ~140+ 自动化测试及 Antigravity Win11 全场景真机矩阵 |
