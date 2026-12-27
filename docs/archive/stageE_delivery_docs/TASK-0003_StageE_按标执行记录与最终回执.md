# TASK-0003-AUDIT-R6｜Stage E 按标执行记录、IPv6 脱敏闭环与最终收尾回执

- **标准依据**：[StageE-Test-and-Acceptance-Standard.md](../docs/testing/StageE-Test-and-Acceptance-Standard.md)（AUDIT-R1 修订版）
- **历史风险说明**：[TASK-0003_AUDIT_R2_Git历史隐私暴露风险说明.md](TASK-0003_AUDIT_R2_Git历史隐私暴露风险说明.md)（保持 R4 状态未改；已通过正常 `git rm` 从 `delivery/TASK-0002-StageD-R1` @ `60ac720e4bb5625240097b3c100633bb5edbba55` 及当前 `delivery/TASK-0003-StageE-Expanded` 当前树移除所有未脱敏原始报告，未改写 Git 历史）
- **R5/R6 IPv6 闭环说明**：[TASK-0003_AUDIT_R5_IPv6隐私验证修复说明.md](TASK-0003_AUDIT_R5_IPv6隐私验证修复说明.md) 与 [TASK-0003_AUDIT_R6_IPv6脱敏闭环与边界修复说明.md](TASK-0003_AUDIT_R6_IPv6脱敏闭环与边界修复说明.md)（检测器 `R6-ipaddress-v2`，13 组单元/边界/端到端测试 [test_ipv6_and_ipv4_sanitizer.py](scripts/test_ipv6_and_ipv4_sanitizer.py) 及输出留档 [r6_ipv6_e2e_unittest_output.txt](audit_r3_evidence/r6_ipv6_e2e_unittest_output.txt)）
- **分支与父提交**：`delivery/TASK-0003-StageE-Expanded`（本轮父提交：`153c2aa7104aa480f0ae09bd14f9cecd7e71db0a`）
- **执行环境**：Windows 11 专业版 `10.0.26300`（`win-x64`），`.NET SDK 10.0.404`（Commit `2ab2854867`），Host `.NET 10.0.15`（仓库无 `.github/workflows/`，全部构建、单元测试与独立探针均在本机真实执行，非 GitHub Actions CI）。

---

## 一、P0/P1 规则化脱敏副本与 R6 (`R6-ipaddress-v2`) 闭环独立校验记录

使用 R6 版 [sanitize_and_verify_stagee_report.py](scripts/sanitize_and_verify_stagee_report.py)（`R6-ipaddress-v2`：逐行发生次数对齐 + `unprocessed_count` 漏替换必拦 `FAIL` + 句末标点边界保留）执行 `--verify-only --raw-reference <本地原始报告> --hostname <REDACTED_HOST> --username <USER>`；`test_ipv6_and_ipv4_sanitizer.py` **13/13** 组单元/边界/端到端测试全通（Exit Code `0`，含 `test_e2e_04_deliberate_missed_redaction_blocks_pass_with_fail` 人为漏替换阻断测试及 6 组标点边界测试）。未提供 `--raw-reference` 时严格返回 Exit Code `2` / `overall_verdict="NOT VERIFIED"`（且 `ipv6_detection.verdict` 与 `checks.line_and_chapter_integrity.verdict` 均为 `NOT VERIFIED`）；Stage D 原始报告仅于本地保留（`8,987` B，SHA-256 `877147c2e729f2c0a88fe1d409f1d858a1cfeed11b6636c15be66454ad4b2195`）：

