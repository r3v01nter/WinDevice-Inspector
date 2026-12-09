# WinDevice-Inspector TASK-0005 交付说明 | Delivery README

> **当前活动轮次：R5（目录句柄移动安全最终闭环）**
>
> - [打开 R5 任务书](TASK-0005-R5_目录句柄移动安全最终闭环任务书.md)
> - [R5 任务书原始文本（Raw）](https://raw.githubusercontent.com/r3v01nter/WinDevice-Inspector/delivery/TASK-0005-Final-Completion/DELIVERY/TASK-0005/TASK-0005-R5_%E7%9B%AE%E5%BD%95%E5%8F%A5%E6%9F%84%E7%A7%BB%E5%8A%A8%E5%AE%89%E5%85%A8%E6%9C%80%E7%BB%88%E9%97%AD%E7%8E%AF%E4%BB%BB%E5%8A%A1%E4%B9%A6.md)
> - 当前执行分支：`delivery/TASK-0005-Final-Completion`
> - 当前任务状态：待 Gemini / Antigravity 执行；完成后交 ChatGPT 独立审计。
> - R4 审计未通过项仍未关闭；R5 未通过前不得正式发布、合并主分支或清理交付区。

## 项目与任务基线

- **项目仓库**：`r3v01nter/WinDevice-Inspector`
- **任务编号**：`TASK-0005`
- **原始基线**：`delivery/TASK-0004-BaseVersion`（基线提交 `322f3c1e1c6b4926681a5b66ec3ec848171d4029`）
- **目标版本**：`v1.0.0`（Windows x64 便携只读单文件版；正式发布仍受审计门禁约束）
- **角色分工**：Gemini（技术架构、代码与测试） / Antigravity（Windows 本机构建、测试、实机验证与交付） / ChatGPT（独立审计）

## 目录导航

| 内容 | 位置 |
|---|---|
| 当前执行任务书 R5 | [TASK-0005-R5](TASK-0005-R5_目录句柄移动安全最终闭环任务书.md) |
| R4 完成回执（历史证据） | [R4 Completion Report](TASK-0005-R4-Completion-Report.md) |
| R4 任务书（历史版本） | [R4 Task Book](TASK-0005-R4_最终路径安全与发布证据闭环任务书.md) |
| 历史实现报告 | [Full Implementation Report](TASK-0005-Full-Implementation-Report.md) |
| 历史测试报告 | [Test Report](TASK-0005-Test-Report.md) |
| 安全与隐私报告 | [Security and Privacy Report](TASK-0005-Security-and-Privacy-Report.md) |
| 校验清单 | [SHA256SUMS](SHA256SUMS.txt) |
| 证据目录 | [evidence/](evidence/) |
| 执行日志 | [logs/](logs/) |

> 本目录保留 R1-R4 历史材料作为审计证据。历史报告不自动代表当前状态；当前执行要求以 R5 任务书为准。

## 不可妥协红线

- 严禁修改 `main` 与 `delivery/TASK-0003-StageE-Expanded`。
- 严禁将 `.exe`、`bin/`、`obj/`、真实扫描报告、`.wdi_history/`、`.wdi_config/` 或任何个人隐私提交到 GitHub。
- IPv6 自动脱敏严格保持关闭锁定（`DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)`）。
- 不得将 Antigravity 验证主机冒充为用户本人电脑。
- UI 视觉方案由项目负责人确定；后续审计不擅自要求视觉风格重做，只核查功能绑定和数据显示正确性。
- R5 完成后必须等待 ChatGPT 独立审计；未获明确授权不得合并、正式发布或清理交付区。
