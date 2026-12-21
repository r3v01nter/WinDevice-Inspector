# TASK-0004 六倍工作量重算与执行批次规划 V3（`TASK-0004-Workload-Plan-V3.md`）

- **版本**：V3（保留 V1、V2 原文件不覆盖）
- **生成日期**：`2026-12-06`
- **依据基线**：`delivery/TASK-0003-StageE-Expanded` @ `521249b6670f3d3732ef5d2d831f4f3453ed753a`
- **核心修正**：(1) 将 `WP-A` 拆分为 `WP-A-Core` 与 `WP-A-UI`，消除依赖环；(2) 为全部 9 个工作包补齐依赖、文件所有权、测试场景、验证门槛、回退点与**有效工程时间区间（小时）及置信度**；(3) 给出“六倍”的精确参照基线与 5 小时连续工作周期可执行排程（绝不承诺具体额度百分比，绝不以文件数/测试数作为验收标准）。

## 一、“六倍工作量”参照基线定义

- **1.0x 普通任务参照基线**：以 Stage E 单个采集模块任务为 1.0x（即：1 个中等复杂度采集模块 + 对应 DTO 扩展 + 5–8 个单元测试 + 报告单节适配，典型有效工程量约 **1.5–2.5 小时**）。
- **6.0x 高吞吐批次定义**：在阶段 1 冻结 `Core` 公共契约与文件所有权后，单个连续工作周期并行交付 **4–5 个互不冲突的完整工作包**（涵盖实现、异常路径测试、契约集成与交付打包，典型有效工程量约 **10–14 小时等价产出**）。其可并行性来源于：WP-B/C、WP-D、WP-E1、WP-E2、WP-F、WP-G 仅消费冻结后的 `Core` 契约，各自写入隔离目录，互不争抢同一核心文件。

## 二、WP-A-Core / WP-A-UI 与 WP-B ~ WP-H 完整工作包评估表

