using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Core.Serialization;

/// <summary>
/// T8 机器可读 JSON 导出器（schemaVersion = wdi-json-v1，与 15 章同构并附证据封套元数据）。
/// </summary>
public static class JsonReportExporter
{
    public const string SchemaVersion = "wdi-json-v1";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    private static readonly JsonSerializerOptions CompactJsonOpts = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    public static byte[] ExportUtf8Bytes(DiagnosticScanSnapshot snapshot, bool redactedMarkerOnly = false)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var env = ReportEvidenceEnvelope.BuildMetadata(snapshot);
        var inspection = InspectionSummaryBuilder.Build(snapshot);

        var chapters = snapshot.ModuleResults
            .OrderBy(static m => m.ChapterNumber)
            .ThenBy(static m => m.ModuleId, StringComparer.Ordinal)
            .Select(m => new
            {
                chapterNumber = m.ChapterNumber,
                moduleId = m.ModuleId,
                displayNameZh = m.DisplayNameZh,
                displayNameEn = m.DisplayNameEn,
                status = m.Status,
                notRunReason = m.NotRunReason,
                executionState = m.ExecutionState,
                dataSource = m.DataSource,
                durationMs = m.DurationMs,
                errors = m.Errors,
                notes = m.Notes,
                parsedData = m.ParsedData
            })
            .ToArray();

        var statusCounts = ComputeStatusCounts(snapshot);
        var corePayload = new
        {
            schemaVersion = SchemaVersion,
            scanId = snapshot.ScanId,
            scanMode = snapshot.ScanMode,
            tierName = snapshot.TierName ?? snapshot.ScanMode.ToString(),
            computerName = redactedMarkerOnly ? "<REDACTED_HOST>" : snapshot.ComputerName,
            softwareVersion = snapshot.SoftwareVersion,
            startedAtLocal = snapshot.StartedAtLocal,
            endedAtLocal = snapshot.EndedAtLocal,
            durationMs = snapshot.DurationMs,
            stageTimings = snapshot.StageTimings,
            criticalPathModuleId = snapshot.CriticalPathModuleId,
            criticalPathDurationMs = snapshot.CriticalPathDurationMs,
            privilege = snapshot.Privilege,
            isRedactedHeader = redactedMarkerOnly,
            statusCounts,
            inspectionSummary = inspection,
            chapters
        };
        var payloadSha256 = ReportEvidenceEnvelope.ComputeSha256Hex(
            Encoding.UTF8.GetBytes(JsonSerializer.Serialize(corePayload, CompactJsonOpts)));

        var doc = new
        {
            schemaVersion = SchemaVersion,
            scanId = snapshot.ScanId,
            scanMode = snapshot.ScanMode,
            tierName = snapshot.TierName ?? snapshot.ScanMode.ToString(),
            computerName = redactedMarkerOnly ? "<REDACTED_HOST>" : snapshot.ComputerName,
            softwareVersion = snapshot.SoftwareVersion,
            startedAtLocal = snapshot.StartedAtLocal,
            endedAtLocal = snapshot.EndedAtLocal,
            durationMs = snapshot.DurationMs,
            stageTimings = snapshot.StageTimings,
            criticalPathModuleId = snapshot.CriticalPathModuleId,
            criticalPathDurationMs = snapshot.CriticalPathDurationMs,
            privilege = snapshot.Privilege,
            isRedactedHeader = redactedMarkerOnly,
            evidenceEnvelope = new
            {
                exeSha256 = env.ExeSha256,
                softwareVersion = env.SoftwareVersion,
                buildCommit = env.BuildCommit,
                machineFingerprint = env.MachineFingerprint,
                clockCredibility = env.ClockCredibility,
                clockNotes = env.ClockNotes,
                payloadSha256,
                integrityNote = "SHA-256 of core JSON payload (integrity check only, not external signature)."
            },
            statusCounts,
            inspectionSummary = inspection,
            chapters
        };

        var json = JsonSerializer.Serialize(doc, JsonOpts);
        return Encoding.UTF8.GetBytes(json + "\n");
    }

    public static Dictionary<string, int> ComputeStatusCounts(DiagnosticScanSnapshot snapshot)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var m in snapshot.ModuleResults)
        {
            var key = m.Status.ToString();
            counts[key] = counts.GetValueOrDefault(key) + 1;
        }
        return counts;
    }

    public static string BuildQuietSummaryLine(
        int exitCode,
        IReadOnlyList<string> savedPaths,
        IReadOnlyDictionary<string, string> sha256ByPath,
        DiagnosticScanSnapshot snapshot)
    {
        var payload = new
        {
            schemaVersion = SchemaVersion,
            exitCode,
            scanId = snapshot.ScanId,
            softwareVersion = snapshot.SoftwareVersion,
            durationMs = snapshot.DurationMs,
            paths = savedPaths,
            sha256 = sha256ByPath,
            statusCounts = ComputeStatusCounts(snapshot)
        };
        return JsonSerializer.Serialize(payload, CompactJsonOpts);
    }
}
