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

    [McpServerTool(Name = "list_mep_systems", Title = "List MEP Systems & Curve Types", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Inspect available PipeType, PipingSystemType, DuctType, MechanicalSystemType, ConduitType, and active Piping/HVAC/Electrical systems in a Revit model. Call before create_pipes/create_ducts/create_conduits.")]
    public Task<string> ListMepSystemsAsync(
        [Description("Optional target open document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ListMepSystemsRequest(targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ListMepSystems, req, ct: ct);
    }

    [McpServerTool(Name = "create_pipes", Title = "Create Plumbing Pipes", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create plumbing pipes (with optional slopePercent e.g. -2.0 for TCVN 4474 sanitary drains, diameter, PipeType, PipingSystemType, VH_Key, and optional autoConnectSequential elbows). Hard-blocked on protected production models.")]
    public Task<string> CreatePipesAsync(
        [Description("Reference level name (e.g., '1F', '2F').")] string level,
        [Description("Pipe segment specs (start, end relative Z above level in unitSystem, diameter, optional pipeTypeName, systemTypeName, slopePercent, vhKey).")] PipeSegmentSpec[] pipes,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin to start/end Z (default false).")] bool useFflBase = false,
        [Description("Automatically insert elbows/transitions between consecutive segments (default false).")] bool autoConnectSequential = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = pipes ?? [];
        var req = new CreatePipesRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_pipes", CommandNames.CreatePipes, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_ducts", Title = "Create HVAC Ducts", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create round or rectangular HVAC ducts (diameter OR width + height, DuctType, MechanicalSystemType, VH_Key, optional autoConnectSequential elbows). Hard-blocked on protected production models.")]
    public Task<string> CreateDuctsAsync(
        [Description("Reference level name (e.g., '1F', '2F').")] string level,
        [Description("Duct segment specs (start, end relative Z above level, diameter or width/height, optional ductTypeName, systemTypeName, vhKey).")] DuctSegmentSpec[] ducts,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin (default false).")] bool useFflBase = false,
        [Description("Automatically insert elbows/transitions between consecutive segments (default false).")] bool autoConnectSequential = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = ducts ?? [];
        var req = new CreateDuctsRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_ducts", CommandNames.CreateDucts, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "create_conduits", Title = "Create Electrical Conduits", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create electrical conduits (diameter, ConduitType, VH_Key, optional autoConnectSequential bends). Hard-blocked on protected production models.")]
    public Task<string> CreateConduitsAsync(
        [Description("Reference level name (e.g., '1F', '2F').")] string level,
        [Description("Conduit segment specs (start, end relative Z above level, diameter, optional conduitTypeName, vhKey).")] ConduitSegmentSpec[] conduits,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin (default false).")] bool useFflBase = false,
        [Description("Automatically insert elbows between consecutive segments (default false).")] bool autoConnectSequential = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = conduits ?? [];
        var req = new CreateConduitsRequest(level, list, useFflBase, autoConnectSequential, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_conduits", CommandNames.CreateConduits, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "place_mep_fixtures", Title = "Place MEP Fixtures & Equipment", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-place MEP fixtures and equipment (PlumbingFixtures, MechanicalEquipment, ElectricalEquipment, ElectricalFixtures, LightingFixtures, AirTerminals) on a level with FFL offset, rotation, Mark, and VH_Key. Hard-blocked on protected production models.")]
    public Task<string> PlaceMepFixturesAsync(
        [Description("Host level name (e.g., '1F', '2F').")] string level,
        [Description("Fixture specs (point, category, familyName, typeName, elevationOffset, rotationDeg, mark, vhKey).")] MepFixturePlacementSpec[] fixtures,
        [Description("Add House Plan 5 SSL->FFL finish offset h_fin (default true).")] bool useFflBase = true,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = fixtures ?? [];
        var req = new PlaceMepFixturesRequest(level, list, useFflBase, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("place_mep_fixtures", CommandNames.PlaceMepFixtures, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "connect_mep_elements", Title = "Connect MEP Elements (Elbow / Tee / Transition)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Connect two (or three for Tee) MEP pipes, ducts, conduits, or fixtures at their closest unconnected same-domain connectors via Elbow, Tee, Transition, or Direct Connect. Hard-blocked on protected production models.")]
    public Task<string> ConnectMepElementsAsync(
        [Description("List of connection pairs (elementId1, elementId2, optional elementId3 for Tee, mode='Auto|Elbow|Transition|Connect').")] MepConnectionPairSpec[] connections,
        [Description("Maximum allowed distance between connectors in mm (default 2000).")] double maxConnectorGapMm = 2000.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = connections ?? [];
        var req = new ConnectMepElementsRequest(list, maxConnectorGapMm, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("connect_mep_elements", CommandNames.ConnectMepElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }
}
