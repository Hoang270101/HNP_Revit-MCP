using System.Diagnostics;
using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;

namespace VibeRevit.McpServer.Tools;

public sealed class ToolExecutor
{
    public IPipeBridgeClient Bridge { get; }
    public ServerSafetyGate Safety { get; }

    public ToolExecutor(IPipeBridgeClient bridge, ServerSafetyGate safety)
    {
        Bridge = bridge;
        Safety = safety;
    }

    public async Task<string> ExecuteReadAsync<TReq>(
        string method,
        TReq requestPayload,
        string? unitSystem = null,
        int timeoutMs = 60_000,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (!TryResolveUnit(unitSystem, out var resolvedUnit, out var unitErr))
        {
            return SerializeError(unitErr!, sw.ElapsedMilliseconds);
        }

        var pipeReq = new PipeRequest(
            Guid.NewGuid().ToString("N")[..8],
            method,
            JsonSerializer.SerializeToElement(requestPayload, VibeJson.Options),
            TimeoutMs: timeoutMs,
            UnitSystem: resolvedUnit);

        var resp = await Bridge.SendAsync(pipeReq, ct).ConfigureAwait(false);
        if (!resp.Ok)
        {
            return SerializeError(resp.Error ?? UnknownBridgeError(), sw.ElapsedMilliseconds, resolvedUnit);
        }

        return SerializeRawOk(resp.Result, resp.Warnings, resp.UndoGroup, resolvedUnit, sw.ElapsedMilliseconds);
    }

    public async Task<string> ExecuteWriteAsync<TReq>(
        string toolName,
        string method,
        WriteTier tier,
        TReq requestPayload,
        string? targetDocument,
        bool dryRun,
        int affectedCount = 1,
        string? confirmToken = null,
        string? unitSystem = null,
        int timeoutMs = 90_000,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        if (!TryResolveUnit(unitSystem, out var resolvedUnit, out var unitErr))
        {
            return SerializeError(unitErr!, sw.ElapsedMilliseconds);
        }

        var canonicalArgs = BuildStableArgsJson(requestPayload);
        var liveSession = Bridge.GetActiveSession();
        var gateErr = Safety.PreCheck(
            toolName,
            tier,
            targetDocument,
            liveSession,
            dryRun: dryRun,
            affectedCount: affectedCount,
            confirmToken: confirmToken,
            canonicalArgsJson: canonicalArgs);

        if (gateErr is not null)
        {
            Safety.LogOperation(toolName, tier, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, null, false, gateErr, requestPayload, sw.ElapsedMilliseconds);
            return SerializeError(gateErr, sw.ElapsedMilliseconds, resolvedUnit);
        }

        var pipeReq = new PipeRequest(
            Guid.NewGuid().ToString("N")[..8],
            method,
            JsonSerializer.SerializeToElement(requestPayload, VibeJson.Options),
            TimeoutMs: timeoutMs,
            UnitSystem: resolvedUnit,
            DryRun: dryRun,
            ConfirmToken: confirmToken);

        var resp = await Bridge.SendAsync(pipeReq, ct).ConfigureAwait(false);
        if (!resp.Ok)
        {
            var err = resp.Error ?? UnknownBridgeError();
            Safety.LogOperation(toolName, tier, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, resp.UndoGroup, false, err, requestPayload, sw.ElapsedMilliseconds);
            return SerializeError(err, sw.ElapsedMilliseconds, resolvedUnit);
        }

        string? issuedToken = null;
        if (dryRun && affectedCount > Safety.Config.DestructiveElementThreshold)
        {
            var docTitle = ExtractDocTitle(resp.Result) ?? targetDocument ?? liveSession?.ActiveDocumentTitle ?? "(unknown)";
            issuedToken = Safety.Tokens.Issue(toolName, docTitle, ConfirmationTokenService.HashArgs(canonicalArgs));
        }

        Safety.LogOperation(toolName, tier, dryRun, ExtractDocTitle(resp.Result) ?? targetDocument, resp.UndoGroup, true, null, requestPayload, sw.ElapsedMilliseconds);

        if (issuedToken is not null && resp.Result.HasValue)
        {
            var wrapped = new { preview = resp.Result.Value, confirmToken = issuedToken };
            return JsonSerializer.Serialize(
                new ToolEnvelope<object>(true, wrapped, null, null, resp.Warnings is { Count: > 0 } ? resp.Warnings : null, resp.UndoGroup, resolvedUnit, sw.ElapsedMilliseconds),
                VibeJson.Options);
        }

        return SerializeRawOk(resp.Result, resp.Warnings, resp.UndoGroup, resolvedUnit, sw.ElapsedMilliseconds);
    }

    private static string BuildStableArgsJson<TReq>(TReq requestPayload)
    {
        var node = JsonSerializer.SerializeToNode(requestPayload, VibeJson.Options);
        if (node is System.Text.Json.Nodes.JsonObject obj)
        {
            obj.Remove("dryRun");
            obj.Remove("confirmToken");
            return obj.ToJsonString(VibeJson.Options);
        }
        return JsonSerializer.Serialize(requestPayload, VibeJson.Options);
    }

    public bool TryResolveUnit(string? unitSystem, out string resolved, out StructuredError? error)
    {
        try
        {
            resolved = UnitConverter.ToShortCode(UnitConverter.ParseLengthUnit(unitSystem ?? Safety.Config.DefaultUnitSystem));
            error = null;
            return true;
        }
        catch (ArgumentException ex)
        {
            resolved = Safety.Config.DefaultUnitSystem;
            error = new StructuredError(ErrorCodes.InvalidArguments, ex.Message, Suggestion: "Use one of: mm, cm, m, ft, in.");
            return false;
        }
    }

    private static string? ExtractDocTitle(JsonElement? result)
    {
        if (result.HasValue && result.Value.ValueKind == JsonValueKind.Object &&
            result.Value.TryGetProperty("documentTitle", out var dt) && dt.ValueKind == JsonValueKind.String)
        {
            return dt.GetString();
        }
        return null;
    }

    private static string SerializeRawOk(
        JsonElement? data,
        IReadOnlyList<string>? warnings,
        string? undoGroup,
        string units,
        long elapsedMs)
    {
        var env = new ToolEnvelope<JsonElement?>(
            Ok: true,
            Data: data,
            Warnings: warnings is { Count: > 0 } ? warnings : null,
            UndoGroup: undoGroup,
            Units: units,
            ElapsedMs: elapsedMs);
        return JsonSerializer.Serialize(env, VibeJson.Options);
    }

    private static string SerializeError(StructuredError error, long elapsedMs, string units = "mm")
    {
        var env = new ToolEnvelope<object>(Ok: false, Error: error, Units: units, ElapsedMs: elapsedMs);
        return JsonSerializer.Serialize(env, VibeJson.Options);
    }

    private static StructuredError UnknownBridgeError() => new(
        ErrorCodes.BridgeUnavailable,
        "Revit add-in returned an empty or malformed response.",
        Suggestion: "Check Revit status on the 'Vibe MCP' ribbon and retry.");
}
