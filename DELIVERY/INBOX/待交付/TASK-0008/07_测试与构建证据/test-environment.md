# TASK-0008 构建与测试环境说明

- **操作系统**：Microsoft Windows NT 10.0.26300.0（Windows 11 `26H2`，Build `26300.9974`）
- **.NET SDK**：`10.0.404`
- **构建结果**：`dotnet build WinDeviceInspector.sln -c Release --no-restore -p:NuGetAudit=false` -> `0 警告、0 错误`（退出码 `0`）
- **自动化测试汇总**：总计 `150` 项，通过 `150` 项，失败 `0` 项，跳过 `0` 项
  - `WinDeviceInspector.Core.Tests`：36 / 36 通过（84 ms）
  - `WinDeviceInspector.App.Tests`：5 / 5 通过（226 ms）
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：59 / 59 通过（1 s）
  - `WinDeviceInspector.Collectors.Tests`：50 / 50 通过（5 s）
- **RC4 启动冒烟测试**：`WinDeviceInspector.exe --no-auto-elevate --portable-root <temp>` -> `RC4_SMOKE_ALIVE=True`，`RC4_HWND=2426204`
