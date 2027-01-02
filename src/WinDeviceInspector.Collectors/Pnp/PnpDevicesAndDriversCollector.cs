using System.Collections.Immutable;
using System.Globalization;
using WinDeviceInspector.Collectors.Native;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Classification;
using WinDeviceInspector.Core.Interfaces;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Pnp;

/// <summary>
/// E02 PnP 设备与驱动清单采集器：保留父子设备关系、硬件 ID、驱动元数据与状态分类。
/// 严禁将已禁用设备(ProblemCode=22)或未知状态自动认定为硬件故障或正常。
/// </summary>
public sealed class PnpDevicesAndDriversCollector : IDiagnosticCollectorModule
{
    private const int CM_PROB_DISABLED = 22;
    private readonly INativeSystemQueryClient _cimClient;
    private readonly ICfgMgr32Client _cfgMgr;

    public PnpDevicesAndDriversCollector(INativeSystemQueryClient cimClient, ICfgMgr32Client cfgMgr)
    {
        _cimClient = cimClient;
        _cfgMgr = cfgMgr;
    }

    public string ModuleId => "pnp_devices_drivers";
    public int ChapterNumber => 6;
    public string DisplayNameZh => "E02 PnP 设备与驱动清单";
    public string DisplayNameEn => "E02 PnP Devices & Drivers Inventory";
    public TimeSpan DefaultTimeout => TimeSpan.FromSeconds(25);

    public async Task<ModuleExecutionResult> CollectAsync(ExecutionPrivilegeLevel privilege, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var startedUtc = DateTimeOffset.UtcNow;
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();

        var pnpOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPEntity",
            ["Name", "DeviceID", "HardwareID", "CompatibleID", "ClassGuid", "PNPClass", "Manufacturer", "Service", "Status", "ConfigManagerErrorCode", "Present"],
            TimeSpan.FromSeconds(10),
            cancellationToken).ConfigureAwait(false);

