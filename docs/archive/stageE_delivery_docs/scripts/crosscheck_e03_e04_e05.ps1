<#
.SYNOPSIS
  Independent read-only Windows 11 cross-check for E03 (Display), E04 (Audio Endpoints), and E05 (USB Topology).
  Does NOT call WinDeviceInspector assemblies; uses independent Windows APIs / CIM / PnP commands.
#>
$ErrorActionPreference = 'Continue'

Write-Host "=== E03 DISPLAY INDEPENDENT CROSS-CHECK ==="
Add-Type -AssemblyName System.Windows.Forms
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class IndependentDisplayProbe {
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DISPLAY_DEVICEW {
        public int cb;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string DeviceName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceString;
        public uint StateFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceID;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string DeviceKey;
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct DEVMODEW {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public ushort dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public uint dmFields;
        public int dmPositionX, dmPositionY;
        public uint dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public ushort dmLogPixels;
        public uint dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public uint dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplayDevicesW(string lpDevice, uint iDevNum, ref DISPLAY_DEVICEW lpDisplayDevice, uint dwFlags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool EnumDisplaySettingsExW(string lpszDeviceName, int iModeNum, ref DEVMODEW lpDevMode, uint dwFlags);
    public static string DumpActiveModes() {
        var sb = new System.Text.StringBuilder();
        uint i = 0;
        var dd = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
        while (EnumDisplayDevicesW(null, i++, ref dd, 0)) {
            if ((dd.StateFlags & 1) != 0) {
                var dm = new DEVMODEW { dmSize = (ushort)Marshal.SizeOf<DEVMODEW>() };
                if (EnumDisplaySettingsExW(dd.DeviceName, -1, ref dm, 0)) {
                    sb.AppendLine(string.Format("{0} | Primary={1} | PhysicalActiveMode={2}x{3}@{4}Hz | Orientation={5} | Bpp={6}",
                        dd.DeviceName, (dd.StateFlags & 4) != 0, dm.dmPelsWidth, dm.dmPelsHeight, dm.dmDisplayFrequency, dm.dmDisplayOrientation, dm.dmBitsPerPel));
                }
            }
            dd = new DISPLAY_DEVICEW { cb = Marshal.SizeOf<DISPLAY_DEVICEW>() };
        }
        return sb.ToString();
    }
}
"@
Write-Host "[Independent Win32 Active Physical Display Modes]"
[IndependentDisplayProbe]::DumpActiveModes()
Write-Host "[WinForms Screen.AllScreens (DPI-Scaled Logical Desktop Bounds in Non-DPI-Aware Host)]"
[System.Windows.Forms.Screen]::AllScreens | Select-Object DeviceName, Primary, Bounds | Format-Table -AutoSize
Write-Host "[WMI root\wmi WmiMonitorID]"
Get-CimInstance -Namespace root\wmi -ClassName WmiMonitorID | ForEach-Object {
    $mfr = ([char[]]($_.ManufacturerName | Where-Object { $_ -ne 0 })) -join ''
    $prod = ([char[]]($_.ProductCodeID | Where-Object { $_ -ne 0 })) -join ''
    $name = ([char[]]($_.UserFriendlyName | Where-Object { $_ -ne 0 })) -join ''
    [PSCustomObject]@{ Manufacturer=$mfr; Product=$prod; FriendlyName=$name; Year=$_.YearOfManufacture; Week=$_.WeekOfManufacture }
} | Format-Table -AutoSize

Write-Host "`n=== E04 AUDIO ENDPOINTS INDEPENDENT CROSS-CHECK ==="
Write-Host "[PnP AudioEndpoint Class Devices via Get-PnpDevice]"
$audioEps = Get-PnpDevice -Class AudioEndpoint -ErrorAction SilentlyContinue
Write-Host "Get-PnpDevice -Class AudioEndpoint Total Count: $($audioEps.Count)"
$audioEps | Group-Object Status | Select-Object Name, Count | Format-Table -AutoSize
Write-Host "[CIM Win32_SoundDevice]"
Get-CimInstance Win32_SoundDevice | Select-Object Name, Manufacturer, Status | Format-Table -AutoSize

Write-Host "`n=== E05 USB TOPOLOGY INDEPENDENT CROSS-CHECK ==="
$ctrls = @(Get-CimInstance Win32_USBController)
$hubs  = @(Get-CimInstance Win32_USBHub)
$usbPnp = @(Get-CimInstance Win32_PnPEntity | Where-Object { $_.DeviceID -like 'USB\*' })
$knownIds = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($c in $ctrls) { [void]$knownIds.Add($c.DeviceID) }
foreach ($h in $hubs)  { [void]$knownIds.Add($h.DeviceID) }
$usbDevsOnly = @($usbPnp | Where-Object { -not $knownIds.Contains($_.DeviceID) })
$compositeDevs = @($usbDevsOnly | Where-Object { $_.Name -like '*Composite*' -or $_.Name -like '*复合*' })

Write-Host "Win32_USBController Count : $($ctrls.Count)"
Write-Host "Win32_USBHub Count        : $($hubs.Count)"
Write-Host "All USB\* PnP Count       : $($usbPnp.Count)"
Write-Host "USB Devices (excl. Hubs)  : $($usbDevsOnly.Count)"
Write-Host "Composite USB Devices     : $($compositeDevs.Count)"

Write-Host "`n[Sampled Parent-Child Topology Verification via Get-PnpDeviceProperty DEVPKEY_Device_Parent (First 8 USB Devices)]"
$usbDevsOnly | Select-Object -First 8 | ForEach-Object {
    $parentProp = Get-PnpDeviceProperty -InstanceId $_.DeviceID -KeyName 'DEVPKEY_Device_Parent' -ErrorAction SilentlyContinue
    [PSCustomObject]@{
        DeviceName = $_.Name
        Status     = $_.Status
        HasParent  = [bool]($parentProp -and $parentProp.Data)
        ParentRole = if ($parentProp.Data -like 'USB\ROOT_HUB*') { 'RootHub' } elseif ($parentProp.Data -like 'USB\*') { 'UsbHub/Composite' } elseif ($parentProp.Data -like 'PCI\*') { 'PciController' } else { 'Other/Unknown' }
    }
} | Format-Table -AutoSize
