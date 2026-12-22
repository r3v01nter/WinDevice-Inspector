# 任务中心

这里是 WinDevice Inspector 的中文项目管理入口。当前发布基线为 v1.3.2，当前活动评测任务为 TASK-0010。

## 当前项目状态（2026-12-22）

- **当前正式发布基线**：v1.3.2（旗舰版 .NET 10 WPF + 原生 Win32 C11 兼容版）。
- **当前主分支**：`main`；TASK-0010 使用独立审查分支，不直接修改 main。
- **当前活动任务**：[TASK-0010 深度评测与残余风险闭环](../../DELIVERY/TASK-0010/README.md)。
- **任务分支**：`review/TASK-0010-deep-evaluation`。
- **当前 PR**：[Draft PR #23](https://github.com/r3v01nter/WinDevice-Inspector/pull/23)，保持 Draft，未合并。
- **任务状态**：首轮深度评测、修复及双 CI 已提交；ChatGPT 独立审计发现两份历史 TRX 有已知隐私残留。负责人明确决定两份文件原样保留、不脱敏；补充任务 TASK-0010-S1 待执行。
- **历史 TRX 例外**：仅 TASK-0007 与 TASK-0008 各一份 `full-tests.trx`，原始内容不得修改/删除/移动。例外必须精确绑定路径与 Git blob SHA，其他 TRX 一律正常扫描。
- **IPv6 自动脱敏**：继续锁定关闭，未获得解除安全门禁授权。
- **未验证边界**：XP/Win7 实机、旗舰版多 DPI / SoftDark 实机复核、交互式 UAC 等仍需真实证据。

## 从这里开始

1. [主任务书 TASK-0010](../../DELIVERY/TASK-0010/TASK-0010_深度评测与残余风险闭环任务书.md)
2. [补充任务书 TASK-0010-S1](../../DELIVERY/TASK-0010/TASK-0010-S1_PII扫描边界补强与历史TRX明确例外.md)
3. [TASK-0010 任务索引](../../DELIVERY/TASK-0010/README.md)
4. [TASK-0010 专用收件目录](../../DELIVERY/INBOX/待交付/TASK-0010/README.md)
5. [交付中心](../../DELIVERY/README.md)
6. [唯一手动交付入口](../../DELIVERY/INBOX/README.md)
7. [产品需求总纲](../完整设备诊断与报告导出需求.md)
8. [技术架构](../TECHNICAL_ARCHITECTURE.md)
9. [更新日志](../../CHANGELOG.md)

## 职责与授权

- **项目负责人**：需求决策、授权、手动上传、最终验收。
- **执行者（Gemini / Antigravity）**：按任务书研究、修改、构建、测试和交付。
- **ChatGPT**：独立审计、缺陷复核、任务书与索引维护；不擅自合并 main 或发布版本。

## 状态规则

“已建立”“执行中”“已提交”“独立审查通过”“本机验证通过”“负责人验收”和“已归档”是不同状态，不得互相替代。

历史 TASK-0005 至 TASK-0008 的任务材料和证据保留，不因 TASK-0010 成为当前任务而删除。
