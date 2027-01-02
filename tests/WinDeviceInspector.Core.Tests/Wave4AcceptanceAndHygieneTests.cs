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
}
