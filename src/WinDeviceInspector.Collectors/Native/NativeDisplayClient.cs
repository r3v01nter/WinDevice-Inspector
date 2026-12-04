using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Native;

public sealed record DisplayQueryOutcome(
    bool Succeeded,
    ImmutableArray<MonitorDisplayInfo> Displays,
    ImmutableArray<CollectionErrorDetail> Errors,
    ImmutableArray<string> Notes,
    bool PartialData = false,
    bool BackgroundWorkerStillRunning = false,
    bool AnyTimedOut = false);

public interface IDisplayQueryClient
{
    Task<DisplayQueryOutcome> QueryDisplaysAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// 结合 User32 EnumDisplayDevicesW / EnumDisplaySettingsExW 与 root\wmi (WmiMonitorID / WmiMonitorConnectionParams)
/// 进行只读显示器采集，严格分离当前活动显示模式与 EDID 硬件描述字段。
/// </summary>
public sealed class NativeDisplayClient : IDisplayQueryClient
{
    private const int ENUM_CURRENT_SETTINGS = -1;
    private const uint DISPLAY_DEVICE_ATTACHED_TO_DESKTOP = 0x00000001;
    private const uint DISPLAY_DEVICE_PRIMARY_DEVICE = 0x00000004;
    private const uint DISPLAY_DEVICE_MIRRORING_DRIVER = 0x00000008;

    private readonly INativeSystemQueryClient _cimClient;

    public NativeDisplayClient(INativeSystemQueryClient cimClient)
    {
        _cimClient = cimClient;
    }

    public async Task<DisplayQueryOutcome> QueryDisplaysAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();

        // 1. Query WMI root\wmi monitor descriptors (bounded by caller timeout) off UI thread
        var subTimeout = timeout > TimeSpan.Zero
            ? TimeSpan.FromTicks(Math.Min(timeout.Ticks / 2, TimeSpan.FromSeconds(5).Ticks))
            : TimeSpan.FromSeconds(5);

        var wmiIdOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\wmi",
            "WmiMonitorID",
            ["InstanceName", "ManufacturerName", "ProductCodeID", "SerialNumberID", "UserFriendlyName", "YearOfManufacture", "WeekOfManufacture"],
            subTimeout,
            cancellationToken).ConfigureAwait(false);

