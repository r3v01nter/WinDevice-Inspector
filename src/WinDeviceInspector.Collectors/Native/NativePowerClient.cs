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
    ImmutableArray<string> Notes);

public interface IPowerQueryClient
{
    Task<PowerQueryOutcome> QueryPowerAndBatteryAsync(TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>
/// 纯只读 Windows Power Management API (powrprof.dll + kernel32.dll GetSystemPowerStatus) 与 CIM Win32_Battery 采集。
/// 台式机无电池时如实记录 BatteryPresence=NotPresent，绝不视为采集失败；严禁修改电源计划。
/// </summary>
public sealed class NativePowerClient : IPowerQueryClient
{
    private readonly INativeSystemQueryClient _cimClient;

    public NativePowerClient(INativeSystemQueryClient cimClient)
    {
        _cimClient = cimClient;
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

        await Task.Run(() =>
        {
            // 1. Active Power Plan via powrprof.dll
            IntPtr pGuid = IntPtr.Zero;
            try
            {
                var rc = PowerGetActiveScheme(IntPtr.Zero, out pGuid);
                if (rc == 0 && pGuid != IntPtr.Zero)
                {
                    var guid = Marshal.PtrToStructure<Guid>(pGuid);
                    schemeGuidStr = guid.ToString("D").ToUpperInvariant();
                    schemeName = ReadSchemeFriendlyName(guid);
                    planStatus = "Active";
                }
            }
            catch (Exception ex)
            {
                errors.Add(new CollectionErrorDetail
                {
                    DataSource = "powrprof.dll:PowerGetActiveScheme",
                    ErrorCode = "POWER_SCHEME_QUERY_FAILED",
                    RawErrorMessage = ex.Message,
                    ExceptionType = ex.GetType().FullName,
                    HResult = ex.HResult
                });
            }
            finally
            {
                if (pGuid != IntPtr.Zero) LocalFree(pGuid);
            }

            // 2. AC/DC & Battery Presence via kernel32 GetSystemPowerStatus
            if (GetSystemPowerStatus(out var sps))
            {
                acDc = sps.ACLineStatus switch
                {
                    1 => "ACOnline",
                    0 => "DCBattery",
                    _ => "Unknown"
                };

                if ((sps.BatteryFlag & 128) != 0)
                {
                    batteryPresence = "NotPresent";
                }
                else if (sps.BatteryFlag == 255)
                {
                    batteryPresence = "Unknown";
                }
                else
                {
                    batteryPresence = "Present";
                }

                settings["SystemStatusFlag_BatterySaver"] = sps.SystemStatusFlag == 1 ? "On" : "Off";
                if (sps.BatteryLifePercent <= 100)
                    settings["SystemBatteryLifePercent"] = $"{sps.BatteryLifePercent}%";
            }
        }, cancellationToken).ConfigureAwait(false);

        // 3. Query CIM Win32_Battery for detailed battery info (if any)
        var batteries = ImmutableArray.CreateBuilder<BatteryUnitInfo>();
        var batOutcome = await _cimClient.QueryClassRowsAsync(
            @"\\.\root\cimv2",
            "Win32_Battery",
            ["Name", "Caption", "Chemistry", "DesignCapacity", "FullChargeCapacity", "EstimatedChargeRemaining", "BatteryStatus", "Status"],
            TimeSpan.FromSeconds(5),
            cancellationToken).ConfigureAwait(false);

        if (!batOutcome.Succeeded && batOutcome.Error is not null)
        {
            errors.Add(new CollectionErrorDetail
            {
                DataSource = "CIM:Win32_Battery",
                ErrorCode = batOutcome.TimedOut ? "CIM_BATTERY_TIMEOUT" : "CIM_BATTERY_FAILED",
                RawErrorMessage = batOutcome.Error.Message,
                ExceptionType = batOutcome.Error.GetType().FullName,
                HResult = batOutcome.Error.HResult
            });
        }
        else if (batOutcome.Rows.Count > 0)
        {
            batteryPresence = "Present";
            // Optional root\wmi BatteryStaticData / BatteryCycleCount (best-effort)
            var cycleOutcome = await _cimClient.QueryClassRowsAsync(
                @"\\.\root\wmi",
                "BatteryCycleCount",
                ["CycleCount"],
                TimeSpan.FromSeconds(3),
                cancellationToken).ConfigureAwait(false);
            uint? cycleCount = null;
            if (cycleOutcome.Succeeded && cycleOutcome.Rows.Count > 0 &&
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
        else if (batteryPresence == "Unknown")
        {
            batteryPresence = "NotPresent";
        }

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

        return new PowerQueryOutcome(
            Succeeded: schemeGuidStr is not null || acDc != "Unknown" || errors.Count == 0,
            Snapshot: dto,
            Errors: errors.ToImmutable(),
            Notes: notes.ToImmutable());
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

    [DllImport("kernel32.dll")]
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
