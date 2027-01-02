# 更新日志 | Changelog

本文件记录 **WinDevice-Inspector** 两条并行版本线的主要发布历程。所有仍标记为 `Pre-release` 的候选版本均以对应 Release 页面上的 `SHA256SUMS.txt` 与实际验证状态为准。

---

## 统一正式版（`main` 主分支）

### `[Unreleased]` — 开发中（旗舰版 `1.3.3-dev` / 兼容版 `1.2.0-legacy-rc8` 源码锚点 `5c79810`）
- **CI / 供应链与仓库治理（Wave 1B）**：
  - 新增 `.github/workflows/release.yml`（Tag `v*` 触发双端构建、`SHA256SUMS.txt` 与 SLSA 构建溯源 `attest-build-provenance`；商业代码签名保持待仓库所有者决策）。
  - 全部 GitHub Actions 锁定至已核验 commit SHA，补齐 `timeout-minutes` 与 `concurrency`，NuGet 漏洞门禁收紧至 `Low|Moderate|High|Critical`。
  - 旗舰版 `WinDeviceInspector.App.csproj` 开发版本号推进至 `1.3.3-dev`（Assembly/FileVersion `1.3.3`）；同步 `.gitignore`、Issue 模板与 `SECURITY.md`。
- **XP 兼容版安全与构建卫生（Wave 1B）**：
  - `check_xp_imports.py` 升级为 XP 系统 DLL 白名单 + 延迟加载导入表审计 + `--self-test` 自测，并将通过文案降级为静态审计措辞。
  - 移除 `strnlen` 调用、补齐 `WdiStrBuf.truncated` 标志与 `_snwprintf` 显式 NUL 终止、`wdi_settings_save` 仅在 `exe_dir` 写入最小引导路径、`main.c` 探针摘要改用原子写入、`res/app.rc` 同步至 `v1.2.0-legacy-rc8`（File/ProductVersion `1,2,0,8`）。
  - `wdi_report.c` 增加原始未脱敏报告首行警示横幅，并移除原始/分享副本文件名中的主机名。
- **二手机验收字段采集（`T7` 模型与采集层）**：
  - SMBIOS Type 17 保留空插槽并新增 Type 9 PCIe 扩展槽解析（注明固件表可靠性风险）；补齐 `Win32_ComputerSystem.Manufacturer/Model`、LPDDR 类型码以及电池健康度、固件汇总、驱动账龄、Windows Update/待重启与只读传感器/空 M.2·SATA 槽不可判定声明辅助模型。
- **Wave 2（`T1` / `T3` / `T4` / `T7` 渲染）**：
  - 新增只读 6-IOCTL 白名单 `NativeUsbHubClient` 与 `UsbHubPortInfo`、`KnownDtoTypes` 13/13 登记（含未知类型告警）、修复 `ProtocolSupported` 数组解码与位置型序列号误报。
  - 新增 `ScanMode.Fast` / `Deep` 三档扫描、`windows_settings` 并发化、报告头四段耗时与 `[15]` 关键路径。
  - 新增 `[EVIDENCE_ENVELOPE_v1]` 证据封套、`MachineFingerprint`、时钟可信度交叉校验、`ReportDiffEngine` 语义判定表与 15 章内 `T7` 字段渲染。
- **Wave 3（`T2` / `T5` / `T8`）**：
  - 新增纯会话内 `UsbHotPlugDiffEngine` / `UsbHotPlugTestWindow`；修复 `PowerReadFriendlyName` `234` bug、`Win32_PnPSignedDriver` 共享快照缓存（`4→1`）、有界 `InMemorySafeLogger`（`2000`）。
  - 新增 `JsonReportExporter`（`wdi-json-v1`）、`CreateRedactedJsonCopy`、`CliOptionsParser` 与 `0/2/3/1` 分级退出码。
- **Wave 4 & Wave 5（`T6` / `T9` / `T11` 及终审必修闭环）**：
  - 接通 `T2` USB 插拔会话（含可选会话内轮询与结果汇入 `T9`）、`T9` 验收模式窗口（含人工目检勾选与一页纸封套导出）、`ReportDiffWindow` 语义判定表与 GUI `Fast`/`Deep` 入口。
  - 收紧 `T9` 判定（未测不 `Pass`、电池 `Unknown` 不洗 `N/A`、全盘可读 SMART、`PCIe` 降宽标 `Fail`）；`T1` 端口多候选标 `AmbiguousMatch`、IOCTL 失败降 `Partial`。
  - 证据封套新增 `EnvelopeIntegritySha256` 保护全部元数据并修正 CRLF 边界；重封套披露 `ResealedFromModified`；JSON 与 TXT 共用全部凭据脱敏规则集并补齐 `B7` 变体。
  - XP 导入审计升级为核心运行库符号级白名单（`CancelIoEx` 自测必拦），兼容版版本号推进至 `1.2.0-legacy-rc9` 并去除分享副本中的矛盾首行警示；修复 NuGet 漏洞门禁正则并附合成自测；加固 `CfgMgr32` `CONFIGRET`、事件渲染失败计数、TCP 缓冲扩容重试、`diff` 根内 `32 MiB` 上限与伴随快照绑定校验。

