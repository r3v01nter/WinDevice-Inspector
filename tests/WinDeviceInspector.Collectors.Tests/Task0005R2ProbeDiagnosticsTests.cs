using WinDeviceInspector.Collectors.Events;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Task0005R2ProbeDiagnosticsTests
{
    [Fact]
    public void RuntimeEnvironmentScanner_ResolveDate_Distinguishes_Registry_FileRef_And_DirRef()
    {
        var tmpDir = Path.Combine(Path.GetTempPath(), "wdi_rt_date_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpDir);
        var tmpFile = Path.Combine(tmpDir, "tool.dll");
        File.WriteAllText(tmpFile, "x");
        try
        {
            var (dReg, sReg) = RuntimeEnvironmentScanner.ResolveDate("20251112", tmpDir, tmpFile);
            Assert.Equal("2025-11-12", dReg);
            Assert.Equal("Registry:InstallDate", sReg);

            var (dFile, sFile) = RuntimeEnvironmentScanner.ResolveDate(null, tmpDir, tmpFile);
            Assert.NotNull(dFile);
            Assert.Equal("FileLastWriteTime (Reference)", sFile);

            var (dDir, sDir) = RuntimeEnvironmentScanner.ResolveDate(null, tmpDir, null);
            Assert.NotNull(dDir);
            Assert.Equal("DirLastWriteTime (Reference)", sDir);
        }
        finally
        {
            if (Directory.Exists(tmpDir)) Directory.Delete(tmpDir, recursive: true);
        }
    }

    [Fact]
    public void RuntimeEnvironmentScanner_Propagates_Cancellation_And_Captures_Errors()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.Throws<OperationCanceledException>(() =>
            RuntimeEnvironmentScanner.ScanPathToolchains(@"C:\Windows\System32", _ => { }, [], cts.Token));

        var errors = new List<CollectionErrorDetail>();
        var deniedDir = Path.Combine(Path.GetTempPath(), "wdi_rt_deny_" + Guid.NewGuid().ToString("N"));
        var sharedPackDir = Path.Combine(deniedDir, "dotnet", "shared", "Microsoft.NETCore.App");
        Directory.CreateDirectory(sharedPackDir);
        var di = new DirectoryInfo(sharedPackDir);
        var sec = di.GetAccessControl();
        var rule = new System.Security.AccessControl.FileSystemAccessRule(
            System.Security.Principal.WindowsIdentity.GetCurrent().User!,
            System.Security.AccessControl.FileSystemRights.ListDirectory,
            System.Security.AccessControl.AccessControlType.Deny);
        sec.AddAccessRule(rule);
        di.SetAccessControl(sec);
        try
        {
            RuntimeEnvironmentScanner.ScanDotNetDirectory(deniedDir, "x64", _ => { }, errors, CancellationToken.None);
            Assert.NotEmpty(errors);
            Assert.Equal("PermissionDenied", errors[0].ErrorCode);
        }
        finally
        {
            try
            {
                sec.RemoveAccessRule(rule);
                di.SetAccessControl(sec);
                Directory.Delete(deniedDir, recursive: true);
            }
            catch { }
        }
    }

    [Fact]
    public void CrashAndDumpProbe_Distinguishes_NotFound_From_Success_And_Parses_Dumps_And_Wer()
    {
        var tmpRoot = Path.Combine(Path.GetTempPath(), "wdi_crash_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmpRoot);
        try
        {
            // Missing dirs -> NotFound (never falsely Success)
            var mdMissing = CrashAndDumpProbe.QueryMinidumps(tmpRoot);
            Assert.Equal(CollectionItemStatus.NotFound, mdMissing.Status);
            Assert.Empty(mdMissing.Items);

            var werMissing = CrashAndDumpProbe.QueryWerCrashes(tmpRoot);
            Assert.Equal(CollectionItemStatus.NotFound, werMissing.Status);
            Assert.Empty(werMissing.Items);

            // Present dump & WER -> Success with parsed metadata
            var minidumpDir = Path.Combine(tmpRoot, "Minidump");
            Directory.CreateDirectory(minidumpDir);
            File.WriteAllBytes(Path.Combine(minidumpDir, "120826-1000-01.dmp"), [1, 2, 3, 4]);

            var mdFound = CrashAndDumpProbe.QueryMinidumps(tmpRoot);
            Assert.Equal(CollectionItemStatus.Success, mdFound.Status);
            Assert.Single(mdFound.Items);
            Assert.Equal("120826-1000-01.dmp", mdFound.Items[0].FileName);

            var werDir = Path.Combine(tmpRoot, "Microsoft", "Windows", "WER", "ReportArchive", "AppCrash_demo.exe_abc");
            Directory.CreateDirectory(werDir);
            File.WriteAllText(Path.Combine(werDir, "Report.wer"), "AppName=demo.exe\r\nSig[3].Value=fault.dll\r\nSig[6].Value=c0000005\r\n");

            var werFound = CrashAndDumpProbe.QueryWerCrashes(tmpRoot);
            Assert.Equal(CollectionItemStatus.Success, werFound.Status);
            Assert.Single(werFound.Items);
            Assert.Equal("demo.exe", werFound.Items[0].AppName);
            Assert.Equal("fault.dll", werFound.Items[0].FaultModule);
            Assert.Equal("c0000005", werFound.Items[0].ExceptionCode);
        }
        finally
        {
            if (Directory.Exists(tmpRoot)) Directory.Delete(tmpRoot, recursive: true);
        }
    }

    [Fact]
    public void SystemHealthAndStartupProbe_Detects_PathConflicts_And_PendingReboot_Status()
    {
        var dirA = Path.Combine(Path.GetTempPath(), "wdi_pathA_" + Guid.NewGuid().ToString("N"));
        var dirB = Path.Combine(Path.GetTempPath(), "wdi_pathB_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dirA);
        Directory.CreateDirectory(dirB);
        try
        {
            File.WriteAllText(Path.Combine(dirA, "python.exe"), "");
            File.WriteAllText(Path.Combine(dirB, "python.exe"), "");

            var errors = new List<CollectionErrorDetail>();
            var conflicts = SystemHealthAndStartupProbe.QueryPathConflicts($"{dirA};{dirB}", errors);
            Assert.Single(conflicts);
            Assert.Equal("python.exe", conflicts[0].ToolName);
            Assert.StartsWith(dirA, conflicts[0].EffectivePath, StringComparison.OrdinalIgnoreCase);
            Assert.Single(conflicts[0].ShadowedPaths);

            var rebootErrors = new List<CollectionErrorDetail>();
            var reboot = SystemHealthAndStartupProbe.QueryPendingReboot(rebootErrors);
            Assert.True(reboot.Status is CollectionItemStatus.Success or CollectionItemStatus.Partial or CollectionItemStatus.PermissionDenied);

            var cfg = new NativeCfgMgr32Client();
            Assert.Null(cfg.GetPcieLinkSummary("USB\\VID_0000&PID_0000\\1"));
        }
        finally
        {
            if (Directory.Exists(dirA)) Directory.Delete(dirA, recursive: true);
            if (Directory.Exists(dirB)) Directory.Delete(dirB, recursive: true);
        }
    }
}