        if (!pnpOutcome.Succeeded && pnpOutcome.Error is not null)
        {
            var st = NativeErrorClassifier.ClassifyException(NativeApiNamespace.ComOrWmi, pnpOutcome.Error);
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_PnPEntity",
                ErrorCode = pnpOutcome.TimedOut ? "CIM_PNP_TIMEOUT" : $"CIM_PNP_{st.ToString().ToUpperInvariant()}",
                RawErrorMessage = pnpOutcome.Error.Message,
                ExceptionType = pnpOutcome.Error.GetType().FullName,
                HResult = pnpOutcome.Error.HResult
            });
            return new ModuleExecutionResult
            {
                ModuleId = ModuleId,
                ChapterNumber = ChapterNumber,
                DisplayNameZh = DisplayNameZh,
                DisplayNameEn = DisplayNameEn,
                Status = pnpOutcome.TimedOut ? CollectionItemStatus.Failed : st,
                DataSource = "CIMv2 (Win32_PnPEntity, Win32_PnPSignedDriver) + CfgMgr32",
                StartedAtUtc = startedUtc,
                EndedAtUtc = DateTimeOffset.UtcNow,
                Privilege = privilege,
                ExecutionState = pnpOutcome.BackgroundWorkerStillRunning ? "DetachedBackgroundWorkerStillRunning" : "Faulted",
                Errors = errors.ToImmutable()
            };
        }

        var drvOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_PnPSignedDriver",
            ["DeviceID", "DriverProviderName", "DriverVersion", "DriverDate", "InfName"],
            TimeSpan.FromSeconds(8),
            cancellationToken).ConfigureAwait(false);

        var drvMap = new Dictionary<string, IReadOnlyDictionary<string, object?>>(StringComparer.OrdinalIgnoreCase);
        if (drvOutcome.Succeeded)
        {
            foreach (var r in drvOutcome.Rows)
            {
                var id = GetStr(r, "DeviceID");
                if (!string.IsNullOrWhiteSpace(id)) drvMap[id] = r;
            }
        }
        else if (drvOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_PnPSignedDriver",
                ErrorCode = drvOutcome.TimedOut
                    ? (drvOutcome.BackgroundWorkerStillRunning ? "CIM_PNPDRIVER_TIMEOUT_DETACHED" : "CIM_PNPDRIVER_TIMEOUT")
                    : "CIM_PNPDRIVER_FAILED",
                RawErrorMessage = drvOutcome.Error.Message,
                ExceptionType = drvOutcome.Error.GetType().FullName,
                HResult = drvOutcome.Error.HResult
            });
        }

        var devices = ImmutableArray.CreateBuilder<PnpDeviceRecord>();
        var catCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int presentCount = 0, nonPresentCount = 0, disabledCount = 0, notStartedCount = 0, problemCount = 0, unknownStatusCount = 0;
        int cfgNonZeroCount = 0;
        uint firstCfgErrorCode = 0;

        foreach (var row in pnpOutcome.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var devId = GetStr(row, "DeviceID");
            drvMap.TryGetValue(devId ?? string.Empty, out var drvRow);
            var cfg = !string.IsNullOrWhiteSpace(devId) ? _cfgMgr.TryQueryNode(devId) : null;
            if (cfg is not null && cfg.ConfigRetCode != 0)
            {
                if (cfgNonZeroCount == 0) firstCfgErrorCode = cfg.ConfigRetCode;
                cfgNonZeroCount++;
            }

            bool? isPresent = GetBool(row, "Present") ?? (cfg is { Found: true } ? cfg.IsPresent : null);
            int? prob = GetInt(row, "ConfigManagerErrorCode") ?? (cfg is { Found: true } ? (int)cfg.ProblemCode : null);
            var statusRaw = GetStr(row, "Status");
            // Mutually clear classification definitions:
            // - isDisabled: ProblemCode == 22 (CM_PROB_DISABLED); never counted as hardware fault or NotStarted.
            // - isUnknownStatus: neither Status nor ProblemCode available; never counted as NotStarted.
            // - hasNonDisabledProblem: ProblemCode is known, non-zero, and not CM_PROB_DISABLED.
            // - isStarted: Present == true and ProblemCode == 0.
            // - isNotStarted: Present == true, status is known (not UnknownStatus), not Disabled, and not Started.
            bool isDisabled = prob == CM_PROB_DISABLED;
            bool isUnknownStatus = string.IsNullOrWhiteSpace(statusRaw) && !prob.HasValue;
            bool isStarted = prob == 0 && isPresent == true;
            bool hasNonDisabledProblem = prob.HasValue && prob.Value != 0 && !isDisabled;

            if (isPresent == true) presentCount++;
            else if (isPresent == false) nonPresentCount++;

            if (isDisabled) disabledCount++;
            if (isUnknownStatus) unknownStatusCount++;
            if (hasNonDisabledProblem) problemCount++;
            if (isPresent == true && !isDisabled && !isUnknownStatus && !isStarted) notStartedCount++;

            var pnpClass = GetStr(row, "PNPClass");
            var category = ClassifyCategory(devId, pnpClass);
            catCounts[category] = catCounts.TryGetValue(category, out var cur) ? cur + 1 : 1;

            devices.Add(new PnpDeviceRecord
            {
                Name = GetStr(row, "Name"),
                DeviceInstanceId = devId,
                HardwareIds = GetStringArray(row, "HardwareID"),
                CompatibleIds = GetStringArray(row, "CompatibleID"),
                ClassGuid = GetStr(row, "ClassGuid"),
                ClassName = pnpClass,
                Manufacturer = GetStr(row, "Manufacturer"),
                Service = GetStr(row, "Service"),
                DriverProvider = drvRow is not null ? GetStr(drvRow, "DriverProviderName") : null,
                DriverVersion = drvRow is not null ? GetStr(drvRow, "DriverVersion") : null,
                DriverDateRaw = drvRow is not null ? GetStr(drvRow, "DriverDate") : null,
                InfName = drvRow is not null ? GetStr(drvRow, "InfName") : null,
                LocationPaths = cfg?.LocationPaths ?? ImmutableArray<string>.Empty,
                ParentDeviceInstanceId = cfg?.ParentInstanceId,
                ContainerId = cfg?.ContainerId,
                DeviceStatusRaw = statusRaw,
                ProblemCode = prob,
                IsPresent = isPresent,
                IsDisabled = isDisabled,
                IsStarted = isStarted,
                Category = category,
                PcieLinkSummary = _cfgMgr.GetPcieLinkSummary(devId)
            });
        }

        var dto = new PnpDevicesSnapshotDto
        {
            Devices = devices.ToImmutable(),
            TotalCount = devices.Count,
            PresentCount = presentCount,
            NonPresentCount = nonPresentCount,
            DisabledCount = disabledCount,
            NotStartedCount = notStartedCount,
            WithProblemCodeCount = problemCount,
            UnknownStatusCount = unknownStatusCount,
            CategoryCounts = catCounts.ToImmutableDictionary()
        };

        var finalStatus = devices.Count == 0
            ? CollectionItemStatus.NotFound
            : errors.Count > 0
                ? CollectionItemStatus.Partial
                : CollectionItemStatus.Success;

        return new ModuleExecutionResult
        {
            ModuleId = ModuleId,
            ChapterNumber = ChapterNumber,
            DisplayNameZh = DisplayNameZh,
            DisplayNameEn = DisplayNameEn,
            Status = finalStatus,
            DataSource = "CIMv2 (Win32_PnPEntity, Win32_PnPSignedDriver) + CfgMgr32",
            StartedAtUtc = startedUtc,
            EndedAtUtc = DateTimeOffset.UtcNow,
            Privilege = privilege,
            ExecutionState = drvOutcome.BackgroundWorkerStillRunning
                ? "CompletedWithDetachedCimWorker"
                : drvOutcome.TimedOut
                    ? "CompletedWithTimeout"
                    : "Completed",
            ParsedData = dto,
            Errors = errors.ToImmutable(),
            Notes = cfgNonZeroCount > 0
                ? ImmutableArray.Create($"NOTE:CFGMGR32_NONZERO_CR(count={cfgNonZeroCount}, sample=0x{firstCfgErrorCode:X8})")
                : ImmutableArray<string>.Empty
        };
    }

    private static string ClassifyCategory(string? devId, string? pnpClass)
    {
        if (!string.IsNullOrWhiteSpace(pnpClass))
        {
            if (pnpClass.Equals("Display", StringComparison.OrdinalIgnoreCase) || pnpClass.Equals("Monitor", StringComparison.OrdinalIgnoreCase)) return "Display";
            if (pnpClass.Equals("MEDIA", StringComparison.OrdinalIgnoreCase) || pnpClass.Equals("AudioEndpoint", StringComparison.OrdinalIgnoreCase)) return "Audio";
            if (pnpClass.Equals("Net", StringComparison.OrdinalIgnoreCase)) return "Network";
            if (pnpClass.Equals("Bluetooth", StringComparison.OrdinalIgnoreCase)) return "Bluetooth";
            if (pnpClass.Equals("DiskDrive", StringComparison.OrdinalIgnoreCase) || pnpClass.Equals("SCSIAdapter", StringComparison.OrdinalIgnoreCase) || pnpClass.Equals("HDC", StringComparison.OrdinalIgnoreCase)) return "Storage";
            if (pnpClass.Equals("USB", StringComparison.OrdinalIgnoreCase)) return "USB";
            if (pnpClass.Equals("System", StringComparison.OrdinalIgnoreCase)) return "System";
        }
        if (!string.IsNullOrWhiteSpace(devId))
        {
            if (devId.StartsWith(@"PCI\", StringComparison.OrdinalIgnoreCase)) return "PCI";
            if (devId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase)) return "USB";
            if (devId.StartsWith(@"ACPI\", StringComparison.OrdinalIgnoreCase)) return "ACPI";
        }
        return "Other";
    }

    private static string? GetStr(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static int? GetInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var i) ? i : null;

    private static bool? GetBool(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && bool.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var b) ? b : null;

    private static ImmutableArray<string> GetStringArray(IReadOnlyDictionary<string, object?> r, string k)
    {
        if (!r.TryGetValue(k, out var v) || v is null) return ImmutableArray<string>.Empty;
        if (v is string[] arr) return arr.Where(s => !string.IsNullOrWhiteSpace(s)).ToImmutableArray();
        var single = v.ToString();
        return string.IsNullOrWhiteSpace(single) ? ImmutableArray<string>.Empty : ImmutableArray.Create(single);
    }
}
