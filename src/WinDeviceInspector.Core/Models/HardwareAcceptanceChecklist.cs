using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Core.Models;

public enum AcceptanceVerdict
{
    NotTested = 0,
    Pass = 1,
    Fail = 2,
    NotApplicable = 3
}

public sealed record AcceptanceCheckItem(
    string ItemKey,
    string LabelZh,
    string LabelEn,
    bool IsManualInspection,
    AcceptanceVerdict Verdict,
    string EvidenceSummary);

public sealed record HardwareAcceptanceSheet(
    string SoftwareVersion,
    string MachineFingerprint,
    DateTimeOffset GeneratedAtUtc,
    ImmutableArray<AcceptanceCheckItem> Items,
    int PassedCount,
    int FailedCount,
    int NotTestedCount,
    int NotApplicableCount);

/// <summary>
/// T9 二手机/换板验收清单评估与一页纸导出（未测项绝不冒充通过）。
/// </summary>
public static class HardwareAcceptanceChecklist
{
    public static HardwareAcceptanceSheet Evaluate(
        DiagnosticScanSnapshot snapshot,
        UsbHotPlugTestSession? hotPlugSession = null,
        IReadOnlyDictionary<string, AcceptanceVerdict>? manualOverrides = null)
    {
        var items = new List<AcceptanceCheckItem>();
        var basic = Find<BasicSystemSnapshotDto>(snapshot);
        var gpu = Find<GpuSnapshotDto>(snapshot);
        var storage = Find<StorageSnapshotDto>(snapshot);
        var net = Find<NetworkSnapshotDto>(snapshot);
        var aud = Find<AudioSnapshotDto>(snapshot);
        var disp = Find<DisplaySnapshotDto>(snapshot);
        var pwr = Find<PowerAndBatterySnapshotDto>(snapshot);

        // 1. Motherboard identity (enumeration only)
        bool hasMb = basic is not null && (!string.IsNullOrWhiteSpace(basic.BaseboardProduct) || !string.IsNullOrWhiteSpace(basic.BaseboardSerialNumber));
        items.Add(new("MotherboardIdentity", "主板标识", "Motherboard Identity", false,
            hasMb ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested,
            hasMb ? $"{basic!.BaseboardManufacturer} {basic.BaseboardProduct} (SN={(string.IsNullOrWhiteSpace(basic.BaseboardSerialNumber) ? "N/A" : "Present")}; enumeration only)" : "Missing Ch04 baseboard data"));

        // 2. Memory slots (enumeration only)
        bool hasRam = basic is not null && !basic.MemoryModules.IsDefaultOrEmpty;
        items.Add(new("MemorySlots", "内存槽位", "Memory Slots", false,
            hasRam ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested,
            hasRam ? $"Populated={basic!.MemoryModules.Length}, Empty={basic.EmptyMemorySlots.Length} (enumeration only)" : "No DIMM records"));

        // 3. PCIe link (PermissionDenied/QueryFailed/Type9-only/missing '?' current Gen or width MUST NOT Pass; [Downgraded] -> Fail)
        bool hasPcieDowngrade = gpu is not null && gpu.Adapters.Any(static a =>
            !string.IsNullOrWhiteSpace(a.PcieLinkSummary) && a.PcieLinkSummary.Contains("[Downgraded]", StringComparison.OrdinalIgnoreCase));
        static bool IsValidConcretePcieLink(string? summary)
        {
            if (string.IsNullOrWhiteSpace(summary)) return false;
            if (summary.Contains("PermissionDenied", StringComparison.OrdinalIgnoreCase) ||
                summary.Contains("QueryFailed", StringComparison.OrdinalIgnoreCase))
                return false;
            var m = System.Text.RegularExpressions.Regex.Match(summary, @"PCIe\s+Gen(\d+)\s+x(\d+)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            return m.Success;
        }
        int validGpuLinks = gpu?.Adapters.Count(static a => IsValidConcretePcieLink(a.PcieLinkSummary)) ?? 0;
        int failedOrIncompleteGpuLinks = gpu?.Adapters.Count(static a =>
            !string.IsNullOrWhiteSpace(a.PcieLinkSummary) && !IsValidConcretePcieLink(a.PcieLinkSummary)) ?? 0;
        int type9Count = basic is not null && !basic.ExpansionSlots.IsDefaultOrEmpty ? basic.ExpansionSlots.Length : 0;
        var pcieVerdict = hasPcieDowngrade
            ? AcceptanceVerdict.Fail
            : (validGpuLinks > 0 ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested);
        items.Add(new("PcieLinks", "PCIe 链路与插槽", "PCIe Links & Slots", false, pcieVerdict,
            (validGpuLinks > 0 || failedOrIncompleteGpuLinks > 0 || type9Count > 0)
                ? $"ValidGpuLinks={validGpuLinks}, FailedOrIncomplete={failedOrIncompleteGpuLinks}, Downgraded={hasPcieDowngrade}, Type9Slots={type9Count}{(validGpuLinks == 0 ? " (static slot table, denied query, or '?' link cannot prove link health)" : string.Empty)}"
                : "No PCIe link or Type 9 slot info"));

        // 4. Storage SMART (ALL enumerated disks must have readable SMART for Pass; partial readability -> NotTested)
        if (storage is null || storage.PhysicalDisks.IsDefaultOrEmpty)
        {
            items.Add(new("StorageSmart", "存储 SMART 健康", "Storage SMART Health", false, AcceptanceVerdict.NotTested, "No disks enumerated"));
        }
        else
        {
            int diskCount = storage.PhysicalDisks.Length;
            int smartRead = storage.PhysicalDisks.Count(static d => d.Smart.CollectionStatus is CollectionItemStatus.Success or CollectionItemStatus.Partial);
            bool anyCrit = storage.PhysicalDisks.Any(static d => d.Smart.HealthPercent is < 50 || d.Smart.TemperatureCelsiusDeviceReported is >= 70);
            var verdict = anyCrit
                ? AcceptanceVerdict.Fail
                : (smartRead == diskCount ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested);
            items.Add(new("StorageSmart", "存储 SMART 健康", "Storage SMART Health", false, verdict,
                $"Disks={diskCount}, SmartRead={smartRead}/{diskCount}"));
        }

        // 5. USB hot-plug verification (empty baseline -> NotTested; intersect OrdinalIgnoreCase with baseline; unidentified Detected ignored!)
        if (hotPlugSession is null || hotPlugSession.Results.IsDefaultOrEmpty)
        {
            items.Add(new("UsbHotPlug", "USB 逐口插拔", "USB Hot-Plug", false, AcceptanceVerdict.NotTested, "Run USB hot-plug session first"));
        }
        else if (hotPlugSession.BaselinePorts.IsDefaultOrEmpty)
        {
            items.Add(new("UsbHotPlug", "USB 逐口插拔", "USB Hot-Plug", false, AcceptanceVerdict.NotTested, "Baseline port list is empty; cannot verify coverage"));
        }
        else
        {
            var baselineSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var bp in hotPlugSession.BaselinePorts)
            {
                if (!string.IsNullOrWhiteSpace(bp.HubInstanceId) && bp.PortIndex > 0)
                    baselineSet.Add($"{bp.HubInstanceId.Trim()}#{bp.PortIndex}");
            }

            if (baselineSet.Count == 0)
            {
                items.Add(new("UsbHotPlug", "USB 逐口插拔", "USB Hot-Plug", false, AcceptanceVerdict.NotTested, "Baseline contains no valid (HubInstanceId, PortIndex) entries"));
            }
            else
            {
                int notEnum = hotPlugSession.Results.Count(static r => r.Status == UsbHotPlugStatus.NotEnumerated);
                var coveredBaseline = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                int ignoredCount = 0;
                foreach (var r in hotPlugSession.Results)
                {
                    if (r.Status != UsbHotPlugStatus.Detected) continue;
                    if (string.IsNullOrWhiteSpace(r.HubInstanceId) || !r.PortIndex.HasValue || r.PortIndex.Value <= 0)
                    {
                        ignoredCount++;
                        continue;
                    }
                    var key = $"{r.HubInstanceId.Trim()}#{r.PortIndex.Value}";
                    if (baselineSet.Contains(key))
                        coveredBaseline.Add(key);
                    else
                        ignoredCount++;
                }

                bool allBaselineCovered = coveredBaseline.Count == baselineSet.Count;
                var uv = notEnum > 0
                    ? AcceptanceVerdict.Fail
                    : (allBaselineCovered ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested);
                var usbEvidence = $"CoveredBaselinePorts={coveredBaseline.Count}/{baselineSet.Count}, IgnoredNonBaselineOrUnidentified={ignoredCount}, NotEnumerated={notEnum}{(allBaselineCovered ? string.Empty : " (incomplete coverage)")}";
                items.Add(new("UsbHotPlug", "USB 逐口插拔", "USB Hot-Plug", false, uv, usbEvidence));
            }
        }

        // 6. Network adapter (enumeration only)
        bool hasNic = net is not null && net.Adapters.Any(static a => !a.IsFilterOrVirtualSubInterface);
        items.Add(new("NetworkAdapter", "物理网卡", "Physical Network Adapter", false,
            hasNic ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested,
            hasNic ? $"PhysicalNICs={net!.Adapters.Count(static a => !a.IsFilterOrVirtualSubInterface)} (enumeration only; link/throughput not stress-tested)" : "No physical NIC collected"));

        // 7. Audio endpoints (enumeration only)
        bool hasAud = aud is not null && !aud.Endpoints.IsDefaultOrEmpty;
        items.Add(new("AudioEndpoints", "音频端点", "Audio Endpoints", false,
            hasAud ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested,
            hasAud ? $"Endpoints={aud!.Endpoints.Length} (enumeration only; acoustic playback/mic not tested)" : "No audio endpoints collected"));

        // 8. Displays (enumeration only)
        bool hasDisp = disp is not null && disp.ConnectedCount > 0;
        items.Add(new("DisplayEdid", "显示器连接", "Display Connection", false,
            hasDisp ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested,
            hasDisp ? $"Connected={disp!.ConnectedCount} (enumeration only; panel pixels/backlight not tested)" : "No connected monitor reported"));

        // 9. Battery health (ONLY explicit NotPresent is NotApplicable; Unknown stays NotTested!)
        if (pwr is null)
            items.Add(new("BatteryHealth", "电池健康", "Battery Health", false, AcceptanceVerdict.NotTested, "Power module not run"));
        else if (string.Equals(pwr.BatteryPresence, "NotPresent", StringComparison.OrdinalIgnoreCase))
            items.Add(new("BatteryHealth", "电池健康", "Battery Health", false, AcceptanceVerdict.NotApplicable, "No battery present (desktop/AC-only)"));
        else if (pwr.Batteries.IsDefaultOrEmpty)
            items.Add(new("BatteryHealth", "电池健康", "Battery Health", false, AcceptanceVerdict.NotTested, $"BatteryPresence={pwr.BatteryPresence} (no readable battery records)"));
        else
        {
            var bh = InspectionSummaryBuilder.BuildBatteryHealth(pwr);
            bool anyLow = bh.Any(static b => b.HealthPercent is < 60);
            bool allKnown = bh.All(static b => b.HealthPercent.HasValue);
            var bv = anyLow ? AcceptanceVerdict.Fail : (allKnown ? AcceptanceVerdict.Pass : AcceptanceVerdict.NotTested);
            items.Add(new("BatteryHealth", "电池健康", "Battery Health", false, bv, $"Batteries={bh.Length}, KnownHealth={bh.Count(static b => b.HealthPercent.HasValue)}/{bh.Length}"));
        }

        // Manual visual inspection items (strictly default to NotTested)
        AddManual(items, manualOverrides, "CpuSocketPins", "CPU 针脚/触点目检", "CPU Socket Pins Visual Check");
        AddManual(items, manualOverrides, "PcbBurnOrCorrosion", "PCB 烧灼/进水/掉件目检", "PCB Burn/Corrosion/Missing Parts");
        AddManual(items, manualOverrides, "PhysicalPortWobble", "物理接口松动/异响检查", "Physical Port Wobble/Noise");

        var fp = ReportEvidenceEnvelope.ComputeMachineFingerprint(snapshot);
        return new HardwareAcceptanceSheet(
            snapshot.SoftwareVersion,
            fp,
            DateTimeOffset.UtcNow,
            items.ToImmutableArray(),
            items.Count(static i => i.Verdict == AcceptanceVerdict.Pass),
            items.Count(static i => i.Verdict == AcceptanceVerdict.Fail),
            items.Count(static i => i.Verdict == AcceptanceVerdict.NotTested),
            items.Count(static i => i.Verdict == AcceptanceVerdict.NotApplicable));
    }

