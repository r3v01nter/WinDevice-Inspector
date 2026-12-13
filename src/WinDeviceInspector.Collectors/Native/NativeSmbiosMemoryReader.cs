using System.Runtime.InteropServices;
using System.Text;

namespace WinDeviceInspector.Collectors.Native;

public sealed record SmbiosMemoryDevice(
    string? DeviceLocator,
    string? BankLabel,
    string? Manufacturer,
    string? PartNumber,
    uint? SpeedMhz,
    uint? ConfiguredClockSpeedMhz,
    string? MemoryTypeLabel);

/// <summary>
/// 纯只读 kernel32:GetSystemFirmwareTable('RSMB') SMBIOS Type 17 内存插槽解析器。
/// </summary>
public static class NativeSmbiosMemoryReader
{
    private const uint RSMB = 0x52534D42; // 'RSMB'

    public static IReadOnlyList<SmbiosMemoryDevice> TryReadMemoryDevices()
    {
        try
        {
            uint size = GetSystemFirmwareTable(RSMB, 0, null, 0);
            if (size < 16 || size > 1024 * 1024)
                return Array.Empty<SmbiosMemoryDevice>();

            var buf = new byte[size];
            uint got = GetSystemFirmwareTable(RSMB, 0, buf, size);
            if (got < 16)
                return Array.Empty<SmbiosMemoryDevice>();

            uint tableLen = BitConverter.ToUInt32(buf, 4);
            int pos = 8;
            int end = Math.Min(buf.Length, 8 + (int)tableLen);
            var list = new List<SmbiosMemoryDevice>();

            while (pos + 4 <= end)
            {
                byte type = buf[pos];
                byte len = buf[pos + 1];
                if (len < 4 || pos + len > end)
                    break;

                // Parse trailing string table
                var strings = new List<string>();
                int strPos = pos + len;
                while (strPos < end)
                {
                    if (buf[strPos] == 0)
                    {
                        if (strings.Count == 0 && strPos + 1 < end && buf[strPos + 1] == 0)
                        {
                            strPos += 2;
                            break;
                        }
                        strPos++;
                        if (strPos < end && buf[strPos] == 0)
                        {
                            strPos++;
                            break;
                        }
                    }
                    int sEnd = strPos;
                    while (sEnd < end && buf[sEnd] != 0) sEnd++;
                    strings.Add(Encoding.ASCII.GetString(buf, strPos, sEnd - strPos).Trim());
                    strPos = sEnd + 1;
                    if (strPos < end && buf[strPos] == 0)
                    {
                        strPos++;
                        break;
                    }
                }

                if (type == 17 && len >= 0x1B) // SMBIOS Type 17: Memory Device
                {
                    ushort sizeWord = BitConverter.ToUInt16(buf, pos + 0x0C);
                    if (sizeWord > 0)
                    {
                        string? devLoc = GetStr(strings, buf[pos + 0x10]);
                        string? bankLbl = GetStr(strings, buf[pos + 0x11]);
                        byte memType = buf[pos + 0x12];
                        ushort speed = len >= 0x17 ? BitConverter.ToUInt16(buf, pos + 0x15) : (ushort)0;
                        string? mfg = len >= 0x18 ? GetStr(strings, buf[pos + 0x17]) : null;
                        string? part = len >= 0x1B ? GetStr(strings, buf[pos + 0x1A]) : null;
                        ushort cfgSpeed = len >= 0x22 ? BitConverter.ToUInt16(buf, pos + 0x20) : (ushort)0;

                        list.Add(new SmbiosMemoryDevice(
                            devLoc,
                            bankLbl,
                            mfg,
                            part,
                            speed > 0 && speed != 0xFFFF ? speed : null,
                            cfgSpeed > 0 && cfgSpeed != 0xFFFF ? cfgSpeed : null,
                            MapSmbiosMemType(memType)));
                    }
                }

                pos = strPos;
                if (type == 127) // End-of-table
                    break;
            }

            return list;
        }
        catch
        {
            return Array.Empty<SmbiosMemoryDevice>();
        }
    }

    private static string? GetStr(List<string> strings, byte idx) =>
        idx > 0 && idx <= strings.Count && !string.IsNullOrWhiteSpace(strings[idx - 1]) ? strings[idx - 1] : null;

    private static string? MapSmbiosMemType(byte t) => t switch
    {
        0x18 => "DDR3",
        0x1A => "DDR4",
        0x1B => "LPDDR",
        0x1C => "LPDDR2",
        0x1D => "LPDDR3",
        0x1E => "LPDDR4",
        0x22 => "DDR5",
        0x23 => "LPDDR5",
        _ => null
    };

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(
        uint FirmwareTableProviderSignature,
        uint FirmwareTableID,
        [Out] byte[]? pFirmwareTableBuffer,
        uint BufferSize);
}
