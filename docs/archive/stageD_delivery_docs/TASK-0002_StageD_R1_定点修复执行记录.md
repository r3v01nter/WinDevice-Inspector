# TASK-0002｜Stage D-R1 定点修复执行记录

- **任务编号**：TASK-0002（Stage D-R1 定点修复）
- **基线分支**：`delivery/TASK-0002-StageD-MVP`
- **基线 Commit**：`9254fb402d47945c37e2b9d28a4d94ddac6d4b4c`
- **目标分支**：`delivery/TASK-0002-StageD-R1`
- **修改范围约束**：仅修改必要文件，不重做 6+3 项目架构，不修改 `main`，不覆盖历史分支。

## 一、三项定点修复摘要

### 1. 修复扫描执行阻塞与超时失效
- **隔离执行（不占用 WPF UI 线程）**：
  - `ScanEngine.ExecuteAsync` 将每个采集模块封装在 `Task.Factory.StartNew(..., TaskCreationOptions.LongRunning, TaskScheduler.Default).Unwrap()` 独立后台线程中执行，并通过 `WaitAsync(linkedCts.Token)` 施加真实超时与取消边界。
  - `WindowsCimSystemQueryClient.QuerySingleClassAsync` 同样使用独立 `LongRunning` 后台线程执行 `ManagementObjectSearcher.Get()`，并配置 WMI `ConnectionOptions.Timeout` 与 `EnumerationOptions { Timeout, ReturnImmediately = true, Rewindable = false }`。
  - `BasicSystemAndHardwareCollector.CollectAsync` 改为真正异步 `async/await` 调用 `QuerySingleClassAsync`，彻底避免同步阻塞 UI 线程。
- **诚实超时与取消语义（不伪装底层不可中断查询已停止）**：
  - 模块超时后，经 50ms 宽限窗口检测底层任务是否真正退出：若未退出，记录 `Status = Failed`、`ErrorCode = MODULE_TIMEOUT_DETACHED`、`ExceptionType = TimeoutException`、`ExecutionState = DetachedBackgroundWorkerStillRunning`、真实耗时 `DurationMs` 与原始错误说明，并挂载异常观测器防止未观察异常崩溃，随后**继续执行后续模块**。
  - 用户主动取消时，抛出 `ScanOperationCanceledException : OperationCanceledException`，显式携带 `UnderlyingWorkerStillRunning` 与 `ActualExecutionState`（`DetachedBackgroundWorkerStillRunning` vs `CooperativelyCancelled`），`MainViewModel` 据此如实向用户展示状态。
- **新增自动化测试**：`tests/WinDeviceInspector.Collectors.Tests/ScanEngineTimeoutAndCancellationTests.cs`（覆盖不可中断阻塞超时 + 不阻塞调用线程 + 后续模块继续执行、协作超时、阻塞中用户取消、协作中用户取消、CIM 超时状态记录）。

### 2. 修复报告覆盖风险
- **文件名唯一标识**：`BilingualTxtReportGenerator.BuildFileName` 由秒级扩展为毫秒 + 8 位 `ScanId` 短标识（`yyyyMMdd_HHmmss_fff_{shortId}`）。
- **禁止静默覆盖**：`PortableReportStore.TryWriteAtomicallyNoOverwriteAsync` 移除 `File.Move(..., overwrite: true)`，改为 `overwrite: false`；遇目标文件已存在或并发竞争冲突时，自动递增/随机生成新唯一文件名并标记 `RenamedDueToCollision = true`；若重试耗尽则返回 `ConflictDetected = true` 明确冲突状态。
- **残留临时文件清理**：通过 `try / finally` 保证任意写入失败、取消或移动异常路径下均清理残留 `.tmp` 临时文件。
- **新增自动化测试**：`tests/WinDeviceInspector.ReportingAndPersistence.Tests/TxtAndPortableStoreTests.cs` 新增同一秒/同毫秒连续生成报告防覆盖测试、完全同名碰撞重命名防覆盖测试及取消写入临时文件清理测试。

### 3. 统一报告语言
- `BilingualTxtReportGenerator.GenerateUtf8BomCrlfBytes` 彻底消除正文中英双语 `|` 混排标签：
  - **中文模式 (`ZhCn`)**：标题、章节名、目录索引与字段标签统一使用简体中文，完整保留原始英文硬件名、API 名、状态枚举、错误码和原始错误信息原文。
  - **English 模式 (`EnUs`)**：标题、章节名、目录索引与字段标签统一使用英文，无中文标签混入，同样原样保留原始采集值与原始错误消息。
  - 文件名语言与正文语言严格一致。

## 二、R1 首次实测失败证据与 R1-v2 定点修正记录

Antigravity 于 Windows 11 x64（.NET SDK `10.0.404` / Windows `10.0.26300`）首次实测 `TASK-0002_StageD_R1_Targeted_Fix_Pack.zip` 暴露 2 项真实错误，已在 `R1-v2` 中定点修复（待复测验证）：

1. **编译失败 `CS0104`（`WindowsCimSystemQueryClient.cs:111`）**
   - **原始错误**：`error CS0104: “EnumerationOptions”是“System.Management.EnumerationOptions”和“System.IO.EnumerationOptions”之间的不明确的引用`（导致 `WinDeviceInspector.Collectors`、`WinDeviceInspector.App`、`WinDeviceInspector.Collectors.Tests` 编译及 `PortableWinX64` 发布阻断）。
   - **定点修复**：显式限定为 `new System.Management.EnumerationOptions`。
2. **单元测试失败 `ZhCn_Report_Has_Utf8Bom_PureCrlf_Unified_Chinese_Labels_And_Preserves_Raw_English_Evidence`（`TxtAndPortableStoreTests.cs:69` / `BilingualTxtReportGenerator.cs:159`）**
   - **原始错误**：`Assert.True() Failure`（`UTF8Encoding.GetBytes(string)` 不会自动前置 BOM 字节 `0xEF 0xBB 0xBF`）。
   - **定点修复**：在 `BilingualTxtReportGenerator.GenerateUtf8BomCrlfBytes` 中显式拼接 `Utf8WithBom.GetPreamble()` 与正文 UTF-8 字节数组，并在 `EnUs` 单元测试同步增加 BOM 字节断言。

## 三、R1-v2 复测失败证据与 R1-v3 定点修正记录

Antigravity 复测 `TASK-0002_StageD_R1_Targeted_Fix_Pack_v2.zip` 时，`dotnet build` 与 `dotnet publish` 均已 `Exit Code 0`（0 Warning / 0 Error，单文件 EXE 体积 `65,036,433` Bytes），`13/15` 单元测试通过，仅 2 项测试因同一处数值转换异常失败：

- **失败用例**：`Partial_AccessDenied_Returns_PartialSuccess_And_Preserves_RawError`、`BasicCollector_Records_Cim_Timeout_Honestly_With_Detached_State`
- **原始错误**：`System.FormatException : The input string 'Val_Win32_ComputerSystem' was not in a correct format.`（`BasicSystemAndHardwareCollector.cs:130` `Convert.ToUInt64`）
- **定点修复（R1-v3）**：将 `BasicSystemAndHardwareCollector.cs` 中的 `Int` / `UInt` / `ULong` 辅助方法改回基于 `CultureInfo.InvariantCulture` 的安全 `TryParse`，非数值原始字段返回 `null` 而不抛出 `FormatException`。
