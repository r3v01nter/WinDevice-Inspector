using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.SystemInfo;

public sealed record IsolatedExecutionOutcome<T>(
    bool Succeeded,
    T? Value,
    Exception? Error = null,
    bool TimedOut = false,
    bool BackgroundWorkerStillRunning = false,
    long ElapsedMs = 0);

/// <summary>
/// 真实 Windows 只读 CIM/WMI 查询实现（仅使用 SELECT 只读查询，严禁任何写操作）。
/// 使用独立 LongRunning 后台线程隔离执行同步 WMI 调用，避免阻塞 WPF UI 线程或耗尽默认线程池；
/// 若底层 COM/WMI 无法响应取消令牌，如实记录超时及后台线程仍运行状态，绝不伪装为已中止。
/// </summary>
public sealed class WindowsCimSystemQueryClient : INativeSystemQueryClient
{
    private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMilliseconds(50);

    private static readonly string[] SharedSignedDriverProperties =
    [
        "DeviceName", "DeviceID", "DeviceClass", "DriverProviderName", "DriverVersion",
        "DriverDate", "InfName", "IsSigned", "Signer", "HardwareID", "CompatID"
    ];

    private readonly SemaphoreSlim _signedDriverCacheLock = new(1, 1);
    private CimMultiRowQueryOutcome? _cachedSignedDrivers;

    public void ResetSharedSnapshots()
    {
        _cachedSignedDrivers = null;
    }

    public static bool TryGetRemainingTimeout(DateTimeOffset deadlineUtc, out TimeSpan remaining)
    {
        remaining = deadlineUtc - DateTimeOffset.UtcNow;
        if (remaining <= TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
            return false;
        }
        return true;
    }

    /// <summary>
    /// Allocates a fair-share subquery timeout from the module's remaining deadline so a single
    /// hanging subquery cannot starve every remaining subquery in the module.
    /// </summary>
    public static TimeSpan AllocateSubqueryTimeout(DateTimeOffset deadlineUtc, int remainingSubqueries)
    {
        if (!TryGetRemainingTimeout(deadlineUtc, out var remaining))
            return TimeSpan.Zero;
        if (remaining.TotalMilliseconds < 250.0)
            return remaining;
        int divisor = Math.Max(1, remainingSubqueries);
        double fairMs = Math.Max(250.0, remaining.TotalMilliseconds / divisor);
        return TimeSpan.FromMilliseconds(Math.Min(remaining.TotalMilliseconds, fairMs));
    }

