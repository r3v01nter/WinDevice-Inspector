# TASK-0002｜Stage D-R1 最终技术复核与缺陷收尾回执

- **仓库**：`https://github.com/r3v01nter/WinDevice-Inspector`
- **分支**：`delivery/TASK-0002-StageD-R1`
- **复核前 GitHub 实际 HEAD**：`a045d02b7b070f6d7e3e80ac65eb34bc48c3f528`（父提交 `5a5210e01e5e81f21df2bc525836e7349f901f1e`，Stage D MVP 基线 `9254fb402d47945c37e2b9d28a4d94ddac6d4b4c`）
- **本轮收尾父提交**：`a045d02b7b070f6d7e3e80ac65eb34bc48c3f528`（严禁重写历史，严禁修改 `main`）

## 一、第一阶段：GitHub 实际状态核验结果
已直接读取 GitHub 线上仓库 `delivery/TASK-0002-StageD-R1` 分支并逐文件比对 SHA-256：
1. 最新 HEAD 确认为 `a045d02b7b070f6d7e3e80ac65eb34bc48c3f528`，直接父提交为 `5a5210e01e5e81f21df2bc525836e7349f901f1e`。
2. `5a5210e..a045d02` 仅新增/更新 4 个文档与实机报告归档文件（`R1_FILE_MANIFEST.md`、`R1_SHA256SUMS.txt`、`TASK-0002_StageD_R1_进度与实机验收回执.md`、`usb_acceptance_evidence/WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt`），未改动任何源码。
3. 11 个 R1-v3 源码与测试文件的 SHA-256 与线上 `R1_SHA256SUMS.txt` 逐一字节级一致；归档 U 盘报告 `WDI_全面扫描_DESKTOP-H8FIMHM_20261204_213359_077_65a9056e.txt` SHA-256 (`877147c2e729f2c0a88fe1d409f1d858a1cfeed11b6636c15be66454ad4b2195`) 与声明完全一致。

## 二、第二阶段：三项核心问题深度复核与本次收尾修复
经逐行代码复核，发现并修复了 **2 处真实边界缺陷**，同时补齐了 **5 项自动化测试**：

1. **缺陷 #1（已修复）— `ScanEngine.cs` 模块超时误判内部失控 WMI 线程状态**：
   - **根因**：当 `ScanEngine` 模块超时触发 `linkedCts` 时，内部 `WindowsCimSystemQueryClient.QuerySingleClassAsync` 会立即捕获取消并抛出 `ScanOperationCanceledException(UnderlyingWorkerStillRunning: true)`；此时外层 `moduleTask.IsCompleted` 已变为 `true`，原 `ScanEngine` 仅检查 `!moduleTask.IsCompleted` 会将其误判为 `CooperativelyStoppedAfterTimeout`，掩盖底层 WMI 线程仍在后台运行的事实。
   - **修复**：在 `ScanEngine.cs` 超时分支显式检查 `ex is ScanOperationCanceledException { UnderlyingWorkerStillRunning: true } || !moduleTask.IsCompleted`，确保如实记录 `DetachedBackgroundWorkerStillRunning`、`MODULE_TIMEOUT_DETACHED` 及内部原始错误信息。
2. **缺陷 #2（已修复）— `PortableReportStore.cs` 长文件名碰撞重试截断 GUID 后缀**：
   - **根因**：`attempt > 16` 时使用 `$"{baseName}_{Guid.NewGuid():N}"[..Math.Min(baseName.Length + 7, 120)] + ext`，当 `baseName.Length >= 120` 时会直接把末尾 GUID 截掉，导致重试退化为相同文件名。
   - **修复**：先裁剪 `baseName` 至 `Math.Max(1, 120 - shortGuid.Length - 1 - ext.Length)`，再拼接 `_{shortGuid}{ext}`，保证任何长度主机名均保留 8 位随机 GUID。
3. **测试覆盖补强（新增 5 项，总计预计 20 项）**：
   - `Module_Timeout_With_Inner_Detached_Cim_Worker_Is_Not_Misclassified_As_Cooperatively_Stopped`
   - `Five_Consecutive_Saves_With_Identical_Name_Preserve_All_Files_Without_Overwrite`
   - `Different_ScanModes_At_Same_Timestamp_And_Same_ScanId_Produce_Distinct_Filenames`
   - `Primary_Write_IOException_Preserves_FailureReason_Triggers_Fallback_And_Cleans_Temp_Files`
   - `TargetedScan_ZhCn_And_EnUs_Preserve_Raw_Evidence_And_Consistent_Labels_Including_MatchedCountZero`

## 三、五类验证证据严格区分台账（Final Closure v3 终验更新）

