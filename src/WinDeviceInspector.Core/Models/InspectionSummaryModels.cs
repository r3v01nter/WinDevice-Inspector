using System.Collections.Immutable;
using System.Globalization;

namespace WinDeviceInspector.Core.Models;

/// <summary>
/// T7 二手机验收只读汇总模型（纯 Core 计算，零写入/零内核驱动；渲染在 Wave 2 报告层接入）。
/// </summary>
public static class InspectionFeasibilityNotes
{
    public const string SensorLimitationStatus = "Unsupported";

    public const string SensorLimitationNoteZh =
        "不支持：按安全边界本工具不加载内核驱动、不访问 Ring-0 MSR/SuperIO，因此无法提供主板温度/风扇转速/电压实时传感器监控。";

    public const string SensorLimitationNoteEn =
        "Unsupported: by security design this tool loads no kernel driver and performs no Ring-0 MSR/SuperIO access, so live motherboard temp/fan/voltage sensors are unavailable.";

    public const string EmptyStoragePortNoteZh =
        "不可可靠判定：Windows API 与 SMBIOS 通常不枚举空置的 M.2 / SATA 插槽，未显示不等于主板无可用空槽，请结合主板说明书或目检确认。";

    public const string EmptyStoragePortNoteEn =
        "Not reliably determinable: Windows APIs and SMBIOS typically do not enumerate unpopulated M.2 / SATA slots; absence does not imply no spare slot exists. Confirm visually or via motherboard manual.";
}

public sealed record BatteryHealthSummary(
    string Name,
    uint? DesignCapacityMwh,
    uint? FullChargedCapacityMwh,
    double? HealthPercent,
    uint? CycleCount,
    string StatusNote);

public sealed record FirmwareInventoryItem(
    string Category,
    string Component,
    string Version,
    string Source);

public sealed record DriverAgeEntry(
    string DeviceName,
    string Provider,
    string Version,
    DateTimeOffset DriverDateUtc,
    double AgeYears);

public sealed record DriverAgeSummary(
    int Under1Year,
    int OneToThreeYears,
    int ThreeToFiveYears,
    int OverFiveYears,
    int UnknownDate,
    ImmutableArray<DriverAgeEntry> OldestDrivers);

public sealed record WindowsUpdateAndRebootSummary(
    string? LastUpdateInstallTimeText,
    bool? IsRebootPending,
    int PendingFileRenameCount,
    ImmutableArray<string> Signals,
    CollectionItemStatus Status);

public sealed record InspectionSnapshotSummary(
    ImmutableArray<BatteryHealthSummary> Batteries,
    ImmutableArray<FirmwareInventoryItem> FirmwareItems,
    DriverAgeSummary DriverAges,
    WindowsUpdateAndRebootSummary WindowsUpdateAndReboot,
    string SensorFeasibilityStatus,
    string SensorLimitationNoteZh,
    string SensorLimitationNoteEn,
    string EmptyStoragePortNoteZh,
    string EmptyStoragePortNoteEn);

public static class InspectionSummaryBuilder
{
    public static InspectionSnapshotSummary Build(DiagnosticScanSnapshot snapshot, DateTimeOffset? referenceUtc = null)
    {
        var nowUtc = referenceUtc ?? snapshot.EndedAtUtc;
        var basic = FindParsed<BasicSystemSnapshotDto>(snapshot);
        var power = FindParsed<PowerAndBatterySnapshotDto>(snapshot);
        var storage = FindParsed<StorageSnapshotDto>(snapshot);
        var net = FindParsed<NetworkSnapshotDto>(snapshot);
        var gpu = FindParsed<GpuSnapshotDto>(snapshot);
        var sec = FindParsed<WindowsSecuritySnapshotDto>(snapshot);
        var drivers = FindParsed<DriverSnapshotDto>(snapshot);
        var winSys = FindParsed<WindowsSystemSnapshotDto>(snapshot);

        return new InspectionSnapshotSummary(
            BuildBatteryHealth(power),
            BuildFirmwareInventory(basic, storage, net, gpu, sec),
            BuildDriverAgeSummary(drivers, nowUtc),
            BuildUpdateAndReboot(winSys),
            InspectionFeasibilityNotes.SensorLimitationStatus,
            InspectionFeasibilityNotes.SensorLimitationNoteZh,
            InspectionFeasibilityNotes.SensorLimitationNoteEn,
            InspectionFeasibilityNotes.EmptyStoragePortNoteZh,
            InspectionFeasibilityNotes.EmptyStoragePortNoteEn);
    }

    public static ImmutableArray<BatteryHealthSummary> BuildBatteryHealth(PowerAndBatterySnapshotDto? power)
    {
        if (power is null || power.Batteries.IsDefaultOrEmpty)
            return ImmutableArray<BatteryHealthSummary>.Empty;

        var list = ImmutableArray.CreateBuilder<BatteryHealthSummary>();
        foreach (var b in power.Batteries)
        {
            double? pct = null;
            string note;
            if (b.DesignCapacityMwh is > 0 && b.FullChargedCapacityMwh is > 0)
            {
                pct = Math.Round(b.FullChargedCapacityMwh.Value * 100.0 / b.DesignCapacityMwh.Value, 1);
                note = pct >= 80 ? "Good" : (pct >= 60 ? "Degraded" : "HighWear");
            }
            else
            {
                note = "CapacityUnavailable";
            }

            list.Add(new BatteryHealthSummary(
                string.IsNullOrWhiteSpace(b.Name) ? "Battery" : b.Name.Trim(),
                b.DesignCapacityMwh,
                b.FullChargedCapacityMwh,
                pct,
                b.CycleCount,
                note));
        }

        return list.ToImmutable();
    }

