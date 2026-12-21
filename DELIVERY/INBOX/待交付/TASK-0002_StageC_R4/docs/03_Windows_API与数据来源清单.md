# 03｜Windows 原生 API 与数据来源清单（R4 同步 `R3-01`）

| 模块 | 首选原生 API / 数据源 | 权限与降级行为（对齐 `R3-01`） | 原始保留要点 |
| :--- | :--- | :--- | :--- |
| **便携与默认 UAC 提权** | `Environment.ProcessPath`、`WindowsPrincipal`、`ProcessStartInfo`（`UseShellExecute = true`、`Verb = "runas"`、**`ArgumentList` 逐项传参**） | 1. 若 `Environment.ProcessPath` 为空或文件不存在：跳过提权，记录 `ElevationOutcome.ProcessPathUnavailable` 并以当前权限继续；<br>2. 启动提权进程时使用 `ArgumentList` 逐个添加 `--portable-root`、`<原U盘目录>`、`--no-auto-elevate`（避免手工拼引号破坏中文/空格/特殊字符路径）；<br>3. 仅捕获 `Win32Exception.NativeErrorCode == 1223 (ERROR_CANCELLED)` 时判为用户拒绝 UAC；其它异常或 `Process.Start` 返回 `null` 独立记录为启动失败；<br>4. 提权成功则旧进程立即退出，取消或失败则旧进程以普通权限继续运行 | 原始 EXE 路径、`--portable-root`、`ElevationOutcome`、原生错误码、卷可写状态与剩余字节 |
| **硬件与 PnP/USB** | CIMv2 + `GetSystemFirmwareTable('RSMB')` + `dxgi.dll` + `cfgmgr32.dll` + `setupapi.dll` + `IOCTL_USB_GET_NODE_*` | 基础标准用户可读；Hub IOCTL 管理员更完整 | `ImmutableArray<byte>` 原始表段、InstanceId、LocationPaths、HardwareIds、ProblemCode |
| **存储与 SMART** | `ROOT\Microsoft\Windows\Storage` + `DeviceIoControl` | 管理员获取完整 SMART/NVMe；普通权限标 `AccessDenied` | 不可变原始结构字节、`BusType`、`NativeErrorCode`/`HRESULT` |
| **网络（P0）** | `iphlpapi.dll` + `winhttp.dll` + `rasapi32.dll` + `MSFT_VpnConnection` + `MSFT_NetFirewallProfile` | 管理员获取完整进程路径；普通权限高权进程路径标 `AccessDenied` | 原始地址/Metric/PID/路径/代理/VPN 状态 |
| **设置/电源/安全/事件** | CIMv2 + 定向只读注册表白名单 + `powrprof.dll` + Defender/TPM(`Tbs.h`)/BitLocker + `EventLogReader` | 管理员获取完整 BCD/TPM/BitLocker/受限日志；按实际 API 异常与 `HResult`/Win32 码映射 | 原始注册表类型与不可变字节、GUID、事件原文与完整 `ToXml()` |
