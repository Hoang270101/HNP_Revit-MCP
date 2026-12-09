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

    [McpServerTool(Name = "read_elements", Title = "Query Elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Filter elements by category/family/type/level/room/VH_Key/param (+ links), paged.")]
    public Task<string> QueryElementsAsync(
        [Description("Category name or OST_*.")] string? category = null,
        [Description("Family substring.")] string? familyName = null,
        [Description("Type substring.")] string? typeName = null,
        [Description("Exact level name.")] string? level = null,
        [Description("Room filter.")] string? room = null,
        [Description("Exact VH_Key.")] string? vhKey = null,
        [Description("Param name.")] string? parameterName = null,
        [Description("Param value.")] string? parameterValue = null,
        [Description("contains|equals|startswith|empty|notempty.")] string matchMode = "contains",
        [Description("Include linked models.")] bool includeLinked = false,
        [Description("ids|summary|full.")] string detail = "summary",
        int offset = 0,
        int limit = 50,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var parsedDetail = Enum.TryParse<DetailLevel>(detail, ignoreCase: true, out var d) ? d : DetailLevel.Summary;
        var req = new QueryElementsRequest(
            category, familyName, typeName, level, room, vhKey,
            parameterName, parameterValue, matchMode, includeLinked,
            parsedDetail, offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.QueryElements, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "read_element", Title = "Get Element", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Inspect one element (location, bbox, params) by elementId, uniqueId, or vhKey.")]
    public Task<string> GetElementAsync(
        long? elementId = null,
        string? uniqueId = null,
        string? vhKey = null,
        [Description("Link name substring.")] string? linkName = null,
        bool includeTypeParameters = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new GetElementRequest(elementId, uniqueId, vhKey, linkName, includeTypeParameters, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.GetElement, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "read_levels", Title = "List Levels", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List levels sorted by elevation with SSL/FFL profile annotations.")]
    public Task<string> ListLevelsAsync(
        bool includeProfileFfl = true,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListLevels, new ListLevelsRequest(includeProfileFfl, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, ct: ct);

    [McpServerTool(Name = "read_grids", Title = "List Grids", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List structural/architectural grids with endpoints, length, and orientation.")]
    public Task<string> ListGridsAsync(
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListGrids, new ListGridsRequest(targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, ct: ct);

    [McpServerTool(Name = "read_views", Title = "List Views", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List views with type, scale, level, template, and placed sheet.")]
    public Task<string> ListViewsAsync(
        [Description("FloorPlan|CeilingPlan|ThreeD|Section|Elevation|DraftingView.")] string? viewType = null,
        string? nameContains = null,
        bool includeTemplates = false,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListViews, new ListViewsRequest(viewType, nameContains, includeTemplates, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "read_sheets", Title = "List Sheets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List drawing sheets with number, name, titleblock, and placed views.")]
    public Task<string> ListSheetsAsync(
        string? numberContains = null,
        string? nameContains = null,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListSheets, new ListSheetsRequest(numberContains, nameContains, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "read_links", Title = "List Revit Links", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List linked models with status, path, element count, offset, and rotation.")]
    public Task<string> ListLinksAsync(
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListLinks, new ListLinksRequest(targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), unitSystem, ct: ct);

    [McpServerTool(Name = "read_families_types", Title = "List Families & Types", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List loaded families/types with instance counts and HNP naming compliance.")]
    public Task<string> ListFamiliesTypesAsync(
        string? category = null,
        string? familyName = null,
        string? typeName = null,
        bool onlyUnused = false,
        bool onlyNonCompliantHnp = false,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListFamiliesTypes, new ListFamiliesTypesRequest(category, familyName, typeName, onlyUnused, onlyNonCompliantHnp, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "read_selection", Title = "Get Selection", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Return elements currently selected in Revit.")]
    public Task<string> GetSelectionAsync(CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetSelection, new { }, ct: ct);

    [McpServerTool(Name = "info_set_selection", Title = "Highlight Elements", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Highlight ElementIds in Revit (optional zoom to fit; empty array clears).")]
    public Task<string> SetSelectionAsync(
        long[] elementIds,
        bool zoomToFit = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.SetSelection, new SetSelectionRequest(elementIds ?? [], zoomToFit, targetDocument), ct: ct);

    [McpServerTool(Name = "read_model_summary", Title = "Model Summary", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Compact counts by category, levels, grids, rooms, views, sheets, schedules, links, warnings.")]
    public Task<string> GetModelSummaryAsync(
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetModelSummary, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "read_phases", Title = "List Phases", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List construction phases in chronological order.")]
    public Task<string> GetPhasesAsync(
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetPhases, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "read_worksets", Title = "List Worksets", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List user worksets (or report non-workshared).")]
    public Task<string> GetWorksetsAsync(
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetWorksets, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "read_project_parameters", Title = "List Project Parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List project & shared parameter bindings, GUIDs, kind, and bound categories.")]
    public Task<string> GetProjectParametersAsync(
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.GetProjectParameters, new ProjectInfoRequest(targetDocument), ct: ct);
}
