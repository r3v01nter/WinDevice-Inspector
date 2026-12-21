using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Search;

public sealed record GlobalSearchHit(
    string CategoryZh,
    string CategoryEn,
    int TargetNavIndex,
    string Title,
    string Detail,
    string? FilterKeyword = null)
{
    public string GetCategory(bool isEnglish) => isEnglish ? CategoryEn : CategoryZh;
}

/// <summary>
/// Pure read-only, in-memory cross-page search over a DiagnosticScanSnapshot.
/// Performs zero Windows API calls and zero I/O; never mutates the snapshot.
/// </summary>
public static class GlobalSnapshotSearcher
{
    public const int DefaultMaxResults = 200;

    private delegate void AddHit(string catZh, string catEn, int nav, string? title, string? detail, string? filter = null);

    public static ImmutableArray<GlobalSearchHit> Search(
        DiagnosticScanSnapshot? snapshot,
        string? query,
        int maxResults = DefaultMaxResults)
    {
        if (snapshot is null || string.IsNullOrWhiteSpace(query) || maxResults <= 0)
            return ImmutableArray<GlobalSearchHit>.Empty;

        var needle = query.Trim();
        var results = ImmutableArray.CreateBuilder<GlobalSearchHit>();

        bool IsFull() => results.Count >= maxResults;
        bool Match(params string?[] fields)
        {
            foreach (var f in fields)
            {
                if (!string.IsNullOrEmpty(f) && f.Contains(needle, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
        void Add(string catZh, string catEn, int nav, string? title, string? detail, string? filter = null)
        {
            if (IsFull()) return;
            var safeTitle = string.IsNullOrWhiteSpace(title) ? "-" : title!;
            var safeDetail = Truncate(detail, 180);
            results.Add(new GlobalSearchHit(catZh, catEn, nav, safeTitle, safeDetail, filter));
        }

        // Top-level computer metadata
        if (Match(snapshot.ComputerName))
            Add("系统概述", "Summary", 0, snapshot.ComputerName, $"Scan: {snapshot.ScanMode} · {snapshot.StartedAtLocal:yyyy-MM-dd HH:mm:ss}");

        foreach (var mod in snapshot.ModuleResults)
        {
            if (IsFull()) break;
            switch (mod.ParsedData)
            {
                case BasicSystemSnapshotDto basic:
                    SearchBasic(basic, Match, Add, IsFull);
                    break;
                case GpuSnapshotDto gpu:
                    foreach (var a in gpu.Adapters)
                    {
                        if (IsFull()) break;
                        if (Match(a.Name, a.Manufacturer, a.PnpDeviceId, a.DriverVersion, a.PcieLinkSummary, a.VideoProcessor))
                            Add("GPU", "GPU", 0, a.Name, JoinNonEmpty(a.Manufacturer, a.DriverVersion, a.PcieLinkSummary, a.PnpDeviceId));
                    }
                    break;
                case StorageSnapshotDto storage:
                    foreach (var d in storage.PhysicalDisks)
                    {
                        if (IsFull()) break;
                        if (Match(d.FriendlyName, d.Model, d.SerialNumber, d.BusType, d.MediaType, d.FirmwareVersion, d.DriveLetters, d.Smart.SmartSource))
                            Add("存储", "Storage", 5, d.FriendlyName ?? d.Model, JoinNonEmpty(d.BusType, d.MediaType, d.DriveLetters, d.FirmwareVersion, d.Smart.SmartSource), d.FriendlyName ?? d.Model);
                    }
                    foreach (var v in storage.Volumes)
                    {
                        if (IsFull()) break;
                        if (Match(v.DriveLetter, v.FileSystemLabel, v.FileSystemType, v.VolumePath))
                            Add("卷", "Volume", 5, JoinNonEmpty(v.DriveLetter, v.FileSystemLabel), JoinNonEmpty(v.FileSystemType, v.HealthStatus, v.VolumePath), v.DriveLetter);
                    }
                    break;
                case DisplaySnapshotDto disp:
                    foreach (var m in disp.Displays)
                    {
                        if (IsFull()) break;
                        if (Match(m.MonitorFriendlyName, m.DisplayDeviceName, m.ConnectedGpuName, m.PnpInstanceId, m.EdidManufacturerId, m.EdidSerialNumber))
                            Add("显示器", "Display", 12, m.MonitorFriendlyName ?? m.DisplayDeviceName, JoinNonEmpty(m.ConnectedGpuName, m.CurrentWidthPx.HasValue && m.CurrentHeightPx.HasValue ? $"{m.CurrentWidthPx}x{m.CurrentHeightPx}" : null, m.PnpInstanceId), m.MonitorFriendlyName ?? m.DisplayDeviceName);
                    }
                    break;
                case AudioSnapshotDto audio:
                    foreach (var c in audio.ControllersAndDevices)
                    {
                        if (IsFull()) break;
                        if (Match(c.Name, c.Manufacturer, c.PnpInstanceId, c.DriverVersion, c.InfName))
                            Add("音频控制器", "Audio Controller", 13, c.Name, JoinNonEmpty(c.Manufacturer, c.DriverVersion, c.PnpInstanceId), c.Name);
                    }
                    foreach (var ep in audio.Endpoints)
                    {
                        if (IsFull()) break;
                        if (Match(ep.FriendlyName, ep.EndpointId, ep.AdapterOrControllerName, ep.EndpointState, ep.ConnectionBusType, ep.FormFactor))
                            Add("音频端点", "Audio Endpoint", 13, ep.FriendlyName, JoinNonEmpty(ep.Direction, ep.EndpointState, ep.ConnectionBusType, ep.AdapterOrControllerName), ep.FriendlyName);
                    }
                    break;
                case NetworkSnapshotDto net:
                    foreach (var ad in net.Adapters)
                    {
                        if (IsFull()) break;
                        var ips = string.Join(", ", ad.Ipv4Addresses.Concat(ad.Ipv6Addresses));
                        var dns = string.Join(", ", ad.DnsServers);
                        if (Match(ad.Name, ad.Description, ad.MacAddress, ad.WlanSsid, ad.Manufacturer, ips, dns))
                            Add("网络适配器", "Network Adapter", 6, ad.Name, JoinNonEmpty(ad.OperationalStatus, ad.Description, ad.WlanSsid, ad.MacAddress, ips));
                    }
                    foreach (var conn in net.ConnectionsAndListeners)
                    {
                        if (IsFull()) break;
                        if (Match(conn.Protocol, conn.LocalEndpoint, conn.RemoteEndpoint, conn.State, conn.ProcessName, conn.ProcessPath))
                            Add("端口/连接", "Port/Connection", 6, JoinNonEmpty(conn.Protocol, conn.LocalEndpoint), JoinNonEmpty(conn.State, conn.RemoteEndpoint, conn.ProcessName), conn.ProcessName ?? conn.LocalEndpoint);
                    }
                    foreach (var vpn in net.VpnConnections)
                    {
                        if (IsFull()) break;
                        if (Match(vpn.Name, vpn.RemoteServerOrNode, vpn.InterfaceDescription, vpn.ConnectionStatus))
                            Add("VPN", "VPN", 6, vpn.Name, JoinNonEmpty(vpn.ConnectionStatus, vpn.RemoteServerOrNode, vpn.InterfaceDescription));
                    }
                    break;
                case PnpDevicesSnapshotDto pnp:
                    foreach (var d in pnp.Devices)
                    {
                        if (IsFull()) break;
                        if (Match(d.Name, d.DeviceInstanceId, d.Category, d.ClassName, d.Manufacturer, d.DriverVersion, d.InfName, d.Service))
                            Add("PnP 设备", "PnP Device", 4, d.Name, JoinNonEmpty(d.Category, d.Manufacturer, d.DriverVersion, d.DeviceInstanceId), d.Name);
                    }
                    break;
                case UsbTopologySnapshotDto usb:
                    SearchUsbList(usb.HostControllers, "USB 控制器", "USB Controller", Match, Add, IsFull);
                    SearchUsbList(usb.Hubs, "USB 集线器", "USB Hub", Match, Add, IsFull);
                    SearchUsbList(usb.Devices, "USB 设备", "USB Device", Match, Add, IsFull);
                    break;
                case DriverSnapshotDto drv:
                    foreach (var r in drv.Drivers)
                    {
                        if (IsFull()) break;
                        if (Match(r.DeviceName, r.InfName, r.DriverProvider, r.DriverVersion, r.ServiceName, r.Signer, r.ClassName))
                            Add("驱动", "Driver", 4, r.DeviceName ?? r.InfName, JoinNonEmpty(r.ClassName, r.DriverProvider, r.DriverVersion, r.InfName), r.DeviceName);
                    }
                    break;
                case WindowsSystemSnapshotDto sys:
                    SearchWindowsSystem(sys, Match, Add, IsFull);
                    break;
                case PowerAndBatterySnapshotDto pwr:
                    if (Match(pwr.ActivePowerPlanName, pwr.ActivePowerPlanGuid, pwr.AcDcLineStatus))
                        Add("电源", "Power", 0, pwr.ActivePowerPlanName, JoinNonEmpty(pwr.AcDcLineStatus, pwr.BatteryPresence, pwr.ActivePowerPlanGuid));
                    foreach (var b in pwr.Batteries)
                    {
                        if (IsFull()) break;
                        if (Match(b.Name, b.Manufacturer, b.Chemistry))
                            Add("电池", "Battery", 0, b.Name, JoinNonEmpty(b.Manufacturer, b.Chemistry, b.BatteryStatusRaw));
                    }
                    break;
                case WindowsSecuritySnapshotDto sec:
                    if (Match(sec.DefenderSignatureVersion, sec.TpmSpecVersion, sec.UacConsentPromptBehavior))
                        Add("安全", "Security", 0, "Windows Security", JoinNonEmpty(sec.TpmSpecVersion, sec.DefenderSignatureVersion, sec.UacConsentPromptBehavior));
                    foreach (var fp in sec.FirewallProfiles)
                    {
                        if (IsFull()) break;
                        if (Match(fp.ProfileName))
                            Add("防火墙", "Firewall", 0, fp.ProfileName, fp.Enabled.HasValue ? (fp.Enabled.Value ? "Enabled" : "Disabled") : "Unknown");
                    }
                    break;
                case TargetedEventsSnapshotDto evts:
                    SearchEvents(evts, Match, Add, IsFull);
                    break;
            }
        }

        return results.ToImmutable();
    }

    private static void SearchBasic(
        BasicSystemSnapshotDto b,
        Func<string?[], bool> match,
        AddHit add,
        Func<bool> isFull)
    {
        if (match([b.OsCaption, b.OsVersion, b.OsBuildNumber, b.OsArchitecture, b.ComputerName]))
            add("操作系统", "OS", 0, b.OsCaption, JoinNonEmpty(b.OsVersion, b.OsBuildNumber, b.OsArchitecture));
        if (match([b.CpuName, b.CpuManufacturer, b.CpuSocket, b.CpuArchitecture]))
            add("CPU", "CPU", 0, b.CpuName, JoinNonEmpty(b.CpuManufacturer, b.CpuSocket, b.CpuCores.HasValue ? $"{b.CpuCores}C/{b.CpuLogicalProcessors}T" : null));
        if (match([b.BaseboardManufacturer, b.BaseboardProduct, b.BaseboardVersion, b.BiosManufacturer, b.BiosVersion, b.ChipsetSummary]))
            add("主板/BIOS", "Board/BIOS", 0, JoinNonEmpty(b.BaseboardManufacturer, b.BaseboardProduct), JoinNonEmpty(b.BiosManufacturer, b.BiosVersion, b.FirmwareType, b.ChipsetSummary));
        if (match([b.BluetoothSummary]))
            add("蓝牙", "Bluetooth", 0, "Bluetooth", b.BluetoothSummary);
        foreach (var d in b.MemoryModules)
        {
            if (isFull()) break;
            if (match([d.DeviceLocator, d.BankLabel, d.Manufacturer, d.PartNumber, d.SerialNumber, d.MemoryTypeLabel]))
                add("内存条", "Memory DIMM", 1, JoinNonEmpty(d.DeviceLocator, d.Manufacturer, d.PartNumber), JoinNonEmpty(d.MemoryTypeLabel, d.CapacityBytes.HasValue ? $"{d.CapacityBytes.Value / (1024UL * 1024UL * 1024UL)} GB" : null, d.SpeedMhz.HasValue ? $"{d.SpeedMhz} MHz" : null));
        }
    }

    private static void SearchUsbList(
        ImmutableArray<UsbNodeInfo> nodes,
        string catZh,
        string catEn,
        Func<string?[], bool> match,
        AddHit add,
        Func<bool> isFull)
    {
        foreach (var n in nodes)
        {
            if (isFull()) break;
            if (match([n.Name, n.Manufacturer, n.DeviceInstanceId, n.VendorId, n.ProductId]))
                add(catZh, catEn, 4, n.Name, JoinNonEmpty(n.Manufacturer, n.VendorId, n.ProductId, n.DeviceInstanceId), n.Name);
        }
    }

    private static void SearchWindowsSystem(
        WindowsSystemSnapshotDto sys,
        Func<string?[], bool> match,
        AddHit add,
        Func<bool> isFull)
    {
        foreach (var rt in sys.RuntimesAndEnvironments)
        {
            if (isFull()) break;
            if (match([rt.Category, rt.Name, rt.Version, rt.Architecture, rt.InstallLocation]))
                add("运行库", "Runtime", 2, rt.Name, JoinNonEmpty(rt.Category, rt.Version, rt.Architecture, rt.InstallLocation), rt.Name);
        }
        foreach (var s in sys.StartupItems)
        {
            if (isFull()) break;
            if (match([s.Name, s.Command, s.Scope, s.Location]))
                add("启动项", "Startup", 11, s.Name, JoinNonEmpty(s.Scope, s.Command), s.Name);
        }
        foreach (var sv in sys.NonMicrosoftAutoServices)
        {
            if (isFull()) break;
            if (match([sv.ServiceName, sv.DisplayName, sv.State, sv.BinaryPath]))
                add("服务", "Service", 11, sv.DisplayName, JoinNonEmpty(sv.ServiceName, sv.State, sv.BinaryPath), sv.DisplayName);
        }
        foreach (var sv in sys.KeyServices)
        {
            if (isFull()) break;
            if (match([sv.ServiceName, sv.DisplayName, sv.RunState]))
                add("关键服务", "Key Service", 11, sv.DisplayName ?? sv.ServiceName, JoinNonEmpty(sv.ServiceName, sv.RunState, sv.StartType), sv.DisplayName ?? sv.ServiceName);
        }
        foreach (var hf in sys.RecentHotfixes)
        {
            if (isFull()) break;
            if (match([hf.HotFixId, hf.Description, hf.InstalledOnRaw]))
                add("补丁", "Hotfix", 11, hf.HotFixId, JoinNonEmpty(hf.Description, hf.InstalledOnRaw), hf.HotFixId);
        }
        foreach (var pc in sys.PathConflicts)
        {
            if (isFull()) break;
            if (match([pc.ToolName, pc.EffectivePath]))
                add("PATH 冲突", "PATH Conflict", 11, pc.ToolName, pc.EffectivePath, pc.ToolName);
        }
        foreach (var ef in sys.EnvFlags)
        {
            if (isFull()) break;
            if (match([ef.Name, ef.Status, ef.ValuePreview]))
                add("环境变量", "Env Var", 11, ef.Name, JoinNonEmpty(ef.Status, ef.ValuePreview), ef.Name);
        }
        foreach (var t in sys.ScheduledTasks)
        {
            if (isFull()) break;
            if (match([t.Name, t.TaskPath, t.Author, t.ActionSummary]))
                add("计划任务", "Scheduled Task", 11, t.Name, JoinNonEmpty(t.TaskPath, t.State, t.Author), t.Name);
        }
    }

    private static void SearchEvents(
        TargetedEventsSnapshotDto evts,
        Func<string?[], bool> match,
        AddHit add,
        Func<bool> isFull)
    {
        foreach (var topic in evts.Topics)
        {
            foreach (var ev in topic.Events)
            {
                if (isFull()) break;
                var idStr = ev.EventId?.ToString();
                if (match([topic.TopicNameZh, topic.TopicNameEn, ev.Channel, ev.ProviderName, idStr, ev.LevelName, ev.MessageRaw]))
                    add("错误事件", "Event", 7, $"{ev.ProviderName ?? ev.Channel} (ID {idStr ?? "-"})", JoinNonEmpty(ev.LevelName, ev.MessageRaw), ev.ProviderName ?? ev.Channel);
            }
        }
        foreach (var md in evts.Minidumps)
        {
            if (isFull()) break;
            if (match([md.FileName, md.FullPath]))
                add("蓝屏转储", "Minidump", 7, md.FileName, md.FullPath, md.FileName);
        }
        foreach (var wer in evts.WerCrashes)
        {
            if (isFull()) break;
            if (match([wer.ReportName, wer.AppName, wer.ExceptionCode, wer.FaultModule]))
                add("WER 崩溃", "WER Crash", 7, wer.AppName ?? wer.ReportName, JoinNonEmpty(wer.FaultModule, wer.ExceptionCode, wer.ReportName), wer.ReportName);
        }
    }

    private static string JoinNonEmpty(params string?[] parts)
        => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    private static string Truncate(string? text, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(text)) return "-";
        var flat = text.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return flat.Length <= maxLen ? flat : flat[..maxLen] + "...";
    }
}
