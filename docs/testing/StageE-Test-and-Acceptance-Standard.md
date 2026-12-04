# WinDevice-Inspector Stage E 扩展版测试与验收标准

- **文档路径**：`docs/testing/StageE-Test-and-Acceptance-Standard.md`
- **适用任务**：`TASK-0003`（Stage E 扩展版：E01 GPU、E02 PnP 设备与驱动、E03 显示器、E04 音频、E05 USB 拓扑、E06 电源与电池）
- **开发分支**：`delivery/TASK-0003-StageE-Expanded`（基线 `delivery/TASK-0002-StageD-R1 @ 4e341f92cd37e97eb36aa794ce8618da38187434`）
- **最高原则**：采集事实，保留证据，如实呈现，不替数据编故事。
- **执行分工**：Gemini（编码与标准维护）→ Antigravity（Windows 11 真实构建、单测、发布与实机验证）→ ChatGPT（最终独立审计）→ 用户（物理 U 盘与最终验收）。

---

## 一、测试分级体系与记账红线

所有 Stage E 验证项必须按以下 **6 个等级（A–F）** 独立建账，严禁跨级混算，严禁将 `NOT RUN`、`BLOCKED` 或无法验证项计入 `PASS`，严禁以 A/D 级 Mock/Stub 单元测试冒充 C/E 级真实设备验证：

