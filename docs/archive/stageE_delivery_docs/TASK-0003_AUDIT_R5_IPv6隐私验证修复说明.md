# TASK-0003-AUDIT-R5｜IPv6 隐私识别与验证修复说明

- **分支**：`delivery/TASK-0003-StageE-Expanded`（基线 `6c61099e7f4a4c693bb76bfce868b0ddb4e99e2d`）
- **修复文件**：`stageE_delivery_docs/scripts/sanitize_and_verify_stagee_report.py`（检测器版本标识：`R5-ipaddress-v1`）
- **新增测试**：`stageE_delivery_docs/scripts/test_ipv6_and_ipv4_sanitizer.py`
- **实现方案**：
  1. 废弃旧版单一 `IPV6_RE` 正则，改用边界感知候选提取 + Python 标准库 `ipaddress.IPv6Address` 权威解析；
  2. 完整覆盖完整展开、压缩、环回 (`::1`)、未指定 (`::`)、链路本地 (`fe80::1`)、全局单播 (`2001:db8::1234`)、带区域标识 (`fe80::1%12`、`fe80::1%Ethernet`) 与 IPv4-mapped (`::ffff:192.0.2.1`) 全部 8 类 IPv6 形式； <!-- pii-allow: RFC/design example -->
  3. 脱敏顺序优先于 IPv4 脱敏，确保 `::ffff:192.0.2.1` 与区域标识原子替换为 `<REDACTED_IPV6>`，不遗留内嵌 IPv4 或网卡区域后缀； <!-- pii-allow: RFC/design example -->
  4. 明确排除普通时间 (`12:30:45`)、日期时间、驱动版本号、MAC 地址与 GUID，且对疑似畸形 IPv6 候选标为 `MANUAL_REVIEW`；
  5. JSON 报告中明确区分 `raw_found_count`、`redacted_count`、`residual_count` 与 `manual_review_count`；当真实报告本身含 0 条 IPv6 时，如实注明真实报告未出现 IPv6、IPv6 能力由独立单元测试验证，绝不虚报“真实 IPv6 脱敏成功”。
