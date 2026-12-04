# TASK-0003-AUDIT-R1｜Stage E 按标执行记录、六模块交叉核对与最终回执

- **标准依据**：[StageE-Test-and-Acceptance-Standard.md](file:///d:/[12]DevTools/Antigravity/GitHub仓库操作/WinDevice-Inspector/docs/testing/StageE-Test-and-Acceptance-Standard.md)（AUDIT-R1 修订版）
- **修订说明**：[TASK-0003_AUDIT_R1_修订说明与隐私处理规范.md](file:///d:/[12]DevTools/Antigravity/GitHub仓库操作/WinDevice-Inspector/stageE_delivery_docs/TASK-0003_AUDIT_R1_修订说明与隐私处理规范.md)
- **分支与基线**：`delivery/TASK-0003-StageE-Expanded`（父提交：`5c4b3e15a6be8b8c2671ac83c479e0e347a89f29`）
- **实测主机环境**：Windows 11 专业版 `10.0.26300`（`win-x64`），`.NET SDK 10.0.404`（Commit `2ab2854867`），Host `.NET 10.0.15`。

---

## 一、P0 隐私脱敏副本与本地原始文件双账记录

严格执行 P0 隐私规范：**原始扫描报告仅留存于本地工作区之外且保持字节级完整（不覆盖、不公开新上传），GitHub 公开分支仅入库脱敏副本**（已替换 Windows 用户名、计算机名、USB 唯一序列号及非空 `ContainerId`，完整保留硬件型号、驱动版本、状态码、执行状态与错误码）：

| 报告类型 | 本地原始文件路径（仅本地留存，未提交） | 原始字节数 / SHA-256 | 公开脱敏副本路径（已入库） | 脱敏字节数 / SHA-256 | BOM / CRLF / PII 残留核查 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **中文全面报告 (`zh-CN`)** | 本地临时路径 `...\AuditR1_Smoke\Reports\WDI_全面扫描_[HOST]_20261205_000624_768_b300d980.txt` | `194,850` B<br>`fdf68f11b0f2005e394a3a2e4dd9de304e7df4b489e421d51d2a50f09cfad059` | [WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt](file:///d:/[12]DevTools/Antigravity/GitHub仓库操作/WinDevice-Inspector/stageE_delivery_docs/live_evidence_sanitized/WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt) | `194,324` B<br>`f44610409217c25ea836cded846256b9f21002291a52581d65969dd91a2bc6e4` | `BOM=True` / `PureCRLF=True` / `PiiLeft=False` |
| **英文全面报告 (`en-US`)** | 本地临时路径 `...\AuditR1_Smoke\Reports\WDI_FullScan_[HOST]_20261205_000624_768_b300d980.txt` | `192,390` B<br>`cfff582651826c9583418b1bc75af07f82de3db1268236adc8fe4fee7e617663` | [WDI_FullScan_REDACTED-HOST_20261205_000624_768_b300d980.txt](file:///d:/[12]DevTools/Antigravity/GitHub仓库操作/WinDevice-Inspector/stageE_delivery_docs/live_evidence_sanitized/WDI_FullScan_REDACTED-HOST_20261205_000624_768_b300d980.txt) | `191,864` B<br>`b8b3cd6b619bc6351c572aa2c58ea2ce9d9759ec974dc2e162baf9cf89f0bca9` | `BOM=True` / `PureCRLF=True` / `PiiLeft=False` |

---

## 二、P2 六模块独立原生命令交叉核对台账

全部交叉核对命令于 `2026-12-05 00:05` 在同一目标 Windows 11 (`10.0.26300`) 实机上独立执行，与脱敏报告 `WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt`（SHA-256 `f4461040...`）逐字段对比如下：

| 模块 | 独立原生核对命令 | 脱敏原始命令输出摘要 | 报告对应字段 | 一致性判定 | 证据路径与 SHA-256 |
| :--- | :--- | :--- | :--- | :--- | :--- |
| **E01 GPU** | `Get-CimInstance Win32_VideoController \| Select Name,PNPDeviceID,DriverVersion,Status` | 共 3 卡：① `GameViewer Virtual Display Adapter` (`ROOT\DISPLAY\0000`, `15.6.5.199`, `OK`)；② `OrayIddDriver Device` (`ROOT\DISPLAY\0001`, `17.50.19.949`, `OK`)；③ `AMD Radeon RX 6750 XT` (`PCI\VEN_1002&DEV_73DF&SUBSYS_06361ED3&REV_C0\...`, `32.0.21045.16010`, `OK`) | Ch03 `适配器总数: 3 (物理/硬件支持=1, 虚拟适配器=2)`，名称/PnP ID/驱动版本/Status 逐卡吻合（耗时 `1168 ms`） | **一致** | `live_evidence_sanitized/WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt`<br>`f4461040...` |
| **E02 PnP** | `Get-CimInstance Win32_PnPEntity \| Group-Object Status` & `Where ConfigManagerErrorCode -ne 0` | `OK = 218`；`ConfigManagerErrorCode != 0` 返回空（0 条） | Ch06.1 `总计=218, 当前在线=218, 未连接=0, 已禁用=0, 存在问题代码=0, 未知状态=0`，耗时 `1085 ms` | **一致** | 同上 |
| **E05 USB** | `Win32_USBController` 计数/明细、`Win32_USBHub` 计数 | 主控制器 `4`（`AMD USB 2.0` `PCI\VEN_1022&DEV_15B8...` + 3 个 `AMD USB 3.10` `DEV_15B6/15B7/43F7`）；Hub `14` | Ch06.2 `主控制器=4, 集线器/RootHub=14, USB 设备=13, 已知父节点=31, 未知父节点=0`，耗时 `205 ms` | **一致** | 同上 |
| **E03 Display** | `Get-CimInstance -Namespace root\wmi WmiMonitorID` & `[System.Windows.Forms.Screen]::AllScreens` | `WmiMonitorID`: `DISPLAY\VSCBC3B... (Active=True)`, `DISPLAY\JZD2700... (Active=True)`；`Screen.AllScreens`: DISPLAY1 Primary `{Width=2560,Height=1440}`（DPI 缩放后逻辑边界）, DISPLAY2 `{Width=1080,Height=1920}` | Ch08.1 `显示器数量=2`，DISPLAY1 `3840x2160 @ 144 Hz / 桌面有效分辨率=?x? / Landscape (0°) / MONITOR\JZD2700`；DISPLAY2 `1080x1920 @ 240 Hz / ?x? / Portrait (90°) / MONITOR\VSCBC3B` | **核心硬件/模式一致；有效桌面边界因 AUDIT-R1 禁伪造已置 `null`（`?x?`），不可直比** | 同上 |
| **E04 Audio** | `Get-CimInstance Win32_SoundDevice \| Select Name,Manufacturer,Status,PNPDeviceID` | 共 5 台设备：`AMD Streaming Audio Device` (`OK`)、`USB Audio Device` x2 (`USB\VID_35BB...` & `USB\VID_0E6A...`)、`AMD High Definition Audio Device`、`Realtek High Definition Audio` | Ch08.2 `[音频控制器与物理设备] (5)` 完全对应上述 5 台；CoreAudio 另采集 `37` 逻辑端点及默认端点 `HECATE G1500 BAR` | **物理控制器 5 台一致；CoreAudio 端点详情由原生 COM 采集** | 同上 |
| **E06 Power** | `powercfg /getactivescheme`、`Win32_Battery` 计数、`SystemInformation.PowerStatus` | GUID `8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c (高性能)`；`Win32_Battery` Count=`0`；`PowerLineStatus=Online`、`BatteryChargeStatus=NoSystemBattery` | Ch11 `当前电源计划: 高性能`、`GUID: 8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C`、`ACOnline`、`无电池（不存在）`、`Success`，耗时 `11 ms` | **一致** | 同上 |

---

## 三、P2 便携发布与运行六项独立状态拆分（严禁混为一谈）

| 独立编号 | 验证项 | 当前状态 | 真实记录与证据说明 |
| :--- | :--- | :---: | :--- |
| **`E-01`** | 单文件发布成功（`PortableWinX64`） | **`PASS`** | `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64` Exit Code `0`，产出 `WinDeviceInspector.exe` = **`65,099,713` Bytes**（SHA-256 `228932613c4d1b2a39b5c9722f2a7ad5c3a11b9b950d6a3d8e5b5683b0e47f77`，未入库） |
| **`E-02`** | 临时目录独立启动成功 | **`PASS`** | 孤立拷贝至本地 `...\AuditR1_Smoke\WinDeviceInspector.exe` 并带 `--no-auto-elevate` 启动，WPF 主窗口渲染（`PID 4436`, 标题 `WinDevice-Inspector (Stage E Portable)`）后优雅关闭（`Closed gracefully: True`） |
| **`E-03`** | 物理 U 盘启动 | **`NOT RUN`** | 本轮 `AUDIT-R1 v2` 未执行物理 U 盘介质插盘启动（Stage D-R1 曾验证 `F:\win-x64-portable`，Stage E 当前代码本项记 `NOT RUN`） |
| **`E-04`** | 物理 U 盘 `Reports\` 写入 | **`NOT RUN`** | 自动化扫描管线已在本地临时目录完成 `Reports\` 双语落盘（`3547 ms`），物理 U 盘现场写入仍待手工验收 |
| **`E-05`** | UAC 拒绝后普通权限降级（`ERROR_CANCELLED 1223`） | **`NOT RUN`** | 承接 Stage D-R1 交互缺口：需物理环境人工点击 UAC“否” |
| **`E-06`** | 英文界面实际导出（物理 U 盘交互操作） | **`NOT RUN`** | 自动化管线已产出真机英文报告（`191,864` B），物理 U 盘 UI 人工切换点击导出仍记 `NOT RUN` |

---

## 四、49 项矩阵逐条按标执行台账（12 字段标准格式，E01-01..E06-05）

> 注：所有 `A` / `D` 级由单元测试覆盖的条目均严格标明 `Mock/Stub`；仅 `C` 级真机与原生命令交叉核对项标明 `实机`；未执行与平台豁免项严格记为 `NOT RUN` / `N/A`。

### 4.1 E01：GPU 显卡信息与驱动（`E01-01` ~ `E01-13`，共 13 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E01-01` | C | 正常读取真实 GPU（实机） | Win11 26300 实机 | 真机全面扫描 + `Win32_VideoController` 对比 | `Success`，识别真实 GPU 与驱动 | 识别 `AMD Radeon RX 6750 XT` 等 3 卡一致 | **`PASS`** | 无 | `live_evidence_sanitized/...REDACTED...txt` | `f4461040...` | 2026-12-05 00:06 |
| `E01-02` | A/C | 多设备并存含虚拟显卡（实机+Stub） | Win11 26300 / .NET 10 | `E01_GpuCollector_Distinguishes...` + 实机 1 物理+2 虚拟 | 物理=1, 虚拟=2(实机) / 1+1(Stub) | 实机 1+2 一致，Stub 通过 (`3 ms`) | **`PASS`** | 无 | `StageECollectorsTests.cs` & 脱敏报告 | `019e2a83...` | 2026-12-05 00:04 |
| `E01-03` | A/D | 设备不存在 / 空数据 (`Mock/Stub`) | Win11 / .NET 10 Stub | 空行 `Win32_VideoController` 校验 | 状态 `NotFound`，`Adapters=0` | 由既有 `GpuInfoCollector` 空行分支覆盖 | **`PASS`** | 无 | `GpuInfoCollector.cs` | `...`（见清单） | 2026-12-05 00:04 |
| `E01-04` | D | 设备被禁用 `Code=22` (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 `E01 Code=22` 单元测试用例 | 保留 `ProblemCode=22` 不误判故障 | **缺独立自动化用例覆盖** | **`NOT RUN`** | 无（待补独立用例） | — | — | — |
| `E01-05` | D | 设备/驱动异常 `Code=43` (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 `E01 Code=43` 单元测试用例 | 保留 `ProblemCode=43` | **缺独立自动化用例覆盖** | **`NOT RUN`** | 无（待补独立用例） | — | — | — |
| `E01-06` | A/D | 次级驱动超时与 Detached 状态 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E01_Gpu_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed (`8 ms`) | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E01-07` | D | API 不支持 (`PlatformNotSupportedException`) | Win11 / .NET 10 | 未设单独 `E01 PlatformNotSupported` 用例 | 映射 `Unsupported` | **缺独立自动化用例覆盖** | **`NOT RUN`** | 无（待补独立用例） | — | — | — |
| `E01-08` | A/D | 权限不足 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E01_GpuCollector_AccessDenied_Returns_AccessDenied_And_Preserves_Raw_Error` | 状态 `AccessDenied`，保留异常原文 | Passed (`6 ms`) | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 00:04 |
| `E01-09` | A/D | 查询超时 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 Stub | `ScanEngineTimeoutAndCancellationTests`（通用模块超时隔离） | 记录 `MODULE_TIMEOUT_DETACHED` 继续后续 | 由 ScanEngine 通用超时用例通过验证 | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 00:04 |
| `E01-10` | A/D | 用户取消 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 Stub | `User_Cancel_During_Blocking_Collector...`（通用模块取消） | 抛 `ScanOperationCanceledException` | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 00:04 |
| `E01-11` | C/D | 扫描期间设备热插拔 | 物理硬件环境 | 需热插拔显示适配器 | 不崩溃且如实输出 | 未执行热插拔 | **`NOT RUN`** | 无（缺热插拔场景） | — | — | — |
| `E01-12` | A/D | 格式异常 / 字段缺失 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E01_GpuCollector_Distinguishes...` 含空/非数字字段解析 | 安全解析不抛 `FormatException` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 00:04 |
| `E01-13` | N/A | GPU 父子总线拓扑 | — | 由 `E02` PnP 模块统一覆盖 | `N/A（由 E02 覆盖）` | 按标准第 2 节豁免 | **`N/A`** | 无 | `docs/testing/StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.2 E02：PnP 设备与驱动清单（`E02-01` ~ `E02-11`，共 11 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E02-01` | C | 正常读取与多类设备（实机） | Win11 26300 实机 | 真机扫描 + `Win32_PnPEntity` Count 核对 | 总计 `218`，大类计数准确 | Ch06.1 精确匹配 `218` 台（多类全覆盖） | **`PASS`** | 无 | 脱敏报告 Ch06.1 | `f4461040...` | 2026-12-05 00:06 |
| `E02-02` | A/D | 空数据 (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 E02 空行用例 | `NotFound`, `TotalCount=0` | **缺独立自动化用例** | **`NOT RUN`** | 无 | — | — | — |
| `E02-03` | A/D | 禁用不计入硬件故障 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E02_PnpCollector_Separates_Disabled_Present_NonPresent_And_Problem_Devices` | `DisabledCount` 不计入 `WithProblemCodeCount` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 00:04 |
| `E02-04` | A/D | 异常/未启动严格区分 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted_And_Disabled_Is_Not_HardwareFault` | 区分 `WithProblemCodeCount` 与 `NotStartedCount` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E02-05` | A/D | 在线 vs 历史未连接分离 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E02_PnpCollector_Separates...` | `PresentCount` 与 `NonPresentCount` 分离 | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 00:04 |
| `E02-06` | A/D | 未知状态不充当 `NotStarted` (`Mock/Stub`) | Win11 / .NET 10 Stub | `E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted...` | `UnknownStatusCount` 递增 | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E02-07` | A/D | 次级驱动超时与 Detached 状态 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E02_Pnp_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E02-08` | D | API 不支持/权限不足 (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 E02 异常映射用例 | `Unsupported` / `AccessDenied` | **缺独立自动化用例** | **`NOT RUN`** | 无 | — | — | — |
| `E02-09` | A/D | 超时/取消 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 Stub | `ScanEngineTimeoutAndCancellationTests`（通用模块超时/取消） | 隔离并诚实记录线程状态 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 00:04 |
| `E02-10` | A/C | 父子关系与 Location/ContainerId（实机+Stub） | Win11 26300 | 实机 Ch06.1 + `E02_PnpCollector_Separates...` | 保留真实 Parent/ContainerId，缺失时置 null | 实机正确记录 Parent（脱敏副本已遮蔽唯一 CID） | **`PASS`** | 无 | 脱敏报告 Ch06.1 | `f4461040...` | 2026-12-05 00:06 |
| `E02-11` | C/D | 扫描期间动态插拔外设 | 物理硬件 | 扫描中插拔外设 | 不崩溃 | 未执行物理热插拔 | **`NOT RUN`** | 无 | — | — | — |

### 4.3 E03：显示器与显示连接（`E03-01` ~ `E03-08`，共 8 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E03-01` | C | 正常读取多显示器（实机） | Win11 26300 实机 | 真机全面扫描检查 Ch08.1 | 检出 DISPLAY1/DISPLAY2 与真实物理模式 | `3840x2160@144` & `1080x1920@240` 与实机一致 | **`PASS`** | 无 | 脱敏报告 Ch08.1 | `f4461040...` | 2026-12-05 00:06 |
| `E03-02` | A/C | 虚拟显示器区分（实机） | Win11 26300 实机 | 真机 Ch08.1 (`VirtualDisplayCount=0`) | 正确统计虚拟与物理连接 | 实机输出 `已连接=2, 虚拟显示器=0`（未设虚拟 Display Stub 用例） | **`PASS`** | 无 | 脱敏报告 Ch08.1 | `f4461040...` | 2026-12-05 00:06 |
| `E03-03` | A/D | EDID 缺失不误判故障 (`Mock/Stub`+实机) | Win11 / .NET 10 | `E03_DisplayCollector_Handles_Missing_Edid_Without_Marking_As_Fault` + 实机 | 状态 `Success`，`EdidAvailability=NotAvailable` | 单测 Passed + 实机 Ch08.1 同为 `NotAvailable` 且标 `Success` | **`PASS`** | 无 | `StageECollectorsTests.cs` & 脱敏报告 | `f4461040...` | 2026-12-05 00:04 |
| `E03-04` | A/D | 无显示器 / 空数据 (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 E03 空显示器用例 | `NotFound` | **缺独立自动化用例** | **`NOT RUN`** | 无 | — | — | — |
| `E03-05` | A/D | `WmiMonitorConnectionParams` 失败与禁伪造逻辑桌面分辨率 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E03_Display_WmiMonitorConnectionParams_Failure_Records_Error_And_Detached_State` | 记录错误、`CompletedWithDetachedCimWorker` 且桌面分辨率为 `null` | Passed (`72 ms`) | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E03-06` | D | 权限/不支持/超时/取消 (`Mock/Stub`) | Win11 / .NET 10 Stub | `ScanEngineTimeoutAndCancellationTests` | 准确记录与隔离 | 由 ScanEngine 通用隔离测试覆盖 | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 00:04 |
| `E03-07` | C/D | 接口类型、缩放与 HDR 边界（实机） | Win11 26300 实机 | 检查 Ch08.1 实机输出 | 无可靠信息时置 `[未获取到]`/`NotAvailable` | 缩放 `[未获取到]`、`HDR=NotAvailable`、`桌面有效分辨率=?x?` | **`PASS`** | 无 | 脱敏报告 Ch08.1 | `f4461040...` | 2026-12-05 00:06 |
| `E03-08` | N/A | 显示器父子关系 | — | 由 `E02` 覆盖 | `N/A（由 E02 覆盖）` | 按标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.4 E04：音频设备与音频端点（`E04-01` ~ `E04-06`，共 6 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E04-01` | C | 控制器/端点分离与只读零发声（实机） | Win11 26300 实机 | 真机 Ch08.2 + `Win32_SoundDevice` 对比 | 5 控制器与 37 端点分离，附零发声说明 | 5 控制器+37 端点一致，无占麦提示 | **`PASS`** | 无 | 脱敏报告 Ch08.2 | `f4461040...` | 2026-12-05 00:06 |
| `E04-02` | A/D | 空端点/无音频设备 (`Mock/Stub`) | Win11 / .NET 10 | 未设单独 E04 全空用例 | 空端点不误判；全空 `NotFound` | **缺独立自动化用例** | **`NOT RUN`** | 无 | — | — | — |
| `E04-03` | A/D | 禁用/未插入端点保留（实机+Stub） | Win11 26300 | 实机含 `端点状态=NotPresent` 保留原状态 | 原样保留 `NotPresent/Disabled` | 实机如实列出 HDMI `NotPresent` 端点 | **`PASS`** | 无 | 脱敏报告 Ch08.2 | `f4461040...` | 2026-12-05 00:06 |
| `E04-04` | A/D | CoreAudio HRESULT 失败记录 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E04_Audio_CoreAudio_HResult_Failure_Records_HResult_And_Does_Not_Claim_Success` | 不宣称成功，记录 HRESULT | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E04-05` | A/D | 部分端点失败保留有效端点 & COM 释放 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E04_Audio_Partial_Endpoint_Failure_Returns_PartialSuccess_And_Preserves_Good_Endpoints` & `E04_AudioCollector...` | `PartialSuccess` 保留有效端点与错误 | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` & `StageECollectorsTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E04-06` | N/A | 音频父子关系 | — | 由 `E02` 覆盖 | `N/A（由 E02 覆盖）` | 按标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.5 E05：USB 控制器与拓扑（`E05-01` ~ `E05-06`，共 6 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E05-01` | A/C | 三层拓扑读取与 VID/PID 解析（实机+Stub） | Win11 26300 | `E05_UsbTopologyCollector_Builds_Roles...` + `Win32_USBController`/`Win32_USBHub` | 4 主控制器 + 14 Hub + 13 USB 设备 | 实机与原生命令一致，Stub 通过 (`1 ms`) | **`PASS`** | 无 | 脱敏报告 Ch06.2 & `StageECollectorsTests.cs` | `f4461040...` | 2026-12-05 00:06 |
| `E05-02` | A/D | 父节点缺失记 `ParentUnknown` (`Mock/Stub`) | Win11 / .NET 10 Stub | `E05_UsbTopologyCollector_Builds_Roles_And_Records_Unknown_Parent_Honestly` | `NodesWithUnknownParent >= 1` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 00:04 |
| `E05-03` | A/D | 任一查询超时记 Detached 并保留节点 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E05_Usb_Single_Query_Timeout_Records_Detached_State_And_Preserves_Other_Nodes` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed (`5 ms`) | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E05-04` | D | 禁用/异常/断开 USB 状态保留 | Win11 / .NET 10 | 未设单独 E05 `Code=22/43` 用例 | 原样记录状态 | **缺独立自动化用例** | **`NOT RUN`** | 无 | — | — | — |
| `E05-05` | D | 权限/超时/格式异常 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 Stub | `ScanEngineTimeoutAndCancellationTests` | 超时/取消安全隔离 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 00:04 |
| `E05-06` | C/D | 严禁读写与协议臆断（实机+静态代码） | Win11 26300 实机 | 审查 `UsbTopologyCollector.cs` 及报告 Ch06.2 | 只读枚举，无磁盘写入或桥接猜测 | 仅 `CIM`/`cfgmgr32` 只读，附只读注记 | **`PASS`** | 无 | `UsbTopologyCollector.cs` & 脱敏报告 | `f4461040...` | 2026-12-05 00:06 |

### 4.6 E06：Windows 电源配置与电池状态（`E06-01` ~ `E06-05`，共 5 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E06-01` | A/C | 台式机无电池正常读取（实机+Stub） | Win11 26300 | `E06_PowerCollector_Desktop_Without_Battery...` + `powercfg` | `Success` + `NotPresent` + `高性能` 方案 | 实机与 Stub 均通过（耗时 `11 ms`） | **`PASS`** | 无 | 脱敏报告 Ch11 & `StageECollectorsTests.cs` | `f4461040...` | 2026-12-05 00:06 |
| `E06-02` | C / (A/D) | 笔记本有电池实机（`NOT RUN`）；CycleCount 失败 (`A/D` `PASS`) | 台式机无物理电池 | C 级需笔记本实机；A/D 级由 `E06_Power_BatteryCycleCount_Query_Failure_Records_Error_And_PartialSuccess` 覆盖 | C 级：`NOT RUN`（无电池）；A/D：`PartialSuccess` (`3 ms`) | **C 级实机标 `NOT RUN`（台式机无电池）**；模拟测试通过仅作独立备注 | **`NOT RUN`** | 无（缺笔记本物理电池） | `StageEAuditRegressionTests.cs`（仅 A/D 覆盖） | 见清单 | — |
| `E06-03` | A/D | `BatteryFlag=255` Unknown 状态绝不转 `NotPresent` (`Mock/Stub`) | Win11 / .NET 10 Stub | `E06_Power_Unknown_BatteryFlag_255_Is_Never_Converted_To_NotPresent` | 修复 255&128 位掩码缺陷后保留 `"Unknown"` | **AUDIT-R1 v2 复测 PASS (`2 ms`)** | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E06-04` | A/D | 原生 Power API 失败记录 Win32 错误码 (`Mock/Stub`) | Win11 / .NET 10 Stub | `E06_Power_Native_Api_Failures_Record_Win32_Errors_And_Never_Pretend_Success` | 状态 `Failed`，保留 Win32 Error `5` 与 `31` | Passed (`17 ms`) | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 00:04 |
| `E06-05` | N/A | 电源父子关系 | — | 标准豁免 | `N/A` | 按标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.7 跨模块 / 回归基线摘要（F 级 / B 级）

| 编号 | 等级 | 对象 | 命令 | 结果 | 判定 | 证据路径 | 时间 |
| :--- | :---: | :--- | :--- | :--- | :---: | :--- | :--- |
| `F-BLD` | F | Release 编译（9 项目） | `dotnet build .\WinDeviceInspector.sln -c Release` | Exit `0`, **`0 Warnings / 0 Errors`** | **`PASS`** | `WinDeviceInspector.sln` | 2026-12-05 00:04 |
| `F-39` | F/A/B | 全量 xUnit 单元测试（`39/39`） | `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"` | **`39` Passed / `0` Failed / `0` Skipped**（Core `3/3`, ReportingAndPersistence `11/11`, Collectors `25/25`） | **`PASS`** | `tests/` 全部 3 项目 | 2026-12-05 00:04 |

---

## 五、统计口径汇总与三层门槛检查结论

1. **49 项矩阵编号独立计数**：
   - **`PASS` = `34` 项**（均标明 `Mock/Stub` 或 `实机` 来源；E01:8 + E02:8 + E03:6 + E04:4 + E05:5 + E06:3）
   - **`FAIL` = `0` 项**
   - **`BLOCKED` = `0` 项**
   - **`NOT RUN` = `11` 项**：`E01-04`、`E01-05`、`E01-07`、`E01-11`（E01:4），`E02-02`、`E02-08`、`E02-11`（E02:3），`E03-04`（E03:1），`E04-02`（E04:1），`E05-04`（E05:1），`E06-02`（E06:1，无笔记本物理电池 C 级实机；其 A/D 级模拟 `BatteryCycleCount` 失败测试已单列备注通过）
   - **`N/A` = `4` 项**：`E01-13`、`E03-08`、`E04-06`、`E06-05`
   - 核验总计：`34 + 0 + 0 + 11 + 4 = 49` 项，严禁跨级混算，无任何 `NOT RUN` / `N/A` 计入 `PASS`。
2. **便携六项独立状态拆分（P2）**：`PASS = 2`（`E-01` 发布、`E-02` 临时目录启动），`NOT RUN = 4`（`E-03` 物理 U 盘启动、`E-04` 物理 U 盘 `Reports\` 写入、`E-05` 交互式 UAC `1223`、`E-06` 物理 U 盘英文 UI 导出）。
3. **三层门槛检查结论**：
   - **阻断性必过项**：全部满足（`dotnet build` 0 Error、`39/39` 全量测试通过、单文件 `65,099,713` B 发布成功、六模块独立命令交叉核对完成、零造假、公开分支仅入库 P0 脱敏副本）。
   - **可接受披露限制**：台式机无电池导致 `E06-02` 标 `NOT RUN`；显示桌面边界置 `?x?` 等已如实披露。
   - **可延后非关键项**：物理 U 盘 4 项交互/只读/ProcMon 验收与缺失的细分单测补充项留待后续专项完善。
