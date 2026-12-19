using System.Collections.Immutable;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.WindowsSystem;

public sealed record WindowsSystemQueryOutcome(
    CollectionItemStatus Status,
    WindowsSystemSnapshotDto Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    string ExecutionState = "Completed");

public interface IWindowsSystemQueryClient
{
    Task<WindowsSystemQueryOutcome> QueryWindowsSystemAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken);
}

public sealed class NativeWindowsSystemQueryClient : IWindowsSystemQueryClient
{
    private static readonly string[] KeyServiceNames =
        ["Winmgmt", "EventLog", "PlugPlay", "Dhcp", "Dnscache", "wuauserv", "W32Time", "WinDefend", "mpssvc", "BITS"];

    private const uint ScManagerConnect = 0x0001;
    private const uint ServiceQueryConfig = 0x0001;
    private const uint ServiceQueryStatus = 0x0004;

    public Task<WindowsSystemQueryOutcome> QueryWindowsSystemAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        return Task.Run(() => QueryCore(cancellationToken), cancellationToken);
    }

    private static WindowsSystemQueryOutcome QueryCore(CancellationToken ct)
    {
        var errors = new List<CollectionErrorDetail>();
        var hotfixes = new List<InstalledHotfixInfo>();
        var services = new List<KeyServiceStatusInfo>();
        var policies = new List<DiagnosticPolicyItem>();

        string? displayVer = null, prodName = null, buildNum = null, ubr = null;
        try
        {
            using var cv = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", writable: false);
            if (cv is not null)
            {
                displayVer = cv.GetValue("DisplayVersion")?.ToString() ?? cv.GetValue("ReleaseId")?.ToString();
                prodName = NormalizeOsProductName(cv.GetValue("ProductName")?.ToString(), cv.GetValue("CurrentBuildNumber")?.ToString());
                buildNum = cv.GetValue("CurrentBuildNumber")?.ToString();
                ubr = cv.GetValue("UBR")?.ToString();
            }
        }
        catch (Exception ex) { errors.Add(MakeErr("WindowsSystem:RegistryCurrentVersion", ex)); }

        // Recent Hotfixes (capped at 30)
        try
        {
            ct.ThrowIfCancellationRequested();
            using var searcher = new ManagementObjectSearcher("SELECT HotFixID, Description, InstalledOn FROM Win32_QuickFixEngineering");
            int cnt = 0;
            foreach (ManagementBaseObject obj in searcher.Get())
            {
                if (cnt++ >= 30) break;
                hotfixes.Add(new InstalledHotfixInfo
                {
                    HotFixId = obj["HotFixID"]?.ToString()?.Trim(),
                    Description = obj["Description"]?.ToString()?.Trim(),
                    InstalledOnRaw = obj["InstalledOn"]?.ToString()?.Trim()
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { errors.Add(MakeErr("WindowsSystem:Win32_QuickFixEngineering", ex)); }

        // Key Services via pure Win32 SCM (read-only)
        var scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm != IntPtr.Zero)
        {
            try
            {
                foreach (var svcName in KeyServiceNames)
                {
                    ct.ThrowIfCancellationRequested();
                    services.Add(QuerySingleService(scm, svcName));
                }
            }
            finally { CloseServiceHandle(scm); }
        }
        else
        {
            var err = Marshal.GetLastWin32Error();
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "Win32:OpenSCManagerW",
                ErrorCode = $"WIN32_{err}",
                RawErrorMessage = $"OpenSCManagerW failed (Win32={err}).",
                NativeErrorCode = err
            });
        }

        // Diagnostic-relevant read-only policy keys
        policies.Add(ReadPolicy("LongPathsEnabled", @"SYSTEM\CurrentControlSet\Control\FileSystem", "LongPathsEnabled"));
        policies.Add(ReadPolicy("CrashDumpEnabled", @"SYSTEM\CurrentControlSet\Control\CrashControl", "CrashDumpEnabled"));
        policies.Add(ReadPolicy("HiberbootEnabled (FastStartup)", @"SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HiberbootEnabled"));

        var runtimeOutcome = RuntimeEnvironmentScanner.Scan(ct);
        errors.AddRange(runtimeOutcome.Errors);
        var runtimes = runtimeOutcome.Items;

        var infra = SystemHealthAndStartupProbe.QueryInfrastructureHealthWithStatus(errors);
        var schedOutcome = SystemHealthAndStartupProbe.QueryScheduledTasksWithStatus(errors, ct);

        var dto = new WindowsSystemSnapshotDto
        {
            CultureName = CultureInfo.CurrentCulture.Name,
            UiLanguageName = CultureInfo.CurrentUICulture.Name,
            GeoRegionName = RegionInfo.CurrentRegion.Name,
            TimeZoneId = TimeZoneInfo.Local.Id,
            DisplayVersion = displayVer,
            ProductName = prodName,
            CurrentBuildNumber = buildNum,
            Ubr = ubr,
            RecentHotfixes = hotfixes.ToImmutableArray(),
            KeyServices = services.ToImmutableArray(),
            Policies = policies.ToImmutableArray(),
            RuntimesAndEnvironments = runtimes,
            StartupItems = SystemHealthAndStartupProbe.QueryStartupItems(errors, ct),
            NonMicrosoftAutoServices = SystemHealthAndStartupProbe.QueryNonMicrosoftAutoServices(errors, ct),
            PendingReboot = SystemHealthAndStartupProbe.QueryPendingReboot(errors),
            PathConflicts = SystemHealthAndStartupProbe.QueryPathConflicts(Environment.GetEnvironmentVariable("PATH"), errors, ct),
            EnvFlags = SystemHealthAndStartupProbe.QueryEnvFlags(),
            ScheduledTasks = schedOutcome.Items,
            ScheduledTasksStatus = schedOutcome.Status,
            ScheduledTasksFailedCount = schedOutcome.FailedCount,
            HijackAuditItems = SystemHealthAndStartupProbe.QueryHijackAudits(errors),
            RecentUpdateTimeline = SystemHealthAndStartupProbe.QueryUpdateAndDriverTimeline(errors, ct),
            PagefileSummary = infra.Pagefile,
            PagefileStatus = infra.PagefileStatus,
            HiberfilSummary = infra.Hiberfil,
            HiberfilStatus = infra.HiberfilStatus,
            EfiPartitionSummary = infra.EfiPartition,
            EfiPartitionStatus = infra.EfiPartitionStatus,
            LastWakeSourceText = infra.LastWake,
            LastWakeSourceStatus = infra.LastWakeStatus
        };

        var overall = errors.Count == 0 ? CollectionItemStatus.Success : CollectionItemStatus.Partial;
        return new WindowsSystemQueryOutcome(overall, dto, errors.ToImmutableArray());
    }

    internal static KeyServiceStatusInfo QuerySingleService(IntPtr scm, string svcName)
    {
        var hSvc = OpenServiceW(scm, svcName, ServiceQueryStatus | ServiceQueryConfig);
        if (hSvc == IntPtr.Zero)
        {
            var err = Marshal.GetLastWin32Error();
            return new KeyServiceStatusInfo { ServiceName = svcName, QueryStatus = NativeErrorClassifier.ClassifyWin32Code(err) };
        }
        try
        {
            string? runState = null;
            if (QueryServiceStatus(hSvc, out var st))
            {
                runState = st.dwCurrentState switch
                {
                    1 => "Stopped", 2 => "StartPending", 3 => "StopPending", 4 => "Running",
                    5 => "ContinuePending", 6 => "PausePending", 7 => "Paused", _ => st.dwCurrentState.ToString()
                };
            }
            string? startType = null;
            QueryServiceConfigW(hSvc, IntPtr.Zero, 0, out int needed);
            if (needed > 0 && needed < 65536)
            {
                var ptr = Marshal.AllocHGlobal(needed);
                try
                {
                    if (QueryServiceConfigW(hSvc, ptr, needed, out _))
                    {
                        var cfg = Marshal.PtrToStructure<QUERY_SERVICE_CONFIG>(ptr);
                        startType = cfg.dwStartType switch
                        {
                            0 => "Boot", 1 => "System", 2 => "Auto", 3 => "Manual", 4 => "Disabled", _ => cfg.dwStartType.ToString()
                        };
                    }
                }
                finally { Marshal.FreeHGlobal(ptr); }
            }
            return new KeyServiceStatusInfo { ServiceName = svcName, RunState = runState, StartType = startType, QueryStatus = CollectionItemStatus.Success };
        }
        finally { CloseServiceHandle(hSvc); }
    }

    private static DiagnosticPolicyItem ReadPolicy(string name, string subKey, string valueName)
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(subKey, writable: false);
            var val = k?.GetValue(valueName);
            return new DiagnosticPolicyItem
            {
                Name = name,
                Value = val?.ToString(),
                SourcePath = $"HKLM\\{subKey}\\{valueName}",
                Status = val is not null ? CollectionItemStatus.Success : CollectionItemStatus.Unavailable
            };
        }
        catch (Exception ex)
        {
            return new DiagnosticPolicyItem
            {
                Name = name,
                Value = null,
                SourcePath = $"HKLM\\{subKey}\\{valueName}",
                Status = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex)
            };
        }
    }

    public static string? NormalizeOsProductName(string? productName, string? currentBuildNumber)
    {
        if (string.IsNullOrWhiteSpace(productName)) return productName;
        // Microsoft keeps "Windows 10 ..." in HKLM\...\CurrentVersion\ProductName on Windows 11 (Build >= 22000).
        if (int.TryParse(currentBuildNumber, out int build) && build >= 22000 &&
            productName.StartsWith("Windows 10", StringComparison.OrdinalIgnoreCase))
        {
            return $"Windows 11{productName["Windows 10".Length..]} (Registry: {productName})";
        }
        return productName;
    }

    private static CollectionErrorDetail MakeErr(string src, Exception ex) => new()
    {
        DataSource = src, ErrorCode = $"HResult_0x{ex.HResult:X8}", RawErrorMessage = ex.Message, ExceptionType = ex.GetType().FullName, HResult = ex.HResult
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS { public uint dwServiceType, dwCurrentState, dwControlsAccepted, dwWin32ExitCode, dwServiceSpecificExitCode, dwCheckPoint, dwWaitHint; }

    [StructLayout(LayoutKind.Sequential)]
    private struct QUERY_SERVICE_CONFIG { public uint dwServiceType, dwStartType, dwErrorControl; public IntPtr lpBinaryPathName, lpLoadOrderGroup; public uint dwTagId; public IntPtr lpDependencies, lpServiceStartName, lpDisplayName; }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr hSCManager, string lpServiceName, uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceStatus(IntPtr hService, out SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceConfigW(IntPtr hService, IntPtr lpServiceConfig, int cbBufSize, out int pcbBytesNeeded);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);
}

public sealed class WindowsSystemCollector : IDiagnosticCollectorModule
{
    private readonly IWindowsSystemQueryClient _client;
    public WindowsSystemCollector(IWindowsSystemQueryClient client) => _client = client;

    public string ModuleId => "windows_settings";
    public int ChapterNumber => 11;
    public string DisplayNameZh => "Windows 系统设置";
    public string DisplayNameEn => "Windows System Configuration";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(12);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var res = await _client.QueryWindowsSystemAsync(privilege, cancellationToken).ConfigureAwait(false);
        var ended = DateTimeOffset.UtcNow;
        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = res.Status,
            DataSource = "Registry+Win32SCM+Win32_QuickFixEngineering",
            StartedAtUtc = started,
            EndedAtUtc = ended,
            Privilege = privilege,
            ExecutionState = res.ExecutionState,
            ParsedData = res.Snapshot,
            MatchedCount = res.Snapshot.KeyServices.Length + res.Snapshot.RecentHotfixes.Length,
            Errors = res.Errors
        };
    }
}
