using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.WindowsSystem;

/// <summary>
/// Pure read-only scanner for installed Windows runtimes, frameworks, and AI/dev toolchains
/// (VC++ Redistributables, .NET Runtime/SDK/Framework, WebView2, Windows App Runtime,
/// DirectX/Vulkan/OpenCL, Python/Node/Git/Java) with install/update dates.
/// Never spawns external processes or writes to disk/registry.
/// </summary>
internal static class RuntimeEnvironmentScanner
{
    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static ImmutableArray<RuntimeEnvironmentItem> Scan(CancellationToken ct)
    {
        var results = new List<RuntimeEnvironmentItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddUnique(RuntimeEnvironmentItem item)
        {
            var key = $"{item.Category}|{item.Name}|{item.Version}|{item.Architecture}";
            if (seen.Add(key))
                results.Add(item);
        }

        // 1. Uninstall Registry (64-bit HKLM, 32-bit HKLM, HKCU)
        ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64", AddUnique, ct);
        ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", AddUnique, ct);
        ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Default, "HKCU", AddUnique, ct);

        // 2. .NET Shared Runtimes & SDKs on disk (catches silent Windows Update / winget patch bumps)
        ScanDotNetDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "x64", AddUnique, ct);
        ScanDotNetDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "x86", AddUnique, ct);

        // 3. .NET Framework 4.x Release key
        ScanDotNetFramework4(AddUnique);

        // 4. Graphics & Compute Runtimes (DirectX, Vulkan, OpenCL)
        ScanGraphicsAndCompute(AddUnique);

        // 5. Common AI Agent / Dev CLI Tools on PATH (pure FileVersionInfo, zero child processes)
        ScanPathToolchains(AddUnique, ct);

        return results
            .OrderBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(r => r.Version, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();
    }

    private static void ScanUninstallHive(
        RegistryHive hive,
        RegistryView view,
        string hiveTag,
        Action<RuntimeEnvironmentItem> add,
        CancellationToken ct)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstall = baseKey.OpenSubKey(UninstallSubKey, writable: false);
            if (uninstall is null) return;

            foreach (var subName in uninstall.GetSubKeyNames())
            {
                ct.ThrowIfCancellationRequested();
                try
                {
                    using var sub = uninstall.OpenSubKey(subName, writable: false);
                    if (sub is null) continue;

                    var name = sub.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    var category = ClassifyRuntimeName(name);
                    if (category is null) continue;

                    var version = sub.GetValue("DisplayVersion")?.ToString()?.Trim();
                    var rawDate = sub.GetValue("InstallDate")?.ToString()?.Trim();
                    var installLoc = sub.GetValue("InstallLocation")?.ToString()?.Trim();

                    var (normDate, dateSource) = ResolveDate(rawDate, installLoc, null);
                    var arch = InferArch(name, hiveTag);

                    add(new RuntimeEnvironmentItem
                    {
                        Category = category,
                        Name = name,
                        Version = string.IsNullOrWhiteSpace(version) ? null : version,
                        Architecture = arch,
                        InstallOrUpdateDate = normDate,
                        DateSource = dateSource,
                        InstallLocation = string.IsNullOrWhiteSpace(installLoc) ? null : installLoc,
                        DataSource = $"Registry:{hiveTag}\\Uninstall"
                    });
                }
                catch (OperationCanceledException) { throw; }
                catch { /* unreadable subkey */ }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { /* hive unavailable */ }
    }

    private static string? ClassifyRuntimeName(string name)
    {
        if (name.Contains("Visual C++", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("Runtime", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("可再发行", StringComparison.OrdinalIgnoreCase)))
            return "VC++";

        if (name.Contains(".NET", StringComparison.OrdinalIgnoreCase) &&
            (name.Contains("Runtime", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("SDK", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("Hosting Bundle", StringComparison.OrdinalIgnoreCase) ||
             name.Contains("Targeting Pack", StringComparison.OrdinalIgnoreCase)))
            return "DotNet";

        if (name.Contains("WebView2", StringComparison.OrdinalIgnoreCase))
            return "WebView2";

        if (name.Contains("Windows App Runtime", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Windows Desktop Runtime", StringComparison.OrdinalIgnoreCase))
            return "WindowsAppRuntime";

        if (name.Contains("Python", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Node.js", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Git ", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name, "Git", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("OpenJDK", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Java ", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("CUDA", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Vulkan", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("DirectX", StringComparison.OrdinalIgnoreCase))
            return "DevToolchain";

        return null;
    }

    private static void ScanDotNetDirectory(string? programFiles, string arch, Action<RuntimeEnvironmentItem> add, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(programFiles)) return;
        var dotnetRoot = Path.Combine(programFiles, "dotnet");
        if (!Directory.Exists(dotnetRoot)) return;

        string[] sharedPacks = ["Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App", "Microsoft.AspNetCore.App"];
        foreach (var pack in sharedPacks)
        {
            var packDir = Path.Combine(dotnetRoot, "shared", pack);
            if (!Directory.Exists(packDir)) continue;
            try
            {
                foreach (var verDir in Directory.EnumerateDirectories(packDir))
                {
                    ct.ThrowIfCancellationRequested();
                    var ver = Path.GetFileName(verDir);
                    if (string.IsNullOrWhiteSpace(ver)) continue;
                    var (d, ds) = ResolveDate(null, verDir, null);
                    add(new RuntimeEnvironmentItem
                    {
                        Category = "DotNet",
                        Name = $"{pack} ({arch})",
                        Version = ver,
                        Architecture = arch,
                        InstallOrUpdateDate = d,
                        DateSource = ds,
                        InstallLocation = verDir,
                        DataSource = "FileSystem:dotnet/shared"
                    });
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }

        var sdkRoot = Path.Combine(dotnetRoot, "sdk");
        if (Directory.Exists(sdkRoot))
        {
            try
            {
                foreach (var verDir in Directory.EnumerateDirectories(sdkRoot))
                {
                    ct.ThrowIfCancellationRequested();
                    var ver = Path.GetFileName(verDir);
                    if (string.IsNullOrWhiteSpace(ver)) continue;
                    var (d, ds) = ResolveDate(null, verDir, null);
                    add(new RuntimeEnvironmentItem
                    {
                        Category = "DotNet",
                        Name = $".NET SDK ({arch})",
                        Version = ver,
                        Architecture = arch,
                        InstallOrUpdateDate = d,
                        DateSource = ds,
                        InstallLocation = verDir,
                        DataSource = "FileSystem:dotnet/sdk"
                    });
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }
    }

    private static void ScanDotNetFramework4(Action<RuntimeEnvironmentItem> add)
    {
        try
        {
            using var ndp = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", writable: false);
            if (ndp is null) return;
            var release = ndp.GetValue("Release") as int?;
            var ver = ndp.GetValue("Version")?.ToString()?.Trim();
            var friendly = release switch
            {
                >= 533320 => "4.8.1+",
                >= 528040 => "4.8",
                >= 461808 => "4.7.2",
                >= 461308 => "4.7.1",
                >= 460798 => "4.7",
                >= 394802 => "4.6.2",
                >= 394254 => "4.6.1",
                >= 393295 => "4.6",
                >= 379893 => "4.5.2",
                _ => ver ?? "4.x"
            };
            add(new RuntimeEnvironmentItem
            {
                Category = "DotNetFramework",
                Name = $".NET Framework {friendly}",
                Version = ver ?? release?.ToString(CultureInfo.InvariantCulture),
                Architecture = "AnyCPU",
                InstallOrUpdateDate = null,
                DateSource = "Registry:NDP\\v4\\Full",
                InstallLocation = ndp.GetValue("InstallPath")?.ToString(),
                DataSource = "Registry:NDP\\v4\\Full"
            });
        }
        catch { }
    }

    private static void ScanGraphicsAndCompute(Action<RuntimeEnvironmentItem> add)
    {
        try
        {
            using var dx = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\DirectX", writable: false);
            var dxVer = dx?.GetValue("Version")?.ToString()?.Trim();
            if (!string.IsNullOrWhiteSpace(dxVer))
            {
                add(new RuntimeEnvironmentItem
                {
                    Category = "GraphicsRuntime",
                    Name = "Microsoft DirectX",
                    Version = dxVer,
                    Architecture = "OS",
                    InstallOrUpdateDate = null,
                    DateSource = "Registry:DirectX",
                    DataSource = "Registry:SOFTWARE\\Microsoft\\DirectX"
                });
            }
        }
        catch { }

        ProbeSystemDll("GraphicsRuntime", "Vulkan Loader (vulkan-1.dll)", "vulkan-1.dll", add);
        ProbeSystemDll("GraphicsRuntime", "OpenCL ICD (OpenCL.dll)", "OpenCL.dll", add);
    }

    private static void ProbeSystemDll(string category, string displayName, string fileName, Action<RuntimeEnvironmentItem> add)
    {
        try
        {
            var path = Path.Combine(Environment.SystemDirectory, fileName);
            if (!File.Exists(path)) return;
            var fvi = FileVersionInfo.GetVersionInfo(path);
            var ver = !string.IsNullOrWhiteSpace(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : fvi.FileVersion?.Trim();
            var (d, ds) = ResolveDate(null, null, path);
            add(new RuntimeEnvironmentItem
            {
                Category = category,
                Name = displayName,
                Version = ver,
                Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
                InstallOrUpdateDate = d,
                DateSource = ds,
                InstallLocation = path,
                DataSource = "FileSystem:System32"
            });
        }
        catch { }
    }

    private static void ScanPathToolchains(Action<RuntimeEnvironmentItem> add, CancellationToken ct)
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv)) return;

        string[] targets = ["python.exe", "node.exe", "git.exe", "pwsh.exe"];
        var foundTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ct.ThrowIfCancellationRequested();
            if (!Directory.Exists(dir)) continue;

            foreach (var exe in targets)
            {
                if (foundTargets.Contains(exe)) continue;
                var candidate = Path.Combine(dir, exe);
                if (!File.Exists(candidate)) continue;

                foundTargets.Add(exe);
                try
                {
                    var fvi = FileVersionInfo.GetVersionInfo(candidate);
                    var ver = !string.IsNullOrWhiteSpace(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : fvi.FileVersion?.Trim();
                    var (d, ds) = ResolveDate(null, null, candidate);
                    var friendly = Path.GetFileNameWithoutExtension(exe) switch
                    {
                        "python" => "Python CLI (PATH)",
                        "node" => "Node.js CLI (PATH)",
                        "git" => "Git CLI (PATH)",
                        "pwsh" => "PowerShell 7+ (PATH)",
                        _ => exe
                    };
                    add(new RuntimeEnvironmentItem
                    {
                        Category = "DevToolchain",
                        Name = friendly,
                        Version = ver,
                        Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
                        InstallOrUpdateDate = d,
                        DateSource = ds,
                        InstallLocation = candidate,
                        DataSource = "PATH:FileVersionInfo"
                    });
                }
                catch { }
            }
        }
    }

    private static (string? Date, string? Source) ResolveDate(string? regInstallDate, string? dirPath, string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(regInstallDate))
        {
            if (DateTime.TryParseExact(regInstallDate, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
                return (dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Registry:InstallDate");
            if (DateTime.TryParse(regInstallDate, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dtAny))
                return (dtAny.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "Registry:InstallDate");
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                return (File.GetLastWriteTime(filePath).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "FileTimestamp");
            if (!string.IsNullOrWhiteSpace(dirPath) && Directory.Exists(dirPath))
                return (Directory.GetLastWriteTime(dirPath).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "DirectoryTimestamp");
        }
        catch { }

        return (null, null);
    }

    private static string InferArch(string name, string hiveTag)
    {
        if (name.Contains("x64", StringComparison.OrdinalIgnoreCase) || name.Contains("64-bit", StringComparison.OrdinalIgnoreCase))
            return "x64";
        if (name.Contains("x86", StringComparison.OrdinalIgnoreCase) || name.Contains("32-bit", StringComparison.OrdinalIgnoreCase))
            return "x86";
        if (name.Contains("ARM64", StringComparison.OrdinalIgnoreCase))
            return "ARM64";
        return hiveTag == "HKLM32" ? "x86" : "OS";
    }
}
