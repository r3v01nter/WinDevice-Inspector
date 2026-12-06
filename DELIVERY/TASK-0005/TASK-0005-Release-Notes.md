# WinDevice-Inspector v1.0.0 发布说明 | Release Notes (TASK-0005)

## 版本亮点
- **全新现代化 WPF 桌面界面**：采用 Google AI 蓝白浅色主视觉（`#FFFFFF` / `#0B57D0`，支持柔和暗色 `SoftDark` 一键切换）、左侧 7 页矢量 SVG 图标胶囊导航栏与圆角卡片布局，去除冗杂中英并排按钮标注，在右上角提供小巧 `⇄ EN` / `⇄ 中文` 单按钮即时切换纯中文与纯英文界面（`UiLanguage` 同步支持保存至 `.wdi_config/settings.json`）。
- **固定 15 章完整诊断能力**：新增 Ch12 电源管理 7 项核心 AC/DC 子设置 + 快速启动原生只读采集、Ch01 芯片组/蓝牙跨模块真实摘要、Ch10 VPN 失败事件自动联动。
- **离线便携与隐私保护**：单文件 `win-x64` 绿色便携运行，零安装、零联网；支持 6 项脱敏策略自由组合与本地便携设置持久化（`.wdi_config/settings.json`）；原始 TXT 报告永不被覆盖；IPv6 自动脱敏维持安全门禁锁定。

## 构建与运行信息（Windows 11 本机发布实测）
- **EXE 文件名**：`WinDeviceInspector.exe`（本地交付路径：`D:\[12]DevTools\Antigravity\WinDevice-Inspector\Release输出\WinDeviceInspector.exe`）
- **文件大小**：`65,218,079` bytes
- **SHA-256**：`0b574f48387345439ae1f7faec3f3ab8b7de0b38c263f661606062df7f66316a`
- **构建时间**：`2026-12-06 20:30:55 +08:00`
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（self-contained `win-x64` 单文件运行）
- **发布命令**：`dotnet publish src/WinDeviceInspector.App/WinDeviceInspector.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -p:NuGetAudit=false`

## 使用说明
1. **首次启动**：双击 `WinDeviceInspector.exe`（可放在任意目录或 U 盘）。程序会默认请求管理员权限以读取 SMART、BitLocker、TPM 等受保护硬件信息；若点击“否”拒绝 UAC，程序仍会以普通用户模式安全启动，受限项诚实标注 `PermissionDenied`。
2. **开始扫描**：在“设备总览”或“诊断中心”点击“全面扫描”或勾选模块后点击“专项扫描”，确认只读提示后开始采集，可随时点击“取消扫描”。
3. **查看与分享报告**：原始报告保存在程序同级 `Reports/` 目录；如需对外求助，请在“报告中心”点击“生成脱敏分享副本”（保存至 `Reports/Shareable/`），并在发送前人工复核 IPv6 信息。
4. **常见问题**：
   - *台式机无电池/无蓝牙*：属于正常硬件事实，报告会诚实显示 `NotPresent` 或 `None detected in PnP inventory`，绝不误判为故障。
   - *U 盘只读*：主目录写入失败时会弹出“另存为”对话框选择备用路径。
