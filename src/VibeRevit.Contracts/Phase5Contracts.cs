namespace VibeRevit.Contracts;

// =====================================================================
// Phase 5A: MEP Systems & Routing
// =====================================================================

public sealed record ListMepSystemsRequest(
    string? TargetDocument = null);

public sealed record MepTypeSummary(
    long ElementId,
    string Name,
    string? FamilyName = null,
    string? Classification = null);

public sealed record MepSystemInstanceSummary(
    long ElementId,
    string Name,
    string Domain,
    string? SystemTypeName,
    string? SystemClassification,
    int ElementCount);

public sealed record ListMepSystemsResult(
    string DocumentTitle,
    IReadOnlyList<MepTypeSummary> PipeTypes,
    IReadOnlyList<MepTypeSummary> PipingSystemTypes,
    IReadOnlyList<MepTypeSummary> DuctTypes,
    IReadOnlyList<MepTypeSummary> MechanicalSystemTypes,
    IReadOnlyList<MepTypeSummary> ConduitTypes,
    IReadOnlyList<MepSystemInstanceSummary> ActiveSystems);

public sealed record PipeSegmentSpec(
    Point3D Start,
    Point3D End,
    double Diameter = 25.0,
    string? PipeTypeName = null,
    string? SystemTypeName = null,
    double? SlopePercent = null,
    string? VhKey = null,
    string? Comments = null);

public sealed record CreatePipesRequest(
    string Level,
    IReadOnlyList<PipeSegmentSpec> Pipes,
    bool UseFflBase = false,
    bool AutoConnectSequential = false,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record CreatedMepCurveInfo(
    long ElementId,
    string UniqueId,
    string Domain,
    string TypeName,
    string? SystemTypeName,
    double LengthInUnits,
    double? DiameterInUnits = null,
    double? WidthInUnits = null,
    double? HeightInUnits = null,
    double? ActualSlopePercent = null,
    string? VhKey = null);

public sealed record CreateMepCurvesResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int ConnectedJointsCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<CreatedMepCurveInfo> Elements,
    IReadOnlyList<string>? Errors = null);

public sealed record DuctSegmentSpec(
    Point3D Start,
    Point3D End,
    double? Diameter = null,
    double? Width = null,
    double? Height = null,
    string? DuctTypeName = null,
    string? SystemTypeName = null,
    string? VhKey = null,
    string? Comments = null);

