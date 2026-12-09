# TASK-0005 验收矩阵 | Validation Matrix (R4)

> 说明：本矩阵已由 Antigravity 在 Windows 11 本机（`<HOST>`, OS Build `26300`, `X64`）完成 R4 路径安全闭环、全量编译、89 项单元测试与实机验证后更新；受 Windows 权限/安全桌面限制未获独立证据的项均如实保留 `NOT VERIFIED`。

| 编号 | 验收项目 | 目标通过条件 | 当前状态 | 证据来源 / 备注 |
| :--- | :--- | :--- | :--- | :--- |
| V-01 | 固定 15 章与新增采集完整性 | Ch01–Ch15 采集器（含 PCIe 链路、Dirty Bit、启动项/服务、待重启、PATH 冲突、Minidump/WER）就绪 | `PASS` | 实机全量扫描 13/13 模块，TXT 检出 `[01]`~`[15]` 章节及新增子节 |
| V-02 | B-01 / R4 全路径安全与 TOCTOU 防护 | `.wdi_history`、`index.json`、临时文件、损坏备份、`Reports/*.txt` 的 Junction/Symlink/TOCTOU 越界均拒绝，外部哨兵不变，根目录内正常 | `PASS` | `Task0005R4SecurityTests` + `Task0005R2SecurityAndDiffTests` 实测真实 NTFS Junction、原子临时文件预置、`corrupt_index_*` 备份与前缀相似路径均拒绝且外部哨兵 SHA-256 不变；在管理员提权下实测创建真实目录/文件 Symbolic Link（`mklink /D` 与 `mklink` 均 `ExitCode=0`）并全数通过（见 `logs/symlink-elevated-test.log` 与 `logs/test-results/task0005-r4_Symlink_Elevated.trx`） |
| V-03 | M-01 / M-01B / m-02 错误证据与参考日期 | 无空 catch 吞错、取消传播、失败与 NotFound 区分、文件/目录日期标为参考、未知 ExitCode 不伪造 0 | `PASS` | `Task0005R2ProbeDiagnosticsTests`（4 项）+ `RuntimeEnvironmentScanner` + `SystemHealthAndStartupProbe` + `CrashAndDumpProbe` |
| V-04 | m-01 ReportDiff 序列与重复行 | 保留行序与重复次数（LCS），读取异常优雅提示 | `PASS` | `Task0005R2SecurityAndDiffTests` 2 项测试覆盖重复行、行序交换、BOM/坏字节及缺失文件提示 |
| V-05 | AIDA64 分栏桌面 UI 与功能绑定 | 15 项树节点、纯文本菜单/工具栏、`BindingProxy` 表头、13 项无前缀复选框、专项扫描引导、启动与系统健康表 | `PASS` | `live-win11-verification.log`：`TREE_ITEMS=15`, `OVERVIEW_HEADERS=[项目, 描述 / 检测值]`, `TARGETED_PREP_NO_MODAL=True`, `DIAG_CHECKBOXES=13`, `SYSTEM_HEALTH_GRID_ROWS=29` |
| V-06 | TXT 报告规范与脱敏隔离 | 15 章双语、UTF-8 BOM + CRLF、脱敏副本独立生成、原文件 SHA-256 不变、IPv6 硬门禁关闭 | `PASS` | `live-win11-verification.log`：实机导出 `192,819` B 原始报告与 `193,396` B 脱敏副本，`RawUnchanged=True`，`CH08_FALSE_ERR=False` |
| V-07 | Release 构建与全量测试 | Release 构建 0 Warn/Err；全量 xUnit 0 Failed / 0 Skipped | `PASS` | `logs/build-release.log` `0 Warn / 0 Err`；`logs/test-release.log` + `logs/test-results/task0005-r4_*.trx` `Total=89, Passed=89, Failed=0, Skipped=0`（Core `7`, ReportingAndPersistence `39`, Collectors `43`） |
| V-08 | Release 单文件便携版 | `win-x64` 自包含单文件 EXE 构建并实机启动退出正常 | `PASS` | `WinDeviceInspector.exe` = `65,411,642` B，SHA-256 `F8B3EEF99FD557E77C225F682ED9DCC034D576E21A3E109BED8C9255D162BFC6`，实机 `ExitCode=0`（见 `logs/publish-release.log` 与 `evidence/live-win11-verification.log`） |
| V-09 | UAC 同意与拒绝真实交互 | 管理员同意提权 & UAC 拒绝（Win32 `1223`）降级路径独立留档验收 | `PASS (Accept) · NOT VERIFIED (Decline: UAC Policy=0)` | 同意提权路径已实测通过（`Launcher PID=22488 -> Active Window PID=20104`, `Elevated Re-launch=True`, 见 `evidence/uac-manual-acceptance.log`）；因本机系统 UAC 策略为 `ConsentPromptBehaviorAdmin=0`（从不通知），系统不弹出 UAC 同意/拒绝弹窗，Win32 `1223` 拒绝路径无法在本机策略下触发，保留 `NOT VERIFIED` |
| V-10 | GitHub Pre-release 候选资产上传 | R4 EXE 上传为可下载 Pre-release Asset（非正式稳定版） | `PASS (Pre-release)` | 发布 Pre-release `v1.0.0-task0005-r4`（非正式稳定版），`WinDeviceInspector.exe` 下载校验与本地 SHA-256 一致 |
| V-11 | Git 卫生与分支隔离 | 仅提交源码、测试与文档/日志（含 `.log`/`.trx`），不触碰 `main` 与 `StageE` | `PASS` | 仅在 `delivery/TASK-0005-Final-Completion` 提交并推送；`.gitignore` 已放行 `DELIVERY/TASK-0005/**/*.log` |