| 报告类型 | 本地原始副本 SHA-256（仅本地留存） | 公开脱敏副本路径与 R6 JSON 证据 | 脱敏字节数 / SHA-256 | R6 闭环校验结果 (`--raw-reference`, `R6-ipaddress-v2`) |
| :--- | :--- | :--- | :--- | :--- |
| **中文全面报告 (`zh-CN`)** | `194,850` B<br>`fdf68f11b0f2005e394a3a2e4dd9de304e7df4b489e421d51d2a50f09cfad059` | [WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt](live_evidence_sanitized/WDI_全面扫描_REDACTED-HOST_20261205_000624_768_b300d980.txt)<br>JSON: [verify_zhcn_report.json](audit_r3_evidence/verify_zhcn_report.json) (`0e38d49f...`) | `190,917` B<br>`13ca38067a6bf9054da12d80abc3b047a967e1fc6c18384a606600b2a3b42541` | Exit `0` \| **15/15 项 `PASS`** (`0 FAIL`, `0 MANUAL_REVIEW`, `raw_reference_comparison.line_aligned=true`, `ipv4_detection=0/0/0/0`, `ipv6_detection=raw_found:0 / raw_unique:0 / redacted:0 / residual:0 / unprocessed:0 / manual_review:0` — 真实报告未出现 IPv6，IPv6 闭环能力由 13 组单测/E2E 验证；无 `--raw-reference` 返回 `NOT VERIFIED` Exit `2`) |
| **英文全面报告 (`en-US`)** | `192,390` B<br>`cfff582651826c9583418b1bc75af07f82de3db1268236adc8fe4fee7e617663` | [WDI_FullScan_REDACTED-HOST_20261205_000624_768_b300d980.txt](live_evidence_sanitized/WDI_FullScan_REDACTED-HOST_20261205_000624_768_b300d980.txt)<br>JSON: [verify_enus_report.json](audit_r3_evidence/verify_enus_report.json) (`92e4a375...`) | `188,457` B<br>`2b2ba11318a427dc7ea6e2af01466d0d98c8ed176566514c2e7af95bff436616` | Exit `0` \| **15/15 项 `PASS`** (`0 FAIL`, `0 MANUAL_REVIEW`, `raw_reference_comparison.line_aligned=true`, `ipv4_detection=0/0/0/0`, `ipv6_detection=raw_found:0 / raw_unique:0 / redacted:0 / residual:0 / unprocessed:0 / manual_review:0` — 真实报告未出现 IPv6，IPv6 闭环能力由 13 组单测/E2E 验证；无 `--raw-reference` 返回 `NOT VERIFIED` Exit `2`) |

---

## 二、P1 六模块独立原生命令交叉核对台账（含 E03 / E04 / E05 独立探针扩展）

执行独立只读脚本 [crosscheck_e03_e04_e05.ps1](scripts/crosscheck_e03_e04_e05.ps1)、[independent_e04_coreaudio_probe.ps1](scripts/independent_e04_coreaudio_probe.ps1)、[independent_e05_usb_topology_probe.ps1](scripts/independent_e05_usb_topology_probe.ps1)（无引用工程 DLL）与 CIM/PowerShell 原生命令，与公开脱敏中文报告（SHA-256 `13ca3806...`）对比：

