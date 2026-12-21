using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0009ReportFormattingTests
{
    [Theory]
    [InlineData("20261215085345.689455-300", "2026-12-15 08:53:45 (-05:00)")]
    [InlineData("20261215085345.689455+480", "2026-12-15 08:53:45 (+08:00)")]
    [InlineData("20230310000000.000000+000", "2023-03-10")]
    [InlineData("20060621000000.******+***", "2006-06-21")]
    [InlineData("2026-12-15", "2026-12-15")]
    [InlineData("123456789012345", "123456789012345")]
    [InlineData(null, null)]
    public void FormatDmtfDate_ConvertsValidCimDatesAndLeavesNonDmtfUntouched(string? raw, string? expected)
    {
        Assert.Equal(expected, BilingualTxtReportGenerator.FormatDmtfDate(raw));
    }

    [Fact]
    public void Report_FormatsOemEdgeCasesAndEmitsHonestFieldCompletenessGaps()
    {
        var now = new DateTimeOffset(2026, 12, 19, 10, 0, 0, TimeSpan.FromHours(8));
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "SYNTHETIC-OEM",
            SoftwareVersion = "1.2.0-rc6",
            StartedAtLocal = now,
            EndedAtLocal = now.AddSeconds(2),
            TimeZoneId = "UTC+8",
            UtcOffset = TimeSpan.FromHours(8),
            StartedAtUtc = now.ToUniversalTime(),
            EndedAtUtc = now.AddSeconds(2).ToUniversalTime(),
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"E:\WDI",
            ModuleResults = ImmutableArray.Create(
                new ModuleExecutionResult
                {
                    ModuleId = "storage_smart",
                    ChapterNumber = 8,
                    DisplayNameZh = "存储",
                    DisplayNameEn = "Storage",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new StorageSnapshotDto
                    {
                        PhysicalDisks = ImmutableArray.Create(new PhysicalDiskInfo { DiskNumber = 0, FriendlyName = "RAID NVMe" }),
                        Volumes = ImmutableArray.Create(new StorageVolumeInfo
                        {
                            DriveLetter = null,
                            VolumePath = @"\\?\Volume{00000000-0000-0000-0000-000000000001}\",
                            FileSystemType = "FAT32",
                            IsDirty = null
                        }),
                        BitLockerVolumes = ImmutableArray.Create(new BitLockerVolumeStatus
                        {
                            DriveLetterOrPath = "*",
                            QueryStatus = CollectionItemStatus.Unsupported,
                            ProtectionStatus = "NotAvailable",
                            Note = "Home edition"
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "display_monitors",
                    ChapterNumber = 9,
                    DisplayNameZh = "显示器",
                    DisplayNameEn = "Display",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new DisplaySnapshotDto
                    {
                        ConnectedCount = 1,
                        Displays = ImmutableArray.Create(
                            new MonitorDisplayInfo { MonitorFriendlyName = "Panel", IsConnected = true, CurrentWidthPx = 1920, CurrentHeightPx = 1080, RefreshRateHz = 144, ScalePercent = null },
                            new MonitorDisplayInfo { MonitorFriendlyName = "Unplugged", IsConnected = false, ScalePercent = null })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "audio_devices",
                    ChapterNumber = 9,
                    DisplayNameZh = "音频",
                    DisplayNameEn = "Audio",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new AudioSnapshotDto
                    {
                        Endpoints = ImmutableArray.Create(new AudioEndpointInfo
                        {
                            EndpointId = "ep-1",
                            Direction = "Render",
                            FriendlyName = "Headset",
                            EndpointState = "Active",
                            IsDefaultCommunicationsPlayback = true,
                            IsDefaultCommunicationsRecording = true,
                            SampleRateHz = 48000,
                            BitsPerSample = 24,
                            Channels = 2,
                            ConnectionBusType = "USB"
                        })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "network_connections",
                    ChapterNumber = 10,
                    DisplayNameZh = "网络",
                    DisplayNameEn = "Network",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new NetworkSnapshotDto
                    {
                        Adapters = ImmutableArray.Create(new NetworkAdapterInfo
                        {
                            InterfaceIndex = 1,
                            Name = "Wi-Fi",
                            Mtu = -1,
                            DriverVersion = "1.0",
                            DriverDateRaw = "20240115000000.000000+000"
                        })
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
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new PowerAndBatterySnapshotDto
                    {
                        Batteries = ImmutableArray.Create(new BatteryUnitInfo { Name = "BAT0" })
                    }
                },
                new ModuleExecutionResult
                {
                    ModuleId = "windows_security",
                    ChapterNumber = 13,
                    DisplayNameZh = "安全",
                    DisplayNameEn = "Security",
                    Status = CollectionItemStatus.Success,
                    DataSource = "Test",
                    StartedAtUtc = now.ToUniversalTime(),
                    EndedAtUtc = now.ToUniversalTime(),
                    Privilege = ExecutionPrivilegeLevel.StandardUser,
                    ParsedData = new WindowsSecuritySnapshotDto { HvciQueryStatus = CollectionItemStatus.Unavailable }
                })
        };

        var bytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.EnUs);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("Drive=(NoLetter) \\\\?\\Volume{00000000-0000-0000-0000-000000000001}\\", text);
        Assert.Contains("Scale=[NotAvailable]", text);
        Assert.DoesNotContain("Scale=%", text);
        Assert.Contains("DefaultComm=Play+Rec", text);
        Assert.Contains("Format=48000Hz/24bit/2ch Bus=USB", text);
        Assert.Contains("MTU=N/A", text);
        Assert.DoesNotContain("MTU=-1", text);
        Assert.Contains("Date=2024-01-15", text);
        Assert.Contains("[FieldCompleteness]", text);
        Assert.Contains("Ch08:SMART", text);
        Assert.Contains("Ch08:VolumeDirtyBit", text);
        Assert.Contains("Ch08:BitLocker", text);
        Assert.Contains("Ch09:DisplayScale%", text);
        Assert.Contains("Ch12:BatteryCapacityMwh", text);
        Assert.Contains("Ch13:HVCI(Unavailable)", text);
    }
}
