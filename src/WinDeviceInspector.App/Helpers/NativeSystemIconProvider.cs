using System.Collections.Concurrent;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

using WinDeviceInspector.Core.Classification;

namespace WinDeviceInspector.App.Helpers;

/// <summary>
/// Read-only loader for authentic Windows 16x16 system, shell, and PnP device-class icons
/// from local System32 DLLs (setupapi.dll, shell32.dll, imageres.dll, ddores.dll).
/// All loaded ImageSources are frozen and memory-cached with immediate DestroyIcon cleanup
/// and silent null fallback on unsupported or restricted environments.
/// </summary>
public static class NativeSystemIconProvider
{
    private const uint ShgsiIcon = 0x00000100;
    private const uint ShgsiSmallIcon = 0x00000001;

    private static readonly ConcurrentDictionary<string, Lazy<ImageSource>> Cache = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, string> CategoryFallbackClassGuids = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Display"] = "4d36e968-e325-11ce-bfc1-08002be10318",
        ["GPU"] = "4d36e968-e325-11ce-bfc1-08002be10318",
        ["Monitor"] = "4d36e96e-e325-11ce-bfc1-08002be10318",
        ["Audio"] = "4d36e96c-e325-11ce-bfc1-08002be10318",
        ["Media"] = "4d36e96c-e325-11ce-bfc1-08002be10318",
        ["AudioEndpoint"] = "c166523c-fe0c-4a94-a586-f1a80cfbbf3e",
        ["Network"] = "4d36e972-e325-11ce-bfc1-08002be10318",
        ["Net"] = "4d36e972-e325-11ce-bfc1-08002be10318",
        ["Bluetooth"] = "e0cbf06c-cd8b-4647-bb8a-263b43f0f974",
        ["USB"] = "36fc9e60-c465-11cf-8056-444553540000",
        ["Storage"] = "4d36e967-e325-11ce-bfc1-08002be10318",
        ["DiskDrive"] = "4d36e967-e325-11ce-bfc1-08002be10318",
        ["HID"] = "745a17a0-74d3-11d0-b6fe-00a0c90f57da",
        ["Keyboard"] = "4d36e96b-e325-11ce-bfc1-08002be10318",
        ["Mouse"] = "4d36e96f-e325-11ce-bfc1-08002be10318",
        ["Battery"] = "72631e54-78a4-11d0-bcf7-00aa00b7b32a",
        ["Processor"] = "50127dc3-0f36-415e-a6cc-4cb3be910b65",
        ["Security"] = "d94ee5d8-d189-4994-83d2-f68d7d41b0e6",
        ["System"] = "4d36e97d-e325-11ce-bfc1-08002be10318"
    };

    private const string GenericSystemClassGuid = "4d36e97d-e325-11ce-bfc1-08002be10318";

    // Cached static icons for XAML static binding ({x:Static helpers:NativeSystemIconProvider.*})
    public static ImageSource? WindowAppIcon => GetStockIcon(15, small: false, targetPixels: 32);
    public static ImageSource? TabOverviewIcon => GetStockIcon(15);
    public static ImageSource? TabDiagnosticsIcon => GetDllIcon("imageres.dll", 144) ?? GetStockIcon(21);
    public static ImageSource? TabDevicesIcon => GetStockIcon(12) ?? GetDeviceClassIcon(GenericSystemClassGuid);
    public static ImageSource? TabReportsIcon => GetStockIcon(1);
    public static ImageSource? TabHistoryIcon => GetDllIcon("shell32.dll", 249) ?? GetDllIcon("shell32.dll", 316);
    public static ImageSource? TabSettingsIcon => GetDllIcon("shell32.dll", 314) ?? GetDllIcon("imageres.dll", 63);

    public static ImageSource? FullScanIcon => GetDllIcon("shell32.dll", 137) ?? GetStockIcon(174);
    public static ImageSource? TargetedScanIcon => GetDllIcon("imageres.dll", 109) ?? GetStockIcon(35);
    public static ImageSource? CancelIcon => GetDllIcon("imageres.dll", 161) ?? GetStockIcon(84);
    public static ImageSource? ExportShareableIcon => GetStockIcon(130) ?? GetDllIcon("imageres.dll", 73);
    public static ImageSource? OpenFolderIcon => GetStockIcon(4);
    public static ImageSource? OpenTxtIcon => GetStockIcon(1);
    public static ImageSource? RefreshIcon => GetDllIcon("shell32.dll", 238) ?? GetDllIcon("shell32.dll", 46);
    public static ImageSource? DeleteIcon => GetStockIcon(32) ?? GetDllIcon("imageres.dll", 161);
    public static ImageSource? SaveIcon => GetDllIcon("shell32.dll", 258) ?? GetStockIcon(173);
    public static ImageSource? SelectAllIcon => GetDllIcon("shell32.dll", 165) ?? GetStockIcon(173);
    public static ImageSource? ClearAllIcon => GetDllIcon("imageres.dll", 161) ?? GetStockIcon(84);
    public static ImageSource? SettingsAdjustIcon => GetDllIcon("shell32.dll", 314) ?? GetDllIcon("imageres.dll", 63);
    public static ImageSource? LanguageGlobeIcon => GetDllIcon("shell32.dll", 13) ?? GetStockIcon(14);
    public static ImageSource? AboutInfoIcon => GetStockIcon(79) ?? GetDllIcon("shell32.dll", 277);
    public static ImageSource? SearchIcon => GetStockIcon(22) ?? GetDllIcon("shell32.dll", 22);

    public static ImageSource? PrivilegeAdminIcon => GetStockIcon(77);
    public static ImageSource? PrivilegeUserIcon => GetStockIcon(96);

    // Hardware & subsystem icons for AIDA64-style TreeView and Summary rows
    public static ImageSource? CpuIcon => GetDeviceClassIcon("50127dc3-0f36-415e-a6cc-4cb3be910b65", "Processor");
    public static ImageSource? GpuIcon => GetDeviceClassIcon("4d36e968-e325-11ce-bfc1-08002be10318", "Display");
    public static ImageSource? DiskIcon => GetDeviceClassIcon("4d36e967-e325-11ce-bfc1-08002be10318", "Storage");
    public static ImageSource? NetIcon => GetDeviceClassIcon("4d36e972-e325-11ce-bfc1-08002be10318", "Network");
    public static ImageSource? AudioIcon => GetDeviceClassIcon("4d36e96c-e325-11ce-bfc1-08002be10318", "Audio", targetPixels: 32);
    public static ImageSource? AudioEndpointIcon => GetDeviceClassIcon("c166523c-fe0c-4a94-a586-f1a80cfbbf3e", "AudioEndpoint", targetPixels: 32);
    public static ImageSource? BluetoothAudioIcon => GetDeviceClassIcon("e0cbf06c-cd8b-4647-bb8a-263b43f0f974", "Bluetooth", targetPixels: 32);

    /// <summary>
    /// Maps organized audio endpoints and controllers to authentic Windows Device Manager / mmres.dll 32x32 icons
    /// (downscaled cleanly with HighQuality at 100%-200% DPI) with a guaranteed non-null-safe fallback chain.
    /// </summary>
    public static ImageSource? GetAudioIcon(AudioIconKind kind)
        => GetAudioIconCore(
            kind,
            (dll, idx) => GetDllIcon(dll, idx, targetPixels: 32),
            GetStockIcon,
            (guid, cat) => GetDeviceClassIcon(guid, cat, targetPixels: 32));

    internal static ImageSource? GetAudioIconCore(
        AudioIconKind kind,
        Func<string, int, ImageSource?> dllLoader,
        Func<uint, bool, int, ImageSource?> stockLoader,
        Func<string?, string?, ImageSource?> classLoader)
    {
        try
        {
            ImageSource? AudioEndpointFallback() => classLoader("c166523c-fe0c-4a94-a586-f1a80cfbbf3e", "AudioEndpoint");
            ImageSource? AudioClassFallback() => classLoader("4d36e96c-e325-11ce-bfc1-08002be10318", "Audio");
            ImageSource? GenericDeviceFallback() => stockLoader(12, true, 16) ?? classLoader(GenericSystemClassGuid, "System");

            return kind switch
            {
                AudioIconKind.Speakers => dllLoader("mmres.dll", 0) ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.UsbAudio => dllLoader("mmres.dll", 1) ?? classLoader("36fc9e60-c465-11cf-8056-444553540000", "USB") ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.Headphones => dllLoader("mmres.dll", 2) ?? dllLoader("ddores.dll", 12) ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.DisplayAudio => dllLoader("mmres.dll", 3) ?? classLoader("4d36e968-e325-11ce-bfc1-08002be10318", "Display") ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.Microphone => dllLoader("mmres.dll", 4) ?? dllLoader("ddores.dll", 14) ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.LineIn => dllLoader("mmres.dll", 5) ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.BluetoothAudio => classLoader("e0cbf06c-cd8b-4647-bb8a-263b43f0f974", "Bluetooth") ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.AudioController => AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.GenericPlayback => AudioEndpointFallback() ?? dllLoader("mmres.dll", 0) ?? AudioClassFallback() ?? GenericDeviceFallback(),
                AudioIconKind.GenericRecording => dllLoader("mmres.dll", 4) ?? AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback(),
                _ => AudioEndpointFallback() ?? AudioClassFallback() ?? GenericDeviceFallback()
            };
        }
        catch
        {
            return null;
        }
    }
    public static ImageSource? UsbIcon => GetDeviceClassIcon("36fc9e60-c465-11cf-8056-444553540000", "USB");
    public static ImageSource? BatteryIcon => GetDeviceClassIcon("72631e54-78a4-11d0-bcf7-00aa00b7b32a", "Battery");
    public static ImageSource? SecurityIcon => GetDeviceClassIcon("d94ee5d8-d189-4994-83d2-f68d7d41b0e6", "Security");
    public static ImageSource? SystemBoardIcon => GetDeviceClassIcon(GenericSystemClassGuid, "System");
    public static ImageSource? RuntimeIcon => GetDllIcon("imageres.dll", 106) ?? GetStockIcon(12);
    public static ImageSource? EventWarningIcon => GetStockIcon(78) ?? GetStockIcon(79);

    /// <summary>
    /// Extracts the classic 16x16 Windows Device Manager icon for a PnP setup class GUID via setupapi.dll:SetupDiLoadClassIcon.
    /// Falls back safely to category GUID mapping or generic System Device class icon.
    /// </summary>
    public static ImageSource? GetDeviceClassIcon(string? classGuid, string? category = null, int targetPixels = 32)
    {
        if (Guid.TryParse(classGuid?.Trim('{', '}'), out var parsed))
        {
            var exact = GetOrAddClassIcon(parsed, targetPixels);
            if (exact is not null)
                return exact;
        }

        if (!string.IsNullOrWhiteSpace(category) &&
            CategoryFallbackClassGuids.TryGetValue(category.Trim(), out var mappedGuid) &&
            Guid.TryParse(mappedGuid, out var catGuid))
        {
            var byCat = GetOrAddClassIcon(catGuid, targetPixels);
            if (byCat is not null)
                return byCat;
        }

        if (Guid.TryParse(GenericSystemClassGuid, out var fallbackGuid))
            return GetOrAddClassIcon(fallbackGuid, targetPixels);

        return GetStockIcon(12, small: targetPixels <= 16, targetPixels: targetPixels);
    }

    /// <summary>
    /// Loads a 16x16 or 32x32 Windows stock icon via shell32.dll:SHGetStockIconInfo.
    /// Never caches null values in ConcurrentDictionary.
    /// </summary>
    public static ImageSource? GetStockIcon(uint stockIconId, bool small = false, int targetPixels = 32)
    {
        return GetOrLoadNonNull($"STOCK:{stockIconId}:{targetPixels}", () =>
        {
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                var info = new ShStockIconInfo
                {
                    cbSize = (uint)Marshal.SizeOf<ShStockIconInfo>(),
                    szPath = string.Empty
                };
                uint flags = ShgsiIcon | (small ? ShgsiSmallIcon : 0u);
                int hr = SHGetStockIconInfo(stockIconId, flags, ref info);
                if (hr != 0 || info.hIcon == IntPtr.Zero)
                    return null;

                hIcon = info.hIcon;
                return CreateFrozenBitmapSource(hIcon, targetPixels);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    hIcon = IntPtr.Zero;
                }
            }
        });
    }

    /// <summary>
    /// Extracts a 16x16 or 32x32 icon by index from a System32 DLL (shell32.dll, imageres.dll, ddores.dll, mmres.dll).
    /// Extracts large native icon when targetPixels &gt; 16 so high-DPI and 18-24px UI slots stay razor sharp.
    /// Never caches null values in ConcurrentDictionary.
    /// </summary>
    public static ImageSource? GetDllIcon(string dllFileName, int iconIndex, int targetPixels = 32)
    {
        return GetOrLoadNonNull($"DLL:{dllFileName}:{iconIndex}:{targetPixels}", () =>
        {
            var largeHandles = new IntPtr[1];
            var smallHandles = new IntPtr[1];
            try
            {
                if (string.IsNullOrWhiteSpace(dllFileName))
                    return null;
                var fullPath = Path.Combine(Environment.SystemDirectory, dllFileName);
                if (!File.Exists(fullPath))
                    return null;

                bool wantLarge = targetPixels > 16;
                uint count = wantLarge
                    ? ExtractIconEx(fullPath, iconIndex, largeHandles, smallHandles, 1)
                    : ExtractIconEx(fullPath, iconIndex, null, smallHandles, 1);

                IntPtr chosen = wantLarge && largeHandles[0] != IntPtr.Zero
                    ? largeHandles[0]
                    : smallHandles[0];

                if (count == 0 || chosen == IntPtr.Zero)
                    return null;

                return CreateFrozenBitmapSource(chosen, targetPixels: targetPixels);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (largeHandles[0] != IntPtr.Zero)
                {
                    DestroyIcon(largeHandles[0]);
                    largeHandles[0] = IntPtr.Zero;
                }
                if (smallHandles[0] != IntPtr.Zero)
                {
                    DestroyIcon(smallHandles[0]);
                    smallHandles[0] = IntPtr.Zero;
                }
            }
        });
    }

    private static ImageSource? GetOrAddClassIcon(Guid classGuid, int targetPixels = 32)
    {
        return GetOrLoadNonNull($"CLASS:{classGuid:N}:{targetPixels}", () =>
        {
            IntPtr hIcon = IntPtr.Zero;
            try
            {
                var g = classGuid;
                if (!SetupDiLoadClassIcon(ref g, out hIcon, out int _) || hIcon == IntPtr.Zero)
                    return null;

                return CreateFrozenBitmapSource(hIcon, targetPixels: targetPixels);
            }
            catch
            {
                return null;
            }
            finally
            {
                if (hIcon != IntPtr.Zero)
                {
                    DestroyIcon(hIcon);
                    hIcon = IntPtr.Zero;
                }
            }
        });
    }

    private sealed class NullIconSentinelException : Exception;

    private static void RemoveIfExact(ConcurrentDictionary<string, Lazy<ImageSource>> dict, string key, Lazy<ImageSource> expected)
        => ((ICollection<KeyValuePair<string, Lazy<ImageSource>>>)dict).Remove(new KeyValuePair<string, Lazy<ImageSource>>(key, expected));

    internal static ImageSource? GetOrLoadNonNull(string cacheKey, Func<ImageSource?> loader, ConcurrentDictionary<string, Lazy<ImageSource>>? targetCache = null)
    {
        var dict = targetCache ?? Cache;
        if (dict.TryGetValue(cacheKey, out var existing))
        {
            try { return existing.Value; }
            catch { RemoveIfExact(dict, cacheKey, existing); return null; }
        }

        var candidate = new Lazy<ImageSource>(() =>
        {
            var loaded = loader();
            if (loaded is null)
                throw new NullIconSentinelException();
            if (!loaded.IsFrozen && loaded.CanFreeze)
                loaded.Freeze();
            return loaded;
        }, LazyThreadSafetyMode.ExecutionAndPublication);

        var active = dict.GetOrAdd(cacheKey, candidate);
        try
        {
            return active.Value;
        }
        catch
        {
            RemoveIfExact(dict, cacheKey, active);
            return null;
        }
    }

    private static BitmapSource? CreateFrozenBitmapSource(IntPtr hIcon, int targetPixels)
    {
        if (hIcon == IntPtr.Zero) return null;
        var source = Imaging.CreateBitmapSourceFromHIcon(
            hIcon,
            Int32Rect.Empty,
            BitmapSizeOptions.FromWidthAndHeight(targetPixels, targetPixels));
        source.Freeze();
        return source;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShStockIconInfo
    {
        public uint cbSize;
        public IntPtr hIcon;
        public int iSysImageIndex;
        public int iIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string szPath;
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetStockIconInfo(uint siid, uint uFlags, ref ShStockIconInfo psii);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern uint ExtractIconEx(
        string lpszFile,
        int nIconIndex,
        IntPtr[]? phiconLarge,
        IntPtr[]? phiconSmall,
        uint nIcons);

    [DllImport("setupapi.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetupDiLoadClassIcon(
        ref Guid ClassGuid,
        out IntPtr LargeIcon,
        out int MiniIconIndex);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
