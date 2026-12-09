using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Scripting;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class DocumentationAndScriptTools
{
    private readonly ToolExecutor _exec;
    private readonly RevitScriptCompiler _compiler;

    public DocumentationAndScriptTools(ToolExecutor exec, RevitScriptCompiler compiler)
    {
        _exec = exec;
        _compiler = compiler;
    }

    [McpServerTool(Name = "doc_create_views", Title = "Create Views", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create FloorPlan, CeilingPlan, Section, Elevation, or 3D views (InfoWrite).")]
    public Task<string> CreateViewsAsync(
        CreateViewSpec[] views,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = views ?? [];
        var req = new CreateViewsRequest(list, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("doc_create_views", CommandNames.CreateViews, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "doc_configure_view", Title = "Configure View", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Set view Scale, DetailLevel, DisplayStyle, ViewTemplate, CropBox, hidden categories (InfoWrite).")]
    public Task<string> ConfigureViewAsync(
        string viewName,
        int? scale = null,
        [Description("Coarse|Medium|Fine.")] string? detailLevel = null,
        [Description("Wireframe|HiddenLine|Shaded|ConsistentColors|Realistic|Textures.")] string? displayStyle = null,
        string? viewTemplateName = null,
        bool clearViewTemplate = false,
        bool? cropBoxActive = null,
        bool? cropBoxVisible = null,
        string[]? hideCategories = null,
        string[]? unhideCategories = null,
        bool resetTemporaryHideIsolate = false,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("doc_configure_view", CommandNames.ConfigureView, WriteTier.InfoWrite, new ConfigureViewRequest(viewName, scale, detailLevel, displayStyle, viewTemplateName, clearViewTemplate, cropBoxActive, cropBoxVisible, hideCategories, unhideCategories, resetTemporaryHideIsolate, dryRun, targetDocument), targetDocument, dryRun, affectedCount: 1, ct: ct);

    [McpServerTool(Name = "doc_create_sheets", Title = "Create Sheets", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create ViewSheets with titleblock (auto-prefers HNP_TB_*) and metadata (InfoWrite).")]
    public Task<string> CreateSheetsAsync(
        CreateSheetSpec[] sheets,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = sheets ?? [];
        return _exec.ExecuteWriteAsync("doc_create_sheets", CommandNames.CreateSheets, WriteTier.InfoWrite, new CreateSheetsRequest(list, dryRun, targetDocument), targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "doc_place_views_on_sheet", Title = "Place Views on Sheet", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Place views/schedules on a sheet at explicit mm positions or auto grid (InfoWrite).")]
    public Task<string> PlaceViewsOnSheetAsync(
        string sheetNumber,
        SheetViewportPlacementSpec[] placements,
        double sheetWidthMm = 420.0,
        double sheetHeightMm = 297.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = placements ?? [];
        return _exec.ExecuteWriteAsync("doc_place_views_on_sheet", CommandNames.PlaceViewsOnSheet, WriteTier.InfoWrite, new PlaceViewsOnSheetRequest(sheetNumber, list, sheetWidthMm, sheetHeightMm, dryRun, targetDocument), targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "doc_tag_elements", Title = "Tag Elements / Rooms", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-tag elementIds or untagged visible category items/Rooms in a 2D view (InfoWrite).")]
    public Task<string> TagElementsAsync(
        string viewName,
        long[]? elementIds = null,
        string? category = null,
        bool onlyUntagged = true,
        string? tagTypeName = null,
        bool addLeader = false,
        [Description("Horizontal|Vertical|AnyModelDirection.")] string orientation = "Horizontal",
        double offsetX = 0.0,
        double offsetY = 0.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new TagElementsRequest(viewName, elementIds, category, onlyUntagged, tagTypeName, addLeader, orientation, offsetX, offsetY, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("doc_tag_elements", CommandNames.TagElements, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, elementIds?.Length ?? 1), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "doc_add_dimensions", Title = "Add Linear Dimensions", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Auto-dimension X/Y/Both grid chains or parallel elements in a 2D view (InfoWrite).")]
    public Task<string> AddDimensionsAsync(
        string viewName,
        [Description("Grids|Elements.")] string mode = "Grids",
        [Description("X|Y|Both.")] string gridAxis = "X",
        long[]? elementIds = null,
        Point2D? dimensionLineStart = null,
        Point2D? dimensionLineEnd = null,
        double lineOffset = 1200.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
        => _exec.ExecuteWriteAsync("doc_add_dimensions", CommandNames.AddDimensions, WriteTier.InfoWrite, new AddDimensionsRequest(viewName, mode, gridAxis, elementIds, dimensionLineStart, dimensionLineEnd, lineOffset, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem), targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);

    [McpServerTool(Name = "doc_add_annotations", Title = "Add Text & Detail Lines", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add TextNotes (+ optional leaders) and DetailLines in a 2D view (InfoWrite).")]
    public Task<string> AddAnnotationsAsync(
        string viewName,
        TextNoteSpec[]? textNotes = null,
        DetailLineSpec[]? detailLines = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new AddAnnotationsRequest(viewName, textNotes, detailLines, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        var total = (textNotes?.Length ?? 0) + (detailLines?.Length ?? 0);
        return _exec.ExecuteWriteAsync("doc_add_annotations", CommandNames.AddAnnotations, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, total), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "doc_view_overrides", Title = "Set Graphic Overrides", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Apply or clear RGB solid fill, line color, transparency, halftone overrides in a view (InfoWrite).")]
    public Task<string> SetViewOverridesAsync(
        string viewName,
        ElementGraphicOverrideSpec[] overrides,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = overrides ?? [];
        var elemCount = list.Sum(o => o.ElementIds?.Count ?? 0);
        return _exec.ExecuteWriteAsync("doc_view_overrides", CommandNames.SetViewOverrides, WriteTier.InfoWrite, new SetViewOverridesRequest(viewName, list, dryRun, targetDocument), targetDocument, dryRun, affectedCount: Math.Max(1, elemCount), ct: ct);
    }

    [McpServerTool(Name = "dev_run_script", Title = "Run C# Revit Script (Unsafe)", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("UNSAFE ESCAPE HATCH (opt-in): compiles C# out-of-process with Roslyn and runs in collectible ALC (requires VIBE_REVIT_ALLOW_SCRIPT=1, ribbon Script ON, FullWrite; default dryRun=true).")]
    public async Task<string> RunRevitScriptAsync(
        [Description("C# body with (uiApp, doc, log, ct).")] string code,
        bool wrapInTransaction = true,
        [Description("Dry-run preview (default true).")] bool dryRun = true,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        var liveSession = _exec.Bridge.GetActiveSession();
        var preErr = _exec.Safety.PreCheck(
            "dev_run_script",
            WriteTier.UnsafeScript,
            targetDocument,
            liveSession,
            dryRun: dryRun,
            affectedCount: 1);

        if (preErr is not null)
        {
            _exec.Safety.LogOperation("dev_run_script", WriteTier.UnsafeScript, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, null, false, preErr, new { codeLength = code?.Length ?? 0 }, sw.ElapsedMilliseconds);
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: preErr, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        var forbidden = Phase5Helpers.CheckForbiddenScriptPatterns(code);
        if (forbidden is not null)
        {
            var err = new StructuredError(ErrorCodes.InvalidArguments, forbidden);
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: err, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        if (liveSession is null || string.IsNullOrWhiteSpace(liveSession.RevitApiDllPath))
        {
            var err = new StructuredError(
                ErrorCodes.BridgeUnavailable,
                "Cannot compile Revit script because no active Revit session reporting RevitApiDllPath was found.",
                Suggestion: "Ensure Revit 2025/2026/2027 is open with VibeRevit Add-in v2.5+ running.");
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: err, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        var compiled = _compiler.Compile(
            code,
            liveSession.RevitApiDllPath,
            liveSession.RevitApiUiDllPath,
            liveSession.DotNetAssemblyDir);

        if (!compiled.Succeeded || compiled.AssemblyBytes is null)
        {
            var firstErrors = string.Join("; ", compiled.Diagnostics.Where(d => d.Severity == "Error").Take(5).Select(d => $"L{d.Line}:C{d.Column} {d.Id}: {d.Message}"));
            var err = new StructuredError(
                ErrorCodes.ScriptCompilationFailed,
                $"C# script failed to compile ({compiled.Diagnostics.Count(d => d.Severity == "Error")} error(s)): {firstErrors}",
                Cause: JsonSerializer.Serialize(compiled.Diagnostics, VibeJson.Options),
                Suggestion: "Fix the C# compiler errors and retry with dryRun=true.");
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: err, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        var req = new RunRevitScriptRequest(
            code,
            Convert.ToBase64String(compiled.AssemblyBytes),
            compiled.EntryTypeName,
            wrapInTransaction,
            dryRun,
            targetDocument,
            unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);

        return await _exec.ExecuteWriteAsync(
            "dev_run_script",
            CommandNames.RunRevitScript,
            WriteTier.UnsafeScript,
            req,
            targetDocument,
            dryRun,
            affectedCount: 1,
            unitSystem: unitSystem,
            timeoutMs: 120_000,
            ct: ct).ConfigureAwait(false);
    }
}
