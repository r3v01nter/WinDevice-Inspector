# 03｜Windows 原生 API 与数据来源清单（R3 同步版）

| 模块 | 首选原生 API / 数据源 | 权限与降级行为（对齐 `R2-02`） | 原始保留要点 |
| :--- | :--- | :--- | :--- |
| **便携与默认 UAC 提权** | `Environment.ProcessPath`、`WindowsPrincipal`、`ProcessStartInfo(Verb="runas")` | 启动默认以 `asInvoker` 检测权限；非管理员且未带 `--no-auto-elevate` 时主动发起一次 UAC 提权并传递 `--portable-root`；捕获用户拒绝 UAC（`Win32Exception.NativeErrorCode == 1223`）后以普通权限无缝继续运行 | 原始 EXE 路径、`--portable-root`、当前令牌角色、卷可写与剩余空间 |
| **硬件与 PnP/USB** | CIMv2 + `GetSystemFirmwareTable('RSMB')` + `dxgi.dll` + `cfgmgr32.dll` + `setupapi.dll` + `IOCTL_USB_GET_NODE_*` | 基础标准用户可读；Hub IOCTL 管理员更完整，普通权限按 API 文档码降级 | `ImmutableArray<byte>` 原始表段、InstanceId、LocationPaths、HardwareIds、ProblemCode |
| **存储与 SMART** | `ROOT\Microsoft\Windows\Storage` + `DeviceIoControl` | 管理员权限获取完整 SMART/NVMe；普通权限降级标 `AccessDenied` 并保留原生码 | 不可变原始结构字节、`BusType`、`NativeErrorCode`/`HRESULT` |
| **网络（P0）** | `iphlpapi.dll` + `winhttp.dll` + `rasapi32.dll` + `MSFT_VpnConnection` + `MSFT_NetFirewallProfile` | 管理员获取完整进程路径；普通权限高权进程路径标 `AccessDenied` | 原始地址/Metric/PID/路径/代理/VPN 状态 |
| **设置/电源/安全/事件** | CIMv2 + 定向只读注册表白名单 + `powrprof.dll` + Defender/TPM(`Tbs.h`)/BitLocker + `EventLogReader` | 管理员获取完整 BCD/TPM/BitLocker/受限日志；普通权限受限项按对应 API 文档准确标 `AccessDenied` | 原始注册表类型与不可变字节、GUID、事件原文与完整 `ToXml()` |
