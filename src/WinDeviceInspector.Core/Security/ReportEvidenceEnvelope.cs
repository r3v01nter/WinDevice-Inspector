using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using WinDeviceInspector.Core.Models;

namespace WinDeviceInspector.Core.Security;

public enum EnvelopeVerificationStatus
{
    NoEnvelope = 0,
    Intact = 1,
    Modified = 2
}

public sealed record EnvelopeVerificationResult(
    EnvelopeVerificationStatus Status,
    string? ExpectedBodySha256,
    string? ActualBodySha256,
    string? ExeSha256,
    string? SoftwareVersion,
    string? BuildCommit,
    string? MachineFingerprint,
    string? ClockCredibility,
    string? ClockNotes,
    bool ResealedFromModified = false,
    string? ExpectedEnvelopeSha256 = null,
    string? ActualEnvelopeSha256 = null);

public sealed record ReportEnvelopeMetadata(
    string ExeSha256,
    string SoftwareVersion,
    string BuildCommit,
    string MachineFingerprint,
    string ClockCredibility,
    string? ClockNotes,
    bool ResealedFromModified = false);

/// <summary>
/// T4 证据封套：同时覆盖正文 SHA-256 与全部封套元数据字段的完整性校验（EnvelopeIntegritySha256），
/// 防止正文未改但伪造 MachineFingerprint / ExeSha256 / ClockCredibility 仍报 Intact。
/// </summary>
public static class ReportEvidenceEnvelope
{
    public const string BeginMarker = "[EVIDENCE_ENVELOPE_v1]";
    public const string EndMarker = "[/EVIDENCE_ENVELOPE_v1]";
    private const string FingerprintDomainSalt = "WDI-FP-v1|";

    private static readonly Lazy<string> CachedExeSha256 = new(ComputeCurrentProcessExeSha256);
    private static readonly Lazy<string> CachedBuildCommit = new(ResolveBuildCommit);

    public static ReportEnvelopeMetadata BuildMetadata(DiagnosticScanSnapshot snapshot, string? exeSha256Override = null, string? buildCommitOverride = null)
    {
        var (cred, notes) = EvaluateClockCredibility(snapshot);
        return new ReportEnvelopeMetadata(
            ExeSha256: string.IsNullOrWhiteSpace(exeSha256Override) ? CachedExeSha256.Value : exeSha256Override.Trim().ToLowerInvariant(),
            SoftwareVersion: string.IsNullOrWhiteSpace(snapshot.SoftwareVersion) ? "Unknown" : snapshot.SoftwareVersion.Trim(),
            BuildCommit: string.IsNullOrWhiteSpace(buildCommitOverride) ? CachedBuildCommit.Value : buildCommitOverride.Trim(),
            MachineFingerprint: ComputeMachineFingerprint(snapshot),
            ClockCredibility: cred,
            ClockNotes: notes,
            ResealedFromModified: false);
    }

