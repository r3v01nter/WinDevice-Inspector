namespace WinDeviceInspector.Collectors.SystemInfo;

public sealed record CimQueryOutcome(
    bool Succeeded,
    IReadOnlyDictionary<string, object?> Values,
    Exception? Error = null,
    bool TimedOut = false,
    bool BackgroundWorkerStillRunning = false,
    long ElapsedMs = 0);

public sealed record CimMultiRowQueryOutcome(
    bool Succeeded,
    IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows,
    Exception? Error = null,
    bool TimedOut = false,
    bool BackgroundWorkerStillRunning = false,
    long ElapsedMs = 0);

public interface INativeSystemQueryClient
{
    string GetComputerName();
    string GetOsArchitecture();
    CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames);

    Task<CimQueryOutcome> QuerySingleClassAsync(
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return QuerySingleClass(wmiClassName, propertyNames);
        }, cancellationToken);
    }

    Task<CimMultiRowQueryOutcome> QueryClassRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var single = QuerySingleClass(wmiClassName, propertyNames);
            var rows = single.Values.Count > 0
                ? new List<IReadOnlyDictionary<string, object?>> { single.Values }
                : new List<IReadOnlyDictionary<string, object?>>();
            return new CimMultiRowQueryOutcome(
                single.Succeeded,
                rows,
                single.Error,
                single.TimedOut,
                single.BackgroundWorkerStillRunning,
                single.ElapsedMs);
        }, cancellationToken);
    }

    Task<CimMultiRowQueryOutcome> QueryWhereRowsAsync(
        string wmiNamespace,
        string wmiClassName,
        string[] propertyNames,
        string? whereClause,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        return QueryClassRowsAsync(wmiNamespace, wmiClassName, propertyNames, timeout, cancellationToken);
    }
}
