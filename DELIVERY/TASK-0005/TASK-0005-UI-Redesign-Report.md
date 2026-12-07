# TASK-0005 纯正经典 Windows 实用工具 WPF UI 重构报告

## 1. 视觉系统、原生图标集成与人因操作优化
参考 WinRAR / Windows 设备管理器 / AIDA64 设计纯正经典桌面实用工具界面（`src/WinDeviceInspector.App/Helpers/NativeSystemIconProvider.cs`、`Themes/ModernTheme.xaml`、`Localization/UiLocalizer.cs`、`ViewModels/MainViewModel.cs`、`Views/MainWindow.xaml` 与 `MainWindow.xaml.cs`）：
- **本机 Windows 原版系统图标（100% 只读提取 System32 DLL，零手画 SVG 与外置图片）**：
  - `setupapi.dll:SetupDiLoadClassIcon` + `Imaging.CreateBitmapSourceFromHIcon`：按 `PnpDeviceRecord.ClassGuid`（支持分类兜底与系统默认兜底）在“设备清单”每一行设备名称左侧渲染与设备管理器一致的 `16×16` 原版彩色硬件图标。
  - `shell32.dll:SHGetStockIconInfo` 与 `ExtractIconEx`（`imageres.dll` / `shell32.dll` / `ddores.dll`）：加载菜单栏、工具栏、6 选项卡、页内按钮、窗口标题栏与状态栏权限状态（UAC 盾牌 / 普通用户）原版彩色图标，全部冻结缓存并及时 `DestroyIcon` 释放 GDI 句柄，异常静默回退为空。
- **经典配色与紧凑按钮尺度**：
  - 底色 `#F0F0F0`、数据区/表格/输入 `#FFFFFF`、`1px` 细灰边框 `#C8C8C8` / `#ABADB3`、高亮 `#0078D7` / `#CCE8FF` / `#E5F1FB`（并同步适配 `SoftDark`），主按钮采用柔和强调底色配 `#0078D7` 边框以确保彩色原版图标清晰可辨；默认 `1120 × 700`（最小 `980 × 640`），零阴影与零欢迎大卡片。
  - 工具栏 `28px`、页内操作按钮 `26px`、辅助按钮 `24px`，图标 `16×16` 与文字间距 `5px` 居中对齐。
- **信息噪音清理与 AIDA64 风格操作优化**：
  - 彻底移除诊断模块范围复选框中的 `[ChXX]` 括号以及模块名称列中的 `E01`~`E06` 内部编号前缀（仅保留于后端与 TXT 报告），复选框支持超长省略号与悬停显示所属章节及全称。
  - “诊断中心”与“设备清单”底部新增紧凑选中详情查看区（AIDA64 属性面板样式），展示模块执行摘要/完整报错、PnP 设备实例路径、硬件 ID、INF/驱动日期与类/服务状态，支持单行/整行复制、双击详情弹窗、`Esc` 一键清空搜索与占位提示；“历史记录”支持双击直接打开 TXT 及文件管理器定位。

## 2. 四层布局与表格列宽规范
| 区域 / 选项卡 | 核心布局与精细列宽（均含 `CanUserResizeColumns="True"`、`Mode=OneWay`、`RowHeight=24` 与横向/纵向按需滚动条） |
| :--- | :--- |
| **顶部两层 + 底部 StatusBar** | Menu（文件 / 扫描 / 工具 / 帮助->关于）+ 单行 `28px` ToolBar（含右上角 `⇄ EN` / `⇄ 中文` 单语即时切换）+ `26px` StatusBar（权限图标与文字 \| `140×14` 进度条 \| 百分比 \| 状态 \| 双击打开路径）。 |
| **1. 设备总览** | 顶部单行八态统计条 + 未扫描一行灰字提示；下方 `GroupBox` 10 行两列规整硬件与子系统摘要（`130px` 标签列 + 可选中自适应值列）。 |
| **2. 诊断中心** | 左 `275px` `GroupBox`（`24px` 全选/清空 + 无前缀 15 章勾选框 + 实时已选计数）；右 `DataGrid`（`章节 54 | 模块名称 2*(Min190) | 状态 135(语义高亮) | 耗时 72 右对齐 | 错误数 58 右对齐 | 数据来源 1.3*(Min140)`）+ 底部选中模块详情条。 |
| **3. 设备清单** | 顶部搜索框（`280×26` + 占位提示 + 清除钮）+ 筛选下拉（`135×26`）+ 设备状态计数；主表 `DataGrid`（`设备名称[16×16 系统图标] 2.2*(Min360) | 类别 100 | 状态 95 | 制造商 160 | 驱动信息 1.5*(Min320) | 错误码 64 | 来源 110`，默认 `1120×700` 下横向滚动条即可激活并平滑滚动）+ 底部选中设备 AIDA64 属性面板。 |
| **4. 报告中心** | 上下紧凑 `GroupBox` 展示原始报告与独立脱敏分享副本摘要、路径、IPv6 警告条及统一 `26px` 原版图标按钮。 |
| **5. 历史记录** | 顶部搜索框（带占位符与清除）+ `26px` 刷新/打开/删除钮（未选中时精准禁用打开/删除）；`DataGrid`（`文件名 2.5*(Min240) | 模式 86 | 权限 105 | 分享副本 72 | 字节数 92 右对齐 | 时间 155`）支持双击直开 TXT 与右键菜单。 |
| **6. 设置** | 紧凑 `GroupBox`：界面语言/主题/报告语言、2 列 6 项脱敏开关 + 灰显锁定 IPv6 门禁项 + 保存按钮 + 只读路径网格。 |

## 3. Win11 实机构建与系统图标验证结果
- 离线 `Release` 构建 `0` 警告 `0` 错误；全量 xUnit **75 / 75 通过**（`0 Failed / 0 Skipped`）。
- 原生系统图标全量校验：`NativeSystemIconProvider` 全部 `24/24` 静态系统/菜单/选项卡/按钮/权限图标及实测设备类 GUID 均返回非空冻结 `16×16`（窗体标题栏 `32×32`）`BitmapSource`。
- 在 `HOST-a7548c74`（Windows 11 `26300.9974`、`StandardUser`）运行 `WinDeviceInspector.exe`（`65,358,480` bytes，SHA-256 `8f45ef7a71492e17562d6586eaaa0df1eea2166afa8fe1009639b2a3f452c0a3`，内嵌 `imageres.dll` 8 规格应用图标）：`TABS=6`（`TabClip=0`）、`DIAG_CHECKBOXES=13 (BadPrefix=0)`、`DIAG_ROWS=13 (BadE0x=0)`、`OVERVIEW_GPU=AMD Radeon RX 6750 XT（另有 2 个虚拟显示适配器）`、`DEV_SCROLL Horz=True (View=87.3%, ScrollTo=50.0%) Vert=True`、`DEV_FILTER (214 -> 31 USB -> 214)`、底部设备属性面板联动、线条地球 `⇄ EN`/`⇄ 中文` 切换、全面扫描生成 `DESKTOP-H8FIMHM 全面扫描 YYYY-MM-DD-HH-mm-ss.txt`（`167,481` B）、脱敏导出 `168,017` B（原报告 SHA-256 不变）及正常退出（`ExitCode=0`）全部实测通过。