    public static string ComputeMachineFingerprint(DiagnosticScanSnapshot snapshot)
    {
        var basic = snapshot.ModuleResults.Select(static r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        var storage = snapshot.ModuleResults.Select(static r => r.ParsedData).OfType<StorageSnapshotDto>().FirstOrDefault();
        var net = snapshot.ModuleResults.Select(static r => r.ParsedData).OfType<NetworkSnapshotDto>().FirstOrDefault();

        var tokens = new List<string>();
        AddToken(tokens, "bb_sn", basic?.BaseboardSerialNumber);
        AddToken(tokens, "bios_sn", basic?.BiosSerialNumber);

        if (net is not null && !net.Adapters.IsDefaultOrEmpty)
        {
            foreach (var mac in net.Adapters
                .Where(static a => !a.IsFilterOrVirtualSubInterface && !string.IsNullOrWhiteSpace(a.MacAddress))
                .Select(static a => NormalizeToken(a.MacAddress!))
                .Where(static m => m.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static m => m, StringComparer.Ordinal))
            {
                tokens.Add($"mac:{mac}");
            }
        }

        if (storage is not null && !storage.PhysicalDisks.IsDefaultOrEmpty)
        {
            foreach (var sn in storage.PhysicalDisks
                .Where(static d => !string.IsNullOrWhiteSpace(d.SerialNumber))
                .Select(static d => NormalizeToken(d.SerialNumber!))
                .Where(static s => s.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(static s => s, StringComparer.Ordinal))
            {
                tokens.Add($"disk_sn:{sn}");
            }
        }

        if (tokens.Count == 0)
            return "Unavailable(NoStableHardwareIdentifiers)";

        var material = FingerprintDomainSalt + string.Join("|", tokens);
        return ComputeSha256Hex(Encoding.UTF8.GetBytes(material));
    }

    public static (string Credibility, string? Notes) EvaluateClockCredibility(DiagnosticScanSnapshot snapshot)
    {
        var anomalies = new List<string>();
        if (snapshot.StartedAtUtc.Year < 2020)
            anomalies.Add($"StartedAtUtcYear({snapshot.StartedAtUtc.Year}<2020)");
        if (snapshot.EndedAtUtc < snapshot.StartedAtUtc)
            anomalies.Add("EndedBeforeStarted");

        var basic = snapshot.ModuleResults.Select(static r => r.ParsedData).OfType<BasicSystemSnapshotDto>().FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(basic?.LastBootUpTimeRaw) &&
            TryParseDmtfUtc(basic.LastBootUpTimeRaw, out var bootUtc) &&
            snapshot.StartedAtUtc + TimeSpan.FromMinutes(5) < bootUtc)
        {
            anomalies.Add($"ScanStartedBeforeLastBoot(boot={bootUtc:O})");
        }

        var evts = snapshot.ModuleResults.Select(static r => r.ParsedData).OfType<TargetedEventsSnapshotDto>().FirstOrDefault();
        if (evts is not null && !evts.Topics.IsDefaultOrEmpty)
        {
            DateTimeOffset? newestEvt = evts.Topics
                .SelectMany(static t => t.Events)
                .Where(static e => e.TimeCreatedUtc.HasValue)
                .Select(static e => e.TimeCreatedUtc!.Value)
                .DefaultIfEmpty()
                .Max();
            if (newestEvt.HasValue && newestEvt.Value != default &&
                newestEvt.Value > snapshot.EndedAtUtc + TimeSpan.FromMinutes(5))
            {
                anomalies.Add($"EventTimestampInFuture({newestEvt.Value:O})");
            }
        }

        if (anomalies.Count > 0)
            return ($"CrossCheckAnomaly({anomalies.Count})", string.Join("; ", anomalies));

        return ("LocalSystemClock_Unverified", "No NTP/TPM attestation; cross-checked against boot/event timestamps with no skew >5m.");
    }

    private static string BuildCanonicalMetadataBlock(string bodySha, ReportEnvelopeMetadata meta)
    {
        var sb = new StringBuilder(384);
        sb.Append("BodySha256: ").Append(bodySha).Append("\r\n");
        sb.Append("ExeSha256: ").Append(SanitizeField(meta.ExeSha256)).Append("\r\n");
        sb.Append("SoftwareVersion: ").Append(SanitizeField(meta.SoftwareVersion)).Append("\r\n");
        sb.Append("BuildCommit: ").Append(SanitizeField(meta.BuildCommit)).Append("\r\n");
        sb.Append("MachineFingerprint: ").Append(SanitizeField(meta.MachineFingerprint)).Append("\r\n");
        sb.Append("ClockCredibility: ").Append(SanitizeField(meta.ClockCredibility)).Append("\r\n");
        if (!string.IsNullOrWhiteSpace(meta.ClockNotes))
            sb.Append("ClockNotes: ").Append(SanitizeField(meta.ClockNotes)).Append("\r\n");
        if (meta.ResealedFromModified)
            sb.Append("ResealedFromModified: true\r\n");
        return sb.ToString();
    }

    public static string AppendEnvelope(string bodyTextWithoutEnvelope, ReportEnvelopeMetadata meta)
    {
        ArgumentNullException.ThrowIfNull(bodyTextWithoutEnvelope);
        ArgumentNullException.ThrowIfNull(meta);

        // Normalize trailing CRLF BEFORE hashing so AppendEnvelope/VerifyEnvelope agree identically on exact body bytes.
        var normalizedBody = bodyTextWithoutEnvelope.EndsWith("\r\n", StringComparison.Ordinal)
            ? bodyTextWithoutEnvelope
            : (bodyTextWithoutEnvelope.EndsWith('\n')
                ? bodyTextWithoutEnvelope[..^1] + "\r\n"
                : bodyTextWithoutEnvelope + "\r\n");

        var bodySha = ComputeSha256Hex(Encoding.UTF8.GetBytes(normalizedBody));
        var metaBlock = BuildCanonicalMetadataBlock(bodySha, meta);
        var envIntegritySha = ComputeSha256Hex(Encoding.UTF8.GetBytes(metaBlock));

        var sb = new StringBuilder(normalizedBody.Length + metaBlock.Length + 160);
        sb.Append(normalizedBody);
        sb.Append(BeginMarker).Append("\r\n");
        sb.Append(metaBlock);
        sb.Append("EnvelopeIntegritySha256: ").Append(envIntegritySha).Append("\r\n");
        sb.Append(EndMarker).Append("\r\n");
        return sb.ToString();
    }

    public static EnvelopeVerificationResult VerifyEnvelope(string fullReportText)
    {
        if (string.IsNullOrEmpty(fullReportText))
            return new EnvelopeVerificationResult(EnvelopeVerificationStatus.NoEnvelope, null, null, null, null, null, null, null, null);

        var text = fullReportText.Length > 0 && fullReportText[0] == '\uFEFF'
            ? fullReportText[1..]
            : fullReportText;

        int beginIdx = text.LastIndexOf(BeginMarker, StringComparison.Ordinal);
        if (beginIdx < 0)
            return new EnvelopeVerificationResult(EnvelopeVerificationStatus.NoEnvelope, null, null, null, null, null, null, null, null);

        int endIdx = text.IndexOf(EndMarker, beginIdx + BeginMarker.Length, StringComparison.Ordinal);
        if (endIdx < 0)
            return new EnvelopeVerificationResult(EnvelopeVerificationStatus.Modified, null, null, null, null, null, null, null, "Truncated envelope missing end marker");

        var bodySlice = text[..beginIdx];
        var envelopeSlice = text[(beginIdx + BeginMarker.Length)..endIdx];
        var kv = ParseEnvelopeFields(envelopeSlice);

        var expectedBodySha = kv.GetValueOrDefault("BodySha256")?.Trim().ToLowerInvariant();
        var actualBodySha = ComputeSha256Hex(Encoding.UTF8.GetBytes(bodySlice));

        var exeSha = kv.GetValueOrDefault("ExeSha256");
        var swVer = kv.GetValueOrDefault("SoftwareVersion");
        var commit = kv.GetValueOrDefault("BuildCommit");
        var fp = kv.GetValueOrDefault("MachineFingerprint");
        var clockCred = kv.GetValueOrDefault("ClockCredibility");
        var clockNotes = kv.GetValueOrDefault("ClockNotes");
        bool resealedFromMod = string.Equals(kv.GetValueOrDefault("ResealedFromModified"), "true", StringComparison.OrdinalIgnoreCase);

        var expectedEnvSha = kv.GetValueOrDefault("EnvelopeIntegritySha256")?.Trim().ToLowerInvariant();
        var reconstructedMeta = new ReportEnvelopeMetadata(
            exeSha ?? string.Empty,
            swVer ?? string.Empty,
            commit ?? string.Empty,
            fp ?? string.Empty,
            clockCred ?? string.Empty,
            clockNotes,
            resealedFromMod);
        var actualEnvSha = ComputeSha256Hex(Encoding.UTF8.GetBytes(BuildCanonicalMetadataBlock(expectedBodySha ?? string.Empty, reconstructedMeta)));

        bool bodyMatch = !string.IsNullOrWhiteSpace(expectedBodySha) &&
                         expectedBodySha.Length == 64 &&
                         string.Equals(expectedBodySha, actualBodySha, StringComparison.Ordinal);
        bool metaMatch = !string.IsNullOrWhiteSpace(expectedEnvSha) &&
                         expectedEnvSha.Length == 64 &&
                         string.Equals(expectedEnvSha, actualEnvSha, StringComparison.Ordinal);
        bool trailingClean = string.IsNullOrWhiteSpace(text[(endIdx + EndMarker.Length)..]);

        var status = (bodyMatch && metaMatch && trailingClean)
            ? EnvelopeVerificationStatus.Intact
            : EnvelopeVerificationStatus.Modified;

        return new EnvelopeVerificationResult(
            status,
            expectedBodySha,
            actualBodySha,
            exeSha,
            swVer,
            commit,
            fp,
            clockCred,
            clockNotes,
            resealedFromMod,
            expectedEnvSha,
            actualEnvSha);
    }

    public static string StripEnvelope(string fullReportText, out EnvelopeVerificationResult existingEnvelope)
    {
        existingEnvelope = VerifyEnvelope(fullReportText);
        if (existingEnvelope.Status == EnvelopeVerificationStatus.NoEnvelope)
            return fullReportText;
        int beginIdx = fullReportText.LastIndexOf(BeginMarker, StringComparison.Ordinal);
        return beginIdx >= 0 ? fullReportText[..beginIdx] : fullReportText;
    }

    public static string ComputeSha256Hex(ReadOnlySpan<byte> bytes)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(bytes, hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static string SanitizeField(string? raw) =>
        string.IsNullOrEmpty(raw) ? string.Empty : raw.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');

    private static Dictionary<string, string> ParseEnvelopeFields(string slice)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in slice.Split(["\r\n", "\n", "\r"], StringSplitOptions.RemoveEmptyEntries))
        {
            int c = raw.IndexOf(':');
            if (c <= 0) continue;
            var k = raw[..c].Trim();
            var v = raw[(c + 1)..].Trim();
            map[k] = v;
        }
        return map;
    }

