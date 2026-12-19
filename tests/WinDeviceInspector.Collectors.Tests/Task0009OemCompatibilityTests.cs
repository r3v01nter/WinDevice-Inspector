using WinDeviceInspector.Collectors.Events;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Collectors.WindowsSystem;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Task0009OemCompatibilityTests
{
    [Fact]
    public void FormatPcieLinkSummary_DecodesCorrectPidsWithoutFalseGen8OrDowngrade()
    {
        // RTX 4060 Laptop GPU Gen4 x8: curSpeed=4, curWidth=8, maxSpeed=4, maxWidth=8
        Assert.Equal("PCIe Gen4 x8 (Max Gen4 x8)", NativeCfgMgr32Client.FormatPcieLinkSummary(4, 8, 4, 8));
        // Genuine link downgrade (e.g., idle or slot cap)
        Assert.Equal("PCIe Gen1 x16 (Max Gen4 x16) [Downgraded]", NativeCfgMgr32Client.FormatPcieLinkSummary(1, 16, 4, 16));
        Assert.Equal("PCIe Gen4 x8 (Max Gen4 x16) [Downgraded]", NativeCfgMgr32Client.FormatPcieLinkSummary(4, 8, 4, 16));
        Assert.Null(NativeCfgMgr32Client.FormatPcieLinkSummary(null, null, null, null));
    }

    [Theory]
    [InlineData("6", "FAT32")]
    [InlineData("14", "NTFS")]
    [InlineData("15", "ReFS")]
    [InlineData("0", "Unknown")]
    [InlineData("4", "FAT")]
    [InlineData("5", "FAT16")]
    [InlineData("32768", "CSVFS_NTFS")]
    [InlineData("32769", "CSVFS_ReFS")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void MapFileSystemType_MapsNumericMsftVolumeEnums(string? raw, string? expected)
    {
        Assert.Equal(expected, NativeStorageQueryClient.MapFileSystemType(raw));
    }

    [Fact]
    public void ParseReportWerLines_MatchesSemanticSignaturesAcrossEnglishChineseAndKernelEvents()
    {
        var appCrashEn = CrashAndDumpProbe.ParseReportWerLines(
        [
            "EventType=APPCRASH",
            "AppName=ExampleApp.exe",
            "Sig[0].Name=Application Name",
            "Sig[0].Value=ExampleApp.exe",
            "Sig[3].Name=Fault Module Name",
            "Sig[3].Value=ntdll.dll",
            "Sig[6].Name=Exception Code",
            "Sig[6].Value=c0000005"
        ]);
        Assert.Equal("ExampleApp.exe", appCrashEn.AppName);
        Assert.Equal("ntdll.dll", appCrashEn.FaultModule);
        Assert.Equal("c0000005", appCrashEn.ExceptionCode);

        var appCrashZh = CrashAndDumpProbe.ParseReportWerLines(
        [
            "EventType=BEX64",
            "Sig[0].Name=应用名称",
            "Sig[0].Value=Sample.exe",
            "Sig[3].Name=故障模块名称",
            "Sig[3].Value=ucrtbase.dll",
            "Sig[6].Name=异常代码",
            "Sig[6].Value=c0000409"
        ]);
        Assert.Equal("Sample.exe", appCrashZh.AppName);
        Assert.Equal("ucrtbase.dll", appCrashZh.FaultModule);
        Assert.Equal("c0000409", appCrashZh.ExceptionCode);

        var liveKernel = CrashAndDumpProbe.ParseReportWerLines(
        [
            "EventType=LiveKernelEvent",
            "FriendlyEventName=Hardware error",
            "Sig[0].Name=Code",
            "Sig[0].Value=117"
        ]);
        Assert.Contains("LiveKernelEvent", liveKernel.AppName);
        Assert.Equal("0x117", liveKernel.ExceptionCode);

        var bsodAlreadyHex = CrashAndDumpProbe.ParseReportWerLines(
        [
            "EventType=BlueScreen",
            "Sig[0].Name=BugCheck",
            "Sig[0].Value=0x0000009F"
        ]);
        Assert.Equal("0x0000009F", bsodAlreadyHex.ExceptionCode);
    }

    [Fact]
    public void ParseWerFolderNameFallback_ExtractsTypeAndCodeFromFolderPrefix()
    {
        var k = CrashAndDumpProbe.ParseWerFolderNameFallback("Kernel_117_abc123");
        Assert.Contains("LiveKernelEvent", k.AppName);
        Assert.Equal("0x117", k.ExceptionCode);

        var kHex = CrashAndDumpProbe.ParseWerFolderNameFallback("BlueScreen_0x9f_xyz");
        Assert.Contains("BlueScreen", kHex.AppName);
        Assert.Equal("0x9f", kHex.ExceptionCode);

        var app = CrashAndDumpProbe.ParseWerFolderNameFallback("AppCrash_ArmouryCrate.Use_deadbeef");
        Assert.Equal("ArmouryCrate.Use (from folder name)", app.AppName);
        Assert.Null(app.ExceptionCode);
    }

    [Theory]
    [InlineData("Windows 10 Home China", "22621", "Windows 11 Home China (Registry: Windows 10 Home China)")]
    [InlineData("Windows 10 Pro", "26300", "Windows 11 Pro (Registry: Windows 10 Pro)")]
    [InlineData("Windows 10 Home", "19045", "Windows 10 Home")]
    [InlineData("Windows 11 Pro", "22631", "Windows 11 Pro")]
    [InlineData("Microsoft Windows 7 Ultimate", "7601", "Microsoft Windows 7 Ultimate")]
    public void NormalizeOsProductName_CorrectsWin11RegistryLabelWithoutHidingRawValue(string? prod, string? build, string? expected)
    {
        Assert.Equal(expected, NativeWindowsSystemQueryClient.NormalizeOsProductName(prod, build));
    }
}
