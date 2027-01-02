using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Native;

public sealed record UsbHubEnumerationOutcome(
    ImmutableArray<UsbHubPortInfo> Ports,
    ImmutableArray<string> Warnings,
    bool Supported = true);

public interface IUsbHubClient
{
    UsbHubEnumerationOutcome EnumerateHubPorts(CancellationToken cancellationToken);
}

/// <summary>
/// T1 只读 USB Hub / 端口静态枚举客户端。
/// 严格仅使用 GENERIC_READ 与 6 个只读 IOCTL 白名单（零写/复位/断电命令）。
/// </summary>
public sealed class NativeUsbHubClient : IUsbHubClient
{
    // Read-only IOCTL whitelist (METHOD_BUFFERED, FILE_DEVICE_USB = 0x22)
    private const uint IoctlUsbGetNodeInformation = 0x00220408;              // USB_GET_NODE_INFORMATION (258)
    private const uint IoctlUsbGetNodeConnectionName = 0x00220414;          // USB_GET_NODE_CONNECTION_NAME (261)
    private const uint IoctlUsbGetNodeConnectionDriverKeyName = 0x00220420; // USB_GET_NODE_CONNECTION_DRIVERKEY_NAME (264)
    private const uint IoctlUsbGetNodeConnectionInformationEx = 0x00220448; // USB_GET_NODE_CONNECTION_INFORMATION_EX (274)
    private const uint IoctlUsbGetPortConnectorProperties = 0x00220458;   // USB_GET_PORT_CONNECTOR_PROPERTIES (279)
    private const uint IoctlUsbGetNodeConnectionInformationExV2 = 0x0022045C; // USB_GET_NODE_CONNECTION_INFORMATION_EX_V2 (280)

    private const uint GenericRead = 0x80000000;
    private const uint FileShareRead = 0x00000001;
    private const uint FileShareWrite = 0x00000002;
    private const uint OpenExisting = 3;
    private const uint DigcfPresent = 0x00000002;
    private const uint DigcfDeviceInterface = 0x00000010;
    private const int MaxHubRecursionDepth = 8;

    private static readonly Guid GuidDevInterfaceUsbHub = new("F18A0E88-C30C-11D0-8815-00A0C906BED8");

