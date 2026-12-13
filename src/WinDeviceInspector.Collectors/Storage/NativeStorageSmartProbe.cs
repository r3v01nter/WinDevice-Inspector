using System.Collections.Immutable;
using System.Numerics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Storage;

internal sealed record NativeSmartProbeResult(
    bool Supported,
    bool AccessDenied,
    SmartHealthInfo? Smart,
    string? StandardText,
    string? SupportedFeaturesText,
    string? RotationRateText,
    string? DiagnosticNote);

/// <summary>
/// 纯只读 DeviceIoControl 物理磁盘 S.M.A.R.T. 探测（NVMe Health Log + ATA SMART_RCV_DRIVE_DATA），零写入、零内核驱动。
/// </summary>
internal static class NativeStorageSmartProbe
{
    private const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    private const uint SMART_RCV_DRIVE_DATA = 0x0007C088;
    private const uint FILE_SHARE_READ_WRITE = 0x00000001 | 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;

    public static NativeSmartProbeResult TryQueryPhysicalDrive(int diskNumber, string? busType, string? mediaType)
    {
        var path = $@"\\.\PhysicalDrive{diskNumber}";
        bool isNvme = string.Equals(busType, "NVMe", StringComparison.OrdinalIgnoreCase);

        // 1. NVMe Health Log works with access=0 or GENERIC_READ (no write required)
        if (isNvme || string.IsNullOrWhiteSpace(busType))
        {
            using var hZero = CreateFileW(path, 0, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (!hZero.IsInvalid)
            {
                var nvme = TryQueryNvmeHealthLog(hZero);
                if (nvme is not null)
                    return nvme;
            }
            else
            {
                int err = Marshal.GetLastWin32Error();
                if (err == 5 /* ERROR_ACCESS_DENIED */)
                    return new NativeSmartProbeResult(false, true, null, null, null, null, $"PhysicalDrive{diskNumber}: AccessDenied (Win32=5)");
            }
        }

        // 2. SATA / ATA SMART_RCV_DRIVE_DATA requires GENERIC_READ | GENERIC_WRITE handle on Windows storage port
        using var hRw = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (hRw.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == 5)
                return new NativeSmartProbeResult(false, true, null, null, null, null, $"PhysicalDrive{diskNumber}: AccessDenied (Win32=5)");

            // Fallback read-only open for NVMe if busType wasn't tagged NVMe
            using var hRo = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (!hRo.IsInvalid)
            {
                var nvme = TryQueryNvmeHealthLog(hRo);
                if (nvme is not null)
                    return nvme;
            }
            return new NativeSmartProbeResult(false, false, null, null, null, null, $"PhysicalDrive{diskNumber}: OpenFailed (Win32={err})");
        }

        if (isNvme)
        {
            var nvme = TryQueryNvmeHealthLog(hRw);
            if (nvme is not null)
                return nvme;
        }

        var ata = TryQueryAtaSmart(hRw, diskNumber, mediaType);
        if (ata is not null)
            return ata;

        // Final NVMe attempt in case BusType was misreported as SCSI/RAID
        var nvmeFallback = TryQueryNvmeHealthLog(hRw);
        if (nvmeFallback is not null)
            return nvmeFallback;

        return new NativeSmartProbeResult(false, false, null, null, null, null, $"PhysicalDrive{diskNumber}: Controller did not return NVMe or ATA SMART log.");
    }

