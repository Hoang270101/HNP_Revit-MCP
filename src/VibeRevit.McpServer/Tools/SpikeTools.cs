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

    [McpServerTool(Name = "core_ping", Title = "Ping Revit", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Verify Revit named-pipe connection, version, runtime, active doc, and safety mode.")]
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

    [McpServerTool(Name = "core_session_info", Title = "Session Info", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Inspect Revit version, server vs ribbon modes, protected-doc guard, open docs, and PIDs.")]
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

    [McpServerTool(Name = "core_select_session", Title = "Select Revit PID", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Target a specific Revit instance by PID when multiple Revit windows are open.")]
    public string SelectSession(
        [Description("Revit PID from core_session_info.")] int pid)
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
                    Suggestion: "Call core_session_info and pass a running Revit PID."),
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

    [McpServerTool(Name = "core_project_info", Title = "Project Info", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read Project Info, Base/Survey Points, units, links, protection flag, and sorted levels.")]
    public async Task<string> GetProjectInfoAsync(
        [Description("Target doc (default active).")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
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
                new StructuredError(ErrorCodes.InvalidArguments, ex.Message, Suggestion: "Use mm, cm, m, ft, or in."),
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

    // Legacy Phase 0 spike method retained for integration tests; superseded in MCP catalog by mod_create_walls.
    public async Task<string> CreateWallAsync(
        double startX,
        double startY,
        double endX,
        double endY,
        string level,
        double height = 3000.0,
        double baseOffset = 0.0,
        bool useFflBase = false,
        string? wallType = null,
        bool structural = false,
        string? locationLine = null,
        string? targetDocument = null,
        bool dryRun = false,
        string? unitSystem = null,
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
                new StructuredError(ErrorCodes.InvalidArguments, ex.Message, Suggestion: "Use mm, cm, m, ft, or in."),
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

    [McpServerTool(Name = "core_undo", Title = "Undo Last MCP Group", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Post Revit Undo for the latest committed 'MCP: <op>' undo group on the active doc.")]
    public async Task<string> UndoLastMcpGroupAsync(
        [Description("Active doc title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var liveSession = _bridge.GetActiveSession();
        var gateError = _safety.PreCheck(
            "core_undo",
            WriteTier.InfoWrite,
            targetDocument,
            liveSession,
            dryRun: false,
            affectedCount: 1);

        if (gateError is not null)
        {
            _safety.LogOperation("core_undo", WriteTier.InfoWrite, false, targetDocument ?? liveSession?.ActiveDocumentTitle, null, ok: false, gateError, new { targetDocument }, sw.ElapsedMilliseconds);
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
            _safety.LogOperation("core_undo", WriteTier.InfoWrite, false, targetDocument ?? liveSession?.ActiveDocumentTitle, resp.UndoGroup, ok: false, err, payload, sw.ElapsedMilliseconds);
            return SerializeError<UndoLastGroupResult>(err, sw.ElapsedMilliseconds);
        }

        var data = resp.Result.Value.Deserialize<UndoLastGroupResult>(VibeJson.Options);
        _safety.LogOperation("core_undo", WriteTier.InfoWrite, false, data?.LastUndoDocument, data?.LastMcpUndoGroup, ok: true, null, payload, sw.ElapsedMilliseconds);
        return SerializeOk(data, resp.Warnings, resp.UndoGroup, _safety.Config.DefaultUnitSystem, sw.ElapsedMilliseconds);
    }

    private static string SerializeOk<T>(T? data, IReadOnlyList<string>? warnings, string? undoGroup, string units, long elapsedMs)
        => JsonSerializer.Serialize(new ToolEnvelope<T>(true, data, null, null, warnings is { Count: > 0 } ? warnings : null, undoGroup, units, elapsedMs), VibeJson.Options);

    private static string SerializeError<T>(StructuredError error, long elapsedMs, string units = "mm")
        => JsonSerializer.Serialize(new ToolEnvelope<T>(false, default, error, null, null, null, units, elapsedMs), VibeJson.Options);

    private static StructuredError UnknownBridgeError() => new(
        ErrorCodes.BridgeUnavailable,
        "Revit add-in returned an empty or malformed response.",
        Suggestion: "Check Revit 'Vibe MCP' ribbon and retry.");
}
