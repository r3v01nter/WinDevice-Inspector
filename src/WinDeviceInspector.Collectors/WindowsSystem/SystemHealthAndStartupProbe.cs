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
