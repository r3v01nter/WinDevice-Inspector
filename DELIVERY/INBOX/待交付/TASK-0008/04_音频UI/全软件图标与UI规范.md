# 全软件图标一致性与信息展示规范（TASK-0008 补充）

## 1. 全软件经典设备管理器图标一致性审查

全软件所有导航与硬件模块均统一使用 `NativeSystemIconProvider` 从本机 `System32` DLL（`setupapi.dll`、`mmres.dll`、`ddores.dll`、`shell32.dll`、`imageres.dll`）提取的传统 Windows 图标，不使用 Emoji、扁平化彩色插画或无语义占位图形：

| 页面 / 模块 | 图标来源 | 类别与状态分离 |
|---|---|---|
| 系统概述 / 诊断中心 | `TabOverviewIcon` / `TabDiagnosticsIcon` | 是（状态由 `DataGridStatusCellStyle` 文字与前景色表达） |
| 内存 / 主板 / 运行库 | `SystemBoardIcon` / `RuntimeIcon` | 是 |
| 启动与系统健康 / 错误事件 | `TabDiagnosticsIcon` / `EventWarningIcon` | 是（接入 `CollectionItemStatus`） |
| PnP 设备管理器 / 存储 / 网络 / 显示器 | `SetupDiLoadClassIcon`（Disk/Net/Display/System Class GUID） | 是 |
| 音频与外设 | `mmres.dll`（0..5）、`ddores.dll`、`setupapi.dll`（`AudioIconKind`） | **是**：例如 `Disabled` 状态的扬声器仍保留扬声器图标，状态仅通过右上角 `Status` 徽标与详情表达 |
| 报告 / 历史 / 设置 | `TabReportsIcon` / `TabHistoryIcon` / `TabSettingsIcon` | 是 |

## 2. 统一卡片与信息展示规范

- **设备图标**：左侧独立位（18x18 卡片 / 24x24 默认摘要卡），`BitmapScalingMode="HighQuality"`，`Freeze()` 只读缓存。
- **状态标签**：固定右上角 `Grid.Column="1"`，不随 `DefaultBadge` 出现或消失而偏移；无默认标识时不显示空边框或 `"-"`。
- **设备名称**：主体行允许换行（`TextWrapping="Wrap"`），长名称通过 `ToolTip` 查看完整文本。
- **参数与详情**：底部详情区统一左标签/右可选中 `TextBox` 排列，支持完整 ID 与错误原因查看及只读复制。

## 3. 全局设备搜索（后续独立扩展设计）

- 本轮已完成**音频页面本地只读搜索与筛选**（`AudioSearchQuery` + 方向/状态/类别筛选），不引入跨模块全局搜索以免扩大当前变更范围。
- **后续独立扩展方向**：在 `MainViewModel` 增加跨页面只读索引（CPU/GPU/RAM/Disk/Display/Audio/PnP/Net），支持按型号、厂商或 `PnpInstanceId` 搜索并跳转到对应 `SelectedNavIndex` 与选中行。
