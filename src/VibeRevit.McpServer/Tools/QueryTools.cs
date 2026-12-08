using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class QueryTools
{
    private readonly ToolExecutor _exec;

    public QueryTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "query_elements", Title = "Query Elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Query Revit model elements by category, family, type, level, room, VH_Key, or parameter filter. Supports linked models (RevitLinkInstance), pagination, and detail levels ('ids', 'summary', 'full').")]
    public Task<string> QueryElementsAsync(
        [Description("Optional category (e.g., 'Walls', 'Doors', 'Windows', 'Rooms', 'StructuralColumns', or 'OST_Walls').")] string? category = null,
        [Description("Optional partial family name filter.")] string? familyName = null,
        [Description("Optional partial type name filter.")] string? typeName = null,
        [Description("Optional exact level name filter (e.g., '1F', '2F').")] string? level = null,
        [Description("Optional room number/name substring filter.")] string? room = null,
        [Description("Optional exact VH_Key shared parameter filter.")] string? vhKey = null,
        [Description("Optional parameter name to filter on (instance or type).")] string? parameterName = null,
        [Description("Optional parameter value to match when parameterName is set.")] string? parameterValue = null,
        [Description("Parameter filter mode: 'contains' (default), 'equals', 'startswith', 'empty', or 'notempty'.")] string matchMode = "contains",
        [Description("If true, also scans loaded RevitLinkInstance documents (Home_STR / Home_ARC / Home_MEP).")] bool includeLinked = false,
        [Description("Response verbosity: 'ids', 'summary' (default), or 'full' (includes location, bounding box, all parameters).")] string detail = "summary",
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 50, max 500).")] int limit = 50,
        [Description("Optional target document title (defaults to active document).")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var parsedDetail = Enum.TryParse<DetailLevel>(detail, ignoreCase: true, out var d) ? d : DetailLevel.Summary;
        var req = new QueryElementsRequest(
            category, familyName, typeName, level, room, vhKey,
            parameterName, parameterValue, matchMode, includeLinked,
            parsedDetail, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.QueryElements, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "get_element", Title = "Get Element Details", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Inspect one element in full detail (location, bounding box, instance and optional type parameters) by 64-bit elementId, uniqueId, or vhKey (including inside a named Revit link).")]
    public Task<string> GetElementAsync(
        [Description("64-bit Revit ElementId (.Value).")] long? elementId = null,
        [Description("Revit UniqueId.")] string? uniqueId = null,
        [Description("House Plan 5 VH_Key identifier.")] string? vhKey = null,
        [Description("Optional RevitLinkInstance name substring to look inside a linked model.")] string? linkName = null,
        [Description("If true, also returns all type parameters.")] bool includeTypeParameters = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new GetElementRequest(elementId, uniqueId, vhKey, linkName, includeTypeParameters, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.GetElement, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "list_levels", Title = "List Levels", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all Revit levels sorted by elevation, optionally annotated with House Plan 5 Vietnamese SSL/FFL finish offsets from the project profile.")]
    public Task<string> ListLevelsAsync(
        [Description("Include profile SSL/FFL/h_fin annotations (default true).")] bool includeProfileFfl = true,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new ListLevelsRequest(includeProfileFfl, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.ListLevels, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "list_grids", Title = "List Grids", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all structural/architectural grid lines with start/end coordinates, length, and orientation.")]
    public Task<string> ListGridsAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new ListGridsRequest(targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.ListGrids, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "list_views", Title = "List Views", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List model views (plans, sections, elevations, 3D, drafting) with scale, level, template, and placed sheet number.")]
    public Task<string> ListViewsAsync(
        [Description("Optional ViewType filter (e.g., FloorPlan, CeilingPlan, ThreeD, Section, Elevation, DraftingView).")] string? viewType = null,
        [Description("Optional view name substring filter.")] string? nameContains = null,
        [Description("Include View Templates (default false).")] bool includeTemplates = false,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ListViewsRequest(viewType, nameContains, includeTemplates, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ListViews, req, ct: ct);
    }

    [McpServerTool(Name = "list_sheets", Title = "List Sheets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List drawing sheets with sheet number, name, titleblock, and placed view names.")]
    public Task<string> ListSheetsAsync(
        [Description("Optional sheet number substring filter.")] string? numberContains = null,
        [Description("Optional sheet name substring filter.")] string? nameContains = null,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ListSheetsRequest(numberContains, nameContains, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ListSheets, req, ct: ct);
    }

    [McpServerTool(Name = "list_links", Title = "List Revit Links", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all RevitLinkInstance links (e.g., Home_STR linked into Home_ARC) with load status, path, element count, origin offset, and rotation.")]
    public Task<string> ListLinksAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new ListLinksRequest(targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.ListLinks, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "list_families_types", Title = "List Families & Types", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List loaded families and types with placed instance counts and House Plan 5 HNP_<ABBR>_<Name> naming compliance.")]
    public Task<string> ListFamiliesTypesAsync(
        [Description("Optional category filter (e.g., 'Walls', 'Doors', 'StructuralColumns').")] string? category = null,
        [Description("Optional family name substring filter.")] string? familyName = null,
        [Description("Optional type name substring filter.")] string? typeName = null,
        [Description("If true, returns only unused types (instanceCount == 0).")] bool onlyUnused = false,
        [Description("If true, returns only types failing the HNP_<ABBR>_<Name> naming regex.")] bool onlyNonCompliantHnp = false,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ListFamiliesTypesRequest(category, familyName, typeName, onlyUnused, onlyNonCompliantHnp, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ListFamiliesTypes, req, ct: ct);
    }

    [McpServerTool(Name = "get_selection", Title = "Get Revit Selection", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Return the elements currently selected by the user in the active Revit view.")]
    public Task<string> GetSelectionAsync(CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetSelection, new { }, ct: ct);

    [McpServerTool(Name = "set_selection", Title = "Highlight / Select Elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Highlight specific elements by 64-bit ElementId in the active Revit view (non-destructive UI selection, optional zoom to fit).")]
    public Task<string> SetSelectionAsync(
        [Description("List of 64-bit ElementIds to select (pass empty array to clear selection).")] long[] elementIds,
        [Description("If true, zooms the active Revit view to show the selected elements.")] bool zoomToFit = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new SetSelectionRequest(elementIds ?? [], zoomToFit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.SetSelection, req, ct: ct);
    }

    [McpServerTool(Name = "get_model_summary", Title = "Get Model Summary", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Return a compact overview of the model: element counts by category, levels, grids, placed/unplaced rooms, views, sheets, schedules, links, and Revit warning count.")]
    public Task<string> GetModelSummaryAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetModelSummary, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "get_phases", Title = "Get Phases", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all construction phases defined in the Revit project in chronological order.")]
    public Task<string> GetPhasesAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetPhases, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "get_worksets", Title = "Get Worksets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List user worksets if the model is workshared, or report isWorkshared=false for local non-workshared files.")]
    public Task<string> GetWorksetsAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetWorksets, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "get_project_parameters", Title = "Get Project & Shared Parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all project and shared parameter bindings in the document, including GUIDs, Instance/Type binding kind, data type, group, and bound categories.")]
    public Task<string> GetProjectParametersAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetProjectParameters, new ProjectInfoRequest(targetDocument), ct: ct);
}
