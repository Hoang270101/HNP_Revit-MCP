using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Handlers;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;

namespace VibeRevit.Revit.Bridge;

public sealed class CommandQueue : IExternalEventHandler
{
    private sealed class WorkItem
    {
        public required string JobId { get; init; }
        public required PipeRequest Request { get; init; }
        public required TaskCompletionSource<PipeResponse> Completion { get; init; }
        public required CancellationTokenSource CancelSource { get; init; }
        public volatile bool Cancelled;
    }

    private readonly CommandRegistry _registry;
    private readonly DialogSuppressor _dialogSuppressor;
    private readonly OperationLogger _logger;
    private readonly ConcurrentQueue<WorkItem> _queue = new();
    private readonly ConcurrentDictionary<string, JobStatusInfo> _jobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _jobTokens = new(StringComparer.OrdinalIgnoreCase);

    private ExternalEvent? _externalEvent;
    private long _totalExecuted;

    public CommandQueue(
        CommandRegistry registry,
        DialogSuppressor dialogSuppressor,
        OperationLogger logger)
    {
        _registry = registry;
        _dialogSuppressor = dialogSuppressor;
        _logger = logger;
    }

    public long TotalExecuted => Interlocked.Read(ref _totalExecuted);
    public IReadOnlyCollection<string> RegisteredMethods => _registry.RegisteredMethods;

    public void AttachExternalEvent(ExternalEvent externalEvent)
    {
        _externalEvent = externalEvent;
    }

    public JobStatusInfo? GetJob(string jobId) => _jobs.TryGetValue(jobId, out var info) ? info : null;

    public IReadOnlyList<JobStatusInfo> GetRecentJobs(int maxCount = 20)
        => _jobs.Values.OrderByDescending(j => j.CreatedAtUtc).Take(maxCount).ToList();

    public bool CancelJob(string jobId)
    {
        if (_jobTokens.TryGetValue(jobId, out var cts))
        {
            cts.Cancel();
            if (_jobs.TryGetValue(jobId, out var existing))
            {
                _jobs[jobId] = existing with { Status = "cancelling", UpdatedAtUtc = DateTimeOffset.UtcNow };
            }
            return true;
        }
        return false;
    }

