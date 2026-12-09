# TASK-0005 验收矩阵 | Validation Matrix (R5)

> 说明：本矩阵已由 Antigravity 在 Windows 11 本机（`<HOST>`, OS Build `26300`, `X64`）完成 R5 目录句柄移动安全闭环、全量编译、95 项单元测试与实机验证后更新；受主机 UAC 策略限制未获独立交互证据的项均如实保留 `NOT VERIFIED`。

| 编号 | 验收项目 | 目标通过条件 | 当前状态 | 证据来源 / 备注 |
| :--- | :--- | :--- | :--- | :--- |
| V-01 | 固定 15 章与新增采集完整性 | Ch01–Ch15 采集器（含 PCIe 链路、Dirty Bit、启动项/服务、待重启、PATH 冲突、Minidump/WER）就绪 | `PASS` | 实机全量扫描 13/13 模块，TXT 检出 `[01]`~`[15]` 章节及新增子节 |
| V-02 | B-01 / R5 目录句柄移动与 TOCTOU 防护 | 祖先链+`PortableRoot`+`.wdi_history`/`Reports` 句柄链防移动、`FILE_ID_INFO` 身份与路径复核、`FlushFileBuffers` 失败中止、Junction/Symlink/并发均拒绝且哨兵不变 | `PASS` | `SafeDirectoryChainHandle` 全程持有驱动器根至目标目录句柄（省略 `FILE_SHARE_DELETE`）并核验 `FILE_ID_INFO` + `GetFinalPathNameByHandleW`；`Task0005R5DirectoryMoveTests`（`R5_T01`/`R5_T02`/`R5_T03` `MoveFileExW` 均返回 `Win32=32`，`R5_T05` Flush 失败中止重命名）+ `Task0005R4SecurityTests`（含提权 Symlink `6/6`）外部哨兵 SHA-256 100% 不变 |
| V-03 | M-01 / M-01B / m-02 错误证据与参考日期 | 无空 catch 吞错、取消传播、失败与 NotFound 区分、文件/目录日期标为参考、未知 ExitCode 不伪造 0 | `PASS` | `Task0005R2ProbeDiagnosticsTests`（4 项）+ `RuntimeEnvironmentScanner` + `SystemHealthAndStartupProbe` + `CrashAndDumpProbe` |
| V-04 | m-01 ReportDiff 序列与重复行 | 保留行序与重复次数（LCS），读取异常优雅提示 | `PASS` | `Task0005R2SecurityAndDiffTests` 2 项测试覆盖重复行、行序交换、BOM/坏字节及缺失文件提示 |
| V-05 | AIDA64 分栏桌面 UI 与功能绑定 | 15 项树节点、纯文本菜单/工具栏、`BindingProxy` 表头、13 项无前缀复选框、专项扫描引导、启动与系统健康表 | `PASS` | `live-win11-verification.log`：`TREE_ITEMS=15`, `OVERVIEW_HEADERS=[项目, 描述 / 检测值]`, `TARGETED_PREP_NO_MODAL=True`, `DIAG_CHECKBOXES=13`, `SYSTEM_HEALTH_GRID_ROWS=29` |
| V-06 | TXT 报告规范与脱敏隔离 | 15 章双语、UTF-8 BOM + CRLF、脱敏副本独立生成、原文件 SHA-256 不变、IPv6 硬门禁关闭 | `PASS` | `live-win11-verification.log`：实机导出 `192,819` B 原始报告与 `193,396` B 脱敏副本，`RawUnchanged=True`，`CH08_FALSE_ERR=False` |
| V-07 | Release 构建与全量测试 | Release 构建 0 Warn/Err；全量 xUnit 0 Failed / 0 Skipped | `PASS` | `logs/build-release.log` `0 Warn / 0 Err`；`logs/test-release.log` + `logs/test-results/task0005-r5_*.trx` `Total=95, Passed=95, Failed=0, Skipped=0`（Core `7`, ReportingAndPersistence `45`, Collectors `43`；R4 `91/91` 为历史基线） |
| V-08 | Release 单文件便携版 | `win-x64` 自包含单文件 EXE 构建并实机启动退出正常 | `PASS` | `WinDeviceInspector.exe` = `65,416,422` B，SHA-256 `FDB32FB42AB4FAD42B0FAC25A8C3CCAE35C89940E06FC18D3E98E93C8296FED4`，实机 `ExitCode=0`（见 `logs/publish-release.log` 与 `evidence/live-win11-verification.log`） |
| V-09 | UAC 同意与拒绝真实交互 | 管理员同意提权 & UAC 拒绝（Win32 `1223`）降级路径独立留档验收 | `PASS (静默重启) · NOT VERIFIED (UAC 同意/拒绝交互)` | 管理员权限重新启动在静默批准策略下 `PASS`（`Launcher PID=22488 -> Active Window PID=20104`）；但本机 `ConsentPromptBehaviorAdmin=0`（从不通知）不弹出安全桌面选择框，因此 **UAC 用户同意交互 `NOT VERIFIED`**、**UAC 用户拒绝 / Win32 `1223` `NOT VERIFIED`**（见 `evidence/uac-manual-acceptance.log`） |
| V-10 | GitHub Pre-release 候选资产上传 | R5 EXE 上传为可下载 Pre-release Asset（非正式稳定版） | `PASS (Pre-release)` | Pre-release `v1.0.0-task0005-r5-rc` 已发布（保留 R4 历史资产），下载回传校验 SHA-256 一致（非正式稳定版） |
| V-11 | Git 卫生与分支隔离 | 仅提交源码、测试与文档/日志（含 `.log`/`.trx`），不触碰 `main` 与 `StageE` | `PASS` | 仅在 `delivery/TASK-0005-Final-Completion` 提交并推送；`.gitignore` 已放行 `DELIVERY/TASK-0005/**/*.log` |
