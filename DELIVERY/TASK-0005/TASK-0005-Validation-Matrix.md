# TASK-0005 验收矩阵 | Validation Matrix

> 说明：本矩阵已由 Antigravity 在 Windows 11 本机（`HOST-a7548c74`, Build `26300.9974`, `StandardUser`）完成构建、全量测试与实机验证后回填真实证据；受 Windows 安全桌面隔离限制的 UAC 交互项仍严格保留 `NOT VERIFIED`。

| 编号 | 验收项目 | 目标通过条件 | 当前状态 | 证据来源 / 备注 |
| :--- | :--- | :--- | :--- | :--- |
| V-01 | 固定 15 章功能完整性 | Ch01–Ch15 采集器与报告章节全部就绪、来源清晰 | `PASS` | 实机全量扫描完成 13/13 模块（11 Success + 2 Partial），TXT 检出全部 `[01]`~`[15]` 章节 |
| V-02 | Ch12 电源原生只读采集 | 7 项 AC/DC 子设置 + 快速启动注册表状态、单位与 8 态映射正确 | `PASS` | Synthetic 3 项单测通过；Win11 实机 `8/8` 项（含 `Fast Startup (HiberbootEnabled=0)`）均 `Success` |
| V-03 | 跨模块事实联动 | Ch01 芯片组/蓝牙摘要 + Ch10 VPN 失败关联，零额外系统调用 | `PASS` | `ScanEngine` 联动单测及 Ch10 VPN 失败渲染单测通过；Win11 实机 Ch01 采得 `AMD SMBus (1 total)` 与 `Bluetooth=5/5 present`，Ch10 输出 `[VPN Failures]` |
| V-04 | 扫描引擎与 8 态模型 | 全量/专项/取消/超时/异常隔离/权限降级与 8 态诚实标注 | `PASS` | `dotnet test` 75/75 全通过；实机 `storage_disks` 与 `windows_security` 在 StandardUser 下如实 `Partial`/`PermissionDenied` |
| V-05 | 经典实用型 6-Tab UI 与原生系统图标 | Menu+ToolBar+6 TabControl+StatusBar 四层结构、System32/SetupAPI 图标、横向滚动、无 `[]`/`E0x` 与中英切换 | `PASS` | `NativeSystemIconProvider` 24/24 图标 + PnP 类图标 `NonNull=True`；`WinDeviceInspector.exe` 实机 `Tabs=6 TabClip=0`、模块前缀清理 `Bad=0`、设备表 `Horz=True(87.3%)`、退出 `ExitCode=0` |
| V-06 | TXT 报告规范 | 15 章中英双语、UTF-8 BOM、纯 CRLF、对象 ID 稳定 | `PASS` | 实机生成 `165,867` B TXT：`HasBom=True`, `PureCrlf=True`, `Chapters=15/15`, `PrivilegeStandard=True` |
| V-07 | 隐私脱敏与原始报告保护 | 6 项开关独立与组合有效、原始报告 SHA-256 不变、IPv6 硬门禁锁定 | `PASS` | Synthetic 5 项单测通过；实机导出 `166,419` B 分享副本，原 SHA-256 不变、`LeaksHost=False`、`LeaksUser=False`、IPv6=`DISABLED` |
| V-08 | 本地历史与路径安全 | 索引缺失重建、损坏隔离重建、删除确认、路径穿越拦截 | `PASS` | Synthetic 3 项单测通过；实机损坏 `.wdi_history/index.json` 自动隔离 `corrupt_index_*.json` 并重建 `2` 条记录 |
| V-09 | 便携设置持久化 | `.wdi_config/settings.json` 读写、损坏回退、IPv6 强制 false | `PASS` | Synthetic 3 项单测通过；实机验证 `SoftDark` 与 `UiLanguage=EnUs` 写入重启自动加载，`AllowIpv6AutoRedaction=false` |
| V-10 | 自动化测试全量通过 | Release 构建 0 Warn/Err，全量 xUnit（预期 ≥74 项）0 Failed | `PASS` | `dotnet build -c Release -p:NuGetAudit=false` `0 Warn / 0 Err`；`dotnet test --no-build` `Total=75, Passed=75, Failed=0, Skipped=0` |
| V-11 | Release 单文件便携版 | `win-x64` 单文件 EXE 构建成功并独立启动退出正常 | `PASS` | `WinDeviceInspector.exe` = `65,358,480` B，SHA-256 `8f45ef7a71492e17562d6586eaaa0df1eea2166afa8fe1009639b2a3f452c0a3`，实机启动退出 `ExitCode=0` |
| V-12 | UAC 同意与拒绝真实交互 | 管理员同意路径 & UAC 拒绝降级路径真实人工交互验证 | `NOT VERIFIED` | 受非提权会话与 Windows 安全桌面隔离限制未自动化点选；需人工按 `TASK-0005-Manual-Acceptance-Guide.md` 点击“是/否”验收 |
| V-13 | Git 卫生与分支隔离 | 仅提交源码与文档、无 EXE/隐私、不触碰 `main` 与 `StageE` | `PASS` | 专用分支 `delivery/TASK-0005-Final-Completion` 仅暂存 `src/`、`tests/`、`DELIVERY/TASK-0005/`，零 `.exe/bin/obj/报告`，`main` 与 `StageE` 未改动，将执行非强制推送 |
