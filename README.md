<p align="center">
  <img src="docs/images/banner.svg" alt="WinDevice-Inspector — Windows 离线便携只读设备诊断工具" width="100%" />
</p>

<p align="center">
  <strong>离线优先 · U 盘便携 · 只读系统采集 · 固定 15 章双语 TXT 报告 · 一键脱敏分享</strong>
</p>

<p align="center">
  <a href="#版本选择">版本选择</a> ·
  <a href="#界面预览">界面预览</a> ·
  <a href="#5-分钟快速上手">快速上手</a> ·
  <a href="#15-章报告结构">15 章报告</a> ·
  <a href="#只读边界与隐私安全">隐私安全</a> ·
  <a href="#常见问题-faq">常见问题</a> ·
  <a href="legacy/WinDeviceInspector-XP/README.md">XP 兼容版说明</a> ·
  <a href="README.en.md">English</a>
</p>

---

## 这是什么？

**WinDevice-Inspector** 是一款面向日常用户、装机维护者与故障排查场景的 Windows 综合设备与系统诊断工具。

- **一处看全**：无需安装 AIDA64、CrystalDiskInfo、GPU-Z 或翻遍设备管理器/事件查看器，点击一次即可只读汇总 CPU、GPU、内存、主板/BIOS、存储 SMART、显示器 EDID、音频端点、网络与端口、运行库、启动项、系统安全状态和崩溃证据。
- **报告对人和 AI 都友好**：每次扫描自动生成固定 15 章、UTF-8 BOM、CRLF 的纯文本 `.txt` 报告，支持 `Ctrl+F` 快速检索、软件内导入查看、两份报告对比（Diff）以及一键「复制 AI 简报」。
- **真实数据绝不擅自遮挡**：**软件实时界面与默认保存的原始报告（Raw Report）100% 保留真实公网 IPv4 / 公网 IPv6 与全部硬件信息**，方便你自己排障核对；脱敏仅在你主动点击「导出脱敏分享副本」且勾选对应项时生效。
- **安心便携**：无需安装、不自动联网上传、不修改目标电脑系统设置；拷贝到 U 盘即可即插即用，删掉文件夹即可彻底清理。

> **当前正式发布版本**：统一入口 **[v1.3.2](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2)**（GitHub `Latest`）同时提供现代旗舰版 **`WinDeviceInspector.exe`**（`.NET 10` WPF，Win10/11 x64，`~62.6 MiB`）与经典兼容版 **`WinDeviceInspector-XP.exe`**（原生 Win32 C11 `v1.2.0-legacy-rc8`，`XP SP3 – Win11`，`~384 KiB`）。

## 仓库目录导航（开发与审查先看源码）

| 目录 | 用途 |
| :--- | :--- |
| [`src/`](src/) | 旗舰版 `.NET 10` WPF 源码（6 个分层项目） |
| [`legacy/WinDeviceInspector-XP/`](legacy/WinDeviceInspector-XP/) | 经典兼容版原生 Win32 C11 源码与测试 |
| [`tests/`](tests/) | 旗舰版自动化单元测试（`Core` / `Collectors` / `ReportingAndPersistence` / `App`） |
| [`scripts/`](scripts/) | 文档链接、SVG 与仓库级 PII/秘密扫描脚本 |
| [`.github/`](.github/) | CI 工作流（含临时 TRX Artifact 上传）、Dependabot、PR/Issue 模板、`CODEOWNERS` |
| [`docs/PII_EXCEPTIONS.md`](docs/PII_EXCEPTIONS.md) | 经负责人明确批准保留原样的历史 TRX 精确例外清单（路径 + Git blob SHA） |
| [`DELIVERY/`](DELIVERY/) | 历史交付与任务归档证据（保留追溯，**不要**作为日常源码入口） |

---

## 版本选择

```mermaid
flowchart LR
    Start(["选择你的 Windows 环境"]) --> Q1{"系统版本是什么？"}
    Q1 -- "Windows 10 / 11 (64 位)" --> Q2{"更看重什么体验？"}
    Q1 -- "Windows XP SP3 / Vista / 7 / 8" --> Legacy["下载 XP 兼容版<br/>WinDeviceInspector-XP.exe (v1.2.0-legacy-rc8)<br/>(原生 Win32 · ~384 KiB · 零依赖)"]
    Q2 -- "完整现代 UI 与全部功能" --> Flagship["下载旗舰版 (推荐)<br/>WinDeviceInspector.exe (v1.3.2)<br/>(.NET 10 WPF · 免安装便携)"]
    Q2 -- "极致小巧、秒开、老硬件" --> Legacy
```

