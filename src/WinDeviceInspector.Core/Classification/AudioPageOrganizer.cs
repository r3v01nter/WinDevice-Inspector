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

public sealed record AudioIconClassificationResult(
    AudioIconKind Kind,
    string Reason,
    string Confidence); // Authoritative | BusOrInterface | NameHint | DirectionFallback

public sealed record OrganizedAudioEndpointItem
{
    public required string EndpointId { get; init; }
    public required string FriendlyName { get; init; }
    public required string Direction { get; init; }
    public required string EndpointState { get; init; }
    public required bool IsDefault { get; init; }
    public bool IsDefaultCommunications { get; init; }
    public required string DefaultBadge { get; init; }
    public required string FormatText { get; init; }
    public required string DriverOrSource { get; init; }
    public required string PhysicalGroupKey { get; init; }
    public AudioIconKind IconKind { get; init; } = AudioIconKind.UnknownAudio;
    public string IconClassificationReason { get; init; } = string.Empty;
    public string IconClassificationConfidence { get; init; } = "DirectionFallback";
    public string? FormFactor { get; init; }
    public string? PnpInstanceId { get; init; }
    public string? ContainerId { get; init; }
    public string? AdapterOrControllerName { get; init; }
    public string? ConnectionBusType { get; init; }
    public string PhysicalDeviceAssociation { get; init; } = "未确认关联";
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
    public bool IsCommunicationSet { get; init; }
    public string CommunicationDeviceName { get; init; } = "-";
    public string CommunicationStatus { get; init; } = "NotCollected";
    public string CommunicationEndpointId { get; init; } = "-";
    public string CommunicationRoleNote { get; init; } = "-";
}

public sealed record AudioStatisticsSummary
{
    public int TotalEndpoints { get; init; }
    public int ActiveCount { get; init; }
    public int DisabledCount { get; init; }
    public int DisconnectedCount { get; init; }
    public int UnknownCount { get; init; }
    /// <summary>
    /// Distinct non-empty ContainerId count across endpoints (not an unconditional guarantee of unique physical devices).
    /// </summary>
    public int ConfirmedPhysicalDeviceCount { get; init; }
    public int ControllerCount { get; init; }
    public string StatisticsNote { get; init; } = string.Empty;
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
    public AudioStatisticsSummary Statistics { get; init; } = new();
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
        OrganizedAudioEndpointItem? defCommPlayItem = null;
        OrganizedAudioEndpointItem? defCommRecItem = null;

