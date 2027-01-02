using System.Text;
using WinDeviceInspector.Collectors.Native;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class SmbiosReaderTests
{
    [Fact]
    public void ParseType17AndType9_RetainsEmptyDimmSlotsAndFlagsExpansionSlotReliability()
    {
        var table = new List<byte>();

        // Type 17 populated slot (16 GB DDR5 @ 5600 MHz, configured 4800 MHz)
        var t17Pop = new byte[0x22];
        t17Pop[0] = 17;
        t17Pop[1] = 0x22;
        BitConverter.GetBytes((ushort)16384).CopyTo(t17Pop, 0x0C);
        t17Pop[0x10] = 1; // DeviceLocator
        t17Pop[0x11] = 2; // BankLabel
        t17Pop[0x12] = 0x22; // DDR5
        BitConverter.GetBytes((ushort)5600).CopyTo(t17Pop, 0x15);
        t17Pop[0x17] = 3; // Manufacturer
        t17Pop[0x1A] = 4; // PartNumber
        BitConverter.GetBytes((ushort)4800).CopyTo(t17Pop, 0x20);
        table.AddRange(t17Pop);
        table.AddRange(Encoding.ASCII.GetBytes("DIMM_A1\0BANK 0\0SyntheticMem\0PART-16G\0\0"));

        // Type 17 empty slot (sizeWord == 0)
        var t17Empty = new byte[0x22];
        t17Empty[0] = 17;
        t17Empty[1] = 0x22;
        t17Empty[0x10] = 1;
        t17Empty[0x11] = 2;
        t17Empty[0x12] = 0x22;
        table.AddRange(t17Empty);
        table.AddRange(Encoding.ASCII.GetBytes("DIMM_B1\0BANK 1\0\0"));

        // Type 9 PCIe Gen4 x16 slot (InUse, 0000:01:00.0)
        var t9 = new byte[0x11];
        t9[0] = 9;
        t9[1] = 0x11;
        t9[0x04] = 1; // Designation
        t9[0x05] = 0xBD; // PCIe Gen4 x16
        t9[0x06] = 0x0D; // x16
        t9[0x07] = 0x04; // InUse
        t9[0x08] = 0x04; // Long
        BitConverter.GetBytes((ushort)0).CopyTo(t9, 0x0D);
        t9[0x0F] = 0x01; // Bus
        t9[0x10] = 0x00; // Dev 0, Fn 0
        table.AddRange(t9);
        table.AddRange(Encoding.ASCII.GetBytes("PCIEX16_1\0\0"));

        // Type 127 End-of-table
        table.AddRange(new byte[] { 127, 4, 0, 0, 0, 0 });

        // Header: 8 bytes (tableLen at offset 4)
        var buf = new byte[8 + table.Count];
        BitConverter.GetBytes((uint)table.Count).CopyTo(buf, 4);
        table.CopyTo(buf, 8);

        var slots = NativeSmbiosMemoryReader.ParseType17MemoryDevices(buf);
        Assert.Equal(2, slots.Count);
        Assert.False(slots[0].IsEmptySlot);
        Assert.Equal("DIMM_A1", slots[0].DeviceLocator);
        Assert.Equal("DDR5", slots[0].MemoryTypeLabel);
        Assert.Equal(16384UL * 1024UL * 1024UL, slots[0].SizeBytes);
        Assert.True(slots[1].IsEmptySlot);
        Assert.Equal("DIMM_B1", slots[1].DeviceLocator);
        Assert.Equal(0UL, slots[1].SizeBytes);

        var pcieSlots = NativeSmbiosMemoryReader.ParseType9SystemSlots(buf);
        Assert.Single(pcieSlots);
        Assert.Equal("PCIEX16_1", pcieSlots[0].SlotDesignation);
        Assert.Equal("PCIe Gen4 x16", pcieSlots[0].SlotType);
        Assert.Equal("x16", pcieSlots[0].DataBusWidth);
        Assert.Equal("InUse", pcieSlots[0].CurrentUsage);
        Assert.Equal("0000:01:00.0", pcieSlots[0].BusAddress);
        Assert.Contains("SMBIOS Type 9", pcieSlots[0].ReliabilityNote);
    }
}
