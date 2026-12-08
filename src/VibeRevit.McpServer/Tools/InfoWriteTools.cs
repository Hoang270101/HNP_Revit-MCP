using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class InfoWriteTools
{
    private readonly ToolExecutor _exec;

    public InfoWriteTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "get_parameters", Title = "Get Element Parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read all or specific instance (and optional type) parameters for one or more elements by elementIds or vhKey.")]
    public Task<string> GetParametersAsync(
        [Description("64-bit ElementIds to inspect.")] long[]? elementIds = null,
        [Description("Alternative lookup by exact VH_Key.")] string? vhKey = null,
        [Description("Optional list of specific parameter names to return (omit to return all).")] string[]? parameterNames = null,
        [Description("Include type parameters as well as instance parameters (default false).")] bool includeTypeParameters = false,
        [Description("Include read-only parameters (default true).")] bool includeReadOnly = true,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new GetParametersRequest(
            elementIds, vhKey, parameterNames, includeTypeParameters, includeReadOnly,
            targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.GetParameters, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "set_parameters", Title = "Set Element Parameters (Batch)", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Batch-set instance or type parameters by elementId, uniqueId, or vhKey inside one 'MCP: set_parameters' undo group. Requires InfoWrite mode; permitted on both production and scratch models. Bulk edits (>20 assignments) require a confirmToken from dryRun=true.")]
    public Task<string> SetParametersAsync(
        [Description("List of parameter assignments: each specifies elementId/uniqueId/vhKey, parameterName, value, and optional setOnType.")] ParameterAssignment[] assignments,
        [Description("If true, validates inside Revit and rolls back for exact preview (also issues confirmToken for bulk edits).")] bool dryRun = false,
        [Description("Confirmation token returned by dryRun=true when modifying more than 20 assignments.")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit for numeric length parameters: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = assignments ?? [];
        var req = new SetParametersRequest(list, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync(
            "set_parameters", CommandNames.SetParameters, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "ensure_shared_parameters", Title = "Ensure VH_* Shared Parameters", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Load shared_parameters.txt (preserving House Plan 5 VH_* GUIDs) and bind any missing shared parameters to model categories. Requires InfoWrite mode.")]
    public Task<string> EnsureSharedParametersAsync(
        [Description("Optional path to shared_parameters.txt (defaults to project profile's config/shared_parameters.txt).")] string? sharedParametersFile = null,
        [Description("Optional list of categories to bind (defaults to standard STR/ARCH/MEP/Room/Material/View/Sheet categories).")] string[]? categories = null,
        [Description("If true, runs inside Revit and rolls back to preview bindings.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new EnsureSharedParametersRequest(sharedParametersFile, categories, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "ensure_shared_parameters", CommandNames.EnsureSharedParameters, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "apply_parameter_table", Title = "Apply Parameter Table", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Bulk-apply a table of parameter updates keyed by elementId, uniqueId, vhKey, mark, or roomNumber (designed for Excel/schedule bidirectional sync). Requires InfoWrite mode.")]
    public Task<string> ApplyParameterTableAsync(
        [Description("How row keys match Revit elements: 'vhKey', 'mark', 'roomNumber', 'elementId', or 'uniqueId'.")] string matchBy,
        [Description("Rows to apply, each with key and dictionary of parameterName -> value.")] ParameterTableRow[] rows,
        [Description("Optional category scope to narrow mark/vhKey matching (e.g., 'Doors', 'Windows', 'Rooms').")] string? category = null,
        [Description("If true, sets parameters on the element's ElementType instead of the instance.")] bool setOnType = false,
        [Description("If true, previews changes and rolls back (issues confirmToken for bulk tables).")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk tables (>20 rows).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit for numeric length parameters: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = rows ?? [];
        var req = new ApplyParameterTableRequest(matchBy, category, list, setOnType, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync(
            "apply_parameter_table", CommandNames.ApplyParameterTable, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "list_materials", Title = "List Materials", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List Revit materials with class, RGB/HEX color, transparency, shininess, smoothness, description, cost, VH_MatId, appearance asset flag, and thermal properties.")]
    public Task<string> ListMaterialsAsync(
        [Description("Optional material name substring filter.")] string? nameContains = null,
        [Description("Optional MaterialClass substring filter (e.g., 'Concrete', 'Wood', 'Paint', 'Ceramic').")] string? materialClass = null,
        [Description("Include thermal asset properties (default true).")] bool includeThermal = true,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ListMaterialsRequest(nameContains, materialClass, includeThermal, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ListMaterials, req, ct: ct);
    }

    [McpServerTool(Name = "upsert_materials", Title = "Create or Update Materials", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Create or update Revit materials (e.g., House Plan 5 MAT-01..MAT-14) with HEX color, transparency, class, description, mark, cost, and VH_MatId. Requires InfoWrite mode.")]
    public Task<string> UpsertMaterialsAsync(
        [Description("List of material specs to create or update by Name.")] MaterialUpsertSpec[] materials,
        [Description("If true, previews create/update outcomes and rolls back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = materials ?? [];
        var req = new UpsertMaterialsRequest(list, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "upsert_materials", CommandNames.UpsertMaterials, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }

    [McpServerTool(Name = "apply_finishes", Title = "Apply Room Finishes", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Update Room finish metadata (Floor/Wall/Ceiling/Base Finish plus optional VH_Finish* and VH_TargetArea) matched by roomElementId, roomNumber, or vhRoomId. Non-destructive InfoWrite allowed on production models.")]
    public Task<string> ApplyFinishesAsync(
        [Description("List of room finish specs.")] RoomFinishSpec[] finishes,
        [Description("Also populate VH_FinishFloor/Wall/Ceiling, VH_RoomId, and VH_TargetArea if bound (default true).")] bool alsoSetVhParameters = true,
        [Description("If true, previews room finish updates and rolls back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = finishes ?? [];
        var req = new ApplyFinishesRequest(list, alsoSetVhParameters, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "apply_finishes", CommandNames.ApplyFinishes, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }
}