        var wmiConnOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\wmi",
            "WmiMonitorConnectionParams",
            ["InstanceName", "VideoOutputTechnology", "Active"],
            subTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!wmiIdOutcome.Succeeded && wmiIdOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = @"root\wmi:WmiMonitorID",
                ErrorCode = wmiIdOutcome.TimedOut
                    ? (wmiIdOutcome.BackgroundWorkerStillRunning ? "WMI_MONITOR_ID_TIMEOUT_DETACHED" : "WMI_MONITOR_ID_TIMEOUT")
                    : "WMI_MONITOR_ID_FAILED",
                RawErrorMessage = wmiIdOutcome.Error.Message,
                ExceptionType = wmiIdOutcome.Error.GetType().FullName,
                HResult = wmiIdOutcome.Error.HResult
            });
        }

        if (!wmiConnOutcome.Succeeded && wmiConnOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = @"root\wmi:WmiMonitorConnectionParams",
                ErrorCode = wmiConnOutcome.TimedOut
                    ? (wmiConnOutcome.BackgroundWorkerStillRunning ? "WMI_MONITOR_CONN_TIMEOUT_DETACHED" : "WMI_MONITOR_CONN_TIMEOUT")
                    : "WMI_MONITOR_CONN_FAILED",
                RawErrorMessage = wmiConnOutcome.Error.Message,
                ExceptionType = wmiConnOutcome.Error.GetType().FullName,
                HResult = wmiConnOutcome.Error.HResult
            });
        }

        // Index WMI monitor rows by normalized PnP instance prefix
        var wmiByInstance = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in wmiIdOutcome.Rows)
        {
            var inst = row.TryGetValue("InstanceName", out var v) ? NormalizeWmiInstance(v?.ToString()) : null;
            if (!string.IsNullOrWhiteSpace(inst))
                wmiByInstance[inst] = row;
        }

        var connByInstance = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var row in wmiConnOutcome.Rows)
        {
            var inst = row.TryGetValue("InstanceName", out var v) ? NormalizeWmiInstance(v?.ToString()) : null;
            if (!string.IsNullOrWhiteSpace(inst))
                connByInstance[inst] = row;
        }

        // 2. Enumerate active display devices via User32 on background thread
        var displays = await Task.Run(() => EnumerateUser32Displays(wmiByInstance, connByInstance, notes), cancellationToken).ConfigureAwait(false);

        bool anyEdidMissing = displays.Any(d => d.EdidAvailability != "Available");
        if (anyEdidMissing)
        {
            notes.Add("NOTE:EDID_MISSING_NOT_FAULT");
        }

        return new DisplayQueryOutcome(
            Succeeded: displays.Length > 0 || errors.Count == 0,
            Displays: displays,
            Errors: errors.ToImmutable(),
            Notes: notes.ToImmutable(),
            PartialData: errors.Count > 0 && displays.Length > 0,
            BackgroundWorkerStillRunning: wmiIdOutcome.BackgroundWorkerStillRunning || wmiConnOutcome.BackgroundWorkerStillRunning,
            AnyTimedOut: wmiIdOutcome.TimedOut || wmiConnOutcome.TimedOut);
    }

    private static ImmutableArray<MonitorDisplayInfo> EnumerateUser32Displays(
        Dictionary<string, IReadOnlyDictionary<string, object?>> wmiByInstance,
        Dictionary<string, IReadOnlyDictionary<string, object?>> connByInstance,
        ImmutableArray<string>.Builder notes)
    {
        var list = ImmutableArray.CreateBuilder<MonitorDisplayInfo>();
        uint adapterIdx = 0;
        var adapter = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };

        while (EnumDisplayDevicesW(null, adapterIdx, ref adapter, 0))
        {
            adapterIdx++;
            bool isAttached = (adapter.StateFlags & DISPLAY_DEVICE_ATTACHED_TO_DESKTOP) != 0;
            bool isMirror = (adapter.StateFlags & DISPLAY_DEVICE_MIRRORING_DRIVER) != 0;
            bool isPrimary = (adapter.StateFlags & DISPLAY_DEVICE_PRIMARY_DEVICE) != 0;

            if (!isAttached && !isMirror)
            {
                adapter = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
                continue;
            }

            var devMode = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            bool hasMode = EnumDisplaySettingsExW(adapter.DeviceName, ENUM_CURRENT_SETTINGS, ref devMode, 0);

            var monitor = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
            bool hasMonitor = EnumDisplayDevicesW(adapter.DeviceName, 0, ref monitor, 0);

            var pnpId = hasMonitor ? ExtractMonitorPnpId(monitor.DeviceID) : null;
            IReadOnlyDictionary<string, object?>? wmiRow = null;
            IReadOnlyDictionary<string, object?>? connRow = null;
            if (!string.IsNullOrWhiteSpace(pnpId))
            {
                wmiByInstance.TryGetValue(pnpId, out wmiRow);
                connByInstance.TryGetValue(pnpId, out connRow);
            }

            bool isVirtual = isMirror
                || ContainsAny(adapter.DeviceString, "Microsoft Basic", "Remote Display", "Indirect Display", "Parsec", "Virtual", "RDP")
                || (hasMonitor && ContainsAny(monitor.DeviceString, "Virtual", "Remote", "RDP"));

            string? friendly = DecodeUInt16Ascii(wmiRow, "UserFriendlyName");
            if (string.IsNullOrWhiteSpace(friendly))
                friendly = hasMonitor && !string.IsNullOrWhiteSpace(monitor.DeviceString) ? monitor.DeviceString : adapter.DeviceString;

            string? mfrId = DecodeUInt16Ascii(wmiRow, "ManufacturerName");
            string? prodId = DecodeUInt16Ascii(wmiRow, "ProductCodeID");
            string? serial = DecodeUInt16Ascii(wmiRow, "SerialNumberID");
            int? mfgYear = TryToInt(wmiRow, "YearOfManufacture");
            int? mfgWeek = TryToInt(wmiRow, "WeekOfManufacture");
            bool hasEdid = wmiRow is not null && (!string.IsNullOrWhiteSpace(mfrId) || !string.IsNullOrWhiteSpace(prodId));

            string? linkTech = null;
            if (connRow is not null && connRow.TryGetValue("VideoOutputTechnology", out var techObj) && techObj is not null)
            {
                linkTech = MapVideoOutputTechnology(Convert.ToInt64(techObj));
            }

            list.Add(new MonitorDisplayInfo
            {
                DisplayDeviceName = adapter.DeviceName,
                MonitorFriendlyName = friendly,
                PnpInstanceId = pnpId ?? (hasMonitor ? monitor.DeviceID : null),
                IsConnected = isAttached,
                IsPrimary = isPrimary,
                IsVirtualDisplay = isVirtual,
                CurrentWidthPx = hasMode ? (int)devMode.dmPelsWidth : null,
                CurrentHeightPx = hasMode ? (int)devMode.dmPelsHeight : null,
                // Independent per-monitor logical DPI desktop resolution is not queried via EnumDisplaySettingsExW;
                // leave null instead of duplicating physical dmPelsWidth/Height as a fake independent measurement.
                DesktopEffectiveWidthPx = null,
                DesktopEffectiveHeightPx = null,
                RefreshRateHz = hasMode && devMode.dmDisplayFrequency > 0 ? (int)devMode.dmDisplayFrequency : null,
                Orientation = hasMode ? MapOrientation(devMode.dmDisplayOrientation) : null,
                ScalePercent = null, // Requires per-monitor DPI awareness context; explicitly left unavailable rather than guessed
                VideoOutputTechnologyRaw = linkTech,
                EdidAvailability = hasEdid ? "Available" : "NotAvailable",
                EdidManufacturerId = mfrId,
                EdidProductId = prodId,
                EdidSerialNumber = serial,
                EdidManufactureYear = mfgYear,
                EdidManufactureWeek = mfgWeek,
                ColorDepthBits = hasMode && devMode.dmBitsPerPel > 0 ? (int)devMode.dmBitsPerPel : null,
                HdrStatus = "NotAvailable"
            });

            adapter = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
        }

        return list.ToImmutable();
    }

    private static string? NormalizeWmiInstance(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var idx = raw.LastIndexOf('_');
        return idx > 0 ? raw[..idx] : raw;
    }

    private static string? ExtractMonitorPnpId(string? deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return null;
        // Format: MONITOR\GSM5B55\{4d36e96e-...}\0001 -> match prefix or return full
        var parts = deviceId.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 2 ? $"{parts[0]}\\{parts[1]}" : deviceId;
    }

    private static string? DecodeUInt16Ascii(IReadOnlyDictionary<string, object?>? row, string key)
    {
        if (row is null || !row.TryGetValue(key, out var val) || val is null) return null;
        if (val is ushort[] arr)
        {
            var sb = new StringBuilder();
            foreach (var c in arr)
            {
                if (c == 0) break;
                if (c >= 32 && c <= 126) sb.Append((char)c);
            }
            var s = sb.ToString().Trim();
            return string.IsNullOrWhiteSpace(s) ? null : s;
        }
        return val.ToString();
    }

    private static int? TryToInt(IReadOnlyDictionary<string, object?>? row, string key)
    {
        if (row is null || !row.TryGetValue(key, out var val) || val is null) return null;
        return int.TryParse(val.ToString(), out var i) && i > 0 ? i : null;
    }

    private static string MapOrientation(uint o) => o switch
    {
        0 => "Landscape (0°)",
        1 => "Portrait (90°)",
        2 => "Landscape Flipped (180°)",
        3 => "Portrait Flipped (270°)",
        _ => $"Unknown ({o})"
    };

    private static string MapVideoOutputTechnology(long tech) => tech switch
    {
        0 => "HD15 (VGA)",
        4 => "DVI",
        5 => "HDMI",
        6 => "LVDS",
        10 => "DisplayPort External",
        11 => "DisplayPort Embedded (eDP)",
        15 => "Internal",
        0x80000000 => "Internal",
        -1 or -2 => "Other/Uninitialized",
        _ => $"D3DKMDT_VIDEO_OUTPUT_TECHNOLOGY({tech})"
    };

    private static bool ContainsAny(string? src, params string[] tokens)
    {
        if (string.IsNullOrWhiteSpace(src)) return false;
        foreach (var t in tokens)
            if (src.Contains(t, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAY_DEVICEW
    {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string DeviceKey;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODEW
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public ushort dmSpecVersion;
        public ushort dmDriverVersion;
        public ushort dmSize;
        public ushort dmDriverExtra;
        public uint dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public uint dmDisplayOrientation;
        public uint dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel;
        public uint dmPelsWidth;
        public uint dmPelsHeight;
        public uint dmDisplayFlags;
        public uint dmDisplayFrequency;
        public uint dmICMMethod;
        public uint dmICMIntent;
        public uint dmMediaType;
        public uint dmDitherType;
        public uint dmReserved1;
        public uint dmReserved2;
        public uint dmPanningWidth;
        public uint dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplayDevicesW(string? lpDevice, uint iDevNum, ref DISPLAY_DEVICEW lpDisplayDevice, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettingsExW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode, uint dwFlags);
}
