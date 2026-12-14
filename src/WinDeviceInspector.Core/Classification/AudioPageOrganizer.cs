using System.Collections.Immutable;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Classification;

public enum AudioIconKind
{
    Speakers = 0,
    Headphones = 1,
    DisplayAudio = 2,
    UsbAudio = 3,
    BluetoothAudio = 4,
    Microphone = 5,
    LineIn = 6,
    AudioController = 7,
    GenericPlayback = 8,
    GenericRecording = 9,
    UnknownAudio = 10
}

public sealed record OrganizedAudioEndpointItem
{
    public required string EndpointId { get; init; }
    public required string FriendlyName { get; init; }
    public required string Direction { get; init; }
    public required string EndpointState { get; init; }
    public required bool IsDefault { get; init; }
    public required string DefaultBadge { get; init; }
    public required string FormatText { get; init; }
    public required string DriverOrSource { get; init; }
    public required string PhysicalGroupKey { get; init; }
    public AudioIconKind IconKind { get; init; } = AudioIconKind.UnknownAudio;
}

public sealed record DefaultAudioSummary
{
    public required bool IsSet { get; init; }
    public required string DeviceName { get; init; }
    public required string Status { get; init; }
    public required string DeviceType { get; init; }
    public required string DriverOrSource { get; init; }
    public required string DefaultBadge { get; init; }
    public required string EndpointId { get; init; }
    public AudioIconKind IconKind { get; init; } = AudioIconKind.UnknownAudio;
}

public sealed record OrganizedAudioPageResult
{
    public required DefaultAudioSummary DefaultPlayback { get; init; }
    public required DefaultAudioSummary DefaultRecording { get; init; }
    public required ImmutableArray<OrganizedAudioEndpointItem> ActivePlayback { get; init; }
    public required ImmutableArray<OrganizedAudioEndpointItem> ActiveRecording { get; init; }
    public required ImmutableArray<OrganizedAudioEndpointItem> DisabledEndpoints { get; init; }
    public required ImmutableArray<OrganizedAudioEndpointItem> DisconnectedEndpoints { get; init; }
    public required ImmutableArray<OrganizedAudioEndpointItem> UnknownEndpoints { get; init; }
    public required ImmutableArray<AudioDeviceInfo> Controllers { get; init; }
}

/// <summary>
/// Pure, deterministic organizer for the Audio &amp; Peripherals UI page.
/// Never discards, merges distinct EndpointIds, or guesses missing states/defaults.
/// </summary>
public static class AudioPageOrganizer
{
    public static int ComputeResponsiveColumns(double availableWidth)
    {
        if (availableWidth >= 920) return 3;
        if (availableWidth >= 580) return 2;
        return 1;
    }