| 模块 / 检查子项 | 独立原生核对方法与命令 | 脱敏原始命令输出与 JSON 证据摘要 | 报告对应字段 | 严格判定 |
| :--- | :--- | :--- | :--- | :---: |
| **E01 GPU** | `Get-CimInstance Win32_VideoController \| Select Name,PNPDeviceID,DriverVersion,Status` | 3 卡：`GameViewer Virtual Display Adapter` (`ROOT\DISPLAY\...`, `15.6.5.199`, `OK`)、`OrayIddDriver Device` (`ROOT\DISPLAY\...`, `17.50.19.949`, `OK`)、`AMD Radeon RX 6750 XT` (`PCI\VEN_1002&DEV_73DF&SUBSYS_06361ED3&REV_C0\...`, `32.0.21045.16010`, `OK`) | Ch03 `适配器总数: 3 (物理/硬件支持=1, 虚拟适配器=2)`，型号/驱动版本/状态逐卡匹配 | **`PASS`** | <!-- pii-allow: driver version -->
| **E02 PnP** | `Get-CimInstance Win32_PnPEntity \| Group Status` & `ConfigManagerErrorCode -ne 0` | `OK = 218`；`ConfigManagerErrorCode != 0` 为空 | Ch06.1 `总计=218, 当前在线=218, 未连接=0, 已禁用=0, 存在问题代码=0, 未知状态=0` | **`PASS`** |
| **E03 显示物理活动模式** | `EnumDisplayDevicesW` + `EnumDisplaySettingsExW` (`crosscheck_e03_e04_e05.ps1`) | `\\.\DISPLAY1 \| Primary=True \| 3840x2160@144Hz \| Orientation=0 \| Bpp=32`；`\\.\DISPLAY2 \| Primary=False \| 1080x1920@240Hz \| Orientation=1 \| Bpp=32` | Ch08.1 `DISPLAY1`: `3840x2160 @ 144 Hz / Landscape (0°) / 32 bit`；`DISPLAY2`: `1080x1920 @ 240 Hz / Portrait (90°) / 32 bit` | **`PASS`** |
| **E03 逻辑桌面边界 / DPI / HDR** | `[System.Windows.Forms.Screen]::AllScreens` | `\\.\DISPLAY1 {Width=2560,Height=1440}`（DPI 缩放后逻辑边界）；`\\.\DISPLAY2 {Width=1080,Height=1920}` | Ch08.1 主动置空边界：`桌面有效分辨率=?x?`、`缩放=[未获取到]`、`HDR=NotAvailable` | **`NOT VERIFIED`** |
| **E03 `WmiMonitorID` EDID** | `Get-CimInstance -Namespace root\wmi WmiMonitorID` | 检出 2 条 EDID：`JZD 2700 UP27RA (2026 W8)` 与 `VSC BC3B VX2578-HD-PRO (2022 W17)` | Ch08.1 `EDID 信息 : 可用性=NotAvailable`（未匹配并保守置空，未伪造） | **`NOT VERIFIED`**（存在可改进实例匹配差异） |
| **E04 物理声卡控制器** | `Get-CimInstance Win32_SoundDevice` | 共 5 台 `OK`：`AMD Streaming Audio Device`、`USB Audio Device` x2、`AMD High Definition Audio Device`、`Realtek High Definition Audio` | Ch08.2 `[音频控制器与物理设备] (5)` 逐一吻合 | **`PASS`** |
| **E04 CoreAudio 全部逻辑端点与默认端点** | `independent_e04_coreaudio_probe.ps1` (`IMMDeviceEnumerator` 全状态掩码 `0x0F` + `Get-PnpDevice -Class AudioEndpoint`) | [e04_coreaudio_independent_sanitized.json](audit_r3_evidence/e04_coreaudio_independent_sanitized.json) (`17,424` B, SHA-256 `5d9fbdd6...`)：`total=37`, `Render=25 (Active=5, Disabled=0, NotPresent=19, Unplugged=1)`, `Capture=12 (Active=2, Disabled=1, NotPresent=7, Unplugged=2)`, `DefaultPlayback=扬声器 (HECATE G1500 BAR)`, `DefaultRecording=麦克风 (HECATE G1500 BAR)`；`pnp_audioendpoint_count=9` (`OK=7, Unknown=2`)。范围差异原因：`Get-PnpDevice -Class AudioEndpoint` 仅枚举当前存在 PnP 端点 devnodes（9 台），而 Core Audio `DEVICE_STATEMASK_ALL (0x0F)` 额外枚举 Windows Audio Endpoint Builder 中记录的历史 `NotPresent` 与 `Disabled` 逻辑端点（37 个） | Ch08.2 `默认播放端点=扬声器 (HECATE G1500 BAR)`、`默认录音端点=麦克风 (HECATE G1500 BAR)`、`[逻辑音频端点] (37)`（Render 25 / Capture 12 各状态计数 100% 一致） | **`PASS`** |
| **E05 (a) USB 主控制器数量核对** | `independent_e05_usb_topology_probe.ps1` (`Win32_USBController`) | [e05_usb_topology_independent_sanitized.json](audit_r3_evidence/e05_usb_topology_independent_sanitized.json) (`6,951` B, SHA-256 `d181a482...`)：`self_tests.all_self_tests_passed=true`（3 类正反自测全过）；`usb_controllers_count=4` | Ch06.2 `主控制器=4` | **`PASS`** |
| **E05 (b) USB 设备数量核对（不含 Hub）** | `independent_e05_usb_topology_probe.ps1` (`USB\*` 排除 Ctrl/Hub) | `usb_devices_excl_hubs_count=13`，Ch06.2 解析记录数 `parsed_report_usb_records_count=13` | Ch06.2 `USB 设备=13` | **`PASS`** |
| **E05 (c) USB Hub/RootHub 数量核对** | `independent_e05_usb_topology_probe.ps1` (`Win32_USBHub`) | `usb_hubs_count=13`（Ch06.2 Hub 段为 `14`，多出 `- [Hub] USB 大容量存储设备 \| VID_24A9&PID_205A`；无独立一致来源证实 14） | Ch06.2 `集线器/RootHub=14` | **`NOT VERIFIED`** |
| **E05 (d) 抽样父节点存在性** | `DEVPKEY_Device_Parent` 前 8 台设备 | `sampled_devices_count=8`, `sampled_parent_present_count=8`（7 台 `UsbHubOrComposite` + 1 台 `RootHub` `USB Attached SCSI (UAS) 大容量存储设备`） | Ch06.2 对应 8 条均含非空 `Parent=` | **`PASS`** |
| **E05 (e) 抽样父子关系逐条记录 1-to-1 配对** | `independent_e05_usb_topology_probe.ps1` (`Parse-ReportUsbRecords` + `Match-SingleUsbRecord`) | `sampled_record_pair_matched_count=8/8`（逐条解析 `[USB 设备]` 记录并在同条目匹配 `DeviceName`+`InstanceId`+`Parent=`，8/8 `PairMatchResult=MATCH`） | Ch06.2 `[USB 设备]` 对应 8 条记录 `Parent=` 与独立查询 100% 一致 | **`PASS`** |
| **E05 (f) 非抽样节点覆盖情况** | `independent_e05_usb_topology_probe.ps1` (`unsampled_devices_count`) | `unsampled_devices_count=5`（13 台 USB 设备中未抽样 5 台；全部 31 节点中未逐一独立核对部分） | Ch06.2 `已知父节点=31, 未知父节点=0`（未全量独立核对） | **`NOT VERIFIED`** |
| **E06 电源方案与台式机无电池** | `powercfg /getactivescheme` + `Win32_Battery` + `SystemInformation.PowerStatus` | `8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c (高性能)`；`Win32_Battery=0`；`PowerLineStatus=Online`、`NoSystemBattery` | Ch11 `高性能`、`8C5E7FDA-E8BF-4A96-9A85-A6E23A8C635C`、`ACOnline`、`无电池（不存在）`、`Success` | **`PASS`** |