public sealed record CreateDuctsRequest(
    string Level,
    IReadOnlyList<DuctSegmentSpec> Ducts,
    bool UseFflBase = false,
    bool AutoConnectSequential = false,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record ConduitSegmentSpec(
    Point3D Start,
    Point3D End,
    double Diameter = 20.0,
    string? ConduitTypeName = null,
    string? VhKey = null,
    string? Comments = null);

public sealed record CreateConduitsRequest(
    string Level,
    IReadOnlyList<ConduitSegmentSpec> Conduits,
    bool UseFflBase = false,
    bool AutoConnectSequential = false,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record MepFixturePlacementSpec(
    Point2D Point,
    string? Category = null,
    string? FamilyName = null,
    string? TypeName = null,
    double ElevationOffset = 0.0,
    double RotationDeg = 0.0,
    string? Mark = null,
    string? VhKey = null,
    string? Comments = null);

public sealed record PlaceMepFixturesRequest(
    string Level,
    IReadOnlyList<MepFixturePlacementSpec> Fixtures,
    bool UseFflBase = true,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record PlacedMepFixtureOutcome(
    long? ElementId,
    string? UniqueId,
    string? FamilyName,
    string? TypeName,
    string? CategoryName,
    string? Mark,
    string? VhKey,
    bool Succeeded,
    string? Error = null);

public sealed record PlaceMepFixturesResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<PlacedMepFixtureOutcome> Fixtures);

public sealed record MepConnectionPairSpec(
    long ElementId1,
    long ElementId2,
    long? ElementId3 = null,
    string Mode = "Auto");

public sealed record ConnectMepElementsRequest(
    IReadOnlyList<MepConnectionPairSpec> Connections,
    double MaxConnectorGapMm = 2000.0,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record MepConnectionOutcome(
    long ElementId1,
    long ElementId2,
    string MethodUsed,
    bool Succeeded,
    long? CreatedFittingId = null,
    double? ConnectorGapMm = null,
    string? Error = null);

public sealed record ConnectMepElementsResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int ConnectedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<MepConnectionOutcome> Connections);

// =====================================================================
// Phase 5B: Documentation (Views, Sheets, Tags, Dimensions, Annotations)
// =====================================================================

public sealed record CreateViewSpec(
    string ViewKind,
    string Name,
    string? LevelName = null,
    Point2D? SectionStart = null,
    Point2D? SectionEnd = null,
    double SectionDepth = 4000.0,
    double SectionMinZ = -1000.0,
    double SectionMaxZ = 14000.0,
    Point2D? ElevationMarkerPoint = null,
    int ElevationIndex = 0,
    string? PlanViewNameForElevation = null,
    int? Scale = null,
    string? ViewTemplateName = null);

public sealed record CreateViewsRequest(
    IReadOnlyList<CreateViewSpec> Views,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record CreatedViewOutcome(
    long? ViewId,
    string Name,
    string ViewKind,
    int? Scale,
    bool Succeeded,
    string? Error = null);

public sealed record CreateViewsResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<CreatedViewOutcome> Views);

public sealed record ConfigureViewRequest(
    string ViewName,
    int? Scale = null,
    string? DetailLevel = null,
    string? DisplayStyle = null,
    string? ViewTemplateName = null,
    bool ClearViewTemplate = false,
    bool? CropBoxActive = null,
    bool? CropBoxVisible = null,
    IReadOnlyList<string>? HideCategories = null,
    IReadOnlyList<string>? UnhideCategories = null,
    bool ResetTemporaryHideIsolate = false,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record ConfigureViewResult(
    string DocumentTitle,
    long ViewId,
    string ViewName,
    bool DryRun,
    bool Committed,
    int Scale,
    string DetailLevel,
    string DisplayStyle,
    string? ViewTemplateName,
    bool CropBoxActive,
    IReadOnlyList<string> ChangesApplied,
    string UndoGroup);

public sealed record CreateSheetSpec(
    string SheetNumber,
    string SheetName,
    string? TitleBlockName = null,
    string? DrawnBy = null,
    string? CheckedBy = null,
    string? IssueDate = null,
    string? VhKey = null,
    Dictionary<string, string>? CustomParameters = null);

public sealed record CreateSheetsRequest(
    IReadOnlyList<CreateSheetSpec> Sheets,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record CreatedSheetOutcome(
    long? SheetId,
    string SheetNumber,
    string SheetName,
    string? TitleBlockUsed,
    bool Succeeded,
    string? Error = null);

public sealed record CreateSheetsResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<CreatedSheetOutcome> Sheets);

public sealed record SheetViewportPlacementSpec(
    string ViewOrScheduleName,
    Point2D? SheetPositionMm = null,
    bool IsSchedule = false);

public sealed record PlaceViewsOnSheetRequest(
    string SheetNumber,
    IReadOnlyList<SheetViewportPlacementSpec> Placements,
    double SheetWidthMm = 420.0,
    double SheetHeightMm = 297.0,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record PlacedViewportOutcome(
    string ViewOrScheduleName,
    long? PlacementElementId,
    Point2D? PlacedPositionMm,
    bool Succeeded,
    string? Error = null);

public sealed record PlaceViewsOnSheetResult(
    string DocumentTitle,
    long SheetId,
    string SheetNumber,
    bool DryRun,
    bool Committed,
    int PlacedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<PlacedViewportOutcome> Placements);

public sealed record TagElementsRequest(
    string ViewName,
    IReadOnlyList<long>? ElementIds = null,
    string? Category = null,
    bool OnlyUntagged = true,
    string? TagTypeName = null,
    bool AddLeader = false,
    string Orientation = "Horizontal",
    double OffsetX = 0.0,
    double OffsetY = 0.0,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record TagElementsResult(
    string DocumentTitle,
    long ViewId,
    string ViewName,
    bool DryRun,
    bool Committed,
    int TaggedCount,
    int SkippedCount,
    int FailedCount,
    IReadOnlyList<long> CreatedTagIds,
    string UndoGroup,
    IReadOnlyList<string>? Notes = null);

public sealed record AddDimensionsRequest(
    string ViewName,
    string Mode = "Grids",
    string GridAxis = "X",
    IReadOnlyList<long>? ElementIds = null,
    Point2D? DimensionLineStart = null,
    Point2D? DimensionLineEnd = null,
    double LineOffset = 1200.0,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record CreatedDimensionInfo(
    long DimensionId,
    int SegmentCount,
    double? TotalValueInUnits,
    string Description);

public sealed record AddDimensionsResult(
    string DocumentTitle,
    long ViewId,
    string ViewName,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    string UndoGroup,
    IReadOnlyList<CreatedDimensionInfo> Dimensions);

public sealed record TextNoteSpec(
    Point2D Point,
    string Text,
    string? TextNoteTypeName = null,
    double? WidthMm = null,
    Point2D? LeaderEndPoint = null);

public sealed record DetailLineSpec(
    Point2D Start,
    Point2D End,
    string? LineStyleName = null);

public sealed record AddAnnotationsRequest(
    string ViewName,
    IReadOnlyList<TextNoteSpec>? TextNotes = null,
    IReadOnlyList<DetailLineSpec>? DetailLines = null,
    bool DryRun = false,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record AddAnnotationsResult(
    string DocumentTitle,
    long ViewId,
    string ViewName,
    bool DryRun,
    bool Committed,
    int TextNotesCreated,
    int DetailLinesCreated,
    IReadOnlyList<long> CreatedIds,
    string UndoGroup);

public sealed record ElementGraphicOverrideSpec(
    IReadOnlyList<long> ElementIds,
    string? SurfaceFillHex = null,
    string? CutFillHex = null,
    string? ProjectionLineHex = null,
    int? SurfaceTransparency = null,
    bool? Halftone = null,
    bool ClearOverrides = false);

public sealed record SetViewOverridesRequest(
    string ViewName,
    IReadOnlyList<ElementGraphicOverrideSpec> Overrides,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record SetViewOverridesResult(
    string DocumentTitle,
    long ViewId,
    string ViewName,
    bool DryRun,
    bool Committed,
    int ElementsOverridden,
    string UndoGroup);

// =====================================================================
// Phase 5C: Optional Unsafe C# Script Escape Hatch (Out-of-process Roslyn)
// =====================================================================

public sealed record RunRevitScriptRequest(
    string Code,
    string? CompiledAssemblyBase64 = null,
    string? EntryTypeName = null,
    bool WrapInTransaction = true,
    bool DryRun = true,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record ScriptDiagnosticInfo(
    string Id,
    string Severity,
    string Message,
    int Line,
    int Column);

public sealed record RunRevitScriptResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    string? ReturnValue,
    IReadOnlyList<string> OutputLines,
    string UndoGroup,
    IReadOnlyList<ScriptDiagnosticInfo>? CompilerWarnings = null);
