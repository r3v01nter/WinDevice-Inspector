using System.Text;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Reporting.Txt;

public sealed class BilingualTxtReportGenerator : ITxtReportGenerator
{
    private static readonly Encoding Utf8WithBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: true);

    public static readonly (int Num, string Zh, string En, string Prefix)[] FixedChapters =
    [
        (1,  "计算机基本信息与当前硬件环境", "Computer Overview & Hardware Environment", "SYS"),
        (2,  "CPU 信息", "CPU Information", "CPU"),
        (3,  "GPU 信息", "GPU Information", "GPU"),
        (4,  "主板与 BIOS", "Motherboard & BIOS", "MB"),
        (5,  "内存信息", "Memory Information", "RAM"),
        (6,  "设备管理器与 PnP 设备", "Devices & PnP", "DEV"),
        (7,  "驱动信息", "Drivers", "DRV"),
        (8,  "存储设备与磁盘管理", "Storage & Disk Management", "DISK"),
        (9,  "显示器与音频", "Display & Audio", "DEV"),
        (10, "网络与当前连接", "Network & Current Connections", "NET"),
        (11, "Windows 系统设置", "Windows System Configuration", "WIN"),
        (12, "电源管理", "Power Management", "PWR"),
        (13, "Windows 安全状态", "Windows Security", "SEC"),
        (14, "定向错误与事件记录", "Relevant Errors & Event Records", "EVT"),
        (15, "采集完整性与数据来源", "Collection Coverage & Data Sources", "SYS")
    ];

    public string BuildFileName(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var ts = snapshot.StartedAtLocal.ToString("yyyyMMdd_HHmmss_fff");
        var uniqueToken = (snapshot.ScanId == Guid.Empty ? Guid.NewGuid() : snapshot.ScanId).ToString("N")[..8];

        return language switch
        {
            ReportLanguage.ZhCn => snapshot.ScanMode == ScanMode.Full
                ? $"WDI_全面扫描_{ts}_{uniqueToken}.txt"
                : $"WDI_专项扫描_{ts}_{uniqueToken}.txt",
            ReportLanguage.EnUs => snapshot.ScanMode == ScanMode.Full
                ? $"WDI_FullScan_{ts}_{uniqueToken}.txt"
                : $"WDI_TargetedScan_{ts}_{uniqueToken}.txt",
            _ => snapshot.ScanMode == ScanMode.Full
                ? $"WDI_FullScan_全面扫描_{ts}_{uniqueToken}.txt"
                : $"WDI_TargetedScan_专项扫描_{ts}_{uniqueToken}.txt"
        };
    }

    public byte[] GenerateUtf8BomCrlfBytes(DiagnosticScanSnapshot snapshot, ReportLanguage language)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var sb = new StringBuilder(32768);
        bool isBilingual = language == ReportLanguage.BilingualZhEn;
        bool isZh = language == ReportLanguage.ZhCn;
        string L(string zh, string en) => isBilingual ? $"{zh} | {en}" : (isZh ? zh : en);
        string Val(string? s) => string.IsNullOrWhiteSpace(s)
            ? (isBilingual ? "[未获取到 | NotAvailable]" : (isZh ? "[未获取到]" : "[NotAvailable]"))
            : SanitizeSingleLine(s);
        string BoolText(bool? b) => b switch { true => L("是", "Yes"), false => L("否", "No"), null => Val(null) };

        static string SanitizeSingleLine(string raw) =>
            raw.Contains('\r') || raw.Contains('\n')
                ? raw.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ')
                : raw;

        int currentChapter = 0;
        var chapterMissingTokens = new int[16];
        var chapterMissingLines = new int[16];
        var chapterNaTokens = new int[16];
        var chapterUnknownTokens = new int[16];
        var chapterEmptyListTokens = new int[16];
        string missingMarker = isZh || isBilingual ? "[未获取到" : "[NotAvailable]";

        static int CountToken(string source, string token)
        {
            int count = 0, pos = 0;
            while ((pos = source.IndexOf(token, pos, StringComparison.Ordinal)) >= 0)
            {
                count++;
                pos += token.Length;
            }
            return count;
        }

        void Line(string text = "")
        {
            if (currentChapter is >= 1 and <= 14 && !string.IsNullOrEmpty(text))
            {
                int phHits = CountToken(text, missingMarker);
                int naHits = CountToken(text, "=N/A") + CountToken(text, " N/A");
                int unkHits = text.Contains("=Unknown", StringComparison.Ordinal) || text.Contains(" Unknown", StringComparison.Ordinal)
                    ? System.Text.RegularExpressions.Regex.Matches(text, @"(?<![A-Za-z])Unknown(?![A-Za-z])").Count
                    : 0;
                int emptyListHits = CountToken(text, "=[]");
                if (phHits > 0) chapterMissingTokens[currentChapter] += phHits;
                if (naHits > 0) chapterNaTokens[currentChapter] += naHits;
                if (unkHits > 0) chapterUnknownTokens[currentChapter] += unkHits;
                if (emptyListHits > 0) chapterEmptyListTokens[currentChapter] += emptyListHits;
                if (phHits + naHits + unkHits + emptyListHits > 0)
                    chapterMissingLines[currentChapter]++;
            }
            sb.Append(text).Append("\r\n");
        }

        string FormatStatus(CollectionItemStatus st) => st switch
        {
            CollectionItemStatus.Success => L("成功", "Success"),
            CollectionItemStatus.Partial => L("部分成功", "Partial"),
            CollectionItemStatus.PermissionDenied => L("权限不足", "PermissionDenied"),
            CollectionItemStatus.Unsupported => L("不支持", "Unsupported"),
            CollectionItemStatus.Unavailable => L("不可获取", "Unavailable"),
            CollectionItemStatus.Failed => L("查询失败", "Failed"),
            CollectionItemStatus.NotFound => L("未找到/不存在", "NotFound"),
            CollectionItemStatus.NotRun => L("未执行/跳过", "NotRun/Skipped"),
            _ => st.ToString()
        };

        void WriteMultiline(string prefix, string? rawText)
        {
            if (string.IsNullOrEmpty(rawText)) { Line($"{prefix}{Val(null)}"); return; }
            var normalized = rawText.Replace("\r\n", "\n").Replace("\r", "\n");
            var parts = normalized.Split('\n');
            Line($"{prefix}{parts[0]}");
            for (int i = 1; i < parts.Length; i++)
                Line($"      | {parts[i]}");
        }

        var basic = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var gpu = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<GpuSnapshotDto>().FirstOrDefault();
        var pnp = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<PnpDevicesSnapshotDto>().FirstOrDefault();
        var usb = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<UsbTopologySnapshotDto>().FirstOrDefault();
        var drv = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<DriverSnapshotDto>().FirstOrDefault();
        var storage = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
        var disp = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<DisplaySnapshotDto>().FirstOrDefault();
        var aud = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<AudioSnapshotDto>().FirstOrDefault();
        var net = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<NetworkSnapshotDto>().FirstOrDefault();
        var winSys = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSystemSnapshotDto>().FirstOrDefault();
        var pwr = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<PowerAndBatterySnapshotDto>().FirstOrDefault();
        var sec = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<WindowsSecuritySnapshotDto>().FirstOrDefault();
        var evts = snapshot.ModuleResults.Select(r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();

        var elev = snapshot.ElevationSummary ?? ElevationAttemptSummary.Unknown(snapshot.Privilege);
        var reg = snapshot.ObjectIds;
        var inspSummary = InspectionSummaryBuilder.Build(snapshot);

        // ===================== Header & TOC / Ctrl+F Index =====================
        Line($"{L("隐私提醒", "Privacy Warning")}: {L("本文件为原始未脱敏报告，含真实设备标识/网络地址/路径，请勿直接对外分享。", "Raw unredacted report containing real device identifiers, network addresses, and paths. Do NOT share directly.")}");
        Line("================================================================================");
        Line($"WinDevice-Inspector | {L("Windows 设备诊断与报告导出", "Windows Device Diagnostic Report")}");
        Line($"FormatVersion: WDI-TXT-15CH-v2 | Encoding: UTF-8 BOM | LineEnding: CRLF");
        Line($"{L("扫描会话 ID", "ScanId")}: {snapshot.ScanId:D}");
        Line($"{L("扫描模式", "ScanMode")}: {snapshot.ScanMode}{(string.IsNullOrWhiteSpace(snapshot.TierName) ? "" : $" (Tier={snapshot.TierName})")}");
        Line($"{L("软件版本", "SoftwareVersion")}: {snapshot.SoftwareVersion}");
        Line($"{L("计算机名称", "Computer Name")}: {snapshot.ComputerName}");
        Line($"{L("开始时间 (本地)", "Started (Local)")}: {snapshot.StartedAtLocal:yyyy-MM-dd HH:mm:ss.fff zzz} ({snapshot.TimeZoneId})");
        Line($"{L("结束时间 (本地)", "Ended (Local)")}: {snapshot.EndedAtLocal:yyyy-MM-dd HH:mm:ss.fff zzz} | {L("总耗时", "DurationMs")}: {snapshot.DurationMs} ms");
        var stageTimings = snapshot.StageTimings;
        Line($"TimingsMs: Startup={(stageTimings?.StartupMs?.ToString() ?? "N/A")} | Elevation={(stageTimings?.ElevationMs?.ToString() ?? "N/A")} | Collection={(stageTimings?.CollectionMs?.ToString() ?? snapshot.DurationMs.ToString())} | Save={(stageTimings?.SaveMs?.ToString() ?? "N/A")}");
        Line($"{L("执行权限", "Privilege")}: {snapshot.Privilege}");
        Line($"{L("UAC 提权状态", "UAC Elevation")}: {elev.StatusName} (UacDeclined={elev.UacDeclined})");
        Line($"{L("便携根目录", "PortableRoot")}: {snapshot.PortableRoot}");
        Line($"{L("原则声明", "Principle")}: {L("仅采集真实事实，只读无修改；缺失/受限/不支持均如实标注，绝不猜测。", "Read-only factual collection; missing/denied/unsupported fields are marked honestly without guessing.")}");
        Line("================================================================================");
        Line();
        Line($"[TOC] {L("固定 15 章目录索引（支持 Ctrl+F 搜索 [01]~[15] 或对象前缀）", "Fixed 15-Chapter Index (Ctrl+F [01]~[15] or Object IDs)")}");
        foreach (var (num, zh, en, pref) in FixedChapters)
            Line($"  [{num:D2}] {L(zh, en)}  (Prefix: {pref})");
        Line();

        // ===================== [01] Overview =====================
        currentChapter = 1;
        WriteChapterHeader(Line, 1, L);
        var sysId = reg?.FindByIdentity("SYS", $"host:{snapshot.ComputerName}") ?? "SYS-01";
        Line($"  ObjectId: {sysId}");
        Line($"  {L("计算机名", "ComputerName")}: {Val(basic?.ComputerName ?? snapshot.ComputerName)}");
        Line($"  {L("操作系统", "OS")}: {Val(basic?.OsCaption)} | Version={Val(basic?.OsVersion)} | Build={Val(basic?.OsBuildNumber)} | Arch={Val(basic?.OsArchitecture)}");
        Line($"  {L("启动时间", "LastBootUpTime")}: {Val(FormatDmtfDate(basic?.LastBootUpTimeRaw))} | {L("运行时间", "Uptime")}: {Val(basic?.UptimeText)}");
        Line($"  {L("处理器摘要", "CPU Summary")}: {Val(basic?.CpuName)} ({basic?.CpuCores?.ToString() ?? "?"}C/{basic?.CpuLogicalProcessors?.ToString() ?? "?"}T) -> [02]");
        Line($"  {L("显卡摘要", "GPU Summary")}: Physical={gpu?.PhysicalAdapterCount ?? 0}, Virtual={gpu?.VirtualAdapterCount ?? 0} -> [03]");
        Line($"  {L("主板/BIOS 摘要", "Motherboard/BIOS Summary")}: {Val(basic?.BaseboardManufacturer)} {Val(basic?.BaseboardProduct)} | Firmware={Val(basic?.FirmwareType)} -> [04]");
        Line($"  {L("内存摘要", "Memory Summary")}: TotalBytes={basic?.TotalPhysicalMemoryBytes?.ToString() ?? Val(null)} | DIMMs={basic?.MemoryModules.Length ?? 0} -> [05]");
        Line($"  {L("PnP/驱动摘要", "PnP/Drivers Summary")}: PnP={pnp?.TotalCount ?? 0} -> [06] | Drivers={drv?.Drivers.Length ?? 0} -> [07]");
        if (usb is not null)
            Line($"  {L("USB 摘要", "USB Summary")}: Controllers={usb.HostControllers.Length}, Hubs={usb.Hubs.Length}, Devices={usb.Devices.Length}, Ports={usb.Ports.Length} -> [06]");
        Line($"  {L("存储摘要", "Storage Summary")}: Disks={storage?.PhysicalDisks.Length ?? 0}, Volumes={storage?.Volumes.Length ?? 0} -> [08]");
        Line($"  {L("显示/音频摘要", "Display/Audio Summary")}: Displays={disp?.Displays.Length ?? 0}, AudioEndpoints={aud?.Endpoints.Length ?? 0} -> [09]");
        Line($"  {L("网络/VPN 摘要", "Network/VPN Summary")}: Adapters={net?.Adapters.Length ?? 0}, ActiveVPN={net?.VpnConnections.Length ?? 0} -> [10]");
        Line($"  {L("电源/安全摘要", "Power/Security Summary")}: PowerPlan={Val(pwr?.ActivePowerPlanName)} -> [12] | SecureBoot={BoolText(sec?.SecureBootEnabled)}, TPM={BoolText(sec?.TpmEnabled)} -> [13]");
        Line($"  {L("芯片组/蓝牙摘要", "Chipset/Bluetooth Summary")}: Chipset={Val(basic?.ChipsetSummary)} | Bluetooth={Val(basic?.BluetoothSummary)}");
        Line($"  {L("UAC 权限降级记录", "UAC Elevation Record")}: Status={elev.StatusName} | IsElevated={elev.IsElevated} | UacDeclined={elev.UacDeclined} | Error={Val(elev.ErrorMessage)}");
        Line();

        // ===================== [02] CPU =====================
        currentChapter = 2;
        WriteChapterHeader(Line, 2, L);
        Line($"  ObjectId: {(basic?.CpuName is not null ? reg?.FindByIdentity("CPU", $"cpu:{basic.CpuName}") ?? "CPU-01" : "CPU-01")}");
        Line($"  {L("处理器型号", "CPU Name")}: {Val(basic?.CpuName)}");
        Line($"  {L("制造商/架构/插槽", "Manufacturer/Arch/Socket")}: {Val(basic?.CpuManufacturer)} | {Val(basic?.CpuArchitecture)} | {Val(basic?.CpuSocket)}");
        Line($"  {L("物理核心/逻辑处理器", "Cores/Logical")}: {basic?.CpuCores?.ToString() ?? Val(null)} / {basic?.CpuLogicalProcessors?.ToString() ?? Val(null)}");
        Line($"  {L("标称最大时钟 (MHz)", "Nominal Max Clock (MHz)")}: {basic?.CpuMaxClockMhz?.ToString() ?? Val(null)}");
        Line($"  {L("范围限制", "Scope Note")}: {L(inspSummary.SensorLimitationNoteZh, inspSummary.SensorLimitationNoteEn)} (Status={inspSummary.SensorFeasibilityStatus})");
        Line();

        // ===================== [03] GPU =====================
        currentChapter = 3;
        WriteChapterHeader(Line, 3, L);
        if (gpu is null || gpu.Adapters.IsEmpty)
            Line($"  {L("无已采集显卡数据（详见第 [15] 章状态）。", "No GPU data collected (see Chapter [15]).")}");
        else
        {
            for (int i = 0; i < gpu.Adapters.Length; i++)
            {
                var a = gpu.Adapters[i];
                var oid = reg?.FindByIdentity("GPU", $"gpu:{a.PnpDeviceId ?? a.Name ?? i.ToString()}") ?? $"GPU-{i + 1:D2}";
                Line($"  [{oid}] {Val(a.Name)} | Type={a.AdapterTypeClassification} | Manufacturer={Val(a.Manufacturer)}");
                Line($"      PCI: VID={Val(a.PciVendorId)} PID={Val(a.PciDeviceId)} Subsys={Val(a.SubsystemId)} Rev={Val(a.RevisionId)}{(string.IsNullOrWhiteSpace(a.PcieLinkSummary) ? string.Empty : $" | {a.PcieLinkSummary}")} | PnP={Val(a.PnpDeviceId)}");
                if (!string.IsNullOrWhiteSpace(a.VideoProcessor) || a.AdapterRamBytes.HasValue)
                    Line($"      GPU Specs: VideoProcessor={Val(a.VideoProcessor)} | DAC={Val(a.AdapterDacType)} | VRAMBytes={a.AdapterRamBytes?.ToString() ?? Val(null)}");
                Line($"      Driver: Provider={Val(a.DriverProvider)} Ver={Val(a.DriverVersion)} Date={Val(FormatDmtfDate(a.DriverDateRaw))} INF={Val(a.InfName)} | Status={Val(a.DeviceStatusRaw)} ProblemCode={a.ProblemCode?.ToString() ?? "None"}");
            }
        }
        Line();

        // ===================== [04] Motherboard & BIOS =====================
        currentChapter = 4;
        WriteChapterHeader(Line, 4, L);
        Line($"  ObjectId: MB-01");
        Line($"  {L("整机厂商/型号", "System")}: {Val(basic?.SystemManufacturer)} | {Val(basic?.SystemModel)}");
        Line($"  {L("主板厂商/型号/版本", "Baseboard")}: {Val(basic?.BaseboardManufacturer)} | {Val(basic?.BaseboardProduct)} | Ver={Val(basic?.BaseboardVersion)}");
        Line($"  {L("主板序列号", "Baseboard Serial")}: {Val(basic?.BaseboardSerialNumber)}");
        Line($"  {L("BIOS/UEFI 厂商/版本/日期", "BIOS/UEFI")}: {Val(basic?.BiosManufacturer)} | {Val(basic?.BiosVersion)} | Date={Val(FormatDmtfDate(basic?.BiosReleaseDateRaw))} | FirmwareMode={Val(basic?.FirmwareType)}");
        Line($"  {L("BIOS 序列号", "BIOS Serial")}: {Val(basic?.BiosSerialNumber)}");
        if (basic is not null && !basic.ExpansionSlots.IsDefaultOrEmpty)
        {
            Line($"  --- {L("PCIe/扩展插槽 (SMBIOS Type 9 — 固件表可能不完整或不准确)", "Expansion Slots (SMBIOS Type 9 — firmware table may be incomplete or inaccurate)")} ---");
            foreach (var sl in basic.ExpansionSlots)
                Line($"  [SLOT] {Val(sl.SlotDesignation)} | Type={Val(sl.SlotType)} Width={Val(sl.DataBusWidth)} Usage={Val(sl.CurrentUsage)} Length={Val(sl.SlotLength)} Addr={Val(sl.BusAddress)} | Note={sl.ReliabilityNote}");
        }
        if (!inspSummary.FirmwareItems.IsDefaultOrEmpty)
        {
            Line($"  --- {L("固件与关键驱动版本一览", "Firmware & Key Driver Summary")} ---");
            foreach (var fw in inspSummary.FirmwareItems)
                Line($"  [FW:{fw.Category}] {fw.Component} = {fw.Version} (Source={fw.Source})");
        }
        Line();

        // ===================== [05] Memory =====================
        currentChapter = 5;
        WriteChapterHeader(Line, 5, L);
        Line($"  {L("总物理内存 (Bytes)", "Total Physical Memory (Bytes)")}: {basic?.TotalPhysicalMemoryBytes?.ToString() ?? Val(null)} | {L("可用内存 (Bytes)", "Available (Bytes)")}: {basic?.AvailablePhysicalMemoryBytes?.ToString() ?? Val(null)} | {L("插槽数", "Slots")}: {basic?.MemorySlotCount?.ToString() ?? Val(null)}");
        if (basic is null || basic.MemoryModules.IsEmpty)
            Line($"  {L("DIMM 明细不可获取或未采集。", "DIMM details unavailable or not collected.")}");
        else
        {
            for (int i = 0; i < basic.MemoryModules.Length; i++)
            {
                var d = basic.MemoryModules[i];
                Line($"  [RAM-{i + 1:D2}] Slot={Val(d.DeviceLocator)} Bank={Val(d.BankLabel)} | CapacityBytes={d.CapacityBytes?.ToString() ?? Val(null)} | SpeedMHz={d.ConfiguredClockSpeedMhz?.ToString() ?? d.SpeedMhz?.ToString() ?? Val(null)} | Type={Val(d.MemoryTypeLabel)} Form={Val(d.FormFactorLabel)} VoltageMv={d.ConfiguredVoltageMv?.ToString() ?? Val(null)} | Mfg={Val(d.Manufacturer)} | Part={Val(d.PartNumber)} | Serial={Val(d.SerialNumber)}");
            }
        }
        if (basic is not null && !basic.EmptyMemorySlots.IsDefaultOrEmpty)
        {
            foreach (var es in basic.EmptyMemorySlots)
                Line($"  [RAM-EMPTY] Slot={Val(es.DeviceLocator)} Bank={Val(es.BankLabel)} | Status=Empty | Type={Val(es.MemoryTypeLabel)}");
        }
        Line();

        // ===================== [06] Devices & PnP (+ USB) =====================
        currentChapter = 6;
        WriteChapterHeader(Line, 6, L);
        if (pnp is not null)
        {
            Line($"  {L("PnP 统计", "PnP Summary")}: Total={pnp.TotalCount} Present={pnp.PresentCount} NonPresent={pnp.NonPresentCount} Disabled={pnp.DisabledCount} Problem={pnp.WithProblemCodeCount} UnknownStatus={pnp.UnknownStatusCount}");
            foreach (var d in pnp.Devices)
            {
                var devId = reg?.FindByIdentity("DEV", d.DeviceInstanceId ?? d.Name ?? "") ?? "DEV-????";
                Line($"  [{devId}] {Val(d.Name)} | Category={d.Category} | Class={Val(d.ClassName)} | Present={BoolText(d.IsPresent)} Disabled={d.IsDisabled} ProblemCode={d.ProblemCode?.ToString() ?? "None"}{(string.IsNullOrWhiteSpace(d.PcieLinkSummary) ? string.Empty : $" | {d.PcieLinkSummary}")}");
                Line($"      InstanceId={Val(d.DeviceInstanceId)} | Parent={Val(d.ParentDeviceInstanceId)} | Service={Val(d.Service)}");
            }
        }
        if (usb is not null)
        {
            Line($"  --- {L("USB 拓扑", "USB Topology")} (HostControllers={usb.HostControllers.Length}, Hubs={usb.Hubs.Length}, Devices={usb.Devices.Length}, Ports={usb.Ports.Length}, KnownParent={usb.NodesWithKnownParent}, UnknownParent={usb.NodesWithUnknownParent}) ---");
            Line($"  [USB4] Status={usb.Usb4SupportNote}");
            foreach (var u in usb.HostControllers.Concat(usb.Hubs).Concat(usb.Devices))
            {
                var uid = reg?.FindByIdentity("DEV", u.DeviceInstanceId ?? u.Name ?? "", "USB") ?? "DEV-USB-????";
                var indent = u.NodeRole switch { "HostController" => "  ", "RootHub" => "    ", "Hub" => "      ", _ => "        " };
                var locText = u.LocationPaths.IsDefaultOrEmpty ? "" : $" | Loc=[{string.Join("; ", u.LocationPaths)}]";
                var protoText = string.IsNullOrWhiteSpace(u.ProtocolOrSpeedInfo) ? "" : $" | Desc={u.ProtocolOrSpeedInfo}";
                Line($"{indent}[{uid}] [{u.NodeRole}] {Val(u.Name)} | VID={Val(u.VendorId)} PID={Val(u.ProductId)} | Serial={Val(u.SerialNumber)}({u.SerialSource ?? "None"}) | State={u.ConnectionState} | InstanceId={Val(u.DeviceInstanceId)} | Parent={Val(u.ParentDeviceInstanceId)}{locText}{protoText} | ProblemCode={u.ProblemCode?.ToString() ?? "None"}");
            }
            if (!usb.Ports.IsDefaultOrEmpty)
            {
                Line($"  --- {L("USB 静态端口清单（稳定排序；空口不判定好坏；物理位置不自动识别）", "USB Static Port Table (stable order; empty ports carry no health verdict; physical location not inferred)")} ---");
                foreach (var p in usb.Ports.OrderBy(static x => x.HubInstanceId, StringComparer.OrdinalIgnoreCase).ThenBy(static x => x.PortIndex))
                {
                    var loc = p.LocationPaths.IsDefaultOrEmpty ? "-" : string.Join("; ", p.LocationPaths);
                    var comp = string.IsNullOrWhiteSpace(p.CompanionPortNote) ? "" : $" | {p.CompanionPortNote}";
                    var down = string.IsNullOrWhiteSpace(p.LinkDowngradeNote) ? "" : $" | DOWNGRADE={p.LinkDowngradeNote}";
                    var err = string.IsNullOrWhiteSpace(p.ErrorDetail) ? "" : $" | Err={p.ErrorDetail}";
                    Line($"    [USB-PORT] Hub={p.HubInstanceId} Port={p.PortIndex:D2} | Status={p.ConnectionStatus} | Speed={p.NegotiatedSpeedTier} ({p.SpeedSource}) | VID={Val(p.VendorId)} PID={Val(p.ProductId)} | Dev={Val(p.DeviceName)} | Serial={Val(p.SerialNumber)} | Loc={loc} | ProblemCode={p.ProblemCode?.ToString() ?? "None"}{comp}{down}{err}");
                }
            }
            foreach (var w in usb.HubEnumerationWarnings)
                Line($"    [USB-WARN] {w}");
        }
        Line();

        // ===================== [07] Drivers =====================
        currentChapter = 7;
        WriteChapterHeader(Line, 7, L);
        if (drv is null || drv.Drivers.IsEmpty)
            Line($"  {L("无独立驱动清单数据（详见第 [15] 章状态）。", "No driver inventory data (see Chapter [15]).")}");
        else
        {
            Line($"  {L("驱动签名统计", "Signature Summary")}: Total={drv.Drivers.Length} Signed={drv.SignedCount} Unsigned={drv.UnsignedCount} Unknown={drv.UnknownSignatureCount}");
            var ageSum = inspSummary.DriverAges;
            Line($"  {L("驱动账龄分桶", "Driver Age Buckets")}: <1y={ageSum.Under1Year} | 1-3y={ageSum.OneToThreeYears} | 3-5y={ageSum.ThreeToFiveYears} | >5y={ageSum.OverFiveYears} | UnknownDate={ageSum.UnknownDate}");
            foreach (var oldDrv in ageSum.OldestDrivers)
                Line($"    [DRV-OLD] {oldDrv.DriverDateUtc:yyyy-MM-dd} ({oldDrv.AgeYears:F1}y) | {oldDrv.DeviceName} | {oldDrv.Provider} | Ver={oldDrv.Version}");
            for (int i = 0; i < drv.Drivers.Length; i++)
            {
                var d = drv.Drivers[i];
                var drvId = reg?.FindByIdentity("DRV", $"drv:{d.DeviceInstanceId ?? d.InfName ?? d.DeviceName ?? i.ToString()}") ?? $"DRV-{i + 1:D4}";
                var devRef = !string.IsNullOrWhiteSpace(d.DeviceInstanceId) ? reg?.FindByIdentity("DEV", d.DeviceInstanceId) : null;
                Line($"  [{drvId}] {Val(d.DeviceName)} (Ref: {devRef ?? "N/A"}) | Provider={Val(d.DriverProvider)} | Ver={Val(d.DriverVersion)} | Date={Val(FormatDmtfDate(d.DriverDateRaw))} | INF={Val(d.InfName)} | Signed={BoolText(d.IsSigned)} | Signer={Val(d.Signer)}");
            }
        }
        Line();

        // ===================== [08] Storage & Disk Management =====================
        currentChapter = 8;
        WriteChapterHeader(Line, 8, L);
        if (storage is null)
            Line($"  {L("无存储数据（详见第 [15] 章状态）。", "No storage data (see Chapter [15]).")}");
        else
        {
            foreach (var d in storage.PhysicalDisks)
            {
                var did = reg?.FindByIdentity("DISK", $"disk:{d.DiskNumber?.ToString() ?? d.SerialNumber ?? d.Model ?? ""}") ?? "DISK-??";
                Line($"  [{did}] Disk #{d.DiskNumber} {Val(d.Model ?? d.FriendlyName)} | Bus={Val(d.BusType)} Media={Val(d.MediaType)} Style={Val(d.PartitionStyle)} SizeBytes={d.SizeBytes?.ToString() ?? Val(null)} | Serial={Val(d.SerialNumber)} | Fw={Val(d.FirmwareVersion)}");
                Line($"      Status4Layer: WinOp={Val(d.WindowsDiskOperationalStatus)} | DeviceHealth={Val(d.DeviceReportedHealth)} | RefCategory={Val(d.SoftwareReferenceCategory)} | DriveLetters={Val(d.DriveLetters)} | SMART={FormatStatus(d.Smart.CollectionStatus)} ({d.Smart.CalibrationType}) Health%={d.Smart.HealthPercent?.ToString() ?? "N/A"} TempC={d.Smart.TemperatureCelsiusDeviceReported?.ToString() ?? "N/A"} Wear%={d.Smart.WearPercentDeviceReported?.ToString() ?? "N/A"} POH={d.Smart.PowerOnHours?.ToString() ?? "N/A"} PowerCycles={d.Smart.PowerCycles?.ToString() ?? "N/A"} HostReadsGB={(d.Smart.HostReadsGb.HasValue ? $"{d.Smart.HostReadsGb.Value:F1}" : "N/A")} HostWritesGB={(d.Smart.HostWritesGb.HasValue ? $"{d.Smart.HostWritesGb.Value:F1}" : "N/A")} Source={Val(d.Smart.SmartSource)} Note={Val(d.Smart.LimitationNote)}");
                if (!d.Smart.Attributes.IsEmpty)
                {
                    foreach (var attr in d.Smart.Attributes)
                        Line($"        [SMART:{attr.IdHex}] {attr.Name} | Cur={attr.Current?.ToString() ?? "-"} Worst={attr.Worst?.ToString() ?? "-"} Thresh={attr.Threshold?.ToString() ?? "-"} | Raw={attr.RawValueText} | Status={attr.Status}");
                }
            }
            foreach (var p in storage.Partitions)
                Line($"  [DISK-P] Disk #{p.DiskNumber} Part #{p.PartitionNumber} | Drive={Val(p.DriveLetter)} | Type={Val(p.PartitionTypeLabel)} | SizeBytes={p.SizeBytes?.ToString() ?? Val(null)} | Hidden={BoolText(p.IsHidden)} Boot={BoolText(p.IsBoot)} System={BoolText(p.IsSystem)}");
            foreach (var v in storage.Volumes)
            {
                var freePct = (v.SizeBytes is > 0 && v.SizeRemainingBytes.HasValue)
                    ? $"{Math.Round(100.0 * v.SizeRemainingBytes.Value / v.SizeBytes.Value, 1):F1}%"
                    : "N/A";
                var dirtyText = v.IsDirty.HasValue ? (v.IsDirty.Value ? "DIRTY" : "Clean") : "Unknown";
                var driveLabel = !string.IsNullOrWhiteSpace(v.DriveLetter)
                    ? v.DriveLetter
                    : (!string.IsNullOrWhiteSpace(v.VolumePath) ? $"(NoLetter) {v.VolumePath}" : Val(null));
                Line($"  [DISK-V] Drive={driveLabel} Label={Val(v.FileSystemLabel)} FS={Val(v.FileSystemType)} | Mount={Val(v.VolumeMountState)} Access={Val(v.FileSystemAccessState)} Health={Val(v.HealthStatus)} Dirty={dirtyText} | Size={v.SizeBytes?.ToString() ?? Val(null)} Free={v.SizeRemainingBytes?.ToString() ?? Val(null)} ({freePct})");
            }
            foreach (var b in storage.BitLockerVolumes)
                Line($"  [BitLocker] Drive={Val(b.DriveLetterOrPath)} | QueryStatus={FormatStatus(b.QueryStatus)} | Protection={Val(b.ProtectionStatus)} Conversion={Val(b.ConversionStatus)} Lock={Val(b.LockStatus)} | {Val(b.Note)}");
            foreach (var note in storage.UnallocatedSpaceNotes)
                Line($"  [Unallocated] {note}");
            Line($"  [EmptySlotsNote] {L(inspSummary.EmptyStoragePortNoteZh, inspSummary.EmptyStoragePortNoteEn)}");
        }
        Line();

        // ===================== [09] Display & Audio =====================
        currentChapter = 9;
        WriteChapterHeader(Line, 9, L);
        if (disp is not null)
        {
            Line($"  --- {L("显示器", "Displays")} (Total={disp.Displays.Length}, Connected={disp.ConnectedCount}, Virtual={disp.VirtualDisplayCount}) ---");
            foreach (var d in disp.Displays)
            {
                var oid = reg?.FindByIdentity("DEV", $"dsp:{d.PnpInstanceId ?? d.DisplayDeviceName ?? ""}", "DSP") ?? "DEV-DSP-??";
                var scaleText = d.ScalePercent.HasValue ? $"{d.ScalePercent.Value}%" : Val(null);
                Line($"  [{oid}] {Val(d.MonitorFriendlyName ?? d.DisplayDeviceName)} | Connected={BoolText(d.IsConnected)} Primary={d.IsPrimary} Virtual={d.IsVirtualDisplay} | {d.CurrentWidthPx}x{d.CurrentHeightPx}@{d.RefreshRateHz}Hz Scale={scaleText} | Output={Val(d.VideoOutputTechnologyRaw)} | EDID={d.EdidAvailability} HDR={Val(d.HdrStatus)}");
            }
        }
        if (aud is not null)
        {
            Line($"  --- {L("音频", "Audio")} (Controllers={aud.ControllersAndDevices.Length}, Endpoints={aud.Endpoints.Length}, DefaultPlayback={Val(aud.DefaultPlaybackEndpointName)}, DefaultRecording={Val(aud.DefaultRecordingEndpointName)}) ---");
            foreach (var e in aud.Endpoints)
            {
                var oid = reg?.FindByIdentity("DEV", $"aud:{e.EndpointId ?? e.FriendlyName ?? ""}", "AUD") ?? "DEV-AUD-??";
                var fmtText = e.SampleRateHz.HasValue ? $"{e.SampleRateHz}Hz/{e.BitsPerSample ?? 16}bit/{e.Channels ?? 2}ch" : Val(e.FormatNote);
                var busText = string.IsNullOrWhiteSpace(e.ConnectionBusType) ? "" : $" Bus={e.ConnectionBusType}";
                var commRole = (e.IsDefaultCommunicationsPlayback, e.IsDefaultCommunicationsRecording) switch
                {
                    (true, true) => "Play+Rec",
                    (true, false) => "Play",
                    (false, true) => "Rec",
                    _ => null
                };
                var commText = commRole is not null ? $" DefaultComm={commRole}" : "";
                Line($"  [{oid}] [{e.Direction}] {Val(e.FriendlyName)} | State={e.EndpointState} | DefaultPlay={e.IsDefaultPlayback} DefaultRec={e.IsDefaultRecording}{commText} | Format={fmtText}{busText}");
            }
        }
        Line();

        // ===================== [10] Network & Current Connections =====================
        currentChapter = 10;
        WriteChapterHeader(Line, 10, L);
        if (net is null)
            Line($"  {L("无网络数据（详见第 [15] 章状态）。", "No network data (see Chapter [15]).")}");
        else
        {
            foreach (var a in net.Adapters)
            {
                var nid = reg?.FindByIdentity("NET", $"nic:{a.InterfaceIndex?.ToString() ?? a.Name ?? ""}") ?? "NET-??";
                var mtuText = a.Mtu is > 0 ? a.Mtu.Value.ToString() : "N/A";
                Line($"  [{nid}] {Val(a.Name)} ({Val(a.Description)}) | Type={Val(a.InterfaceType)} Status={Val(a.OperationalStatus)} MAC={Val(a.MacAddress)} DHCP={BoolText(a.DhcpEnabled)} MTU={mtuText} Category={Val(a.NetworkCategory)}");
                if (!string.IsNullOrWhiteSpace(a.Manufacturer) || !string.IsNullOrWhiteSpace(a.DriverVersion))
                    Line($"      Driver: Manufacturer={Val(a.Manufacturer)} Version={Val(a.DriverVersion)} Date={Val(FormatDmtfDate(a.DriverDateRaw))}");
                if (!string.IsNullOrWhiteSpace(a.WlanSsid))
                    Line($"      WLAN: SSID={a.WlanSsid} BSSID={Val(a.WlanBssid)} Protocol={Val(a.WlanProtocol)} Security={Val(a.WlanSecurity)} Band={Val(a.WlanBandChannel)} Rate(Rx/Tx)={a.WlanRxMbps?.ToString() ?? "?"}/{a.WlanTxMbps?.ToString() ?? "?"} Mbps Signal={a.WlanSignalPercent?.ToString() ?? "?"}%");
                Line($"      IPv4=[{string.Join(", ", a.Ipv4Addresses)}] | IPv6=[{string.Join(", ", a.Ipv6Addresses)}] | GW=[{string.Join(", ", a.Gateways)}] | DNS=[{string.Join(", ", a.DnsServers)}]");
                if (!a.Bindings.IsEmpty)
                    Line($"      Bindings({a.Bindings.Length}): {string.Join("; ", a.Bindings.Select(b => $"{b.DisplayName}[{(b.Enabled ? "ON" : "OFF")}]"))}");
                if (!a.AdvancedProperties.IsEmpty)
                    Line($"      Advanced({a.AdvancedProperties.Length}): {string.Join("; ", a.AdvancedProperties.Select(p => $"{p.DisplayName}={p.DisplayValue}"))}");
            }
            Line($"  [Proxy] System({FormatStatus(net.Proxy.SystemProxyStatus)}): Enabled={BoolText(net.Proxy.SystemProxyEnabled)} Server={Val(net.Proxy.SystemProxyServer)} PAC={Val(net.Proxy.AutoConfigUrl)} | WinHTTP({FormatStatus(net.Proxy.WinHttpProxyStatus)}): Server={Val(net.Proxy.WinHttpProxyServer)}");
            Line($"  [Firewall] Domain={BoolText(net.FirewallDomainEnabled)} Private={BoolText(net.FirewallPrivateEnabled)} Public={BoolText(net.FirewallPublicEnabled)}");
            if (!net.HostsEntries.IsEmpty)
                Line($"  [Hosts] ActiveEntries={net.HostsEntries.Length}: {string.Join(" ; ", net.HostsEntries.Take(16))}");
            Line($"  [VPN] Status={FormatStatus(net.VpnStatus)} Count={net.VpnConnections.Length}");
            foreach (var v in net.VpnConnections)
                Line($"      [NET-VPN] {Val(v.Name)} | Status={Val(v.ConnectionStatus)} | Interface={Val(v.InterfaceDescription)} | IPs=[{string.Join(", ", v.AssignedIps)}]");
            Line($"  [VPN Failures] {L("近期失败事件数", "RecentCount")}={net.RecentVpnFailures.Length}");
            if (!net.RecentVpnFailures.IsEmpty)
            {
                foreach (var vf in net.RecentVpnFailures)
                {
                    Line($"      [NET-VPN-FAIL] TimeUtc={vf.TimeCreatedUtc?.ToString("O") ?? Val(null)} | ProviderName={Val(vf.ProviderName)} | EventId={vf.EventId}");
                    WriteMultiline("        MessageRaw: ", vf.MessageRaw);
                }
            }
            Line($"  [Connections/Listeners] Status={FormatStatus(net.ConnectionsStatus)} Count={net.ConnectionsAndListeners.Length}");
            foreach (var c in net.ConnectionsAndListeners)
                Line($"      {c.Protocol} {Val(c.LocalEndpoint)} -> {Val(c.RemoteEndpoint)} | {Val(c.State)} | PID={c.ProcessId} Name={Val(c.ProcessName)} Path({FormatStatus(c.ProcessPathStatus)})={Val(c.ProcessPath)}");
        }
        Line();

        // ===================== [11] Windows System Configuration =====================
        currentChapter = 11;
        WriteChapterHeader(Line, 11, L);
        if (winSys is null)
            Line($"  {L("无 Windows 系统设置数据。", "No Windows system configuration data.")}");
        else
        {
            Line($"  [WIN-01] Product={Val(winSys.ProductName)} DisplayVersion={Val(winSys.DisplayVersion)} Build={Val(winSys.CurrentBuildNumber)}.{Val(winSys.Ubr)} | Culture={Val(winSys.CultureName)} UI={Val(winSys.UiLanguageName)} Region={Val(winSys.GeoRegionName)} TZ={Val(winSys.TimeZoneId)}");
            foreach (var s in winSys.KeyServices)
                Line($"  [Service] {s.ServiceName} | Query={FormatStatus(s.QueryStatus)} | State={Val(s.RunState)} StartType={Val(s.StartType)}");
            foreach (var p in winSys.Policies)
                Line($"  [Policy] {p.Name} = {Val(p.Value)} ({FormatStatus(p.Status)}) | Source={Val(p.SourcePath)}");
            Line($"  [Hotfixes] Count={winSys.RecentHotfixes.Length}: {string.Join(", ", winSys.RecentHotfixes.Select(h => $"{h.HotFixId}({h.InstalledOnRaw})"))}");
            Line($"  [Runtimes & Environments] {L("已检出运行库与工具链数", "DetectedCount")}={winSys.RuntimesAndEnvironments.Length}");
            foreach (var rt in winSys.RuntimesAndEnvironments)
                Line($"      [Runtime] [{rt.Category}] {rt.Name} | Ver={Val(rt.Version)} | Arch={Val(rt.Architecture)} | Date(Install/Ref)={rt.InstallOrUpdateDate ?? "Unknown"} ({Val(rt.DateSource)}) | Path={Val(rt.InstallLocation)} | Source={rt.DataSource}");
            if (winSys.PendingReboot is not null)
                Line($"  [Pending Reboot] Status={FormatStatus(winSys.PendingReboot.Status)} | RebootPending={BoolText(winSys.PendingReboot.IsRebootPending)} | Signals={(winSys.PendingReboot.Signals.IsEmpty ? "None" : string.Join(", ", winSys.PendingReboot.Signals))} | PendingFileRenames={winSys.PendingReboot.PendingFileRenameCount}");
            Line($"  [WindowsUpdate Summary] LastInstall={Val(inspSummary.WindowsUpdateAndReboot.LastUpdateInstallTimeText)} | RebootPending={BoolText(inspSummary.WindowsUpdateAndReboot.IsRebootPending)}");
            Line($"  [Startup Items] Count={winSys.StartupItems.Length}");
            foreach (var st in winSys.StartupItems)
                Line($"      [Startup] [{st.Scope}] {st.Name} | Cmd={st.Command} | Loc={st.Location}");
            Line($"  [Non-Microsoft Auto Services] Count={winSys.NonMicrosoftAutoServices.Length}");
            foreach (var svc in winSys.NonMicrosoftAutoServices)
                Line($"      [AutoService] {svc.ServiceName} ({svc.DisplayName}) | State={Val(svc.State)} ExitCode={svc.ExitCode?.ToString() ?? "Unknown"} | Bin={Val(svc.BinaryPath)}");
            Line($"  [PATH Tool Conflicts] Count={winSys.PathConflicts.Length}");
            foreach (var pc in winSys.PathConflicts)
                Line($"      [PathConflict] {pc.ToolName} | Effective={pc.EffectivePath} | Shadowed={string.Join(" ; ", pc.ShadowedPaths)}");
            Line($"  [Dev & Proxy Env Flags] Count={winSys.EnvFlags.Length}");
            foreach (var ef in winSys.EnvFlags)
                Line($"      [Env] {ef.Name} = {Val(ef.ValuePreview)}");
            Line($"  [Infrastructure Health] Pagefile={Val(winSys.PagefileSummary)} | Hiberfil={Val(winSys.HiberfilSummary)} | EFI={Val(winSys.EfiPartitionSummary)} | LastWake={Val(winSys.LastWakeSourceText)}");
            Line($"  [Scheduled Tasks (Non-Microsoft)] Count={winSys.ScheduledTasks.Length}");
            foreach (var st in winSys.ScheduledTasks)
                Line($"      [Task] {st.TaskPath} | State={st.State} Author={Val(st.Author)} | Action={Val(st.ActionSummary)}");
            Line($"  [Hijack / Hook Audits] Count={winSys.HijackAuditItems.Length}");
            foreach (var hj in winSys.HijackAuditItems)
                Line($"      [Audit] [{hj.Category}] {hj.Name} = {hj.Value} ({hj.Location})");
            Line($"  [Update & Driver Timeline] Count={winSys.RecentUpdateTimeline.Length}");
            foreach (var ut in winSys.RecentUpdateTimeline)
                Line($"      [Timeline] {ut.DateText} | {ut.Title} | {ut.ResultText} ({ut.Source})");
        }
        Line();

        // ===================== [12] Power Management =====================
        currentChapter = 12;
        WriteChapterHeader(Line, 12, L);
        if (pwr is null)
            Line($"  {L("无电源管理数据。", "No power management data.")}");
        else
        {
            Line($"  [PWR-01] Plan={Val(pwr.ActivePowerPlanName)} ({Val(pwr.ActivePowerPlanGuid)}) | Status={pwr.PowerPlanStatus} | AC/DC={pwr.AcDcLineStatus} | BatteryPresence={pwr.BatteryPresence}");
            foreach (var b in pwr.Batteries)
            {
                var bh = inspSummary.Batteries.FirstOrDefault(x => string.Equals(x.Name, string.IsNullOrWhiteSpace(b.Name) ? "Battery" : b.Name.Trim(), StringComparison.OrdinalIgnoreCase));
                var healthText = bh?.HealthPercent.HasValue == true ? $"{bh.HealthPercent.Value:F1}% ({bh.StatusNote})" : "N/A (CapacityUnavailable)";
                Line($"      [Battery] {Val(b.Name)} | Charge={b.EstimatedChargePercent?.ToString() ?? "N/A"}% | DesignMWh={b.DesignCapacityMwh?.ToString() ?? "N/A"} FullMWh={b.FullChargedCapacityMwh?.ToString() ?? "N/A"} | Health={healthText} | Cycles={b.CycleCount?.ToString() ?? "N/A"}");
            }
            foreach (var ps in pwr.PowerSettings)
                Line($"      [Setting] {L(ps.SettingNameZh, ps.SettingNameEn)} | AC={Val(ps.AcValueText)} | DC={Val(ps.DcValueText)} | Query={FormatStatus(ps.QueryStatus)}");
        }
        Line();

        // ===================== [13] Windows Security =====================
        currentChapter = 13;
        WriteChapterHeader(Line, 13, L);
        if (sec is null)
            Line($"  {L("无 Windows 安全状态数据。", "No Windows security data.")}");
        else
        {
            Line($"  [SEC-01] Defender({FormatStatus(sec.DefenderStatus)}): AV={BoolText(sec.DefenderAntivirusEnabled)} RTP={BoolText(sec.DefenderRealTimeProtectionEnabled)} SigVer={Val(sec.DefenderSignatureVersion)} Updated={Val(FormatDmtfDate(sec.DefenderSignatureUpdatedRaw))}");
            Line($"  [TPM] Query={FormatStatus(sec.TpmQueryStatus)} Present={BoolText(sec.TpmPresent)} Enabled={BoolText(sec.TpmEnabled)} Spec={Val(sec.TpmSpecVersion)}");
            Line($"  [SecureBoot] Query={FormatStatus(sec.SecureBootQueryStatus)} Enabled={BoolText(sec.SecureBootEnabled)}");
            Line($"  [UAC] Query={FormatStatus(sec.UacQueryStatus)} Enabled={BoolText(sec.UacEnabled)} ConsentPrompt={Val(sec.UacConsentPromptBehavior)}");
            Line($"  [HVCI] Query={FormatStatus(sec.HvciQueryStatus)} Enabled={BoolText(sec.HvciEnabled)}");
            foreach (var fw in sec.FirewallProfiles)
                Line($"  [Firewall] Profile={fw.ProfileName} Enabled={BoolText(fw.Enabled)} Query={FormatStatus(fw.QueryStatus)}");
        }
        Line();

        // ===================== [14] Relevant Errors & Event Records =====================
        currentChapter = 14;
        WriteChapterHeader(Line, 14, L);
        if (evts is null)
            Line($"  {L("无定向事件数据。", "No targeted event data.")}");
        else
        {
            Line($"  {L("查询范围", "Query Scope")}: LookbackDays={evts.LookbackDays} | MaxPerTopic={evts.MaxPerTopic} | {L("仅 7 类定向主题，不导全量日志、不推断因果。", "7 targeted topics only; no full Event Viewer dump and no causality inference.")}");
            foreach (var topic in evts.Topics)
            {
                Line($"  --- Topic [{topic.TopicKey}] {L(topic.TopicNameZh, topic.TopicNameEn)} | Channel={topic.Channel} | Status={FormatStatus(topic.QueryStatus)} | Count={topic.ReturnedCount}/{topic.MaxLimit} | {Val(topic.StatusNote)} ---");
                foreach (var ev in topic.Events)
                {
                    var eid = reg?.FindByIdentity("EVT", $"evt:{ev.Channel}:{ev.RecordId}") ?? "EVT-????";
                    Line($"    [{eid}] TimeUtc={ev.TimeCreatedUtc:O} | Provider={Val(ev.ProviderName)} | EventID={ev.EventId} | Level={Val(ev.LevelName)} | RecordID={ev.RecordId}");
                    WriteMultiline("      Message: ", ev.MessageRaw);
                }
            }
            Line($"  [BSOD Minidumps] Status={FormatStatus(evts.MinidumpQueryStatus)} | Count={evts.Minidumps.Length}");
            foreach (var md in evts.Minidumps)
                Line($"      [Dump] {md.FileName} | SizeBytes={md.SizeBytes} | LastWriteUtc={md.LastWriteUtc:O} | Path={md.FullPath}");
            Line($"  [WER Recent Crashes] Status={FormatStatus(evts.WerQueryStatus)} | Count={evts.WerCrashes.Length}");
            foreach (var wc in evts.WerCrashes)
                Line($"      [WER] {wc.ReportName} | App={Val(wc.AppName)} | Exception={Val(wc.ExceptionCode)} | FaultModule={Val(wc.FaultModule)} | TimeUtc={wc.EventTimeUtc:O}");
        }
        Line();

        // ===================== [15] Collection Coverage & Data Sources =====================
        currentChapter = 0;
        WriteChapterHeader(Line, 15, L);
        long moduleDurationSumMs = snapshot.ModuleResults.Sum(x => x.DurationMs);
        Line($"  {L("权限与 UAC 汇总", "Privilege & UAC Summary")}: Privilege={snapshot.Privilege} | ElevationStatus={elev.StatusName} | UacDeclined={elev.UacDeclined}");
        Line($"  {L("耗时口径", "Duration Semantics")}: WallClockDurationMs={snapshot.DurationMs} | ModuleDurationSumMs={moduleDurationSumMs} | CriticalPath={(snapshot.CriticalPathModuleId is null ? "N/A" : $"{snapshot.CriticalPathModuleId}({snapshot.CriticalPathDurationMs ?? 0}ms)")} | {L("模块可能并行采集，因此各模块 Duration 之和可能大于报告头总耗时。", "Collectors may execute in parallel; sum of module durations may exceed wall-clock DurationMs.")}");

        var basicResult = snapshot.ModuleResults.FirstOrDefault(x => x.ChapterNumber == 1);
        var existingChapters = snapshot.ModuleResults.Select(x => x.ChapterNumber).ToHashSet();
        var emittedChapters = new HashSet<int>();

        void WriteModuleCoverageRow(ModuleExecutionResult m, int displayChapter, string displayId, string zh, string en, bool isDerivedSubChapter)
        {
            emittedChapters.Add(displayChapter);
            int phTokens = displayChapter is >= 1 and <= 14 ? chapterMissingTokens[displayChapter] : 0;
            int naTokens = displayChapter is >= 1 and <= 14 ? chapterNaTokens[displayChapter] : 0;
            int unkTokens = displayChapter is >= 1 and <= 14 ? chapterUnknownTokens[displayChapter] : 0;
            int emptyTokens = displayChapter is >= 1 and <= 14 ? chapterEmptyListTokens[displayChapter] : 0;
            int totalGapTokens = phTokens + naTokens + unkTokens + emptyTokens;
            int missingLines = displayChapter is >= 1 and <= 14 ? chapterMissingLines[displayChapter] : 0;
            var effectiveStatus = m.Status;
            var statusNote = string.Empty;
            if (m.Status == CollectionItemStatus.Success && (totalGapTokens > 0 || m.Errors.Length > 0))
            {
                effectiveStatus = CollectionItemStatus.Partial;
                statusNote = $" ({L("采集器原报", "Raw")}=Success)";
            }
            var derivedNote = isDerivedSubChapter ? $" | DerivedFrom=Ch01:{m.ModuleId}" : string.Empty;
            var reasonText = m.NotRunReason != NotRunReason.None ? $" | NotRunReason={m.NotRunReason}" : string.Empty;
            var zeroEventsNote = (displayChapter == 14 || m.ModuleId is "targeted_events" or "system_events")
                && m.Status == CollectionItemStatus.Success && m.MatchedCount == 0
                ? $" | {L("MatchedCount=0（查询成功，未检索到匹配事件，不代表事件未发生）", "MatchedCount=0 (Query succeeded with 0 matching events; does not imply no event occurred)")}"
                : string.Empty;
            var durText = isDerivedSubChapter ? "IncludedInCh01" : $"{m.DurationMs}ms";
            var timeoutNote = !isDerivedSubChapter && (m.ExecutionState?.Contains("Detached", StringComparison.OrdinalIgnoreCase) == true ||
                                                       m.ExecutionState?.Contains("TimedOut", StringComparison.OrdinalIgnoreCase) == true)
                ? $" | DeadlineDisclosure=ActualWallElapsed({m.DurationMs}ms)"
                : string.Empty;
            Line($"  [Ch{displayChapter:D2}] {displayId} ({L(zh, en)}) | Status={FormatStatus(effectiveStatus)}{statusNote}{derivedNote}{reasonText}{zeroEventsNote}{timeoutNote} | MissingPlaceholders={phTokens}(NA={naTokens},Unk={unkTokens},Empty={emptyTokens},{missingLines} lines) | ExecState={Val(m.ExecutionState)} | Source={m.DataSource} | Duration={durText} | Errors={m.Errors.Length}");
            if (!isDerivedSubChapter)
            {
                foreach (var err in m.Errors)
                    WriteMultiline($"      ERROR [{err.ErrorCode}] ({err.DataSource}): ", err.RawErrorMessage);
            }
        }

        foreach (var m in snapshot.ModuleResults.OrderBy(x => x.ChapterNumber).ThenBy(x => x.ModuleId, StringComparer.Ordinal))
        {
            WriteModuleCoverageRow(m, m.ChapterNumber, m.ModuleId, m.DisplayNameZh, m.DisplayNameEn, isDerivedSubChapter: false);
            if (m.ChapterNumber == 1 && ReferenceEquals(m, basicResult))
            {
                foreach (var (subCh, subId, subZh, subEn) in new[]
                {
                    (2, $"{m.ModuleId}#cpu", "CPU 信息", "CPU Information"),
                    (4, $"{m.ModuleId}#mb_bios", "主板与 BIOS", "Motherboard & BIOS"),
                    (5, $"{m.ModuleId}#memory", "内存信息", "Memory Information")
                })
                {
                    if (!existingChapters.Contains(subCh))
                        WriteModuleCoverageRow(m, subCh, subId, subZh, subEn, isDerivedSubChapter: true);
                }
            }
        }

        for (int ch = 1; ch <= 14; ch++)
        {
            if (emittedChapters.Contains(ch)) continue;
            var chMeta = FixedChapters.First(c => c.Num == ch);
            Line($"  [Ch{ch:D2}] absent ({L(chMeta.Zh, chMeta.En)}) | Status={FormatStatus(CollectionItemStatus.NotRun)} | NotRunReason=AbsentInSnapshot | MissingPlaceholders={chapterMissingTokens[ch]}(NA={chapterNaTokens[ch]},Unk={chapterUnknownTokens[ch]},Empty={chapterEmptyListTokens[ch]},{chapterMissingLines[ch]} lines) | ExecState=NotRun | Source=None | Duration=0ms | Errors=0");
        }

        var gaps = new List<string>();
        for (int ch = 1; ch <= 14; ch++)
        {
            int tot = chapterMissingTokens[ch] + chapterNaTokens[ch] + chapterUnknownTokens[ch] + chapterEmptyListTokens[ch];
            if (tot > 0)
                gaps.Add($"Ch{ch:D2}:MissingPlaceholders={chapterMissingTokens[ch]}(NA={chapterNaTokens[ch]},Unk={chapterUnknownTokens[ch]},Empty={chapterEmptyListTokens[ch]},{chapterMissingLines[ch]} lines)");
            else if (!emittedChapters.Contains(ch))
                gaps.Add($"Ch{ch:D2}:AbsentInSnapshot");
        }
        if (storage?.PhysicalDisks.Any(d => d.Smart.HealthPercent is null && d.Smart.PowerOnHours is null) == true)
            gaps.Add("Ch08:SMART(partial fields missing under RAID/VMD/SCSI bridge)");
        if (storage?.Volumes.Any(v => v.IsDirty is null) == true)
            gaps.Add("Ch08:VolumeDirtyBit(Unknown on one or more volumes)");
        if (storage?.BitLockerVolumes.Any(b => b.QueryStatus != CollectionItemStatus.Success) == true)
            gaps.Add("Ch08:BitLocker(Unsupported/Unavailable on this Windows edition)");
        if (disp?.Displays.Any(d => d.IsConnected == true && d.ScalePercent is null) == true)
            gaps.Add("Ch09:DisplayScale%(Unavailable)");
        if (pwr?.Batteries.Any(b => b.DesignCapacityMwh is null || b.FullChargedCapacityMwh is null) == true)
            gaps.Add("Ch12:BatteryCapacityMwh(N/A)");
        if (sec is not null && sec.HvciQueryStatus != CollectionItemStatus.Success)
            gaps.Add($"Ch13:HVCI({sec.HvciQueryStatus})");
        if (gaps.Count > 0)
            Line($"  [FieldCompleteness] {L("子项缺失提醒", "Partial Field Gaps")}: {string.Join("; ", gaps)}");
        Line();
        Line("================================================================================");
        Line(L("报告结束", "End of Report"));
        Line("================================================================================");

        var envMeta = ReportEvidenceEnvelope.BuildMetadata(snapshot);
        var text = ReportEvidenceEnvelope.AppendEnvelope(sb.ToString(), envMeta);
        var bodyBytes = Encoding.UTF8.GetBytes(text);
        var bom = Utf8WithBom.GetPreamble();
        var finalBytes = new byte[bom.Length + bodyBytes.Length];
        Buffer.BlockCopy(bom, 0, finalBytes, 0, bom.Length);
        Buffer.BlockCopy(bodyBytes, 0, finalBytes, bom.Length, bodyBytes.Length);
        return finalBytes;
    }

    private static void WriteChapterHeader(Action<string> line, int chapterNum, Func<string, string, string> L)
    {
        var ch = FixedChapters.First(c => c.Num == chapterNum);
        line($"[{ch.Num:D2}] {L(ch.Zh, ch.En)}");
        line("--------------------------------------------------------------------------------");
    }

    public static string? FormatDmtfDate(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var s = raw.Trim();
        // Standard CIM DMTF datetime: YYYYMMDDHHMMSS.ffffff+OOO or YYYYMMDD000000.******+***
        if (s.Length >= 14 && (s.Length == 14 || s[14] == '.') && s[..8].All(char.IsDigit) &&
            int.TryParse(s.AsSpan(4, 2), out int month) && month is >= 1 and <= 12 &&
            int.TryParse(s.AsSpan(6, 2), out int day) && day is >= 1 and <= 31)
        {
            var date = $"{s[..4]}-{s[4..6]}-{s[6..8]}";
            if (s[8..14] == "000000")
                return date;
            if (s[8..14].All(char.IsDigit))
            {
                var time = $"{s[8..10]}:{s[10..12]}:{s[12..14]}";
                int tzIdx = s.IndexOfAny(['+', '-'], 14);
                if (tzIdx >= 0 && int.TryParse(s[(tzIdx + 1)..], out int offsetMin))
                {
                    var sign = s[tzIdx] == '-' ? "-" : "+";
                    return $"{date} {time} ({sign}{offsetMin / 60:D2}:{offsetMin % 60:D2})";
                }
                return $"{date} {time}";
            }
        }
        return raw;
    }

    private static string SanitizeFileToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "UNKNOWN-HOST";
        var invalid = Path.GetInvalidFileNameChars().ToHashSet();
        var sb = new StringBuilder(raw.Length);
        foreach (var c in raw.Trim())
            sb.Append(invalid.Contains(c) || char.IsWhiteSpace(c) ? '_' : c);
        return sb.Length > 0 ? sb.ToString() : "UNKNOWN-HOST";
    }
}
