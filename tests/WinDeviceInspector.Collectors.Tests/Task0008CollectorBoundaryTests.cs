using System.Collections.Immutable;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Task0008CollectorBoundaryTests
{
    private const string EfiSystemPartitionGptGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";
    private const string BasicDataPartitionGptGuid = "{ebd0a0a2-b9e5-4433-87c0-68b6b72699c7}";

    [Fact]
    public void SystemHealthAndStartupProbe_RealHostQuery_ReportsExplicitStatusesWithoutSwallowing()
    {
        var errors = new List<CollectionErrorDetail>();
        var tasksRes = SystemHealthAndStartupProbe.QueryScheduledTasksWithStatus(errors);
        Assert.False(tasksRes.Items.IsDefault);
        Assert.True(
            tasksRes.Status is CollectionItemStatus.Success or CollectionItemStatus.Partial or CollectionItemStatus.PermissionDenied or CollectionItemStatus.Failed or CollectionItemStatus.Unsupported,
            $"Unexpected ScheduledTasks status: {tasksRes.Status}");

        var infra = SystemHealthAndStartupProbe.QueryInfrastructureHealthWithStatus(errors);
        Assert.True(Enum.IsDefined(infra.PagefileStatus));
        Assert.True(Enum.IsDefined(infra.HiberfilStatus));
        Assert.True(Enum.IsDefined(infra.EfiPartitionStatus));
        Assert.True(Enum.IsDefined(infra.LastWakeStatus));
    }

    [Fact]
    public void ScrubActionSecrets_RedactsSecretArgs_WhilePreservingOrdinaryFlags()
    {
        var raw = "\"C:\\Program Files\\Tool\\sync.exe\" --mode=readonly --token=secret999 --password=\"my pass\" --quiet";
        var scrubbed = SystemHealthAndStartupProbe.ScrubActionSecrets(raw)!;
        Assert.DoesNotContain("secret999", scrubbed);
        Assert.DoesNotContain("my pass", scrubbed);
        Assert.Contains("--token=<REDACTED_SECRET>", scrubbed);
        Assert.Contains("--password=<REDACTED_SECRET>", scrubbed);
        Assert.Contains("--mode=readonly", scrubbed);
        Assert.Contains("--quiet", scrubbed);
    }

    [Fact]
    public void GptEspGuid_DistinguishesEfiSystemPartitionFromOrdinaryFat32BasicData()
    {
        // Calls real production mapper instead of comparing test-only constants
        Assert.Equal("EFI", NativeStorageQueryClient.MapPartitionTypeLabel(EfiSystemPartitionGptGuid, null));
        Assert.Equal("EFI", NativeStorageQueryClient.MapPartitionTypeLabel(EfiSystemPartitionGptGuid.ToUpperInvariant(), null));
        Assert.Equal("BasicData", NativeStorageQueryClient.MapPartitionTypeLabel(BasicDataPartitionGptGuid, null));
        Assert.Equal("MSR", NativeStorageQueryClient.MapPartitionTypeLabel("{e3c9e316-0b5c-4db8-817d-f92df00215ae}", null));
        Assert.Equal("Recovery", NativeStorageQueryClient.MapPartitionTypeLabel("{de94bba4-06d1-4d40-a16a-bfd50179d6ac}", null));
        Assert.Equal("EFI", NativeStorageQueryClient.MapPartitionTypeLabel(null, 239));
        Assert.Equal("FAT32", NativeStorageQueryClient.MapPartitionTypeLabel(null, 12));
    }

    [Fact]
    public void MergeSatAndScsiLogSense_EnrichesMissingFieldsWithoutOverwritingSatValues_AndReportsPartial()
    {
        var sat = new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: new SmartHealthInfo
            {
                CollectionStatus = CollectionItemStatus.Partial,
                DeviceReportedHealthStatus = "Healthy",
                TemperatureCelsiusDeviceReported = 24,
                HealthPercent = null,
                PowerOnHours = null,
                PowerCycles = null,
                SmartSource = "DeviceIoControl:SCSI_SAT_PASS_THROUGH",
                LimitationNote = "SAT partial.",
                Attributes = ImmutableArray.Create(
                    new SmartAttributeEntry { IdHex = "05", Name = "ATA Reallocated", RawValueText = "0", Status = "Normal" },
                    new SmartAttributeEntry { IdHex = "C2", Name = "ATA Temp", RawValueText = "24", Status = "Normal" })
            },
            StandardText: "ACS / ATA8-ACS",
            SupportedFeaturesText: "S.M.A.R.T.",
            RotationRateText: "HDD",
            DiagnosticNote: "SAT OK");

        var sas = new NativeSmartProbeResult(
            Supported: true,
            AccessDenied: false,
            Smart: new SmartHealthInfo
            {
                CollectionStatus = CollectionItemStatus.Partial,
                DeviceReportedHealthStatus = "Caution",
                TemperatureCelsiusDeviceReported = 99, // Must NOT overwrite SAT's 24C
                HealthPercent = null,
                PowerOnHours = 12345,
                PowerCycles = 67,
                SmartSource = "DeviceIoControl:SCSI_LOG_SENSE",
                LimitationNote = "SCSI Log Sense.",
                Attributes = ImmutableArray.Create(
                    new SmartAttributeEntry { IdHex = "0D", Name = "SCSI Temp", RawValueText = "99 °C", Status = "Warning" },
                    new SmartAttributeEntry { IdHex = "15", Name = "SCSI POH", RawValueText = "12,345 h" },
                    new SmartAttributeEntry { IdHex = "0E", Name = "SCSI Cycles", RawValueText = "67" },
                    new SmartAttributeEntry { IdHex = "05", Name = "SCSI Verify Errors", RawValueText = "0", Status = "Normal" })
            },
            StandardText: "SCSI / SAS",
            SupportedFeaturesText: "S.M.A.R.T. (SCSI Log Sense)",
            RotationRateText: "SAS HDD",
            DiagnosticNote: "SCSI Log Sense OK");

        var merged = NativeStorageSmartProbe.MergeSatAndScsiLogSense(sat, sas);
        Assert.NotNull(merged.Smart);
        Assert.Equal(24, merged.Smart!.TemperatureCelsiusDeviceReported);
        Assert.Null(merged.Smart.HealthPercent);
        Assert.Equal(12345UL, merged.Smart.PowerOnHours);
        Assert.Equal(67UL, merged.Smart.PowerCycles);
        Assert.Equal(CollectionItemStatus.Partial, merged.Smart.CollectionStatus);
        Assert.Equal("Caution", merged.Smart.DeviceReportedHealthStatus);
        Assert.Equal("DeviceIoControl:SCSI_SAT_PASS_THROUGH + SCSI_LOG_SENSE", merged.Smart.SmartSource);
        // Must append SCSI 15 & 0E, must NOT duplicate 0D (temp already from SAT) or collide ATA 05 with SCSI 05
        Assert.Contains(merged.Smart.Attributes, a => a.IdHex == "15");
        Assert.Contains(merged.Smart.Attributes, a => a.IdHex == "0E");
        Assert.DoesNotContain(merged.Smart.Attributes, a => a.IdHex == "0D");
        Assert.Single(merged.Smart.Attributes, a => a.IdHex == "05");
    }

    [Theory]
    [InlineData(0x03, 123u)]
    [InlineData(0x04, 248u)]
    public void DecodeScsiLogCycles_AcceptsBothParam0003And0004(byte paramCode, uint expected)
    {
        var page = new byte[]
        {
            0x0E, 0x00, 0x00, 0x08, // Page 0x0E, length 8
            0x00, paramCode, 0x00, 0x04,
            (byte)(expected >> 24), (byte)(expected >> 16), (byte)(expected >> 8), (byte)expected
        };
        Assert.Equal((ulong)expected, NativeStorageSmartProbe.DecodeScsiLogCycles(page));
    }

    [Fact]
    public void TryQueryPhysicalDrive_SkipsNoMediaZeroByteAndUsbWhenConfigured()
    {
        var noMedia = NativeStorageSmartProbe.TryQueryPhysicalDrive(99, "USB", "HDD", skipUsbPassThrough: false, diskSizeBytes: 5_000_000_000_000UL, operationalStatus: "NoMedia(53266)");
        Assert.False(noMedia.Supported);
        Assert.Contains("NoMedia", noMedia.DiagnosticNote);

        var zeroByte = NativeStorageSmartProbe.TryQueryPhysicalDrive(99, "USB", null, skipUsbPassThrough: false, diskSizeBytes: 0UL, operationalStatus: "Online");
        Assert.False(zeroByte.Supported);
        Assert.Contains("0-byte", zeroByte.DiagnosticNote);

        var skipUsb = NativeStorageSmartProbe.TryQueryPhysicalDrive(99, "USB", "HDD", skipUsbPassThrough: true, diskSizeBytes: 5_000_000_000_000UL, operationalStatus: "Online");
        Assert.False(skipUsb.Supported);
        Assert.Contains("user setting", skipUsb.DiagnosticNote);
    }

    [Fact]
    public void SliceScsiLogSensePayload_ClampsLargePageToBufferLength()
    {
        // Simulates Page 0x15 declaring pageLen=200 while response buffer holds 128 bytes
        var data = new byte[128];
        data[0] = 0x15;
        data[2] = 0x00;
        data[3] = 200;
        data[4] = 0x00;
        data[5] = 0x00;
        data[6] = 0x00;
        data[7] = 0x04;
        var sliced = NativeStorageSmartProbe.SliceScsiLogSensePayload(data, 0x15);
        Assert.NotNull(sliced);
        Assert.Equal(128, sliced!.Length);
    }

    [Fact]
    public void DecodeNominalRotationRate_HandlesScsiVpdB1AndAtaIdentify()
    {
        var vpd7200 = new byte[64];
        vpd7200[1] = 0xB1;
        vpd7200[3] = 0x3C;
        vpd7200[4] = 0x1C; // 7200 = 0x1C20 BE
        vpd7200[5] = 0x20;
        Assert.Equal("7200 RPM", NativeStorageSmartProbe.DecodeScsiVpdB1RotationRate(vpd7200));

        var vpdSsd = new byte[64];
        vpdSsd[1] = 0xB1;
        vpdSsd[3] = 0x3C;
        vpdSsd[5] = 0x01;
        Assert.Equal("---- (SSD)", NativeStorageSmartProbe.DecodeScsiVpdB1RotationRate(vpdSsd));

        var vpdUnreported = new byte[64];
        vpdUnreported[1] = 0xB1;
        vpdUnreported[3] = 0x3C;
        Assert.Null(NativeStorageSmartProbe.DecodeScsiVpdB1RotationRate(vpdUnreported));

        var vpdWrongPage = new byte[64];
        vpdWrongPage[1] = 0x80;
        vpdWrongPage[3] = 0x3C;
        Assert.Null(NativeStorageSmartProbe.DecodeScsiVpdB1RotationRate(vpdWrongPage));

        var id5400 = new byte[512];
        id5400[434] = 0x18; // 5400 = 0x1518 LE
        id5400[435] = 0x15;
        Assert.Equal("5400 RPM", NativeStorageSmartProbe.DecodeAtaIdentifyRotationRate(id5400));

        var idReserved = new byte[512];
        idReserved[434] = 0xFF;
        idReserved[435] = 0xFF;
        Assert.Null(NativeStorageSmartProbe.DecodeAtaIdentifyRotationRate(idReserved));
    }

    [Fact]
    public void DecodeScsiLogCyclesDetailed_KeepsStartStopAndLoadUnloadDistinct()
    {
        var page = new byte[]
        {
            0x0E, 0x00, 0x00, 0x10, // Page 0x0E, length 16
            0x00, 0x03, 0x00, 0x04, 0x00, 0x00, 0x00, 0x7B, // Start-Stop = 123
            0x00, 0x04, 0x00, 0x04, 0x00, 0x00, 0x0F, 0xF4  // Load-Unload = 4084
        };
        var (startStop, loadUnload) = NativeStorageSmartProbe.DecodeScsiLogCyclesDetailed(page);
        Assert.Equal(123UL, startStop);
        Assert.Equal(4084UL, loadUnload);
        Assert.Equal(123UL, NativeStorageSmartProbe.DecodeScsiLogCycles(page));

        var onlyLoadUnload = new byte[]
        {
            0x0E, 0x00, 0x00, 0x08,
            0x00, 0x04, 0x00, 0x04, 0x00, 0x00, 0x00, 0xF8 // 248
        };
        var (ss2, lu2) = NativeStorageSmartProbe.DecodeScsiLogCyclesDetailed(onlyLoadUnload);
        Assert.Null(ss2);
        Assert.Equal(248UL, lu2);
    }

    [Fact]
    public void ParseAtaSmartTables_EnforcesHonestHealthThresholds_ZeroLife_NoPendingAsWrite_AndNo04AsPowerCycles()
    {
        static void WriteAttr(byte[] val, byte[] thresh, int slot, byte id, byte cur, byte worst, byte th, ulong raw)
        {
            int off = 2 + slot * 12;
            val[off] = id;
            val[off + 3] = cur;
            val[off + 4] = worst;
            for (int b = 0; b < 6; b++) val[off + 5 + b] = (byte)(raw >> (8 * b));
            thresh[off] = id;
            thresh[off + 1] = th;
        }

        // Case 1: 0xC5 pending > 0 must NOT map to WriteErrorsUncorrected; 0x04 alone must NOT populate PowerCycles; 0xAD must NOT fabricate HealthPercent.
        var val = new byte[512];
        var thr = new byte[512];
        WriteAttr(val, thr, 0, 0x04, 100, 100, 0, 250); // Start/Stop only
        WriteAttr(val, thr, 1, 0xC5, 100, 100, 0, 3);   // Pending sector
        WriteAttr(val, thr, 2, 0xAD, 88, 88, 0, 123);   // Vendor-specific wear leveling
        var r1 = NativeStorageSmartProbe.ParseAtaSmartTables(val, thr, "SSD", "Test", "Note");
        Assert.NotNull(r1?.Smart);
        Assert.Null(r1!.Smart!.WriteErrorsUncorrected);
        Assert.Null(r1.Smart.PowerCycles);
        Assert.Null(r1.Smart.HealthPercent);
        Assert.Equal("Caution", r1.Smart.DeviceReportedHealthStatus);

        // Case 2: Pre-fail threshold breach (current <= threshold) escalates to Warning; 0xE7 with cur=0, worst=100 reports 0%.
        var val2 = new byte[512];
        var thr2 = new byte[512];
        WriteAttr(val2, thr2, 0, 0x01, 20, 20, 36, 0);   // Below threshold -> Warning
        WriteAttr(val2, thr2, 1, 0xE7, 0, 100, 10, 100); // True 0% life left
        WriteAttr(val2, thr2, 2, 0x0C, 100, 100, 0, 42); // Real power cycle count
        WriteAttr(val2, thr2, 3, 0xF1, 100, 100, 0, 1000000);
        var r2 = NativeStorageSmartProbe.ParseAtaSmartTables(val2, thr2, "SSD", "Test", "Note");
        Assert.NotNull(r2?.Smart);
        Assert.Equal("Warning", r2!.Smart!.DeviceReportedHealthStatus);
        Assert.Equal(0, r2.Smart.HealthPercent);
        Assert.Equal(42UL, r2.Smart.PowerCycles);
        Assert.Null(r2.Smart.HostWritesGb); // SSD 0xF1 unit is ambiguous -> not blindly claimed
        Assert.Contains("vendor-specific", r2.Smart.LimitationNote);

        // Case 3: Cancelled token aborts before touching PhysicalDrive
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        Assert.Throws<OperationCanceledException>(() =>
            NativeStorageSmartProbe.TryQueryPhysicalDrive(99, "SATA", "HDD", cancellationToken: cts.Token));
    }

    [Fact]
    public void FormatAtaRawValue_IncludesHonestUnitsForTempPohAndLba()
    {
        Assert.Equal("35 °C", NativeStorageSmartProbe.FormatAtaRawValue(0xC2, 35, 35));
        Assert.Equal("42 °C", NativeStorageSmartProbe.FormatAtaRawValue(0xBE, 0x002A002A, 42));
        Assert.Equal("48,825 h", NativeStorageSmartProbe.FormatAtaRawValue(0x09, 48825, 0xB9));
        Assert.Equal("167,642,515,312 (85.83 TB)", NativeStorageSmartProbe.FormatAtaRawValue(0xF1, 167642515312UL, 0, 512));
        Assert.Equal("4,102,035,254,768 (2.10 PB)", NativeStorageSmartProbe.FormatAtaRawValue(0xF2, 4102035254768UL, 0, 512));
        Assert.Contains("vendor unit may differ", NativeStorageSmartProbe.FormatAtaRawValue(0xF1, 1000000UL, 0, 512, isSsd: true));
        Assert.Equal("250", NativeStorageSmartProbe.FormatAtaRawValue(0x04, 250, 250));
    }

    [Fact]
    public async Task NativeCoreAudioClient_QueryEndpointsAsync_CompletesCleanly()
    {
        var client = new NativeCoreAudioClient();
        var outcome = await client.QueryEndpointsAsync(CancellationToken.None);
        Assert.NotNull(outcome);
        // On a Windows host with audio or headless audio service, outcome must never throw and must record errors if partial/failed.
        if (!outcome.Succeeded)
        {
            Assert.False(outcome.Errors.IsEmpty);
        }
    }
}
