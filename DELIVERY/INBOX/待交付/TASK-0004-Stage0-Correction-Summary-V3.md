# TASK-0004 阶段 0 V3 审计修正总览（`TASK-0004-Stage0-Correction-Summary-V3.md`）

- **版本**：V3（新增总览文档；V1、V2 全部原件保留不覆盖）
- **生成日期**：`2026-12-06`
- **依据分支与基线 HEAD**：`delivery/TASK-0003-StageE-Expanded` @ `521249b6670f3d3732ef5d2d831f4f3453ed753a`（父提交 `878181543d3b9b2c8021da1e0fa2a12190fccdcf`；`main` @ `215e85896ccac224d264d2bc555221dec0a2a104` 未触碰）
- **授权与合规声明**：本轮仅执行只读核验与 7 份 V3 文档产出。**零源码修改、零测试修改、零构建、零测试执行、零真机探针、未触碰 `main`、未更新任务中心指针；编码授权仍为未授予。**

## 一、ChatGPT V2 独立审计缺陷逐条修正位置对照

| V2 审计发现的缺陷 | V3 修正落点文件与章节 | 修正结果摘要 |
| :--- | :--- | :--- |
| 1. 误判 UAC 启动自提权与拒绝降级未实现 | `Repository-Inventory-V3.md`（第二节）、`Requirements-Traceability-V3.md`（Ch01 & 横向表）、`Architecture-Impact-V3.md`（第一节）、`Workload-Plan-V3.md`（WP-A-UI）、`Authorization-Checklist-V3.md`（表 2） | 全 7 份文档统一纠正：`ElevationBootstrapper` / `App.xaml.cs` / `app.manifest` (`asInvoker`) / `MainWindow` / `MainViewModel.ElevationBanner` 已有基础闭环；实测核验 `ElevationAttemptResult` 尚未传入 `ScanEngine` / `DiagnosticScanSnapshot` / TXT 报告；单测 `NONE`，真机 `UNVERIFIED` |
| 2. 现有 7 态枚举与需求 8 态非同名同义，缺少迁移映射 | `Architecture-Impact-V3.md`（第二节）、`Stage1-Contract-Design-Proposal.md`（第三节） | 补齐精确映射表：`PartialSuccess->Partial`、`AccessDenied->PermissionDenied`、`NotExecuted->NotRun/Skipped`、新增 `Unavailable`，并明确设备态分离 |
| 3. 对象编号未服从需求总纲第 5.4 节正式前缀 | `Architecture-Impact-V3.md`（第三节）、`Stage1-Contract-Design-Proposal.md`（第六节） | 统一对齐 13 个正式主前缀（`SYS/CPU/GPU/MB/RAM/DEV/DRV/DISK/NET/WIN/PWR/SEC/EVT`），PnP/USB 归 `DEV`、网卡/连接/VPN 归 `NET`、分区/卷归 `DISK` 子编号，声明非跨次永久身份 |
| 4. 15 章追踪停留在字段组，且测试方法名有省略号、Ch01 总览不全、漏核 `PnpDeviceRecord` 已有属性 | `Requirements-Traceability-V3.md`（第一、二节） | 完整补齐 Ch01 总览（摘要 vs 后续展开）、全部精确 DTO 属性名、采集器类/方法名、完整无省略测试方法名、四维状态与缺失项 `NONE` |
| 5. `WP-A` 未拆分 `Core`/`UI`、缺时间区间/置信度、缺“六倍”参照基线与 5 小时周期排程 | `Workload-Plan-V3.md`（第一至四节） | 拆分为 `WP-A-Core` 与 `WP-A-UI`；补齐 9 个 WP 时间区间与置信度、1.0x 参照基线、三档批次与 5 小时周期排程 |
| 6. 缺少阶段 1 公共契约非绑定预案 | `Stage1-Contract-Design-Proposal.md`（全文） | 输出独立 12 要素草案，醒目标注 `DRAFT / NOT FROZEN / NOT AUTHORIZED FOR IMPLEMENTATION` |

## 二、仍未解决事项（诚实保留）

1. **沙盒直连 GitHub 策略限制**：Gemini 沙盒无法直读 `docs/完整设备诊断与报告导出需求.md` 原文子条款号、`docs/任务中心/*`、`docs/TECHNICAL_ARCHITECTURE.md` 与 `AI_AGENT_GUIDE.md`（已标 `[当前无法验证]`，待进入阶段 1 前由本地读取核对细粒度子条款）。
2. **当前 HEAD 构建/测试/真机状态**：均保持 `UNVERIFIED`（本轮严格禁止执行）。
3. **负责人待决项**：Q1（开发分支）、Q2（历史索引介质）、Q3（批次容量与阶段授权）保持待决。
4. **TASK-0003-AUDIT-R7 独立门禁**：V11 仍未通过独立审查，主产品分享副本 IPv6 自动脱敏保持关闭/标注 `NOT VERIFIED`。