| 等级 | 名称 | 验证目标 | 对应工程/工具 | 记账规则 |
| :---: | :--- | :--- | :--- | :--- |
| **A** | 自动化单元测试 | 单个采集器、错误分类、解析器、报告生成、持久化核心逻辑与边界条件 | `Core.Tests`、`Collectors.Tests`、`ReportingAndPersistence.Tests` | 须标明 Stub/Mock 替身范围 |
| **B** | 集成测试 | `ScanEngine` + 多采集器 + `BilingualTxtReportGenerator` + `PortableReportStore` 完整链路 | `dotnet test` 集成用例 | 验证跨模块容错与端到端产物 |
| **C** | 真实 Windows 环境测试 | 在真实 Windows 11 x64 电脑上验证原生 API（CIM/CfgMgr32/User32/CoreAudio/PowrProf）返回值与真实硬件匹配 | Antigravity 本地 Windows 11 (`10.0.26300`) / 用户主机 | 必须留存真实 TXT 报告与核对证据 |
| **D** | 异常与边界测试 | 权限不足、设备禁用、超时、取消、格式异常、写入失败、只读介质、临时文件残留 | 受控单元测试 + 实机受控异常测试 | 模拟异常须标 `SIMULATED`，不得冒充实机 |
| **E** | 便携发布测试 | `PortableWinX64` Self-contained 单文件 EXE 离线启动、U 盘路径保留与 `Reports\` 写入 | `dotnet publish -p:PublishProfile=PortableWinX64` + 物理 U 盘 | 记录精确字节大小与 SHA-256，不入库 EXE |
| **F** | 回归测试 | 确认 Stage D-R1 既有能力（15+5 项基线测试、防覆盖、BOM/CRLF、UAC 策略）零退化 | 全量 `dotnet test` + 既有基线核对 | 既有 20 项测试必须 100% 保持通过 |

### 单项测试 8 要素强制规范
每条测试案例在执行与回执时必须具备完整 8 要素：**① 测试目的、② 测试环境与前置条件、③ 具体执行步骤/命令、④ 预期结果、⑤ 客观通过条件、⑥ 客观失败条件、⑦ 应保留原始证据、⑧ 无法执行时的记录方式（`NOT RUN` / `BLOCKED` / `N/A` + 具体原因）**。

---

## 二、六大诊断模块独立测试矩阵（E01–E06）

> 说明：每个模块均按 14 类标准场景逐项定义；凡受平台或模块语义限制不适用的场景，明确标记 `N/A` 及技术原因，绝不伪造。

### 2.1 E01：GPU 显卡信息与驱动（`GpuInfoCollector` / `gpu_info` / Ch03）
- **数据源**：CIMv2（`Win32_VideoController`、`Win32_PnPSignedDriver`）+ `cfgmgr32.dll`（`NativeCfgMgr32Client`）。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E01-01 | 正常读取 | A/C | 实机运行全面扫描 + `E01_GpuCollector_Distinguishes_Physical_And_Virtual_Adapters_And_Parses_Pci_Ids` | 状态 `Success`；读取真实显卡名称、厂商、`PNPDeviceID`、PCI `VEN/DEV/SUBSYS/REV`、驱动版本/日期/INF、`ProblemCode` | 字段硬编码、状态错标或未采集到已安装显卡 | 实机 TXT Ch03 + 设备管理器截图对比 |
| E01-02 | 多设备并存（含虚拟显卡） | A/C | Stub 构造物理 RTX 4070 + Parsec 虚拟适配器；或核显+独显实机 | `PhysicalAdapterCount=1, VirtualAdapterCount=1`；虚拟适配器 `IsVirtualAdapter=true` 且不误报为物理显卡 | 虚拟适配器被归为物理显卡，或只输出第 1 块显卡 | 单测日志 / 多卡实机报告 |
| E01-03 | 设备不存在 / 空数据 | A/D | Stub 返回 0 行 `Win32_VideoController` | 状态 `NotFound`（绝非 `Success`），`Adapters.Length == 0` | 返回 `Success` 或抛出未捕获异常 | 单测断言日志 |
| E01-04 | 设备被禁用 | D | Stub 构造 `ConfigManagerErrorCode=22` | 如实保留 `ProblemCode=22` 与原始状态，不自动宣称硬件损坏 | 丢弃 `ProblemCode` 或擅自标注“硬件故障” | 单测断言日志 |
| E01-05 | 设备/驱动异常 | D | Stub 构造 `ConfigManagerErrorCode=43` | 完整保留 `ProblemCode=43` 与 `DeviceStatusRaw` | 将异常设备显示为正常 | 单测断言日志 |
| E01-06 | 部分字段成功/部分失败 | A/D | `Win32_VideoController` 成功、`Win32_PnPSignedDriver` 抛异常 | 状态 `PartialSuccess`，保留已采集显卡基本信息并记录 `CIM_DRIVER_FAILED` 原始错误 | 因驱动表失败丢弃整块显卡数据 | 单测日志 + 错误明细 |
| E01-07 | API 不支持 | D | Stub 抛 `PlatformNotSupportedException` | 状态映射为 `Unsupported`，保留原始异常与消息 | 误标为 `Success` 或 `NotFound` | 单测日志 |
| E01-08 | 权限不足 | A/D | `E01_GpuCollector_AccessDenied_Returns_AccessDenied_And_Preserves_Raw_Error` | 状态 `AccessDenied`，`Errors` 保留原始 `UnauthorizedAccessException` 消息 | 误标为 `NotFound` 或吞掉异常 | 单测日志 |
| E01-09 | 查询超时 | A/D | `ScanEngine` 注入超时阻塞 GPU 采集器 | 状态 `Failed`，`ErrorCode=MODULE_TIMEOUT_DETACHED`（如未退出），记录耗时并继续后续模块 | 阻塞 UI 或伪装成已取消 | 单测日志 |
| E01-10 | 用户取消 | A/D | 扫描中触发 `CancellationToken` | 抛出 `ScanOperationCanceledException`，如实记录后台线程是否仍在运行 | 后台卡死却宣称已彻底停止 | 单测日志 |
| E01-11 | 扫描期间设备变化 | D | 实机插拔外接/虚拟显示适配器期间触发扫描 | 采集不崩溃，若某次查询失配如实记录部分成功或失败原因 | 进程崩溃或输出拼接错乱数据 | 若无热插拔 GPU 环境，标 `NOT RUN`（缺硬件条件） |
| E01-12 | 格式异常/字段缺失 | A/D | `ConfigManagerErrorCode="invalid_int_should_not_throw"` 或 `PNPDeviceID=null` | 安全解析为 `null`（不抛 `FormatException`），PCI ID 留空并显示 `[未获取到]`/`[NotAvailable]` | 抛出 `FormatException` 或填充假 PCI ID | 单测日志 |
| E01-13 | 父子关系 | N/A | — | **N/A**：GPU 父子总线拓扑统一由 E02 PnP 模块采集与核对，E01 聚焦显示适配器与驱动证据 | — | 记录 `N/A（由 E02 覆盖）` |

### 2.2 E02：PnP 设备与驱动清单（`PnpDevicesAndDriversCollector` / `pnp_devices_drivers` / Ch06.1）
- **数据源**：CIMv2（`Win32_PnPEntity`、`Win32_PnPSignedDriver`）+ `cfgmgr32.dll`（`CM_Locate_DevNodeW`、`CM_Get_Parent`、`CM_Get_DevNode_PropertyW`）。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E02-01 | 正常读取与多设备并存 | A/C | 实机扫描 + `E02_PnpCollector_Separates_Disabled_Present_NonPresent_And_Problem_Devices` | 状态 `Success`，枚举 PCI/USB/ACPI/Audio/Display/Storage/Network/Bluetooth/System 等多类设备，分类计数准确 | 遗漏主要大类或硬编码列表 | 实机 TXT Ch06.1 + `pnputil /enum-devices` 抽样核对 |
| E02-02 | 设备不存在 / 空数据 | A/D | Stub 返回 0 行 `Win32_PnPEntity` | 状态 `NotFound`，`TotalCount=0` | 标为 `Success` | 单测日志 |
| E02-03 | 设备被禁用 | A/D | Stub 构造 `ConfigManagerErrorCode=22` | `IsDisabled=true`、`DisabledCount=1`，且 **`WithProblemCodeCount` 不计入已禁用设备**；报告标注 `[已禁用-不视为硬件故障]` | 将禁用设备计为硬件故障 | 单测日志 + 报告正文片段 |
| E02-04 | 设备异常 / 未启动 | A/D | Stub 构造 `ConfigManagerErrorCode=43` | `WithProblemCodeCount=1`，完整保留 `ProblemCode=43` 与 `DeviceStatusRaw` | 异常设备显示为正常 | 单测日志 |
| E02-05 | 在线 vs 已断开/历史设备 | A/D | Stub 构造 `Present=true` 与 `Present=false` | `PresentCount` 与 `NonPresentCount` 分开计数，不混为一谈 | 历史未连接设备与当前在线设备混淆 | 单测日志 |
| E02-06 | 未知状态 / 字段缺失 | A/D | `Status=null, ConfigManagerErrorCode=null` | `UnknownStatusCount` 递增，绝不默认填 `OK` | 未知状态被标为正常 | 单测日志 |
| E02-07 | 部分成功/部分失败 | A/D | `Win32_PnPEntity` 成功、`Win32_PnPSignedDriver` 失败 | 状态 `PartialSuccess`，保留设备列表并记录 `CIM_PNPDRIVER_FAILED` 错误 | 丢弃已采集 PnP 设备清单 | 单测日志 |
| E02-08 | API 不支持 / 权限不足 | D | Stub 分别抛 `PlatformNotSupportedException` / `UnauthorizedAccessException` | 分别映射为 `Unsupported` / `AccessDenied`，保留原始错误 | 统一吞错或误标 `Failed`/`Success` | 单测日志 |
| E02-09 | 超时 / 用户取消 | A/D | 注入超时与取消令牌 | 超时记 `Failed` + 真实 `ExecutionState`；取消抛 `ScanOperationCanceledException` | 阻塞 UI 或伪装已停止 | 单测日志 |
| E02-10 | 父子关系与 LocationPaths/ContainerId | A/C | 验证 `ParentDeviceInstanceId`、`LocationPaths`、`ContainerId`（存在时保留，缺失时为 `null`） | 存在父节点时如实记录（如 `ACPI\PNP0A08\0`）；缺失时显示 `[未获取到]`/`[NotAvailable]` | 伪造父节点或缺失时崩溃 | 单测日志 + 实机报告抽检 |
| E02-11 | 扫描期间设备插拔变化 | C/D | 实机扫描期间插拔 U 盘/外设 | 程序不崩溃，如实输出采集瞬间设备状态或单节点查询缺失说明 | 崩溃或抛出未处理 COM 异常 | 未现场执行时标 `NOT RUN` |

### 2.3 E03：显示器与显示连接信息（`DisplayInfoCollector` / `display_info` / Ch08.1）
- **数据源**：`user32.dll`（`EnumDisplayDevicesW`、`EnumDisplaySettingsExW`）+ `root\wmi`（`WmiMonitorID`、`WmiMonitorConnectionParams`）。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E03-01 | 正常读取（单/多显示器） | A/C | 实机扫描检查分辨率、刷新率、主显示器、方向、EDID 字段 | 状态 `Success`；当前显示模式与 EDID 分离呈现，与 Windows 显示设置一致 | 混淆当前模式与标称规格，或凭型号猜刷新率 | 实机 TXT Ch08.1 + 显示设置核对 |
| E03-02 | 虚拟显示器区分 | A/C | 存在 RDP/Parsec/Indirect Display 时检查 `IsVirtualDisplay` | `VirtualDisplayCount` 准确统计，标记为虚拟显示器 | 将虚拟显示器误报为物理显示器 | 单测或实机报告 |
| E03-03 | EDID 缺失或不可读取 | A/D | `E03_DisplayCollector_Handles_Missing_Edid_Without_Marking_As_Fault` | 状态仍可为 `Success`，`EdidAvailability=NotAvailable`，附说明“不自动视为显示器故障” | 因 EDID 缺失报错或判定显示器故障 | 单测日志 + 报告正文 |
| E03-04 | 无显示器 / 空数据 | A/D | Stub 返回空显示器集合 | 状态 `NotFound`，`Displays.Length=0` | 标为 `Success` 或编造默认 1920x1080 | 单测日志 |
| E03-05 | 部分成功（WMI 失败、User32 成功） | A/D | `WmiMonitorID` 失败但 `EnumDisplayDevicesW` 返回活动显示器 | 状态 `PartialSuccess`，保留分辨率/刷新率并记录 `WMI_MONITOR_ID_FAILED` | 丢弃已采集活动显示模式 | 单测日志 |
| E03-06 | 权限不足 / API 不支持 / 超时 / 取消 | D | 通过 `IDisplayQueryClient` / `ScanEngine` 注入对应异常与超时 | 状态准确映射，原始错误与耗时完整保留 | 异常丢失或 UI 阻塞 | 单测日志 |
| E03-07 | 物理连接线类型与缩放/HDR 边界 | C/D | 检查 `VideoOutputTechnologyRaw`、`ScalePercent`、`HdrStatus` | 仅输出 API 实际返回枚举；无法可靠读取时标 `[未获取到]`/`NotAvailable`，绝不猜测物理线缆 | 凭显示器名称臆测 HDMI/DP 线缆 | 实机报告 Ch08.1 |
| E03-08 | 父子关系 | N/A | — | **N/A**：显示器 PnP 父子关系由 E02 覆盖，E03 保留显示器 `PnpInstanceId` 供交叉追溯 | — | 记录 `N/A（由 E02 覆盖）` |

### 2.4 E04：音频设备与音频端点（`AudioDevicesAndEndpointsCollector` / `audio_info` / Ch08.2）
- **数据源**：CIMv2（`Win32_SoundDevice`、`Win32_PnPSignedDriver`）+ Core Audio COM（`IMMDeviceEnumerator`、`IMMDevice`、`IPropertyStore`）。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E04-01 | 正常读取（控制器与端点分离） | A/C | 实机扫描检查控制器列表、播放/录音端点、默认播放/录音设备、采样率/位深/声道 | 控制器与逻辑端点分开展示；全程无发声、无麦克风占用提示；附 `NOTE:AUDIO_READONLY_NO_CAPTURE` | 混淆物理声卡与逻辑端点，或触发录音/播放 | 实机 TXT Ch08.2 + Windows 声音设置核对 |
| E04-02 | 端点不存在 / 无音频设备 | A/D | Stub 返回空端点（控制器正常）或全空 | 端点为空不自动认定为驱动故障；全空返回 `NotFound` | 把无端点误判为驱动异常 | 单测日志 |
| E04-03 | 禁用/未插入端点与问题代码 | A/D | 构造 `EndpointState=Disabled/Unplugged` 及控制器 `ProblemCode=22/43` | 原样保留状态与 `ProblemCode`，不自动推断故障 | 将禁用端点标为故障或隐藏 | 单测日志 |
| E04-04 | 部分成功（CoreAudio 失败、CIM 成功） | A/D | `E04_AudioCollector_Separates_Controllers_And_Endpoints_And_Handles_CoreAudio_Error` | 状态 `PartialSuccess`，保留声卡控制器并记录 `COREAUDIO_UNSUPPORTED` 原始错误 | 丢弃已采集控制器或吞掉 COM 异常 | 单测日志 |
| E04-05 | 权限不足 / 超时 / 取消 / COM 释放 | A/D | 检查 `NativeCoreAudioClient` 异常路径与 `finally` `Marshal.ReleaseComObject` | 状态准确、原始错误保留、无 COM 句柄泄漏 | 异常未捕获或缺少 COM 释放 | 代码审查 + 单测日志 |
| E04-06 | 父子关系 | N/A | — | **N/A**：音频设备 PnP 拓扑由 E02 覆盖，E04 侧重控制器与逻辑端点分离 | — | 记录 `N/A（由 E02 覆盖）` |

### 2.5 E05：USB 控制器与设备连接拓扑（`UsbTopologyCollector` / `usb_topology` / Ch06.2）
- **数据源**：CIMv2（`Win32_USBController`、`Win32_USBHub`、`Win32_PnPEntity`）+ `cfgmgr32.dll`（`CM_Get_Parent`、`LocationPaths`）。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E05-01 | 正常读取与三层拓扑 | A/C | 实机扫描 + `E05_UsbTopologyCollector_Builds_Roles_And_Records_Unknown_Parent_Honestly` | 分组输出 `HostControllers`、`Hubs`（RootHub/Hub）、`Devices`；正确解析 `VID/PID/Serial`（存在时）与 `ParentDeviceInstanceId` | 缺失角色分层、或凭名称推断内部 SATA/NVMe | 实机 TXT Ch06.2（应包含测试用物理 U 盘节点） |
| E05-02 | 父子关系缺失 | A/D | Stub 省略设备父节点 | `NodesWithUnknownParent >= 1`，`TopologyRelationNote` 如实标 `ParentUnknown` | 伪造父节点或崩溃 | 单测日志 |
| E05-03 | 空数据 / 部分查询失败 | A/D | 全部 3 类查询失败 vs 其中 1 类失败 | 全失败→`Failed`；部分失败→`PartialSuccess` 并保留已采集节点与错误；全空无错→`NotFound` | 任一查询失败即丢弃其余拓扑 | 单测日志 |
| E05-04 | 禁用 / 异常 / 断开设备 | D | 构造 `ProblemCode=22/43` 与 `Present=false` | 如实记录 `ConnectionState` 与 `ProblemCode` | 把已断开或禁用 USB 标为正常或硬件损坏 | 单测日志 |
| E05-05 | 权限不足 / 超时 / 取消 / 格式异常 | D | 注入权限异常、超时与非标准 `DeviceID` | 不崩溃、准确映射状态、保留原始错误 | 抛出 `FormatException` 或正则崩溃 | 单测日志 |
| E05-06 | 严禁读写与协议臆断 | C/D | 审查 `UsbTopologyCollector` 代码与实机报告 | 仅执行只读查询，附 `NOTE:USB_NO_PROTOCOL_INFERENCE`，无任何磁盘/USB 写入或压测 | 出现对 USB 设备的写操作或桥接协议推断 | 代码审查 + 报告正文 |

### 2.6 E06：Windows 电源配置与电池状态（`PowerAndBatteryCollector` / `power_battery` / Ch11）
- **数据源**：`powrprof.dll`（`PowerGetActiveScheme`、`PowerReadFriendlyName`）+ `kernel32.dll`（`GetSystemPowerStatus`）+ CIMv2 `Win32_Battery` + `root\wmi` `BatteryCycleCount`。

| 编号 | 场景 | 等级 | 执行步骤 / 自动化入口 | 预期结果与客观通过条件 | 客观失败条件 | 应保留证据 / 无法执行记录 |
| :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| E06-01 | 台式机无电池正常读取 | A/C | 实机（台式机 DESKTOP-H8FIMHM）扫描 + `E06_PowerCollector_Desktop_Without_Battery_Returns_Success_With_NotPresent` | 状态 **`Success`**、`BatteryPresence=NotPresent`、`AcDcLineStatus=ACOnline`、读出当前电源计划名称与 GUID、附 `NOTE:DESKTOP_NO_BATTERY` 与 `NOTE:DESKTOP_PSU_UNREADABLE` | 将台式机无电池误判为 `Failed`，或编造 PSU 品牌/功率 | 实机 TXT Ch11 + `powercfg /getactivescheme` 核对 |
| E06-02 | 笔记本有电池读取 | C/D | 在有电池笔记本实机运行（或受控 Stub 构造） | `BatteryPresence=Present`，输出名称、化学类型、设计/满充容量、百分比、状态、循环次数（可得时） | 缺失字段填 0 或虚构值 | 若当前无笔记本实机，C 级标 `NOT RUN`（仅记 A/D 级模拟通过） |
| E06-03 | 部分失败（电源计划成功、CIM 电池失败） | D | `Win32_Battery` 查询失败 | 状态 `PartialSuccess`，保留电源计划与 AC/DC 状态并记录 `CIM_BATTERY_FAILED` | 丢弃已读取电源计划 | 单测日志 |
| E06-04 | 权限不足 / API 不支持 / 超时 / 取消 | D | 注入异常与超时 | 准确映射状态、保留原始错误、不修改任何电源计划 | 调用 `PowerSetActiveScheme` 或吞错 | 代码审查 + 单测日志 |
| E06-05 | 父子设备关系 | N/A | — | **N/A**：电源计划与电池逻辑状态无 PnP 父子拓扑要求（电池 PnP 节点由 E02 覆盖） | — | 记录 `N/A` |

---

## 三、数据真实性与完整性专项验收（8 条红线）

1. **来源真实性**：C 级实机报告中的 GPU、PnP、显示器、音频、USB、电源计划必须与目标 Windows 11 系统原生命令（`powercfg /getactivescheme`、设备管理器、显示设置、声音设置）交叉核对一致。
2. **禁止规格冒充实际值**：显示器当前分辨率/刷新率与 EDID 字段分离；GPU 不以显存或名称推断性能；电源不以电源计划推断 PSU 功率/质量。
3. **零硬编码假数据**：源码 `src/` 下严禁存在占位设备名或模拟回退数据。
4. **失败不伪装正常**：采集失败、权限不足、不支持、未找到、未执行必须输出对应状态，绝不显示 `Success`/`成功`。
5. **空值不虚构**：缺失数值字段输出 `null` → 报告显示 `[未获取到]` / `[NotAvailable]`，绝不填 `0` 或 `"Unknown OK"`。
6. **三要素完整**：每个模块必须记录 `DataSource`、`StartedAtUtc`/`EndedAtUtc`（及 `DurationMs`）与 `Status`。
7. **七态准确区分**：严格使用 `Success` / `PartialSuccess` / `Failed` / `AccessDenied` / `Unsupported` / `NotFound` / `NotExecuted`（外加电池 `NotPresent` 与字段 `NotAvailable`）。
8. **保留部分成功数据**：子查询失败时必须保留同一模块内其他已成功采集的字段并标为 `PartialSuccess`。

---

## 四、错误处理与证据保留验收清单

任意模块发生错误时，`CollectionErrorDetail` 及报告 Ch14 必须保留适用字段：
1. 模块名称与检查项（`ModuleId` + `DataSource`）
2. 错误发生/模块起止时间与耗时（`StartedAtUtc` / `EndedAtUtc` / `DurationMs`）
3. 异常类型（`ExceptionType`）
4. 错误码（`ErrorCode`）
5. `HResult` 与 `NativeErrorCode`（适用时）
6. **未改写的原始错误消息**（`RawErrorMessage`）
7. 数据来源及调用方式（`DataSource`）
8. 执行权限（`Privilege`）
9. 堆栈信息（`StackTrace`，适用时）
10. 实际执行状态（`ExecutionState`：`Completed` / `DetachedBackgroundWorkerStillRunning` / `CooperativelyStoppedAfterTimeout` / `CooperativelyCancelled` / `Faulted`）

**故障隔离要求**：单模块抛出未捕获异常或超时后，`ScanEngine` 必须继续执行后续全部已选模块。

---

## 五、跨模块、报告与持久化专项验收

- **跨模块与引擎（B/D/F 级）**：6 模块全选全面扫描、任意单模块专项扫描、单模块失败不阻断后续模块、多模块并发错误独立记账、超时不伪装后台线程已停止（含 TPL `TaskStatus.Canceled` 解包回归）、取消后资源释放、重复扫描无数据串扰。
- **报告双语与持久化（A/B/C/E/F 级）**：
  - 中文报告：`成功`/`部分成功`/`查询失败`/`未执行`/`无电池（不存在）`/`错误 [...]`/`原始错误消息:` 全中文化，无 `ERROR [`、`RawMessage:`、`NOTE:...` 泄漏；原始硬件名/API/设备 ID/错误原文不翻译。
  - 英文报告：纯英文标签与状态，零中文标签泄漏；原始证据原文保留。
  - 文件编码：UTF-8 with BOM（`EF BB BF`）+ 纯 Windows CRLF（`\r\n`）。
  - 防覆盖与清理：毫秒 + 8 位 ScanId 唯一命名、`overwrite: false`、连续 5 次同名保存零覆盖、主路径 `IOException` 触发备用另存不丢弃扫描结果、异常/取消路径清理残留 `.tmp`。

---

## 六、Antigravity 统一测试执行记录模板

Antigravity 每次执行验证后，必须按以下字段交付台账（严禁把 `NOT RUN` 或 `BLOCKED` 计入 `PASS`）：

| 测试编号 | 等级 (A-F) | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 (`PASS`/`FAIL`/`BLOCKED`/`NOT RUN`/`N/A`) | 失败完整日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| 示例 `E-T02` | F/B | 全量 Release 构建 | Win11 26300 / .NET 10.0.404 | `dotnet build .\WinDeviceInspector.sln -c Release` | Exit 0, 0 Error | （实填） | `NOT RUN` | 无 | — | — | — |

---

## 七、Stage E 验收门槛（三层分级）

### 1. 阻断性必过项（Blocker — 任一项失败则 Stage E 判“未通过”）
1. `dotnet build .\WinDeviceInspector.sln -c Release` 退出码 `0`、`0 Errors`。
2. `dotnet test .\WinDeviceInspector.sln -c Release` 全部自动化测试（含 Stage D-R1 20 项回归 + Stage E 新增 8 项，共 `28/28`）100% 通过。
3. `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64` 退出码 `0`，产出独立 `WinDeviceInspector.exe`（不入库）。
4. E01–E06 六个模块均具备真实 Windows API 采集链路，且在真实 Windows 11 主机成功跑出可核验的真实中文与英文 TXT 报告。
5. 零数据造假、零错误状态映射（禁用不标故障、台式机无电池不标失败、未实现模块标 `NotExecuted`）、零报告静默覆盖、零原始错误篡改。
6. Git 仓库状态与清单/SHA-256 一致，未修改 `main`，未覆盖历史提交。

### 2. 可接受但必须披露的平台限制（Accepted with Disclosure）
1. 台式机无物理电池时，E06 笔记本电池实机项（`E06-02` C 级）标记 `NOT RUN`，仅以 A/D 级自动化测试验证解析逻辑。
2. E01 不含 GPU 实时传感器（温度/功耗/风扇）；E03 Per-Monitor DPI 缩放与 HDR 在无可靠上下文时标 `NotAvailable`；E06 不读取台式机 PSU 品牌/功率/电压质量。
3. 极端卡死 WMI 查询无法被托管取消强制终止，通过 `LongRunning` 隔离并如实记录 `DetachedBackgroundWorkerStillRunning`。

### 3. 可延后至后续阶段的非关键项（Deferred Non-Critical）
1. 物理只读介质另存为弹窗、Process Monitor 零写入审计（可于 Stage I 便携发行总验收统一完成，当前继续诚实标 `NOT RUN`）。
2. Stage F（Ch07 存储/磁盘、Ch09 网络）与 Stage G（Ch10 系统设置、Ch12 安全、Ch13 事件日志）。
