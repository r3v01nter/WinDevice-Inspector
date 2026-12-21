# TASK-0004 全量技术功能一次性实现、构建测试与 Win11 验证报告（`TASK-0004-Full-Implementation-Report.md`）

- **任务编号**：`TASK-0004`（V4 / FULL IMPLEMENTATION）
- **目标开发分支**：`delivery/TASK-0004-BaseVersion`（从 `origin/delivery/TASK-0003-StageE-Expanded` @ `22aaafafe30c68c4b6157fc32ac30fc9aded90fb` 完整创建，为 `8f73be59048a604e1e14b95c45b9658836ac9e6c` 正常最新后代）
- **源码与测试提交 SHA**：`4a1c04784e55fdad2eb9de21fd561d3df1fc2224`
- **构建与实测验证机（脱敏）**：`HOST-a7548c74` ｜ `Windows 11 Pro 26H2`（OS Build `26300.9974`, `X64`）｜ `.NET SDK 10.0.404` / Runtime `10.0.15` ｜ 会话权限：`StandardUser`（Medium Mandatory Level）
- **架构拓扑**：保持 6 源码项目 + 3 xUnit 测试项目不变（`Persistence` 零引用 `Collectors`/`Engine`）；零新增外部 NuGet 依赖（纯 .NET 10 + 已有 `System.Management` + 原生 Win32 P/Invoke）。
- **诚实交付状态**：Release 构建（`0 Warning / 0 Error`）、全量 xUnit 自动化测试（`48 / 48 PASS`）、`PortableWinX64` 单文件便携发布（`65,182,126` bytes）与 Win11 `StandardUser` 全模块/报告/脱敏/历史/EXE UI 实机验证已全部完成；交互式 Windows UAC 弹窗的“管理员点击通过”与“用户点击拒绝 (`1223`)”两场景因受非提权会话与 Secure Desktop 隔离限制，诚实标注为 `NOT VERIFIED`，待桌面手工点选复测及 ChatGPT 独立审计。

---

## 一、实机构建、测试与 Win11 实机运行中定位并修复的缺陷清单

1. **编译缺陷修复（首轮 `dotnet build -c Release` 发现并修复）**：
   - `src/WinDeviceInspector.Collectors/Drivers/DriverInventoryCollector.cs`：`QueryClassRowsAsync` 调用缺少 `wmiNamespace` 与 `timeout` 参数，且误用 `q.Status`/`q.ExecutionState`（实际返回 `CimMultiRowQueryOutcome`），改为传入 `@"\\.\root\cimv2"` 与 `TimeSpan.FromSeconds(10)`，并使用 `NativeErrorClassifier` 精确映射失败/超时状态与 `DetachedBackgroundWorkerStillRunning`。
   - `src/WinDeviceInspector.App/Views/MainWindow.xaml.cs`：`NativeDisplayClient` 与 `NativePowerClient` 构造调用缺少 `cim` 参数，补齐传入 `cim`。
   - `src/WinDeviceInspector.App/ViewModels/MainViewModel.cs`：补充 `using WinDeviceInspector.Persistence;` 解析 `LocalScanHistoryStore`。
   - `tests/WinDeviceInspector.Core.Tests/ErrorAndRawEvidenceTests.cs`：修正 `"E:\"` 未转义引号语法错误为 `@"E:\"`。
   - `tests/WinDeviceInspector.Collectors.Tests/Task0004FullCollectorsTests.cs`：同步 `StubCimClient` 至现行 `INativeSystemQueryClient` 契约与 `CimMultiRowQueryOutcome`。
2. **报告本地化与测试对齐修复（首轮 `dotnet test` 4 项失败定位修复）**：
   - `src/WinDeviceInspector.Reporting.Txt/BilingualTxtReportGenerator.cs`：修正页尾 `End of Report | {L(...)}` 重复与泄露问题为 `L("报告结束", "End of Report")`；将 `Privilege` 独占一行以保证 `LocalScanHistoryStore` 从 TXT 头文件重建时准确解析 `Administrator`/`StandardUser`（无拼接残留）；补齐 Ch14 事件模块 `MatchedCount=0` 诚实说明；将 `USB 拓扑`/`显示器`/`音频` 分节头改为使用 `L(...)`。
   - `tests/WinDeviceInspector.ReportingAndPersistence.Tests/TxtAndPortableStoreTests.cs`：更新 4 处旧 Stage D/E 过时字面量断言（如 `[03] 显卡信息与驱动` → `[03] GPU 信息`、`NotExecuted` → `NotRun/Skipped`）对齐 TASK-0004 官方 15 章与八态契约。
