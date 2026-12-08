using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;

namespace VibeRevit.McpServer.Safety;

public sealed record ServerSafetyConfig(
    AccessMode MaxAccessMode,
    bool AllowProtectedGeometry,
    bool AllowUnsafeScript,
    int DestructiveElementThreshold = 20,
    string DefaultUnitSystem = "mm")
{
    public static ServerSafetyConfig FromEnvironment(ProjectProfile profile)
    {
        var maxMode = DocumentGuard.ParseAccessMode(
            Environment.GetEnvironmentVariable("VIBE_REVIT_MAX_MODE"),
            AccessMode.ReadOnly);

        var allowProtected = IsTruthy(Environment.GetEnvironmentVariable("VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY"));
        var allowScript = IsTruthy(Environment.GetEnvironmentVariable("VIBE_REVIT_ALLOW_SCRIPT"));

        var threshold = 20;
        if (int.TryParse(Environment.GetEnvironmentVariable("VIBE_REVIT_CONFIRM_THRESHOLD"), out var parsed) && parsed > 0)
        {
            threshold = parsed;
        }

        var unit = Environment.GetEnvironmentVariable("VIBE_REVIT_UNITS") ?? profile.DefaultUnitSystem;
        return new ServerSafetyConfig(maxMode, allowProtected, allowScript, threshold, unit);
    }

    private static bool IsTruthy(string? value)
        => string.Equals(value?.Trim(), "1", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Server-side safety gate: enforces VIBE_REVIT_MAX_MODE, protected-document guard (before even hitting Revit),
/// confirmation tokens for destructive/bulk writes, and JSONL operation logging.
/// Note: Revit add-in enforces the same DocumentGuard + ribbon AccessMode independently (defense in depth).
/// </summary>
public sealed class ServerSafetyGate
{
    public ServerSafetyConfig Config { get; }
    public ProjectProfile Profile { get; }
    public DocumentGuard DocumentGuard { get; }
    public ConfirmationTokenService Tokens { get; }
    public OperationLogger Logger { get; }

    public ServerSafetyGate(
        ServerSafetyConfig config,
        ProjectProfile profile,
        ConfirmationTokenService tokens,
        OperationLogger logger)
    {
        Config = config;
        Profile = profile;
        DocumentGuard = new DocumentGuard(profile.ProtectedDocuments);
        Tokens = tokens;
        Logger = logger;
    }

    public StructuredError? PreCheck(
        string toolName,
        WriteTier tier,
        string? targetDocument,
        PipeSessionRecord? liveSession,
        bool dryRun = false,
        int affectedCount = 1,
        string? confirmToken = null,
        string? canonicalArgsJson = null)
    {
        if (tier == WriteTier.Read)
        {
            return null;
        }

        var addinMode = liveSession?.AccessMode ?? AccessMode.ReadOnly;
        var effectiveMode = DocumentGuard.CombineAccessModes(Config.MaxAccessMode, addinMode);
        var effectiveAllowProtected = Config.AllowProtectedGeometry && (liveSession?.AllowProtectedGeometry ?? false);
        var effectiveAllowScript = Config.AllowUnsafeScript && (liveSession?.AllowUnsafeScript ?? false);

        // Determine document title/path from targetDocument or active session document.
        var (docTitle, docPath) = ResolveKnownDocument(targetDocument, liveSession);

        // First check server-side cap explicitly so the user gets an exact explanation if VIBE_REVIT_MAX_MODE is the blocker.
        if (Config.MaxAccessMode == AccessMode.ReadOnly)
        {
            return new StructuredError(
                ErrorCodes.ReadOnlyMode,
                $"Tool '{toolName}' requires {tier}, but the MCP server is running in ReadOnly mode (default).",
                Cause: "VIBE_REVIT_MAX_MODE is not enabled (current server max = ReadOnly).",
                Suggestion: "Set VIBE_REVIT_MAX_MODE=info (for InfoWrite) or VIBE_REVIT_MAX_MODE=full (for Geometry writes) in your MCP client config, AND switch the Revit 'Vibe MCP' ribbon mode.");
        }

        if (tier is WriteTier.GeometryNew or WriteTier.GeometryModify or WriteTier.UnsafeScript)
        {
            if (Config.MaxAccessMode < AccessMode.FullWrite)
            {
                return new StructuredError(
                    ErrorCodes.InsufficientWriteTier,
                    $"Tool '{toolName}' ({tier}) requires server max mode FullWrite, but VIBE_REVIT_MAX_MODE is {Config.MaxAccessMode}.",
                    Suggestion: "Set VIBE_REVIT_MAX_MODE=full in your MCP client config AND enable FullWrite on the Revit ribbon.");
            }
        }

        var decision = DocumentGuard.Evaluate(
            docTitle,
            docPath,
            tier,
            effectiveMode,
            allowProtectedGeometry: effectiveAllowProtected,
            allowUnsafeScript: effectiveAllowScript);

        if (!decision.Allowed)
        {
            return new StructuredError(
                decision.ErrorCode ?? ErrorCodes.InsufficientWriteTier,
                decision.Reason ?? $"Operation '{toolName}' blocked by safety gate.",
                Cause: $"serverMax={Config.MaxAccessMode}, addinMode={addinMode}, effective={effectiveMode}, doc='{docTitle}', isProtected={decision.IsProtectedDocument}.",
                Suggestion: decision.Suggestion);
        }

        // Destructive / bulk confirmation token check
        if (!dryRun && affectedCount > Config.DestructiveElementThreshold)
        {
            var argsHash = ConfirmationTokenService.HashArgs(canonicalArgsJson ?? "{}");
            var (valid, reason) = Tokens.Validate(confirmToken, toolName, docTitle, argsHash);
            if (!valid)
            {
                return new StructuredError(
                    string.IsNullOrWhiteSpace(confirmToken)
                        ? ErrorCodes.ConfirmationRequired
                        : ErrorCodes.InvalidConfirmationToken,
                    $"Bulk/destructive operation '{toolName}' affects {affectedCount} elements (threshold {Config.DestructiveElementThreshold}). {reason}",
                    Suggestion: "Call this tool with dryRun=true first to inspect the impact and obtain a short-lived confirmToken, then re-call with that confirmToken.");
            }
        }

        return null;
    }

    public void LogOperation(
        string toolName,
        WriteTier tier,
        bool dryRun,
        string? documentTitle,
        string? undoGroup,
        bool ok,
        StructuredError? error,
        object? args,
        long elapsedMs)
    {
        var argsJson = args is null ? "{}" : JsonSerializer.Serialize(args, VibeJson.Options);
        Logger.Write(new OperationLogEntry(
            DateTimeOffset.UtcNow,
            "mcp-server",
            toolName,
            tier,
            dryRun,
            documentTitle,
            undoGroup,
            ok,
            error?.Code,
            error?.Message,
            ConfirmationTokenService.HashArgs(argsJson),
            elapsedMs));
    }

    private (string Title, string? Path) ResolveKnownDocument(string? targetDocument, PipeSessionRecord? session)
    {
        if (session is null)
        {
            return (string.IsNullOrWhiteSpace(targetDocument) ? "(unknown)" : targetDocument.Trim(), null);
        }

        if (!string.IsNullOrWhiteSpace(targetDocument) &&
            !string.Equals(targetDocument.Trim(), "active", StringComparison.OrdinalIgnoreCase))
        {
            var q = targetDocument.Trim();
            var match = session.OpenDocuments.FirstOrDefault(d =>
                string.Equals(d.Title, q, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileName(d.PathName), q, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(Path.GetFileNameWithoutExtension(d.Title), q, StringComparison.OrdinalIgnoreCase));

            if (match is null && !DocumentGuard.IsProtectedDocument(q))
            {
                match = session.OpenDocuments.FirstOrDefault(d =>
                    d.Title.Contains(q, StringComparison.OrdinalIgnoreCase));
            }

            if (match is not null)
            {
                return (match.Title, match.PathName);
            }
            return (q, null);
        }

        var active = session.OpenDocuments.FirstOrDefault(d =>
            string.Equals(d.Title, session.ActiveDocumentTitle, StringComparison.OrdinalIgnoreCase));

        if (active is not null)
        {
            return (active.Title, active.PathName);
        }

        return (session.ActiveDocumentTitle ?? "(unknown)", null);
    }
}
