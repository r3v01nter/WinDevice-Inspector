using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class TxtAndPortableStoreTests
{
    private static DiagnosticScanSnapshot CreateSnapshot(DateTimeOffset startedLocal, Guid? scanId = null, ScanMode mode = ScanMode.Full)
    {
        return new DiagnosticScanSnapshot
        {
            ScanId = scanId ?? Guid.NewGuid(),
            ScanMode = mode,
            ComputerName = "TEST-HOST",
            SoftwareVersion = "0.1.1-stageD-r1",
            StartedAtLocal = startedLocal,
            EndedAtLocal = startedLocal.AddSeconds(2),
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = startedLocal.ToUniversalTime(),
            EndedAtUtc = startedLocal.AddSeconds(2).ToUniversalTime(),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"E:\WinDeviceInspector",
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "basic_system_hardware",
                    ChapterNumber = 1,
                    DisplayNameZh = "基础系统",
                    DisplayNameEn = "Basic System",
                    Status = CollectionItemStatus.Partial,
                    DataSource = "CIMv2",
                    StartedAtUtc = startedLocal.ToUniversalTime(),
                    EndedAtUtc = startedLocal.ToUniversalTime().AddMilliseconds(250),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ExecutionState = "CompletedWithDetachedCimWorker",
                    ParsedData = new BasicSystemSnapshotDto
                    {
                        ComputerName = "TEST-HOST",
                        OsCaption = "Microsoft Windows 11 Pro",
                        CpuName = "Intel(R) Core(TM) i9-14900K"
                    },
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = "CIM:Win32_BIOS",
                        ErrorCode = "CIM_QUERY_TIMEOUT_DETACHED",
                        ExceptionType = nameof(TimeoutException),
                        RawErrorMessage = "Raw WMI error: Access denied or timeout on Win32_BIOS"
                    })
                })
        };
    }

    [Fact]
    public void ZhCn_Report_Has_Utf8Bom_PureCrlf_Unified_Chinese_Labels_And_Preserves_Raw_English_Evidence()
    {
        var snap = CreateSnapshot(new DateTimeOffset(2026, 12, 4, 12, 30, 45, 123, TimeSpan.Zero));
        var gen = new BilingualTxtReportGenerator();

        var zhName = gen.BuildFileName(snap, ReportLanguage.ZhCn);
        Assert.StartsWith("WDI_全面扫描_20261204_123045_123_", zhName);
        Assert.DoesNotContain(snap.ComputerName, zhName, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".txt", zhName);

        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.ZhCn);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("\r\n", text);
        Assert.DoesNotContain("\n", text.Replace("\r\n", ""));

        // Unified Simplified Chinese labels & headings (no mixed bilingual "| English" headers)
        Assert.Contains("WinDevice-Inspector | Windows 设备诊断与报告导出", text);
        Assert.Contains("FormatVersion: WDI-TXT-15CH-v2", text);
        Assert.Contains("[TOC] 固定 15 章目录索引", text);
        Assert.Contains("[01] 计算机基本信息与当前硬件环境", text);
        Assert.Contains("[15] 采集完整性与数据来源", text);
        Assert.Contains("报告结束", text);
        Assert.DoesNotContain("| Computer Overview", text);
        Assert.DoesNotContain("| Fixed 15-Chapter Index", text);
        Assert.DoesNotContain("| End of Report", text);

        // Raw English hardware names, API names, error codes & raw error messages preserved verbatim
        Assert.Contains("Microsoft Windows 11 Pro", text);
        Assert.Contains("Intel(R) Core(TM) i9-14900K", text);
        Assert.Contains("CIMv2", text);
        Assert.Contains("CIM_QUERY_TIMEOUT_DETACHED", text);
        Assert.Contains("Raw WMI error: Access denied or timeout on Win32_BIOS", text);
    }

    [Fact]
    public void EnUs_Report_Has_Unified_English_Labels_And_No_Chinese_Label_Leakage()
    {
        var snap = CreateSnapshot(new DateTimeOffset(2026, 12, 4, 12, 30, 45, 123, TimeSpan.Zero));
        var gen = new BilingualTxtReportGenerator();

        var enName = gen.BuildFileName(snap, ReportLanguage.EnUs);
        Assert.StartsWith("WDI_FullScan_20261204_123045_123_", enName);
        Assert.DoesNotContain(snap.ComputerName, enName, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(".txt", enName);

        var bytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs);
        Assert.True(bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("WinDevice-Inspector | Windows Device Diagnostic Report", text);
        Assert.Contains("FormatVersion: WDI-TXT-15CH-v2", text);
        Assert.Contains("[TOC] Fixed 15-Chapter Index", text);
        Assert.Contains("[01] Computer Overview & Hardware Environment", text);
        Assert.Contains("[15] Collection Coverage & Data Sources", text);
        Assert.Contains("End of Report", text);

        // Ensure no Chinese UI/section labels leak into English mode
        Assert.DoesNotContain("固定 15 章目录索引", text);
        Assert.DoesNotContain("报告结束", text);
        Assert.DoesNotContain("计算机名", text);
        Assert.DoesNotContain("采集状态", text);
        Assert.DoesNotContain("未获取到", text);
        Assert.DoesNotContain("未执行", text);

        // Raw evidence preserved verbatim
        Assert.Contains("Intel(R) Core(TM) i9-14900K", text);
        Assert.Contains("Raw WMI error: Access denied or timeout on Win32_BIOS", text);
    }

    [Fact]
    public async Task Same_Second_Consecutive_Reports_Have_Unique_Filenames_And_Never_Overwrite_Original()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_test_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var sameTimestamp = new DateTimeOffset(2026, 12, 4, 12, 0, 0, 500, TimeSpan.Zero);
            var snap1 = CreateSnapshot(sameTimestamp, Guid.NewGuid(), ScanMode.Full);
            var snap2 = CreateSnapshot(sameTimestamp, Guid.NewGuid(), ScanMode.Full);

            var gen = new BilingualTxtReportGenerator();
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            var name1 = gen.BuildFileName(snap1, ReportLanguage.ZhCn);
            var name2 = gen.BuildFileName(snap2, ReportLanguage.ZhCn);
            Assert.NotEqual(name1, name2);

            var bytes1 = gen.GenerateUtf8BomCrlfBytes(snap1, ReportLanguage.ZhCn);
            var bytes2 = gen.GenerateUtf8BomCrlfBytes(snap2, ReportLanguage.ZhCn);

            var res1 = await store.SaveReportAsync(paths, name1, bytes1, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            var res2 = await store.SaveReportAsync(paths, name2, bytes2, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);

            Assert.True(res1.Succeeded);
            Assert.True(res2.Succeeded);
            Assert.NotEqual(res1.SavedFilePath, res2.SavedFilePath);
            Assert.Equal(bytes1, await File.ReadAllBytesAsync(res1.SavedFilePath!));
            Assert.Equal(bytes2, await File.ReadAllBytesAsync(res2.SavedFilePath!));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Exact_Filename_Collision_Generates_New_Unique_File_And_Never_Overwrites_Existing_Report()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_collision_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            var originalBytes = Encoding.UTF8.GetBytes("ORIGINAL_REPORT_CONTENT_DO_NOT_OVERWRITE");
            var secondBytes = Encoding.UTF8.GetBytes("SECOND_REPORT_CONTENT");
            const string sharedFileName = "WDI_FullScan_HOST_20261204_120000_000_deadbeef.txt";

            var first = await store.SaveReportAsync(paths, sharedFileName, originalBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
            var second = await store.SaveReportAsync(paths, sharedFileName, secondBytes, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);

            Assert.True(first.Succeeded);
            Assert.False(first.RenamedDueToCollision);
            Assert.True(second.Succeeded);
            Assert.True(second.RenamedDueToCollision);
            Assert.NotEqual(first.SavedFilePath, second.SavedFilePath);

            // Original file MUST remain completely untouched!
            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(first.SavedFilePath!));
            Assert.Equal(secondBytes, await File.ReadAllBytesAsync(second.SavedFilePath!));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public async Task Cancelled_Write_Cleans_Up_Residual_Temp_Files()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_tmpclean_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };

            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                store.SaveReportAsync(
                    paths,
                    "WDI_FullScan_HOST_cancel.txt",
                    new byte[4096],
                    (_, _) => Task.FromResult<string?>(null),
                    cts.Token));

            var leftovers = Directory.Exists(reportsDir) ? Directory.GetFiles(reportsDir, "*.tmp") : [];
            Assert.Empty(leftovers);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void PortablePathResolver_Prefers_Explicit_PortableRoot_Over_CurrentDirectory()
    {
        var store = new PortableReportStore();
        var info = store.ResolvePortablePaths(
            ["--portable-root", @"E:\测试 U盘\WDI", "--no-auto-elevate"],
            @"C:\Other\WinDeviceInspector.exe",
            @"C:\Windows\System32");

        Assert.Equal(@"E:\测试 U盘\WDI", info.PortableRoot);
        Assert.Equal(Path.Combine(@"E:\测试 U盘\WDI", "Reports"), info.ReportsDirectory);
    }

    [Fact]
    public async Task Five_Consecutive_Saves_With_Identical_Name_Preserve_All_Files_Without_Overwrite()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_consec5_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(tempRoot, "Reports");
        try
        {
            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = reportsDir,
                SourceDescription = "UnitTest"
            };
            const string sharedName = "WDI_FullScan_HOST_20261204_120000_000_11223344.txt";
            var savedPaths = new List<string>();
            var expectedPayloads = new List<byte[]>();

            for (int i = 0; i < 5; i++)
            {
                var payload = Encoding.UTF8.GetBytes($"REPORT_PAYLOAD_INDEX_{i}");
                expectedPayloads.Add(payload);
                var res = await store.SaveReportAsync(paths, sharedName, payload, (_, _) => Task.FromResult<string?>(null), CancellationToken.None);
                Assert.True(res.Succeeded);
                Assert.Equal(i > 0, res.RenamedDueToCollision);
                savedPaths.Add(res.SavedFilePath!);
            }

            Assert.Equal(5, savedPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            for (int i = 0; i < 5; i++)
            {
                Assert.Equal(expectedPayloads[i], await File.ReadAllBytesAsync(savedPaths[i]));
            }
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void Different_ScanModes_At_Same_Timestamp_And_Same_ScanId_Produce_Distinct_Filenames()
    {
        var ts = new DateTimeOffset(2026, 12, 4, 15, 0, 0, 250, TimeSpan.Zero);
        var sharedScanId = Guid.NewGuid();
        var fullSnap = CreateSnapshot(ts, sharedScanId, ScanMode.Full);
        var targetedSnap = CreateSnapshot(ts, sharedScanId, ScanMode.Targeted);
        var gen = new BilingualTxtReportGenerator();

        var zhFull = gen.BuildFileName(fullSnap, ReportLanguage.ZhCn);
        var zhTargeted = gen.BuildFileName(targetedSnap, ReportLanguage.ZhCn);
        Assert.NotEqual(zhFull, zhTargeted);
        Assert.StartsWith("WDI_全面扫描_", zhFull);
        Assert.StartsWith("WDI_专项扫描_", zhTargeted);

        var enFull = gen.BuildFileName(fullSnap, ReportLanguage.EnUs);
        var enTargeted = gen.BuildFileName(targetedSnap, ReportLanguage.EnUs);
        Assert.NotEqual(enFull, enTargeted);
        Assert.StartsWith("WDI_FullScan_", enFull);
        Assert.StartsWith("WDI_TargetedScan_", enTargeted);
    }

    [Fact]
    public async Task Primary_Write_IOException_Preserves_FailureReason_Triggers_Fallback_And_Cleans_Temp_Files()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wdi_fallback_{Guid.NewGuid():N}");
        var blockedReportsFile = Path.Combine(tempRoot, "Reports"); // Regular file occupying Reports dir path -> triggers IOException
        var fallbackDir = Path.Combine(tempRoot, "FallbackSave");
        try
        {
            Directory.CreateDirectory(tempRoot);
            await File.WriteAllTextAsync(blockedReportsFile, "blocking_file");
            Directory.CreateDirectory(fallbackDir);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = tempRoot,
                ReportsDirectory = blockedReportsFile,
                SourceDescription = "UnitTest"
            };

            var payload = Encoding.UTF8.GetBytes("CRITICAL_SCAN_DATA_MUST_NOT_BE_DISCARDED");
            string? observedPrimaryReason = null;
            var fallbackTarget = Path.Combine(fallbackDir, "WDI_FullScan_Fallback.txt");

            var res = await store.SaveReportAsync(
                paths,
                "WDI_FullScan_Primary.txt",
                payload,
                (reason, _) =>
                {
                    observedPrimaryReason = reason;
                    return Task.FromResult<string?>(fallbackTarget);
                },
                CancellationToken.None);

            Assert.False(string.IsNullOrWhiteSpace(observedPrimaryReason));
            Assert.True(res.Succeeded);
            Assert.True(res.UsedFallbackLocation);
            Assert.Equal(fallbackTarget, res.SavedFilePath);
            Assert.Equal(payload, await File.ReadAllBytesAsync(fallbackTarget));
            Assert.Empty(Directory.GetFiles(fallbackDir, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
                Directory.Delete(tempRoot, recursive: true);
        }
    }

    [Fact]
    public void TargetedScan_ZhCn_And_EnUs_Preserve_Raw_Evidence_And_Consistent_Labels_Including_MatchedCountZero()
    {
        var ts = new DateTimeOffset(2026, 12, 4, 16, 0, 0, 100, TimeSpan.Zero);
        var snap = CreateSnapshot(ts, Guid.NewGuid(), ScanMode.Targeted);
        snap = snap with
        {
            ModuleResults = snap.ModuleResults.Add(new ModuleExecutionResult
            {
                ModuleId = "system_events",
                ChapterNumber = 14,
                DisplayNameZh = "定向错误与事件记录",
                DisplayNameEn = "Relevant Errors & Event Records",
                Status = CollectionItemStatus.Success,
                DataSource = "EventLog:System",
                StartedAtUtc = ts.ToUniversalTime(),
                EndedAtUtc = ts.ToUniversalTime().AddMilliseconds(15),
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                ExecutionState = "Completed",
                MatchedCount = 0
            })
        };

        var gen = new BilingualTxtReportGenerator();

        var zhBytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.ZhCn);
        var zhText = Encoding.UTF8.GetString(zhBytes, 3, zhBytes.Length - 3);
        Assert.Contains("扫描模式: Targeted", zhText);
        Assert.Contains("MatchedCount=0（查询成功，未检索到匹配事件，不代表事件未发生）", zhText);
        Assert.Contains(@"E:\WinDeviceInspector", zhText);
        Assert.Contains("EventLog:System", zhText);

        var enBytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs);
        var enText = Encoding.UTF8.GetString(enBytes, 3, enBytes.Length - 3);
        Assert.Contains("ScanMode: Targeted", enText);
        Assert.Contains("MatchedCount=0 (Query succeeded with 0 matching events; does not imply no event occurred)", enText);
        Assert.DoesNotContain("扫描模式", enText);
        Assert.DoesNotContain("未检索到匹配事件", enText);
        Assert.Contains(@"E:\WinDeviceInspector", enText);
        Assert.Contains("EventLog:System", enText);
    }

    [Fact]
    public void StageE_Full_Report_ZhCn_And_EnUs_Localize_All_Program_Labels_And_Preserve_Raw_Evidence()
    {
        var ts = new DateTimeOffset(2026, 12, 4, 18, 0, 0, 321, TimeSpan.FromHours(8));
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "STAGEE-PC",
            SoftwareVersion = "0.2.0-stageE-expanded",
            StartedAtLocal = ts,
            EndedAtLocal = ts.AddSeconds(1),
            TimeZoneId = "China Standard Time",
            UtcOffset = TimeSpan.FromHours(8),
            StartedAtUtc = ts.ToUniversalTime(),
            EndedAtUtc = ts.AddSeconds(1).ToUniversalTime(),
            Privilege = ExecutionPrivilegeLevel.Administrator,
            PortableRoot = @"F:\WDI",
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "gpu_info",
                    ChapterNumber = 3,
                    DisplayNameZh = "E01 显卡信息与驱动",
                    DisplayNameEn = "E01 GPU Information & Drivers",
                    Status = CollectionItemStatus.Success,
                    DataSource = "CIMv2",
                    StartedAtUtc = ts.ToUniversalTime(),
                    EndedAtUtc = ts.ToUniversalTime().AddMilliseconds(25),
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ExecutionState = "Completed",
                    ParsedData = new GpuSnapshotDto
                    {
                        PhysicalAdapterCount = 1,
                        VirtualAdapterCount = 0,
                        Adapters = ImmutableArray.Create(new GpuAdapterInfo
                        {
                            Name = "NVIDIA GeForce RTX 4070",
                            Manufacturer = "NVIDIA",
                            PnpDeviceId = @"PCI\VEN_10DE&DEV_2786",
                            PciVendorId = "10DE",
                            PciDeviceId = "2786",
                            DriverVersion = "32.0.15.6636",
                            IsVirtualAdapter = false,
                            AdapterTypeClassification = "PciHardwareAdapter"
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "power_battery",
                    ChapterNumber = 12,
                    DisplayNameZh = "电源管理",
                    DisplayNameEn = "Power Management",
                    Status = CollectionItemStatus.Success,
                    DataSource = "powrprof.dll",
                    StartedAtUtc = ts.ToUniversalTime(),
                    EndedAtUtc = ts.ToUniversalTime().AddMilliseconds(10),
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ExecutionState = "Completed",
                    ParsedData = new PowerAndBatterySnapshotDto
                    {
                        ActivePowerPlanName = "Balanced",
                        ActivePowerPlanGuid = "381B4222-F694-41F0-9685-FF5BB260DF2E",
                        PowerPlanStatus = "Active",
                        AcDcLineStatus = "ACOnline",
                        BatteryPresence = "NotPresent"
                    },
                    Notes = ImmutableArray.Create("NOTE:DESKTOP_NO_BATTERY", "NOTE:DESKTOP_PSU_UNREADABLE")
                },
                new ModuleExecutionResult
                {
                    ModuleId = "storage_disks",
                    ChapterNumber = 8,
                    DisplayNameZh = "存储设备与磁盘管理",
                    DisplayNameEn = "Storage & Disk Management",
                    Status = CollectionItemStatus.NotRun,
                    NotRunReason = NotRunReason.NotImplementedInCurrentVersion,
                    DataSource = "NotImplementedInStageE",
                    StartedAtUtc = ts.ToUniversalTime(),
                    EndedAtUtc = ts.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.Administrator,
                    ExecutionState = "NotImplementedInStageE",
                    Notes = ImmutableArray.Create("NOTE:NOT_IMPLEMENTED_STAGE_E"),
                    Errors = ImmutableArray.Create(new CollectionErrorDetail
                    {
                        DataSource = "TestErrSource",
                        ErrorCode = "RAW_ERR_CODE",
                        ExceptionType = "System.IO.IOException",
                        RawErrorMessage = "Exact raw error message must remain untranslated"
                    })
                })
        };

        var gen = new BilingualTxtReportGenerator();

        // ZhCn check: localized status/labels, raw values untouched
        var zhBytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.ZhCn);
        Assert.True(zhBytes.Length > 3 && zhBytes[0] == 0xEF && zhBytes[1] == 0xBB && zhBytes[2] == 0xBF);
        var zhText = Encoding.UTF8.GetString(zhBytes, 3, zhBytes.Length - 3);
        Assert.Contains("[03] GPU 信息", zhText);
        Assert.Contains("[12] 电源管理", zhText);
        Assert.Contains("未执行/跳过", zhText);
        Assert.Contains("BatteryPresence=NotPresent", zhText);
        Assert.Contains("ERROR [RAW_ERR_CODE]", zhText);
        Assert.Contains("Exact raw error message must remain untranslated", zhText);
        Assert.DoesNotContain("| GPU Information", zhText);
        Assert.DoesNotContain("| End of Report", zhText);
        Assert.Contains("NVIDIA GeForce RTX 4070", zhText);

        // EnUs check: English labels, zero Chinese label leakage, raw values untouched
        var enBytes = gen.GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs);
        Assert.True(enBytes.Length > 3 && enBytes[0] == 0xEF && enBytes[1] == 0xBB && enBytes[2] == 0xBF);
        var enText = Encoding.UTF8.GetString(enBytes, 3, enBytes.Length - 3);
        Assert.Contains("[03] GPU Information", enText);
        Assert.Contains("[12] Power Management", enText);
        Assert.Contains("NotRun/Skipped", enText);
        Assert.Contains("NotPresent", enText);
        Assert.Contains("ERROR [RAW_ERR_CODE]", enText);
        Assert.Contains("Exact raw error message must remain untranslated", enText);
        Assert.DoesNotContain("电源管理", enText);
        Assert.DoesNotContain("未执行", enText);
        Assert.DoesNotContain("报告结束", enText);
        Assert.Contains("NVIDIA GeForce RTX 4070", enText);
    }
}
