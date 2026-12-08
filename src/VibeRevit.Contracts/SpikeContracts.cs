namespace VibeRevit.Contracts;

public sealed record Point2D(double X, double Y);

public sealed record Point3D(double X, double Y, double Z);

public sealed record ElementRef(
    long Id,
    string UniqueId,
    string? Name = null,
    string? Category = null);

public sealed record PingResult(
    string Status,
    string AddinVersion,
    int RevitPid,
    string PipeName,
    string RevitVersion,
    string RevitVersionNumber,
    string RevitBuild,
    string DotNetRuntime,
    AccessMode AccessMode,
    bool AllowProtectedGeometry,
    bool AllowUnsafeScript,
    string? ActiveDocument,
    string? ActiveView,
    int OpenDocumentCount,
    DateTimeOffset TimestampUtc);

public sealed record SessionInfoResult(
    int RevitPid,
    string PipeName,
    string RevitVersion,
    string RevitVersionNumber,
    string RevitBuild,
    string DotNetRuntime,
    AccessMode AddinAccessMode,
    AccessMode ServerMaxAccessMode,
    AccessMode EffectiveAccessMode,
    bool AllowProtectedGeometry,
    bool AllowUnsafeScript,
    string? ActiveDocument,
    string? ActiveView,
    long? ActiveViewId,
    string? LastMcpUndoGroup,
    IReadOnlyList<string> RegisteredCommands,
    IReadOnlyList<OpenDocumentSummary> Documents);

public sealed record LevelSummary(
    long Id,
    string UniqueId,
    string Name,
    double Elevation);

public sealed record ProjectInfoRequest(
    string? TargetDocument = null,
    string UnitSystem = "mm");

public sealed record ProjectInfoResult(
    string DocumentTitle,
    string PathName,
    bool IsFamilyDocument,
    bool IsWorkshared,
    bool IsModified,
    bool IsReadOnly,
    bool IsProtected,
    string? ProjectName,
    string? ProjectNumber,
    string? BuildingName,
    string? ClientName,
    string? Author,
    string? Address,
    string? Status,
    string? IssueDate,
    string? OrganizationName,
    string LengthDisplayUnit,
    string ResponseUnitSystem,
    Point3D? ProjectBasePoint,
    Point3D? SurveyPoint,
    int RevitLinkCount,
    IReadOnlyList<LevelSummary> Levels);

public sealed record CreateWallRequest(
    Point2D Start,
    Point2D End,
    string Level,
    double Height = 3000.0,
    double BaseOffset = 0.0,
    bool UseFflBase = false,
    string? WallType = null,
    bool Structural = false,
    string? LocationLine = null,
    string? TargetDocument = null,
    bool DryRun = false,
    string UnitSystem = "mm");

public sealed record CreateWallResult(
    ElementRef Element,
    string DocumentTitle,
    bool DryRun,
    bool Committed,
    string WallTypeName,
    long WallTypeId,
    string LevelName,
    long LevelId,
    double Length,
    double Height,
    double BaseOffset,
    bool UsedFflBase,
    double AppliedFflFinishOffset,
    Point2D Start,
    Point2D End,
    string LocationLine,
    bool Structural,
    string UnitSystem,
    string UndoGroup,
    IReadOnlyList<string> Warnings);

public sealed record UndoLastGroupRequest(
    string? TargetDocument = null);

public sealed record UndoLastGroupResult(
    bool UndoPosted,
    string? LastMcpUndoGroup,
    string? LastUndoDocument,
    DateTimeOffset? LastWriteTimestampUtc,
    string Note);

public sealed record JobStatusInfo(
    string JobId,
    string Method,
    string Status,
    int CompletedItems,
    int TotalItems,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? Error = null);
