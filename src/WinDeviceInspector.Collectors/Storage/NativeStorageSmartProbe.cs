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
    private const uint IOCTL_SCSI_PASS_THROUGH_DIRECT = 0x0004D014;
    private const uint SMART_RCV_DRIVE_DATA = 0x0007C088;
    private const uint FILE_SHARE_READ_WRITE = 0x00000001 | 0x00000002;
    private const uint OPEN_EXISTING = 3;
    private const uint GENERIC_READ = 0x80000000;
    private const uint GENERIC_WRITE = 0x40000000;

    public static NativeSmartProbeResult TryQueryPhysicalDrive(
        int diskNumber,
        string? busType,
        string? mediaType,
        bool skipUsbPassThrough = false,
        ulong? diskSizeBytes = null,
        string? operationalStatus = null,
        uint? logicalSectorBytes = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ulong sectorBytes = logicalSectorBytes is >= 512 and <= 4096 ? logicalSectorBytes.Value : 512UL;
        bool isUsb = string.Equals(busType, "USB", StringComparison.OrdinalIgnoreCase);

        // Guard 1: Never poke unmounted / zero-byte / NoMedia bridge placeholders (e.g. wedged Initio USB LUN)
        if ((diskSizeBytes.HasValue && diskSizeBytes.Value == 0) ||
            (!string.IsNullOrWhiteSpace(operationalStatus) && operationalStatus.Contains("NoMedia", StringComparison.OrdinalIgnoreCase)))
        {
            return new NativeSmartProbeResult(
                false, false, null, null, null, null,
                $"PhysicalDrive{diskNumber}: Skipped SMART pass-through (NoMedia or 0-byte disk placeholder).");
        }

        // Guard 2: Honor user setting to skip all USB bridge SMART pass-through commands
        if (isUsb && skipUsbPassThrough)
        {
            return new NativeSmartProbeResult(
                false, false, null, null, null, null,
                $"PhysicalDrive{diskNumber}: Skipped USB SMART pass-through per user setting.");
        }

        var path = $@"\\.\PhysicalDrive{diskNumber}";
        bool isNvme = string.Equals(busType, "NVMe", StringComparison.OrdinalIgnoreCase);

        // 1. NVMe Health Log works with access=0 or GENERIC_READ (no write required)
        if (isNvme || string.IsNullOrWhiteSpace(busType))
        {
            cancellationToken.ThrowIfCancellationRequested();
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

        cancellationToken.ThrowIfCancellationRequested();
        // 2. SATA / ATA SMART_RCV_DRIVE_DATA (0x0007C088) and IOCTL_SCSI_PASS_THROUGH_DIRECT (0x0004D014)
        //    require GENERIC_READ | GENERIC_WRITE on Windows storage port drivers even for read-only commands.
        //    Security invariant: this probe ONLY issues read-only CDBs/subcommands (0xD0, non-USB 0xD1, 0x12, non-USB 0xEC, 0x4D PC=1);
        //    it never sends sector write, format, trim, firmware, or configuration-changing commands.
        using var hRw = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ_WRITE, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (hRw.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == 5)
                return new NativeSmartProbeResult(false, true, null, null, null, null, $"PhysicalDrive{diskNumber}: AccessDenied (Win32=5)");

            // Fallback read-only open for NVMe if busType wasn't tagged NVMe
            cancellationToken.ThrowIfCancellationRequested();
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
            cancellationToken.ThrowIfCancellationRequested();
            var nvme = TryQueryNvmeHealthLog(hRw);
            if (nvme is not null)
                return nvme;
        }

        if (!isUsb)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var ata = TryQueryAtaSmart(hRw, diskNumber, mediaType, sectorBytes);
            if (ata is not null)
                return TryAttachRotationRate(hRw, ata, mediaType, isUsb: false, cancellationToken);
        }

        // 3. USB-to-SATA/SAS bridges: gentle SAT-16 (0x85, 0xD0) -> only needed 128-byte SCSI LOG SENSE pages (0x0D/0x0E/0x15).
        //    Skip SAT-12 (0xA1), READ THRESHOLDS (0xD1), and error log pages on USB to avoid resetting fragile bridge chips.
        cancellationToken.ThrowIfCancellationRequested();
        var sat = TryQuerySatSmart(hRw, mediaType, isUsb, sectorBytes, out bool ioFailed);
        if (sat is not null)
        {
            var s = sat.Smart;
            bool needTemp = s is null || !s.TemperatureCelsiusDeviceReported.HasValue;
            bool needPoh = s is null || !s.PowerOnHours.HasValue;
            bool needCycles = s is null || !s.PowerCycles.HasValue;
            bool enrichIoFailed = false;
            var result = sat;
            if (!ioFailed && (needTemp || needPoh || needCycles))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sasEnrich = TryQueryScsiLogSense(hRw, mediaType, isUsb, needTemp, needCycles, needPoh, out enrichIoFailed);
                if (sasEnrich is not null)
                    result = MergeSatAndScsiLogSense(sat, sasEnrich);
            }
            return (ioFailed || enrichIoFailed) ? result : TryAttachRotationRate(hRw, result, mediaType, isUsb, cancellationToken);
        }

        if (ioFailed)
            return new NativeSmartProbeResult(false, false, null, null, null, null, $"PhysicalDrive{diskNumber}: Bridge I/O failed or timed out during SAT probe; aborted further pass-through to avoid USB reset.");

        cancellationToken.ThrowIfCancellationRequested();
        var sas = TryQueryScsiLogSense(hRw, mediaType, isUsb, needTemp: true, needCycles: true, needPoh: true, out ioFailed);
        if (sas is not null)
            return ioFailed ? sas : TryAttachRotationRate(hRw, sas, mediaType, isUsb, cancellationToken);

        if (ioFailed)
            return new NativeSmartProbeResult(false, false, null, null, null, null, $"PhysicalDrive{diskNumber}: Bridge I/O failed or timed out during SCSI LOG SENSE; aborted further pass-through to avoid USB reset.");

        // 4. Final NVMe attempt only for non-USB controllers where BusType may be misreported as SCSI/RAID
        if (!isUsb)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var nvmeFallback = TryQueryNvmeHealthLog(hRw);
            if (nvmeFallback is not null)
                return nvmeFallback;
        }

        // 5. Windows StorageDeviceTemperatureProperty (53) fallback
        cancellationToken.ThrowIfCancellationRequested();
        var winTemp = TryQueryWindowsStorageTemperature(hRw, mediaType);
        if (winTemp is not null)
            return winTemp;

        return new NativeSmartProbeResult(false, false, null, null, null, null, $"PhysicalDrive{diskNumber}: Controller did not return NVMe, ATA/SAT, or SCSI SMART log.");
    }

    private static NativeSmartProbeResult? TryQueryNvmeHealthLog(SafeFileHandle handle)
    {
        // Try both Adapter (49) and Device (50) protocol-specific queries, with both NSID=0 and NSID=0xFFFFFFFF (NVME_NAMESPACE_ALL),
        // because Intel RST/VMD (iaStorVD.sys) and third-party NVMe miniports differ on which combination they accept.
        (int propId, uint subVal)[] attempts =
        [
            (49, 0x00000000u),
            (49, 0xFFFFFFFFu),
            (50, 0x00000000u),
            (50, 0xFFFFFFFFu)
        ];

        const int queryHeaderSize = 12; // PropertyId(4) + QueryType(4) + AdditionalParameters[1](4)
        const int protoDataSize = 40;
        const int logSize = 512;
        const int totalSize = queryHeaderSize - 4 + protoDataSize + logSize; // 8 + 40 + 512 = 560
        const int logOffset = 48;

        byte[]? outBuf = null;
        uint bytesReturned = 0;
        bool succeeded = false;
        var inBuf = new byte[totalSize];
        var candidateOut = new byte[totalSize];

        foreach (var (propId, subVal) in attempts)
        {
            Array.Clear(inBuf, 0, inBuf.Length);
            Array.Clear(candidateOut, 0, candidateOut.Length);

            // PropertyId = StorageAdapterProtocolSpecificProperty (49) or StorageDeviceProtocolSpecificProperty (50)
            BitConverter.GetBytes(propId).CopyTo(inBuf, 0);
            BitConverter.GetBytes(0).CopyTo(inBuf, 4); // PropertyStandardQuery

            // STORAGE_PROTOCOL_SPECIFIC_DATA at offset 8:
            BitConverter.GetBytes(3).CopyTo(inBuf, 8);             // ProtocolType = ProtocolTypeNvme (3)
            BitConverter.GetBytes(2).CopyTo(inBuf, 12);            // DataType = NVMeDataTypeLogPage (2)
            BitConverter.GetBytes(2).CopyTo(inBuf, 16);            // ProtocolDataRequestValue = 2 (NVMe Health/SMART Log)
            BitConverter.GetBytes(subVal).CopyTo(inBuf, 20);       // ProtocolDataRequestSubValue = 0 or 0xFFFFFFFF
            BitConverter.GetBytes(protoDataSize).CopyTo(inBuf, 24);// ProtocolDataOffset = 40
            BitConverter.GetBytes(logSize).CopyTo(inBuf, 28);      // ProtocolDataLength = 512

            if (DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuf, (uint)inBuf.Length, candidateOut, (uint)candidateOut.Length, out bytesReturned, IntPtr.Zero) &&
                bytesReturned >= logOffset + 200 && candidateOut.Length >= logOffset + 200)
            {
                // Verify temperature byte isn't all zeros from an unpopulated stub buffer
                ushort tk = BitConverter.ToUInt16(candidateOut, logOffset + 1);
                if (tk != 0 || candidateOut[logOffset + 3] != 0 || candidateOut[logOffset + 5] != 0)
                {
                    outBuf = candidateOut;
                    succeeded = true;
                    break;
                }
            }
        }

        if (!succeeded || outBuf is null)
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
        attrs.Add(new SmartAttributeEntry { IdHex = "01", Name = "严重警告标志 (Critical Warning)", RawValueText = $"{critWarn}", RawHexText = $"0x{critWarn:X2}", Status = critWarn != 0 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "02", Name = "综合温度 (Composite Temperature)", RawValueText = $"{tempC} °C ({tempKelvin} K)", RawHexText = $"0x{tempKelvin:X4}", Status = tempC >= 70 ? "Warning" : (tempC >= 55 ? "Caution" : "Normal") });
        attrs.Add(new SmartAttributeEntry { IdHex = "03", Name = "可用备用空间 (Available Spare)", Current = availSpare, Threshold = availSpareThresh, RawValueText = $"{availSpare}%", RawHexText = $"0x{availSpare:X2}", Status = availSpare < availSpareThresh ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "04", Name = "可用备用空间阈值 (Spare Threshold)", RawValueText = $"{availSpareThresh}%", RawHexText = $"0x{availSpareThresh:X2}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "05", Name = "已用寿命百分比 (Percentage Used)", RawValueText = $"{pctUsed}%", RawHexText = $"0x{pctUsed:X2}", Status = pctUsed >= 95 ? "Warning" : (pctUsed >= 90 ? "Caution" : "Normal") });
        attrs.Add(new SmartAttributeEntry { IdHex = "06", Name = "读取单位计数 (Data Units Read)", RawValueText = $"{dataUnitsRead:N0} ({SmartAttributeEntry.FormatGbAutoUnit(readsGb)})", RawHexText = $"0x{dataUnitsRead:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "07", Name = "写入单位计数 (Data Units Written)", RawValueText = $"{dataUnitsWritten:N0} ({SmartAttributeEntry.FormatGbAutoUnit(writesGb)})", RawHexText = $"0x{dataUnitsWritten:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "08", Name = "主机读命令计数 (Host Read Commands)", RawValueText = $"{hostReadCmds:N0}", RawHexText = $"0x{hostReadCmds:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "09", Name = "主机写命令计数 (Host Write Commands)", RawValueText = $"{hostWriteCmds:N0}", RawHexText = $"0x{hostWriteCmds:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0A", Name = "控制器忙状态时间 (Controller Busy Time)", RawValueText = $"{ctrlBusyMins:N0} min", RawHexText = $"0x{ctrlBusyMins:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0B", Name = "通电次数 (Power Cycles)", RawValueText = $"{powerCycles:N0}", RawHexText = $"0x{powerCycles:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0C", Name = "通电时间 (Power On Hours)", RawValueText = $"{powerOnHours:N0} h", RawHexText = $"0x{powerOnHours:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0D", Name = "不安全关机计数 (Unsafe Shutdowns)", RawValueText = $"{unsafeShutdowns:N0}", RawHexText = $"0x{unsafeShutdowns:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0E", Name = "介质与数据完整性错误 (Media Errors)", RawValueText = $"{mediaErrors:N0}", RawHexText = $"0x{mediaErrors:X}", Status = mediaErrors > 0 ? "Warning" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "0F", Name = "错误日志项数 (Error Log Entries)", RawValueText = $"{errLogEntries:N0}", RawHexText = $"0x{errLogEntries:X}" });
        attrs.Add(new SmartAttributeEntry { IdHex = "10", Name = "警告温度时间 (Warning Temp Time)", RawValueText = $"{warnTempTime:N0} min", RawHexText = $"0x{warnTempTime:X}", Status = warnTempTime > 0 ? "Caution" : "Normal" });
        attrs.Add(new SmartAttributeEntry { IdHex = "11", Name = "严重温度时间 (Critical Temp Time)", RawValueText = $"{critTempTime:N0} min", RawHexText = $"0x{critTempTime:X}", Status = critTempTime > 0 ? "Warning" : "Normal" });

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
            // NVMe Log Page 02h only exposes combined Media and Data Integrity Errors, not separate write errors.
            WriteErrorsUncorrected = null,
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

    private static NativeSmartProbeResult? TryQueryAtaSmart(SafeFileHandle handle, int diskNumber, string? mediaType, ulong sectorBytes)
    {
        var valData = SendAtaSmartCommand(handle, (byte)diskNumber, 0xD0 /* READ_ATTRIBUTES */);
        if (valData is null)
            return null;

        var threshData = SendAtaSmartCommand(handle, (byte)diskNumber, 0xD1 /* READ_THRESHOLDS */);
        return ParseAtaSmartTables(valData, threshData, mediaType, "DeviceIoControl:ATA_SMART_RCV_DRIVE_DATA", "ATA S.M.A.R.T. attributes via SMART_RCV_DRIVE_DATA.", sectorBytes);
    }

    internal static NativeSmartProbeResult MergeSatAndScsiLogSense(NativeSmartProbeResult sat, NativeSmartProbeResult sas)
    {
        if (sat.Smart is null || sas.Smart is null)
            return sat;

        var a = sat.Smart;
        var b = sas.Smart;

        bool fillTemp = !a.TemperatureCelsiusDeviceReported.HasValue && b.TemperatureCelsiusDeviceReported.HasValue;
        bool fillHealth = !a.HealthPercent.HasValue && b.HealthPercent.HasValue;
        bool fillPoh = !a.PowerOnHours.HasValue && b.PowerOnHours.HasValue;
        bool fillCycles = !a.PowerCycles.HasValue && b.PowerCycles.HasValue;
        bool fillReadErr = !a.ReadErrorsUncorrected.HasValue && b.ReadErrorsUncorrected.HasValue;
        bool fillWriteErr = !a.WriteErrorsUncorrected.HasValue && b.WriteErrorsUncorrected.HasValue;

        var attrs = a.Attributes.ToBuilder();
        bool addedAttr = false;
        foreach (var entry in b.Attributes)
        {
            // Only append unambiguous SCSI enrichment pages so ATA attr IDs (e.g. 0x05) never collide with SCSI page IDs
            bool shouldAdd = (entry.IdHex == "0D" && fillTemp)
                || (entry.IdHex == "15" && fillPoh)
                || (entry.IdHex == "0E" && fillCycles)
                || (entry.IdHex == "0E-LU" && attrs.All(x => !string.Equals(x.IdHex, "0E-LU", StringComparison.OrdinalIgnoreCase)))
                || (entry.IdHex == "2F" && attrs.All(x => !string.Equals(x.IdHex, "2F", StringComparison.OrdinalIgnoreCase)));
            if (shouldAdd)
            {
                attrs.Add(entry);
                addedAttr = true;
            }
        }

        if (!fillTemp && !fillHealth && !fillPoh && !fillCycles && !fillReadErr && !fillWriteErr && !addedAttr)
            return sat;

        int? temp = fillTemp ? b.TemperatureCelsiusDeviceReported : a.TemperatureCelsiusDeviceReported;
        int? health = fillHealth ? b.HealthPercent : a.HealthPercent;
        ulong? poh = fillPoh ? b.PowerOnHours : a.PowerOnHours;
        ulong? cycles = fillCycles ? b.PowerCycles : a.PowerCycles;
        ulong? readErr = fillReadErr ? b.ReadErrorsUncorrected : a.ReadErrorsUncorrected;
        ulong? writeErr = fillWriteErr ? b.WriteErrorsUncorrected : a.WriteErrorsUncorrected;

        bool hasAllCore = temp.HasValue && health.HasValue && poh.HasValue && cycles.HasValue;
        string mergedHealthStatus = (a.DeviceReportedHealthStatus == "Warning" || b.DeviceReportedHealthStatus == "Warning")
            ? "Warning"
            : ((a.DeviceReportedHealthStatus == "Caution" || b.DeviceReportedHealthStatus == "Caution") ? "Caution" : "Healthy");

        var merged = a with
        {
            CollectionStatus = hasAllCore ? CollectionItemStatus.Success : CollectionItemStatus.Partial,
            DeviceReportedHealthStatus = mergedHealthStatus,
            TemperatureCelsiusDeviceReported = temp,
            HealthPercent = health,
            WearPercentDeviceReported = a.WearPercentDeviceReported ?? (health.HasValue ? Math.Clamp(100 - health.Value, 0, 100) : null),
            PowerOnHours = poh,
            PowerCycles = cycles,
            ReadErrorsUncorrected = readErr,
            WriteErrorsUncorrected = writeErr,
            SmartSource = $"{a.SmartSource} + SCSI_LOG_SENSE",
            LimitationNote = $"{a.LimitationNote} Missing fields enriched via SCSI LOG SENSE (Pages 0Dh/15h/2Fh/0Eh).",
            Attributes = attrs.ToImmutable()
        };

        return sat with
        {
            Smart = merged,
            DiagnosticNote = $"{sat.DiagnosticNote} + SCSI Log Sense enrichment"
        };
    }

    private static NativeSmartProbeResult? TryQuerySatSmart(SafeFileHandle handle, string? mediaType, bool isUsb, ulong sectorBytes, out bool ioFailed)
    {
        ioFailed = false;
        // On USB bridges, send ONLY SAT-16 (0x85) ATA SMART READ DATA (0xD0); skip SAT-12 (0xA1) and READ THRESHOLDS (0xD1)
        // which are known to wedge/reset some USB-to-SAS/SATA bridge firmware.
        var valData = SendSatAtaSmart(handle, 0xD0, use16Byte: true, out ioFailed);
        if (ioFailed)
            return null;
        if (valData is null && !isUsb)
        {
            valData = SendSatAtaSmart(handle, 0xD0, use16Byte: false, out ioFailed);
            if (ioFailed)
                return null;
        }
        if (valData is null)
            return null;

        byte[]? threshData = null;
        if (!isUsb)
        {
            threshData = SendSatAtaSmart(handle, 0xD1, use16Byte: true, out bool thIoFail);
            if (!thIoFail && threshData is null)
                threshData = SendSatAtaSmart(handle, 0xD1, use16Byte: false, out _);
        }
        return ParseAtaSmartTables(valData, threshData, mediaType, "DeviceIoControl:SCSI_SAT_PASS_THROUGH", "ATA S.M.A.R.T. via USB/SCSI SAT Pass-Through.", sectorBytes);
    }

    private static byte[]? SendSatAtaSmart(SafeFileHandle handle, byte smartSubCommand, bool use16Byte, out bool ioFailed)
    {
        var cdb = new byte[16];
        byte cdbLen;
        if (use16Byte)
        {
            cdbLen = 16;
            cdb[0] = 0x85; // ATA PASS-THROUGH (16)
            cdb[1] = (4 << 1); // PIO Data-In
            cdb[2] = 0x0E; // T_DIR=1 (from device), BYT_BLOK=1, T_LENGTH=2 (sector count)
            cdb[4] = smartSubCommand; // Features
            cdb[6] = 1;    // Sector Count
            cdb[8] = 0;    // LBA Low
            cdb[10] = 0x4F; // LBA Mid
            cdb[12] = 0xC2; // LBA High
            cdb[13] = 0xA0; // Device
            cdb[14] = 0xB0; // SMART_CMD
        }
        else
        {
            cdbLen = 12;
            cdb[0] = 0xA1; // ATA PASS-THROUGH (12)
            cdb[1] = (4 << 1);
            cdb[2] = 0x0E;
            cdb[3] = smartSubCommand;
            cdb[4] = 1;
            cdb[5] = 0;
            cdb[6] = 0x4F;
            cdb[7] = 0xC2;
            cdb[8] = 0xA0;
            cdb[9] = 0xB0;
        }

        var data = new byte[512];
        if (!SendScsiPassThroughDirect(handle, cdb, cdbLen, data, out byte scsiStatus, out ioFailed))
            return null;

        // Require GOOD status (0x00); reject CHECK CONDITION (0x02) so stale/empty buffers are never parsed as SMART data
        if (scsiStatus != 0)
            return null;

        // Basic sanity: at least one non-zero attribute ID in 30 slots
        bool anyAttr = false;
        for (int i = 0; i < 30; i++)
        {
            if (data[2 + i * 12] != 0) { anyAttr = true; break; }
        }
        return anyAttr ? data : null;
    }

    internal static (ulong? StartStopCycles, ulong? LoadUnloadCycles) DecodeScsiLogCyclesDetailed(byte[] page)
    {
        if (page.Length < 8) return (null, null);
        ulong? startStop = null;
        ulong? loadUnload = null;
        int off = 4;
        while (off + 4 <= page.Length)
        {
            ushort pCode = (ushort)((page[off] << 8) | page[off + 1]);
            byte pLen = page[off + 3];
            if (off + 4 + pLen > page.Length) break;
            // SPC-4 Page 0x0E: 0x0003 = accumulated start-stop cycles; 0x0004 = accumulated load-unload cycles.
            // Keep them strictly distinct — load-unload is typically 10x–100x higher than power/spin cycles.
            if (pCode == 0x0003 && pLen >= 4)
                startStop ??= ReadBigEndianUInt(page, off + 4, Math.Min((int)pLen, 8));
            else if (pCode == 0x0004 && pLen >= 4)
                loadUnload ??= ReadBigEndianUInt(page, off + 4, Math.Min((int)pLen, 8));
            off += 4 + pLen;
        }
        return (startStop, loadUnload);
    }

    internal static ulong? DecodeScsiLogCycles(byte[] page)
    {
        var (startStop, loadUnload) = DecodeScsiLogCyclesDetailed(page);
        return startStop ?? loadUnload;
    }

    private static NativeSmartProbeResult? TryQueryScsiLogSense(
        SafeFileHandle handle,
        string? mediaType,
        bool isUsb,
        bool needTemp,
        bool needCycles,
        bool needPoh,
        out bool ioFailed)
    {
        ioFailed = false;
        int? tempC = null;
        int? refTempC = null;
        ulong? powerOnHours = null;
        ulong? powerCycles = null;
        ulong? loadUnloadCycles = null;
        ulong? writeErrors = null;
        ulong? readErrors = null;
        ulong? verifyErrors = null;
        ulong? nonMediumErrors = null;
        byte? asc = null;
        byte? ascq = null;
        var attrs = ImmutableArray.CreateBuilder<SmartAttributeEntry>();

        // 1. Page 0x0D: Temperature Log Page
        if (needTemp)
        {
            var p0D = SendScsiLogSense(handle, 0x0D, out ioFailed);
            if (ioFailed) return null;
            if (p0D is not null && p0D.Length >= 8)
            {
                int off = 4;
                while (off + 4 <= p0D.Length)
                {
                    ushort pCode = (ushort)((p0D[off] << 8) | p0D[off + 1]);
                    byte pLen = p0D[off + 3];
                    if (off + 4 + pLen > p0D.Length) break;
                    if (pCode == 0x0000 && pLen >= 2 && p0D[off + 5] != 0xFF && p0D[off + 5] > 0 && p0D[off + 5] < 120)
                        tempC = p0D[off + 5];
                    else if (pCode == 0x0001 && pLen >= 2 && p0D[off + 5] != 0xFF && p0D[off + 5] > 0 && p0D[off + 5] < 120)
                        refTempC = p0D[off + 5];
                    off += 4 + pLen;
                }
            }
        }

        // 2. Page 0x15: Background Scan Results (Accumulated Power-On Minutes)
        if (needPoh)
        {
            var p15 = SendScsiLogSense(handle, 0x15, out ioFailed);
            if (ioFailed) return null;
            if (p15 is not null && p15.Length >= 12)
            {
                int off = 4;
                while (off + 4 <= p15.Length)
                {
                    ushort pCode = (ushort)((p15[off] << 8) | p15[off + 1]);
                    byte pLen = p15[off + 3];
                    if (off + 4 + pLen > p15.Length) break;
                    if (pCode == 0x0000 && pLen >= 4)
                    {
                        uint mins = (uint)((p15[off + 4] << 24) | (p15[off + 5] << 16) | (p15[off + 6] << 8) | p15[off + 7]);
                        if (mins > 0) powerOnHours ??= mins / 60UL;
                    }
                    off += 4 + pLen;
                }
            }
        }

        // 3. Page 0x0E: Start-Stop (0x0003) vs Load-Unload (0x0004) kept strictly separate
        if (needCycles)
        {
            var p0E = SendScsiLogSense(handle, 0x0E, out ioFailed);
            if (ioFailed) return null;
            if (p0E is not null)
            {
                var (startStop, loadUnload) = DecodeScsiLogCyclesDetailed(p0E);
                powerCycles ??= startStop;
                loadUnloadCycles ??= loadUnload;
            }
        }

        // 4. Extra diagnostic pages ONLY for native non-USB SAS controllers (skip on USB bridges for safety)
        if (!isUsb)
        {
            var p2F = SendScsiLogSense(handle, 0x2F, out ioFailed);
            if (ioFailed) return null;
            if (p2F is not null && p2F.Length >= 8)
            {
                int off = 4;
                while (off + 4 <= p2F.Length)
                {
                    ushort pCode = (ushort)((p2F[off] << 8) | p2F[off + 1]);
                    byte pLen = p2F[off + 3];
                    if (off + 4 + pLen > p2F.Length) break;
                    if (pCode == 0x0000 && pLen >= 3)
                    {
                        asc = p2F[off + 4];
                        ascq = p2F[off + 5];
                        if (!tempC.HasValue && p2F[off + 6] != 0xFF && p2F[off + 6] > 0 && p2F[off + 6] < 110)
                            tempC = p2F[off + 6];
                    }
                    off += 4 + pLen;
                }
            }

            writeErrors = ReadScsiErrorPageTotalUncorrected(handle, 0x02, out ioFailed);
            if (ioFailed) return null;
            readErrors = ReadScsiErrorPageTotalUncorrected(handle, 0x03, out ioFailed);
            if (ioFailed) return null;
            verifyErrors = ReadScsiErrorPageTotalUncorrected(handle, 0x05, out ioFailed);
            if (ioFailed) return null;
            nonMediumErrors = ReadScsiNonMediumErrorPage(handle, out ioFailed);
            if (ioFailed) return null;
        }

        // Windows StorageDeviceTemperatureProperty fallback if Page 0x0D didn't report temp
        if (needTemp && !tempC.HasValue)
            tempC = TryQueryWindowsStorageTempCelsius(handle);

        if (!tempC.HasValue && !powerOnHours.HasValue && !powerCycles.HasValue && !loadUnloadCycles.HasValue &&
            !writeErrors.HasValue && !readErrors.HasValue && !asc.HasValue)
            return null;

        bool isSsdTemp = string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase);
        if (tempC.HasValue)
        {
            string tempStatus = isSsdTemp
                ? (tempC.Value >= 70 ? "Warning" : (tempC.Value >= 60 ? "Caution" : "Normal"))
                : (tempC.Value >= 60 ? "Warning" : (tempC.Value >= 50 ? "Caution" : "Normal"));
            attrs.Add(new SmartAttributeEntry { IdHex = "0D", Name = "SCSI 当前温度 (Temperature)", RawValueText = $"{tempC.Value} °C{(refTempC.HasValue ? $" (参考上限 {refTempC.Value} °C)" : "")}", Status = tempStatus });
        }
        if (powerOnHours.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "15", Name = "通电时间 (SCSI Page 15h)", RawValueText = $"{powerOnHours.Value:N0} h" });
        if (powerCycles.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "0E", Name = "启停/通电周期 (Start-Stop Cycles)", RawValueText = $"{powerCycles.Value:N0}" });
        if (loadUnloadCycles.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "0E-LU", Name = "磁头加载/卸载周期 (SCSI Load-Unload Cycles)", RawValueText = $"{loadUnloadCycles.Value:N0}" });
        if (readErrors.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "03", Name = "未校正读取错误 (Uncorrected Read Errors)", RawValueText = $"{readErrors.Value:N0}", Status = readErrors.Value > 0 ? "Warning" : "Normal" });
        if (writeErrors.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "02", Name = "未校正写入错误 (Uncorrected Write Errors)", RawValueText = $"{writeErrors.Value:N0}", Status = writeErrors.Value > 0 ? "Warning" : "Normal" });
        if (verifyErrors.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "05", Name = "未校正校验错误 (Uncorrected Verify Errors)", RawValueText = $"{verifyErrors.Value:N0}", Status = verifyErrors.Value > 0 ? "Warning" : "Normal" });
        if (nonMediumErrors.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "06", Name = "非介质错误计数 (Non-Medium Errors)", RawValueText = $"{nonMediumErrors.Value:N0}", Status = nonMediumErrors.Value > 0 ? "Caution" : "Normal" });
        if (asc.HasValue)
            attrs.Add(new SmartAttributeEntry { IdHex = "2F", Name = "信息异常状态 (Informational Exceptions)", RawValueText = $"ASC=0x{asc.Value:X2} ASCQ=0x{ascq ?? 0:X2}", Status = asc.Value != 0 ? "Warning" : "Normal" });

        bool hasWarn = (asc.HasValue && asc.Value != 0) || (readErrors ?? 0) > 0 || (writeErrors ?? 0) > 0 || (verifyErrors ?? 0) > 0;
        string healthStatus = hasWarn ? "Caution" : "Healthy";
        bool isSsd = string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase);

        var smart = new SmartHealthInfo
        {
            // SCSI LOG SENSE does not expose percentage health, so report Partial honestly
            CollectionStatus = CollectionItemStatus.Partial,
            CalibrationType = "DeviceReportedUncalibrated",
            DeviceReportedHealthStatus = healthStatus,
            TemperatureCelsiusDeviceReported = tempC,
            PowerOnHours = powerOnHours,
            PowerCycles = powerCycles,
            ReadErrorsUncorrected = readErrors,
            WriteErrorsUncorrected = writeErrors,
            SmartSource = "DeviceIoControl:SCSI_LOG_SENSE",
            LimitationNote = "SCSI/SAS LOG SENSE (Pages 0Dh/15h/2Fh/0Eh) via SCSI Pass-Through.",
            Attributes = attrs.ToImmutable()
        };

        return new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: smart,
            StandardText: "SCSI / SAS",
            SupportedFeaturesText: "S.M.A.R.T. (SCSI Log Sense)",
            RotationRateText: isSsd ? "---- (SSD)" : "SAS HDD",
            DiagnosticNote: "SCSI Log Sense OK");
    }

    private static NativeSmartProbeResult? TryQueryWindowsStorageTemperature(SafeFileHandle handle, string? mediaType)
    {
        var tempC = TryQueryWindowsStorageTempCelsius(handle);
        if (!tempC.HasValue)
            return null;

        var attrs = ImmutableArray.Create(
            new SmartAttributeEntry
            {
                IdHex = "T1",
                Name = "存储温度传感器 (Windows Storage Temp)",
                RawValueText = $"{tempC.Value} °C",
                Status = tempC.Value >= 60 ? "Warning" : (tempC.Value >= 50 ? "Caution" : "Normal")
            });

        var smart = new SmartHealthInfo
        {
            CollectionStatus = CollectionItemStatus.Partial,
            CalibrationType = "DeviceReportedUncalibrated",
            DeviceReportedHealthStatus = tempC.Value >= 60 ? "Warning" : "Healthy",
            TemperatureCelsiusDeviceReported = tempC.Value,
            SmartSource = "DeviceIoControl:StorageDeviceTemperatureProperty",
            LimitationNote = "USB bridge exposed temperature only (full SMART attributes unavailable).",
            Attributes = attrs
        };

        return new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: smart,
            StandardText: "USB / SCSI",
            SupportedFeaturesText: "Temperature Sensor",
            RotationRateText: string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase) ? "---- (SSD)" : "HDD",
            DiagnosticNote: "StorageDeviceTemperatureProperty OK");
    }

    private static int? TryQueryWindowsStorageTempCelsius(SafeFileHandle handle)
    {
        var inBuf = new byte[12];
        BitConverter.GetBytes(53).CopyTo(inBuf, 0); // StorageDeviceTemperatureProperty
        BitConverter.GetBytes(0).CopyTo(inBuf, 4);  // PropertyStandardQuery
        var outBuf = new byte[128];
        if (!DeviceIoControl(handle, IOCTL_STORAGE_QUERY_PROPERTY, inBuf, (uint)inBuf.Length, outBuf, (uint)outBuf.Length, out uint bytesRet, IntPtr.Zero))
            return null;
        // STORAGE_TEMPERATURE_DATA_DESCRIPTOR: Version(4)+Size(4)+CriticalTemp(2)+WarningTemp(2)+InfoCount(2)+Reserved(2)+STORAGE_TEMPERATURE_INFO[0](Index(2)+Temp(2) at offset 18)
        if (bytesRet < 22)
            return null;
        short infoCount = BitConverter.ToInt16(outBuf, 12);
        if (infoCount <= 0)
            return null;
        short temp = BitConverter.ToInt16(outBuf, 18);
        return temp is > 0 and < 120 ? temp : null;
    }

    private static ulong? ReadScsiErrorPageTotalUncorrected(SafeFileHandle handle, byte pageCode, out bool ioFailed)
    {
        var page = SendScsiLogSense(handle, pageCode, out ioFailed);
        if (ioFailed || page is null || page.Length < 8) return null;
        int off = 4;
        while (off + 4 <= page.Length)
        {
            ushort pCode = (ushort)((page[off] << 8) | page[off + 1]);
            byte pLen = page[off + 3];
            if (off + 4 + pLen > page.Length) break;
            if (pCode == 0x0006 && pLen > 0)
                return ReadBigEndianUInt(page, off + 4, Math.Min((int)pLen, 8));
            off += 4 + pLen;
        }
        return null;
    }

    private static ulong? ReadScsiNonMediumErrorPage(SafeFileHandle handle, out bool ioFailed)
    {
        var page = SendScsiLogSense(handle, 0x06, out ioFailed);
        if (ioFailed || page is null || page.Length < 8) return null;
        int off = 4;
        while (off + 4 <= page.Length)
        {
            ushort pCode = (ushort)((page[off] << 8) | page[off + 1]);
            byte pLen = page[off + 3];
            if (off + 4 + pLen > page.Length) break;
            if (pCode == 0x0000 && pLen > 0)
                return ReadBigEndianUInt(page, off + 4, Math.Min((int)pLen, 8));
            off += 4 + pLen;
        }
        return null;
    }

    internal static string? DecodeScsiVpdB1RotationRate(byte[] data)
    {
        // SBC-3/4 VPD Page 0xB1 (Block Device Characteristics): byte 1 = page code, bytes 2-3 = page length, bytes 4-5 = Medium Rotation Rate (BE16)
        if (data.Length < 6 || data[1] != 0xB1)
            return null;
        int pageLen = (data[2] << 8) | data[3];
        if (pageLen < 2)
            return null;
        ushort rpm = (ushort)((data[4] << 8) | data[5]);
        return FormatNominalRotationRate(rpm);
    }

    internal static string? DecodeAtaIdentifyRotationRate(byte[] data)
    {
        // ATA IDENTIFY DEVICE (512 bytes): Word 217 (bytes 434-435, LE16) = Nominal Media Rotation Rate
        if (data.Length < 436)
            return null;
        ushort rpm = (ushort)(data[434] | (data[435] << 8));
        return FormatNominalRotationRate(rpm);
    }

    private static string? FormatNominalRotationRate(ushort rpm) => rpm switch
    {
        0x0001 => "---- (SSD)",
        >= 0x0401 and <= 0xFFFE => $"{rpm} RPM",
        _ => null
    };

    private static NativeSmartProbeResult TryAttachRotationRate(
        SafeFileHandle handle,
        NativeSmartProbeResult result,
        string? mediaType,
        bool isUsb,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase) ||
            (result.RotationRateText?.Contains("RPM", StringComparison.OrdinalIgnoreCase) == true) ||
            (result.RotationRateText?.Contains("SSD", StringComparison.OrdinalIgnoreCase) == true))
            return result;

        // Gentle read-only SCSI INQUIRY VPD 0xB1 (64 bytes, 3s timeout, immediate abort on ioFailed)
        string? rpmText = TryQueryScsiRotationRate(handle, out bool ioFailed);
        if (rpmText is null && !isUsb && !ioFailed)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rpmText = TryQueryAtaIdentifyRotationRate(handle);
        }

        return rpmText is not null ? result with { RotationRateText = rpmText } : result;
    }

    private static string? TryQueryScsiRotationRate(SafeFileHandle handle, out bool ioFailed)
    {
        var cdb = new byte[16];
        cdb[0] = 0x12; // INQUIRY
        cdb[1] = 0x01; // EVPD = 1
        cdb[2] = 0xB1; // Block Device Characteristics
        cdb[3] = 0x00;
        cdb[4] = 0x40; // 64 bytes
        var data = new byte[64];
        if (!SendScsiPassThroughDirect(handle, cdb, 6, data, out byte scsiStatus, out ioFailed) || scsiStatus != 0)
            return null;
        return DecodeScsiVpdB1RotationRate(data);
    }

    private static string? TryQueryAtaIdentifyRotationRate(SafeFileHandle handle)
    {
        var cdb = new byte[16];
        cdb[0] = 0x85; // ATA PASS-THROUGH (16)
        cdb[1] = (4 << 1); // PIO Data-In
        cdb[2] = 0x0E; // T_DIR=1, BYT_BLOK=1, T_LENGTH=2 (sector count)
        cdb[6] = 1;    // Sector Count
        cdb[14] = 0xEC; // IDENTIFY DEVICE
        var data = new byte[512];
        if (!SendScsiPassThroughDirect(handle, cdb, 16, data, out byte scsiStatus, out _) || scsiStatus != 0)
            return null;
        return DecodeAtaIdentifyRotationRate(data);
    }

    internal static byte[]? SliceScsiLogSensePayload(byte[] data, byte pageCode)
    {
        if (data.Length < 4 || (data[0] & 0x3F) != (pageCode & 0x3F))
            return null;
        int pageLen = (data[2] << 8) | data[3];
        if (pageLen <= 0)
            return null;
        // Clamp to received buffer length so large pages (e.g. Page 0x15 Background Scan Results)
        // still expose their leading Power-On Minutes parameter cleanly instead of being discarded.
        int copyLen = Math.Min(pageLen + 4, data.Length);
        var result = new byte[copyLen];
        Array.Copy(data, 0, result, 0, copyLen);
        return result;
    }

    private static byte[]? SendScsiLogSense(SafeFileHandle handle, byte pageCode, out bool ioFailed)
    {
        var cdb = new byte[16];
        cdb[0] = 0x4D; // LOG SENSE
        cdb[2] = (byte)(0x40 | (pageCode & 0x3F)); // PC=1 (Current cumulative) + PageCode
        // 128-byte allocation length matches proven-safe Win32 C11 probe on USB-to-SAS bridges
        cdb[7] = 0x00;
        cdb[8] = 0x80;
        var data = new byte[128];
        if (!SendScsiPassThroughDirect(handle, cdb, 10, data, out byte scsiStatus, out ioFailed) || scsiStatus != 0)
            return null;
        return SliceScsiLogSensePayload(data, pageCode);
    }

    private static ulong ReadBigEndianUInt(byte[] buf, int offset, int count)
    {
        ulong val = 0;
        for (int i = 0; i < count; i++)
            val = (val << 8) | buf[offset + i];
        return val;
    }

    private static bool SendScsiPassThroughDirect(SafeFileHandle handle, byte[] cdb, byte cdbLength, byte[] dataBuffer, out byte scsiStatus, out bool ioFailed)
    {
        scsiStatus = 0xFF;
        ioFailed = false;
        const int sptdSize = 56; // sizeof(SCSI_PASS_THROUGH_DIRECT) on x64
        // Allocate sptdSize + 32 bytes sense buffer
        int totalSize = sptdSize + 32;
        var pinnedData = GCHandle.Alloc(dataBuffer, GCHandleType.Pinned);
        IntPtr sptdPtr = Marshal.AllocHGlobal(totalSize);
        try
        {
            Marshal.Copy(new byte[totalSize], 0, sptdPtr, totalSize);

            bool is64 = IntPtr.Size == 8;
            ushort structLen = is64 ? (ushort)56 : (ushort)44;
            Marshal.WriteInt16(sptdPtr, 0, (short)structLen);
            Marshal.WriteByte(sptdPtr, 6, cdbLength);
            Marshal.WriteByte(sptdPtr, 7, 32); // SenseInfoLength
            Marshal.WriteByte(sptdPtr, 8, 1);  // SCSI_IOCTL_DATA_IN
            Marshal.WriteInt32(sptdPtr, 12, dataBuffer.Length);
            Marshal.WriteInt32(sptdPtr, 16, 3); // TimeOutValue (s) — keep short so fragile USB bridges never exhaust module timeout
            if (is64)
            {
                Marshal.WriteIntPtr(sptdPtr, 24, pinnedData.AddrOfPinnedObject());
                Marshal.WriteInt32(sptdPtr, 32, structLen);
                Marshal.Copy(cdb, 0, IntPtr.Add(sptdPtr, 36), Math.Min(16, cdb.Length));
            }
            else
            {
                Marshal.WriteIntPtr(sptdPtr, 20, pinnedData.AddrOfPinnedObject());
                Marshal.WriteInt32(sptdPtr, 24, structLen);
                Marshal.Copy(cdb, 0, IntPtr.Add(sptdPtr, 28), Math.Min(16, cdb.Length));
            }

            bool ok = DeviceIoControlPtr(handle, IOCTL_SCSI_PASS_THROUGH_DIRECT, sptdPtr, (uint)totalSize, sptdPtr, (uint)totalSize, out _, IntPtr.Zero);
            if (!ok)
            {
                ioFailed = true;
                return false;
            }
            scsiStatus = Marshal.ReadByte(sptdPtr, 2);
            return true;
        }
        finally
        {
            Marshal.FreeHGlobal(sptdPtr);
            pinnedData.Free();
        }
    }

    internal static double? TryConvertAtaLbaToGb(ulong raw48, ulong sectorBytes = 512UL)
    {
        ulong safeSector = sectorBytes is >= 512 and <= 4096 ? sectorBytes : 512UL;
        double gb = raw48 * (safeSector / (1000.0 * 1000.0 * 1000.0));
        return gb >= 0 && gb < 1_000_000_000.0 ? gb : null;
    }

    internal static string FormatAtaRawValue(byte id, ulong raw48, byte lowByte, ulong sectorBytes = 512UL, bool isSsd = false) => id switch
    {
        0xC2 or 0xBE when lowByte is > 0 and < 110 => $"{lowByte} °C",
        0x09 => $"{raw48 & 0xFFFFFFFFUL:N0} h",
        0xF1 or 0xF2 => TryConvertAtaLbaToGb(raw48, sectorBytes) is double gb
            ? isSsd
                ? $"{raw48:N0} (est. {SmartAttributeEntry.FormatGbAutoUnit(gb)} @ {sectorBytes}B; vendor unit may differ)"
                : $"{raw48:N0} ({SmartAttributeEntry.FormatGbAutoUnit(gb)})"
            : $"{raw48:N0} LBA",
        _ => $"{raw48:N0}"
    };

    internal static NativeSmartProbeResult? ParseAtaSmartTables(byte[] valData, byte[]? threshData, string? mediaType, string source, string note, ulong sectorBytes = 512UL)
    {
        bool isSsd = string.Equals(mediaType, "SSD", StringComparison.OrdinalIgnoreCase);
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
        double? hostReadsGb = null;
        double? hostWritesGb = null;
        bool hasLbaUnitCaveat = false;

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
                // Strictly use ATA 0x0C (Power Cycle Count); never conflate 0x04 (Start/Stop Count) as PowerCycles.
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
            else if (id is 0xE7 or 0xCA)
            {
                // Allow 0% life left when not an all-zero placeholder; drop 0xAD (vendor-specific wear leveling).
                bool isBlankStub = current == 0 && worst == 0 && (threshold ?? 0) == 0 && raw48 == 0;
                if (!isBlankStub && current <= 100)
                    healthPct ??= current;
            }
            else if (id == 0xF1)
            {
                if (isSsd) hasLbaUnitCaveat = true;
                else hostWritesGb ??= TryConvertAtaLbaToGb(raw48, sectorBytes);
            }
            else if (id == 0xF2)
            {
                if (isSsd) hasLbaUnitCaveat = true;
                else hostReadsGb ??= TryConvertAtaLbaToGb(raw48, sectorBytes);
            }

            string status;
            if (id is 0xC2 or 0xBE)
            {
                int t = valData[off + 5];
                status = t >= 60 ? "Warning" : (t >= 50 ? "Caution" : "Normal");
            }
            else
            {
                status = (threshold.HasValue && threshold.Value > 0 && current <= threshold.Value)
                    ? "Warning"
                    : ((id is 0x05 or 0xC5 or 0xC6 or 0xC7 or 0x0A or 0xBB) && raw48 > 0 ? "Caution" : "Normal");
            }

            attrs.Add(new SmartAttributeEntry
            {
                IdHex = $"{id:X2}",
                Name = MapAtaAttrName(id),
                Current = current,
                Worst = worst,
                Threshold = threshold,
                RawValueText = FormatAtaRawValue(id, raw48, valData[off + 5], sectorBytes, isSsd),
                RawHexText = $"0x{raw48:X12}",
                Status = status
            });
        }

        if (attrs.Count == 0)
            return null;

        bool anyWarningAttr = attrs.Any(a => a.Status == "Warning");
        bool anySevereSectors = (reallocated ?? 0) >= 100 || (pending ?? 0) >= 50 || (uncorrectable ?? 0) >= 10;
        bool anyCautionAttr = (reallocated ?? 0) > 0 || (pending ?? 0) > 0 || (uncorrectable ?? 0) > 0 ||
                              attrs.Any(a => a.Status == "Caution");
        string healthStatus = (anyWarningAttr || anySevereSectors || tempC is >= 60)
            ? "Warning"
            : (anyCautionAttr || tempC is >= 50)
                ? "Caution"
                : "Healthy";

        var finalNote = hasLbaUnitCaveat
            ? $"{note} ATA 0xF1/0xF2 SSD units are vendor-specific (may be 32MiB/GiB rather than LBA); top host R/W left blank instead of guessing."
            : note;

        bool hasAllCore = tempC.HasValue && healthPct.HasValue && powerOnHours.HasValue && powerCycles.HasValue;
        var smart = new SmartHealthInfo
        {
            CollectionStatus = hasAllCore ? CollectionItemStatus.Success : CollectionItemStatus.Partial,
            CalibrationType = "DeviceReportedUncalibrated",
            DeviceReportedHealthStatus = healthStatus,
            HealthPercent = healthPct,
            TemperatureCelsiusDeviceReported = tempC,
            WearPercentDeviceReported = healthPct.HasValue ? Math.Clamp(100 - healthPct.Value, 0, 100) : null,
            PowerOnHours = powerOnHours,
            PowerCycles = powerCycles,
            HostReadsGb = hostReadsGb,
            HostWritesGb = hostWritesGb,
            ReadErrorsUncorrected = uncorrectable,
            // Do NOT misreport ATA 0xC5 (Current Pending Sector) as WriteErrorsUncorrected.
            WriteErrorsUncorrected = null,
            SmartSource = source,
            LimitationNote = finalNote,
            Attributes = attrs.ToImmutable()
        };

        return new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: smart,
            StandardText: "ACS / ATA8-ACS",
            SupportedFeaturesText: isSsd ? "S.M.A.R.T., TRIM, NCQ" : "S.M.A.R.T., NCQ",
            RotationRateText: isSsd ? "---- (SSD)" : "HDD",
            DiagnosticNote: finalNote);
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
        inBuf[9] = 0xA0;                              // bDriveHeadReg (omit obsolete PATA slave bit for modern AHCI/SATA)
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
        0xC8 => "写入错误率 (Write Error Rate)",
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

    [DllImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeviceIoControlPtr(
        SafeFileHandle hDevice,
        uint dwIoControlCode,
        IntPtr lpInBuffer,
        uint nInBufferSize,
        IntPtr lpOutBuffer,
        uint nOutBufferSize,
        out uint lpBytesReturned,
        IntPtr lpOverlapped);
}
