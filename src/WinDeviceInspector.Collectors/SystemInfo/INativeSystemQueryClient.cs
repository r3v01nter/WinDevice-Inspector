namespace WinDeviceInspector.Collectors.SystemInfo;

public sealed record CimQueryOutcome(
    bool Succeeded,
    IReadOnlyDictionary<string, object?> Values,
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
}
