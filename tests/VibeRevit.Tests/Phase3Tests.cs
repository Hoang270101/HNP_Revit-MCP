using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class Phase3Tests
{
    private sealed class FakeBridge : IPipeBridgeClient
    {
        public PipeSessionRecord? Session { get; set; }
        public List<PipeRequest> Requests { get; } = [];
        public Func<PipeRequest, PipeResponse>? Responder { get; set; }

        public IReadOnlyList<PipeSessionRecord> DiscoverSessions() => Session is null ? [] : [Session];
        public PipeSessionRecord? GetActiveSession(int? preferredPid = null) => Session;
        public void SelectSession(int pid) { }

        public Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(Responder?.Invoke(request) ?? new PipeResponse(request.Id, true, JsonSerializer.SerializeToElement(new { documentTitle = Session?.ActiveDocumentTitle ?? "doc" })));
        }
    }

    [Fact]
    public void NormalizePolygon_DeduplicatesAndRejectsCollinear()
    {
        var rectWithDupAndClose = new Point2D[]
        {
            new(0, 0), new(0, 0), new(4000, 0), new(4000, -3800), new(0, -3800), new(0, 0)
        };
        var clean = Geometry2D.NormalizePolygon(rectWithDupAndClose);
        Assert.Equal(4, clean.Count);
        Assert.Equal(15_200_000.0, Math.Abs(Geometry2D.SignedArea(clean)), precision: 2);

        // Collinear points must throw
        Assert.Throws<ArgumentException>(() =>
            Geometry2D.NormalizePolygon([new(0, 0), new(1000, 0), new(2000, 0)]));
    }

    [Fact]
    public void ExpandPolyline_OpenVsClosed()
    {
        var pts = new Point2D[] { new(0, 0), new(4000, 0), new(4000, -3800) };
        Assert.Equal(2, Geometry2D.ExpandPolyline(pts, closed: false).Count);
        Assert.Equal(3, Geometry2D.ExpandPolyline(pts, closed: true).Count);
    }

    [Fact]
    public void BoundingBoxShift_DetectsZeroVs230MmWallFlip()
    {
        var a = new BoundingBoxInfo(new(0, -230, 400), new(4000, 0, 3500));
        var same = new BoundingBoxInfo(new(0, -230, 400), new(4000, 0, 3500));
        var flipped = new BoundingBoxInfo(new(0, 0, 400), new(4000, 230, 3500));

        Assert.Equal(0.0, Geometry2D.ComputeMaxBoundingBoxShiftMm(a, same));
        Assert.Equal(230.0, Geometry2D.ComputeMaxBoundingBoxShiftMm(a, flipped));
    }

    [Theory]
    [InlineData("HNP_WA_EXT-230", "HNP_WA_EXT-230_Rev")]
    [InlineData("HNP_WA_EXT-230_Rev", "HNP_WA_EXT-230")]
    public void ResolveReversedWallTypeName_TogglesSuffix(string input, string expected)
    {
        Assert.Equal(expected, Geometry2D.ResolveReversedWallTypeName(input));
    }

    [Fact]
    public async Task GeometryToolsAndGeometryBatch_HardBlockedOnProtectedHomeArc()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, prodDoc.Title, [prodDoc]);

        var profile = ProjectProfile.CreateDefault();
        var fake = new FakeBridge { Session = session };
        var exec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));

        var modelTools = new ModellingTools(exec);
        var editTools = new EditAndBatchTools(exec);

        // 1. create_floors blocked on Home_ARC
        var floorJson = await modelTools.CreateFloorsAsync("1F", [new(0, 0), new(4000, 0), new(4000, -3800), new(0, -3800)], dryRun: true, targetDocument: "Home_ARC");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(floorJson).RootElement.GetProperty("error").GetProperty("code").GetString());

        // 2. delete_elements blocked on Home_ARC
        var delJson = await editTools.DeleteElementsAsync([123L], dryRun: true, targetDocument: "Home_ARC");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(delJson).RootElement.GetProperty("error").GetProperty("code").GetString());

        // 3. batch_execute hiding a geometry step blocked on Home_ARC!
        var geomBatchJson = await editTools.BatchExecuteAsync([
            new BatchStepSpec(CommandNames.SetParameters),
            new BatchStepSpec(CommandNames.CreateWalls)
        ], dryRun: true, targetDocument: "Home_ARC");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(geomBatchJson).RootElement.GetProperty("error").GetProperty("code").GetString());

        Assert.Empty(fake.Requests);

        // 4. fix_wall_finish_side IS allowed on Home_ARC (InfoWrite, non-destructive zero-shift)
        var fixJson = await editTools.FixWallFinishSideAsync([1542646L], dryRun: true, targetDocument: "Home_ARC");
        Assert.True(JsonDocument.Parse(fixJson).RootElement.GetProperty("ok").GetBoolean());

        // 5. Info-only batch_execute IS allowed on Home_ARC
        var infoBatchJson = await editTools.BatchExecuteAsync([
            new BatchStepSpec(CommandNames.SetParameters),
            new BatchStepSpec(CommandNames.UpsertMaterials)
        ], dryRun: true, targetDocument: "Home_ARC");
        Assert.True(JsonDocument.Parse(infoBatchJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task BulkDelete_OnScratchModel_EnforcesDryRunConfirmToken()
    {
        var scratchDoc = new OpenDocumentSummary("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false, false, false, false, false);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, scratchDoc.Title, [scratchDoc]);

        var profile = ProjectProfile.CreateDefault();
        var fake = new FakeBridge { Session = session };
        var exec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false, DestructiveElementThreshold: 20), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var editTools = new EditAndBatchTools(exec);

        var ids = Enumerable.Range(1, 25).Select(i => (long)(2000 + i)).ToArray();

        // Direct commit without token -> CONFIRMATION_REQUIRED
        var blocked = await editTools.DeleteElementsAsync(ids, dryRun: false);
        Assert.Equal(ErrorCodes.ConfirmationRequired, JsonDocument.Parse(blocked).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake.Requests);

        // dryRun -> issues confirmToken
        var dry = await editTools.DeleteElementsAsync(ids, dryRun: true);
        var token = JsonDocument.Parse(dry).RootElement.GetProperty("data").GetProperty("confirmToken").GetString()!;
        Assert.False(string.IsNullOrWhiteSpace(token));

        // Commit with token -> succeeds
        var commit = await editTools.DeleteElementsAsync(ids, dryRun: false, confirmToken: token);
        Assert.True(JsonDocument.Parse(commit).RootElement.GetProperty("ok").GetBoolean());
    }
}