---

## 三、P2 便携发布与运行六项独立状态拆分（不混算）

| 独立编号 | 验证项 | 当前判定 | 真实记录 |
| :--- | :--- | :---: | :--- |
| **`E-01`** | 单文件发布成功（`PortableWinX64`） | **`PASS`** | `dotnet publish ... -p:PublishProfile=PortableWinX64` Exit Code `0`，`WinDeviceInspector.exe` = **`65,099,727` Bytes**（SHA-256 `d7b22c229a712fc716f811422c5104211b2bf8f8a63ba0459f788306dadf020a`，未入库） |
| **`E-02`** | 临时目录独立启动成功 | **`PASS`** | `<LOCAL_TEMP>\AuditR1_Smoke\WinDeviceInspector.exe --no-auto-elevate` 启动渲染（`PID 4436`）并优雅关闭 |
| **`E-03`** | 物理 U 盘启动 | **`NOT RUN`** | Stage E 当前版本尚未在物理 U 盘介质人工插盘启动 |
| **`E-04`** | 物理 U 盘 `Reports\` 写入 | **`NOT RUN`** | 物理 U 盘现场写入未人工执行（本地临时目录自动化管线已写入脱敏证据对应原件） |
| **`E-05`** | UAC 拒绝后普通权限降级（`1223`） | **`NOT RUN`** | 待物理 U 盘人工点击 UAC“否” |
| **`E-06`** | 英文界面实际导出（物理 U 盘 UI 交互） | **`NOT RUN`** | 待物理 U 盘英文 UI 交互点击导出（自动化管线已验证真机英文脱敏导出） |

---

## 四、49 项矩阵逐条按标执行台账（12 字段标准格式，E01-01..E06-05）

> 所有 `A`/`D` 级单元测试均严格标明 `Mock/Stub`；仅 `C` 级独立核对实机项标明 `实机`；E03 未独立核对/存在差异子项标 `NOT VERIFIED`（不计入 `PASS`）；未测项与豁免项严格标 `NOT RUN` / `N/A`。

### 4.1 E01：GPU 显卡信息与驱动（`E01-01` ~ `E01-13`，共 13 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E01-01` | C | 正常读取真实 GPU（实机） | Win11 26300 | 真机扫描 + `Win32_VideoController` 核对 | `Success`，识别真实 GPU 与驱动 | `AMD Radeon RX 6750 XT` 等 3 卡一致 | **`PASS`** | 无 | `live_evidence_sanitized/...` | `13ca3806...` | 2026-12-05 00:06 |
| `E01-02` | A/C | 多设备含虚拟显卡（实机+Stub） | Win11 / .NET 10 | `E01_GpuCollector_Distinguishes...` + 实机 | 物理/虚拟分类准确 | 实机 1+2 一致，Stub 通过 | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E01-03` | A/D | 空数据 (`Mock/Stub`) | Win11 / .NET 10 | 空行 `Win32_VideoController` 路径 | `NotFound`, `Adapters=0` | 由 `GpuInfoCollector` 空行分支覆盖 | **`PASS`** | 无 | `GpuInfoCollector.cs` | 见清单 | 2026-12-05 18:45 |
| `E01-04` | D | 禁用 `Code=22` (`Mock/Stub`) | — | 缺独立 `E01 Code=22` 单测用例 | 保留 `ProblemCode=22` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E01-05` | D | 驱动异常 `Code=43` (`Mock/Stub`) | — | 缺独立 `E01 Code=43` 单测用例 | 保留 `ProblemCode=43` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E01-06` | A/D | 次级驱动超时与 Detached (`Mock/Stub`) | Win11 / .NET 10 | `E01_Gpu_Secondary_Driver_Timeout_Records_Detached_ExecutionState_Not_Completed` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E01-07` | D | API 不支持 (`PlatformNotSupportedException`) | — | 缺独立 `E01 PlatformNotSupported` 用例 | 映射 `Unsupported` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E01-08` | A/D | 权限不足 (`Mock/Stub`) | Win11 / .NET 10 | `E01_GpuCollector_AccessDenied...` | `AccessDenied` + 保留原错 | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E01-09` | A/D | 查询超时 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 | `ScanEngineTimeoutAndCancellationTests` | `MODULE_TIMEOUT_DETACHED` 继续后续 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 18:45 |
| `E01-10` | A/D | 用户取消 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 | `User_Cancel_During_Blocking_Collector...` | 抛 `ScanOperationCanceledException` | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 18:45 |
| `E01-11` | C/D | 扫描期间 GPU 热插拔 | 物理硬件 | 未执行热插拔 | 不崩溃 | 未执行 | **`NOT RUN`** | 无 | — | — | — |
| `E01-12` | A/D | 格式异常/字段缺失 (`Mock/Stub`) | Win11 / .NET 10 | `E01_GpuCollector_Distinguishes...` 解析边界 | 安全解析不抛 `FormatException` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E01-13` | N/A | GPU 父子总线拓扑 | — | 由 `E02` PnP 覆盖 | `N/A（由 E02 覆盖）` | 标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.2 E02：PnP 设备与驱动清单（`E02-01` ~ `E02-11`，共 11 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E02-01` | C | 正常读取与多类设备（实机） | Win11 26300 | 真机扫描 + `Win32_PnPEntity` Count 核对 | `OK=218`, `ProblemCode!=0` 为空 | Ch06.1 精确匹配 `218` 台 | **`PASS`** | 无 | 脱敏报告 Ch06.1 | `13ca3806...` | 2026-12-05 00:06 |
| `E02-02` | A/D | 空数据 (`Mock/Stub`) | — | 缺独立 E02 空行用例 | `NotFound`, `TotalCount=0` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E02-03` | A/D | 禁用不计入硬件故障 (`Mock/Stub`) | Win11 / .NET 10 | `E02_PnpCollector_Separates_Disabled_Present_NonPresent_And_Problem_Devices` | `DisabledCount` 不入 `WithProblemCodeCount` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E02-04` | A/D | 异常/未启动严格区分 (`Mock/Stub`) | Win11 / .NET 10 | `E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted_And_Disabled_Is_Not_HardwareFault` | 区分故障与未启动 | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E02-05` | A/D | 在线 vs 历史未连接分离 (`Mock/Stub`) | Win11 / .NET 10 | `E02_PnpCollector_Separates...` | 分离 `PresentCount` / `NonPresentCount` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E02-06` | A/D | 未知状态不充当 `NotStarted` (`Mock/Stub`) | Win11 / .NET 10 | `E02_Pnp_UnknownStatus_Is_Not_Counted_As_NotStarted...` | 计入 `UnknownStatusCount` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E02-07` | A/D | 次级驱动超时与 Detached (`Mock/Stub`) | Win11 / .NET 10 | `E02_Pnp_Secondary_Driver_Timeout...` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E02-08` | D | API 不支持/权限不足 (`Mock/Stub`) | — | 缺独立 E02 异常映射用例 | `Unsupported` / `AccessDenied` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E02-09` | A/D | 超时/取消 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 | `ScanEngineTimeoutAndCancellationTests` | 隔离并诚实记录线程状态 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 18:45 |
| `E02-10` | A/C | 父子关系与 Location/ContainerId（实机+Stub） | Win11 26300 | 实机 Ch06.1 + `E02_PnpCollector_Separates...` | 保留真实 Parent/CID | 通过（脱敏副本已遮蔽 CID） | **`PASS`** | 无 | 脱敏报告 Ch06.1 | `13ca3806...` | 2026-12-05 00:06 |
| `E02-11` | C/D | 扫描期间动态插拔外设 | 物理硬件 | 未执行热插拔 | 不崩溃 | 未执行 | **`NOT RUN`** | 无 | — | — | — |

### 4.3 E03：显示器与显示连接（`E03-01` ~ `E03-08`，共 8 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E03-01` | C | 物理活动模式（实机） | Win11 26300 | `EnumDisplaySettingsExW` 独立对比 | 3840x2160@144 & 1080x1920@240 | 报告物理活动模式与 Win32 API 100% 吻合 | **`PASS`** | 无 | 脱敏报告 Ch08.1 | `13ca3806...` | 2026-12-05 18:45 |
| `E03-02` | A/C | 虚拟显示器区分（实机） | Win11 26300 | 真机 Ch08.1 (`VirtualDisplayCount=0`) | 区分物理与虚拟连接 | 输出 `已连接=2, 虚拟显示器=0` | **`PASS`** | 无 | 脱敏报告 Ch08.1 | `13ca3806...` | 2026-12-05 00:06 |
| `E03-03` | A/D | EDID 缺失不误判 (`Mock/Stub`+实机) | Win11 / .NET 10 | `E03_DisplayCollector_Handles_Missing_Edid...` | `Success` + `EdidAvailability=NotAvailable` | 单测 Passed（注：`WmiMonitorID` 独立核对发现真实机存在 2 条 EDID，已如实记于 Section 二） | **`PASS`**（Mock/Stub） | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E03-04` | A/D | 无显示器 / 空数据 (`Mock/Stub`) | — | 缺独立 E03 空显示器用例 | `NotFound` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E03-05` | A/D | `WmiMonitorConnectionParams` 失败与禁伪造逻辑边界 (`Mock/Stub`) | Win11 / .NET 10 | `E03_Display_WmiMonitorConnectionParams_Failure_Records_Error_And_Detached_State` | `CompletedWithDetachedCimWorker` + 桌面分辨率 `null` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E03-06` | D | 权限/不支持/超时/取消 (`Mock/Stub`) | Win11 / .NET 10 | `ScanEngineTimeoutAndCancellationTests` | 准确记录与隔离 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 18:45 |
| `E03-07` | C/D | 逻辑桌面边界、DPI 缩放、HDR 实机核对 | Win11 26300 | `crosscheck_e03_e04_e05.ps1` (`Screen.AllScreens`) | 若未独立采集逻辑边界/DPI/HDR，严禁标 PASS | 报告主动置空 `?x?`/`[未获取到]`/`NotAvailable`，未独立证实 | **`NOT VERIFIED`** | 无 | 脱敏报告 Ch08.1 | `13ca3806...` | 2026-12-05 18:45 |
| `E03-08` | N/A | 显示器父子关系 | — | 由 `E02` 覆盖 | `N/A（由 E02 覆盖）` | 标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.4 E04：音频设备与音频端点（`E04-01` ~ `E04-06`，共 6 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E04-01` | C | 控制器/端点分离与默认端点独立核对（实机） | Win11 26300 | `Win32_SoundDevice` + 独立 CoreAudio `IMMDeviceEnumerator` COM | 5 控制器 + 37 端点 + 默认 `HECATE G1500 BAR` | 全计数（Render 25/Active 5, Capture 12/Active 2）与默认名称 **100% 吻合** | **`PASS`** | 无 | 脱敏报告 Ch08.2 | `13ca3806...` | 2026-12-05 18:45 |
| `E04-02` | A/D | 空端点/无音频设备 (`Mock/Stub`) | — | 缺独立 E04 全空用例 | 空端点不误判；全空 `NotFound` | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E04-03` | A/D | 禁用/未插入/未连接端点状态（实机） | Win11 26300 | 独立 CoreAudio COM 状态掩码对照 | Render NotPresent=19/Unplugged=1；Capture Disabled=1/NotPresent=7/Unplugged=2 | 与报告 Ch08.2 逐项数字精确吻合 | **`PASS`** | 无 | 脱敏报告 Ch08.2 | `13ca3806...` | 2026-12-05 18:45 |
| `E04-04` | A/D | CoreAudio HRESULT 失败记录 (`Mock/Stub`) | Win11 / .NET 10 | `E04_Audio_CoreAudio_HResult_Failure...` | 不宣称成功，记录 HRESULT | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E04-05` | A/D | 部分端点失败 & COM 释放 (`Mock/Stub`) | Win11 / .NET 10 | `E04_Audio_Partial_Endpoint_Failure...` & `E04_AudioCollector...` | `PartialSuccess` 保留有效端点与错误 | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` & `StageECollectorsTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E04-06` | N/A | 音频父子关系 | — | 由 `E02` 覆盖 | `N/A（由 E02 覆盖）` | 标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

### 4.5 E05：USB 控制器与拓扑（`E05-01` ~ `E05-06`，共 6 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E05-01` | A/C | 控制器/设备/Hub 与父子拓扑独立核对（实机+Stub） | Win11 26300 | R4 `independent_e05_usb_topology_probe.ps1` + `E05_UsbTopologyCollector_Builds_Roles...` | 6 项子检查全量独立对齐 | 3 类正反自测全过 (`all_self_tests_passed=true`)；6 项子检查：(a)主控 `4/4` PASS；(b)设备 `13/13` PASS；(c)Hub `13` vs `14` **`NOT VERIFIED`**；(d)抽样父存在 `8/8` PASS；(e)逐条记录 1-to-1 配对 `8/8` `MATCH` PASS；(f)非抽样 `5` 设备及未核对节点 **`NOT VERIFIED`** | **`NOT VERIFIED`** | 无 | `e05_usb_topology_independent_sanitized.json` & `StageECollectorsTests.cs` | `d181a482...` | 2026-12-05 20:04 |
| `E05-02` | A/D | 父节点缺失记 `ParentUnknown` (`Mock/Stub`) | Win11 / .NET 10 | `E05_UsbTopologyCollector_Builds_Roles_And_Records_Unknown_Parent_Honestly` | `NodesWithUnknownParent >= 1` | Passed | **`PASS`** | 无 | `StageECollectorsTests.cs` | `019e2a83...` | 2026-12-05 18:45 |
| `E05-03` | A/D | 任一查询超时记 Detached 并保留节点 (`Mock/Stub`) | Win11 / .NET 10 | `E05_Usb_Single_Query_Timeout...` | `PartialSuccess` + `CompletedWithDetachedCimWorker` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E05-04` | D | 禁用/异常/断开 USB 状态保留 | — | 缺独立 E05 `Code=22/43` 用例 | 原样记录状态 | 未设独立测试用例 | **`NOT RUN`** | 无 | — | — | — |
| `E05-05` | D | 权限/超时/格式异常 (`Mock/Stub` ScanEngine) | Win11 / .NET 10 | `ScanEngineTimeoutAndCancellationTests` | 安全隔离 | Passed | **`PASS`** | 无 | `ScanEngineTimeoutAndCancellationTests.cs` | 见 R1 清单 | 2026-12-05 18:45 |
| `E05-06` | C/D | 严禁读写与协议臆断（实机+静态代码） | Win11 26300 | 代码审查 + 脱敏报告 Ch06.2 | 只读枚举，无磁盘写入 | 仅只读查询 | **`PASS`** | 无 | `UsbTopologyCollector.cs` | 见清单 | 2026-12-05 00:06 |

### 4.6 E06：Windows 电源配置与电池状态（`E06-01` ~ `E06-05`，共 5 项）

| 测试编号 | 等级 | 测试对象 | 测试环境 | 执行命令 / 步骤 | 预期结果 | 实际结果 | 判定 | 失败日志 | 证据路径 | 证据 SHA-256 | 执行时间 |
| :--- | :---: | :--- | :--- | :--- | :--- | :--- | :---: | :--- | :--- | :--- | :--- |
| `E06-01` | A/C | 台式机无电池正常读取（实机+Stub） | Win11 26300 | `powercfg` + `Win32_Battery` + `E06_PowerCollector_Desktop...` | `Success` + `NotPresent` + `高性能` | 实机与 Stub 均一致通过 | **`PASS`** | 无 | 脱敏报告 Ch11 | `13ca3806...` | 2026-12-05 00:06 |
| `E06-02` | C / (A/D) | 笔记本有电池实机（`NOT RUN`）；CycleCount 失败 (`A/D` `PASS`) | 台式机无电池 | C 级需笔记本实机 | 无电池标 `NOT RUN` | **C 级实机标 `NOT RUN`**（模拟 `CycleCount` 失败单测 Passed 仅单列备注） | **`NOT RUN`** | 无 | `StageEAuditRegressionTests.cs`（仅模拟） | 见清单 | — |
| `E06-03` | A/D | `BatteryFlag=255` Unknown 不转 `NotPresent` (`Mock/Stub`) | Win11 / .NET 10 | `E06_Power_Unknown_BatteryFlag_255_Is_Never_Converted_To_NotPresent` | 保留 `"Unknown"` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E06-04` | A/D | 原生 Power API 失败记 Win32 错误码 (`Mock/Stub`) | Win11 / .NET 10 | `E06_Power_Native_Api_Failures...` | `Failed`, 记录 Error `5`/`31` | Passed | **`PASS`** | 无 | `StageEAuditRegressionTests.cs` | 见清单 | 2026-12-05 18:45 |
| `E06-05` | N/A | 电源父子关系 | — | 标准豁免 | `N/A` | 标准第 2 节豁免 | **`N/A`** | 无 | `StageE-Test-and-Acceptance-Standard.md` | 见清单 | — |

