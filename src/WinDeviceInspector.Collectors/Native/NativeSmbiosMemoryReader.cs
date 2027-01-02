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
    string? MemoryTypeLabel,
    bool IsEmptySlot = false,
    ulong? SizeBytes = null);

public sealed record SmbiosSystemSlot(
    string? SlotDesignation,
    string? SlotType,
    string? DataBusWidth,
    string? CurrentUsage,
    string? SlotLength,
    string? BusAddress,
    string ReliabilityNote = "Firmware SMBIOS Type 9 (vendor tables may be incomplete or inaccurate)");

/// <summary>
/// 纯只读 kernel32:GetSystemFirmwareTable('RSMB') SMBIOS 解析器（Type 17 内存插槽与 Type 9 系统扩展槽）。
/// </summary>
public static class NativeSmbiosMemoryReader
{
    private const uint RSMB = 0x52534D42; // 'RSMB'

    public static IReadOnlyList<SmbiosMemoryDevice> TryReadMemoryDevices() =>
        TryReadAllMemorySlots().Where(static d => !d.IsEmptySlot).ToList();

    public static IReadOnlyList<SmbiosMemoryDevice> TryReadAllMemorySlots()
    {
        var raw = TryReadRawSmbiosTable();
        return raw is null ? Array.Empty<SmbiosMemoryDevice>() : ParseType17MemoryDevices(raw);
    }

    public static IReadOnlyList<SmbiosSystemSlot> TryReadSystemSlots()
    {
        var raw = TryReadRawSmbiosTable();
        return raw is null ? Array.Empty<SmbiosSystemSlot>() : ParseType9SystemSlots(raw);
    }

