using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using Microsoft.Win32;
using WinDeviceInspector.Collectors.SystemInfo;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Collectors.Native;

public sealed record PowerQueryOutcome(
    bool Succeeded,
    PowerAndBatterySnapshotDto Snapshot,
    ImmutableArray<CollectionErrorDetail> Errors,
    ImmutableArray<string> Notes,
    bool BackgroundWorkerStillRunning = false,
    bool AnyTimedOut = false);

public interface IPowerQueryClient
{
    Task<PowerQueryOutcome> QueryPowerAndBatteryAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

public sealed record NativePowerSchemeProbeResult(uint ReturnCode, Guid? SchemeGuid, string? FriendlyName);
public sealed record NativeSystemPowerStatusProbeResult(bool Succeeded, int Win32Error, byte AcLineStatus, byte BatteryFlag, byte BatteryLifePercent, byte SystemStatusFlag);
public sealed record NativePowerSettingIndexProbeResult(uint AcReturnCode, uint AcValue, uint DcReturnCode, uint DcValue);
public sealed record NativeFastStartupProbeResult(CollectionItemStatus Status, bool? Enabled, string? ErrorDetail = null);

/// <summary>
/// 纯只读 Windows Power Management API (powrprof.dll + kernel32.dll GetSystemPowerStatus)、
/// 只读注册表 (HiberbootEnabled) 与 CIM Win32_Battery 采集。
/// 严格检查原生返回码与 GetLastWin32Error；绝不将 Unknown 电池状态擅自改写为 NotPresent；严禁修改电源计划。
/// </summary>
public sealed class NativePowerClient : IPowerQueryClient
{
    // Official Windows Power Setting Subgroups & Setting GUIDs (read-only)
    public static readonly Guid SubProcessor = new("54533251-82be-4824-96c1-47b60b740d00");
    public static readonly Guid SettingProcThrottleMin = new("893dee8e-2bef-41e0-89c6-b55d0929964c");
    public static readonly Guid SettingProcThrottleMax = new("bc5038f7-23e0-4960-96da-33abaf5935ec");

    public static readonly Guid SubSleep = new("238c9fa8-0aad-41ed-83f4-97be242c8f20");
    public static readonly Guid SettingStandbyIdle = new("29f6c1db-86da-48c5-9fdb-f2b67b1f44da");
    public static readonly Guid SettingHibernateIdle = new("9d7815a6-7ee4-497e-8888-515a05f02364");

    public static readonly Guid SubUsb = new("2a737441-1930-4402-8d77-b2bebba308a3");
    public static readonly Guid SettingUsbSelectiveSuspend = new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226");

    public static readonly Guid SubPciExpress = new("501a4d13-42af-4429-9fd1-a8218c268e20");
    public static readonly Guid SettingPcieAspm = new("ee12f906-d277-404b-b6da-e5fa1a576df5");

    public static readonly Guid SubDisk = new("0012ee47-9041-4b5d-9b77-535fba8b1442");
    public static readonly Guid SettingDiskIdle = new("6738e2c4-e8a5-4a42-b16a-e040e769756e");

    private const string FastStartupRegPath = @"SYSTEM\CurrentControlSet\Control\Session Manager\Power";

    private readonly INativeSystemQueryClient _cimClient;
    private readonly Func<NativePowerSchemeProbeResult> _schemeProbe;
    private readonly Func<NativeSystemPowerStatusProbeResult> _systemPowerProbe;
    private readonly Func<Guid, Guid, Guid, NativePowerSettingIndexProbeResult> _settingIndexProbe;
    private readonly Func<NativeFastStartupProbeResult> _fastStartupProbe;

    public NativePowerClient(INativeSystemQueryClient cimClient)
        : this(cimClient, ProbeActiveSchemeNative, ProbeSystemPowerStatusNative, ProbePowerSettingIndexNative, ProbeFastStartupNative)
    {
    }

    public NativePowerClient(
        INativeSystemQueryClient cimClient,
        Func<NativePowerSchemeProbeResult> schemeProbe,
        Func<NativeSystemPowerStatusProbeResult> systemPowerProbe)
        : this(cimClient, schemeProbe, systemPowerProbe, ProbePowerSettingIndexNative, ProbeFastStartupNative)
    {
    }

