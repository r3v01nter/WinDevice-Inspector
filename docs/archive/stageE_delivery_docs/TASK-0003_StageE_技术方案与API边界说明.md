# TASK-0003｜Stage E 扩展版技术方案与 Windows API 采集边界说明

- **基线提交**：`delivery/TASK-0002-StageD-R1` @ `4e341f92cd37e97eb36aa794ce8618da38187434`
- **目标分支**：`delivery/TASK-0003-StageE-Expanded`
- **项目拓扑**：严格保持 6 源码项目 + 3 测试项目，零第三方诊断依赖（不依赖 HWiNFO/GPU-Z/CPU-Z，不安装服务/驱动，全程只读）。

## 六大诊断模块 API 能力与边界表

| 模块 | ModuleId | 章节 | 采用 Windows 原生 API / 数据源 | 明确限制与不推断原则 |
| :--- | :--- | :---: | :--- | :--- |
| **E01 GPU** | `gpu_info` | Ch03 | CIMv2 (`Win32_VideoController`, `Win32_PnPSignedDriver`) + `cfgmgr32.dll` | 区分物理与虚拟适配器（`ROOT\`/`SWD\`/Basic Display/Parsec/RDP 等）；不读取温度/功耗/风扇；不依据显存推断性能 |
| **E02 PnP** | `pnp_devices_drivers` | Ch06.1 | CIMv2 (`Win32_PnPEntity`, `Win32_PnPSignedDriver`) + `cfgmgr32.dll` (`CM_Locate_DevNodeW`, `CM_Get_Parent`, `CM_Get_DevNode_PropertyW`) | 区分在线/未连接、已禁用(`ProblemCode=22` 不视为故障)、异常与未知状态；尽量保留父子关系与 LocationPaths/ContainerId |
| **E03 Display** | `display_info` | Ch08.1 | `user32.dll` (`EnumDisplayDevicesW`, `EnumDisplaySettingsExW`) + `root\wmi` (`WmiMonitorID`, `WmiMonitorConnectionParams`) | 当前活动显示模式与 EDID 严格分离；EDID 缺失不视为显示器故障；不推断物理线缆类型；Per-Monitor DPI 缩放与 HDR 在无可靠上下文时标 `NotAvailable` |
| **E04 Audio** | `audio_info` | Ch08.2 | CIMv2 (`Win32_SoundDevice`, `Win32_PnPSignedDriver`) + Core Audio COM (`IMMDeviceEnumerator`, `IMMDevice`, `IPropertyStore`) | 控制器/物理设备与逻辑端点分离；全程只读，严禁播放声音、严禁录音或采集用户音频流；COM 对象在 `finally` 释放 |
| **E05 USB** | `usb_topology` | Ch06.2 | CIMv2 (`Win32_USBController`, `Win32_USBHub`, `Win32_PnPEntity`) + `cfgmgr32.dll` (`CM_Get_Parent`, `LocationPaths`) | 呈现 HostController -> RootHub/Hub -> Device 父子关系；父节点不可得时标未知；严禁依据 USB 名称或外接方式推断内部 SATA/NVMe 协议 |
| **E06 Power** | `power_battery` | Ch11 | `powrprof.dll` (`PowerGetActiveScheme`, `PowerReadFriendlyName`) + `kernel32.dll` (`GetSystemPowerStatus`) + CIM `Win32_Battery` + `root\wmi` `BatteryCycleCount` | 台式机无电池记为 `BatteryPresence=NotPresent` 且模块为 `Success`；明确说明标准 Windows API 无法读取台式机 PSU 品牌/功率/电压质量；严禁修改电源计划 |