| 对比维度 | 旗舰版 `WinDeviceInspector.exe`（推荐） | 经典兼容版 `WinDeviceInspector-XP.exe` |
| :--- | :--- | :--- |
| **统一下载入口** | [v1.3.2 Release 页面](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2) | [v1.3.2 Release 页面](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2) |
| **技术栈** | C# / `.NET 10` / WPF (x64) | 原生 Win32 C11 (`PE32 i386`, `5.01`) |
| **支持系统** | Windows 10 / 11 x64 | Windows XP SP3 / Vista / 7 / 8 / 10 / 11 |
| **文件体积** | **`65,594,723 bytes` (`~62.6 MiB`)** 单文件 | 详见 Release `SHA256SUMS.txt`（`~384 KiB`） |
| **运行库依赖** | 自包含单文件（无需另装 .NET） | 零依赖（仅系统原生 `msvcrt.dll`） |
| **分支来源** | `main` | `main`（`legacy/WinDeviceInspector-XP/`） |
| **当前验证状态** | `208/208` 测试（含真实 `Reports\` 与 `Shareable\` NTFS Junction 拦截、脱敏增强、`SoftDark` 全 XAML 审计、15 章校验）· 零 NuGet 漏洞 · CI 单文件发布演练 | `v1.2.0-legacy-rc8`：补充自定义 `PortableRoot` 脱敏 · XP 导入审计 `PASS` (`268` 符号) · CI 全量测试（XP/Win7 实机 `NOT VERIFIED`） |

> **提示**：如下载 `WinDeviceInspector-XP.exe`，可前往 [legacy/WinDeviceInspector-XP/README.md](legacy/WinDeviceInspector-XP/README.md) 查看兼容版专属使用说明、动态 API 升级机制与已知限制。

---

## 界面预览

### 旗舰版 `.NET 10` WPF（`v1.2.1` 实机脱敏截图）

> **诚实说明**：以下旗舰版与兼容版截图分别拍摄于 `v1.2.1` 与 `rc3` 时期，`v1.3.0`–`v1.3.2` 的 UI 精修与多 DPI（100%/125%/150%/200%）实机重拍截图尚待补充。

| 首次打开空状态引导 + 弹性顶栏（150% DPI） | `Ctrl+K` 纯内存全局跨页搜索 |
| :---: | :---: |
| ![旗舰版首页与空状态引导](docs/images/flagship-home.png) | ![旗舰版全局搜索](docs/images/flagship-search.png) |

<p align="center">
  <b>「关于」弹窗（一键打开发布页 + 本地按需计算 SHA-256）</b><br/>
  <img src="docs/images/flagship-about.png" alt="旗舰版关于弹窗" width="520"/>
</p>

### 经典兼容版 Win32（150% DPI 全模块脱敏截图）

以下截图展示经典兼容版的高信息密度桌面布局。**所有主机名、用户名、序列号、IP/IPv6、MAC、Wi-Fi 名称、扫描 GUID、代理端口及本地路径均已脱敏遮挡为 `<HOST>`、`<USER>`、`<SERIAL>` 等占位符，并通过零泄露复审。**

| 系统概述（首页摘要 + 双击跳转） | 诊断扫描中心（15 章专项勾选 + 状态表） |
| :---: | :---: |
| ![系统概述](docs/images/ui-overview.png) | ![诊断扫描中心](docs/images/ui-diagnostics.png) |
| **存储与 SMART（彩色状态点 + 参考标准）** | **显示器与屏幕（多屏 EDID + 像素时钟/时序）** |
| ![存储与 SMART](docs/images/ui-storage.png) | ![显示器与屏幕](docs/images/ui-displays.png) |
| **音频与外设（默认设备卡 + 端点折叠）** | **网络与连接（状态圆点 + 物理网卡 + 端口）** |
| ![音频与外设](docs/images/ui-audio.png) | ![网络与连接](docs/images/ui-network.png) |
| **报告中心（15 章固定结构 UTF-8 BOM 预览）** | **选项设置（语言、脱敏开关与便携目录）** |
| ![报告中心](docs/images/ui-reports.png) | ![选项设置](docs/images/ui-settings.png) |

---

## 5 分钟快速上手

```mermaid
flowchart TD
    S1["1. 下载 EXE 并校验 SHA-256<br/>放入任意目录或 U 盘"] --> S2["2. 双击启动程序<br/>(不会自动后台扫描)"]
    S2 --> S3{"3. 选择扫描方式"}
    S3 -- "全面排查" --> S3A["点击工具栏「全面扫描」<br/>自动采集全部 15 章"]
    S3 -- "只查某几项" --> S3B["点击「专项扫描」<br/>勾选模块后点击「启动所选专项扫描」"]
    S3A --> S4["4. 在左侧树形菜单浏览结果<br/>原始 TXT 自动保存至 Reports/"]
    S3B --> S4
    S4 --> S5{"5. 需要发给他人或 AI？"}
    S5 -- "只要核心摘要" --> S5A["点击「复制 AI 简报」直接粘贴"]
    S5 -- "需要完整报告" --> S5B["点击「导出分享副本」<br/>生成脱敏副本后再分享"]
    S5 -- "对比前后变化" --> S5C["进入「历史记录与对比」<br/>选择两份 TXT 执行 Diff"]