    public UsbHubEnumerationOutcome EnumerateHubPorts(CancellationToken cancellationToken)
    {
        var ports = new List<UsbHubPortInfo>();
        var warnings = new List<string>();
        var visitedHubPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            var rootHubs = EnumerateHubInterfacePaths(warnings);
            foreach (var hubPath in rootHubs)
            {
                cancellationToken.ThrowIfCancellationRequested();
                WalkHubRecursive(hubPath, depth: 0, visitedHubPaths, ports, warnings, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add($"USB_HUB_ENUM_FAILED: {ex.GetType().Name}: {ex.Message}");
        }

        var sorted = ports
            .OrderBy(static p => p.HubInstanceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static p => p.PortIndex)
            .ToImmutableArray();

        return new UsbHubEnumerationOutcome(sorted, warnings.ToImmutableArray(), Supported: true);
    }

    private static void WalkHubRecursive(
        string hubDevicePath,
        int depth,
        HashSet<string> visited,
        List<UsbHubPortInfo> outPorts,
        List<string> warnings,
        CancellationToken ct)
    {
        if (depth > MaxHubRecursionDepth)
        {
            warnings.Add($"USB_HUB_MAX_DEPTH_REACHED ({MaxHubRecursionDepth})");
            return;
        }
        var normalized = NormalizeDevicePath(hubDevicePath);
        if (!visited.Add(normalized))
            return;

        using var hHub = CreateFileW(
            normalized,
            GenericRead,
            FileShareRead | FileShareWrite,
            IntPtr.Zero,
            OpenExisting,
            0,
            IntPtr.Zero);

        if (hHub.IsInvalid)
        {
            var err = Marshal.GetLastWin32Error();
            warnings.Add($"USB_HUB_OPEN_FAILED(Win32={err}): {ExtractHubDisplayId(normalized)}");
            return;
        }

        int numPorts = QueryHubPortCount(hHub, out var nodeInfoErr);
        if (numPorts <= 0 || numPorts > 255)
        {
            warnings.Add($"USB_HUB_NODE_INFO_FAILED({ExtractHubDisplayId(normalized)}): {nodeInfoErr ?? $"invalid port count {numPorts}"}");
            return;
        }

        var hubLabel = ExtractHubDisplayId(normalized);
        var childHubPaths = new List<string>();

        for (int portIdx = 1; portIdx <= numPorts; portIdx++)
        {
            ct.ThrowIfCancellationRequested();
            var portInfo = QuerySinglePort(hHub, hubLabel, portIdx, out var nestedHubPath);
            outPorts.Add(portInfo);
            if (!string.IsNullOrWhiteSpace(nestedHubPath))
                childHubPaths.Add(nestedHubPath);
        }

        foreach (var child in childHubPaths)
            WalkHubRecursive(child, depth + 1, visited, outPorts, warnings, ct);
    }

    private static int QueryHubPortCount(SafeFileHandle hHub, out string? errorNote)
    {
        errorNote = null;
        // USB_NODE_INFORMATION is 76 bytes on x86/x64 (NodeType(4) + USB_HUB_INFORMATION(72)).
        var buf = new byte[76];
        if (!DeviceIoControl(hHub, IoctlUsbGetNodeInformation, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, IntPtr.Zero))
        {
            errorNote = $"Win32={Marshal.GetLastWin32Error()}";
            return 0;
        }
        if (ret < 12)
        {
            errorNote = $"short buffer ({ret} bytes)";
            return 0;
        }
        // NodeType == 0 (UsbHub); NumberOfPorts is at offset 4 + 2 = 6 (USB_HUB_DESCRIPTOR: bDescLength(1), bDescriptorType(1), bNumberOfPorts(1))
        uint nodeType = BitConverter.ToUInt32(buf, 0);
        if (nodeType != 0)
        {
            errorNote = $"unexpected NodeType={nodeType}";
            return 0;
        }
        return buf[6];
    }

    private static UsbHubPortInfo QuerySinglePort(SafeFileHandle hHub, string hubLabel, int portIdx, out string? nestedHubPath)
    {
        nestedHubPath = null;

        // 1. USB_NODE_CONNECTION_INFORMATION_EX (35 bytes packed: ConnectionIndex(4) + DeviceDescriptor(18) + CurrentConfigurationValue(1) + Speed(1) + DeviceIsHub(1) + DeviceAddress(2) + NumberOfOpenPipes(4) + ConnectionStatus(4))
        var exBuf = new byte[64];
        BitConverter.GetBytes((uint)portIdx).CopyTo(exBuf, 0);
        bool exOk = DeviceIoControl(hHub, IoctlUsbGetNodeConnectionInformationEx, exBuf, (uint)exBuf.Length, exBuf, (uint)exBuf.Length, out uint exRet, IntPtr.Zero) && exRet >= 35;

        string connStatus = "Unknown";
        bool isOccupied = false;
        string? vid = null, pid = null, usbVer = null;
        string speedTier = "Unknown";
        string speedSource = "Unavailable";
        bool isHub = false;
        string? errDetail = null;

        if (exOk)
        {
            uint statusRaw = BitConverter.ToUInt32(exBuf, 31);
            connStatus = MapConnectionStatus(statusRaw);
            isOccupied = statusRaw == 1; // DeviceConnected

            if (isOccupied)
            {
                ushort bcdUsb = BitConverter.ToUInt16(exBuf, 6);
                ushort idVendor = BitConverter.ToUInt16(exBuf, 12);
                ushort idProduct = BitConverter.ToUInt16(exBuf, 14);
                byte rawSpeed = exBuf[23];
                isHub = exBuf[24] != 0;

                if (idVendor != 0 || idProduct != 0)
                {
                    vid = idVendor.ToString("X4");
                    pid = idProduct.ToString("X4");
                }
                if (bcdUsb > 0)
                    usbVer = $"{(bcdUsb >> 8):X}.{(bcdUsb & 0xFF):X2}";

                (speedTier, speedSource) = MapExSpeed(rawSpeed);
            }
        }
        else
        {
            errDetail = $"EX_IOCTL_FAILED(Win32={Marshal.GetLastWin32Error()})";
        }

        // 2. USB_NODE_CONNECTION_INFORMATION_EX_V2 (16 bytes: ConnectionIndex(4) + Length(4) + SupportedUsbProtocols(4) + Flags(4))
        bool? supportsSs = null;
        bool? supportsSsp = null;
        string? downgradeNote = null;
        var v2Buf = new byte[16];
        BitConverter.GetBytes((uint)portIdx).CopyTo(v2Buf, 0);
        BitConverter.GetBytes((uint)v2Buf.Length).CopyTo(v2Buf, 4);
        BitConverter.GetBytes(0x07u).CopyTo(v2Buf, 8); // Usb110 | Usb200 | Usb300
        if (DeviceIoControl(hHub, IoctlUsbGetNodeConnectionInformationExV2, v2Buf, (uint)v2Buf.Length, v2Buf, (uint)v2Buf.Length, out uint v2Ret, IntPtr.Zero) && v2Ret >= 16)
        {
            uint supported = BitConverter.ToUInt32(v2Buf, 8);
            uint flags = BitConverter.ToUInt32(v2Buf, 12);
            supportsSs = (supported & 0x04u) != 0;
            bool operatingSuperSpeed = (flags & 0x01u) != 0;
            bool capableSuperSpeed = (flags & 0x02u) != 0;
            bool operatingSsp = (flags & 0x04u) != 0;
            bool capableSsp = (flags & 0x08u) != 0;
            supportsSsp = capableSsp || operatingSsp;

            if (isOccupied)
            {
                if (operatingSsp)
                {
                    speedTier = "SuperSpeedPlus_10Gbps+";
                    speedSource = "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2";
                }
                else if (operatingSuperSpeed)
                {
                    speedTier = "SuperSpeed_5Gbps";
                    speedSource = "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX_V2";
                }
                else if ((capableSuperSpeed || capableSsp) && !operatingSuperSpeed && !operatingSsp)
                {
                    downgradeNote = "Device reports USB3 capability but operates below SuperSpeed (check cable/connector/port).";
                }
            }
        }

        // 3. USB_PORT_CONNECTOR_PROPERTIES (companion port & user-connectable)
        int? companionPort = null;
        string? companionNote = null;
        bool? isUserConnectable = null;
        var cpBuf = new byte[528];
        BitConverter.GetBytes((uint)portIdx).CopyTo(cpBuf, 0);
        BitConverter.GetBytes((uint)cpBuf.Length).CopyTo(cpBuf, 4);
        if (DeviceIoControl(hHub, IoctlUsbGetPortConnectorProperties, cpBuf, (uint)cpBuf.Length, cpBuf, (uint)cpBuf.Length, out uint cpRet, IntPtr.Zero) && cpRet >= 12)
        {
            uint props = BitConverter.ToUInt32(cpBuf, 8);
            isUserConnectable = (props & 0x01u) != 0;
            if (cpRet >= 16)
            {
                ushort compIdx = BitConverter.ToUInt16(cpBuf, 12);
                if (compIdx > 0)
                {
                    companionPort = compIdx;
                    companionNote = $"Companion port #{compIdx} (shared physical USB2/USB3 connector; logical ports are not separate sockets)";
                }
            }
        }

        // 4. Optional driver key name & nested hub path (only when connected)
        string? driverKey = null;
        if (isOccupied)
        {
            driverKey = QueryUnicodeNameIoctl(hHub, IoctlUsbGetNodeConnectionDriverKeyName, portIdx);
            if (isHub)
            {
                var relHub = QueryUnicodeNameIoctl(hHub, IoctlUsbGetNodeConnectionName, portIdx);
                if (!string.IsNullOrWhiteSpace(relHub))
                    nestedHubPath = NormalizeDevicePath(relHub);
            }
        }

        return new UsbHubPortInfo
        {
            HubInstanceId = hubLabel,
            PortIndex = portIdx,
            ConnectionStatus = connStatus,
            IsOccupied = isOccupied,
            VendorId = vid,
            ProductId = pid,
            NegotiatedSpeedTier = isOccupied ? speedTier : "NoDevice",
            SpeedSource = isOccupied ? speedSource : "PortEmpty",
            UsbVersionText = usbVer,
            CompanionPortNumber = companionPort,
            CompanionPortNote = companionNote,
            IsExternalConnector = isUserConnectable,
            SupportsSuperSpeed = supportsSs,
            SupportsSuperSpeedPlus = supportsSsp,
            LinkDowngradeNote = downgradeNote,
            DriverKeyName = driverKey,
            ErrorDetail = errDetail
        };
    }

    private static string? QueryUnicodeNameIoctl(SafeFileHandle hHub, uint ioctl, int portIdx)
    {
        var buf = new byte[524]; // ConnectionIndex(4) + ActualLength(4) + WCHAR[]
        BitConverter.GetBytes((uint)portIdx).CopyTo(buf, 0);
        if (!DeviceIoControl(hHub, ioctl, buf, (uint)buf.Length, buf, (uint)buf.Length, out uint ret, IntPtr.Zero) || ret < 10)
            return null;
        int actualLen = (int)BitConverter.ToUInt32(buf, 4);
        int avail = Math.Min(Math.Max(0, actualLen - 8), buf.Length - 8);
        if (avail <= 2) return null;
        return Encoding.Unicode.GetString(buf, 8, avail).TrimEnd('\0');
    }

    private static (string Tier, string Source) MapExSpeed(byte rawSpeed) => rawSpeed switch
    {
        0 => ("LowSpeed_1.5Mbps", "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX"),
        1 => ("FullSpeed_12Mbps", "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX"),
        2 => ("HighSpeed_480Mbps", "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX"),
        3 => ("SuperSpeed_5Gbps", "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX"),
        _ => ($"Unknown({rawSpeed})", "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX")
    };

    private static string MapConnectionStatus(uint status) => status switch
    {
        0 => "NoDeviceConnected",
        1 => "DeviceConnected",
        2 => "DeviceFailedEnumeration",
        3 => "DeviceGeneralFailure",
        4 => "DeviceCausedOvercurrent",
        5 => "DeviceNotEnoughPower",
        6 => "DeviceNotEnoughBandwidth",
        7 => "DeviceHubNestedTooDeeply",
        8 => "DeviceInLegacyHub",
        _ => $"Unknown({status})"
    };

    private static List<string> EnumerateHubInterfacePaths(List<string> warnings)
    {
        var list = new List<string>();
        var guid = GuidDevInterfaceUsbHub;
        var hDevInfo = SetupDiGetClassDevsW(ref guid, null, IntPtr.Zero, DigcfPresent | DigcfDeviceInterface);
        if (hDevInfo == IntPtr.Zero || hDevInfo == new IntPtr(-1))
        {
            warnings.Add($"USB_HUB_SETUPDI_FAILED(Win32={Marshal.GetLastWin32Error()})");
            return list;
        }

        try
        {
            const uint ErrorNoMoreItems = 259;
            uint idx = 0;
            while (idx < 256)
            {
                var iface = new SpDeviceInterfaceData { cbSize = Marshal.SizeOf<SpDeviceInterfaceData>() };
                if (!SetupDiEnumDeviceInterfaces(hDevInfo, IntPtr.Zero, ref guid, idx, ref iface))
                {
                    int enumErr = Marshal.GetLastWin32Error();
                    if (enumErr != ErrorNoMoreItems)
                        warnings.Add($"USB_HUB_ENUM_INTERFACES_FAILED(idx={idx}, Win32={enumErr})");
                    break;
                }

                uint required = 0;
                SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref iface, IntPtr.Zero, 0, out required, IntPtr.Zero);
                if (required < 8 || required > 4096)
                {
                    warnings.Add($"USB_HUB_DETAIL_PROBE_FAILED(idx={idx}, required={required}, Win32={Marshal.GetLastWin32Error()})");
                    idx++;
                    continue;
                }

                var detailBuf = Marshal.AllocHGlobal((int)required);
                try
                {
                    Marshal.WriteInt32(detailBuf, IntPtr.Size == 8 ? 8 : 6);
                    if (SetupDiGetDeviceInterfaceDetailW(hDevInfo, ref iface, detailBuf, required, out _, IntPtr.Zero))
                    {
                        var path = Marshal.PtrToStringUni(detailBuf + 4);
                        if (!string.IsNullOrWhiteSpace(path))
                            list.Add(path);
                        else
                            warnings.Add($"USB_HUB_DETAIL_EMPTY_PATH(idx={idx})");
                    }
                    else
                    {
                        warnings.Add($"USB_HUB_DETAIL_FAILED(idx={idx}, Win32={Marshal.GetLastWin32Error()})");
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(detailBuf);
                }
                idx++;
            }
            if (idx >= 256)
                warnings.Add("USB_HUB_ENUM_TRUNCATED(max=256)");
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(hDevInfo);
        }

        return list;
    }

    private static string NormalizeDevicePath(string path) =>
        path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path : $@"\\?\{path}";

    private static string ExtractHubDisplayId(string devicePath)
    {
        var s = devicePath.StartsWith(@"\\?\", StringComparison.Ordinal) ? devicePath[4..] : devicePath;
        int guidTail = s.IndexOf("#{", StringComparison.Ordinal);
        if (guidTail > 0) s = s[..guidTail];
        return s.Replace('#', '\\');
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SpDeviceInterfaceData
    {
        public int cbSize;
        public Guid InterfaceClassGuid;
        public uint Flags;
        public IntPtr Reserved;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName,
        uint dwDesiredAccess,
        uint dwShareMode,
        IntPtr lpSecurityAttributes,
        uint dwCreationDisposition,
        uint dwFlagsAndAttributes,
        IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        byte[] lpInBuffer,
        uint nInBufferSize,
        byte[] lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr SetupDiGetClassDevsW(
        ref Guid ClassGuid,
        string? Enumerator,
        IntPtr hwndParent,
        uint Flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiEnumDeviceInterfaces(
        IntPtr DeviceInfoSet,
        IntPtr DeviceInfoData,
        ref Guid InterfaceClassGuid,
        uint MemberIndex,
        ref SpDeviceInterfaceData DeviceInterfaceData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(
        IntPtr DeviceInfoSet,
        ref SpDeviceInterfaceData DeviceInterfaceData,
        IntPtr DeviceInterfaceDetailData,
        uint DeviceInterfaceDetailDataSize,
        out uint RequiredSize,
        IntPtr DeviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);
}
