using System.Text;
using System.Text.Json;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Persistence;

public sealed record UserAppSettings
{
    public string ThemeMode { get; init; } = "Light";
    public string UiLanguage { get; init; } = "ZhCn";
    public ReportLanguage ReportLanguage { get; init; } = ReportLanguage.BilingualZhEn;
    public bool AutoElevateOnStartup { get; init; } = true;
    public bool SkipUsbSmartPassThrough { get; init; } = false;
    public bool RedactHostname { get; init; } = true;
    public bool RedactUsernameAndPaths { get; init; } = true;
    public bool RedactSerialNumbers { get; init; } = true;
    public bool RedactMacAddresses { get; init; } = true;
    public bool RedactIpv4Addresses { get; init; } = true;
    public bool RedactPnpUniqueInstances { get; init; } = true;
    /// <summary>
    /// TASK-0003-AUDIT-R7 安全门禁：在独立审计通过前强制保持 false。
    /// </summary>
    public bool AllowIpv6AutoRedaction { get; init; } = false;
    public string? CustomReportsDirectory { get; init; }

    public RedactionPolicy ToRedactionPolicy() => new()
    {
        RedactHostname = RedactHostname,
        RedactUsernameAndPaths = RedactUsernameAndPaths,
        RedactSerialNumbers = RedactSerialNumbers,
        RedactMacAddresses = RedactMacAddresses,
        RedactIpv4Addresses = RedactIpv4Addresses,
        RedactPnpUniqueInstances = RedactPnpUniqueInstances,
        AllowIpv6AutoRedaction = false
    };
}

public sealed record SettingsSaveResult(bool Succeeded, string? SettingsFilePath, string? ErrorMessage = null);

/// <summary>
/// 便携本地配置存储（位于 &lt;PortableRoot&gt;/.wdi_config/settings.json）。
/// 严格遵守 Persistence 独立边界：零引用 Collectors/Engine；只读介质时优雅降级不崩溃。
/// </summary>
public sealed class UserSettingsStore
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public static string GetSettingsFilePath(PortablePathInfo paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.PortableRoot, ".wdi_config", "settings.json");
    }

    public UserAppSettings Load(PortablePathInfo paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var filePath = GetSettingsFilePath(paths);
        if (!File.Exists(filePath))
            return new UserAppSettings();

        try
        {
            var json = File.ReadAllText(filePath, Encoding.UTF8);
            var parsed = JsonSerializer.Deserialize<UserAppSettings>(json, JsonOpts);
            if (parsed is null)
                return new UserAppSettings();

            var safeTheme = string.Equals(parsed.ThemeMode, "SoftDark", StringComparison.OrdinalIgnoreCase)
                ? "SoftDark"
                : "Light";
            var safeUiLang = NormalizeUiLanguage(parsed.UiLanguage);
            return parsed with
            {
                ThemeMode = safeTheme,
                UiLanguage = safeUiLang,
                AllowIpv6AutoRedaction = false // Hard gate
            };
        }
        catch
        {
            return new UserAppSettings();
        }
    }

    public static string NormalizeUiLanguage(string? uiLanguage) =>
        string.Equals(uiLanguage, "EnUs", StringComparison.OrdinalIgnoreCase) ? "EnUs" : "ZhCn";

    public SettingsSaveResult Save(PortablePathInfo paths, UserAppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(settings);

        var filePath = GetSettingsFilePath(paths);
        try
        {
            var dir = Path.GetDirectoryName(filePath)!;
            Directory.CreateDirectory(dir);
            var safe = settings with
            {
                ThemeMode = string.Equals(settings.ThemeMode, "SoftDark", StringComparison.OrdinalIgnoreCase) ? "SoftDark" : "Light",
                UiLanguage = NormalizeUiLanguage(settings.UiLanguage),
                AllowIpv6AutoRedaction = false
            };
            var tmp = Path.Combine(dir, $".tmp_settings_{Guid.NewGuid():N}.json");
            File.WriteAllText(tmp, JsonSerializer.Serialize(safe, JsonOpts), Encoding.UTF8);
            File.Move(tmp, filePath, overwrite: true);
            return new SettingsSaveResult(true, filePath);
        }
        catch (Exception ex)
        {
            return new SettingsSaveResult(false, filePath, ex.Message);
        }
    }
}
