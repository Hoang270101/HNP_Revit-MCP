using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class FamilyTools
{
    private readonly ToolExecutor _exec;

    public FamilyTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "fam_list_templates", Title = "List Family Templates", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List installed .rft family templates (English Metric prioritized).")]
    public Task<string> ListTemplatesAsync(string? search = null, string? language = "English", bool metricOnly = false, int limit = 100, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.FamilyListTemplates, new FamilyListTemplatesRequest(search, language, metricOnly, limit), ct: ct);

    [McpServerTool(Name = "fam_new", Title = "New Family (.rfa)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a new .rfa from a .rft template (pass savePath + openInUi=true to open visibly).")]
    public Task<string> NewFromTemplateAsync(
        string templateNameOrPath,
        string? savePath = null,
        bool openInUi = true,
        bool overwriteExisting = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var req = new FamilyNewFromTemplateRequest(templateNameOrPath, savePath, openInUi, overwriteExisting, dryRun);
        var docNameForGuard = string.IsNullOrWhiteSpace(savePath) ? "NewFamily.rfa" : Path.GetFileName(savePath);
        return _exec.ExecuteWriteAsync("fam_new", CommandNames.FamilyNewFromTemplate, WriteTier.GeometryNew, req, docNameForGuard, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "fam_ref_planes", Title = "Add Reference Planes", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create named ReferencePlanes with IsReference role and DefinesOrigin in an open .rfa.")]
    public Task<string> AddReferencePlanesAsync(
        ReferencePlaneSpec[] planes,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = planes ?? [];
        var req = new FamilyAddReferencePlanesRequest(list, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_ref_planes", CommandNames.FamilyAddReferencePlanes, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_parameters", Title = "Add Family Parameters", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add family/shared parameters (ForgeTypeId), initial values, and two-pass formulas (InfoWrite).")]
    public Task<string> AddParametersAsync(
        FamilyParameterSpec[] parameters,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = parameters ?? [];
        var req = new FamilyAddParametersRequest(list, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_parameters", CommandNames.FamilyAddParameters, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_create_form", Title = "Create Family Form", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create solid/void Extrusion, Blend, Sweep, or Revolve (+ void cuts, subcategory, material).")]
    public Task<string> CreateFormAsync(
        [Description("Extrusion|Blend|Sweep|Revolve.")] string formKind = "Extrusion",
        bool isSolid = true,
        string? workPlaneName = null,
        [Description("XY|XZ|YZ.")] string workPlanePreset = "XY",
        double workPlaneElevation = 0.0,
        Point2D[]? profilePoints = null,
        Point2D[][]? profileLoops = null,
        Point2D[]? topProfilePoints = null,
        Point3D[]? sweepPathPoints = null,
        int sweepPathIndex = 0,
        [Description("Start|MidPoint|End.")] string profilePlaneLocation = "Start",
        Point2D? axisStart = null,
        Point2D? axisEnd = null,
        double startAngleDeg = 0.0,
        double endAngleDeg = 360.0,
        double startOffset = 0.0,
        double endOffset = 1000.0,
        string? subcategoryName = null,
        string? materialParameterName = null,
        long[]? cutTargetFormIds = null,
        bool allowCutWithVoidsWhenLoaded = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyCreateFormRequest(
            formKind, isSolid, workPlaneName, workPlanePreset, workPlaneElevation,
            profilePoints, profileLoops, topProfilePoints, sweepPathPoints, sweepPathIndex, profilePlaneLocation,
            axisStart, axisEnd, startAngleDeg, endAngleDeg, startOffset, endOffset,
            subcategoryName, materialParameterName, cutTargetFormIds, allowCutWithVoidsWhenLoaded,
            targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_create_form", CommandNames.FamilyCreateForm, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_dimension", Title = "Add Family Dimension", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add linear dimension between parallel ReferencePlanes/FormFaces with lock, EQ, or parameter label.")]
    public Task<string> AddDimensionAsync(
        FamilyDimensionReference reference1,
        FamilyDimensionReference reference2,
        FamilyDimensionReference? reference3 = null,
        string? viewName = null,
        Point3D? dimensionLineStart = null,
        Point3D? dimensionLineEnd = null,
        bool @lock = false,
        string? labelParameterName = null,
        bool equality = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyAddDimensionRequest(reference1, reference2, viewName, dimensionLineStart, dimensionLineEnd, @lock, labelParameterName, equality, reference3, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_dimension", CommandNames.FamilyAddDimension, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_alignment", Title = "Lock Form Alignments", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Align and lock form planar faces (+X/-X/+Y/-Y/+Z/-Z) to named ReferencePlanes.")]
    public Task<string> AddAlignmentAsync(
        FamilyAlignmentSpec[] alignments,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = alignments ?? [];
        var req = new FamilyAddAlignmentRequest(list, targetDocument, dryRun);
        return _exec.ExecuteWriteAsync("fam_alignment", CommandNames.FamilyAddAlignment, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "fam_types", Title = "Set Family Types", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create/update FamilyTypes and set unit-converted parameter values (InfoWrite).")]
    public Task<string> SetTypesAsync(
        FamilyTypeSpec[] types,
        string? activeTypeName = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = types ?? [];
        var req = new FamilySetTypesRequest(list, activeTypeName, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_types", CommandNames.FamilySetTypes, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_appearance", Title = "Set Family Appearance", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Set subcategories, Material parameter bindings, and Coarse/Medium/Fine visibility (InfoWrite).")]
    public Task<string> SetAppearanceAsync(
        FamilyAppearanceSpec[] items,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = items ?? [];
        var req = new FamilySetAppearanceRequest(list, targetDocument, dryRun);
        return _exec.ExecuteWriteAsync("fam_appearance", CommandNames.FamilySetAppearance, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "fam_mep_connector", Title = "Add MEP Connector", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Place Pipe/Duct/Electrical/Conduit/CableTray connector on a host form face.")]
    public Task<string> AddMepConnectorAsync(
        [Description("Pipe|Duct|Electrical|Conduit|CableTray.")] string domain,
        long hostFormElementId,
        [Description("+X|-X|+Y|-Y|+Z|-Z.")] string faceDirection,
        string? systemType = null,
        [Description("Round|Rectangular|Oval.")] string profileShape = "Round",
        double? diameter = null,
        double? width = null,
        double? height = null,
        [Description("In|Out|Bidirectional.")] string? flowDirection = null,
        string? diameterParameterName = null,
        string? widthParameterName = null,
        string? heightParameterName = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyAddMepConnectorRequest(domain, hostFormElementId, faceDirection, systemType, profileShape, diameter, width, height, flowDirection, diameterParameterName, widthParameterName, heightParameterName, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("fam_mep_connector", CommandNames.FamilyAddMepConnector, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "fam_flex_test", Title = "Flex-Test Family", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Non-destructively flex all FamilyTypes (or custom overrides) in a rolled-back group and report bbox deltas.")]
    public Task<string> FlexTestAsync(
        FamilyFlexCaseSpec[]? cases = null,
        bool testAllTypes = true,
        [Description("Target .rfa.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.FamilyFlexTest, new FamilyFlexTestRequest(cases, testAllTypes, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem: unitSystem, timeoutMs: 120_000, ct: ct);

    [McpServerTool(Name = "fam_load", Title = "Load Family Into Project", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Load open .rfa (or .rfa file) into a target project (hard-blocked on protected models).")]
    public Task<string> LoadIntoProjectAsync(
        string targetProjectDocument,
        string? sourceFamilyDocument = null,
        string? familyFilePath = null,
        bool overwriteExisting = true,
        bool overwriteParameterValues = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var req = new FamilyLoadIntoProjectRequest(targetProjectDocument, sourceFamilyDocument, familyFilePath, overwriteExisting, overwriteParameterValues, dryRun);
        return _exec.ExecuteWriteAsync("fam_load", CommandNames.FamilyLoadIntoProject, WriteTier.GeometryNew, req, targetProjectDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "fam_audit", Title = "Audit Family / Project Families", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Audit an open .rfa (unused params, unconstrained forms, size) OR loaded families in a .rvt (in-place, unused, HNP naming).")]
    public Task<string> AuditFamiliesAsync(
        [Description("Target .rfa or .rvt.")] string? targetDocument = null,
        string? categoryFilter = null,
        string? nameFilter = null,
        long oversizedFileThresholdBytes = 2_000_000,
        int highComplexityFormThreshold = 40,
        int limit = 100,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.FamilyAudit, new FamilyAuditRequest(targetDocument, categoryFilter, nameFilter, oversizedFileThresholdBytes, highComplexityFormThreshold, limit), timeoutMs: 90_000, ct: ct);
}
