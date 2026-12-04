using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.SystemInfo;

/// <summary>
/// 真实 Windows 只读 CIM/WMI 查询实现（仅使用 SELECT 只读查询，严禁任何写操作）。
/// 使用独立 LongRunning 后台线程隔离执行同步 WMI 调用，避免阻塞 WPF UI 线程或耗尽默认线程池；
/// 若底层 COM/WMI 无法响应取消令牌，如实记录超时及后台线程仍运行状态，绝不伪装为已中止。
/// </summary>
public sealed class WindowsCimSystemQueryClient : INativeSystemQueryClient
{
    private static readonly TimeSpan CancelGracePeriod = TimeSpan.FromMilliseconds(50);

    public string GetComputerName() => Environment.MachineName;

    public string GetOsArchitecture() => RuntimeInformation.OSArchitecture.ToString();

    public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
    {
        return ExecuteSync(wmiClassName, propertyNames, TimeSpan.FromSeconds(8));
    }

    public async Task<CimQueryOutcome> QuerySingleClassAsync(
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var effectiveTimeout = timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(8);
        var sw = Stopwatch.StartNew();

        var workerTask = Task.Factory.StartNew(
            () => ExecuteSync(wmiClassName, propertyNames, effectiveTimeout),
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

            return new CimQueryOutcome(
                Succeeded: false,
                Values: new Dictionary<string, object?>(),
                Error: ex,
                TimedOut: true,
                BackgroundWorkerStillRunning: stillRunning,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    private static CimQueryOutcome ExecuteSync(string wmiClassName, string[] propertyNames, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var props = string.Join(", ", propertyNames);
            var scopeOptions = new ConnectionOptions { Timeout = timeout };
            var scope = new ManagementScope(@"\\.\root\cimv2", scopeOptions);
            var query = new ObjectQuery($"SELECT {props} FROM {wmiClassName}");
            var enumOptions = new System.Management.EnumerationOptions
            {
                Timeout = timeout,
                ReturnImmediately = true,
                Rewindable = false
            };

            using var searcher = new ManagementObjectSearcher(scope, query, enumOptions);
            using var collection = searcher.Get();
            foreach (ManagementBaseObject obj in collection)
            {
                using (obj)
                {
                    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (var name in propertyNames)
                    {
                        dict[name] = obj[name];
                    }
                    sw.Stop();
                    return new CimQueryOutcome(true, dict, ElapsedMs: sw.ElapsedMilliseconds);
                }
            }
            sw.Stop();
            return new CimQueryOutcome(true, new Dictionary<string, object?>(), ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new CimQueryOutcome(false, new Dictionary<string, object?>(), ex, ElapsedMs: sw.ElapsedMilliseconds);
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
