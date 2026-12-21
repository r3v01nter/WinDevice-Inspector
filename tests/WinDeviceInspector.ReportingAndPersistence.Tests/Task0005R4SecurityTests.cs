using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0005R4SecurityTests
{
    private static string Sha256Hex(string filePath) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(filePath))).ToLowerInvariant();

    private static bool TryCreateJunction(string linkPath, string targetDir)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{linkPath}\" \"{targetDir}\"",
                CreateNoWindow = true,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            p?.WaitForExit(5000);
            return p?.ExitCode == 0 && Directory.Exists(linkPath);
        }
        catch { return false; }
    }

    private static (bool Created, string? Error) TryCreateSymlink(string linkPath, string targetPath, bool isDirectory)
    {
        try
        {
            if (isDirectory)
                Directory.CreateSymbolicLink(linkPath, targetPath);
            else
                File.CreateSymbolicLink(linkPath, targetPath);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, $"{ex.GetType().Name} (HR=0x{ex.HResult:X8}): {ex.Message}");
        }
    }

    [Fact]
    public async Task HistoryDir_NtfsJunction_Escape_IsRejected_And_ExternalSentinel_Unchanged()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r4_junc_dir_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var reports = Path.Combine(root, "Reports");
        var outsideDir = Path.Combine(baseDir, "OutsideHistory");
        Directory.CreateDirectory(reports);
        Directory.CreateDirectory(outsideDir);

        var outsideIndex = Path.Combine(outsideDir, "index.json");
        var sentinelContent = "[{\"ScanId\":\"OUTSIDE_SENTINEL\",\"RelativeReportPath\":\"Reports\\\\x.txt\",\"FileName\":\"x.txt\",\"CreatedAtUtc\":\"2026-12-09T00:00:00Z\",\"ScanModeText\":\"Full\",\"PrivilegeText\":\"StandardUser\",\"Sha256Hex\":\"abc\",\"ByteLength\":10,\"IsShareableCopy\":false}]";
        await File.WriteAllTextAsync(outsideIndex, sentinelContent, Encoding.UTF8);
        var shaBefore = Sha256Hex(outsideIndex);
        var lenBefore = new FileInfo(outsideIndex).Length;

        var historyLink = Path.Combine(root, ".wdi_history");
        Assert.True(TryCreateJunction(historyLink, outsideDir), "NTFS Junction creation failed.");

        try
        {
            var store = new LocalScanHistoryStore();
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reports, SourceDescription = "Test" };

            var loadRes = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.True(loadRes.SecurityRejected);
            Assert.Empty(loadRes.Entries);

            // Attempt write must also refuse
            await store.RecordSavedReportAsync(paths, new ScanHistoryEntry
            {
                ScanId = "NEW_ENTRY",
                RelativeReportPath = "Reports\\new.txt",
                FileName = "new.txt",
                CreatedAtUtc = DateTimeOffset.UtcNow,
                ScanModeText = "Full",
                PrivilegeText = "StandardUser",
                Sha256Hex = "0000",
                ByteLength = 4
            }, CancellationToken.None);

            // Verify external sentinel was neither modified nor deleted
            Assert.True(File.Exists(outsideIndex));
            Assert.Equal(lenBefore, new FileInfo(outsideIndex).Length);
            Assert.Equal(shaBefore, Sha256Hex(outsideIndex));
            Assert.Equal(sentinelContent, await File.ReadAllTextAsync(outsideIndex, Encoding.UTF8));
        }
        finally
        {
            try { if (Directory.Exists(historyLink)) Directory.Delete(historyLink, recursive: false); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task HistoryDir_And_IndexFile_Symlink_Escape_AreRejected_WhenSymlinkSupported()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r4_sym_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var reports = Path.Combine(root, "Reports");
        var outsideDir = Path.Combine(baseDir, "OutsideSym");
        Directory.CreateDirectory(reports);
        Directory.CreateDirectory(outsideDir);

        var outsideIndex = Path.Combine(outsideDir, "sentinel_index.json");
        var sentinelText = "{\"sentinel\":\"do_not_touch\"}";
        await File.WriteAllTextAsync(outsideIndex, sentinelText, Encoding.UTF8);
        var shaBefore = Sha256Hex(outsideIndex);

        var dirLink = Path.Combine(root, ".wdi_history");
        var (dirCreated, dirErr) = TryCreateSymlink(dirLink, outsideDir, isDirectory: true);
        if (!dirCreated)
        {
            // Non-elevated Windows without Developer Mode blocks SeCreateSymbolicLinkPrivilege (HR=0x80070522).
            // Record exact reason honestly without faking coverage.
            Assert.Contains("0x80070522", dirErr ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
            return;
        }

        try
        {
            var store = new LocalScanHistoryStore();
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reports, SourceDescription = "Test" };
            var loadDir = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.True(loadDir.SecurityRejected);
            Assert.Equal(shaBefore, Sha256Hex(outsideIndex));

            Directory.Delete(dirLink, recursive: false);
            Directory.CreateDirectory(dirLink);
            var fileLink = Path.Combine(dirLink, "index.json");
            var (fileCreated, _) = TryCreateSymlink(fileLink, outsideIndex, isDirectory: false);
            Assert.True(fileCreated);

            var loadFile = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.True(loadFile.SecurityRejected);
            Assert.Equal(shaBefore, Sha256Hex(outsideIndex));
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideIndex, Encoding.UTF8));
        }
        finally
        {
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public void AtomicTemp_And_CorruptBackup_And_PrefixSimilarPath_AreBlocked()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r4_tmp_bak_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var prefixEvilRoot = Path.Combine(baseDir, "PortableRootEvil");
        var historyDir = Path.Combine(root, ".wdi_history");
        var outsideDir = Path.Combine(baseDir, "OutsideTarget");
        Directory.CreateDirectory(historyDir);
        Directory.CreateDirectory(prefixEvilRoot);
        Directory.CreateDirectory(outsideDir);

        var outsideSentinel = Path.Combine(outsideDir, "sentinel.txt");
        File.WriteAllText(outsideSentinel, "SAFE_OUTSIDE_DATA", Encoding.UTF8);
        var shaBefore = Sha256Hex(outsideSentinel);

        // 1. Pre-planted Junction at temp file path -> TryWriteAllBytesAtomicallyInsideRoot must fail closed
        var prePlantedTempRel = Path.Combine(".wdi_history", "planted_tmp.json");
        var prePlantedTempFull = Path.Combine(root, prePlantedTempRel);
        Assert.True(TryCreateJunction(prePlantedTempFull, outsideDir));

        // 2. Pre-planted Junction at corrupt backup target -> TryQuarantineCorruptIndexInsideRoot must fail closed
        var corruptSrcRel = Path.Combine(".wdi_history", "corrupt_src.json");
        File.WriteAllText(Path.Combine(root, corruptSrcRel), "{ bad json", Encoding.UTF8);
        var plantedBackupRel = Path.Combine(".wdi_history", "corrupt_backup_link.json");
        Assert.True(TryCreateJunction(Path.Combine(root, plantedBackupRel), outsideDir));

        try
        {
            Assert.False(LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                root, Path.Combine(".wdi_history", "index.json"), prePlantedTempRel, Encoding.UTF8.GetBytes("[]"), out var tmpReason));
            Assert.False(string.IsNullOrWhiteSpace(tmpReason));

            Assert.Null(LocalScanHistoryStore.TryQuarantineCorruptIndexInsideRoot(
                root, corruptSrcRel, plantedBackupRel, out var bakReason));
            Assert.False(string.IsNullOrWhiteSpace(bakReason));

            // 3. Prefix-similar root bypass attempt (`..\PortableRootEvil\evil.txt`) must return null
            var evilFile = Path.Combine(prefixEvilRoot, "evil.txt");
            File.WriteAllText(evilFile, "EVIL", Encoding.UTF8);
            Assert.Null(LocalScanHistoryStore.ResolveSafePathInsideRoot(root, Path.Combine("..", "PortableRootEvil", "evil.txt")));

            // Sentinel untouched
            Assert.Equal(shaBefore, Sha256Hex(outsideSentinel));
        }
        finally
        {
            try { if (Directory.Exists(prePlantedTempFull)) Directory.Delete(prePlantedTempFull, false); } catch { }
            try { var pb = Path.Combine(root, plantedBackupRel); if (Directory.Exists(pb)) Directory.Delete(pb, false); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Valid_InRoot_History_Lifecycle_Works_EndToEnd()
    {
        var root = Path.Combine(Path.GetTempPath(), "wdi_r4_valid_" + Guid.NewGuid().ToString("N"));
        var reports = Path.Combine(root, "Reports");
        Directory.CreateDirectory(reports);
        try
        {
            var rpt = Path.Combine(reports, "DESKTOP-TEST FullScan 2026.12.09-20.00.00.txt");
            await File.WriteAllTextAsync(rpt, "ScanId: S1\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n", Encoding.UTF8);

            var store = new LocalScanHistoryStore();
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reports, SourceDescription = "Test" };

            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.False(loaded.SecurityRejected, loaded.Note ?? "SecurityRejected=true");
            Assert.Single(loaded.Entries);

            var deleted = await store.DeleteHistoryEntryAsync(paths, Path.Combine("Reports", Path.GetFileName(rpt)), deleteTxtFile: true, CancellationToken.None);
            Assert.True(deleted);
            Assert.False(File.Exists(rpt));
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
        }
    }

    private static void SafeUnlinkJunction(string path)
    {
        try
        {
            if (Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                Directory.Delete(path, recursive: false);
        }
        catch { }
    }

    [Fact]
    public async Task ConcurrentRace_ParentDirectory_Swap_During_AtomicWrite_Never_Touches_ExternalSentinel()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r4_race_dir_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var outsideSentinel = Path.Combine(outside, "index.json");
        var historyDir = Path.Combine(root, ".wdi_history");
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(outside);
        const string sentinelText = "EXTERNAL_SENTINEL_RACE_DIR_DO_NOT_TOUCH";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var payload = Encoding.UTF8.GetBytes("{\"entries\":[],\"race\":\"parent\"}");

            var racer = Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        if (Directory.Exists(historyDir))
                        {
                            var attrs = File.GetAttributes(historyDir);
                            if ((attrs & FileAttributes.ReparsePoint) != 0)
                                SafeUnlinkJunction(historyDir);
                            else
                                Directory.Delete(historyDir, recursive: true);
                        }
                        TryCreateJunction(historyDir, outside);
                        Thread.Sleep(2);
                        SafeUnlinkJunction(historyDir);
                    }
                    catch { }
                }
            });

            for (int i = 0; i < 40; i++)
            {
                var tmpRel = Path.Combine(".wdi_history", $".race_tmp_{i}_{Guid.NewGuid():N}.json");
                LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                    root,
                    Path.Combine(".wdi_history", "index.json"),
                    tmpRel,
                    payload,
                    out _);
                await Task.Delay(1);
            }

            cts.Cancel();
            await racer;

            Assert.True(File.Exists(outsideSentinel));
            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
        }
        finally
        {
            SafeUnlinkJunction(historyDir);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            try { if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task ConcurrentRace_TempFile_And_TargetFile_Swap_Never_Touches_ExternalSentinel()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_r4_race_file_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var outside = Path.Combine(baseDir, "Outside");
        var outsideSentinel = Path.Combine(outside, "index.json");
        var historyDir = Path.Combine(root, ".wdi_history");
        var targetPath = Path.Combine(historyDir, "index.json");
        var tempPath = Path.Combine(historyDir, ".race_fixed.tmp.json");
        Directory.CreateDirectory(historyDir);
        Directory.CreateDirectory(outside);
        const string sentinelText = "EXTERNAL_SENTINEL_RACE_FILE_DO_NOT_TOUCH";
        await File.WriteAllTextAsync(outsideSentinel, sentinelText, Encoding.UTF8);
        var beforeLen = new FileInfo(outsideSentinel).Length;
        var beforeSha = Sha256Hex(outsideSentinel);

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var payload = Encoding.UTF8.GetBytes("{\"entries\":[],\"race\":\"file\"}");

            var racer = Task.Run(() =>
            {
                while (!cts.IsCancellationRequested)
                {
                    try
                    {
                        SafeUnlinkJunction(tempPath);
                        if (File.Exists(tempPath)) File.Delete(tempPath);
                        TryCreateJunction(tempPath, outside);

                        SafeUnlinkJunction(targetPath);
                        if (File.Exists(targetPath)) File.Delete(targetPath);
                        TryCreateJunction(targetPath, outside);

                        Thread.Sleep(2);
                        SafeUnlinkJunction(tempPath);
                        SafeUnlinkJunction(targetPath);
                    }
                    catch { }
                }
            });

            for (int i = 0; i < 40; i++)
            {
                LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                    root,
                    Path.Combine(".wdi_history", "index.json"),
                    Path.Combine(".wdi_history", ".race_fixed.tmp.json"),
                    payload,
                    out _);
                await Task.Delay(1);
            }

            cts.Cancel();
            await racer;

            Assert.True(File.Exists(outsideSentinel));
            Assert.Equal(beforeLen, new FileInfo(outsideSentinel).Length);
            Assert.Equal(sentinelText, await File.ReadAllTextAsync(outsideSentinel, Encoding.UTF8));
            Assert.Equal(beforeSha, Sha256Hex(outsideSentinel));
        }
        finally
        {
            SafeUnlinkJunction(tempPath);
            SafeUnlinkJunction(targetPath);
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); } catch { }
            try { if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }
}
