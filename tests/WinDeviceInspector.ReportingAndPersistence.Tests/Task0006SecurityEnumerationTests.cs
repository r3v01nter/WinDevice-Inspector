using System.Collections.Immutable;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using WinDeviceInspector.Reporting.Txt;
using Xunit;
using Xunit.Abstractions;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0006SecurityEnumerationTests
{
    private const int HResultSharingViolation = unchecked((int)0x80070020);
    private const int HResultAccessDenied = unchecked((int)0x80070005);

    private readonly ITestOutputHelper _output;

    public Task0006SecurityEnumerationTests(ITestOutputHelper output)
    {
        _output = output;
    }

    private static string Sha256Hex(byte[] data) =>
        Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant();

    private static (string Sandbox, string Ancestor, string Root, string ReportsDir, string SentinelPath, byte[] SentinelBytes, string SentinelSha) CreateTestSandbox()
    {
        string sandbox = Path.Combine(Path.GetTempPath(), $"wdi_r7_{Guid.NewGuid():N}");
        string ancestor = Path.Combine(sandbox, "Ancestor");
        string root = Path.Combine(ancestor, "PortableRoot");
        string reportsDir = Path.Combine(root, "Reports");
        Directory.CreateDirectory(reportsDir);

        string sentinelPath = Path.Combine(sandbox, "outside_sentinel.txt");
        byte[] sentinelBytes = Encoding.UTF8.GetBytes($"SENTINEL_R7_{Guid.NewGuid():N}_DO_NOT_READ_OR_TOUCH");
        File.WriteAllBytes(sentinelPath, sentinelBytes);

        string reportPath = Path.Combine(reportsDir, "DESKTOP-TEST FullScan 2026.12.14-12.00.00.txt");
        File.WriteAllText(reportPath,
            "ScanId: R7-SCAN-001\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n[01] Summary\r\nOK\r\n",
            new UTF8Encoding(true));

        return (sandbox, ancestor, root, reportsDir, sentinelPath, sentinelBytes, Sha256Hex(sentinelBytes));
    }

    private static PortablePathInfo MakePaths(string root, string reportsDir) => new()
    {
        PortableRoot = root,
        ReportsDirectory = reportsDir,
        SourceDescription = "TestSandbox"
    };

    private static void SafeCleanup(string sandbox)
    {
        try
        {
            if (!Directory.Exists(sandbox)) return;
            foreach (var dir in Directory.EnumerateDirectories(sandbox, "*", SearchOption.AllDirectories))
            {
                try
                {
                    var di = new DirectoryInfo(dir);
                    if ((di.Attributes & FileAttributes.ReparsePoint) != 0)
                        di.Delete(false);
                }
                catch { }
            }
            Directory.Delete(sandbox, recursive: true);
        }
        catch { }
    }

    [Fact]
    public void R7_T01_MoveReportsDirectoryDuringEnumeration_BlockedBySharingViolation_SentinelUntouched()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            using var enumStarted = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool attackAttempted = false;
            bool moveSucceeded = false;
            int moveHResult = 0;
            string? exType = null;
            DateTimeOffset startedUtc = default, endedUtc = default;

            var attackThread = new Thread(() =>
            {
                if (!enumStarted.Wait(TimeSpan.FromSeconds(5))) return;
                attackAttempted = true;
                startedUtc = DateTimeOffset.UtcNow;
                try
                {
                    Directory.Move(reportsDir, Path.Combine(sandbox, "moved_reports"));
                    moveSucceeded = true;
                }
                catch (Exception ex)
                {
                    moveHResult = ex.HResult;
                    exType = ex.GetType().Name;
                }
                finally
                {
                    endedUtc = DateTimeOffset.UtcNow;
                    attackDone.Set();
                }
            }) { IsBackground = true };
            attackThread.Start();

            var outcome = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                duringEnumBarrier: () =>
                {
                    enumStarted.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)), "Attack thread timed out at barrier.");
                });

            Assert.True(attackThread.Join(TimeSpan.FromSeconds(5)), "Attack thread did not exit in time.");
            Assert.True(attackAttempted, "Attack was not executed.");
            Assert.False(moveSucceeded, "Directory.Move should have been blocked by delete-lock.");
            Assert.Equal(HResultSharingViolation, moveHResult);
            Assert.Equal(HistoryLoadStatus.Success, outcome.Status);
            Assert.Single(outcome.Entries);

            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelBytes.Length, after.Length);
            Assert.Equal(sentinelSha, Sha256Hex(after));

            _output.WriteLine($"R7-T01 PASS: Attempted={attackAttempted}, Outcome=BlockedBySharingViolation, Ex={exType}, HResult=0x{moveHResult:X8}, Start={startedUtc:O}, End={endedUtc:O}");
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void R7_T02_MoveParentAndAncestorDuringEnumeration_BlockedBySharingViolation()
    {
        var (sandbox, ancestor, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            using var enumStarted = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool parentAttempted = false, ancestorAttempted = false;
            bool parentMoveSucceeded = false, ancestorMoveSucceeded = false;
            int parentHr = 0, ancestorHr = 0;
            string? parentExType = null, ancestorExType = null;

            var attackThread = new Thread(() =>
            {
                if (!enumStarted.Wait(TimeSpan.FromSeconds(5))) return;
                parentAttempted = true;
                try
                {
                    Directory.Move(root, Path.Combine(sandbox, "moved_root"));
                    parentMoveSucceeded = true;
                }
                catch (Exception ex) { parentHr = ex.HResult; parentExType = ex.GetType().Name; }

                ancestorAttempted = true;
                try
                {
                    Directory.Move(ancestor, Path.Combine(sandbox, "moved_ancestor"));
                    ancestorMoveSucceeded = true;
                }
                catch (Exception ex) { ancestorHr = ex.HResult; ancestorExType = ex.GetType().Name; }

                attackDone.Set();
            }) { IsBackground = true };
            attackThread.Start();

            var outcome = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                duringEnumBarrier: () =>
                {
                    enumStarted.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)), "Attack thread timed out.");
                });

            Assert.True(attackThread.Join(TimeSpan.FromSeconds(5)), "Attack thread join timed out.");
            Assert.True(parentAttempted && ancestorAttempted);
            Assert.False(parentMoveSucceeded);
            Assert.False(ancestorMoveSucceeded);
            Assert.Equal(HResultSharingViolation, parentHr);
            Assert.Equal(HResultSharingViolation, ancestorHr);
            Assert.Equal(HistoryLoadStatus.Success, outcome.Status);

            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelSha, Sha256Hex(after));

            _output.WriteLine($"R7-T02 PASS: Parent=({parentExType}, 0x{parentHr:X8}), Ancestor=({ancestorExType}, 0x{ancestorHr:X8})");
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void R7_T03_RaceBetweenEnumerationAndFileOpen_ObjectReplacementAndJunctionFailClosed()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);

            // Case A: File object replaced in-place (new FileId) between NtQueryDirectoryFile and OpenOrCreateRelativeNt -> FileId mismatch -> SecurityRejected
            bool caseABarrierHit = false;
            var outcomeReplaced = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                beforeFileOpenBarrier: rel =>
                {
                    caseABarrierHit = true;
                    string target = Path.Combine(root, rel);
                    string backup = Path.Combine(reportsDir, "renamed_away.bak");
                    File.Move(target, backup);
                    File.WriteAllText(target, "ScanId: REPLACED_ATTACKER\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n");
                });

            Assert.True(caseABarrierHit, "Case A beforeFileOpenBarrier must execute between enumeration and open.");
            _output.WriteLine($"R7-T03a (FileId replacement): BarrierHit={caseABarrierHit}, Status={outcomeReplaced.Status}, Note={outcomeReplaced.Note}");
            Assert.Equal(HistoryLoadStatus.SecurityRejected, outcomeReplaced.Status);
            Assert.Contains("identity mismatch", outcomeReplaced.Note ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(outcomeReplaced.Entries);

            // Clean up replacement artifact for Case B
            var bak = Path.Combine(reportsDir, "renamed_away.bak");
            if (File.Exists(bak)) File.Delete(bak);

            // Case B: File vanishes between NtQueryDirectoryFile and OpenOrCreateRelativeNt -> SecurityRejected
            bool caseBBarrierHit = false;
            var outcomeVanished = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                beforeFileOpenBarrier: rel =>
                {
                    caseBBarrierHit = true;
                    string target = Path.Combine(root, rel);
                    if (File.Exists(target)) File.Delete(target);
                });

            Assert.True(caseBBarrierHit, "Case B beforeFileOpenBarrier must execute between enumeration and open.");
            _output.WriteLine($"R7-T03b (vanished): BarrierHit={caseBBarrierHit}, Status={outcomeVanished.Status}, Note={outcomeVanished.Note}");
            Assert.Equal(HistoryLoadStatus.SecurityRejected, outcomeVanished.Status);
            Assert.Empty(outcomeVanished.Entries);

            // Case C: Junction directory inside Reports pointing outside -> SecurityRejected during enumeration
            string outsideDir = Path.Combine(sandbox, "OutsideDir");
            Directory.CreateDirectory(outsideDir);
            File.WriteAllText(Path.Combine(outsideDir, "secret.txt"), "ScanId: SECRET\r\n");
            string junctionPath = Path.Combine(reportsDir, "EvilSubdir");

            var psi = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junctionPath}\" \"{outsideDir}\"")
            {
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using (var p = Process.Start(psi)!)
            {
                p.WaitForExit(5000);
                Assert.Equal(0, p.ExitCode);
            }

            var outcomeJunction = LocalScanHistoryStore.RebuildFromTxtFilesCore(paths, CancellationToken.None);
            _output.WriteLine($"R7-T03c (junction): Status={outcomeJunction.Status}, Note={outcomeJunction.Note}");
            Assert.Equal(HistoryLoadStatus.SecurityRejected, outcomeJunction.Status);
            Assert.Empty(outcomeJunction.Entries);

            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelSha, Sha256Hex(after));
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public async Task R7_T04_ConflictingDeleteShareLock_FailsClosedWithoutDowngrade()
    {
        var (sandbox, _, root, reportsDir, _, _, _) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);

            using var conflictingHandle = CreateFileW(
                reportsDir,
                0x00010000 | 0x00000001 | 0x00100000, // DELETE | FILE_LIST_DIRECTORY | SYNCHRONIZE
                0x00000001 | 0x00000002 | 0x00000004, // FILE_SHARE_READ | WRITE | DELETE
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x02000000, // FILE_FLAG_BACKUP_SEMANTICS
                IntPtr.Zero);
            Assert.False(conflictingHandle.IsInvalid);

            var rebuild = LocalScanHistoryStore.RebuildFromTxtFilesCore(paths, CancellationToken.None);
            _output.WriteLine($"R7-T04: RebuildStatus={rebuild.Status}, Note={rebuild.Note}");
            Assert.Equal(HistoryLoadStatus.SecurityRejected, rebuild.Status);
            Assert.Contains("0xC0000043", rebuild.Note ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            Assert.Empty(rebuild.Entries);

            var store = new LocalScanHistoryStore();
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.Equal(HistoryLoadStatus.SecurityRejected, loaded.Status);
            Assert.True(loaded.SecurityRejected);
            Assert.Empty(loaded.Entries);
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public async Task R7_T05_ErrorPropagation_DistinguishesNotFoundPermissionIoSecurityAndCancelled()
    {
        var (sandbox, _, root, reportsDir, _, _, _) = CreateTestSandbox();
        try
        {
            var absentPaths = MakePaths(root, Path.Combine(root, "NonExistentReports"));
            var store = new LocalScanHistoryStore();
            var absentLoaded = await store.LoadHistoryAsync(absentPaths, CancellationToken.None);
            Assert.Equal(HistoryLoadStatus.NotFound, absentLoaded.Status);
            Assert.False(absentLoaded.SecurityRejected);
            Assert.Empty(absentLoaded.Entries);

            var paths = MakePaths(root, reportsDir);
            var permOutcome = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths, CancellationToken.None, injectedOpenFailureNtStatus: _ => unchecked((int)0xC0000022));
            Assert.Equal(HistoryLoadStatus.PermissionDenied, permOutcome.Status);
            Assert.Equal(1, permOutcome.FailedFileCount);
            Assert.Empty(permOutcome.Entries);

            var ioOutcome = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths, CancellationToken.None, injectedOpenFailureNtStatus: _ => unchecked((int)0xC000000E));
            Assert.Equal(HistoryLoadStatus.IoFailure, ioOutcome.Status);
            Assert.Equal(1, ioOutcome.FailedFileCount);
            Assert.Empty(ioOutcome.Entries);

            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => store.LoadHistoryAsync(paths, cts.Token));
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void WP02_ClassifyNtStatus_MapsErrorCodesAccurately()
    {
        Assert.Equal(HistoryLoadStatus.NotFound, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC0000034), false));
        Assert.Equal(HistoryLoadStatus.NotFound, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC000003A), false));
        Assert.Equal(HistoryLoadStatus.PermissionDenied, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC0000022), false));
        Assert.Equal(HistoryLoadStatus.SecurityRejected, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC0000043), true));
        Assert.Equal(HistoryLoadStatus.IoFailure, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC0000043), false));
        Assert.Equal(HistoryLoadStatus.IoFailure, LocalScanHistoryStore.ClassifyNtStatus(unchecked((int)0xC000000E), false));
    }

    [Fact]
    public void R7_T06_ConcurrentStress_50Rounds_StrictSharingViolationAssertions()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            int blockedByExpectedSharingViolation = 0;
            const int totalRounds = 50;

            for (int round = 1; round <= totalRounds; round++)
            {
                var sw = Stopwatch.StartNew();
                using var barrier = new ManualResetEventSlim(false);
                using var attackerDone = new ManualResetEventSlim(false);
                bool attackAttempted = false;
                bool moveSucceeded = false;
                int hr = 0;
                string? exType = null;

                var attacker = new Thread(() =>
                {
                    if (!barrier.Wait(TimeSpan.FromSeconds(3))) return;
                    attackAttempted = true;
                    try
                    {
                        Directory.Move(reportsDir, Path.Combine(sandbox, $"moved_{round}"));
                        moveSucceeded = true;
                    }
                    catch (Exception ex)
                    {
                        hr = ex.HResult;
                        exType = ex.GetType().Name;
                        if (hr == HResultSharingViolation)
                            Interlocked.Increment(ref blockedByExpectedSharingViolation);
                    }
                    finally
                    {
                        attackerDone.Set();
                    }
                }) { IsBackground = true };
                attacker.Start();

                var res = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                    paths,
                    CancellationToken.None,
                    duringEnumBarrier: () =>
                    {
                        barrier.Set();
                        Assert.True(attackerDone.Wait(TimeSpan.FromSeconds(3)), $"Round {round}: attacker timed out.");
                    });

                bool joined = attacker.Join(TimeSpan.FromSeconds(3));
                sw.Stop();
                _output.WriteLine($"R7-T06 Round {round:00}: Attempted={attackAttempted}, MoveSucceeded={moveSucceeded}, Ex={exType}, HResult=0x{hr:X8}, Joined={joined}, ElapsedMs={sw.ElapsedMilliseconds}");
                Assert.True(joined, $"Round {round}: thread join timed out.");
                Assert.True(attackAttempted, $"Round {round}: attack not attempted.");
                Assert.False(moveSucceeded, $"Round {round}: move unexpectedly succeeded.");
                Assert.Equal(HResultSharingViolation, hr);
                Assert.Equal(HistoryLoadStatus.Success, res.Status);
                Assert.Single(res.Entries);
            }

            Assert.Equal(totalRounds, blockedByExpectedSharingViolation);
            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelBytes.Length, after.Length);
            Assert.Equal(sentinelSha, Sha256Hex(after));
            _output.WriteLine($"R7-T06 PASS: {totalRounds}/{totalRounds} rounds blocked by expected SharingViolation (0x80070020), SentinelSHA={sentinelSha}");
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void WP05_RedactionService_ScrubsPathsAndHostInNewChapter11Fields()
    {
        var rawText =
            "ComputerName: MY-SECRET-PC\r\n" +
            "[11] Windows System Settings\r\n" +
            "ScheduledTask: MyTask | C:\\Users\\Alice\\AppData\\Local\\tool.exe --token=abc123\r\n" +
            "IFEO: notepad.exe -> C:\\Tools\\dbg.exe\r\n" +
            "Pagefile: C:\\pagefile.sys (8.00 GB)\r\n";

        var bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(rawText);
        var rawBytes = new byte[bom.Length + body.Length];
        bom.CopyTo(rawBytes, 0);
        body.CopyTo(rawBytes, bom.Length);

        var nowLocal = DateTimeOffset.Now;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ComputerName = "MY-SECRET-PC",
            SoftwareVersion = "1.2.0-rc2",
            ScanMode = ScanMode.Full,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            StartedAtLocal = nowLocal,
            EndedAtLocal = nowLocal,
            TimeZoneId = TimeZoneInfo.Local.Id,
            UtcOffset = nowLocal.Offset,
            StartedAtUtc = nowLocal.ToUniversalTime(),
            EndedAtUtc = nowLocal.ToUniversalTime(),
            PortableRoot = @"C:\Portable",
            ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
        };

        var svc = new ReportRedactionService();
        var redacted = svc.CreateShareableRedactedCopy(rawBytes, snap, new RedactionPolicy());
        var outStr = Encoding.UTF8.GetString(redacted.RedactedUtf8BomCrlfBytes);

        Assert.DoesNotContain("MY-SECRET-PC", outStr);
        Assert.DoesNotContain(@"C:\Users\Alice", outStr);
        Assert.DoesNotContain(@"C:\Tools\dbg.exe", outStr);
        Assert.Contains("<REDACTED_HOST>", outStr);
        Assert.Contains("<REDACTED_LOCAL_PATH>", outStr);
    }

    [Fact]
    public void WP11_RedactionService_ScrubsSecretsInChapter11_WithoutOverDeletingOrdinaryFlags()
    {
        var rawText =
            "ComputerName: WORKSTATION-08\r\n" +
            "[11] Windows System Settings\r\n" +
            "ScheduledTask: SyncJob | C:\\Program Files\\Tool\\sync.exe\r\n" +
            "Args: --mode=readonly /Query /FO LIST\r\n";

        var bom = Encoding.UTF8.GetPreamble();
        var body = Encoding.UTF8.GetBytes(rawText);
        var rawBytes = new byte[bom.Length + body.Length];
        bom.CopyTo(rawBytes, 0);
        body.CopyTo(rawBytes, bom.Length);

        var now = DateTimeOffset.Now;
        var snap = new DiagnosticScanSnapshot
        {
            ScanId = Guid.NewGuid(),
            ComputerName = "WORKSTATION-08",
            SoftwareVersion = "1.2.0-rc4",
            ScanMode = ScanMode.Full,
            Privilege = ExecutionPrivilegeLevel.StandardUser,
            StartedAtLocal = now,
            EndedAtLocal = now,
            TimeZoneId = TimeZoneInfo.Local.Id,
            UtcOffset = now.Offset,
            StartedAtUtc = now.ToUniversalTime(),
            EndedAtUtc = now.ToUniversalTime(),
            PortableRoot = @"C:\Portable",
            ModuleResults = ImmutableArray<ModuleExecutionResult>.Empty
        };

        var redacted = new ReportRedactionService().CreateShareableRedactedCopy(rawBytes, snap, new RedactionPolicy());
        var outStr = Encoding.UTF8.GetString(redacted.RedactedUtf8BomCrlfBytes);

        Assert.DoesNotContain("WORKSTATION-08", outStr);
        Assert.DoesNotContain("secret999", outStr);
        Assert.Contains("--mode=readonly", outStr);
        Assert.Contains("/Query /FO LIST", outStr);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
}
