# WinDevice-Inspector 兼容版（XP SP3 – Win11）

<p align="center">
  <strong>纯原生 Win32 C11 · PE32 i386 (<code>SubsystemVersion 5.01</code>) · 单文件约 <code>384 KiB</code> · 零 <code>.NET</code> / 零外部运行库依赖</strong>
</p>

本目录是 **WinDevice-Inspector** 针对老旧 Windows 系统及极致便携场景推出的独立原生 Win32 C11 版本，所在分支为 **`feat/legacy-xp-win32`**（完全隔离，不改动 `main` 或现代 `.NET 10` 旗舰版分支 `delivery/TASK-0008-audio-ui-refinement`）。

- **最新候选发布**：[v1.2.0-legacy-xp-rc7 (Pre-release)](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.2.0-legacy-xp-rc7)
- **文件大小**：`393,216 bytes`（`~384 KiB`）
- **SHA-256**：`870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`
- **返回仓库首页说明**：[../../README.md](../../README.md) · [English](../../README.en.md) · [更新日志](../../CHANGELOG.md) · [安全说明](../../SECURITY.md)

---

## 一、快速使用指南

### 1. 下载与启动
1. 从 [v1.2.0-legacy-xp-rc7](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.2.0-legacy-xp-rc7) 下载 `WinDeviceInspector-XP.exe` 与 `SHA256SUMS.txt`；
2. 放在任意可写文件夹或 U 盘中，双击直接运行（**不需要安装 .NET，不写注册表，不会启动时自动扫描**）；
3. 如需完整读取硬盘 SMART、蓝屏 `Minidump` 或更多进程路径，请右键「以管理员身份运行」。

### 2. 界面功能导览
整体沿用经典 **AIDA64 / Windows 设备管理器** 高信息密度浅色布局（支持 100%/125%/150% DPI 自适应）：
- **顶部工具栏**：`全面扫描` / `专项扫描` / `取消` / `导出分享副本` / `打开报告目录` / `刷新历史` / `复制 AI 简报` + 当前报告摘要徽章 + **`⇄ EN` 中英即时切换**。
- **左侧导航树（4 组 14 页）**：
  - **计算机**：`系统概述`、`运行库与工具链`
  - **系统诊断**：`诊断扫描中心`（15 章勾选 + 八态耗时表）、`系统错误事件`、`启动与系统健康`
  - **硬件设备**：`内存模块`（SMBIOS Type 17 卡片）、`PnP 设备管理器`、`存储与 SMART`（NVMe/ATA 卡片 + `DEC/HEX` 切换 + 参考标准）、`显示器与屏幕`（多屏 EDID 与像素时钟/时序）、`音频与外设`（默认播放/录音摘要卡 + 端点折叠 + 真实 `EndpointId` 复制）、`网络与连接`（物理网卡卡片 + WLAN 详情 + 自动隐藏虚拟/筛选器接口 + 隐藏 `TIME_WAIT`）
  - **报告与维护**：`报告中心`（15 章 TXT 预览/导出/导入/复制 SHA-256）、`历史记录与对比`（LCS 顺序与重复敏感 Diff）、`选项设置`（可滚动分组面板：语言、隐私脱敏、锁定关闭的 IPv6 门禁、可编辑便携根目录）
- **底部状态栏**：左侧管理员/标准用户徽章、扫描中按需显示的蓝色进度条、状态提示与当前便携根目录（自动展开 `8.3` 短路径）。

### 3. 常用页面预览（已脱敏）

| 存储与 SMART | 音频与外设 | 网络与连接 |
| :---: | :---: | :---: |
| ![存储与 SMART](../../docs/images/ui-storage.png) | ![音频与外设](../../docs/images/ui-audio.png) | ![网络与连接](../../docs/images/ui-network.png) |

### 4. 命令行参数（可选）

```cmd
WinDeviceInspector-XP.exe --portable-root "D:\MyWDI"
WinDeviceInspector-XP.exe --page 7
WinDeviceInspector-XP.exe --scan-and-exit "D:\OutDir"
```

- `--portable-root <dir>`：临时指定报告与配置文件根目录；
- `--page <0..13>`：启动后直接打开指定导航页（`0` 概述、`2` 诊断中心、`7` 存储、`8` 显示器、`9` 音频、`10` 网络、`11` 报告、`12` 历史、`13` 设置）；
- `--scan-and-exit <dir>`：无界面执行一次全量扫描并将报告与摘要写入 `<dir>` 后退出（用于自动化验证）。

---

