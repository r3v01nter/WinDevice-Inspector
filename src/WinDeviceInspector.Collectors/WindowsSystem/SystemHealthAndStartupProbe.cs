using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.WindowsSystem;

public static class SystemHealthAndStartupProbe
{
    private static readonly string[] WatchedTools =
    [
        "python.exe", "node.exe", "git.exe", "java.exe", "dotnet.exe",
        "ffmpeg.exe", "gcc.exe", "rustc.exe", "go.exe", "adb.exe"
    ];

    private static readonly string[] WatchedEnvVars =
    [
        "CUDA_PATH", "JAVA_HOME", "VULKAN_SDK", "ANDROID_HOME",
        "HTTP_PROXY", "HTTPS_PROXY", "ALL_PROXY", "NO_PROXY"
    ];

    public static ImmutableArray<StartupEntryItem> QueryStartupItems(List<CollectionErrorDetail> errors, CancellationToken ct = default)
    {
        var list = new List<StartupEntryItem>();
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM-Run", list, errors, ct);
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKLM-RunOnce", list, errors, ct);
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM-Run(x86)", list, errors, ct);
        ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKCU-Run", list, errors, ct);
        ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKCU-RunOnce", list, errors, ct);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "UserStartupFolder", list, errors, ct);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "CommonStartupFolder", list, errors, ct);
        return list.Take(80).ToImmutableArray();
    }

    private static void ReadRunKey(RegistryKey root, string subKey, string scope, List<StartupEntryItem> list, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        try
        {
            using var key = root.OpenSubKey(subKey, writable: false);
            if (key is null) return;
            foreach (var name in key.GetValueNames())
            {
                ct.ThrowIfCancellationRequested();
                if (string.IsNullOrWhiteSpace(name)) continue;
                var cmd = key.GetValue(name)?.ToString()?.Trim() ?? string.Empty;
                if (string.IsNullOrWhiteSpace(cmd)) continue;
                list.Add(new StartupEntryItem
                {
                    Scope = scope,
                    Name = name,
                    Command = cmd,
                    Location = $"{root.Name}\\{subKey}",
                    DataSource = "Registry"
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, $"Registry:{root.Name}\\{subKey}", ex); }
    }

    private static void ReadStartupFolder(string folder, string scope, List<StartupEntryItem> list, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                ct.ThrowIfCancellationRequested();
                var name = Path.GetFileName(file);
                if (string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new StartupEntryItem
                {
                    Scope = scope,
                    Name = name,
                    Command = file,
                    Location = folder,
                    DataSource = "StartupFolder"
                });
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, $"StartupFolder:{folder}", ex); }
    }

    public static ImmutableArray<NonMicrosoftServiceItem> QueryNonMicrosoftAutoServices(List<CollectionErrorDetail> errors, CancellationToken ct = default)
    {
        var list = new List<NonMicrosoftServiceItem>();
        try
        {
            var timeout = TimeSpan.FromSeconds(8);
            var scope = new ManagementScope(@"root\CIMV2", new ConnectionOptions { Timeout = timeout });
            var query = new ObjectQuery("SELECT Name, DisplayName, State, StartMode, ExitCode, PathName FROM Win32_Service WHERE StartMode='Auto'");
            var enumOpts = new System.Management.EnumerationOptions { Timeout = timeout, ReturnImmediately = true, Rewindable = false };
            using var searcher = new ManagementObjectSearcher(scope, query, enumOpts);
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                using (obj)
                {
                    ct.ThrowIfCancellationRequested();
                    AddNonMicrosoftServiceRow(
                        obj["Name"]?.ToString(), obj["DisplayName"]?.ToString(), obj["State"]?.ToString(),
                        obj["StartMode"]?.ToString(), obj["ExitCode"]?.ToString(), obj["PathName"]?.ToString(), list);
                    if (list.Count >= 60) break;
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, @"CIMv2:Win32_Service(Auto)", ex); }
        return list.ToImmutableArray();
    }

    public static async Task<(ImmutableArray<NonMicrosoftServiceItem> Items, bool TimedOut, bool Detached)> QueryNonMicrosoftAutoServicesAsync(
        List<CollectionErrorDetail> errors,
        INativeSystemQueryClient cimClient,
        DateTimeOffset deadlineUtc,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var remaining = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 1);
        if (remaining <= TimeSpan.Zero)
        {
            errors.Add(MakeTimeoutErr(@"CIMv2:Win32_Service(Auto)", null, detached: false));
            return (ImmutableArray<NonMicrosoftServiceItem>.Empty, true, false);
        }

