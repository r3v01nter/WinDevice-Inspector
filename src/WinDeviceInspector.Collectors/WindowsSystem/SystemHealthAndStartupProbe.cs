using System.Collections.Immutable;
using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.WindowsSystem;

internal static class SystemHealthAndStartupProbe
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

    public static ImmutableArray<StartupEntryItem> QueryStartupItems()
    {
        var list = new List<StartupEntryItem>();
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKLM-Run", list);
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKLM-RunOnce", list);
        ReadRunKey(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "HKLM-Run(x86)", list);
        ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", "HKCU-Run", list);
        ReadRunKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce", "HKCU-RunOnce", list);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "UserStartupFolder", list);
        ReadStartupFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "CommonStartupFolder", list);
        return list.Take(80).ToImmutableArray();
    }

    private static void ReadRunKey(RegistryKey root, string subKey, string scope, List<StartupEntryItem> list)
    {
        try
        {
            using var key = root.OpenSubKey(subKey, writable: false);
            if (key is null) return;
            foreach (var name in key.GetValueNames())
            {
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
        catch { /* ignore restricted subkeys */ }
    }

    private static void ReadStartupFolder(string folder, string scope, List<StartupEntryItem> list)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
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
        catch { /* ignore restricted startup folder */ }
    }

    public static ImmutableArray<NonMicrosoftServiceItem> QueryNonMicrosoftAutoServices()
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
        catch { /* non-fatal */ }
        return list.ToImmutableArray();
    }

    public static PendingRebootStatus QueryPendingReboot()
    {
        var signals = new List<string>();
        int renameCount = 0;

        try
        {
            using var cbs = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending", false);
            if (cbs is not null) signals.Add("CBS:RebootPending");
        }
        catch { }

        try
        {
            using var wu = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired", false);
            if (wu is not null) signals.Add("WindowsUpdate:RebootRequired");
        }
        catch { }

        try
        {
            using var sm = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager", false);
            if (sm?.GetValue("PendingFileRenameOperations") is string[] renames && renames.Length > 0)
            {
                renameCount = renames.Length;
                signals.Add($"SessionManager:PendingFileRenameOperations({renames.Length})");
            }
        }
        catch { }

        return new PendingRebootStatus
        {
            IsRebootPending = signals.Count > 0,
            Signals = signals.ToImmutableArray(),
            PendingFileRenameCount = renameCount,
            DataSource = "Registry(CBS/WU/SessionManager)"
        };
    }

    public static ImmutableArray<PathConflictItem> QueryPathConflicts()
    {
        var results = new List<PathConflictItem>();
        try
        {
            var rawPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
            var dirs = rawPath.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Where(d => !string.IsNullOrWhiteSpace(d))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            foreach (var tool in WatchedTools)
            {
                var found = new List<string>();
                foreach (var dir in dirs)
                {
                    try
                    {
                        var candidate = Path.Combine(dir, tool);
                        if (File.Exists(candidate))
                            found.Add(candidate);
                    }
                    catch { /* invalid path segment */ }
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
        }
        catch { /* non-fatal */ }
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
}
