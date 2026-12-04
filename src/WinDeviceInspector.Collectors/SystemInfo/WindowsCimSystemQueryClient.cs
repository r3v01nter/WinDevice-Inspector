using System.Management;
using System.Runtime.InteropServices;

namespace WinDeviceInspector.Collectors.SystemInfo;

/// <summary>
/// 真实 Windows 只读 CIM/WMI 查询实现（仅使用 SELECT 只读查询，严禁任何写操作）。
/// </summary>
public sealed class WindowsCimSystemQueryClient : INativeSystemQueryClient
{
    public string GetComputerName() => Environment.MachineName;

    public string GetOsArchitecture() => RuntimeInformation.OSArchitecture.ToString();

    public CimQueryOutcome QuerySingleClass(string wmiClassName, string[] propertyNames)
    {
        try
        {
            var props = string.Join(", ", propertyNames);
            using var searcher = new ManagementObjectSearcher($"SELECT {props} FROM {wmiClassName}");
            using var collection = searcher.Get();
            foreach (ManagementBaseObject obj in collection)
            {
                var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach (var name in propertyNames)
                {
                    dict[name] = obj[name];
                }
                return new CimQueryOutcome(true, dict);
            }
            return new CimQueryOutcome(true, new Dictionary<string, object?>());
        }
        catch (Exception ex)
        {
            return new CimQueryOutcome(false, new Dictionary<string, object?>(), ex);
        }
    }
}
