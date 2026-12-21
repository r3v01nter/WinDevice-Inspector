# 全软件 UI 审计矩阵（TASK-0007）

| 导航页 | 核心升级与状态检查 | 代码/样式/绑定状态 | 桌面视觉截图 |
|---|---|---|---|
| 系统概述（Overview） | 双击任意行跳转至对应详情页（`SelectedOverviewRow` + `OnOverviewRowDoubleClick`） | 已实现并通过编译 | UNVERIFIED（待桌面截图） |
| 诊断扫描中心 / 内存 / 运行库 / 存储 / 网络 / 显示器 / 系统错误 / PnP / 报告 / 历史 / 设置 | `DataGridStatusCellStyle` 统一八态语义着色（Success/Partial/Failed/Unknown） | 已实现并通过编译 | UNVERIFIED（待桌面截图） |
| 启动与系统健康 | `SystemHealthRows` 接入真实 `CollectionItemStatus` 与错误码 | 已实现并通过编译 | UNVERIFIED（待桌面截图） |
| 音频与外设（Audio & Peripherals） | 经典 Windows 设备管理器风格原生系统图标（16x16 / 18x18 / 24x24）、默认播放/录音摘要、分类图标映射 | 已实现并通过 12 组单元测试 | UNVERIFIED（待桌面截图） |
