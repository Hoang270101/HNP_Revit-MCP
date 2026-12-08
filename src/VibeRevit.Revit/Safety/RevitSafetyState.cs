using VibeRevit.Contracts;
using VibeRevit.Logic;

namespace VibeRevit.Revit.Safety;

public sealed class RevitCommandException : Exception
{
    public string ErrorCode { get; }
    public string? Cause { get; }
    public string? Suggestion { get; }
    public IReadOnlyList<long>? ElementIds { get; }

    public RevitCommandException(
        string errorCode,
        string message,
        string? cause = null,
        string? suggestion = null,
        IReadOnlyList<long>? elementIds = null,
        Exception? inner = null)
        : base(message, inner)
    {
        ErrorCode = errorCode;
        Cause = cause;
        Suggestion = suggestion;
        ElementIds = elementIds;
    }

    public StructuredError ToStructuredError() => new(ErrorCode, Message, Cause, Suggestion, ElementIds);
}

/// <summary>
/// Authoritative in-Revit safety state controlled exclusively by the human via the Revit ribbon.
/// Defaults to ReadOnly + ProtectedGeometry BLOCKED + UnsafeScript DISABLED on every startup.
/// </summary>
public sealed class RevitSafetyState
{
    private readonly object _sync = new();

    public ProjectProfile Profile { get; }
    public DocumentGuard DocumentGuard { get; }

    private AccessMode _accessMode = AccessMode.ReadOnly;
    private bool _allowProtectedGeometry;
    private bool _allowUnsafeScript;

    private string? _lastMcpUndoGroup;
    private string? _lastUndoDocumentTitle;
    private WriteTier _lastUndoTier = WriteTier.Read;
    private DateTimeOffset? _lastUndoTimestampUtc;

    public event Action? StateChanged;

    public RevitSafetyState(ProjectProfile? profile = null)
    {
        Profile = profile ?? ProjectProfile.LoadOrDefault();
        DocumentGuard = new DocumentGuard(Profile.ProtectedDocuments);
    }

    public AccessMode AccessMode
    {
        get { lock (_sync) return _accessMode; }
    }

    public bool AllowProtectedGeometry
    {
        get { lock (_sync) return _allowProtectedGeometry; }
    }

    public bool AllowUnsafeScript
    {
        get { lock (_sync) return _allowUnsafeScript; }
    }

    public (string? GroupName, string? DocumentTitle, WriteTier Tier, DateTimeOffset? TimestampUtc) LastUndo
    {
        get { lock (_sync) return (_lastMcpUndoGroup, _lastUndoDocumentTitle, _lastUndoTier, _lastUndoTimestampUtc); }
    }

    public AccessMode CycleAccessMode()
    {
        AccessMode next;
        lock (_sync)
        {
            next = _accessMode switch
            {
                AccessMode.ReadOnly => AccessMode.InfoWrite,
                AccessMode.InfoWrite => AccessMode.FullWrite,
                _ => AccessMode.ReadOnly
            };
            _accessMode = next;
        }
        StateChanged?.Invoke();
        return next;
    }

    public void SetAllowProtectedGeometry(bool allow)
    {
        lock (_sync)
        {
            _allowProtectedGeometry = allow;
        }
        StateChanged?.Invoke();
    }

    public void SetAllowUnsafeScript(bool allow)
    {
        lock (_sync)
        {
            _allowUnsafeScript = allow;
        }
        StateChanged?.Invoke();
    }

    public void RecordCommittedWrite(string undoGroup, string documentTitle, WriteTier tier)
    {
        lock (_sync)
        {
            _lastMcpUndoGroup = undoGroup;
            _lastUndoDocumentTitle = documentTitle;
            _lastUndoTier = tier;
            _lastUndoTimestampUtc = DateTimeOffset.UtcNow;
        }
    }

    /// <summary>
    /// Enforces AccessMode + Protected Document Guard inside Revit before any write executes.
    /// </summary>
    public DocumentGuardDecision EnforceOrThrow(string documentTitle, string? documentPath, WriteTier requestedTier)
    {
        AccessMode mode;
        bool allowProtected;
        bool allowScript;
        lock (_sync)
        {
            mode = _accessMode;
            allowProtected = _allowProtectedGeometry;
            allowScript = _allowUnsafeScript;
        }

        var decision = DocumentGuard.Evaluate(
            documentTitle,
            documentPath,
            requestedTier,
            mode,
            allowProtectedGeometry: allowProtected,
            allowUnsafeScript: allowScript);

        if (!decision.Allowed)
        {
            throw new RevitCommandException(
                decision.ErrorCode ?? ErrorCodes.InsufficientWriteTier,
                decision.Reason ?? $"Operation blocked by Revit add-in safety guard ({requestedTier}).",
                cause: $"Revit Add-in mode={mode}, isProtected={decision.IsProtectedDocument}, allowProtectedGeometry={allowProtected}.",
                suggestion: decision.Suggestion);
        }

        return decision;
    }
}
