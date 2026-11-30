REV-TASK-0001-R16｜阶段 A 独立审计回执
一、审查对象
- 任务编号：TASK-0001
- 审查轮次：R16
- 审查结论：不通过，需 R17 定点返修
- R16 交付分支：delivery/TASK-0001-R16
- R16 Commit：347611e0720d297df5294c25fdbd8cd0ae9900cc
- 当前 main：987930053c1d70eba797eba9057289c6c3c052c6
- 阶段 A 收口 PR：#1
二、已确认通过的内容
1. R16 两层非循环分类结构已经明确区分纯上下文谓词与目标项 Whitelist。
2. EC-C8 已采用非循环定义，明确为 P13。
3. P1–P24 已形成唯一编号，Missing 与 EC-C8 的优先级顺序已明确。
4. R14-01 双入口、OriginalDataValidityStatus 继承和 Warnings 去重机制得到保留。
5. R13 全 245 域规范化方案得到保留。
6. R16 校验脚本已进入仓库，能够通过仓库相对路径定位文件。
7. TECHNICAL_ARCHITECTURE.md 已同步阶段 A 架构基线。
8. C-02 与 .sln 位置仍保留负责人决定权，没有发现正式工程文件提前创建。
三、阻断问题
R16-AUDIT-01：oplus 聚合实现违反 NonSuccessRank 规范
严重程度：阻断
文件：DELIVERY/INBOX/待交付/TASK-0001_阶段A_R16_状态模型校验脚本.py
正式方案第 2.3 节规定：
- Failed(5)
- PermissionDenied(4)
- Unavailable(3)
- Unsupported(2)
- Skipped(1)
不同非成功状态混合时必须返回 NonSuccessRank 较高者。
但脚本中的 oplus() 对所有不同的非成功状态一律返回 Failed。
反例：
- Unavailable ⊕ Unsupported 应为 Unavailable，脚本返回 Failed。
- PermissionDenied ⊕ Skipped 应为 PermissionDenied，脚本返回 Failed。
- Unsupported ⊕ Skipped 应为 Unsupported，脚本返回 Failed。
现有 343 组三元组测试只证明了错误实现本身的代数性质，没有证明其符合正式运算表。
返修要求：
1. 修正 oplus()，使其严格实现正式 NonSuccessRank 全序。
2. 将完整 49 格运算表纳入自动验证。
3. 为全部 5 种非成功状态的两两组合增加定向测试。
4. 重新执行全部 343 组三元组交换律、结合律、幂等性和封闭性测试。
5. 检查 ChildFailureSummary 中 CollectionStatus 的递归折叠结果。
6. 确保项目结构方案、TECHNICAL_ARCHITECTURE.md 与校验脚本采用完全一致的算法。
R16-AUDIT-02：ChildFailureSummary 摘要秩与叶子计数缺少交叉一致性验证
严重程度：阻断
文件：DELIVERY/INBOX/待交付/TASK-0001_阶段A_R16_状态模型校验脚本.py
现有 min_req_diag_rank() 没有为 skippedCount 设置最低诊断秩。
JSON 摘要验证也没有充分验证非成功叶子计数与 maxDataValidityRank 的最低要求。
已构造反例：
- skippedCount = 1
- totalLeafCount = 1
- maxDiagnosticRank = 0
- maxDataValidityRank = 0
- 外层 CollectionStatus = Skipped
- 外层 DiagnosticFinding = Unknown
- 外层 DataValidityStatus = Unverified
该组合可能通过当前脚本的摘要检查，但与 Skipped 叶子必须具有 Unverified 有效性及 Unknown 诊断最低秩的语义矛盾。
返修要求：
1. 明确所有叶子 CollectionStatus 对 EffectiveRank 和 DataValidityRank 的最低贡献。
2. 确保 Skipped 计数能够约束 MaxDiagnosticRank。
3. 确保所有非成功叶子计数能够约束 MaxDataValidityRank 至少达到 Unverified。
4. 明确 Success、Skipped、Unsupported、Unavailable、PermissionDenied、Failed 混合情况下的摘要最低秩。
5. 对 JSON 反序列化输入增加伪造摘要负向测试。
6. 将摘要计数、MaxDiagnosticRank、MaxDataValidityRank、外层状态四者纳入交叉一致性检查。
7. 保留现有 10 条递归校验规则，不得通过放宽校验条件解决问题。
四、R17 必须提交的验证证据
1. 修订后的完整 oplus() 算法。
2. 49 格完整运算表自动验证结果。
3. 全部 343 组三元组代数性质验证。
4. 所有非成功状态混合的定向测试。
5. ChildFailureSummary 计数与两个最大秩的交叉一致性测试。
6. 至少 5 个伪造摘要负向测试，包括 Skipped 单叶子反例。
7. L2–L4 多层递归测试。
8. R16 两层非循环分类、P1–P24 优先级和 R14-01/R13 历史测试全部保留。
9. 提交校验脚本源文件及完整原样 stdout，不得只提交本机运行截图。
五、权限与项目状态
- R16 原始交付与现有 main 提交均保留，不回滚历史。
- 已合入 main 的架构文档和 R16 校验脚本不应被静默覆盖。
- R17 使用新的专用交付分支。
- 阶段 B 仍未授权。
- C-02 与 .sln 位置继续由项目负责人决定。
- 不创建正式工程，不启动编码开发。
六、下一步
由 Gemini 网页端制定 TASK-0001 阶段 A R17 定点返修任务书，Antigravity 执行。
R17 重点只处理：
- R16-AUDIT-01：聚合运算符实现与正式 NonSuccessRank 规则不一致。
- R16-AUDIT-02：ChildFailureSummary 摘要秩与叶子计数交叉验证不足。
R17 完成后提交 ChatGPT 进行独立复审。
最终要求：不仅要证明算法满足交换律、结合律和幂等性，还必须证明它实现了项目正式定义的业务语义。错误的算法同样可能拥有正确的代数性质。
