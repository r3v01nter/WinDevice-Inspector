using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Win32;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.WindowsSystem;

public sealed record RuntimeScanOutcome(
    ImmutableArray<RuntimeEnvironmentItem> Items,
    CollectionItemStatus Status,
    ImmutableArray<CollectionErrorDetail> Errors);

/// <summary>
/// Pure read-only scanner for installed Windows runtimes, frameworks, and AI/dev toolchains
/// (VC++ Redistributables, .NET Runtime/SDK/Framework, WebView2, Windows App Runtime,
/// DirectX/Vulkan/OpenCL, Python/Node/Git/Java) with install/reference dates and error diagnostics.
/// Never spawns external processes or writes to disk/registry.
/// </summary>
public static class RuntimeEnvironmentScanner
{
    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public static RuntimeScanOutcome Scan(CancellationToken ct)
    {
        var results = new List<RuntimeEnvironmentItem>();
        var errors = new List<CollectionErrorDetail>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void AddUnique(RuntimeEnvironmentItem item)
        {
            var key = $"{item.Category}|{item.Name}|{item.Version}|{item.Architecture}";
            if (seen.Add(key))
                results.Add(item);
        }

        // 1. Uninstall Registry (64-bit HKLM, 32-bit HKLM, HKCU)
        ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM64", AddUnique, errors, ct);
        ScanUninstallHive(RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM32", AddUnique, errors, ct);
        ScanUninstallHive(RegistryHive.CurrentUser, RegistryView.Default, "HKCU", AddUnique, errors, ct);

        // 2. .NET Shared Runtimes & SDKs on disk
        ScanDotNetDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "x64", AddUnique, errors, ct);
        ScanDotNetDirectory(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "x86", AddUnique, errors, ct);

        // 3. .NET Framework 4.x Release key
        ScanDotNetFramework4(AddUnique, errors);

        // 4. Graphics & Compute Runtimes (DirectX, Vulkan, OpenCL)
        ScanGraphicsAndCompute(AddUnique, errors);

        // 5. Common AI Agent / Dev CLI Tools on PATH (pure FileVersionInfo, zero child processes)
        ScanPathToolchains(Environment.GetEnvironmentVariable("PATH"), AddUnique, errors, ct);

        var sorted = results
            .OrderBy(r => r.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(r => r.Version, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var status = errors.Count == 0
            ? (sorted.IsEmpty ? CollectionItemStatus.NotFound : CollectionItemStatus.Success)
            : (sorted.IsEmpty ? DetermineAllFailedStatus(errors) : CollectionItemStatus.Partial);

        return new RuntimeScanOutcome(sorted, status, errors.ToImmutableArray());
    }

    private static CollectionItemStatus DetermineAllFailedStatus(List<CollectionErrorDetail> errors)
    {
        if (errors.Any(e => string.Equals(e.ErrorCode, "PermissionDenied", StringComparison.OrdinalIgnoreCase)))
            return CollectionItemStatus.PermissionDenied;
        return CollectionItemStatus.Failed;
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

    private static void ScanUninstallHive(
        RegistryHive hive,
        RegistryView view,
        string hiveTag,
        Action<RuntimeEnvironmentItem> add,
        List<CollectionErrorDetail> errors,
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

                    var (normDate, dateSource) = ResolveDate(rawDate, installLoc, null, errors);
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
                catch (Exception ex) { RecordError(errors, $"Registry:{hiveTag}\\Uninstall\\{subName}", ex); }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { RecordError(errors, $"Registry:{hiveTag}\\Uninstall", ex); }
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

    public static void ScanDotNetDirectory(string? programFiles, string arch, Action<RuntimeEnvironmentItem> add, List<CollectionErrorDetail> errors, CancellationToken ct)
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
                    var (d, ds) = ResolveDate(null, verDir, null, errors);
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
            catch (Exception ex) { RecordError(errors, $"FileSystem:{packDir}", ex); }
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
                    var (d, ds) = ResolveDate(null, verDir, null, errors);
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
            catch (Exception ex) { RecordError(errors, $"FileSystem:{sdkRoot}", ex); }
        }
    }

    private static void ScanDotNetFramework4(Action<RuntimeEnvironmentItem> add, List<CollectionErrorDetail> errors)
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
        catch (Exception ex) { RecordError(errors, @"Registry:HKLM\SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full", ex); }
    }

    private static void ScanGraphicsAndCompute(Action<RuntimeEnvironmentItem> add, List<CollectionErrorDetail> errors)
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
        catch (Exception ex) { RecordError(errors, @"Registry:SOFTWARE\Microsoft\DirectX", ex); }

        ProbeSystemDll("GraphicsRuntime", "Vulkan Loader (vulkan-1.dll)", "vulkan-1.dll", add, errors);
        ProbeSystemDll("GraphicsRuntime", "OpenCL ICD (OpenCL.dll)", "OpenCL.dll", add, errors);
    }