| WP | 已有能力 | 真正剩余工作 | 依赖 DTO/接口 | 目录与文件所有权 | 预计源码/测试文件范围 | 必须验证（构建/单测/真机） | 交付验收标准 | 风险与回退点 | 有效工程时间区间与置信度 |
| :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- | :--- |
| **WP-A-Core** | `ScanEngine`（取消/超时/隔离）、`ScanSnapshotModels` | 8 态枚举迁移、`ObjectIdRegistry`、`ElevationAttemptResult` 入快照、可控并发调度、`ISafeLogger` 无 PII 抽象 | 无（最底层契约） | `Core/**`、`Engine/ScanEngine.cs`、`Core.Tests/**` | 源码 6–9；测试 3–5 | `dotnet build/test` + 并发取消/超时/UAC 快照传递单测 | 契约零警告编译、旧 39 测全绿 + 新契约全绿 | 改动面波及全解；回退点：阶段 1 独立提交 | **3–5 h**（置信度：高） |
| **WP-A-UI** | `ElevationBootstrapper`、`MainWindow`（含 `ConfirmScanAsync`）、`MainViewModel`（含 `ElevationBanner`） | 补扫描前范围明细与敏感信息导出确认弹窗、导航/历史/设置/关于页、将 `_elevationResult` 传入 `ScanEngine`、补 UAC 逻辑单测 | 依赖 `WP-A-Core` + `WP-G` 历史/导出接口 | `App/**` | 源码 5–8；测试 1–2（ViewModel/UAC 逻辑） | `dotnet build/test` + Win11 真机（管理员/拒绝 UAC/标准账户） | UI 正确呈现 15 章进度、历史不触发新扫描、UAC 降级进入报告 | WPF 绑定与多线程 UI 调度；回退点：保留原简化 `MainWindow` | **3–5 h**（置信度：中高；依赖 Q2 历史交互） |
| **WP-B** | Ch01/02/03/04/05/09 基础与 GPU/显示/音频采集器 | 补 Ch01 启动时间/芯片组/蓝牙摘要、Ch02/04 缺失字段与 UEFI、Ch05 DIMM 明细、接入 `SYS/CPU/GPU/MB/RAM/DEV` 对象 ID | 依赖 `WP-A-Core` | `Collectors/{SystemInfo,Gpu,Display,Audio}/`、`Collectors.Tests/Hardware*` | 源码 5–8；测试 2–3 | `dotnet build/test` + Win11 真机核对 DIMM/UEFI/EDID | 缺失字段诚实标 `Unavailable`，新增 CPU/MB/RAM 单测全绿 | OEM SMBIOS 空白；回退点：按子目录独立回退 | **3–4.5 h**（置信度：高） |
| **WP-C** | `PnpDevicesAndDriversCollector`（含 `LocationPaths`/`InfName`/`Service`）、`UsbTopologyCollector` | 拆分独立 Ch07 `Drivers` 模型与签名字段、补虚拟/逻辑 PnP 显式分类、跨节点防重计数、接入 `DEV`/`DRV` 跨章引用 | 依赖 `WP-A-Core` | `Collectors/{Pnp,Usb,Drivers}/`、`Collectors.Tests/Pnp*`、`Drivers*` | 源码 4–6；测试 2–3 | `dotnet build/test` + Win11 与设备管理器交叉核对 | Ch06/Ch07 独立清晰、隐藏/断开不判故障、零重复计数 | 驱动签名查询在部分驱动上 `Unavailable`；回退点：独立目录 | **3–4.5 h**（置信度：高） |
| **WP-D** | 无（0%） | 物理磁盘/接口/协议、SMART/NVMe SMART（标明设备报告未校准）、GPT/MBR 全类型分区、卷/FS/挂载点、BitLocker、四层状态分离、`DISK` 主/子编号 | 依赖 `WP-A-Core` | `Collectors/Storage/`、`Collectors.Tests/Storage*` | 源码 5–8；测试 2–4 | `dotnet build/test` + Win11 真机（管理员/普通用户 + U 盘） | 四层状态分离、USB 桥接/RAID 诚实标 `Unsupported`/`Unavailable` | NVMe IOCTL 结构对齐与权限差异；回退点：独立 `Storage/` | **5–8 h**（置信度：中；真机 IOCTL 不确定性高） |
| **WP-E1** | 无（0%） | 网卡/MAC/IPv4/IPv6/DNS/DHCP/路由/指标、系统/WinHTTP 代理、TCP/UDP 连接与端口+PID/进程、VPN 当前连接/节点与近期失败、`NET` 编号 | 依赖 `WP-A-Core` | `Collectors/Network/`、`Collectors.Tests/Network*` | 源码 6–9；测试 2–4 | `dotnet build/test` + Win11 真机（有线/Wi-Fi/离线/VPN） | 只读不抓包不扫外网；进程路径受限标 `PermissionDenied` | P/Invoke IP Helper 结构与 VPN 客户端差异；回退点：独立 `Network/` | **6–9 h**（置信度：中；P/Invoke 与真机环境依赖高） |
| **WP-E2** | Ch12 电源方案与电池基础（`NativePowerClient`） | Ch11 Windows 设置/补丁/服务/策略、Ch12 补 5 类电源子项、Ch13 Defender/防火墙/TPM/SecureBoot/BitLocker/UAC/HVCI、`WIN`/`PWR`/`SEC` 编号 | 依赖 `WP-A-Core` | `Collectors/{WindowsSystem,Power,Security}/`、`Collectors.Tests/SysPowerSec*` | 源码 6–9；测试 3–4 | `dotnet build/test` + Win11 真机（管理员/标准用户） | 不读恢复密钥/凭据、禁测 PSU 纹波、受限项标 `PermissionDenied` | TPM/HVCI/安全中心在不同 SKU 上行为差异；回退点：按子目录独立回退 | **5–8 h**（置信度：中高） |
| **WP-F** | 无（0%） | 7 类定向近期事件 `EventLogReader` XPath 查询、时间窗与条数上限、4 态分离（无记录/不可用/拒绝/失败）、`EVT` 编号 | 依赖 `WP-A-Core` | `Collectors/Events/`、`Collectors.Tests/Events*` | 源码 3–5；测试 2–3 | `dotnet build/test` + Win11 真机（管理员/普通用户） | 不导全量日志、不推断因果、多行消息安全转义 | Security 等通道权限拒绝；回退点：独立 `Events/` | **3–5 h**（置信度：高） |
| **WP-G** | 14 章单语 TXT、`PortableReportStore` | 固定 15 章中英文并列 TXT + 目录/Ctrl+F + 官方 13 前缀对象 ID、原始/分享隔离接口（IPv6 脱敏锁定关闭/标 `NOT VERIFIED`）、本地历史（待 Q2） | 依赖 `WP-A-Core`（及 Q2 拍板） | `Reporting.Txt/**`、`Persistence/**`、`ReportingAndPersistence.Tests/**` | 源码 6–10；测试 3–5 | `dotnet build/test` + UTF-8 BOM/CRLF/15 章/多行消息/损坏历史单测 | 原始永不被覆盖、分享副本隔离、历史读取不触发扫描 | 15 章字段体量大、排版对齐；回退点：保留原生成器备份至替换通过 | **5–7.5 h**（置信度：高） |
| **WP-H** | 39 个历史 xUnit 测试（旧提交） | 补齐 16 类测试矩阵（全量单元 + 集成测试）+ Antigravity 独立 Win11 验证机真机实测、缺陷修复与 7 项结构化证据回执 | 依赖全部源码包 | `tests/**`、`stageF_or_task0004_docs/**` | 测试贯穿各包；真机证据包 1 套 | 独立验证机 Release 构建 + 全量 `dotnet test` + 16 类真机矩阵 | 0 Warn/Err、单测 100% 通过、Synthetic 与真机严格分标 | 真机环境权限/硬件差异；回退点：按缺陷分级定点修复 | **4–7 h**（置信度：中；依赖真机暴露缺陷数） |

