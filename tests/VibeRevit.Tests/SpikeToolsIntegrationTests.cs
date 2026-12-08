using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class SpikeToolsIntegrationTests
{
    private sealed class FakePipeBridgeClient : IPipeBridgeClient
    {
        public PipeSessionRecord? Session { get; set; }
        public List<PipeRequest> SentRequests { get; } = [];
        public Func<PipeRequest, PipeResponse>? Responder { get; set; }

        public IReadOnlyList<PipeSessionRecord> DiscoverSessions()
            => Session is null ? Array.Empty<PipeSessionRecord>() : [Session];

        public PipeSessionRecord? GetActiveSession(int? preferredPid = null) => Session;
        public void SelectSession(int pid) { }

        public Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
        {
            SentRequests.Add(request);
            if (Responder is not null)
            {
                return Task.FromResult(Responder(request));
            }
            return Task.FromResult(new PipeResponse(request.Id, Ok: true));
        }
    }

    private static PipeSessionRecord MakeSession(
        string activeDoc,
        string path,
        AccessMode addinMode,
        bool allowProtected = false)
    {
        var guard = new DocumentGuard();
        var doc = new OpenDocumentSummary(
            activeDoc,
            path,
            IsFamilyDocument: false,
            IsWorkshared: false,
            IsModified: false,
            IsReadOnly: false,
            IsProtected: guard.IsProtectedDocument(activeDoc, path));

        return new PipeSessionRecord(
            Pid: 12345,
            PipeName: "vibe-revit-mcp-12345",
            RevitVersion: "Autodesk Revit 2025",
            RevitVersionNumber: "2025",
            RevitBuild: "20260629_1515(x64)",
            DotNetRuntime: ".NET 8.0.22",
            AccessMode: addinMode,
            AllowProtectedGeometry: allowProtected,
            AllowUnsafeScript: false,
            StartedAtUtc: DateTimeOffset.UtcNow,
            UpdatedAtUtc: DateTimeOffset.UtcNow,
            ActiveDocumentTitle: activeDoc,
            OpenDocuments: [doc]);
    }

    private static (SpikeTools Tools, FakePipeBridgeClient Fake, string LogDir) CreateRig(
        AccessMode serverMaxMode,
        PipeSessionRecord session,
        bool serverAllowProtected = false)
    {
        var profile = ProjectProfile.CreateDefault();
        var config = new ServerSafetyConfig(serverMaxMode, serverAllowProtected, AllowUnsafeScript: false);
        var logDir = Path.Combine(Path.GetTempPath(), "VibeRevitTests_" + Guid.NewGuid().ToString("N")[..8]);
        var gate = new ServerSafetyGate(config, profile, new ConfirmationTokenService(), new OperationLogger(logDir));
        var fake = new FakePipeBridgeClient { Session = session };
        return (new SpikeTools(fake, gate), fake, logDir);
    }

    [Fact]
    public async Task CreateWall_BlockedInDefaultReadOnlyMode_NeverCallsPipe()
    {
        var session = MakeSession("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", AccessMode.FullWrite);
        var (tools, fake, _) = CreateRig(AccessMode.ReadOnly, session);

        var json = await tools.CreateWallAsync(0, 0, 4000, 0, "1F");
        var env = JsonSerializer.Deserialize<ToolEnvelope<CreateWallResult>>(json, VibeJson.Options)!;

        Assert.False(env.Ok);
        Assert.Equal(ErrorCodes.ReadOnlyMode, env.Error?.Code);
        Assert.Empty(fake.SentRequests);
    }

    [Fact]
    public async Task CreateWall_BlockedWhenRevitRibbonIsReadOnly_EvenIfServerIsFullWrite()
    {
        var session = MakeSession("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", AccessMode.ReadOnly);
        var (tools, fake, _) = CreateRig(AccessMode.FullWrite, session);

        var json = await tools.CreateWallAsync(0, 0, 4000, 0, "1F");
        var env = JsonSerializer.Deserialize<ToolEnvelope<CreateWallResult>>(json, VibeJson.Options)!;

        Assert.False(env.Ok);
        Assert.Equal(ErrorCodes.ReadOnlyMode, env.Error?.Code);
        Assert.Empty(fake.SentRequests);
    }

    [Fact]
    public async Task CreateWall_HardBlockedOnProtectedHomeArc_NeverCallsPipe()
    {
        var session = MakeSession("Home_ARC", @"D:\Projects\VibeHome\ARCH\Model\Home_ARC.rvt", AccessMode.FullWrite);
        var (tools, fake, _) = CreateRig(AccessMode.FullWrite, session);

        var json = await tools.CreateWallAsync(0, 0, 4000, 0, "1F", dryRun: true);
        var env = JsonSerializer.Deserialize<ToolEnvelope<CreateWallResult>>(json, VibeJson.Options)!;

        Assert.False(env.Ok);
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, env.Error?.Code);
        Assert.Empty(fake.SentRequests);
    }

    [Fact]
    public async Task CreateWall_SucceedsOnScratchCopy_WithDryRunAndCommit_AndLogsOperation()
    {
        var session = MakeSession("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", AccessMode.FullWrite);
        var (tools, fake, logDir) = CreateRig(AccessMode.FullWrite, session);

        fake.Responder = req =>
        {
            var wallRes = new CreateWallResult(
                new ElementRef(1600001L, "uid-wall-1", "HNP_WA_EXT-230", "Walls"),
                "Home_ARC_mcp-test.rvt",
                req.DryRun,
                !req.DryRun,
                "HNP_WA_EXT-230",
                500001L,
                "1F",
                311L,
                4000.0,
                3000.0,
                50.0,
                UsedFflBase: true,
                AppliedFflFinishOffset: 50.0,
                new Point2D(0, 0),
                new Point2D(4000, 0),
                "WallCenterline",
                Structural: false,
                UnitSystem: "mm",
                UndoGroup: "MCP: create_wall",
                Warnings: []);

            return new PipeResponse(
                req.Id,
                Ok: true,
                Result: JsonSerializer.SerializeToElement(wallRes, VibeJson.Options),
                UndoGroup: "MCP: create_wall");
        };

        var json = await tools.CreateWallAsync(0, 0, 4000, 0, "1F", useFflBase: true, dryRun: false);
        var env = JsonSerializer.Deserialize<ToolEnvelope<CreateWallResult>>(json, VibeJson.Options)!;

        Assert.True(env.Ok);
        Assert.Single(fake.SentRequests);
        Assert.Equal(1600001L, env.Data?.Element.Id);
        Assert.Equal("uid-wall-1", env.Data?.Element.UniqueId);
        Assert.Equal("MCP: create_wall", env.UndoGroup);

        // Verify JSONL operation log was written
        var logFiles = Directory.GetFiles(logDir, "ops-*.jsonl");
        Assert.Single(logFiles);
        var logLine = File.ReadAllText(logFiles[0]);
        Assert.Contains("create_wall", logLine);
        Assert.Contains("MCP: create_wall", logLine);
    }

    [Fact]
    public async Task GetSessionInfo_ReportsEffectiveCombinedMode()
    {
        var session = MakeSession("Home_ARC", @"D:\...\Home_ARC.rvt", AccessMode.FullWrite);
        var (tools, fake, _) = CreateRig(AccessMode.InfoWrite, session);

        fake.Responder = req =>
        {
            var info = new SessionInfoResult(
                12345, "vibe-revit-mcp-12345", "Autodesk Revit 2025", "2025", "20260629", ".NET 8.0.22",
                AccessMode.FullWrite, AccessMode.FullWrite, AccessMode.FullWrite,
                AllowProtectedGeometry: false, AllowUnsafeScript: false,
                "Home_ARC", "{3D}", 999L, null, [CommandNames.Ping], session.OpenDocuments);

            return new PipeResponse(req.Id, Ok: true, Result: JsonSerializer.SerializeToElement(info, VibeJson.Options));
        };

        var json = await tools.GetSessionInfoAsync();
        using var doc = JsonDocument.Parse(json);
        var sessEl = doc.RootElement.GetProperty("data").GetProperty("session");

        Assert.Equal("fullWrite", sessEl.GetProperty("addinAccessMode").GetString());
        Assert.Equal("infoWrite", sessEl.GetProperty("serverMaxAccessMode").GetString());
        Assert.Equal("infoWrite", sessEl.GetProperty("effectiveAccessMode").GetString());
    }
}
