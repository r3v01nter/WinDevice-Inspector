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
    public void R7_T01_MoveReportsDirectoryDuringEnumeration_BlockedByDeleteLock_SentinelUntouched()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            using var enumStarted = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool moveSucceeded = false;
            int moveHResult = 0;

            var attackThread = new Thread(() =>
            {
                enumStarted.Wait();
                try
                {
                    Directory.Move(reportsDir, Path.Combine(sandbox, "moved_reports"));
                    moveSucceeded = true;
                }
                catch (Exception ex)
                {
                    moveHResult = ex.HResult;
                }
                finally
                {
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
                    attackDone.Wait(TimeSpan.FromSeconds(5));
                });

            attackThread.Join(TimeSpan.FromSeconds(5));

            _output.WriteLine($"R7-T01: MoveSucceeded={moveSucceeded}, HResult=0x{moveHResult:X8}, RebuildStatus={outcome.Status}, Count={outcome.Entries.Count}");
            Assert.False(moveSucceeded);
            Assert.NotEqual(0, moveHResult);
            Assert.Equal(HistoryLoadStatus.Success, outcome.Status);
            Assert.Single(outcome.Entries);

            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelBytes.Length, after.Length);
            Assert.Equal(sentinelSha, Sha256Hex(after));
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void R7_T02_MoveParentAndAncestorDuringEnumeration_BlockedByAncestorChainLock()
    {
        var (sandbox, ancestor, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            using var enumStarted = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool parentMoveSucceeded = false;
            bool ancestorMoveSucceeded = false;
            int parentHr = 0, ancestorHr = 0;

            var attackThread = new Thread(() =>
            {
                enumStarted.Wait();
                try
                {
                    Directory.Move(root, Path.Combine(sandbox, "moved_root"));
                    parentMoveSucceeded = true;
                }
                catch (Exception ex) { parentHr = ex.HResult; }

                try
                {
                    Directory.Move(ancestor, Path.Combine(sandbox, "moved_ancestor"));
                    ancestorMoveSucceeded = true;
                }
                catch (Exception ex) { ancestorHr = ex.HResult; }

                attackDone.Set();
            }) { IsBackground = true };
            attackThread.Start();

            var outcome = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                duringEnumBarrier: () =>
                {
                    enumStarted.Set();
                    attackDone.Wait(TimeSpan.FromSeconds(5));
                });

            attackThread.Join(TimeSpan.FromSeconds(5));

            _output.WriteLine($"R7-T02: ParentMove={parentMoveSucceeded} (0x{parentHr:X8}), AncestorMove={ancestorMoveSucceeded} (0x{ancestorHr:X8}), Status={outcome.Status}");
            Assert.False(parentMoveSucceeded);
            Assert.False(ancestorMoveSucceeded);
            Assert.Equal(HistoryLoadStatus.Success, outcome.Status);

            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelSha, Sha256Hex(after));
        }
        finally
        {
            SafeCleanup(sandbox);
        }
    }

    [Fact]
    public void R7_T03_RaceBetweenEnumerationAndFileOpen_FailsClosedAndNeverReadsSentinel()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);

            // Case A: File vanishes between NtQueryDirectoryFile and OpenOrCreateRelativeNt -> SecurityRejected
            var outcomeVanished = LocalScanHistoryStore.RebuildFromTxtFilesCore(
                paths,
                CancellationToken.None,
                beforeFileOpenBarrier: rel =>
                {
                    string target = Path.Combine(root, rel);
                    if (File.Exists(target)) File.Delete(target);
                });

            _output.WriteLine($"R7-T03 (vanished): Status={outcomeVanished.Status}, Note={outcomeVanished.Note}");
            Assert.Equal(HistoryLoadStatus.SecurityRejected, outcomeVanished.Status);
            Assert.Empty(outcomeVanished.Entries);

            // Case B: Junction directory inside Reports pointing outside -> SecurityRejected during enumeration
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
            _output.WriteLine($"R7-T03 (junction): Status={outcomeJunction.Status}, Note={outcomeJunction.Note}");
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

            // Pre-open Reports with DELETE access so any opener omitting FILE_SHARE_DELETE gets STATUS_SHARING_VIOLATION (0xC0000043)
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
            // 1. NotFound: Reports missing -> HistoryLoadStatus.NotFound, empty list
            var absentPaths = MakePaths(root, Path.Combine(root, "NonExistentReports"));
            var store = new LocalScanHistoryStore();
            var absentLoaded = await store.LoadHistoryAsync(absentPaths, CancellationToken.None);
            Assert.Equal(HistoryLoadStatus.NotFound, absentLoaded.Status);
            Assert.False(absentLoaded.SecurityRejected);
            Assert.Empty(absentLoaded.Entries);

            // 2. PermissionDenied (0xC0000022) & IoFailure (0xC000000E)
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

            // 3. Cancellation propagation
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
    public void R7_T06_ConcurrentStress_40Rounds_NeverEscapesOrLeaks()
    {
        var (sandbox, _, root, reportsDir, sentinelPath, sentinelBytes, sentinelSha) = CreateTestSandbox();
        try
        {
            var paths = MakePaths(root, reportsDir);
            int blockedMoves = 0;

            for (int round = 1; round <= 40; round++)
            {
                using var barrier = new ManualResetEventSlim(false);
                using var attackerDone = new ManualResetEventSlim(false);
                bool moveSucceeded = false;

                var attacker = new Thread(() =>
                {
                    barrier.Wait();
                    try
                    {
                        Directory.Move(reportsDir, Path.Combine(sandbox, $"moved_{round}"));
                        moveSucceeded = true;
                    }
                    catch
                    {
                        Interlocked.Increment(ref blockedMoves);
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
                        attackerDone.Wait(TimeSpan.FromSeconds(3));
                    });

                attacker.Join(TimeSpan.FromSeconds(3));
                Assert.False(moveSucceeded);
                Assert.Equal(HistoryLoadStatus.Success, res.Status);
                Assert.Single(res.Entries);
            }

            Assert.Equal(40, blockedMoves);
            byte[] after = File.ReadAllBytes(sentinelPath);
            Assert.Equal(sentinelBytes.Length, after.Length);
            Assert.Equal(sentinelSha, Sha256Hex(after));
            _output.WriteLine($"R7-T06: 40/40 rounds passed, BlockedMoves={blockedMoves}, SentinelSHA={sentinelSha}");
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

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
}