### `v1.3.2` — 2026-12-22（`Latest` · 安全、隐私脱敏、`SoftDark` 全主题审计与 CI/文档收尾）
- **便携报告写入句柄相对安全加固（`P1-01`）**：
  - `LocalScanHistoryStore` 新增 `TryWriteNewFileAtomicallyWithCollisionRetryInsideRoot`（`FILE_OPEN_IF` 仅限新建目标 `PortableRoot`、`FILE_SHARE_DELETE` 全链禁用、拒绝 `ReparsePoint`/Junction/Symlink、`FlushFileBuffers`、`FileRenameInformation(ReplaceIfExists=0)` 原子防覆盖与写后 `FileId` 核验）。
  - `PortableReportStore` 全部主报告（`Reports\`）与分享副本（`Reports\Shareable\`）统一接入该安全链；空间预检绑定 `PortableRoot` 而非潜在符号链接目标；新增真实 NTFS Junction 阻断与外部哨兵 SHA-256 不变自动化测试。
- **脱敏规则与提示加强（`P1-02` / `P1-04`）**：
  - 旗舰版 `ReportRedactionService` 补充代理 URL 凭据（`http/https/socks4/socks5/ftp://<user>:<pass>@`）、独立用户字段（`User/UserName/Owner/LogonUser/Account`）及环境变量用户名、正斜杠 Windows 路径、扩展序列号/服务标签（`S/N`、`ServiceTag`、`AssetTag`、`BoardSerial` 等）、Wi-Fi `SSID`、蓝牙/WPD/UMB/VMBUS PnP 实例后缀及 `PortableRoot` 显式脱敏；强化“全量无脱敏模式”提示语。
  - XP 兼容版升级至 `v1.2.0-legacy-rc8`：`wdi_redact_text` 补齐 `PortableRoot`（含 `GetLongPathNameW` 长路径）显式脱敏及单元测试。
  - **IPv6 自动脱敏继续严格按 `TASK-0003-AUDIT-R7` 锁定关闭。**
- **全软件 `SoftDark` 主题修复与全 XAML 质量门禁（`P1-03`）**：
  - 清除 `ModernTheme.xaml` 全部控件样式（`Menu`、`Separator`、`ProgressBar`、`TreeViewItem`、`SectionHeader`、`DataGrid` 表头/行/单元格/网格线/斑马纹）中的硬编码浅色 hex 色值，统一接入 `DynamicResource` 画刷。
  - 扩展 `XamlQualityAuditTests` 自动遍历全部生产 `*.xaml`（含所有 7 个弹窗与 `App.xaml`），并校验 `ModernTheme.xaml` 调色板外零硬编码 hex。
- **存储安全说明、文档同步与 CI 门禁补全（`P1-05` / `P2-02` / `P2-03`）**：
  - `NativeStorageSmartProbe` 补充 `GENERIC_READ | GENERIC_WRITE` 只读访问协议不变式说明（零写入 CDB）。
  - 更新严重过时的 `docs/PROJECT_STATUS.md`、`docs/ROADMAP.md` 与 `docs/TECHNICAL_ARCHITECTURE.md`（保留早期 Stage B R4 历史归档折叠块）。
  - 入库通用文档/链接/SVG/PII 校验脚本 `scripts/validate_docs.py`（无任何个人标识）；升级 `dotnet-flagship-ci.yml` 增加文档校验、NuGet 高危/严重漏洞扫描与单文件发布演练，并清理双工作流中的失效历史分支触发。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,594,723 bytes` · `SHA-256: 22a88ef529e4afdde3f744304287b28949c8bf42b477db0a9dc23c33b45deedf`
  - `WinDeviceInspector-XP.exe`（`v1.2.0-legacy-rc8`）：`393,728 bytes` · `SHA-256: ae2f3f19f25aec2bb22b3db616ba1d5c227d8003e4e5bd1e5f894c1458f5244d`（由 `legacy-xp-ci.yml` run `51068810290` 构建与审计）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`208 / 208 PASS`**（Core `40`、App `21`、ReportingAndPersistence `72`、Collectors `75`）、NuGet 零已知漏洞、CLI 冒烟 `--scan-and-exit --skip-usb-smart` 退出码 `0`（`SoftwareVersion: v1.3.2`）。

### `v1.3.1` — 2026-12-22（音频与全站卡片布局对齐修复）
- **修复核心根因（影响音频与全站按钮模板）**：
  - `ModernTheme.xaml` 中 `ClassicToolbarButtonStyle` 与 `ClassicActionButtonStyle` 原先硬编码 `ContentPresenter HorizontalAlignment="Center" VerticalAlignment="Center"`，导致卡片设置的 `HorizontalContentAlignment="Stretch"` 失效，短标题音频卡片（如默认播放与选中项）内容缩到正中并出现大块左右留白。现已改为 `{TemplateBinding HorizontalContentAlignment}` / `{TemplateBinding VerticalContentAlignment}`。
  - 将上述按钮及 `ClassicPrimaryActionButtonStyle`、`ClassicTextBoxStyle` 中的硬编码浅色悬停/按下色值（`#E5F1FB` / `#CCE4F7` / `#005499` / `#0078D7`）全部替换为 `DynamicResource` 主题画刷，修复 `SoftDark` 模式悬停闪烁。
- **新增 `ClassicCardButtonStyle` 并统一升级全站可选中卡片**：
  - 覆盖音频、网络（活跃/其他）、显示器、事件主题与系统健康主题全部 6 类卡片按钮：支持正确对齐、内嵌虚线焦点框（不再压在 1px 边框上）、以及选中状态在鼠标悬停时不再淡出闪烁。
- **音频与外设页面 UI 细节精修**：
  - 卡片网格 `ItemsControl` 使用 `Margin="0,0,-8,8"` / `"0,6,-8,0"` 抵消最右侧卡片尾边距，右缘与顶部默认设备概览卡片和筛选栏像素级齐平。
  - 卡片元信息行改用 `WrapPanel` 防止窄窗/高 DPI 徽章裁切；标题行高 `19` / `MaxHeight="38"`、卡片 `MinHeight="96"` 防字母下缘裁切；默认设备图标补齐 `UseLayoutRounding` / `SnapsToDevicePixels`。
  - 筛选栏全部控件统一 `MinHeight="24"` 与 `VerticalAlignment="Center"`，消除「全部展开 / 全部折叠」与「清除筛选」/下拉框高度不一。
  - 底部详情区重排为紧凑 6 行（`端点 / 实例 ID` 与 `物理关联` 跨整行显示，避免 GUID 折行），默认标识为空时显示 `"-"`（新增 `DefaultBadgeDisplay` 只读属性，不改变 `HasDefaultBadge` 与导出文本），配合微收紧间距释放约 `50 DIP` 纵向空间，避免默认窗口高度下「录音设备 (Active)」标题被裁切。
