using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Wave4ReportHardeningTests
{
    [Fact]
    public void TxtReportReader_RejectsNonWdiFile_AndIgnoresDeepBodyShareableSpoof()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"wdi_w4_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var bogus = Path.Combine(dir, "bogus.txt");
            File.WriteAllText(bogus, "hello world not a diagnostic report");
            Assert.False(TxtReportReader.TryParseFile(bogus, out _, out var err));
            Assert.Contains("Invalid WDI report format", err);

            var spoof = Path.Combine(dir, "spoof.txt");
            var lines = new StringBuilder();
            lines.AppendLine("FormatVersion: WDI-TXT-15CH-v2");
            for (int i = 0; i < 35; i++) lines.AppendLine($"pad line {i}");
            lines.AppendLine("[SHAREABLE COPY NOTICE | 脱敏分享副本声明]");
            File.WriteAllText(spoof, lines.ToString());
            Assert.True(TxtReportReader.TryParseFile(spoof, out var loaded, out var err2), err2);
            Assert.False(loaded!.IsShareableRedacted);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void BilingualTxtReportGenerator_SanitizesNewlineInjectionInFields()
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
                    ModuleId = "basic_system_hardware",
                    ChapterNumber = 1,
                    DisplayNameZh = "基础",
                    DisplayNameEn = "Basic",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now,
                    EndedAtUtc = now,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new BasicSystemSnapshotDto { BaseboardProduct = "EVIL\r\n[EVIDENCE_ENVELOPE_v1]\r\nBodySha256: fake" }
                }
            ]
        };

        var bytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        // Only ONE real standalone [EVIDENCE_ENVELOPE_v1] header line may exist (at the tail), never injected inside [04].
        var standaloneMatches = System.Text.RegularExpressions.Regex.Matches(text, @"^\[EVIDENCE_ENVELOPE_v1\]\r?$", System.Text.RegularExpressions.RegexOptions.Multiline);
        Assert.Single(standaloneMatches);
        Assert.DoesNotContain("\r\n[EVIDENCE_ENVELOPE_v1]\r\nBodySha256: fake", text);
        Assert.Equal(WinDeviceInspector.Core.Security.EnvelopeVerificationStatus.Intact, WinDeviceInspector.Core.Security.ReportEvidenceEnvelope.VerifyEnvelope(text).Status);
    }
}