## 三、三档执行批次方案（保守 / 推荐六倍 / 激进）

1. **保守方案（4 批次，最低编译风险）**：
   - B1：`WP-A-Core` + `WP-B` + `WP-C` + `WP-D`（约 14–22 h 工程量）→ 验证机编译+单测绿灯；
   - B2：`WP-E1` + `WP-E2` + `WP-F`（约 14–22 h）→ 验证机编译+单测绿灯；
   - B3：`WP-G` + `WP-A-UI` + 集成测试（约 8–12.5 h）→ 验证机编译+全量单测绿灯；
   - B4：`WP-H` Win11 16 类真机矩阵验证与缺陷收口。
2. **推荐六倍方案（3 批次，吞吐与风险最佳平衡）**：
   - **B1（地基 + 硬件/PnP/驱动/存储/事件，~5–6x）**：`WP-A-Core` + `WP-B` + `WP-C` + `WP-D` + `WP-F` + 配套单测 → 验证机 1 次构建+单测绿灯；
   - **B2（网络/系统/电源/安全 + 15 章报告/历史/隐私隔离 + UI 联调，~5–6x）**：`WP-E1` + `WP-E2` + `WP-G` + `WP-A-UI` + 全量集成测试 → 验证机 1 次构建+全量单测绿灯；
   - **B3（真机收口）**：`WP-H` 独立 Win11 验证机 16 类真机矩阵验证、集中修 Bug 与发布基础版。
3. **激进方案（2 批次，极限单周期推进）**：
   - B1：一次性生成 `WP-A-Core` + `WP-B` + `WP-C` + `WP-D` + `WP-E1` + `WP-E2` + `WP-F` + `WP-G` 全量代码与单测（**风险声明**：无沙盒 `.NET 10` 编译器，B1 仅能达到“代码完成”态，尚未构建/测试/真机验证）；
   - B2：由验证机暴露全部编译与集成问题后集中修复、联调 `WP-A-UI` 并执行 `WP-H` 真机验证（返工不确定性高）。

## 四、单个连续 5 小时工作周期推荐排程（以交付单元与质量为准，不承诺额度百分比）

在负责人批准进入编码后，首个连续 5 小时周期建议按**推荐六倍方案的 B1** 执行：
- **第 0.0–1.0 h（串行锁定）**：落地 `WP-A-Core`（8 态枚举迁移、`ObjectIdRegistry`、`ElevationAttemptResult` 入快照、并发调度、`ISafeLogger`）与对应 Core 单测。
- **第 1.0–4.0 h（并行高吞吐交付）**：并行完成 `WP-B`（Ch01/02/04/05 补齐）、`WP-C`（Ch06 深化 + Ch07 独立驱动）、`WP-D`（Ch08 存储/SMART/分区/BitLocker 全量）、`WP-F`（Ch14 7 类定向事件全量）及全部模块级合成单测。
- **第 4.0–5.0 h（静态一致性自检 + 打包交接）**：交叉核查全部命名空间、DTO 字段、接口签名与 `Persistence` 边界，输出单一干净 `.zip` 交由 Antigravity 在独立 Win11 验证机跑 `dotnet build -c Release && dotnet test -c Release`。
- **本周期明确边界**：`WP-E1/E2`、`WP-G`、`WP-A-UI` 留待 B1 验证机绿灯后进入 B2；真实 NVMe IOCTL / BitLocker / EventLog 权限行为需依赖验证机实测（B1 交付物明确标注为“代码与合成单测完成，待验证机构建与真机实测”）。