- **新增 CI 守卫测试**：扩展 `XamlQualityAuditTests` 校验按钮模板对齐 `TemplateBinding`（含嵌套 `<Style>` 深度解析）、`ModernTheme` 按钮/输入框无硬编码浅色 hex、以及音频卡片样式与负右边距对齐。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,590,680 bytes` · `SHA-256: 5ec3f22e8cb05b7294b826731d802e42333ef478a350d12954b0e1d4dedaca1c`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`202 / 202 PASS`**（Core `40`、App `20`、ReportingAndPersistence `67`、Collectors `75`）；CLI 冒烟 `--scan-and-exit --skip-usb-smart` 退出码 `0`。

### `v1.3.0` — 2026-12-22（全软件 UI 与交互体验全面升级）
- **全局体验、主题与快捷键**：
  - 清除 `MainWindow.xaml` 全部硬编码浅色 hex 色值（`#FFF4CE`、`#107C10` → 主题画刷）与全部 52 处硬编码中文，并新增 CI 门禁测试 `XamlQualityAuditTests` 防止回归。
  - 新增菜单快捷键提示与全局快捷键：`Ctrl+K`（全局搜索）、`Ctrl+O`（导入报告）、`Ctrl+F`（聚焦当前页搜索框/章内查找）、`F5`（刷新历史或全面扫描）、`Esc`（取消扫描或清空搜索）。
  - 新增 `ShareableSavedWindow`（打开文件 / 复制路径 / 关闭，替代反直觉的 `Yes/No/Cancel` `MessageBox`）与 `TextDetailWindow`（只读可选中复制全文弹窗，用于 PnP / 运行库 / 启动健康双击）。
  - 新增 `UniversalGridCopyMenu`（复制单元格 / 复制整行），覆盖所有表格；端口表额外支持复制 `PID` / 地址 / 进程路径。
  - 顶栏上下文徽章在浏览外部导入报告时使用强调色边框与底色明确区分。
- **逐页打磨**：
  - **系统概述**：关注项支持点击直接跳转到对应模块（设备 / 存储 / 系统健康 / 事件）。
  - **内存模块**：新增顶部汇总栏（已插条数 / 总容量 / 最高速率）与「复制全部」按钮。
  - **运行库与工具链**：全部 8 列中英文化、新增分类下拉筛选、占位提示、右键复制与双击详情弹窗。
  - **诊断扫描中心**：新增「仅重跑异常/受限项」按钮。
  - **PnP 设备管理器**：补齐搜索框占位提示与可选中复制的双击详情弹窗。
  - **存储与 SMART**：新增「← 返回平铺总览」与 SMART 表右键复制。
  - **网络与连接**：全部标签、绑定/高级属性、代理/VPN/路由表页签全面中英文化，未连接/虚拟接口卡片补齐状态圆点，优化底部页签高度与端口搜索占位提示。
  - **显示器与屏幕**：全部 26 行字段与 EDID 时序表头中英文化，空 EDID 时序表补充诚实提示。
  - **系统错误事件 & 启动与系统健康**：补齐列头中英文化、实时搜索框（`Esc` 清空）、健康页「仅看异常/提醒」勾选与双击详情弹窗。
  - **报告中心 & 历史对比**：阅读器新增章内查找（`Ctrl+F` / 查找下一处）、「复制全文」与「复制 SHA-256」并加高预览区；历史页工具栏改为 `WrapPanel` 防窄窗裁切，修正“仅选中 1 份点击对比”的明确提示。
  - **选项设置**：新增未保存更改琥珀色提醒徽章（`IsSettingsDirty`）与「以管理员身份重启 (UAC)」按钮。
  - **音频与外设 & 全局搜索**：`FormFactor:` 与下拉选项中英文化，新增非活跃分组「全部展开 / 全部折叠」；`GlobalSearchWindow` 详情列随窗口缩放自适应宽度。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,590,351 bytes` · `SHA-256: 3655dfbdd10a3ea6885e3a16a07267045ea28976c86ea3a5448724c6bf00a1b5`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`193 / 193 PASS`**（Core `40`、App `11`、ReportingAndPersistence `67`、Collectors `75`）。

### `v1.2.7` — 2026-12-22（存储页全面精修与 ATA `F1`/`F2` 可读单位换算）
- **ATA / USB-SAS `F1`、`F2` 换算为可读 `GB / TB / PB / EB`**（`NativeStorageQueryClient.cs` + `NativeStorageSmartProbe.cs`）：
  - 从 `MSFT_Disk` 读取真实 `LogicalSectorSize`（无值回退 `512 B`），表内统一显示为 `原始计数 (XX.XX TB/PB)`（与 NVMe 格式完全一致）；
  - 同步填充 `SmartHealthInfo.HostReadsGb` / `HostWritesGb`，顶部汇总直接展示可读容量并在参考列与悬停提示诚实注明按逻辑扇区估算（部分桥接为单位私有）。
- **表格状态圆点缩小约 15% 并新增图例**：`ID` 列内圆点由 `7×7` 调整为 `6×6`（启用 `SnapsToDevicePixels`），参考标准栏右侧新增 `● 正常  ● 注意/未知  ● 告警` 图例。
- **全存储页中英文切换与黄条本地化**：所有左侧标签、表头、参考标准、图例、平铺卡片标签接入 `UiLocalizer`，黄条 `LimitationNote` 常见来源提示中文化，切换语言保留当前选中的磁盘。
- **参考标准与细节打磨**：替换 `01`/`04`/`0A`/`C1`/`C8`/`F1`/`F2`/`15` 的泛化文案，将 SCSI 补全行标明为 `通电时间 (SCSI Page 15h)`；大标题容量显示 `TB (GB)`；加宽原始值（`205`）和参考列（`215`）；平铺卡片补充状态圆点与接口/转速。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,580,616 bytes` · `SHA-256: 07f50cab8831784f2d8a7813341fb4672be75eb7176ddbc38874a768b0f6b2c3`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`191 / 191 PASS`**（Core `40`、App `9`、ReportingAndPersistence `67`、Collectors `75`）；`--scan-and-exit --skip-usb-smart` 实测 `EXIT=0`（确认 `MSFT_Disk` `LogicalSectorSize` 查询无异常）。

