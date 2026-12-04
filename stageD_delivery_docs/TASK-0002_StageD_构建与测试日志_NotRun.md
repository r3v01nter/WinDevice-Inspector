# TASK-0002 Stage D｜构建与测试日志（Windows 11 x64 本机实测回填）

- **开发基线**：`delivery/TASK-0002-StageC-R4` @ `fee1aca9e3fad1c08c5dca92a9a7c200a04e0bf1`
- **目标分支**：`delivery/TASK-0002-StageD-MVP`
- **执行环境**：Windows 11 专业版 (`10.0.26300` / Build `26300` / `win-x64`)，.NET SDK `10.0.404`（Commit `2ab2854867`），MSBuild `18.9.15`，Host `.NET 10.0.15`。

---

## 一、`dotnet --info` 关键输出

```text
.NET SDK:
 Version:           10.0.404
 Commit:            2ab2854867
 Workload version:  10.0.400-manifests.ad9f6d83
 MSBuild version:   18.9.15+2ab285486

运行时环境:
 OS Name:     Windows
 OS Version:  10.0.26300
 OS Platform: Windows
 RID:         win-x64
 Base Path:   C:\Program Files\dotnet\sdk\10.0.404\

Host:
  Version:      10.0.15
  Architecture: x64
  Commit:       8e0f8ed231

.NET SDKs installed:
  10.0.404 [C:\Program Files\dotnet\sdk]

.NET runtimes installed:
  Microsoft.AspNetCore.App 10.0.15
  Microsoft.NETCore.App 8.0.29 / 10.0.15
  Microsoft.WindowsDesktop.App 8.0.29 / 10.0.15
```

---

## 二、真实构建、单元测试与单文件发布结果

### 1. `D-T01`：`dotnet build .\WinDeviceInspector.sln -c Release`
- **退出码**：`0`
- **结果**：全部 9 个项目（6 源码项目 + 3 测试项目）生成成功，**`0 个警告，0 个错误`**。

### 2. `D-T02`：`dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`
- **退出码**：`0`
- **结果**：3 个测试项目共 **6/6 全部通过**：
  - `WinDeviceInspector.Core.Tests`（`3/3` 通过，`0.6901 秒`）：
    - `RawEvidenceField_Distinguishes_Null_EmptyString_ZeroBytes_And_Unavailable` [13 ms]
    - `ScanEngine_Cancel_Gate_Executes_Zero_Modules_And_Marks_Unimplemented_NotExecuted` [9 ms]
    - `Tbs_ErrorCodes_Map_Strictly_Per_Microsoft_Learn` [< 1 ms]
  - `WinDeviceInspector.ReportingAndPersistence.Tests`（`2/2` 通过，`0.7785 秒`）：
    - `Generated_Txt_Has_Utf8Bom_PureCrlf_14Chapters_And_Consistent_Language` [94 ms]
    - `PortablePathResolver_Prefers_Explicit_PortableRoot_Over_CurrentDirectory` [1 ms]
  - `WinDeviceInspector.Collectors.Tests`（`1/1` 通过，`0.7666 秒`）：
    - `Partial_AccessDenied_Returns_PartialSuccess_And_Preserves_RawError` [15 ms]

### 3. 单文件便携发布：`dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64`
- **退出码**：`0`
- **发布路径**：`src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`
- **单文件 EXE 体积**：**`65,027,508` Bytes**（`62.01 MiB` / `65.03 MB`），同目录伴随 5 个 `.pdb` 调试符号文件（便携 U 盘分发可仅拷贝 `WinDeviceInspector.exe` 单文件）。

---

## 三、本机便携冒烟实测记录（诚实标明范围）