    public static async Task<IsolatedExecutionOutcome<T>> RunWithIsolatedTimeoutAsync<T>(
        Func<T> work,
        string operationName,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var effectiveTimeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(8);
        var sw = Stopwatch.StartNew();

        var workerTask = Task.Factory.StartNew(
            work,
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            var value = await workerTask.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            sw.Stop();
            return new IsolatedExecutionOutcome<T>(true, value, ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await Task.WhenAny(workerTask, Task.Delay(CancelGracePeriod)).ConfigureAwait(false);
            sw.Stop();
            var stillRunning = !workerTask.IsCompleted;
            if (stillRunning)
                ObserveDetachedFaults(workerTask);

            var state = stillRunning
                ? "DetachedBackgroundWorkerStillRunning"
                : "CooperativelyCancelled";
            throw new ScanOperationCanceledException(
                stillRunning
                    ? $"Cancellation requested during '{operationName}' after {sw.ElapsedMilliseconds} ms, but the isolated worker thread remains detached/running."
                    : $"Operation '{operationName}' was cancelled after {sw.ElapsedMilliseconds} ms.",
                operationName,
                stillRunning,
                state,
                sw.ElapsedMilliseconds,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await Task.WhenAny(workerTask, Task.Delay(CancelGracePeriod)).ConfigureAwait(false);
            sw.Stop();
            var stillRunning = !workerTask.IsCompleted;
            if (stillRunning)
                ObserveDetachedFaults(workerTask);

            var stateText = stillRunning
                ? "Isolated worker thread did not respond to timeout and remains detached/running in background."
                : "Isolated worker thread stopped after timeout.";
            return new IsolatedExecutionOutcome<T>(
                Succeeded: false,
                Value: default,
                Error: new TimeoutException($"Operation '{operationName}' exceeded timeout of {effectiveTimeout.TotalSeconds:F2}s (elapsed {sw.ElapsedMilliseconds} ms). {stateText}"),
                TimedOut: true,
                BackgroundWorkerStillRunning: stillRunning,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new IsolatedExecutionOutcome<T>(false, default, ex, ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    public string GetComputerName() => Environment.MachineName;

    public string GetOsArchitecture() => RuntimeInformation.OSArchitecture.ToString();

    public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
    {
        var multi = ExecuteSyncMultiRow(@"\\.\root\cimv2", wmiClassName, propertyNames, TimeSpan.FromSeconds(8), maxRows: 1);
        var first = multi.Rows.Count > 0 ? multi.Rows[0] : new Dictionary<string, object?>();
        return new CimQueryOutcome(multi.Succeeded, first, multi.Error, multi.TimedOut, multi.BackgroundWorkerStillRunning, multi.ElapsedMs);
    }

    public async Task<CimQueryOutcome> QuerySingleClassAsync(
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var multi = await QueryClassRowsAsync(@"\\.\root\cimv2", wmiClassName, propertyNames, timeout, cancellationToken, maxRows: 1).ConfigureAwait(false);
        var first = multi.Rows.Count > 0 ? multi.Rows[0] : new Dictionary<string, object?>();
        return new CimQueryOutcome(multi.Succeeded, first, multi.Error, multi.TimedOut, multi.BackgroundWorkerStillRunning, multi.ElapsedMs);
    }

    public Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        if (string.Equals(wmiClassName, "Win32_PnPSignedDriver", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(wmiNamespace, @"\\.\root\cimv2", StringComparison.OrdinalIgnoreCase))
        {
            return QuerySharedSignedDriversAsync(propertyNames, timeout, cancellationToken);
        }
        return QueryClassRowsAsync(wmiNamespace, wmiClassName, propertyNames, whereClause: null, timeout, cancellationToken, maxRows: int.MaxValue);
    }

    private async Task<CimMultiRowQueryOutcome> QuerySharedSignedDriversAsync(
        string[] requestedProperties,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var hit = _cachedSignedDrivers;
        if (hit is { Succeeded: true })
            return hit;

        await _signedDriverCacheLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            hit = _cachedSignedDrivers;
            if (hit is { Succeeded: true })
                return hit;

            var unionProps = SharedSignedDriverProperties
                .Union(requestedProperties, StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var fresh = await QueryClassRowsAsync(@"\\.\root\cimv2", "Win32_PnPSignedDriver", unionProps, whereClause: null, timeout, cancellationToken, maxRows: int.MaxValue)
                .ConfigureAwait(false);
            if (fresh.Succeeded)
                _cachedSignedDrivers = fresh;
            return fresh;
        }
        finally
        {
            _signedDriverCacheLock.Release();
        }
    }

    public Task<CimMultiRowQueryOutcome> QueryWhereRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        string? whereClause,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        return QueryClassRowsAsync(wmiNamespace, wmiClassName, propertyNames, whereClause, timeout, cancellationToken, maxRows: int.MaxValue);
    }

    private Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        int maxRows) =>
        QueryClassRowsAsync(wmiNamespace, wmiClassName, propertyNames, whereClause: null, timeout, cancellationToken, maxRows);

    private async Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        string? whereClause,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        int maxRows)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var effectiveTimeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(8);
        var sw = Stopwatch.StartNew();

        var workerTask = Task.Factory.StartNew(
            () => ExecuteSyncMultiRow(wmiNamespace, wmiClassName, propertyNames, effectiveTimeout, maxRows, whereClause),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        using var timeoutCts = new CancellationTokenSource(effectiveTimeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutCts.Token);

        try
        {
            var outcome = await workerTask.WaitAsync(linkedCts.Token).ConfigureAwait(false);
            sw.Stop();
            return outcome with { ElapsedMs = sw.ElapsedMilliseconds };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            await Task.WhenAny(workerTask, Task.Delay(CancelGracePeriod)).ConfigureAwait(false);
            sw.Stop();
            var stillRunning = !workerTask.IsCompleted;
            if (stillRunning)
            {
                ObserveDetachedFaults(workerTask);
            }

            var state = stillRunning
                ? "DetachedBackgroundWorkerStillRunning"
                : "CooperativelyCancelled";
            var msg = stillRunning
                ? $"Cancellation requested during CIM query '{wmiClassName}' after {sw.ElapsedMilliseconds} ms, but the isolated WMI worker thread did not stop immediately and remains detached in background."
                : $"CIM query '{wmiClassName}' was cancelled after {sw.ElapsedMilliseconds} ms.";

            throw new ScanOperationCanceledException(
                msg,
                $"CIM:{wmiClassName}",
                stillRunning,
                state,
                sw.ElapsedMilliseconds,
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            await Task.WhenAny(workerTask, Task.Delay(CancelGracePeriod)).ConfigureAwait(false);
            sw.Stop();
            var stillRunning = !workerTask.IsCompleted;
            if (stillRunning)
            {
                ObserveDetachedFaults(workerTask);
            }

            var stateText = stillRunning
                ? "Isolated WMI worker thread did not respond to timeout and remains detached/running in background (not falsely marked as cancelled)."
                : "Isolated WMI worker thread stopped after timeout.";
            var ex = new TimeoutException(
                $"CIM query '{wmiClassName}' exceeded timeout of {effectiveTimeout.TotalSeconds:F1}s (elapsed {sw.ElapsedMilliseconds} ms). {stateText}");

            return new CimMultiRowQueryOutcome(
                Succeeded: false,
                Rows: Array.Empty<IReadOnlyDictionary<string, object?>>(),
                Error: ex,
                TimedOut: true,
                BackgroundWorkerStillRunning: stillRunning,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    private static CimMultiRowQueryOutcome ExecuteSyncMultiRow(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        int maxRows,
        string? whereClause = null)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var props = propertyNames.Length > 0 ? string.Join(", ", propertyNames) : "*";
            var scopeOptions = new ConnectionOptions { Timeout = timeout };
            var scope = new ManagementScope(wmiNamespace, scopeOptions);
            var wql = string.IsNullOrWhiteSpace(whereClause)
                ? $"SELECT {props} FROM {wmiClassName}"
                : $"SELECT {props} FROM {wmiClassName} WHERE {whereClause}";
            var query = new ObjectQuery(wql);
            var enumOptions = new System.Management.EnumerationOptions
            {
                Timeout = timeout,
                ReturnImmediately = true,
                Rewindable = false
            };

            var rows = new List<IReadOnlyDictionary<string, object?>>();
            using var searcher = new ManagementObjectSearcher(scope, query, enumOptions);
            using var collection = searcher.Get();
            foreach (ManagementBaseObject obj in collection)
            {
                using (obj)
                {
                    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var name in propertyNames)
                    {
                        try
                        {
                            dict[name] = obj[name];
                        }
                        catch
                        {
                            dict[name] = null;
                        }
                    }
                    rows.Add(dict);
                    if (rows.Count >= maxRows)
                        break;
                }
            }
            sw.Stop();
            return new CimMultiRowQueryOutcome(true, rows, ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new CimMultiRowQueryOutcome(false, Array.Empty<IReadOnlyDictionary<string, object?>>(), ex, ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    private static void ObserveDetachedFaults(Task task)
    {
        _ = task.ContinueWith(
            static t => _ = t.Exception,
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }
}
