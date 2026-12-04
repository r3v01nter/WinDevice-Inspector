# TASK-0002 Stage D｜未完成项目与已知问题清单

## 一、已完成本地修改点（Windows 11 x64 编译与单测修复，未改 6+3 拓扑与架构边界）

1. **`src/WinDeviceInspector.Reporting.Txt/BilingualTxtReportGenerator.cs`**：
   - 修复第 48 行内插格式串 `$"UTC{offsetSign}{snapshot.UtcOffset.Duration():hh\:mm}"` 引起的 `CS1009` 未识别转义序列编译错误，改为 `snapshot.UtcOffset.Duration().ToString(@"hh\:mm")`。
   - 修复第 147 行 `Utf8WithBom.GetBytes(...)` 未输出 UTF-8 BOM 前导字节导致 `D-T12` 断言失败的问题：显式拼接 `Utf8WithBom.GetPreamble()`（`EF BB BF`）与正文 UTF-8 字节后返回。
2. **`src/WinDeviceInspector.Collectors/SystemInfo/BasicSystemAndHardwareCollector.cs`**：
   - 将第 97–99 行的 `Convert.ToInt32` / `ToUInt32` / `ToUInt64` 改为基于 `CultureInfo.InvariantCulture` 的 `TryParse` 安全解析；在 `RawEvidencePayload` 仍完整无损保留原始字符串/字段的同时，避免面对 WMI 异常非数字字符串或离线测试桩占位值时抛出 `FormatException`。
3. **`tests/WinDeviceInspector.Core.Tests/ErrorAndRawEvidenceTests.cs`**：
   - 修复第 46、51 行未转义反斜杠路径 `"E:\"` 导致的 `CS1003`/`CS1010`/`CS1026` 语法错误，改为逐字字符串 `@"E:\"`。
4. **`tests/WinDeviceInspector.ReportingAndPersistence.Tests/TxtAndPortableStoreTests.cs`**：
   - 修复第 54–58 行字面量内含原始换行导致的 `CS1010`/`CS1003` 编译错误，还原为 `"\r\n"` 与 `"\n"`。
5. **`.gitignore`**：
   - 补充忽略 `**/publish/` 与 `Reports/`，配合既有 `**/bin/` 与 `**/obj/` 确保构建发布产物及本地报告不入库。

## 二、待人工实机复测的交互式/物理介质项（当前仍标 `Not run`）
- `D-T04`–`D-T07`：交互式 UAC 弹窗点击“是”/“否”(1223)/非 1223 异常及物理 U 盘提权后 `Reports\` 路径保持验证。
- `D-T09`、`D-T10`、`D-T11`、`D-T14`：物理只读 U 盘 `SaveFileDialog` 另存验证、完全断网环境复测、无 .NET 10 Runtime 裸机启动实测及 Process Monitor 进程级全程抓包确认。

## 三、按路线图明确延后至 Stage E–G 的采集模块（当前在报告中如实标 `NotExecuted`）
- Stage E：GPU 详情（DXGI）、全量 PnP 设备树与 USB 逻辑拓扑、显示器与音频。
- Stage F：存储四维分离与 NVMe/SMART IOCTL、网络诊断（P0）。
- Stage G：Windows 设置（定向只读注册表）、电源管理、Windows 安全、6 类定向近期事件（含 VPN 默认 5 条/7 天）。

## 四、已确认兼容的构建环境依赖
- `System.Management` (`10.0.0`) 在本地 `.NET SDK 10.0.404`（Windows `10.0.26300`）下正常还原、`Release` 编译、`xUnit` 测试并打入单文件 EXE，无需降级或调整包版本。
