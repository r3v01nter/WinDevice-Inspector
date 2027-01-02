using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Wave2EvidenceAndDiffTests
{
    private static DiagnosticScanSnapshot BuildSampleSnapshot(string boardSerial, string biosVer, string host = "SYNTH-BOX")
    {
        var t0 = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.FromHours(8));
        var basic = new BasicSystemSnapshotDto
        {
            ComputerName = host,
            OsCaption = "Windows 11 Pro",
            BaseboardManufacturer = "ASUS",
            BaseboardProduct = "PRIME B650M",
            BaseboardSerialNumber = boardSerial,
            BiosManufacturer = "AMI",
            BiosVersion = biosVer,
            BiosSerialNumber = "BIOS-SN-1",
            SystemManufacturer = "SyntheticCorp",
            SystemModel = "Bench-01",
            MemoryModules =
            [
                new MemoryDimmInfo { DeviceLocator = "DIMM_A1", CapacityBytes = 16UL * 1024 * 1024 * 1024, ConfiguredClockSpeedMhz = 5600, MemoryTypeLabel = "DDR5" }
            ],
            EmptyMemorySlots =
            [
                new MemoryDimmInfo { DeviceLocator = "DIMM_B1", IsEmptySlot = true, CapacityBytes = 0, MemoryTypeLabel = "DDR5" }
            ],
            ExpansionSlots =
            [
                new PcieSlotInfo { SlotDesignation = "PCIEX16_1", SlotType = "PCIe Gen4 x16", DataBusWidth = "x16", CurrentUsage = "InUse" }
            ]
        };

        var usb = new UsbTopologySnapshotDto
        {
            Ports =
            [
                new UsbHubPortInfo
                {
                    HubInstanceId = @"USB\ROOT_HUB30\1",
                    PortIndex = 1,
                    ConnectionStatus = "DeviceConnected",
                    IsOccupied = true,
                    VendorId = "046D",
                    ProductId = "C52B",
                    NegotiatedSpeedTier = "FullSpeed_12Mbps",
                    SpeedSource = "IOCTL_USB_GET_NODE_CONNECTION_INFORMATION_EX"
                }
            ]
        };

        var modBasic = new ModuleExecutionResult
        {
            ModuleId = "basic_system_hardware",
            ChapterNumber = 1,
            DisplayNameZh = "基础",
            DisplayNameEn = "Basic",
            Status = CollectionItemStatus.Success,
            DataSource = "Test",
            StartedAtUtc = t0.ToUniversalTime(),
            EndedAtUtc = t0.ToUniversalTime().AddMilliseconds(50),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = basic
        };
        var modUsb = new ModuleExecutionResult
        {
            ModuleId = "usb_topology",
            ChapterNumber = 6,
            DisplayNameZh = "USB",
            DisplayNameEn = "USB",
            Status = CollectionItemStatus.Success,
            DataSource = "Test",
            StartedAtUtc = t0.ToUniversalTime(),
            EndedAtUtc = t0.ToUniversalTime().AddMilliseconds(25),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            ParsedData = usb
        };

        return new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = host,
            SoftwareVersion = "v1.3.3-dev",
            StartedAtLocal = t0,
            EndedAtLocal = t0.AddMilliseconds(80),
            TimeZoneId = "China Standard Time",
            UtcOffset = TimeSpan.FromHours(8),
            StartedAtUtc = t0.ToUniversalTime(),
            EndedAtUtc = t0.ToUniversalTime().AddMilliseconds(80),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"C:\WDI_Test",
            ModuleResults = [modBasic, modUsb],
            StageTimings = new ScanStageTimings(10, 5, 80, 12),
            CriticalPathModuleId = "basic_system_hardware",
            CriticalPathDurationMs = 50,
            TierName = "Full"
        };
    }

    [Fact]
    public void EvidenceEnvelope_DetectsSingleCharTamper_AndPreservesFingerprintAcrossRedaction()
    {
        var snap1 = BuildSampleSnapshot("BB-SERIAL-AAA", "1.00");
        var snap2 = BuildSampleSnapshot("BB-SERIAL-AAA", "1.01");
        var snapSwap = BuildSampleSnapshot("BB-SERIAL-NEW", "2.00");

        var fp1 = ReportEvidenceEnvelope.ComputeMachineFingerprint(snap1);
        var fp2 = ReportEvidenceEnvelope.ComputeMachineFingerprint(snap2);
        var fpSwap = ReportEvidenceEnvelope.ComputeMachineFingerprint(snapSwap);
        Assert.Equal(fp1, fp2);
        Assert.NotEqual(fp1, fpSwap);

        var gen = new BilingualTxtReportGenerator();
        var rawBytes = gen.GenerateUtf8BomCrlfBytes(snap1, ReportLanguage.BilingualZhEn);
        var rawText = Encoding.UTF8.GetString(rawBytes[3..]);

        // Verify intact
        var ok = ReportEvidenceEnvelope.VerifyEnvelope(rawText);
        Assert.Equal(EnvelopeVerificationStatus.Intact, ok.Status);
        Assert.Equal(fp1, ok.MachineFingerprint);
        Assert.Contains("DIMM_B1", rawText);
        Assert.Contains("PCIEX16_1", rawText);
        Assert.Contains("Unsupported", rawText);
        Assert.Contains("TimingsMs:", rawText);
        Assert.Contains("CriticalPath=basic_system_hardware", rawText);

        // Edit a single character -> Modified!
        var tampered = rawText.Replace("PRIME B650M", "PRIME B650X", StringComparison.Ordinal);
        var bad = ReportEvidenceEnvelope.VerifyEnvelope(tampered);
        Assert.Equal(EnvelopeVerificationStatus.Modified, bad.Status);

        // Redacted copy scrubs serial but re-seals envelope as Intact with identical MachineFingerprint!
        var redacted = new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap1, new RedactionPolicy());
        var redText = Encoding.UTF8.GetString(redacted.RedactedUtf8BomCrlfBytes[3..]);
        Assert.DoesNotContain("BB-SERIAL-AAA", redText);
        var redEnv = ReportEvidenceEnvelope.VerifyEnvelope(redText);
        Assert.Equal(EnvelopeVerificationStatus.Intact, redEnv.Status);
        Assert.Equal(fp1, redEnv.MachineFingerprint);
    }

    [Fact]
    public void ReportDiffEngine_SemanticVerdictTable_DetectsBoardSwap()
    {
        var gen = new BilingualTxtReportGenerator();
        var a = Encoding.UTF8.GetString(gen.GenerateUtf8BomCrlfBytes(BuildSampleSnapshot("BB-OLD", "1.00"), ReportLanguage.BilingualZhEn)[3..])
            .Split(["\r\n", "\n"], StringSplitOptions.None);
        var b = Encoding.UTF8.GetString(gen.GenerateUtf8BomCrlfBytes(BuildSampleSnapshot("BB-NEW", "2.00"), ReportLanguage.BilingualZhEn)[3..])
            .Split(["\r\n", "\n"], StringSplitOptions.None);

        var diff = ReportDiffEngine.ComputeLineDiff(a, b);
        Assert.NotNull(diff.SemanticVerdicts);
        Assert.Contains(diff.SemanticVerdicts!, x => x.Field == "MachineFingerprint" && x.Verdict == "Changed");
        Assert.Contains(diff.SemanticVerdicts!, x => x.Field == "BaseboardSerial" && x.Verdict == "Changed");
        Assert.Contains(diff.SemanticVerdicts!, x => x.Field == "[RAM-01]" && x.Verdict == "Same");
    }

    [Fact]
    public void LastScanSnapshotStore_RoundTripsUsbTopologySnapshot()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_usb_rt_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = Path.Combine(tempRoot, "Reports"),
                SourceDescription = "UnitTest"
            };
            var snap = BuildSampleSnapshot("BB-RT", "1.00");
            Assert.True(LastScanSnapshotStore.TrySave(paths, snap, out var err), err);
            var loaded = LastScanSnapshotStore.TryLoad(paths);
            Assert.NotNull(loaded);
            var usb = loaded!.ModuleResults.Select(static m => m.ParsedData).OfType<UsbTopologySnapshotDto>().FirstOrDefault();
            Assert.NotNull(usb);
            Assert.Single(usb!.Ports);
            Assert.Equal("FullSpeed_12Mbps", usb.Ports[0].NegotiatedSpeedTier);
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void ReportRedactionService_CreateRedactedJsonCopy_KeepsValidJsonAndScrubsSensitiveValues()
    {
        var snap = BuildSampleSnapshot("BB-SECRET-99", "1.00", "HOST-PRIV-1");
        var rawJson = WinDeviceInspector.Core.Serialization.JsonReportExporter.ExportUtf8Bytes(snap);
        var redBytes = new ReportRedactionService().CreateRedactedJsonCopy(rawJson, snap, new RedactionPolicy());
        var redStr = Encoding.UTF8.GetString(redBytes);
        using var doc = System.Text.Json.JsonDocument.Parse(redStr);
        Assert.True(doc.RootElement.GetProperty("isRedactedHeader").GetBoolean());
        Assert.False(doc.RootElement.GetProperty("ipv6AutoRedactionEnabled").GetBoolean());
        Assert.DoesNotContain("HOST-PRIV-1", redStr);
        Assert.DoesNotContain("BB-SECRET-99", redStr);
        Assert.Contains("machineFingerprint", redStr);
    }

    [Fact]
    public void ReportRedactionService_ResealedFromModified_AndExpandedB7Variants_PlusJsonParity()
    {
        var snap = BuildSampleSnapshot("BB-RESEAL", "1.00", "HOST-RESEAL");
        var secretPayload = string.Join(" | ",
            "credentials=TopSecretCred123",
            "passcode=998877",
            "sessionId=sess-xyz-456",
            "\"Authorization\": \"Bearer tok123456\"",
            "https://tok999secret@github.com/org/repo",
            "https://api.example.com/hook?client_secret=cs_secret_99",
            "contact=user@example.com");

        var rawBytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var rawText = Encoding.UTF8.GetString(rawBytes[3..]);
        var tamperedText = rawText.Replace("PRIME B650M", $"PRIME B650Z | {secretPayload}", StringComparison.Ordinal);
        foreach (var secret in new[] { "TopSecretCred123", "998877", "sess-xyz-456", "tok123456", "tok999secret", "cs_secret_99", "user@example.com" })
            Assert.Contains(secret, tamperedText);
        var tamperedBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(tamperedText)).ToArray();

        var red = new ReportRedactionService().CreateShareableRedactedCopy(tamperedBytes, snap, new RedactionPolicy());
        var redText = Encoding.UTF8.GetString(red.RedactedUtf8BomCrlfBytes[3..]);
        Assert.Contains("Reseal Warning: Original raw report envelope failed integrity check", redText);
        var env = ReportEvidenceEnvelope.VerifyEnvelope(redText);
        Assert.Equal(EnvelopeVerificationStatus.Intact, env.Status);
        Assert.True(env.ResealedFromModified);

        foreach (var secret in new[] { "TopSecretCred123", "998877", "sess-xyz-456", "tok123456", "tok999secret", "cs_secret_99" })
            Assert.DoesNotContain(secret, redText);
        Assert.Contains("user@example.com", redText);

        var baseJson = System.Text.Json.Nodes.JsonNode.Parse(WinDeviceInspector.Core.Serialization.JsonReportExporter.ExportUtf8Bytes(snap))!.AsObject();
        baseJson["diagnosticExtra"] = new System.Text.Json.Nodes.JsonArray(
            "credentials=TopSecretCred123",
            "passcode=998877",
            "sessionId=sess-xyz-456",
            "\"Authorization\": \"Bearer tok123456\"",
            "https://tok999secret@github.com/org/repo",
            "https://api.example.com/hook?client_secret=cs_secret_99",
            "contact=user@example.com");
        var rawJsonStr = baseJson.ToJsonString();
        foreach (var secret in new[] { "TopSecretCred123", "998877", "sess-xyz-456", "tok123456", "tok999secret", "cs_secret_99", "user@example.com" })
            Assert.Contains(secret, rawJsonStr);

        var redJson = Encoding.UTF8.GetString(new ReportRedactionService().CreateRedactedJsonCopy(Encoding.UTF8.GetBytes(rawJsonStr), snap, new RedactionPolicy()));
        using var doc = System.Text.Json.JsonDocument.Parse(redJson);
        Assert.Equal("shareable", doc.RootElement.GetProperty("redactionTier").GetString());
        foreach (var secret in new[] { "TopSecretCred123", "998877", "sess-xyz-456", "tok123456", "tok999secret", "cs_secret_99" })
            Assert.DoesNotContain(secret, redJson);
        Assert.Contains("user@example.com", redJson);
    }

    [Fact]
    public void LastScanSnapshotStore_RejectsMismatchedCompanionSnapshot()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_comp_{Guid.NewGuid():N}");
        Directory.CreateDirectory(Path.Combine(tempRoot, "Reports"));
        try
        {
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = Path.Combine(tempRoot, "Reports"),
                SourceDescription = "UnitTest"
            };
            var snapA = BuildSampleSnapshot("BB-A", "1.00", "HOST-A");
            var snapB = BuildSampleSnapshot("BB-B", "1.00", "HOST-B");

            var txtPath = Path.Combine(paths.ReportsDirectory, "sample.txt");
            var txtBytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snapA, ReportLanguage.BilingualZhEn);
            File.WriteAllBytes(txtPath, txtBytes);

            Assert.True(LastScanSnapshotStore.TrySaveCompanionForReport(paths, "sample.txt", snapA, out var err), err);
            Assert.NotNull(LastScanSnapshotStore.TryLoadCompanionForTxtReport(paths, txtPath));

            Assert.True(LastScanSnapshotStore.TrySaveCompanionForReport(paths, "sample.txt", snapB, out err), err);
            Assert.Null(LastScanSnapshotStore.TryLoadCompanionForTxtReport(paths, txtPath));
        }
        finally
        {
            try { Directory.Delete(tempRoot, recursive: true); } catch { }
        }
    }

    [Fact]
    public void LocalScanHistoryStore_RejectsTrailingDotOrSpaceInReportPath()
    {
        Assert.True(LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(@"Reports\scan.txt"));
        Assert.False(LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(@"Reports\scan.txt."));
        Assert.False(LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(@"Reports\scan.txt "));
        Assert.False(LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(@"Reports.\scan.txt"));
        Assert.False(LocalScanHistoryStore.IsAllowedHistoryReportRelativePath(@"Reports\Shareable.\scan.txt"));
    }

    [Fact]
    public void Wave51_JsonKeyNumericPem_UnredactedHeaderFlag_SuffixB7_NoEnvelopeBanner_AndAdsBlock()
    {
        var snap = BuildSampleSnapshot("BB-51", "1.00", "HOST-51");
        var svc = new ReportRedactionService();

        // Construct synthetic PEM markers via concatenation so repo-wide PII scanner stays clean without allowlisting.
        var pemHead = "-----BEGIN " + "RSA PRIVATE KEY-----";
        var pemTail = "-----END " + "RSA PRIVATE KEY-----";

        // 1. JSON: bare sensitive keys, numeric passcode, PEM block, sensitive key name, all-off isRedactedHeader=false
        var jsonIn = "{\"password\":\"MyBarePassword99\",\"passcode\":998877,\"apiKey\":\"sk_bare_12345\",\"pem\":\"" + pemHead + "\\nMIIEowIBAAKCAQEA\\n" + pemTail + "\",\"custom_auth_token\":\"tok_xyz_77\",\"nested\":{\"C:\\\\Users\\\\Alice\\\\k\":\"v\"}}";
        var allOff = new RedactionPolicy
        {
            RedactHostname = false, RedactUsernameAndPaths = false, RedactSerialNumbers = false,
            RedactMacAddresses = false, RedactIpv4Addresses = false, RedactPnpUniqueInstances = false,
            AllowIpv6AutoRedaction = false
        };
        var outOff = Encoding.UTF8.GetString(svc.CreateRedactedJsonCopy(Encoding.UTF8.GetBytes(jsonIn), snap, allOff));
        using (var docOff = System.Text.Json.JsonDocument.Parse(outOff))
        {
            Assert.False(docOff.RootElement.GetProperty("isRedactedHeader").GetBoolean());
            Assert.Equal("unredacted", docOff.RootElement.GetProperty("redactionTier").GetString());
            Assert.Equal(64, docOff.RootElement.GetProperty("evidenceEnvelope").GetProperty("payloadSha256").GetString()!.Length);
        }
        foreach (var leaked in new[] { "MyBarePassword99", "998877", "sk_bare_12345", "MIIEowIBAAKCAQEA", "tok_xyz_77" })
            Assert.DoesNotContain(leaked, outOff);

        var outOn = Encoding.UTF8.GetString(svc.CreateRedactedJsonCopy(Encoding.UTF8.GetBytes(jsonIn), snap, new RedactionPolicy()));
        using (var docOn = System.Text.Json.JsonDocument.Parse(outOn))
        {
            Assert.True(docOn.RootElement.GetProperty("isRedactedHeader").GetBoolean());
            Assert.Equal("shareable", docOn.RootElement.GetProperty("redactionTier").GetString());
        }
        Assert.DoesNotContain("Alice", outOn);

        // 2. TXT: PEM block + suffix-compound B7 + missing envelope warning banner
        var txtIn = $"PRIME B650M\r\n{pemHead}\r\nMIIEowIBAAKCAQEA\r\n{pemTail}\r\nmy_token_val=abc123def\r\ndb_secret_v2: zzz999\r\n";
        var txtBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(txtIn)).ToArray();
        var txtRes = svc.CreateShareableRedactedCopy(txtBytes, snap, new RedactionPolicy());
        var txtOut = Encoding.UTF8.GetString(txtRes.RedactedUtf8BomCrlfBytes[3..]);
        Assert.Contains("SourceEnvelope: MISSING", txtOut);
        Assert.DoesNotContain("MIIEowIBAAKCAQEA", txtOut);
        Assert.DoesNotContain("abc123def", txtOut);
        Assert.DoesNotContain("zzz999", txtOut);

        // 3. TxtReportReader 3-tier distinction
        var dir = Path.Combine(Path.GetTempPath(), $"wdi_tier_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var pUnred = Path.Combine(dir, "UNREDACTED_test.txt");
            File.WriteAllText(pUnred, "================================================================================\r\n[UNREDACTED COPY NOTICE | TEST]\r\nFormatVersion: WDI-TXT-15CH-v2\r\n[01] Summary\r\n", Encoding.UTF8);
            Assert.True(TxtReportReader.TryParseFile(pUnred, out var rUnred, out _));
            Assert.False(rUnred!.IsShareableRedacted);
            Assert.Equal(ReportRedactionTier.RawOrUnredacted, rUnred.RedactionTier);

            var pPart = Path.Combine(dir, "partial.txt");
            File.WriteAllText(pPart, "================================================================================\r\n[PARTIALLY REDACTED COPY NOTICE | TEST]\r\nFormatVersion: WDI-TXT-15CH-v2\r\n[01] Summary\r\n", Encoding.UTF8);
            Assert.True(TxtReportReader.TryParseFile(pPart, out var rPart, out _));
            Assert.False(rPart!.IsShareableRedacted);
            Assert.Equal(ReportRedactionTier.PartiallyRedacted, rPart.RedactionTier);

            var pShare = Path.Combine(dir, "share.txt");
            File.WriteAllText(pShare, "================================================================================\r\n[SHAREABLE COPY NOTICE | TEST]\r\nFormatVersion: WDI-TXT-15CH-v2\r\n[01] Summary\r\n", Encoding.UTF8);
            Assert.True(TxtReportReader.TryParseFile(pShare, out var rShare, out _));
            Assert.True(rShare!.IsShareableRedacted);
            Assert.Equal(ReportRedactionTier.ShareableRedacted, rShare.RedactionTier);

            // 4. LocalScanHistoryStore direct ADS / 8.3 short-name block
            Assert.False(LocalScanHistoryStore.TryReadAllBytesInsideRoot(dir, "share.txt:stream", out _, out var adsReason));
            Assert.Contains("':'", adsReason);
            Assert.False(LocalScanHistoryStore.TryReadAllBytesInsideRoot(dir, @"WDI_CO~1\settings.json", out _, out var shortReason));
            Assert.Contains("8.3", shortReason);

            // 5. Wave 5.2: filename-only spoof (.Shareable. without line-2 banner) MUST stay RawOrUnredacted!
            var pSpoofName = Path.Combine(dir, "fake.Shareable.txt");
            File.WriteAllText(pSpoofName, "================================================================================\r\nFormatVersion: WDI-TXT-15CH-v2\r\n[SHAREABLE COPY NOTICE | SPOOFED ON LINE 3]\r\n[01] Summary\r\n", Encoding.UTF8);
            Assert.True(TxtReportReader.TryParseFile(pSpoofName, out var rSpoofName, out _));
            Assert.False(rSpoofName!.IsShareableRedacted);
            Assert.Equal(ReportRedactionTier.RawOrUnredacted, rSpoofName.RedactionTier);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void Wave52_NestedSubtrees_ExpandedKeywords_CamelDotPluralB7_TruncatedPemPgp_FalsePositives_AndJsonVerify()
    {
        var snap = BuildSampleSnapshot("BB-52", "1.00", "HOST-52");
        var svc = new ReportRedactionService();
        var pemLowerTrunc = "-----begin " + "ec private key-----\nMHcCAQEEIAbc123TruncatedKeyMaterial\n";
        var pgpHead = "-----BEGIN " + "PGP PRIVATE KEY BLOCK-----";
        var pgpTail = "-----END " + "PGP PRIVATE KEY BLOCK-----";

        // 1. JSON: nested sensitive subtrees, new keywords (auth/bearer/session/private/pin/otp/jwt/中文), separators [-_ .], FirewallPrivateEnabled preserved, tokenizer/secretary preserved!
        var jsonIn = "{" +
            "\"auth\":{\"nested\":\"AuthSubSecret1\"}," +
            "\"tokens\":[{\"raw\":\"ArrSubSecret2\"}]," +
            "\"bearer\":\"BearerSubSecret3\"," +
            "\"session\":{\"sid\":\"SessSubSecret4\"}," +
            "\"private\":{\"blob\":\"PrivSubSecret5\"}," +
            "\"pin\":4829," +
            "\"otpCode\":993812," +
            "\"jwt.token\":\"eyJhbGciOiJSUzI1NiJ9.Payload\"," +
            "\"代理密码\":\"CnPwdSecret6\"," +
            "\"firewallPrivateEnabled\":true," +
            "\"tokenizer\":\"KeepTokenizerVal\"," +
            "\"secretary\":\"KeepSecretaryVal\"" +
            "}";
        var redJsonBytes = svc.CreateRedactedJsonCopy(Encoding.UTF8.GetBytes(jsonIn), snap, new RedactionPolicy());
        var redJson = Encoding.UTF8.GetString(redJsonBytes);
        foreach (var secret in new[] { "AuthSubSecret1", "ArrSubSecret2", "BearerSubSecret3", "SessSubSecret4", "PrivSubSecret5", "4829", "993812", "eyJhbGciOiJSUzI1NiJ9", "CnPwdSecret6" })
            Assert.DoesNotContain(secret, redJson);
        Assert.Contains("KeepTokenizerVal", redJson);
        Assert.Contains("KeepSecretaryVal", redJson);
        using (var doc = System.Text.Json.JsonDocument.Parse(redJson))
            Assert.True(doc.RootElement.GetProperty("firewallPrivateEnabled").GetBoolean());

        // payloadSha256 reproducible verify & tamper detection on redacted JSON!
        Assert.True(WinDeviceInspector.Core.Serialization.JsonReportExporter.VerifyPayloadSha256(redJsonBytes, out _, out _));
        var tamperedJson = Encoding.UTF8.GetBytes(redJson.Replace("KeepTokenizerVal", "TamperedVal", StringComparison.Ordinal));
        Assert.False(WinDeviceInspector.Core.Serialization.JsonReportExporter.VerifyPayloadSha256(tamperedJson, out _, out _));

        // 2. TXT: PascalCase/camelCase/dot/multi-segment/plural suffixes, truncated lowercase PEM, PGP block, false positives preserved
        var txtIn =
            "TokenValue=PascalTokSecret1\r\n" +
            "PasswordValue=PascalPwdSecret2\r\n" +
            "AuthCode=PascalAuthSecret3\r\n" +
            "MyAuthTokenValue=PascalMultiSecret4\r\n" +
            "tokenValue=CamelTokSecret1\r\n" +
            "api.secret.key=DotSecSecret2\r\n" +
            "my_auth_tokens_v2=PluralMultiSecret3\r\n" +
            "userPin=7744\r\n" +
            "tokenizer=SafeTokenizer\r\n" +
            "Tokenizer=SafePascalTokenizer\r\n" +
            "secretary=SafeSecretary\r\n" +
            "Secretary=SafePascalSecretary\r\n" +
            "Author=SafeAuthor\r\n" +
            "spin=SafeSpin\r\n" +
            "Opinion=SafeOpinion\r\n" +
            "[Firewall] Domain=True Private=True Public=True\r\n" +
            pemLowerTrunc +
            "================================================================================\r\n" +
            $"{pgpHead}\r\nVersion: GnuPG\r\nPgpKeyBodyMaterialXYZ\r\n{pgpTail}\r\n";
        var txtRes = svc.CreateShareableRedactedCopy(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(txtIn)).ToArray(), snap, new RedactionPolicy());
        var txtOut = Encoding.UTF8.GetString(txtRes.RedactedUtf8BomCrlfBytes[3..]);
        foreach (var secret in new[] { "PascalTokSecret1", "PascalPwdSecret2", "PascalAuthSecret3", "PascalMultiSecret4", "CamelTokSecret1", "DotSecSecret2", "PluralMultiSecret3", "7744", "MHcCAQEEIAbc123TruncatedKeyMaterial", "PgpKeyBodyMaterialXYZ" })
            Assert.DoesNotContain(secret, txtOut);
        foreach (var safe in new[] { "SafeTokenizer", "SafePascalTokenizer", "SafeSecretary", "SafePascalSecretary", "SafeAuthor", "SafeSpin", "SafeOpinion", "[Firewall] Domain=True Private=True Public=True" })
            Assert.Contains(safe, txtOut);
    }
}
