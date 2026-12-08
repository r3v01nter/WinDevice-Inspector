# TASK-0005-R2 实机与日志证据目录说明

- 主机：`DESKTOP-H8FIMHM`（Windows 11 Build `26300`, `X64`, `.NET SDK 10.0.404` / `.NET Runtime 10.0.15`）
- `DELIVERY/TASK-0005/logs/build-release.log`：Release 全方案编译原始日志（0 警告 0 错误）。
- `DELIVERY/TASK-0005/logs/test-release.log`：xUnit 全量测试控制台日志（`Core: 7/7`, `ReportingAndPersistence: 35/35`, `Collectors: 43/43`, 合计 `85/85 Passed`）。
- `DELIVERY/TASK-0005/logs/test-results/*.trx`：Visual Studio TRX 结构化测试结果文件（3 个测试程序集各 1 份）。
- `DELIVERY/TASK-0005/logs/publish-release.log`：`win-x64` 单文件自包含 EXE 发布日志及最终大小/SHA-256。
- `DELIVERY/TASK-0005/evidence/live-win11-verification.log`：Windows 11 实机 UIAutomation 全流程校验日志（15 项树节点、表头、专项扫描引导、13 个模块复选框、全面扫描、启动与系统健康视图、`RUNTIMES_COUNT=70`、脱敏副本 SHA-256 不可变性及 `ExitCode=0`）。
