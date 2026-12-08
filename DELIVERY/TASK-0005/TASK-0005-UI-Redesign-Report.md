# TASK-0005 纯正经典 Windows 实用工具 WPF UI 重构报告（AIDA64 / WinRAR / 设备管理器风格）

## 1. 视觉系统、原生图标集成与去 AI 化工艺打磨
参考 AIDA64 Extreme + WinRAR + Windows 设备管理器设计高信息密度、纯手工桌面实用工具界面（`src/WinDeviceInspector.App/Helpers/NativeSystemIconProvider.cs`、`Themes/ModernTheme.xaml`、`Localization/UiLocalizer.cs`、`ViewModels/MainViewModel.cs`、`Views/MainWindow.xaml` 与 `MainWindow.xaml.cs`）：
- **本机 Windows 原版系统图标（100% 只读提取 System32 DLL，零手画 SVG 与外置图片）**：
  - `setupapi.dll:SetupDiLoadClassIcon` + `Imaging.CreateBitmapSourceFromHIcon`：按 `PnpDeviceRecord.ClassGuid` 在“PnP 设备管理器”每一行左侧渲染原版 `16×16` 彩色硬件图标。
  - `shell32.dll:SHGetStockIconInfo` 与 `ExtractIconEx`（`imageres.dll` / `shell32.dll` / `ddores.dll`）：加载菜单栏、平铺工具栏、左侧树状分组与 11 项子节点、概述摘要表及状态栏权限（UAC 盾牌 / 普通用户）原版彩色图标，全部冻结缓存并及时 `DestroyIcon` 释放句柄。
- **去除 Web/AI 模仿感，还原真实 Win32 桌面细节**：
  - 彻底移除桌面按钮上的 `Cursor="Hand"`，恢复标准 Windows `Arrow` 光标。
  - 全界面采用 `CornerRadius="0"` 直角控件，取消顶部 Web 风格圆角胶囊选项卡与蓝色描边软胶囊按钮；工具栏采用经典 `#F0F0F0` 扁平悬浮边框，普通操作按钮采用经典 `#E1E1E1` / `#ADADAD` 实体按键。
  - 左侧 `230px` 白色沉底 `TreeView`（`3` 个默认展开分组、`11` 个直达功能节点，经典 `#CCE8FF` 整行选中高亮 + `4px` `GridSplitter`）+ 右侧 `#FFFFFF` 沉底（`#828790` 边框）高密度内容区，`DataGrid` 统一 `22px` 紧凑行高、`23px` `#F4F4F4` 扁平表头与按需横向/纵向滚动条。
  - 右上角语言切换按钮保留纯文本 `⇄ EN` / `⇄ 中文`（无地球图标），实现即时双语切换。

## 2. 四层布局与 11 个树状直达视图
| 区域 / 树节点 | 核心布局与内容 |
| :--- | :--- |
| **顶部菜单栏 + 扁平工具栏 + 底部状态栏** | Menu（文件 / 扫描 / 工具 / 帮助->关于）+ 单行扁平 ToolBar（全面扫描 / 专项扫描 / 取消 \| 导出分享副本 / 打开报告目录 \| 刷新历史 + 右侧纯文本 `⇄ EN`/`⇄ 中文`）+ `24px` 经典 StatusBar（权限状态 \| 进度条 \| 百分比 \| 状态与双击路径 \| 便携根目录）。 |
| **计算机 -> 系统概述 (`0`)** | 顶部八态内联统计条 + AIDA64 风格两列摘要表（`16×16` 硬件图标 \| 项目 \| 内容），物理显卡优先展示。 |
| **计算机 -> 内存模块 (`1`)** | SMBIOS DIMM 插槽明细表（Slot / Bank / Manufacturer / Part Number / Capacity / Speed MHz / Type）。 |
| **计算机 -> 运行库与工具链 (`2`)** | 顶部即时搜索栏 + 运行库/环境明细表（Category / Name / Version / Arch / Install or Update Date / Date Source / Install Location / Data Source）。 |
| **诊断与设备 -> 诊断扫描中心 (`3`)** | 左 `260px` 无冗余前缀 15 章模块复选框（全选/清空）+ `GridSplitter` + 右 `DataGrid`（章节 / 模块名称 / 状态 / 耗时 / 错误数 / 数据来源）+ 底部选中详情条与弹窗检查器。 |
| **诊断与设备 -> PnP 设备管理器 (`4`)** | 顶部搜索框 + 状态筛选下拉 + 设备计数 + 支持横向滚动的 PnP `DataGrid`（含 `16×16` 类图标）+ `GridSplitter` + 底部 AIDA64 属性面板。 |
| **诊断与设备 -> 存储与 SMART (`5`)** | 物理磁盘、总线、介质、容量、健康度、温度、磨损率、通电小时与分区表风格明细表。 |
| **诊断与设备 -> 网络与连接 (`6`)** | 网卡状态、接口类型、MAC、IPv4、网关与 DNS 明细表。 |
| **诊断与设备 -> 系统错误事件 (`7`)** | 主题、UTC 时间、级别、事件源、Event ID 与消息摘要表。 |
| **报告与维护 -> 报告中心 / 历史记录与对比 / 选项设置 (`8`~`10`)** | 原始报告与独立脱敏分享副本输出、历史 TXT 搜索/双击打开/差异对比/删除、外观语言与 6 项脱敏策略（IPv6 门禁锁定）及启动提权开关。 |

## 3. Win11 实机构建、单元测试与 UIAutomation 验证结果
- 离线 `Release` 构建 `0` 警告 `0` 错误；全量 xUnit **77 / 77 通过**（`Core: 20` + `Collectors: 26` + `ReportingAndPersistence: 31`，`0 Failed / 0 Skipped`）。
- 发布单文件自包含产物 `WinDeviceInspector.exe`（`65,384,859` bytes，SHA-256 `010998060C02ADCCB8AF919217FB97FC2C31ED8FAC9B0E565949A22FE5D1E61B`）。
- Windows 11 实机 UIAutomation 全量校验通过：`TREE_ITEMS=14`（3 组 + 11 节点）、`OVERVIEW_HEADERS=[项目, 描述 / 检测值]`（`BindingProxy` 修复全表列标题）、`TARGETED_PREP_NO_MODAL=True`（未处于诊断中心时点击「专项扫描」先引导勾选而不误弹窗）、`DIAG_CHECKBOXES=13 (BadPrefix=0)`、`DIAG_ROWS=13`（`BadE0xInTable=0`）、`DEV_SCROLL Horz=True`、`DEV_INSPECTOR_INSTANCES=2`、`DEV_FILTER`（`214 -> 31 USB -> 214`）、`RUNTIMES_COUNT=70`、`CH08_FALSE_ERR=False`、`OVERVIEW_GPU='AMD Radeon RX 6750 XT（另有 2 个虚拟显示适配器）'`、纯 ASCII 报告文件名 `DESKTOP-H8FIMHM FullScan YYYY.MM.DD-HH.mm.ss.txt` 与脱敏副本导出（原文件 SHA-256 不变）、`EN` 树状节点实时切换及正常退出（`ExitCode=0`）。
