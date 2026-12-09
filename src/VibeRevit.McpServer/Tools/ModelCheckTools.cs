using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class ModelCheckTools
{
    private readonly ToolExecutor _exec;

    public ModelCheckTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "qa_warnings", Title = "Check Warnings", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Group Revit warnings with counts, severity, failing ElementIds, and fixes.")]
    public Task<string> CheckWarningsAsync(int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckWarnings, new CheckWarningsRequest(offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_rooms", Title = "Check Rooms", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Check unplaced, unenclosed, redundant, tiny rooms, and VH_TargetArea variance.")]
    public Task<string> CheckRoomsAsync(double areaTolerancePercent = 15.0, double minRoomAreaM2 = 1.5, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckRooms, new CheckRoomsRequest(areaTolerancePercent, minRoomAreaM2, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_duplicates", Title = "Check Duplicates", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Find same-type overlapping duplicate elements within toleranceMm.")]
    public Task<string> CheckDuplicatesAsync(string[]? categories = null, double toleranceMm = 5.0, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckDuplicates, new CheckDuplicatesRequest(categories, toleranceMm, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_clashes", Title = "Check 3D Clashes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Two-stage AABB + Solid boolean clash detection across two category sets (+ links).")]
    public Task<string> CheckClashesAsync(
        string[] categoriesA,
        string[] categoriesB,
        bool includeLinked = true,
        double toleranceMm = 5.0,
        bool useSolidIntersection = true,
        int maxPairs = 500,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckClashes, new CheckClashesRequest(categoriesA ?? [], categoriesB ?? [], includeLinked, toleranceMm, useSolidIntersection, maxPairs, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, timeoutMs: 180_000, ct: ct);

    [McpServerTool(Name = "qa_unjoined", Title = "Check Unjoined Geometry", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Find overlapping Wall-Wall and Wall-Floor pairs missing geometry joins.")]
    public Task<string> CheckUnjoinedAsync(double toleranceMm = 10.0, bool checkWallWall = true, bool checkWallFloor = true, int maxPairs = 300, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckUnjoined, new CheckUnjoinedRequest(toleranceMm, checkWallWall, checkWallFloor, maxPairs, offset, limit, targetDocument), timeoutMs: 120_000, ct: ct);

    [McpServerTool(Name = "qa_naming", Title = "Check Naming", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Validate family/type names against HNP_<ABBR>_<Name> or custom regex.")]
    public Task<string> CheckNamingAsync(string[]? categories = null, string? customRegex = null, bool includeUnusedTypes = false, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckNaming, new CheckNamingRequest(categories, customRegex, includeUnusedTypes, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_required_params", Title = "Check Required Params", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Scan categories for missing/empty required parameters (default VH_Key, Mark).")]
    public Task<string> CheckRequiredParamsAsync(string[]? categories = null, string[]? requiredParameters = null, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckRequiredParams, new CheckRequiredParamsRequest(categories, requiredParameters, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_unused_types", Title = "Check Unused Types", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List zero-instance types, flagging safely purgeable loadable FamilySymbols.")]
    public Task<string> CheckUnusedTypesAsync(string[]? categories = null, bool loadableFamiliesOnly = false, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckUnusedTypes, new CheckUnusedTypesRequest(categories, loadableFamiliesOnly, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_door_window_schedule", Title = "Check Doors & Windows", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit door/window Marks, VH_Tag parity, type WxH vs actual size, and expected BOQ marks.")]
    public Task<string> CheckDoorWindowScheduleAsync(string[]? expectedMarks = null, double dimensionToleranceMm = 20.0, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckDoorWindowSchedule, new CheckDoorWindowScheduleRequest(expectedMarks, dimensionToleranceMm, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_ceiling_heights", Title = "Check Ceiling Heights", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit FFL clear heights (SSL - h_fin) against wet (2400) and ceiling-fan (2550) minimums.")]
    public Task<string> CheckCeilingHeightsAsync(double minClearHeightMm = 2400.0, double fanRoomMinClearHeightMm = 2550.0, bool subtractProfileFinish = true, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckCeilingHeights, new CheckCeilingHeightsRequest(minClearHeightMm, fanRoomMinClearHeightMm, subtractProfileFinish, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_mep_connectors", Title = "Check Open MEP Connectors", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Find unconnected physical Piping/HVAC/Electrical connectors with 3D coordinates.")]
    public Task<string> CheckMepConnectorsAsync(string[]? domains = null, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckMepConnectors, new CheckMepConnectorsRequest(domains, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, ct: ct);

    [McpServerTool(Name = "qa_pipe_slope", Title = "Check Pipe Slopes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit non-vertical pipe slopes against min/max % (default 1-5%, TCVN 4474).")]
    public Task<string> CheckPipeSlopeAsync(double minSlopePercent = 1.0, double maxSlopePercent = 5.0, string? systemNameContains = null, int offset = 0, int limit = 100, [Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckPipeSlope, new CheckPipeSlopeRequest(minSlopePercent, maxSlopePercent, systemNameContains, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "qa_rule_pack", Title = "Run QA Rule Pack (R0-R10)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Run House Plan 5 R0..R10 rules with optional threshold overrides and save .md/.json reports.")]
    public Task<string> RunRulePackAsync(
        string[]? rules = null,
        CustomQaThresholds? thresholds = null,
        bool includeLinked = true,
        bool writeReport = true,
        string? reportDirectory = null,
        string? reportBaseName = null,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.RunRulePack, new RunRulePackRequest(rules, thresholds, includeLinked, writeReport, reportDirectory, reportBaseName, offset, limit, targetDocument), timeoutMs: 120_000, ct: ct);

    [McpServerTool(Name = "qa_auto_fix", Title = "Safe QA Auto-Fix", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Dry-run-first fix: delete_unplaced_rooms|purge_unused_loadable_types|populate_missing_vh_keys (InfoWrite) or join_unjoined_walls_floors (GeometryModify).")]
    public Task<string> AutoFixAsync(
        [Description("delete_unplaced_rooms|purge_unused_loadable_types|populate_missing_vh_keys|join_unjoined_walls_floors.")] string action,
        long[]? elementIds = null,
        string[]? categories = null,
        string? nameFilter = null,
        [Description("Dry-run preview (default true).")] bool dryRun = true,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var normalized = (action ?? "").Trim().ToLowerInvariant();
        var tier = normalized == "join_unjoined_walls_floors" ? WriteTier.GeometryModify : WriteTier.InfoWrite;
        var estimatedCount = elementIds is { Length: > 0 } ? elementIds.Length : (_exec.Safety.Config.DestructiveElementThreshold + 1);
        var req = new AutoFixRequest(normalized, elementIds, categories, nameFilter, dryRun, confirmToken, targetDocument);
        return _exec.ExecuteWriteAsync("qa_auto_fix", CommandNames.AutoFix, tier, req, targetDocument, dryRun, affectedCount: estimatedCount, confirmToken: confirmToken, timeoutMs: 120_000, ct: ct);
    }
}
