using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Bridge;

/// <summary>
/// Discovers live Revit add-in sessions from %LOCALAPPDATA%\VibeRevitMcp\sessions\*.json
/// and invokes commands over the current-user-only named pipe.
/// </summary>
public sealed class NamedPipeBridgeClient : IPipeBridgeClient
{
    private readonly string _sessionsDir;
    private readonly object _sync = new();
    private int? _selectedPid;

    public NamedPipeBridgeClient(string? sessionsDirectory = null)
    {
        _sessionsDir = sessionsDirectory ?? PipeLocations.GetSessionsDirectory();
    }

    public void SelectSession(int pid)
    {
        lock (_sync)
        {
            _selectedPid = pid;
        }
    }

    public IReadOnlyList<PipeSessionRecord> DiscoverSessions()
    {
        var live = new List<PipeSessionRecord>();
        if (!Directory.Exists(_sessionsDir))
        {
            return live;
        }

        foreach (var file in Directory.EnumerateFiles(_sessionsDir, "*.json"))
        {
            try
            {
                var json = File.ReadAllText(file);
                var rec = JsonSerializer.Deserialize<PipeSessionRecord>(json, VibeJson.Options);
                if (rec is null)
                {
                    continue;
                }

                if (IsProcessAlive(rec.Pid))
                {
                    live.Add(rec);
                }
                else
                {
                    // Clean up stale session file from a crashed Revit process.
                    try { File.Delete(file); } catch { }
                }
            }
            catch
            {
                // Ignore transient or malformed session files.
            }
        }

        return live.OrderByDescending(s => s.UpdatedAtUtc).ToList();
    }

    public PipeSessionRecord? GetActiveSession(int? preferredPid = null)
    {
        var sessions = DiscoverSessions();
        if (sessions.Count == 0)
        {
            return null;
        }

        int? targetPid;
        lock (_sync)
        {
            targetPid = preferredPid ?? _selectedPid;
        }

        if (targetPid.HasValue)
        {
            var matched = sessions.FirstOrDefault(s => s.Pid == targetPid.Value);
            if (matched is not null)
            {
                return matched;
            }
        }

        return sessions[0];
    }

    public async Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        var session = GetActiveSession();
        if (session is null)
        {
            var revitRunning = Process.GetProcessesByName("Revit").Length > 0;
            var cause = revitRunning
                ? "Revit.exe is running, but no VibeRevit MCP v2 session file was found."
                : "No running Autodesk Revit process was detected.";
            var suggestion = revitRunning
                ? "Run scripts/install.ps1 -RevitVersion 2025, restart Revit so VibeRevit.addin loads, and confirm 'Bridge: ON' on the 'Vibe MCP' ribbon panel."
                : "Launch Autodesk Revit 2025, open a project (e.g., Home_ARC_mcp-test.rvt.rvt), and retry.";

            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    "Cannot find a live VibeRevit MCP v2 Revit session.",
                    cause,
                    suggestion),
                ElapsedMs: sw.ElapsedMilliseconds);
        }

        try
        {
            using var pipe = new NamedPipeClientStream(
                ".",
                session.PipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

            var connectTimeoutMs = Math.Min(Math.Max(request.TimeoutMs, 1000), 5000);
            await pipe.ConnectAsync(connectTimeoutMs, ct).ConfigureAwait(false);

            await PipeFraming.WriteJsonAsync(pipe, request, ct).ConfigureAwait(false);

            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            readCts.CancelAfter(Math.Clamp(request.TimeoutMs <= 0 ? 60_000 : request.TimeoutMs + 5_000, 2_000, 610_000));

            var response = await PipeFraming.ReadJsonAsync<PipeResponse>(pipe, readCts.Token).ConfigureAwait(false);
            if (response is null)
            {
                return new PipeResponse(
                    request.Id,
                    Ok: false,
                    Error: new StructuredError(
                        ErrorCodes.BridgeUnavailable,
                        $"Revit closed named pipe '{session.PipeName}' before returning a response.",
                        Suggestion: "Verify Revit did not crash or close, then retry."),
                    ElapsedMs: sw.ElapsedMilliseconds);
            }

            return response;
        }
        catch (TimeoutException)
        {
            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    $"Timed out connecting to Revit pipe '{session.PipeName}' (PID {session.Pid}).",
                    Suggestion: "Verify the 'Vibe MCP' ribbon shows 'Bridge: ON' and Revit is not frozen."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (OperationCanceledException)
        {
            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ct.IsCancellationRequested ? ErrorCodes.Cancelled : ErrorCodes.Timeout,
                    ct.IsCancellationRequested
                        ? $"Request '{request.Method}' was cancelled."
                        : $"Timed out waiting for Revit pipe '{session.PipeName}' to answer '{request.Method}'.",
                    Suggestion: "Check Revit for a blocking dialog or active edit mode, then retry."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        catch (IOException ex)
        {
            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    $"Pipe I/O error communicating with Revit (PID {session.Pid}): {ex.Message}",
                    Cause: ex.Message,
                    Suggestion: "Ensure Revit is running with VibeRevit MCP v2 enabled, then retry."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }
    }

    private static bool IsProcessAlive(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            return !proc.HasExited;
        }
        catch
        {
            return false;
        }
    }
}
