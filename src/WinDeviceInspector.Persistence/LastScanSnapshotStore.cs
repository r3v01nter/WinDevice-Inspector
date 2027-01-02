using System.Collections.Immutable;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Persistence;

/// <summary>
/// 本地便携最近一次扫描快照缓存（.wdi_history/last_snapshot.json）。
/// 所有读写均经由 LocalScanHistoryStore R6 目录句柄链安全边界，绝不绕过 PortableRoot 校验。
/// </summary>
public static class LastScanSnapshotStore
{
    private const string RelativeSnapshotPath = ".wdi_history\\last_snapshot.json";
    private const string RelativeTempPath = ".wdi_history\\.tmp_last_snapshot.json";

    public static IReadOnlyList<string> LastUnknownDtoTypes { get; private set; } = Array.Empty<string>();

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private static readonly Dictionary<string, Type> KnownDtoTypes = new(StringComparer.Ordinal)
    {
        [nameof(BasicSystemSnapshotDto)] = typeof(BasicSystemSnapshotDto),
        [nameof(GpuSnapshotDto)] = typeof(GpuSnapshotDto),
        [nameof(StorageSnapshotDto)] = typeof(StorageSnapshotDto),
        [nameof(PnpDevicesSnapshotDto)] = typeof(PnpDevicesSnapshotDto),
        [nameof(UsbTopologySnapshotDto)] = typeof(UsbTopologySnapshotDto),
        [nameof(DriverSnapshotDto)] = typeof(DriverSnapshotDto),
        [nameof(DisplaySnapshotDto)] = typeof(DisplaySnapshotDto),
        [nameof(AudioSnapshotDto)] = typeof(AudioSnapshotDto),
        [nameof(NetworkSnapshotDto)] = typeof(NetworkSnapshotDto),
        [nameof(PowerAndBatterySnapshotDto)] = typeof(PowerAndBatterySnapshotDto),
        [nameof(WindowsSecuritySnapshotDto)] = typeof(WindowsSecuritySnapshotDto),
        [nameof(WindowsSystemSnapshotDto)] = typeof(WindowsSystemSnapshotDto),
        [nameof(TargetedEventsSnapshotDto)] = typeof(TargetedEventsSnapshotDto)
    };

    private sealed record PersistedModuleDto(
        string ModuleId,
        int ChapterNumber,
        string DisplayNameZh,
        string DisplayNameEn,
        CollectionItemStatus Status,
        NotRunReason NotRunReason,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset EndedAtUtc,
        ExecutionPrivilegeLevel Privilege,
        string DataSource,
        ImmutableArray<string> Notes,
        ImmutableArray<CollectionErrorDetail> Errors,
        string? ParsedDataType,
        JsonElement? ParsedDataJson);

    private sealed record PersistedSnapshotDto(
        Guid ScanId,
        ScanMode ScanMode,
        string ComputerName,
        string SoftwareVersion,
        DateTimeOffset StartedAtLocal,
        DateTimeOffset EndedAtLocal,
        string TimeZoneId,
        TimeSpan UtcOffset,
        DateTimeOffset StartedAtUtc,
        DateTimeOffset EndedAtUtc,
        ExecutionPrivilegeLevel Privilege,
        ElevationAttemptSummary? ElevationSummary,
        string PortableRoot,
        ImmutableArray<PersistedModuleDto> Modules);

    public static bool TrySave(PortablePathInfo paths, DiagnosticScanSnapshot snapshot, out string? failureReason)
    {
        try
        {
            var bytes = SerializeSnapshotBytes(snapshot);
            return LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                paths.PortableRoot, RelativeSnapshotPath, RelativeTempPath, bytes, out failureReason);
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public static bool TrySaveCompanionForReport(PortablePathInfo paths, string reportFileName, DiagnosticScanSnapshot snapshot, out string? failureReason)
    {
        try
        {
            var safeName = Path.GetFileName(reportFileName);
            var relPath = $".wdi_history\\snapshots\\{safeName}.snapshot.json";
            var relTmp = $".wdi_history\\snapshots\\.tmp_{Guid.NewGuid():N}.json";
            var bytes = SerializeSnapshotBytes(snapshot);
            return LocalScanHistoryStore.TryWriteAllBytesAtomicallyInsideRoot(
                paths.PortableRoot, relPath, relTmp, bytes, out failureReason);
        }
        catch (Exception ex)
        {
            failureReason = ex.Message;
            return false;
        }
    }

    public static DiagnosticScanSnapshot? TryLoadCompanionForTxtReport(PortablePathInfo paths, string txtFilePath)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(txtFilePath)) return null;
            var adjacentPath = txtFilePath + ".snapshot.json";
            if (File.Exists(adjacentPath))
                return DeserializeSnapshotBytes(File.ReadAllBytes(adjacentPath));

            var fileName = Path.GetFileName(txtFilePath);
            var relPath = $".wdi_history\\snapshots\\{fileName}.snapshot.json";
            if (LocalScanHistoryStore.TryReadAllBytesInsideRoot(paths.PortableRoot, relPath, out var bytes, out _))
                return DeserializeSnapshotBytes(bytes);

