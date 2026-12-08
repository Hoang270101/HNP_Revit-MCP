using System.Text.Json;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Scripting;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class Phase5Tests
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
                JsonSerializer.SerializeToElement(new { documentTitle = Session?.ActiveDocumentTitle ?? "doc" })));
        }
    }

    [Fact]
    public void PipeSlopeHelpers_ComputeExactSanitaryDrainDrop()
    {
        var start = new Point3D(0, 0, -100);
        var flatEnd = new Point3D(4000, 0, -100);

        // -2.0% slope over 4000 mm = -80 mm drop (TCVN 4474 sanitary drain)
        var slopedEnd = Phase5Helpers.ApplySlopeToEndPoint(start, flatEnd, -2.0);
        Assert.Equal(-180.0, slopedEnd.Z, precision: 3);
        Assert.Equal(-2.0, Phase5Helpers.ComputeSlopePercent(start, slopedEnd));

        // Vertical riser returns null slope
        Assert.Null(Phase5Helpers.ComputeSlopePercent(new Point3D(1000, 1000, 0), new Point3D(1000, 1000, 3200)));
    }

    [Theory]
    [InlineData("#FF3B30", 255, 59, 48)]
    [InlineData("00AACC", 0, 170, 204)]
    public void ParseHexColor_ParsesValidRgb(string hex, byte r, byte g, byte b)
    {
        Assert.Equal((r, g, b), Phase5Helpers.ParseHexColor(hex));
    }

    [Fact]
    public void ParseHexColor_RejectsInvalidInput()
    {
        Assert.Throws<ArgumentException>(() => Phase5Helpers.ParseHexColor("red"));
        Assert.Throws<ArgumentException>(() => Phase5Helpers.ParseHexColor("#12345"));
    }

    [Fact]
    public void ComputeAutoSheetPositionsMm_PlacesAllInsidePrintableArea()
    {
        var pts = Phase5Helpers.ComputeAutoSheetPositionsMm(4, 420.0, 297.0);
        Assert.Equal(4, pts.Count);
        Assert.All(pts, p =>
        {
            Assert.InRange(p.X, 25.0, 355.0);
            Assert.InRange(p.Y, 20.0, 277.0);
        });
        // All 4 positions must be distinct
        Assert.Equal(4, pts.Distinct().Count());
    }

    [Fact]
    public void CheckForbiddenScriptPatterns_BlocksWallFlip()
    {
        Assert.NotNull(Phase5Helpers.CheckForbiddenScriptPatterns("wall.Flip();"));
        Assert.NotNull(Phase5Helpers.CheckForbiddenScriptPatterns("w . Flip ( ) ;"));
        Assert.Null(Phase5Helpers.CheckForbiddenScriptPatterns("return doc.Title;"));
    }

    [Fact]
    public void RevitScriptCompiler_CompilesValidCSharpAndReportsLineDiagnosticsOnError()
    {
        var compiler = new RevitScriptCompiler();
        var nugetRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
        var api25 = Path.Combine(nugetRoot, "nice3point.revit.api.revitapi", "2025.4.60", "ref", "net8.0-windows7.0", "RevitAPI.dll");
        var ui25 = Path.Combine(nugetRoot, "nice3point.revit.api.revitapiui", "2025.4.60", "ref", "net8.0-windows7.0", "RevitAPIUI.dll");

        // Compile syntax error test (always runs even without Revit refs)
        var bad = compiler.Compile("int x = ;", File.Exists(api25) ? api25 : null, File.Exists(ui25) ? ui25 : null, null);
        Assert.False(bad.Succeeded);
        Assert.Contains(bad.Diagnostics, d => d.Severity == "Error" && d.Line >= 1);

        // Compile valid Revit API snippet when reference assemblies are available
        if (File.Exists(api25) && File.Exists(ui25))
        {
            var ok = compiler.Compile(
                "log(doc.Title); return new FilteredElementCollector(doc).OfClass(typeof(Level)).GetElementCount();",
                api25,
                ui25,
                null);
            Assert.True(ok.Succeeded, string.Join("; ", ok.Diagnostics.Select(d => $"{d.Id}:{d.Message}")));
            Assert.NotNull(ok.AssemblyBytes);
            Assert.True(ok.AssemblyBytes!.Length > 512);
        }
    }

    [Fact]
    public async Task MepToolsBlockedOnProtectedModels_DocumentationToolsAllowedInInfoWrite()
    {
        var prodMep = new OpenDocumentSummary("Home_MEP", @"D:\...\Home_MEP.rvt", false, false, false, false, true);
        var prodArc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var session = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, prodArc.Title, [prodArc, prodMep]);

        var fake = new FakeBridge { Session = session };
        var exec = new ToolExecutor(fake, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var mepTools = new MepTools(exec);
        var docTools = new DocumentationAndScriptTools(exec, new RevitScriptCompiler());

        // MEP geometry writes MUST be hard-blocked on protected Home_MEP
        var pipeJson = await mepTools.CreatePipesAsync("1F", [new PipeSegmentSpec(new(0, 0, 0), new(2000, 0, 0))], dryRun: true, targetDocument: "Home_MEP");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(pipeJson).RootElement.GetProperty("error").GetProperty("code").GetString());

        var connJson = await mepTools.ConnectMepElementsAsync([new MepConnectionPairSpec(10, 11)], dryRun: true, targetDocument: "Home_MEP");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(connJson).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake.Requests);

        // Documentation tools (InfoWrite) ARE permitted on Home_ARC
        var sheetJson = await docTools.CreateSheetsAsync([new CreateSheetSpec("A-999", "QA Review")], dryRun: true, targetDocument: "Home_ARC");
        Assert.True(JsonDocument.Parse(sheetJson).RootElement.GetProperty("ok").GetBoolean());

        var overrideJson = await docTools.SetViewOverridesAsync("ARCH_1F", [new ElementGraphicOverrideSpec([101L], SurfaceFillHex: "#FF3B30")], dryRun: true, targetDocument: "Home_ARC");
        Assert.True(JsonDocument.Parse(overrideJson).RootElement.GetProperty("ok").GetBoolean());
        Assert.Equal(2, fake.Requests.Count);
    }

    [Fact]
    public async Task RunRevitScript_EnforcesDoubleOptIn_FullWrite_ProtectedGuard_And_NoFlip()
    {
        var prodDoc = new OpenDocumentSummary("Home_ARC", @"D:\...\Home_ARC.rvt", false, false, false, false, true);
        var scratchDoc = new OpenDocumentSummary("Home_ARC_mcp-test.rvt", @"D:\...\Home_ARC_mcp-test.rvt.rvt", false, false, false, false, false);

        // Case 1: Disabled by default (server AllowUnsafeScript=false, ribbon AllowUnsafeScript=false)
        var sessOff = new PipeSessionRecord(1, "p", "Revit 2025", "2025", "b", ".NET 8", AccessMode.FullWrite, false, false, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, scratchDoc.Title, [prodDoc, scratchDoc]);
        var fake1 = new FakeBridge { Session = sessOff };
        var exec1 = new ToolExecutor(fake1, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, false, AllowUnsafeScript: false), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var tools1 = new DocumentationAndScriptTools(exec1, new RevitScriptCompiler());

        var blocked1 = await tools1.RunRevitScriptAsync("return doc.Title;");
        Assert.Equal(ErrorCodes.InsufficientWriteTier, JsonDocument.Parse(blocked1).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake1.Requests);

        // Case 2: Both server and ribbon AllowUnsafeScript=true, FullWrite, but targeting PROTECTED Home_ARC -> HARD-BLOCKED!
        var sessOn = sessOff with { AllowUnsafeScript = true };
        var fake2 = new FakeBridge { Session = sessOn };
        var exec2 = new ToolExecutor(fake2, new ServerSafetyGate(new ServerSafetyConfig(AccessMode.FullWrite, AllowProtectedGeometry: false, AllowUnsafeScript: true), ProjectProfile.CreateDefault(), new ConfirmationTokenService(), new OperationLogger(Path.GetTempPath())));
        var tools2 = new DocumentationAndScriptTools(exec2, new RevitScriptCompiler());

        var blockedProd = await tools2.RunRevitScriptAsync("return doc.Title;", targetDocument: "Home_ARC");
        Assert.Equal(ErrorCodes.ProtectedDocumentBlocked, JsonDocument.Parse(blockedProd).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake2.Requests);

        // Case 3: Both AllowUnsafeScript=true on scratch, but calling .Flip() -> BLOCKED!
        var blockedFlip = await tools2.RunRevitScriptAsync("wall.Flip();", targetDocument: scratchDoc.Title);
        Assert.Equal(ErrorCodes.InvalidArguments, JsonDocument.Parse(blockedFlip).RootElement.GetProperty("error").GetProperty("code").GetString());
        Assert.Empty(fake2.Requests);
    }
}