    public NativePowerClient(
        INativeSystemQueryClient cimClient,
        Func<NativePowerSchemeProbeResult> schemeProbe,
        Func<NativeSystemPowerStatusProbeResult> systemPowerProbe,
        Func<Guid, Guid, Guid, NativePowerSettingIndexProbeResult> settingIndexProbe,
        Func<NativeFastStartupProbeResult> fastStartupProbe)
    {
        _cimClient = cimClient;
        _schemeProbe = schemeProbe;
        _systemPowerProbe = systemPowerProbe;
        _settingIndexProbe = settingIndexProbe;
        _fastStartupProbe = fastStartupProbe;
    }

    public async Task<PowerQueryOutcome> QueryPowerAndBatteryAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();

        Guid? activeSchemeGuid = null;
        string? schemeGuidStr = null;
        string? schemeName = null;
        string planStatus = "Unknown";
        string acDc = "Unknown";
        string batteryPresence = "Unknown";
        var settings = ImmutableDictionary.CreateBuilder<string, string>();
        var powerSettings = ImmutableArray.CreateBuilder<PowerSettingItem>();
        bool schemeSucceeded = false;
        bool spsSucceeded = false;

        await Task.Run(() =>
        {
            // 1. Active Power Plan via powrprof.dll (strictly check return code)
            try
            {
                var probe = _schemeProbe();
                if (probe.ReturnCode == 0 && probe.SchemeGuid.HasValue)
                {
                    activeSchemeGuid = probe.SchemeGuid.Value;
                    schemeGuidStr = probe.SchemeGuid.Value.ToString("D").ToUpperInvariant();
                    schemeName = probe.FriendlyName;
                    planStatus = "Active";
                    schemeSucceeded = true;
                }
                else
                {
                    planStatus = "QueryFailed";
                    errors.Add(new CollectionErrorDetail
                    {
                        DataSource = "powrprof.dll:PowerGetActiveScheme",
                        ErrorCode = "POWER_SCHEME_WIN32_ERROR",
                        NativeErrorCode = unchecked((int)probe.ReturnCode),
                        RawErrorMessage = $"PowerGetActiveScheme failed with Win32 return code {probe.ReturnCode} (0x{probe.ReturnCode:X8})."
                    });
                }
            }
            catch (Exception ex)
            {
                planStatus = "QueryFailed";
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = "powrprof.dll:PowerGetActiveScheme",
                    ErrorCode = "POWER_SCHEME_EXCEPTION",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult
                });
            }

