using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32.SafeHandles;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using Xunit;
using Xunit.Abstractions;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0005R5DirectoryMoveTests
{
    private readonly ITestOutputHelper _output;

    public Task0005R5DirectoryMoveTests(ITestOutputHelper output) => _output = output;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string lpExistingFileName, string lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(
        string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes,
        uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

    private static string Sha256Hex(string filePath) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath))).ToLowerInvariant();

    [Fact]
    public async Task R5_T01_MoveOpenedHistoryDir_DuringActualWrite_IsBlocked_And_ExternalSentinel_Unchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r6_t01_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedDirOutside = Path.Combine(outside, "MovedHistory");
        var outsideSentinel = Path.Combine(outside, "index.json");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R6_T01_EXTERNAL_SENTINEL_UNTOUCHED";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);
        _output.WriteLine($"[T01][SENTINEL_BEFORE] Len={beforeLen} Sha256={beforeSha}");

        try
        {
            using var duringWriteEntered = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool attackExecuted = false;
            bool moveSucceeded = true;
            int moveWin32 = -1;
            string attackTime = "";

            var attacker = Task.Run(() =>
            {
                Assert.True(duringWriteEntered.Wait(TimeSpan.FromSeconds(5)));
                attackExecuted = true;
                attackTime = DateTimeOffset.UtcNow.ToString("O");
                moveSucceeded = MoveFileExW(Path.Combine(root, ".wdi_history"), movedDirOutside, 0);
                moveWin32 = Marshal.GetLastWin32Error();
                _output.WriteLine($"[T01][ATTACK_EXECUTED] Time={attackTime} Target=.wdi_history MoveResult={moveSucceeded} Win32={moveWin32}");
                attackDone.Set();
            });

            var payload = Encoding.UTF8.GetBytes("{\"entries\":[],\"r6\":\"t01_during_write\"}");
            bool ok = LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRootCore(
                root,
                Path.Combine(".wdi_history", "index.json"),
                Path.Combine(".wdi_history", ".tmp_r6_t01.json"),
                payload,
                out var failureReason,
                duringWriteBeforeFlushBarrier: () =>
                {
                    _output.WriteLine($"[T01][BARRIER_SIGNALED] Time={DateTimeOffset.UtcNow:O} Phase=DuringWriteBeforeFlush");
                    duringWriteEntered.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)));
                });

            await attacker;

            Assert.True(attackExecuted);
            Assert.False(moveSucceeded);
            Assert.Equal(32, moveWin32); // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedDirOutside));
            Assert.True(ok, failureReason ?? "Atomic write failed");

            Assert.True(LocalScanHistoryStore.TryReadAllBytesInsideRoot(root, Path.Combine(".wdi_history", "index.json"), out var readBack, out var readErr), readErr);
            Assert.Equal(payload, readBack);
            Assert.False(File.Exists(Path.Combine(root, ".wdi_history", ".tmp_r6_t01.json")));

            var afterLen = new FileInfo(outsideSentinel).Length;
            var afterSha = Sha256Hex(outsideSentinel);
            _output.WriteLine($"[T01][SENTINEL_AFTER] Len={afterLen} Sha256={afterSha} WriteOk={ok} ReadBackBytes={readBack.Length}");
            Assert.Equal(beforeLen, afterLen);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, afterSha);
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task R5_T02_MovePortableRoot_DuringHeldChainAndReadWrite_IsBlocked_And_ExternalSentinel_Unchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r6_t02_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedRootOutside = Path.Combine(outside, "MovedPortableRoot");
        var outsideSentinel = Path.Combine(outside, "sentinel.txt");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R6_T02_EXTERNAL_SENTINEL_UNTOUCHED";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            var initial = Encoding.UTF8.GetBytes("{\"entries\":[],\"r6\":\"t02_read_target\"}");
            Assert.True(LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                root, Path.Combine(".wdi_history", "index.json"), Path.Combine(".wdi_history", ".tmp_init.json"), initial, out var initErr), initErr);

            using var readBarrier = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool attackExecuted = false;
            bool moveSucceeded = true;
            int moveWin32 = -1;

            var attacker = Task.Run(() =>
            {
                Assert.True(readBarrier.Wait(TimeSpan.FromSeconds(5)));
                attackExecuted = true;
                moveSucceeded = MoveFileExW(root, movedRootOutside, 0);
                moveWin32 = Marshal.GetLastWin32Error();
                _output.WriteLine($"[T02][ATTACK_EXECUTED] Time={DateTimeOffset.UtcNow:O} Target=PortableRoot MoveResult={moveSucceeded} Win32={moveWin32}");
                attackDone.Set();
            });

            bool readOk = LocalScanHistoryStore.TryReadAllBytesInsideRootCore(
                root,
                Path.Combine(".wdi_history", "index.json"),
                out var readBytes,
                out var readErr,
                duringReadBarrier: () =>
                {
                    _output.WriteLine($"[T02][BARRIER_SIGNALED] Time={DateTimeOffset.UtcNow:O} Phase=DuringRead");
                    readBarrier.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)));
                });

            await attacker;

            Assert.True(attackExecuted);
            Assert.False(moveSucceeded);
            Assert.Equal(32, moveWin32); // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedRootOutside));
            Assert.True(readOk, readErr);
            Assert.Equal(initial, readBytes);

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
            _output.WriteLine($"[T02][SENTINEL_AFTER] Len={beforeLen} Sha256={beforeSha} ReadOk={readOk}");
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task R5_T03_MovePortableRoot_DirectParent_And_GrandParent_AreBlocked_DuringHeldChainAndWrite()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r6_t03_" + Guid.NewGuid().ToString("N"));
        var grandParent = Path.Combine(baseDir, "GrandParent");
        var parent = Path.Combine(grandParent, "DirectParent");
        var root = Path.Combine(parent, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedParentOutside = Path.Combine(outside, "MovedDirectParent");
        var movedGrandOutside = Path.Combine(outside, "MovedGrandParent");
        var outsideSentinel = Path.Combine(outside, "sentinel.txt");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R6_T03_EXTERNAL_SENTINEL_UNTOUCHED";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var chain = LocalScanHistoryStore.OpenSafeDirectoryChainInsideRoot(
                root, ".wdi_history", createMissingInsideRoot: true, out var openErr);
            Assert.NotNull(chain);
            Assert.Null(openErr);
            Assert.True(chain!.AllAncestorsDeleteLocked);
            _output.WriteLine($"[T03][CHAIN_OPENED] RootId={chain.RootEntry.ObjectIdentity} TargetId={chain.TargetEntry.ObjectIdentity} AllLocked={chain.AllAncestorsDeleteLocked}");

            using var writeEntered = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool parentAttacked = false;
            bool grandAttacked = false;
            bool moveParentOk = true;
            bool moveGrandOk = true;
            int parentWin32 = -1;
            int grandWin32 = -1;

            var attacker = Task.Run(() =>
            {
                Assert.True(writeEntered.Wait(TimeSpan.FromSeconds(5)));
                parentAttacked = true;
                moveParentOk = MoveFileExW(parent, movedParentOutside, 0);
                parentWin32 = Marshal.GetLastWin32Error();

                grandAttacked = true;
                moveGrandOk = MoveFileExW(grandParent, movedGrandOutside, 0);
                grandWin32 = Marshal.GetLastWin32Error();
                _output.WriteLine($"[T03][ATTACK_EXECUTED] DirectParentMove={moveParentOk}(Win32={parentWin32}) GrandParentMove={moveGrandOk}(Win32={grandWin32})");
                attackDone.Set();
            });

            var payload = Encoding.UTF8.GetBytes("{\"entries\":[],\"r6\":\"t03_ancestor_write\"}");
            bool writeOk = LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRootCore(
                root,
                Path.Combine(".wdi_history", "index.json"),
                Path.Combine(".wdi_history", ".tmp_r6_t03.json"),
                payload,
                out var writeErr,
                duringWriteBeforeFlushBarrier: () =>
                {
                    writeEntered.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)));
                });

            await attacker;

            Assert.True(parentAttacked);
            Assert.True(grandAttacked);
            Assert.False(moveParentOk);
            Assert.False(moveGrandOk);
            Assert.Equal(32, parentWin32); // ERROR_SHARING_VIOLATION
            Assert.Equal(32, grandWin32);  // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedParentOutside));
            Assert.False(Directory.Exists(movedGrandOutside));
            Assert.True(writeOk, writeErr);
            Assert.True(chain.VerifyChainUnchanged(out var verifyErr), verifyErr);

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
            _output.WriteLine($"[T03][SENTINEL_AFTER] Len={beforeLen} Sha256={beforeSha} WriteOk={writeOk}");
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task R6_B01_ExternalAncestor_CannotBeDeleteLocked_FailsClosed_And_SentinelUnchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r6_b01_" + Guid.NewGuid().ToString("N"));
        var parent = Path.Combine(baseDir, "ExternalParent");
        var root = Path.Combine(parent, "PortableRoot");
        var reports = Path.Combine(root, "Reports");
        var historyDir = Path.Combine(root, ".wdi_history");
        var outside = Path.Combine(baseDir, "Outside");
        var outsideSentinel = Path.Combine(outside, "sentinel.txt");
        Directory.CreateDirectory(reports);
        Directory.CreateDirectory(historyDir);
        Directory.CreateDirectory(outside);

        var rptPath = Path.Combine(reports, "DESKTOP-TEST FullScan 2026.12.09-23.00.00.txt");
        await File.WriteAllTextAsync(rptPath, "ScanId: S_R6\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n", Encoding.UTF8);
        var idxPath = Path.Combine(historyDir, "index.json");
        const string initialIdx = "{\"entries\":[]}";
        await File.WriteAllTextAsync(idxPath, initialIdx, Encoding.UTF8);

        const string sentinelText = "R6_B01_EXTERNAL_SENTINEL_UNTOUCHED";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            // Hold DELETE access on ExternalParent so OpenSafeDirectoryChainInsideRoot CANNOT omit FILE_SHARE_DELETE
            using var conflictingDeleteHandle = CreateFileW(
                parent,
                0x00010000 | 0x00000080, // DELETE | FILE_READ_ATTRIBUTES
                0x00000001 | 0x00000002 | 0x00000004, // FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE
                IntPtr.Zero,
                3, // OPEN_EXISTING
                0x02000000, // FILE_FLAG_BACKUP_SEMANTICS
                IntPtr.Zero);
            Assert.False(conflictingDeleteHandle.IsInvalid);

            // 1. Atomic write MUST fail closed
            bool writeOk = LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                root,
                Path.Combine(".wdi_history", "index.json"),
                Path.Combine(".wdi_history", ".tmp_b01.json"),
                Encoding.UTF8.GetBytes("{\"entries\":[],\"tamper\":true}"),
                out var writeErr);
            Assert.False(writeOk);
            Assert.NotNull(writeErr);
            Assert.Contains("0xC0000043", writeErr);
            Assert.Equal(initialIdx, await File.ReadAllTextAsync(idxPath, Encoding.UTF8));

            // 2. Read MUST fail closed
            bool readOk = LocalScanHistoryStore.TryReadAllBytesInsideRoot(
                root, Path.Combine(".wdi_history", "index.json"), out _, out var readErr);
            Assert.False(readOk);
            Assert.NotNull(readErr);
            Assert.Contains("0xC0000043", readErr);

            // 3. Delete MUST fail closed (report file preserved!)
            bool delOk = LocalScanHistoryStore.TryDeleteFileInsideRoot(
                root, Path.Combine("Reports", Path.GetFileName(rptPath)));
            Assert.False(delOk);
            Assert.True(File.Exists(rptPath));

            // 4. LoadHistoryAsync MUST report SecurityRejected = true
            var store = new LocalScanHistoryStore();
            var loaded = await store.LoadHistoryAsync(
                new PortablePathInfo { PortableRoot = root, ReportsDirectory = reports, SourceDescription = "R6-B01" },
                CancellationToken.None);
            Assert.True(loaded.SecurityRejected);

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
            _output.WriteLine($"[B01][FAIL_CLOSED] WriteErr={writeErr} ReadErr={readErr} SecurityRejected={loaded.SecurityRejected}");
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void R5_T05_FlushFileBuffers_Failure_AbortsRename_PreservesOldTarget_And_CleansTemp()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_r6_t05_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);

        try
        {
            const string initialJson = "{\"entries\":[],\"version\":\"v1_initial\"}";
            var initialBytes = Encoding.UTF8.GetBytes(initialJson);
            var targetRel = Path.Combine(".wdi_history", "index.json");
            var tempRel1 = Path.Combine(".wdi_history", ".tmp_init.json");
            Assert.True(LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(root, targetRel, tempRel1, initialBytes, out var err1), err1);

            var targetFull = Path.Combine(root, targetRel);
            var beforeSha = Sha256Hex(targetFull);

            var newBytes = Encoding.UTF8.GetBytes("{\"entries\":[],\"version\":\"v2_should_never_land\"}");
            var tempRel2 = Path.Combine(".wdi_history", ".tmp_fail_flush.json");
            var tempFull2 = Path.Combine(root, tempRel2);

            bool ok = LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRootCore(
                root,
                targetRel,
                tempRel2,
                newBytes,
                out var failureReason,
                flushBuffersOverride: _ =>
                {
                    Marshal.SetLastPInvokeError(1117); // ERROR_IO_DEVICE
                    return false;
                });

            Assert.False(ok);
            Assert.NotNull(failureReason);
            Assert.Contains("FlushFileBuffers failed", failureReason);
            Assert.Contains("Win32=1117", failureReason);

            Assert.True(File.Exists(targetFull));
            Assert.Equal(initialJson, File.ReadAllText(targetFull, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(targetFull));
            Assert.False(File.Exists(tempFull2));
            _output.WriteLine($"[T05][FLUSH_FAIL] Reason={failureReason} OldTargetPreserved=True TempCleaned=True");
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
