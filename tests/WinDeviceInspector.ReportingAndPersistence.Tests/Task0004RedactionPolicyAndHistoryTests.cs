using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0004RedactionPolicyAndHistoryTests
{
    private static DiagnosticScanSnapshot BuildRichSnapshot()
    {
        var reg = new ObjectIdRegistry();
        reg.Register("SYS", 1, "host:OPT-WORKSTATION", "OPT-WORKSTATION");
        reg.Register("NET", 10, "nic:1", "Ethernet0");
        reg.Register("PWR", 12, "pwr:power", "Power Management");

        return new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "OPT-WORKSTATION",
            SoftwareVersion = "1.0.0",
            StartedAtLocal = DateTimeOffset.Now,
            EndedAtLocal = DateTimeOffset.Now.AddSeconds(2),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = DateTimeOffset.UtcNow,
            EndedAtUtc = DateTimeOffset.UtcNow.AddSeconds(2),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"C:\Users\Alice\WinDeviceInspector",
            ObjectIds = reg,
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "basic_system", ChapterNumber = 1, DisplayNameZh = "基本信息", DisplayNameEn = "Basic",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new BasicSystemSnapshotDto
                    {
                        ComputerName = "OPT-WORKSTATION",
                        BaseboardSerialNumber = "MB-SN-99887766",
                        ChipsetSummary = "Intel(R) SMBus - 7AA3 (1 total)",
                        BluetoothSummary = "1/1 present: Intel(R) Wireless Bluetooth(R)"
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "pnp_devices", ChapterNumber = 6, DisplayNameZh = "PnP", DisplayNameEn = "PnP",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new PnpDevicesSnapshotDto
                    {
                        TotalCount = 1,
                        Devices = ImmutableArray.Create(new PnpDeviceRecord
                        {
                            Name = "USB Root Hub", DeviceInstanceId = @"USB\VID_8087&PID_0033\UNIQUE_INST_999"
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "network_diag", ChapterNumber = 10, DisplayNameZh = "网络", DisplayNameEn = "Network",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new NetworkSnapshotDto
                    {
                        Adapters = ImmutableArray.Create(new NetworkAdapterInfo
                        {
                            Name = "Ethernet0", MacAddress = "11:22:33:44:55:66", InterfaceIndex = 1,
                            Ipv4Addresses = ImmutableArray.Create("198.51.100.42"),
                            Ipv6Addresses = ImmutableArray.Create("2001:db8::abcd")
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "power_battery", ChapterNumber = 12, DisplayNameZh = "电源管理", DisplayNameEn = "Power Management",
                    Status = CollectionItemStatus.Success, DataSource = "Synthetic", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new PowerAndBatterySnapshotDto
                    {
                        ActivePowerPlanName = "Balanced",
                        ActivePowerPlanGuid = "381B4222-F694-41F0-9685-FF5BB260DF2E",
                        PowerPlanStatus = "Active",
                        AcDcLineStatus = "ACOnline",
                        BatteryPresence = "NotPresent",
                        PowerSettings = ImmutableArray.Create(
                            new PowerSettingItem
                            {
                                SettingNameZh = "处理器最小状态", SettingNameEn = "Minimum Processor State",
                                AcValueText = "5%", DcValueText = "5%", QueryStatus = CollectionItemStatus.Success
                            },
                            new PowerSettingItem
                            {
                                SettingNameZh = "快速启动", SettingNameEn = "Fast Startup (HiberbootEnabled)",
                                AcValueText = "Enabled (HiberbootEnabled=1)", DcValueText = "Enabled (HiberbootEnabled=1)",
                                QueryStatus = CollectionItemStatus.Success
                            })
                    }
                })
        };
    }

    private static string DecodeUtf8Bom(byte[] bytes) =>
        Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

    [Fact]
    public void BilingualReport_RendersCh01ChipsetBluetoothAndCh12PowerSubSettings()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var text = DecodeUtf8Bom(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn));

        Assert.Contains("Chipset=Intel(R) SMBus - 7AA3 (1 total)", text);
        Assert.Contains("Bluetooth=1/1 present: Intel(R) Wireless Bluetooth(R)", text);
        Assert.Contains("处理器最小状态 | Minimum Processor State", text);
        Assert.Contains("AC=5% | DC=5%", text);
        Assert.Contains("快速启动 | Fast Startup (HiberbootEnabled)", text);
        Assert.Contains("Enabled (HiberbootEnabled=1)", text);
    }

    [Fact]
    public void BilingualReport_SupportsZhCnAndEnUsModesAndFilenames()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();

        var zhName = gen.BuildFileName(snap, ReportLanguage.ZhCn);
        var enName = gen.BuildFileName(snap, ReportLanguage.EnUs);
        Assert.StartsWith("WDI_全面扫描_", zhName);
        Assert.StartsWith("WDI_FullScan_", enName);
        Assert.DoesNotContain(snap.ComputerName, zhName, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(snap.ComputerName, enName, StringComparison.OrdinalIgnoreCase);

        var enText = DecodeUtf8Bom(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs));
        Assert.Contains("[12] Power Management", enText);
        Assert.Contains("Minimum Processor State", enText);
        Assert.Contains("[VPN Failures] RecentCount=0", enText);
    }

    [Fact]
    public void BilingualReport_RendersCh10RecentVpnFailures_WithTimeProviderEventIdAndMessage()
    {
        var gen = new BilingualTxtReportGenerator();
        var baseSnap = BuildRichSnapshot();
        var netModule = baseSnap.ModuleResults.First(m => m.ModuleId == "network_diag");
        var netDto = Assert.IsType<NetworkSnapshotDto>(netModule.ParsedData) with
        {
            RecentVpnFailures = ImmutableArray.Create(new DiagnosticEventRecord
            {
                TopicKey = "vpn_failures",
                Channel = "Application",
                ProviderName = "RasClient",
                EventId = 20227,
                RecordId = 888,
                TimeCreatedUtc = new DateTimeOffset(2026, 12, 6, 10, 15, 0, TimeSpan.Zero),
                MessageRaw = "CoId={1234}: VPN connection failed with error 809\nLine2 detail"
            })
        };
        var updatedModules = baseSnap.ModuleResults
            .Select(m => m.ModuleId == "network_diag" ? m with { ParsedData = netDto } : m)
            .ToImmutableArray();
        var snap = baseSnap with { ModuleResults = updatedModules };

        var biText = DecodeUtf8Bom(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn));
        Assert.Contains("[VPN Failures] 近期失败事件数 | RecentCount=1", biText);
        Assert.Contains("[NET-VPN-FAIL] TimeUtc=2026-12-06T10:15:00.0000000+00:00 | ProviderName=RasClient | EventId=20227", biText);
        Assert.Contains("MessageRaw: CoId={1234}: VPN connection failed with error 809", biText);
        Assert.Contains("      | Line2 detail", biText);

        var enText = DecodeUtf8Bom(gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs));
        Assert.Contains("[VPN Failures] RecentCount=1", enText);
        Assert.DoesNotContain("近期失败事件数", enText);
    }

    [Fact]
    public void RedactionPolicy_ToggleOffHostname_KeepsHostnameWhileRedactingOthers()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);

        var res = new ReportRedactionService().CreateShareableRedactedCopy(raw, snap, new RedactionPolicy { RedactHostname = false });
        var txt = DecodeUtf8Bom(res.RedactedUtf8BomCrlfBytes);

        Assert.Contains("OPT-WORKSTATION", txt);
        Assert.DoesNotContain("198.51.100.42", txt);
        Assert.DoesNotContain("11:22:33:44:55:66", txt);
        Assert.False(res.Ipv6AutoRedactionEnabled);
    }

    [Fact]
    public void RedactionPolicy_ToggleOffIpv4AndMac_KeepsIpv4AndMac()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);

        var res = new ReportRedactionService().CreateShareableRedactedCopy(
            raw, snap, new RedactionPolicy { RedactIpv4Addresses = false, RedactMacAddresses = false });
        var txt = DecodeUtf8Bom(res.RedactedUtf8BomCrlfBytes);

        Assert.Contains("198.51.100.42", txt);
        Assert.Contains("11:22:33:44:55:66", txt);
        Assert.DoesNotContain("OPT-WORKSTATION", txt);
    }

    [Fact]
    public void RedactionPolicy_ToggleOffSerialPathAndPnp_PreservesExactValues()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);

        var res = new ReportRedactionService().CreateShareableRedactedCopy(
            raw, snap, new RedactionPolicy
            {
                RedactSerialNumbers = false,
                RedactUsernameAndPaths = false,
                RedactPnpUniqueInstances = false
            });
        var txt = DecodeUtf8Bom(res.RedactedUtf8BomCrlfBytes);

        Assert.Contains("MB-SN-99887766", txt);
        Assert.Contains(@"C:\Users\Alice\WinDeviceInspector", txt);
        Assert.Contains("UNIQUE_INST_999", txt);
    }

    [Fact]
    public void RedactionPolicy_DefaultAllEnabled_RedactsAll6Categories_AndPreservesRawSha256AndIpv6Gate()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var shaBefore = Convert.ToHexString(SHA256.HashData(raw));

        var res = new ReportRedactionService().CreateShareableRedactedCopy(raw, snap, new RedactionPolicy { AllowIpv6AutoRedaction = true });
        var shaAfter = Convert.ToHexString(SHA256.HashData(raw));
        var txt = DecodeUtf8Bom(res.RedactedUtf8BomCrlfBytes);

        Assert.Equal(shaBefore, shaAfter);
        Assert.DoesNotContain("OPT-WORKSTATION", txt);
        Assert.DoesNotContain("MB-SN-99887766", txt);
        Assert.DoesNotContain(@"C:\Users\Alice\WinDeviceInspector", txt);
        Assert.DoesNotContain("UNIQUE_INST_999", txt);
        Assert.DoesNotContain("11:22:33:44:55:66", txt);
        Assert.DoesNotContain("198.51.100.42", txt);
        Assert.Contains("2001:db8::abcd", txt);
        Assert.False(res.Ipv6AutoRedactionEnabled);
    }

    [Fact]
    public void RedactionPolicy_AllOptionalTogglesOff_StillPrependsGateBannerAndLeavesRawUntouched()
    {
        var gen = new BilingualTxtReportGenerator();
        var snap = BuildRichSnapshot();
        var raw = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var policy = new RedactionPolicy
        {
            RedactHostname = false,
            RedactUsernameAndPaths = false,
            RedactSerialNumbers = false,
            RedactMacAddresses = false,
            RedactIpv4Addresses = false,
            RedactPnpUniqueInstances = false,
            AllowIpv6AutoRedaction = true
        };

        var res = new ReportRedactionService().CreateShareableRedactedCopy(raw, snap, policy);
        var txt = DecodeUtf8Bom(res.RedactedUtf8BomCrlfBytes);

        Assert.False(res.Ipv6AutoRedactionEnabled);
        Assert.Contains("[UNREDACTED COPY NOTICE | 未脱敏副本声明]", txt);
        Assert.Contains("IPv6 Auto-Redaction: DISABLED (NOT VERIFIED - Pending TASK-0003-AUDIT-R7).", txt);
        Assert.Contains("OPT-WORKSTATION", txt);
        Assert.Contains("198.51.100.42", txt);
    }

    [Fact]
    public async Task LocalScanHistoryStore_RebuildsFromTxt_WhenIndexIsMissing()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_hist_" + Guid.NewGuid().ToString("N"));
        var reportsDir = Path.Combine(root, "Reports");
        Directory.CreateDirectory(reportsDir);
        try
        {
            var gen = new BilingualTxtReportGenerator();
            var snap = BuildRichSnapshot();
            var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
            var reportFile = Path.Combine(reportsDir, gen.BuildFileName(snap, ReportLanguage.BilingualZhEn));
            await File.WriteAllBytesAsync(reportFile, bytes);

            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reportsDir, SourceDescription = "Test" };
            var store = new LocalScanHistoryStore();
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);

            Assert.True(loaded.IndexRebuiltFromTxt);
            Assert.False(loaded.CorruptIndexQuarantined);
            Assert.Single(loaded.Entries);
            Assert.Equal(snap.ScanId.ToString("D"), loaded.Entries[0].ScanId);
            Assert.True(File.Exists(Path.Combine(root, ".wdi_history", "index.json")));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LocalScanHistoryStore_QuarantinesCorruptIndex_AndDeletesEntryWithTxt()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_corrupt_" + Guid.NewGuid().ToString("N"));
        var reportsDir = Path.Combine(root, "Reports");
        var histDir = Path.Combine(root, ".wdi_history");
        Directory.CreateDirectory(reportsDir);
        Directory.CreateDirectory(histDir);
        try
        {
            var reportFile = Path.Combine(reportsDir, "WDI_FullScan_TEST.txt");
            await File.WriteAllTextAsync(reportFile, "ScanId: 11111111-2222-3333-4444-555555555555\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n", Encoding.UTF8);
            await File.WriteAllTextAsync(Path.Combine(histDir, "index.json"), "{ invalid json !!!", Encoding.UTF8);

            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reportsDir, SourceDescription = "Test" };
            var store = new LocalScanHistoryStore();
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);

            Assert.True(loaded.CorruptIndexQuarantined);
            Assert.NotNull(loaded.QuarantinePath);
            Assert.True(File.Exists(loaded.QuarantinePath));
            Assert.Single(loaded.Entries);

            var deleted = await store.DeleteHistoryEntryAsync(paths, loaded.Entries[0].RelativeReportPath, deleteTxtFile: true, CancellationToken.None);
            Assert.True(deleted);
            Assert.False(File.Exists(reportFile));

            var afterDelete = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.Empty(afterDelete.Entries);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task LocalScanHistoryStore_RejectsPathTraversalOnDelete()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_trav_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new LocalScanHistoryStore();
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @"..\escape.txt", true, CancellationToken.None));
            Assert.False(await store.DeleteHistoryEntryAsync(paths, @"C:\Windows\win.ini", true, CancellationToken.None));
            Assert.Null(LocalScanHistoryStore.ResolveSafePathInsideRoot(root, @"..\..\secret.txt"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UserSettingsStore_SavesLoadsAndHardLocksIpv6False()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_cfg_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new UserSettingsStore();

            var saveRes = store.Save(paths, new UserAppSettings
            {
                ThemeMode = "SoftDark",
                UiLanguage = "EnUs",
                ReportLanguage = ReportLanguage.EnUs,
                RedactHostname = false,
                RedactIpv4Addresses = false,
                AllowIpv6AutoRedaction = true // Must be forced to false
            });

            Assert.True(saveRes.Succeeded);
            var loaded = store.Load(paths);
            Assert.Equal("SoftDark", loaded.ThemeMode);
            Assert.Equal("EnUs", loaded.UiLanguage);
            Assert.Equal(ReportLanguage.EnUs, loaded.ReportLanguage);
            Assert.False(loaded.RedactHostname);
            Assert.False(loaded.RedactIpv4Addresses);
            Assert.True(loaded.RedactMacAddresses);
            Assert.False(loaded.AllowIpv6AutoRedaction);
            Assert.False(loaded.ToRedactionPolicy().AllowIpv6AutoRedaction);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UserSettingsStore_FallsBackToDefaults_WhenConfigFileIsCorrupt()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_cfg_bad_" + Guid.NewGuid().ToString("N"));
        var cfgDir = Path.Combine(root, ".wdi_config");
        Directory.CreateDirectory(cfgDir);
        try
        {
            File.WriteAllText(Path.Combine(cfgDir, "settings.json"), "{ invalid json !!!", Encoding.UTF8);
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var loaded = new UserSettingsStore().Load(paths);

            Assert.Equal("Light", loaded.ThemeMode);
            Assert.Equal(ReportLanguage.BilingualZhEn, loaded.ReportLanguage);
            Assert.True(loaded.RedactHostname);
            Assert.False(loaded.AllowIpv6AutoRedaction);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void UserSettingsStore_SanitizesUnknownThemeToLight()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_cfg_theme_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new UserSettingsStore();
            store.Save(paths, new UserAppSettings { ThemeMode = "NeonPurple", UiLanguage = "FrFr" });
            var loaded = store.Load(paths);
            Assert.Equal("Light", loaded.ThemeMode);
            Assert.Equal("ZhCn", loaded.UiLanguage);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void InMemorySafeLogger_ScrubsPathsMacIpv4SerialAndIpv6LikeTokens()
    {
        var logger = new InMemorySafeLogger();
        logger.Log("INFO", "Test", @"Path=C:\Users\Alice\doc.txt MAC=AA:BB:CC:DD:EE:FF IP=192.0.2.1 SerialNumber=SN12345 IPv6=fe80::1234");
        var msg = logger.Entries.Single().SanitizedMessage;

        Assert.DoesNotContain("Alice", msg);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", msg);
        Assert.DoesNotContain("192.0.2.1", msg);
        Assert.DoesNotContain("SN12345", msg);
        Assert.DoesNotContain("fe80::1234", msg);
        Assert.Contains("<REDACTED_PATH>", msg);
        Assert.Contains("<REDACTED_MAC>", msg);
        Assert.Contains("<REDACTED_IP>", msg);
        Assert.Contains("<REDACTED_SERIAL>", msg);
        Assert.Contains("<REDACTED_IPV6_LOG>", msg);
    }

    [Fact]
    public void BilingualReport_RendersCh11RuntimesAndEnvironments_WithVersionAndInstallDate()
    {
        var gen = new BilingualTxtReportGenerator();
        var baseSnap = BuildRichSnapshot();
        var winDto = new WindowsSystemSnapshotDto
        {
            ProductName = "Windows 11 Pro",
            CurrentBuildNumber = "26300",
            RuntimesAndEnvironments = ImmutableArray.Create(
                new RuntimeEnvironmentItem
                {
                    Category = "VC++",
                    Name = "Microsoft Visual C++ 2015-2022 Redistributable (x64)",
                    Version = "14.42.34433.0",
                    Architecture = "x64",
                    InstallOrUpdateDate = "2025-11-12",
                    DateSource = "Registry:InstallDate",
                    DataSource = "Registry:HKLM64\\Uninstall"
                },
                new RuntimeEnvironmentItem
                {
                    Category = "DotNet",
                    Name = "Microsoft.WindowsDesktop.App (x64)",
                    Version = "10.0.15",
                    Architecture = "x64",
                    InstallOrUpdateDate = "2026-12-01",
                    DateSource = "DirectoryTimestamp",
                    DataSource = "FileSystem:dotnet/shared"
                })
        };

        var enriched = baseSnap with
        {
            ModuleResults = baseSnap.ModuleResults.Add(new ModuleExecutionResult
            {
                ModuleId = "windows_settings",
                ChapterNumber = 11,
                DisplayNameZh = "Windows 系统设置",
                DisplayNameEn = "Windows System Configuration",
                Status = CollectionItemStatus.Success,
                DataSource = "Synthetic",
                StartedAtUtc = DateTimeOffset.UtcNow,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ParsedData = winDto
            })
        };

        var text = DecodeUtf8Bom(gen.GenerateUtf8BomCrlfBytes(enriched, ReportLanguage.BilingualZhEn));
        Assert.Contains("[Runtimes & Environments]", text);
        Assert.Contains("[VC++] Microsoft Visual C++ 2015-2022 Redistributable (x64)", text);
        Assert.Contains("Ver=14.42.34433.0", text);
        Assert.Contains("Date(Install/Ref)=2025-11-12 (Registry:InstallDate)", text);
        Assert.Contains("Microsoft.WindowsDesktop.App (x64) | Ver=10.0.15", text);
    }

    [Fact]
    public void UserSettingsStore_SavesAndLoads_AutoElevateOnStartup()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_opt_uac_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = Path.Combine(root, "Reports"), SourceDescription = "Test" };
            var store = new UserSettingsStore();

            Assert.True(store.Load(paths).AutoElevateOnStartup);

            store.Save(paths, new UserAppSettings { AutoElevateOnStartup = false });
            var loaded = store.Load(paths);
            Assert.False(loaded.AutoElevateOnStartup);
            Assert.False(loaded.AllowIpv6AutoRedaction);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void BilingualReport_Renders_PcieLink_VolumeDirty_Startup_PendingReboot_PathConflicts_And_CrashDumps()
    {
        var gen = new BilingualTxtReportGenerator();
        var baseSnap = BuildRichSnapshot();
        var enriched = baseSnap with
        {
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "gpu_info", ChapterNumber = 3, DisplayNameZh = "显卡", DisplayNameEn = "GPU",
                    Status = CollectionItemStatus.Success, DataSource = "CIMv2", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ParsedData = new GpuSnapshotDto
                    {
                        PhysicalAdapterCount = 1,
                        Adapters = ImmutableArray.Create(new GpuAdapterInfo
                        {
                            Name = "Test GPU", PcieLinkSummary = "PCIe Gen4 x8 (Max Gen4 x16) [Downgraded]"
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "storage_disks", ChapterNumber = 8, DisplayNameZh = "存储", DisplayNameEn = "Storage",
                    Status = CollectionItemStatus.Success, DataSource = "WMI", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ParsedData = new StorageSnapshotDto
                    {
                        Volumes = ImmutableArray.Create(
                            new StorageVolumeInfo
                            {
                                DriveLetter = "C:", FileSystemType = "NTFS", SizeBytes = 1000, SizeRemainingBytes = 250, IsDirty = true, HealthStatus = "Healthy"
                            },
                            new StorageVolumeInfo
                            {
                                DriveLetter = "D:", FileSystemType = "NTFS", SizeBytes = 1000, SizeRemainingBytes = 500, IsDirty = null, HealthStatus = "Healthy"
                            })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "windows_settings", ChapterNumber = 11, DisplayNameZh = "Windows 系统", DisplayNameEn = "Windows System",
                    Status = CollectionItemStatus.Success, DataSource = "Registry", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ParsedData = new WindowsSystemSnapshotDto
                    {
                        PendingReboot = new PendingRebootStatus { IsRebootPending = true, Signals = ImmutableArray.Create("CBS:RebootPending"), PendingFileRenameCount = 2, DataSource = "Registry" },
                        StartupItems = ImmutableArray.Create(new StartupEntryItem { Scope = "HKCU-Run", Name = "MyApp", Command = @"C:\Users\Alice\AppData\Local\MyApp.exe", Location = @"HKEY_CURRENT_USER\Run", DataSource = "Registry" }),
                        NonMicrosoftAutoServices = ImmutableArray.Create(new NonMicrosoftServiceItem { ServiceName = "FooSvc", DisplayName = "Foo Service", State = "Running", ExitCode = 0, BinaryPath = @"C:\Program Files\Foo\foo.exe", DataSource = "CIMv2" }),
                        PathConflicts = ImmutableArray.Create(new PathConflictItem { ToolName = "python.exe", EffectivePath = @"C:\Python312\python.exe", ShadowedPaths = ImmutableArray.Create(@"C:\Users\Alice\AppData\Local\Microsoft\WindowsApps\python.exe") }),
                        EnvFlags = ImmutableArray.Create(new EnvVariableFlagItem { Name = "HTTP_PROXY", Status = "Set", ValuePreview = "http://127.0.0.1:7890" })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "system_events", ChapterNumber = 14, DisplayNameZh = "事件", DisplayNameEn = "Events",
                    Status = CollectionItemStatus.Success, DataSource = "wevtapi", StartedAtUtc = DateTimeOffset.UtcNow, EndedAtUtc = DateTimeOffset.UtcNow,
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ParsedData = new TargetedEventsSnapshotDto
                    {
                        Minidumps = ImmutableArray.Create(new MinidumpSummaryItem { FileName = "120826-12345-01.dmp", FullPath = @"C:\Windows\Minidump\120826-12345-01.dmp", SizeBytes = 1048576, LastWriteUtc = DateTimeOffset.UtcNow }),
                        WerCrashes = ImmutableArray.Create(new WerCrashSummaryItem { ReportName = "AppCrash_game.exe_123", AppName = "game.exe", ExceptionCode = "c0000005", FaultModule = "nvgpucomp64.dll", EventTimeUtc = DateTimeOffset.UtcNow })
                    }
                })
        };

        var rawBytes = gen.GenerateUtf8BomCrlfBytes(enriched, ReportLanguage.BilingualZhEn);
        var text = DecodeUtf8Bom(rawBytes);
        Assert.Contains("PCIe Gen4 x8 (Max Gen4 x16) [Downgraded]", text);
        Assert.Contains("Dirty=DIRTY", text);
        Assert.Contains("Dirty=Unknown", text);
        Assert.Contains("(25.0%)", text);
        Assert.Contains("[Pending Reboot] Status=", text);
        Assert.Contains("CBS:RebootPending", text);
        Assert.Contains("[Startup] [HKCU-Run] MyApp", text);
        Assert.Contains("[AutoService] FooSvc (Foo Service)", text);
        Assert.Contains("[PathConflict] python.exe", text);
        Assert.Contains("[Env] HTTP_PROXY = http://127.0.0.1:7890", text);
        Assert.Contains("[Dump] 120826-12345-01.dmp", text);
        Assert.Contains("[WER] AppCrash_game.exe_123 | App=game.exe | Exception=c0000005 | FaultModule=nvgpucomp64.dll", text);

        var redacted = new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, enriched, new RedactionPolicy());
        var redactedText = DecodeUtf8Bom(redacted.RedactedUtf8BomCrlfBytes);
        Assert.DoesNotContain(@"C:\Users\Alice\", redactedText, StringComparison.OrdinalIgnoreCase);
    }
}
