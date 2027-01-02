using System.Collections.Immutable;
using System.Text;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Core.Models;

public enum UsbHotPlugStatus
{
    NotTested = 0,
    NotEnumerated = 1,
    Detected = 2
}

public sealed record UsbHotPlugResultItem(
    string PhysicalPortLabel,
    UsbHotPlugStatus Status,
    string? HubInstanceId,
    int? PortIndex,
    string? VendorId,
    string? ProductId,
    string? SerialNumber,
    string? NegotiatedSpeedTier,
    int? ProblemCode,
    DateTimeOffset RecordedAtUtc,
    string Note);

public sealed record UsbHotPlugTestSession(
    ImmutableArray<UsbHubPortInfo> BaselinePorts,
    ImmutableArray<UsbHotPlugResultItem> Results,
    DateTimeOffset StartedAtUtc);

/// <summary>
/// T2 USB 插拔测试差分引擎（纯会话内逻辑，绝不启动后台常驻监控）。
/// </summary>
public static class UsbHotPlugDiffEngine
{
    public static UsbHotPlugResultItem CompareAgainstBaseline(
        string physicalPortLabel,
        IReadOnlyList<UsbHubPortInfo> baselinePorts,
        IReadOnlyList<UsbHubPortInfo> currentPorts,
        DateTimeOffset? nowUtc = null)
    {
        var label = string.IsNullOrWhiteSpace(physicalPortLabel) ? "Unlabeled Port" : physicalPortLabel.Trim();
        var ts = nowUtc ?? DateTimeOffset.UtcNow;

        static string PortKey(UsbHubPortInfo p) => $"{p.HubInstanceId}|#{p.PortIndex}";
        var baseMap = baselinePorts.ToDictionary(PortKey, StringComparer.OrdinalIgnoreCase);

        // Detect newly occupied port or changed VID/PID/Serial on a port compared to baseline.
        foreach (var cur in currentPorts
            .OrderBy(static p => p.HubInstanceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static p => p.PortIndex))
        {
            if (!cur.IsOccupied) continue;
            bool isNew = !baseMap.TryGetValue(PortKey(cur), out var prev) ||
                         !prev.IsOccupied ||
                         !string.Equals(prev.VendorId, cur.VendorId, StringComparison.OrdinalIgnoreCase) ||
                         !string.Equals(prev.ProductId, cur.ProductId, StringComparison.OrdinalIgnoreCase) ||
                         !string.Equals(prev.SerialNumber, cur.SerialNumber, StringComparison.Ordinal);

            if (isNew)
            {
                return new UsbHotPlugResultItem(
                    PhysicalPortLabel: label,
                    Status: UsbHotPlugStatus.Detected,
                    HubInstanceId: cur.HubInstanceId,
                    PortIndex: cur.PortIndex,
                    VendorId: cur.VendorId,
                    ProductId: cur.ProductId,
                    SerialNumber: cur.SerialNumber,
                    NegotiatedSpeedTier: cur.NegotiatedSpeedTier,
                    ProblemCode: cur.ProblemCode,
                    RecordedAtUtc: ts,
                    Note: "Detected via session baseline diff (verify negotiated speed tier against cable/device capability).");
            }
        }

        return new UsbHotPlugResultItem(
            PhysicalPortLabel: label,
            Status: UsbHotPlugStatus.NotEnumerated,
            HubInstanceId: null,
            PortIndex: null,
            VendorId: null,
            ProductId: null,
            SerialNumber: null,
            NegotiatedSpeedTier: null,
            ProblemCode: null,
            RecordedAtUtc: ts,
            Note: "No new/changed USB device enumerated compared to baseline (does NOT conclude physical port damage).");
    }

    public static string ExportSessionReport(UsbHotPlugTestSession session, string softwareVersion)
    {
        var sb = new StringBuilder(1024);
        sb.Append("WinDevice-Inspector USB Hot-Plug Session Report\r\n");
        sb.Append($"SoftwareVersion: {softwareVersion}\r\n");
        sb.Append($"SessionStartedUtc: {session.StartedAtUtc:O}\r\n");
        sb.Append($"BaselinePortCount: {session.BaselinePorts.Length}\r\n");
        sb.Append("Note: Session-only polling (no background monitor). NotTested != Pass; NotEnumerated != HardwareFault.\r\n");
        sb.Append("--------------------------------------------------------------------------------\r\n");
        foreach (var r in session.Results)
        {
            sb.Append($"[HOTPLUG] Label={r.PhysicalPortLabel} | Status={r.Status} | Hub={r.HubInstanceId ?? "-"} Port={r.PortIndex?.ToString() ?? "-"} | VID={r.VendorId ?? "-"} PID={r.ProductId ?? "-"} | Serial={r.SerialNumber ?? "-"} | Speed={r.NegotiatedSpeedTier ?? "-"} | ProblemCode={r.ProblemCode?.ToString() ?? "None"} | {r.Note}\r\n");
        }
        var meta = new ReportEnvelopeMetadata(
            ExeSha256: "SeeMainReport",
            SoftwareVersion: softwareVersion,
            BuildCommit: "Unknown",
            MachineFingerprint: "HotPlugSessionOnly",
            ClockCredibility: "LocalSystemClock_Unverified",
            ClockNotes: null);
        return ReportEvidenceEnvelope.AppendEnvelope(sb.ToString(), meta);
    }
}
