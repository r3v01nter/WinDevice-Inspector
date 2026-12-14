using System.Diagnostics;
using System.Text;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Persistence;
using Xunit;

namespace WinDeviceInspector.ReportingAndPersistence.Tests;

public sealed class Task0005R2SecurityAndDiffTests
{
    [Fact]
    public async Task HistoryStore_Blocks_Real_NtfsJunction_Escape_For_Read_Delete_And_Rebuild()
    {
        var baseDir = Path.Combine(Path.GetTempPath(), "wdi_b01_" + Guid.NewGuid().ToString("N"));
        var root = Path.Combine(baseDir, "PortableRoot");
        var reportsDir = Path.Combine(root, "Reports");
        var outsideDir = Path.Combine(baseDir, "OutsideSecret");
        Directory.CreateDirectory(reportsDir);
        Directory.CreateDirectory(outsideDir);

        var outsideFile = Path.Combine(outsideDir, "secret_report.txt");
        await File.WriteAllTextAsync(outsideFile, "ScanId: OUTSIDE_SECRET\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n", Encoding.UTF8);

        var validFile = Path.Combine(reportsDir, "valid_report.txt");
        await File.WriteAllTextAsync(validFile, "ScanId: VALID_IN_ROOT\r\nScanMode: Full\r\nPrivilege: StandardUser\r\n", Encoding.UTF8);

        var junctionPath = Path.Combine(reportsDir, "LinkedOut");
        bool junctionCreated = TryCreateNtfsJunction(junctionPath, outsideDir);
        Assert.True(junctionCreated, "Failed to create NTFS Junction in temp directory.");

        try
        {
            var relEscape = Path.Combine("Reports", "LinkedOut", "secret_report.txt");
            var relValid = Path.Combine("Reports", "valid_report.txt");

            // 1. ResolveSafePathInsideRoot must reject junction traversal and accept valid in-root path
            Assert.Null(LocalScanHistoryStore.ResolveSafePathInsideRoot(root, relEscape));
            Assert.NotNull(LocalScanHistoryStore.ResolveSafePathInsideRoot(root, relValid));

            // 2. TryReadAllBytesInsideRoot must reject junction traversal and succeed for valid path
            Assert.False(LocalScanHistoryStore.TryReadAllBytesInsideRoot(root, relEscape, out _, out var readReason));
            Assert.False(string.IsNullOrWhiteSpace(readReason));
            Assert.True(LocalScanHistoryStore.TryReadAllBytesInsideRoot(root, relValid, out var validBytes, out _));
            Assert.NotEmpty(validBytes);

            // 3. DeleteHistoryEntryAsync must reject junction target and leave outside file untouched
            var store = new LocalScanHistoryStore();
            var paths = new PortablePathInfo { PortableRoot = root, ReportsDirectory = reportsDir, SourceDescription = "Test" };
            var deleted = await store.DeleteHistoryEntryAsync(paths, relEscape, deleteTxtFile: true, CancellationToken.None);
            Assert.False(deleted);
            Assert.True(File.Exists(outsideFile));

            // 4. WP-02 fail-closed: LoadHistoryAsync (rebuild from TXT) must reject junctioned dir instead of silently indexing partial results
            var loaded = await store.LoadHistoryAsync(paths, CancellationToken.None);
            Assert.True(loaded.SecurityRejected);
            Assert.Equal(HistoryLoadStatus.SecurityRejected, loaded.Status);
            Assert.Empty(loaded.Entries);

            // 5. ReportDiffEngine.SafeLoadLines must also reject junctioned path
            var (diffLines, diffErr) = ReportDiffEngine.SafeLoadLines(Path.Combine(junctionPath, "secret_report.txt"), root, isEnglish: true);
            Assert.Empty(diffLines);
            Assert.NotNull(diffErr);
        }
        finally
        {
            try { if (Directory.Exists(junctionPath)) Directory.Delete(junctionPath, recursive: false); } catch { }
            try { if (Directory.Exists(baseDir)) Directory.Delete(baseDir, recursive: true); } catch { }
        }
    }

