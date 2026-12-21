# TASK-0002｜Stage D-R1 目前进度与实机验收回执

- **任务编号**：TASK-0002
- **当前分支**：`delivery/TASK-0002-StageD-R1`
- **基线父提交**：`9254fb402d47945c37e2b9d28a4d94ddac6d4b4c`（`delivery/TASK-0002-StageD-MVP`）
- **代码验证基线 Commit**：`5a5210e01e5e81f21df2bc525836e7349f901f1e`（本轮纯文档与实机报告归档，未改源码）

---

## 一、当前项目阶段

- **TASK-0002 Stage D-R1（便携基础程序 MVP 定点修复与本机 U 盘实机验证）已完成**，待 ChatGPT 独立审计通过后进入 **Stage E（显卡、PnP 设备与驱动、显示器与音频）**。

---

## 二、Stage D-R1 修复清单（需求修复与联调实测修复）

### 1. 三项定点需求修复
1. **扫描隔离与诚实超时/取消**：
   - `ScanEngine` 与 `WindowsCimSystemQueryClient` 改用独立 `LongRunning` 后台线程执行，`BasicSystemAndHardwareCollector` 改为 `async/await`。
   - 超时后记录 `Failed`、`TimeoutException`、耗时与 `ExecutionState`（后台未退出时如实标记 `DetachedBackgroundWorkerStillRunning`）并继续执行后续模块。
   - 用户取消通过 `ScanOperationCanceledException` 如实反馈后台线程状态。
2. **报告防覆盖与临时文件清理**：
   - 文件名扩展为 `yyyyMMdd_HHmmss_fff_{8位ScanId}`。
   - `PortableReportStore` 禁用 `overwrite: true`（改为 `overwrite: false`），撞名时自动生成新唯一文件名或返回冲突状态，并在 `finally` 中清理残留 `.tmp` 文件。
3. **报告语言统一**：
   - `BilingualTxtReportGenerator` 去除正文中英 `"|"` 混排，中文模式统一纯简体中文标签、英文模式统一纯英文标签，同时原样保留英文硬件名、API 名、错误码与原始错误消息。

### 2. 联调期实测修复记录
1. **R1-v1 → R1-v2**：
   - 修复 `src/WinDeviceInspector.Collectors/SystemInfo/WindowsCimSystemQueryClient.cs(111,35)` `CS0104` 命名歧义（显式限定 `System.Management.EnumerationOptions`）。
   - 修复 `src/WinDeviceInspector.Reporting.Txt/BilingualTxtReportGenerator.cs` UTF-8 BOM 缺失（显式拼接 `Utf8WithBom.GetPreamble()`）。
2. **R1-v2 → R1-v3**：
   - 修复 `src/WinDeviceInspector.Collectors/SystemInfo/BasicSystemAndHardwareCollector.cs` 数值转换遇非数字桩字段抛 `FormatException`（改用 `CultureInfo.InvariantCulture` 安全 `TryParse`）。

---

## 三、构建、单测与单文件发布真实结果（沿用 `5a5210e` 实测，本轮未改代码）

- **`dotnet build .\WinDeviceInspector.sln -c Release`**：**Exit Code `0`**，`0` Warnings / `0` Errors（全部 9 个项目编译成功）。
- **`dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`**：**Exit Code `0`**，**`15/15` Passed**（`Core.Tests 3/3`、`ReportingAndPersistence.Tests 6/6`、`Collectors.Tests 6/6`）。
- **`dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64`**：**Exit Code `0`**。
  - **单文件 EXE 路径**：`src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`（不入库）
  - **单文件 EXE 精确体积**：**`65,036,567` Bytes**（`62.02 MiB` / `65.04 MB`）
  - **单文件 EXE SHA-256**：`ca953c3d023b56b34657338365a22fed2d23f0c5848706b46fa70a755f89e736`

---

## 四、用户本机 U 盘实机运行成果（证据目录 `stageD_delivery_docs/usb_acceptance_evidence/`）

- **已归档实机证据文件**：
  - [WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt](file:///d:/[12]DevTools/Antigravity/GitHub仓库操作/WinDevice-Inspector/stageD_delivery_docs/usb_acceptance_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt)
  - 大小：`8,987` Bytes | SHA-256：`877147c2e729f2c0a88fe1d409f1d858a1cfeed11b6636c15be66454ad4b2195` | 编码校验：`UTF-8 BOM (EF BB BF) = True`，`Pure CRLF = True`
  - （说明：`D:\[12]DevTools\Antigravity\WinDevice-Inspector\Gemini输出文件夹` 内当前仅存在上述 1 份实机报告，已按字节原样归档；其余报告若未放入该文件夹则不作虚构引用。）
- **实机运行核验事实**：
  - **运行主机**：`DESKTOP-H8FIMHM`（`Microsoft Windows 11 专业版` `10.0.26300 / 26300` `64 位`，`AMD Ryzen 5 7500F 6-Core Processor` `6 / 12`，`JGINYUE / B650M Snow Dream WIFI`，`American Megatrends International, LLC. / AM5MH007`，`16767688704 Bytes (15991 MiB)`）。
  - **U 盘路径与提权结果**：便携根目录 `F:\win-x64-portable`，执行权限 `Administrator`，在同级 `Reports\` 成功产出报告（耗时 `101 ms`，扫描标识 `65a9056e-bbb4-4417-9f24-86821ea0ca7c`，软件版本 `0.1.1-stageD-r1`）。
  - **报告内容核验**：中文标签统一且无中英 `"|"` 混排，英文硬件信息原文保留，未实现模块（Ch03 与 Ch06–Ch13）全部如实标为 `NotExecuted` / `NotImplementedInStageD`。
- **仍为 `Not run`（未在证据目录发现对应实机输出）的项目**：
  - 标准权限拒绝 UAC 降级实测（`D-T05` / `1223`）
  - 英文模式（`en-US`）U 盘实机导出（`Gemini输出文件夹` 中无对应 `WDI_FullScan_*.txt` / `WDI_TargetedScan_*.txt` 实机报告）
  - 物理只读介质另存为弹窗实测（`D-T09`）
  - Process Monitor 进程级捕获（`D-T14`）
