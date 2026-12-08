using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;

namespace VibeRevit.Revit.Bridge;

/// <summary>
/// Named-pipe IPC server hosted inside Revit. Uses PipeOptions.CurrentUserOnly so only processes
/// running as the current Windows user can connect, with zero TCP ports or firewall prompts.
/// </summary>
public sealed class PipeBridgeHost : IDisposable
{
    private readonly CommandQueue _queue;
    private readonly RevitSafetyState _safety;
    private readonly OperationLogger _logger;
    private readonly string _revitVersionName;
    private readonly string _revitVersionNumber;
    private readonly string _revitBuild;

    private CancellationTokenSource? _cts;
    private Task? _acceptTask;
    private volatile bool _running;
    private string? _lastError;
    private long _requestCount;

    public int Pid { get; } = Environment.ProcessId;
    public string PipeName => PipeLocations.GetPipeName(Pid);
    public string SessionFilePath => PipeLocations.GetSessionFilePath(Pid);
    public bool IsRunning => _running;
    public DateTimeOffset? StartedAtUtc { get; private set; }
    public long RequestCount => Interlocked.Read(ref _requestCount);
    public string? LastError => _lastError;

    public PipeBridgeHost(
        CommandQueue queue,
        RevitSafetyState safety,
        OperationLogger logger,
        string revitVersionName,
        string revitVersionNumber,
        string revitBuild)
    {
        _queue = queue;
        _safety = safety;
        _logger = logger;
        _revitVersionName = revitVersionName;
        _revitVersionNumber = revitVersionNumber;
        _revitBuild = revitBuild;
    }

    public void Start()
    {
        if (_running)
        {
            return;
        }

        try
        {
            _cts = new CancellationTokenSource();
            _running = true;
            StartedAtUtc = DateTimeOffset.UtcNow;
            _lastError = null;

            WriteSessionFile(activeDocumentTitle: null, openDocuments: Array.Empty<OpenDocumentSummary>());
            _acceptTask = Task.Run(() => AcceptLoopAsync(_cts.Token));
            _logger.WriteText("addin", "INFO", $"PipeBridgeHost listening on \\\\.\\pipe\\{PipeName}");
        }
        catch (Exception ex)
        {
            _running = false;
            _lastError = ex.Message;
            _logger.WriteText("addin", "ERROR", $"Failed to start PipeBridgeHost: {ex.Message}");
        }
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;
        try
        {
            _cts?.Cancel();
        }
        catch { }

        DeleteSessionFile();
        _logger.WriteText("addin", "INFO", $"PipeBridgeHost stopped (pipe {PipeName})");
    }

    public void RefreshSessionFile(Application? app, string? activeDocumentTitle)
    {
        if (!_running)
        {
            return;
        }

        var openDocs = new List<OpenDocumentSummary>();
        if (app is not null)
        {
            foreach (Document d in app.Documents)
            {
                if (d.IsLinked)
                {
                    continue;
                }
                openDocs.Add(new OpenDocumentSummary(
                    d.Title,
                    d.PathName,
                    d.IsFamilyDocument,
                    d.IsWorkshared,
                    d.IsModified,
                    d.IsReadOnly,
                    _safety.DocumentGuard.IsProtectedDocument(d.Title, d.PathName)));
            }
        }

        WriteSessionFile(activeDocumentTitle, openDocs);
    }

    private void WriteSessionFile(string? activeDocumentTitle, IReadOnlyList<OpenDocumentSummary> openDocuments)
    {
        try
        {
            var dir = PipeLocations.GetSessionsDirectory();
            Directory.CreateDirectory(dir);

            var record = new PipeSessionRecord(
                Pid,
                PipeName,
                _revitVersionName,
                _revitVersionNumber,
                _revitBuild,
                RuntimeInformation.FrameworkDescription,
                _safety.AccessMode,
                _safety.AllowProtectedGeometry,
                _safety.AllowUnsafeScript,
                StartedAtUtc ?? DateTimeOffset.UtcNow,
                DateTimeOffset.UtcNow,
                activeDocumentTitle,
                openDocuments,
                RevitApiDllPath: typeof(Document).Assembly.Location,
                RevitApiUiDllPath: typeof(Autodesk.Revit.UI.UIApplication).Assembly.Location,
                DotNetAssemblyDir: Path.GetDirectoryName(typeof(object).Assembly.Location));

            var tmp = SessionFilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(record, VibeJson.IndentedOptions));
            File.Move(tmp, SessionFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.WriteText("addin", "WARN", $"Failed writing session file '{SessionFilePath}': {ex.Message}");
        }
    }

    private void DeleteSessionFile()
    {
        try
        {
            if (File.Exists(SessionFilePath))
            {
                File.Delete(SessionFilePath);
            }
        }
        catch
        {
            // Ignore cleanup errors on shutdown.
        }
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && _running)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = new NamedPipeServerStream(
                    PipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);

                var connectedPipe = pipe;
                pipe = null; // Ownership transferred to client handler
                _ = Task.Run(() => HandleClientAsync(connectedPipe, ct), CancellationToken.None);
            }
            catch (OperationCanceledException)
            {
                pipe?.Dispose();
                break;
            }
            catch (Exception ex)
            {
                pipe?.Dispose();
                _lastError = ex.Message;
                _logger.WriteText("addin", "ERROR", $"Pipe accept loop error: {ex.Message}");
                try
                {
                    await Task.Delay(250, ct).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken hostCt)
    {
        await using (pipe)
        {
            try
            {
                while (pipe.IsConnected && !hostCt.IsCancellationRequested)
                {
                    var request = await PipeFraming.ReadJsonAsync<PipeRequest>(pipe, hostCt).ConfigureAwait(false);
                    if (request is null)
                    {
                        break;
                    }

                    Interlocked.Increment(ref _requestCount);
                    var response = await _queue.DispatchAsync(request, hostCt).ConfigureAwait(false);
                    await PipeFraming.WriteJsonAsync(pipe, response, hostCt).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Host shutting down.
            }
            catch (System.IO.IOException)
            {
                // Client disconnected normally.
            }
            catch (Exception ex)
            {
                _logger.WriteText("addin", "WARN", $"Pipe client handler error: {ex.Message}");
            }
        }
    }

    public void Dispose()
    {
        Stop();
        _cts?.Dispose();
    }
}
