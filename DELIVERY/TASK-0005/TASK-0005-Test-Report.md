# TASK-0005 自动化测试与实机验证报告

## 1. 自动化测试覆盖结构
本次在 `TASK-0004` 既有 48 项测试基础上，新增 26 项高质量单元测试与 1 项 Ch10 VPN 失败渲染测试（实测总计 **75 项**：Core `7` + ReportingAndPersistence `29` + Collectors `39`）：
- **`WinDeviceInspector.Core.Tests`**：8 态模型、原生错误分类、对象 ID 13 前缀注册表、原始证据结构。
- **`WinDeviceInspector.Collectors.Tests`**（含新增 `Task0004EdgeAndEnrichmentTests.cs` 12 项）：
  - `NativePowerClient` 7 项 AC/DC 子设置格式化 + 快速启动读取 + Win32 错误码映射 + 活动计划失败降级。
  - `ScanEngine` Ch01 芯片组/蓝牙摘要自动汇总、Ch10 VPN 失败关联、保留已有值与无设备诚实标注。
  - 6 大 TASK-0004 采集器（驱动、存储、网络、Windows 设置、安全、定向事件）的权限不足/失败/部分成功/空结果边界。
- **`WinDeviceInspector.ReportingAndPersistence.Tests`**（含新增 `Task0004RedactionPolicyAndHistoryTests.cs` 14 项）：
  - 双语/中文/英文报告渲染（含 Ch01 摘要与 Ch12 电源子设置）。
  - 脱敏策略单项开关、组合开关、全关开关、原始报告 SHA-256 不可变性、IPv6 硬门禁。
  - `LocalScanHistoryStore` 索引缺失重建、损坏隔离重建、条目与文件删除、路径穿越拦截。
  - `UserSettingsStore` 读写、损坏 JSON 回退、非法主题校正与 IPv6 强制锁定 `false`。
  - `InMemorySafeLogger` 路径/MAC/IPv4/序列号/IPv6 日志脱敏。

## 2. 本机执行结果（已实测回填）
- **测试机器环境**：`HOST-a7548c74` ｜ Windows 11 Pro `26H2`（OS Build `26300.9974`, `X64`，`StandardUser` Medium IL）
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（win-x64）
- **Release 编译结果**：`0` Warnings / `0` Errors（`dotnet build WinDeviceInspector.sln -c Release -p:NuGetAudit=false`，离线环境排除 NuGet 在线漏洞库查询 `NU1900` 后零警告零错误）
- **xUnit 执行统计**：Total=`75`, Passed=`75`, Failed=`0`, Skipped=`0`（Core `7/7` `0.5658s`、ReportingAndPersistence `29/29` `0.8568s`、Collectors `39/39` `1.1754s`）
- **Windows 实机功能核验**：运行发布的 `WinDeviceInspector.exe --no-auto-elevate` 验证单语言纯中文启动 + 顶部 `⇄ EN` / `⇄ 中文` 按钮 7 页面即时切换（`7/7`, `0` 裁切，含 `DataGrid` 列头与扫描后摘要刷新）、`SoftDark` 与 `UiLanguage=EnUs` 写入及重启重载、全面扫描 `13` 模块完成（`11 Success + 2 Partial`）、UTF-8 BOM + CRLF 15 章 TXT（Ch01 芯片组/蓝牙 + Ch10 VPN/VPN Failures + Ch12 8/8 电源设置）、设备筛选（`213` -> `30` USB）、脱敏导出原 SHA-256 不变且 IPv6=`DISABLED`、历史损坏索引隔离重建 `2` 条、`ExitCode=0`。UAC 交互通过/拒绝因安全桌面隔离维持 `NOT VERIFIED`。
