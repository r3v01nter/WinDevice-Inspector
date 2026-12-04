# WinDevice-Inspector Stage E 扩展版测试与验收标准（AUDIT-R1 修订版）

- **文档路径**：`docs/testing/StageE-Test-and-Acceptance-Standard.md`
- **适用任务**：`TASK-0003`（Stage E 扩展版及 `TASK-0003-AUDIT-R1` 修订）
- **开发分支**：`delivery/TASK-0003-StageE-Expanded`
- **最高原则**：采集事实，保留证据，如实呈现，不替数据编故事。

## 一、测试分级体系、隐私红线与统一起算口径

所有测试按 **A–F 六级**独立建账，严禁跨级混算，严禁将 `NOT RUN`、`BLOCKED` 或 `N/A` 计入 `PASS`，严禁以 Mock/Stub 单元测试冒充真实设备验证：

| 等级 | 名称 | 验证性质 | 说明 |
| :---: | :--- | :--- | :--- |
| **A** | 自动化单元测试 | **Mock/Stub 逻辑验证** | 验证单个采集器/错误分类/报告/持久化边界，不代表真机硬件结果 |
| **B** | 集成测试 | **Mock/Stub + 引擎链路** | 验证 `ScanEngine` 跨模块调度、超时隔离与端到端产物 |
| **C** | 真实 Windows 环境测试 | **真实 Windows 11 实机** | 需结合独立原生命令交叉核对并记录原始输出 |
| **D** | 异常与边界测试 | **受控模拟或实机异常** | 模拟项必须明确标注 `Mock/Stub`，不得冒充实机 |
| **E** | 便携发布测试 | **单文件发布与便携运行** | 严格拆分为 6 项独立状态（见第四节），禁止混为一谈 |
| **F** | 回归测试 | **Stage D-R1 既有能力** | 既有 20 项回归测试必须 100% 保持 `PASS` |

### 自动化测试实际数量与组成（与源码 100% 一致）
- **Stage D-R1 回归基线**：`20` 项（`Core.Tests`: 3，`ReportingAndPersistence.Tests`: 10，`Collectors.Tests`: 7）
- **Stage E 初版新增（`ae40bbb`）**：`9` 项（`StageECollectorsTests.cs`: 8，`TxtAndPortableStoreTests.cs`: 1）→ 合计 `29` 项
- **TASK-0003-AUDIT-R1 新增**：`10` 项（`StageEAuditRegressionTests.cs`: 10）→ **当前全量总计 `39` 项**（`Core.Tests`: 3，`ReportingAndPersistence.Tests`: 11，`Collectors.Tests`: 25）

### 公开仓库证据隐私规范（P0）
1. GitHub 仓库为 Public 时，**禁止继续直接提交未经脱敏的真实扫描报告**。
2. 原始报告在本地保留字节完整，不得覆盖或修改；公开提交必须使用**脱敏副本**（覆盖用户目录名、计算机名、设备唯一序列号/ContainerId，保留硬件型号、驱动版本、采集状态与错误码）。
3. 原始报告与脱敏副本分别保存、分别计算 SHA-256。

## 二、六大模块独立测试矩阵（按实际编号与数量映射）

> 各模块实际登记条目数：E01（13 项，含 1 `N/A`）、E02（11 项）、E03（8 项，含 1 `N/A`）、E04（6 项，含 1 `N/A`）、E05（6 项）、E06（5 项，含 1 `N/A`），合计 **49 条矩阵编号**。执行台账须逐条 1-to-1 登记，不得将同一条测试结果重复计数为多个独立通过项。

