using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class Phase4Tests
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
            return Task.FromResult(Responder?.Invoke(request) ?? new PipeResponse(
                request.Id,
                true,
                JsonSerializer.SerializeToElement(new { documentTitle = Session?.ActiveDocumentTitle ?? "Family1.rfa" })));
        }
    }

    [Theory]
    [InlineData("length", "Length")]
    [InlineData("mm", "Length")]
    [InlineData("YesNo", "YesNo")]
    [InlineData("bool", "YesNo")]
    [InlineData("material", "Material")]
    [InlineData("int", "Integer")]
    [InlineData("string", "Text")]
    public void NormalizeSpecType_MapsAliases(string input, string expected)
    {
        Assert.Equal(expected, FamilyHelpers.NormalizeSpecType(input));
    }

    [Theory]
    [InlineData("Dimensions", "Geometry")]
    [InlineData("Geometry", "Geometry")]
    [InlineData("MaterialsFinishes", "Materials")]
    [InlineData("IdentityData", "IdentityData")]
    [InlineData("Plumbing", "Plumbing")]
    [InlineData("Other", "General")]
    public void NormalizeGroupType_MapsAliases(string input, string expected)
    {
        Assert.Equal(expected, FamilyHelpers.NormalizeGroupType(input));
    }

    [Fact]
    public void NormalizeSpecAndGroup_RejectInvalidTokens()
    {
        Assert.Throws<ArgumentException>(() => FamilyHelpers.NormalizeSpecType("BogusType"));
        Assert.Throws<ArgumentException>(() => FamilyHelpers.NormalizeGroupType("NonExistentGroup"));
    }

    [Theory]
    [InlineData("StrongReference", 13)]
    [InlineData("WeakReference", 14)]
    [InlineData("NotAReference", 12)]
    [InlineData("Left", 0)]
    [InlineData("CenterLR", 1)]
    [InlineData("Right", 2)]
    [InlineData("Front", 3)]
    [InlineData("CenterFB", 4)]
    [InlineData("Back", 5)]
    [InlineData("Bottom", 6)]
    [InlineData("Top", 8)]
    public void ParseIsReferenceValue_MapsRevitEnumIntegers(string raw, int expected)
    {
        Assert.Equal(expected, FamilyHelpers.ParseIsReferenceValue(raw));
    }

    [Fact]
    public void ParseFaceDirection_MapsStandardDirections()
    {
        Assert.Equal((1.0, 0.0, 0.0), FamilyHelpers.ParseFaceDirection("+X"));
        Assert.Equal((-1.0, 0.0, 0.0), FamilyHelpers.ParseFaceDirection("Left"));
        Assert.Equal((0.0, -1.0, 0.0), FamilyHelpers.ParseFaceDirection("Front"));
        Assert.Equal((0.0, 0.0, 1.0), FamilyHelpers.ParseFaceDirection("Top"));
        Assert.Throws<ArgumentException>(() => FamilyHelpers.ParseFaceDirection("Diagonal"));
    }

    [Fact]
    public void DiscoverAndResolveTemplates_PrioritizeEnglishMetric()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"vibe_rft_test_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRoot, "Chinese"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "English"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "English-Imperial"));

            File.WriteAllText(Path.Combine(tempRoot, "Chinese", "公制常规模型.rft"), "cn");
            File.WriteAllText(Path.Combine(tempRoot, "English-Imperial", "Generic Model.rft"), "imp");
            File.WriteAllText(Path.Combine(tempRoot, "English", "Metric Generic Model.rft"), "en-metric");
            File.WriteAllText(Path.Combine(tempRoot, "English", "Metric Furniture.rft"), "en-furn");

            var engList = FamilyHelpers.DiscoverTemplates(tempRoot, language: "English");
            Assert.Equal(2, engList.Count);
            Assert.All(engList, t => Assert.True(t.IsMetric));

            // "Generic Model" should resolve to English Metric Generic Model or exact match — wait:
            // "English-Imperial\Generic Model.rft" has exact name "Generic Model", whereas "Metric Generic Model" resolves to English!
            var resolvedMetric = FamilyHelpers.ResolveTemplatePath("Metric Generic Model", tempRoot);
            Assert.NotNull(resolvedMetric);
            Assert.Contains("English\\Metric Generic Model.rft", resolvedMetric, StringComparison.OrdinalIgnoreCase);

            // Short name "Furniture" (no imperial match) auto-matches "Metric Furniture.rft"
            var resolvedFurn = FamilyHelpers.ResolveTemplatePath("Furniture", tempRoot);
            Assert.NotNull(resolvedFurn);
            Assert.Contains("Metric Furniture.rft", resolvedFurn, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void EvaluateFamilyAudit_CategorizesHealthCleanly()
    {
        var (healthy, noFindings) = FamilyHelpers.EvaluateFamilyAudit(
            fileSizeBytes: 420_000,
            oversizedThresholdBytes: 2_000_000,
            highComplexityFormThreshold: 40,
            solidFormCount: 4,
            voidFormCount: 1,
            typeCount: 3,
            totalParameters: 8,
            unusedParameters: [],
            unconstrainedFormIds: []);

        Assert.Equal("Healthy", healthy);
        Assert.Empty(noFindings);

        var (needsCleanup, findings) = FamilyHelpers.EvaluateFamilyAudit(
            fileSizeBytes: 5_000_000,
            oversizedThresholdBytes: 2_000_000,
            highComplexityFormThreshold: 40,
            solidFormCount: 45,
            voidFormCount: 2,
            typeCount: 0,
            totalParameters: 6,
            unusedParameters: ["UnusedA", "UnusedB"],
            unconstrainedFormIds: [101, 102]);

        Assert.Equal("NeedsCleanup", needsCleanup);
        Assert.True(findings.Count >= 4);
    }

    [Fact]
    public async Task FamilyLoadIntoProject_HardBlockedOnProtectedHomeArc_AllowedOnScratch()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var scratchDoc = new OpenDocumentSummary("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false, false, false, false, false);
        var famDoc = new OpenDocumentSummary("HNP_FN_Table.rfa", @"D:\...\HNP_FN_Table.rfa", true, false, false, false, false);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, famDoc.Title, [prodDoc, scratchDoc, famDoc]);

        var fake = new FakeBridge { Session = session };
        var exec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var tools = new FamilyTools(exec);

        // Loading into protected Home_ARC MUST be hard-blocked before hitting Revit!
        var blockedJson = await tools.LoadIntoProjectAsync("Home_ARC", sourceFamilyDocument: famDoc.Title, dryRun: true);
        var blockedCode = JsonDocument.Parse(blockedJson).RootElement.GetProperty("error").GetProperty("code").GetString();
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, blockedCode);
        Assert.Empty(fake.Requests);

        // Loading into scratch Home_ARC_mcp-test.rvt MUST pass safety gate!
        var okJson = await tools.LoadIntoProjectAsync("Home_ARC_mcp-test.rvt", sourceFamilyDocument: famDoc.Title, dryRun: true);
        Assert.True(JsonDocument.Parse(okJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Single(fake.Requests);
        Assert.Equal(CommandNames.FamilyLoadIntoProject, fake.Requests[0].Method);
    }

    [Fact]
    public async Task FamilyNewFromTemplate_AllowedWhenHomeArcIsActive_RequiresFullWrite()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var fullSession = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, prodDoc.Title, [prodDoc]);

        var fake = new FakeBridge { Session = fullSession };
        var fullExec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var fullTools = new FamilyTools(fullExec);

        // Creating a new .rfa works even when Home_ARC is active because it does NOT modify Home_ARC.
        var okJson = await fullTools.NewFromTemplateAsync("Metric Generic Model", savePath: @"D:\temp\HNP_FN_Test.rfa", dryRun: true);
        Assert.True(JsonDocument.Parse(okJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Single(fake.Requests);

        // In InfoWrite mode, creating a new family (GeometryNew) is blocked.
        var infoSession = fullSession with { AccessMode = AccessMode.InfoWrite };
        var fakeInfo = new FakeBridge { Session = infoSession };
        var infoExec = new ToolExecutor(fakeInfo, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.InfoWrite, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var infoTools = new FamilyTools(infoExec);

        var blockedJson = await infoTools.NewFromTemplateAsync("Metric Generic Model", dryRun: true);
        Assert.Equal(ErrorCodes.InsufficientWriteTier, JsonDocument.Parse(blockedJson).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fakeInfo.Requests);
    }

    [Fact]
    public async Task FamilyWriteTiers_EnforceInfoWriteVsFullWriteVsReadOnly()
    {
        var famDoc = new OpenDocumentSummary("HNP_FN_Bench.rfa", @"D:\...\HNP_FN_Bench.rfa", true, false, false, false, false);
        var infoSession = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.InfoWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, famDoc.Title, [famDoc]);

        var fake = new FakeBridge { Session = infoSession };
        var exec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.InfoWrite, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var tools = new FamilyTools(exec);

        // InfoWrite allows adding family parameters
        var paramJson = await tools.AddParametersAsync([new FamilyParameterSpec("Width", "Length", "Geometry")], dryRun: true);
        Assert.True(JsonDocument.Parse(paramJson).RootElement.GetProperty("ok").GetBoolean());

        // InfoWrite blocks creating solid forms (GeometryNew)
        var formJson = await tools.CreateFormAsync("Extrusion", true, profilePoints: [new(0, 0), new(500, 0), new(500, 500), new(0, 500)], dryRun: true);
        Assert.Equal(ErrorCodes.InsufficientWriteTier, JsonDocument.Parse(formJson).RootElement.GetProperty("error").GetProperty("code").GetString());

        // ReadOnly allows family_flex_test and audit_families (both strictly non-destructive Read tier)
        var roSession = infoSession with { AccessMode = AccessMode.ReadOnly };
        var fakeRo = new FakeBridge { Session = roSession };
        var roExec = new ToolExecutor(fakeRo, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.ReadOnly, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var roTools = new FamilyTools(roExec);

        var flexJson = await roTools.FlexTestAsync();
        var auditJson = await roTools.AuditFamiliesAsync();
        Assert.True(JsonDocument.Parse(flexJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.True(JsonDocument.Parse(auditJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, fakeRo.Requests.Count);
    }
}
