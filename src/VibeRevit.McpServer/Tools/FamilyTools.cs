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

    [McpServerTool(Name = "family_list_templates", Title = "List Revit Family Templates (.rft)", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Discover installed Revit family templates (.rft) for the running Revit version, prioritizing English Metric templates. Use before family_new_from_template.")]
    public Task<string> ListTemplatesAsync(
        [Description("Optional substring filter on template name (e.g., 'Generic Model', 'Door', 'Furniture', 'Mechanical').")] string? search = null,
        [Description("Language subfolder filter (default 'English'; pass 'all' to list all installed languages).")] string? language = "English",
        [Description("Return only Metric templates (default false; English folder templates are already Metric).")] bool metricOnly = false,
        [Description("Maximum results (default 100).")] int limit = 100,
        CancellationToken ct = default)
    {
        var req = new FamilyListTemplatesRequest(search, language, metricOnly, limit);
        return _exec.ExecuteReadAsync(CommandNames.FamilyListTemplates, req, ct: ct);
    }

    [McpServerTool(Name = "family_new_from_template", Title = "New Family From Template (.rft)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a new Revit family (.rfa) from an installed .rft template (e.g., 'Metric Generic Model', 'Metric Furniture', 'Metric Mechanical Equipment'). Pass savePath + openInUi=true to save and open visibly in a Revit Family Editor tab.")]
    public Task<string> NewFromTemplateAsync(
        [Description("Template short name (e.g., 'Metric Generic Model', 'Furniture') or full path to an .rft file.")] string templateNameOrPath,
        [Description("Optional absolute path to save the new .rfa file (required for openInUi=true because Revit's NewFamilyDocument opens headless).")] string? savePath = null,
        [Description("After SaveAs, close headless handle and open visibly in Revit UI via OpenAndActivateDocument (default true when savePath is supplied).")] bool openInUi = true,
        [Description("Overwrite savePath if it already exists (default false).")] bool overwriteExisting = false,
        [Description("Verify template path without creating the document.")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var req = new FamilyNewFromTemplateRequest(templateNameOrPath, savePath, openInUi, overwriteExisting, dryRun);
        // Guard against NewFamily.rfa (not active project) so creating a brand-new .rfa works even if Home_ARC.rvt is open in another tab,
        // while still enforcing VIBE_REVIT_MAX_MODE=FullWrite and ribbon AccessMode=FullWrite.
        var docNameForGuard = string.IsNullOrWhiteSpace(savePath) ? "NewFamily.rfa" : Path.GetFileName(savePath);
        return _exec.ExecuteWriteAsync("family_new_from_template", CommandNames.FamilyNewFromTemplate, WriteTier.GeometryNew, req, docNameForGuard, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "family_add_reference_planes", Title = "Add Family Reference Planes", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create named ReferencePlanes in an open .rfa Family Editor document with IsReference role (StrongReference, WeakReference, NotAReference, Left, Right, Front, Back, Top, Bottom, CenterLR, CenterFB) and optional DefinesOrigin.")]
    public Task<string> AddReferencePlanesAsync(
        [Description("List of reference plane specifications (name, bubbleEnd, freeEnd, optional cutVector, viewName, isReference, definesOrigin).")] ReferencePlaneSpec[] planes,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = planes ?? [];
        var req = new FamilyAddReferencePlanesRequest(list, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("family_add_reference_planes", CommandNames.FamilyAddReferencePlanes, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_add_parameters", Title = "Add Family / Shared Parameters & Formulas", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add family or shared parameters (type or instance) using Revit 2025+ ForgeTypeId SpecTypeId/GroupTypeId, set initial values, and assign formulas (applied in pass 2 so cross-parameter formulas work). Requires InfoWrite or FullWrite.")]
    public Task<string> AddParametersAsync(
        [Description("Parameter specifications (name, specType='Length|Area|Volume|Angle|Number|Integer|Text|YesNo|Material|Url', groupType='Geometry|Data|IdentityData|Materials|Constraints|Graphics|Visibility|Mechanical|Electrical|Plumbing', isInstance, isShared, formula, initialValue).")] FamilyParameterSpec[] parameters,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = parameters ?? [];
        var req = new FamilyAddParametersRequest(list, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("family_add_parameters", CommandNames.FamilyAddParameters, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_create_form", Title = "Create Family Form (Extrusion / Blend / Sweep / Revolve)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a solid or void Extrusion, Blend, Sweep, or Revolve form in an open .rfa family document on a named ReferencePlane or XY/XZ/YZ preset work plane. Supports optional void-cut combining with existing forms, subcategory assignment, and material parameter association.")]
    public Task<string> CreateFormAsync(
        [Description("Form type: Extrusion (default), Blend, Sweep, or Revolve.")] string formKind = "Extrusion",
        [Description("true for solid form, false for void form (default true).")] bool isSolid = true,
        [Description("Optional named ReferencePlane to use as work plane (overrides workPlanePreset).")] string? workPlaneName = null,
        [Description("Work plane preset when workPlaneName is omitted: XY (default), XZ, or YZ.")] string workPlanePreset = "XY",
        [Description("Offset of preset work plane along its normal in unitSystem (default 0).")] double workPlaneElevation = 0.0,
        [Description("Closed 2D profile loop points (on work plane; for Sweep, always in XY plane).")] Point2D[]? profilePoints = null,
        [Description("Optional multiple closed 2D loops (outer + inner voids) for Extrusion/Sweep/Revolve.")] Point2D[][]? profileLoops = null,
        [Description("Top closed 2D profile loop for Blend.")] Point2D[]? topProfilePoints = null,
        [Description("3D path polyline points for Sweep.")] Point3D[]? sweepPathPoints = null,
        [Description("Path segment index for Sweep profile placement (default 0).")] int sweepPathIndex = 0,
        [Description("Profile location along sweep segment: Start (default), MidPoint, or End.")] string profilePlaneLocation = "Start",
        [Description("Revolve axis start point (2D on work plane).")] Point2D? axisStart = null,
        [Description("Revolve axis end point (2D on work plane).")] Point2D? axisEnd = null,
        [Description("Revolve start angle in degrees (default 0).")] double startAngleDeg = 0.0,
        [Description("Revolve end angle in degrees (default 360).")] double endAngleDeg = 360.0,
        [Description("Extrusion/Blend start offset along work plane normal in unitSystem (default 0).")] double startOffset = 0.0,
        [Description("Extrusion/Blend end offset along work plane normal in unitSystem (default 1000).")] double endOffset = 1000.0,
        [Description("Optional subcategory name (auto-created under the family category if missing).")] string? subcategoryName = null,
        [Description("Optional Material FamilyParameter name to associate with the solid form.")] string? materialParameterName = null,
        [Description("When isSolid=false (void), optional solid GenericForm ElementIds to cut via Document.CombineElements.")] long[]? cutTargetFormIds = null,
        [Description("Enable 'Cut with Voids When Loaded' on the family (default false).")] bool allowCutWithVoidsWhenLoaded = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyCreateFormRequest(
            formKind, isSolid, workPlaneName, workPlanePreset, workPlaneElevation,
            profilePoints, profileLoops, topProfilePoints, sweepPathPoints, sweepPathIndex, profilePlaneLocation,
            axisStart, axisEnd, startAngleDeg, endAngleDeg, startOffset, endOffset,
            subcategoryName, materialParameterName, cutTargetFormIds, allowCutWithVoidsWhenLoaded,
            targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);

        return _exec.ExecuteWriteAsync("family_create_form", CommandNames.FamilyCreateForm, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_add_dimension", Title = "Add Family Dimension (Locked / Labeled / EQ)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a linear dimension between two (or three for EQ) parallel ReferencePlanes or FormFaces in an open .rfa document, optionally locking it or labeling it with a Length FamilyParameter so geometry flexes parametrically.")]
    public Task<string> AddDimensionAsync(
        [Description("First reference (kind='ReferencePlane' + referencePlaneName, OR kind='FormFace' + formElementId + faceDirection).")] FamilyDimensionReference reference1,
        [Description("Second parallel reference.")] FamilyDimensionReference reference2,
        [Description("Optional third parallel reference (e.g., Center plane for EQ symmetry).")] FamilyDimensionReference? reference3 = null,
        [Description("Optional 2D view name (auto-selected edge-on view if omitted).")] string? viewName = null,
        [Description("Optional explicit dimension line start point.")] Point3D? dimensionLineStart = null,
        [Description("Optional explicit dimension line end point.")] Point3D? dimensionLineEnd = null,
        [Description("Lock the dimension (used when labelParameterName is omitted).")] bool @lock = false,
        [Description("Optional Length FamilyParameter name to label this dimension.")] string? labelParameterName = null,
        [Description("Set EQ equality constraint when 3 parallel references are given (default false).")] bool equality = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyAddDimensionRequest(
            reference1, reference2, viewName, dimensionLineStart, dimensionLineEnd,
            @lock, labelParameterName, equality, reference3, targetDocument,
            unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);

        return _exec.ExecuteWriteAsync("family_add_dimension", CommandNames.FamilyAddDimension, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_add_alignment", Title = "Align & Lock Form Faces to Reference Planes", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Align and lock planar faces of GenericForm elements (selected by formElementId + faceDirection such as '+X','-X','+Y','-Y','+Z','-Z') to named ReferencePlanes so forms flex cleanly with labeled dimensions.")]
    public Task<string> AddAlignmentAsync(
        [Description("List of alignment specifications (referencePlaneName, formElementId, faceDirection, optional viewName, lock=true).")] FamilyAlignmentSpec[] alignments,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = alignments ?? [];
        var req = new FamilyAddAlignmentRequest(list, targetDocument, dryRun);
        return _exec.ExecuteWriteAsync("family_add_alignment", CommandNames.FamilyAddAlignment, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "family_set_types", Title = "Create / Update Family Types & Values", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create or update FamilyTypes in an open .rfa document and set parameter values (with automatic unit conversion for Length/Area/Volume/Angle, YesNo booleans, and Material name lookup). Requires InfoWrite or FullWrite.")]
    public Task<string> SetTypesAsync(
        [Description("List of family types and their parameter values dictionary.")] FamilyTypeSpec[] types,
        [Description("Optional type name to leave active after updating.")] string? activeTypeName = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = types ?? [];
        var req = new FamilySetTypesRequest(list, activeTypeName, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);
        return _exec.ExecuteWriteAsync("family_set_types", CommandNames.FamilySetTypes, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_set_appearance", Title = "Set Family Subcategories, Visibility & Materials", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Assign subcategories (auto-created if missing), associate Material FamilyParameters, and configure Coarse/Medium/Fine & Plan/Elevation visibility graphics on forms in an open .rfa document. Requires InfoWrite or FullWrite.")]
    public Task<string> SetAppearanceAsync(
        [Description("Per-element appearance specs (elementId, subcategoryName, materialParameterName, visibleInCoarse/Medium/Fine/PlanRcpCut/FrontBack/LeftRight/TopBottom/OnlyWhenCut).")] FamilyAppearanceSpec[] items,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = items ?? [];
        var req = new FamilySetAppearanceRequest(list, targetDocument, dryRun);
        return _exec.ExecuteWriteAsync("family_set_appearance", CommandNames.FamilySetAppearance, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "family_add_mep_connector", Title = "Add MEP Connector to Family Form", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add a Pipe, Duct, Electrical, Conduit, or CableTray ConnectorElement onto a planar face of a GenericForm in an open .rfa document, setting system type, dimensions, flow direction, and optional family parameter associations.")]
    public Task<string> AddMepConnectorAsync(
        [Description("MEP domain: Pipe, Duct, Electrical, Conduit, or CableTray.")] string domain,
        [Description("64-bit ElementId of the host GenericForm.")] long hostFormElementId,
        [Description("Planar face direction on host form: +X, -X, +Y, -Y, +Z, -Z, Top, Bottom, Left, Right, Front, Back.")] string faceDirection,
        [Description("Optional system type enum name (e.g., DomesticColdWater, Sanitary, SupplyAir, ExhaustAir, PowerBalanced).")] string? systemType = null,
        [Description("Duct connector profile shape: Round (default), Rectangular, or Oval.")] string profileShape = "Round",
        [Description("Optional diameter in unitSystem (for round Pipe/Duct/Conduit connectors).")] double? diameter = null,
        [Description("Optional width in unitSystem (for rectangular/oval Duct or CableTray connectors).")] double? width = null,
        [Description("Optional height in unitSystem (for rectangular/oval Duct or CableTray connectors).")] double? height = null,
        [Description("Optional flow direction: In, Out, or Bidirectional.")] string? flowDirection = null,
        [Description("Optional Length FamilyParameter name to drive connector diameter.")] string? diameterParameterName = null,
        [Description("Optional Length FamilyParameter name to drive connector width.")] string? widthParameterName = null,
        [Description("Optional Length FamilyParameter name to drive connector height.")] string? heightParameterName = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyAddMepConnectorRequest(
            domain, hostFormElementId, faceDirection, systemType, profileShape,
            diameter, width, height, flowDirection, diameterParameterName, widthParameterName, heightParameterName,
            targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem, dryRun);

        return _exec.ExecuteWriteAsync("family_add_mep_connector", CommandNames.FamilyAddMepConnector, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "family_flex_test", Title = "Flex-Test Parametric Family (Non-Destructive)", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Non-destructively flex-test an open .rfa family by cycling all FamilyTypes (or custom parameter overrides) inside a rolled-back TransactionGroup, checking Revit warnings/errors and measuring 3D form bounding-box movement to prove geometry flexes without breaking.")]
    public Task<string> FlexTestAsync(
        [Description("Optional custom flex test cases (caseName, optional typeName, optional parameterOverrides dict).")] FamilyFlexCaseSpec[]? cases = null,
        [Description("When cases is omitted, automatically test every named FamilyType in the family (default true).")] bool testAllTypes = true,
        [Description("Optional target open .rfa document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new FamilyFlexTestRequest(cases, testAllTypes, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.FamilyFlexTest, req, unitSystem: unitSystem, timeoutMs: 120_000, ct: ct);
    }

    [McpServerTool(Name = "family_load_into_project", Title = "Load Family Into Project", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Load an open .rfa family document (or an .rfa file from disk) into a target open Revit project. Hard-blocked on protected production models (Home_ARC, Home_STR, Home_MEP) unless explicitly overridden.")]
    public Task<string> LoadIntoProjectAsync(
        [Description("Target open .rvt project document title (e.g., 'Home_ARC_mcp-test.rvt.rvt'). Protected production models are hard-blocked.")] string targetProjectDocument,
        [Description("Optional open source .rfa document title (uses active document if it is a family). Ignored when familyFilePath is provided.")] string? sourceFamilyDocument = null,
        [Description("Optional path to an .rfa file on disk to load directly into targetProjectDocument.")] string? familyFilePath = null,
        [Description("Overwrite existing family definition if already loaded (default true).")] bool overwriteExisting = true,
        [Description("Overwrite parameter values of existing types when reloading (default false).")] bool overwriteParameterValues = false,
        [Description("Verify safety and source family without loading.")] bool dryRun = false,
        CancellationToken ct = default)
    {
        var req = new FamilyLoadIntoProjectRequest(
            targetProjectDocument, sourceFamilyDocument, familyFilePath,
            overwriteExisting, overwriteParameterValues, dryRun);

        // Pass targetProjectDocument as the guarded document so ServerSafetyGate blocks protected Home_ARC/STR/MEP BEFORE hitting Revit!
        return _exec.ExecuteWriteAsync("family_load_into_project", CommandNames.FamilyLoadIntoProject, WriteTier.GeometryNew, req, targetProjectDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "audit_families", Title = "Audit Family or Project Families", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Audit an open .rfa Family document (unused user parameters, unconstrained form heuristic, form/connector/nested counts, file size, health rating) OR audit all loaded families in an open .rvt Project (in-place families, unused families, type bloat, HNP_* naming compliance).")]
    public Task<string> AuditFamiliesAsync(
        [Description("Optional target open .rfa or .rvt document title.")] string? targetDocument = null,
        [Description("Project mode only: optional category substring filter.")] string? categoryFilter = null,
        [Description("Project mode only: optional family name substring filter.")] string? nameFilter = null,
        [Description("Family mode only: file size warning threshold in bytes (default 2,000,000 = ~2 MB).")] long oversizedFileThresholdBytes = 2_000_000,
        [Description("Family mode only: form count complexity warning threshold (default 40).")] int highComplexityFormThreshold = 40,
        [Description("Project mode only: maximum families returned (default 100).")] int limit = 100,
        CancellationToken ct = default)
    {
        var req = new FamilyAuditRequest(targetDocument, categoryFilter, nameFilter, oversizedFileThresholdBytes, highComplexityFormThreshold, limit);
        return _exec.ExecuteReadAsync(CommandNames.FamilyAudit, req, timeoutMs: 90_000, ct: ct);
    }
}