### `v1.2.6` — 2026-12-22（全盘型 SMART 单位统一与状态圆点漏判修复）
- **机械盘 / ATA 表内单位补齐**（`NativeStorageSmartProbe.FormatAtaRawValue`）：
  - `0xF1` / `0xF2`（主机写入/读取）统一标注为 **`LBA`**（如 `167,641,495,336 LBA`），顶部同步时不再重复拼接 `(原始)`。
  - `0xC2` / `0xBE`（温度）补齐 **`°C`**。
  - `0x09`（通电时间）补齐 **`h`**。
- **NVMe 表内与顶部单位统一**：将 `FormatGbAutoUnit` 上提至 `SmartAttributeEntry`（`Core`），NVMe `0x06` / `0x07` 表格行与顶部汇总同步按 `1000` 进制自动升级为 **`GB / TB / PB / EB`**。
- **状态圆点漏判修复**：补齐 NVMe `0x02`/`0x05`/`0x10`/`0x11`、SCSI `0x06` 与 ATA `0xC7`/`0x0A`/`0xBB` 的告警/注意状态判定，避免默认值 `"Normal"` 误标绿点。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,577,506 bytes` · `SHA-256: 89a5f81b20152667e6006d84131a42380bf7884dd5c25095a9d0908fc0418bc1`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`190 / 190 PASS`**（Core `40`、App `8`、ReportingAndPersistence `67`、Collectors `75`）。

### `v1.2.5` — 2026-12-21（SMART `ID` 列状态圆点与顶部读写原始值同步）
- **顶部「主机总计读取 / 写入」同步下方表格并自动进位**：有换算 GB 时按 `1000` 进制自动升级显示 `GB / TB / PB / EB`（如 `107,325.8 GB` → `107.33 TB`）；无换算 GB 但表内存在 `F2` / `F1` 属性时同步显示 `原始计数 (原始)` / `(raw)` 并附悬停说明，不再留空 `-`，也不强行按 512 B 编造 GB。
- **SMART 表格 `ID` 列内新增状态圆点（保持 `Width="40"` 列宽不变）**：复用软件主题色（正常绿点 `SuccessBrush`、注意/未知黄点 `WarningBrush`、异常告警红点 `DangerBrush`），鼠标悬停圆点显示中英文状态说明与参考标准。
- **版本号同步**：程序集、窗口显示及 CLI 版本均升级至 `v1.2.5`。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,577,276 bytes` · `SHA-256: c9302d1d75c7ed490c3b27043049c3b7c44def3bc6a4839f3047c1b3a92e16e4`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`189 / 189 PASS`**（Core `40`、App `8`、ReportingAndPersistence `67`、Collectors `74`，新增 `StorageDisplayHelperTests`）。XP SP3 / Win7 实机与交互式 UAC 弹窗仍为 `NOT VERIFIED`。

### `v1.2.4` — 2026-12-21（机械硬盘标称转速 `RPM` 只读探测）
- **新增标称介质转速（`RPM`）只读探测**（`NativeStorageSmartProbe.cs`）：
  - 对非 SSD 磁盘发送单次温和的 64 字节 **`SCSI INQUIRY VPD 0xB1`**（Block Device Characteristics），支持 SAS、USB-SAS 及大部分兼容桥接；非 USB 盘若未返回则在 `!ioFailed` 时回退 **`SAT-16 ATA IDENTIFY (0xEC)` Word 217**。
  - 严格沿用 3 秒超时、`scsiStatus == 0` 与 `ioFailed` 立即中止策略；报告 `0x0001` 时显示 `---- (SSD)`，`0x0401..0xFFFE` 显示实际转速（如 `7200 RPM`），未报告/保留值保持原状不编造。
  - **`0xF1` / `0xF2` 主机读写量说明**：因 ATA/USB-SAS 桥接原始计数单位不统一，继续仅在属性表展示原始值，不强行按 512 B 换算填入顶部 GB 汇总。