## 二、架构亮点：XP 零依赖与现代系统动态升级

本程序通过严格的 PE32 静态导入控制，保证**零 Vista+ / UCRT / `api-ms-*` / `winpthreads` 静态依赖**；启动后按实际 OS 版本动态探测 API，做到“老系统稳妥回退、新系统能力全开”：

```mermaid
flowchart LR
    Bin["WinDeviceInspector-XP.exe<br/>PE32 i386 · 5.01 · 14 个 XP 系统 DLL"] --> Probe{"运行时 OS 与<br/>GetProcAddress 探测"}
    Probe -- "Windows XP SP3" --> XP["兼容回退路径<br/>winmm.dll (音频)<br/>GetAdaptersInfo / GetTcpTable<br/>OpenEventLogW / GetDeviceCaps"]
    Probe -- "Vista / Win7 / Win10 / Win11" --> Mod["动态增强路径<br/>MMDeviceAPI COM (完整端点名)<br/>GetSystemFirmwareTable ('RSMB')<br/>CM_Get_DevNode_PropertyW (PCIe)<br/>wlanapi / GetExtendedTcpTable<br/>GetDpiForMonitor / RtlGetVersion"]
```

- **纯 C FIPS 180-4 SHA-256**：无需 `bcrypt.dll`（XP 不存在）。
- **核心硬件解析器**：128 字节 EDID 解析器（PNP 厂商/型号/物理尺寸/像素时钟/前后沿/H&V 极性）、ATA `SMART_RCV_DRIVE_DATA` 与 NVMe Health Log、SMBIOS Type 0/1/2/17 内存条解析、PCIe 链路（PID `9/10/11/12`）、WER 语义解析。
- **报告与安全（`rc3` 加固）**：
  - 固定 15 章 UTF-8 BOM + CRLF TXT（上限扩展至 PnP `2000` / 驱动 `1000` / 网络连接 `400`），64 位 FNV-1a 哈希预过滤 LCS Diff（安全 DP 上限 `4,000,000` 格）；
  - `wdi_write_utf8_bom_file_atomic_in_root()` 统一覆盖 `Reports/` 与 `Reports/Shareable/`（临时文件 + `FlushFileBuffers` 返回值校验 + `GetFinalPathNameByHandleW` + `MoveFileExW`）；
  - Vista+ `wdi_safe_delete_file_in_root()` 动态加载 `SetFileInformationByHandle` 按句柄删除；对比与历史查看直接复用已校验句柄读取；`normalize_full_path()` 逐级展开 `8.3` 短路径以兼容尚不存在的临时/目标文件；
  - 接通 `redact_pnp`（PnP 唯一实例后缀脱敏）与通用 `C:\Users\<任意用户名>\` 路径脱敏（保留 `Public`）；**IPv6 自动脱敏永久锁定关闭（`TASK-0003-AUDIT-R7`）**。
- **桌面健壮性（`rc2`–`rc3`）**：独立双缓冲 `WdiCard` 控件（支持 GDI `Ellipse` 彩色状态圆点与 `WM_PRINTCLIENT`，杜绝窄窗口空白卡）、搜索框 `suppress_notify` 重入防护与 `EM_SETMARGINS` 边距、DPI 自适应列宽缩减、深色宿主主题下的浅色控件一致性加固、`TreeView_EnsureVisible` 及双语友好错误提示 `wdi_format_win32_error()`。

---

## 三、已验证证据（`v1.2.0-legacy-xp-rc7`）

验证环境：Windows 11 Build 26300，150% DPI，管理员与标准用户双路径：

| 验证项 | 结果 | 详情 |
| :--- | :---: | :--- |
| **Release 编译** | `PASS` | `0` 警告、`0` 错误（`w64devkit` GCC 16.2.0 `i686-w64-mingw32`，`-std=c11 -O2 -Wall -Wextra`） |
| **XP PE32 静态导入审计** | `PASS` | `pei-i386`，`SubsystemVersion 5.1`，`14` 个 XP 系统 DLL，`268` 个静态符号，零 Vista+/UCRT 静态导入 |
| **自动化单元测试** | `74 / 74 PASS`（管理员） | 管理员会话实跑 `74 / 74 PASS`（含真实 NTFS Junction + 文件 Symbolic Link 拦截与外部哨兵 SHA-256 未改动）；标准用户 `72 / 72 PASS`（符号链接项按预期 `SKIP`） |
| **外接 6TB USB SAS 真盘实测** | `PASS`（部分成功） | 管理员实跑 `Source=SAT-16:ATA_PASS_THROUGH(0x85) + LOG_SENSE`、`Status=部分成功`、`Temp=OK / Health=N/A / POH=OK / Cycles=OK`、`Summary:` 输出 `Health=N/A` |
| **全分辨率实时截图 QA** | `PASS WITH MINOR NOTES` | `12/12` 张（`1770x1110` 与 `1320x840` 窄窗口 @ 150% DPI），独立子代理逐张核验零 P0/P1 缺陷；8 张对外展示图通过 `ZERO PII LEAK - PASS` |

---

## 四、从源码构建与验证

依赖工具：`w64devkit`（`i686-w64-mingw32`：GCC + `windres` + `objdump`）与 Python 3。`build.bat` 会自动从 `PATH` 检测 `gcc.exe`，或读取环境变量 `W64DEVKIT_BIN`（不再硬编码本机路径）。

```cmd
cd legacy\WinDeviceInspector-XP
set W64DEVKIT_BIN=C:\path\to\w64devkit\bin
build.bat
build\wdi_legacy_tests.exe
```

`build.bat` 会自动执行四步：编译 Win32 资源 → 编译 `WinDeviceInspector-XP.exe` → 编译 `wdi_legacy_tests.exe` → 调用 `tools\check_xp_imports.py` 审计 PE32 静态导入。

---

## 五、已知限制与未验证项（诚实披露）

- **物理 / 虚拟机 Windows XP SP3 与 Windows 7 实机运行**：**`NOT VERIFIED`**（当前仅完成 PE32 `5.01` 静态导入审计及 Windows 11 Build 26300 实机测试）。
- **无 SSE2 指令集的老旧 CPU（如 Pentium III）**：**不支持**（`w64devkit-x86-2.12.1` 运行库默认以 `-march=pentium4 -mfpmath=sse` 构建）。
- **Intel RST / VMD（`iaStorVD.sys`）**：暂未实现厂商私有 `IOCTL_SCSI_MINIPORT` / CSMI 透传。
- **UAC 交互确认 / 拒绝弹窗**：**`NOT VERIFIED`**。
- **XP 音频回退限制**：XP 下回退至 `winmm.dll`，系统 API 本身将设备名截断为 31 字符（`MAXPNAMELEN=32`）；Vista+ 使用 `MMDeviceAPI` 完整名称。
- **XP 运行时长回绕**：XP 下 `GetTickCount` 每 49.7 天回绕一次。
- **XP 安全删除差异**：XP 无 `SetFileInformationByHandle`，因此删除前重新校验 ReparsePoint 链而非按句柄删除。
- **深色宿主主题非客户区与菜单栏**：Win11 深色主题下，系统标题栏、菜单栏与滚动条滑块仍跟随宿主深色，客户区主面板保持统一浅色。
- **非阻塞微小细节**：极窄窗口（`1320x840`）下部分长列文字按预期省略号截断；网络页右侧 `进程路径` 列需横向滚动查看完整路径。

---

## 六、English Quick Summary

`WinDeviceInspector-XP.exe` (`v1.2.0-legacy-xp-rc7`) is a standalone 384 KiB native Win32 C11 (`PE32 i386`, `SubsystemVersion 5.01`) build targeting Windows XP SP3 through Windows 11 with zero `.NET` or external runtime dependencies.

- **Download**: [v1.2.0-legacy-xp-rc7](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.2.0-legacy-xp-rc7) (`393,216` bytes, SHA-256 `870d469657c078ec1f9e7458f57fead47ea35b3339cf9bbdda911efcfaca96d5`).
- **Build & Audit**: `build.bat && build\wdi_legacy_tests.exe` (0 warnings/errors, `268` XP-safe static imports, `74/74` admin tests passing incl. real NTFS Junction & file Symbolic Link, live 6TB USB SAS `SAT-16 + LOG_SENSE` returning `Temp/POH/Cycles` with honest `Partial` & `Health=N/A`, `12/12` live full-DPI screenshot QA `PASS WITH MINOR NOTES`, 8 public showcase PNGs `ZERO PII LEAK - PASS`).
- **Read-Only Boundary**: System collection is read-only and never modifies Windows settings; the app writes only its own reports, shareable copies, local history index, and INI config per user action. IPv6 auto-redaction remains permanently locked OFF (`TASK-0003-AUDIT-R7`).
- **Not Verified**: Live physical/VM Windows XP SP3 and Windows 7 execution, pre-SSE2 CPUs (e.g., Pentium III), `iaStorVD` vendor miniport SMART passthrough, and interactive UAC consent/decline prompts.
