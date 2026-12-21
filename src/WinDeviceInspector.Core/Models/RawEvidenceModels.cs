using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace WinDeviceInspector.Core.Models;

public enum RawFieldAvailability
{
    Present = 0,
    ExplicitNull = 1,
    Unavailable = 2,
    ParseFailed = 3
}

public enum RawFieldUnavailabilityReason
{
    None = 0,
    AccessDenied = 1,
    Unsupported = 2,
    NotFound = 3,
    NotExecuted = 4,
    CollectionFailed = 5,
    Unknown = 6
}

public enum RawValueKind
{
    None = 0,
    String = 1,
    Int64 = 2,
    UInt64 = 3,
    Double = 4,
    Boolean = 5,
    DateTimeOffset = 6,
    ImmutableBytes = 7,
    Xml = 8,
    StringArray = 9,
    OpaqueStructBytes = 10,
    ComplexObjectJson = 11
}

public sealed record RawApiReturnInfo
{
    public required string ApiName { get; init; }
    public string? ReturnCodeSymbol { get; init; }
    public long? RawReturnCode { get; init; }
    public int? Win32LastError { get; init; }
    public int? HResult { get; init; }
}

public sealed record RawEvidenceField
{
    public required string FieldName { get; init; }
    public required string OriginalTypeName { get; init; }
    public required RawFieldAvailability Availability { get; init; }
    public RawFieldUnavailabilityReason UnavailabilityReason { get; init; } = RawFieldUnavailabilityReason.None;
    public required RawValueKind Kind { get; init; }

    public string? RawString { get; init; }
    public long? RawInt64 { get; init; }
    public ulong? RawUInt64 { get; init; }
    public double? RawDouble { get; init; }
    public bool? RawBoolean { get; init; }
    public DateTimeOffset? RawDateTimeOffset { get; init; }
    public ImmutableArray<byte> RawBytes { get; init; } = ImmutableArray<byte>.Empty;
    public ImmutableArray<string> RawStringArray { get; init; } = ImmutableArray<string>.Empty;
    public string? RawXml { get; init; }
    public JsonElement? RawComplexJson { get; init; }

    public string? Unit { get; init; }
    public string? EncodingName { get; init; }
    public string? SourcePath { get; init; }
    public string? DetailNote { get; init; }

    public static RawEvidenceField FromString(string name, string originalType, string value, string? encoding = "UTF-8", string? source = null) => new()
    {
        FieldName = name, OriginalTypeName = originalType,
        Availability = RawFieldAvailability.Present, Kind = RawValueKind.String,
        RawString = value, EncodingName = encoding, SourcePath = source
    };

    public static RawEvidenceField FromUInt64(string name, string originalType, ulong value, string? unit = null, string? source = null) => new()
    {
        FieldName = name, OriginalTypeName = originalType,
        Availability = RawFieldAvailability.Present, Kind = RawValueKind.UInt64,
        RawUInt64 = value, Unit = unit, SourcePath = source
    };

    public static RawEvidenceField FromInt64(string name, string originalType, long value, string? unit = null, string? source = null) => new()
    {
        FieldName = name, OriginalTypeName = originalType,
        Availability = RawFieldAvailability.Present, Kind = RawValueKind.Int64,
        RawInt64 = value, Unit = unit, SourcePath = source
    };

    public static RawEvidenceField FromBytes(string name, string originalType, ReadOnlySpan<byte> bytes, bool isOpaqueStruct = false, string? unit = null, string? source = null) => new()
    {
        FieldName = name, OriginalTypeName = originalType,
        Availability = RawFieldAvailability.Present,
        Kind = isOpaqueStruct ? RawValueKind.OpaqueStructBytes : RawValueKind.ImmutableBytes,
        RawBytes = bytes.Length == 0 ? ImmutableArray<byte>.Empty : ImmutableArray.Create(bytes),
        Unit = unit, EncodingName = "binary", SourcePath = source
    };

    public static RawEvidenceField ExplicitNull(string name, string originalType, string? source = null) => new()
    {
        FieldName = name, OriginalTypeName = originalType,
        Availability = RawFieldAvailability.ExplicitNull, Kind = RawValueKind.None, SourcePath = source
    };

    public static RawEvidenceField Unavailable(string name, string originalType, RawFieldUnavailabilityReason reason, string? detail = null, string? source = null)
    {
        if (reason == RawFieldUnavailabilityReason.None)
            throw new ArgumentException("Unavailable field requires a non-None machine-readable reason.", nameof(reason));
        return new()
        {
            FieldName = name, OriginalTypeName = originalType,
            Availability = RawFieldAvailability.Unavailable,
            UnavailabilityReason = reason,
            Kind = RawValueKind.None, DetailNote = detail, SourcePath = source
        };
    }
}

public sealed record RawEvidencePayload
{
    public ImmutableArray<RawEvidenceField> Fields { get; init; } = ImmutableArray<RawEvidenceField>.Empty;
    public ImmutableArray<byte> RawBinaryBlob { get; init; } = ImmutableArray<byte>.Empty;
    public string? RawBinaryBlobSha256 => RawBinaryBlob.IsDefaultOrEmpty
        ? null
        : Convert.ToHexString(SHA256.HashData(RawBinaryBlob.AsSpan())).ToLowerInvariant();
    public string? RawXmlDocument { get; init; }
    public string? RawTextOutput { get; init; }
    public ImmutableArray<RawApiReturnInfo> ApiReturns { get; init; } = ImmutableArray<RawApiReturnInfo>.Empty;
}
