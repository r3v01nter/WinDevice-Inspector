# TASK-0009｜仓库结构整合与残余缺陷闭环

- 状态：任务书已建立，等待执行。
- 执行分支：`delivery/TASK-0009-repository-consolidation`
- 基线：`delivery/TASK-0008-audio-ui-refinement`
- 交付入口：`DELIVERY/INBOX/待交付/TASK-0009/`

本轮目标是整理仓库入口、核验项目边界、清除经证据确认的重复/死代码，并修复 TASK-0008 审计发现的图标缓存、CoreAudio 错误传播、ESP 测试、音频统计语义和交付证据问题。

注意：不以减少项目数量为目标，不强行合并 Core/Engine/Collectors/Reporting/Persistence/App，不删除历史分支，不合并 main。
