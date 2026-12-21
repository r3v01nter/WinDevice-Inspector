# WinDevice-Inspector v1.0.0-task0005-r6-rc 预发布说明 | Pre-release Notes (TASK-0005 R6)

> 说明：本版本为 **TASK-0005-R6 Pre-release 候选包**（非正式稳定版），仅用于最终独立审计与验收。

## 版本亮点
- **R4 全路径安全与 TOCTOU 防护闭环**：`LocalScanHistoryStore` 已将 `.wdi_history` 目录、`index.json`、原子临时文件、损坏索引备份与 `Reports/*.txt` 全部纳入统一的 `ReparsePoint` 逐级检测与 Win32 句柄最终路径校验层，防止越界读取、覆盖与删除。
- **纯正经典 Windows 实用工具界面 + 原生 System32 系统图标**：采用 AIDA64 Extreme + WinRAR + Windows 设备管理器风格的分栏紧凑结构，设备清单与总览直接渲染本机 `16×16` 彩色系统硬件图标；支持中英文切换（`⇄ EN` / `⇄ 中文`）与纯 ASCII `yyyy.MM.dd-HH.mm.ss` 报告命名。
- **固定 15 章完整诊断能力**：覆盖 CPU/GPU/主板/内存/存储/SMART/Dirty Bit/PCIe 链路/PnP/USB/驱动/音频/显示器/网络/VPN 失败/电源 7 项 AC/DC 子设置/安全状态/启动项与服务/待重启/PATH 冲突/Minidump & WER/运行库与工具链。
- **离线便携与隐私保护**：单文件 `win-x64` 绿色便携运行，零安装、零联网；原始 TXT 报告永不被分享脱敏覆盖；IPv6 自动脱敏维持安全门禁锁定。

## 构建与运行信息（Windows 11 本机 R6 发布实测）
- **EXE 文件名**：`WinDeviceInspector.exe`
- **文件大小**：`65,416,546` bytes
- **SHA-256**：`4DBCC7474FE8CFF87D2C86F7DD3CDEC35FBD37FDCE781A55C89326175B636B67`
- **构建时间**：`2026-12-09 23:39:55 +08:00`
- **.NET SDK / Runtime**：`.NET SDK 10.0.404` / `.NET Runtime 10.0.15`（self-contained `win-x64` 单文件运行）
- **发布命令**：`dotnet publish src/WinDeviceInspector.App/WinDeviceInspector.App.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -p:NuGetAudit=false`

## 使用说明
1. **首次启动**：双击 `WinDeviceInspector.exe`（可放在任意目录或 U 盘）。程序默认请求管理员权限以读取 SMART、BitLocker、TPM 等受保护硬件信息；若拒绝 UAC，程序仍以普通用户模式安全启动，受限项诚实标注 `PermissionDenied`。
2. **开始扫描**：点击“全面扫描”或先在“诊断扫描中心”勾选模块后点击“专项扫描”，确认只读提示后开始采集，可随时取消。
3. **查看与分享报告**：原始报告保存在程序同级 `Reports/` 目录；对外求助请在“报告中心”点击“生成脱敏分享副本”（保存至 `Reports/Shareable/`），并在发送前人工复核 IPv6 信息。
