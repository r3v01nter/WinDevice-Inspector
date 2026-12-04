# 03｜Windows 原生 API 与数据来源清单

为兼顾**便携性、采集速度、原始字段保真度与离线稳定运行**，新版采集层推荐采用 **“C# 原生 Win32/CIM/EventLog API 为主 + 少量成熟只读系统命令/PowerShell 仅作兜底”** 的混合架构（彻底避免所有域都靠拉起数十个 PowerShell 子进程导致慢、编码易错与原始结构丢失）。

| 模块 | 首选数据来源（原生 API / WMI / CIM） | 备选/兜底来源 | 权限需求 | 关键原始字段留存 |
| :--- | :--- | :--- | :--- | :--- |
| **整机/CPU/主板/BIOS/内存** | `ManagementObjectSearcher` / `Microsoft.Management.Infrastructure` (CIMv2) + `kernel32.dll!GetSystemFirmwareTable('RSMB')` | 只读 `powershell.exe` / `pwsh.exe` 兜底 | 标准用户 | SMBIOS Type 0/1/2/4/17 原始结构摘要、WMI 原始属性字典 |
| **GPU 与显示器** | `dxgi.dll` (`IDXGIFactory1`/`IDXGIAdapter1`) + `user32.dll` (`QueryDisplayConfig`, `EnumDisplayDevices`) + WMI `WmiMonitorID` (EDID) | `Win32_VideoController` | 标准用户 | VendorId/DeviceId/DedicatedVideoMemory、EDID 厂商码/型号/分辨率/刷新率/DPI |
| **PnP 设备树与驱动** | `cfgmgr32.dll` (`CM_Get_Device_ID_List_ExW` 含非在位、`CM_Get_DevNode_Status`、`CM_Get_DevNode_PropertyW`) + `setupapi.dll` | `Win32_PnPEntity` + `Win32_PnPSignedDriver` | 标准用户 | InstanceId、Parent、LocationPaths、HardwareIds、CompatibleIds、ProblemCode、INF、Provider、Version、DriverDate、Service |
| **USB 逻辑拓扑** | `cfgmgr32.dll` 父子链 + `kernel32.dll!DeviceIoControl` (`IOCTL_USB_GET_NODE_INFORMATION`, `IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX`) | `CfgMgr32` LocationInfo | 读取 Hub 节点通常建议管理员（降级保留父子链） | Hub 端口索引、连接速度、设备描述符 VID/PID（**绝不臆测物理机箱前后置**） |
| **存储与 SMART/NVMe** | `ROOT\Microsoft\Windows\Storage` (`MSFT_PhysicalDisk`/`MSFT_StorageReliabilityCounter`) + `DeviceIoControl` (`IOCTL_STORAGE_QUERY_PROPERTY`, `SMART_RCV_DRIVE_DATA`, NVMe Health Log 0x02) | `Win32_DiskDrive` / `Win32_LogicalDisk` | `MSFT_PhysicalDisk` 部分可读；原始 IOCTL 需**管理员** | BusType、MediaType、AdapterDescriptor、Raw SMART/NVMe Log、NativeErrorCode |
| **网络诊断（P0）** | `iphlpapi.dll` (`GetAdaptersAddresses`, `GetIpForwardTable2`, `GetExtendedTcpTable`, `GetExtendedUdpTable`) + `winhttp.dll` + `rasapi32.dll` + `ROOT\StandardCimv2` (`MSFT_NetFirewallProfile`, `MSFT_VpnConnection`) | 只读 `netsh`/`route` 输出（仅兜底） | 基础信息标准用户；高权进程路径与部分防火墙细项需**管理员** | 接口 LUID/Index、路由 Metric、代理配置、VPN 接口与远程地址、TCP/UDP 五元组与 PID/路径 |
| **Windows 设置** | CIMv2 (`Win32_OperatingSystem`, `Win32_QuickFixEngineering`, `Win32_Service`) + 定向注册表白名单（只读 `RegistryKey.OpenSubKey(..., writable: false)`） | `bcdedit /enum`（仅管理员） | 大部标准用户；BCD 启动项需**管理员** | Build/UBR、HotFixID、服务 StartMode/State、注册表键路径与原始值 |
| **电源管理** | `powrprof.dll` (`PowerGetActiveScheme`, `PowerReadACValueIndex`, `PowerReadDCValueIndex`) + `Win32_Battery` + 定向注册表 `HiberbootEnabled` | `powercfg /query`（只读） | 标准用户 | Scheme GUID、Subgroup/Setting GUID、AC/DC 原始索引值 |
| **Windows 安全** | `ROOT\Microsoft\Windows\Defender` (`MSFT_MpComputerStatus`)、`ROOT\CIMV2\Security\MicrosoftTpm`、`ROOT\CIMV2\Security\MicrosoftVolumeEncryption` (`Win32_EncryptableVolume`)、固件 SecureBoot 变量、只读注册表（UAC/HVCI） | `WUA` COM 只读查询 | TPM/BitLocker/部分安全状态需**管理员** | 实时/云保护布尔值、特征库版本、TPM 规范版本、ProtectionStatus、EnableLUA、HVCI Enabled |
| **定向事件日志** | `System.Diagnostics.Eventing.Reader.EventLogReader`（结构化 XPath 过滤时间窗与 EventID/Level） | 无（原生最优） | System/Application 标准用户；受限通道需**管理员** | LogName、ProviderName、Id、LevelDisplayName、TimeCreated、FormatDescription()、完整 `ToXml()` |
