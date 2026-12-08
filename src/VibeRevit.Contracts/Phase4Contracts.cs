namespace VibeRevit.Contracts;

// =====================================================================
// Phase 4: Family Creation (Family Editor) & Family Audit
// =====================================================================

// --- 1. Template discovery & new family document ---

public sealed record FamilyListTemplatesRequest(
    string? Search = null,
    string? Language = "English",
    bool MetricOnly = false,
    int Limit = 100);

public sealed record FamilyTemplateInfo(
    string Name,
    string Language,
    string FullPath,
    bool IsMetric,
    long SizeBytes);

public sealed record FamilyListTemplatesResult(
    string TemplateRoot,
    string RevitVersion,
    int TotalMatched,
    IReadOnlyList<FamilyTemplateInfo> Templates);

public sealed record FamilyNewFromTemplateRequest(
    string TemplateNameOrPath,
    string? SavePath = null,
    bool OpenInUi = true,
    bool OverwriteExisting = false,
    bool DryRun = false);

public sealed record FamilyNewFromTemplateResult(
    string TemplatePath,
    string DocumentTitle,
    string? SavedPath,
    string? CategoryName,
    bool OpenedInUi,
    bool DryRun,
    bool Created,
    string? Note = null);

// --- 2. Reference planes ---

public sealed record ReferencePlaneSpec(
    string Name,
    Point3D BubbleEnd,
    Point3D FreeEnd,
    Point3D? CutVector = null,
    string? ViewName = null,
    string? IsReference = "WeakReference",
    bool DefinesOrigin = false);

public sealed record FamilyAddReferencePlanesRequest(
    IReadOnlyList<ReferencePlaneSpec> Planes,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record CreatedReferencePlaneInfo(
    long ElementId,
    string Name,
    string IsReference,
    bool DefinesOrigin,
    Point3D Normal,
    string Status,
    string? Error = null);

public sealed record FamilyAddReferencePlanesResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<CreatedReferencePlaneInfo> Planes);

// --- 3. Family & Shared Parameters + Formulas ---

public sealed record FamilyParameterSpec(
    string Name,
    string SpecType = "Length",
    string GroupType = "Geometry",
    bool IsInstance = false,
    bool IsShared = false,
    string? SharedParametersFile = null,
    string? Formula = null,
    object? InitialValue = null,
    string? Description = null);

public sealed record FamilyAddParametersRequest(
    IReadOnlyList<FamilyParameterSpec> Parameters,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record FamilyParameterOutcome(
    string Name,
    string Status,
    bool IsInstance,
    bool IsShared,
    string? SpecType,
    string? GroupType,
    string? Formula,
    string? Error = null);

public sealed record FamilyAddParametersResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int AddedCount,
    int UpdatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<FamilyParameterOutcome> Parameters);

// --- 4. Parametric Forms (Extrusion / Blend / Sweep / Revolve, Solid or Void) ---

public sealed record FamilyCreateFormRequest(
    string FormKind = "Extrusion",
    bool IsSolid = true,
    string? WorkPlaneName = null,
    string WorkPlanePreset = "XY",
    double WorkPlaneElevation = 0.0,
    IReadOnlyList<Point2D>? ProfilePoints = null,
    IReadOnlyList<IReadOnlyList<Point2D>>? ProfileLoops = null,
    IReadOnlyList<Point2D>? TopProfilePoints = null,
    IReadOnlyList<Point3D>? SweepPathPoints = null,
    int SweepPathIndex = 0,
    string ProfilePlaneLocation = "Start",
    Point2D? AxisStart = null,
    Point2D? AxisEnd = null,
    double StartAngleDeg = 0.0,
    double EndAngleDeg = 360.0,
    double StartOffset = 0.0,
    double EndOffset = 1000.0,
    string? SubcategoryName = null,
    string? MaterialParameterName = null,
    IReadOnlyList<long>? CutTargetFormIds = null,
    bool AllowCutWithVoidsWhenLoaded = false,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record FamilyCreateFormResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    long? FormElementId,
    string FormKind,
    bool IsSolid,
    string WorkPlaneUsed,
    BoundingBoxInfo? BoundingBox,
    int VoidCutsApplied,
    string UndoGroup,
    IReadOnlyList<string>? Notes = null);

