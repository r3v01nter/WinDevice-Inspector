# TASK-0004 六倍工作量批次规划与风险评估 V2（`TASK-0004-Workload-Plan-V2.md`）

- **版本**：V2（保留 V1 原文件 `TASK-0004-Workload-Plan.md` 不覆盖）
- **生成日期**：`2026-12-05`
- **依据基线**：`delivery/TASK-0003-StageE-Expanded` @ `43fa67ffa433b473c8062bd976e5135dd98ee0b5`
- **度量原则纠正（核心）**：**六倍（原任务量 × 6，增加 500%）是批次组织与交付完整度目标，绝不以文件数、测试数、代码行数、Token 数或额度消耗作为验收标准**。下表所有范围估算均标注依据与上下界，验收只看需求覆盖、真实构建、测试通过与真机可复核证据。

## 一、WP-A 至 WP-H 依赖图与文件所有权边界

```text
[阶段 1：公共契约冻结 (WinDeviceInspector.Core 独占窗口)]
        │
        ├──▶ 轨道 1：WP-B (Collectors/{SystemInfo,Gpu,Display,Audio}/) + WP-C (Collectors/{Pnp,Usb,Drivers}/)
        ├──▶ 轨道 2：WP-D (Collectors/Storage/ + Collectors.Tests/Storage*)
        ├──▶ 轨道 3：WP-E1 (Collectors/Network/ + Collectors.Tests/Network*)
        ├──▶ 轨道 4：WP-E2 (Collectors/{WindowsSystem,Power,Security}/ + Collectors.Tests/SysPowerSec*)
        ├──▶ 轨道 5：WP-F (Collectors/Events/ + Collectors.Tests/Events*)
        └──▶ 轨道 6：WP-G (Reporting.Txt/ + Persistence/ + ReportingAndPersistence.Tests/*)
                    │
                    ▼
[串行集成] WP-A (Engine/ScanEngine.cs 并发注册 + App/ WPF 联调与 UAC 降级)
                    │
                    ▼
[串行真机] WP-H (Antigravity 独立 Win11 x64 验证机：Release 构建 + 全量测试 + 16 类真机矩阵)
```

- **防冲突文件所有权规则**：契约冻结前由阶段 1 统一修改 `Core/`；并行开发期间，各轨道仅允许写各自子目录与独立测试文件，严禁多轨道并发修改 `Core/` 或 `ScanEngine.cs`。若需改契约，先停下提交兼容性提案。

## 二、三种容量方案对比（保守 / 推荐六倍 / 激进）

