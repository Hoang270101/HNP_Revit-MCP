using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class Phase2Tests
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

    private static QaModelSnapshot BuildCleanHousePlan5Snapshot() => new(
        DocumentTitle: "Home_ARC_mcp-test.rvt",
        WarningCount: 0,
        Levels:
        [
            new(1, "Yard", -100),
            new(2, "1F", 400),
            new(3, "2F", 4000),
            new(4, "3F", 7280),
            new(5, "Tum", 10180)
        ],
        Rooms:
        [
            new(101, "RM-107", "Elder Bedroom", "1F", "ROOM-RM-107", "RM-107", true, 14.2, 14.5, new(new(7600, -8000, 400), new(12000, -3800, 3500))),
            new(102, "RM-106", "Common WC", "1F", "ROOM-RM-106", "RM-106", true, 3.45, 3.5, new(new(5500, -8000, 400), new(7600, -5500, 3500))),
            new(201, "RM-204", "Master WC", "2F", "ROOM-RM-204", "RM-204", true, 3.45, 6.8, new(new(5500, -8000, 4000), new(7600, -5500, 6800))),
            new(202, "RM-204B", "Shared WC", "2F", "ROOM-RM-204B", "RM-204B", true, 3.45, null, new(new(5500, -5500, 4000), new(7600, -3800, 6800))),
            new(203, "RM-205", "Child 1 Bedroom", "2F", "ROOM-RM-205", "RM-205", true, 13.8, 14.0, new(new(7600, -8000, 4000), new(12000, -3800, 6800)))
        ],
        Openings:
        [
            new(301, "Doors", "D1", "DOOR-D1", "HNP_DR_Double-Glass", "D1_1200x2800", "1F", 1200, 2800, 2850, new(0, -4000, 450)),
            new(302, "Windows", "W6", "WIN-W6", "HNP_WN_Sliding", "W6_1600x1200", "1F", 1600, 1200, 2250, new(6700, -8000, 1050)),
            new(303, "Windows", "W7", "WIN-W7", "HNP_WN_Awning", "W7_600x600", "1F", 600, 600, 2250, new(8500, -8000, 1650))
        ],
        Ceilings:
        [
            new(401, "HNP_CL_Gypsum_3100", "1F", 3150, "RM-107 - Elder Bedroom"),
            new(402, "HNP_CL_MR_2600", "1F", 2650, "RM-106 - Common WC"),
            new(403, "HNP_CL_Gypsum_2800", "2F", 2850, "RM-205 - Child 1 Bedroom")
        ],
        StructuralColumnCount: 12,
        KeyedColumnCount: 12,
        KeyedElementCount: 180,
        UnkeyedElementCount: 0,
        SampleUnkeyedIds: []);

    [Fact]
    public void RulePack_CleanHousePlan5Snapshot_AllRulesPass()
    {
        var report = QaRuleEngine.Evaluate(BuildCleanHousePlan5Snapshot(), ProjectProfile.CreateDefault());
        Assert.Equal("PASS", report.OverallStatus);
        Assert.Equal(0, report.TotalIssues);
        Assert.All(report.Rules, r => Assert.Equal("PASS", r.Status));
    }

    [Fact]
    public void RulePack_DetectsR1Stacking_R2Ceiling_R6SslLevels_R8SouthCasement_AndPrioritizes()
    {
        var baseSnap = BuildCleanHousePlan5Snapshot();
        var badSnap = baseSnap with
        {
            WarningCount = 3,
            Levels =
            [
                new(1, "Yard", -100),
                new(2, "1F", 450), // FFL mistake instead of SSL 400!
                new(3, "2F", 4000),
                new(4, "3F", 7280),
                new(5, "Tum", 10180)
            ],
            Rooms =
            [
                // 1F Bedroom directly under 2F WC -> R1 Critical
                new(101, "RM-107", "Elder Bedroom", "1F", "ROOM-RM-107", "RM-107", true, 14.0, 14.0, new(new(7600, -8000, 400), new(12000, -3800, 3500))),
                new(201, "RM-204", "Bad WC Over Bed", "2F", "ROOM-RM-204", "RM-204", true, 4.0, 4.0, new(new(8000, -7800, 4000), new(10000, -5000, 6800))),
                new(202, "RM-999", "Orphan Room", "2F", null, null, false, 0.0, null, null)
            ],
            Openings =
            [
                new(301, "Doors", "D1", "DOOR-D1", "HNP_DR_Double-Glass", "D1_1200x2800", "1F", 1200, 2800, 2850, new(0, -4000, 450)),
                // Outward casement on South boundary Y=-8000 -> R8 Major
                new(305, "Windows", "W9", "WIN-W9", "M_Window-Casement-Double", "W9_1200x1200", "1F", 1200, 1200, 2250, new(9000, -8000, 1050))
            ],
            Ceilings =
            [
                // 2500 mm SSL - 50 mm finish = 2450 mm FFL < 2550 mm fan clearance -> R2 Major
                new(401, "Low Living Ceiling", "1F", 2500, "RM-102 - Living Room")
            ],
            UnkeyedElementCount = 5,
            SampleUnkeyedIds = [901, 902]
        };

        var report = QaRuleEngine.Evaluate(badSnap, ProjectProfile.CreateDefault());
        Assert.Equal("FAIL", report.OverallStatus);
        Assert.True(report.CriticalCount >= 2); // R1 stacking + R6 SSL level
        Assert.True(report.MajorCount >= 4);    // R0 warnings + R2 ceiling + R4 unplaced + R8 south casement
        Assert.True(report.MinorCount >= 1);    // R9 unkeyed

        // Verify strict severity ordering Critical -> Major -> Minor
        for (var i = 1; i < report.PrioritizedIssues.Count; i++)
        {
            Assert.True((int)report.PrioritizedIssues[i - 1].Severity <= (int)report.PrioritizedIssues[i].Severity);
        }

        // Verify Markdown + JSON report writing
        var tmpDir = Path.Combine(Path.GetTempPath(), "VibeQaReport_" + Guid.NewGuid().ToString("N")[..8]);
        var (mdPath, jsonPath) = QaRuleEngine.WriteReportFiles(report, tmpDir, "test_qa");
        Assert.True(File.Exists(mdPath));
        Assert.True(File.Exists(jsonPath));
        Assert.Contains("R1_stacking", File.ReadAllText(mdPath));
        Assert.Contains("R6_levels", File.ReadAllText(mdPath));
    }

    [Theory]
    [InlineData("D1_1200x2800", 1200.0, 2800.0)]
    [InlineData("HNP_WN_W6_1600×1200", 1600.0, 1200.0)]
    [InlineData("Generic Wall", null, null)]
    public void TryExtractDimensionsFromTypeName_ParsesExpectedValues(string typeName, double? expW, double? expH)
    {
        var parsed = QaRuleEngine.TryExtractDimensionsFromTypeName(typeName);
        if (expW is null)
        {
            Assert.Null(parsed);
        }
        else
        {
            Assert.NotNull(parsed);
            Assert.Equal(expW.Value, parsed!.Value.WidthMm);
            Assert.Equal(expH!.Value, parsed.Value.HeightMm);
        }
    }

    [Fact]
    public async Task AutoFix_GeometryJoinHardBlockedOnHomeArc_WhileSafeInfoFixRequiresDryRunToken()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, prodDoc.Title, [prodDoc]);

        var profile = ProjectProfile.CreateDefault();
        var fake = new FakeBridge { Session = session };
        var gate = new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), profile, new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath()));
        var tools = new ModelCheckTools(new ToolExecutor(fake, gate));

        // 1. join_unjoined_walls_floors on protected Home_ARC -> HARD-BLOCKED (GeometryModify)
        var joinJson = await tools.AutoFixAsync("join_unjoined_walls_floors", dryRun: true, targetDocument: "Home_ARC");
        using (var d = JsonDocument.Parse(joinJson))
        {
            Assert.False(d.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, d.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        Assert.Empty(fake.Requests);

        // 2. Unfiltered delete_unplaced_rooms without dryRun -> CONFIRMATION_REQUIRED
        var noTokenJson = await tools.AutoFixAsync("delete_unplaced_rooms", dryRun: false, targetDocument: "Home_ARC");
        using (var d = JsonDocument.Parse(noTokenJson))
        {
            Assert.False(d.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(ErrorCodes.ConfirmationRequired, d.RootElement.GetProperty("error").GetProperty("code").GetString());
        }
        Assert.Empty(fake.Requests);

        // 3. dryRun=true -> previews & issues confirmToken; commit with token -> ALLOWED on Home_ARC (InfoWrite)
        var dryJson = await tools.AutoFixAsync("delete_unplaced_rooms", dryRun: true, targetDocument: "Home_ARC");
        string token;
        using (var d = JsonDocument.Parse(dryJson))
        {
            Assert.True(d.RootElement.GetProperty("ok").GetBoolean());
            token = d.RootElement.GetProperty("data").GetProperty("confirmToken").GetString()!;
        }

        var commitJson = await tools.AutoFixAsync("delete_unplaced_rooms", dryRun: false, confirmToken: token, targetDocument: "Home_ARC");
        Assert.True(JsonDocument.Parse(commitJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, fake.Requests.Count);
    }
}
