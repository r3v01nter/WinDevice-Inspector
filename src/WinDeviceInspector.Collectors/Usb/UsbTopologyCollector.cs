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
/// E05 / T1 USB 控制器、设备拓扑与只读端口枚举采集器。
/// 红线：空口仅报 NoDeviceConnected；不自动识别物理面板位置；速率仅报协商档位；
/// 禁止依据名称或 UASP 字样推断 SuperSpeed；USB4 显式标 Unsupported。
/// </summary>
public sealed partial class UsbTopologyCollector : IDiagnosticCollectorModule
{
    private readonly INativeSystemQueryClient _cimClient;
    private readonly ICfgMgr32Client _cfgMgr;
    private readonly IUsbHubClient? _hubClient;

    public UsbTopologyCollector(INativeSystemQueryClient cimClient, ICfgMgr32Client cfgMgr, IUsbHubClient? hubClient = null)
    {
        _cimClient = cimClient;
        _cfgMgr = cfgMgr;
        _hubClient = hubClient;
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
        notes.Add("NOTE:USB_EMPTY_PORT_NO_HEALTH_GUESS");
        notes.Add("NOTE:USB4_UNSUPPORTED_MVP");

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

            var (vid, pid, serial, serialSource) = ParseUsbIdParts(id);
            bool? present = GetBool(row, "Present") ?? (cfg is { Found: true } ? cfg.IsPresent : null);
            var connState = present switch
            {
                true => "Connected",
                false => "Disconnected/NonPresent",
                null => "Unknown"
            };
            var protoDecoded = FormatProtocolSupported(row.TryGetValue("ProtocolSupported", out var ps) ? ps : null);
            var (hint, hintNote) = FormatControllerDescriptorHint(GetStr(row, "Name"), protoDecoded);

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
                SerialSource = serialSource,
                ParentDeviceInstanceId = parentId,
                LocationPaths = cfg?.LocationPaths ?? ImmutableArray<string>.Empty,
                ConnectionState = connState,
                DeviceStatusRaw = GetStr(row, "Status"),
                ProblemCode = GetInt(row, "ConfigManagerErrorCode") ?? (cfg is { Found: true } ? (int)cfg.ProblemCode : null),
                ProtocolOrSpeedInfo = hint,
                ProtocolHintIsInferredNote = hintNote,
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
            var id = GetStr(r, "DeviceID") ?? string.Empty;
            var name = GetStr(r, "Name") ?? string.Empty;
            bool isRootHub = id.StartsWith(@"USB\ROOT_HUB", StringComparison.OrdinalIgnoreCase) ||
                             name.Contains("Root Hub", StringComparison.OrdinalIgnoreCase);
            var n = BuildNode(isRootHub ? "RootHub" : "Hub", r);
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

        // Static hub/port enumeration via read-only IOCTL whitelist (optional client keeps unit tests fast & deterministic)
        var ports = ImmutableArray<UsbHubPortInfo>.Empty;
        var hubWarnings = ImmutableArray<string>.Empty;
        if (_hubClient is not null)
        {
            var hubEnum = _hubClient.EnumerateHubPorts(cancellationToken);
            var warnList = new List<string>(hubEnum.Warnings);
            var devList = devices.ToList();

            ports = hubEnum.Ports
                .Select(p =>
                {
                    if (!string.IsNullOrWhiteSpace(p.ErrorDetail))
                        warnList.Add($"USB_PORT_IOCTL_ERROR({p.HubInstanceId}#{p.PortIndex}): {p.ErrorDetail}");
                    return EnrichPortFromDevices(p, devList, _cfgMgr);
                })
                .OrderBy(static p => p.HubInstanceId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static p => p.PortIndex)
                .ToImmutableArray();
            hubWarnings = warnList.ToImmutableArray();
        }

        var dto = new UsbTopologySnapshotDto
        {
            HostControllers = controllers.OrderBy(static n => n.DeviceInstanceId ?? n.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToImmutableArray(),
            Hubs = hubs.OrderBy(static n => n.DeviceInstanceId ?? n.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToImmutableArray(),
            Devices = devices.OrderBy(static n => n.DeviceInstanceId ?? n.Name ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToImmutableArray(),
            Ports = ports,
            NodesWithKnownParent = knownParent,
            NodesWithUnknownParent = unknownParent,
            Usb4SupportNote = "Unsupported (USB4 Connection Manager API not queried in MVP)",
            HubEnumerationWarnings = hubWarnings
        };

        var totalNodes = controllers.Count + hubs.Count + devices.Count;
        var status = !ctrlOutcome.Succeeded && !hubOutcome.Succeeded && !pnpOutcome.Succeeded
            ? CollectionItemStatus.Failed
            : totalNodes == 0 && errors.Count == 0
                ? CollectionItemStatus.NotFound
                : (errors.Count > 0 || !hubWarnings.IsEmpty)
                    ? CollectionItemStatus.Partial
                    : CollectionItemStatus.Success;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = _hubClient is not null
                ? "CIMv2 (Win32_USBController, Win32_USBHub, Win32_PnPEntity) + CfgMgr32 + ReadOnlyHubIOCTL"
                : "CIMv2 (Win32_USBController, Win32_USBHub, Win32_PnPEntity) + CfgMgr32",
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

    private static UsbHubPortInfo EnrichPortFromDevices(UsbHubPortInfo port, IReadOnlyList<UsbNodeInfo> devices, ICfgMgr32Client cfgMgr)
    {
        if (!port.IsOccupied || string.IsNullOrWhiteSpace(port.VendorId) || string.IsNullOrWhiteSpace(port.ProductId))
            return port;

        var candidates = devices.Where(d =>
            string.Equals(d.VendorId, port.VendorId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(d.ProductId, port.ProductId, StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(d.ParentDeviceInstanceId) &&
            (port.HubInstanceId.Contains(d.ParentDeviceInstanceId, StringComparison.OrdinalIgnoreCase) ||
             d.ParentDeviceInstanceId.Contains(port.HubInstanceId, StringComparison.OrdinalIgnoreCase))).ToList();

        if (candidates.Count == 0)
        {
            candidates = devices.Where(d =>
                string.Equals(d.VendorId, port.VendorId, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(d.ProductId, port.ProductId, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        if (candidates.Count == 0)
            return port;

        if (candidates.Count > 1)
        {
            // Multiple devices share VID:PID without exact driver-key/port-number binding — never pick arbitrarily.
            return port with
            {
                DeviceName = $"AmbiguousMatch({candidates.Count} devices with {port.VendorId}:{port.ProductId})"
            };
        }

        var match = candidates[0];
        var loc = match.LocationPaths;
        if (loc.IsEmpty && !string.IsNullOrWhiteSpace(match.DeviceInstanceId))
        {
            var cfg = cfgMgr.TryQueryNode(match.DeviceInstanceId);
            if (cfg is { Found: true }) loc = cfg.LocationPaths;
        }

        return port with
        {
            DeviceInstanceId = match.DeviceInstanceId,
            DeviceName = match.Name,
            SerialNumber = match.SerialNumber,
            SerialSource = match.SerialSource,
            LocationPaths = loc,
            ProblemCode = match.ProblemCode
        };
    }

    internal static (string? Vid, string? Pid, string? Serial, string? SerialSource) ParseUsbIdParts(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return (null, null, null, null);
        var vid = VidRegex().Match(id);
        var pid = PidRegex().Match(id);
        string? serial = null;
        string? serialSource = null;

        var segments = id.Split('\\');
        if (segments.Length >= 3)
        {
            var seg = segments[2].Trim();
            // Position/instance-generated IDs contain '&' (e.g. "5&1234abcd&0&2") or are purely tiny port tokens — never report those as hardware serials.
            if (seg.Length >= 4 && !seg.Contains('&') && !PositionTokenRegex().IsMatch(seg))
            {
                serial = seg;
                serialSource = "InstanceIdToken(UnverifiedHardwareSerial)";
            }
        }

        return (
            vid.Success ? vid.Groups[1].Value.ToUpperInvariant() : null,
            pid.Success ? pid.Groups[1].Value.ToUpperInvariant() : null,
            serial,
            serialSource);
    }

    internal static string? FormatProtocolSupported(object? raw)
    {
        if (raw is null) return null;
        if (raw is ushort[] u16Arr) return string.Join(",", u16Arr.Select(MapProtocolCode));
        if (raw is uint[] u32Arr) return string.Join(",", u32Arr.Select(static x => MapProtocolCode((ushort)x)));
        if (raw is int[] i32Arr) return string.Join(",", i32Arr.Select(static x => MapProtocolCode((ushort)x)));
        if (raw is object[] objArr) return string.Join(",", objArr.Select(static o => o?.ToString() ?? "").Where(static s => s.Length > 0));
        var s = raw.ToString();
        if (string.IsNullOrWhiteSpace(s) || s.EndsWith("[]", StringComparison.Ordinal)) return null;
        return s;
    }

    private static string MapProtocolCode(ushort code) => code switch
    {
        1 => "Other",
        2 => "Unknown",
        16 => "USB",
        _ => code.ToString(CultureInfo.InvariantCulture)
    };

    private static (string? Hint, string? Note) FormatControllerDescriptorHint(string? name, string? protoSupported)
    {
        if (!string.IsNullOrWhiteSpace(name))
        {
            if (name.Contains("xHCI", StringComparison.OrdinalIgnoreCase) || name.Contains("USB 3.", StringComparison.OrdinalIgnoreCase))
                return ("xHCI Controller Descriptor", "ControllerDescriptor (not negotiated port speed)");
            if (name.Contains("EHCI", StringComparison.OrdinalIgnoreCase) || name.Contains("USB 2.0", StringComparison.OrdinalIgnoreCase))
                return ("EHCI Controller Descriptor", "ControllerDescriptor (not negotiated port speed)");
        }
        return !string.IsNullOrWhiteSpace(protoSupported)
            ? ($"ProtocolSupported({protoSupported})", "ControllerDescriptor (not negotiated port speed)")
            : (null, null);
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
    [GeneratedRegex(@"^(?:Port_#\d+|Hub_#\d+|ROOT_HUB.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex PositionTokenRegex();
}