    private static NativeSmartProbeResult? TryQueryNvmeHealthLog(SafeFileHandle handle)
    {
        // STORAGE_PROPERTY_QUERY (12 bytes) + STORAGE_PROTOCOL_SPECIFIC_DATA (40 bytes) + 512 bytes NVMe Health Log = 564 bytes
        const int queryHeaderSize = 12; // PropertyId(4) + QueryType(4) + AdditionalParameters[1](4)
        const int protoDataSize = 40;
        const int logSize = 512;
        int totalSize = queryHeaderSize - 4 + protoDataSize + logSize; // 8 + 40 + 512 = 560

        var inBuf = new byte[totalSize];
        var outBuf = new byte[totalSize];

        // PropertyId = StorageDeviceProtocolSpecificProperty (49), QueryType = PropertyStandardQuery (0)
        BitConverter.GetBytes(49).CopyTo(inBuf, 0);
        BitConverter.GetBytes(0).CopyTo(inBuf, 4);

        // STORAGE_PROTOCOL_SPECIFIC_DATA at offset 8:
        BitConverter.GetBytes(3).CopyTo(inBuf, 8);       // ProtocolType = ProtocolTypeNvme (3)
        BitConverter.GetBytes(2).CopyTo(inBuf, 12);      // DataType = NVMeDataTypeLogPage (2)
        BitConverter.GetBytes(2).CopyTo(inBuf, 16);      // ProtocolDataRequestValue = 2 (NVMe Health/SMART Log)
        BitConverter.GetBytes(0).CopyTo(inBuf, 20);      // ProtocolDataRequestSubValue = 0
        BitConverter.GetBytes(protoDataSize).CopyTo(inBuf, 24); // ProtocolDataOffset = 40 (from start of STORAGE_PROTOCOL_SPECIFIC_DATA)
        BitConverter.GetBytes(logSize).CopyTo(inBuf, 28);       // ProtocolDataLength = 512

        if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuf, (uint)inBuf.Length, outBuf, (uint)outBuf.Length, out uint bytesReturned, IntPtr.Zero))
            return null;

        // Result buffer starts with STORAGE_PROTOCOL_DATA_DESCRIPTOR (Version=4, Size=4, STORAGE_PROTOCOL_SPECIFIC_DATA=40) -> log at offset 8 + 40 = 48
        const int logOffset = 48;
        if (bytesReturned < logOffset + 192 || outBuf.Length < logOffset + 192)
            return null;

        byte critWarn = outBuf[logOffset + 0];
        ushort tempKelvin = BitConverter.ToUInt16(outBuf, logOffset + 1);
        int tempC = tempKelvin > 200 && tempKelvin < 450 ? tempKelvin - 273 : 0;
        byte availSpare = outBuf[logOffset + 3];
        byte availSpareThresh = outBuf[logOffset + 4];
        byte pctUsed = outBuf[logOffset + 5];

        var dataUnitsRead = ReadUInt128(outBuf, logOffset + 32);
        var dataUnitsWritten = ReadUInt128(outBuf, logOffset + 48);
        var hostReadCmds = ReadUInt128(outBuf, logOffset + 64);
        var hostWriteCmds = ReadUInt128(outBuf, logOffset + 80);
        var ctrlBusyMins = ReadUInt128(outBuf, logOffset + 96);
        var powerCycles = ReadUInt128(outBuf, logOffset + 112);
        var powerOnHours = ReadUInt128(outBuf, logOffset + 128);
        var unsafeShutdowns = ReadUInt128(outBuf, logOffset + 144);
        var mediaErrors = ReadUInt128(outBuf, logOffset + 160);
        var errLogEntries = ReadUInt128(outBuf, logOffset + 176);
        uint warnTempTime = BitConverter.ToUInt32(outBuf, logOffset + 192);
        uint critTempTime = BitConverter.ToUInt32(outBuf, logOffset + 196);

        // NVMe Data Unit = 1000 * 512 bytes = 512,000 bytes
        double readsGb = (double)dataUnitsRead * 512000.0 / (1000.0 * 1000.0 * 1000.0);
        double writesGb = (double)dataUnitsWritten * 512000.0 / (1000.0 * 1000.0 * 1000.0);
        int healthPct = Math.Clamp(100 - pctUsed, 0, 100);
        string healthStatus = critWarn != 0 || availSpare < availSpareThresh
            ? "Warning"
            : (pctUsed >= 95 ? "Caution" : "Healthy");

        var attrs = ImmutableArray.CreateBuilder<SmartAttributeEntry>();
        attrs.Add(new SmartAttributeEntry { IdHex = "01", Name = "严重警告标志 (Critical Warning)", RawValueText = $"0x{critWarn:X2} ({critWarn})", Status = critWarn != 0 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "02", Name = "综合温度 (Composite Temperature)", RawValueText = $"{tempC} °C ({tempKelvin} K)", Status = tempC >= 70 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "03", Name = "可用备用空间 (Available Spare)", Current = availSpare, Threshold = availSpareThresh, RawValueText = $"{availSpare}%", Status = availSpare < availSpareThresh ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "04", Name = "可用备用空间阈值 (Spare Threshold)", RawValueText = $"{availSpareThresh}%" });
        attrs.Add(new SmartAttributeEntry { IdHex = "05", Name = "已用寿命百分比 (Percentage Used)", RawValueText = $"{pctUsed}%", Status = pctUsed >= 95 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "06", Name = "读取单位计数 (Data Units Read)", RawValueText = $"{dataUnitsRead:N0} ({readsGb:F1} GB)" });
        attrs.Add(new SmartAttributeEntry { IdHex = "07", Name = "写入单位计数 (Data Units Written)", RawValueText = $"{dataUnitsWritten:N0} ({writesGb:F1} GB)" });
        attrs.Add(new SmartAttributeEntry { IdHex = "08", Name = "主机读命令计数 (Host Read Commands)", RawValueText = $"{hostReadCmds:N0}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "09", Name = "主机写命令计数 (Host Write Commands)", RawValueText = $"{hostWriteCmds:N0}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0A", Name = "控制器忙状态时间 (Controller Busy Time)", RawValueText = $"{ctrlBusyMins:N0} min" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0B", Name = "通电次数 (Power Cycles)", RawValueText = $"{powerCycles:N0}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0C", Name = "通电时间 (Power On Hours)", RawValueText = $"{powerOnHours:N0} h" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0D", Name = "不安全关机计数 (Unsafe Shutdowns)", RawValueText = $"{unsafeShutdowns:N0}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0E", Name = "介质与数据完整性错误 (Media Errors)", RawValueText = $"{mediaErrors:N0}", Status = mediaErrors > 0 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0F", Name = "错误日志项数 (Error Log Entries)", RawValueText = $"{errLogEntries:N0}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "10", Name = "警告温度时间 (Warning Temp Time)", RawValueText = $"{warnTempTime:N0} min" });
        attrs.Add(new SmartAttributeEntry { IdHex = "11", Name = "严重温度时间 (Critical Temp Time)", RawValueText = $"{critTempTime:N0} min" });

        var smart = new SmartHealthInfo
        {
            CollectionStatus = CollectionItemStatus.Success,
            CalibrationType = "DeviceReportedUncalibrated",
            DeviceReportedHealthStatus = healthStatus,
            HealthPercent = healthPct,
            TemperatureCelsiusDeviceReported = tempC > 0 ? tempC : null,
            WearPercentDeviceReported = pctUsed,
            PowerOnHours = powerOnHours <= ulong.MaxValue ? (ulong)powerOnHours : null,
            PowerCycles = powerCycles <= ulong.MaxValue ? (ulong)powerCycles : null,
            UnsafeShutdowns = unsafeShutdowns <= ulong.MaxValue ? (ulong)unsafeShutdowns : null,
            MediaErrors = mediaErrors <= ulong.MaxValue ? (ulong)mediaErrors : null,
            HostReadsGb = readsGb,
            HostWritesGb = writesGb,
            ReadErrorsUncorrected = mediaErrors <= ulong.MaxValue ? (ulong)mediaErrors : null,
            WriteErrorsUncorrected = 0,
            SmartSource = "DeviceIoControl:NVMeHealthLog",
            LimitationNote = "NVMe SMART / Health Information Log (Log Page 02h) via DeviceIoControl.",
            Attributes = attrs.ToImmutable()
        };

        return new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: smart,
            StandardText: "NVM Express",
            SupportedFeaturesText: "S.M.A.R.T., TRIM, VolatileWriteCache",
            RotationRateText: "---- (SSD)",
            DiagnosticNote: "NVMe Health Log OK");
    }

    private static NativeSmartProbeResult? TryQueryAtaSmart(SafeFileHandle handle, int diskNumber, string? mediaType)
    {
        var valData = SendAtaSmartCommand(handle, (byte)diskNumber, 0xD0 /* READ_ATTRIBUTES */);
        if (valData is null)
            return null;

        var threshData = SendAtaSmartCommand(handle, (byte)diskNumber, 0xD1 /* READ_THRESHOLDS */);
        var threshMap = new Dictionary<byte, byte>();
        if (threshData is not null)
        {
            for (int i = 0; i < 30; i++)
            {
                int off = 2 + i * 12;
                if (off + 2 >= threshData.Length) break;
                byte id = threshData[off];
                if (id != 0) threshMap[id] = threshData[off + 1];
            }
        }

        int? tempC = null;
        ulong? powerOnHours = null;
        ulong? powerCycles = null;
        int? healthPct = null;
        ulong? reallocated = null;
        ulong? pending = null;
        ulong? uncorrectable = null;

        var attrs = ImmutableArray.CreateBuilder<SmartAttributeEntry>();
        for (int i = 0; i < 30; i++)
        {
            int off = 2 + i * 12;
            if (off + 11 >= valData.Length) break;
            byte id = valData[off];
            if (id == 0) continue;

            byte current = valData[off + 3];
            byte worst = valData[off + 4];
            byte? threshold = threshMap.TryGetValue(id, out var th) ? th : null;

            ulong raw48 = 0;
            for (int b = 0; b < 6; b++)
                raw48 |= ((ulong)valData[off + 5 + b]) << (8 * b);

            if (id == 0xC2 || id == 0xBE)
            {
                int c = valData[off + 5];
                if (c is > 0 and < 110) tempC ??= c;
            }
            else if (id == 0x09)
            {
                powerOnHours = raw48 & 0xFFFFFFFFUL;
            }
            else if (id == 0x0C)
            {
                powerCycles = raw48 & 0xFFFFFFFFUL;
            }
            else if (id == 0x05)
            {
                reallocated = raw48 & 0xFFFFFFFFUL;
            }
            else if (id == 0xC5)
            {
                pending = raw48 & 0xFFFFFFFFUL;
            }
            else if (id == 0xC6)
            {
                uncorrectable = raw48 & 0xFFFFFFFFUL;
            }
            else if (id is 0xE7 or 0xCA or 0xAD)
            {
                if (current is > 0 and <= 100) healthPct ??= current;
            }

            string status = (threshold.HasValue && threshold.Value > 0 && current <= threshold.Value)
                ? "Warning"
                : ((id is 0x05 or 0xC5 or 0xC6) && raw48 > 0 ? "Caution" : "Normal");

            attrs.Add(new SmartAttributeEntry
            {
                IdHex = $"{id:X2}",
                Name = MapAtaAttrName(id),
                Current = current,
                Worst = worst,
                Threshold = threshold,
                RawValueText = $"{raw48:N0} (0x{raw48:X})",
                Status = status
            });
        }

        if (attrs.Count == 0)
            return null;

        bool hasSectorWarn = (reallocated ?? 0) > 0 || (pending ?? 0) > 0 || (uncorrectable ?? 0) > 0;
        string healthStatus = hasSectorWarn ? "Caution" : "Healthy";
        bool isSsd = string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase);

        var smart = new SmartHealthInfo
        {
            CollectionStatus = CollectionItemStatus.Success,
            CalibrationType = "DeviceReportedUncalibrated",
            DeviceReportedHealthStatus = healthStatus,
            HealthPercent = healthPct,
            TemperatureCelsiusDeviceReported = tempC,
            WearPercentDeviceReported = healthPct.HasValue ? Math.Clamp(100 - healthPct.Value, 0, 100) : null,
            PowerOnHours = powerOnHours,
            PowerCycles = powerCycles,
            ReadErrorsUncorrected = uncorrectable,
            WriteErrorsUncorrected = pending,
            SmartSource = "DeviceIoControl:ATA_SMART_RCV_DRIVE_DATA",
            LimitationNote = "ATA S.M.A.R.T. attributes via SMART_RCV_DRIVE_DATA.",
            Attributes = attrs.ToImmutable()
        };

        return new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: smart,
            StandardText: "ACS / ATA8-ACS",
            SupportedFeaturesText: isSsd ? "S.M.A.R.T., TRIM, NCQ" : "S.M.A.R.T., NCQ",
            RotationRateText: isSsd ? "---- (SSD)" : "HDD",
            DiagnosticNote: "ATA SMART OK");
    }

    private static byte[]? SendAtaSmartCommand(SafeFileHandle handle, byte driveNumber, byte smartSubCommand)
    {
        // SENDCMDINPARAMS (32 bytes) -> SENDCMDOUTPARAMS (16 bytes header + 512 bytes buffer = 528 bytes)
        var inBuf = new byte[32];
        var outBuf = new byte[528];

        BitConverter.GetBytes(512u).CopyTo(inBuf, 0); // cBufferSize
        inBuf[4] = smartSubCommand;                   // bFeaturesReg (0xD0 read attr, 0xD1 read thresh)
        inBuf[5] = 1;                                 // bSectorCountReg
        inBuf[6] = 1;                                 // bSectorNumberReg
        inBuf[7] = 0x4F;                              // bCylLowReg
        inBuf[8] = 0xC2;                              // bCylHighReg
        inBuf[9] = (byte)(0xA0 | ((driveNumber & 1) << 4)); // bDriveHeadReg
        inBuf[10] = 0xB0;                             // bCommandReg = SMART_CMD
        inBuf[11] = driveNumber;                      // bDriveNumber

        if (!DeviceIoControl(handle, SMART_RCV_DRIVE_DATA, inBuf, (uint)inBuf.Length, outBuf, (uint)outBuf.Length, out uint bytesRet, IntPtr.Zero))
            return null;

        if (bytesRet < 16 + 512)
            return null;

        var data = new byte[512];
        Array.Copy(outBuf, 16, data, 0, 512);
        return data;
    }

    private static BigInteger ReadUInt128(byte[] buf, int offset)
    {
        var bytes = new byte[17]; // extra 0x00 byte forces unsigned positive BigInteger
        Array.Copy(buf, offset, bytes, 0, 16);
        return new BigInteger(bytes);
    }

    private static string MapAtaAttrName(byte id) => id switch
    {
        0x01 => "底层数据读取错误率 (Read Error Rate)",
        0x03 => "马达起转时间 (Spin-Up Time)",
        0x04 => "启动/停止次数 (Start/Stop Count)",
        0x05 => "重映射扇区计数 (Reallocated Sectors)",
        0x07 => "寻道错误率 (Seek Error Rate)",
        0x09 => "通电时间 (Power-On Hours)",
        0x0A => "马达重试次数 (Spin Retry Count)",
        0x0C => "通电周期计数 (Power Cycle Count)",
        0xAA => "可用保留块 (Available Reserved Space)",
        0xAB => "编程失败计数 (Program Fail Count)",
        0xAC => "擦除失败计数 (Erase Fail Count)",
        0xAD => "平均擦写次数 (Wear Leveling Count)",
        0xAE => "意外掉电次数 (Unexpected Power Loss)",
        0xB7 => "SATA 降速计数 (Runtime Bad Block / Downshift)",
        0xBB => "报告的无法校正错误 (Reported Uncorrectable)",
        0xBC => "命令超时 (Command Timeout)",
        0xBE => "气流温度 (Airflow Temperature)",
        0xC0 => "断电磁头缩回计数 (Power-Off Retract Count)",
        0xC1 => "磁头加载/卸载周期 (Load/Unload Cycle)",
        0xC2 => "温度 (Temperature)",
        0xC4 => "重映射事件计数 (Reallocation Event Count)",
        0xC5 => "当前待映射扇区计数 (Current Pending Sector)",
        0xC6 => "无法校正扇区计数 (Uncorrectable Sector)",
        0xC7 => "UltraDMA CRC 错误计数 (CRC Error Count)",
        0xE7 => "SSD 剩余寿命 (SSD Life Left)",
        0xF1 => "主机总计写入 (Total LBAs Written)",
        0xF2 => "主机总计读取 (Total LBAs Read)",
        _ => $"S.M.A.R.T. 属性 0x{id:X2}"
    };

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControl(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        [In] byte[] lpInBuffer,
        uint nInBufferSize,
        [Out] byte[] lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);
}