    public static OrganizedAudioPageResult Organize(AudioSnapshotDto? audio, bool isEnglish = false)
    {
        string T(string zh, string en) => isEnglish ? en : zh;

        if (audio is null)
        {
            return new OrganizedAudioPageResult
            {
                DefaultPlayback = CreateUnsetSummary(T("播放设备 (Render)", "Playback (Render)"), T, isEnglish),
                DefaultRecording = CreateUnsetSummary(T("录音设备 (Capture)", "Recording (Capture)"), T, isEnglish),
                ActivePlayback = ImmutableArray<OrganizedAudioEndpointItem>.Empty,
                ActiveRecording = ImmutableArray<OrganizedAudioEndpointItem>.Empty,
                DisabledEndpoints = ImmutableArray<OrganizedAudioEndpointItem>.Empty,
                DisconnectedEndpoints = ImmutableArray<OrganizedAudioEndpointItem>.Empty,
                UnknownEndpoints = ImmutableArray<OrganizedAudioEndpointItem>.Empty,
                Controllers = ImmutableArray<AudioDeviceInfo>.Empty
            };
        }

        var activePlayback = new List<OrganizedAudioEndpointItem>();
        var activeRecording = new List<OrganizedAudioEndpointItem>();
        var disabled = new List<OrganizedAudioEndpointItem>();
        var disconnected = new List<OrganizedAudioEndpointItem>();
        var unknown = new List<OrganizedAudioEndpointItem>();

        OrganizedAudioEndpointItem? defPlayItem = null;
        OrganizedAudioEndpointItem? defRecItem = null;

        for (int idx = 0; idx < audio.Endpoints.Length; idx++)
        {
            var ep = audio.Endpoints[idx];
            var dir = ep.Direction ?? "Unknown";
            var state = ep.EndpointState ?? "Unknown";
            bool isPlay = string.Equals(dir, "Render", StringComparison.OrdinalIgnoreCase);
            bool isRec = string.Equals(dir, "Capture", StringComparison.OrdinalIgnoreCase);
            bool isDefault = (isPlay && ep.IsDefaultPlayback) || (isRec && ep.IsDefaultRecording);

            var fmt = !string.IsNullOrWhiteSpace(ep.FormatNote)
                ? ep.FormatNote!
                : (ep.SampleRateHz.HasValue
                    ? $"{ep.SampleRateHz} Hz · {ep.BitsPerSample ?? 16} bit · {ep.Channels ?? 2} ch"
                    : "-");

            var matchedDriver = MatchControllerDriver(ep.FriendlyName, audio.ControllersAndDevices);
            var stableGroupKey = !string.IsNullOrWhiteSpace(ep.EndpointId)
                ? ep.EndpointId!
                : $"__EP_NO_ID__:{dir}:{state}:{idx}";
            var item = new OrganizedAudioEndpointItem
            {
                EndpointId = string.IsNullOrWhiteSpace(ep.EndpointId) ? "-" : ep.EndpointId!,
                FriendlyName = string.IsNullOrWhiteSpace(ep.FriendlyName) ? T("(未命名端点)", "(Unnamed Endpoint)") : ep.FriendlyName!,
                Direction = dir,
                EndpointState = state,
                IsDefault = isDefault,
                DefaultBadge = ep.IsDefaultPlayback
                    ? T("默认播放设备", "Default Playback")
                    : (ep.IsDefaultRecording ? T("默认录音设备", "Default Recording") : string.Empty),
                FormatText = fmt,
                DriverOrSource = matchedDriver,
                PhysicalGroupKey = stableGroupKey,
                IconKind = ClassifyEndpointIconKind(ep.FriendlyName, dir, ep.EndpointId)
            };

            if (ep.IsDefaultPlayback && isPlay && defPlayItem is null)
                defPlayItem = item;
            if (ep.IsDefaultRecording && isRec && defRecItem is null)
                defRecItem = item;

            if (string.Equals(state, "Active", StringComparison.OrdinalIgnoreCase))
            {
                if (isPlay) activePlayback.Add(item);
                else if (isRec) activeRecording.Add(item);
                else unknown.Add(item);
            }
            else if (string.Equals(state, "Disabled", StringComparison.OrdinalIgnoreCase))
            {
                disabled.Add(item);
            }
            else if (string.Equals(state, "Unplugged", StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(state, "NotPresent", StringComparison.OrdinalIgnoreCase))
            {
                disconnected.Add(item);
            }
            else
            {
                unknown.Add(item);
            }
        }

        static int StateRank(string s) => s switch
        {
            "Active" => 0,
            "Disabled" => 1,
            "Unplugged" => 2,
            "NotPresent" => 3,
            _ => 4
        };

        var sortedPlayback = activePlayback
            .OrderByDescending(x => x.IsDefault)
            .ThenBy(x => x.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.EndpointId, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var sortedRecording = activeRecording
            .OrderByDescending(x => x.IsDefault)
            .ThenBy(x => x.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.EndpointId, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var sortedDisabled = disabled
            .OrderBy(x => x.Direction, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.EndpointId, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var sortedDisconnected = disconnected
            .OrderBy(x => StateRank(x.EndpointState))
            .ThenBy(x => x.Direction, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.EndpointId, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var sortedUnknown = unknown
            .OrderBy(x => x.FriendlyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.EndpointId, StringComparer.OrdinalIgnoreCase)
            .ToImmutableArray();

        var defPlaySummary = defPlayItem is not null
            ? new DefaultAudioSummary
            {
                IsSet = true,
                DeviceName = defPlayItem.FriendlyName,
                Status = defPlayItem.EndpointState,
                DeviceType = T("播放设备 (Render)", "Playback (Render)"),
                DriverOrSource = defPlayItem.DriverOrSource != "-" ? defPlayItem.DriverOrSource : defPlayItem.FormatText,
                DefaultBadge = T("默认播放设备", "Default Playback"),
                EndpointId = defPlayItem.EndpointId,
                IconKind = defPlayItem.IconKind
            }
            : CreateUnsetSummary(T("播放设备 (Render)", "Playback (Render)"), T, isEnglish);

        var defRecSummary = defRecItem is not null
            ? new DefaultAudioSummary
            {
                IsSet = true,
                DeviceName = defRecItem.FriendlyName,
                Status = defRecItem.EndpointState,
                DeviceType = T("录音设备 (Capture)", "Recording (Capture)"),
                DriverOrSource = defRecItem.DriverOrSource != "-" ? defRecItem.DriverOrSource : defRecItem.FormatText,
                DefaultBadge = T("默认录音设备", "Default Recording"),
                EndpointId = defRecItem.EndpointId,
                IconKind = defRecItem.IconKind
            }
            : CreateUnsetSummary(T("录音设备 (Capture)", "Recording (Capture)"), T, isEnglish);

        return new OrganizedAudioPageResult
        {
            DefaultPlayback = defPlaySummary,
            DefaultRecording = defRecSummary,
            ActivePlayback = sortedPlayback,
            ActiveRecording = sortedRecording,
            DisabledEndpoints = sortedDisabled,
            DisconnectedEndpoints = sortedDisconnected,
            UnknownEndpoints = sortedUnknown,
            Controllers = audio.ControllersAndDevices
        };
    }

    private static DefaultAudioSummary CreateUnsetSummary(string deviceType, Func<string, string, string> t, bool isEnglish) => new()
    {
        IsSet = false,
        DeviceName = t("未设置 / 无法获取", "Not Set / Unavailable"),
        Status = "Unavailable",
        DeviceType = deviceType,
        DriverOrSource = "-",
        DefaultBadge = t("未设置", "Not Set"),
        EndpointId = "-"
    };

    public static AudioIconKind ClassifyEndpointIconKind(string? friendlyName, string? direction, string? endpointId = null)
    {
        var name = friendlyName ?? string.Empty;
        bool isPlay = string.Equals(direction, "Render", StringComparison.OrdinalIgnoreCase);
        bool isRec = string.Equals(direction, "Capture", StringComparison.OrdinalIgnoreCase);

        if (ContainsAny(name, "Bluetooth", "Hands-Free", "A2DP", "蓝牙", "BTH"))
            return AudioIconKind.BluetoothAudio;

        if (ContainsAny(name, "Headphone", "Headset", "Earphone", "Earbud", "AirPods", "耳机", "耳麦", "头戴"))
            return AudioIconKind.Headphones;

        if (ContainsAny(name, "HDMI", "DisplayPort", "(DP)", "DP Audio", " DP ", "NVIDIA High Definition", "AMD High Definition", "Display Audio", "显示器"))
            return AudioIconKind.DisplayAudio;

        if (isRec)
        {
            if (ContainsAny(name, "Line In", "Line-In", "Stereo Mix", "Aux", "线路输入", "立体声混音"))
                return AudioIconKind.LineIn;
            if (ContainsAny(name, "Microphone", "Mic", "麦克风", "话筒", "阵列"))
                return AudioIconKind.Microphone;
            if (ContainsAny(name, "USB"))
                return AudioIconKind.UsbAudio;
            return AudioIconKind.GenericRecording;
        }

        if (isPlay)
        {
            if (ContainsAny(name, "Speaker", "Soundbar", "扬声器", "音箱", "Realtek(R) Audio", "HECATE"))
                return AudioIconKind.Speakers;
            if (ContainsAny(name, "USB"))
                return AudioIconKind.UsbAudio;
            return AudioIconKind.GenericPlayback;
        }

        return AudioIconKind.UnknownAudio;
    }

    private static bool ContainsAny(string text, params string[] tokens)
    {
        foreach (var t in tokens)
        {
            if (text.Contains(t, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string MatchControllerDriver(string? endpointName, ImmutableArray<AudioDeviceInfo> controllers)
    {
        if (string.IsNullOrWhiteSpace(endpointName) || controllers.IsEmpty)
            return "-";

        // Only match when controller name is an unambiguous substring of the endpoint friendly name
        var matches = controllers
            .Where(c => !string.IsNullOrWhiteSpace(c.Name) &&
                        endpointName.Contains(c.Name!, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (matches.Count == 1)
        {
            var c = matches[0];
            return string.IsNullOrWhiteSpace(c.DriverVersion)
                ? (c.Manufacturer ?? "-")
                : $"{c.Manufacturer ?? c.DriverProvider ?? "-"} (v{c.DriverVersion})";
        }
        return "-";
    }
}
