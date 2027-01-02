using System.Collections.Immutable;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Batch1P1SecurityAndReportTests
{
    private static string Sha256Hex(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static bool TryCreateJunction(string junctionPath, string targetDir)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{junctionPath}\" \"{targetDir}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (p is null) return false;
            p.WaitForExit(5000);
            return p.ExitCode == 0 && Directory.Exists(junctionPath);
        }
        catch
        {
            return false;
        }
    }

    private static DiagnosticScanSnapshot BuildRichSyntheticSnapshot() => new()
    {
        ScanId = Guid.Parse("12345678-1234-4321-abcd-123456789abc"),
        ScanMode = ScanMode.Full,
        ComputerName = "SYNTH-HOST-42",
        SoftwareVersion = "v1.3.2-test",
        StartedAtLocal = new DateTimeOffset(2027, 1, 2, 10, 0, 0, TimeSpan.FromHours(8)),
        EndedAtLocal = new DateTimeOffset(2027, 1, 2, 10, 0, 2, TimeSpan.FromHours(8)),
        TimeZoneId = "UTC",
        UtcOffset = TimeSpan.FromHours(8),
        StartedAtUtc = new DateTimeOffset(2027, 1, 2, 2, 0, 0, TimeSpan.Zero),
        EndedAtUtc = new DateTimeOffset(2027, 1, 2, 2, 0, 2, TimeSpan.Zero),
        Privilege = ExecutionPrivilegeLevel.StandardUser,
        PortableRoot = @"C:\Users\SyntheticUser\Portable", // pii-allow: synthetic test fixture
        ModuleResults = ImmutableArray.Create(
            new ModuleExecutionResult
            {
                ModuleId = "basic_system_hardware", ChapterNumber = 1,
                DisplayNameZh = "计算机基本信息", DisplayNameEn = "Basic System",
                Status = CollectionItemStatus.Success, DataSource = "Synthetic",
                StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(1500),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = new BasicSystemSnapshotDto { ComputerName = "SYNTH-HOST-42", CpuName = "Test CPU" }
            },
            new ModuleExecutionResult
            {
                ModuleId = "pnp_devices_drivers", ChapterNumber = 6,
                DisplayNameZh = "PnP 设备", DisplayNameEn = "PnP Devices",
                Status = CollectionItemStatus.Success, DataSource = "Synthetic",
                StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(1200),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = new PnpDevicesSnapshotDto
                {
                    TotalCount = 1,
                    Devices = ImmutableArray.Create(new PnpDeviceRecord
                    {
                        Name = "Test Device",
                        Category = "Audio",
                        DeviceInstanceId = @"INTELAUDIO\FUNC_01&VEN_8086\5&ABCDEF&0&0001",
                        ParentDeviceInstanceId = @"CUSTOMBUS\DEV_99\SERIAL_XYZ123"
                    })
                }
            },
            new ModuleExecutionResult
            {
                ModuleId = "network_diag", ChapterNumber = 10,
                DisplayNameZh = "网络", DisplayNameEn = "Network",
                Status = CollectionItemStatus.Success, DataSource = "Synthetic",
                StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(900),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = new NetworkSnapshotDto
                {
                    Adapters = ImmutableArray.Create(new NetworkAdapterInfo
                    {
                        Name = "Eth0",
                        InterfaceIndex = 1,
                        MacAddress = "02:11:22:33:44:55", // pii-allow: synthetic test fixture
                        WlanSsid = "MySecretCorpWiFi",
                        Ipv4Addresses = ImmutableArray.Create("203.0.113.42", "198.51.100.7"),
                        Ipv6Addresses = ImmutableArray.Create("2001:db8:abcd::42")
                    }),
                    Proxy = new ProxyConfigInfo
                    {
                        SystemProxyStatus = CollectionItemStatus.Success,
                        SystemProxyEnabled = true,
                        SystemProxyServer = "http://user1:proxy_pass_99@203.0.113.99:8080" // pii-allow: synthetic test fixture
                    }
                }
            },
            new ModuleExecutionResult
            {
                ModuleId = "windows_settings", ChapterNumber = 11,
                DisplayNameZh = "Windows 系统设置", DisplayNameEn = "Windows System Configuration",
                Status = CollectionItemStatus.Success, DataSource = "Synthetic",
                StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow.AddMilliseconds(500),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = new WindowsSystemSnapshotDto
                {
                    StartupItems = ImmutableArray.Create(new StartupEntryItem
                    {
                        Scope = "HKCU-Run",
                        Name = "MyAgent",
                        Command = "agent.exe --password \"cmd_secret_123\" https://example.invalid/hook?access_token=qt_999&mode=1 Password=kv_pass_77 Token=tok_88 ApiKey=ak_66",
                        Location = "HKCU\\Run",
                        DataSource = "Synthetic"
                    }),
                    EnvFlags = ImmutableArray.Create(new EnvVariableFlagItem
                    {
                        Name = "HTTP_PROXY",
                        Status = "Set",
                        ValuePreview = "ProxyPassword=env_proxy_pw Authorization: Basic dXNlcjpwYXNz Cookie: sid=cookie_val_44" // pii-allow: synthetic test fixture
                    }),
                    HijackAuditItems = ImmutableArray.Create(new HijackAuditItem(
                        "SID", "OwnerSid", "S-1-5-21-111111111-222222222-333333333-1001", "Synthetic")),
                    PagefileSummary = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}" // Well-known GPT EFI GUID must remain intact
                }
            })
    };

    [Fact]
    public void B5_UserSettingsStore_BlocksConfigJunction_AndEnforces64KbLimit()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_b5_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "OutsideCfg");
        var cfgJunction = Path.Combine(root, ".wdi_config");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        var sentinel = Path.Combine(outside, "settings.json");
        const string sentinelBody = "{\"ThemeMode\":\"SoftDark\",\"RedactHostname\":false}";
        File.WriteAllText(sentinel, sentinelBody, Encoding.UTF8);
        var beforeSha = Sha256Hex(sentinel);

        Assert.True(TryCreateJunction(cfgJunction, outside), "Failed to create .wdi_config NTFS junction.");

        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new UserSettingsStore();

            // Load must refuse junction and return safe defaults (RedactHostname = true)
            var loaded = store.Load(paths);
            Assert.True(loaded.RedactHostname);
            Assert.Equal("Light", loaded.ThemeMode);

            // Save must refuse junction and leave external sentinel untouched
            var saveRes = store.Save(paths, new UserAppSettings { ThemeMode = "SoftDark", RedactHostname = false });
            Assert.False(saveRes.Succeeded);
            Assert.Equal(beforeSha, Sha256Hex(sentinel));
        }
        finally
        {
            try { if (Directory.Exists(cfgJunction)) Directory.Delete(cfgJunction, recursive: false); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }

        // Verify 64 KB limit on normal directory
        var root2 = Path.Combine(Path.GetTempPath(), "wdi_b5_size_" + Guid.NewGuid().ToString("N"));
        var cfg2 = Path.Combine(root2, ".wdi_config");
        Directory.CreateDirectory(cfg2);
        try
        {
            var oversized = "{\"ThemeMode\":\"SoftDark\",\"RedactHostname\":false,\"CustomReportsDirectory\":\"" +
                            new string('a', UserSettingsStore.MaxSettingsFileBytes + 1024) + "\"}";
            File.WriteAllText(Path.Combine(cfg2, "settings.json"), oversized, Encoding.UTF8);
            var paths2 = new PortablePathInfo { PortableRoot = root2, ReportsDirectory = Path.Combine(root2, "Reports"), SourceDescription = "Test" };
            var loaded2 = new UserSettingsStore().Load(paths2);
            Assert.True(loaded2.RedactHostname); // Rejected oversized payload, fell back to default
        }
        finally
        {
            try { if (Directory.Exists(root2)) Directory.Delete(root2, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task B6_DeleteHistoryEntry_AllowsOnlyIndexedTxtUnderReports()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_b6_" + Guid.NewGuid().ToString("N"));
        var reports = Path.Combine(root, "Reports");
        var cfg = Path.Combine(root, ".wdi_config");
        var hist = Path.Combine(root, ".wdi_history");
        Directory.CreateDirectory(reports);
        Directory.CreateDirectory(cfg);
        Directory.CreateDirectory(hist);
        try
        {
            var settingsFile = Path.Combine(cfg, "settings.json");
            var fakeExe = Path.Combine(root, "WinDeviceInspector.exe");
            var unindexedTxt = Path.Combine(reports, "unindexed.txt");
            var validTxt = Path.Combine(reports, "valid_report.txt");

            await File.WriteAllTextAsync(settingsFile, "{\"ThemeMode\":\"Light\"}");
            await File.WriteAllTextAsync(fakeExe, "MZ_FAKE");
            await File.WriteAllTextAsync(unindexedTxt, "ScanId: UNINDEXED\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n");
            await File.WriteAllTextAsync(validTxt, "ScanId: VALID\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n");

            // Seed index.json with ONLY valid_report.txt plus a tampered entry pointing to WinDeviceInspector.exe
            var indexJson = """
            [
              {
                "ScanId": "VALID",
                "RelativeReportPath": "Reports\\valid_report.txt",
                "FileName": "valid_report.txt",
                "CreatedAtUtc": "2027-01-02T01:00:00Z",
                "ScanModeText": "Full",
                "PrivilegeText": "StandardUser",
                "Sha256Hex": "0000",
                "ByteLength": 50,
                "IsShareableCopy": false
              },
              {
                "ScanId": "EVIL",
                "RelativeReportPath": "WinDeviceInspector.exe",
                "FileName": "WinDeviceInspector.exe",
                "CreatedAtUtc": "2027-01-02T02:00:00Z",
                "ScanModeText": "Full",
                "PrivilegeText": "StandardUser",
                "Sha256Hex": "0000",
                "ByteLength": 7,
                "IsShareableCopy": false
              }
            ]
            """;
            await File.WriteAllTextAsync(Path.Combine(hist, "index.json"), indexJson);

            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reports, SourceDescription = "Test" };
            var store = new LocalScanHistoryStore();

            // Load must ignore tampered non-Reports/.txt entry
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.Single(loaded.Entries);
            Assert.Equal("valid_report.txt", loaded.Entries[0].FileName);

            // Reject deleting settings, index, exe, and unindexed TXT inside Reports
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @".wdi_config\settings.json", true, CancellationToken.None));
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @".wdi_history\index.json", true, CancellationToken.None));
            Assert.False(await store.DeleteHistoryEntryAsync(paths, "WinDeviceInspector.exe", true, CancellationToken.None));
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @"Reports\unindexed.txt", true, CancellationToken.None));

            Assert.True(File.Exists(settingsFile));
            Assert.True(File.Exists(Path.Combine(hist, "index.json")));
            Assert.True(File.Exists(fakeExe));
            Assert.True(File.Exists(unindexedTxt));

            // Allow deleting exact indexed entry under Reports\*.txt
            Assert.True(await store.DeleteHistoryEntryAsync(paths, @"Reports\valid_report.txt", true, CancellationToken.None));
            Assert.False(File.Exists(validTxt));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void B7_CredentialsAndSsid_AlwaysRedacted_EvenWhenAllSixPrivacyTogglesAreOff()
    {
        var snap = BuildRichSyntheticSnapshot();
        var gen = new BilingualTxtReportGenerator();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var allOff = new RedactionPolicy
        {
            RedactHostname = false,
            RedactUsernameAndPaths = false,
            RedactSerialNumbers = false,
            RedactMacAddresses = false,
            RedactIpv4Addresses = false,
            RedactPnpUniqueInstances = false
        };

        var res = new ReportRedactionService().CreateShareableRedactedCopy(raw, snap, allOff);
        var text = Encoding.UTF8.GetString(res.RedactedUtf8BomCrlfBytes, 3, res.RedactedUtf8BomCrlfBytes.Length - 3);

        Assert.Contains("[UNREDACTED COPY NOTICE | 未脱敏副本声明]", text);
        Assert.DoesNotContain("proxy_pass_99", text);
        Assert.DoesNotContain("MySecretCorpWiFi", text);
        Assert.DoesNotContain("cmd_secret_123", text);
        Assert.DoesNotContain("qt_999", text);
        Assert.DoesNotContain("kv_pass_77", text);
        Assert.DoesNotContain("tok_88", text);
        Assert.DoesNotContain("ak_66", text);
        Assert.DoesNotContain("env_proxy_pw", text);
        Assert.DoesNotContain("dXNlcjpwYXNz", text);
        Assert.DoesNotContain("cookie_val_44", text);
        // Privacy toggles were OFF, so hostname and public IPv4 remain visible in unredacted copy
        Assert.Contains("SYNTH-HOST-42", text);
        Assert.Contains("203.0.113.42", text);
    }

    [Fact]
    public void B8_RawReport_HasDoNotShareBanner_PreservesRealIps_AndFilenameExcludesHost()
    {
        var snap = BuildRichSyntheticSnapshot();
        var gen = new BilingualTxtReportGenerator();

        foreach (var lang in new[] { ReportLanguage.BilingualZhEn, ReportLanguage.ZhCn, ReportLanguage.EnUs })
        {
            var fname = gen.BuildFileName(snap, lang);
            Assert.DoesNotContain(snap.ComputerName, fname, StringComparison.OrdinalIgnoreCase);
        }

        var rawText = Encoding.UTF8.GetString(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn)[3..]);
        Assert.Contains("请勿直接对外分享", rawText);
        Assert.Contains("Do NOT share directly", rawText);
        // Raw report MUST preserve real public IPv4 and IPv6
        Assert.Contains("203.0.113.42", rawText);
        Assert.Contains("198.51.100.7", rawText);
        Assert.Contains("2001:db8:abcd::42", rawText);
    }

    [Fact]
    public void B9_FullRedaction_ScrubsGuidSidAndFallbackPnp_AndDeclaresExactResiduals()
    {
        var snap = BuildRichSyntheticSnapshot();
        var gen = new BilingualTxtReportGenerator();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);

        var res = new ReportRedactionService().CreateShareableRedactedCopy(raw, snap, new RedactionPolicy());
        var text = Encoding.UTF8.GetString(res.RedactedUtf8BomCrlfBytes, 3, res.RedactedUtf8BomCrlfBytes.Length - 3);

        Assert.Contains("IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7).", text);
        Assert.DoesNotContain("12345678-1234-4321-abcd-123456789abc", text);
        Assert.DoesNotContain("S-1-5-21-111111111-222222222-333333333-1001", text);
        Assert.DoesNotContain("5&ABCDEF&0&0001", text);
        Assert.DoesNotContain("SERIAL_XYZ123", text);
        // Standard GPT EFI partition type GUID stays intact
        Assert.Contains("c12a7328-f81f-11d2-ba4b-00a0c93ec93b", text);
        // Banner reports zero residual GUID/SID/PnPInstance and non-zero IPv6
        Assert.Contains("GUID=0 | SID=0 | PnPInstance=0", text);
        Assert.Matches(@"Residual Scan Summary \(known patterns only\): IPv6=[1-9]\d* \| GUID=0 \| SID=0 \| PnPInstance=0", text);
    }

    [Fact]
    public void B10_Chapter15_ReportsHonestPartialStatus_PlaceholderGaps_DerivedChapters_AndDurationSemantics()
    {
        var snap = BuildRichSyntheticSnapshot();
        var gen = new BilingualTxtReportGenerator();
        var text = Encoding.UTF8.GetString(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn)[3..]);

        Assert.Contains("WallClockDurationMs=2000 | ModuleDurationSumMs=4100", text);
        Assert.Contains("[Ch02] basic_system_hardware#cpu", text);
        Assert.Contains("[Ch04] basic_system_hardware#mb_bios", text);
        Assert.Contains("[Ch05] basic_system_hardware#memory", text);
        Assert.Matches(@"\[Ch06\] pnp_devices_drivers.*Status=部分成功 \| Partial.*MissingPlaceholders=[1-9]\d*", text);
        Assert.Matches(@"\[Ch10\] network_diag.*Status=部分成功 \| Partial.*MissingPlaceholders=[1-9]\d*", text);
        Assert.Contains("Ch06:MissingPlaceholders=", text);
        Assert.Contains("Ch10:MissingPlaceholders=", text);
    }

    [Fact]
    public void A2_DefaultEnumAndDtoStatuses_AreNeverSuccess()
    {
        Assert.NotEqual(CollectionItemStatus.Success, default(CollectionItemStatus));
        Assert.Equal(CollectionItemStatus.NotRun, default(CollectionItemStatus));

        var instances = new object[]
        {
            new KeyServiceStatusInfo { ServiceName = "svc" },
            new DiagnosticPolicyItem { Name = "pol" },
            new PendingRebootStatus { DataSource = "src" },
            new TargetedEventsSnapshotDto(),
            new NetworkSnapshotDto(),
            new WindowsSecuritySnapshotDto(),
            new WindowsSystemSnapshotDto(),
            new PowerSettingItem { SettingNameZh = "z", SettingNameEn = "e" },
            new FirewallProfileInfo { ProfileName = "Domain" },
            new SmartHealthInfo(),
            new BitLockerVolumeStatus(),
            new ProxyConfigInfo(),
            new ActiveConnectionInfo { Protocol = "TCP" }
        };

        foreach (var inst in instances)
        {
            foreach (var prop in inst.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (prop.PropertyType == typeof(CollectionItemStatus))
                {
                    var val = (CollectionItemStatus)prop.GetValue(inst)!;
                    Assert.True(val != CollectionItemStatus.Success, $"{inst.GetType().Name}.{prop.Name} defaulted to Success!");
                }
            }
        }
    }

    [Fact]
    public async Task T0_B3_CustomReportsDir_HistoryLifecycle_WorksEndToEnd()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_t0_b3_" + Guid.NewGuid().ToString("N"));
        var customDir = Path.Combine(root, "CustomReports");
        Directory.CreateDirectory(customDir);
        try
        {
            var rpt = Path.Combine(customDir, "custom_scan.txt");
            await File.WriteAllTextAsync(rpt, "ScanId: C1\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n");

            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = customDir, SourceDescription = "Test" };
            var store = new LocalScanHistoryStore();

            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.False(loaded.SecurityRejected, loaded.Note ?? "unexpected rejection");
            Assert.Single(loaded.Entries);
            Assert.Equal(@"CustomReports\custom_scan.txt", loaded.Entries[0].RelativeReportPath);

            Assert.True(await store.DeleteHistoryEntryAsync(paths, @"CustomReports\custom_scan.txt", deleteTxtFile: true, CancellationToken.None));
            Assert.False(File.Exists(rpt));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void T0_B7_AllEightRedactionBypasses_AreScrubbed_WithoutBreakingPlainEmail()
    {
        var snap = BuildRichSyntheticSnapshot();
        var rawBody = string.Join("\r\n",
            "\"password\": \"jpw_alpha,beta;gamma\"", // pii-allow: synthetic test fixture
            "密码：fw_zh_pw_01",
            "Password：fw_en_pw_02",
            "Password=comma_a,semi_b;tail_c | next=ok", // pii-allow: synthetic test fixture
            "Cookie: s1=alpha; s2=beta; s3=gamma", // pii-allow: synthetic test fixture
            "api-key=hk_12345 access-token=ht_67890 x-api-key: hx_24680", // pii-allow: synthetic test fixture
            "connect bob:bare_pw_99@203.0.113.50:8080 ok", // pii-allow: synthetic test fixture
            "https://example.invalid/cb#access_token=frag_tok_888&state=1",
            "Authorization: Bearer=eq_bearer_777",
            "Email=contact@example.invalid");
        var rawBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(rawBody)).ToArray();

        var allOff = new RedactionPolicy
        {
            RedactHostname = false, RedactUsernameAndPaths = false, RedactSerialNumbers = false,
            RedactMacAddresses = false, RedactIpv4Addresses = false, RedactPnpUniqueInstances = false
        };
        var text = Encoding.UTF8.GetString(new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap, allOff).RedactedUtf8BomCrlfBytes[3..]);

        Assert.DoesNotContain("jpw_alpha", text);
        Assert.DoesNotContain("beta;gamma", text);
        Assert.DoesNotContain("fw_zh_pw_01", text);
        Assert.DoesNotContain("fw_en_pw_02", text);
        Assert.DoesNotContain("comma_a", text);
        Assert.DoesNotContain("tail_c", text);
        Assert.DoesNotContain("s2=beta", text);
        Assert.DoesNotContain("s3=gamma", text);
        Assert.DoesNotContain("hk_12345", text);
        Assert.DoesNotContain("ht_67890", text);
        Assert.DoesNotContain("hx_24680", text);
        Assert.DoesNotContain("bare_pw_99", text);
        Assert.DoesNotContain("frag_tok_888", text);
        Assert.DoesNotContain("eq_bearer_777", text);
        Assert.Contains("next=ok", text);
        Assert.Contains("contact@example.invalid", text);
    }

    [Fact]
    public void T0_B9_HyphenlessGuid_LowercaseSid_AndDeduplicatedResidualCounts()
    {
        var snap = BuildRichSyntheticSnapshot();
        var rawBody = string.Join("\r\n",
            "Container={0123456789abcdef0123456789abcdef}",
            "GUID=fedcba9876543210fedcba9876543210",
            "SHA256=0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef",
            "Owner=s-1-5-21-100-200-300-400",
            @"InstanceId=INTELAUDIO\FUNC_01\5&ONE&0&1",
            @"CUSTOMENUM\DEV_A\UNIT_B",
            "IPv6=2001:db8::99");
        var rawBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(rawBody)).ToArray();

        // 1. All toggles ON: hyphenless GUIDs, lowercase SID, labeled & bare PnP must all be redacted; SHA256 intact!
        var onText = Encoding.UTF8.GetString(new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap, new RedactionPolicy()).RedactedUtf8BomCrlfBytes[3..]);
        Assert.DoesNotContain("0123456789abcdef0123456789abcdef}", onText);
        Assert.DoesNotContain("fedcba9876543210fedcba9876543210", onText);
        Assert.DoesNotContain("s-1-5-21-100-200-300-400", onText);
        Assert.DoesNotContain("5&ONE&0&1", onText);
        Assert.DoesNotContain("UNIT_B", onText);
        Assert.Contains("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", onText);
        Assert.Contains("Residual Scan Summary (known patterns only): IPv6=1 | GUID=0 | SID=0 | PnPInstance=0", onText);

        // 2. All toggles OFF: banner MUST report exact deduplicated non-zero residual counts (2 GUIDs, 1 SID, 2 PnP, 1 IPv6)
        var allOff = new RedactionPolicy
        {
            RedactHostname = false, RedactUsernameAndPaths = false, RedactSerialNumbers = false,
            RedactMacAddresses = false, RedactIpv4Addresses = false, RedactPnpUniqueInstances = false
        };
        var offText = Encoding.UTF8.GetString(new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap, allOff).RedactedUtf8BomCrlfBytes[3..]);
        Assert.Contains("Residual Scan Summary (known patterns only): IPv6=1 | GUID=2 | SID=1 | PnPInstance=2", offText);
    }

    [Fact]
    public void T0_A2_HistoryLoadStatusDefaultNotSuccess_AndSnapshotRejectsIntegerEnum()
    {
        Assert.NotEqual(HistoryLoadStatus.Success, default(HistoryLoadStatus));
        Assert.NotEqual(HistoryLoadStatus.Success, new ScanHistoryLoadResult().Status);

        var root = Path.Combine(Path.GetTempPath(), "wdi_t0_a2_" + Guid.NewGuid().ToString("N"));
        var hist = Path.Combine(root, ".wdi_history");
        Directory.CreateDirectory(hist);
        try
        {
            // Legacy JSON encoding Status=1 (formerly Partial, now would shift to Success if integers allowed!)
            var legacyJson = """
            {
              "ScanId": "11111111-1111-1111-1111-111111111111",
              "ScanMode": "Full",
              "ComputerName": "SYNTH",
              "SoftwareVersion": "v1.0.0",
              "StartedAtLocal": "2026-01-01T00:00:00+00:00",
              "EndedAtLocal": "2026-01-01T00:00:01+00:00",
              "TimeZoneId": "UTC",
              "UtcOffset": "00:00:00",
              "StartedAtUtc": "2026-01-01T00:00:00Z",
              "EndedAtUtc": "2026-01-01T00:00:01Z",
              "Privilege": "StandardUser",
              "PortableRoot": "C:\\Temp",
              "Modules": [
                {
                  "ModuleId": "gpu_info",
                  "ChapterNumber": 3,
                  "DisplayNameZh": "GPU",
                  "DisplayNameEn": "GPU",
                  "Status": 1,
                  "NotRunReason": "None",
                  "StartedAtUtc": "2026-01-01T00:00:00Z",
                  "EndedAtUtc": "2026-01-01T00:00:01Z",
                  "Privilege": "StandardUser",
                  "DataSource": "Legacy",
                  "Notes": [],
                  "Errors": []
                }
              ]
            }
            """;
            File.WriteAllText(Path.Combine(hist, "last_snapshot.json"), legacyJson, Encoding.UTF8);
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            Assert.Null(LastScanSnapshotStore.TryLoad(paths));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void T0_B8_RawReport_WarningBannerIsFirstLine()
    {
        var snap = BuildRichSyntheticSnapshot();
        var text = Encoding.UTF8.GetString(new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn)[3..]);
        var firstLine = text.Split("\r\n", StringSplitOptions.None)[0];
        Assert.Contains("请勿直接对外分享", firstLine);
        Assert.Contains("Do NOT share directly", firstLine);
    }

    [Fact]
    public void T01_B7_CompositeLabels_UnknownSchemes_Digest_QuotedSsid_AndHonestBanner()
    {
        var snap = BuildRichSyntheticSnapshot();
        var rawBody = string.Join("\r\n",
            "隐私提醒 | Privacy Warning: 本文件为原始未脱敏报告，含真实设备标识/网络地址/路径，请勿直接对外分享。",
            "DB_PASSWORD=db_pw_101 AWS_SECRET_ACCESS_KEY=aws_sec_202 GITHUB_TOKEN=gh_tok_303", // pii-allow: synthetic test fixture
            "userPassword: cam_pw_404", // pii-allow: synthetic test fixture
            "postgres://u1:pg_pw_505@db.invalid:5432/app redis://:rd_pw_606@r.invalid:6379 mongodb://m:mg_pw_707@m.invalid ws://w:ws_pw_808@w.invalid", // pii-allow: synthetic test fixture
            "Authorization: raw_auth_909",
            "Authorization: Token tok_scheme_111",
            "Authorization: Digest username=\"u\", response=\"dg_resp_222\"",
            "'password': 'sq_pw_333'", // pii-allow: synthetic test fixture
            "'api key': 'sp_key_444'", // pii-allow: synthetic test fixture
            "passphrase=pp_555 credential=cr_666", // pii-allow: synthetic test fixture
            "https://example.invalid/auth?session=sess_777&code=oauth_888",
            "SSID=\"Quoted Secret WiFi\"",
            "Email=contact@example.invalid DriverVersion: 15.6.5.199"); // pii-allow: synthetic version fixture
        var rawBytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(rawBody)).ToArray();

        var allOff = new RedactionPolicy
        {
            RedactHostname = false, RedactUsernameAndPaths = false, RedactSerialNumbers = false,
            RedactMacAddresses = false, RedactIpv4Addresses = false, RedactPnpUniqueInstances = false
        };
        var text = Encoding.UTF8.GetString(new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap, allOff).RedactedUtf8BomCrlfBytes[3..]);

        foreach (var leaked in new[]
        {
            "db_pw_101", "aws_sec_202", "gh_tok_303", "cam_pw_404",
            "pg_pw_505", "rd_pw_606", "mg_pw_707", "ws_pw_808",
            "raw_auth_909", "tok_scheme_111", "dg_resp_222",
            "sq_pw_333", "sp_key_444", "pp_555", "cr_666",
            "sess_777", "oauth_888", "Quoted Secret WiFi"
        })
        {
            Assert.DoesNotContain(leaked, text);
        }
        Assert.DoesNotContain("always scrubbed", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("隐私提醒 | Privacy Warning:", text);
        Assert.Contains("known patterns only", text, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("contact@example.invalid", text);
        Assert.Contains("15.6.5.199", text); // pii-allow: synthetic version fixture
    }

    [Fact]
    public void T01_B3_B10_A2_ReservedAliases_AbsentChapters_AndSettingsEnumValidation()
    {
        Assert.False(LocalScanHistoryStore.IsSafeCustomReportsRelativeDir(".wdi_config."));
        Assert.False(LocalScanHistoryStore.IsSafeCustomReportsRelativeDir(".wdi_history "));
        Assert.False(LocalScanHistoryStore.IsSafeCustomReportsRelativeDir("WDI_CO~1"));
        Assert.False(LocalScanHistoryStore.IsSafeCustomReportsRelativeDir("WDI_HI~1"));
        Assert.True(LocalScanHistoryStore.IsSafeCustomReportsRelativeDir("CustomReports"));

        var snap = BuildRichSyntheticSnapshot();
        var report = Encoding.UTF8.GetString(new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn)[3..]);
        Assert.Contains("[Ch03] absent", report);
        Assert.Contains("Duration=IncludedInCh01", report);
        Assert.Contains("NA=", report);
        Assert.Contains("Unk=", report);
        Assert.Contains("Empty=", report);

        // UserSettingsStore rejects integer enum values and persists string enum names
        var root = Path.Combine(Path.GetTempPath(), "wdi_t01_set_" + Guid.NewGuid().ToString("N"));
        var cfg = Path.Combine(root, ".wdi_config");
        Directory.CreateDirectory(cfg);
        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new UserSettingsStore();
            store.Save(paths, new UserAppSettings { ReportLanguage = ReportLanguage.EnUs });
            var savedJson = File.ReadAllText(UserSettingsStore.GetSettingsFilePath(paths));
            Assert.Contains("\"EnUs\"", savedJson);

            File.WriteAllText(UserSettingsStore.GetSettingsFilePath(paths), "{\"ReportLanguage\": 99, \"ThemeMode\": \"SoftDark\"}");
            var loaded = store.Load(paths);
            Assert.Equal(ReportLanguage.BilingualZhEn, loaded.ReportLanguage);
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