    private static void ProbeSystemDll(string category, string displayName, string fileName, Action<RuntimeEnvironmentItem> add, List<CollectionErrorDetail> errors)
    {
        var path = Path.Combine(Environment.SystemDirectory, fileName);
        try
        {
            if (!File.Exists(path)) return;
            var fvi = FileVersionInfo.GetVersionInfo(path);
            var ver = !string.IsNullOrWhiteSpace(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : fvi.FileVersion?.Trim();
            var (d, ds) = ResolveDate(null, null, path, errors);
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
        catch (Exception ex) { RecordError(errors, $"System32:{path}", ex); }
    }

    public static void ScanPathToolchains(string? pathEnv, Action<RuntimeEnvironmentItem> add, List<CollectionErrorDetail> errors, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pathEnv)) return;

        string[] targets = ["python.exe", "node.exe", "git.exe", "pwsh.exe"];
        var foundTargets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!Directory.Exists(dir)) continue;
            }
            catch (Exception ex)
            {
                RecordError(errors, $"PATH:{dir}", ex);
                continue;
            }

            foreach (var exe in targets)
            {
                ct.ThrowIfCancellationRequested();
                if (foundTargets.Contains(exe)) continue;
                var candidate = Path.Combine(dir, exe);
                try
                {
                    if (!File.Exists(candidate)) continue;
                    foundTargets.Add(exe);
                    bool isWindowsAppsStub = candidate.Contains(@"\Microsoft\WindowsApps\", StringComparison.OrdinalIgnoreCase);
                    string? ver = null;
                    if (!isWindowsAppsStub)
                    {
                        var fvi = FileVersionInfo.GetVersionInfo(candidate);
                        ver = !string.IsNullOrWhiteSpace(fvi.ProductVersion) ? fvi.ProductVersion.Trim() : fvi.FileVersion?.Trim();
                    }
                    else
                    {
                        ver = "Microsoft Store App Execution Alias (not installed)";
                    }
                    var (d, ds) = ResolveDate(null, null, candidate, errors);
                    var friendly = Path.GetFileNameWithoutExtension(exe) switch
                    {
                        "python" => isWindowsAppsStub ? "Python Alias (WindowsApps Stub)" : "Python CLI (PATH)",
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
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) { RecordError(errors, $"PATH:{candidate}", ex); }
            }
        }
    }

    public static (string? Date, string? Source) ResolveDate(string? regInstallDate, string? dirPath, string? filePath, List<CollectionErrorDetail>? errors = null)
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
                return (File.GetLastWriteTime(filePath).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "FileLastWriteTime (Reference)");
            if (!string.IsNullOrWhiteSpace(dirPath) && Directory.Exists(dirPath))
                return (Directory.GetLastWriteTime(dirPath).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "DirLastWriteTime (Reference)");
        }
        catch (Exception ex)
        {
            if (errors is not null)
                RecordError(errors, $"Timestamp:{filePath ?? dirPath}", ex);
        }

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