| 维度 | 方案 1：保守方案（最小风险） | 方案 2：推荐六倍方案（高吞吐平衡，推荐） | 方案 3：激进方案（单周期极限推进） |
| :--- | :--- | :--- | :--- |
| **批次划分** | **4 批次**：<br>B1: 契约 + WP-A(核) + WP-B + WP-C + WP-D<br>B2: WP-E1(网络/VPN) + WP-E2(系统/电源/安全) + WP-F(事件)<br>B3: WP-G(15 章双语/历史/隐私隔离) + WP-A(UI 联调)<br>B4: WP-H 真机 16 类验证与修复 | **3 批次**：<br>B1: 契约 + WP-A(核) + WP-B + WP-C + WP-D + WP-F（地基+硬件+PnP/驱动+存储+事件全量）<br>B2: WP-E1 + WP-E2 + WP-G(15 章双语/历史/隐私隔离) + WP-A(UI 联调) + 全量集成单测<br>B3: WP-H 真机 16 类验证、集中缺陷修复回归与基础版发布 | **2 批次**：<br>B1: 契约 + WP-A(核) + WP-B + WP-C + WP-D + WP-E1 + WP-E2 + WP-F + WP-G 全量代码与单测<br>B2: 全部编译纠错 + UI 联调 + WP-H 全量真机验证与回归 |
| **预计改动边界（区间估算，非硬指标）** | 每批约 15–25 个源码/测试文件；依赖关系最简单 | 每批约 25–45 个源码/测试文件（B1 聚焦硬件/存储/事件，B2 聚焦网络/安全/报告/UI） | B1 跨 60–80+ 文件一次生成，跨项目接口联动点极多 |
| **可并行工作包** | B1 并行 B/C/D；B2 并行 E1/E2/F | B1 并行 B+C / D / F；B2 并行 E1 / E2 / G | 理论上 B~G 全并行，但沙盒无 `.NET 10` 编译器无法中途校验 |
| **测试策略** | 每批交付同步配套单元与异常路径测试，每批由 Antigravity 跑 `dotnet build/test` 绿灯后再进下批 | B1/B2 均附带完整模块单测与合成异常测试，每批结束由 Antigravity 一次性构建+全量单测绿灯 | B1 **仅能达到“代码完成”态**，无法保证首次零警告编译；大量类型/签名对齐风险滞后至 B2 |
| **真机验证依赖** | 每批依赖独立验证机做 1 次编译+单测；B4 集中做 16 类真机矩阵 | B1/B2 各 1 次独立验证机编译+单测；B3 集中做 16 类真机矩阵 | 极度依赖 B2 多轮反复真机编译修复，返工风险高 |
| **失败回退点** | 任一工作包编译/测试失败可按目录独立回退，不影响已完成批次 | B1 失败可按 `Storage/` 或 `Events/` 独立回退；B2 失败可按 `Network/`、`Security/` 或 `Reporting.Txt/` 独立回退 | 单批耦合过大，一旦底层 DTO 签名前后微调，易触发全解决方案级联编译报错 |
| **未完成风险** | 交接往返次数较多（多 1 轮打包与等待） | B2 跨网络/安全/15 章报告面较广，需在 B1 结束时严格锁死 `Core` DTO 不再变动 | 极易出现“代码写完但构建/测试/真机大量返工”，实际总耗时反而高于方案 2 |

## 三、动态扩缩容规则（第 7.3 节落实）

- **扩容触发**：上一批在独立验证机上一次 `dotnet build` 0 Warn/Err、自动化测试 100% 通过且无契约返工 → 下一批按推荐六倍方案满载并行推进。
- **缩容触发**：出现跨模块争用 `Core` 接口、编译失败、回归失败或真机权限/IOCTL 行为与预期不符 → 立即停止新增模块，将下一批容量优先投入契约修复与真机回归。
- **独立验证机必做边界（用户日常机无需装 SDK）**：所有 `dotnet build`、`dotnet test`、`dotnet publish`、真机 Win32/COM/IOCTL/EventLog 实测、管理员/标准用户/拒绝 UAC/离线/U 盘便携 16 类真机矩阵，均由 Antigravity 在具备 `.NET 10 SDK` 的独立 Win11 x64 验证机上执行并回传 7 项结构化证据。

## 四、主要风险与回滚策略

1. **NVMe/USB 桥接 SMART 不透传与 BitLocker 权限受限**：采集器强制区分 `PermissionDenied`、`Unsupported`、`Unavailable`，绝不伪造健康度或标为正常。
2. **VPN 客户端生态差异**：严格限定只采 Windows 原生 RAS / 网络接口 / 路由与定向近期失败事件，不适配私有第三方 VPN 客户端内部数据库。
3. **TASK-0003 IPv6 脱敏门禁未放行**：WP-G 先实现 `IReportRedactionService` 与原始/分享副本隔离，但自动 IPv6 脱敏开关在代码中保持关闭并显式输出 `NOT VERIFIED`，防止越过安全门禁。
4. **回滚策略**：所有开发均在独立新分支（推荐 `delivery/TASK-0004-BaseVersion`）进行，每批一个干净提交；任何批次验证未通过可直接按目录/提交回退，绝不触碰 `main` 或破坏 `delivery/TASK-0003-StageE-Expanded`。
