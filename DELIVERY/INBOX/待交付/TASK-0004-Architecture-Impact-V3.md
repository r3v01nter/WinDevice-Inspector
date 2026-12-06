# TASK-0004 架构影响评估与现有实现复用 V3（`TASK-0004-Architecture-Impact-V3.md`）

- **版本**：V3（保留 V1、V2 原文件不覆盖）
- **生成日期**：`2026-12-06`
- **依据基线**：`delivery/TASK-0003-StageE-Expanded` @ `521249b6670f3d3732ef5d2d831f4f3453ed753a`
- **核心修正**：(1) 彻底修正 V2 对 UAC 实现的误判，按代码/传递链/测试/真机四层如实定性；(2) 补齐旧 7 态枚举到目标 8 态语义的精确迁移映射表；(3) 统一对象编号前缀完全服从需求总纲第 5.4 节（`SYS/CPU/GPU/MB/RAM/DEV/DRV/DISK/NET/WIN/PWR/SEC/EVT`）；(4) 明确盘点现有 6+3 项目与可复用资产，杜绝重复造轮子。

## 一、现有资产复用与真实状态界定（禁止误列为从零开发）

| 组件 / 资产 | 现有真实能力 | 真实缺口（仅需增量补齐） |
| :--- | :--- | :--- |
| **UAC 启动提权与拒绝降级**（`ElevationBootstrapper.cs`、`App.xaml.cs`、`app.manifest`、`MainWindow.xaml.cs`、`MainViewModel.cs`） | **代码已实现基础闭环**：`asInvoker` 清单 + `runas` 提权 + 捕获 `1223` 返回 `UserDeclinedUac` + 继续普通权限启动 + UI `ElevationBanner` 展示 | (1) 将 `ElevationAttemptResult` 传入 `ScanEngine` → `DiagnosticScanSnapshot` → 15 章 TXT 报告；(2) 补自动化单元测试（当前 `NONE`）；(3) 补 Win11 三场景真机验证（当前 `UNVERIFIED`） |
| **扫描前确认弹窗**（`MainWindow.ConfirmScanAsync`） | **代码已实现**：只读提示与权限显示 | 补扫描范围明细摘要与导出前敏感信息确认弹窗 |
| **6 源码 + 3 测试项目拓扑与 `Persistence` 独立性** | **已批准并稳定存在**：`WinDeviceInspector.sln`，`Persistence` 零引用 `Collectors`/`Engine` | 100% 保留拓扑与引用边界，不新增无关项目 |
| **`ScanEngine` 调度引擎** | **已实现**：全面/专项扫描、进度、取消、单模块超时后台线程诚实隔离、异常隔离 | 增量增加可控并发度（`SemaphoreSlim`）与 `ElevationAttemptResult` 上下文透传 |
| **7 个现有采集器 + 4 个 Win32/COM 客户端 + CIM 客户端** | **已实现核心能力**：Ch01/02/04/05 基础、Ch03 GPU、Ch06 PnP/USB、Ch09 显示/音频、Ch12 电源/电池基础 | 按追踪矩阵 V3 做增量补齐与独立 Ch07 驱动拆分，**绝不推倒重写** |
| **`PortableReportStore`** | **已实现**：便携根目录落盘、冲突重命名、降级写、取消清理 | 待 Q2 拍板后增量扩展只读本地扫描历史与原始/分享副本目录隔离 |

## 二、旧 7 态枚举 → 目标 8 态语义精确映射表（需求总纲第 6 节）

