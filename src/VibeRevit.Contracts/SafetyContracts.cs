using System.Text.Json.Serialization;

namespace VibeRevit.Contracts;

/// <summary>
/// Session-wide access mode enforced independently in BOTH the MCP server and the Revit add-in.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AccessMode
{
    ReadOnly = 0,
    InfoWrite = 1,
    FullWrite = 2
}

/// <summary>
/// Operation classification determining which AccessMode and DocumentGuard rules apply.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WriteTier
{
    Read = 0,
    InfoWrite = 1,
    GeometryNew = 2,
    GeometryModify = 3,
    UnsafeScript = 4
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum DetailLevel
{
    Ids = 0,
    Summary = 1,
    Full = 2
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum LengthUnit
{
    Millimeters = 0,
    Centimeters = 1,
    Meters = 2,
    Feet = 3,
    Inches = 4
}

public sealed record StructuredError(
    string Code,
    string Message,
    string? Cause = null,
    string? Suggestion = null,
    IReadOnlyList<long>? ElementIds = null);

public sealed record PageInfo(
    int Returned,
    int Total,
    int Offset,
    int Limit,
    string? NextCursor = null);

public sealed record ToolEnvelope<T>(
    bool Ok,
    T? Data = default,
    StructuredError? Error = null,
    PageInfo? Page = null,
    IReadOnlyList<string>? Warnings = null,
    string? UndoGroup = null,
    string Units = "mm",
    long ElapsedMs = 0);

public sealed record DocumentGuardDecision(
    bool Allowed,
    bool IsProtectedDocument,
    string DocumentTitle,
    string? DocumentPath,
    WriteTier RequestedTier,
    string? ErrorCode = null,
    string? Reason = null,
    string? Suggestion = null);

public sealed record OperationLogEntry(
    DateTimeOffset TimestampUtc,
    string Source,
    string ToolOrMethod,
    WriteTier Tier,
    bool DryRun,
    string? DocumentTitle,
    string? UndoGroup,
    bool Ok,
    string? ErrorCode,
    string? ErrorMessage,
    string ArgsHash,
    long ElapsedMs);
