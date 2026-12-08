using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace VibeRevit.Contracts;

public sealed record PipeRequest(
    string Id,
    string Method,
    JsonElement? Params = null,
    int TimeoutMs = 60_000,
    string UnitSystem = "mm",
    bool DryRun = false,
    string? ConfirmToken = null);

public sealed record PipeResponse(
    string Id,
    bool Ok,
    JsonElement? Result = null,
    StructuredError? Error = null,
    IReadOnlyList<string>? Warnings = null,
    string? UndoGroup = null,
    long ElapsedMs = 0);

public sealed record OpenDocumentSummary(
    string Title,
    string PathName,
    bool IsFamilyDocument,
    bool IsWorkshared,
    bool IsModified,
    bool IsReadOnly,
    bool IsProtected);

public sealed record PipeSessionRecord(
    int Pid,
    string PipeName,
    string RevitVersion,
    string RevitVersionNumber,
    string RevitBuild,
    string DotNetRuntime,
    AccessMode AccessMode,
    bool AllowProtectedGeometry,
    bool AllowUnsafeScript,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string? ActiveDocumentTitle,
    IReadOnlyList<OpenDocumentSummary> OpenDocuments,
    string? RevitApiDllPath = null,
    string? RevitApiUiDllPath = null,
    string? DotNetAssemblyDir = null);

public static class PipeLocations
{
    public const string PipePrefix = "vibe-revit-mcp-";
    public const int MaxMessageBytes = 32 * 1024 * 1024; // 32 MB hard frame limit

    public static string GetPipeName(int pid) => $"{PipePrefix}{pid}";

    public static string GetBaseDataDirectory()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "VibeRevitMcp");
    }

    public static string GetSessionsDirectory() => Path.Combine(GetBaseDataDirectory(), "sessions");

    public static string GetSessionFilePath(int pid) => Path.Combine(GetSessionsDirectory(), $"{pid}.json");

    public static string GetLogsDirectory() => Path.Combine(GetBaseDataDirectory(), "logs");
}

/// <summary>
/// 4-byte big-endian length-prefixed UTF-8 JSON framing over named pipes.
/// Shared by both server client and Revit add-in host.
/// </summary>
public static class PipeFraming
{
    public static async Task WriteJsonAsync<T>(Stream stream, T payload, CancellationToken ct = default)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(payload, VibeJson.Options);
        await WriteFrameAsync(stream, bytes, ct).ConfigureAwait(false);
    }

    public static async Task<T?> ReadJsonAsync<T>(Stream stream, CancellationToken ct = default)
    {
        var bytes = await ReadFrameAsync(stream, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return default;
        }
        return JsonSerializer.Deserialize<T>(bytes, VibeJson.Options);
    }

    public static async Task WriteFrameAsync(Stream stream, byte[] payload, CancellationToken ct = default)
    {
        if (payload.Length <= 0 || payload.Length > PipeLocations.MaxMessageBytes)
        {
            throw new InvalidOperationException(
                $"Invalid pipe frame size {payload.Length} bytes (allowed 1..{PipeLocations.MaxMessageBytes}).");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);
        await stream.WriteAsync(header.AsMemory(0, 4), ct).ConfigureAwait(false);
        await stream.WriteAsync(payload.AsMemory(0, payload.Length), ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<byte[]?> ReadFrameAsync(Stream stream, CancellationToken ct = default)
    {
        var header = new byte[4];
        var headerRead = await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        if (!headerRead)
        {
            return null;
        }

        var length = BinaryPrimitives.ReadInt32BigEndian(header);
        if (length <= 0 || length > PipeLocations.MaxMessageBytes)
        {
            throw new InvalidDataException(
                $"Received invalid pipe frame length {length} bytes (max {PipeLocations.MaxMessageBytes}).");
        }

        var buffer = new byte[length];
        var bodyRead = await ReadExactAsync(stream, buffer, ct).ConfigureAwait(false);
        if (!bodyRead)
        {
            throw new EndOfStreamException($"Pipe closed mid-frame after expecting {length} bytes.");
        }

        return buffer;
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), ct).ConfigureAwait(false);
            if (read == 0)
            {
                return false;
            }
            total += read;
        }
        return true;
    }
}
