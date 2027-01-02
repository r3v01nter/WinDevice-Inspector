using System.Collections.Immutable;
using System.Globalization;
using System.Management;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.SystemInfo;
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

    private readonly INativeSystemQueryClient _cimClient;
    private TimeSpan _defaultTimeout;
    private readonly bool _hasExplicitTimeout;

    public NativeWindowsSystemQueryClient(INativeSystemQueryClient? cimClient = null, TimeSpan? defaultTimeout = null)
    {
        _cimClient = cimClient ?? new WindowsCimSystemQueryClient();
        _hasExplicitTimeout = defaultTimeout is { TotalMilliseconds: > 0 };
        _defaultTimeout = _hasExplicitTimeout ? defaultTimeout!.Value : TimeSpan.FromSeconds(12);
    }

    internal void SetModuleTimeoutIfNotOverridden(TimeSpan timeout)
    {
        if (!_hasExplicitTimeout && timeout > TimeSpan.Zero)
            _defaultTimeout = timeout;
    }

    public Task<WindowsSystemQueryOutcome> QueryWindowsSystemAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
        => QueryCoreAsync(cancellationToken);

    private async Task<WindowsSystemQueryOutcome> QueryCoreAsync(CancellationToken ct)
    {
        var deadlineUtc = DateTimeOffset.UtcNow + _defaultTimeout;
        var errors = new List<CollectionErrorDetail>();
        var hotfixes = new List<InstalledHotfixInfo>();
        var services = new List<KeyServiceStatusInfo>();
        var policies = new List<DiagnosticPolicyItem>();
        bool anyTimedOut = false;
        bool anyDetached = false;

        string? displayVer = null, prodName = null, buildNum = null, ubr = null;
        try
        {
            ct.ThrowIfCancellationRequested();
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

        // Recent Hotfixes (capped at 30) via timeout-isolated CIM client
        ct.ThrowIfCancellationRequested();
        var hfTimeout = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 4);
        if (hfTimeout > TimeSpan.Zero)
        {
            var hfRes = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\cimv2",
                "Win32_QuickFixEngineering",
                ["HotFixID", "Description", "InstalledOn"],
                hfTimeout,
                ct).ConfigureAwait(false);
            if (hfRes.Succeeded)
            {
                int cnt = 0;
                foreach (var obj in hfRes.Rows)
                {
                    if (cnt++ >= 30) break;
                    hotfixes.Add(new InstalledHotfixInfo
                    {
                        HotFixId = obj.TryGetValue("HotFixID", out var id) ? id?.ToString()?.Trim() : null,
                        Description = obj.TryGetValue("Description", out var desc) ? desc?.ToString()?.Trim() : null,
                        InstalledOnRaw = obj.TryGetValue("InstalledOn", out var io) ? io?.ToString()?.Trim() : null
                    });
                }
            }
            else if (hfRes.TimedOut)
            {
                anyTimedOut = true;
                if (hfRes.BackgroundWorkerStillRunning) anyDetached = true;
                errors.Add(MakeTimeoutErr("WindowsSystem:Win32_QuickFixEngineering", hfRes.Error, hfRes.BackgroundWorkerStillRunning));
            }
            else if (hfRes.Error is { } hfEx)
            {
                errors.Add(MakeErr("WindowsSystem:Win32_QuickFixEngineering", hfEx));
            }
        }
        else
        {
            anyTimedOut = true;
            errors.Add(MakeTimeoutErr("WindowsSystem:Win32_QuickFixEngineering", null, detached: false));
        }

        // Key Services via pure Win32 SCM (read-only)
        ct.ThrowIfCancellationRequested();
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

        var activeTier = ScanTierContext.CurrentTier.Value;
        bool runDeepProbes = activeTier is null or ScanMode.Deep;

        // T3: Run independent heavy sub-probes in parallel (and skip heavy probes on Fast/Full tiers unless Deep).
        ImmutableArray<RuntimeEnvironmentItem> runtimes = ImmutableArray<RuntimeEnvironmentItem>.Empty;
        (string? Pagefile, CollectionItemStatus PagefileStatus, string? Hiberfil, CollectionItemStatus HiberfilStatus, string? EfiPartition, CollectionItemStatus EfiPartitionStatus, string? LastWake, CollectionItemStatus LastWakeStatus) infra =
            (null, CollectionItemStatus.NotRun, null, CollectionItemStatus.NotRun, null, CollectionItemStatus.NotRun, null, CollectionItemStatus.NotRun);
        var schedOutcome = new SystemHealthAndStartupProbe.ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, CollectionItemStatus.NotRun, 0);
        ImmutableArray<NonMicrosoftServiceItem> nonMsServices = ImmutableArray<NonMicrosoftServiceItem>.Empty;

        if (runDeepProbes)
        {
            var rtErrors = new List<CollectionErrorDetail>();
            var infraErrors = new List<CollectionErrorDetail>();
            var schedErrors = new List<CollectionErrorDetail>();
            var svcErrors = new List<CollectionErrorDetail>();

            var rtTask = Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                return RuntimeEnvironmentScanner.Scan(ct);
            }, ct);
            var infraTask = SystemHealthAndStartupProbe.QueryInfrastructureHealthWithStatusAsync(infraErrors, _cimClient, deadlineUtc, ct);
            var schedTask = SystemHealthAndStartupProbe.QueryScheduledTasksWithStatusAsync(schedErrors, deadlineUtc, ct);
            var svcTask = SystemHealthAndStartupProbe.QueryNonMicrosoftAutoServicesAsync(svcErrors, _cimClient, deadlineUtc, ct);

            await Task.WhenAll(rtTask, infraTask, schedTask, svcTask).ConfigureAwait(false);

            var runtimeOutcome = rtTask.Result;
            runtimes = runtimeOutcome.Items;
            errors.AddRange(runtimeOutcome.Errors);
            errors.AddRange(rtErrors);

            var (infraVal, infraTimedOut, infraDetached) = infraTask.Result;
            infra = (infraVal.Pagefile, infraVal.PagefileStatus, infraVal.Hiberfil, infraVal.HiberfilStatus, infraVal.EfiPartition, infraVal.EfiPartitionStatus, infraVal.LastWake, infraVal.LastWakeStatus);
            errors.AddRange(infraErrors);
            if (infraTimedOut) anyTimedOut = true;
            if (infraDetached) anyDetached = true;

            var (schedVal, schedTimedOut, schedDetached) = schedTask.Result;
            schedOutcome = schedVal;
            errors.AddRange(schedErrors);
            if (schedTimedOut) anyTimedOut = true;
            if (schedDetached) anyDetached = true;

            var (svcVal, svcTimedOut, svcDetached) = svcTask.Result;
            nonMsServices = svcVal;
            errors.AddRange(svcErrors);
            if (svcTimedOut) anyTimedOut = true;
            if (svcDetached) anyDetached = true;
        }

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
            StartupItems = runDeepProbes ? SystemHealthAndStartupProbe.QueryStartupItems(errors, ct) : ImmutableArray<StartupEntryItem>.Empty,
            NonMicrosoftAutoServices = nonMsServices,
            PendingReboot = SystemHealthAndStartupProbe.QueryPendingReboot(errors),
            PathConflicts = runDeepProbes ? SystemHealthAndStartupProbe.QueryPathConflicts(Environment.GetEnvironmentVariable("PATH"), errors, ct) : ImmutableArray<PathConflictItem>.Empty,
            EnvFlags = SystemHealthAndStartupProbe.QueryEnvFlags(),
            ScheduledTasks = schedOutcome.Items,
            ScheduledTasksStatus = schedOutcome.Status,
            ScheduledTasksFailedCount = schedOutcome.FailedCount,
            HijackAuditItems = runDeepProbes ? SystemHealthAndStartupProbe.QueryHijackAudits(errors) : ImmutableArray<HijackAuditItem>.Empty,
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

        bool hasAnyCoreData = !string.IsNullOrWhiteSpace(prodName) || services.Count > 0 || policies.Count > 0 || hotfixes.Count > 0;
        var overall = !hasAnyCoreData && (errors.Count > 0 || anyTimedOut)
            ? CollectionItemStatus.Failed
            : (errors.Count == 0 && !anyTimedOut ? CollectionItemStatus.Success : CollectionItemStatus.Partial);
        var execState = anyDetached
            ? "DetachedBackgroundWorkerStillRunning"
            : (anyTimedOut ? "SubqueryTimedOut" : "Completed");
        return new WindowsSystemQueryOutcome(overall, dto, errors.ToImmutableArray(), execState);
    }

    private static CollectionErrorDetail MakeTimeoutErr(string src, Exception? ex, bool detached) => new()
    {
        DataSource = src,
        ErrorCode = detached ? "MODULE_TIMEOUT_DETACHED" : "SUBQUERY_TIMEOUT",
        RawErrorMessage = ex?.Message ?? $"Module deadline expired before executing {src}.",
        ExceptionType = ex?.GetType().FullName ?? nameof(TimeoutException)
    };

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
    public WindowsSystemCollector(IWindowsSystemQueryClient client)
    {
        _client = client;
        if (client is NativeWindowsSystemQueryClient native)
            native.SetModuleTimeoutIfNotOverridden(DefaultTimeout);
    }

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
