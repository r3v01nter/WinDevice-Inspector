using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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
    public const int MaxSettingsFileBytes = 64 * 1024;
    private const string ConfigDirName = ".wdi_config";
    private const string SettingsFileName = "settings.json";
    private static readonly string RelativeSettingsPath = Path.Combine(ConfigDirName, SettingsFileName);

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    public static string GetSettingsFilePath(PortablePathInfo paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        return Path.Combine(paths.PortableRoot, ConfigDirName, SettingsFileName);
    }

    public UserAppSettings Load(PortablePathInfo paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (!LocalScanHistoryStore.TryReadAllBytesInsideRoot(
                paths.PortableRoot, RelativeSettingsPath, MaxSettingsFileBytes, out var bytes, out _))
        {
            return new UserAppSettings();
        }

        try
        {
            int offset = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            var json = Encoding.UTF8.GetString(bytes, offset, bytes.Length - offset);
            var parsed = JsonSerializer.Deserialize<UserAppSettings>(json, JsonOpts);
            if (parsed is null)
                return new UserAppSettings();

            var safeTheme = string.Equals(parsed.ThemeMode, "SoftDark", StringComparison.OrdinalIgnoreCase)
                ? "SoftDark"
                : "Light";
            var safeUiLang = NormalizeUiLanguage(parsed.UiLanguage);
            var safeReportLang = Enum.IsDefined(parsed.ReportLanguage)
                ? parsed.ReportLanguage
                : ReportLanguage.BilingualZhEn;
            return parsed with
            {
                ThemeMode = safeTheme,
                UiLanguage = safeUiLang,
                ReportLanguage = safeReportLang,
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
            var safe = settings with
            {
                ThemeMode = string.Equals(settings.ThemeMode, "SoftDark", StringComparison.OrdinalIgnoreCase) ? "SoftDark" : "Light",
                UiLanguage = NormalizeUiLanguage(settings.UiLanguage),
                AllowIpv6AutoRedaction = false
            };
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(safe, JsonOpts));
            if (bytes.Length > MaxSettingsFileBytes)
                return new SettingsSaveResult(false, filePath, $"Settings payload exceeds {MaxSettingsFileBytes} bytes limit.");

            var tempRel = Path.Combine(ConfigDirName, $".tmp_settings_{Guid.NewGuid():N}.json");
            if (!LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                    paths.PortableRoot, RelativeSettingsPath, tempRel, bytes, out var err))
            {
                return new SettingsSaveResult(false, filePath, err ?? "Handle-relative settings save rejected.");
            }
            return new SettingsSaveResult(true, filePath);
        }
        catch (Exception ex)
        {
            return new SettingsSaveResult(false, filePath, ex.Message);
        }
    }
}
