using System.Text.Json;
using VibeRevit.Contracts;

namespace VibeRevit.Logic;

public sealed class OperationLogger
{
    private readonly object _sync = new();
    private readonly string _logDir;

    public OperationLogger(string? logDir = null)
    {
        _logDir = !string.IsNullOrWhiteSpace(logDir)
            ? logDir
            : Environment.GetEnvironmentVariable("VIBE_REVIT_LOG_DIR")
              ?? PipeLocations.GetLogsDirectory();
    }

    public string LogDirectory => _logDir;

    public void Write(OperationLogEntry entry)
    {
        try
        {
            Directory.CreateDirectory(_logDir);
            var file = Path.Combine(_logDir, $"ops-{entry.TimestampUtc:yyyyMMdd}.jsonl");
            var line = JsonSerializer.Serialize(entry, VibeJson.Options) + Environment.NewLine;
            lock (_sync)
            {
                File.AppendAllText(file, line);
            }
        }
        catch
        {
            // Logging must never crash tool execution or Revit.
        }
    }

    public void WriteText(string prefix, string level, string message)
    {
        try
        {
            Directory.CreateDirectory(_logDir);
            var file = Path.Combine(_logDir, $"{prefix}-{DateTime.UtcNow:yyyyMMdd}.log");
            var line = $"{DateTimeOffset.UtcNow:O} [{level}] {message}{Environment.NewLine}";
            lock (_sync)
            {
                File.AppendAllText(file, line);
            }
        }
        catch
        {
            // Never throw from logging.
        }
    }
}

public static class Pagination
{
    public const int DefaultLimit = 50;
    public const int MaxLimit = 500;

    public static (IReadOnlyList<T> Items, PageInfo Page) Slice<T>(
        IReadOnlyList<T> source,
        int offset = 0,
        int limit = DefaultLimit)
    {
        var safeOffset = Math.Max(0, offset);
        var safeLimit = Math.Clamp(limit <= 0 ? DefaultLimit : limit, 1, MaxLimit);
        var total = source.Count;

        if (safeOffset >= total)
        {
            return (Array.Empty<T>(), new PageInfo(0, total, safeOffset, safeLimit, null));
        }

        var count = Math.Min(safeLimit, total - safeOffset);
        var items = new List<T>(count);
        for (var i = 0; i < count; i++)
        {
            items.Add(source[safeOffset + i]);
        }

        var nextOffset = safeOffset + count;
        var nextCursor = nextOffset < total ? nextOffset.ToString() : null;
        return (items, new PageInfo(count, total, safeOffset, safeLimit, nextCursor));
    }
}
