namespace WinDeviceInspector.Collectors.SystemInfo;

public sealed record CimQueryOutcome(
    bool Succeeded,
    IReadOnlyDictionary<string, object?> Values,
    Exception? Error = null);

public interface INativeSystemQueryClient
{
    string GetComputerName();
    string GetOsArchitecture();
    CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames);
}
