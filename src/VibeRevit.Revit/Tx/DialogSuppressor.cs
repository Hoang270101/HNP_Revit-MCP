using Autodesk.Revit.UI;
using Autodesk.Revit.UI.Events;
using VibeRevit.Logic;

namespace VibeRevit.Revit.Tx;

/// <summary>
/// Automatically dismisses modal Revit dialogs ONLY while an MCP command is actively executing.
/// Human-initiated UI dialogs (including the Vibe MCP ribbon Status dialog) are unaffected.
/// </summary>
public sealed class DialogSuppressor
{
    private readonly OperationLogger _logger;
    private readonly object _sync = new();
    private int _activeScopeDepth;
    private List<string> _currentScopeDialogs = [];

    public DialogSuppressor(OperationLogger logger)
    {
        _logger = logger;
    }

    public Scope BeginScope()
    {
        lock (_sync)
        {
            if (_activeScopeDepth == 0)
            {
                _currentScopeDialogs = [];
            }
            _activeScopeDepth++;
        }
        return new Scope(this);
    }

    public IReadOnlyList<string> DrainCapturedDialogs()
    {
        lock (_sync)
        {
            if (_currentScopeDialogs.Count == 0)
            {
                return Array.Empty<string>();
            }
            var copy = _currentScopeDialogs.ToArray();
            _currentScopeDialogs.Clear();
            return copy;
        }
    }

    public void OnDialogBoxShowing(object? sender, DialogBoxShowingEventArgs e)
    {
        bool active;
        lock (_sync)
        {
            active = _activeScopeDepth > 0;
        }

        if (!active)
        {
            return;
        }

        var dialogId = string.IsNullOrWhiteSpace(e.DialogId) ? "(unnamed)" : e.DialogId;
        var summary = dialogId;

        if (e is TaskDialogShowingEventArgs tdArgs)
        {
            summary = $"{dialogId}: {tdArgs.Message}";
            // Dismiss with Close (or Ok if needed); prevents blocking modal dialog.
            e.OverrideResult((int)TaskDialogResult.Close);
        }
        else if (e.Cancellable)
        {
            e.Cancel();
        }
        else
        {
            e.OverrideResult(1);
        }

        lock (_sync)
        {
            _currentScopeDialogs.Add($"Auto-dismissed Revit dialog [{summary}]");
        }
        _logger.WriteText("addin", "WARN", $"Suppressed modal dialog during MCP command: {summary}");
    }

    private void EndScope()
    {
        lock (_sync)
        {
            if (_activeScopeDepth > 0)
            {
                _activeScopeDepth--;
            }
        }
    }

    public readonly struct Scope : IDisposable
    {
        private readonly DialogSuppressor _owner;
        public Scope(DialogSuppressor owner) => _owner = owner;
        public void Dispose() => _owner.EndScope();
    }
}
