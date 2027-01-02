# 任务中心

这里是 WinDevice Inspector 的中文项目管理入口。当前发布基线为 v1.3.2（`main` @ `e8df05f`），当前活动任务为 `AUDIT-20270102-B1`（2027-01-02 严审第一批 P1，分支 `fix/audit-20270102-batch1-p1`），详见[当前任务](当前任务.md)。

## 当前项目状态（2027-01-02）

- **当前活动任务**：`AUDIT-20270102-B1`（12 条 P1：`B1–B10`、`A1`、`A2`），负责人已于 2027-01-02 批准在专属分支启动整改。
- **当前正式发布基线**：v1.3.2（tag `082a89a`；`main` @ `e8df05f` 领先未发版；新版本发布仍待第一批至第五批验收与负责人授权）。
- **主线与 PR 收敛**：`fix/deep-audit-hardening`（PR #24）已整合 `review/TASK-0010-deep-evaluation`（`5fdd909`）、`origin/main`（`bec9613`，完整保留 `sync-from-gdrive.yml`）、深度审计修复、TASK-0010-S1 扫描门禁、CPM（`Directory.Packages.props`）、`.gitattributes`、Dependabot、PR 模板与 `CODEOWNERS`。
- **历史 TRX 例外**：详见 [docs/PII_EXCEPTIONS.md](../PII_EXCEPTIONS.md)。仅 TASK-0007 与 TASK-0008 各一份 `full-tests.trx`，原样未脱敏、不计为“无隐私残留”，精确绑定路径 + Git blob SHA。
- **用户核心原则**：软件实时界面与默认保存的**原始报告 100% 保留真实公网 IPv4 / IPv6 与全部硬件信息**；脱敏仅在主动导出分享副本时触发。IPv6 自动脱敏继续锁定关闭。
- **未验证边界**：XP/Win7 实机、旗舰版多 DPI / SoftDark 实机复核、`v1.3.x` 新截图、交互式 UAC、代码签名与 `MainViewModel`/`MainWindow` 渐进拆分仍待后续。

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