| 类别 | 项目 | 当前状态 |
| :--- | :--- | :--- |
| **1. 已由代码和自动化测试验证** | 全部 **20 项**单元测试（Core `3/3` + Collectors/Engine `7/7` + Reporting/Persistence `10/10`） | **已通过**（`dotnet test` Exit Code `0`，`20` Passed / `0` Failed / `0` Skipped） |
| **2. 已由 Antigravity 实际运行验证** | Windows 11 Build `26300` / `.NET SDK 10.0.404` `dotnet build`（0 警告 0 错误）、`dotnet test`（20/20）、`PortableWinX64` 单文件发布 | **已通过**（`WinDeviceInspector.exe` = `65,037,446` Bytes / SHA-256 `5528c98b896571d4f29bd74c510a7b5b22bd5dc8f31c427c8ccf09b0b298950b`，未入库） |
| **3. 已由用户物理 U 盘实测** | `DESKTOP-H8FIMHM`（Win11 Pro 26300）U 盘 `F:\win-x64-portable` 管理员权限运行、真实中文 TXT 报告（UTF-8 BOM + CRLF、防覆盖重复运行） | 已实测并归档至 `stageD_delivery_docs/usb_acceptance_evidence/` |
| **4. 尚未执行（Not run）** | ① UAC 用户拒绝后降级实机验收（`ERROR_CANCELLED 1223`）<br>② 英文模式（`en-US`）U 盘实机导出<br>③ 物理只读介质另存为弹窗实测<br>④ Process Monitor 零注册表/零系统盘写入捕获 | **`Not run`**（严格保留，绝不以单元测试冒充物理验收） |
| **5. 无法验证及其原因** | Linux 沙盒内执行 Windows `.NET 10` / WPF 构建、WMI 真机调用与物理 U 盘测试 | 无 `.NET 10 SDK` 与 Windows 11 桌面环境，由 Antigravity 与用户真机验证完成 |

## 四、收尾复测失败证据与 v2 → v3 修正及最终通过记录
- **v1 实测结果**：`dotnet build` 与 `dotnet publish` 均 Exit Code 0（`65,036,790` Bytes），`19/20` 单元测试通过；新增用例 `Module_Timeout_With_Inner_Detached_Cim_Worker_Is_Not_Misclassified_As_Cooperatively_Stopped` 捕获到真实竞态缺陷：`moduleTask.WaitAsync(linkedCts.Token)` 优先抛出自身的 `TaskCanceledException`，随后 `moduleTask` 以 `ScanOperationCanceledException` 进入异常态，仅检查 `ex` 无法读取被遮蔽的内部异常。
- **v2 定点修复与实测结果**：`dotnet build` 与 `dotnet publish` 均 Exit Code 0（`65,037,064` Bytes），`19/20` 通过；同一用例暴露出 .NET `AsyncTaskMethodBuilder` TPL 特性：当 `async Task<T>` 抛出 `OperationCanceledException` 子类（`ScanOperationCanceledException`）时，任务状态进入 `TaskStatus.Canceled`（`IsCanceled = true`、`IsFaulted = false`、`moduleTask.Exception = null`），仅靠检查 `IsFaulted` 仍无法取回异常。
- **v3 定点修复与终验结果（Windows 11 x64 `10.0.26300` / `.NET SDK 10.0.404`）**：
  - 将辅助方法升级为 `async Task<ScanOperationCanceledException?> FindInnerDetachedExceptionAsync`，当 `moduleTask.IsCompleted` 时显式执行 `await moduleTask.ConfigureAwait(false)` 并在 `catch (ScanOperationCanceledException soc) when (soc.UnderlyingWorkerStillRunning)` 中无损解包 `TaskStatus.Canceled` 携带的原始异常对象。
  - `dotnet build .\WinDeviceInspector.sln -c Release`：**Exit Code `0`**，`0` Warnings / `0` Errors（`00:00:04.37`）。
  - `dotnet test .\WinDeviceInspector.sln -c Release --logger "console;verbosity=normal"`：**Exit Code `0`**，**`20` Passed / `0` Failed / `0` Skipped**：
    - `WinDeviceInspector.Core.Tests`：`3/3` Passed（`0.6567 秒`）
    - `WinDeviceInspector.ReportingAndPersistence.Tests`：`10/10` Passed（`0.7332 秒`）
    - `WinDeviceInspector.Collectors.Tests`：`7/7` Passed（`1.4017 秒`，含 `Module_Timeout_With_Inner_Detached_Cim_Worker_Is_Not_Misclassified_As_Cooperatively_Stopped` [123 ms]）
  - `dotnet publish src\WinDeviceInspector.App\WinDeviceInspector.App.csproj -p:PublishProfile=PortableWinX64`：**Exit Code `0`**。
    - 发布路径：`src\WinDeviceInspector.App\bin\Release\net10.0-windows\publish\win-x64-portable\WinDeviceInspector.exe`（不入库）
    - 精确体积：**`65,037,446` Bytes**（`62.02 MiB` / `65.04 MB`）
    - SHA-256：`5528c98b896571d4f29bd74c510a7b5b22bd5dc8f31c427c8ccf09b0b298950b`