            // 2. AC/DC & Battery Presence via kernel32 GetSystemPowerStatus (strictly check bool + LastError)
            try
            {
                var sps = _systemPowerProbe();
                if (sps.Succeeded)
                {
                    spsSucceeded = true;
                    acDc = sps.AcLineStatus switch
                    {
                        1 => "ACOnline",
                        0 => "DCBattery",
                        _ => "Unknown"
                    };

                    // Check 255 (0xFF = Unknown) BEFORE bitmask 128 (0x80 = No system battery), because (255 & 128) != 0!
                    if (sps.BatteryFlag == 255)
                    {
                        batteryPresence = "Unknown";
                    }
                    else if ((sps.BatteryFlag & 128) != 0)
                    {
                        batteryPresence = "NotPresent";
                    }
                    else
                    {
                        batteryPresence = "Present";
                    }

                    settings["SystemStatusFlag_BatterySaver"] = sps.SystemStatusFlag == 1 ? "On" : "Off";
                    if (sps.BatteryLifePercent <= 100)
                        settings["SystemBatteryLifePercent"] = $"{sps.BatteryLifePercent}%";
                }
                else
                {
                    errors.Add(new CollectionErrorDetail
                    {
                        DataSource = "kernel32.dll:GetSystemPowerStatus",
                        ErrorCode = "GET_SYSTEM_POWER_STATUS_FAILED",
                        NativeErrorCode = sps.Win32Error,
                        RawErrorMessage = $"GetSystemPowerStatus returned FALSE (Win32 LastError={sps.Win32Error})."
                    });
                }
            }
            catch (Exception ex)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = "kernel32.dll:GetSystemPowerStatus",
                    ErrorCode = "GET_SYSTEM_POWER_STATUS_EXCEPTION",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult
                });
            }

            // 3. Read 7 core powrprof.dll AC/DC power sub-settings + 1 read-only Registry Fast Startup setting
            CollectPowerSubSettings(activeSchemeGuid, powerSettings, errors);
        }, cancellationToken).ConfigureAwait(false);

        // 4. Query CIM Win32_Battery for detailed battery info (bounded by timeout)
        var subTimeout = timeout > TimeSpan.Zero
            ? TimeSpan.FromTicks(Math.Min(timeout.Ticks / 2, TimeSpan.FromSeconds(5).Ticks))
            : TimeSpan.FromSeconds(5);

        var batteries = ImmutableArray.CreateBuilder<BatteryUnitInfo>();
        bool anyDetached = false;
        bool anyTimedOut = false;

        var batOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_Battery",
            ["Name", "Caption", "Chemistry", "DesignCapacity", "FullChargeCapacity", "EstimatedChargeRemaining", "BatteryStatus", "Status"],
            subTimeout,
            cancellationToken).ConfigureAwait(false);

        if (batOutcome.BackgroundWorkerStillRunning) anyDetached = true;
        if (batOutcome.TimedOut) anyTimedOut = true;

        if (!batOutcome.Succeeded && batOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_Battery",
                ErrorCode = batOutcome.TimedOut
                    ? (batOutcome.BackgroundWorkerStillRunning ? "CIM_BATTERY_TIMEOUT_DETACHED" : "CIM_BATTERY_TIMEOUT")
                    : "CIM_BATTERY_FAILED",
                RawErrorMessage = batOutcome.Error.Message,
                ExceptionType = batOutcome.Error.GetType().FullName,
                HResult = batOutcome.Error.HResult
            });
        }
        else if (batOutcome.Rows.Count > 0)
        {
            batteryPresence = "Present";

            var cycleOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "BatteryCycleCount",
                ["CycleCount"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);

            if (cycleOutcome.BackgroundWorkerStillRunning) anyDetached = true;
            if (cycleOutcome.TimedOut) anyTimedOut = true;

            uint? cycleCount = null;
            if (!cycleOutcome.Succeeded && cycleOutcome.Error is not null)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = @"root\wmi:BatteryCycleCount",
                    ErrorCode = cycleOutcome.TimedOut
                        ? (cycleOutcome.BackgroundWorkerStillRunning ? "WMI_BATTERY_CYCLECOUNT_TIMEOUT_DETACHED" : "WMI_BATTERY_CYCLECOUNT_TIMEOUT")
                        : "WMI_BATTERY_CYCLECOUNT_UNAVAILABLE",
                    RawErrorMessage = cycleOutcome.Error.Message,
                    ExceptionType = cycleOutcome.Error.GetType().FullName,
                    HResult = cycleOutcome.Error.HResult
                });
                settings["BatteryCycleCountStatus"] = "Unavailable (query failed; see error log)";
            }
            else if (cycleOutcome.Rows.Count > 0 &&
                cycleOutcome.Rows[0].TryGetValue("CycleCount", out var ccObj) && ccObj is not null &&
                uint.TryParse(Convert.ToString(ccObj, CultureInfo.InvariantCulture), out var parsedCc))
            {
                cycleCount = parsedCc;
            }

            // Win32_Battery leaves DesignCapacity / FullChargeCapacity NULL on most Win10/11 laptops.
            // Query root\wmi BatteryStaticData and BatteryFullChargedCapacity read-only as authoritative sources.
            uint? wmiDesignMwh = null;
            uint? wmiFullMwh = null;
            var staticOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "BatteryStaticData",
                ["DesignedCapacity"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);
            if (staticOutcome.BackgroundWorkerStillRunning) anyDetached = true;
            if (staticOutcome.TimedOut) anyTimedOut = true;
            if (staticOutcome.Succeeded && staticOutcome.Rows.Count > 0)
            {
                wmiDesignMwh = GetUInt(staticOutcome.Rows[0], "DesignedCapacity");
            }
            else if (!staticOutcome.Succeeded && staticOutcome.Error is not null)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = @"root\wmi:BatteryStaticData",
                    ErrorCode = staticOutcome.TimedOut ? "WMI_BATTERY_STATIC_TIMEOUT" : "WMI_BATTERY_STATIC_UNAVAILABLE",
                    RawErrorMessage = staticOutcome.Error.Message,
                    ExceptionType = staticOutcome.Error.GetType().FullName,
                    HResult = staticOutcome.Error.HResult
                });
            }

            var fullCapOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "BatteryFullChargedCapacity",
                ["FullChargedCapacity"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);
            if (fullCapOutcome.BackgroundWorkerStillRunning) anyDetached = true;
            if (fullCapOutcome.TimedOut) anyTimedOut = true;
            if (fullCapOutcome.Succeeded && fullCapOutcome.Rows.Count > 0)
            {
                wmiFullMwh = GetUInt(fullCapOutcome.Rows[0], "FullChargedCapacity");
            }
            else if (!fullCapOutcome.Succeeded && fullCapOutcome.Error is not null)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = @"root\wmi:BatteryFullChargedCapacity",
                    ErrorCode = fullCapOutcome.TimedOut ? "WMI_BATTERY_FULLCAP_TIMEOUT" : "WMI_BATTERY_FULLCAP_UNAVAILABLE",
                    RawErrorMessage = fullCapOutcome.Error.Message,
                    ExceptionType = fullCapOutcome.Error.GetType().FullName,
                    HResult = fullCapOutcome.Error.HResult
                });
            }

            foreach (var row in batOutcome.Rows)
            {
                var designMwh = GetUInt(row, "DesignCapacity") ?? wmiDesignMwh;
                var fullMwh = GetUInt(row, "FullChargeCapacity") ?? wmiFullMwh;
                batteries.Add(new BatteryUnitInfo
                {
                    Name = GetStr(row, "Name") ?? GetStr(row, "Caption"),
                    Manufacturer = null,
                    Chemistry = MapChemistry(GetUInt(row, "Chemistry")),
                    DesignCapacityMwh = designMwh is > 0 ? designMwh : null,
                    FullChargedCapacityMwh = fullMwh is > 0 ? fullMwh : null,
                    RemainingCapacityMwh = null,
                    EstimatedChargePercent = GetInt(row, "EstimatedChargeRemaining"),
                    BatteryStatusRaw = MapBatteryStatus(GetUInt(row, "BatteryStatus")) ?? GetStr(row, "Status"),
                    CycleCount = cycleCount,
                    PowerAdapterInfo = acDc == "ACOnline" ? "AC Online (Adapter wattage/brand not exposed by standard Windows API)" : null
                });
            }
        }
        // IMPORTANT: Do NOT convert BatteryPresence="Unknown" to "NotPresent" when GetSystemPowerStatus
        // failed or reported BatteryFlag=255. Only explicit NO_SYSTEM_BATTERY (flag 128) sets NotPresent.

        if (batteryPresence == "NotPresent")
        {
            notes.Add("NOTE:DESKTOP_NO_BATTERY");
        }
        notes.Add("NOTE:DESKTOP_PSU_UNREADABLE");

        // Query Device Power Management Policies (MSPower_DeviceEnable / MSPower_DeviceWakeEnable, best-effort)
        var devPowerList = ImmutableArray.CreateBuilder<DevicePowerPolicyItem>();
        try
        {
            var enableOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "MSPower_DeviceEnable",
                ["InstanceName", "Enable"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);
            var wakeOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "MSPower_DeviceWakeEnable",
                ["InstanceName", "Enable"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);

            var wakeMap = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (wakeOutcome.Succeeded)
            {
                foreach (var r in wakeOutcome.Rows)
                {
                    var inst = GetStr(r, "InstanceName");
                    if (!string.IsNullOrWhiteSpace(inst) && r.TryGetValue("Enable", out var wObj) && wObj is bool wb)
                        wakeMap[inst] = wb;
                }
            }

            if (enableOutcome.Succeeded)
            {
                foreach (var r in enableOutcome.Rows.Take(64))
                {
                    var inst = GetStr(r, "InstanceName");
                    if (string.IsNullOrWhiteSpace(inst)) continue;
                    bool? en = r.TryGetValue("Enable", out var eObj) && eObj is bool eb ? eb : null;
                    bool? wk = wakeMap.TryGetValue(inst, out var wVal) ? wVal : null;
                    devPowerList.Add(new DevicePowerPolicyItem(inst, en, wk));
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch { }

        var dto = new PowerAndBatterySnapshotDto
        {
            ActivePowerPlanName = schemeName,
            ActivePowerPlanGuid = schemeGuidStr,
            PowerPlanStatus = planStatus,
            AcDcLineStatus = acDc,
            BatteryPresence = batteryPresence,
            Batteries = batteries.ToImmutable(),
            PowerManagementSettings = settings.ToImmutable(),
            PowerSettings = powerSettings.ToImmutable(),
            DevicePowerPolicies = devPowerList.ToImmutable()
        };

        var anyPrimarySucceeded = schemeSucceeded || spsSucceeded || (batOutcome.Succeeded && batOutcome.Rows.Count > 0);
        return new PowerQueryOutcome(
            Succeeded: anyPrimarySucceeded,
            Snapshot: dto,
            Errors: errors.ToImmutable(),
            Notes: notes.ToImmutable(),
            BackgroundWorkerStillRunning: anyDetached,
            AnyTimedOut: anyTimedOut);
    }

    private void CollectPowerSubSettings(
        Guid? activeSchemeGuid,
        ImmutableArray<PowerSettingItem>.Builder output,
        ImmutableArray<CollectionErrorDetail>.Builder errors)
    {
        var specs = new (string Zh, string En, Guid Subgroup, Guid Setting, Func<uint, string> Formatter)[]
        {
            ("处理器最小状态", "Minimum Processor State", SubProcessor, SettingProcThrottleMin, FormatPercent),
            ("处理器最大状态", "Maximum Processor State", SubProcessor, SettingProcThrottleMax, FormatPercent),
            ("睡眠超时", "Sleep After", SubSleep, SettingStandbyIdle, FormatTimeoutSeconds),
            ("休眠超时", "Hibernate After", SubSleep, SettingHibernateIdle, FormatTimeoutSeconds),
            ("USB 选择性暂停", "USB Selective Suspend", SubUsb, SettingUsbSelectiveSuspend, FormatEnabledDisabled),
            ("PCIe 链路状态电源管理", "PCI Express Link State Power Management", SubPciExpress, SettingPcieAspm, FormatPcieAspm),
            ("硬盘关闭时间", "Turn Off Hard Disk After", SubDisk, SettingDiskIdle, FormatTimeoutSeconds)
        };

        foreach (var spec in specs)
        {
            if (!activeSchemeGuid.HasValue)
            {
                output.Add(new PowerSettingItem
                {
                    SettingNameZh = spec.Zh,
                    SettingNameEn = spec.En,
                    AcValueText = null,
                    DcValueText = null,
                    QueryStatus = CollectionItemStatus.Unavailable,
                    Source = "powrprof.dll (Active scheme unavailable)"
                });
                continue;
            }

            try
            {
                var idx = _settingIndexProbe(activeSchemeGuid.Value, spec.Subgroup, spec.Setting);
                bool acOk = idx.AcReturnCode == 0;
                bool dcOk = idx.DcReturnCode == 0;
                CollectionItemStatus status;
                if (acOk && dcOk)
                    status = CollectionItemStatus.Success;
                else if (acOk || dcOk)
                    status = CollectionItemStatus.Partial;
                else
                    status = MapWin32CodeToStatus(idx.AcReturnCode != 0 ? idx.AcReturnCode : idx.DcReturnCode);

                output.Add(new PowerSettingItem
                {
                    SettingNameZh = spec.Zh,
                    SettingNameEn = spec.En,
                    AcValueText = acOk ? spec.Formatter(idx.AcValue) : null,
                    DcValueText = dcOk ? spec.Formatter(idx.DcValue) : null,
                    QueryStatus = status,
                    Source = "powrprof.dll:PowerReadACValueIndex/PowerReadDCValueIndex"
                });
            }
            catch (Exception ex)
            {
                output.Add(new PowerSettingItem
                {
                    SettingNameZh = spec.Zh,
                    SettingNameEn = spec.En,
                    QueryStatus = CollectionItemStatus.Failed,
                    Source = "powrprof.dll:PowerReadACValueIndex/PowerReadDCValueIndex"
                });
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = $"powrprof.dll:{spec.En}",
                    ErrorCode = "POWER_SETTING_READ_EXCEPTION",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult
                });
            }
        }

        // 8. Fast Startup (HiberbootEnabled) via read-only Registry
        try
        {
            var fast = _fastStartupProbe();
            string? valText = fast.Enabled switch
            {
                true => "Enabled (HiberbootEnabled=1)",
                false => "Disabled (HiberbootEnabled=0)",
                null => null
            };
            output.Add(new PowerSettingItem
            {
                SettingNameZh = "快速启动",
                SettingNameEn = "Fast Startup (HiberbootEnabled)",
                AcValueText = valText,
                DcValueText = valText,
                QueryStatus = fast.Status,
                Source = @"Registry(ReadOnly):HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power\HiberbootEnabled"
            });
            if (!string.IsNullOrWhiteSpace(fast.ErrorDetail))
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = "Registry:HiberbootEnabled",
                    ErrorCode = "FAST_STARTUP_READ_ERROR",
                    RawErrorMessage = fast.ErrorDetail
                });
            }
        }
        catch (Exception ex)
        {
            output.Add(new PowerSettingItem
            {
                SettingNameZh = "快速启动",
                SettingNameEn = "Fast Startup (HiberbootEnabled)",
                QueryStatus = CollectionItemStatus.Failed,
                Source = @"Registry(ReadOnly):HKLM\SYSTEM\CurrentControlSet\Control\Session Manager\Power\HiberbootEnabled"
            });
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "Registry:HiberbootEnabled",
                ErrorCode = "FAST_STARTUP_EXCEPTION",
                RawErrorMessage = ex.Message,
                ExceptionType = ex.GetType().FullName,
                HResult = ex.HResult
            });
        }
    }

    private static string FormatPercent(uint value) => $"{value}%";

    private static string FormatTimeoutSeconds(uint seconds)
    {
        if (seconds == 0) return "Never (0s)";
        if (seconds % 60 == 0) return $"{seconds / 60} min ({seconds}s)";
        return $"{seconds}s";
    }

    private static string FormatEnabledDisabled(uint value) => value switch
    {
        0 => "Disabled (0)",
        1 => "Enabled (1)",
        _ => $"Raw({value})"
    };

    private static string FormatPcieAspm(uint value) => value switch
    {
        0 => "Off (0)",
        1 => "Moderate power savings (1)",
        2 => "Maximum power savings (2)",
        _ => $"Raw({value})"
    };

    private static CollectionItemStatus MapWin32CodeToStatus(uint code) => code switch
    {
        0 => CollectionItemStatus.Success,
        5 or 1314 => CollectionItemStatus.PermissionDenied,
        50 => CollectionItemStatus.Unsupported,
        2 or 1168 => CollectionItemStatus.NotFound,
        _ => CollectionItemStatus.Failed
    };

    private static NativePowerSchemeProbeResult ProbeActiveSchemeNative()
    {
        IntPtr pGuid = IntPtr.Zero;
        try
        {
            var rc = PowerGetActiveScheme(IntPtr.Zero, out pGuid);
            if (rc == 0 && pGuid != IntPtr.Zero)
            {
                var guid = Marshal.PtrToStructure<Guid>(pGuid);
                return new NativePowerSchemeProbeResult(0, guid, ReadSchemeFriendlyName(guid));
            }
            return new NativePowerSchemeProbeResult(rc == 0 ? 1u : rc, null, null);
        }
        finally
        {
            if (pGuid != IntPtr.Zero) LocalFree(pGuid);
        }
    }

    private static NativeSystemPowerStatusProbeResult ProbeSystemPowerStatusNative()
    {
        var ok = GetSystemPowerStatus(out var sps);
        var err = ok ? 0 : Marshal.GetLastWin32Error();
        return new NativeSystemPowerStatusProbeResult(ok, err, sps.ACLineStatus, sps.BatteryFlag, sps.BatteryLifePercent, sps.SystemStatusFlag);
    }

    private static NativePowerSettingIndexProbeResult ProbePowerSettingIndexNative(Guid schemeGuid, Guid subGroupGuid, Guid settingGuid)
    {
        var acScheme = schemeGuid;
        var acSub = subGroupGuid;
        var acSet = settingGuid;
        var acRc = PowerReadACValueIndex(IntPtr.Zero, ref acScheme, ref acSub, ref acSet, out uint acVal);

        var dcScheme = schemeGuid;
        var dcSub = subGroupGuid;
        var dcSet = settingGuid;
        var dcRc = PowerReadDCValueIndex(IntPtr.Zero, ref dcScheme, ref dcSub, ref dcSet, out uint dcVal);

        return new NativePowerSettingIndexProbeResult(acRc, acVal, dcRc, dcVal);
    }

    private static NativeFastStartupProbeResult ProbeFastStartupNative()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(FastStartupRegPath, writable: false);
            if (key is null)
                return new NativeFastStartupProbeResult(CollectionItemStatus.NotFound, null);
            var raw = key.GetValue("HiberbootEnabled");
            if (raw is null)
                return new NativeFastStartupProbeResult(CollectionItemStatus.NotFound, null);
            var parsed = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            return new NativeFastStartupProbeResult(CollectionItemStatus.Success, parsed != 0);
        }
        catch (UnauthorizedAccessException ex)
        {
            return new NativeFastStartupProbeResult(CollectionItemStatus.PermissionDenied, null, ex.Message);
        }
        catch (System.Security.SecurityException ex)
        {
            return new NativeFastStartupProbeResult(CollectionItemStatus.PermissionDenied, null, ex.Message);
        }
        catch (Exception ex)
        {
            return new NativeFastStartupProbeResult(CollectionItemStatus.Failed, null, ex.Message);
        }
    }

    private static string? ReadSchemeFriendlyName(Guid schemeGuid)
    {
        uint bufSize = 0;
        var rc = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, null, ref bufSize);
        // Win32 PowerReadFriendlyName returns ERROR_MORE_DATA (234) on the buffer-size probe call when buf is null.
        if ((rc != 0 && rc != 234) || bufSize == 0 || bufSize > 8192) return null;
        var buf = new byte[bufSize];
        rc = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, buf, ref bufSize);
        if (rc != 0) return null;
        return System.Text.Encoding.Unicode.GetString(buf, 0, (int)bufSize).TrimEnd('\0');
    }

    private static string? GetStr(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) ? v?.ToString() : null;

    private static uint? GetUInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && uint.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var u) ? u : null;

    private static int? GetInt(IReadOnlyDictionary<string, object?> r, string k) =>
        r.TryGetValue(k, out var v) && v is not null && int.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), out var i) ? i : null;

    private static string? MapChemistry(uint? c) => c switch
    {
        1 => "Other",
        2 => "Unknown",
        3 => "Lead Acid",
        4 => "Nickel Cadmium",
        5 => "Nickel Metal Hydride",
        6 => "Lithium-ion",
        7 => "Zinc Air",
        8 => "Lithium Polymer",
        _ => null
    };

    private static string? MapBatteryStatus(uint? s) => s switch
    {
        1 => "Discharging",
        2 => "AC Connected / Not Charging",
        3 => "Fully Charged",
        4 => "Low",
        5 => "Critical",
        6 => "Charging",
        7 => "Charging and High",
        8 => "Charging and Low",
        9 => "Charging and Critical",
        11 => "Partially Charged",
        _ => null
    };

    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;
        public byte BatteryFlag;
        public byte BatteryLifePercent;
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS lpSystemPowerStatus);

    [DllImport("powrprof.dll")]
    private static extern uint PowerGetActiveScheme(IntPtr UserRootPowerKey, out IntPtr ActivePolicyGuid);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint AcValueIndex);

    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        ref Guid SubGroupOfPowerSettingsGuid,
        ref Guid PowerSettingGuid,
        out uint DcValueIndex);

    [DllImport("powrprof.dll", CharSet = CharSet.Unicode)]
    private static extern uint PowerReadFriendlyName(
        IntPtr RootPowerKey,
        ref Guid SchemeGuid,
        IntPtr SubGroupOfPowerSettingsGuid,
        IntPtr PowerSettingGuid,
        [Out] byte[]? Buffer,
        ref uint BufferSize);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);
}
