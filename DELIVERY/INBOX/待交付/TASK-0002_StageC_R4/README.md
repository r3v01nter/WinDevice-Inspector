# TASK-0002｜Stage C-R4 最终定点技术修正交付包

- **项目名称**：WinDevice-Inspector（`https://github.com/r3v01nter/WinDevice-Inspector`）
- **任务编号**：TASK-0002（Stage C-R4 最终定点修正）
- **完整历史追溯链**：R1 (`19ecb8000e857698d909ff5666d103eaca806699`) → R2 (`3d404cad470c31368542edd6ba8724e44d8e91d9`) → R3 (`42013ec3a2aea693bbc3f383bb3b67f4b4b031e6`) → **R4（新分支 `delivery/TASK-0002-StageC-R4`，完整保留 R1/R2/R3 历史目录，零覆盖）**
- **当前状态**：**待 ChatGPT 最终独立审查；未合并 `main`；未启动大规模编码；所有 Windows 实测项均为 `Not run`**。

## 本轮 5 项最终定点修正（`R3-01`–`R3-05`）
1. **`R3-01`**：修复 UAC 提权代码示例，改用 `ProcessStartInfo.ArgumentList` 逐项安全传参（支持中文/空格/特殊字符）、校验 `Environment.ProcessPath` 为空回退、仅 `ERROR_CANCELLED (1223)` 按用户拒绝处理、其它启动失败独立记录并明确成功/失败/取消三种结果下旧进程生命周期（`docs/05_新架构设计文档.md`、`docs/03_Windows_API与数据来源清单.md`）。
2. **`R3-02`**：彻底删除不存在的错误类名，改用真实存在的 `System.Diagnostics.Eventing.Reader.EventLogException` 及其真实派生类，按 `HResult`/Win32 错误码/异常类型联合判定并附 Microsoft Learn 来源（`docs/08_采集状态与错误模型.md`）。
3. **`R3-03` & `R3-05`**：重新核对 Microsoft Learn `.NET 10` 官方表与 Microsoft Lifecycle（统一 **Pacific Time (PT)** 时区口径），将 **Windows 11 26H2（Build 26300）** 的 `.NET 10` 支持状态如实标为 **`当前无法确认`**，精确分列 Win11 26H2/26H1/25H2/24H2 与 Win10 LTSC 2021/2019/1607 常规生命周期与付费 ESU（`docs/02_技术可行性矩阵.md`、`docs/05_新架构设计文档.md`、`docs/18_便携版运行测试矩阵.md`）。
4. **`R3-04`**：为 `RawEvidenceField` 增加机器可读的 `RawFieldUnavailabilityReason` 枚举，明确区分真正 `null`、空字符串 `""`、零长度字节 `[]` 与无法读取，定义未知类型/复杂结构保存规则与原始/解析值互不覆盖原则（`docs/07_数据模型设计.md`）。