    public static string ExportOnePageChecklist(HardwareAcceptanceSheet sheet, string? exeSha256 = null)
    {
        var sb = new StringBuilder(2048);
        sb.Append("WinDevice-Inspector One-Page Hardware Acceptance Sheet (T9)\r\n");
        sb.Append($"SoftwareVersion: {sheet.SoftwareVersion}\r\n");
        sb.Append($"MachineFingerprint: {sheet.MachineFingerprint}\r\n");
        sb.Append($"Summary: Pass={sheet.PassedCount} | Fail={sheet.FailedCount} | NotTested={sheet.NotTestedCount} | N/A={sheet.NotApplicableCount}\r\n");
        sb.Append("Rule: NotTested items are NEVER treated as Pass.\r\n");
        sb.Append("--------------------------------------------------------------------------------\r\n");
        foreach (var item in sheet.Items)
        {
            var kind = item.IsManualInspection ? "MANUAL" : "AUTO";
            sb.Append($"[{item.Verdict,-13}] [{kind,-6}] {item.LabelZh} / {item.LabelEn} | {item.EvidenceSummary}\r\n");
        }
        var meta = new ReportEnvelopeMetadata(
            ExeSha256: string.IsNullOrWhiteSpace(exeSha256) ? "Unavailable" : exeSha256,
            SoftwareVersion: sheet.SoftwareVersion,
            BuildCommit: "Unknown",
            MachineFingerprint: sheet.MachineFingerprint,
            ClockCredibility: "LocalSystemClock_Unverified",
            ClockNotes: null);
        return ReportEvidenceEnvelope.AppendEnvelope(sb.ToString(), meta);
    }

    private static void AddManual(List<AcceptanceCheckItem> list, IReadOnlyDictionary<string, AcceptanceVerdict>? overrides, string key, string zh, string en)
    {
        var v = overrides is not null && overrides.TryGetValue(key, out var ov) ? ov : AcceptanceVerdict.NotTested;
        list.Add(new(key, zh, en, true, v, v == AcceptanceVerdict.NotTested ? "Pending human inspection" : $"Confirmed by inspector: {v}"));
    }

    private static T? Find<T>(DiagnosticScanSnapshot snap) where T : class
    {
        foreach (var m in snap.ModuleResults)
            if (m.ParsedData is T t) return t;
        return null;
    }
}