- **版本号同步**：程序集、窗口显示及 CLI 版本均升级至 `v1.2.4`。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,575,841 bytes` · `SHA-256: ab7af05a3552aa48831160a3db36aedfca62274d471317a841faeed311998b5b`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`187 / 187 PASS`**（Core `40`、App `6`、ReportingAndPersistence `67`、Collectors `74`，含 `VPD 0xB1` 与 `ATA IDENTIFY` Word 217 解码测试）；**管理员 GUI 实盘复测 6TB USB-SAS 硬盘盒确认 `VPD 0xB1` 安全读出真实标称转速且零 USB 复位**。

### `v1.2.3` — 2026-12-21（外接 USB SMART 安全门禁与 `LOG SENSE` 页长截断修复）
- **自动跳过 `NoMedia` / 0 字节空盘位**（`NativeStorageSmartProbe.cs`）：避免向卡死或空载的 USB 桥接 LUN 发送 `CreateFileW` 与透传 IOCTL，并将跳过原因保留至报告 `LimitationNote`。
- **新增用户开关与命令行参数**：
  - 持久化配置 `SkipUsbSmartPassThrough`（默认 `false`），在「选项设置」提供中英文复选框（`ChkSkipUsbSmartPassThrough`）；
  - 无界面模式 `--scan-and-exit` 同步读取配置并支持 `--skip-usb-smart` 参数。
- **修复截断 `SCSI LOG SENSE` 页被丢弃导致的 `POH=N/A`**（`SliceScsiLogSensePayload`）：当桥接返回的页声明长度大于 `128` 字节接收缓冲区（如 Page `0x15` Background Scan Results）时，改为按 `min(pageLen + 4, data.Length)` 截取头部可用参数，而非直接丢弃整页。
- **版本号同步**：程序集、窗口显示及 CLI 版本均升级至 `v1.2.3`。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,575,526 bytes` · `SHA-256: 219eb3e0bd1eb3b3cd37ac6c549b2a21eac5c815e0b1dbf8be703a2b1b75ec6a`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`186 / 186 PASS`**（Core `40`、App `6`、ReportingAndPersistence `67`、Collectors `73`）；`--scan-and-exit --skip-usb-smart` 冒烟实测 `EXIT=0`；**管理员 GUI 与 CLI 实盘复测 6TB USB-SAS 硬盘盒确认 `Page 0x15` `POH` 与 7 项 ATA 属性及温度/周期均已安全恢复读取且零 USB 复位**。

