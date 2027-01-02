using WinDeviceInspector.App.Startup;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class CliOptionsParserTests
{
    [Fact]
    public void TryParse_HandlesHelpFormatTierModulesLangRedactedQuiet()
    {
        Assert.True(CliOptionsParser.TryParse(["--help"], out var helpOpts, out var err), err);
        Assert.True(helpOpts!.ShowHelp);

        Assert.True(CliOptionsParser.TryParse(
            ["--scan-and-exit", @"C:\Out", "--format", "both", "--tier", "fast", "--modules", "basic_system_hardware,gpu_info", "--lang", "en", "--redacted", "--quiet", "--skip-usb-smart"],
            out var opts, out err), err);
        Assert.True(opts!.IsScanAndExit);
        Assert.Equal(@"C:\Out", opts.OutputDirectory);
        Assert.Equal(CliOutputFormat.Both, opts.Format);
        Assert.Equal(ScanMode.Fast, opts.TierMode);
        Assert.Equal(ReportLanguage.EnUs, opts.Language);
        Assert.True(opts.Redacted);
        Assert.True(opts.Quiet);
        Assert.True(opts.SkipUsbSmart);
        Assert.Equal(2, opts.ModuleIds!.Count);
    }

    [Fact]
    public void TryParse_RejectsUnknownFlagAndBadFormat()
    {
        Assert.False(CliOptionsParser.TryParse(["--nonexistent-flag"], out _, out var err1));
        Assert.Contains("Unknown CLI argument", err1);

        Assert.False(CliOptionsParser.TryParse(["--format", "xml"], out _, out var err2));
        Assert.Contains("Invalid --format", err2);
    }

    [Fact]
    public void ComputeExitCode_Follows0_2_3_1Contract()
    {
        static DiagnosticScanSnapshot Snap(params CollectionItemStatus[] statuses)
        {
            var now = DateTimeOffset.UtcNow;
            var mods = statuses.Select((s, i) => new ModuleExecutionResult
            {
                ModuleId = $"m{i}",
                ChapterNumber = i + 1,
                DisplayNameZh = "M",
                DisplayNameEn = "M",
                Status = s,
                DataSource = "Test",
                StartedAtUtc = now,
                EndedAtUtc = now,
                Privilege = ExecutionPrivilegeLevel.StandardUser
            }).ToArray();
            return new DiagnosticScanSnapshot
            {
                ScanId = Guid.NewGuid(),
                ScanMode = ScanMode.Full,
                ComputerName = "H",
                SoftwareVersion = "v1.3.3-dev",
                StartedAtLocal = now,
                EndedAtLocal = now,
                TimeZoneId = "UTC",
                UtcOffset = TimeSpan.Zero,
                StartedAtUtc = now,
                EndedAtUtc = now,
                Privilege = ExecutionPrivilegeLevel.StandardUser,
                PortableRoot = @"C:\W",
                ModuleResults = [.. mods]
            };
        }

        Assert.Equal(0, CliOptionsParser.ComputeExitCode(Snap(CollectionItemStatus.Success, CollectionItemStatus.NotRun)));
        Assert.Equal(2, CliOptionsParser.ComputeExitCode(Snap(CollectionItemStatus.Success, CollectionItemStatus.Partial)));
        Assert.Equal(3, CliOptionsParser.ComputeExitCode(Snap(CollectionItemStatus.Success, CollectionItemStatus.PermissionDenied)));
        Assert.Equal(1, CliOptionsParser.ComputeExitCode(Snap(CollectionItemStatus.Success, CollectionItemStatus.Failed)));
    }
}