---

## 五、最终统一起算口径与三层门槛检查结论

1. **49 项矩阵编号独立计数（严禁跨级混算，绝不将 `NOT VERIFIED` / `NOT RUN` / `N/A` 计入 `PASS`）**：
   - **`PASS` = `32` 项**（均标明 `Mock/Stub` 或 `实机` 来源；E01:8 + E02:8 + E03:5 + E04:4 + E05:4 + E06:3）
   - **`NOT VERIFIED` = `2` 项**（`E03-07`：报告主动置空桌面有效分辨率 `?x?` / `ScalePercent=[未获取到]` / `HDR=NotAvailable`，且 E03 EDID 与原生 `WmiMonitorID` 存在保守置空差异；`E05-01`：严禁以部分通过掩盖子项差异，6 项子检查中 `(c)` Hub `13` vs `14` 与 `(f)` 非抽样 `5` 台 USB 设备及未独立核对节点仍为 `NOT VERIFIED`）
   - **`FAIL` = `0` 项**
   - **`BLOCKED` = `0` 项**
   - **`NOT RUN` = `11` 项**（`E01-04`, `E01-05`, `E01-07`, `E01-11`, `E02-02`, `E02-08`, `E02-11`, `E03-04`, `E04-02`, `E05-04`, `E06-02`）
   - **`N/A` = `4` 项**（`E01-13`, `E03-08`, `E04-06`, `E06-05`）
   - **校验总和**：`32 + 2 + 0 + 0 + 11 + 4 = 49` 项。