    private static void AddToken(List<string> tokens, string label, string? value)
    {
        var norm = NormalizeToken(value);
        if (norm.Length > 0)
            tokens.Add($"{label}:{norm}");
    }

    private static string NormalizeToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        var s = raw.Trim().ToLowerInvariant();
        if (s is "to be filled by o.e.m." or "default string" or "none" or "unknown" or "n/a" or "0" or "-")
            return string.Empty;
        return new string(s.Where(static c => !char.IsWhiteSpace(c) && c != ':' && c != '-').ToArray());
    }

    private static bool TryParseDmtfUtc(string raw, out DateTimeOffset utc)
    {
        utc = default;
        var s = raw.Trim();
        if (s.Length >= 14 && s[..14].All(char.IsAsciiDigit) &&
            DateTime.TryParseExact(s[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dt))
        {
            int tzIdx = s.IndexOfAny(['+', '-'], 14);
            if (tzIdx >= 0 && int.TryParse(s[(tzIdx + 1)..], out int offMin))
            {
                var offset = TimeSpan.FromMinutes(s[tzIdx] == '-' ? -offMin : offMin);
                utc = new DateTimeOffset(dt, offset).ToUniversalTime();
                return true;
            }
            utc = new DateTimeOffset(dt, TimeSpan.Zero);
            return true;
        }
        return false;
    }

    private static string ComputeCurrentProcessExeSha256()
    {
        try
        {
            var exePath = Environment.ProcessPath;
            if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
                return "Unavailable";
            using var fs = new FileStream(exePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            Span<byte> hash = stackalloc byte[32];
            SHA256.HashData(fs, hash);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }
        catch
        {
            return "Unavailable";
        }
    }

    private static string ResolveBuildCommit()
    {
        try
        {
            var info = (Assembly.GetEntryAssembly() ?? typeof(ReportEvidenceEnvelope).Assembly)
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (!string.IsNullOrWhiteSpace(info))
            {
                int plus = info.IndexOf('+');
                if (plus >= 0 && plus + 1 < info.Length)
                    return info[(plus + 1)..];
            }
        }
        catch { }
        return "Unknown";
    }
}
