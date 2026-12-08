using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Bridge;

public interface IPipeBridgeClient
{
    IReadOnlyList<PipeSessionRecord> DiscoverSessions();
    PipeSessionRecord? GetActiveSession(int? preferredPid = null);
    void SelectSession(int pid);
    Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default);
}
