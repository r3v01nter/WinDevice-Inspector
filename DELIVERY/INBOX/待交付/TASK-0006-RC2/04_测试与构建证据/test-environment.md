# 测试与构建环境记录

- **执行日期**：2026-12-14
- **验证主机**：Antigravity 本地验证会话（非外部 CI，非用户桌面交互会话）
- **操作系统**：`Microsoft Windows NT 10.0.26300.0`（Windows 11 x64 Build 26300）
- **.NET SDK 版本**：`10.0.404`
- **构建配置**：`Release`（`-p:NuGetAudit=false`）
- **构建结果**：0 警告、0 错误（详见 `release-build.log`）
- **测试统计**：总计 **120** 项，通过 **120** 项，失败 **0** 项，跳过 **0** 项（详见 `full-tests.log`）
  - `WinDeviceInspector.Core.Tests`：17 通过 / 0 失败 / 0 跳过
  - `WinDeviceInspector.ReportingAndPersistence.Tests`：57 通过 / 0 失败 / 0 跳过
  - `WinDeviceInspector.Collectors.Tests`：46 通过 / 0 失败 / 0 跳过
