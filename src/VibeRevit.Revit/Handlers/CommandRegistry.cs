using System.Text.Json;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;

namespace VibeRevit.Revit.Handlers;

public sealed record CommandContext(
    UIApplication UiApp,
    PipeRequest Request,
    CancellationToken CancellationToken)
{
    public T DeserializeParams<T>(T fallback)
    {
        if (Request.Params is null || Request.Params.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            return fallback;
        }
        return Request.Params.Value.Deserialize<T>(VibeJson.Options) ?? fallback;
    }

    public T DeserializeRequiredParams<T>()
    {
        if (Request.Params is null || Request.Params.Value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
        {
            throw new Safety.RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Missing required parameters for '{Request.Method}'.");
        }
        var parsed = Request.Params.Value.Deserialize<T>(VibeJson.Options);
        if (parsed is null)
        {
            throw new Safety.RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Could not parse parameters for '{Request.Method}'.");
        }
        return parsed;
    }
}

public sealed record CommandExecutionResult(
    object? Data,
    string? DocumentTitle = null,
    string? UndoGroup = null,
    IReadOnlyList<string>? Warnings = null);

public interface ICommandHandler
{
    string Method { get; }
    WriteTier Tier { get; }
    CommandExecutionResult Execute(CommandContext context);
}

public sealed class CommandRegistry
{
    private readonly Dictionary<string, ICommandHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public void Register(ICommandHandler handler)
    {
        _handlers[handler.Method] = handler;
    }

    public bool TryGet(string method, out ICommandHandler handler)
        => _handlers.TryGetValue(method, out handler!);

    public IReadOnlyCollection<string> RegisteredMethods => _handlers.Keys;
}