// --- 5. Dimensions (locked & labeled) ---

public sealed record FamilyDimensionReference(
    string Kind = "ReferencePlane",
    string? ReferencePlaneName = null,
    long? FormElementId = null,
    string? FaceDirection = null);

public sealed record FamilyAddDimensionRequest(
    FamilyDimensionReference Reference1,
    FamilyDimensionReference Reference2,
    string? ViewName = null,
    Point3D? DimensionLineStart = null,
    Point3D? DimensionLineEnd = null,
    bool Lock = false,
    string? LabelParameterName = null,
    bool Equality = false,
    FamilyDimensionReference? Reference3 = null,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record FamilyAddDimensionResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    long? DimensionElementId,
    double? ValueInUnits,
    bool IsLocked,
    string? LabeledParameter,
    string ViewUsed,
    string UndoGroup);

// --- 6. Alignments (lock form face to reference plane) ---

public sealed record FamilyAlignmentSpec(
    string ReferencePlaneName,
    long FormElementId,
    string FaceDirection,
    string? ViewName = null,
    bool Lock = true);

public sealed record FamilyAddAlignmentRequest(
    IReadOnlyList<FamilyAlignmentSpec> Alignments,
    string? TargetDocument = null,
    bool DryRun = false);

public sealed record FamilyAlignmentOutcome(
    string ReferencePlaneName,
    long FormElementId,
    string FaceDirection,
    bool Succeeded,
    bool IsLocked,
    string? ViewUsed = null,
    string? Error = null);

public sealed record FamilyAddAlignmentResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int SucceededCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<FamilyAlignmentOutcome> Alignments);

// --- 7. Family Types & Parameter Values ---

public sealed record FamilyTypeSpec(
    string TypeName,
    Dictionary<string, object?>? Values = null);

public sealed record FamilySetTypesRequest(
    IReadOnlyList<FamilyTypeSpec> Types,
    string? ActiveTypeName = null,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record FamilyTypeOutcome(
    string TypeName,
    string Status,
    int ValuesSet,
    int ValuesFailed,
    IReadOnlyList<string>? Errors = null);

public sealed record FamilySetTypesResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    string? ActiveTypeName,
    string UndoGroup,
    IReadOnlyList<FamilyTypeOutcome> Types);

// --- 8. Subcategories, Visibility Graphics & Material Association ---

public sealed record FamilyAppearanceSpec(
    long ElementId,
    string? SubcategoryName = null,
    string? MaterialParameterName = null,
    bool? VisibleInCoarse = null,
    bool? VisibleInMedium = null,
    bool? VisibleInFine = null,
    bool? VisibleInPlanRcpCut = null,
    bool? VisibleInFrontBack = null,
    bool? VisibleInLeftRight = null,
    bool? VisibleInTopBottom = null,
    bool? VisibleOnlyWhenCut = null);

public sealed record FamilySetAppearanceRequest(
    IReadOnlyList<FamilyAppearanceSpec> Items,
    string? TargetDocument = null,
    bool DryRun = false);

public sealed record FamilyAppearanceOutcome(
    long ElementId,
    bool Succeeded,
    string? SubcategoryAssigned,
    string? MaterialParameterAssociated,
    bool VisibilityUpdated,
    string? Error = null);

public sealed record FamilySetAppearanceResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int SucceededCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<FamilyAppearanceOutcome> Items);

// --- 9. MEP Connectors (Pipe / Duct / Electrical / Conduit / CableTray) ---

public sealed record FamilyAddMepConnectorRequest(
    string Domain,
    long HostFormElementId,
    string FaceDirection,
    string? SystemType = null,
    string ProfileShape = "Round",
    double? Diameter = null,
    double? Width = null,
    double? Height = null,
    string? FlowDirection = null,
    string? DiameterParameterName = null,
    string? WidthParameterName = null,
    string? HeightParameterName = null,
    string? TargetDocument = null,
    string? UnitSystem = null,
    bool DryRun = false);

public sealed record FamilyAddMepConnectorResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    long? ConnectorElementId,
    string Domain,
    string? SystemType,
    string ProfileShape,
    Point3D? Origin,
    string UndoGroup,
    IReadOnlyList<string>? Notes = null);

// --- 10. Parametric Flex Test (Non-destructive) ---

public sealed record FamilyFlexCaseSpec(
    string CaseName,
    string? TypeName = null,
    Dictionary<string, object?>? ParameterOverrides = null);

public sealed record FamilyFlexTestRequest(
    IReadOnlyList<FamilyFlexCaseSpec>? Cases = null,
    bool TestAllTypes = true,
    string? TargetDocument = null,
    string? UnitSystem = null);

public sealed record FamilyFlexCaseResult(
    string CaseName,
    bool Passed,
    int WarningCount,
    int ErrorCount,
    int FormsChangedCount,
    double MaxDeltaMm,
    BoundingBoxInfo? OverallBoundingBox,
    IReadOnlyList<string>? Warnings = null,
    IReadOnlyList<string>? Errors = null);

public sealed record FamilyFlexTestResult(
    string DocumentTitle,
    int TotalCases,
    int PassedCount,
    int FailedCount,
    bool GeometryFlexedAcrossCases,
    IReadOnlyList<FamilyFlexCaseResult> Cases);

// --- 11. Load Family Into Target Project ---

public sealed record FamilyLoadIntoProjectRequest(
    string TargetProjectDocument,
    string? SourceFamilyDocument = null,
    string? FamilyFilePath = null,
    bool OverwriteExisting = true,
    bool OverwriteParameterValues = false,
    bool DryRun = false);

public sealed record FamilyLoadIntoProjectResult(
    string SourceFamily,
    string TargetProjectDocument,
    bool DryRun,
    bool Loaded,
    string? LoadedFamilyName,
    long? LoadedFamilyId,
    int SymbolCount,
    IReadOnlyList<string>? SymbolNames = null);

// --- 12. Family Audit (works on .rfa OR .rvt) ---

public sealed record FamilyAuditRequest(
    string? TargetDocument = null,
    string? CategoryFilter = null,
    string? NameFilter = null,
    long OversizedFileThresholdBytes = 2_000_000,
    int HighComplexityFormThreshold = 40,
    int Limit = 100);

public sealed record FamilyDocAuditDetail(
    string FamilyName,
    string? CategoryName,
    long? FileSizeBytes,
    int TotalParameters,
    int SharedParameterCount,
    int FormulaParameterCount,
    int TypeCount,
    int ReferencePlaneCount,
    int NamedReferencePlaneCount,
    int DimensionCount,
    int LabeledDimensionCount,
    int LockedDimensionCount,
    int SolidFormCount,
    int VoidFormCount,
    int ConnectorCount,
    int NestedFamilyCount,
    IReadOnlyList<string> UnusedParameters,
    IReadOnlyList<long> PotentiallyUnconstrainedFormIds,
    IReadOnlyList<string> Findings,
    string HealthRating);

public sealed record ProjectFamilyAuditEntry(
    long FamilyId,
    string FamilyName,
    string CategoryName,
    bool IsInPlace,
    bool IsEditable,
    int TypeCount,
    int PlacedInstanceCount,
    bool FollowsNamingConvention,
    IReadOnlyList<string> Findings);

public sealed record FamilyAuditResult(
    string DocumentTitle,
    string DocumentMode,
    FamilyDocAuditDetail? FamilyDetail = null,
    int? TotalProjectFamilies = null,
    int? FlaggedProjectFamilies = null,
    IReadOnlyList<ProjectFamilyAuditEntry>? ProjectFamilies = null,
    IReadOnlyList<string>? SummaryNotes = null);
