using System.Collections.Immutable;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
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
            using var searcher = new ManagementObjectSearcher(
                @"root\CIMV2",
                "SELECT Name, DisplayName, State, StartMode, ExitCode, PathName FROM Win32_Service WHERE StartMode='Auto'");
            using var results = searcher.Get();
            foreach (ManagementObject obj in results)
            {
                ct.ThrowIfCancellationRequested();
                var bin = obj["PathName"]?.ToString()?.Trim();
                if (!string.IsNullOrWhiteSpace(bin) &&
                    (bin.Contains(@"\Windows\system32\", StringComparison.OrdinalIgnoreCase) ||
                     bin.Contains(@"\Windows\servicing\", StringComparison.OrdinalIgnoreCase) ||
                     bin.Contains(@"\Windows Defender\", StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                var svcName = obj["Name"]?.ToString()?.Trim();
                if (string.IsNullOrWhiteSpace(svcName)) continue;

                uint? exitCode = uint.TryParse(obj["ExitCode"]?.ToString(), out var ec) ? ec : null;
                list.Add(new NonMicrosoftServiceItem
                {
                    ServiceName = svcName,
                    DisplayName = obj["DisplayName"]?.ToString()?.Trim() ?? svcName,
                    State = obj["State"]?.ToString()?.Trim(),
                    StartMode = obj["StartMode"]?.ToString()?.Trim(),
                    ExitCode = exitCode,
                    BinaryPath = bin,
                    DataSource = "CIMv2:Win32_Service"
                });
                if (list.Count >= 60) break;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, @"CIMv2:Win32_Service(Auto)", ex); }
        return list.ToImmutableArray();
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

    private static string? ScrubActionSecrets(string? action) =>
        string.IsNullOrWhiteSpace(action) ? action : SecretArgRe.Replace(action, "$1<REDACTED_SECRET>");

    public static ImmutableArray<ScheduledTaskItem> QueryScheduledTasks(List<CollectionErrorDetail> errors, CancellationToken ct = default)
    {
        var list = ImmutableArray.CreateBuilder<ScheduledTaskItem>();
        object? svcObj = null;
        object? rootObj = null;
        try
        {
            var tType = Type.GetTypeFromProgID("Schedule.Service");
            if (tType is null) return ImmutableArray<ScheduledTaskItem>.Empty;
            svcObj = Activator.CreateInstance(tType);
            if (svcObj is null) return ImmutableArray<ScheduledTaskItem>.Empty;
            dynamic svc = svcObj;
            svc.Connect();
            rootObj = svc.GetFolder("\\");
            EnumTaskFolder(rootObj, list, ct);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            RecordError(errors, "TaskScheduler:Schedule.Service", ex);
        }
        finally
        {
            SafeReleaseCom(rootObj);
            SafeReleaseCom(svcObj);
        }
        return list.ToImmutable();
    }

    private static void EnumTaskFolder(dynamic folder, ImmutableArray<ScheduledTaskItem>.Builder list, CancellationToken ct)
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
                    bool enabled = false;
                    try { enabled = (bool)task.Enabled; } catch { }
                    if (!enabled) continue;

                    string name = task.Name ?? "-";
                    string path = task.Path ?? folderPath;
                    int stateInt = 0;
                    try { stateInt = (int)task.State; } catch { }
                    string state = stateInt switch { 1 => "Disabled", 2 => "Queued", 3 => "Ready", 4 => "Running", _ => stateInt.ToString() };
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
                    catch { }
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
        catch { }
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
                    EnumTaskFolder(sub, list, ct);
                }
                finally { SafeReleaseCom(sub); }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }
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

    public static (string? Pagefile, string? Hiberfil, string? EfiPartition, string? LastWake) QueryInfrastructureHealth(List<CollectionErrorDetail>? errors = null)
    {
        string? pagefile = null;
        try
        {
            var sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var pfPath = Path.Combine(sysDrive, "pagefile.sys");
            if (File.Exists(pfPath))
            {
                var len = new FileInfo(pfPath).Length;
                pagefile = $"{pfPath} ({len / (1024.0 * 1024 * 1024):0.00} GB)";
            }
            else
            {
                using var mm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management", false);
                if (mm?.GetValue("PagingFiles") is string[] pfArr && pfArr.Length > 0)
                    pagefile = string.Join(", ", pfArr);
            }
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "Infrastructure:Pagefile", ex);
            pagefile = "Unavailable";
        }

        string? hiberfil = null;
        try
        {
            var sysDrive = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
            var hbPath = Path.Combine(sysDrive, "hiberfil.sys");
            hiberfil = File.Exists(hbPath)
                ? $"{hbPath} ({new FileInfo(hbPath).Length / (1024.0 * 1024 * 1024):0.00} GB)"
                : "未启用 / 不存在";
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "Infrastructure:Hiberfil", ex);
            hiberfil = "Unavailable";
        }

        string? efi = null;
        try
        {
            using var searcher = new System.Management.ManagementObjectSearcher("SELECT Label, FileSystem, Capacity, FreeSpace, DriveLetter FROM Win32_Volume WHERE FileSystem='FAT32'");
            foreach (System.Management.ManagementBaseObject obj in searcher.Get())
            {
                if (obj["DriveLetter"] is not null) continue;
                if (ulong.TryParse(obj["Capacity"]?.ToString(), out var cap) && cap > 0 && cap <= 1_073_741_824UL)
                {
                    ulong free = ulong.TryParse(obj["FreeSpace"]?.ToString(), out var f) ? f : 0;
                    efi = $"EFI 系统分区: 总计 {cap / (1024 * 1024)} MB · 可用 {free / (1024 * 1024)} MB";
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            if (errors is not null) RecordError(errors, "Infrastructure:EFI", ex);
            efi = "Unavailable";
        }

        string? lastWake = null;
        try
        {
            var q = EvtQuery(IntPtr.Zero, "System", "*[System[Provider[@Name='Microsoft-Windows-Power-Troubleshooter'] and EventID=1]]", 0x1 | 0x200);
            if (q != IntPtr.Zero)
            {
                try
                {
                    var events = new IntPtr[1];
                    if (EvtNext(q, 1, events, 2000, 0, out int returned) && returned > 0 && events[0] != IntPtr.Zero)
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
                                    var wakeSource = xml.Descendants().FirstOrDefault(e => e.Name.LocalName == "Data" && string.Equals(e.Attribute("Name")?.Value, "WakeSourceText", StringComparison.OrdinalIgnoreCase))?.Value;
                                    if (DateTime.TryParse(timeStr, out var dt))
                                        timeStr = dt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
                                    lastWake = $"{timeStr ?? "-"} · WakeSource={wakeSource ?? "Power-Troubleshooter EventID=1"}";
                                }
                            }
                        }
                        finally
                        {
                            EvtClose(events[0]);
                        }
                    }
                }
                finally
                {
                    EvtClose(q);
                }
            }
        }
        catch { }

        return (pagefile, hiberfil, efi, lastWake);
    }

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr EvtQuery(IntPtr session, string path, string query, uint flags);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtNext(IntPtr resultSet, int eventArraySize, IntPtr[] eventArray, int timeout, uint flags, out int returned);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    private static extern bool EvtRender(IntPtr context, IntPtr fragment, uint flags, int bufferSize, System.Text.StringBuilder? buffer, out int bufferUsed, out int propertyCount);

    [System.Runtime.InteropServices.DllImport("wevtapi.dll", SetLastError = true)]
    private static extern bool EvtClose(IntPtr handle);

    private static void RecordError(List<CollectionErrorDetail> errors, string source, Exception ex)
    {
        var classified = NativeErrorClassifier.ClassifyException(NativeApiNamespace.Win32, ex);
        errors.Add(new CollectionErrorDetail
        {
            DataSource = source,
            ErrorCode = classified == CollectionItemStatus.PermissionDenied ? "PermissionDenied" : $"HResult_0x{ex.HResult:X8}",
            RawErrorMessage = ex.Message,
            ExceptionType = ex.GetType().FullName,
            HResult = ex.HResult
        });
    }
}
