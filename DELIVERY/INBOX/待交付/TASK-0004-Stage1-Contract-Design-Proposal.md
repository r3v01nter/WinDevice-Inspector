# TASK-0004 阶段 1 公共契约设计预案（`TASK-0004-Stage1-Contract-Design-Proposal.md`）

> **STATUS: DRAFT / NOT FROZEN / NOT AUTHORIZED FOR IMPLEMENTATION**
> 本文档仅为阶段 1 公共契约的**非绑定式设计预案（草案）**，不构成已批准契约，不构成任何编码授权。Q1、Q2、Q3 仍完全由项目负责人决定。

- **版本**：V3（对应阶段 0 V3 补正）
- **生成日期**：`2026-12-06`
- **依据基线**：`delivery/TASK-0003-StageE-Expanded` @ `521249b6670f3d3732ef5d2d831f4f3453ed753a`

## 一、`ScanSession` 与 `ScanScope` 契约草案

- **`ScanSessionContext`**：封装单次扫描的只读会话上下文：`ScanId (Guid)`、`ScanMode (Full | Targeted)`、`SelectedModuleIds (ImmutableHashSet<string>)`、`Privilege (ExecutionPrivilegeLevel)`、`ElevationAttempt (ElevationAttemptResult)`（新增：将 `ElevationStatus.UserDeclinedUac` 等信息正式透传至引擎、快照与 Ch01/Ch15 报告）、`StartedAtLocal`、`StartedAtUtc`、`TimeZoneId`、`UtcOffset`、`PortableRoot`、`PerModuleTimeout (TimeSpan)`、`MaxConcurrency (int)`。
- **`ScanScope`**：支持全面扫描与按模块 ID 集合的专项扫描；空范围在 UI 与引擎双端拦截，拒绝执行空扫描。

## 二、Collector 接口与 `CollectorResult` 契约草案

- **`IDiagnosticCollector`**：
  - 属性：`ModuleId`、`PrimaryChapterNumber (1..15)`、`DisplayNameZh`、`DisplayNameEn`、`RequiredPrivilegeHint`、`DefaultTimeout`。
  - 方法：`Task<ModuleExecutionResult> CollectAsync(ScanSessionContext context, CancellationToken cancellationToken)`。
- **`ModuleExecutionResult`（扩展自现有记录，向后兼容）**：保留 `ModuleId`、`ChapterNumber`、`Status (CollectionItemStatus)`、`DataSource`、`StartedAtUtc`、`EndedAtUtc`、`DurationMs`、`Privilege`、`ElevationStatus`（新增）、`ExecutionState`、`ParsedData`、`RawPayload`、`Errors`、`Notes`、`MatchedCount`，并新增 `EvidenceSources (ImmutableArray<EvidenceSource>)` 与 `FieldStatuses (ImmutableDictionary<string, CollectionItemStatus>)`。

## 三、8 态采集状态枚举与旧 7 态迁移映射草案

- 目标枚举 `CollectionItemStatus`（8 态）：
  `Success`、`Partial`、`PermissionDenied`、`Unsupported`、`Unavailable`、`Failed`、`NotFound`、`NotRun`、`Skipped`（注：`NotRun` 与 `Skipped` 均归入需求第 6 节 `NotRun/Skipped` 语义，分别表达“前置中止/未实现”与“用户专项跳过”）。
- 精确迁移映射：`PartialSuccess -> Partial`、`AccessDenied -> PermissionDenied`、`NotExecuted -> NotRun | Skipped`、新增 `Unavailable`（硬件/驱动未暴露），`Success`/`Unsupported`/`Failed`/`NotFound` 语义不变。
- **采集状态与设备自身状态强分离**：`ModuleExecutionResult.Status` 与 `FieldStatuses` 仅表达“读取/查询过程是否成功”；设备的 `IsDisabled`、`IsPresent`、`ProblemCode`、`SmartStatus`、`BitLockerProtectionStatus`、`LinkState` 等一律保存在独立业务字段中，严禁把隐藏/禁用设备或无电池台式机归为采集失败。

## 四、`EvidenceSource`、`RawEvidenceRef` 与查询错误契约草案

