# TASK-0002｜Stage D-R1 未完成项目与已知问题清单

## 一、本轮尚未在 Windows 实机执行的事项
1. Windows 11 x64 `dotnet build -c Release`、`dotnet test -c Release` 与 `PortableWinX64` 单文件发布（待 Antigravity 本机实测回填）。
2. 用户本机 U 盘实机验收（含默认启动 UAC 同意/拒绝降级、U 盘只读介质另存、离线运行验证）。

## 二、已知技术边界（如实记录）
1. Windows 原生 `System.Management.ManagementObjectSearcher.Get()` 为同步 COM/WMI 调用，底层在极端卡死场景下可能无法立即响应托管取消令牌；当前 R1 通过 `LongRunning` 后台线程隔离 + 诚实记录 `DetachedBackgroundWorkerStillRunning` 防止阻塞 UI 与伪装已取消，待 Stage E/F 评估是否对特定 WMI/CIM 模块引入进程级或原生 MI API 进一步增强。
2. 报告第 3、6、7、8、9、10、11、12、13 章仍属 Stage E–G 范围，继续明确标记为 `NotExecuted`（绝不伪装为成功）。
