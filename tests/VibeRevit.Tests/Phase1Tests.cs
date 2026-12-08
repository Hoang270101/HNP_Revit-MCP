using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class Phase1Tests
{
    private sealed class FakeBridge : IPipeBridgeClient
    {
        public PipeSessionRecord? Session { get; set; }
        public List<PipeRequest> Requests { get; } = [];
        public Func<PipeRequest, PipeResponse>? Responder { get; set; }

        public IReadOnlyList<PipeSessionRecord> DiscoverSessions()
            => Session is null ? [] : [Session];
        public PipeSessionRecord? GetActiveSession(int? preferredPid = null) => Session;
        public void SelectSession(int pid) { }

        public Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
        {
            Requests.Add(request);
            return Task.FromResult(Responder?.Invoke(request) ?? new PipeResponse(request.Id, true, JsonSerializer.SerializeToElement(new { ok = true })));
        }
    }

    [Theory]
    [InlineData("Walls", "OST_Walls")]
    [InlineData("wall", "OST_Walls")]
    [InlineData("Structural Columns", "OST_StructuralColumns")]
    [InlineData("OST_Doors", "OST_Doors")]
    [InlineData("Multi-Category", "MULTI_CATEGORY")]
    public void NormalizeCategoryName_MapsFriendlyAndBuiltIn(string input, string expected)
    {
        Assert.Equal(expected, Phase1Helpers.NormalizeCategoryName(input));
    }

    [Fact]
    public void ParseHexColor_ValidAndInvalid()
    {
        var (r, g, b) = Phase1Helpers.ParseHexColor("#2F4B3C");
        Assert.Equal((byte)0x2F, r);
        Assert.Equal((byte)0x4B, g);
        Assert.Equal((byte)0x3C, b);
        Assert.Equal("#2F4B3C", Phase1Helpers.ToHexColor(r, g, b));

        var (wr, wg, wb) = Phase1Helpers.ParseHexColor("fff");
        Assert.Equal(((byte)255, (byte)255, (byte)255), (wr, wg, wb));

        Assert.Throws<ArgumentException>(() => Phase1Helpers.ParseHexColor("#ZZZZZZ"));
    }

    [Fact]
    public void CsvEscape_Sanitize_Filter_AndNormalizeZero()
    {
        Assert.Equal("plain", Phase1Helpers.EscapeCsvCell("plain"));
        Assert.Equal("\"a, \"\"b\"\"\"", Phase1Helpers.EscapeCsvCell("a, \"b\""));
        Assert.Equal("A_101_Plan", Phase1Helpers.SanitizeFileName("A:101/Plan"));

        Assert.True(Phase1Helpers.MatchesStringFilter("HNP_WA_EXT-230", "EXT", "contains"));
        Assert.True(Phase1Helpers.MatchesStringFilter("D1", "d1", "equals"));
        Assert.True(Phase1Helpers.MatchesStringFilter("", null, "empty"));
        Assert.True(Phase1Helpers.MatchesStringFilter("x", null, "notempty"));

        var normalized = Phase1Helpers.NormalizeZero(-0.0);
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(normalized));
    }

    [Fact]
    public async Task TargetProtectedName_NeverFallsBackToScratchSubstringMatch()
    {
        // Only Home_ARC_mcp-test.rvt is open, but caller explicitly requests targetDocument="Home_ARC"
        var scratchDoc = new OpenDocumentSummary("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false, false, false, false, false);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, scratchDoc.Title, [scratchDoc]);

        var profile = ProjectProfile.CreateDefault();
        var gate = new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath()));
        var fake = new FakeBridge { Session = session };
        var spike = new SpikeTools(fake, gate);

        var json = await spike.CreateWallAsync(0, 0, 2000, 0, "1F", targetDocument: "Home_ARC", dryRun: true);
        using var doc = JsonDocument.Parse(json);
        Assert.False(doc.RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, doc.RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake.Requests);
    }

    [Fact]
    public async Task InfoWriteTools_AllowedOnProtectedHomeArc_InInfoWriteMode_BlockedInReadOnly()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.InfoWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, prodDoc.Title, [prodDoc]);

        var profile = ProjectProfile.CreateDefault();
        var fake = new FakeBridge
        {
            Session = session,
            Responder = req => new PipeResponse(req.Id, true, JsonSerializer.SerializeToElement(new { documentTitle = "Home_ARC" }), UndoGroup: "MCP: apply_finishes")
        };

        // 1. ReadOnly server blocks apply_finishes
        var roExec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.ReadOnly, false, false), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var roTools = new InfoWriteTools(roExec);
        var roJson = await roTools.ApplyFinishesAsync([new RoomFinishSpec(RoomNumber: "RM-101", FloorFinish: "MAT-03")], dryRun: false);
        Assert.False(JsonDocument.Parse(roJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Empty(fake.Requests);

        // 2. InfoWrite server ALLOWS apply_finishes on protected Home_ARC (Information-First BIM!)
        var infoExec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.InfoWrite, false, false), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var infoTools = new InfoWriteTools(infoExec);
        var okJson = await infoTools.ApplyFinishesAsync([new RoomFinishSpec(RoomNumber: "RM-101", FloorFinish: "MAT-03")], dryRun: false);
        Assert.True(JsonDocument.Parse(okJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Single(fake.Requests);
        Assert.Equal(CommandNames.ApplyFinishes, fake.Requests[0].Method);
    }

    [Fact]
    public async Task BulkSetParameters_EnforcesDryRunConfirmTokenEndToEnd()
    {
        var scratchDoc = new OpenDocumentSummary("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false, false, false, false, false);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.InfoWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, scratchDoc.Title, [scratchDoc]);

        var profile = ProjectProfile.CreateDefault();
        var fake = new FakeBridge
        {
            Session = session,
            Responder = req => new PipeResponse(req.Id, true, JsonSerializer.SerializeToElement(new { documentTitle = "Home_ARC_mcp-test.rvt", succeededCount = 25 }), UndoGroup: "MCP: set_parameters")
        };

        var gate = new ServerSafetyGate(new ServerSafetyConfig(AccessMode.InfoWrite, false, false, DestructiveElementThreshold: 20), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath()));
        var tools = new InfoWriteTools(new ToolExecutor(fake, gate));

        var batch = Enumerable.Range(1, 25)
            .Select(i => new ParameterAssignment(ElementId: 1000 + i, ParameterName: "Comments", Value: $"Batch {i}"))
            .ToArray();

        // 1. Direct commit without token -> CONFIRMATION_REQUIRED
        var blockedJson = await tools.SetParametersAsync(batch, dryRun: false);
        using (var d = JsonDocument.Parse(blockedJson))
        {
            Assert.False(d.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(ErrorCodes.ConfirmationRequired, d.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        Assert.Empty(fake.Requests);

        // 2. dryRun=true -> succeeds and issues confirmToken
        var previewJson = await tools.SetParametersAsync(batch, dryRun: true);
        string token;
        using (var d = JsonDocument.Parse(previewJson))
        {
            Assert.True(d.RootElement.GetProperty("ok").GetBoolean());
            token = d.RootElement.GetProperty("data").GetProperty("confirmToken").GetString()!;
            Assert.False(string.IsNullOrWhiteSpace(token));
        }

        // 3. Commit with matching token -> succeeds!
        var commitJson = await tools.SetParametersAsync(batch, dryRun: false, confirmToken: token);
        using (var d = JsonDocument.Parse(commitJson))
        {
            Assert.True(d.RootElement.GetProperty("ok").GetBoolean());
        }
        Assert.Equal(2, fake.Requests.Count);

        // 4. Tampered batch reusing the old token -> INVALID_CONFIRMATION_TOKEN
        var tampered = batch.ToArray();
        tampered[0] = tampered[0] with { Value = "Tampered" };
        var tamperedJson = await tools.SetParametersAsync(tampered, dryRun: false, confirmToken: token);
        using (var d = JsonDocument.Parse(tamperedJson))
        {
            Assert.False(d.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(ErrorCodes.InvalidConfirmationToken, d.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
    }
}
