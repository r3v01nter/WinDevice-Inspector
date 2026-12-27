using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class SecurityAndRedactionAuditTests
{
    private static void CreateJunction(string linkPath, string targetDir)
    {
        using var proc = Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c mklink /J \"{linkPath}\" \"{targetDir}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        Assert.NotNull(proc);
        proc!.WaitForExit(10000);
        Assert.True(proc.ExitCode == 0 && Directory.Exists(linkPath),
            $"Failed to create NTFS junction '{linkPath}' -> '{targetDir}'. Exit={proc.ExitCode}");
    }

    [Fact]
    public async Task PortableReportStore_BlocksNtfsJunctionReportsDir_AndLeavesExternalSentinelUntouched()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_junc_rep_{Guid.NewGuid():N}");
        var external = Path.Combine(Path.GetTempPath(), $"wdi_junc_ext_{Guid.NewGuid():N}");
        var reportsLink = Path.Combine(root, "Reports");
        var sentinel = Path.Combine(external, "sentinel.txt");
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(external);
            await File.WriteAllTextAsync(sentinel, "EXTERNAL_SENTINEL_V132", Encoding.UTF8);
            var shaBefore = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sentinel)));

            CreateJunction(reportsLink, external);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = reportsLink,
                SourceDescription = "UnitTest"
            };
            string? capturedReason = null;
            var res = await store.SaveReportAsync(
                paths,
                "WDI_FullScan_JuncTest.txt",
                Encoding.UTF8.GetBytes("MUST_NOT_ESCAPE"),
                (reason, _) =>
                {
                    capturedReason = reason;
                    return Task.FromResult<string?>(null);
                },
                CancellationToken.None);

            Assert.False(res.Succeeded);
            Assert.NotNull(capturedReason);
            Assert.Contains("SecurityRejected", capturedReason, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(external, "WDI_FullScan_JuncTest.txt")));
            Assert.Empty(Directory.GetFiles(external, "*.tmp"));

            var shaAfter = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sentinel)));
            Assert.Equal(shaBefore, shaAfter);
        }
        finally
        {
            if (Directory.Exists(reportsLink)) Directory.Delete(reportsLink, recursive: false);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(external)) Directory.Delete(external, recursive: true);
        }
    }

    [Fact]
    public async Task PortableReportStore_BlocksNtfsJunctionShareableSubdir_AndLeavesExternalDirClean()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_junc_sh_root_{Guid.NewGuid():N}");
        var reportsDir = Path.Combine(root, "Reports");
        var external = Path.Combine(Path.GetTempPath(), $"wdi_junc_sh_ext_{Guid.NewGuid():N}");
        var shareLink = Path.Combine(reportsDir, "Shareable");
        try
        {
            Directory.CreateDirectory(reportsDir);
            Directory.CreateDirectory(external);
            CreateJunction(shareLink, external);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = shareLink,
                SourceDescription = "UnitTest"
            };
            var res = await store.SaveReportAsync(
                paths,
                "SHAREABLE_JuncTest.txt",
                Encoding.UTF8.GetBytes("SHAREABLE_MUST_NOT_ESCAPE"),
                (_, _) => Task.FromResult<string?>(null),
                CancellationToken.None);

            Assert.False(res.Succeeded);
            Assert.Contains("SecurityRejected", res.FailureReason ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(external));
        }
        finally
        {
            if (Directory.Exists(shareLink)) Directory.Delete(shareLink, recursive: false);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(external)) Directory.Delete(external, recursive: true);
        }
    }

    [Fact]
    public async Task PortableReportStore_RejectsReportsDirectoryEscapingPortableRoot()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_esc_root_{Guid.NewGuid():N}");
        var outside = Path.Combine(Path.GetTempPath(), $"wdi_esc_out_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(outside);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = outside,
                SourceDescription = "UnitTest"
            };
            var res = await store.SaveReportAsync(
                paths,
                "escape.txt",
                Encoding.UTF8.GetBytes("NOPE"),
                (_, _) => Task.FromResult<string?>(null),
                CancellationToken.None);

            Assert.False(res.Succeeded);
            Assert.Contains("escapes PortableRoot", res.FailureReason ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(outside));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public void ReportRedactionService_RedactsProxyCreds_UserFields_ForwardPaths_ExtendedSerials_Ssid_AndPortableRoot_WhileKeepingIpv6Locked()
    {
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "AUDIT-HOST-01",
            SoftwareVersion = "v1.3.2",
            StartedAtLocal = DateTimeOffset.UtcNow,
            EndedAtLocal = DateTimeOffset.UtcNow,
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = DateTimeOffset.UtcNow,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"D:\SecretVendor\FieldKit",
            ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
        };

        var payload = new StringBuilder();
        payload.AppendLine("Computer Name: AUDIT-HOST-01");
        payload.AppendLine(@"PortableRoot: D:\SecretVendor\FieldKit");
        payload.AppendLine("AltPath=C:/Users/JordanDoe/AppData/Local/Tool/cfg.ini");
        payload.AppendLine("UserName: JordanDoe | Owner=OpsLead42 | Account=SYSTEM");
        payload.AppendLine("Proxy=http://proxyUser:s3cr3tPass@198.51.100.77:8080");
        payload.AppendLine("Socks=socks5://tokUser:p@ss99@proxy.example:1080");
        payload.AppendLine("S/N: SN-EXTRA-5566 | ServiceTag=TAG-7788 | BoardSerial=BSN-9900 | SerialNumber=N/A");
        payload.AppendLine(@"Dev=BTHENUM\DEV_AABBCCDDEEFF\8&12345678&0&BLUETOOTHDEVICE_AABBCCDDEEFF");
        payload.AppendLine("WLAN SSID=CorpOffice-5G | BSSID=AA:BB:CC:DD:EE:FF");
        payload.AppendLine("WLAN: SSID=SpaceNet BSSID=11:22:33:44:55:66 PHY=802.11ax");
        payload.AppendLine("DriverVersion: 15.6.5.199 | Loop=127.0.0.1 | Bind=0.0.0.0 | Auth=Bearer tok987654");
        payload.AppendLine(@"Path=C:\Users\JordanDoe\dir; Name=KeepMeVisible | Share=\\filesrv\Team Share\secret.txt | HashDev=\\?\SWD#MMDEVAPI#{0.0.0.00000000}.{11111111-2222-3333-4444-555555555555}#{e6327cad}");
        payload.AppendLine("用户名: 张三测试 | 硬盘序列号: DISK-ZH-9988");
        payload.AppendLine("EmptyField= | Mixed=中文测试 Value_123 | IPv6=2001:db8::cafe");
        payload.AppendLine("LongCustom=" + new string('X', 2048));

        var rawBytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(payload.ToString().Replace("\n", "\r\n")))
            .ToArray();
        var rawBefore = Convert.ToHexString(SHA256.HashData(rawBytes));

        var res = new ReportRedactionService().CreateShareableRedactedCopy(
            rawBytes,
            snap,
            new RedactionPolicy { AllowIpv6AutoRedaction = true });

        Assert.Equal(rawBefore, Convert.ToHexString(SHA256.HashData(rawBytes)));
        Assert.False(res.Ipv6AutoRedactionEnabled);

        var txt = Encoding.UTF8.GetString(res.RedactedUtf8BomCrlfBytes, 3, res.RedactedUtf8BomCrlfBytes.Length - 3);
        Assert.DoesNotContain("AUDIT-HOST-01", txt);
        Assert.DoesNotContain("SecretVendor", txt);
        Assert.DoesNotContain("JordanDoe", txt);
        Assert.DoesNotContain("OpsLead42", txt);
        Assert.DoesNotContain("s3cr3tPass", txt);
        Assert.DoesNotContain("proxyUser", txt);
        Assert.DoesNotContain("p@ss99", txt);
        Assert.DoesNotContain("tokUser", txt);
        Assert.DoesNotContain("tok987654", txt);
        Assert.DoesNotContain("198.51.100.77", txt);
        Assert.DoesNotContain("SN-EXTRA-5566", txt);
        Assert.DoesNotContain("TAG-7788", txt);
        Assert.DoesNotContain("BSN-9900", txt);
        Assert.DoesNotContain("DISK-ZH-9988", txt);
        Assert.DoesNotContain("张三测试", txt);
        Assert.DoesNotContain("Team Share", txt);
        Assert.DoesNotContain("11111111-2222-3333-4444-555555555555", txt);
        Assert.DoesNotContain("8&12345678&0&BLUETOOTHDEVICE_AABBCCDDEEFF", txt);
        Assert.DoesNotContain("CorpOffice-5G", txt);
        Assert.DoesNotContain("SpaceNet", txt);
        Assert.DoesNotContain("11:22:33:44:55:66", txt);
        Assert.DoesNotContain("AA:BB:CC:DD:EE:FF", txt);

        // Preserved invariants
        Assert.Contains("BSSID=<REDACTED_MAC> PHY=802.11ax", txt);
        Assert.Contains("DriverVersion: 15.6.5.199", txt);
        Assert.Contains("Loop=127.0.0.1", txt);
        Assert.Contains("Name=KeepMeVisible", txt);
        Assert.Contains("Account=SYSTEM", txt);
        Assert.Contains("SerialNumber=N/A", txt);
        Assert.Contains("中文测试 Value_123", txt);
        Assert.Contains("2001:db8::cafe", txt);
        Assert.Contains("<REDACTED_CRED>@", txt);
        Assert.Contains("<REDACTED_USER>", txt);
        Assert.Contains("<REDACTED_SSID>", txt);
        Assert.Contains("[SHAREABLE COPY NOTICE", txt);
    }

    [Fact]
    public void BilingualReport_AlwaysEmitsFixed15Chapters()
    {
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ScanMode = ScanMode.Full,
            ComputerName = "CH15-TEST",
            SoftwareVersion = "v1.3.2",
            StartedAtLocal = DateTimeOffset.UtcNow,
            EndedAtLocal = DateTimeOffset.UtcNow,
            TimeZoneId = "UTC",
            UtcOffset = TimeSpan.Zero,
            StartedAtUtc = DateTimeOffset.UtcNow,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            PortableRoot = @"E:\WDI",
            ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
        };

        var bytes = new BilingualTxtReportGenerator().GenerateUtf8BomCrlfBytes(snap, ReportLanguage.BilingualZhEn);
        var text = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        for (int ch = 1; ch <= 15; ch++)
        {
            Assert.Contains($"[{ch:D2}]", text);
        }
    }

    [Fact]
    public async Task PortableReportStore_FallbackPath_BlocksJunctionTargetDir_AndPreservesExternalSentinel()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_fbj_root_{Guid.NewGuid():N}");
        var blockedPrimary = Path.Combine(root, "Reports"); // Regular file occupying Reports dir -> triggers fallback
        var external = Path.Combine(Path.GetTempPath(), $"wdi_fbj_ext_{Guid.NewGuid():N}");
        var fbLink = Path.Combine(root, "FallbackJunction");
        var sentinel = Path.Combine(external, "sentinel.txt");
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(external);
            await File.WriteAllTextAsync(blockedPrimary, "block_primary", Encoding.UTF8);
            await File.WriteAllTextAsync(sentinel, "FALLBACK_SENTINEL_UNTOUCHED", Encoding.UTF8);
            var shaBefore = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sentinel)));

            CreateJunction(fbLink, external);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = blockedPrimary,
                SourceDescription = "UnitTest"
            };

            var res = await store.SaveReportAsync(
                paths,
                "WDI_Fallback_Junc.txt",
                Encoding.UTF8.GetBytes("MUST_NOT_WRITE_THROUGH_FALLBACK_JUNCTION"),
                (_, name) => Task.FromResult<string?>(Path.Combine(fbLink, name)),
                CancellationToken.None);

            Assert.False(res.Succeeded);
            Assert.Contains("SecurityRejected", res.FailureReason ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.False(File.Exists(Path.Combine(external, "WDI_Fallback_Junc.txt")));
            Assert.Empty(Directory.GetFiles(external, "*.tmp"));

            var shaAfter = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(sentinel)));
            Assert.Equal(shaBefore, shaAfter);
        }
        finally
        {
            if (Directory.Exists(fbLink)) Directory.Delete(fbLink, recursive: false);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(external)) Directory.Delete(external, recursive: true);
        }
    }

    [Fact]
    public async Task PortableReportStore_FallbackCallback_PassesFailureReasonFirst_AndFileNameSecond()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_cb_root_{Guid.NewGuid():N}");
        var blockedPrimary = Path.Combine(root, "Reports");
        try
        {
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(blockedPrimary, "block_primary", Encoding.UTF8);

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = blockedPrimary,
                SourceDescription = "UnitTest"
            };

            string? arg1FailureReason = null;
            string? arg2FileName = null;
            const string expectedName = "WDI_Expected_Name.txt";

            await store.SaveReportAsync(
                paths,
                expectedName,
                Encoding.UTF8.GetBytes("test"),
                (reason, fileName) =>
                {
                    arg1FailureReason = reason;
                    arg2FileName = fileName;
                    return Task.FromResult<string?>(null);
                },
                CancellationToken.None);

            Assert.False(string.IsNullOrWhiteSpace(arg1FailureReason));
            Assert.NotEqual(expectedName, arg1FailureReason);
            Assert.Equal(expectedName, arg2FileName);
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PortableReportStore_FallbackPath_SameNameCollision_PreservesExistingFile_AndWritesDistinctFile()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_fbc_root_{Guid.NewGuid():N}");
        var blockedPrimary = Path.Combine(root, "Reports"); // Regular file occupying Reports dir -> triggers fallback
        var fallbackDir = Path.Combine(root, "FallbackExplicit");
        const string fileName = "WDI_Fallback_Collision.txt";
        var existingPath = Path.Combine(fallbackDir, fileName);
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(fallbackDir);
            await File.WriteAllTextAsync(blockedPrimary, "block_primary", Encoding.UTF8);
            await File.WriteAllTextAsync(existingPath, "EXISTING_FALLBACK_FILE_DO_NOT_OVERWRITE", Encoding.UTF8);
            var existingShaBefore = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(existingPath)));

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = blockedPrimary,
                SourceDescription = "UnitTest"
            };

            var newPayload = Encoding.UTF8.GetBytes("NEW_FALLBACK_REPORT_PAYLOAD");
            var res = await store.SaveReportAsync(
                paths,
                fileName,
                newPayload,
                (_, name) => Task.FromResult<string?>(Path.Combine(fallbackDir, name)),
                CancellationToken.None);

            Assert.True(res.Succeeded, $"Expected fallback save with collision rename to succeed, got: {res.FailureReason}");
            Assert.True(res.UsedFallbackLocation);
            Assert.True(res.RenamedDueToCollision);
            Assert.False(string.IsNullOrWhiteSpace(res.SavedFilePath));
            Assert.NotEqual(
                Path.GetFullPath(existingPath),
                Path.GetFullPath(res.SavedFilePath!),
                StringComparer.OrdinalIgnoreCase);
            Assert.True(File.Exists(res.SavedFilePath!));
            Assert.Equal(newPayload, await File.ReadAllBytesAsync(res.SavedFilePath!));

            var existingShaAfter = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(existingPath)));
            Assert.Equal(existingShaBefore, existingShaAfter);
            Assert.Empty(Directory.GetFiles(fallbackDir, "*.tmp"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PortableReportStore_FallbackPath_BlocksTargetFileSymlink_AndLeavesExternalTargetUntouched()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wdi_fbs_root_{Guid.NewGuid():N}");
        var blockedPrimary = Path.Combine(root, "Reports"); // Regular file occupying Reports dir -> triggers fallback
        var fallbackDir = Path.Combine(root, "FallbackExplicit");
        var externalDir = Path.Combine(Path.GetTempPath(), $"wdi_fbs_ext_{Guid.NewGuid():N}");
        const string fileName = "WDI_Fallback_SymlinkTarget.txt";
        var externalTarget = Path.Combine(externalDir, "external_secret.txt");
        var targetLink = Path.Combine(fallbackDir, fileName);
        try
        {
            Directory.CreateDirectory(root);
            Directory.CreateDirectory(fallbackDir);
            Directory.CreateDirectory(externalDir);
            await File.WriteAllTextAsync(blockedPrimary, "block_primary", Encoding.UTF8);
            await File.WriteAllTextAsync(externalTarget, "EXTERNAL_SYMLINK_TARGET_UNTOUCHED", Encoding.UTF8);
            var targetShaBefore = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(externalTarget)));

            string? symlinkError = null;
            bool symlinkCreated = false;
            try
            {
                File.CreateSymbolicLink(targetLink, externalTarget);
                symlinkCreated = File.Exists(targetLink) &&
                                 (File.GetAttributes(targetLink) & FileAttributes.ReparsePoint) != 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                symlinkError = $"{ex.GetType().Name}: {ex.Message}";
            }

            Assert.True(
                symlinkCreated,
                $"NOT VERIFIED: Failed to create NTFS file symlink precondition (requires Administrator privileges or Windows Developer Mode). {symlinkError}");

            var store = new PortableReportStore();
            var paths = new PortablePathInfo
            {
                PortableRoot = root,
                ReportsDirectory = blockedPrimary,
                SourceDescription = "UnitTest"
            };

            var res = await store.SaveReportAsync(
                paths,
                fileName,
                Encoding.UTF8.GetBytes("MUST_NOT_WRITE_THROUGH_FILE_SYMLINK"),
                (_, name) => Task.FromResult<string?>(Path.Combine(fallbackDir, name)),
                CancellationToken.None);

            Assert.False(res.Succeeded);
            Assert.Contains("SecurityRejected", res.FailureReason ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(Directory.GetFiles(fallbackDir, "*.tmp"));

            var targetShaAfter = Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(externalTarget)));
            Assert.Equal(targetShaBefore, targetShaAfter);
        }
        finally
        {
            if (File.Exists(targetLink)) File.Delete(targetLink);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            if (Directory.Exists(externalDir)) Directory.Delete(externalDir, recursive: true);
        }
    }
}
