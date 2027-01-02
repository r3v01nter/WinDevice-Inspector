using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace WinDeviceInspector.App.Startup;

public enum ElevationStatus
{
    AlreadyElevated = 0,
    AutoElevateSuppressed = 1,
    ElevatedProcessStarted = 2,
    UserDeclinedUac = 3,
    ProcessPathUnavailable = 4,
    LaunchFailed = 5
}

public sealed record ElevationAttemptResult(
    ElevationStatus Status,
    string? PortableRoot,
    int? NativeErrorCode = null,
    int? HResult = null,
    string? ErrorMessage = null);

public static class ElevationBootstrapper
{
    public const int ErrorCancelled = 1223;

    public static bool IsCurrentProcessAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static ElevationAttemptResult TryAutoElevateOnStartup(string[] args, bool suppressAutoElevate = false)
    {
        var noAuto = suppressAutoElevate || args.Any(a => string.Equals(a, "--no-auto-elevate", StringComparison.OrdinalIgnoreCase));
        var processPath = Environment.ProcessPath;
        var portableRoot = ResolvePortableRoot(args, processPath);

        if (IsCurrentProcessAdministrator())
            return new ElevationAttemptResult(ElevationStatus.AlreadyElevated, portableRoot);
        if (noAuto)
            return new ElevationAttemptResult(ElevationStatus.AutoElevateSuppressed, portableRoot);
        if (string.IsNullOrWhiteSpace(processPath) || !File.Exists(processPath))
            return new ElevationAttemptResult(ElevationStatus.ProcessPathUnavailable, portableRoot, ErrorMessage: "Environment.ProcessPath unavailable.");

        var psi = new ProcessStartInfo
        {
            FileName = processPath,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = portableRoot ?? AppContext.BaseDirectory
        };
        if (!string.IsNullOrWhiteSpace(portableRoot))
        {
            psi.ArgumentList.Add("--portable-root");
            psi.ArgumentList.Add(portableRoot);
        }
        psi.ArgumentList.Add("--no-auto-elevate");

        try
        {
            using var proc = Process.Start(psi);
            return proc is null
                ? new ElevationAttemptResult(ElevationStatus.LaunchFailed, portableRoot, ErrorMessage: "Process.Start returned null.")
                : new ElevationAttemptResult(ElevationStatus.ElevatedProcessStarted, portableRoot);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == ErrorCancelled)
        {
            return new ElevationAttemptResult(ElevationStatus.UserDeclinedUac, portableRoot, ex.NativeErrorCode, ex.HResult, ex.Message);
        }
        catch (Win32Exception ex)
        {
            return new ElevationAttemptResult(ElevationStatus.LaunchFailed, portableRoot, ex.NativeErrorCode, ex.HResult, ex.Message);
        }
        catch (Exception ex)
        {
            return new ElevationAttemptResult(ElevationStatus.LaunchFailed, portableRoot, null, ex.HResult, $"{ex.GetType().FullName}: {ex.Message}");
        }
    }

    private static string? ResolvePortableRoot(string[] args, string? processPath)
    {
        for (int i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--portable-root", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(args[i + 1]))
            {
                if (TryValidatePortableRootDir(args[i + 1], out var validRoot))
                    return validRoot;
                break;
            }
        }
        return !string.IsNullOrWhiteSpace(processPath) ? Path.GetDirectoryName(processPath) : AppContext.BaseDirectory;
    }

    internal static bool TryValidatePortableRootDir(string? candidate, out string? fullPath)
    {
        fullPath = null;
        if (string.IsNullOrWhiteSpace(candidate)) return false;
        try
        {
            if (!Path.IsPathRooted(candidate)) return false;
            var fp = Path.GetFullPath(candidate);
            if (!Directory.Exists(fp)) return false;
            if ((File.GetAttributes(fp) & FileAttributes.ReparsePoint) != 0) return false;
            fullPath = fp;
            return true;
        }
        catch
        {
            return false;
        }
    }
}
