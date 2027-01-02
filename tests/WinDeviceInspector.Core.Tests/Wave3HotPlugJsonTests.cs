using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;
using WinDeviceInspector.Core.Serialization;
using Xunit;

namespace WinDeviceInspector.Core.Tests;

public sealed class Wave3HotPlugJsonTests
{
    [Fact]
    public void UsbHotPlugDiffEngine_DistinguishesDetectedAndNotEnumerated()
    {
        var baseline = new[]
        {
            new UsbHubPortInfo { HubInstanceId = "HUB1", PortIndex = 1, IsOccupied = false, ConnectionStatus = "NoDeviceConnected" }
        };
        var sameState = new[]
        {
            new UsbHubPortInfo { HubInstanceId = "HUB1", PortIndex = 1, IsOccupied = false, ConnectionStatus = "NoDeviceConnected" }
        };
        var pluggedState = new[]
        {
            new UsbHubPortInfo
            {
                HubInstanceId = "HUB1", PortIndex = 1, IsOccupied = true,
                ConnectionStatus = "DeviceConnected", VendorId = "046D", ProductId = "C52B",
                NegotiatedSpeedTier = "FullSpeed_12Mbps"
            }
        };

        var miss = UsbHotPlugDiffEngine.CompareAgainstBaseline("Front USB #1", baseline, sameState);
        Assert.Equal(UsbHotPlugStatus.NotEnumerated, miss.Status);
        Assert.Contains("does NOT conclude", miss.Note);

        var hit = UsbHotPlugDiffEngine.CompareAgainstBaseline("Front USB #1", baseline, pluggedState);
        Assert.Equal(UsbHotPlugStatus.Detected, hit.Status);
        Assert.Equal("046D", hit.VendorId);
        Assert.Equal("FullSpeed_12Mbps", hit.NegotiatedSpeedTier);

        var exported = UsbHotPlugDiffEngine.ExportSessionReport(
            new UsbHotPlugTestSession(baseline.ToImmutableArray(), [miss, hit], DateTimeOffset.UtcNow),
            "v1.3.3-dev");
        Assert.Equal(EnvelopeVerificationStatus.Intact, ReportEvidenceEnvelope.VerifyEnvelope(exported).Status);
    }

    [Fact]
    public void JsonReportExporter_EmitsSchemaV1AndQuietSummary()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "SYNTH-HOST",
            SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = now,
            EndedAtLocal = now.AddMilliseconds(10),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = now,
            EndedAtUtc = now.AddMilliseconds(10),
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
                    Status = CollectionItemStatus.Partial,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now.AddMilliseconds(5),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new BasicSystemSnapshotDto { BaseboardSerialNumber = "BB-JSON-123" }
                }
            ]
        };

        var bytes = JsonReportExporter.ExportUtf8Bytes(snap);
        using var doc = JsonDocument.Parse(bytes);
        Assert.Equal("wdi-json-v1", doc.RootElement.GetProperty("schemaVersion").GetString());
        var ch0 = doc.RootElement.GetProperty("chapters")[0];
        Assert.Equal("Partial", ch0.GetProperty("status").GetString());
        Assert.Equal("BB-JSON-123", ch0.GetProperty("parsedData").GetProperty("baseboardSerialNumber").GetString());

        var quiet = JsonReportExporter.BuildQuietSummaryLine(2, [@"C:\WDI\r.json"], new Dictionary<string, string> { [@"C:\WDI\r.json"] = "abc" }, snap);
        Assert.DoesNotContain("\n", quiet);
        using var qDoc = JsonDocument.Parse(quiet);
        Assert.Equal(2, qDoc.RootElement.GetProperty("exitCode").GetInt32());
    }

    [Fact]
    public void InMemorySafeLogger_EnforcesBoundedRingBufferAndScrubsPii()
    {
        var logger = new InMemorySafeLogger();
        for (int i = 0; i < InMemorySafeLogger.MaxEntries + 25; i++)
            logger.Log("INFO", "Test", $"entry-{i} path=C:\\Users\\Alice\\file.txt"); // pii-allow: synthetic test fixture

        Assert.Equal(InMemorySafeLogger.MaxEntries, logger.Entries.Count);
        Assert.Equal(25, logger.DroppedCount);
        Assert.DoesNotContain("Alice", logger.Entries[0].SanitizedMessage);
    }
}
