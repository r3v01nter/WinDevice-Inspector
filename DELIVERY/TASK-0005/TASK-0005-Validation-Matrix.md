# TASK-0005 验收矩阵 | Validation Matrix (R4)

> 说明：本矩阵已由 Antigravity 在 Windows 11 本机（`<HOST>`, OS Build `26300`, `X64`）完成 R4 句柄级 TOCTOU 闭环、全量编译、91 项单元测试与实机验证后更新；受主机 UAC 策略限制未获独立交互证据的项均如实保留 `NOT VERIFIED`。

| 编号 | 验收项目 | 目标通过条件 | 当前状态 | 证据来源 / 备注 |
| :--- | :--- | :--- | :--- | :--- |
| V-01 | 固定 15 章与新增采集完整性 | Ch01–Ch15 采集器（含 PCIe 链路、Dirty Bit、启动项/服务、待重启、PATH 冲突、Minidump/WER）就绪 | `PASS` | 实机全量扫描 13/13 模块，TXT 检出 `[01]`~`[15]` 章节及新增子节 |
| V-02 | B-01 / R4 全路径安全与 TOCTOU 防护 | `.wdi_history`、`index.json`、临时文件、损坏备份、`Reports/*.txt` 的 Junction/Symlink/TOCTOU 越界均拒绝，外部哨兵不变，根目录内正常 | `PASS` | `LocalScanHistoryStore` 已改用句柄绑定 `NtCreateFile` + `RandomAccess.Write` + `FlushFileBuffers` + `NtSetInformationFile(FileRenameInformation)`（零关闭前重命名、零字符串路径重解析）；`Task0005R4SecurityTests` 实测 Junction、提权 Symlink（`6/6`，见 `logs/symlink-elevated-test.log`）及 2 项并发目录/文件竞争测试（40 轮并发替换）外部哨兵 SHA-256 100% 不变 |
| V-03 | M-01 / M-01B / m-02 错误证据与参考日期 | 无空 catch 吞错、取消传播、失败与 NotFound 区分、文件/目录日期标为参考、未知 ExitCode 不伪造 0 | `PASS` | `Task0005R2ProbeDiagnosticsTests`（4 项）+ `RuntimeEnvironmentScanner` + `SystemHealthAndStartupProbe` + `CrashAndDumpProbe` |
| V-04 | m-01 ReportDiff 序列与重复行 | 保留行序与重复次数（LCS），读取异常优雅提示 | `PASS` | `Task0005R2SecurityAndDiffTests` 2 项测试覆盖重复行、行序交换、BOM/坏字节及缺失文件提示 |
| V-05 | AIDA64 分栏桌面 UI 与功能绑定 | 15 项树节点、纯文本菜单/工具栏、`BindingProxy` 表头、13 项无前缀复选框、专项扫描引导、启动与系统健康表 | `PASS` | `live-win11-verification.log`：`TREE_ITEMS=15`, `OVERVIEW_HEADERS=[项目, 描述 / 检测值]`, `TARGETED_PREP_NO_MODAL=True`, `DIAG_CHECKBOXES=13`, `SYSTEM_HEALTH_GRID_ROWS=29` |
| V-06 | TXT 报告规范与脱敏隔离 | 15 章双语、UTF-8 BOM + CRLF、脱敏副本独立生成、原文件 SHA-256 不变、IPv6 硬门禁关闭 | `PASS` | `live-win11-verification.log`：实机导出 `192,819` B 原始报告与 `193,396` B 脱敏副本，`RawUnchanged=True`，`CH08_FALSE_ERR=False` |
| V-07 | Release 构建与全量测试 | Release 构建 0 Warn/Err；全量 xUnit 0 Failed / 0 Skipped | `PASS` | `logs/build-release.log` `0 Warn / 0 Err`；`logs/test-release.log` + `logs/test-results/task0005-r4_*.trx` `Total=91, Passed=91, Failed=0, Skipped=0`（Core `7`, ReportingAndPersistence `41`, Collectors `43`） |
| V-08 | Release 单文件便携版 | `win-x64` 自包含单文件 EXE 构建并实机启动退出正常 | `PASS` | `WinDeviceInspector.exe` = `65,413,192` B，SHA-256 `78B2A2C95E50A75C7849FB699F2F251E1F52994707399CF3A4EB2C836CE21F88`，实机 `ExitCode=0`（见 `logs/publish-release.log` 与 `evidence/live-win11-verification.log`） |
| V-09 | UAC 同意与拒绝真实交互 | 管理员同意提权 & UAC 拒绝（Win32 `1223`）降级路径独立留档验收 | `PASS (静默重启) · NOT VERIFIED (UAC 同意/拒绝交互)` | 管理员权限重新启动在静默批准策略下 `PASS`（`Launcher PID=22488 -> Active Window PID=20104`）；但本机 `ConsentPromptBehaviorAdmin=0`（从不通知）不弹出安全桌面选择框，因此 **UAC 用户同意交互 `NOT VERIFIED`**、**UAC 用户拒绝 / Win32 `1223` `NOT VERIFIED`**（见 `evidence/uac-manual-acceptance.log`） |
| V-10 | GitHub Pre-release 候选资产上传 | R4 EXE 上传为可下载 Pre-release Asset（非正式稳定版） | `PASS (Pre-release)` | Pre-release `v1.0.0-task0005-r4` 已更新为 R4 最终补丁 EXE（`78B2A2...F88`），下载校验一致（非正式稳定版） |
| V-11 | Git 卫生与分支隔离 | 仅提交源码、测试与文档/日志（含 `.log`/`.trx`），不触碰 `main` 与 `StageE` | `PASS` | 仅在 `delivery/TASK-0005-Final-Completion` 提交并推送；`.gitignore` 已放行 `DELIVERY/TASK-0005/**/*.log` |
