using System.Text.Json;

namespace VibeRevit.Contracts;

// --- 3A: Datums & Architectural Shell ---

public sealed record LevelCreateSpec(
    string Name,
    double Elevation,
    bool CreatePlanView = false,
    string? VhKey = null);

public sealed record CreateLevelsRequest(
    IReadOnlyList<LevelCreateSpec> Levels,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record GridCreateSpec(
    string Name,
    Point2D Start,
    Point2D End,
    Point2D? ArcMidPoint = null);

public sealed record CreateGridsRequest(
    IReadOnlyList<GridCreateSpec> Grids,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record WallSegmentSpec(
    Point2D Start,
    Point2D End,
    string? WallType = null,
    double? Height = null,
    double? BaseOffset = null,
    string? LocationLine = null,
    bool? Structural = null,
    string? VhKey = null);

public sealed record CreateWallsRequest(
    string Level,
    IReadOnlyList<WallSegmentSpec>? Segments = null,
    IReadOnlyList<Point2D>? Polyline = null,
    bool ClosedPolyline = false,
    string? WallType = null,
    string? TopLevel = null,
    double Height = 3000.0,
    double BaseOffset = 0.0,
    bool UseFflBase = false,
    string? LocationLine = null,
    bool Structural = false,
    string? VhKeyPrefix = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateFloorsRequest(
    string Level,
    IReadOnlyList<Point2D> Boundary,
    IReadOnlyList<IReadOnlyList<Point2D>>? Openings = null,
    string? FloorType = null,
    double HeightOffset = 0.0,
    bool UseFflBase = false,
    bool Structural = false,
    Point2D? SlopeStart = null,
    Point2D? SlopeEnd = null,
    double? SlopeAngleDeg = null,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateCeilingsRequest(
    string Level,
    IReadOnlyList<Point2D> Boundary,
    IReadOnlyList<IReadOnlyList<Point2D>>? Openings = null,
    string? CeilingType = null,
    double HeightAboveLevel = 2800.0,
    bool UseFflBase = true,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateRoofRequest(
    string Level,
    IReadOnlyList<Point2D> Footprint,
    string? RoofType = null,
    double BaseOffset = 0.0,
    double? UniformSlopeDeg = null,
    IReadOnlyList<double?>? EdgeSlopesDeg = null,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record StairRunSpec(
    Point2D Start,
    Point2D End,
    double BaseElevationOffset = 0.0,
    double? Width = null,
    string Justification = "Center");

public sealed record CreateStairRequest(
    string BaseLevel,
    string TopLevel,
    IReadOnlyList<StairRunSpec> Runs,
    double BaseOffset = 0.0,
    double TopOffset = 0.0,
    bool UseFflOffsets = false,
    double Width = 1000.0,
    int? DesiredRisers = null,
    bool AutoLandingBetweenRuns = true,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateRailingRequest(
    string? Level = null,
    IReadOnlyList<Point2D>? Path = null,
    long? HostStairsId = null,
    string PlacementPosition = "Treads", // Treads | Stringer
    string? RailingType = null,
    double BaseOffset = 0.0,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateOpeningRequest(
    string Kind, // "shaft" | "floor" | "wall"
    IReadOnlyList<Point2D>? Boundary = null,
    string? BaseLevel = null,
    string? TopLevel = null,
    double BaseOffset = 0.0,
    double TopOffset = 0.0,
    long? HostElementId = null,
    Point3D? WallCorner1 = null,
    Point3D? WallCorner2 = null,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

// --- 3B: Structure, Site, Rooms & Family Placement ---

public sealed record ColumnCreateSpec(
    Point2D Point,
    string BaseLevel,
    string TopLevel,
    double BaseOffset = 0.0,
    double TopOffset = 0.0,
    string? FamilyName = null,
    string? TypeName = null,
    double RotationDeg = 0.0,
    bool Structural = true,
    string? Mark = null,
    string? VhKey = null);

public sealed record CreateColumnsRequest(
    IReadOnlyList<ColumnCreateSpec> Columns,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record BeamCreateSpec(
    Point2D Start,
    Point2D End,
    string Level,
    double ZOffset = 0.0,
    string? FamilyName = null,
    string? TypeName = null,
    string? Mark = null,
    string? VhKey = null);

public sealed record CreateBeamsRequest(
    IReadOnlyList<BeamCreateSpec> Beams,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record FoundationCreateSpec(
    Point2D Point,
    string Level,
    double ZOffset = 0.0,
    string? FamilyName = null,
    string? TypeName = null,
    double RotationDeg = 0.0,
    string? Mark = null,
    string? VhKey = null);

public sealed record CreateFoundationsRequest(
    IReadOnlyList<FoundationCreateSpec> Foundations,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreateToposolidRequest(
    string Level,
    IReadOnlyList<Point2D> Boundary,
    IReadOnlyList<Point3D>? ElevationPoints = null,
    string? ToposolidType = null,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CreatePropertyLineRequest(
    IReadOnlyList<Point2D> Boundary,
    string? Level = null,
    bool FallbackToModelLinesOnPre2027 = true,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record RoomCreateSpec(
    Point2D Point,
    string Level,
    string? Number = null,
    string? Name = null,
    string? VhRoomId = null,
    string? VhKey = null,
    double? TargetAreaM2 = null);

public sealed record CreateRoomsRequest(
    IReadOnlyList<RoomCreateSpec> Rooms,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record PlaceFamilyInstanceRequest(
    Point2D Point,
    string Level,
    string? Category = null,
    string? FamilyName = null,
    string? TypeName = null,
    long? HostElementId = null,
    double ElevationOffset = 0.0,
    bool UseFflBase = false,
    double RotationDeg = 0.0,
    string? Mark = null,
    string? VhKey = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

// --- 3C: Edit Operations, Zero-Shift Wall Fix & Batch ---

public sealed record MoveElementsRequest(
    IReadOnlyList<long> ElementIds,
    double Dx,
    double Dy,
    double Dz = 0.0,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record CopyElementsRequest(
    IReadOnlyList<long> ElementIds,
    double Dx,
    double Dy,
    double Dz = 0.0,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record RotateElementsRequest(
    IReadOnlyList<long> ElementIds,
    Point2D Center,
    double AngleDeg,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record MirrorElementsRequest(
    IReadOnlyList<long> ElementIds,
    Point2D AxisStart,
    Point2D AxisEnd,
    bool Copy = true,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record ArrayElementsRequest(
    IReadOnlyList<long> ElementIds,
    string Kind, // "linear" | "radial"
    int Count,
    double Dx = 0.0,
    double Dy = 0.0,
    double Dz = 0.0,
    Point2D? Center = null,
    double AngleDeg = 90.0,
    bool AnchorToLast = false,
    long? ViewId = null,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record DeleteElementsRequest(
    IReadOnlyList<long> ElementIds,
    bool DryRun = true,
    string? ConfirmToken = null,
    string? TargetDocument = null);

public sealed record ElementPairSpec(long IdA, long IdB);

public sealed record JoinUnjoinRequest(
    IReadOnlyList<ElementPairSpec> Pairs,
    string Operation = "join", // "join" | "unjoin" | "switch_order"
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record ChangeTypeRequest(
    IReadOnlyList<long> ElementIds,
    string TargetTypeName,
    string? TargetFamilyName = null,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null);

public sealed record FixWallFinishSideRequest(
    IReadOnlyList<long> WallIds,
    string? TargetWallTypeName = null,
    bool AutoCreateReversedType = true,
    string ReversedSuffix = "_Rev",
    double MaxAllowedShiftMm = 0.0001,
    bool DryRun = true,
    string? TargetDocument = null);

public sealed record WallShiftCheckItem(
    long WallId,
    string OldTypeName,
    string NewTypeName,
    bool WasPinned,
    double WallShiftMm,
    double MaxInsertShiftMm,
    int InsertCount,
    bool PassedZeroShift,
    string? Error = null);

public sealed record FixWallFinishSideResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    double MaxWallShiftMm,
    double MaxInsertShiftMm,
    bool AllPassedZeroShift,
    string UndoGroup,
    IReadOnlyList<WallShiftCheckItem> Walls);

public sealed record BatchStepSpec(
    string Method,
    JsonElement? Params = null);

public sealed record BatchExecuteRequest(
    IReadOnlyList<BatchStepSpec> Steps,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record BatchStepOutcome(
    int Index,
    string Method,
    bool Ok,
    object? Data = null,
    StructuredError? Error = null);

public sealed record BatchExecuteResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int TotalSteps,
    int SucceededSteps,
    string UndoGroup,
    IReadOnlyList<BatchStepOutcome> Steps);