| 现有 `CollectionStatusModels.cs` 枚举值 | 目标 8 态语义（需求第 6 节） | 迁移与使用边界规则 |
| :--- | :--- | :--- |
| `Success` | `Success` | 保留；所有目标字段均成功读取 |
| `PartialSuccess` | `Partial` | 重命名或提供兼容别名映射；部分字段/子查询成功，同时附带明确失败/受限子项 |
| `AccessDenied` | `PermissionDenied` | 映射对齐；Win32 `ERROR_ACCESS_DENIED (5)` / COM `E_ACCESSDENIED` / EventLog `UnauthorizedAccessException` |
| `Unsupported` | `Unsupported` | 保留；当前 OS 版本、硬件架构或接口明确不支持该能力（如台式机无电池周期、USB 桥接不支持 NVMe IOCTL） |
| *(无对应旧值 — 新增)* | **`Unavailable`** | **新增独立语义**：接口支持但当前设备/驱动/固件未暴露该值（如 OEM 留空 SMBIOS、虚拟显示器无 EDID）；严禁与 `Unsupported` 或 `Failed` 混用 |
| `Failed` | `Failed` | 保留；调用发生真实异常、超时或错误码且非权限/不支持所致，必须附带原始错误码与原始消息 |
| `NotFound` | `NotFound` | 保留；目标对象在当前机器确实不存在（如台式机无电池、无独立 GPU、定向事件窗口内 0 条记录） |
| `NotExecuted` | **`NotRun` / `Skipped`** | **拆分两种明确语义**：`Skipped` 仅用于用户在专项扫描中主动取消勾选该模块；`NotRun` 用于前置中止（如用户取消扫描）或当前版本未包含该模块 |

## 三、统一对象编号规范（严格服从需求总纲第 5.4 节）

- **13 个正式主前缀**：`SYS`、`CPU`、`GPU`、`MB`、`RAM`、`DEV`、`DRV`、`DISK`、`NET`、`WIN`、`PWR`、`SEC`、`EVT`。
- **兼容子编号映射规则**（不擅自用 `PNP`/`NIC` 替代正式主前缀）：
  - PnP 与 USB 设备 → 归入 `DEV`（主编号 `DEV-0001`，USB 节点可用 `DEV-USB-0001`，显示器 `DEV-DSP-01`，音频 `DEV-AUD-01`）；
  - 驱动清单 → `DRV-0001`（与 `DEV-xxxx` 双向交叉引用）；
  - 磁盘、分区与卷 → 主对象 `DISK-01`，分区子编号 `DISK-01-P01`，卷子编号 `DISK-01-V01`（绝不破坏 `DISK` 主引用）；
  - 网卡、活动连接与 VPN → 主对象 `NET-01`，活动连接 `NET-CONN-0001`，VPN `NET-VPN-01`；
  - 其余章节 → `SYS-01`、`CPU-01`、`GPU-01`、`MB-01`、`RAM-01`、`WIN-01`、`PWR-01`、`SEC-01`、`EVT-0001`。
- **身份非永久性声明**：对象编号仅作为**单次扫描报告内部**的确定性跨章引用与 Ctrl+F 锚点，**绝不**伪装为跨次扫描的永久硬件身份（永久硬件识别始终保留原始 `InstanceId`/序列号/GUID 证据）。

## 四、架构事项四分类汇总（与 V2 保持收敛一致）

1. **需求强制（不再拍板）**：固定 15 章中英文并列 TXT（第 5.3 节）、13 个正式对象前缀（第 5.4 节）、8 态采集语义（第 6 节）、UAC 默认提权与拒绝降级、只读与全部禁止项。
2. **历史批准（继续有效）**：6+3 项目拓扑、`Persistence` 独立零引用边界、纯 .NET 原生 Win32/COM/CIM 路线、TASK-0003 IPv6 脱敏独立安全门禁（V11 未过审前分享副本 IPv6 自动脱敏保持关闭或标 `NOT VERIFIED`）。
3. **技术团队边界内自决**：`ElevationAttemptResult` 传入快照/报告的 DTO 扩展字段、`ObjectIdRegistry` 子编号分配器、`SemaphoreSlim` 并发调度与 `ISafeLogger` 无 PII 日志抽象。
4. **仍需负责人拍板（保持待决，绝不替负责人定夺）**：**Q1**（从最新完整 HEAD 建新分支 `delivery/TASK-0004-BaseVersion` vs 继续在当前分支开发）、**Q2**（本地历史采用隐藏内部 `index.json` vs 纯扫描 `.txt` 文件头）、**Q3**（批准推荐六倍方案 vs 保守方案及阶段 1/2 授权范围）。
