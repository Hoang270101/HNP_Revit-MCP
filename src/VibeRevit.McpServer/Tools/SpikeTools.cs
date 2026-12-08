using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class SpikeTools
{
    private readonly IPipeBridgeClient _bridge;
    private readonly ServerSafetyGate _safety;

    public SpikeTools(IPipeBridgeClient bridge, ServerSafetyGate safety)
    {
        _bridge = bridge;
        _safety = safety;
    }

    [McpServerTool(Name = "ping", Title = "Ping Revit Add-in", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Verify connectivity to the live Autodesk Revit add-in over the named pipe and report Revit version, .NET runtime, active document, and current safety mode.")]
    public async Task<string> PingAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var req = new PipeRequest(Guid.NewGuid().ToString("N")[..8], CommandNames.Ping, TimeoutMs: 15_000, UnitSystem: _safety.Config.DefaultUnitSystem);
        var resp = await _bridge.SendAsync(req, ct).ConfigureAwait(false);

        if (!resp.Ok || resp.Result is null)
        {
            return SerializeError<PingResult>(resp.Error ?? UnknownBridgeError(), sw.ElapsedMilliseconds);
        }

        var data = resp.Result.Value.Deserialize<PingResult>(VibeJson.Options);
        return SerializeOk(data, resp.Warnings, resp.UndoGroup, _safety.Config.DefaultUnitSystem, sw.ElapsedMilliseconds);
    }

    [McpServerTool(Name = "get_session_info", Title = "Get Revit Session Info", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Inspect the active Revit session: Revit version/build, .NET runtime, server vs Revit ribbon access modes, protected-document guard status, open documents, and registered commands.")]
    public async Task<string> GetSessionInfoAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var sessions = _bridge.DiscoverSessions();
        var req = new PipeRequest(Guid.NewGuid().ToString("N")[..8], CommandNames.GetSessionInfo, TimeoutMs: 15_000, UnitSystem: _safety.Config.DefaultUnitSystem);
        var resp = await _bridge.SendAsync(req, ct).ConfigureAwait(false);

        if (!resp.Ok || resp.Result is null)
        {
            return SerializeError<object>(resp.Error ?? UnknownBridgeError(), sw.ElapsedMilliseconds);
        }

        var raw = resp.Result.Value.Deserialize<SessionInfoResult>(VibeJson.Options);
        if (raw is null)
        {
            return SerializeError<object>(UnknownBridgeError(), sw.ElapsedMilliseconds);
        }

        var effectiveMode = DocumentGuard.CombineAccessModes(_safety.Config.MaxAccessMode, raw.AddinAccessMode);
        var combined = raw with
        {
            ServerMaxAccessMode = _safety.Config.MaxAccessMode,
            EffectiveAccessMode = effectiveMode,
            AllowProtectedGeometry = _safety.Config.AllowProtectedGeometry && raw.AllowProtectedGeometry,
            AllowUnsafeScript = _safety.Config.AllowUnsafeScript && raw.AllowUnsafeScript
        };

        var payload = new
        {
            session = combined,
            discoveredSessionCount = sessions.Count,
            discoveredPids = sessions.Select(s => new { s.Pid, s.RevitVersion, s.ActiveDocumentTitle, s.AccessMode }).ToList()
        };

        return SerializeOk(payload, resp.Warnings, resp.UndoGroup, _safety.Config.DefaultUnitSystem, sw.ElapsedMilliseconds);
    }

    [McpServerTool(Name = "revit_select_session", Title = "Select Revit Session", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Select a specific running Revit instance by PID when multiple Revit windows are open.")]
    public string SelectSession(
        [Description("Revit process ID (PID) from get_session_info.")] int pid)
    {
        var sw = Stopwatch.StartNew();
        var sessions = _bridge.DiscoverSessions();
        var match = sessions.FirstOrDefault(s => s.Pid == pid);
        if (match is null)
        {
            var available = sessions.Count == 0
                ? "none"
                : string.Join(", ", sessions.Select(s => $"{s.Pid} ({s.RevitVersion})"));
            return SerializeError<object>(
                new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    $"No active VibeRevit session found for PID {pid}.",
                    Cause: $"Discovered sessions: {available}.",
                    Suggestion: "Call get_session_info or list discovered PIDs and pass a running Revit PID."),
                sw.ElapsedMilliseconds);
        }

        _bridge.SelectSession(pid);
        return SerializeOk(
            new { selectedPid = match.Pid, match.PipeName, match.RevitVersion, match.ActiveDocumentTitle },
            null,
            null,
            _safety.Config.DefaultUnitSystem,
            sw.ElapsedMilliseconds);
    }

    [McpServerTool(Name = "get_project_info", Title = "Get Revit Project Info", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read Project Information, Project Base Point, Survey Point, length units, Revit link count, protection status, and sorted levels for the active or specified document.")]
    public async Task<string> GetProjectInfoAsync(
        [Description("Optional document title or filename (defaults to active Revit document).")] string? targetDocument = null,
        [Description("Output length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        string resolvedUnit;
        try
        {
            resolvedUnit = UnitConverter.ToShortCode(UnitConverter.ParseLengthUnit(unitSystem ?? _safety.Config.DefaultUnitSystem));
        }
        catch (ArgumentException ex)
        {
            return SerializeError<ProjectInfoResult>(
                new StructuredError(ErrorCodes.InvalidArguments, ex.Message, Suggestion: "Use one of: mm, cm, m, ft, in."),
                sw.ElapsedMilliseconds);
        }

        var payload = new ProjectInfoRequest(targetDocument, resolvedUnit);
        var req = new PipeRequest(
            Guid.NewGuid().ToString("N")[..8],
            CommandNames.GetProjectInfo,
            JsonSerializer.SerializeToElement(payload, VibeJson.Options),
            TimeoutMs: 30_000,
            UnitSystem: resolvedUnit);

        var resp = await _bridge.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.Ok || resp.Result is null)
        {
            return SerializeError<ProjectInfoResult>(resp.Error ?? UnknownBridgeError(), sw.ElapsedMilliseconds, resolvedUnit);
        }

        var data = resp.Result.Value.Deserialize<ProjectInfoResult>(VibeJson.Options);
        return SerializeOk(data, resp.Warnings, resp.UndoGroup, resolvedUnit, sw.ElapsedMilliseconds);
    }

    [McpServerTool(Name = "create_wall", Title = "Create Wall", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a single straight Revit wall on a level (scratch models only unless production override is enabled). Runs inside a single 'MCP: create_wall' undo group with warning suppression and optional dryRun rollback.")]
    public async Task<string> CreateWallAsync(
        [Description("Start X coordinate in unitSystem (default mm, site coords from Grid 1-A).")] double startX,
        [Description("Start Y coordinate in unitSystem (default mm, +Y North).")] double startY,
        [Description("End X coordinate in unitSystem (default mm).")] double endX,
        [Description("End Y coordinate in unitSystem (default mm).")] double endY,
        [Description("Host level name (e.g., '1F', '2F', '3F', 'Yard').")] string level,
        [Description("Unconnected wall height in unitSystem (default 3000 mm).")] double height = 3000.0,
        [Description("Base offset above the host level in unitSystem (default 0).")] double baseOffset = 0.0,
        [Description("If true, adds the House Plan 5 SSL->FFL finish allowance (h_fin) for the named level onto baseOffset.")] bool useFflBase = false,
        [Description("Optional Basic WallType name (exact or partial match; defaults to document default wall type).")] string? wallType = null,
        [Description("Whether the wall is structural (default false).")] bool structural = false,
        [Description("Optional location line: WallCenterline, CoreCenterline, FinishFaceExterior, FinishFaceInterior, CoreExterior, CoreInterior.")] string? locationLine = null,
        [Description("Optional target document title/filename (defaults to active document).")] string? targetDocument = null,
        [Description("If true, executes inside Revit and rolls back the TransactionGroup for an exact preview without modifying the model.")] bool dryRun = false,
        [Description("Length unit for inputs and response: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        string resolvedUnit;
        try
        {
            resolvedUnit = UnitConverter.ToShortCode(UnitConverter.ParseLengthUnit(unitSystem ?? _safety.Config.DefaultUnitSystem));
        }
        catch (ArgumentException ex)
        {
            return SerializeError<CreateWallResult>(
                new StructuredError(ErrorCodes.InvalidArguments, ex.Message, Suggestion: "Use one of: mm, cm, m, ft, in."),
                sw.ElapsedMilliseconds);
        }

        var reqPayload = new CreateWallRequest(
            new Point2D(startX, startY),
            new Point2D(endX, endY),
            level,
            height,
            baseOffset,
            useFflBase,
            wallType,
            structural,
            locationLine,
            targetDocument,
            dryRun,
            resolvedUnit);

        var liveSession = _bridge.GetActiveSession();
        var gateError = _safety.PreCheck(
            "create_wall",
            WriteTier.GeometryNew,
            targetDocument,
            liveSession,
            dryRun: dryRun,
            affectedCount: 1);

        if (gateError is not null)
        {
            _safety.LogOperation("create_wall", WriteTier.GeometryNew, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, null, ok: false, gateError, reqPayload, sw.ElapsedMilliseconds);
            return SerializeError<CreateWallResult>(gateError, sw.ElapsedMilliseconds, resolvedUnit);
        }

        var pipeReq = new PipeRequest(
            Guid.NewGuid().ToString("N")[..8],
            CommandNames.CreateWall,
            JsonSerializer.SerializeToElement(reqPayload, VibeJson.Options),
            TimeoutMs: 60_000,
            UnitSystem: resolvedUnit,
            DryRun: dryRun);

        var resp = await _bridge.SendAsync(pipeReq, ct).ConfigureAwait(false);
        if (!resp.Ok || resp.Result is null)
        {
            var err = resp.Error ?? UnknownBridgeError();
            _safety.LogOperation("create_wall", WriteTier.GeometryNew, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, resp.UndoGroup, ok: false, err, reqPayload, sw.ElapsedMilliseconds);
            return SerializeError<CreateWallResult>(err, sw.ElapsedMilliseconds, resolvedUnit);
        }

        var data = resp.Result.Value.Deserialize<CreateWallResult>(VibeJson.Options);
        _safety.LogOperation("create_wall", WriteTier.GeometryNew, dryRun, data?.DocumentTitle, resp.UndoGroup, ok: true, null, reqPayload, sw.ElapsedMilliseconds);
        return SerializeOk(data, resp.Warnings, resp.UndoGroup, resolvedUnit, sw.ElapsedMilliseconds);
    }

    [McpServerTool(Name = "undo_last_mcp_group", Title = "Undo Last MCP Group", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Posts Revit's native Undo command for the most recent committed 'MCP: <operation>' undo group on the active document.")]
    public async Task<string> UndoLastMcpGroupAsync(
        [Description("Optional target document title (must match active document).")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var liveSession = _bridge.GetActiveSession();
        var gateError = _safety.PreCheck(
            "undo_last_mcp_group",
            WriteTier.InfoWrite,
            targetDocument,
            liveSession,
            dryRun: false,
            affectedCount: 1);

        if (gateError is not null)
        {
            _safety.LogOperation("undo_last_mcp_group", WriteTier.InfoWrite, false, targetDocument ?? liveSession?.ActiveDocumentTitle, null, ok: false, gateError, new { targetDocument }, sw.ElapsedMilliseconds);
            return SerializeError<UndoLastGroupResult>(gateError, sw.ElapsedMilliseconds);
        }

        var payload = new UndoLastGroupRequest(targetDocument);
        var pipeReq = new PipeRequest(
            Guid.NewGuid().ToString("N")[..8],
            CommandNames.UndoLastMcpGroup,
            JsonSerializer.SerializeToElement(payload, VibeJson.Options),
            TimeoutMs: 20_000,
            UnitSystem: _safety.Config.DefaultUnitSystem);

        var resp = await _bridge.SendAsync(pipeReq, ct).ConfigureAwait(false);
        if (!resp.Ok || resp.Result is null)
        {
            var err = resp.Error ?? UnknownBridgeError();
            _safety.LogOperation("undo_last_mcp_group", WriteTier.InfoWrite, false, targetDocument ?? liveSession?.ActiveDocumentTitle, resp.UndoGroup, ok: false, err, payload, sw.ElapsedMilliseconds);
            return SerializeError<UndoLastGroupResult>(err, sw.ElapsedMilliseconds);
        }

        var data = resp.Result.Value.Deserialize<UndoLastGroupResult>(VibeJson.Options);
        _safety.LogOperation("undo_last_mcp_group", WriteTier.InfoWrite, false, data?.LastUndoDocument, data?.LastMcpUndoGroup, ok: true, null, payload, sw.ElapsedMilliseconds);
        return SerializeOk(data, resp.Warnings, resp.UndoGroup, _safety.Config.DefaultUnitSystem, sw.ElapsedMilliseconds);
    }

    private static string SerializeOk<T>(
        T? data,
        IReadOnlyList<string>? warnings,
        string? undoGroup,
        string units,
        long elapsedMs)
    {
        var env = new ToolEnvelope<T>(
            Ok: true,
            Data: data,
            Warnings: warnings is { Count: > 0 } ? warnings : null,
            UndoGroup: undoGroup,
            Units: units,
            ElapsedMs: elapsedMs);
        return JsonSerializer.Serialize(env, VibeJson.Options);
    }

    private static string SerializeError<T>(StructuredError error, long elapsedMs, string units = "mm")
    {
        var env = new ToolEnvelope<T>(
            Ok: false,
            Error: error,
            Units: units,
            ElapsedMs: elapsedMs);
        return JsonSerializer.Serialize(env, VibeJson.Options);
    }

    private static StructuredError UnknownBridgeError() => new(
        ErrorCodes.BridgeUnavailable,
        "Revit add-in returned an empty or malformed response.",
        Suggestion: "Check Revit status on the 'Vibe MCP' ribbon and retry.");
}
