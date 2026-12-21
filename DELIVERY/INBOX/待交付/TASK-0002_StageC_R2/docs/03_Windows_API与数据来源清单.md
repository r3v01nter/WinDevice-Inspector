# 03｜Windows 原生 API 与数据来源清单（R2 同步版）

维持“C# 原生 Win32/CIM/EventLog API 为主 + 少量受控只读系统命令/PowerShell 仅作兜底”的混合采集原则，确保离线稳定、原始数据类型/字节/XML 无损保留：

| 模块 | 首选原生 API / 数据源 | 权限与降级 | 原始保留要点 |
| :--- | :--- | :--- | :--- |
| **便携与提权** | `Environment.ProcessPath`、`DriveInfo`、`WindowsPrincipal`、`ProcessStartInfo(Verb="runas")` | 显式用户点击 UAC 重启，显式传回原 U 盘目录 | 原始 EXE 路径、工作目录、卷只读状态与剩余字节 |
| **硬件与 PnP/USB** | CIMv2 + `GetSystemFirmwareTable('RSMB')` + `dxgi.dll` + `cfgmgr32.dll` + `setupapi.dll` + `IOCTL_USB_GET_NODE_*` | 基础标准用户；部分 Hub IOCTL 建议管理员 | SMBIOS 原始字节段、InstanceId、LocationPaths、HardwareIds、ProblemCode |
| **存储与 SMART** | `ROOT\Microsoft\Windows\Storage` + `DeviceIoControl` (`IOCTL_STORAGE_QUERY_PROPERTY`, NVMe Log 0x02, SAT/SMART) | 原始句柄需**管理员** | 原始结构字节/Hex、`BusType`、`NativeErrorCode`/`HRESULT` |
| **网络（P0）** | `iphlpapi.dll` (`GetAdaptersAddresses`, `GetIpForwardTable2`, `GetExtendedTcpTable/UdpTable`) + `winhttp.dll` + `rasapi32.dll` + `MSFT_VpnConnection` + `MSFT_NetFirewallProfile` | 高权进程路径需**管理员** | 原始地址/Metric/PID/路径/代理/VPN 接口状态 |
| **设置/电源/安全/事件** | CIMv2 + 定向只读注册表白名单（`writable:false`）+ `powrprof.dll` + `MSFT_MpComputerStatus`/`Win32_Tpm`/`Win32_EncryptableVolume` + `EventLogReader` | BCD/TPM/BitLocker/受限日志需**管理员** | 原始注册表值类型与数据、GUID 索引、事件原文与完整 `ToXml()` |
