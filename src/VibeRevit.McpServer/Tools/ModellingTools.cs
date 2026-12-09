using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class ModellingTools
{
    private readonly ToolExecutor _exec;

    public ModellingTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "mod_create_levels", Title = "Create Levels", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Create/update Levels at SSL elevations (+ optional floor plans). Scratch models only.")]
    public Task<string> CreateLevelsAsync(
        LevelCreateSpec[] levels,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_levels", CommandNames.CreateLevels, WriteTier.GeometryNew, new CreateLevelsRequest(levels ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (levels ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_grids", Title = "Create Grids", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create straight or curved grid lines. Scratch models only.")]
    public Task<string> CreateGridsAsync(
        GridCreateSpec[] grids,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_grids", CommandNames.CreateGrids, WriteTier.GeometryNew, new CreateGridsRequest(grids ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (grids ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_walls", Title = "Create Walls", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create walls from segments[] or polyline[] (open/closed) with optional FFL base. Scratch models only.")]
    public Task<string> CreateWallsAsync(
        string level,
        WallSegmentSpec[]? segments = null,
        Point2D[]? polyline = null,
        bool closedPolyline = false,
        string? wallType = null,
        string? topLevel = null,
        double height = 3000.0,
        double baseOffset = 0.0,
        [Description("Add SSL->FFL h_fin.")] bool useFflBase = false,
        string? locationLine = null,
        bool structural = false,
        string? vhKeyPrefix = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateWallsRequest(level, segments, polyline, closedPolyline, wallType, topLevel, height, baseOffset, useFflBase, locationLine, structural, vhKeyPrefix, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        var count = segments?.Length ?? Math.Max(1, (polyline?.Length ?? 1) - 1);
        return _exec.ExecuteWriteAsync("mod_create_walls", CommandNames.CreateWalls, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: count, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_create_floors", Title = "Create Floor / Slab", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create floor or structural slab from polygon + openings + optional slope. Scratch models only.")]
    public Task<string> CreateFloorsAsync(
        string level,
        Point2D[] boundary,
        Point2D[][]? openings = null,
        string? floorType = null,
        double heightOffset = 0.0,
        [Description("Add SSL->FFL h_fin.")] bool useFflBase = false,
        bool structural = false,
        Point2D? slopeStart = null,
        Point2D? slopeEnd = null,
        double? slopeAngleDeg = null,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_floors", CommandNames.CreateFloors, WriteTier.GeometryNew, new CreateFloorsRequest(level, boundary ?? [], openings, floorType, heightOffset, useFflBase, structural, slopeStart, slopeEnd, slopeAngleDeg, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_ceilings", Title = "Create Ceiling", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create ceiling from polygon + openings at FFL/SSL clear height. Scratch models only.")]
    public Task<string> CreateCeilingsAsync(
        string level,
        Point2D[] boundary,
        Point2D[][]? openings = null,
        string? ceilingType = null,
        double heightAboveLevel = 2800.0,
        [Description("Add SSL->FFL h_fin (default true).")] bool useFflBase = true,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_ceilings", CommandNames.CreateCeilings, WriteTier.GeometryNew, new CreateCeilingsRequest(level, boundary ?? [], openings, ceilingType, heightAboveLevel, useFflBase, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_roof", Title = "Create Roof", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create flat or sloped footprint roof from closed polygon. Scratch models only.")]
    public Task<string> CreateRoofAsync(
        string level,
        Point2D[] footprint,
        string? roofType = null,
        double baseOffset = 0.0,
        double? uniformSlopeDeg = null,
        double?[]? edgeSlopesDeg = null,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_roof", CommandNames.CreateRoof, WriteTier.GeometryNew, new CreateRoofRequest(level, footprint ?? [], roofType, baseOffset, uniformSlopeDeg, edgeSlopesDeg, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_stair", Title = "Create Stair", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create straight or multi-run stair with auto landings and FFL offsets. Scratch models only.")]
    public Task<string> CreateStairAsync(
        string baseLevel,
        string topLevel,
        StairRunSpec[] runs,
        double baseOffset = 0.0,
        double topOffset = 0.0,
        bool useFflOffsets = false,
        double width = 1000.0,
        int? desiredRisers = null,
        bool autoLandingBetweenRuns = true,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_stair", CommandNames.CreateStair, WriteTier.GeometryNew, new CreateStairRequest(baseLevel, topLevel, runs ?? [], baseOffset, topOffset, useFflOffsets, width, desiredRisers, autoLandingBetweenRuns, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_railing", Title = "Create Railing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create polyline railing on a level or auto-hosted on a stair. Scratch models only.")]
    public Task<string> CreateRailingAsync(
        string? level = null,
        Point2D[]? path = null,
        long? hostStairsId = null,
        [Description("Treads|Stringer.")] string placementPosition = "Treads",
        string? railingType = null,
        double baseOffset = 0.0,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_railing", CommandNames.CreateRailing, WriteTier.GeometryNew, new CreateRailingRequest(level, path, hostStairsId, placementPosition, railingType, baseOffset, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_opening", Title = "Create Opening", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create shaft, floor/roof/ceiling, or rectangular wall opening. Scratch models only.")]
    public Task<string> CreateOpeningAsync(
        [Description("shaft|floor|wall.")] string kind,
        Point2D[]? boundary = null,
        string? baseLevel = null,
        string? topLevel = null,
        double baseOffset = 0.0,
        double topOffset = 0.0,
        long? hostElementId = null,
        Point3D? wallCorner1 = null,
        Point3D? wallCorner2 = null,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_opening", CommandNames.CreateOpening, WriteTier.GeometryNew, new CreateOpeningRequest(kind, boundary, baseLevel, topLevel, baseOffset, topOffset, hostElementId, wallCorner1, wallCorner2, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_columns", Title = "Create Columns", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place structural/architectural columns between levels. Scratch models only.")]
    public Task<string> CreateColumnsAsync(
        ColumnCreateSpec[] columns,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_columns", CommandNames.CreateColumns, WriteTier.GeometryNew, new CreateColumnsRequest(columns ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (columns ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_beams", Title = "Create Beams", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place structural framing beams along start->end lines. Scratch models only.")]
    public Task<string> CreateBeamsAsync(
        BeamCreateSpec[] beams,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_beams", CommandNames.CreateBeams, WriteTier.GeometryNew, new CreateBeamsRequest(beams ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (beams ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_foundations", Title = "Create Foundations", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place isolated structural footings at XY points. Scratch models only.")]
    public Task<string> CreateFoundationsAsync(
        FoundationCreateSpec[] foundations,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_foundations", CommandNames.CreateFoundations, WriteTier.GeometryNew, new CreateFoundationsRequest(foundations ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (foundations ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_toposolid", Title = "Create Toposolid", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create Revit 2024+ Toposolid from boundary + optional 3D points. Scratch models only.")]
    public Task<string> CreateToposolidAsync(
        string level,
        Point2D[] boundary,
        Point3D[]? elevationPoints = null,
        string? toposolidType = null,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_toposolid", CommandNames.CreateToposolid, WriteTier.GeometryNew, new CreateToposolidRequest(level, boundary ?? [], elevationPoints, toposolidType, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_property_line", Title = "Create Property Line", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create PropertyLine (2027+) or Model Lines boundary fallback (2025/2026). Scratch models only.")]
    public Task<string> CreatePropertyLineAsync(
        Point2D[] boundary,
        string? level = null,
        bool fallbackToModelLinesOnPre2027 = true,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_property_line", CommandNames.CreatePropertyLine, WriteTier.GeometryNew, new CreatePropertyLineRequest(boundary ?? [], level, fallbackToModelLinesOnPre2027, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_create_rooms", Title = "Place Rooms", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place Rooms at XY points with Number, Name, VH_RoomId, VH_TargetArea. Scratch models only.")]
    public Task<string> CreateRoomsAsync(
        RoomCreateSpec[] rooms,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_create_rooms", CommandNames.CreateRooms, WriteTier.GeometryNew, new CreateRoomsRequest(rooms ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: (rooms ?? []).Length, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "mod_place_family_instance", Title = "Place Family Instance", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Place wall-hosted (door/window) or level-hosted family instance with FFL offset & rotation. Scratch models only.")]
    public Task<string> PlaceFamilyInstanceAsync(
        Point2D point,
        string level,
        string? category = null,
        string? familyName = null,
        string? typeName = null,
        long? hostElementId = null,
        double elevationOffset = 0.0,
        [Description("Add SSL->FFL h_fin.")] bool useFflBase = false,
        double rotationDeg = 0.0,
        string? mark = null,
        string? vhKey = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("mod_place_family_instance", CommandNames.PlaceFamilyInstance, WriteTier.GeometryNew, new PlaceFamilyInstanceRequest(point, level, category, familyName, typeName, hostElementId, elevationOffset, useFflBase, rotationDeg, mark, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
}