    public static ImmutableArray<FirmwareInventoryItem> BuildFirmwareInventory(
        BasicSystemSnapshotDto? basic,
        StorageSnapshotDto? storage,
        NetworkSnapshotDto? net,
        GpuSnapshotDto? gpu,
        WindowsSecuritySnapshotDto? sec)
    {
        var items = ImmutableArray.CreateBuilder<FirmwareInventoryItem>();
        if (!string.IsNullOrWhiteSpace(basic?.BiosVersion))
        {
            items.Add(new FirmwareInventoryItem(
                "BIOS/UEFI",
                string.Join(" ", new[] { basic.BiosManufacturer, basic.BaseboardProduct }.Where(static s => !string.IsNullOrWhiteSpace(s))),
                basic.BiosVersion.Trim(),
                "Win32_BIOS"));
        }

        if (storage is not null && !storage.PhysicalDisks.IsDefaultOrEmpty)
        {
            foreach (var d in storage.PhysicalDisks)
            {
                if (string.IsNullOrWhiteSpace(d.FirmwareVersion)) continue;
                items.Add(new FirmwareInventoryItem(
                    "Disk",
                    d.Model ?? d.FriendlyName ?? $"Disk #{d.DiskNumber}",
                    d.FirmwareVersion.Trim(),
                    "MSFT_Disk"));
            }
        }

        if (net is not null && !net.Adapters.IsDefaultOrEmpty)
        {
            foreach (var a in net.Adapters)
            {
                if (a.IsFilterOrVirtualSubInterface || string.IsNullOrWhiteSpace(a.DriverVersion)) continue;
                items.Add(new FirmwareInventoryItem(
                    "NIC-Driver",
                    a.Description ?? a.Name ?? "NIC",
                    a.DriverVersion.Trim(),
                    "NetworkCollector"));
            }
        }

        if (gpu is not null && !gpu.Adapters.IsDefaultOrEmpty)
        {
            foreach (var g in gpu.Adapters)
            {
                if (g.IsVirtualAdapter || string.IsNullOrWhiteSpace(g.DriverVersion)) continue;
                items.Add(new FirmwareInventoryItem(
                    "GPU-Driver",
                    g.Name ?? "GPU",
                    g.DriverVersion.Trim(),
                    "GpuCollector"));
            }
        }

        if (!string.IsNullOrWhiteSpace(sec?.TpmSpecVersion))
        {
            items.Add(new FirmwareInventoryItem(
                "TPM",
                "Trusted Platform Module",
                sec.TpmSpecVersion.Trim(),
                "WindowsSecurity"));
        }

        return items.ToImmutable();
    }

    public static DriverAgeSummary BuildDriverAgeSummary(DriverSnapshotDto? drivers, DateTimeOffset referenceUtc)
    {
        if (drivers is null || drivers.Drivers.IsDefaultOrEmpty)
            return new DriverAgeSummary(0, 0, 0, 0, 0, ImmutableArray<DriverAgeEntry>.Empty);

        int lt1 = 0, y1to3 = 0, y3to5 = 0, gt5 = 0, unknown = 0;
        var parsed = new List<DriverAgeEntry>();

        foreach (var d in drivers.Drivers)
        {
            if (!TryParseDriverDateUtc(d.DriverDateRaw, out var dtUtc))
            {
                unknown++;
                continue;
            }

            double years = Math.Max(0.0, (referenceUtc - dtUtc).TotalDays / 365.25);
            if (years < 1.0) lt1++;
            else if (years < 3.0) y1to3++;
            else if (years < 5.0) y3to5++;
            else gt5++;

            parsed.Add(new DriverAgeEntry(
                d.DeviceName ?? "Unknown",
                d.DriverProvider ?? "-",
                d.DriverVersion ?? "-",
                dtUtc,
                Math.Round(years, 2)));
        }

        var oldest = parsed
            .OrderBy(static e => e.DriverDateUtc)
            .ThenBy(static e => e.DeviceName, StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToImmutableArray();

        return new DriverAgeSummary(lt1, y1to3, y3to5, gt5, unknown, oldest);
    }

    public static WindowsUpdateAndRebootSummary BuildUpdateAndReboot(WindowsSystemSnapshotDto? winSys)
    {
        if (winSys is null)
            return new WindowsUpdateAndRebootSummary(null, null, 0, ImmutableArray<string>.Empty, CollectionItemStatus.NotRun);

        string? lastUpdate = winSys.RecentUpdateTimeline.IsDefaultOrEmpty
            ? null
            : winSys.RecentUpdateTimeline
                .FirstOrDefault(static item => string.Equals(item.Source, "Registry:WindowsUpdate", StringComparison.OrdinalIgnoreCase))
                ?.DateText;

        var pr = winSys.PendingReboot;
        return new WindowsUpdateAndRebootSummary(
            lastUpdate,
            pr?.IsRebootPending,
            pr?.PendingFileRenameCount ?? 0,
            pr?.Signals ?? ImmutableArray<string>.Empty,
            pr?.Status ?? CollectionItemStatus.NotRun);
    }

    internal static bool TryParseDriverDateUtc(string? raw, out DateTimeOffset dtUtc)
    {
        dtUtc = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var s = raw.Trim();
        // DMTF format: yyyyMMddHHmmss...
        if (s.Length >= 8 && s[..8].All(char.IsAsciiDigit))
        {
            if (DateTime.TryParseExact(s[..8], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var d))
            {
                dtUtc = new DateTimeOffset(d, TimeSpan.Zero);
                return true;
            }
        }
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out dtUtc);
    }

    private static T? FindParsed<T>(DiagnosticScanSnapshot snapshot) where T : class
    {
        foreach (var m in snapshot.ModuleResults)
        {
            if (m.ParsedData is T typed) return typed;
        }
        return null;
    }
}
