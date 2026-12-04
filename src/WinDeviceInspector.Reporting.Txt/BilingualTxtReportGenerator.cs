using System.Text;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Reporting.Txt;

public sealed class BilingualTxtReportGenerator : ITxtReportGenerator
{
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    private static readonly (int Num, string Zh, string En)[] FixedChapters =
    [
        (1,  "计算机基本信息与当前硬件环境", "Computer Overview & Hardware Environment"),
        (2,  "处理器信息", "CPU Information"),
        (3,  "显卡信息与驱动", "GPU Information & Drivers"),
        (4,  "主板与 BIOS", "Motherboard & BIOS"),
        (5,  "内存信息", "Memory Information"),
        (6,  "PnP 设备、驱动与 USB 拓扑", "PnP Devices, Drivers & USB Topology"),
        (7,  "存储与磁盘管理", "Storage & Disk Management"),
        (8,  "显示器与音频设备", "Displays & Audio Devices"),
        (9,  "网络配置", "Network Configuration"),
        (10, "Windows 系统设置", "Windows Configuration"),
        (11, "电源管理与电池状态", "Power Management & Battery Status"),
        (12, "Windows 安全", "Windows Security"),
        (13, "系统错误与事件记录", "System Errors & Event Records"),
        (14, "采集完整性与数据来源", "Collection Status & Data Sources")
    ];

    public string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var safeHost = SanitizeFileToken(snapshot.ComputerName);
        var ts = snapshot.StartedAtLocal.ToString("yyyyMMdd_HHmmss_fff");
        var uniqueToken = (snapshot.ScanId == Guid.Empty ? Guid.NewGuid() : snapshot.ScanId).ToString("N")[..8];

