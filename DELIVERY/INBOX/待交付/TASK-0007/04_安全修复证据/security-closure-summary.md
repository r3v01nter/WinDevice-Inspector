# TASK-0007 安全闭环修复证据

## 1. 文件对象身份闭环（WP-02 / WP-03）

- **文件**：`src/WinDeviceInspector.Persistence/LocalScanHistoryStore.cs`
- **机制**：
  1. `EnumerateDirectoryEntriesNt` 使用 `NtQueryDirectoryFile` 的 `FileIdBothDirectoryInformation` (`37`)，读取 `NextEntryOffset` (0)、`LastWriteTime` (24)、`FileAttributes` (56)、`FileNameLength` (60)、`FileId` (96) 与 `FileName` (104)。
  2. 打开子目录与 `.txt` 文件句柄后，调用 `GetFileInformationByHandleEx(FileIdInfo)` 验证 `FileId` 与枚举阶段一致，且目标位于已锁定根句柄内。
  3. 暴露 `internal static ClassifyNtStatus` 确保 NTSTATUS 到 `HistoryLoadStatus` 映射可被单元测试直接验证。

## 2. 严格竞争与安全测试证据（WP-04）

- **测试文件**：`tests/WinDeviceInspector.ReportingAndPersistence.Tests/Task0006SecurityEnumerationTests.cs`
- **执行命令**：`dotnet test tests\WinDeviceInspector.ReportingAndPersistence.Tests\WinDeviceInspector.ReportingAndPersistence.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Task0006SecurityEnumerationTests" --logger "console;verbosity=detailed"`
- **完整日志**：`07_测试与构建证据/security-tests.log`
- **结果**：退出码 `0`（所属项目 `WinDeviceInspector.ReportingAndPersistence.Tests` 全量 58/58 通过，0 失败，0 跳过）。

## 3. 系统健康与启动项探测硬化（WP-05）

- **文件**：`src/WinDeviceInspector.Collectors/WindowsSystem/SystemHealthAndStartupProbe.cs`、`src/WinDeviceInspector.Core/Models/Task0004Models.cs`
- **修复点**：
  - `QueryScheduledTasksWithStatus`：保留并记录每个任务文件夹的枚举错误与失败计数 `ScheduledTasksFailedCount`，不再静默吞掉异常。
  - `QueryInfrastructureHealthWithStatus`：
    - 使用 `root\Microsoft\Windows\Storage` 的 `MSFT_Partition WHERE GptType='{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}'` 查询标准 UEFI ESP 分区，异常处理使用 `NativeApiNamespace.ComOrWmi`。
    - 为 `EvtQuery` 失败补充 `Marshal.GetLastWin32Error()` 记录，区分 `PermissionDenied` (`5`/`1314`) 与 `Failed`。
