using System.Text.Json.Serialization;

namespace VibeRevit.Contracts;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum IssueSeverity
{
    Critical = 0,
    Major = 1,
    Minor = 2,
    Info = 3
}

public sealed record QaIssue(
    string RuleId,
    IssueSeverity Severity,
    string Category,
    string Message,
    IReadOnlyList<long> ElementIds,
    string? SuggestedFix = null,
    bool AutoFixable = false,
    string? AutoFixAction = null,
    string? LinkName = null);

public sealed record QaCheckSummary(
    string DocumentTitle,
    string CheckName,
    string Status, // "PASS" | "WARN" | "FAIL"
    int CriticalCount,
    int MajorCount,
    int MinorCount,
    int InfoCount,
    int TotalIssues,
    IReadOnlyList<QaIssue> Issues,
    PageInfo Page,
    object? Metrics = null);

// --- Individual Check Requests ---

public sealed record CheckWarningsRequest(
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckRoomsRequest(
    double AreaTolerancePercent = 15.0,
    double MinRoomAreaM2 = 1.5,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckDuplicatesRequest(
    IReadOnlyList<string>? Categories = null,
    double ToleranceMm = 5.0,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckClashesRequest(
    IReadOnlyList<string> CategoriesA,
    IReadOnlyList<string> CategoriesB,
    bool IncludeLinked = true,
    double ToleranceMm = 5.0,
    bool UseSolidIntersection = true,
    int MaxPairs = 500,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CheckUnjoinedRequest(
    double ToleranceMm = 10.0,
    bool CheckWallWall = true,
    bool CheckWallFloor = true,
    int MaxPairs = 300,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckNamingRequest(
    IReadOnlyList<string>? Categories = null,
    string? CustomRegex = null,
    bool IncludeUnusedTypes = false,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckRequiredParamsRequest(
    IReadOnlyList<string>? Categories = null,
    IReadOnlyList<string>? RequiredParameters = null,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckUnusedTypesRequest(
    IReadOnlyList<string>? Categories = null,
    bool LoadableFamiliesOnly = false,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckDoorWindowScheduleRequest(
    IReadOnlyList<string>? ExpectedMarks = null,
    double DimensionToleranceMm = 20.0,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckCeilingHeightsRequest(
    double MinClearHeightMm = 2400.0,
    double FanRoomMinClearHeightMm = 2550.0,
    bool SubtractProfileFinish = true,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record CheckMepConnectorsRequest(
    IReadOnlyList<string>? Domains = null, // "Piping", "Hvac", "Electrical"
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CheckPipeSlopeRequest(
    double MinSlopePercent = 1.0,
    double MaxSlopePercent = 5.0,
    string? SystemNameContains = null,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

// --- Configurable Rule Pack (R1..R9 + Custom) ---

public sealed record CustomQaThresholds(
    double MinRoomAreaM2 = 1.5,
    double MinCeilingClearMm = 2400.0,
    double FanRoomMinClearMm = 2550.0,
    double RoomAreaTolerancePercent = 15.0,
    double MaxEgressDistanceMm = 25000.0,
    double SouthFacadeYMm = -8000.0,
    double SouthFacadeToleranceMm = 400.0,
    bool RequireZeroWarnings = true);

public sealed record RunRulePackRequest(
    IReadOnlyList<string>? Rules = null,
    CustomQaThresholds? Thresholds = null,
    bool IncludeLinked = true,
    bool WriteReport = true,
    string? ReportDirectory = null,
    string? ReportBaseName = null,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record RuleOutcomeRow(
    string RuleId,
    string Status, // "PASS" | "WARN" | "FAIL" | "SKIPPED"
    string Scope,
    int IssueCount,
    string Summary);

public sealed record RulePackReportResult(
    string DocumentTitle,
    string OverallStatus,
    int CriticalCount,
    int MajorCount,
    int MinorCount,
    int InfoCount,
    int TotalIssues,
    IReadOnlyList<RuleOutcomeRow> Rules,
    IReadOnlyList<QaIssue> PrioritizedIssues,
    PageInfo Page,
    string? ReportMarkdownPath = null,
    string? ReportJsonPath = null);

// --- Auto-Fix ---

public sealed record AutoFixRequest(
    string Action, // "delete_unplaced_rooms" | "purge_unused_loadable_types" | "populate_missing_vh_keys" | "join_unjoined_walls_floors"
    IReadOnlyList<long>? ElementIds = null,
    IReadOnlyList<string>? Categories = null,
    string? NameFilter = null,
    bool DryRun = true,
    string? ConfirmToken = null,
    string? TargetDocument = null);

public sealed record AutoFixItemOutcome(
    long ElementId,
    string Label,
    string ActionTaken,
    bool Succeeded,
    string? Error = null);

public sealed record AutoFixResult(
    string DocumentTitle,
    string Action,
    bool DryRun,
    bool Committed,
    int AffectedCount,
    int SucceededCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<AutoFixItemOutcome> Outcomes);