        var res = await cimClient.QueryWhereRowsAsync(
            @"root\CIMV2",
            "Win32_Service",
            ["Name", "DisplayName", "State", "StartMode", "ExitCode", "PathName"],
            "StartMode='Auto'",
            remaining,
            ct).ConfigureAwait(false);

        if (!res.Succeeded)
        {
            if (res.TimedOut)
            {
                errors.Add(MakeTimeoutErr(@"CIMv2:Win32_Service(Auto)", res.Error, res.BackgroundWorkerStillRunning));
                return (ImmutableArray<NonMicrosoftServiceItem>.Empty, true, res.BackgroundWorkerStillRunning);
            }
            if (res.Error is not null)
                RecordError(errors, @"CIMv2:Win32_Service(Auto)", res.Error);
            return (ImmutableArray<NonMicrosoftServiceItem>.Empty, false, false);
        }

        var list = new List<NonMicrosoftServiceItem>();
        foreach (var row in res.Rows)
        {
            ct.ThrowIfCancellationRequested();
            AddNonMicrosoftServiceRow(
                row.TryGetValue("Name", out var n) ? n?.ToString() : null,
                row.TryGetValue("DisplayName", out var dn) ? dn?.ToString() : null,
                row.TryGetValue("State", out var st) ? st?.ToString() : null,
                row.TryGetValue("StartMode", out var sm) ? sm?.ToString() : null,
                row.TryGetValue("ExitCode", out var ec) ? ec?.ToString() : null,
                row.TryGetValue("PathName", out var pn) ? pn?.ToString() : null,
                list);
            if (list.Count >= 60) break;
        }
        return (list.ToImmutableArray(), false, false);
    }

    private static void AddNonMicrosoftServiceRow(
        string? name, string? displayName, string? state, string? startMode, string? exitCodeRaw, string? pathName,
        List<NonMicrosoftServiceItem> list)
    {
        var bin = pathName?.Trim();
        if (!string.IsNullOrWhiteSpace(bin) &&
            (bin.Contains(@"\Windows\system32\", StringComparison.OrdinalIgnoreCase) ||
             bin.Contains(@"\Windows\servicing\", StringComparison.OrdinalIgnoreCase) ||
             bin.Contains(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }
        var svcName = name?.Trim();
        if (string.IsNullOrWhiteSpace(svcName)) return;
        uint? exitCode = uint.TryParse(exitCodeRaw, out var ecVal) ? ecVal : null;
        list.Add(new NonMicrosoftServiceItem
        {
            ServiceName = svcName,
            DisplayName = displayName?.Trim() ?? svcName,
            State = state?.Trim(),
            StartMode = startMode?.Trim(),
            ExitCode = exitCode,
            BinaryPath = bin,
            DataSource = "CIMv2:Win32_Service"
        });
    }

    public static PendingRebootStatus QueryPendingReboot(List<CollectionErrorDetail> errors)
    {
        var signals = new List<string>();
        int renameCount = 0;
        int failedProbes = 0;
        bool permissionDenied = false;

        try
        {
            using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending", false);
            if (cbs is not null) signals.Add("CBS:RebootPending");
        }
        catch (Exception ex)
        {
            failedProbes++;
            if (NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex) == CollectionItemStatus.PermissionDenied) permissionDenied = true;
            RecordError(errors, @"Registry:HKLM\...\CBS\RebootPending", ex);
        }

        try
        {
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired", false);
            if (wu is not null) signals.Add("WindowsUpdate:RebootRequired");
        }
        catch (Exception ex)
        {
            failedProbes++;
            if (NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex) == CollectionItemStatus.PermissionDenied) permissionDenied = true;
            RecordError(errors, @"Registry:HKLM\...\WindowsUpdate\RebootRequired", ex);
        }

        try
        {
            using var sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager", false);
            if (sm?.GetValue("PendingFileRenameOperations") is string[] renames && renames.Length > 0)
            {
                renameCount = renames.Length;
                signals.Add($"SessionManager:PendingFileRenameOperations({renames.Length})");
            }
        }
        catch (Exception ex)
        {
            failedProbes++;
            if (NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex) == CollectionItemStatus.PermissionDenied) permissionDenied = true;
            RecordError(errors, @"Registry:HKLM\...\Session Manager\PendingFileRenameOperations", ex);
        }

        var status = failedProbes == 0
            ? CollectionItemStatus.Success
            : (failedProbes == 3
                ? (permissionDenied ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed)
                : CollectionItemStatus.Partial);

        return new PendingRebootStatus
        {
            IsRebootPending = signals.Count > 0,
            Signals = signals.ToImmutableArray(),
            PendingFileRenameCount = renameCount,
            Status = status,
            DataSource = "Registry(CBS/WU/SessionManager)"
        };
    }

    public static ImmutableArray<PathConflictItem> QueryPathConflicts(string? rawPath, List<CollectionErrorDetail> errors, CancellationToken ct = default)
    {
        var results = new List<PathConflictItem>();
        if (string.IsNullOrWhiteSpace(rawPath)) return ImmutableArray<PathConflictItem>.Empty;

        var dirs = rawPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        foreach (var tool in WatchedTools)
        {
            ct.ThrowIfCancellationRequested();
            var found = new List<string>();
            foreach (var dir in dirs)
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    var candidate = Path.Combine(dir, tool);
                    if (File.Exists(candidate))
                        found.Add(candidate);
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex)
                {
                    RecordError(errors, $"PATH:{dir}\\{tool}", ex);
                }
            }

            if (found.Count > 1)
            {
                results.Add(new PathConflictItem
                {
                    ToolName = tool,
                    EffectivePath = found[0],
                    ShadowedPaths = found.Skip(1).ToImmutableArray()
                });
            }
        }

        return results.ToImmutableArray();
    }

    public static ImmutableArray<EnvVariableFlagItem> QueryEnvFlags()
    {
        var list = new List<EnvVariableFlagItem>();
        foreach (var name in WatchedEnvVars)
        {
            var val = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(val)) continue;
            var sanitized = Regex.Replace(val, @"://[^/@\s]+@", "://***@");
            list.Add(new EnvVariableFlagItem
            {
                Name = name,
                Status = "Set",
                ValuePreview = sanitized
            });
        }
        return list.ToImmutableArray();
    }

    private static void SafeReleaseCom(object? comObj)
    {
        if (comObj is not null && System.Runtime.InteropServices.Marshal.IsComObject(comObj))
        {
            try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(comObj); } catch { }
        }
    }

    private static readonly System.Text.RegularExpressions.Regex SecretArgRe = new(
        @"(?i)(\b(?:password|passwd|pwd|token|secret|apikey|api_key|access_token)\s*[=:]\s*|\bBearer\s+)([^\s""']+|""[^""]*""|'[^']*')",
        System.Text.RegularExpressions.RegexOptions.Compiled);

    public static string? ScrubActionSecrets(string? action) =>
        string.IsNullOrWhiteSpace(action) ? action : SecretArgRe.Replace(action, "$1<REDACTED_SECRET>");

    public sealed record ScheduledTasksQueryOutcome(
        ImmutableArray<ScheduledTaskItem> Items,
        CollectionItemStatus Status,
        int FailedCount);

    public sealed record InfrastructureHealthOutcome(
        string? Pagefile, CollectionItemStatus PagefileStatus,
        string? Hiberfil, CollectionItemStatus HiberfilStatus,
        string? EfiPartition, CollectionItemStatus EfiPartitionStatus,
        string? LastWake, CollectionItemStatus LastWakeStatus);

    public static ImmutableArray<ScheduledTaskItem> QueryScheduledTasks(List<CollectionErrorDetail> errors, CancellationToken ct = default) =>
        QueryScheduledTasksWithStatus(errors, ct).Items;

    public static async Task<(ScheduledTasksQueryOutcome Outcome, bool TimedOut, bool Detached)> QueryScheduledTasksWithStatusAsync(
        List<CollectionErrorDetail> errors,
        DateTimeOffset deadlineUtc,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var remaining = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 2);
        if (remaining <= TimeSpan.Zero)
        {
            errors.Add(MakeTimeoutErr("TaskScheduler:Schedule.Service", null, detached: false));
            return (new ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, CollectionItemStatus.Failed, 1), true, false);
        }

        // Thread-safe queue so a late/detached COM worker cannot race against errors.AddRange().
        var localErrors = new ConcurrentQueue<CollectionErrorDetail>();
        using var innerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        innerCts.CancelAfter(remaining);
        var isolated = await WindowsCimSystemQueryClient.RunWithIsolatedTimeoutAsync(
            () => QueryScheduledTasksWithStatusCore(e => localErrors.Enqueue(e), innerCts.Token),
            "TaskScheduler:Schedule.Service",
            remaining,
            ct).ConfigureAwait(false);

        while (localErrors.TryDequeue(out var err))
            errors.Add(err);

        if (isolated.Succeeded && isolated.Value is not null)
            return (isolated.Value, false, false);

        if (isolated.TimedOut)
        {
            var lateCountNote = localErrors.IsEmpty ? string.Empty : $" (lateErrors={localErrors.Count})";
            errors.Add(MakeTimeoutErr("TaskScheduler:Schedule.Service", isolated.Error, isolated.BackgroundWorkerStillRunning, lateCountNote));
            return (new ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, CollectionItemStatus.Failed, 1), true, isolated.BackgroundWorkerStillRunning);
        }

        if (isolated.Error is not null)
            RecordError(errors, "TaskScheduler:Schedule.Service", isolated.Error);
        var errStatus = isolated.Error is not null
            ? NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, isolated.Error)
            : CollectionItemStatus.Failed;
        return (new ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, errStatus, 1), false, false);
    }

    public static ScheduledTasksQueryOutcome QueryScheduledTasksWithStatus(List<CollectionErrorDetail> errors, CancellationToken ct = default)
        => QueryScheduledTasksWithStatusCore(errors.Add, ct);

    private static ScheduledTasksQueryOutcome QueryScheduledTasksWithStatusCore(Action<CollectionErrorDetail> recordErr, CancellationToken ct)
    {
        var list = ImmutableArray.CreateBuilder<ScheduledTaskItem>();
        int failedCount = 0;
        object? svcObj = null;
        object? rootObj = null;
        try
        {
            var tType = Type.GetTypeFromProgID("Schedule.Service");
            if (tType is null)
                return new ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, CollectionItemStatus.Unsupported, 0);

            svcObj = Activator.CreateInstance(tType);
            if (svcObj is null)
                return new ScheduledTasksQueryOutcome(ImmutableArray<ScheduledTaskItem>.Empty, CollectionItemStatus.Unavailable, 0);

            dynamic svc = svcObj;
            svc.Connect();
            rootObj = svc.GetFolder("\\");
            EnumTaskFolder(rootObj, list, recordErr, ref failedCount, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            failedCount++;
            RecordErrorTo(recordErr, "TaskScheduler:Schedule.Service", ex);
            var errStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            return new ScheduledTasksQueryOutcome(list.ToImmutable(), list.Count > 0 ? CollectionItemStatus.Partial : errStatus, failedCount);
        }
        finally
        {
            SafeReleaseCom(rootObj);
            SafeReleaseCom(svcObj);
        }

        var status = failedCount == 0
            ? CollectionItemStatus.Success
            : (list.Count > 0 ? CollectionItemStatus.Partial : CollectionItemStatus.Failed);
        return new ScheduledTasksQueryOutcome(list.ToImmutable(), status, failedCount);
    }

    private static void EnumTaskFolder(dynamic folder, ImmutableArray<ScheduledTaskItem>.Builder list, Action<CollectionErrorDetail> recordErr, ref int failedCount, CancellationToken ct)
    {
        if (list.Count >= 64) return;
        ct.ThrowIfCancellationRequested();
        string folderPath = folder.Path ?? "\\";
        if (folderPath.StartsWith("\\Microsoft", StringComparison.OrdinalIgnoreCase))
            return;

        object? tasksObj = null;
        try
        {
            tasksObj = folder.GetTasks(0);
            foreach (dynamic task in (System.Collections.IEnumerable)tasksObj!)
            {
                object? defObj = null;
                object? actionsObj = null;
                try
                {
                    if (list.Count >= 64) break;
                    ct.ThrowIfCancellationRequested();
                    bool enabled;
                    try { enabled = (bool)task.Enabled; }
                    catch (Exception ex)
                    {
                        failedCount++;
                        RecordErrorTo(recordErr, $"TaskScheduler:TaskEnabled({folderPath})", ex);
                        continue;
                    }
                    if (!enabled) continue;

                    string name = task.Name ?? "-";
                    string path = task.Path ?? folderPath;
                    int stateInt = 0;
                    try { stateInt = (int)task.State; }
                    catch (Exception ex)
                    {
                        failedCount++;
                        RecordErrorTo(recordErr, $"TaskScheduler:TaskState({path})", ex);
                    }
                    string state = stateInt switch { 1 => "Disabled", 2 => "Queued", 3 => "Ready", 4 => "Running", _ => "Unknown" };
                    string? author = null;
                    string? action = null;
                    try
                    {
                        defObj = task.Definition;
                        dynamic def = defObj!;
                        author = def.RegistrationInfo?.Author;
                        actionsObj = def.Actions;
                        foreach (dynamic act in (System.Collections.IEnumerable)actionsObj!)
                        {
                            try
                            {
                                if (act.Type == 0) // TASK_ACTION_EXEC
                                {
                                    action = ScrubActionSecrets($"{act.Path} {act.Arguments}".Trim());
                                    break;
                                }
                            }
                            finally { SafeReleaseCom(act); }
                        }
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        RecordErrorTo(recordErr, $"TaskScheduler:TaskDefinition({path})", ex);
                    }
                    list.Add(new ScheduledTaskItem(name, path, state, author, action));
                }
                finally
                {
                    SafeReleaseCom(actionsObj);
                    SafeReleaseCom(defObj);
                    SafeReleaseCom(task);
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            failedCount++;
            RecordErrorTo(recordErr, $"TaskScheduler:GetTasks({folderPath})", ex);
        }
        finally { SafeReleaseCom(tasksObj); }

        object? subFoldersObj = null;
        try
        {
            subFoldersObj = folder.GetFolders(0);
            foreach (dynamic sub in (System.Collections.IEnumerable)subFoldersObj!)
            {
                try
                {
                    if (list.Count >= 64) break;
                    EnumTaskFolder(sub, list, recordErr, ref failedCount, ct);
                }
                finally { SafeReleaseCom(sub); }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            failedCount++;
            RecordErrorTo(recordErr, $"TaskScheduler:GetFolders({folderPath})", ex);
        }
        finally { SafeReleaseCom(subFoldersObj); }
    }

    public static ImmutableArray<HijackAuditItem> QueryHijackAudits(List<CollectionErrorDetail> errors)
    {
        var list = ImmutableArray.CreateBuilder<HijackAuditItem>();
        try
        {
            const string ifeoPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Image File Execution Options";
            using var ifeoKey = Registry.LocalMachine.OpenSubKey(ifeoPath, false);
            if (ifeoKey is not null)
            {
                foreach (var subName in ifeoKey.GetSubKeyNames())
                {
                    using var sub = ifeoKey.OpenSubKey(subName, false);
                    var dbg = sub?.GetValue("Debugger")?.ToString();
                    if (!string.IsNullOrWhiteSpace(dbg))
                        list.Add(new HijackAuditItem("IFEO Debugger", subName, dbg, $@"HKLM\{ifeoPath}\{subName}"));
                }
            }
        }
        catch (Exception ex) { RecordError(errors, "Registry:IFEO", ex); }

        try
        {
            const string winPath = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Windows";
            using var winKey = Registry.LocalMachine.OpenSubKey(winPath, false);
            var appInit = winKey?.GetValue("AppInit_DLLs")?.ToString();
            var loadFlag = winKey?.GetValue("LoadAppInit_DLLs");
            if (!string.IsNullOrWhiteSpace(appInit) && loadFlag is int lf && lf != 0)
                list.Add(new HijackAuditItem("AppInit_DLLs", "LoadAppInit_DLLs=1", appInit, $@"HKLM\{winPath}"));
        }
        catch (Exception ex) { RecordError(errors, "Registry:AppInit_DLLs", ex); }

        return list.ToImmutable();
    }

    public static ImmutableArray<UpdateTimelineItem> QueryUpdateAndDriverTimeline(List<CollectionErrorDetail> errors, CancellationToken ct = default)
    {
        var list = ImmutableArray.CreateBuilder<UpdateTimelineItem>();
        try
        {
            using var wuKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\Results\Install", false);
            var lastOk = wuKey?.GetValue("LastSuccessTime")?.ToString();
            if (!string.IsNullOrWhiteSpace(lastOk))
                list.Add(new UpdateTimelineItem(lastOk, "Windows Update 最近安装成功时间", "Success", "Registry:WindowsUpdate"));
        }
        catch (Exception ex) { RecordError(errors, "Registry:WindowsUpdate", ex); }

        try
        {
            var setupLog = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"INF\setupapi.dev.log");
            if (File.Exists(setupLog))
            {
                using var fs = new FileStream(setupLog, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                long startPos = Math.Max(0, fs.Length - 200_000);
                fs.Seek(startPos, SeekOrigin.Begin);
                using var sr = new StreamReader(fs);
                var recent = new List<UpdateTimelineItem>();
                string? currentInstallTitle = null;
                string? line;
                while ((line = sr.ReadLine()) is not null)
                {
                    ct.ThrowIfCancellationRequested();
                    if (line.StartsWith(">>>  [Device Install", StringComparison.OrdinalIgnoreCase))
                    {
                        currentInstallTitle = line.Trim('>', ' ', '[', ']');
                    }
                    else if (currentInstallTitle is not null && line.StartsWith(">>>  Section start ", StringComparison.OrdinalIgnoreCase))
                    {
                        var dt = line[19..].Trim();
                        recent.Add(new UpdateTimelineItem(dt, currentInstallTitle, "Driver/Device Install", "setupapi.dev.log"));
                        currentInstallTitle = null;
                    }
                }
                foreach (var item in recent.TakeLast(15).Reverse())
                    list.Add(item);
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, "File:setupapi.dev.log", ex); }

        return list.ToImmutable();
    }

    public static InfrastructureHealthOutcome QueryInfrastructureHealthWithStatus(List<CollectionErrorDetail>? errors = null) =>
        QueryInfrastructureHealthCore(errors, efiOverride: null);

    public static async Task<(InfrastructureHealthOutcome Outcome, bool TimedOut, bool Detached)> QueryInfrastructureHealthWithStatusAsync(
        List<CollectionErrorDetail>? errors,
        INativeSystemQueryClient cimClient,
        DateTimeOffset deadlineUtc,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        bool timedOut = false;
        bool detached = false;
        (string? Summary, CollectionItemStatus Status) efiOverride;

        var remaining = WindowsCimSystemQueryClient.AllocateSubqueryTimeout(deadlineUtc, remainingSubqueries: 3);
        if (remaining <= TimeSpan.Zero)
        {
            timedOut = true;
            errors?.Add(MakeTimeoutErr("Infrastructure:EFI(MSFT_Partition)", null, detached: false));
            efiOverride = ("Failed (Timeout before executing MSFT_Partition)", CollectionItemStatus.Failed);
        }
        else
        {
            const string espGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";
            var res = await cimClient.QueryWhereRowsAsync(
                @"root\Microsoft\Windows\Storage",
                "MSFT_Partition",
                ["DiskNumber", "PartitionNumber", "GptType", "Size"],
                $"GptType='{espGuid}'",
                remaining,
                ct).ConfigureAwait(false);

            if (res.Succeeded)
            {
                if (res.Rows.Count > 0)
                {
                    var obj = res.Rows[0];
                    var diskNum = obj.TryGetValue("DiskNumber", out var dn) ? dn?.ToString() ?? "?" : "?";
                    var partNum = obj.TryGetValue("PartitionNumber", out var pn) ? pn?.ToString() ?? "?" : "?";
                    ulong sizeBytes = obj.TryGetValue("Size", out var sz) && ulong.TryParse(sz?.ToString(), out var s) ? s : 0;
                    efiOverride = ($"EFI System Partition (GPT Type {espGuid}): Disk #{diskNum} Partition #{partNum} · {sizeBytes / (1024 * 1024)} MB", CollectionItemStatus.Success);
                }
                else
                {
                    efiOverride = ("NotFound (No GPT ESP GUID {c12a7328-...} detected)", CollectionItemStatus.NotFound);
                }
            }
            else if (res.TimedOut)
            {
                timedOut = true;
                detached = res.BackgroundWorkerStillRunning;
                errors?.Add(MakeTimeoutErr("Infrastructure:EFI(MSFT_Partition)", res.Error, res.BackgroundWorkerStillRunning));
                efiOverride = ($"Failed ({(detached ? "DetachedTimeout" : "Timeout")} on MSFT_Partition)", CollectionItemStatus.Failed);
            }
            else
            {
                if (res.Error is not null && errors is not null)
                    RecordError(errors, "Infrastructure:EFI(MSFT_Partition)", res.Error);
                var st = res.Error is not null
                    ? NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, res.Error)
                    : CollectionItemStatus.Failed;
                efiOverride = ($"{st} (MSFT_Partition inaccessible)", st);
            }
        }

        ct.ThrowIfCancellationRequested();
        var outcome = QueryInfrastructureHealthCore(errors, efiOverride);
        return (outcome, timedOut, detached);
    }

    private static InfrastructureHealthOutcome QueryInfrastructureHealthCore(
        List<CollectionErrorDetail>? errors,
        (string? Summary, CollectionItemStatus Status)? efiOverride)
    {
        string? pagefile = null;
        CollectionItemStatus pfStatus = CollectionItemStatus.NotFound;
        try
        {
            var sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var pfPath = Path.Combine(sysDrive, "pagefile.sys");
            if (File.Exists(pfPath))
            {
                var len = new FileInfo(pfPath).Length;
                pagefile = $"{pfPath} ({len / (1024.0 * 1024 * 1024):0.00} GB)";
                pfStatus = CollectionItemStatus.Success;
            }
            else
            {
                using var mm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", false);
                if (mm?.GetValue("PagingFiles") is string[] pfArr && pfArr.Length > 0)
                {
                    pagefile = string.Join(", ", pfArr);
                    pfStatus = CollectionItemStatus.Success;
                }
            }
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "Infrastructure:Pagefile", ex);
            pfStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            pagefile = pfStatus.ToString();
        }

        string? hiberfil = null;
        CollectionItemStatus hbStatus = CollectionItemStatus.NotFound;
        try
        {
            var sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var hbPath = Path.Combine(sysDrive, "hiberfil.sys");
            if (File.Exists(hbPath))
            {
                hiberfil = $"{hbPath} ({new FileInfo(hbPath).Length / (1024.0 * 1024 * 1024):0.00} GB)";
                hbStatus = CollectionItemStatus.Success;
            }
            else
            {
                hiberfil = "NotFound / Disabled";
                hbStatus = CollectionItemStatus.NotFound;
            }
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "Infrastructure:Hiberfil", ex);
            hbStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            hiberfil = hbStatus.ToString();
        }

        // Authoritative UEFI GPT EFI System Partition Type GUID check via MSFT_Partition (no FAT32/size guessing)
        string? efi = null;
        CollectionItemStatus efiStatus = CollectionItemStatus.NotFound;
        if (efiOverride.HasValue)
        {
            efi = efiOverride.Value.Summary;
            efiStatus = efiOverride.Value.Status;
        }
        else
        {
            try
            {
                const string espGuid = "{c12a7328-f81f-11d2-ba4b-00a0c93ec93b}";
                var timeout = TimeSpan.FromSeconds(8);
                var scope = new ManagementScope(@"root\Microsoft\Windows\Storage", new ConnectionOptions { Timeout = timeout });
                var query = new ObjectQuery($"SELECT DiskNumber, PartitionNumber, GptType, Size FROM MSFT_Partition WHERE GptType='{espGuid}'");
                var enumOpts = new System.Management.EnumerationOptions { Timeout = timeout, ReturnImmediately = true, Rewindable = false };
                using var searcher = new ManagementObjectSearcher(scope, query, enumOpts);
                foreach (ManagementBaseObject obj in searcher.Get())
                {
                    using (obj)
                    {
                        var diskNum = obj["DiskNumber"]?.ToString() ?? "?";
                        var partNum = obj["PartitionNumber"]?.ToString() ?? "?";
                        ulong sizeBytes = ulong.TryParse(obj["Size"]?.ToString(), out var s) ? s : 0;
                        efi = $"EFI System Partition (GPT Type {espGuid}): Disk #{diskNum} Partition #{partNum} · {sizeBytes / (1024 * 1024)} MB";
                        efiStatus = CollectionItemStatus.Success;
                        break;
                    }
                }
                if (efiStatus == CollectionItemStatus.NotFound)
                    efi = "NotFound (No GPT ESP GUID {c12a7328-...} detected)";
            }
            catch (Exception ex)
            {
                if (errors is not null) RecordError(errors, "Infrastructure:EFI(MSFT_Partition)", ex);
                efiStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, ex);
                efi = $"{efiStatus} (MSFT_Partition inaccessible)";
            }
        }

        string? lastWake = null;
        CollectionItemStatus wakeStatus = CollectionItemStatus.NotFound;
        try
        {
            var q = EvtQuery(IntPtr.Zero, "System", "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]", 0x1 | 0x200);
            if (q == IntPtr.Zero)
            {
                int w32 = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                wakeStatus = w32 == 5 || w32 == 1314 ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed;
                if (errors is not null)
                    errors.Add(new CollectionErrorDetail { DataSource = "EventLog:Power-Troubleshooter", ErrorCode = $"Win32_{w32}", RawErrorMessage = $"EvtQuery failed (Win32={w32})." });
                lastWake = $"{wakeStatus} (Win32={w32})";
            }
            else
            {
                try
                {
                    var events = new IntPtr[1];
                    if (EvtNext(q, 1, events, 2000, 0, out int returned))
                    {
                        if (returned > 0 && events[0] != IntPtr.Zero)
                        {
                            try
                            {
                                EvtRender(IntPtr.Zero, events[0], 1, 0, null, out int bufUsed, out _);
                                if (bufUsed > 0)
                                {
                                    var sb = new System.Text.StringBuilder(bufUsed / 2 + 2);
                                    if (EvtRender(IntPtr.Zero, events[0], 1, sb.Capacity * 2, sb, out _, out _))
                                    {
                                        var xml = System.Xml.Linq.XDocument.Parse(sb.ToString());
                                        var timeStr = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "TimeCreated")?.Attribute("SystemTime")?.Value;
                                        var wakeSource = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && string.Equals(e.Attribute("Name")?.Value, "WakeSourceText", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                                        var wakeType = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && string.Equals(e.Attribute("Name")?.Value, "WakeSourceType", StringComparison.OrdinalIgnoreCase))?.Value?.Trim();
                                        if (DateTime.TryParse(timeStr, out var dt))
                                            timeStr = dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                                        string wakeLabel = !string.IsNullOrWhiteSpace(wakeSource)
                                            ? wakeSource!
                                            : wakeType switch
                                            {
                                                "0" => "Unknown (WakeSourceType=0)",
                                                "1" => "Power Button (Type=1)",
                                                "2" => "Fixed Function (Type=2)",
                                                "3" => "Device (Type=3)",
                                                "4" => "Timer (Type=4)",
                                                "5" => "Battery (Type=5)",
                                                _ => "NotReported (EventID=1)"
                                            };
                                        lastWake = $"{timeStr ?? "-"} · WakeSource={wakeLabel}";
                                        wakeStatus = CollectionItemStatus.Success;
                                    }
                                    else
                                    {
                                        int w32 = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                                        wakeStatus = CollectionItemStatus.Failed;
                                        if (errors is not null)
                                            errors.Add(new CollectionErrorDetail { DataSource = "EventLog:Power-Troubleshooter", ErrorCode = $"Win32_{w32}", RawErrorMessage = $"EvtRender failed (Win32={w32})." });
                                    }
                                }
                            }
                            finally
                            {
                                EvtClose(events[0]);
                            }
                        }
                    }
                    else
                    {
                        int w32 = System.Runtime.InteropServices.Marshal.GetLastWin32Error();
                        if (w32 == 259 || w32 == 0) // ERROR_NO_MORE_ITEMS
                        {
                            wakeStatus = CollectionItemStatus.NotFound;
                            lastWake = "NotFound (No Power-Troubleshooter EventID=1)";
                        }
                        else
                        {
                            wakeStatus = w32 == 5 || w32 == 1314 ? CollectionItemStatus.PermissionDenied : CollectionItemStatus.Failed;
                            if (errors is not null)
                                errors.Add(new CollectionErrorDetail { DataSource = "EventLog:Power-Troubleshooter", ErrorCode = $"Win32_{w32}", RawErrorMessage = $"EvtNext failed (Win32={w32})." });
                            lastWake = $"{wakeStatus} (Win32={w32})";
                        }
                    }
                }
                finally
                {
                    EvtClose(q);
                }
            }
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "EventLog:Power-Troubleshooter", ex);
            wakeStatus = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
            lastWake = wakeStatus.ToString();
        }

        return new InfrastructureHealthOutcome(pagefile, pfStatus, hiberfil, hbStatus, efi, efiStatus, lastWake, wakeStatus);
    }

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr EvtQuery(IntPtr session, string path, string query, uint flags);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtNext(IntPtr resultSet, int eventArraySize, IntPtr[] eventArray, int timeout, uint flags, out int returned);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool EvtRender(IntPtr context, IntPtr fragment, uint flags, int bufferSize, System.Text.StringBuilder? buffer, out int bufferUsed, out int propertyCount);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtClose(IntPtr handle);

    private static CollectionErrorDetail MakeTimeoutErr(string src, Exception? ex, bool detached, string extraNote = "") => new()
    {
        DataSource = src,
        ErrorCode = detached ? "MODULE_TIMEOUT_DETACHED" : "SUBQUERY_TIMEOUT",
        RawErrorMessage = (ex?.Message ?? $"Module deadline expired before executing {src}.") + extraNote,
        ExceptionType = ex?.GetType().FullName ?? nameof(TimeoutException)
    };

    private static void RecordError(List<CollectionErrorDetail> errors, string source, Exception ex)
        => RecordErrorTo(errors.Add, source, ex);

    private static void RecordErrorTo(Action<CollectionErrorDetail> recordErr, string source, Exception ex)
    {
        var classified = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
        recordErr(new CollectionErrorDetail
        {
            DataSource = source,
            ErrorCode = classified == CollectionItemStatus.PermissionDenied ? "PermissionDenied" : $"HResult_0x{ex.HResult:X8}",
            RawErrorMessage = ex.Message,
            ExceptionType = ex.GetType().FullName,
            HResult = ex.HResult
        });
    }
}
