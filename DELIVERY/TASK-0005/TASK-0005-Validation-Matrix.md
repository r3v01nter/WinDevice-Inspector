# TASK-0005 验收矩阵 | Validation Matrix

> 说明：本矩阵已由 Antigravity 在 Windows 11 本机（`DESKTOP-H8FIMHM`, OS Build `26300`, `X64`）完成 R2 整改、全量编译、85 项单元测试与实机验证后回填；受 Windows 安全桌面与凭证限制的 UAC 人工交互项及在线 Release 上传保留 `NOT VERIFIED`。

| 编号 | 验收项目 | 目标通过条件 | 当前状态 | 证据来源 / 备注 |
| :--- | :--- | :--- | :--- | :--- |
| V-01 | 固定 15 章与新增采集完整性 | Ch01–Ch15 采集器（含 PCIe 链路、Dirty Bit、启动项/服务、待重启、PATH 冲突、Minidump/WER）就绪 | `PASS` | 实机全量扫描 13/13 模块，TXT 检出 `[01]`~`[15]` 章节及新增子节 |
| V-02 | B-01 Junction/Symlink 与 TOCTOU 防护 | `PortableRoot` 外链接不可读取、删除、重建或 Diff，根目录内正常 | `PASS` | `Task0005R2SecurityAndDiffTests.HistoryStore_Blocks_Real_NtfsJunction_Escape_For_Read_Delete_And_Rebuild` 实测真实 NTFS Junction 拦截通过 |
| V-03 | M-01 / M-01B / m-02 错误证据与参考日期 | 无空 catch 吞错、取消传播、失败与 NotFound 区分、文件/目录日期标为参考、未知 ExitCode 不伪造 0 | `PASS` | `Task0005R2ProbeDiagnosticsTests`（4 项）+ `RuntimeEnvironmentScanner` + `SystemHealthAndStartupProbe` + `CrashAndDumpProbe` |
| V-04 | m-01 ReportDiff 序列与重复行 | 保留行序与重复次数（LCS），读取异常优雅提示 | `PASS` | `Task0005R2SecurityAndDiffTests` 2 项测试覆盖重复行、行序交换、BOM/坏字节及缺失文件提示 |
| V-05 | AIDA64 分栏桌面 UI 与功能绑定 | 15 项树节点、纯文本菜单/工具栏、`BindingProxy` 表头、13 项无前缀复选框、专项扫描引导、启动与系统健康表 | `PASS` | `live-win11-verification.log`：`TREE_ITEMS=15`, `OVERVIEW_HEADERS=[项目, 描述 / 检测值]`, `TARGETED_PREP_NO_MODAL=True`, `DIAG_CHECKBOXES=13`, `SYSTEM_HEALTH_GRID_ROWS=29` |
| V-06 | TXT 报告规范与脱敏隔离 | 15 章双语、UTF-8 BOM + CRLF、脱敏副本独立生成、原文件 SHA-256 不变、IPv6 硬门禁关闭 | `PASS` | 实机导出 `191,574` B 原始报告与 `192,642` B 脱敏副本，原 SHA-256 不变，`CH08_FALSE_ERR=False` |
| V-07 | Release 构建与全量测试 | Release 构建 0 Warn/Err；全量 xUnit 0 Failed / 0 Skipped | `PASS` | `build-release.log` `0 Warn / 0 Err`；`test-release.log` + `test-results/*.trx` `Total=85, Passed=85, Failed=0, Skipped=0`（Core `7`, ReportingAndPersistence `35`, Collectors `43`） |
| V-08 | Release 单文件便携版 | `win-x64` 自包含单文件 EXE 构建并实机启动退出正常 | `PASS` | `WinDeviceInspector.exe` = `65,409,634` B，SHA-256 `5FAB58F5C1E13B45B8B09CEF27170E0FFB868FC397E1ABD36DBC46B73511EE32`，实机 `ExitCode=0` |
| V-09 | UAC 同意与拒绝真实交互 | 管理员同意提权 & UAC 拒绝降级路径真实人工点击验收 | `NOT VERIFIED` | 受 Windows 安全桌面隔离限制未自动化点选；需按 `TASK-0005-Manual-Acceptance-Guide.md` 人工验收 |
| V-10 | GitHub Release 在线资产上传 | 最终 EXE 上传为可下载 Release Asset | `NOT VERIFIED` | 本机 `gh auth status` keyring token 失效，需重新授权后由 `gh release create/upload` 上传 `WinDeviceInspector.exe` |
| V-11 | Git 卫生与分支隔离 | 仅提交源码、测试与文档/日志，不触碰 `main` 与 `StageE` | `PASS` | 仅在 `delivery/TASK-0005-Final-Completion` 提交并 fast-forward 推送 |