- **`EvidenceSource`**：`ApiName`（如 `CfgMgr32:CM_Get_DevNode_Status`、`IOCTL_STORAGE_QUERY_PROPERTY`、`EventLogReader`）、`QueryTargetOrXPath`、`PrivilegeUsed`、`StartedAtUtc`、`DurationMs`、`RecordCount`、`SourceCalibrationType`（`SystemReported` | `DeviceReportedUncalibrated` | `DerivedSummary`）。
- **`RawEvidenceRef`**：`EvidenceId`、`ModuleId`、`ContentKind`、`ByteLength`、`Sha256Hex`（内存只读引用，原始数据绝不被脱敏逻辑覆盖）。
- **`CollectionErrorDetail`**：保留 `NativeErrorCode (int?)`、`HResult (int?)`、`ExceptionType`、`RawErrorMessage`（原文不翻译）、`IsPermissionError`、`IsTimeout`。

## 五、Cancellation / Timeout / Failure 隔离契约草案

- 沿用现有 `ScanEngine` 诚实隔离模型并扩展可控并发度（`SemaphoreSlim(MaxConcurrency)`）：
  - 单模块独立派生 `CancellationTokenSource.CreateLinkedTokenSource(userCt)` + `CancelAfter(moduleTimeout)`；
  - 阻塞原生调用超时后绝不伪装为已中止，如实记录 `DetachedBackgroundWorkerStillRunning`；
  - 单模块抛出任意非取消异常被局部捕获为 `Status = Failed` + `ExecutionState = Faulted`，绝不中断其余模块。

## 六、统一对象编号（服从第 5.4 节 13 个正式前缀）与跨章引用草案

- 正式 13 主前缀：`SYS`、`CPU`、`GPU`、`MB`、`RAM`、`DEV`、`DRV`、`DISK`、`NET`、`WIN`、`PWR`、`SEC`、`EVT`。
- 子编号兼容规则：`DEV-0001`（PnP）、`DEV-USB-0001`（USB）、`DEV-DSP-01`（显示）、`DEV-AUD-01`（音频）；`DRV-0001`（驱动）；`DISK-01` / `DISK-01-P01` / `DISK-01-V01`（磁盘/分区/卷）；`NET-01` / `NET-CONN-0001` / `NET-VPN-01`（网卡/连接/VPN）。
- **`ObjectIdRegistry`**：扫描完成后、渲染前一次性确定性分配，并记录双向交叉引用（如 `DEV-0001 <-> DRV-0001`、`DISK-01 <-> DISK-01-V01 <-> SEC-BL-01`、`EVT-0001 -> DISK-01`）。编号仅限单次扫描内有效，不作为跨次扫描永久硬件身份。

## 七、15 章中英文并列 TXT 报告映射与隐私隔离契约草案

- **15 章映射**：`ITxtReportGenerator` 消费统一 `DiagnosticScanSnapshot` + `ObjectIdRegistry`，按第 5.3 节固定 15 章顺序输出单份中英文并列 TXT（UTF-8 BOM、纯 CRLF、顶部目录索引 + Ctrl+F 关键词标签 + 原始名称/错误消息不翻译）。
- **原始与分享副本隔离**：
  - `PortableReportStore` 写入原始报告后设为只读事实源，任何脱敏操作只作用于深拷贝文本并输出至独立文件名/目录，绝不静默覆盖原始报告。
  - 导出前 UI 必须弹出敏感信息确认提示。
- **TASK-0003 IPv6 未放行时的安全策略**：
  - 定义 `IReportRedactionService` 与 `RedactionPolicy(bool AllowIpv6AutoRedaction = false)`；
  - 在 TASK-0003-AUDIT-R7 独立审查、实现测试与真机验证全部通过前，`AllowIpv6AutoRedaction` 在主产品中硬编码/默认关闭，任何分享副本头部均显式标注 `IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7)`。

## 八、测试接口与可注入依赖草案

- 所有原生客户端均通过接口注入（`INativeSystemQueryClient`、`ICfgMgr32Client`、`IDisplayQueryClient`、`ICoreAudioQueryClient`、`IPowerQueryClient`，以及规划新增 `IStorageQueryClient`、`INetworkQueryClient`、`IWindowsSystemQueryClient`、`ISecurityQueryClient`、`IEventLogQueryClient`、`IElevationBootstrapper`、`ISafeLogger`），确保 100% 离线可测、异常/权限/超时/空结果均可由合成 Stub 确定性注入，并与真机验证严格区分标注（`Synthetic` vs `RealMachine`）。
