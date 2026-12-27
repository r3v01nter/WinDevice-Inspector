# 交付中心｜DELIVERY

WinDevice Inspector 的统一交付管理入口。项目负责人手动上传执行者交付；ChatGPT 在明确触发后独立审查并维护索引。

## 当前活动任务

- **任务**：[TASK-0010｜v1.3.2 深度评测、残余风险闭环与发布文档校准](TASK-0010/TASK-0010_深度评测与残余风险闭环任务书.md)（含 [TASK-0010-S1](TASK-0010/TASK-0010-S1_PII扫描边界补强与历史TRX明确例外.md)）
- **任务目录**：[TASK-0010 README](TASK-0010/README.md)
- **执行分支**：`fix/deep-audit-hardening`（整合 `review/TASK-0010-deep-evaluation` `5fdd909` + `origin/main` `bec9613` + 深度审计修复）
- **历史例外清单**：[docs/PII_EXCEPTIONS.md](../docs/PII_EXCEPTIONS.md)（精确路径 + Git blob SHA；两份历史 TRX 未脱敏、原样保留）
- **状态**：已通过 PR #24 完成代码、S1 扫描器、CPM、`.gitattributes`、GitHub 治理与双端 CI 闭环（以 `main` 合并记录与 Actions 日志为准）。
- **当前正式发布基线**：v1.3.2（新二进制发版待负责人明确授权）。

## 历史交付

TASK-0005 至 TASK-0008 的历史任务书、收件材料和审查证据保留原样用于追溯。不得因当前任务更新而删除、覆盖或伪造归档状态。

## 固定入口

- [唯一收件入口：INBOX/待交付](INBOX/README.md)
- [TASK-0010 本轮交付目录](INBOX/待交付/TASK-0010/README.md)
- [TASK-0010 执行回执模板](INBOX/待交付/TASK-0010/TASK-0010_执行回执模板.md)
- [审查暂存区](REVIEW/README.md)
- [正式归档](ARCHIVE/README.md)
- [历史任务 TASK-0008](TASK-0008/README.md)

## 标准流程

1. 项目负责人确认任务书并将任务交给执行者。
2. 执行者按任务书完成研究、修复、测试和交付证据。
3. 项目负责人检查敏感信息后上传到 TASK-0010 专用目录。
4. ChatGPT 独立读取指定分支、源码、测试和证据。
5. 未通过材料保留并返修；通过后再按负责人授权处理后续流程。

## 分支与授权规则

- 每轮任务使用专用分支；禁止直接提交 main。
- 不得强推、改写历史、擅自合并 PR 或发布 Release。
- 不得删除历史分支、任务文件、审查记录或收件材料。
- 上传成功 ≠ 独立审查通过 ≠ 本机验证通过 ≠ 负责人最终验收 ≠ 已归档。
- 不得上传凭据、令牌、浏览器配置或真实设备扫描隐私数据。
