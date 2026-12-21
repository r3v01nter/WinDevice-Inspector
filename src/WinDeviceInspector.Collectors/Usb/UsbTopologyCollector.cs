using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Usb;

/// <summary>
/// E05 USB 控制器与设备连接拓扑采集器：尽量建立 HostController -> RootHub/Hub -> UsbDevice 父子关系。
/// 无法确认父节点时如实记录 Unknown，严禁依据名称或 USB 接口推断内部 SATA/NVMe 协议。
/// </summary>
public sealed partial class UsbTopologyCollector : IDiagnosticCollectorModule
{
    private readonly INativeSystemQueryClient _cimClient;
    private readonly ICfgMgr32Client _cfgMgr;

    public UsbTopologyCollector(INativeSystemQueryClient cimClient, ICfgMgr32Client cfgMgr)
    {
        _cimClient = cimClient;
        _cfgMgr = cfgMgr;
    }

    public string ModuleId => "usb_topology";
    public int ChapterNumber => 6;
    public string DisplayNameZh => "E05 USB 控制器与设备连接拓扑";
    public string DisplayNameEn => "E05 USB Controllers & Device Topology";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(20);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();
        notes.Add("NOTE:USB_NO_PROTOCOL_INFERENCE");

        var ctrlOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_USBController",
            ["Name", "DeviceID", "Manufacturer", "Status", "ConfigManagerErrorCode", "ProtocolSupported"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        var hubOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_USBHub",
            ["Name", "DeviceID", "Status", "ConfigManagerErrorCode"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        var pnpOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPEntity",
            ["Name", "DeviceID", "HardwareID", "Manufacturer", "Status", "ConfigManagerErrorCode", "Present"],
            TimeSpan.FromSeconds(8),
            cancellationToken).ConfigureAwait(false);

        void RecordErr(string src, CimMultiRowQueryOutcome o)
        {
            if (!o.Succeeded && o.Error is not null)
            {
                var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, o.Error);
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = src,
                    ErrorCode = o.TimedOut
                        ? (o.BackgroundWorkerStillRunning ? "CIM_USB_TIMEOUT_DETACHED" : "CIM_USB_TIMEOUT")
                        : $"CIM_USB_{st.ToString().ToUpperInvariant()}",
                    RawErrorMessage = o.Error.Message,
                    ExceptionType = o.Error.GetType().FullName,
                    HResult = o.Error.HResult
                });
            }
        }

        RecordErr("CIM:Win32_USBController", ctrlOutcome);
        RecordErr("CIM:Win32_USBHub", hubOutcome);
        RecordErr("CIM:Win32_PnPEntity(USB)", pnpOutcome);

        var controllers = ImmutableArray.CreateBuilder<UsbNodeInfo>();
        var hubs = ImmutableArray.CreateBuilder<UsbNodeInfo>();
        var devices = ImmutableArray.CreateBuilder<UsbNodeInfo>();
        var knownIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int knownParent = 0, unknownParent = 0;

        UsbNodeInfo BuildNode(string role, IReadOnlyDictionary<string, object?> row)
        {
            var id = GetStr(row, "DeviceID");
            var cfg = !string.IsNullOrWhiteSpace(id) ? _cfgMgr.TryQueryNode(id) : null;
            var parentId = cfg?.ParentInstanceId;
            if (!string.IsNullOrWhiteSpace(parentId)) knownParent++; else unknownParent++;

            var (vid, pid, serial) = ParseUsbIdParts(id);
            bool? present = GetBool(row, "Present") ?? (cfg is { Found: true } ? cfg.IsPresent : null);
            var connState = present switch
            {
                true => "Connected",
                false => "Disconnected/NonPresent",
                null => "Unknown"
            };

            return new UsbNodeInfo
            {
                NodeRole = role,
                Name = GetStr(row, "Name"),
                DeviceInstanceId = id,
                HardwareIds = GetStringArray(row, "HardwareID"),
                Manufacturer = GetStr(row, "Manufacturer"),
                VendorId = vid,
                ProductId = pid,
                SerialNumber = serial,
                ParentDeviceInstanceId = parentId,
                LocationPaths = cfg?.LocationPaths ?? ImmutableArray<string>.Empty,
                ConnectionState = connState,
                DeviceStatusRaw = GetStr(row, "Status"),
                ProblemCode = GetInt(row, "ConfigManagerErrorCode") ?? (cfg is { Found: true } ? (int)cfg.ProblemCode : null),
                ProtocolOrSpeedInfo = MapUsbProtocolHint(GetStr(row, "Name"), GetStr(row, "ProtocolSupported"), parentId, GetStringArray(row, "HardwareID")),
                TopologyRelationNote = !string.IsNullOrWhiteSpace(parentId)
                    ? $"Parent={parentId}"
                    : "ParentUnknown (Windows API did not expose parent node)"
            };
        }

        foreach (var r in ctrlOutcome.Rows)
        {
            var n = BuildNode("HostController", r);
            controllers.Add(n);
            if (!string.IsNullOrWhiteSpace(n.DeviceInstanceId)) knownIds.Add(n.DeviceInstanceId);
        }

        foreach (var r in hubOutcome.Rows)
        {
            var name = GetStr(r, "Name") ?? string.Empty;
            var role = name.Contains("Root", StringComparison.OrdinalIgnoreCase) ? "RootHub" : "Hub";
            var n = BuildNode(role, r);
            hubs.Add(n);
            if (!string.IsNullOrWhiteSpace(n.DeviceInstanceId)) knownIds.Add(n.DeviceInstanceId);
        }

        foreach (var r in pnpOutcome.Rows)
        {
            var id = GetStr(r, "DeviceID");
            if (string.IsNullOrWhiteSpace(id) || !id.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)) continue;
            if (knownIds.Contains(id)) continue;
            devices.Add(BuildNode("UsbDevice", r));
        }

        var dto = new UsbTopologySnapshotDto
        {
            HostControllers = controllers.ToImmutable(),
            Hubs = hubs.ToImmutable(),
            Devices = devices.ToImmutable(),
            NodesWithKnownParent = knownParent,
            NodesWithUnknownParent = unknownParent
        };

        var totalNodes = controllers.Count + hubs.Count + devices.Count;
        var status = !ctrlOutcome.Succeeded && !hubOutcome.Succeeded && !pnpOutcome.Succeeded
            ? CollectionItemStatus.Failed
            : totalNodes == 0 && errors.Count == 0
                ? CollectionItemStatus.NotFound
                : errors.Count > 0
                    ? CollectionItemStatus.Partial
                    : CollectionItemStatus.Success;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = "CIMv2 (Win32_USBController, Win32_USBHub, Win32_PnPEntity) + CfgMgr32",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = (ctrlOutcome.BackgroundWorkerStillRunning || hubOutcome.BackgroundWorkerStillRunning || pnpOutcome.BackgroundWorkerStillRunning)
                ? (status == CollectionItemStatus.Failed ? "DetachedBackgroundWorkerStillRunning" : "CompletedWithDetachedCimWorker")
                : (ctrlOutcome.TimedOut || hubOutcome.TimedOut || pnpOutcome.TimedOut)
                    ? (status == CollectionItemStatus.Failed ? "TimedOut" : "CompletedWithTimeout")
                    : (status == CollectionItemStatus.Failed ? "Faulted" : "Completed"),
            ParsedData = dto,
            Errors = errors.ToImmutable(),
            Notes = notes.ToImmutable()
        };
    }

    private static (string? Vid, string? Pid, string? Serial) ParseUsbIdParts(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return (null, null, null);
        var vid = VidRegex().Match(id);
        var pid = PidRegex().Match(id);
        string? serial = null;
        var segments = id.Split('\\');
        if (segments.Length >= 3 && !segments[2].Contains('&'))
            serial = segments[2];
        return (
            vid.Success ? vid.Groups[1].Value.ToUpperInvariant() : null,
            pid.Success ? pid.Groups[1].Value.ToUpperInvariant() : null,
            serial);
    }

    private static string? MapUsbProtocolHint(string? name, string? protoSupported)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            if (name.Contains("xHCI", StringComparison.OrdinalIgnoreCase) || name.Contains("USB 3.", StringComparison.OrdinalIgnoreCase))
                return "xHCI / USB 3.x Controller (from controller descriptor)";
            if (name.Contains("EHCI", StringComparison.OrdinalIgnoreCase) || name.Contains("USB 2.0", StringComparison.OrdinalIgnoreCase))
                return "EHCI / USB 2.0 Controller (from controller descriptor)";
        }
        return !string.IsNullOrWhiteSpace(protoSupported) ? $"ProtocolSupported({protoSupported})" : null;
    }

    private static string? MapUsbProtocolHint(string? name, string? protoSupported, string? parentId, ImmutableArray<string> hwIds)
    {
        var baseHint = MapUsbProtocolHint(name, protoSupported);
        if (!string.IsNullOrWhiteSpace(baseHint)) return baseHint;
        var joined = string.Join(" ", hwIds);
        if (joined.Contains("UASP", StringComparison.OrdinalIgnoreCase) || (name?.Contains("UASP", StringComparison.OrdinalIgnoreCase) ?? false))
            return "UASP / USB 3.x SuperSpeed";
        if (parentId?.Contains("ROOT_HUB30", StringComparison.OrdinalIgnoreCase) == true || joined.Contains("USB30", StringComparison.OrdinalIgnoreCase))
            return "USB 3.x Root Hub";
        if (parentId?.Contains("ROOT_HUB20", StringComparison.OrdinalIgnoreCase) == true)
            return "USB 2.0 Root Hub";
        return null;
    }

    private static string? GetStr(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static int? GetInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var i) ? i : null;

    private static bool? GetBool(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var b) ? b : null;

    private static ImmutableArray<string> GetStringArray(IReadOnlyDictionary<string, object?> r, string k)
    {
        if (!r.TryGetValue(k, out var v) || v is null) return ImmutableArray<string>.Empty;
        if (v is string[] arr) return arr.Where(s => !string.IsNullOrWhiteSpace(s)).ToImmutableArray();
        var s = v.ToString();
        return string.IsNullOrWhiteSpace(s) ? ImmutableArray<string>.Empty : ImmutableArray.Create(s);
    }

    [GeneratedRegex(@"VID_([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex VidRegex();
    [GeneratedRegex(@"PID_([0-9A-Fa-f]{4})", RegexOptions.IgnoreCase)]
    private static partial Regex PidRegex();
}
