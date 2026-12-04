using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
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

/// <summary>
/// 纯只读 Windows Power Management API (powrprof.dll + kernel32.dll GetSystemPowerStatus) 与 CIM Win32_Battery 采集。
/// 严格检查原生返回码与 GetLastWin32Error；绝不将 Unknown 电池状态擅自改写为 NotPresent；严禁修改电源计划。
/// </summary>
public sealed class NativePowerClient : IPowerQueryClient
{
    private readonly INativeSystemQueryClient _cimClient;
    private readonly Func<NativePowerSchemeProbeResult> _schemeProbe;
    private readonly Func<NativeSystemPowerStatusProbeResult> _systemPowerProbe;

    public NativePowerClient(INativeSystemQueryClient cimClient)
        : this(cimClient, ProbeActiveSchemeNative, ProbeSystemPowerStatusNative)
    {
    }

    public NativePowerClient(
        INativeSystemQueryClient cimClient,
        Func<NativePowerSchemeProbeResult> schemeProbe,
        Func<NativeSystemPowerStatusProbeResult> systemPowerProbe)
    {
        _cimClient = cimClient;
        _schemeProbe = schemeProbe;
        _systemPowerProbe = systemPowerProbe;
    }

    public async Task<PowerQueryOutcome> QueryPowerAndBatteryAsync(TimeSpan timeout, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var errors = ImmutableArray.CreateBuilder<CollectionErrorDetail>();
        var notes = ImmutableArray.CreateBuilder<string>();

        string? schemeGuidStr = null;
        string? schemeName = null;
        string planStatus = "Unknown";
        string acDc = "Unknown";
        string batteryPresence = "Unknown";
        var settings = ImmutableDictionary.CreateBuilder<string, string>();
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
        }, cancellationToken).ConfigureAwait(false);

        // 3. Query CIM Win32_Battery for detailed battery info (bounded by timeout)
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

            foreach (var row in batOutcome.Rows)
            {
                batteries.Add(new BatteryUnitInfo
                {
                    Name = GetStr(row, "Name") ?? GetStr(row, "Caption"),
                    Manufacturer = null,
                    Chemistry = MapChemistry(GetUInt(row, "Chemistry")),
                    DesignCapacityMwh = GetUInt(row, "DesignCapacity"),
                    FullChargedCapacityMwh = GetUInt(row, "FullChargeCapacity"),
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

        var dto = new PowerAndBatterySnapshotDto
        {
            ActivePowerPlanName = schemeName,
            ActivePowerPlanGuid = schemeGuidStr,
            PowerPlanStatus = planStatus,
            AcDcLineStatus = acDc,
            BatteryPresence = batteryPresence,
            Batteries = batteries.ToImmutable(),
            PowerManagementSettings = settings.ToImmutable()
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

    private static string? ReadSchemeFriendlyName(Guid schemeGuid)
    {
        uint bufSize = 0;
        var rc = PowerReadFriendlyName(IntPtr.Zero, ref schemeGuid, IntPtr.Zero, IntPtr.Zero, null, ref bufSize);
        if (rc != 0 || bufSize == 0 || bufSize > 8192) return null;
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
