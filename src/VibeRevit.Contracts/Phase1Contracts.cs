namespace VibeRevit.Contracts;

// --- Shared Geometry / Parameter DTOs ---

public sealed record BoundingBoxInfo(Point3D Min, Point3D Max);

public sealed record ParameterValueInfo(
    string Name,
    string StorageType,
    object? Value,
    string? DisplayValue,
    string? UnitLabel,
    string? Group,
    bool IsReadOnly,
    bool IsShared,
    string? Guid = null,
    bool IsTypeParameter = false);

// --- Query & Discovery ---

public sealed record QueryElementsRequest(
    string? Category = null,
    string? FamilyName = null,
    string? TypeName = null,
    string? Level = null,
    string? Room = null,
    string? VhKey = null,
    string? ParameterName = null,
    string? ParameterValue = null,
    string MatchMode = "contains",
    bool IncludeLinked = false,
    DetailLevel Detail = DetailLevel.Summary,
    int Offset = 0,
    int Limit = 50,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record QueriedElementItem(
    long Id,
    string UniqueId,
    string? Name = null,
    string? Category = null,
    string? FamilyName = null,
    string? TypeName = null,
    long? TypeId = null,
    string? LevelName = null,
    string? RoomName = null,
    string? VhKey = null,
    string? Mark = null,
    string? LinkName = null,
    long? LinkInstanceId = null,
    Point3D? LocationPoint = null,
    BoundingBoxInfo? BoundingBox = null,
    IReadOnlyList<ParameterValueInfo>? Parameters = null);

public sealed record QueryElementsResult(
    string DocumentTitle,
    DetailLevel Detail,
    IReadOnlyList<QueriedElementItem> Elements,
    PageInfo Page);

public sealed record GetElementRequest(
    long? ElementId = null,
    string? UniqueId = null,
    string? VhKey = null,
    string? LinkName = null,
    bool IncludeTypeParameters = false,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record GetElementResult(
    string DocumentTitle,
    string? LinkName,
    QueriedElementItem Element,
    IReadOnlyList<ParameterValueInfo> InstanceParameters,
    IReadOnlyList<ParameterValueInfo>? TypeParameters = null);

public sealed record ListLevelsRequest(
    bool IncludeProfileFfl = true,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record LevelDetailItem(
    long Id,
    string UniqueId,
    string Name,
    double Elevation,
    double? ProfileSslMm,
    double? ProfileFflMm,
    double? ProfileFinishMm,
    double? ProfileClearHeightMm,
    string UnitSystem);

public sealed record ListGridsRequest(
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record GridItem(
    long Id,
    string UniqueId,
    string Name,
    bool IsCurved,
    string Orientation,
    Point3D Start,
    Point3D End,
    double Length);

public sealed record ListViewsRequest(
    string? ViewType = null,
    string? NameContains = null,
    bool IncludeTemplates = false,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record ViewItem(
    long Id,
    string UniqueId,
    string Name,
    string ViewType,
    int Scale,
    string? LevelName,
    bool IsTemplate,
    string? ViewTemplateName,
    string? PlacedOnSheetNumber);

public sealed record ListSheetsRequest(
    string? NumberContains = null,
    string? NameContains = null,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record SheetItem(
    long Id,
    string UniqueId,
    string SheetNumber,
    string Name,
    int PlacedViewCount,
    IReadOnlyList<string> PlacedViews,
    string? TitleBlockName);

public sealed record ListLinksRequest(
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record RevitLinkInfo(
    long InstanceId,
    string UniqueId,
    long TypeId,
    string Name,
    string Status,
    bool IsLoaded,
    string? LinkedDocumentTitle,
    string? LinkedPath,
    int? LinkedElementCount,
    Point3D OriginOffset,
    double RotationDeg);

public sealed record ListFamiliesTypesRequest(
    string? Category = null,
    string? FamilyName = null,
    string? TypeName = null,
    bool OnlyUnused = false,
    bool OnlyNonCompliantHnp = false,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record FamilyTypeItem(
    long TypeId,
    string UniqueId,
    string Category,
    string FamilyName,
    string TypeName,
    int InstanceCount,
    bool IsHnpCompliant);

public sealed record SelectionResult(
    string DocumentTitle,
    int Count,
    IReadOnlyList<ElementRef> Elements);

public sealed record SetSelectionRequest(
    IReadOnlyList<long> ElementIds,
    bool ZoomToFit = false,
    string? TargetDocument = null);

public sealed record ModelSummaryResult(
    string DocumentTitle,
    string PathName,
    bool IsProtected,
    bool IsWorkshared,
    int WarningCount,
    int LevelCount,
    int GridCount,
    int PlacedRoomCount,
    int UnplacedRoomCount,
    int ViewCount,
    int SheetCount,
    int ScheduleCount,
    int RevitLinkCount,
    IReadOnlyDictionary<string, int> CategoryCounts);

// --- Parameters & Shared Parameters ---

public sealed record GetParametersRequest(
    IReadOnlyList<long>? ElementIds = null,
    string? VhKey = null,
    IReadOnlyList<string>? ParameterNames = null,
    bool IncludeTypeParameters = false,
    bool IncludeReadOnly = true,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record ElementParametersRecord(
    ElementRef Element,
    IReadOnlyList<ParameterValueInfo> Parameters);

public sealed record ParameterAssignment(
    long? ElementId = null,
    string? UniqueId = null,
    string? VhKey = null,
    string ParameterName = "",
    object? Value = null,
    bool SetOnType = false);

public sealed record SetParametersRequest(
    IReadOnlyList<ParameterAssignment> Assignments,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record ParameterUpdateOutcome(
    long? ElementId,
    string? VhKey,
    string ParameterName,
    bool Succeeded,
    string? OldValue,
    string? NewValue,
    string? Error);

public sealed record SetParametersResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int SucceededCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<ParameterUpdateOutcome> Outcomes,
    string? ConfirmToken = null);

public sealed record EnsureSharedParametersRequest(
    string? SharedParametersFile = null,
    IReadOnlyList<string>? Categories = null,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record SharedParameterBindOutcome(
    string Name,
    string Guid,
    string Action,
    int BoundCategoryCount,
    string? Note = null);

public sealed record EnsureSharedParametersResult(
    string DocumentTitle,
    string SharedParametersFile,
    bool DryRun,
    bool Committed,
    string UndoGroup,
    IReadOnlyList<SharedParameterBindOutcome> Parameters);

public sealed record ParameterTableRow(
    string Key,
    Dictionary<string, object?> Values);

public sealed record ApplyParameterTableRequest(
    string MatchBy, // "elementId" | "uniqueId" | "vhKey" | "mark" | "roomNumber"
    string? Category,
    IReadOnlyList<ParameterTableRow> Rows,
    bool SetOnType = false,
    bool DryRun = false,
    string? ConfirmToken = null,
    string? TargetDocument = null,
    string UnitSystem = "mm");

// --- Materials & Finishes ---

public sealed record ListMaterialsRequest(
    string? NameContains = null,
    string? MaterialClass = null,
    bool IncludeThermal = true,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record ThermalPropertiesInfo(
    string? AssetName,
    double ThermalConductivity,
    double Density,
    double SpecificHeat,
    double Emissivity);

public sealed record MaterialInfo(
    long Id,
    string UniqueId,
    string Name,
    string MaterialClass,
    string MaterialCategory,
    string HexColor,
    int R,
    int G,
    int B,
    int Transparency,
    int Shininess,
    int Smoothness,
    string? Description,
    string? Mark,
    string? Cost,
    string? Manufacturer,
    string? VhMatId,
    bool HasAppearanceAsset,
    ThermalPropertiesInfo? Thermal = null);

public sealed record MaterialUpsertSpec(
    string Name,
    string? MaterialClass = null,
    string? HexColor = null,
    int? Transparency = null,
    int? Shininess = null,
    int? Smoothness = null,
    string? Description = null,
    string? Mark = null,
    double? Cost = null,
    string? Manufacturer = null,
    string? VhMatId = null);

public sealed record UpsertMaterialsRequest(
    IReadOnlyList<MaterialUpsertSpec> Materials,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record MaterialUpsertOutcome(
    string Name,
    long Id,
    string UniqueId,
    string Action, // "created" | "updated" | "failed"
    string? Error = null);

public sealed record UpsertMaterialsResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int CreatedCount,
    int UpdatedCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<MaterialUpsertOutcome> Outcomes);

public sealed record RoomFinishSpec(
    long? RoomElementId = null,
    string? RoomNumber = null,
    string? VhRoomId = null,
    string? FloorFinish = null,
    string? WallFinish = null,
    string? CeilingFinish = null,
    string? BaseFinish = null,
    double? TargetAreaM2 = null);

public sealed record ApplyFinishesRequest(
    IReadOnlyList<RoomFinishSpec> Finishes,
    bool AlsoSetVhParameters = true,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record RoomFinishOutcome(
    long? RoomElementId,
    string? RoomNumber,
    string? RoomName,
    bool Succeeded,
    IReadOnlyList<string> UpdatedParameters,
    string? Error = null);

public sealed record ApplyFinishesResult(
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    int SucceededCount,
    int FailedCount,
    string UndoGroup,
    IReadOnlyList<RoomFinishOutcome> Outcomes);

// --- Quantities, Schedules & Project Metadata ---

public sealed record QuantityTakeoffRequest(
    IReadOnlyList<string>? Categories = null,
    string? Level = null,
    string GroupBy = "category,type,level",
    bool IncludeLinked = false,
    bool IncludeSampleIds = false,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record QuantityGroupRow(
    string? Category,
    string? FamilyName,
    string? TypeName,
    string? LevelName,
    string? LinkName,
    int Count,
    double TotalLength,
    double TotalAreaM2,
    double TotalVolumeM3,
    IReadOnlyList<long>? SampleElementIds = null);

public sealed record QuantityTakeoffResult(
    string DocumentTitle,
    string LengthUnit,
    int TotalElementsScanned,
    IReadOnlyList<QuantityGroupRow> Groups,
    PageInfo Page);

public sealed record ScheduleSummaryItem(
    long Id,
    string UniqueId,
    string Name,
    string CategoryName,
    int FieldCount,
    int DataRowCount);

public sealed record ReadScheduleRequest(
    long? ScheduleId = null,
    string? ScheduleName = null,
    int Offset = 0,
    int Limit = 100,
    string? TargetDocument = null);

public sealed record ReadScheduleResult(
    long ScheduleId,
    string ScheduleName,
    string CategoryName,
    IReadOnlyList<string> Headers,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    PageInfo Page);

public sealed record CreateScheduleRequest(
    string Name,
    string Category,
    IReadOnlyList<string> Fields,
    bool Itemized = true,
    bool DryRun = false,
    string? TargetDocument = null);

public sealed record CreateScheduleResult(
    ElementRef Schedule,
    string DocumentTitle,
    string CategoryName,
    IReadOnlyList<string> AddedFields,
    IReadOnlyList<string> MissingFields,
    bool DryRun,
    bool Committed,
    string UndoGroup);

public sealed record ExportScheduleCsvRequest(
    long? ScheduleId = null,
    string? ScheduleName = null,
    string? OutputPath = null,
    string Delimiter = ",",
    string? TargetDocument = null);

public sealed record ExportScheduleCsvResult(
    string ScheduleName,
    string OutputPath,
    int ColumnCount,
    int RowCount,
    long FileSizeBytes);

public sealed record PhaseInfo(long Id, string UniqueId, string Name);

public sealed record WorksetItem(
    int Id,
    string UniqueId,
    string Name,
    string Kind,
    bool IsOpen,
    bool IsDefault,
    string Owner);

public sealed record WorksetsResult(
    string DocumentTitle,
    bool IsWorkshared,
    IReadOnlyList<WorksetItem> Worksets);

public sealed record ProjectParameterBindingInfo(
    string Name,
    bool IsShared,
    string? Guid,
    string DataType,
    string Group,
    string BindingKind,
    IReadOnlyList<string> Categories);

// --- Visual Capture & File Exports ---

public sealed record CaptureViewImageRequest(
    long? ViewId = null,
    string? ViewName = null,
    string? OutputPath = null,
    int PixelSize = 1920,
    int Dpi = 150,
    string? TargetDocument = null);

public sealed record CaptureViewImageResult(
    long ViewId,
    string ViewName,
    string OutputPath,
    long FileSizeBytes,
    int PixelSize,
    int Dpi);

public sealed record ExportPdfRequest(
    IReadOnlyList<long>? ViewIds = null,
    IReadOnlyList<string>? SheetNumbers = null,
    string? OutputFolder = null,
    string? FileName = null,
    bool Combine = true,
    string PaperFormat = "Default",
    string ColorDepth = "Color",
    string RasterQuality = "High",
    bool HideCropBoundaries = true,
    string? TargetDocument = null);

public sealed record ExportFilesResult(
    string Format,
    string OutputFolder,
    int ExportedViewCount,
    IReadOnlyList<string> OutputFiles);

public sealed record ExportDwgRequest(
    IReadOnlyList<long>? ViewIds = null,
    IReadOnlyList<string>? SheetNumbers = null,
    string? OutputFolder = null,
    string? FilePrefix = null,
    bool MergedViews = true,
    bool SharedCoords = false,
    string AcadVersion = "R2018",
    string? TargetDocument = null);

public sealed record ExportIfcRequest(
    string? OutputFolder = null,
    string? FileName = null,
    string IfcVersion = "IFC4RV",
    bool ExportBaseQuantities = true,
    bool WallAndColumnSplitting = false,
    long? FilterViewId = null,
    string? TargetDocument = null);
