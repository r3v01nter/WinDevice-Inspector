# 构建与测试环境信息

- **操作系统**：Microsoft Windows NT 10.0.26300.0（Windows 11 `26H2`，Build `26300.9974`）
- **.NET SDK**：`10.0.404`
- **构建配置**：`Release`（`-p:NuGetAudit=false`），0 警告、0 错误
- **自动化测试汇总**：总计 `133` 项，通过 `133` 项，失败 `0` 项，跳过 `0` 项
  - `WinDeviceInspector.Core.Tests`：29 / 29 通过（84 ms）
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：58 / 58 通过（1 s）
  - `WinDeviceInspector.Collectors.Tests`：46 / 46 通过（5 s）
- **证据文件**：
  - `restore.log`
  - `release-build.log`
  - `full-tests.log`
  - `security-tests.log`
  - `ui-tests.log`
  - `publish.log`
  - `trx/full-tests.trx`