```

### 第 1 步：下载并校验（推荐）

从对应 Release 页面下载 `EXE`（或便携 `ZIP`）和同页的 `SHA256SUMS.txt`，放在任意可写文件夹（如桌面新建文件夹或 U 盘）。

在 PowerShell 中可快速核对文件完整性（以兼容版为例）：

```powershell
Get-FileHash .\WinDeviceInspector-XP.exe -Algorithm SHA256
Get-Content .\SHA256SUMS.txt
```

### 第 2 步：启动程序

- 直接双击运行即可。**程序不会在启动时悄悄执行后台扫描**，始终由你主动点击开始。
- 如需尽量读取硬盘 SMART、蓝屏转储 `Minidump`、卷 Dirty Bit 等受限信息，可右键「以管理员身份运行」，或在「选项设置」中点击「以管理员身份重启 (UAC)」。拒绝 UAC 也不会崩溃，仅相关项会如实标记为 `权限不足`。

### 第 3 步：发起扫描

- **扫描分档与耗时口径**：旗舰版提供 `Fast`（核心硬件目标 `≤ 800 ms`）、`Full`（目标 `≤ 3 s`）与 `Deep`（含事件/劫持/运行库全探针）三档预设，并在报告头分别输出 `Startup / Elevation / Collection / Save` 四段耗时（**真机中位耗时暂标 `NOT VERIFIED`**，不宣称全量扫描恒在几百毫秒内）。
- **离线原则（无自动更新）**：因工具定位为离线便携只读诊断，**不内置联网自动更新**；新版本请从 GitHub Release 手动下载并核对 `SHA256SUMS.txt`。
- **全面扫描**：点击顶部工具栏 **`全面扫描`**，一次性完成全部 15 章只读采集。
- **专项扫描**：点击顶部 **`专项扫描`** 进入「诊断扫描中心」，自由勾选需要的模块（如只勾选存储与事件日志），再点击 **`启动所选专项扫描`**。
- **随时取消**：扫描过程中可点击 **`取消`** 中止任务。

### 第 4 步：高效浏览界面

- **左侧导航树**：按「计算机 / 系统诊断 / 硬件设备 / 报告与维护」分组，拖动中间分隔条可自由调整宽度。
- **顶部卡片切换**：在「内存模块」「存储与 SMART」「显示器与屏幕」「网络与连接」页面，点击上方卡片即可切换对应硬件并查看底部详情。
- **表格快捷操作**：
  - **右键任意行**：复制首列名称、复制整行信息或查看完整详情；
  - **双击事件 / 健康 / 设备 / 音频行**：弹窗查看完整未截断内容；
  - **双击概述行**：快速跳转到对应硬件详情页；
  - **存储页**：右上角可切换原始值 **`十进制 (DEC) / 十六进制 (HEX)`**；NVMe 自动隐藏空的「当前 / 最差」列；
  - **音频页**：默认折叠已禁用 / 断开 / 不存在端点（底部 TXT 报告始终完整保留全部枚举）；
  - **网络页**：默认隐藏 `QoS`、`WFP`、`内核调试器`、`Meta Tunnel`、`Loopback` 及未挂载接口，并默认勾选「隐藏 TIME_WAIT 连接」，让正在使用的物理网卡和监听端口一目了然。
- **中英文即时切换**：点击工具栏右上角 **`⇄ EN` / `⇄ 中文`** 即可实时切换界面语言。

### 第 5 步：报告导出、导入、对比与 AI 辅助排查

- **原始报告自动留存**：每次扫描完成后自动保存到 `便携目录\Reports\`，文件名包含计算机名、模式与纯英文时间戳（如 `HOST FullScan 2026.12.19-20.30.00.txt`）。
- **发给 AI 诊断的正确姿势**：
  1. **快速问诊**：点击工具栏 **`复制 AI 简报`**，粘贴到聊天框即可；
  2. **完整排查**：先在「选项设置」确认脱敏项（默认开启），再点击 **`导出分享副本`**，程序会在 `Reports\Shareable\` 生成**独立**脱敏副本，**绝不覆盖原始报告**；
  3. **高级全量网络排查**：如确需把真实 IP / 网络细节交给可信环境下的排查工具或 AI，可在「选项设置」点击 **`一键关闭脱敏（完整诊断）`** 并保存，用完后点击 **`恢复默认隐私脱敏`**。
- **读取外部报告**：通过菜单 `文件 → 导入/读取报告文件 (.txt)` 或「报告中心 → `导入报告 (.txt)`」，可在软件内只读浏览别人发给你的报告。
- **对比两份报告**：进入「历史记录与对比」→ **`对比报告`**，采用**保留行顺序与重复次数的序列 LCS Diff**，避免把“重复次数变化”或“顺序变化”漏掉。

---

## 15 章报告结构

所有扫描均按固定 15 章输出（方便跨机器对比与 `Ctrl+F` 搜索）：

| 章号 | 章节名称 | 主要采集内容 | 管理员权限收益 |
| :---: | :--- | :--- | :--- |
| `[01]` | 计算机与操作系统 | 主机名、OS 版本/Build/UBR、架构、安装日期、启动时间、时区/语言 | — |
| `[02]` | 处理器 (CPU) | 型号、厂商、标识符、逻辑线程数、估算频率 | — |
| `[03]` | 图形处理器 (GPU) | 型号、厂商、显存、驱动版本/日期/INF、PCIe 链路速率与宽度、虚拟显卡标记 | 部分环境更完整 |
| `[04]` | 主板与 BIOS | 主板厂商/型号/版本/序列号、BIOS 版本/日期、UEFI/Legacy | — |
| `[05]` | 内存 (RAM) | 总量/可用/占用率、SMBIOS Type 17 内存条插槽、容量、速率、电压 | — |
| `[06]` | PnP 设备管理器 | 当前设备列表、类别、厂商、问题码、实例 ID、硬件 ID | — |
| `[07]` | 驱动程序清单 | 已安装驱动版本、日期、INF 文件名 | — |
| `[08]` | 存储与 SMART | 物理磁盘、总线/分区、盘符映射、NVMe/ATA SMART、温度、通电时间、卷 Dirty Bit | **强烈建议**（部分磁盘与 Dirty Bit） |
| `[09]` | 显示器与音频 | 多屏 EDID（型号/尺寸/像素时钟/时序/极性/缩放）、音频控制器与端点状态 | — |
| `[10]` | 网络与连接 | 物理/虚拟适配器、IPv4/IPv6/网关/DNS、WLAN(SSID/PHY/信号/速率)、TCP/UDP 端口与进程、代理、防火墙、hosts | 可获取更多受限进程路径 |
| `[11]` | 运行库与启动健康 | VC++ / .NET / WebView2 / DirectX / 常见工具链及日期来源、启动项、服务、待重启信号、PATH 冲突 | — |
| `[12]` | 电源管理 | 供电方式（AC/DC）、电池状态与电量、电源计划 | — |
| `[13]` | 安全状态 | UAC、内核隔离 (HVCI)、Defender 实时保护、防火墙分配置状态 | 部分状态更完整 |
| `[14]` | 错误事件与崩溃转储 | 近期定向错误/警告事件、Minidump 数量与状态、WER 崩溃报告解析 | **建议**（`Minidump` 目录常需权限） |
| `[15]` | 采集覆盖与数据来源 | 15 章逐章八态状态、耗时、API 数据来源、字段完整性说明与错误证据 | — |

---

## 只读边界与隐私安全

> **准确的只读边界说明**：系统采集只读，不修改 Windows 系统设置；软件会根据用户操作写入自身报告、分享副本、历史索引和配置文件。

```mermaid
flowchart LR
    OS["Windows 系统<br/>(API / 注册表 / SMART / EDID / 日志)"] -->|"只读采集<br/>不改系统设置"| Snap["内存快照"]
    Snap --> Raw["Reports/<br/>原始报告 (.txt)<br/>本地留存 · 永不覆盖"]
    Snap -->|"按脱敏配置生成独立副本<br/>(IPv6 自动脱敏锁定关闭)"| Share["Reports/Shareable/<br/>脱敏分享副本 (*_Shareable.txt)"]
    UI["用户操作<br/>(语言 / 目录 / 历史管理)"] --> Cfg["便携配置文件<br/>INI / 本地历史索引"]
    Cfg --> Guard{"路径安全门禁<br/>(拦截 NTFS Junction /<br/>ReparsePoint 越界)"}
    Guard -->|"仅限便携根目录内"| Disk[("本地便携目录 / U 盘")]
