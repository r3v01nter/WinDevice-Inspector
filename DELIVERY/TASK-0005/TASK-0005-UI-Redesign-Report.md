# TASK-0005 现代化 WPF UI 重构报告

## 1. 视觉系统与设计原则
参考 Google Gemini 桌面客户端的现代视觉语言，构建了一套面向设备诊断场景的原创 WPF 视觉规范（`src/WinDeviceInspector.App/Themes/ModernTheme.xaml`），未使用任何 Google 商标、Logo 或受版权保护素材：
- **默认柔和浅色主题**：柔和中性画布 `#F8FAFD`、左侧导航栏 `#F0F4F9`、纯白圆角卡片 `#FFFFFF`（`CornerRadius="16"`、`#E1E6EE` 细分隔线）、现代主色 `#1A73E8` 与柔和胶囊选中态 `#D3E3FD`。
- **支持运行时切换柔和暗色主题（`SoftDark`）**：通过动态替换 `Application.Current.Resources` 中的 `SolidColorBrush` 实现即时无闪烁切换并持久化。
- **单语言整洁界面与即时中英切换**：窗口最小尺寸 `980 × 660`、默认 `1160 × 740`，移除全部按钮、导航、表格列头与卡片中的“中文 | English”并排冗长拼接，在顶部右侧设置小巧 `⇄ EN` / `⇄ 中文` 按钮（结合 `UiLocalizer`、`BindingProxy` 与设置页下拉框）实现纯中文与纯英文即时整界面无闪烁切换。

## 2. 七大功能页面映射
| 导航页面 | 核心交互与真实数据绑定 |
| :--- | :--- |
| **1. 设备总览 (Overview)** | 首次启动展示诚实空状态（零虚构硬件数据）；扫描后展示 4 项八态统计卡片 + 主机/OS/CPU/GPU/内存/主板/存储/芯片组/蓝牙/电源安全摘要卡片。 |
| **2. 诊断中心 (Diagnostics)** | 全面扫描、专项扫描、取消、全选、清空、导出分享副本、实时 `ProgressBar (Mode=OneWay)` 进度条、模块勾选区与八态结果明细表。 |
| **3. 设备清单 (Devices)** | 展示真实 PnP 设备并自动关联 Ch07 驱动版本/提供商；支持关键字实时搜索与 `All / ProblemOnly / PresentOnly / DisabledOnly` 筛选。 |
| **4. 报告中心 (Reports)** | 独立展示原始报告（含 SHA-256 前缀、字节数、打开与打开目录）与独立脱敏分享副本卡片，清晰呈现 IPv6 门禁声明。 |
| **5. 历史记录 (History)** | 实时过滤、刷新/重建索引、打开 TXT、二次确认删除及索引损坏隔离重建提示。 |
| **6. 设置中心 (Settings)** | 界面语言、主题切换、报告语言、6 项脱敏策略独立开关、灰显锁定关闭的 IPv6 门禁项、保存便携配置按钮及路径只读展示。 |
| **7. 关于软件 (About)** | 展示 v1.0.0 版本信息、只读/离线/八态/隐私核心承诺及 IPv6 安全门禁状态。 |

## 3. UI 关键质量防线
- `ProgressBar.Value` 显式绑定 `Mode=OneWay`，彻底规避只读属性双向绑定运行时异常。
- 扫描过程通过 `Task.Run` / `IProgress<ScanProgressUpdate>` 与 UI 线程隔离，界面全程响应取消与页面切换。
- 本机 DPI 缩放与窗口实测状态：`PASS` — 在 `HOST-a7548c74`（Windows 11 `26300.9974`）实机运行 `WinDeviceInspector.exe`，验证默认纯中文启动无 `|` 并排拼接（`NoPipe=True`）、点击 `⇄ EN` 后窗口标题 / 7 页导航 / `DataGrid` 列头与扫描后卡片立即切换为纯英文（`7/7` 页面 `CLIP=0`）、保存 `UiLanguage="EnUs"` 重启自动以英文启动并可再切回中文，正常退出（`ExitCode=0`）。