1. **单文件中文+空格路径独立启动验证（`--no-auto-elevate`）**：
   - 将发布产物孤立拷贝至临时目录 `...\scratch\测试 U盘目录\WinDeviceInspector.exe`（无任何伴随 `.dll`/`.pdb`）。
   - 启动 `WinDeviceInspector.exe --no-auto-elevate`，实测进程存活（`PID: 14824`），WPF 主窗口标题 `WinDevice-Inspector (Stage D Portable MVP)` 正常渲染，发送关闭指令后优雅退出（`Closed gracefully: True`）。
   - 验证单文件提取目录 `%TEMP%\.net\WinDeviceInspector\lEUuBUlAAUKt\` 含 5 个原生依赖 DLL（`D3DCompiler_47_cor3.dll`、`PenImc_cor3.dll`、`PresentationNative_cor3.dll`、`vcruntime140_cor3.dll`、`wpfgfx_cor3.dll`），符合阶段 C-R2 第 16 号文档预期行为。
2. **本机真实 CIM/WMI 采集 + 14 章双语 TXT + `PortableReportStore` 落盘冒烟**：
   - 通过独立临时测试程序调用编译后的 `WindowsCimSystemQueryClient`、`BasicSystemAndHardwareCollector`、`ScanEngine`、`BilingualTxtReportGenerator` 与 `PortableReportStore` 针对 `...\测试 U盘目录` 执行真实专项采集（耗时 `121 ms`）：
     - 在同级目录自动创建 `Reports\`，写入：
       - `WDI_专项扫描_DESKTOP-H8FIMHM_20261204_193208.txt`（`9,585` Bytes）
       - `WDI_TargetedScan_DESKTOP-H8FIMHM_20261204_193208.txt`（`9,580` Bytes）
     - 二进制字节校验：`HasBom=True`（首 3 字节 `EF BB BF`），`PureCrlf=True`（无裸 `\n` 或裸 `\r`）。
     - 报告内容与本机真实硬件一致：`Microsoft Windows 11 专业版` (`10.0.26300 / 26300`, `64 位`)、`AMD Ryzen 5 7500F 6-Core Processor` (`6 / 12`, `5201 MHz`)、`JGINYUE / B650M Snow Dream WIFI`、`American Megatrends International, LLC. / AM5MH007`、`16767688704 Bytes (15991 MiB)`；未实现的 Stage E–G 章节如实标为 `NotExecuted`。

---

## 四、测试台账（D-T01 至 D-T14）

| 编号 | 测试项目 | 当前状态 | 实测命令 / 范围与结论 |
| :---: | :--- | :---: | :--- |
| D-T01 | 解决方案编译 | **Passed** | `dotnet build .\WinDeviceInspector.sln -c Release`（Exit Code `0`，0 警告 0 错误） |
| D-T02 | 三个 xUnit 测试项目全部通过 | **Passed** | `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`（Exit Code `0`，`3+2+1 = 6/6` 通过） |
| D-T03 | U 盘中文路径、空格路径启动 | **Partially Verified (Local Smoke)** | 已在含中文+空格的本机临时路径 `测试 U盘目录` 孤立启动单文件 `WinDeviceInspector.exe --no-auto-elevate` 并正常渲染与退出；物理 U 盘人工双击待实测 |
| D-T04 | 默认 UAC 同意 | **`Not run`** | 需交互式 UAC 弹窗人工点击“是”，未自动化伪造 |
| D-T05 | 拒绝 UAC 后普通权限继续运行 | **`Not run`** | 需交互式 UAC 弹窗人工点击“否”(1223) |
| D-T06 | 非 1223 提权失败处理 | **`Not run`** | 需组策略/环境受限模拟非 1223 错误码 |
| D-T07 | UAC 后原始 U 盘路径保持 | **`Not run`** | 需物理 U 盘配合交互式 UAC 验证报告未写入 `System32` |
| D-T08 | `Reports` 正常创建与保存 | **Passed (Pipeline Smoke)** | `PortableReportStore` 自动创建 `测试 U盘目录\Reports\` 并原子写出双语 TXT 报告 |
| D-T09 | 只读 U 盘另选保存位置 | **`Not run`** | 需物理只读介质并交互操作 `SaveFileDialog` |
| D-T10 | 离线启动 | **`Not run`** | 本机未断网物理隔离环境，待完全断网复测 |
| D-T11 | 目标机未预装 .NET Runtime | **Published (`Not run` on clean PC)** | 已以 `PortableWinX64.pubxml`（Self-Contained `win-x64` 单文件 `65,027,508` Bytes）打包；纯净无运行时裸机实测待执行 |
| D-T12 | 生成的 TXT 字节级 BOM/CRLF 检查 | **Passed** | xUnit 单测通过 + 实机导出双语 TXT 字节校验 `EF BB BF` + 纯 CRLF 通过 |
| D-T13 | 真实扫描数据与报告内容一致 | **Passed (Pipeline Smoke)** | 实机 CIM/WMI 采集输出 OS / CPU / 内存 / 主板 / BIOS 与本机实况 100% 一致 |
| D-T14 | Process Monitor 进程级检查 | **`Not run`** | 已记录 `%TEMP%\.net\WinDeviceInspector\` 提取文件清单，ProcMon 过滤器捕获待人工执行 |