- **E01 GPU (`E01-01` ~ `E01-13`)**：正常读取(C)、物理/虚拟区分与 PCI 解析(A: `E01_GpuCollector_Distinguishes_Physical_And_Virtual_Adapters_And_Parses_Pci_Ids`)、空数据(A/D)、禁用(D)、驱动异常(D)、次级驱动超时与 Detached 状态(A/D: `E01_Gpu_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed`)、API 不支持(D)、权限不足(A/D: `E01_GpuCollector_AccessDenied_Returns_AccessDenied_And_Preserves_Raw_Error`)、模块超时(A/D)、用户取消(A/D)、扫描期变化(C/D)、格式异常(A/D)、父子关系(`E01-13`: `N/A`，由 E02 覆盖)。
- **E02 PnP (`E02-01` ~ `E02-11`)**：正常读取与多类设备(C)、空数据(A/D)、禁用不计入硬件故障(A/D: `E02_PnpCollector_Separates_Disabled_Present_NonPresent_And_Problem_Devices`)、异常未启动与未知状态严格区分(A/D: `E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted_And_Disabled_Is_Not_HardwareFault`)、在线/未连接分离(A/D)、未知状态(A/D)、次级驱动超时与 Detached 状态(A/D: `E02_Pnp_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed`)、API 不支持/权限不足(D)、超时/取消(A/D)、父子关系与 LocationPaths/ContainerId(A/C)、扫描期插拔(C/D)。
- **E03 Display (`E03-01` ~ `E03-08`)**：正常读取(C)、虚拟显示器区分(A/C)、EDID 缺失不视为故障(A/D: `E03_DisplayCollector_Handles_Missing_Edid_Without_Marking_As_Fault`)、空数据(A/D)、WmiMonitorConnectionParams 失败与 Detached 状态 + 禁止伪造逻辑桌面分辨率(A/D: `E03_Display_WmiMonitorConnectionParams_Failure_Records_Error_And_Detached_State`)、权限/超时/取消(D)、接口与缩放/HDR 边界(C/D)、父子关系(`E03-08`: `N/A`，由 E02 覆盖)。
- **E04 Audio (`E04-01` ~ `E04-06`)**：控制器与端点分离只读采集(C)、空端点不判驱动故障(A/D)、禁用/未插入端点(A/D)、CoreAudio HRESULT 失败记录(A/D: `E04_Audio_CoreAudio_HResult_Failure_Records_HResult_And_Does_Not_Claim_Success`)、部分端点失败保留有效端点(A/D: `E04_Audio_Partial_Endpoint_Failure_Returns_PartialSuccess_And_Preserves_Good_Endpoints` & `E04_AudioCollector_Separates_Controllers_And_Endpoints_And_Handles_CoreAudio_Error`)、父子关系(`E04-06`: `N/A`，由 E02 覆盖)。
- **E05 USB (`E05-01` ~ `E05-06`)**：三层拓扑与 VID/PID/Serial(A/C: `E05_UsbTopologyCollector_Builds_Roles_And_Records_Unknown_Parent_Honestly`)、父节点缺失记 Unknown(A/D)、任一查询超时记录 Detached 状态并保留其余节点(A/D: `E05_Usb_Single_Query_Timeout_Records_Detached_State_And_Preserves_Other_Nodes`)、禁用/异常/断开(D)、权限/超时/格式异常(D)、只读与禁止协议推断(C/D)。
- **E06 Power (`E06-01` ~ `E06-05`)**：台式机明确无电池(A/C: `E06_PowerCollector_Desktop_Without_Battery_Returns_Success_With_NotPresent`)、笔记本有电池(C: 无笔记本实机记 `NOT RUN`；A/D: `E06_Power_BatteryCycleCount_Query_Failure_Records_Error_And_PartialSuccess`)、Unknown 电池状态不误转 NotPresent(A/D: `E06_Power_Unknown_BatteryFlag_255_Is_Never_Converted_To_NotPresent`)、原生 Power API 返回失败记录 Win32 错误码(A/D: `E06_Power_Native_Api_Failures_Record_Win32_Errors_And_Never_Pretend_Success`)、父子关系(`E06-05`: `N/A`)。

## 三、真实设备交叉核对标准（P2）
C 级实机核对必须逐模块保留：**独立命令、原始输出、报告对应字段、一致性判定（一致/不一致/无法核对）、脱敏证据路径与 SHA-256**，严禁仅凭总数量相同宣称全字段一致。

## 四、便携发布与运行六项独立状态拆分（P2）
执行回执必须逐项分开记录，未实测项严格保持 `NOT RUN`：
1. `E-01` 单文件发布成功（`PortableWinX64`）
2. `E-02` 临时目录独立启动成功
3. `E-03` 物理 U 盘启动
4. `E-04` 物理 U 盘 `Reports\` 写入
5. `E-05` UAC 拒绝后普通权限降级（`ERROR_CANCELLED 1223`）
6. `E-06` 英文界面实际导出（物理 U 盘交互操作）

## 五、Antigravity 12 字段执行台账模板与三层门槛
- **12 必填字段**：测试编号 | 测试等级 | 测试对象 | 测试环境 | 执行命令/步骤 | 预期结果 | 实际结果 | 判定(`PASS`/`FAIL`/`BLOCKED`/`NOT RUN`/`N/A`) | 失败完整日志 | 证据路径 | 证据 SHA-256 | 执行时间。
- **阻断必过项**：Release Build 0 Error、`39/39` 全量自动化测试通过、单文件发布成功、六模块独立真机交叉核对完成、零造假与零未脱敏隐私新上传。
- **可披露限制**：无笔记本电池实机时 `E06-02` C 级记 `NOT RUN`；台式机 PSU 与 GPU 实时传感器不在 API 范围。
- **可延后非关键项**：物理只读介质另存为弹窗、ProcMon 零写入审计（留待 Stage I 或物理 U 盘专项验收，当前严格记 `NOT RUN`）。