        for (int idx = 0; idx < audio.Endpoints.Length; idx++)
        {
            var ep = audio.Endpoints[idx];
            var dir = ep.Direction ?? "Unknown";
            var state = ep.EndpointState ?? "Unknown";
            bool isPlay = string.Equals(dir, "Render", StringComparison.OrdinalIgnoreCase);
            bool isRec = string.Equals(dir, "Capture", StringComparison.OrdinalIgnoreCase);
            bool isDefault = (isPlay && ep.IsDefaultPlayback) || (isRec && ep.IsDefaultRecording);
            bool isDefaultComm = (isPlay && ep.IsDefaultCommunicationsPlayback) || (isRec && ep.IsDefaultCommunicationsRecording);

            var fmt = !string.IsNullOrWhiteSpace(ep.FormatNote)
                ? ep.FormatNote!
                : (ep.SampleRateHz.HasValue
                    ? $"{ep.SampleRateHz} Hz · {ep.BitsPerSample ?? 16} bit · {ep.Channels ?? 2} ch"
                    : T("格式不可用", "Format Unavailable"));

            var matchedDriver = !string.IsNullOrWhiteSpace(ep.AdapterOrControllerName)
                ? ep.AdapterOrControllerName!
                : MatchControllerDriver(ep.FriendlyName, audio.ControllersAndDevices);

            var stableGroupKey = !string.IsNullOrWhiteSpace(ep.ContainerId)
                ? ep.ContainerId!
                : (!string.IsNullOrWhiteSpace(ep.EndpointId)
                    ? ep.EndpointId!
                    : $"__EP_NO_ID__:{dir}:{state}:{idx}");

            var cls = ClassifyEndpointIcon(
                ep.FriendlyName,
                dir,
                ep.EndpointId,
                ep.FormFactor,
                ep.ParentPnpInstanceId ?? ep.PnpInstanceId,
                ep.ConnectionBusType);

            string badge = (isDefault, isDefaultComm, isPlay, isRec) switch
            {
                (true, true, true, _) => T("默认播放+通信", "Default + Comm"),
                (true, false, true, _) => T("默认播放设备", "Default Playback"),
                (false, true, true, _) => T("默认通信播放", "Default Comm Play"),
                (true, true, _, true) => T("默认录音+通信", "Default + Comm"),
                (true, false, _, true) => T("默认录音设备", "Default Recording"),
                (false, true, _, true) => T("默认通信录音", "Default Comm Rec"),
                _ => string.Empty
            };

            string association = ResolvePhysicalAssociation(ep, audio.ControllersAndDevices, T);

            var item = new OrganizedAudioEndpointItem
            {
                EndpointId = string.IsNullOrWhiteSpace(ep.EndpointId) ? "-" : ep.EndpointId!,
                FriendlyName = string.IsNullOrWhiteSpace(ep.FriendlyName) ? T("(未命名端点)", "(Unnamed Endpoint)") : ep.FriendlyName!,
                Direction = dir,
                EndpointState = state,
                IsDefault = isDefault,
                IsDefaultCommunications = isDefaultComm,
                DefaultBadge = badge,
                FormatText = fmt,
                DriverOrSource = matchedDriver,
                PhysicalGroupKey = stableGroupKey,
                IconKind = cls.Kind,
                IconClassificationReason = cls.Reason,
                IconClassificationConfidence = cls.Confidence,
                FormFactor = ep.FormFactor,
                PnpInstanceId = ep.ParentPnpInstanceId ?? ep.PnpInstanceId,
                ContainerId = ep.ContainerId,
                AdapterOrControllerName = ep.AdapterOrControllerName,
                ConnectionBusType = ep.ConnectionBusType,
                PhysicalDeviceAssociation = association
            };

            if (ep.IsDefaultPlayback && isPlay && defPlayItem is null)
                defPlayItem = item;
            if (ep.IsDefaultRecording && isRec && defRecItem is null)
                defRecItem = item;
            if (ep.IsDefaultCommunicationsPlayback && isPlay && defCommPlayItem is null)
                defCommPlayItem = item;
            if (ep.IsDefaultCommunicationsRecording && isRec && defCommRecItem is null)
                defCommRecItem = item;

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

        var defPlaySummary = BuildDefaultSummary(
            defPlayItem,
            defCommPlayItem,
            T("播放设备 (Render)", "Playback (Render)"),
            T("默认播放设备", "Default Playback"),
            T,
            isEnglish);

        var defRecSummary = BuildDefaultSummary(
            defRecItem,
            defCommRecItem,
            T("录音设备 (Capture)", "Recording (Capture)"),
            T("默认录音设备", "Default Recording"),
            T,
            isEnglish);

        var confirmedContainers = audio.Endpoints
            .Where(e => !string.IsNullOrWhiteSpace(e.ContainerId))
            .Select(e => e.ContainerId!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

        var stats = new AudioStatisticsSummary
        {
            TotalEndpoints = audio.Endpoints.Length,
            ActiveCount = sortedPlayback.Length + sortedRecording.Length,
            DisabledCount = sortedDisabled.Length,
            DisconnectedCount = sortedDisconnected.Length,
            UnknownCount = sortedUnknown.Length,
            ConfirmedPhysicalDeviceCount = confirmedContainers,
            ControllerCount = audio.ControllersAndDevices.Length,
            StatisticsNote = T(
                $"端点数={audio.Endpoints.Length}（按 EndpointId 独立计数不合并）；去重 ContainerId 容器={confirmedContainers}（仅依据非空 ContainerId 去重，不等同于物理设备唯一性确认）；音频控制器/设备={audio.ControllersAndDevices.Length}",
                $"Endpoints={audio.Endpoints.Length} (counted per EndpointId); Distinct ContainerId={confirmedContainers} (distinct non-empty ContainerId only; not unconditional physical uniqueness); Audio Controllers/Devices={audio.ControllersAndDevices.Length}")
        };

        return new OrganizedAudioPageResult
        {
            DefaultPlayback = defPlaySummary,
            DefaultRecording = defRecSummary,
            ActivePlayback = sortedPlayback,
            ActiveRecording = sortedRecording,
            DisabledEndpoints = sortedDisabled,
            DisconnectedEndpoints = sortedDisconnected,
            UnknownEndpoints = sortedUnknown,
            Controllers = audio.ControllersAndDevices,
            Statistics = stats
        };
    }

    private static DefaultAudioSummary BuildDefaultSummary(
        OrganizedAudioEndpointItem? defItem,
        OrganizedAudioEndpointItem? commItem,
        string deviceType,
        string badge,
        Func<string, string, string> t,
        bool isEnglish)
    {
        if (defItem is null && commItem is null)
            return CreateUnsetSummary(deviceType, t, isEnglish);

        string commNote;
        if (commItem is null)
        {
            commNote = t("默认通信角色：未设置 / 未采集", "Default Communications: Not Set / Not Collected");
        }
        else if (defItem is not null && string.Equals(defItem.EndpointId, commItem.EndpointId, StringComparison.OrdinalIgnoreCase))
        {
            commNote = t($"默认通信：{commItem.FriendlyName}（与主默认相同）", $"Default Comm: {commItem.FriendlyName} (Same as Console)");
        }
        else
        {
            commNote = t($"默认通信：{commItem.FriendlyName} ({commItem.EndpointState})", $"Default Comm: {commItem.FriendlyName} ({commItem.EndpointState})");
        }

        return new DefaultAudioSummary
        {
            IsSet = defItem is not null,
            DeviceName = defItem?.FriendlyName ?? t("未设置主默认设备", "Console Default Not Set"),
            Status = defItem?.EndpointState ?? "Unavailable",
            DeviceType = deviceType,
            DriverOrSource = defItem is null ? "-" : (defItem.DriverOrSource != "-" ? defItem.DriverOrSource : defItem.FormatText),
            DefaultBadge = badge,
            EndpointId = defItem?.EndpointId ?? "-",
            IconKind = defItem?.IconKind ?? commItem?.IconKind ?? AudioIconKind.UnknownAudio,
            IsCommunicationSet = commItem is not null,
            CommunicationDeviceName = commItem?.FriendlyName ?? t("未设置 / 未采集", "Not Set / Not Collected"),
            CommunicationStatus = commItem?.EndpointState ?? "NotCollected",
            CommunicationEndpointId = commItem?.EndpointId ?? "-",
            CommunicationRoleNote = commNote
        };
    }

    private static string ResolvePhysicalAssociation(
        AudioEndpointInfo ep,
        ImmutableArray<AudioDeviceInfo> controllers,
        Func<string, string, string> t)
    {
        var candidateId = !string.IsNullOrWhiteSpace(ep.ParentPnpInstanceId) ? ep.ParentPnpInstanceId : ep.PnpInstanceId;
        if (!string.IsNullOrWhiteSpace(candidateId) && !controllers.IsEmpty)
        {
            var pnpMatch = controllers.FirstOrDefault(c =>
                !string.IsNullOrWhiteSpace(c.PnpInstanceId) &&
                (string.Equals(c.PnpInstanceId, candidateId, StringComparison.OrdinalIgnoreCase) ||
                 candidateId.StartsWith(c.PnpInstanceId + "\\", StringComparison.OrdinalIgnoreCase) ||
                 c.PnpInstanceId.StartsWith(candidateId + "\\", StringComparison.OrdinalIgnoreCase)));
            if (pnpMatch is not null)
            {
                var drv = string.IsNullOrWhiteSpace(pnpMatch.DriverVersion) ? "" : $" (v{pnpMatch.DriverVersion})";
                return t($"已关联控制器：{pnpMatch.Name ?? pnpMatch.PnpInstanceId}{drv}", $"Linked Controller: {pnpMatch.Name ?? pnpMatch.PnpInstanceId}{drv}");
            }
        }
        if (!string.IsNullOrWhiteSpace(ep.ContainerId))
            return t($"物理容器：{ep.ContainerId}", $"Physical Container: {ep.ContainerId}");
        return t("未确认关联", "Unconfirmed");
    }

    private static DefaultAudioSummary CreateUnsetSummary(string deviceType, Func<string, string, string> t, bool isEnglish) => new()
    {
        IsSet = false,
        DeviceName = t("未设置 / 无法获取", "Not Set / Unavailable"),
        Status = "Unavailable",
        DeviceType = deviceType,
        DriverOrSource = "-",
        DefaultBadge = t("未设置", "Not Set"),
        EndpointId = "-",
        IsCommunicationSet = false,
        CommunicationDeviceName = t("未设置 / 未采集", "Not Set / Not Collected"),
        CommunicationStatus = "NotCollected",
        CommunicationEndpointId = "-",
        CommunicationRoleNote = t("默认通信角色：未设置 / 未采集", "Default Communications: Not Set / Not Collected")
    };

    public static AudioIconKind ClassifyEndpointIconKind(
        string? friendlyName,
        string? direction,
        string? endpointId = null,
        string? formFactor = null,
        string? pnpInstanceId = null,
        string? connectionBusType = null)
        => ClassifyEndpointIcon(friendlyName, direction, endpointId, formFactor, pnpInstanceId, connectionBusType).Kind;

    /// <summary>
    /// Priority-ordered endpoint icon classifier:
    /// 1. Authoritative CoreAudio PKEY_AudioEndpoint_FormFactor
    /// 2. Authoritative Bus/PnP InstanceId (Bluetooth / Display / USB)
    /// 3. Generic, brand-free FriendlyName hints
    /// 4. Direction fallback (GenericPlayback / GenericRecording / UnknownAudio)
    /// </summary>
    public static AudioIconClassificationResult ClassifyEndpointIcon(
        string? friendlyName,
        string? direction,
        string? endpointId = null,
        string? formFactor = null,
        string? pnpInstanceId = null,
        string? connectionBusType = null)
    {
        var name = friendlyName ?? string.Empty;
        bool isPlay = string.Equals(direction, "Render", StringComparison.OrdinalIgnoreCase);
        bool isRec = string.Equals(direction, "Capture", StringComparison.OrdinalIgnoreCase);
        bool isBtBus = string.Equals(connectionBusType, "Bluetooth", StringComparison.OrdinalIgnoreCase) ||
                       (!string.IsNullOrWhiteSpace(pnpInstanceId) && pnpInstanceId.StartsWith("BTH", StringComparison.OrdinalIgnoreCase));
        bool isUsbBus = string.Equals(connectionBusType, "USB", StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrWhiteSpace(pnpInstanceId) && pnpInstanceId.StartsWith("USB\\", StringComparison.OrdinalIgnoreCase));
        bool isDisplayBus = string.Equals(connectionBusType, "HDMI/DisplayPort", StringComparison.OrdinalIgnoreCase) ||
                            (!string.IsNullOrWhiteSpace(pnpInstanceId) && pnpInstanceId.StartsWith("DISPLAY\\", StringComparison.OrdinalIgnoreCase));

        // 1. Authoritative FormFactor
        if (!string.IsNullOrWhiteSpace(formFactor))
        {
            if (string.Equals(formFactor, "DigitalAudioDisplayDevice", StringComparison.OrdinalIgnoreCase))
                return new(AudioIconKind.DisplayAudio, "FormFactor=DigitalAudioDisplayDevice", "Authoritative");
            if (string.Equals(formFactor, "Headphones", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(formFactor, "Headset", StringComparison.OrdinalIgnoreCase))
                return new(isBtBus ? AudioIconKind.BluetoothAudio : AudioIconKind.Headphones,
                    isBtBus ? $"FormFactor={formFactor}+Bus=Bluetooth" : $"FormFactor={formFactor}", "Authoritative");
            if (string.Equals(formFactor, "Microphone", StringComparison.OrdinalIgnoreCase))
                return new(isBtBus ? AudioIconKind.BluetoothAudio : AudioIconKind.Microphone,
                    isBtBus ? "FormFactor=Microphone+Bus=Bluetooth" : "FormFactor=Microphone", "Authoritative");
            if (string.Equals(formFactor, "LineLevel", StringComparison.OrdinalIgnoreCase))
                return new(AudioIconKind.LineIn, "FormFactor=LineLevel", "Authoritative");
            if (string.Equals(formFactor, "Speakers", StringComparison.OrdinalIgnoreCase))
            {
                if (isBtBus) return new(AudioIconKind.BluetoothAudio, "FormFactor=Speakers+Bus=Bluetooth", "Authoritative");
                if (isUsbBus) return new(AudioIconKind.UsbAudio, "FormFactor=Speakers+Bus=USB", "Authoritative");
                return new(AudioIconKind.Speakers, "FormFactor=Speakers", "Authoritative");
            }
        }

        // 2. Authoritative Bus/Interface
        if (isBtBus)
            return new(AudioIconKind.BluetoothAudio, "Bus=Bluetooth", "BusOrInterface");
        if (isDisplayBus)
            return new(AudioIconKind.DisplayAudio, "Bus=HDMI/DisplayPort", "BusOrInterface");

        // 3. Generic, brand-free FriendlyName hints (weak hint only)
        if (ContainsAny(name, "Bluetooth", "Hands-Free", "A2DP", "蓝牙"))
            return new(AudioIconKind.BluetoothAudio, "NameHint=Bluetooth", "NameHint");
        if (ContainsAny(name, "Headphone", "Headset", "Earphone", "Earbud", "AirPods", "耳机", "耳麦", "头戴"))
            return new(AudioIconKind.Headphones, "NameHint=Headphones", "NameHint");
        if (ContainsAny(name, "HDMI", "DisplayPort", "(DP)", "DP Audio", " DP ", "Display Audio", "NVIDIA High Definition", "AMD High Definition", "显示器音频"))
            return new(AudioIconKind.DisplayAudio, "NameHint=DisplayAudio", "NameHint");
        if (ContainsAny(name, "Line In", "Line-In", "Stereo Mix", "立体声混音", "线路输入"))
            return new(AudioIconKind.LineIn, "NameHint=LineIn", "NameHint");
        if (ContainsAny(name, "Microphone", "麦克风", "话筒", "阵列") || ContainsWholeWord(name, "Mic"))
            return new(AudioIconKind.Microphone, "NameHint=Microphone", "NameHint");
        if (ContainsAny(name, "Speaker", "Soundbar", "扬声器", "音箱"))
            return new(AudioIconKind.Speakers, "NameHint=Speakers", "NameHint");

        if (isUsbBus || ContainsAny(name, "USB Audio", "USB "))
            return new(AudioIconKind.UsbAudio, isUsbBus ? "Bus=USB" : "NameHint=USB", isUsbBus ? "BusOrInterface" : "NameHint");

        // 4. Direction fallback
        if (isRec) return new(AudioIconKind.GenericRecording, "Direction=Capture", "DirectionFallback");
        if (isPlay) return new(AudioIconKind.GenericPlayback, "Direction=Render", "DirectionFallback");
        return new(AudioIconKind.UnknownAudio, "Direction=Unknown", "DirectionFallback");
    }

    private static bool ContainsWholeWord(string text, string word)
    {
        int idx = 0;
        while ((idx = text.IndexOf(word, idx, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            bool leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
            int rightIdx = idx + word.Length;
            bool rightOk = rightIdx >= text.Length || !char.IsLetterOrDigit(text[rightIdx]);
            if (leftOk && rightOk) return true;
            idx += word.Length;
        }
        return false;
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