3. **Win11 实机 WMI 与硬件字段修复（首次 Win11 实机运行捕获并修复）**：
   - `src/WinDeviceInspector.Core/Classification/NativeErrorClassifier.cs`：新增 `ClassifyWmiStatusName()` 及 `System.Management.ManagementException.ErrorCode` 识别。此前 WMI `AccessDenied` 仅返回通用 HRESULT `0x80131501` 导致被误判为 `Failed`，修复后 `Win32_EncryptableVolume`、`MSFT_StorageReliabilityCounter`、`Win32_Tpm` 在 StandardUser 下正确分类为 `PermissionDenied`。
   - `src/WinDeviceInspector.Collectors/Storage/NativeStorageQueryClient.cs`：修复 `MSFT_Partition` 查询不存在字段 `Type` 导致返回 `0` 分区的真实环境缺陷，改为查询 `MbrType` + `GptType` 并映射 `EFI`/`MSR`/`Recovery`/`BasicData`；完善 `MSFT_Disk.OperationalStatus` `53264` 解码为 `Online(53264)`；在错误码中保留 `WMI_{ErrorCode}_0x{HResult}`。
   - `src/WinDeviceInspector.Collectors/SystemInfo/BasicSystemAndHardwareCollector.cs`：补充采集 `Win32_PhysicalMemory`（`RAM` 对象编号与 DIMM 明细）、`Win32_PhysicalMemoryArray.MemoryDevices`（内存插槽数）、`Win32_OperatingSystem` 启动/可用内存、主板与 BIOS 版本/序列号、CPU 厂商/架构/插槽及 `kernel32:GetFirmwareType` 固件模式（实机 `UEFI`）。
4. **便携 EXE WPF 启动崩溃修复（首次实机启动 EXE 捕获并修复）**：
   - `src/WinDeviceInspector.App/Views/MainWindow.xaml` & `MainViewModel.cs`：`ProgressBar.Value` 默认采用 `TwoWay` 绑定导致绑定 `private set` 的 `ProgressPercent` 时启动抛出 `InvalidOperationException`；将 `ProgressBar.Value` 及只读 `DataGrid` 列显式改为 `Mode=OneWay`，并在默认权限横幅显示 `_elevationResult.Status`。重编重发后 `WinDeviceInspector.exe --no-auto-elevate` 实机成功显示主窗体、3 标签页、4 按钮与 13 模块框并正常退出（`ExitCode=0`）。

---

## 二、最终构建、测试、便携发布与真机汇总

- **Release 构建**：`dotnet build WinDeviceInspector.sln -c Release` → `已成功生成。0 个警告，0 个错误`。
- **全量 xUnit 测试**：`dotnet test WinDeviceInspector.sln -c Release --no-build --logger "console;verbosity=normal"` → **48 / 48 通过**（Core `7`、ReportingAndPersistence `14`、Collectors `27`；`0` 失败、`0` 跳过）。
- **便携单文件发布**：`dotnet publish src/WinDeviceInspector.App/WinDeviceInspector.App.csproj -c Release -p:PublishProfile=PortableWinX64` → `WinDeviceInspector.exe` 大小 **`65,182,126` bytes**，SHA-256 **`80AD4EDD8790587B1249F4A30BB366853FB917A62C484B5E20BF7D1397BD9FE3`**（仅保留在本地构建目录，严禁提交至 Git）。
- **Win11 实机矩阵**：`10` `PASS` / `0` `FAIL` / `2` `NOT VERIFIED`（交互式 UAC 通过与拒绝两场景受非提权会话 Secure Desktop 隔离未自动化点击）。
