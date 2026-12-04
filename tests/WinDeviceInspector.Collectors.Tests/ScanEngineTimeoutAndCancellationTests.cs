using System.Diagnostics;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Engine;
using Xunit;

namespace WinDeviceInspector.Collectors.Tests;

public sealed class ScanEngineTimeoutAndCancellationTests
{
    private sealed class AlwaysConfirmGate : IScanConfirmationGate
    {
        public Task<bool> ConfirmScanAsync(ScanMode mode, ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }

    private sealed class BlockingUninterruptibleCollector(ManualResetEventSlim releaseGate, TimeSpan timeout) : IDiagnosticCollectorModule
    {
        public int ExecutionThreadId { get; private set; }
        public string ModuleId => "blocking_uninterruptible";
        public int ChapterNumber => 1;
        public string DisplayNameZh => "阻塞不可中断测试模块";
        public string DisplayNameEn => "Blocking Uninterruptible Test Module";
        public TimeSpan DefaultTimeout => timeout;

        public Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        {
            ExecutionThreadId = Environment.CurrentManagedThreadId;
            // Intentionally ignore cancellationToken and block synchronously like a hung WMI call.
            releaseGate.Wait(TimeSpan.FromSeconds(10));
            return Task.FromResult(new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = CollectionItemStatus.Success,
                DataSource = "BlockingTest",
                StartedAtUtc = DateTimeOffset.UtcNow,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege
            });
        }
    }

    private sealed class CooperativeSlowCollector(TimeSpan timeout) : IDiagnosticCollectorModule
    {
        public string ModuleId => "cooperative_slow";
        public int ChapterNumber => 1;
        public string DisplayNameZh => "协作取消慢模块";
        public string DisplayNameEn => "Cooperative Slow Module";
        public TimeSpan DefaultTimeout => timeout;

