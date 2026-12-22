# TASK-0003-AUDIT-R6｜IPv6 脱敏完整性闭环与候选边界修复说明

- **分支**：`delivery/TASK-0003-StageE-Expanded`（基线 `153c2aa7104aa480f0ae09bd14f9cecd7e71db0a`）
- **检测器版本**：`R6-ipaddress-v2`
- **修复内容**：
  1. **R5-01 原始发现与处理完整性闭环**：在 `verify_independently` 中建立逐行发生次数对齐校验（`raw_found_count`、`raw_unique_count`、`redacted_count`、`residual_count`、`unprocessed_count`、`manual_review_count`、`line_trace`）；任意行出现 `unprocessed_count > 0`（例如人为模拟漏替换）或 `residual_count > 0` 均强制判定 **`FAIL`**；无 `--raw-reference` 时 IPv6 完整性与章节完整性均严格标为 **`NOT VERIFIED`**（Exit Code 2）。
  2. **R5-02 标点边界识别**：新增 `strip_trailing_sentence_punct()`，仅剥离候选末尾文本标点（`.`、`,`、`;`），完整保留 `::ffff:192.0.2.1.` 内部 IPv4 句点与句子末尾原标点，并通过 6 组标点边界测试（含 `fe80::1.`、`fe80::1,`、`(fe80::1)`、`[fe80::1]`、`::ffff:192.0.2.1.`、`fe80::1%Ethernet.`）。 <!-- pii-allow: RFC/design example -->
  3. **端到端测试补强**：`test_ipv6_and_ipv4_sanitizer.py` 扩展至 **13 组完整单元/边界/端到端测试**，包含专门的负面测试 `test_e2e_04_deliberate_missed_redaction_blocks_pass_with_fail` 证明漏替换必然阻断 `PASS`。