    internal static IReadOnlyList<SmbiosMemoryDevice> ParseType17MemoryDevices(byte[] buf)
    {
        var list = new List<SmbiosMemoryDevice>();
        foreach (var (type, len, pos, strings) in EnumerateSmbiosStructures(buf))
        {
            if (type != 17 || len < 0x1B) continue;

            ushort sizeWord = BitConverter.ToUInt16(buf, pos + 0x0C);
            ulong? sizeBytes = DecodeType17SizeBytes(buf, pos, len, sizeWord);
            bool isEmpty = sizeWord == 0 || sizeBytes is null or 0;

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
                isEmpty ? null : mfg,
                isEmpty ? null : part,
                !isEmpty && speed > 0 && speed != 0xFFFF ? speed : null,
                !isEmpty && cfgSpeed > 0 && cfgSpeed != 0xFFFF ? cfgSpeed : null,
                MapSmbiosMemType(memType),
                isEmpty,
                isEmpty ? 0UL : sizeBytes));
        }

        return list;
    }

    internal static IReadOnlyList<SmbiosSystemSlot> ParseType9SystemSlots(byte[] buf)
    {
        var list = new List<SmbiosSystemSlot>();
        foreach (var (type, len, pos, strings) in EnumerateSmbiosStructures(buf))
        {
            if (type != 9 || len < 0x0D) continue;

            string? designation = GetStr(strings, buf[pos + 0x04]);
            byte slotType = buf[pos + 0x05];
            byte busWidth = buf[pos + 0x06];
            byte currentUsage = buf[pos + 0x07];
            byte slotLength = buf[pos + 0x08];
            string? busAddr = null;
            if (len >= 0x11)
            {
                ushort seg = BitConverter.ToUInt16(buf, pos + 0x0D);
                byte bus = buf[pos + 0x0F];
                byte devFn = buf[pos + 0x10];
                if (seg != 0xFFFF || bus != 0xFF || devFn != 0xFF)
                {
                    int dev = (devFn >> 3) & 0x1F;
                    int fn = devFn & 0x07;
                    busAddr = $"{seg:X4}:{bus:X2}:{dev:X2}.{fn}";
                }
            }

            list.Add(new SmbiosSystemSlot(
                designation,
                MapSlotType(slotType),
                MapSlotBusWidth(busWidth),
                MapSlotUsage(currentUsage),
                MapSlotLength(slotLength),
                busAddr));
        }

        return list;
    }

    private static ulong? DecodeType17SizeBytes(byte[] buf, int pos, byte len, ushort sizeWord)
    {
        if (sizeWord == 0 || sizeWord == 0xFFFF) return null;
        if (sizeWord == 0x7FFF && len >= 0x20)
        {
            uint extMb = BitConverter.ToUInt32(buf, pos + 0x1C) & 0x7FFF_FFFFu;
            return extMb > 0 ? extMb * 1024UL * 1024UL : null;
        }
        bool isKb = (sizeWord & 0x8000) != 0;
        ulong mag = (ulong)(sizeWord & 0x7FFF);
        return isKb ? mag * 1024UL : mag * 1024UL * 1024UL;
    }

    private static IEnumerable<(byte Type, byte Len, int Pos, List<string> Strings)> EnumerateSmbiosStructures(byte[] buf)
    {
        if (buf.Length < 16) yield break;
        uint tableLen = BitConverter.ToUInt32(buf, 4);
        int pos = 8;
        int end = Math.Min(buf.Length, 8 + (int)tableLen);

        while (pos + 4 <= end)
        {
            byte type = buf[pos];
            byte len = buf[pos + 1];
            if (len < 4 || pos + len > end)
                yield break;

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

            yield return (type, len, pos, strings);
            pos = strPos;
            if (type == 127)
                yield break;
        }
    }

    private static byte[]? TryReadRawSmbiosTable()
    {
        try
        {
            uint size = GetSystemFirmwareTable(RSMB, 0, null, 0);
            if (size < 16 || size > 1024 * 1024)
                return null;

            var buf = new byte[size];
            uint got = GetSystemFirmwareTable(RSMB, 0, buf, size);
            return got >= 16 ? buf : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? GetStr(List<string> strings, byte idx) =>
        idx > 0 && idx <= strings.Count && !string.IsNullOrWhiteSpace(strings[idx - 1]) ? strings[idx - 1] : null;

    private static string? MapSmbiosMemType(byte t) => t switch
    {
        0x12 => "DDR",
        0x13 => "DDR2",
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

    private static string MapSlotType(byte t) => t switch
    {
        0x06 => "PCI",
        0xA5 => "PCIe",
        0xA6 => "PCIe x1",
        0xA7 => "PCIe x2",
        0xA8 => "PCIe x4",
        0xA9 => "PCIe x8",
        0xAA => "PCIe x16",
        0xAB => "PCIe Gen2",
        0xAC => "PCIe Gen2 x1",
        0xAD => "PCIe Gen2 x2",
        0xAE => "PCIe Gen2 x4",
        0xAF => "PCIe Gen2 x8",
        0xB0 => "PCIe Gen2 x16",
        0xB1 => "PCIe Gen3",
        0xB2 => "PCIe Gen3 x1",
        0xB3 => "PCIe Gen3 x2",
        0xB4 => "PCIe Gen3 x4",
        0xB5 => "PCIe Gen3 x8",
        0xB6 => "PCIe Gen3 x16",
        0xB8 => "PCIe Gen4",
        0xB9 => "PCIe Gen4 x1",
        0xBA => "PCIe Gen4 x2",
        0xBB => "PCIe Gen4 x4",
        0xBC => "PCIe Gen4 x8",
        0xBD => "PCIe Gen4 x16",
        0xBE => "PCIe Gen5",
        0xBF => "PCIe Gen5 x1",
        0xC0 => "PCIe Gen5 x2",
        0xC1 => "PCIe Gen5 x4",
        0xC2 => "PCIe Gen5 x8",
        0xC3 => "PCIe Gen5 x16",
        0x14 => "M.2 Socket 1-DP",
        0x15 => "M.2 Socket 1-SD",
        0x16 => "M.2 Socket 2",
        0x17 => "M.2 Socket 3",
        0x18 => "MXM Type I",
        _ => $"Type 0x{t:X2}"
    };

    private static string MapSlotBusWidth(byte w) => w switch
    {
        0x08 => "x1",
        0x09 => "x2",
        0x0A => "x4",
        0x0B => "x8",
        0x0C => "x12",
        0x0D => "x16",
        0x0E => "x32",
        _ => $"Unknown(0x{w:X2})"
    };

    private static string MapSlotUsage(byte u) => u switch
    {
        0x03 => "Available",
        0x04 => "InUse",
        0x05 => "Unavailable",
        _ => $"Unknown(0x{u:X2})"
    };

    private static string MapSlotLength(byte l) => l switch
    {
        0x03 => "Short",
        0x04 => "Long",
        0x05 => "2.5\" Drive Form Factor",
        0x06 => "3.5\" Drive Form Factor",
        _ => $"Unknown(0x{l:X2})"
    };

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetSystemFirmwareTable(
        uint FirmwareTableProviderSignature,
        uint FirmwareTableID,
        [Out] byte[]? pFirmwareTableBuffer,
        uint BufferSize);
}