            return null;
        }
        catch
        {
            return null;
        }
    }

    private static byte[] SerializeSnapshotBytes(DiagnosticScanSnapshot snapshot)
    {
        var modules = snapshot.ModuleResults.Select(m =>
        {
            string? typeName = m.ParsedData?.GetType().Name;
            JsonElement? jsonEl = null;
            if (typeName is not null && KnownDtoTypes.ContainsKey(typeName))
                jsonEl = JsonSerializer.SerializeToElement(m.ParsedData!, m.ParsedData!.GetType(), JsonOpts);

            return new PersistedModuleDto(
                m.ModuleId,
                m.ChapterNumber,
                m.DisplayNameZh,
                m.DisplayNameEn,
                m.Status,
                m.NotRunReason,
                m.StartedAtUtc,
                m.EndedAtUtc,
                m.Privilege,
                m.DataSource,
                m.Notes,
                m.Errors,
                typeName,
                jsonEl);
        }).ToImmutableArray();

        var dto = new PersistedSnapshotDto(
            snapshot.ScanId,
            snapshot.ScanMode,
            snapshot.ComputerName,
            snapshot.SoftwareVersion,
            snapshot.StartedAtLocal,
            snapshot.EndedAtLocal,
            snapshot.TimeZoneId,
            snapshot.UtcOffset,
            snapshot.StartedAtUtc,
            snapshot.EndedAtUtc,
            snapshot.Privilege,
            snapshot.ElevationSummary,
            snapshot.PortableRoot,
            modules);

        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(JsonSerializer.Serialize(dto, JsonOpts));
    }

    public static DiagnosticScanSnapshot? TryLoad(PortablePathInfo paths)
    {
        try
        {
            if (!LocalScanHistoryStore.TryReadAllBytesInsideRoot(paths.PortableRoot, RelativeSnapshotPath, out var bytes, out _))
                return null;
            return DeserializeSnapshotBytes(bytes);
        }
        catch
        {
            return null;
        }
    }

    private static DiagnosticScanSnapshot? DeserializeSnapshotBytes(byte[] bytes)
    {
        try
        {
            var json = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF
                ? Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3)
                : Encoding.UTF8.GetString(bytes);

            var dto = JsonSerializer.Deserialize<PersistedSnapshotDto>(json, JsonOpts);
            if (dto is null) return null;

            var unknownTypes = new List<string>();
            var modules = dto.Modules.Select(m =>
            {
                object? parsed = null;
                if (!string.IsNullOrWhiteSpace(m.ParsedDataType) && m.ParsedDataJson.HasValue)
                {
                    if (KnownDtoTypes.TryGetValue(m.ParsedDataType, out var targetType))
                    {
                        parsed = m.ParsedDataJson.Value.Deserialize(targetType, JsonOpts);
                    }
                    else
                    {
                        unknownTypes.Add($"{m.ModuleId}:{m.ParsedDataType}");
                        System.Diagnostics.Debug.WriteLine($"[LastScanSnapshotStore] Unknown ParsedDataType '{m.ParsedDataType}' for module '{m.ModuleId}' (dropped).");
                    }
                }

                var notes = m.Notes.IsDefault ? ImmutableArray<string>.Empty : m.Notes;
                if (!string.IsNullOrWhiteSpace(m.ParsedDataType) && !KnownDtoTypes.ContainsKey(m.ParsedDataType))
                    notes = notes.Add($"WARN:UNKNOWN_DTO_TYPE:{m.ParsedDataType}");

                return new ModuleExecutionResult
                {
                    ModuleId = m.ModuleId,
                    ChapterNumber = m.ChapterNumber,
                    DisplayNameZh = m.DisplayNameZh,
                    DisplayNameEn = m.DisplayNameEn,
                    Status = m.Status,
                    NotRunReason = m.NotRunReason,
                    StartedAtUtc = m.StartedAtUtc,
                    EndedAtUtc = m.EndedAtUtc,
                    Privilege = m.Privilege,
                    DataSource = m.DataSource,
                    Notes = notes,
                    Errors = m.Errors.IsDefault ? ImmutableArray<CollectionErrorDetail>.Empty : m.Errors,
                    ParsedData = parsed
                };
            }).ToImmutableArray();
            LastUnknownDtoTypes = unknownTypes.ToArray();

            return new DiagnosticScanSnapshot
            {
                ScanId = dto.ScanId,
                ScanMode = dto.ScanMode,
                ComputerName = dto.ComputerName,
                SoftwareVersion = dto.SoftwareVersion,
                StartedAtLocal = dto.StartedAtLocal,
                EndedAtLocal = dto.EndedAtLocal,
                TimeZoneId = dto.TimeZoneId,
                UtcOffset = dto.UtcOffset,
                StartedAtUtc = dto.StartedAtUtc,
                EndedAtUtc = dto.EndedAtUtc,
                Privilege = dto.Privilege,
                ElevationSummary = dto.ElevationSummary,
                PortableRoot = dto.PortableRoot,
                ModuleResults = modules
            };
        }
        catch
        {
            return null;
        }
    }
}
