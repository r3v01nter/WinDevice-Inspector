# TASK-0002｜Stage D-R1 构建与测试日志（Windows 11 x64 本机复测通过回填）

- **开发基线**：`delivery/TASK-0002-StageD-MVP` @ `9254fb402d47945c37e2b9d28a4d94ddac6d4b4c`
- **交付分支**：`delivery/TASK-0002-StageD-R1`
- **执行环境**：Windows 11 (`10.0.26300` / `win-x64`)，`.NET SDK 10.0.404`（Commit `2ab2854867`），MSBuild `18.9.15`，Host `.NET 10.0.15`。

---

## 一、实测验证台账（R1-T01 至 R1-T05）

| 编号 | 验证项目 | 命令 / 方法 | 真实执行状态与结果 |
| :--- | :--- | :--- | :--- |
| R1-T01 | .NET SDK 环境确认 | `dotnet --info` | **Passed**（Exit Code `0`，`.NET SDK 10.0.404` / `Windows 10.0.26300` / `win-x64`） |
| R1-T02 | Release 全量编译 | `dotnet build .\WinDeviceInspector.sln -c Release` | **Passed**（Exit Code `0`，`0` Warnings / `0` Errors，9 个项目全部编译成功） |
| R1-T03 | 全部单元测试（含 R1 新增测试） | `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"` | **Passed**（Exit Code `0`，共 **`15` Passed / `0` Failed / `0` Skipped**：`Core.Tests 3/3`、`ReportingAndPersistence.Tests 6/6`、`Collectors.Tests 6/6`） |
| R1-T04 | 单文件便携发布 | `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64` | **Passed**（Exit Code `0`，产出 `src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`，精确体积 **`65,036,567` Bytes** / `62.02 MiB` / `65.04 MB`） |
| R1-T05 | 本机 U 盘便携冒烟（UAC/只读介质/实机扫描） | 用户本机 U 盘验收阶段执行 | **`Not run`**（待用户本机物理 U 盘人工交互式 UAC/只读介质实测） |

---

## 二、R1 单元测试明细（15/15 全部通过）

- **`WinDeviceInspector.Core.Tests`（3 Passed / 0 Failed / 0 Skipped，0.6887 秒）**：
  - `RawEvidenceField_Distinguishes_Null_EmptyString_ZeroBytes_And_Unavailable` [8 ms]
  - `ScanEngine_Cancel_Gate_Executes_Zero_Modules_And_Marks_Unimplemented_NotExecuted` [34 ms]
  - `Tbs_ErrorCodes_Map_Strictly_Per_Microsoft_Learn` [< 1 ms]
- **`WinDeviceInspector.ReportingAndPersistence.Tests`（6 Passed / 0 Failed / 0 Skipped，0.8325 秒）**：
  - `Cancelled_Write_Cleans_Up_Residual_Temp_Files` [44 ms]
  - `Same_Second_Consecutive_Reports_Have_Unique_Filenames_And_Never_Overwrite_Original` [93 ms]
  - `ZhCn_Report_Has_Utf8Bom_PureCrlf_Unified_Chinese_Labels_And_Preserves_Raw_English_Evidence` [6 ms]
  - `Exact_Filename_Collision_Generates_New_Unique_File_And_Never_Overwrites_Existing_Report` [3 ms]
  - `EnUs_Report_Has_Unified_English_Labels_And_No_Chinese_Label_Leakage` [1 ms]
  - `PortablePathResolver_Prefers_Explicit_PortableRoot_Over_CurrentDirectory` [< 1 ms]
- **`WinDeviceInspector.Collectors.Tests`（6 Passed / 0 Failed / 0 Skipped，1.2633 秒）**：
  - `Partial_AccessDenied_Returns_PartialSuccess_And_Preserves_RawError` [17 ms]
  - `Blocking_Collector_Times_Out_Honestly_Off_Caller_Thread_And_Subsequent_Module_Still_Runs` [227 ms]
  - `BasicCollector_Records_Cim_Timeout_Honestly_With_Detached_State` [5 ms]
  - `User_Cancel_During_Cooperative_Collector_Reports_CooperativelyCancelled` [128 ms]
  - `User_Cancel_During_Blocking_Collector_Does_Not_Pretend_Worker_Stopped` [186 ms]
  - `Cooperative_Timeout_Records_Failed_And_CooperativelyStoppedAfterTimeout_Then_Continues` [123 ms]

---

## 三、R1-v1 -> R1-v2 -> R1-v3 复测对比

| 阶段 | 编译（`dotnet build`） | 单元测试（`dotnet test`） | 单文件发布（`dotnet publish`） | 说明 |
| :--- | :--- | :--- | :--- | :--- |
| **R1-v1** | **Failed**（Exit `1`，`CS0104` `EnumerationOptions` 歧义） | **Failed**（`Core 3/3`，`ReportingAndPersistence 5/6` BOM 失败，`Collectors.Tests` 编译阻断未跑） | **Failed**（Exit `1`，被 `CS0104` 阻断） | 已保留现场并汇报，未提交 |
| **R1-v2** | **Passed**（Exit `0`，0 Warning / 0 Error） | **Failed**（`Core 3/3`，`ReportingAndPersistence 6/6`，`Collectors.Tests 4/6`：2 项因 `BasicSystemAndHardwareCollector` 整数转换遇桩文本抛 `FormatException` 失败） | **Passed**（Exit `0`，`65,036,433` Bytes） | 已保留现场并汇报，未提交 |
| **R1-v3** | **Passed**（Exit `0`，0 Warning / 0 Error） | **Passed**（Exit `0`，**15/15 全部通过**，0 失败 / 0 跳过） | **Passed**（Exit `0`，`65,036,567` Bytes） | **全部验证通过，完成回填与提交推送** |