```

### 脱敏与安全保障要点

- **原始与分享严格隔离**：脱敏操作只作用于 `Reports/Shareable/` 下的独立分享副本，绝不回写或覆盖 `Reports/` 里的原始报告。
- **IPv6 自动脱敏门禁**：遵循 `TASK-0003-AUDIT-R7` 安全决策，IPv6 自动脱敏保持**永久锁定关闭**（完整保留 IPv6 文本），避免未经验证的正则破坏或误判地址。分享包含 IPv6 的报告前，请自行确认是否需要手动处理。
- **便携目录越界防护**：对报告写入（含 `Reports/Shareable/` 原子写入）、读取、按句柄删除（Vista+）、按句柄对比及历史查看校验便携根目录边界并拒绝 NTFS Junction / ReparsePoint 越界访问；同时支持通用 `C:\Users\<任意用户名>\` 路径与 PnP 实例唯一后缀脱敏开关。

### 八态诚实状态模型

工具不会把“没权限读取”或“硬件/系统不支持”伪装成“0 错误”或“正常”：

| 状态（中 / 英） | 含义 |
| :--- | :--- |
| `成功` / `Success` | 已完整读取到真实数据 |
| `部分` / `Partial` | 拿到部分字段，仍有受限或缺失项（见 `[15]` 章与错误记录） |
| `权限不足` / `PermissionDenied` | 需要管理员权限，或目录/接口拒绝访问 |
| `不支持` / `Unsupported` | 当前 Windows 版本或架构无此 API（如 XP 缺少部分 Vista+ 接口） |
| `不可用` / `Unavailable` | 系统环境或驱动未提供该数据（如无电池台式机、特定迷你端口限制） |
| `失败` / `Failed` | 接口调用异常，已保留来源与错误码 |
| `未找到` / `NotFound` | 目标对象确实不存在（如确实无蓝屏转储目录/文件） |
| `未执行` / `NotRun` | 本次专项扫描未勾选，或被用户取消 |

---

## 常见问题 (FAQ)

<details>
<summary><b>1. 需要联网吗？需要预先安装 .NET 运行库吗？</b></summary>

不需要。两个版本均为**离线便携单文件**：旗舰版已自包含 `.NET 10` 运行时，XP 兼容版更是零外部运行库依赖（仅依赖 Windows 自带的 `msvcrt.dll` 等基础系统 DLL）。工具绝不上传任何设备或诊断数据。
</details>

<details>
<summary><b>2. 一定要用管理员权限运行吗？</b></summary>

不是必须的。普通用户即可正常扫描 CPU、GPU、内存（SMBIOS 可读时）、显示器、音频、网络与端口、运行库、部分事件日志等。需要读取**部分磁盘 SMART、卷 Dirty Bit、蓝屏 `Minidump` 目录或更多进程路径**时，建议右键「以管理员身份运行」。
</details>

<details>
<summary><b>3. 打开时 Windows Defender / SmartScreen 弹“已保护你的电脑”怎么办？</b></summary>

个人开源构建暂未购买商业 EV 代码签名证书，新下载的 EXE 可能触发未知发布者提示。建议从本仓库 Release 页下载，并用 PowerShell 的 `Get-FileHash` 核对同页 `SHA256SUMS.txt` 中的 SHA-256；确认一致后再点「更多信息 → 仍要运行」。
</details>

<details>
<summary><b>4. 为什么刚打开软件时，主界面没有硬件数据？</b></summary>

为了避免启动卡顿及未经确认读取系统信息，程序默认**不自动后台扫描**。请点击顶部工具栏「全面扫描」或「专项扫描」开始采集；如果便携目录下已有历史报告，可前往「历史记录与对比」查看或双击打开。
</details>

<details>
<summary><b>5. 为什么某些硬盘、温度、待重启或蓝屏信息显示「未获取到」或「权限不足」？</b></summary>

常见原因包括：① 当前是标准用户权限（提权后重扫即可改善）；② 使用了特定厂商 RAID/VMD 迷你端口驱动（如 Intel `iaStorVD.sys`）或不支持透传的 USB 硬盘盒；③ 系统为老版本（如 XP 缺乏部分 Vista+ API）。工具会通过八态模型如实标注原因，不会编造数值。
</details>

<details>
<summary><b>6. 为什么设置里的「自动脱敏 IPv6」是灰色的、不能勾选？</b></summary>

这是刻意保留的安全门禁（`TASK-0003-AUDIT-R7`）：在 IPv6 自动脱敏规则通过完整独立审计前，强制锁定关闭，以免悄悄漏脱敏或误改正常文本。如果对外分享网络报告，请手动检查其中 IPv6 字段。
</details>

<details>
<summary><b>7. 老电脑（Windows XP / 7）应该用哪个版本？有哪些已知限制？</b></summary>

请从 [v1.3.2 Release](https://github.com/r3v01nter/WinDevice-Inspector/releases/tag/v1.3.2) 下载 `WinDeviceInspector-XP.exe`（`v1.2.0-legacy-rc8`，原生 Win32 C11，`PE32 i386` `5.01`）。当前**诚实披露**：该版本已通过 PE32 静态导入审计（`268` 符号、零 Vista+ 静态依赖）、`74/74` 自动化单元测试（管理员会话实跑通过真实 NTFS Junction + 文件 Symbolic Link 拦截）、6TB USB SAS 硬盘盒 `SAT-16 + LOG_SENSE` 实测（`Temp / POH / Cycles` 读出，`Health=N/A` / `部分成功`）及 Win11 Build 26300 实机验证，但**物理/虚拟机 Windows XP SP3 与 Win7 实机尚未验证（`NOT VERIFIED`）**；且工具链运行库要求 SSE2，不支持 Pentium III 等无 SSE2 老 CPU。详见 [legacy/WinDeviceInspector-XP/README.md](legacy/WinDeviceInspector-XP/README.md)。
</details>

<details>
<summary><b>8. 报告和设置保存在哪里？怎么彻底卸载？</b></summary>

默认保存在程序所在目录（或你在设置中自定义的便携根目录）下的 `Reports\` 与配置文件（兼容版为 `wdi_legacy_settings.ini`）。程序不写入系统安装目录或注册表自启项，**直接删除程序文件夹即可彻底移除**。
</details>

---

## 从源码构建

### 经典兼容版（Win32 C11, `XP SP3 – Win11`）

```cmd
cd legacy\WinDeviceInspector-XP
build.bat
build\wdi_legacy_tests.exe
```

需要 `w64devkit`（`i686-w64-mingw32` GCC + `windres` + `objdump`）与 Python 3（运行 `tools\check_xp_imports.py` 审计 PE32 XP 静态导入）。详见 [legacy/WinDeviceInspector-XP/README.md](legacy/WinDeviceInspector-XP/README.md)。

### 现代旗舰版（`.NET 10` / WPF）

现代旗舰版源码位于主分支 `main`（`src/` 与 `tests/`），使用 `.NET 10 SDK` 在 Windows 上执行 `dotnet test` / `dotnet publish`。

---

## 项目文档与协作入口

- **English Overview**：[README.en.md](README.en.md)
- **更新日志与安全说明**：[CHANGELOG.md](CHANGELOG.md) · [SECURITY.md](SECURITY.md)
- **兼容版使用与开发文档**：[legacy/WinDeviceInspector-XP/README.md](legacy/WinDeviceInspector-XP/README.md)
- **中文任务中心**：[docs/任务中心/README.md](docs/任务中心/README.md)
- **产品需求总纲**：[docs/完整设备诊断与报告导出需求.md](docs/完整设备诊断与报告导出需求.md) · [English Summary](docs/PRODUCT_REQUIREMENTS.md)
- **技术架构与文档索引**：[docs/TECHNICAL_ARCHITECTURE.md](docs/TECHNICAL_ARCHITECTURE.md) · [docs/README.md](docs/README.md)
- **交付中心与协作规范**：[DELIVERY/README.md](DELIVERY/README.md) · [AI_AGENT_GUIDE.md](AI_AGENT_GUIDE.md) · [CONTRIBUTING.md](CONTRIBUTING.md)

## License

本项目采用 [MIT License](LICENSE) 开源许可。
