# TASK-0003-AUDIT-R1｜Stage E 独立审计问题修订说明

- **分支**：`delivery/TASK-0003-StageE-Expanded`
- **父提交基线**：`5c4b3e15a6be8b8c2671ac83c479e0e347a89f29`
- **本轮定点修复清单**：
  1. **P0 隐私规范**：确立脱敏副本规范（脱敏用户目录、主机名、唯一序列号与 ContainerId，保留型号/驱动/状态/错误码；原始与脱敏文件分开保存并分别计算 SHA-256），不重写历史或擅自修改仓库可见性。
  2. **P1 验收标准统一**：修订 `docs/testing/StageE-Test-and-Acceptance-Standard.md`，统一全量自动化测试口径为 `39/39`（Stage D-R1 基线 20 + Stage E 初版 9 + AUDIT-R1 10），修正矩阵条目总数（49 条，含 4 条 `N/A`）与 Mock/Stub vs 真机边界。
  3. **P1 原生 API 错误处理与执行状态**：
     - E06 `NativePowerClient`：严格检查 `PowerGetActiveScheme` 返回码与 `GetSystemPowerStatus` 布尔值及 `GetLastWin32Error`；禁止将 `Unknown` 电池状态转为 `NotPresent`；记录 `BatteryCycleCount` 查询失败。
     - E04 `NativeCoreAudioClient` & `AudioDevicesAndEndpointsCollector`：记录 `EnumAudioEndpoints`、`GetCount`、`Item`、`GetDefaultAudioEndpoint`（非 `E_NOTFOUND`）与 `OpenPropertyStore` 全部 HRESULT 失败，绝不静默吞错宣称成功。
     - E03 `NativeDisplayClient` & `DisplayInfoCollector`：记录 `WmiMonitorConnectionParams` 错误与超时；移除用 `dmPelsWidth/Height` 冒充的 `DesktopEffectiveWidthPx/HeightPx`（置为 `null`）；传递 `Detached` 超时状态。
     - E01/E02/E05 采集器：次级查询超时/后台未退出时如实输出 `CompletedWithDetachedCimWorker` / `CompletedWithTimeout`，绝不伪装为 `Completed`；E02 严格区分 `UnknownStatusCount`、`DisabledCount`、`WithProblemCodeCount` 与 `NotStartedCount`。
  4. **P1 回归测试**：新增 `StageEAuditRegressionTests.cs`（10 项针对性自动化测试）。
  5. **P2 交叉核对与便携状态**：细化 6 模块独立命令交叉核对规范与 6 项独立便携状态拆分（待 Antigravity 实机执行并仅提交脱敏副本）。
  6. **AUDIT-R1 v1 -> v2 实测修复留档**：v1 首次复测 `38/39` 通过，新增用例 `E06_Power_Unknown_BatteryFlag_255_Is_Never_Converted_To_NotPresent` 精准捕获 `NativePowerClient.cs` 第 117–124 行位掩码顺序缺陷（`255 & 128 != 0` 提前命中 `NotPresent`）；v2 已将 `sps.BatteryFlag == 255` 判定提前至 `(sps.BatteryFlag & 128) != 0` 之前。
