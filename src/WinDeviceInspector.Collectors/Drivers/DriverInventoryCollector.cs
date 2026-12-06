using System.Collections.Immutable;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Drivers;

public sealed class DriverInventoryCollector : IDiagnosticCollectorModule
{
    private readonly INativeSystemQueryClient _cim;

    public DriverInventoryCollector(INativeSystemQueryClient cim) => _cim = cim;

    public string ModuleId => "drivers_inventory";
    public int ChapterNumber => 7;
    public string DisplayNameZh => "驱动信息";
    public string DisplayNameEn => "Drivers";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(15);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.UtcNow;
        var q = await _cim.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPSignedDriver",
            ["DeviceName", "DeviceID", "DeviceClass", "DriverProviderName", "DriverVersion", "DriverDate", "InfName", "IsSigned", "Signer", "HardWareID"],
            TimeSpan.FromSeconds(10),
            cancellationToken).ConfigureAwait(false);

        if (!q.Succeeded)
        {
            var errStatus = q.TimedOut
                ? CollectionItemStatus.Failed
                : q.Error is not null
                    ? NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, q.Error)
                    : CollectionItemStatus.Failed;
            var execState = q.TimedOut && q.BackgroundWorkerStillRunning
                ? "DetachedBackgroundWorkerStillRunning"
                : q.TimedOut
                    ? "TimedOut"
                    : "Faulted";
            var errors = q.Error is not null
                ? ImmutableArray.Create(new CollectionErrorDetail
                {
                    DataSource = "CIMv2:Win32_PnPSignedDriver",
                    ErrorCode = q.TimedOut
                        ? (q.BackgroundWorkerStillRunning ? "CIM_DRIVER_TIMEOUT_DETACHED" : "CIM_DRIVER_TIMEOUT")
                        : $"CIM_DRIVER_{errStatus.ToString().ToUpperInvariant()}",
                    RawErrorMessage = q.Error.Message,
                    ExceptionType = q.Error.GetType().FullName,
                    HResult = q.Error.HResult
                })
                : ImmutableArray<CollectionErrorDetail>.Empty;

            return new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = errStatus,
                DataSource = "CIMv2:Win32_PnPSignedDriver",
                StartedAtUtc = started,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege,
                ExecutionState = execState,
                Errors = errors
            };
        }

        var list = new List<DriverInventoryRecord>();
        int signed = 0, unsigned = 0, unknown = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in q.Rows)
        {
            var devId = GetStr(row, "DeviceID");
            var inf = GetStr(row, "InfName");
            var ver = GetStr(row, "DriverVersion");
            var key = $"{devId}|{inf}|{ver}";
            if (!seen.Add(key)) continue;

            bool? isSigned = TryBool(row, "IsSigned");
            if (isSigned == true) signed++;
            else if (isSigned == false) unsigned++;
            else unknown++;

            list.Add(new DriverInventoryRecord
            {
                DeviceName = GetStr(row, "DeviceName"),
                DeviceInstanceId = devId,
                ClassName = GetStr(row, "DeviceClass"),
                DriverProvider = GetStr(row, "DriverProviderName"),
                DriverVersion = ver,
                DriverDateRaw = GetStr(row, "DriverDate"),
                InfName = inf,
                IsSigned = isSigned,
                Signer = GetStr(row, "Signer")
            });
        }

        var dto = new DriverSnapshotDto
        {
            Drivers = list.ToImmutableArray(),
            SignedCount = signed,
            UnsignedCount = unsigned,
            UnknownSignatureCount = unknown
        };

        var status = list.Count == 0 ? CollectionItemStatus.NotFound : CollectionItemStatus.Success;
        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = status,
            DataSource = "CIMv2:Win32_PnPSignedDriver",
            StartedAtUtc = started,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = "Completed",
            ParsedData = dto,
            MatchedCount = list.Count,
            EvidenceSources = ImmutableArray.Create(new EvidenceSourceRecord
            {
                ApiName = "CIMv2:Win32_PnPSignedDriver",
                QueryTarget = "SELECT DeviceName,DeviceID,DeviceClass,DriverProviderName,DriverVersion,DriverDate,InfName,IsSigned,Signer FROM Win32_PnPSignedDriver",
                PrivilegeUsed = privilege,
                StartedAtUtc = started,
                DurationMs = (long)(DateTimeOffset.UtcNow - started).TotalMilliseconds,
                RecordCount = list.Count
            })
        };
    }

    private static string? GetStr(IReadOnlyDictionary<string, object?> row, string key) =>
        row.TryGetValue(key, out var v) && v is not null ? v.ToString()?.Trim() : null;

    private static bool? TryBool(IReadOnlyDictionary<string, object?> row, string key)
    {
        if (!row.TryGetValue(key, out var v) || v is null) return null;
        if (v is bool b) return b;
        return bool.TryParse(v.ToString(), out var parsed) ? parsed : null;
    }
}