        return language == ReportLanguage.ZhCn
            ? (snapshot.ScanMode == ScanMode.Full
                ? $"WDI_全面扫描_{safeHost}_{ts}_{uniqueToken}.txt"
                : $"WDI_专项扫描_{safeHost}_{ts}_{uniqueToken}.txt")
            : (snapshot.ScanMode == ScanMode.Full
                ? $"WDI_FullScan_{safeHost}_{ts}_{uniqueToken}.txt"
                : $"WDI_TargetedScan_{safeHost}_{ts}_{uniqueToken}.txt");
    }

    public byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sb = new StringBuilder(16384);
        void Line(string text = "") => sb.Append(text).Append("\r\n");

        var isZh = language == ReportLanguage.ZhCn;
        string L(string zh, string en) => isZh ? zh : en;
        string Val(string? s) => string.IsNullOrWhiteSpace(s) ? L("[未获取到]", "[NotAvailable]") : s;
        string BoolText(bool? b) => b switch
        {
            true => L("是", "Yes"),
            false => L("否", "No"),
            null => L("[未获取到]", "[NotAvailable]")
        };

        string FormatStatus(CollectionItemStatus st) => st switch
        {
            CollectionItemStatus.Success => L("成功", "Success"),
            CollectionItemStatus.PartialSuccess => L("部分成功", "PartialSuccess"),
            CollectionItemStatus.Failed => L("查询失败", "Failed"),
            CollectionItemStatus.AccessDenied => L("权限不足", "AccessDenied"),
            CollectionItemStatus.Unsupported => L("不支持", "Unsupported"),
            CollectionItemStatus.NotFound => L("未找到/不存在", "NotFound"),
            CollectionItemStatus.NotExecuted => L("未执行", "NotExecuted"),
            _ => st.ToString()
        };

        string FormatPrivilege(ExecutionPrivilegeLevel priv) => priv switch
        {
            ExecutionPrivilegeLevel.Administrator => L("管理员权限", "Administrator"),
            ExecutionPrivilegeLevel.StandardUser => L("普通用户权限", "StandardUser"),
            _ => priv.ToString()
        };

        string FormatExecutionState(string? state) => state switch
        {
            null or "" => L("未知", "Unknown"),
            "Completed" => L("已完成", "Completed"),
            "CompletedWithDetachedCimWorker" => L("已完成（存在后台隔离超时线程）", "Completed (with detached timed-out worker)"),
            "DetachedBackgroundWorkerStillRunning" => L("超时/取消后后台隔离线程仍在运行（未伪装为已中止）", "Detached background worker still running (not falsely marked as stopped)"),
            "CooperativelyStoppedAfterTimeout" => L("超时后已协作停止", "Cooperatively stopped after timeout"),
            "CooperativelyCancelled" => L("已协作取消", "Cooperatively cancelled"),
            "SkippedByTargetedFilter" => L("专项扫描未选中（未执行）", "Skipped by targeted scan filter"),
            "NotImplementedInStageD" or "NotImplementedInStageE" => L("当前阶段未实现（未执行）", "Not implemented in current stage (NotExecuted)"),
            "Faulted" => L("执行异常", "Faulted"),
            _ => state
        };

        string FormatNote(string note)
        {
            if (note == "NOTE:TARGETED_NOT_SELECTED")
                return L("专项扫描模式：未选择该模块，明确标记为未执行。", "Targeted scan: module not selected; explicitly marked NotExecuted.");
            if (note == "NOTE:NOT_IMPLEMENTED_STAGE_E")
                return L("当前 Stage E 范围未包含此模块，明确标记为未执行（不伪装为正常）。", "Not within Stage E scope; explicitly marked NotExecuted (never disguised as normal).");
            if (note.StartsWith("NOTE:TIMEOUT_EXECUTION_STATE|", StringComparison.Ordinal))
            {
                var parts = note.Split('|');
                var stText = parts.Length > 1 ? FormatExecutionState(parts[1]) : L("未知", "Unknown");
                var msText = parts.Length > 2 ? parts[2] : "0";
                return L($"执行状态={stText}；耗时={msText} ms", $"ExecutionState={stText}; ElapsedMs={msText}");
            }
            if (note == "NOTE:DESKTOP_NO_BATTERY")
                return L("当前系统未检测到电池（台式机或无电池设备属于正常情况，不视为采集失败）。", "No battery detected (expected on desktops; not treated as a collection failure).");
            if (note == "NOTE:DESKTOP_PSU_UNREADABLE")
                return L("说明：Windows 原生接口无法可靠读取台式机电源(PSU)品牌、额定功率或供电质量，因此不作推断。", "Note: Standard Windows APIs cannot reliably read desktop PSU brand, wattage, or voltage quality; no inference is made.");
            if (note == "NOTE:EDID_MISSING_NOT_FAULT")
                return L("说明：部分显示器或虚拟显示链路未提供 EDID 数据，此情况不自动视为显示器故障。", "Note: EDID data was unavailable for one or more displays; missing EDID is not automatically treated as a monitor fault.");
            if (note == "NOTE:AUDIO_READONLY_NO_CAPTURE")
                return L("说明：本模块全程只读枚举音频设备与端点，未播放测试音、未录制麦克风、未采集用户音频流。", "Note: Read-only enumeration only; no sound playback, microphone recording, or audio stream capture was performed.");
            if (note == "NOTE:USB_NO_PROTOCOL_INFERENCE")
                return L("说明：USB 拓扑仅按系统返回的父子设备关系呈现；无法确认父节点时标记未知，不依据名称或外部接口推断内部 SATA/NVMe 协议。", "Note: USB topology reflects only system-reported parent-child relationships; unknown parents are marked Unknown without inferring internal SATA/NVMe protocols.");
            return note;
        }

        string FormatDataSource(string? ds) => ds switch
        {
            null or "" => L("无", "N/A"),
            "NotImplementedInStageD" or "NotImplementedInStageE" => L("当前阶段未实现", "NotImplementedInStageE"),
            _ => ds
        };

        void WriteErrors(ModuleExecutionResult? mod)
        {
            if (mod is null || mod.Errors.Length == 0) return;
            foreach (var err in mod.Errors)
            {
                var hr = err.HResult.HasValue ? $"0x{err.HResult.Value:X8}" : L("无", "N/A");
                var nat = err.NativeErrorCode?.ToString() ?? L("无", "N/A");
                Line(L(
                    $"      错误 [{err.ErrorCode}] 异常类型={err.ExceptionType ?? "无"} HResult={hr} 原生错误码={nat}",
                    $"      ERROR [{err.ErrorCode}] Type={err.ExceptionType ?? "N/A"} HResult={hr} Native={nat}"));
                Line(L(
                    $"      原始错误消息: {err.RawErrorMessage}",
                    $"      RawMessage: {err.RawErrorMessage}"));
            }
        }

        void WriteModuleHeader(ModuleExecutionResult? mod)
        {
            Line($"{L("采集状态", "Status"),-20}: {FormatStatus(mod?.Status ?? CollectionItemStatus.NotExecuted)}");
            Line($"{L("数据来源", "Data Source"),-20}: {FormatDataSource(mod?.DataSource)}");
            if (mod is not null)
            {
                Line($"{L("采集耗时", "Elapsed Duration"),-20}: {mod.DurationMs} ms");
                Line($"{L("执行状态", "Execution State"),-20}: {FormatExecutionState(mod.ExecutionState)}");
            }
        }

        var basicMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "basic_system_hardware");
        var basic = basicMod?.ParsedData as BasicSystemSnapshotDto;
        var gpuMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "gpu_info");
        var gpuDto = gpuMod?.ParsedData as GpuSnapshotDto;
        var pnpMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "pnp_devices_drivers");
        var pnpDto = pnpMod?.ParsedData as PnpDevicesSnapshotDto;
        var usbMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "usb_topology");
        var usbDto = usbMod?.ParsedData as UsbTopologySnapshotDto;
        var dispMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "display_info");
        var dispDto = dispMod?.ParsedData as DisplaySnapshotDto;
        var audioMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "audio_info");
        var audioDto = audioMod?.ParsedData as AudioSnapshotDto;
        var powerMod = snapshot.ModuleResults.FirstOrDefault(m => m.ModuleId == "power_battery");
        var powerDto = powerMod?.ParsedData as PowerAndBatterySnapshotDto;

        var offsetSign = snapshot.UtcOffset >= TimeSpan.Zero ? "+" : "-";
        var offsetText = $"UTC{offsetSign}{snapshot.UtcOffset.Duration():hh\\:mm}";

        Line("================================================================================");
        Line(L("WinDevice-Inspector 诊断证据报告", "WinDevice-Inspector Diagnostic Evidence Report"));
        Line("================================================================================");
        Line(L("[报告元数据]", "[Report Metadata]"));
        Line($"{L("计算机名称", "Computer Name"),-20}: {snapshot.ComputerName}");
        Line($"{L("扫描模式", "Scan Mode"),-20}: {(snapshot.ScanMode == ScanMode.Full ? L("全面扫描", "Full Scan") : L("专项扫描", "Targeted Scan"))}");
        Line($"{L("报告语言", "Report Language"),-20}: {(isZh ? "简体中文 (zh-CN)" : "English (en-US)")}");
        Line($"{L("扫描标识", "Scan ID"),-20}: {snapshot.ScanId:D}");
        Line($"{L("开始时间(本地)", "Start Time (Local)"),-20}: {snapshot.StartedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"{L("结束时间(本地)", "End Time (Local)"),-20}: {snapshot.EndedAtLocal:yyyy-MM-dd HH:mm:ss zzz}");
        Line($"{L("总耗时", "Elapsed Duration"),-20}: {snapshot.DurationMs} ms");
        Line($"{L("目标时区", "Target Time Zone"),-20}: {snapshot.TimeZoneId} ({offsetText})");
        Line($"{L("开始时间(UTC)", "Start Time (UTC)"),-20}: {snapshot.StartedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"{L("结束时间(UTC)", "End Time (UTC)"),-20}: {snapshot.EndedAtUtc:yyyy-MM-ddTHH:mm:ssZ}");
        Line($"{L("执行权限", "Execution Privilege"),-20}: {FormatPrivilege(snapshot.Privilege)}");
        Line($"{L("软件版本", "Software Version"),-20}: {snapshot.SoftwareVersion}");
        Line($"{L("便携根目录", "Portable Root"),-20}: {snapshot.PortableRoot}");
        Line();

        Line("================================================================================");
        Line(L("[目录索引]", "[Table of Contents]"));
        Line("================================================================================");
        foreach (var (num, zh, en) in FixedChapters)
            Line($"[{num:D2}] {L(zh, en)}");
        Line();

        foreach (var (num, zh, en) in FixedChapters)
        {
            Line("================================================================================");
            Line($"[{num:D2}] {L(zh, en)}");
            Line("================================================================================");

            if (num == 1)
            {
                WriteModuleHeader(basicMod);
                Line($"{L("计算机名称", "Computer Name"),-20}: {Val(basic?.ComputerName)}");
                Line($"{L("操作系统", "Operating System"),-20}: {Val(basic?.OsCaption)}");
                Line($"{L("系统版本/Build", "Version / Build"),-20}: {Val(basic?.OsVersion)} / {Val(basic?.OsBuildNumber)}");
                Line($"{L("系统架构", "OS Architecture"),-20}: {Val(basic?.OsArchitecture)}");
                Line($"{L("当前权限", "Execution Privilege"),-20}: {FormatPrivilege(snapshot.Privilege)}");
            }
            else if (num == 2)
            {
                Line($"{L("采集状态", "Status"),-20}: {FormatStatus(basicMod?.Status ?? CollectionItemStatus.NotExecuted)}");
                Line($"{L("处理器名称", "Processor Name"),-20}: {Val(basic?.CpuName)}");
                Line($"{L("核心/逻辑处理器", "Cores / Logical"),-20}: {(basic?.CpuCores?.ToString() ?? L("[未获取到]", "[NotAvailable]"))} / {(basic?.CpuLogicalProcessors?.ToString() ?? L("[未获取到]", "[NotAvailable]"))}");
                Line($"{L("基准频率 (MHz)", "Max Clock (MHz)"),-20}: {(basic?.CpuMaxClockMhz?.ToString() ?? L("[未获取到]", "[NotAvailable]"))}");
            }
            else if (num == 3)
            {
                WriteModuleHeader(gpuMod);
                if (gpuDto is not null)
                {
                    Line($"{L("适配器总数", "Total Adapters"),-20}: {gpuDto.Adapters.Length} ({L("物理/硬件支持", "Physical/Hardware-backed")}={gpuDto.PhysicalAdapterCount}, {L("虚拟适配器", "Virtual")}={gpuDto.VirtualAdapterCount})");
                    int idx = 1;
                    foreach (var g in gpuDto.Adapters)
                    {
                        Line($"  [{L("显卡适配器", "GPU Adapter")} #{idx++}]");
                        Line($"    {L("设备名称", "Device Name"),-18}: {Val(g.Name)}");
                        Line($"    {L("适配器分类", "Adapter Type"),-18}: {(g.IsVirtualAdapter ? L("虚拟显示适配器", "Virtual Display Adapter") : L("物理/硬件显示适配器", "Physical/Hardware Display Adapter"))} ({g.AdapterTypeClassification})");
                        Line($"    {L("厂商", "Manufacturer"),-18}: {Val(g.Manufacturer)}");
                        Line($"    {L("PnP 设备 ID", "PnP Device ID"),-18}: {Val(g.PnpDeviceId)}");
                        Line($"    {L("设备实例路径", "Instance Path"),-18}: {Val(g.DeviceInstancePath)}");
                        Line($"    {L("PCI 标识", "PCI Identifiers"),-18}: VEN={Val(g.PciVendorId)} DEV={Val(g.PciDeviceId)} SUBSYS={Val(g.SubsystemId)} REV={Val(g.RevisionId)}");
                        Line($"    {L("Hardware IDs", "Hardware IDs"),-18}: {(g.HardwareIds.Length > 0 ? string.Join("; ", g.HardwareIds) : L("[未获取到]", "[NotAvailable]"))}");
                        Line($"    {L("Compatible IDs", "Compatible IDs"),-18}: {(g.CompatibleIds.Length > 0 ? string.Join("; ", g.CompatibleIds) : L("[未获取到]", "[NotAvailable]"))}");
                        Line($"    {L("驱动提供商", "Driver Provider"),-18}: {Val(g.DriverProvider)}");
                        Line($"    {L("驱动版本/日期", "Driver Ver / Date"),-18}: {Val(g.DriverVersion)} / {Val(g.DriverDateRaw)}");
                        Line($"    {L("INF 文件", "INF File"),-18}: {Val(g.InfName)}");
                        Line($"    {L("设备状态/加载状态", "Status / Load"),-18}: {Val(g.DeviceStatusRaw)} / {Val(g.DriverLoadState)}");
                        Line($"    {L("问题代码", "Problem Code"),-18}: {(g.ProblemCode.HasValue ? g.ProblemCode.Value.ToString() : L("[未获取到]", "[NotAvailable]"))}");
                    }
                }
                foreach (var note in gpuMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(gpuMod);
            }
            else if (num == 4)
            {
                Line($"{L("采集状态", "Status"),-20}: {FormatStatus(basicMod?.Status ?? CollectionItemStatus.NotExecuted)}");
                Line($"{L("主板厂商/产品", "Baseboard"),-20}: {Val(basic?.BaseboardManufacturer)} / {Val(basic?.BaseboardProduct)}");
                Line($"{L("BIOS 厂商/版本", "BIOS"),-20}: {Val(basic?.BiosManufacturer)} / {Val(basic?.BiosVersion)}");
                Line($"{L("BIOS 日期原文", "BIOS Release Raw"),-20}: {Val(basic?.BiosReleaseDateRaw)}");
            }
            else if (num == 5)
            {
                Line($"{L("采集状态", "Status"),-20}: {FormatStatus(basicMod?.Status ?? CollectionItemStatus.NotExecuted)}");
                var memText = basic?.TotalPhysicalMemoryBytes is ulong bytes
                    ? $"{bytes} Bytes ({bytes / (1024.0 * 1024.0):F0} MiB)"
                    : L("[未获取到]", "[NotAvailable]");
                Line($"{L("物理内存总容量", "Total Memory"),-20}: {memText}");
            }
            else if (num == 6)
            {
                Line(L("--- [06.1] PnP 设备与驱动清单 ---", "--- [06.1] PnP Devices & Drivers Inventory ---"));
                WriteModuleHeader(pnpMod);
                if (pnpDto is not null)
                {
                    Line($"{L("设备统计", "Device Summary"),-20}: {L("总计", "Total")}={pnpDto.TotalCount}, {L("当前在线", "Present")}={pnpDto.PresentCount}, {L("未连接/历史", "NonPresent")}={pnpDto.NonPresentCount}, {L("已禁用(非故障)", "Disabled(NotFault)")}={pnpDto.DisabledCount}, {L("存在问题代码", "WithProblemCode")}={pnpDto.WithProblemCodeCount}, {L("未知状态", "UnknownStatus")}={pnpDto.UnknownStatusCount}");
                    if (pnpDto.CategoryCounts.Count > 0)
                    {
                        var cats = string.Join(", ", pnpDto.CategoryCounts.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}={kv.Value}"));
                        Line($"{L("分类计数", "Category Counts"),-20}: {cats}");
                    }
                    foreach (var d in pnpDto.Devices)
                    {
                        var presenceTag = d.IsPresent switch
                        {
                            true => L("在线", "Present"),
                            false => L("未连接", "NonPresent"),
                            null => L("未知", "Unknown")
                        };
                        var disabledTag = d.IsDisabled ? L(" [已禁用-不视为硬件故障]", " [Disabled-NotHardwareFault]") : string.Empty;
                        Line($"  - [{d.Category}] {Val(d.Name)} | {presenceTag}{disabledTag} | {L("状态", "Status")}={Val(d.DeviceStatusRaw)} | ProblemCode={(d.ProblemCode.HasValue ? d.ProblemCode.Value.ToString() : L("无", "N/A"))}");
                        Line($"      InstanceId={Val(d.DeviceInstanceId)} | Class={Val(d.ClassName)} ({Val(d.ClassGuid)}) | Service={Val(d.Service)}");
                        Line($"      {L("厂商/驱动", "Mfr/Driver")}={Val(d.Manufacturer)} | Provider={Val(d.DriverProvider)} | Ver={Val(d.DriverVersion)} | Date={Val(d.DriverDateRaw)} | INF={Val(d.InfName)}");
                        Line($"      Parent={Val(d.ParentDeviceInstanceId)} | ContainerId={Val(d.ContainerId)} | Location={(d.LocationPaths.Length > 0 ? string.Join("; ", d.LocationPaths) : L("[未获取到]", "[NotAvailable]"))}");
                        if (d.HardwareIds.Length > 0)
                            Line($"      HardwareIds={string.Join("; ", d.HardwareIds)}");
                        if (d.CompatibleIds.Length > 0)
                            Line($"      CompatibleIds={string.Join("; ", d.CompatibleIds)}");
                    }
                }
                foreach (var note in pnpMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(pnpMod);
                Line();

                Line(L("--- [06.2] USB 控制器与设备连接拓扑 ---", "--- [06.2] USB Controllers & Device Topology ---"));
                WriteModuleHeader(usbMod);
                if (usbDto is not null)
                {
                    Line($"{L("拓扑统计", "Topology Summary"),-20}: {L("主控制器", "HostControllers")}={usbDto.HostControllers.Length}, {L("集线器/RootHub", "Hubs")}={usbDto.Hubs.Length}, {L("USB 设备", "UsbDevices")}={usbDto.Devices.Length}, {L("已知父节点", "KnownParent")}={usbDto.NodesWithKnownParent}, {L("未知父节点", "UnknownParent")}={usbDto.NodesWithUnknownParent}");
                    void WriteUsbGroup(string titleZh, string titleEn, IReadOnlyList<UsbNodeInfo> nodes)
                    {
                        Line($"  [{L(titleZh, titleEn)}] ({nodes.Count})");
                        foreach (var u in nodes)
                        {
                            Line($"    - [{u.NodeRole}] {Val(u.Name)} | {L("连接状态", "Conn")}={u.ConnectionState} | {L("状态", "Status")}={Val(u.DeviceStatusRaw)} | ProblemCode={(u.ProblemCode.HasValue ? u.ProblemCode.Value.ToString() : L("无", "N/A"))}");
                            Line($"        InstanceId={Val(u.DeviceInstanceId)} | VID={Val(u.VendorId)} PID={Val(u.ProductId)} Serial={Val(u.SerialNumber)}");
                            Line($"        Manufacturer={Val(u.Manufacturer)} | Parent={Val(u.ParentDeviceInstanceId)} | {L("协议/速度", "Protocol/Speed")}={Val(u.ProtocolOrSpeedInfo)}");
                            Line($"        Location={(u.LocationPaths.Length > 0 ? string.Join("; ", u.LocationPaths) : L("[未获取到]", "[NotAvailable]"))} | {L("拓扑关系", "Topology")}={u.TopologyRelationNote}");
                        }
                    }
                    WriteUsbGroup("USB 主控制器", "USB Host Controllers", usbDto.HostControllers);
                    WriteUsbGroup("USB 根集线器与集线器", "USB Root Hubs & Hubs", usbDto.Hubs);
                    WriteUsbGroup("USB 设备", "USB Devices", usbDto.Devices);
                }
                foreach (var note in usbMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(usbMod);
            }
            else if (num == 8)
            {
                Line(L("--- [08.1] 显示器与显示连接信息 ---", "--- [08.1] Displays & Display Connections ---"));
                WriteModuleHeader(dispMod);
                if (dispDto is not null)
                {
                    Line($"{L("显示器数量", "Display Count"),-20}: {dispDto.Displays.Length} ({L("已连接", "Connected")}={dispDto.ConnectedCount}, {L("虚拟显示器", "Virtual")}={dispDto.VirtualDisplayCount})");
                    int idx = 1;
                    foreach (var m in dispDto.Displays)
                    {
                        Line($"  [{L("显示器", "Display")} #{idx++}] {Val(m.MonitorFriendlyName)} ({Val(m.DisplayDeviceName)})");
                        Line($"    {L("类型/主显示器", "Type / Primary"),-18}: {(m.IsVirtualDisplay ? L("虚拟显示器", "Virtual Display") : L("物理显示器", "Physical Display"))} | {L("主显示器", "Primary")}={BoolText(m.IsPrimary)} | {L("连接状态", "Connected")}={BoolText(m.IsConnected)}");
                        Line($"    {L("当前显示模式", "Current Mode"),-18}: {m.CurrentWidthPx?.ToString() ?? "?"}x{m.CurrentHeightPx?.ToString() ?? "?"} @ {m.RefreshRateHz?.ToString() ?? "?"} Hz | {L("桌面有效分辨率", "Desktop Effective")}={m.DesktopEffectiveWidthPx?.ToString() ?? "?"}x{m.DesktopEffectiveHeightPx?.ToString() ?? "?"} | {L("方向", "Orientation")}={Val(m.Orientation)} | {L("缩放", "Scale")}={(m.ScalePercent.HasValue ? $"{m.ScalePercent}%" : L("[未获取到]", "[NotAvailable]"))}");
                        Line($"    {L("接口/色彩/HDR", "Link / Color / HDR"),-18}: {Val(m.VideoOutputTechnologyRaw)} | {L("色深", "ColorDepth")}={(m.ColorDepthBits.HasValue ? $"{m.ColorDepthBits} bit" : L("[未获取到]", "[NotAvailable]"))} | HDR={Val(m.HdrStatus)}");
                        Line($"    {L("PnP 实例 ID", "PnP Instance ID"),-18}: {Val(m.PnpInstanceId)}");
                        Line($"    {L("EDID 信息", "EDID Descriptor"),-18}: {L("可用性", "Availability")}={m.EdidAvailability} | MfrID={Val(m.EdidManufacturerId)} | ProdID={Val(m.EdidProductId)} | Serial={Val(m.EdidSerialNumber)} | {L("制造日期", "MfgDate")}={(m.EdidManufactureYear.HasValue ? $"{m.EdidManufactureYear}-W{m.EdidManufactureWeek:D2}" : L("[未获取到]", "[NotAvailable]"))}");
                    }
                }
                foreach (var note in dispMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(dispMod);
                Line();

                Line(L("--- [08.2] 音频设备与音频端点 ---", "--- [08.2] Audio Devices & Audio Endpoints ---"));
                WriteModuleHeader(audioMod);
                if (audioDto is not null)
                {
                    Line($"{L("默认播放端点", "Default Playback"),-20}: {Val(audioDto.DefaultPlaybackEndpointName)}");
                    Line($"{L("默认录音端点", "Default Recording"),-20}: {Val(audioDto.DefaultRecordingEndpointName)}");
                    Line($"  [{L("音频控制器与物理设备", "Audio Controllers & Devices")}] ({audioDto.ControllersAndDevices.Length})");
                    foreach (var a in audioDto.ControllersAndDevices)
                    {
                        Line($"    - {Val(a.Name)} | {L("厂商", "Mfr")}={Val(a.Manufacturer)} | {L("状态", "Status")}={Val(a.DeviceStatusRaw)} | ProblemCode={(a.ProblemCode.HasValue ? a.ProblemCode.Value.ToString() : L("无", "N/A"))}");
                        Line($"        InstanceId={Val(a.PnpInstanceId)} | Driver={Val(a.DriverProvider)} {Val(a.DriverVersion)} ({Val(a.DriverDateRaw)}) INF={Val(a.InfName)}");
                    }
                    Line($"  [{L("逻辑音频端点", "Logical Audio Endpoints")}] ({audioDto.Endpoints.Length})");
                    foreach (var ep in audioDto.Endpoints)
                    {
                        var dirText = ep.Direction switch
                        {
                            "Render" => L("播放(Render)", "Render"),
                            "Capture" => L("录音(Capture)", "Capture"),
                            _ => ep.Direction
                        };
                        var defTag = ep.IsDefaultPlayback ? L(" [默认播放]", " [DefaultPlayback]")
                            : ep.IsDefaultRecording ? L(" [默认录音]", " [DefaultRecording]")
                            : string.Empty;
                        var fmt = ep.SampleRateHz.HasValue
                            ? $"{ep.SampleRateHz} Hz / {ep.BitsPerSample} bit / {ep.Channels} ch"
                            : Val(ep.FormatNote);
                        Line($"    - [{dirText}] {Val(ep.FriendlyName)}{defTag} | {L("端点状态", "State")}={ep.EndpointState} | {L("格式", "Format")}={fmt}");
                    }
                }
                foreach (var note in audioMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(audioMod);
            }
            else if (num == 11)
            {
                WriteModuleHeader(powerMod);
                if (powerDto is not null)
                {
                    var acDcText = powerDto.AcDcLineStatus switch
                    {
                        "ACOnline" => L("交流电源已接通 (ACOnline)", "ACOnline"),
                        "DCBattery" => L("电池供电 (DCBattery)", "DCBattery"),
                        _ => L("未知", "Unknown")
                    };
                    var batPresenceText = powerDto.BatteryPresence switch
                    {
                        "Present" => L("存在电池", "Present"),
                        "NotPresent" => L("无电池（不存在）", "NotPresent"),
                        _ => L("未知", "Unknown")
                    };
                    Line($"{L("当前电源计划", "Active Power Plan"),-20}: {Val(powerDto.ActivePowerPlanName)}");
                    Line($"{L("电源计划 GUID", "Power Plan GUID"),-20}: {Val(powerDto.ActivePowerPlanGuid)}");
                    Line($"{L("电源计划状态", "Power Plan Status"),-20}: {powerDto.PowerPlanStatus}");
                    Line($"{L("AC/DC 供电状态", "AC/DC Line Status"),-20}: {acDcText}");
                    Line($"{L("电池存在状态", "Battery Presence"),-20}: {batPresenceText}");
                    int bIdx = 1;
                    foreach (var b in powerDto.Batteries)
                    {
                        Line($"  [{L("电池", "Battery")} #{bIdx++}] {Val(b.Name)}");
                        Line($"    {L("厂商/化学类型", "Mfr / Chemistry"),-18}: {Val(b.Manufacturer)} / {Val(b.Chemistry)}");
                        Line($"    {L("容量 (mWh)", "Capacity (mWh)"),-18}: {L("设计", "Design")}={(b.DesignCapacityMwh?.ToString() ?? L("[未获取到]", "[NotAvailable]"))} | {L("满充", "FullCharged")}={(b.FullChargedCapacityMwh?.ToString() ?? L("[未获取到]", "[NotAvailable]"))} | {L("剩余", "Remaining")}={(b.RemainingCapacityMwh?.ToString() ?? L("[未获取到]", "[NotAvailable]"))}");
                        Line($"    {L("电量/状态/循环", "Pct / State / Cyc"),-18}: {(b.EstimatedChargePercent.HasValue ? $"{b.EstimatedChargePercent}%" : L("[未获取到]", "[NotAvailable]"))} | {Val(b.BatteryStatusRaw)} | {L("循环次数", "CycleCount")}={(b.CycleCount?.ToString() ?? L("[未获取到]", "[NotAvailable]"))}");
                        Line($"    {L("电源适配器信息", "Power Adapter"),-18}: {Val(b.PowerAdapterInfo)}");
                    }
                    foreach (var kv in powerDto.PowerManagementSettings.OrderBy(x => x.Key))
                        Line($"{L("电源设置项", "Power Setting"),-20}: {kv.Key} = {kv.Value}");
                }
                foreach (var note in powerMod?.Notes ?? []) Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(powerMod);
            }
            else if (num == 14)
            {
                Line(L("模块采集汇总:", "Module Execution Summary:"));
                foreach (var mod in snapshot.ModuleResults.OrderBy(m => m.ChapterNumber).ThenBy(m => m.ModuleId, StringComparer.Ordinal))
                {
                    var matchInfo = mod.MatchedCount.HasValue ? $" | MatchedCount={mod.MatchedCount.Value}" : string.Empty;
                    var execStateText = FormatExecutionState(mod.ExecutionState);
                    var modName = isZh ? mod.DisplayNameZh : mod.DisplayNameEn;
                    Line($"  - [Ch{mod.ChapterNumber:D2}] {mod.ModuleId,-24} ({modName}) : {FormatStatus(mod.Status)} | {mod.DurationMs} ms | {FormatDataSource(mod.DataSource)} | {L("执行状态", "ExecutionState")}={execStateText}{matchInfo}");
                    WriteErrors(mod);
                }
            }
            else
            {
                var mod = snapshot.ModuleResults.FirstOrDefault(m => m.ChapterNumber == num);
                WriteModuleHeader(mod);
                if (mod?.MatchedCount is int mc && mod.Status == CollectionItemStatus.Success && mc == 0)
                    Line($"{L("事件匹配", "Matched Events"),-20}: {L("MatchedCount=0（查询成功，未检索到匹配事件，不代表事件未发生）", "MatchedCount=0 (Query succeeded with 0 matching events; does not imply no event occurred)")}");
                foreach (var note in mod?.Notes ?? [])
                    Line($"{L("说明", "Note"),-20}: {FormatNote(note)}");
                WriteErrors(mod);
            }
            Line();
        }

        Line("================================================================================");
        Line(L("报告结束", "End of Report"));
        Line("================================================================================");

        var preamble = Utf8WithBom.GetPreamble();
        var body = Utf8WithBom.GetBytes(sb.ToString());
        var result = new byte[preamble.Length + body.Length];
        Buffer.BlockCopy(preamble, 0, result, 0, preamble.Length);
        Buffer.BlockCopy(body, 0, result, preamble.Length, body.Length);
        return result;
    }

    private static string SanitizeFileToken(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(raw.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "UNKNOWN_HOST" : cleaned;
    }
}
