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

    [McpServerTool(Name = "check_warnings", Title = "Check Revit Warnings", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Inspect and group all Revit document warnings by description with occurrence counts, failing 64-bit ElementIds, severity, and suggested fixes.")]
    public Task<string> CheckWarningsAsync(
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckWarnings, new CheckWarningsRequest(offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_rooms", Title = "Check Rooms (Enclosure, Redundant, Area)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit rooms for unplaced rooms, unenclosed rooms, redundant duplicate rooms, tiny rooms, and net area variance against VH_TargetArea.")]
    public Task<string> CheckRoomsAsync(
        [Description("Max allowed percentage variance from VH_TargetArea (default 15%).")] double areaTolerancePercent = 15.0,
        [Description("Minimum valid room area in m2 (default 1.5 m2).")] double minRoomAreaM2 = 1.5,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckRooms, new CheckRoomsRequest(areaTolerancePercent, minRoomAreaM2, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_duplicates", Title = "Check Duplicate / Overlapping Elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Detect duplicate or identically overlapping elements of the same category and type within a coordinate tolerance (default 5 mm).")]
    public Task<string> CheckDuplicatesAsync(
        [Description("Optional category list (defaults to Walls, Doors, Windows, Floors, Ceilings, StructuralColumns, StructuralFraming, StructuralFoundation, Furniture, PlumbingFixtures, LightingFixtures).")] string[]? categories = null,
        [Description("Spatial match tolerance in mm (default 5 mm).")] double toleranceMm = 5.0,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckDuplicates, new CheckDuplicatesRequest(categories, toleranceMm, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_clashes", Title = "Check Cross-Discipline Clashes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Run 3D clash detection between two category sets (supports loaded Revit links with link transforms) using bounding-box pre-filter and optional exact Solid boolean intersection.")]
    public Task<string> CheckClashesAsync(
        [Description("First set of categories (e.g., ['Walls', 'Doors', 'Pipes']).")] string[] categoriesA,
        [Description("Second set of categories (e.g., ['StructuralColumns', 'StructuralFraming']).")] string[] categoriesB,
        [Description("Include elements from loaded RevitLinkInstance models (default true).")] bool includeLinked = true,
        [Description("Minimum 3D bounding-box overlap tolerance in mm (default 5 mm).")] double toleranceMm = 5.0,
        [Description("If true, confirms bbox overlaps via Solid boolean intersection and reports overlap volume in cm3 (default true).")] bool useSolidIntersection = true,
        [Description("Maximum clash pairs to collect before stopping (default 500, max 2000).")] int maxPairs = 500,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CheckClashesRequest(
            categoriesA ?? [], categoriesB ?? [], includeLinked, toleranceMm, useSolidIntersection,
            maxPairs, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.CheckClashes, req, unitSystem, timeoutMs: 180_000, ct: ct);
    }

    [McpServerTool(Name = "check_unjoined", Title = "Check Unjoined Walls & Floors", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Find overlapping Wall-Floor and Wall-Wall pairs that are not joined in Revit (JoinGeometryUtils.AreElementsJoined == false).")]
    public Task<string> CheckUnjoinedAsync(
        [Description("Minimum overlap tolerance in mm (default 10 mm).")] double toleranceMm = 10.0,
        [Description("Check overlapping Wall-Wall pairs (default true).")] bool checkWallWall = true,
        [Description("Check overlapping Wall-Floor pairs (default true).")] bool checkWallFloor = true,
        [Description("Max unjoined pairs to return (default 300).")] int maxPairs = 300,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckUnjoined, new CheckUnjoinedRequest(toleranceMm, checkWallWall, checkWallFloor, maxPairs, offset, limit, targetDocument), timeoutMs: 120_000, ct: ct);

    [McpServerTool(Name = "check_naming", Title = "Check Family & Type Naming Conventions", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Validate family and type names against the House Plan 5 HNP_<ABBR>_<Name> naming standard (or a custom regex).")]
    public Task<string> CheckNamingAsync(
        [Description("Optional categories to check (defaults to all model categories).")] string[]? categories = null,
        [Description("Optional custom regex override (defaults to project profile HNP_<ABBR>_<Name> pattern).")] string? customRegex = null,
        [Description("Include unused loaded types in addition to placed types (default false).")] bool includeUnusedTypes = false,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckNaming, new CheckNamingRequest(categories, customRegex, includeUnusedTypes, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_required_params", Title = "Check Missing Required Parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Scan model elements by category for empty or missing required parameters (defaults to VH_Key and Mark).")]
    public Task<string> CheckRequiredParamsAsync(
        [Description("Optional categories to scan (defaults to Walls, Floors, Ceilings, Doors, Windows, Rooms, StructuralColumns, StructuralFraming).")] string[]? categories = null,
        [Description("Required parameter names (defaults to ['VH_Key', 'Mark']).")] string[]? requiredParameters = null,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckRequiredParams, new CheckRequiredParamsRequest(categories, requiredParameters, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_unused_types", Title = "Check Unused Families & Types", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List loaded model family types with 0 placed instances, distinguishing loadable FamilySymbols (auto-purgeable) from system types.")]
    public Task<string> CheckUnusedTypesAsync(
        [Description("Optional categories to scan (defaults to all model categories).")] string[]? categories = null,
        [Description("If true, reports only loadable FamilySymbols (default false).")] bool loadableFamiliesOnly = false,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckUnusedTypes, new CheckUnusedTypesRequest(categories, loadableFamiliesOnly, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_door_window_schedule", Title = "Check Door & Window Schedule Consistency", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit doors and windows for missing/duplicate Marks, Mark vs VH_Tag mismatch, type-name vs actual dimension mismatch, and optional BOQ expected marks.")]
    public Task<string> CheckDoorWindowScheduleAsync(
        [Description("Optional list of expected BOQ marks (e.g., ['D1','D2','W1','W2']) to check presence.")] string[]? expectedMarks = null,
        [Description("Tolerance in mm when comparing type-name WxH against actual parameters (default 20 mm).")] double dimensionToleranceMm = 20.0,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckDoorWindowSchedule, new CheckDoorWindowScheduleRequest(expectedMarks, dimensionToleranceMm, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_ceiling_heights", Title = "Check Ceiling Clear Heights", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit ceiling heights converted from SSL datum to FFL clear height (H_clear = SSL_height - h_fin) against minimum and ceiling-fan clearance thresholds.")]
    public Task<string> CheckCeilingHeightsAsync(
        [Description("Minimum clear height in wet/utility spaces in mm (default 2400 mm).")] double minClearHeightMm = 2400.0,
        [Description("Minimum clear height in habitable/ceiling-fan rooms in mm (default 2550 mm, House Plan 5 R2).")] double fanRoomMinClearHeightMm = 2550.0,
        [Description("Subtract House Plan 5 SSL->FFL finish thickness h_fin per level (default true).")] bool subtractProfileFinish = true,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckCeilingHeights, new CheckCeilingHeightsRequest(minClearHeightMm, fanRoomMinClearHeightMm, subtractProfileFinish, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "check_mep_connectors", Title = "Check Unconnected MEP Connectors", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Scan pipes, ducts, conduits, fittings, fixtures, and MEP equipment for open/unconnected physical connectors.")]
    public Task<string> CheckMepConnectorsAsync(
        [Description("Optional domain filter (e.g., ['Piping', 'Hvac', 'Electrical']).")] string[]? domains = null,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit for connector coordinates: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckMepConnectors, new CheckMepConnectorsRequest(domains, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, ct: ct);

    [McpServerTool(Name = "check_pipe_slope", Title = "Check Drainage Pipe Slopes", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Audit non-vertical pipes (RBS_PIPE_SLOPE) against minimum and maximum slope percentage thresholds (default 1.0%–5.0% per TCVN 4474).")]
    public Task<string> CheckPipeSlopeAsync(
        [Description("Minimum allowed slope in percent (default 1.0%).")] double minSlopePercent = 1.0,
        [Description("Maximum allowed slope in percent (default 5.0%; pass 0 to disable upper bound).")] double maxSlopePercent = 5.0,
        [Description("Optional pipe system name substring filter (e.g., 'Sanitary', 'Storm').")] string? systemNameContains = null,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CheckPipeSlope, new CheckPipeSlopeRequest(minSlopePercent, maxSlopePercent, systemNameContains, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "run_rule_pack", Title = "Run Configurable QA Rule Pack (R0–R10)", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Execute the full House Plan 5 & architectural QA rule pack (R0_warnings, R1_stacking, R2_fan_clearance, R3_head_vs_beam, R4_room_area, R5_column_schedule, R6_levels, R7_tag_coverage, R8_south_operation, R9_unkeyed, R10_egress_distance) with customizable thresholds, producing one prioritized report (.md + .json).")]
    public Task<string> RunRulePackAsync(
        [Description("Optional subset of rule IDs (omit to run all R0..R10 rules).")] string[]? rules = null,
        [Description("Optional custom threshold overrides (minRoomAreaM2, minCeilingClearMm, fanRoomMinClearMm, roomAreaTolerancePercent, maxEgressDistanceMm, southFacadeYMm, requireZeroWarnings).")] CustomQaThresholds? thresholds = null,
        [Description("Include loaded Revit links for structural checks (default true).")] bool includeLinked = true,
        [Description("Write prioritized .md and .json report files to reports/ (default true).")] bool writeReport = true,
        [Description("Optional custom report directory.")] string? reportDirectory = null,
        [Description("Optional custom report base filename (without extension).")] string? reportBaseName = null,
        [Description("Pagination offset for prioritized issues (default 0).")] int offset = 0,
        [Description("Pagination limit for prioritized issues (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new RunRulePackRequest(rules, thresholds, includeLinked, writeReport, reportDirectory, reportBaseName, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.RunRulePack, req, timeoutMs: 120_000, ct: ct);
    }

    [McpServerTool(Name = "auto_fix", Title = "Safe QA Auto-Fix (Dry-Run First)", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Run a narrowly-scoped safe QA auto-fix ('delete_unplaced_rooms', 'purge_unused_loadable_types', 'populate_missing_vh_keys' [InfoWrite], or 'join_unjoined_walls_floors' [GeometryModify — blocked on protected models]). Defaults to dryRun=true; committing bulk actions requires confirmToken from dryRun=true.")]
    public Task<string> AutoFixAsync(
        [Description("Safe action: 'delete_unplaced_rooms', 'purge_unused_loadable_types', 'populate_missing_vh_keys', or 'join_unjoined_walls_floors'.")] string action,
        [Description("Optional specific 64-bit ElementIds to restrict the fix to.")] long[]? elementIds = null,
        [Description("Optional categories (for 'populate_missing_vh_keys').")] string[]? categories = null,
        [Description("Optional name substring filter (for 'purge_unused_loadable_types').")] string? nameFilter = null,
        [Description("Defaults to TRUE for safety: previews exact changes inside Revit, rolls back, and issues a confirmToken.")] bool dryRun = true,
        [Description("Confirmation token from dryRun=true required when committing bulk/unfiltered auto-fix operations.")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var normalized = (action ?? "").Trim().ToLowerInvariant();
        var tier = normalized == "join_unjoined_walls_floors"
            ? WriteTier.GeometryModify
            : WriteTier.InfoWrite;

        // If elementIds are omitted, treat as potentially bulk (> threshold) so dryRun -> confirmToken is enforced!
        var estimatedCount = elementIds is { Length: > 0 } ? elementIds.Length : (_exec.Safety.Config.DestructiveElementThreshold + 1);
        var req = new AutoFixRequest(normalized, elementIds, categories, nameFilter, dryRun, confirmToken, targetDocument);

        return _exec.ExecuteWriteAsync(
            "auto_fix", CommandNames.AutoFix, tier, req,
            targetDocument, dryRun, affectedCount: estimatedCount, confirmToken: confirmToken, timeoutMs: 120_000, ct: ct);
    }
}
