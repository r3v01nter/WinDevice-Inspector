using System.Collections.Immutable;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class StorageDisplayHelperTests
{
    [Fact]
    public void FormatHostTransferSummary_PrefersGbThenFallsBackToRawAttr()
    {
        var attrs = ImmutableArray.Create(
            new SmartAttributeEntry { IdHex = "F1", Name = "Total LBAs Written", RawValueText = "167,641,495,336 LBA" },
            new SmartAttributeEntry { IdHex = "F2", Name = "Total LBAs Read", RawValueText = "4,101,989,957,592" });

        Assert.Equal("512 GB", MainViewModel.FormatHostTransferSummary(512.3, attrs, "F2", isEnglish: false));
        Assert.Equal("107.33 TB", MainViewModel.FormatHostTransferSummary(107325.8, attrs, "F2", isEnglish: false));
        Assert.Equal("1.50 PB", MainViewModel.FormatHostTransferSummary(1_500_000.0, attrs, "F2", isEnglish: false));
        Assert.Equal("2.00 EB", MainViewModel.FormatHostTransferSummary(2_000_000_000.0, attrs, "F2", isEnglish: false));
        Assert.Equal("167,641,495,336 LBA", MainViewModel.FormatHostTransferSummary(null, attrs, "F1", isEnglish: false));
        Assert.Equal("4,101,989,957,592 (原始)", MainViewModel.FormatHostTransferSummary(null, attrs, "F2", isEnglish: false));
        Assert.Equal("4,101,989,957,592 (raw)", MainViewModel.FormatHostTransferSummary(null, attrs, "F2", isEnglish: true));
        Assert.Equal("-", MainViewModel.FormatHostTransferSummary(null, ImmutableArray<SmartAttributeEntry>.Empty, "F2", isEnglish: false));
    }

    [Fact]
    public void ResolveSmartDotKind_AndToolTip_MapStatesHonestly()
    {
        Assert.Equal("Normal", MainViewModel.ResolveSmartDotKind("Normal"));
        Assert.Equal("Normal", MainViewModel.ResolveSmartDotKind("Healthy"));
        Assert.Equal("Warning", MainViewModel.ResolveSmartDotKind("Warning"));
        Assert.Equal("Warning", MainViewModel.ResolveSmartDotKind("Critical"));
        Assert.Equal("Caution", MainViewModel.ResolveSmartDotKind("Caution"));
        Assert.Equal("Unknown", MainViewModel.ResolveSmartDotKind(""));
        Assert.Equal("Unknown", MainViewModel.ResolveSmartDotKind(null));

        Assert.Contains("正常", MainViewModel.BuildSmartDotToolTip("Normal", "应为 0", isEnglish: false));
        Assert.Contains("异常告警", MainViewModel.BuildSmartDotToolTip("Warning", "≥ 60 °C 偏高", isEnglish: false));
        Assert.Contains("未知", MainViewModel.BuildSmartDotToolTip("Unknown", "仅参考", isEnglish: false));
        Assert.Contains("Normal", MainViewModel.BuildSmartDotToolTip("Normal", "Should be 0", isEnglish: true));
    }

    [Fact]
    public void StorageLocalizationAndCapacityHelpers_WorkCleanly()
    {
        Assert.Equal("5.90 TB (5899.2 GB)", MainViewModel.FormatDiskCapacityDisplay(5_899_155_148_800UL));
        Assert.Equal("512.0 GB", MainViewModel.FormatDiskCapacityDisplay(512_000_000_000UL));
        Assert.Contains("已通过 USB/SCSI SAT", MainViewModel.FormatSmartLimitationNote("ATA S.M.A.R.T. via USB/SCSI SAT Pass-Through. Missing fields enriched via SCSI LOG SENSE.", isEnglish: false));
        Assert.Contains("跳过外接 USB", MainViewModel.FormatSmartLimitationNote("PhysicalDrive1: Skipped USB SMART pass-through per user setting.", isEnglish: false));
        Assert.Contains("30–60", MainViewModel.FormatSmartReferenceValue("C1", "Load/Unload Cycle", "USB", isEnglish: false));
        Assert.Contains("logical sector", MainViewModel.FormatSmartReferenceValue("F2", "Total LBAs Read", "USB", isEnglish: true));
    }
}
