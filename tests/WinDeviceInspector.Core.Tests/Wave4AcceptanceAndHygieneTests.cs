using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class Wave4AcceptanceAndHygieneTests
{
    [Fact]
    public void HardwareAcceptanceChecklist_NeverPromotesNotTestedToPass_AndEnvelopesExport()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "SYNTH-PC",
            SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = now,
            EndedAtLocal = now.AddMilliseconds(20),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now,
            EndedAtUtc = now.AddMilliseconds(20),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"C:\WDI",
            ModuleResults =
            [
                new ModuleExecutionResult
                {
                    ModuleId = "basic_system_hardware",
                    ChapterNumber = 1,
                    DisplayNameZh = "基础",
                    DisplayNameEn = "Basic",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new BasicSystemSnapshotDto { BaseboardManufacturer = "ASUS", BaseboardProduct = "X870-A", BaseboardSerialNumber = "BB-1" }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "power_battery",
                    ChapterNumber = 12,
                    DisplayNameZh = "电源",
                    DisplayNameEn = "Power",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new PowerAndBatterySnapshotDto { BatteryPresence = "NotPresent" }
                }
            ]
        };

        var sheet = HardwareAcceptanceChecklist.Evaluate(snap, hotPlugSession: null);
        Assert.Equal(AcceptanceVerdict.Pass, sheet.Items.First(x => x.ItemKey == "MotherboardIdentity").Verdict);
        Assert.Equal(AcceptanceVerdict.NotTested, sheet.Items.First(x => x.ItemKey == "UsbHotPlug").Verdict);
        Assert.Equal(AcceptanceVerdict.NotTested, sheet.Items.First(x => x.ItemKey == "CpuSocketPins").Verdict);
        Assert.Equal(AcceptanceVerdict.NotApplicable, sheet.Items.First(x => x.ItemKey == "BatteryHealth").Verdict);
        Assert.True(sheet.NotTestedCount >= 5);

        var txt = HardwareAcceptanceChecklist.ExportOnePageChecklist(sheet, "deadbeef");
        Assert.Equal(EnvelopeVerificationStatus.Intact, ReportEvidenceEnvelope.VerifyEnvelope(txt).Status);
        Assert.Contains("NotTested items are NEVER treated as Pass", txt);
    }

    [Fact]
    public void HardwareAcceptanceChecklist_TightenedVerdicts_PcieDowngrade_PartialSmart_UnknownBattery()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "SYNTH-PC",
            SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = now,
            EndedAtLocal = now,
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now,
            EndedAtUtc = now,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"C:\WDI",
            ModuleResults =
            [
                new ModuleExecutionResult
                {
                    ModuleId = "gpu_info",
                    ChapterNumber = 2,
                    DisplayNameZh = "显卡",
                    DisplayNameEn = "GPU",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new GpuSnapshotDto
                    {
                        Adapters =
                        [
                            new GpuAdapterInfo { Name = "GPU0", PcieLinkSummary = "PCIe Gen3 x8 (Max Gen4 x16) [Downgraded]" }
                        ]
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "storage_disks",
                    ChapterNumber = 8,
                    DisplayNameZh = "存储",
                    DisplayNameEn = "Storage",
                    Status = CollectionItemStatus.Partial,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new StorageSnapshotDto
                    {
                        PhysicalDisks =
                        [
                            new PhysicalDiskInfo { DiskNumber = 0, Model = "NVMe0", Smart = new SmartHealthInfo { CollectionStatus = CollectionItemStatus.Success, HealthPercent = 98, TemperatureCelsiusDeviceReported = 35 } },
                            new PhysicalDiskInfo { DiskNumber = 1, Model = "USB1", Smart = new SmartHealthInfo { CollectionStatus = CollectionItemStatus.Unsupported } }
                        ]
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "power_battery",
                    ChapterNumber = 12,
                    DisplayNameZh = "电源",
                    DisplayNameEn = "Power",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new PowerAndBatterySnapshotDto { BatteryPresence = "Unknown" }
                }
            ]
        };

        var sheet = HardwareAcceptanceChecklist.Evaluate(snap);
        Assert.Equal(AcceptanceVerdict.Fail, sheet.Items.First(x => x.ItemKey == "PcieLinks").Verdict);
        Assert.Equal(AcceptanceVerdict.NotTested, sheet.Items.First(x => x.ItemKey == "StorageSmart").Verdict);
        Assert.Equal(AcceptanceVerdict.NotTested, sheet.Items.First(x => x.ItemKey == "BatteryHealth").Verdict);
    }

    [Fact]
    public void ReportEvidenceEnvelope_MetadataTamper_AndNoTrailingCrlf_RoundTrip()
    {
        var meta = new ReportEnvelopeMetadata(
            ExeSha256: "0123456789abcdef",
            SoftwareVersion: "v1.3.3-dev",
            BuildCommit: "abc1234",
            MachineFingerprint: "fp-original-0001",
            ClockCredibility: "LocalSystemClock_Unverified",
            ClockNotes: null);

        var sealedTxt = ReportEvidenceEnvelope.AppendEnvelope("Line1\r\nLine2WithoutTrailingNewline", meta);
        var ok = ReportEvidenceEnvelope.VerifyEnvelope(sealedTxt);
        Assert.Equal(EnvelopeVerificationStatus.Intact, ok.Status);
        Assert.False(ok.ResealedFromModified);

        var tamperedFp = sealedTxt.Replace("fp-original-0001", "fp-forged-999999", StringComparison.Ordinal);
        Assert.Equal(EnvelopeVerificationStatus.Modified, ReportEvidenceEnvelope.VerifyEnvelope(tamperedFp).Status);

        var tamperedExe = sealedTxt.Replace("0123456789abcdef", "ffffffffffffffff", StringComparison.Ordinal);
        Assert.Equal(EnvelopeVerificationStatus.Modified, ReportEvidenceEnvelope.VerifyEnvelope(tamperedExe).Status);

        var tamperedClock = sealedTxt.Replace("LocalSystemClock_Unverified", "NtpVerified", StringComparison.Ordinal);
        Assert.Equal(EnvelopeVerificationStatus.Modified, ReportEvidenceEnvelope.VerifyEnvelope(tamperedClock).Status);
    }

    [Fact]
    public void HardwareAcceptanceChecklist_UsbPartialBaseline_AndPcieDeniedOrType9Only_StayNotTested()
    {
        var now = DateTimeOffset.UtcNow;
        var basePorts = ImmutableArray.Create(
            new UsbHubPortInfo { HubInstanceId = "H1", PortIndex = 1, IsOccupied = false, ConnectionStatus = "NoDeviceConnected" },
            new UsbHubPortInfo { HubInstanceId = "H1", PortIndex = 2, IsOccupied = false, ConnectionStatus = "NoDeviceConnected" });
        var oneHit = ImmutableArray.Create(
            new UsbHotPlugResultItem("Rear#1", UsbHotPlugStatus.Detected, "H1", 1, "046D", "C52B", "HighSpeed_480Mbps", "IOCTL", null, now, "ok"));
        var twoHits = oneHit.Add(
            new UsbHotPlugResultItem("Rear#2", UsbHotPlugStatus.Detected, "H1", 2, "046D", "C52B", "HighSpeed_480Mbps", "IOCTL", null, now, "ok"));

        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(), ScanMode = ScanMode.Full, ComputerName = "SYNTH-PC", SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = now, EndedAtLocal = now, TimeZoneId = "UTC", UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now, EndedAtUtc = now, Privilege = ExecutionPrivilegeLevel.StandardUser, PortableRoot = @"C:\WDI",
            ModuleResults =
            [
                new ModuleExecutionResult
                {
                    ModuleId = "basic", ChapterNumber = 1, DisplayNameZh = "基础", DisplayNameEn = "Basic",
                    Status = CollectionItemStatus.Success, DataSource = "Test", StartedAtUtc = now, EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new BasicSystemSnapshotDto { ExpansionSlots = [new PcieSlotInfo { SlotDesignation = "PCIEX16_1" }] }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "gpu", ChapterNumber = 2, DisplayNameZh = "显卡", DisplayNameEn = "GPU",
                    Status = CollectionItemStatus.Partial, DataSource = "Test", StartedAtUtc = now, EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new GpuSnapshotDto { Adapters = [new GpuAdapterInfo { Name = "GPU0", PcieLinkSummary = "PCIe Link: PermissionDenied" }] }
                }
            ]
        };

        var partialSheet = HardwareAcceptanceChecklist.Evaluate(snap, new UsbHotPlugTestSession(basePorts, oneHit, now));
        Assert.Equal(AcceptanceVerdict.NotTested, partialSheet.Items.First(x => x.ItemKey == "UsbHotPlug").Verdict);
        Assert.Contains("CoveredBaselinePorts=1/2", partialSheet.Items.First(x => x.ItemKey == "UsbHotPlug").EvidenceSummary);
        Assert.Equal(AcceptanceVerdict.NotTested, partialSheet.Items.First(x => x.ItemKey == "PcieLinks").Verdict);

        var fullSheet = HardwareAcceptanceChecklist.Evaluate(snap, new UsbHotPlugTestSession(basePorts, twoHits, now));
        Assert.Equal(AcceptanceVerdict.Pass, fullSheet.Items.First(x => x.ItemKey == "UsbHotPlug").Verdict);

        // Wave 5.2: empty baseline MUST stay NotTested; non-baseline / unidentified Detected MUST NOT count; case-insensitive match!
        var emptyBaseSheet = HardwareAcceptanceChecklist.Evaluate(snap, new UsbHotPlugTestSession(ImmutableArray<UsbHubPortInfo>.Empty, twoHits, now));
        Assert.Equal(AcceptanceVerdict.NotTested, emptyBaseSheet.Items.First(x => x.ItemKey == "UsbHotPlug").Verdict);

        var mixedHits = ImmutableArray.Create(
            new UsbHotPlugResultItem("Rear#1", UsbHotPlugStatus.Detected, "h1", 1, "046D", "C52B", "HighSpeed_480Mbps", "IOCTL", null, now, "ok"),
            new UsbHotPlugResultItem("Fake#99", UsbHotPlugStatus.Detected, "OTHER_HUB", 99, "046D", "C52B", "HighSpeed_480Mbps", "IOCTL", null, now, "ok"),
            new UsbHotPlugResultItem("NoId", UsbHotPlugStatus.Detected, null, null, "046D", "C52B", "HighSpeed_480Mbps", "IOCTL", null, now, "ok"));
        var nonBaseSheet = HardwareAcceptanceChecklist.Evaluate(snap, new UsbHotPlugTestSession(basePorts, mixedHits, now));
        Assert.Equal(AcceptanceVerdict.NotTested, nonBaseSheet.Items.First(x => x.ItemKey == "UsbHotPlug").Verdict);
        Assert.Contains("CoveredBaselinePorts=1/2", nonBaseSheet.Items.First(x => x.ItemKey == "UsbHotPlug").EvidenceSummary);
        Assert.Contains("IgnoredNonBaselineOrUnidentified=2", nonBaseSheet.Items.First(x => x.ItemKey == "UsbHotPlug").EvidenceSummary);

        // PCIe link with '?' MUST stay NotTested
        var questionSnap = snap with
        {
            ModuleResults =
            [
                new ModuleExecutionResult
                {
                    ModuleId = "gpu", ChapterNumber = 2, DisplayNameZh = "显卡", DisplayNameEn = "GPU",
                    Status = CollectionItemStatus.Partial, DataSource = "Test", StartedAtUtc = now, EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new GpuSnapshotDto { Adapters = [new GpuAdapterInfo { Name = "GPU0", PcieLinkSummary = "PCIe Gen? x16" }] }
                }
            ]
        };
        Assert.Equal(AcceptanceVerdict.NotTested, HardwareAcceptanceChecklist.Evaluate(questionSnap).Items.First(x => x.ItemKey == "PcieLinks").Verdict);
    }

    [Fact]
    public void JsonReportExporter_EmitsVerifiablePayloadSha256_AndDetectsTamper()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(), ScanMode = ScanMode.Full, ComputerName = "SYNTH-PC", SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = now, EndedAtLocal = now, TimeZoneId = "UTC", UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now, EndedAtUtc = now, Privilege = ExecutionPrivilegeLevel.StandardUser, PortableRoot = @"C:\WDI",
            ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
        };
        var rawBytes = WinDeviceInspector.Core.Serialization.JsonReportExporter.ExportUtf8Bytes(snap);
        Assert.True(WinDeviceInspector.Core.Serialization.JsonReportExporter.VerifyPayloadSha256(rawBytes, out var exp, out var act));
        Assert.Equal(exp, act);

        var tampered = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(rawBytes).Replace("SYNTH-PC", "FORGED-PC", StringComparison.Ordinal));
        Assert.False(WinDeviceInspector.Core.Serialization.JsonReportExporter.VerifyPayloadSha256(tampered, out _, out _));
    }
}
