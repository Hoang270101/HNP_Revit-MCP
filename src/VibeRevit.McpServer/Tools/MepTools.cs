using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class MepTools
{
    private readonly ToolExecutor _exec;

    public MepTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "mep_list_systems", Title = "List MEP Systems & Types", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("List Pipe/Duct/Conduit types, system types, and active Piping/HVAC/Electrical systems.")]
    public Task<string> ListMepSystemsAsync([Description("Target doc.")] string? targetDocument = null, CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListMepSystems, new ListMepSystemsRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "mep_create_pipes", Title = "Create Pipes", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create pipes with diameter, optional slopePercent (e.g. -2%), and auto-connect. Scratch models only.")]
    public Task<string> CreatePipesAsync(
        string level,
        PipeSegmentSpec[] pipes,
        bool useFflBase = false,
        bool autoConnectSequential = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = pipes ?? [];
        var req = new CreatePipesRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mep_create_pipes", CommandNames.CreatePipes, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mep_create_ducts", Title = "Create Ducts", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create round or rectangular HVAC ducts with optional auto-connect. Scratch models only.")]
    public Task<string> CreateDuctsAsync(
        string level,
        DuctSegmentSpec[] ducts,
        bool useFflBase = false,
        bool autoConnectSequential = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = ducts ?? [];
        var req = new CreateDuctsRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mep_create_ducts", CommandNames.CreateDucts, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mep_create_conduits", Title = "Create Conduits", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create electrical conduits with optional auto-connect. Scratch models only.")]
    public Task<string> CreateConduitsAsync(
        string level,
        ConduitSegmentSpec[] conduits,
        bool useFflBase = false,
        bool autoConnectSequential = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = conduits ?? [];
        var req = new CreateConduitsRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mep_create_conduits", CommandNames.CreateConduits, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mep_place_fixtures", Title = "Place MEP Fixtures", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place plumbing/HVAC/electrical/lighting fixtures with FFL offset & rotation. Scratch models only.")]
    public Task<string> PlaceMepFixturesAsync(
        string level,
        MepFixturePlacementSpec[] fixtures,
        bool useFflBase = true,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = fixtures ?? [];
        var req = new PlaceMepFixturesRequest(level, list, useFflBase, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mep_place_fixtures", CommandNames.PlaceMepFixtures, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mep_connect", Title = "Connect MEP Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Connect 2 (or 3 for Tee) MEP elements via Elbow/Tee/Transition/Direct Connect. Scratch models only.")]
    public Task<string> ConnectMepElementsAsync(
        MepConnectionPairSpec[] connections,
        double maxConnectorGapMm = 2000.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = connections ?? [];
        var req = new ConnectMepElementsRequest(list, maxConnectorGapMm, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("mep_connect", CommandNames.ConnectMepElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }
}
