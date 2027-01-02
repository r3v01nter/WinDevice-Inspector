using WinDeviceInspector.Collectors.Network;
using WinDeviceInspector.Collectors.Security;
using WinDeviceInspector.Collectors.Storage;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Collectors.WindowsSystem;
using WinDeviceInspector.Core.Models;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class Batch1TimeoutIsolationTests
{
    private sealed class HangingFakeCimClient : INativeSystemQueryClient
    {
        public int Calls;
        public readonly bool ReturnDetachedTimeout;

        public HangingFakeCimClient(bool returnDetachedTimeout) => ReturnDetachedTimeout = returnDetachedTimeout;

        public string GetComputerName() => "FAKE-HOST";
        public string GetOsArchitecture() => "X64";
        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames) =>
            new(false, new Dictionary<string, object?>(), new TimeoutException("fake timeout"), TimedOut: true, BackgroundWorkerStillRunning: ReturnDetachedTimeout);

        public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
            string wmiNamespace, string wmiClassName, string[] propertyNames, TimeSpan timeout, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Interlocked.Increment(ref Calls);
            return Task.FromResult(new CimMultiRowQueryOutcome(
                Succeeded: false,
                Rows: Array.Empty<IReadOnlyDictionary<string, object?>>(),
                Error: new TimeoutException($"Fake hanging WMI query '{wmiClassName}'"),
                TimedOut: true,
                BackgroundWorkerStillRunning: ReturnDetachedTimeout,
                ElapsedMs: 120));
        }

        public Task<CimMultiRowQueryOutcome> QueryWhereRowsAsync(
            string wmiNamespace, string wmiClassName, string[] propertyNames, string? whereClause, TimeSpan timeout, CancellationToken cancellationToken)
            => QueryClassRowsAsync(wmiNamespace, wmiClassName, propertyNames, timeout, cancellationToken);
    }

    [Fact]
    public async Task A1_RunWithIsolatedTimeoutAsync_ReturnsWithinBound_WithDetachedFlag()
    {
        using var gate = new ManualResetEventSlim(false);
        var startedAt = DateTimeOffset.UtcNow;
        var res = await WindowsCimSystemQueryClient.RunWithIsolatedTimeoutAsync(() =>
        {
            gate.Wait(TimeSpan.FromSeconds(5));
            return 42;
        }, "FakeHangingCom", TimeSpan.FromMilliseconds(120), CancellationToken.None);
        var elapsed = DateTimeOffset.UtcNow - startedAt;
        gate.Set();

        Assert.False(res.Succeeded);
        Assert.True(res.TimedOut);
        Assert.True(res.BackgroundWorkerStillRunning);
        Assert.True(elapsed < TimeSpan.FromSeconds(2), $"Expected bounded timeout return, took {elapsed.TotalMilliseconds} ms.");
    }

    [Fact]
    public async Task A1_SecurityClient_PropagatesDetachedTimeout_AndStopsOnCancel()
    {
        var fake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var client = new NativeSecurityQueryClient(fake, TimeSpan.FromMilliseconds(250));
        var outcome = await client.QuerySecurityAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.NotEqual(CollectionItemStatus.Success, outcome.Status);
        Assert.Equal("DetachedBackgroundWorkerStillRunning", outcome.ExecutionState);
        Assert.Contains(outcome.Errors, e => e.ErrorCode == "MODULE_TIMEOUT_DETACHED");

        var cancelFake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var cancelClient = new NativeSecurityQueryClient(cancelFake, TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelClient.QuerySecurityAsync(ExecutionPrivilegeLevel.StandardUser, cts.Token));
        Assert.Equal(0, cancelFake.Calls);
    }

    [Fact]
    public async Task A1_WindowsSystemClient_PropagatesDetachedTimeout_AndStopsOnCancel()
    {
        var fake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var client = new NativeWindowsSystemQueryClient(fake, TimeSpan.FromMilliseconds(250));
        var outcome = await client.QueryWindowsSystemAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.NotEqual(CollectionItemStatus.Success, outcome.Status);
        Assert.Equal("DetachedBackgroundWorkerStillRunning", outcome.ExecutionState);
        Assert.Contains(outcome.Errors, e => e.ErrorCode == "MODULE_TIMEOUT_DETACHED");

        var cancelFake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var cancelClient = new NativeWindowsSystemQueryClient(cancelFake, TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelClient.QueryWindowsSystemAsync(ExecutionPrivilegeLevel.StandardUser, cts.Token));
        Assert.Equal(0, cancelFake.Calls);
    }

    [Fact]
    public async Task A1_NetworkClient_PropagatesDetachedTimeout_AndStopsOnCancel()
    {
        var fake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var client = new NativeNetworkQueryClient(fake, TimeSpan.FromMilliseconds(250));
        var outcome = await client.QueryNetworkAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.NotEqual(CollectionItemStatus.Success, outcome.Status);
        Assert.Equal("DetachedBackgroundWorkerStillRunning", outcome.ExecutionState);
        Assert.Contains(outcome.Errors, e => e.ErrorCode == "MODULE_TIMEOUT_DETACHED");

        var cancelFake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var cancelClient = new NativeNetworkQueryClient(cancelFake, TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelClient.QueryNetworkAsync(ExecutionPrivilegeLevel.StandardUser, cts.Token));
        Assert.Equal(0, cancelFake.Calls);
    }

    [Fact]
    public async Task A1_StorageClient_PropagatesDetachedTimeout_AndStopsOnCancel()
    {
        var fake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var client = new NativeStorageQueryClient(skipUsbSmartPassThrough: () => true, cimClient: fake, defaultTimeout: TimeSpan.FromMilliseconds(250));
        var outcome = await client.QueryStorageAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.NotEqual(CollectionItemStatus.Success, outcome.Status);
        Assert.Equal("DetachedBackgroundWorkerStillRunning", outcome.ExecutionState);
        Assert.Contains(outcome.Errors, e => e.ErrorCode == "MODULE_TIMEOUT_DETACHED");

        var cancelFake = new HangingFakeCimClient(returnDetachedTimeout: true);
        var cancelClient = new NativeStorageQueryClient(skipUsbSmartPassThrough: () => true, cimClient: cancelFake, defaultTimeout: TimeSpan.FromSeconds(2));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            cancelClient.QueryStorageAsync(ExecutionPrivilegeLevel.StandardUser, cts.Token));
        Assert.Equal(0, cancelFake.Calls);
    }

    [Fact]
    public async Task T0_A1_FairShareSubqueryBudget_AndThreadSafeScheduledTasksTimeout()
    {
        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromSeconds(12);
        var fair = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadline, remainingSubqueries: 6);
        Assert.True(fair > TimeSpan.FromSeconds(1) && fair < TimeSpan.FromSeconds(3), $"Expected fair-share ~2s, got {fair.TotalMilliseconds} ms.");

        var tinyDeadline = DateTimeOffset.UtcNow + TimeSpan.FromMilliseconds(80);
        var tinyAlloc = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(tinyDeadline, remainingSubqueries: 3);
        Assert.True(tinyAlloc <= TimeSpan.FromMilliseconds(90), $"Tiny remaining budget must not inflate to 250ms floor; got {tinyAlloc.TotalMilliseconds} ms.");

        // Expired deadline must return immediately with TimedOut=true and zero exception
        var errors = new List<CollectionErrorDetail>();
        var res = await SystemHealthAndStartupProbe.QueryScheduledTasksWithStatusAsync(
            errors, DateTimeOffset.UtcNow.AddSeconds(-1), CancellationToken.None);
        Assert.True(res.TimedOut);
        Assert.NotEmpty(errors);

        // Verify source uses ConcurrentQueue + linked innerCts (no shared List race on CancellationToken.None)
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "src", "WinDeviceInspector.Collectors")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var probeCs = File.ReadAllText(Path.Combine(dir!.FullName, "src", "WinDeviceInspector.Collectors", "WindowsSystem", "SystemHealthAndStartupProbe.cs"));
        Assert.Contains("new ConcurrentQueue<CollectionErrorDetail>()", probeCs);
        Assert.Contains("innerCts.Token", probeCs);
        Assert.DoesNotContain("QueryScheduledTasksWithStatus(localErrors, CancellationToken.None)", probeCs);
    }
}