    private static bool TryCreateNtfsJunction(string junctionPath, string targetDir)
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
            p?.WaitForExit(5000);
            return p?.ExitCode == 0 && Directory.Exists(junctionPath);
        }
        catch
        {
            return false;
        }
    }

    [Fact]
    public void ReportDiffEngine_Handles_Identical_SingleDiff_Duplicates_Reordering_And_LongEmptyLines()
    {
        // Identical
        var same = ReportDiffEngine.ComputeLineDiff(["A", "B"], ["A", "B"]);
        Assert.Equal(0, same.AddedCount);
        Assert.Equal(0, same.RemovedCount);
        Assert.Equal(2, same.UnchangedCount);

        // Single add/remove
        var single = ReportDiffEngine.ComputeLineDiff(["A", "B", "C"], ["A", "X", "C"]);
        Assert.Equal(1, single.AddedCount);
        Assert.Equal(1, single.RemovedCount);
        Assert.Equal(2, single.UnchangedCount);

        // Duplicate line counts preserved
        var dupInc = ReportDiffEngine.ComputeLineDiff(["A", "A"], ["A", "A", "A"]);
        Assert.Equal(1, dupInc.AddedCount);
        Assert.Equal(0, dupInc.RemovedCount);
        Assert.Equal(2, dupInc.UnchangedCount);

        var dupDec = ReportDiffEngine.ComputeLineDiff(["A", "A", "A"], ["A"]);
        Assert.Equal(0, dupDec.AddedCount);
        Assert.Equal(2, dupDec.RemovedCount);
        Assert.Equal(1, dupDec.UnchangedCount);

        // Reordered lines (not ignored as "same set")
        var reordered = ReportDiffEngine.ComputeLineDiff(["Line1", "Line2"], ["Line2", "Line1"]);
        Assert.Equal(1, reordered.AddedCount);
        Assert.Equal(1, reordered.RemovedCount);
        Assert.Equal(1, reordered.UnchangedCount);

        // Empty lines and long lines
        var longLine = new string('Z', 4000);
        var edge = ReportDiffEngine.ComputeLineDiff(["", longLine], ["", longLine + "!"]);
        Assert.Equal(1, edge.UnchangedCount);
        Assert.Equal(1, edge.RemovedCount);
        Assert.Equal(1, edge.AddedCount);
    }

    [Fact]
    public void ReportDiffEngine_SafeLoadLines_Handles_Utf8Bom_InvalidBytes_And_MissingFiles()
    {
        var dir = Path.Combine(Path.GetTempPath(), "wdi_diff_io_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var bomFile = Path.Combine(dir, "bom_and_bad_bytes.txt");
            byte[] payload = [0xEF, 0xBB, 0xBF, (byte)'H', (byte)'i', 0xFF, (byte)'\r', (byte)'\n', (byte)'B', (byte)'y', (byte)'e'];
            File.WriteAllBytes(bomFile, payload);

            var (lines, err) = ReportDiffEngine.SafeLoadLines(bomFile, dir, isEnglish: true);
            Assert.Null(err);
            Assert.Equal(2, lines.Length);
            Assert.StartsWith("Hi", lines[0]);
            Assert.Equal("Bye", lines[1]);

            var (missingLines, missingErr) = ReportDiffEngine.SafeLoadLines(Path.Combine(dir, "nope.txt"), dir, isEnglish: true);
            Assert.Empty(missingLines);
            Assert.False(string.IsNullOrWhiteSpace(missingErr));

            // Locked file (IOException)
            var lockedFile = Path.Combine(dir, "locked.txt");
            File.WriteAllText(lockedFile, "secret");
            using (var lockStream = new FileStream(lockedFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var (lockLines, lockErr) = ReportDiffEngine.SafeLoadLines(lockedFile, dir, isEnglish: true);
                Assert.Empty(lockLines);
                Assert.False(string.IsNullOrWhiteSpace(lockErr));
            }

            // Access-denied file (UnauthorizedAccessException)
            if (OperatingSystem.IsWindows())
            {
                var deniedFile = Path.Combine(dir, "denied.txt");
                File.WriteAllText(deniedFile, "denied");
                var fi = new FileInfo(deniedFile);
                var sec = fi.GetAccessControl();
                var rule = new System.Security.AccessControl.FileSystemAccessRule(
                    System.Security.Principal.WindowsIdentity.GetCurrent().User!,
                    System.Security.AccessControl.FileSystemRights.ReadData,
                    System.Security.AccessControl.AccessControlType.Deny);
                sec.AddAccessRule(rule);
                fi.SetAccessControl(sec);
                try
                {
                    var (deniedLines, deniedErr) = ReportDiffEngine.SafeLoadLines(deniedFile, dir, isEnglish: true);
                    Assert.Empty(deniedLines);
                    Assert.False(string.IsNullOrWhiteSpace(deniedErr));
                }
                finally
                {
                    try { sec.RemoveAccessRule(rule); fi.SetAccessControl(sec); } catch { }
                }
            }
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