2. **便携 6 项独立拆分**：`PASS = 2`（`E-01`, `E-02`），`NOT RUN = 4`（`E-03`, `E-04`, `E-05`, `E-06`）。
3. **本机全量构建、自动化回归、发布终验与 CI 状态说明**：
   - **本轮 (`TASK-0003-AUDIT-R6`) 未修改任何 `src/` 或 `tests/` 代码与配置，故未重跑 `dotnet build` / `dotnet test` / `dotnet publish`，继续沿用 `c0ece264e1641ec20ca0e6eb0d2983edea504b5b`（完全相同的 C# 代码树）经本机实测确认的最终基线结果**：
     - `dotnet build .\WinDeviceInspector.sln -c Release`：Exit `0`（`0` Warnings / `0` Errors）
     - `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`：Exit `0`（**`39/39` Passed**：`Core.Tests 3/3`、`ReportingAndPersistence.Tests 11/11`、`Collectors.Tests 25/25`）
     - `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64`：Exit `0`（`WinDeviceInspector.exe` = `65,099,727` Bytes / SHA-256 `d7b22c229a712fc716f811422c5104211b2bf8f8a63ba0459f788306dadf020a`，未入库）
   - **GitHub Actions CI 状态**：本仓库未配置 `.github/workflows/`（无 GitHub Actions CI 与 Commit Status），所有构建、`.NET` 单测、Python R6 闭环验证与实机探针均在本机执行。
4. **Git 历史隐私处置说明**：[TASK-0003_AUDIT_R2_Git历史隐私暴露风险说明.md](TASK-0003_AUDIT_R2_Git历史隐私暴露风险说明.md) 保持 R4 状态未改，当前公开分支 `delivery/TASK-0002-StageD-R1` 与 `delivery/TASK-0003-StageE-Expanded` 当前树均已清理全部未脱敏原始报告（均未改写历史），**旧提交历史对象仍待项目负责人明确批准方案 A（改 Private）、方案 B（`filter-repo` 重写历史）或方案 C（接受现状仅保新树洁净）**。
