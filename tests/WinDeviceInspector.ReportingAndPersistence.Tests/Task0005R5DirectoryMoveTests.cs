using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Persistence;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0005R5DirectoryMoveTests
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileExW(string lpExistingFileName, string lpNewFileName, uint dwFlags);

    [DllImport("kernel32.dll")]
    private static extern void SetLastError(uint dwErrCode);

    private static string Sha256Hex(string filePath) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath))).ToLowerInvariant();

    [Fact]
    public async Task R5_T01_MoveOpenedHistoryDir_DuringAtomicWrite_IsBlocked_And_ExternalSentinel_Unchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r5_t01_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedDirOutside = Path.Combine(outside, "MovedHistory");
        var outsideSentinel = Path.Combine(outside, "index.json");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R5_T01_EXTERNAL_SENTINEL_UNTOUCHED";
        File.WriteAllText(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var chainOpened = new ManualResetEventSlim(false);
            using var attackDone = new ManualResetEventSlim(false);
            bool attackExecuted = false;
            bool moveSucceeded = true;
            int moveWin32 = -1;

            var attacker = Task.Run(() =>
            {
                Assert.True(chainOpened.Wait(TimeSpan.FromSeconds(5)));
                attackExecuted = true;
                moveSucceeded = MoveFileExW(Path.Combine(root, ".wdi_history"), movedDirOutside, 0);
                moveWin32 = Marshal.GetLastWin32Error();
                attackDone.Set();
            });

            var payload = Encoding.UTF8.GetBytes("{\"entries\":[],\"r5\":\"t01\"}");
            bool ok = LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRootCore(
                root,
                Path.Combine(".wdi_history", "index.json"),
                Path.Combine(".wdi_history", ".tmp_r5_t01.json"),
                payload,
                out var failureReason,
                afterChainOpenedBarrier: () =>
                {
                    chainOpened.Set();
                    Assert.True(attackDone.Wait(TimeSpan.FromSeconds(5)));
                });

            await attacker;

            Assert.True(attackExecuted);
            Assert.False(moveSucceeded);
            Assert.Equal(32, moveWin32); // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedDirOutside));
            Assert.True(ok, failureReason ?? "Atomic write failed");

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, File.ReadAllText(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task R5_T02_MovePortableRoot_DuringHeldChain_IsBlocked_And_ExternalSentinel_Unchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r5_t02_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedRootOutside = Path.Combine(outside, "MovedPortableRoot");
        var outsideSentinel = Path.Combine(outside, "sentinel.txt");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R5_T02_EXTERNAL_SENTINEL_UNTOUCHED";
        File.WriteAllText(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var chain = LocalScanHistoryStore.OpenSafeDirectoryChainInsideRoot(
                root, ".wdi_history", createMissingInsideRoot: true, out var openErr);
            Assert.NotNull(chain);
            Assert.Null(openErr);

            using var barrier = new ManualResetEventSlim(false);
            bool attackExecuted = false;
            bool moveSucceeded = true;
            int moveWin32 = -1;

            var attacker = Task.Run(() =>
            {
                attackExecuted = true;
                moveSucceeded = MoveFileExW(root, movedRootOutside, 0);
                moveWin32 = Marshal.GetLastWin32Error();
                barrier.Set();
            });

            Assert.True(barrier.Wait(TimeSpan.FromSeconds(5)));
            await attacker;

            Assert.True(attackExecuted);
            Assert.False(moveSucceeded);
            Assert.Equal(32, moveWin32); // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedRootOutside));
            Assert.True(chain!.VerifyChainUnchanged(out var verifyErr), verifyErr);

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, File.ReadAllText(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task R5_T03_MovePortableRoot_DirectParent_And_GrandParent_AreBlocked_DuringHeldChain()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r5_t03_" + Guid.NewGuid().ToString("N"));
        var grandParent = Path.Combine(baseDir, "GrandParent");
        var parent = Path.Combine(grandParent, "DirectParent");
        var root = Path.Combine(parent, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var movedParentOutside = Path.Combine(outside, "MovedDirectParent");
        var movedGrandOutside = Path.Combine(outside, "MovedGrandParent");
        var outsideSentinel = Path.Combine(outside, "sentinel.txt");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);

        const string sentinelText = "R5_T03_EXTERNAL_SENTINEL_UNTOUCHED";
        File.WriteAllText(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var chain = LocalScanHistoryStore.OpenSafeDirectoryChainInsideRoot(
                root, ".wdi_history", createMissingInsideRoot: true, out var openErr);
            Assert.NotNull(chain);
            Assert.Null(openErr);
            Assert.True(chain!.AllAncestorsDeleteLocked);

            using var done = new ManualResetEventSlim(false);
            bool parentAttacked = false;
            bool grandAttacked = false;
            bool moveParentOk = true;
            bool moveGrandOk = true;
            int parentWin32 = -1;
            int grandWin32 = -1;

            var attacker = Task.Run(() =>
            {
                parentAttacked = true;
                moveParentOk = MoveFileExW(parent, movedParentOutside, 0);
                parentWin32 = Marshal.GetLastWin32Error();

                grandAttacked = true;
                moveGrandOk = MoveFileExW(grandParent, movedGrandOutside, 0);
                grandWin32 = Marshal.GetLastWin32Error();
                done.Set();
            });

            Assert.True(done.Wait(TimeSpan.FromSeconds(5)));
            await attacker;

            Assert.True(parentAttacked);
            Assert.True(grandAttacked);
            Assert.False(moveParentOk);
            Assert.False(moveGrandOk);
            Assert.Equal(32, parentWin32); // ERROR_SHARING_VIOLATION
            Assert.Equal(32, grandWin32);  // ERROR_SHARING_VIOLATION
            Assert.False(Directory.Exists(movedParentOutside));
            Assert.False(Directory.Exists(movedGrandOutside));
            Assert.True(chain.VerifyChainUnchanged(out var verifyErr), verifyErr);

            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, File.ReadAllText(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void R5_T05_FlushFileBuffers_Failure_AbortsRename_PreservesOldTarget_And_CleansTemp()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_r5_t05_" + Guid.NewGuid().ToString("N"));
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

            // Old target must remain intact; temp file must be cleaned up
            Assert.True(File.Exists(targetFull));
            Assert.Equal(initialJson, File.ReadAllText(targetFull, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(targetFull));
            Assert.False(File.Exists(tempFull2));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }
}