    public async Task<PipeResponse> DispatchAsync(PipeRequest request, CancellationToken connectionCt)
    {
        var sw = Stopwatch.StartNew();

        if (!_registry.TryGet(request.Method, out _))
        {
            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.UnknownCommand,
                    $"Unknown Revit command '{request.Method}'.",
                    Suggestion: $"Available commands: {string.Join(", ", _registry.RegisteredMethods.OrderBy(x => x))}."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }

        var extEvent = _externalEvent;
        if (extEvent is null)
        {
            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    "Revit ExternalEvent dispatcher is not initialized.",
                    Suggestion: "Restart Revit and verify the VibeRevit add-in loaded without errors."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }

        var timeoutMs = Math.Clamp(request.TimeoutMs <= 0 ? 60_000 : request.TimeoutMs, 1_000, 600_000);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(connectionCt);
        linkedCts.CancelAfter(timeoutMs);

        var jobId = Guid.NewGuid().ToString("N")[..12];
        var now = DateTimeOffset.UtcNow;
        _jobs[jobId] = new JobStatusInfo(jobId, request.Method, "queued", 0, 1, now, now);
        _jobTokens[jobId] = linkedCts;

        var item = new WorkItem
        {
            JobId = jobId,
            Request = request,
            Completion = new TaskCompletionSource<PipeResponse>(TaskCreationOptions.RunContinuationsAsynchronously),
            CancelSource = linkedCts
        };

        _queue.Enqueue(item);

        var raiseStatus = extEvent.Raise();
        if (raiseStatus is not ExternalEventRequest.Accepted and not ExternalEventRequest.Pending)
        {
            item.Cancelled = true;
            _jobTokens.TryRemove(jobId, out _);
            _jobs[jobId] = _jobs[jobId] with { Status = "failed", Error = $"ExternalEvent.Raise returned {raiseStatus}", UpdatedAtUtc = DateTimeOffset.UtcNow };

            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    ErrorCodes.BridgeUnavailable,
                    $"Revit refused ExternalEvent.Raise() with status '{raiseStatus}'.",
                    Suggestion: "Check whether Revit is busy, shutting down, or blocked by a modal dialog."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }

        try
        {
            return await item.Completion.Task.WaitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            item.Cancelled = true;
            var isClientCancel = connectionCt.IsCancellationRequested;
            _jobs[jobId] = _jobs[jobId] with
            {
                Status = isClientCancel ? "cancelled" : "timed_out",
                Error = isClientCancel ? "Cancelled by caller." : $"Timed out after {timeoutMs} ms.",
                UpdatedAtUtc = DateTimeOffset.UtcNow
            };

            return new PipeResponse(
                request.Id,
                Ok: false,
                Error: new StructuredError(
                    isClientCancel ? ErrorCodes.Cancelled : ErrorCodes.Timeout,
                    isClientCancel
                        ? $"Command '{request.Method}' was cancelled before Revit completed it."
                        : $"Revit main thread did not finish '{request.Method}' within {timeoutMs} ms.",
                    Suggestion: isClientCancel
                        ? "Retry the request when ready."
                        : "Check whether a Revit modal dialog, active sketch edit mode, or heavy redraw is blocking the Revit UI thread."),
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        finally
        {
            _jobTokens.TryRemove(jobId, out _);
            TrimOldJobs();
        }
    }

    public void Execute(UIApplication app)
    {
        while (_queue.TryDequeue(out var item))
        {
            if (item.Cancelled || item.CancelSource.IsCancellationRequested)
            {
                continue;
            }

            var sw = Stopwatch.StartNew();
            _jobs[item.JobId] = _jobs[item.JobId] with { Status = "running", UpdatedAtUtc = DateTimeOffset.UtcNow };
            var argsText = item.Request.Params?.GetRawText() ?? "{}";
            var argsHash = ConfirmationTokenService.HashArgs(argsText);

            if (!_registry.TryGet(item.Request.Method, out var handler))
            {
                var missing = new PipeResponse(
                    item.Request.Id,
                    Ok: false,
                    Error: new StructuredError(ErrorCodes.UnknownCommand, $"Unknown command '{item.Request.Method}'."),
                    ElapsedMs: sw.ElapsedMilliseconds);
                item.Completion.TrySetResult(missing);
                continue;
            }

            try
            {
                CommandExecutionResult execResult;
                IReadOnlyList<string> suppressedDialogs;

                using (_dialogSuppressor.BeginScope())
                {
                    var ctx = new CommandContext(app, item.Request, item.CancelSource.Token);
                    execResult = handler.Execute(ctx);
                    suppressedDialogs = _dialogSuppressor.DrainCapturedDialogs();
                }

                var warnings = new List<string>();
                if (execResult.Warnings is not null)
                {
                    warnings.AddRange(execResult.Warnings);
                }
                if (suppressedDialogs.Count > 0)
                {
                    warnings.AddRange(suppressedDialogs);
                }

                JsonElement? resultElement = execResult.Data is null
                    ? null
                    : JsonSerializer.SerializeToElement(execResult.Data, VibeJson.Options);

                var response = new PipeResponse(
                    item.Request.Id,
                    Ok: true,
                    Result: resultElement,
                    Warnings: warnings.Count > 0 ? warnings : null,
                    UndoGroup: execResult.UndoGroup,
                    ElapsedMs: sw.ElapsedMilliseconds);

                Interlocked.Increment(ref _totalExecuted);
                _jobs[item.JobId] = _jobs[item.JobId] with
                {
                    Status = "completed",
                    CompletedItems = 1,
                    UpdatedAtUtc = DateTimeOffset.UtcNow
                };

                _logger.Write(new OperationLogEntry(
                    DateTimeOffset.UtcNow,
                    "revit-addin",
                    item.Request.Method,
                    handler.Tier,
                    item.Request.DryRun,
                    execResult.DocumentTitle ?? app.ActiveUIDocument?.Document?.Title,
                    execResult.UndoGroup,
                    Ok: true,
                    ErrorCode: null,
                    ErrorMessage: null,
                    argsHash,
                    sw.ElapsedMilliseconds));

                item.Completion.TrySetResult(response);
            }
            catch (RevitCommandException rce)
            {
                _jobs[item.JobId] = _jobs[item.JobId] with
                {
                    Status = "failed",
                    Error = rce.Message,
                    UpdatedAtUtc = DateTimeOffset.UtcNow
                };

                _logger.Write(new OperationLogEntry(
                    DateTimeOffset.UtcNow,
                    "revit-addin",
                    item.Request.Method,
                    handler.Tier,
                    item.Request.DryRun,
                    app.ActiveUIDocument?.Document?.Title,
                    UndoGroup: null,
                    Ok: false,
                    rce.ErrorCode,
                    rce.Message,
                    argsHash,
                    sw.ElapsedMilliseconds));

                item.Completion.TrySetResult(new PipeResponse(
                    item.Request.Id,
                    Ok: false,
                    Error: rce.ToStructuredError(),
                    ElapsedMs: sw.ElapsedMilliseconds));
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException ?? ex;
                _logger.WriteText("addin", "ERROR", $"Command '{item.Request.Method}' threw {inner.GetType().Name}: {inner.Message}");
                _jobs[item.JobId] = _jobs[item.JobId] with
                {
                    Status = "failed",
                    Error = inner.Message,
                    UpdatedAtUtc = DateTimeOffset.UtcNow
                };

                _logger.Write(new OperationLogEntry(
                    DateTimeOffset.UtcNow,
                    "revit-addin",
                    item.Request.Method,
                    handler.Tier,
                    item.Request.DryRun,
                    app.ActiveUIDocument?.Document?.Title,
                    UndoGroup: null,
                    Ok: false,
                    ErrorCodes.InternalError,
                    inner.Message,
                    argsHash,
                    sw.ElapsedMilliseconds));

                item.Completion.TrySetResult(new PipeResponse(
                    item.Request.Id,
                    Ok: false,
                    Error: new StructuredError(
                        ErrorCodes.InternalError,
                        $"Unexpected Revit API error during '{item.Request.Method}': {inner.Message}",
                        Cause: inner.GetType().FullName,
                        Suggestion: "Inspect the VibeRevit add-in log for stack details and verify document state."),
                    ElapsedMs: sw.ElapsedMilliseconds));
            }
        }
    }

    public string GetName() => "VibeRevit MCP v2 Command Queue";

    private void TrimOldJobs()
    {
        if (_jobs.Count <= 200)
        {
            return;
        }
        var stale = _jobs.Values.OrderBy(j => j.CreatedAtUtc).Take(_jobs.Count - 100).Select(j => j.JobId).ToList();
        foreach (var id in stale)
        {
            _jobs.TryRemove(id, out _);
        }
    }
}
