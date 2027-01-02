using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using WinDeviceInspector.Core.Models;
using WinDeviceInspector.Core.Security;

namespace WinDeviceInspector.Core.Serialization;

/// <summary>
/// T8 机器可读 JSON 导出器（schemaVersion = wdi-json-v1，与 15 章同构并附可复算 payloadSha256 证据封套元数据）。
/// </summary>
public static class JsonReportExporter
{
    public const string SchemaVersion = "wdi-json-v1";
    public const string IntegrityNoteText = "Canonical SHA-256 of document with evidenceEnvelope.payloadSha256 & integrityNote removed (integrity check only, not external signature).";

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

    /// <summary>
    /// Clones a JsonNode tree with all JsonObject keys sorted Ordinal so canonical serialization is deterministic.
    /// </summary>
    private static JsonNode? CanonicalizeNode(JsonNode? node)
    {
        if (node is JsonObject obj)
        {
            var sorted = new JsonObject();
            foreach (var key in obj.Select(static kv => kv.Key).OrderBy(static k => k, StringComparer.Ordinal))
                sorted[key] = CanonicalizeNode(obj[key]);
            return sorted;
        }
        if (node is JsonArray arr)
        {
            var copy = new JsonArray();
            foreach (var item in arr)
                copy.Add(CanonicalizeNode(item));
            return copy;
        }
        return node?.DeepClone();
    }

    /// <summary>
    /// Computes the reproducible canonical SHA-256 after removing evidenceEnvelope.payloadSha256 and integrityNote.
    /// </summary>
    public static string ComputePayloadSha256(JsonObject rootDoc)
    {
        ArgumentNullException.ThrowIfNull(rootDoc);
        var clone = CanonicalizeNode(rootDoc)!.AsObject();
        if (clone["evidenceEnvelope"] is JsonObject envClone)
        {
            envClone.Remove("payloadSha256");
            envClone.Remove("integrityNote");
        }
        var canonicalJson = clone.ToJsonString(CompactJsonOpts);
        return ReportEvidenceEnvelope.ComputeSha256Hex(Encoding.UTF8.GetBytes(canonicalJson));
    }

    /// <summary>
    /// Stamps (or re-stamps after redaction) evidenceEnvelope.payloadSha256 deterministically.
    /// </summary>
    public static void StampPayloadSha256(JsonObject rootDoc)
    {
        ArgumentNullException.ThrowIfNull(rootDoc);
        if (rootDoc["evidenceEnvelope"] is not JsonObject envObj)
        {
            envObj = new JsonObject();
            rootDoc["evidenceEnvelope"] = envObj;
        }
        envObj.Remove("payloadSha256");
        envObj.Remove("integrityNote");
        var sha = ComputePayloadSha256(rootDoc);
        envObj["payloadSha256"] = sha;
        envObj["integrityNote"] = IntegrityNoteText;
    }

    /// <summary>
    /// Recomputes and verifies evidenceEnvelope.payloadSha256 on any raw or redacted wdi-json-v1 payload.
    /// </summary>
    public static bool VerifyPayloadSha256(byte[] utf8JsonBytes, out string? expectedSha, out string? actualSha)
    {
        expectedSha = null;
        actualSha = null;
        try
        {
            var node = JsonNode.Parse(utf8JsonBytes) as JsonObject;
            if (node is null || node["evidenceEnvelope"] is not JsonObject envObj)
                return false;
            expectedSha = envObj["payloadSha256"]?.GetValue<string>()?.Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(expectedSha) || expectedSha.Length != 64)
                return false;
            actualSha = ComputePayloadSha256(node);
            return string.Equals(expectedSha, actualSha, StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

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
                clockNotes = env.ClockNotes
            },
            statusCounts,
            inspectionSummary = inspection,
            chapters
        };

        var rootNode = JsonSerializer.SerializeToNode(doc, JsonOpts)!.AsObject();
        StampPayloadSha256(rootNode);
        return Encoding.UTF8.GetBytes(rootNode.ToJsonString(JsonOpts) + "\n");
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