        public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        {
            await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            return new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = CollectionItemStatus.Success,
                DataSource = "CooperativeTest",
                StartedAtUtc = DateTimeOffset.UtcNow,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege
            };
        }
    }

    private sealed class FollowUpHealthyCollector : IDiagnosticCollectorModule
    {
        public bool Executed { get; private set; }
        public string ModuleId => "followup_healthy";
        public int ChapterNumber => 2;
        public string DisplayNameZh => "后续正常模块";
        public string DisplayNameEn => "Follow-up Healthy Module";
        public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(5);

        public Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        {
            Executed = true;
            var now = DateTimeOffset.UtcNow;
            return Task.FromResult(new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = CollectionItemStatus.Success,
                DataSource = "FollowUpStub",
                StartedAtUtc = now,
                EndedAtUtc = now,
                Privilege = privilege
            });
        }
    }

    private sealed class TimeoutCimStubClient : INativeSystemQueryClient
    {
        public string GetComputerName() => "TIMEOUT-TEST-HOST";
        public string GetOsArchitecture() => "X64";
        public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
            => new(true, new Dictionary<string, object?> { [propertyNames[0]] = $"Val_{wmiClassName}" });

        public Task<CimQueryOutcome> QuerySingleClassAsync(
            string wmiClassName,
            string[] propertyNames,
            TimeSpan timeout,
            CancellationToken cancellationToken)
        {
            if (wmiClassName == "Win32_BIOS")
            {
                return Task.FromResult(new CimQueryOutcome(
                    Succeeded: false,
                    Values: new Dictionary<string, object?>(),
                    Error: new TimeoutException("CIM query 'Win32_BIOS' exceeded timeout of 6.0s; isolated worker still running."),
                    TimedOut: true,
                    BackgroundWorkerStillRunning: true,
                    ElapsedMs: 6012));
            }
            return Task.FromResult(QuerySingleClass(wmiClassName, propertyNames));
        }
    }

    [Fact]
    public async Task Blocking_Collector_Times_Out_Honestly_Off_Caller_Thread_And_Subsequent_Module_Still_Runs()
    {
        using var gate = new ManualResetEventSlim(false);
        var callerThreadId = Environment.CurrentManagedThreadId;
        var blocking = new BlockingUninterruptibleCollector(gate, TimeSpan.FromMilliseconds(150));
        var followUp = new FollowUpHealthyCollector();
        var engine = new ScanEngine(new AlwaysConfirmGate(), [blocking, followUp]);

        var sw = Stopwatch.StartNew();
        try
        {
            var outcome = await engine.ExecuteAsync(
                ScanMode.Full,
                null,
                ExecutionPrivilegeLevel.StandardUser,
                @"E:\WDI",
                "0.1.1-stageD-r1",
                null,
                CancellationToken.None);
            sw.Stop();

            Assert.False(outcome.CancelledByUser);
            Assert.NotNull(outcome.Snapshot);
            Assert.True(sw.ElapsedMilliseconds < 4000, $"ScanEngine should not hang waiting for 10s blocking call; elapsed={sw.ElapsedMilliseconds}ms");
            Assert.NotEqual(callerThreadId, blocking.ExecutionThreadId);

            var timedOutMod = Assert.Single(outcome.Snapshot!.ModuleResults, m => m.ModuleId == blocking.ModuleId);
            Assert.Equal(CollectionItemStatus.Failed, timedOutMod.Status);
            Assert.Equal("DetachedBackgroundWorkerStillRunning", timedOutMod.ExecutionState);
            Assert.True(timedOutMod.DurationMs >= 100);
            var err = Assert.Single(timedOutMod.Errors);
            Assert.Equal("MODULE_TIMEOUT_DETACHED", err.ErrorCode);
            Assert.Equal(nameof(TimeoutException), err.ExceptionType);
            Assert.Contains("not falsely marked as cancelled", err.RawErrorMessage, StringComparison.OrdinalIgnoreCase);

            Assert.True(followUp.Executed);
            var nextMod = Assert.Single(outcome.Snapshot.ModuleResults, m => m.ModuleId == followUp.ModuleId);
            Assert.Equal(CollectionItemStatus.Success, nextMod.Status);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public async Task Cooperative_Timeout_Records_Failed_And_CooperativelyStoppedAfterTimeout_Then_Continues()
    {
        var slow = new CooperativeSlowCollector(TimeSpan.FromMilliseconds(120));
        var followUp = new FollowUpHealthyCollector();
        var engine = new ScanEngine(new AlwaysConfirmGate(), [slow, followUp]);

        var outcome = await engine.ExecuteAsync(
            ScanMode.Full,
            null,
            ExecutionPrivilegeLevel.StandardUser,
            @"E:\WDI",
            "0.1.1-stageD-r1",
            null,
            CancellationToken.None);

        Assert.NotNull(outcome.Snapshot);
        var timedOutMod = Assert.Single(outcome.Snapshot!.ModuleResults, m => m.ModuleId == slow.ModuleId);
        Assert.Equal(CollectionItemStatus.Failed, timedOutMod.Status);
        Assert.Equal("CooperativelyStoppedAfterTimeout", timedOutMod.ExecutionState);
        var err = Assert.Single(timedOutMod.Errors);
        Assert.Equal("MODULE_TIMEOUT", err.ErrorCode);
        Assert.Equal(nameof(TimeoutException), err.ExceptionType);
        Assert.True(followUp.Executed);
    }

    [Fact]
    public async Task User_Cancel_During_Blocking_Collector_Does_Not_Pretend_Worker_Stopped()
    {
        using var gate = new ManualResetEventSlim(false);
        var blocking = new BlockingUninterruptibleCollector(gate, TimeSpan.FromSeconds(10));
        var followUp = new FollowUpHealthyCollector();
        var engine = new ScanEngine(new AlwaysConfirmGate(), [blocking, followUp]);

        using var userCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));
        try
        {
            var ex = await Assert.ThrowsAsync<ScanOperationCanceledException>(() =>
                engine.ExecuteAsync(
                    ScanMode.Full,
                    null,
                    ExecutionPrivilegeLevel.StandardUser,
                    @"E:\WDI",
                    "0.1.1-stageD-r1",
                    null,
                    userCts.Token));

            Assert.True(ex.UnderlyingWorkerStillRunning);
            Assert.Equal("DetachedBackgroundWorkerStillRunning", ex.ActualExecutionState);
            Assert.Equal(blocking.ModuleId, ex.ModuleId);
            Assert.False(followUp.Executed);
        }
        finally
        {
            gate.Set();
        }
    }

    [Fact]
    public async Task User_Cancel_During_Cooperative_Collector_Reports_CooperativelyCancelled()
    {
        var slow = new CooperativeSlowCollector(TimeSpan.FromSeconds(10));
        var followUp = new FollowUpHealthyCollector();
        var engine = new ScanEngine(new AlwaysConfirmGate(), [slow, followUp]);

        using var userCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(120));
        var ex = await Assert.ThrowsAsync<ScanOperationCanceledException>(() =>
            engine.ExecuteAsync(
                ScanMode.Full,
                null,
                ExecutionPrivilegeLevel.StandardUser,
                @"E:\WDI",
                "0.1.1-stageD-r1",
                null,
                userCts.Token));

        Assert.False(ex.UnderlyingWorkerStillRunning);
        Assert.Equal("CooperativelyCancelled", ex.ActualExecutionState);
        Assert.False(followUp.Executed);
    }

    [Fact]
    public async Task BasicCollector_Records_Cim_Timeout_Honestly_With_Detached_State()
    {
        var collector = new BasicSystemAndHardwareCollector(new TimeoutCimStubClient());
        var res = await collector.CollectAsync(ExecutionPrivilegeLevel.StandardUser, CancellationToken.None);

        Assert.Equal(CollectionItemStatus.PartialSuccess, res.Status);
        Assert.Equal("CompletedWithDetachedCimWorker", res.ExecutionState);
        var err = Assert.Single(res.Errors);
        Assert.Equal("CIM_QUERY_TIMEOUT_DETACHED", err.ErrorCode);
        Assert.Contains("Win32_BIOS", err.RawErrorMessage);
    }

    private sealed class InnerDetachedTimeoutCollector(TimeSpan timeout) : IDiagnosticCollectorModule
    {
        public string ModuleId => "inner_detached_cim";
        public int ChapterNumber => 1;
        public string DisplayNameZh => "内部隔离线程超时测试模块";
        public string DisplayNameEn => "Inner Detached Worker Timeout Collector";
        public TimeSpan DefaultTimeout => timeout;

        public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw new ScanOperationCanceledException(
                    "Inner WMI worker thread for Win32_Processor remains detached in background.",
                    "CIM:Win32_Processor",
                    underlyingWorkerStillRunning: true,
                    actualExecutionState: "DetachedBackgroundWorkerStillRunning",
                    elapsedMs: 120,
                    token: cancellationToken);
            }

            throw new InvalidOperationException("Unreachable");
        }
    }

    [Fact]
    public async Task Module_Timeout_With_Inner_Detached_Cim_Worker_Is_Not_Misclassified_As_Cooperatively_Stopped()
    {
        var innerDetached = new InnerDetachedTimeoutCollector(TimeSpan.FromMilliseconds(120));
        var followUp = new FollowUpHealthyCollector();
        var engine = new ScanEngine(new AlwaysConfirmGate(), [innerDetached, followUp]);

        var outcome = await engine.ExecuteAsync(
            ScanMode.Full,
            null,
            ExecutionPrivilegeLevel.StandardUser,
            @"E:\WDI",
            "0.1.1-stageD-r1",
            null,
            CancellationToken.None);

        Assert.NotNull(outcome.Snapshot);
        var timedOutMod = Assert.Single(outcome.Snapshot!.ModuleResults, m => m.ModuleId == innerDetached.ModuleId);
        Assert.Equal(CollectionItemStatus.Failed, timedOutMod.Status);
        Assert.Equal("DetachedBackgroundWorkerStillRunning", timedOutMod.ExecutionState);
        var err = Assert.Single(timedOutMod.Errors);
        Assert.Equal("MODULE_TIMEOUT_DETACHED", err.ErrorCode);
        Assert.Equal(nameof(TimeoutException), err.ExceptionType);
        Assert.Contains("Win32_Processor", err.RawErrorMessage);
        Assert.True(followUp.Executed);
    }
}