### `v1.2.2` — 2026-12-21（紧急修复）
- **修复旗舰版管理员模式下外接 USB-SAS 硬盘盒触发 USB 重置 / `Ch08` 缺失问题**（`NativeStorageSmartProbe.cs`）：
  - USB 总线跳过 `ATA SMART_RCV_DRIVE_DATA`、`SAT-12 (0xA1)`、`READ THRESHOLDS (0xD1)`、`LOG SENSE` 扩展错误页（`0x2F`/`0x02`/`0x03`/`0x05`/`0x06`）与 NVMe 回退，仅发送经兼容版 `rc7` 真盘验证通过的温和序列：`SAT-16 (0x85, 0xD0)` → 仅按需请求 128 字节 `LOG SENSE`（`0x0D` / `0x0E` / `0x15`）→ 温度传感器回退。
  - `SendScsiPassThroughDirect` 超时由 `10s` 缩短至 `3s`，区分传输/超时失败（`ioFailed`）并立即中止后续透传，避免反复撞击不稳定桥接芯片。
  - `SAT` 拒绝 `CHECK CONDITION (0x02)`，仅接受 `GOOD (0x00)`。
  - 修复 `Page 0x0E` 启停周期解析仅认 `0x0003` 的遗漏，新增兼容 SAS 常用的 `0x0004` 参数码并附单测。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,574,544 bytes` · `SHA-256: 362f01d90ef755f64bcd8a6aa87f796aca622de0569c6d4eac30d0df76bab7ed`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`184 / 184 PASS`**；断电重插后管理员实测 6TB USB-SAS 硬盘盒安全恢复读取（`Online` / `Dirty=Clean` / 读出温度、周期与 7 项 ATA 属性、`部分成功`，**零 USB 复位**）。

### `v1.2.1` — 2026-12-21
- **旗舰版体验全面打磨（6 项 UX 升级）**：
  1. **`Ctrl+K` 跳转直达具体对象**：除运行库 / PnP / 端口 / 音频预填筛选框外，新增跳转**存储（直选对应硬盘并切换单盘详情）/ 显示器 / 系统健康 / 错误事件**时自动选中目标卡片与条目。
  2. **窄窗口 / 高 DPI 顶栏防拥挤**：工具栏按钮精简为 `搜索`（悬停提示 `Ctrl+K`），右侧上下文徽章改为弹性列自适应截断，实机验证 `960×620` DIP（`1422×921` 物理像素）下零重叠、零裁切。
  3. **`N/A` / `部分成功` 人话说明**：在存储详情页常驻提示（不再仅限于空属性表时显示），解释 `SCSI LOG SENSE` 无百分比健康度、管理员权限受限、USB 仅温度传感器及 RAID/VMD 限制。
  4. **历史对比提示 & 分享副本导出轻提示**：明确 `SelectionMode="Extended"` 与 `Ctrl/Shift` 多选 2 份一键对比提示；导出脱敏分享副本后弹窗支持「打开文件 / 复制路径」并醒目提醒 **IPv6 自动脱敏仍锁定关闭**。
  5. **首次打开空状态引导**：在首页空状态栏提供「全面扫描」与「导入/读取报告 (.txt)」按钮，及普通/管理员权限通俗说明。
  6. **新增「关于」弹窗、`--scan-and-exit` CLI 模式及旗舰版脱敏截图**：`AboutWindow` 支持一键打开 Release 页面与本地按需计算/复制当前 EXE SHA-256；旗舰版新增无界面 `--scan-and-exit <dir>`（标准用户实测退出码 `0` 并生成 UTF-8 BOM 15 章报告）；首页 README 增补 3 张经独立子代理复审通过的 `ZERO PII LEAK` 旗舰版实机截图。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,574,707 bytes` · `SHA-256: d9b29a2ef18644db2fd1def452070f89ab2f7b3e76948692a0b1ef3e867ba1db`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`（未改动）
- **验证**：旗舰版 Release `0` 警告 `0` 错误、单测 **`182 / 182 PASS`**、`--scan-and-exit` 实测 `PASS`、窄屏/弹窗视觉 QA 通过；XP SP3 / Win7 实机与交互式 UAC 弹窗仍为 `NOT VERIFIED`。

### `v1.2.0` — 2026-12-21
- **仓库全面收敛至唯一主分支 `main`**：整合 `.NET 10` 旗舰版、原生 Win32 经典兼容版（`legacy/WinDeviceInspector-XP/`）、双端 GitHub Actions CI、MIT `LICENSE`、中英文文档与历史归档（38 条历史分支均打 `archive/*` 标签保留，删除 3 个空标签残缺草稿）。
- **旗舰版（`.NET 10` WPF x64）新增与修复**：
  - **新增 `Ctrl+K` 纯内存全局跨页搜索**：遍历 `DiagnosticScanSnapshot`（系统/CPU/GPU/主板/内存/存储/显示器/音频/网络与端口/PnP/USB/驱动/运行库/启动健康/电源/安全/错误事件/Minidump/WER），零额外系统调用，双击或回车跳转并预填页内筛选框。
  - **修复 `SAT` + `SCSI LOG SENSE` 短路 Bug**：`SAT` 仅返回部分字段时继续执行 `SCSI LOG SENSE (0x4D)` 仅补全缺失项（不覆盖 `SAT` 数值、避免 ATA `0x05` 与 SCSI `0x05` 页码冲突），缺失核心指标时诚实标记 `Partial`。
  - **修复图标缓存并发竞争**：`NativeSystemIconProvider.GetOrLoadNonNull` 改为真正单次执行的 `GetOrAdd(Lazy)` + 精确实例移除，并显式初始化 `ShStockIconInfo.szPath = string.Empty`。
  - **消除 `NativeCoreAudioClient` 4 处空 `catch { }`**：记录非预期 `HRESULT` 与异常来源（正常缺失 `S_OK`/`VT_EMPTY`/`E_NOTFOUND` 不误报）。
  - **修正音频统计文案与生产逻辑测试**：明确 `ConfirmedPhysicalDeviceCount` 为非空 `ContainerId` 去重计数，测试改为调用生产 `MapPartitionTypeLabel`、`MergeSatAndScsiLogSense` 及 16 独立线程并发单次加载断言。
  - **版本号同步**：程序集与窗口显示版本升级至 `1.2.0`。
- **经典兼容版（原生 Win32 C11，`XP SP3 – Win11`）**：沿用已完成管理员真盘实测的 `rc7` 构建（`74/74 PASS`，含真实 NTFS Junction + 文件 Symbolic Link 与 6TB USB SAS `SAT-16 + LOG_SENSE`）。
- **资产校验**：
  - `WinDeviceInspector.exe`：`65,568,199 bytes` · `SHA-256: c54508b50deb700697e8e1420660055c80a5c4e450e24faa16dc4fe501d8aa14`
  - `WinDeviceInspector-XP.exe`：`393,216 bytes` · `SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`
- **验证与诚实边界**：旗舰版 Release 构建 `0` 警告 `0` 错误、单测 **`182 / 182 PASS`**（Core `40`、App `6`、ReportingAndPersistence `67`、Collectors `69`）。XP SP3 / Win7 物理机或虚拟机实测、交互式 UAC 同意/拒绝弹窗点击仍为 **`NOT VERIFIED`**；经典兼容版运行库需 SSE2；未配备商业代码签名证书。

---

## 经典兼容版（原生 Win32 C11，`XP SP3 – Win11`，原分支 `feat/legacy-xp-win32`，已合入 `main`）

### `v1.2.0-legacy-xp-rc7` — 2026-12-21（Pre-release）
- **外接盘 `SAT-16` + `SCSI LOG SENSE` 联合补全与状态诚实性修复**
  - 当 `SAT-16` 仅返回部分字段（如缺通电时间/次数/温度）时继续执行 `SCSI LOG SENSE (0x4D)` 补充缺失字段（不覆盖已有数值），并将源标记合并为 `... + LOG_SENSE`。
  - 仅获取部分关键 SMART 字段时如实标记 `Partial`（部分），不再虚标 `Success`。
  - 修复文本报告 `Summary:` 将缺失的 `Health / Temp / POH / Cycles` 输出为 `-1%` / `0` 的问题，统一显示为 `N/A`。
- **验证**：`build.bat` `0` 警告 `0` 错误、`268` 个 XP 安全静态符号（PE32 `5.1` `PASS`）、**管理员实跑单测 `74 / 74 PASS`**（含真实 NTFS Junction + 文件 Symbolic Link 拦截与外部哨兵 SHA-256 未改动）、**6TB USB SAS 硬盘盒管理员实测**：`Source=SAT-16:ATA_PASS_THROUGH(0x85) + LOG_SENSE`、`Status=部分成功`、`Temp=OK / Health=N/A / POH=OK / Cycles=OK`、`Summary:` 缺失字段显示 `Health=N/A`；`393,216 bytes`（`~384 KiB`）、`SHA-256: 870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`。

### `v1.2.0-legacy-xp-rc6` — 2026-12-21（Pre-release）
- **新增跨页全局搜索（`Ctrl+K`）**：纯内存遍历 `WdiSnapshot`（OS/CPU/GPU/主板/内存条/磁盘/显示器/音频/网卡与连接/PnP/运行库/启动健康/错误事件），零额外系统调用，双击或回车直接跳转对应页面并预填筛选关键词。
- **新增 `SAT-16` (`0x85`) 与 `SCSI LOG SENSE` (`0x4D`) 存储透传**：针对 USB-to-SATA/SAS 硬盘盒（如外接 SAS 盘），在 NVMe 与 `SMART_RCV_DRIVE_DATA` 之后自动尝试 `ATA PASS-THROUGH (16)` 与 `SCSI LOG SENSE`（页 `0x0D` 温度、`0x0E` 启停次数、`0x15` 累计通电分钟）；失败时诚实记录 `Sense Key/ASC/ASCQ`。
- **旗舰版治理同步**：在 `delivery/TASK-0008-audio-ui-refinement` 补齐根 `MIT LICENSE` 与 `.NET 10` GitHub Actions CI（Run `50789173230` 全绿，1m37s）。
- **验证**：`build.bat` `0` 警告 `0` 错误、`268` 个 XP 安全静态符号（PE32 `5.1` `PASS`）、标准用户单测 **`72 / 72 PASS`**（管理员实跑预期 `74 / 74` 含真实文件符号链接）、`392,704 bytes`（`~384 KiB`）、`SHA-256: 1719055bb981aa693037cf1d990a7b4015b03d5dc6eedb3610d1855b987a84e3`；真盘 USB SAS 桥接管理员实测与 XP/Win7 实机待验。

### `v1.2.0-legacy-xp-rc5` — 2026-12-20（Pre-release）
- **真实缺陷与隐私/安全闭环修复**
  - **便携根目录持久化修复**：`wdi_settings_save(cfg, exe_dir)` 同步写入目标便携目录与 `exe_dir` 引导 INI（重启后保留自定义 `PortableRoot`），写入前校验 ReparsePoint 链与根目录边界，UI 明确提示保存失败原因。
  - **`redact_serials` 补齐**：新增内存条 `dimms[i].serial`（SMBIOS Type 17）与显示器 `displays[i].edid_serial` 脱敏（**IPv6 自动脱敏继续严格锁定关闭 `TASK-0003-AUDIT-R7`**）。
  - **状态诚实性修复**：待重启注册表探针区分 `ERROR_FILE_NOT_FOUND`/`ERROR_PATH_NOT_FOUND` 与读取/权限错误（不再把失败吞成 `None`）；磁盘 `disk_denied` 改为逐盘独立判断（避免第 0 块盘拒绝访问污染第 1 块盘）；卷 Dirty Bit 拒绝访问时记录 `Win32=%lu` 错误证据。
  - **原子写入句柄级重命名**：Vista+ 下 `wdi_write_utf8_bom_file_atomic_in_root()` 使用独占持有的临时文件句柄调用 `SetFileInformationByHandle(FileRenameInfo)`，消除关闭再 `MoveFileExW` 的 TOCTOU 窗口（XP/不支持文件系统保留校验后回退）。
  - **防御与边界修复**：`wdi_ui_run()` 补充 `calloc` 判空；`WM_DESTROY` 延长扫描线程等待；`StorageDeviceProperty` `VendorIdOffset`/`ProductIdOffset` 复制增加 `ret - offset` 边界保护；存储详情区重排消除窄窗口 `Letters:` 行尾 `|`。
- **交互增强与测试**
  - 表格新增 `LVN_COLUMNCLICK` 点击表头升降序排序（`ListView_SortItemsEx` 数值感知且保留 `lParam`）。
  - 新增单元测试覆盖 `dimms`/`displays` 序列号脱敏（开/关 + IPv6 保留）、自定义 `PortableRoot` 持久化往返，并加入真实符号链接探针（无权限时诚实标记 `NOT VERIFIED`）。
- **验证**：`build.bat` `0` 警告 `0` 错误、`266` 个 XP 安全静态符号（PE32 `5.1` `PASS`）、单元测试 **`64 / 64 PASS`**（管理员实跑含真实 NTFS Junction + 文件 Symbolic Link 拦截与外部哨兵 SHA-256 未改动；无符号链接权限标准用户为 `62 / 62 PASS` + `[SKIP]`）、`380,928 bytes`（`~372 KiB`）、`SHA-256: 73e8a1cc218c26a58e53e44aea3590e526241f05dd85f661f91f9a3654bef437`、无界面冒烟扫描 `EXIT=0`；物理/虚拟机 XP SP3 与 Win7 实机仍为 `NOT VERIFIED`。

### `v1.2.0-legacy-xp-rc4` — 2026-12-20（Pre-release）
- **界面与报告细节精修**
  - `[TOC]` 固定 15 章索引增加中日英文显示宽度对齐填充，等宽预览中 `|` 分隔符完全垂直对齐。
  - 存储详情区调整为 `Serial / Temp / Health` 与 `POH / Cycles / SMART Source` 独立成行，避免窄窗口下 `Cycles:` 断行拆分。
  - 优化音频表宽屏列宽配比，`Controller` 与 `格式 / 总线` 在 `1770x1110` 下完整显示无截断。
  - `try_force_light_app_mode()` 提前至 `InitCommonControlsEx()` 之前并补充 `RefreshImmersiveColorPolicyState` 调用（注：Win11 深色宿主主题下系统标题栏与菜单栏仍跟随 OS 深色，未引入脆弱的 `WM_UAHDRAWMENU` 自绘 hack）。
- **工程与许可证**
  - 新增仓库根 [MIT `LICENSE`](LICENSE)。
  - `.github/workflows/legacy-xp-ci.yml` 升级至 `actions/checkout@v7`、`actions/setup-python@v7`、`actions/upload-artifact@v7`（消除 Node.js 20 弃用提示）。
- **验证**：`build.bat` `0` 警告 `0` 错误、`261` 个 XP 安全静态符号（PE32 `5.01` `PASS`）、单元测试 **`58 / 58 PASS`**、`354,304 bytes`（`~346 KiB`）、`SHA-256: b712ff7adfb8a485ac77e686ac06169510216ce687501ad4a40ba42545b7e494`；6 张定向 V9 截图确认 `[TOC]` 对齐、存储换行、`Controller` 列宽与 `rc4` 版本号全部生效；物理/虚拟机 XP SP3 与 Win7 实机仍为 `NOT VERIFIED`。

### `v1.2.0-legacy-xp-rc3` — 2026-12-20（Pre-release）
- **安全与隐私修复**
  - 移除 `legacy/WinDeviceInspector-XP/build.bat` 中硬编码的本机工具链绝对路径，改为自动从 `PATH` 检测 `gcc.exe` 或读取 `W64DEVKIT_BIN` 环境变量。
  - 修复并真正接通 `redact_pnp`（PnP 唯一实例后缀脱敏）开关；扩展 `redact_paths` 支持通用 `C:\Users\<任意用户名>\` 与 `Documents and Settings\<任意用户名>\` 脱敏（保留 `Public`、`Default` 等系统公共目录）。**IPv6 自动脱敏继续严格锁定关闭（`TASK-0003-AUDIT-R7`）**。
  - 新增 `wdi_write_utf8_bom_file_atomic_in_root()`（临时文件 + `FlushFileBuffers` 返回值校验 + 句柄最终路径校验 + `MoveFileExW` 原子替换），并统一应用于 `wdi_save_raw_report()` 与 `wdi_save_shareable_report()`（补齐 `Reports/Shareable/` 的 ReparsePoint / Junction 越界拦截）。
  - Vista+ 环境下 `wdi_safe_delete_file_in_root()` 动态加载 `SetFileInformationByHandle` 执行**按句柄删除**（XP 保持校验后回退）；`wdi_diff_files_in_root()` 与历史记录「软件内查看」改为通过 `wdi_read_text_file_from_handle()` **从已校验打开的句柄直接读取**，消除关闭再打开的 TOCTOU 窗口。
- **性能与体验**
  - LCS Diff 引入 64 位 FNV-1a 行哈希预过滤并将安全 DP 上限提升至 `4,000,000` 格；报告上限扩展至 PnP `2000`、驱动 `1000`、网络连接 `400`（附截断说明）。
  - 存储与网络卡片改用 GDI `Ellipse` 绘制彩色状态圆点（`Up`/健康绿色、`Down` 灰色、`NotPresent` 浅灰、高温橙色、严重异常红色）。
  - 新增 `wdi_format_win32_error()` 双语友好错误提示，替代导入/对比失败时的裸 `Win32=%lu` 弹窗。
  - 修复 `normalize_full_path()` 在目标/临时文件尚不存在时对 `8.3` 短路径展开失败导致的误拦截问题（改为逐级向上展开最长已存在祖先目录）。
  - 统一网络页文案为「未连接接口」，增加搜索框 `EM_SETMARGINS` 内边距，并将 `wdi_ui_autofit_last_col()` 升级为 DPI 自适应，消除窄窗口（`1320x840`）下音频 `驱动 / 来源` 与网络 `本地地址:端口` 表头截断。
  - 微调窄窗口（`1320x840`）设置页垂直间距，`配置文件:` 与底部按钮完整可见无裁切。
- **验证**：`build.bat` `0` 警告 `0` 错误、`261` 个 XP 安全静态符号（PE32 `5.01` `PASS`）、单元测试 **`58 / 58 PASS`**、`354,304 bytes`（`~346 KiB`）、`SHA-256: 5b185f6de09998187eab37c11fd56c8d8ec3af7f0dd717fc1cc15b1300aed303`、`12/12` 实机数据截图 QA `PASS WITH MINOR NOTES`；物理/虚拟机 XP SP3 与 Win7 实机仍为 `NOT VERIFIED`。

### `v1.2.0-legacy-xp-rc2` — 2026-12-19（Pre-release）
- 修复音频/搜索页 `EN_CHANGE` 递归栈溢出崩溃（`0xC0000005` / `0xC000041D`），修正音频 `复制 ID` 为真实 `EndpointId`。
- 新增自定义双缓冲 `WdiCard` 窗口类（同时支持 `WM_PAINT` 与 `WM_PRINTCLIENT`），彻底消除窄窗口缩放空白卡片。
- 修复 `SetWindowTheme(hw, L"", L"")`，在 Win11 深色宿主主题下保持全部复选框与下拉框高对比度可读；重绘 TreeView 选中态并补齐 `TreeView_EnsureVisible`。
- 设置页改为独立可滚动裁剪容器 `WdiSettingsPanel`；详情框按 `EM_GETLINECOUNT` 动态计算换行高度；NVMe 隐藏空 `当前`/`最差` 列；新增虚拟/筛选器网卡过滤与 `隐藏 TIME_WAIT 连接`。
- 展开 `8.3` 短路径至状态栏与报告 `PortableRoot:`；修复 `1 DIMM`、`°C` 间距、显示器 H/V 极性拆分。
- 验证：`0` 警告 `0` 错误、`257` 个 XP 安全静态符号、`46/46` 单测、12/12 截图 QA 通过（`PASS WITH MINOR NOTES`）。

### `v1.2.0-legacy-xp-rc1` — 2026-12-19（Pre-release）
- 首个原生 Win32 C11（`PE32 i386`，`SubsystemVersion 5.01`）独立便携版，覆盖 15 章报告、AIDA64/设备管理器经典布局、动态 API 升级（`MMDeviceAPI`/`SMBIOS`/`PCIe`/`wlanapi`/`Per-Monitor DPI`）与零外部运行库依赖。

---

## 现代旗舰版历史候选（`.NET 10` WPF x64，原分支 `delivery/TASK-0008-audio-ui-refinement`，已合入 `main`）

- **`v1.2.0-rc6`**（2026-12-19，Pre-release）：OEM 兼容性与采集准确性修复（含华硕天选 3 类场景），`177/177` 单元测试通过。
- **`v1.2.0-rc5`**（2026-12-14，Pre-release）：`TASK-0008` 清晰 32px 图标、父级 PnP 联动与完整可追溯性。
- **`v1.2.0-rc4`**（2026-12-14，Pre-release）：`TASK-0008` 音频页面布局精修与残余验收项收口。
- **`v1.2.0-rc3`**（2026-12-14，Pre-release）：`TASK-0007` 安全闭环与全软件 UI 体验升级。
- **`v1.1.3-preview`**（2026-12-13，历史 `Latest` 标记）：早期 `.NET 10` 预览构建。
