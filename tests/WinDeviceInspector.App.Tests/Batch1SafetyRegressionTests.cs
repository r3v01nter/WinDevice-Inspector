using System.Collections.Immutable;
using System.Diagnostics;
using System.IO;
using WinDeviceInspector.App.ViewModels;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.App.Tests;

public sealed class Batch1SafetyRegressionTests
{
    private static string ResolveAppDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "WinDeviceInspector.App");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Could not locate src/WinDeviceInspector.App.");
    }

    private static DiagnosticScanSnapshot BuildSnapshot(string computerName) => new()
    {
        ScanId = Guid.NewGuid(),
        ScanMode = ScanMode.Full,
        ComputerName = computerName,
        SoftwareVersion = "v1.3.2-test",
        StartedAtLocal = new DateTimeOffset(2027, 1, 2, 14, 30, 0, TimeSpan.FromHours(8)),
        EndedAtLocal = new DateTimeOffset(2027, 1, 2, 14, 30, 5, TimeSpan.FromHours(8)),
        TimeZoneId = "UTC",
        UtcOffset = TimeSpan.FromHours(8),
        StartedAtUtc = DateTimeOffset.UtcNow,
        EndedAtUtc = DateTimeOffset.UtcNow.AddSeconds(5),
        Privilege = ExecutionPrivilegeLevel.StandardUser,
        PortableRoot = @"C:\PortableTest",
        ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
    };

    [Fact]
    public void B1_MainWindowCallbacks_UseDispatcherInvokeAsync_AndHonorCancellation()
    {
        var code = File.ReadAllText(Path.Combine(ResolveAppDirectory(), "Views", "MainWindow.xaml.cs"));
        Assert.Contains("Dispatcher.InvokeAsync", code);
        Assert.Contains("RunOnUiThreadAsync", code);
        Assert.Contains("cancellationToken.ThrowIfCancellationRequested()", code);

        // Extract method bodies to ensure ConfirmScanAsync, ConfirmDialogAsync, PromptFallbackPathAsync all route through RunOnUiThreadAsync
        Assert.Matches(@"ConfirmScanAsync\([^)]*\)\s*\{\s*return RunOnUiThreadAsync\(", code);
        Assert.Matches(@"ConfirmDialogAsync\([^)]*\)\s*\{\s*return RunOnUiThreadAsync\(", code);
        Assert.Matches(@"PromptFallbackPathAsync\([^)]*\)\s*\{\s*return RunOnUiThreadAsync<string\?>\(", code);
    }

    [Theory]
    [InlineData("payload.exe")]
    [InlineData("run.bat")]
    [InlineData("script.cmd")]
    [InlineData("macro.ps1")]
    [InlineData("shortcut.lnk")]
    public void B2_OpenValidator_RejectsExecutableAndShortcutExtensions_InsideReports(string fileName)
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_b2_" + Guid.NewGuid().ToString("N"));
        var reports = Path.Combine(root, "Reports");
        Directory.CreateDirectory(reports);
        try
        {
            var badFile = Path.Combine(reports, fileName);
            File.WriteAllText(badFile, "synthetic payload");

            var okRel = MainViewModel.TryValidateSafeTxtReportToOpen(
                Path.Combine("Reports", fileName), root, requireInsideRoot: true, out _, out var relReason);
            Assert.False(okRel);
            Assert.Contains(".txt", relReason, StringComparison.OrdinalIgnoreCase);

            var okAbs = MainViewModel.TryValidateSafeTxtReportToOpen(
                badFile, root, requireInsideRoot: false, out _, out var absReason);
            Assert.False(okAbs);
            Assert.Contains(".txt", absReason, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void B2_OpenValidator_AcceptsValidTxt_AndRejectsOutsideReportsOrTraversal()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_b2_ok_" + Guid.NewGuid().ToString("N"));
        var reports = Path.Combine(root, "Reports");
        var cfg = Path.Combine(root, ".wdi_config");
        Directory.CreateDirectory(reports);
        Directory.CreateDirectory(cfg);
        try
        {
            var goodTxt = Path.Combine(reports, "scan.txt");
            var cfgTxt = Path.Combine(cfg, "notes.txt");
            File.WriteAllText(goodTxt, "valid");
            File.WriteAllText(cfgTxt, "not a report");

            Assert.True(MainViewModel.TryValidateSafeTxtReportToOpen(@"Reports\scan.txt", root, requireInsideRoot: true, out var safe, out _));
            Assert.Equal(Path.GetFullPath(goodTxt), safe);

            Assert.False(MainViewModel.TryValidateSafeTxtReportToOpen(@".wdi_config\notes.txt", root, requireInsideRoot: true, out _, out _));
            Assert.False(MainViewModel.TryValidateSafeTxtReportToOpen(@"..\outside.txt", root, requireInsideRoot: true, out _, out _));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void B3_CustomReportsDir_RejectsOutsideRootAndNtfsJunction_AllowsInRoot()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_b3_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "OutsideDir");
        var junction = Path.Combine(root, "ReportsJunction");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        bool juncCreated = TryCreateJunction(junction, outside);
        Assert.True(juncCreated, "Failed to create NTFS junction for B3 test.");

        try
        {
            // Outside PortableRoot must be rejected immediately
            Assert.False(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, outside, createIfMissing: true, out _, out var outErr));
            Assert.Contains("PortableRoot", outErr, StringComparison.OrdinalIgnoreCase);

            // Junction inside PortableRoot pointing outside must be rejected
            Assert.False(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, junction, createIfMissing: true, out _, out _));

            // Valid subdirectory inside PortableRoot must succeed
            var validSub = Path.Combine(root, "CustomReports");
            Assert.True(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, validSub, createIfMissing: true, out var safeDir, out _));
            Assert.Equal(Path.GetFullPath(validSub), safeDir);
            Assert.True(Directory.Exists(validSub));
        }
        finally
        {
            try { if (Directory.Exists(junction)) Directory.Delete(junction, recursive: false); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void B4_And_B8_Filenames_ExcludeHostname_AndLabelUnredactedCopiesExplicitly()
    {
        var snap = BuildSnapshot("HOST-SECRET-99");
        var rawHuman = MainViewModel.BuildHumanReportFileName(snap, ReportLanguage.BilingualZhEn);
        Assert.DoesNotContain("HOST-SECRET-99", rawHuman, StringComparison.OrdinalIgnoreCase);

        var allOff = new RedactionPolicy
        {
            RedactHostname = false,
            RedactUsernameAndPaths = false,
            RedactSerialNumbers = false,
            RedactMacAddresses = false,
            RedactIpv4Addresses = false,
            RedactPnpUniqueInstances = false
        };
        Assert.Equal(6, MainViewModel.BuildDisabledRedactionItems(allOff, isEnglish: true).Count);
        var unredactedName = MainViewModel.BuildExportedCopyFileName(snap, ReportLanguage.BilingualZhEn, allOff);
        Assert.StartsWith("UNREDACTED_", unredactedName);
        Assert.DoesNotContain("HOST-SECRET-99", unredactedName, StringComparison.OrdinalIgnoreCase);

        var defaultOn = new RedactionPolicy();
        Assert.Empty(MainViewModel.BuildDisabledRedactionItems(defaultOn, isEnglish: true));
        var shareName = MainViewModel.BuildExportedCopyFileName(snap, ReportLanguage.BilingualZhEn, defaultOn);
        Assert.StartsWith("SHAREABLE_", shareName);
        Assert.DoesNotContain("HOST-SECRET-99", shareName, StringComparison.OrdinalIgnoreCase);

        // Verify ShareableSavedWindow and EnableUnredactedAgentModeAsync wiring
        var shareWinCs = File.ReadAllText(Path.Combine(ResolveAppDirectory(), "Views", "ShareableSavedWindow.xaml.cs"));
        Assert.Contains("isUnredactedCopy", shareWinCs);
        Assert.Contains("disabledToggleCount", shareWinCs);
        Assert.Contains("UNREDACTED", shareWinCs);
        Assert.Contains("IsSafeTextFileToOpen", shareWinCs);

        var vmCs = File.ReadAllText(Path.Combine(ResolveAppDirectory(), "ViewModels", "MainViewModel.cs"));
        var idx = vmCs.IndexOf("public async Task EnableUnredactedAgentModeAsync()", StringComparison.Ordinal);
        Assert.True(idx >= 0);
        var methodBody = vmCs[idx..vmCs.IndexOf("public void RestoreDefaultRedaction()", idx, StringComparison.Ordinal)];
        Assert.Contains("_confirmDialog", methodBody);
        Assert.Contains("_unredactedSessionOnly = true", methodBody);
        Assert.DoesNotContain("SaveSettings()", methodBody);
    }

    [Fact]
    public void T0_B3_B2_B4_PathResolution_AbsoluteSystemTools_AndTieredPrefixes()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_t0_app_" + Guid.NewGuid().ToString("N"));
        var customDir = Path.Combine(root, "CustomReports");
        Directory.CreateDirectory(customDir);
        try
        {
            // Relative path must resolve against PortableRoot, not CWD
            Assert.True(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, "CustomReports", createIfMissing: false, out var relResolved, out _));
            Assert.Equal(Path.GetFullPath(customDir), relResolved);

            // Missing non-reserved leaf dir inside PortableRoot is preserved on reload
            var futureDir = Path.Combine(root, "FutureReports");
            Assert.True(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, futureDir, createIfMissing: false, out var futureResolved, out _));
            Assert.Equal(Path.GetFullPath(futureDir), futureResolved);

            // Root itself and internal config/history dirs are forbidden
            Assert.False(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, root, createIfMissing: false, out _, out _));
            Assert.False(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, ".wdi_config", createIfMissing: false, out _, out _));
            Assert.False(MainViewModel.TryResolveSafeReportsDirectoryInsideRoot(root, ".wdi_history", createIfMissing: false, out _, out _));

            // Opening TXT inside CustomReports succeeds when custom reportsDirectory is supplied
            var customTxt = Path.Combine(customDir, "scan.txt");
            File.WriteAllText(customTxt, "ok");
            Assert.True(MainViewModel.TryValidateSafeTxtReportToOpen(@"CustomReports\scan.txt", root, requireInsideRoot: true, out var safeCustomTxt, out _, customDir));
            Assert.Equal(Path.GetFullPath(customTxt), safeCustomTxt);

            // Partial redaction prefix (1..5 disabled) must NOT masquerade as SHAREABLE_
            var snap = BuildSnapshot("HOST-XYZ");
            var partial = new RedactionPolicy { RedactHostname = false };
            Assert.StartsWith("PARTIAL_REDACTED_", MainViewModel.BuildExportedCopyFileName(snap, ReportLanguage.BilingualZhEn, partial));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }

        // B2: no bare explorer.exe / ncpa.cpl ShellExecute launches
        var vmCs = File.ReadAllText(Path.Combine(ResolveAppDirectory(), "ViewModels", "MainViewModel.cs"));
        var mwCs = File.ReadAllText(Path.Combine(ResolveAppDirectory(), "Views", "MainWindow.xaml.cs"));
        Assert.DoesNotContain("FileName = \"explorer.exe\"", vmCs);
        Assert.Contains("Environment.SpecialFolder.Windows", vmCs);
        Assert.DoesNotContain("OpenSystemUriOrTool(\"ncpa.cpl\")", mwCs);
        Assert.Contains("Environment.SpecialFolder.System", mwCs);
        Assert.Contains("control.exe", mwCs);
        Assert.Contains("bool guardUnredacted", vmCs);
        Assert.Contains("Path.IsPathRooted(winDir)", vmCs);
        Assert.Contains("Path.IsPathRooted(sysDir)", mwCs);
        Assert.Contains("_lastShareableDisabledCount", vmCs);
        Assert.Contains("Dispatcher.HasShutdownStarted", mwCs);
        Assert.Contains("ShowCancelableConfirmDialog", mwCs);
        Assert.Contains("OnShareableExportCompleted", mwCs);
    }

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
}
