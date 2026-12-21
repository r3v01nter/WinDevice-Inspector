using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;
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
        var ccdByGdi = QueryCcdActiveDisplays();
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

            var matchedWmiKey = hasMonitor ? FindMatchingWmiInstanceKey(monitor.DeviceID, wmiByInstance.Keys, connByInstance.Keys) : null;
            var pnpId = matchedWmiKey ?? (hasMonitor ? ExtractMonitorPnpId(monitor.DeviceID) : null);
            IReadOnlyDictionary<string, object?>? wmiRow = null;
            IReadOnlyDictionary<string, object?>? connRow = null;
            if (!string.IsNullOrWhiteSpace(matchedWmiKey))
            {
                wmiByInstance.TryGetValue(matchedWmiKey, out wmiRow);
                connByInstance.TryGetValue(matchedWmiKey, out connRow);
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

            var edidTiming = ParseRegistryEdidTiming(pnpId);
            var supportedModes = QuerySupportedModesSummary(adapter.DeviceName);
            ccdByGdi.TryGetValue(adapter.DeviceName, out var ccd);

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
                DesktopEffectiveWidthPx = ccd?.DesktopW,
                DesktopEffectiveHeightPx = ccd?.DesktopH,
                ActiveSignalWidthPx = ccd?.ActiveSignalW,
                ActiveSignalHeightPx = ccd?.ActiveSignalH,
                ActiveSignalRefreshHz = ccd?.ActiveSignalHz,
                RefreshRateHz = hasMode && devMode.dmDisplayFrequency > 0 ? (int)devMode.dmDisplayFrequency : null,
                Orientation = hasMode ? MapOrientation(devMode.dmDisplayOrientation) : null,
                ScalePercent = hasMode && isAttached ? TryQueryMonitorScalePercent(devMode.dmPositionX + 1, devMode.dmPositionY + 1) : null,
                VideoOutputTechnologyRaw = linkTech,
                EdidAvailability = hasEdid || edidTiming.EdidBytesLength > 0 ? "Available" : "NotAvailable",
                EdidManufacturerId = mfrId,
                EdidProductId = prodId,
                EdidSerialNumber = serial,
                EdidManufactureYear = mfgYear,
                EdidManufactureWeek = mfgWeek,
                EdidRawByteLength = edidTiming.EdidBytesLength,
                ColorDepthBits = hasMode && devMode.dmBitsPerPel > 0 ? (int)devMode.dmBitsPerPel : null,
                HdrStatus = ccd?.HdrStatus ?? "NotAvailable",
                ConnectedGpuName = string.IsNullOrWhiteSpace(adapter.DeviceString) ? null : adapter.DeviceString.Trim(),
                PhysicalWidthCm = edidTiming.WidthCm,
                PhysicalHeightCm = edidTiming.HeightCm,
                DiagonalInches = edidTiming.DiagonalInches,
                BitsPerColorChannel = ccd?.BitsPerChannel ?? edidTiming.BitsPerChannel,
                PixelClockKHz = edidTiming.PixelClockKHz,
                HTotal = edidTiming.HTotal,
                VTotal = edidTiming.VTotal,
                HFrontPorch = edidTiming.HFrontPorch,
                HSyncWidth = edidTiming.HSyncWidth,
                HPolarity = edidTiming.HPolarity,
                VFrontPorch = edidTiming.VFrontPorch,
                VSyncWidth = edidTiming.VSyncWidth,
                VPolarity = edidTiming.VPolarity,
                ScanType = edidTiming.ScanType,
                SupportedModesSummary = supportedModes
            });

            adapter = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
        }

        return list.ToImmutable();
    }

    private sealed record EdidTimingInfo(
        int? EdidBytesLength,
        int? WidthCm,
        int? HeightCm,
        double? DiagonalInches,
        int? BitsPerChannel,
        int? PixelClockKHz,
        int? HTotal,
        int? VTotal,
        int? HFrontPorch,
        int? HSyncWidth,
        string? HPolarity,
        int? VFrontPorch,
        int? VSyncWidth,
        string? VPolarity,
        string? ScanType);

    private static EdidTimingInfo ParseRegistryEdidTiming(string? pnpId)
    {
        if (string.IsNullOrWhiteSpace(pnpId))
            return new EdidTimingInfo(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\{pnpId}\Device Parameters", false);
            if (key?.GetValue("EDID") is not byte[] edid || edid.Length < 128)
                return new EdidTimingInfo(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);

            int? widthCm = edid[21] > 0 ? edid[21] : null;
            int? heightCm = edid[22] > 0 ? edid[22] : null;
            double? diag = (widthCm.HasValue && heightCm.HasValue)
                ? Math.Round(Math.Sqrt(widthCm.Value * widthCm.Value + heightCm.Value * heightCm.Value) / 2.54, 1)
                : null;

            int? bpc = null;
            if ((edid[20] & 0x80) != 0) // Digital input
            {
                bpc = ((edid[20] >> 4) & 0x07) switch
                {
                    1 => 6,
                    2 => 8,
                    3 => 10,
                    4 => 12,
                    5 => 14,
                    6 => 16,
                    _ => null
                };
            }

            // First Detailed Timing Descriptor at offset 54
            int rawClk = edid[54] | (edid[55] << 8);
            if (rawClk == 0)
                return new EdidTimingInfo(edid.Length, widthCm, heightCm, diag, bpc, null, null, null, null, null, null, null, null, null, null);

            int pixelClockKHz = rawClk * 10;
            int hActive = edid[56] | ((edid[58] & 0xF0) << 4);
            int hBlank = edid[57] | ((edid[58] & 0x0F) << 8);
            int vActive = edid[59] | ((edid[61] & 0xF0) << 4);
            int vBlank = edid[60] | ((edid[61] & 0x0F) << 8);
            int hFront = edid[62] | ((edid[65] & 0xC0) << 2);
            int hSync = edid[63] | ((edid[65] & 0x30) << 4);
            int vFront = ((edid[64] >> 4) & 0x0F) | ((edid[65] & 0x0C) << 2);
            int vSync = (edid[64] & 0x0F) | ((edid[65] & 0x03) << 4);

            byte flags = edid[71];
            string scanType = (flags & 0x80) != 0 ? "隔行扫描 (Interlaced)" : "逐行扫描 (Progressive)";
            string hPol = (flags & 0x02) != 0 ? "正 (+)" : "负 (-)";
            string vPol = (flags & 0x04) != 0 ? "正 (+)" : "负 (-)";

            return new EdidTimingInfo(
                edid.Length, widthCm, heightCm, diag, bpc,
                pixelClockKHz,
                hActive + hBlank,
                vActive + vBlank,
                hFront, hSync, hPol,
                vFront, vSync, vPol,
                scanType);
        }
        catch
        {
            return new EdidTimingInfo(null, null, null, null, null, null, null, null, null, null, null, null, null, null, null);
        }
    }

    private static string? QuerySupportedModesSummary(string deviceName)
    {
        try
        {
            var resMaxHz = new Dictionary<(int W, int H), int>();
            int modeIdx = 0;
            var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            while (EnumDisplaySettingsExW(deviceName, modeIdx++, ref dm, 0) && modeIdx < 512)
            {
                if (dm.dmPelsWidth > 0 && dm.dmPelsHeight > 0 && dm.dmDisplayFrequency > 0)
                {
                    var key = ((int)dm.dmPelsWidth, (int)dm.dmPelsHeight);
                    if (!resMaxHz.TryGetValue(key, out var cur) || dm.dmDisplayFrequency > cur)
                        resMaxHz[key] = (int)dm.dmDisplayFrequency;
                }
                dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
            }
            if (resMaxHz.Count == 0) return null;
            return string.Join(" · ", resMaxHz
                .OrderByDescending(kv => (long)kv.Key.W * kv.Key.H)
                .ThenByDescending(kv => kv.Value)
                .Take(8)
                .Select(kv => $"{kv.Key.W}×{kv.Key.H}@{kv.Value}Hz"));
        }
        catch
        {
            return null;
        }
    }

    private static string? FindMatchingWmiInstanceKey(
        string? monitorDeviceId,
        IEnumerable<string> wmiKeys,
        IEnumerable<string> connKeys)
    {
        if (string.IsNullOrWhiteSpace(monitorDeviceId)) return null;
        var parts = monitorDeviceId.Split('\\', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2) return null;
        var hwId = parts[1];
        var needle = $"\\{hwId}\\";

        foreach (var k in wmiKeys)
        {
            if (k.Contains(needle, StringComparison.OrdinalIgnoreCase))
                return k;
        }
        foreach (var k in connKeys)
        {
            if (k.Contains(needle, StringComparison.OrdinalIgnoreCase))
                return k;
        }
        return null;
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

    private sealed record CcdDisplayInfo(
        int? DesktopW,
        int? DesktopH,
        int? ActiveSignalW,
        int? ActiveSignalH,
        double? ActiveSignalHz,
        string HdrStatus,
        int? BitsPerChannel);

    private static Dictionary<string, CcdDisplayInfo> QueryCcdActiveDisplays()
    {
        var map = new Dictionary<string, CcdDisplayInfo>(StringComparer.OrdinalIgnoreCase);
        try
        {
            const uint QDC_ONLY_ACTIVE_PATHS = 0x00000002;
            if (GetDisplayConfigBufferSizes(QDC_ONLY_ACTIVE_PATHS, out uint pathCount, out uint modeCount) != 0 || pathCount == 0)
                return map;

            var paths = new DISPLAYCONFIG_PATH_INFO[pathCount];
            var modes = new DISPLAYCONFIG_MODE_INFO[modeCount];
            if (QueryDisplayConfig(QDC_ONLY_ACTIVE_PATHS, ref pathCount, paths, ref modeCount, modes, IntPtr.Zero) != 0)
                return map;

            for (int i = 0; i < pathCount; i++)
            {
                var p = paths[i];
                var srcName = new DISPLAYCONFIG_SOURCE_DEVICE_NAME
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = 1, // DISPLAYCONFIG_DEVICE_INFO_GET_SOURCE_NAME
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_SOURCE_DEVICE_NAME>(),
                        adapterId = p.sourceInfo.adapterId,
                        id = p.sourceInfo.id
                    }
                };
                if (DisplayConfigGetDeviceInfo(ref srcName) != 0 || string.IsNullOrWhiteSpace(srcName.viewGdiDeviceName))
                    continue;

                int? deskW = null, deskH = null;
                if (p.sourceInfo.modeInfoIdx < modeCount && modes[p.sourceInfo.modeInfoIdx].infoType == 2) // SOURCE
                {
                    deskW = (int)modes[p.sourceInfo.modeInfoIdx].modeUnion.sourceMode.width;
                    deskH = (int)modes[p.sourceInfo.modeInfoIdx].modeUnion.sourceMode.height;
                }

                int? sigW = null, sigH = null;
                double? sigHz = null;
                if (p.targetInfo.modeInfoIdx < modeCount && modes[p.targetInfo.modeInfoIdx].infoType == 1) // TARGET
                {
                    var tvsi = modes[p.targetInfo.modeInfoIdx].modeUnion.targetMode.targetVideoSignalInfo;
                    if (tvsi.activeSize.cx > 0 && tvsi.activeSize.cy > 0)
                    {
                        sigW = (int)tvsi.activeSize.cx;
                        sigH = (int)tvsi.activeSize.cy;
                    }
                    if (tvsi.vSyncFreq.Denominator > 0)
                        sigHz = Math.Round((double)tvsi.vSyncFreq.Numerator / tvsi.vSyncFreq.Denominator, 2);
                }

                string hdrStatus = "NotAvailable";
                int? bpc = null;
                var advColor = new DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
                {
                    header = new DISPLAYCONFIG_DEVICE_INFO_HEADER
                    {
                        type = 9, // DISPLAYCONFIG_DEVICE_INFO_GET_ADVANCED_COLOR_INFO
                        size = (uint)Marshal.SizeOf<DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO>(),
                        adapterId = p.targetInfo.adapterId,
                        id = p.targetInfo.id
                    }
                };
                if (DisplayConfigGetDeviceInfo(ref advColor) == 0)
                {
                    bool supported = (advColor.value & 0x1) != 0;
                    bool enabled = (advColor.value & 0x2) != 0;
                    hdrStatus = enabled ? "已开启 HDR" : (supported ? "支持 HDR (未开启)" : "标准动态范围 (SDR)");
                    if (advColor.bitsPerColorChannel > 0)
                        bpc = (int)advColor.bitsPerColorChannel;
                }

                map[srcName.viewGdiDeviceName] = new CcdDisplayInfo(deskW, deskH, sigW, sigH, sigHz, hdrStatus, bpc);
            }
        }
        catch { }
        return map;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint LowPart; public int HighPart; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_RATIONAL { public uint Numerator; public uint Denominator; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_2DREGION { public uint cx; public uint cy; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_VIDEO_SIGNAL_INFO
    {
        public ulong pixelRate;
        public DISPLAYCONFIG_RATIONAL hSyncFreq;
        public DISPLAYCONFIG_RATIONAL vSyncFreq;
        public DISPLAYCONFIG_2DREGION activeSize;
        public DISPLAYCONFIG_2DREGION totalSize;
        public uint videoStandard;
        public uint scanLineOrdering;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_TARGET_MODE { public DISPLAYCONFIG_VIDEO_SIGNAL_INFO targetVideoSignalInfo; }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_SOURCE_MODE
    {
        public uint width;
        public uint height;
        public uint pixelFormat;
        public int positionX;
        public int positionY;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct DISPLAYCONFIG_MODE_INFO_UNION
    {
        [FieldOffset(0)] public DISPLAYCONFIG_TARGET_MODE targetMode;
        [FieldOffset(0)] public DISPLAYCONFIG_SOURCE_MODE sourceMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_MODE_INFO
    {
        public uint infoType;
        public uint id;
        public LUID adapterId;
        public DISPLAYCONFIG_MODE_INFO_UNION modeUnion;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_SOURCE_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_TARGET_INFO
    {
        public LUID adapterId;
        public uint id;
        public uint modeInfoIdx;
        public uint outputTechnology;
        public uint rotation;
        public uint scaling;
        public DISPLAYCONFIG_RATIONAL refreshRate;
        public uint scanLineOrdering;
        [MarshalAs(UnmanagedType.Bool)] public bool targetAvailable;
        public uint statusFlags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_PATH_INFO
    {
        public DISPLAYCONFIG_PATH_SOURCE_INFO sourceInfo;
        public DISPLAYCONFIG_PATH_TARGET_INFO targetInfo;
        public uint flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_DEVICE_INFO_HEADER
    {
        public uint type;
        public uint size;
        public LUID adapterId;
        public uint id;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DISPLAYCONFIG_SOURCE_DEVICE_NAME
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string viewGdiDeviceName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO
    {
        public DISPLAYCONFIG_DEVICE_INFO_HEADER header;
        public uint value;
        public uint colorEncoding;
        public uint bitsPerColorChannel;
    }

    [DllImport("user32.dll")]
    private static extern int GetDisplayConfigBufferSizes(uint flags, out uint numPathArrayElements, out uint numModeInfoArrayElements);

    [DllImport("user32.dll")]
    private static extern int QueryDisplayConfig(uint flags, ref uint numPathArrayElements, [Out] DISPLAYCONFIG_PATH_INFO[] pathArray, ref uint numModeInfoArrayElements, [Out] DISPLAYCONFIG_MODE_INFO[] modeInfoArray, IntPtr currentTopologyId);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_SOURCE_DEVICE_NAME requestPacket);

    [DllImport("user32.dll")]
    private static extern int DisplayConfigGetDeviceInfo(ref DISPLAYCONFIG_GET_ADVANCED_COLOR_INFO requestPacket);

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT { public int X; public int Y; }

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromPoint(POINT pt, uint dwFlags);

    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr hmonitor, int dpiType, out uint dpiX, out uint dpiY);

    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);

    private static int? TryQueryMonitorScalePercent(int x, int y)
    {
        IntPtr prevCtx = IntPtr.Zero;
        bool switched = false;
        try
        {
            // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = (IntPtr)(-4)
            try
            {
                prevCtx = SetThreadDpiAwarenessContext(new IntPtr(-4));
                switched = prevCtx != IntPtr.Zero;
            }
            catch (EntryPointNotFoundException) { /* Pre-Win10 1703: fall back to current awareness */ }
            catch (DllNotFoundException) { }

            var hMon = MonitorFromPoint(new POINT { X = x, Y = y }, 0 /* MONITOR_DEFAULTTONULL */);
            if (hMon == IntPtr.Zero) return null;

            if (GetDpiForMonitor(hMon, 0 /* MDT_EFFECTIVE_DPI */, out uint dpiX, out _) == 0 && dpiX >= 48 && dpiX <= 960)
            {
                return (int)Math.Round(dpiX * 100.0 / 96.0);
            }
        }
        catch (DllNotFoundException) { /* Windows 7 / Server 2008 R2 lacks shcore.dll */ }
        catch (EntryPointNotFoundException) { }
        catch { }
        finally
        {
            if (switched && prevCtx != IntPtr.Zero)
            {
                try { SetThreadDpiAwarenessContext(prevCtx); } catch { }
            }
        }
        return null;
    }
}
