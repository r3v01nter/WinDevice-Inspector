using System.Collections.Immutable;
using System.Globalization;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Audio;

/// <summary>
/// E04 音频设备与音频端点采集器：区分音频控制器/物理设备与逻辑端点，全程只读并完整保留 COM HRESULT 与次级查询超时状态。
/// </summary>
public sealed class AudioDevicesAndEndpointsCollector : IDiagnosticCollectorModule
{
    private readonly INativeSystemQueryClient _cimClient;
    private readonly ICoreAudioQueryClient _coreAudio;

    public AudioDevicesAndEndpointsCollector(INativeSystemQueryClient cimClient, ICoreAudioQueryClient coreAudio)
    {
        _cimClient = cimClient;
        _coreAudio = coreAudio;
    }

    public string ModuleId => "audio_info";
    public int ChapterNumber => 8;
    public string DisplayNameZh => "E04 音频设备与音频端点";
    public string DisplayNameEn => "E04 Audio Devices & Endpoints";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();
        notes.Add("NOTE:AUDIO_READONLY_NO_CAPTURE");

        var soundOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_SoundDevice",
            ["Name", "Manufacturer", "PNPDeviceID", "Status", "ConfigManagerErrorCode"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        var drvOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPSignedDriver",
            ["DeviceID", "DriverProviderName", "DriverVersion", "DriverDate", "InfName", "HardwareID"],
            TimeSpan.FromSeconds(6),
            cancellationToken).ConfigureAwait(false);

        var epOutcome = await _coreAudio.QueryEndpointsAsync(cancellationToken).ConfigureAwait(false);

        if (!soundOutcome.Succeeded && soundOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_SoundDevice",
                ErrorCode = soundOutcome.TimedOut
                    ? (soundOutcome.BackgroundWorkerStillRunning ? "CIM_SOUND_TIMEOUT_DETACHED" : "CIM_SOUND_TIMEOUT")
                    : "CIM_SOUND_FAILED",
                RawErrorMessage = soundOutcome.Error.Message,
                ExceptionType = soundOutcome.Error.GetType().FullName,
                HResult = soundOutcome.Error.HResult
            });
        }

        if (!drvOutcome.Succeeded && drvOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_PnPSignedDriver(Audio)",
                ErrorCode = drvOutcome.TimedOut
                    ? (drvOutcome.BackgroundWorkerStillRunning ? "CIM_AUDIO_DRIVER_TIMEOUT_DETACHED" : "CIM_AUDIO_DRIVER_TIMEOUT")
                    : "CIM_AUDIO_DRIVER_FAILED",
                RawErrorMessage = drvOutcome.Error.Message,
                ExceptionType = drvOutcome.Error.GetType().FullName,
                HResult = drvOutcome.Error.HResult
            });
        }

        if (!epOutcome.Errors.IsDefaultOrEmpty)
        {
            errors.AddRange(epOutcome.Errors);
        }
        else if (!epOutcome.Succeeded && epOutcome.Error is not null)
        {
            var epSt = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, epOutcome.Error);
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CoreAudio:IMMDeviceEnumerator",
                ErrorCode = $"COREAUDIO_{epSt.ToString().ToUpperInvariant()}",
                RawErrorMessage = epOutcome.Error.Message,
                ExceptionType = epOutcome.Error.GetType().FullName,
                HResult = epOutcome.Error.HResult
            });
        }

        var drvMap = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        if (drvOutcome.Succeeded)
        {
            foreach (var r in drvOutcome.Rows)
            {
                var id = GetStr(r, "DeviceID");
                if (!string.IsNullOrWhiteSpace(id)) drvMap[id] = r;
            }
        }

        var devices = ImmutableArray.CreateBuilder<AudioDeviceInfo>();
        foreach (var row in soundOutcome.Rows)
        {
            var pnpId = GetStr(row, "PNPDeviceID");
            drvMap.TryGetValue(pnpId ?? string.Empty, out var drvRow);
            var hwId = drvRow is not null ? GetStr(drvRow, "HardwareID") : null;
            devices.Add(new AudioDeviceInfo
            {
                Name = GetStr(row, "Name"),
                Manufacturer = GetStr(row, "Manufacturer"),
                PnpInstanceId = pnpId,
                HardwareIds = string.IsNullOrWhiteSpace(hwId) ? ImmutableArray<string>.Empty : ImmutableArray.Create(hwId),
                DriverProvider = drvRow is not null ? GetStr(drvRow, "DriverProviderName") : null,
                DriverVersion = drvRow is not null ? GetStr(drvRow, "DriverVersion") : null,
                DriverDateRaw = drvRow is not null ? GetStr(drvRow, "DriverDate") : null,
                InfName = drvRow is not null ? GetStr(drvRow, "InfName") : null,
                DeviceStatusRaw = GetStr(row, "Status"),
                ProblemCode = GetInt(row, "ConfigManagerErrorCode"),
                RoleClassification = "AudioControllerOrDevice"
            });
        }

        var dto = new AudioSnapshotDto
        {
            ControllersAndDevices = devices.ToImmutable(),
            Endpoints = epOutcome.Endpoints,
            DefaultPlaybackEndpointName = epOutcome.DefaultPlaybackName,
            DefaultRecordingEndpointName = epOutcome.DefaultRecordingName
        };

        bool anyDetached = soundOutcome.BackgroundWorkerStillRunning || drvOutcome.BackgroundWorkerStillRunning;
        bool anyTimedOut = soundOutcome.TimedOut || drvOutcome.TimedOut;
        var anyData = devices.Count > 0 || epOutcome.Endpoints.Length > 0;

        var status = !soundOutcome.Succeeded && !epOutcome.Succeeded && !anyData
            ? CollectionItemStatus.Failed
            : !anyData && errors.Count == 0
                ? CollectionItemStatus.NotFound
                : errors.Count > 0 || epOutcome.PartialData
                    ? CollectionItemStatus.PartialSuccess
                    : CollectionItemStatus.Success;

        var execState = anyDetached
            ? (status == CollectionItemStatus.Failed ? "DetachedBackgroundWorkerStillRunning" : "CompletedWithDetachedCimWorker")
            : anyTimedOut
                ? (status == CollectionItemStatus.Failed ? "TimedOut" : "CompletedWithTimeout")
                : (status == CollectionItemStatus.Failed ? "Faulted" : "Completed");

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = "CIMv2 (Win32_SoundDevice, Win32_PnPSignedDriver) + CoreAudio (IMMDeviceEnumerator)",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = execState,
            ParsedData = dto,
            Errors = errors.ToImmutable(),
            Notes = notes.ToImmutable()
        };
    }

    private static string? GetStr(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static int? GetInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var i) ? i : null;
}
