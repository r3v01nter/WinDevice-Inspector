# WinDevice-Inspector v1.0.0 发布说明 | Release Notes (TASK-0005)

## 版本亮点
- **经典紧凑实用型 WPF 桌面界面**：采用标准 Windows 实用工具四层结构（顶部 Menu 菜单栏 + 统一 `28px` 单色线条矢量图标 ToolBar 工具栏 + 6 个顶部选项卡 TabControl + 底部经典 StatusBar 状态栏，支持浅色 `#F0F0F0/#FFFFFF` 与暗色切换）；去掉冗余双语拼接，右上角保留小巧 `⇄ EN` / `⇄ 中文` 按钮实现纯中文/纯英文即时整界面切换，默认 `1120×700` 一屏展示高密度信息。
- **固定 15 章完整诊断能力**：新增 Ch12 电源管理 7 项核心 AC/DC 子设置 + 快速启动原生只读采集、Ch01 芯片组/蓝牙跨模块真实摘要、Ch10 VPN 失败事件自动联动。
- **离线便携与隐私保护**：单文件 `win-x64` 绿色便携运行，零安装、零联网；支持 6 项脱敏策略自由组合与本地便携设置持久化（`.wdi_config/settings.json`）；原始 TXT 报告永不被覆盖；IPv6 自动脱敏维持安全门禁锁定。

## 构建与运行信息（Windows 11 本机发布实测）
- **EXE 文件名**：`WinDeviceInspector.exe`（本地交付路径：`D:\[12]DevTools\Antigravity\WinDevice-Inspector\Release输出\WinDeviceInspector.exe`）
- **文件大小**：`65,217,169` bytes
- **SHA-256**：`8b1b918108ed40c12784ec4b6643f62d33911b4725d5d24688db298d4b3fcca9`
- **构建时间**：`2026-12-06 20:43:22 +08:00`
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（self-contained `win-x64` 单文件运行）
- **发布命令**：`dotnet publish src/WinDeviceInspector.App/WinDeviceInspector.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -p:NuGetAudit=false`

## 使用说明
1. **首次启动**：双击 `WinDeviceInspector.exe`（可放在任意目录或 U 盘）。程序会默认请求管理员权限以读取 SMART、BitLocker、TPM 等受保护硬件信息；若点击“否”拒绝 UAC，程序仍会以普通用户模式安全启动，受限项诚实标注 `PermissionDenied`。
2. **开始扫描**：在“设备总览”或“诊断中心”点击“全面扫描”或勾选模块后点击“专项扫描”，确认只读提示后开始采集，可随时点击“取消扫描”。
3. **查看与分享报告**：原始报告保存在程序同级 `Reports/` 目录；如需对外求助，请在“报告中心”点击“生成脱敏分享副本”（保存至 `Reports/Shareable/`），并在发送前人工复核 IPv6 信息。
4. **常见问题**：
   - *台式机无电池/无蓝牙*：属于正常硬件事实，报告会诚实显示 `NotPresent` 或 `None detected in PnP inventory`，绝不误判为故障。
   - *U 盘只读*：主目录写入失败时会弹出“另存为”对话框选择备用路径。
