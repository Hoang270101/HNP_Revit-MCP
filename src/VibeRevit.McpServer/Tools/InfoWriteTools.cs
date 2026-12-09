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

    [McpServerTool(Name = "read_parameters", Title = "Read Parameters", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read instance (+ optional type) parameters for elementIds or vhKey.")]
    public Task<string> GetParametersAsync(
        long[]? elementIds = null,
        string? vhKey = null,
        string[]? parameterNames = null,
        bool includeTypeParameters = false,
        bool includeReadOnly = true,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new GetParametersRequest(
            elementIds, vhKey, parameterNames, includeTypeParameters, includeReadOnly,
            targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.GetParameters, req, unitSystem, ct: ct);
    }

    [McpServerTool(Name = "info_set_parameters", Title = "Set Parameters (Batch)", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Batch-set instance/type params by elementId/uniqueId/vhKey (InfoWrite; >20 requires confirmToken).")]
    public Task<string> SetParametersAsync(
        ParameterAssignment[] assignments,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = assignments ?? [];
        var req = new SetParametersRequest(list, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync(
            "info_set_parameters", CommandNames.SetParameters, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "info_ensure_shared_params", Title = "Ensure VH_* Shared Params", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Bind missing VH_* shared parameters from shared_parameters.txt preserving GUIDs (InfoWrite).")]
    public Task<string> EnsureSharedParametersAsync(
        string? sharedParametersFile = null,
        string[]? categories = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new EnsureSharedParametersRequest(sharedParametersFile, categories, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "info_ensure_shared_params", CommandNames.EnsureSharedParameters, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "info_apply_param_table", Title = "Apply Parameter Table", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Bulk-apply table rows keyed by vhKey|mark|roomNumber|elementId|uniqueId (InfoWrite; >20 confirmToken).")]
    public Task<string> ApplyParameterTableAsync(
        [Description("vhKey|mark|roomNumber|elementId|uniqueId.")] string matchBy,
        ParameterTableRow[] rows,
        string? category = null,
        bool setOnType = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = rows ?? [];
        var req = new ApplyParameterTableRequest(matchBy, category, list, setOnType, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync(
            "info_apply_param_table", CommandNames.ApplyParameterTable, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "read_materials", Title = "List Materials", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List materials with class, RGB/HEX, transparency, cost, VH_MatId, and thermal properties.")]
    public Task<string> ListMaterialsAsync(
        string? nameContains = null,
        string? materialClass = null,
        bool includeThermal = true,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListMaterials, new ListMaterialsRequest(nameContains, materialClass, includeThermal, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "info_upsert_materials", Title = "Upsert Materials", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Create or update materials (e.g., MAT-01..14) with HEX color, transparency, class, cost (InfoWrite).")]
    public Task<string> UpsertMaterialsAsync(
        MaterialUpsertSpec[] materials,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = materials ?? [];
        var req = new UpsertMaterialsRequest(list, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "info_upsert_materials", CommandNames.UpsertMaterials, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }

    [McpServerTool(Name = "info_apply_finishes", Title = "Apply Room Finishes", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Set Room Floor/Wall/Ceiling/Base Finish + VH_* finish metadata by ID/Number/VH_RoomId (InfoWrite).")]
    public Task<string> ApplyFinishesAsync(
        RoomFinishSpec[] finishes,
        bool alsoSetVhParameters = true,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = finishes ?? [];
        var req = new ApplyFinishesRequest(list, alsoSetVhParameters, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "info_apply_finishes", CommandNames.ApplyFinishes, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }
}
