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

    [McpServerTool(Name = "create_levels", Title = "Create or Update Levels", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Create or update Revit Levels at specified elevations (e.g., Vietnamese SSL datums) with optional floor plan creation. Hard-blocked on protected production models.")]
    public Task<string> CreateLevelsAsync(
        [Description("List of level specs (name, elevation, optional createPlanView, vhKey).")] LevelCreateSpec[] levels,
        [Description("Preview inside Revit and roll back without modifying the model.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateLevelsRequest(levels ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_levels", CommandNames.CreateLevels, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (levels ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_grids", Title = "Create Grids", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create straight or curved structural/architectural grid lines. Hard-blocked on protected production models.")]
    public Task<string> CreateGridsAsync(
        [Description("List of grid specs (name, start, end, optional arcMidPoint).")] GridCreateSpec[] grids,
        [Description("Preview and roll back without modifying the model.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateGridsRequest(grids ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_grids", CommandNames.CreateGrids, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (grids ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_walls", Title = "Create Walls (Batch / Polyline)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create multiple walls from explicit segments[] or a continuous polyline[] (optional closed loop) on a level with optional topLevel, useFflBase SSL->FFL offset, locationLine, and VH_Key tagging. Hard-blocked on protected production models.")]
    public Task<string> CreateWallsAsync(
        [Description("Host level name (e.g., '1F', '2F').")] string level,
        [Description("Explicit wall segments (alternative to polyline).")] WallSegmentSpec[]? segments = null,
        [Description("Continuous polyline points (alternative to segments).")] Point2D[]? polyline = null,
        [Description("Close the polyline loop back to the first point (default false).")] bool closedPolyline = false,
        [Description("Default Basic WallType name (omit for document default).")] string? wallType = null,
        [Description("Optional top constraint level name.")] string? topLevel = null,
        [Description("Default unconnected wall height in unitSystem (default 3000 mm).")] double height = 3000.0,
        [Description("Default base offset in unitSystem (default 0).")] double baseOffset = 0.0,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin to baseOffset.")] bool useFflBase = false,
        [Description("Location line: WallCenterline, CoreCenterline, FinishFaceExterior, FinishFaceInterior, CoreExterior, CoreInterior.")] string? locationLine = null,
        [Description("Structural wall flag (default false).")] bool structural = false,
        [Description("Optional VH_Key prefix for polyline walls (e.g., 'WALL-1F-EXT').")] string? vhKeyPrefix = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateWallsRequest(level, segments, polyline, closedPolyline, wallType, topLevel, height, baseOffset, useFflBase, locationLine, structural, vhKeyPrefix, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        var count = segments?.Length ?? Math.Max(1, (polyline?.Length ?? 1) - 1);
        return _exec.ExecuteWriteAsync("create_walls", CommandNames.CreateWalls, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: count, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_floors", Title = "Create Floor / Slab", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a floor or structural slab from an outer boundary polygon plus optional interior opening polygons, FFL offset, and optional slope arrow. Hard-blocked on protected models.")]
    public Task<string> CreateFloorsAsync(
        [Description("Host level name.")] string level,
        [Description("Closed outer polygon vertices in unitSystem (at least 3 points).")] Point2D[] boundary,
        [Description("Optional list of closed opening polygons inside the floor.")] Point2D[][]? openings = null,
        [Description("Optional FloorType name.")] string? floorType = null,
        [Description("Height offset from level in unitSystem (default 0).")] double heightOffset = 0.0,
        [Description("Add House Plan 5 SSL->FFL finish allowance h_fin onto heightOffset.")] bool useFflBase = false,
        [Description("Structural slab flag (default false).")] bool structural = false,
        [Description("Optional slope arrow start point.")] Point2D? slopeStart = null,
        [Description("Optional slope arrow end point.")] Point2D? slopeEnd = null,
        [Description("Optional slope angle in degrees.")] double? slopeAngleDeg = null,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateFloorsRequest(level, boundary ?? [], openings, floorType, heightOffset, useFflBase, structural, slopeStart, slopeEnd, slopeAngleDeg, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_floors", CommandNames.CreateFloors, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_ceilings", Title = "Create Ceiling", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a ceiling from a boundary polygon + optional openings at a height above level (useFflBase=true adds House Plan 5 h_fin so heightAboveLevel is FFL clear height). Hard-blocked on protected models.")]
    public Task<string> CreateCeilingsAsync(
        [Description("Host level name.")] string level,
        [Description("Closed outer polygon vertices (at least 3 points).")] Point2D[] boundary,
        [Description("Optional interior cutout loops.")] Point2D[][]? openings = null,
        [Description("Optional CeilingType name.")] string? ceilingType = null,
        [Description("Height above FFL (when useFflBase=true) or SSL in unitSystem (default 2800 mm).")] double heightAboveLevel = 2800.0,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin (default true).")] bool useFflBase = true,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateCeilingsRequest(level, boundary ?? [], openings, ceilingType, heightAboveLevel, useFflBase, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_ceilings", CommandNames.CreateCeilings, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_roof", Title = "Create Footprint Roof", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a Footprint Roof from a closed polygon with optional uniform or per-edge slope angles in degrees. Hard-blocked on protected models.")]
    public Task<string> CreateRoofAsync(
        [Description("Base level name.")] string level,
        [Description("Closed roof footprint polygon vertices.")] Point2D[] footprint,
        [Description("Optional RoofType name.")] string? roofType = null,
        [Description("Base offset from level in unitSystem (default 0).")] double baseOffset = 0.0,
        [Description("Optional uniform slope in degrees for all edges (0 or null = flat roof).")] double? uniformSlopeDeg = null,
        [Description("Optional per-edge slope angles in degrees matching footprint edge order.")] double?[]? edgeSlopesDeg = null,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateRoofRequest(level, footprint ?? [], roofType, baseOffset, uniformSlopeDeg, edgeSlopesDeg, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_roof", CommandNames.CreateRoof, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_stair", Title = "Create Stair (Straight / Multi-Run)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create straight or multi-run (L/U) stairs via StairsEditScope with optional automatic landings and Vietnamese FFL offsets. Hard-blocked on protected models.")]
    public Task<string> CreateStairAsync(
        [Description("Base level name (e.g., '1F').")] string baseLevel,
        [Description("Top level name (e.g., '2F').")] string topLevel,
        [Description("Ordered list of straight stair runs (start, end, baseElevationOffset, width, justification).")] StairRunSpec[] runs,
        [Description("Base offset in unitSystem (default 0).")] double baseOffset = 0.0,
        [Description("Top offset in unitSystem (default 0).")] double topOffset = 0.0,
        [Description("Apply House Plan 5 SSL->FFL finish offsets to base/top levels.")] bool useFflOffsets = false,
        [Description("Default run width in unitSystem (default 1000 mm).")] double width = 1000.0,
        [Description("Optional desired riser count.")] int? desiredRisers = null,
        [Description("Automatically create landings between consecutive runs (default true).")] bool autoLandingBetweenRuns = true,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateStairRequest(baseLevel, topLevel, runs ?? [], baseOffset, topOffset, useFflOffsets, width, desiredRisers, autoLandingBetweenRuns, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_stair", CommandNames.CreateStair, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_railing", Title = "Create Railing", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a railing along a 2D polyline path on a level OR automatically hosted on an existing stair by hostStairsId. Hard-blocked on protected models.")]
    public Task<string> CreateRailingAsync(
        [Description("Host level name (required when using path[]).")] string? level = null,
        [Description("Polyline path vertices (required when not hosting on a stair).")] Point2D[]? path = null,
        [Description("Optional existing Stairs 64-bit ElementId to auto-host railings on.")] long? hostStairsId = null,
        [Description("Stair placement position when hostStairsId is set: 'Treads' (default) or 'Stringer'.")] string placementPosition = "Treads",
        [Description("Optional RailingType name.")] string? railingType = null,
        [Description("Base offset above level in unitSystem (default 0).")] double baseOffset = 0.0,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateRailingRequest(level, path, hostStairsId, placementPosition, railingType, baseOffset, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_railing", CommandNames.CreateRailing, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_opening", Title = "Create Shaft, Floor, or Wall Opening", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a vertical shaft opening (e.g., Shaft S1 across levels), a floor/roof/ceiling opening, or a rectangular wall opening. Hard-blocked on protected models.")]
    public Task<string> CreateOpeningAsync(
        [Description("Opening kind: 'shaft', 'floor' (also covers roof/ceiling), or 'wall'.")] string kind,
        [Description("Closed 2D boundary polygon for shaft or floor openings.")] Point2D[]? boundary = null,
        [Description("Base level name (for shaft opening).")] string? baseLevel = null,
        [Description("Top level name (for shaft opening).")] string? topLevel = null,
        [Description("Base offset in unitSystem (for shaft opening).")] double baseOffset = 0.0,
        [Description("Top offset in unitSystem (for shaft opening).")] double topOffset = 0.0,
        [Description("Host Floor/Roof/Ceiling/Wall 64-bit ElementId (for floor/wall openings).")] long? hostElementId = null,
        [Description("First 3D corner point on host wall (for wall opening).")] Point3D? wallCorner1 = null,
        [Description("Opposite 3D corner point on host wall (for wall opening).")] Point3D? wallCorner2 = null,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateOpeningRequest(kind, boundary, baseLevel, topLevel, baseOffset, topOffset, hostElementId, wallCorner1, wallCorner2, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_opening", CommandNames.CreateOpening, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_columns", Title = "Create Columns (Batch)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create structural or architectural columns between baseLevel and topLevel with offsets, rotation, Mark, and VH_Key. Hard-blocked on protected models.")]
    public Task<string> CreateColumnsAsync(
        [Description("List of column placement specs.")] ColumnCreateSpec[] columns,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateColumnsRequest(columns ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_columns", CommandNames.CreateColumns, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (columns ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_beams", Title = "Create Structural Beams (Batch)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create structural framing beams along start -> end lines on a level. Hard-blocked on protected models.")]
    public Task<string> CreateBeamsAsync(
        [Description("List of beam specs (start, end, level, zOffset, familyName, typeName, mark, vhKey).")] BeamCreateSpec[] beams,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateBeamsRequest(beams ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_beams", CommandNames.CreateBeams, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (beams ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_foundations", Title = "Create Isolated Foundations (Batch)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create isolated structural footings at XY coordinates on a level. Hard-blocked on protected models.")]
    public Task<string> CreateFoundationsAsync(
        [Description("List of foundation footing specs.")] FoundationCreateSpec[] foundations,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateFoundationsRequest(foundations ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_foundations", CommandNames.CreateFoundations, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (foundations ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_toposolid", Title = "Create Toposolid Site Surface", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a Revit 2024+ Toposolid from a closed boundary polygon and optional interior 3D elevation points. Hard-blocked on protected models.")]
    public Task<string> CreateToposolidAsync(
        [Description("Reference level name (e.g., 'Yard').")] string level,
        [Description("Closed 2D site boundary polygon vertices.")] Point2D[] boundary,
        [Description("Optional interior 3D elevation points.")] Point3D[]? elevationPoints = null,
        [Description("Optional ToposolidType name.")] string? toposolidType = null,
        [Description("Optional VH_Key.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateToposolidRequest(level, boundary ?? [], elevationPoints, toposolidType, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_toposolid", CommandNames.CreateToposolid, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_property_line", Title = "Create Site Property Line", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a native PropertyLine (Revit 2027+) or closed boundary Model Lines fallback on Revit 2025/2026. Hard-blocked on protected models.")]
    public Task<string> CreatePropertyLineAsync(
        [Description("Closed 2D plot boundary vertices (e.g., 18000 x 10000 mm plot).")] Point2D[] boundary,
        [Description("Optional level elevation for Model Lines fallback on Revit 2025/2026.")] string? level = null,
        [Description("On Revit 2025/2026 (where PropertyLine.Create does not exist), create closed Model Lines instead of failing (default true).")] bool fallbackToModelLinesOnPre2027 = true,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreatePropertyLineRequest(boundary ?? [], level, fallbackToModelLinesOnPre2027, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_property_line", CommandNames.CreatePropertyLine, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_rooms", Title = "Place Rooms (Batch)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place Rooms at 2D points on levels with Number, Name, VH_RoomId, VH_Key, and VH_TargetArea. Hard-blocked on protected models.")]
    public Task<string> CreateRoomsAsync(
        [Description("List of room placement specs.")] RoomCreateSpec[] rooms,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new CreateRoomsRequest(rooms ?? [], dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_rooms", CommandNames.CreateRooms, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: (rooms ?? []).Length, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "place_family_instance", Title = "Place Family Instance (Door, Window, Furniture, Fixture, Casework)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Place a loadable family instance — hosted in a wall (doors/windows via hostElementId) or freestanding on a level (furniture, casework, plumbing/lighting/mechanical fixtures) with optional FFL offset, rotation, Mark, and VH_Key. Hard-blocked on protected models.")]
    public Task<string> PlaceFamilyInstanceAsync(
        [Description("Placement XY point in unitSystem.")] Point2D point,
        [Description("Host level name.")] string level,
        [Description("Optional category filter (e.g., 'Doors', 'Windows', 'Furniture', 'Casework', 'PlumbingFixtures').")] string? category = null,
        [Description("Optional family name (exact or partial).")] string? familyName = null,
        [Description("Optional type name (exact or partial).")] string? typeName = null,
        [Description("Optional host wall/element 64-bit ElementId (required for wall-hosted Doors/Windows).")] long? hostElementId = null,
        [Description("Elevation/sill offset above level in unitSystem (default 0).")] double elevationOffset = 0.0,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin to elevationOffset.")] bool useFflBase = false,
        [Description("Rotation in degrees around Z axis for freestanding instances (default 0).")] double rotationDeg = 0.0,
        [Description("Optional Mark parameter.")] string? mark = null,
        [Description("Optional VH_Key parameter.")] string? vhKey = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new PlaceFamilyInstanceRequest(point, level, category, familyName, typeName, hostElementId, elevationOffset, useFflBase, rotationDeg, mark, vhKey, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("place_family_instance", CommandNames.PlaceFamilyInstance, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }
}
