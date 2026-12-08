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

    // =====================================================================
    // Phase 5B: Documentation (Views, Sheets, Tags, Dimensions, Annotations)
    // All InfoWrite — safe alongside human 3D modeling!
    // =====================================================================

    [McpServerTool(Name = "create_views", Title = "Create Plan / Ceiling / Section / Elevation / 3D Views", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create FloorPlan, CeilingPlan, Section, Elevation, or 3D isometric views with optional scale and ViewTemplate. Classified InfoWrite (non-destructive documentation layer).")]
    public Task<string> CreateViewsAsync(
        [Description("List of view creation specs (viewKind='FloorPlan|CeilingPlan|Section|Elevation|3D', name, levelName, sectionStart/End/Depth/MinZ/MaxZ, elevationMarkerPoint/Index, scale, viewTemplateName).")] CreateViewSpec[] views,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = views ?? [];
        var req = new CreateViewsRequest(list, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("create_views", CommandNames.CreateViews, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "configure_view", Title = "Configure View Scale, Style, Template & Visibility", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Configure an existing view's Scale, DetailLevel (Coarse/Medium/Fine), DisplayStyle (Wireframe/HiddenLine/Shaded/ConsistentColors/Realistic), ViewTemplate, CropBox, hidden categories, or reset temporary hide/isolate. InfoWrite tier.")]
    public Task<string> ConfigureViewAsync(
        [Description("Target view name (exact or partial).")] string viewName,
        [Description("Optional scale denominator (e.g., 50 for 1:50, 100 for 1:100).")] int? scale = null,
        [Description("Optional DetailLevel: Coarse, Medium, or Fine.")] string? detailLevel = null,
        [Description("Optional DisplayStyle: Wireframe, HiddenLine, Shaded, ConsistentColors, Realistic, or Textures.")] string? displayStyle = null,
        [Description("Optional ViewTemplate name to apply.")] string? viewTemplateName = null,
        [Description("Clear any assigned ViewTemplate (default false).")] bool clearViewTemplate = false,
        [Description("Optional CropBoxActive flag.")] bool? cropBoxActive = null,
        [Description("Optional CropBoxVisible flag.")] bool? cropBoxVisible = null,
        [Description("Optional category names to hide in this view.")] string[]? hideCategories = null,
        [Description("Optional category names to unhide in this view.")] string[]? unhideCategories = null,
        [Description("Disable Temporary Hide/Isolate mode if active (default false).")] bool resetTemporaryHideIsolate = false,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ConfigureViewRequest(
            viewName, scale, detailLevel, displayStyle, viewTemplateName, clearViewTemplate,
            cropBoxActive, cropBoxVisible, hideCategories, unhideCategories, resetTemporaryHideIsolate,
            dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("configure_view", CommandNames.ConfigureView, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "create_sheets", Title = "Create Drawing Sheets", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create ViewSheets with SheetNumber, SheetName, titleblock (auto-prefers HNP_TB_* if omitted), Drawn By, Checked By, Issue Date, VH_Key, and custom string parameters. InfoWrite tier.")]
    public Task<string> CreateSheetsAsync(
        [Description("List of sheet specifications (sheetNumber, sheetName, optional titleBlockName, drawnBy, checkedBy, issueDate, vhKey, customParameters).")] CreateSheetSpec[] sheets,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = sheets ?? [];
        var req = new CreateSheetsRequest(list, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("create_sheets", CommandNames.CreateSheets, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "place_views_on_sheet", Title = "Place Views & Schedules on Sheet", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Place one or more Views (Viewport) or ViewSchedules (ScheduleSheetInstance) onto an existing ViewSheet at explicit sheet mm coordinates or automatic grid layout. InfoWrite tier.")]
    public Task<string> PlaceViewsOnSheetAsync(
        [Description("Target existing sheet number (e.g., 'A-101').")] string sheetNumber,
        [Description("Views/schedules to place (viewOrScheduleName, optional sheetPositionMm, isSchedule).")] SheetViewportPlacementSpec[] placements,
        [Description("Sheet width in mm for auto-layout when sheetPositionMm is omitted (default 420 = A3).")] double sheetWidthMm = 420.0,
        [Description("Sheet height in mm for auto-layout when sheetPositionMm is omitted (default 297 = A3).")] double sheetHeightMm = 297.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = placements ?? [];
        var req = new PlaceViewsOnSheetRequest(sheetNumber, list, sheetWidthMm, sheetHeightMm, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("place_views_on_sheet", CommandNames.PlaceViewsOnSheet, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, list.Length), ct: ct);
    }

    [McpServerTool(Name = "tag_elements", Title = "Tag Elements or Rooms in View", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Batch-create IndependentTags (or RoomTags for Rooms) in a view for explicit elementIds or all untagged visible elements of a category (e.g., 'Doors', 'Windows', 'Rooms', 'Walls', 'PlumbingFixtures'). InfoWrite tier.")]
    public Task<string> TagElementsAsync(
        [Description("Target 2D view name.")] string viewName,
        [Description("Optional explicit 64-bit ElementIds to tag (overrides category).")] long[]? elementIds = null,
        [Description("Optional category name when elementIds is omitted (e.g., 'Doors', 'Windows', 'Rooms').")] string? category = null,
        [Description("Skip elements already tagged in this view (default true).")] bool onlyUntagged = true,
        [Description("Optional tag Family or Type name (uses default category tag when omitted).")] string? tagTypeName = null,
        [Description("Attach straight leader line (default false).")] bool addLeader = false,
        [Description("Tag orientation: Horizontal (default), Vertical, or AnyModelDirection.")] string orientation = "Horizontal",
        [Description("Tag head X offset from element anchor in unitSystem (default 0).")] double offsetX = 0.0,
        [Description("Tag head Y offset from element anchor in unitSystem (default 0).")] double offsetY = 0.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new TagElementsRequest(
            viewName, elementIds, category, onlyUntagged, tagTypeName, addLeader, orientation,
            offsetX, offsetY, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        var count = elementIds?.Length ?? 1;
        return _exec.ExecuteWriteAsync("tag_elements", CommandNames.TagElements, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, count), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "add_dimensions", Title = "Add Linear Dimensions (Grid Chains / Elements)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create linear dimensions in a 2D view: auto-dimension X/Y/Both grid chains (mode='Grids') or explicit parallel elements/walls/grids (mode='Elements'). InfoWrite tier.")]
    public Task<string> AddDimensionsAsync(
        [Description("Target 2D view name.")] string viewName,
        [Description("Dimension mode: 'Grids' (default) or 'Elements'.")] string mode = "Grids",
        [Description("For Grids mode: 'X' (vertical grids along X), 'Y' (horizontal grids along Y), or 'Both'.")] string gridAxis = "X",
        [Description("For Elements mode: >= 2 parallel element IDs (walls or grids).")] long[]? elementIds = null,
        [Description("Optional explicit dimension line start (2D).")] Point2D? dimensionLineStart = null,
        [Description("Optional explicit dimension line end (2D).")] Point2D? dimensionLineEnd = null,
        [Description("Offset distance outside grid extents for auto grid-chain placement in unitSystem (default 1200).")] double lineOffset = 1200.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new AddDimensionsRequest(
            viewName, mode, gridAxis, elementIds, dimensionLineStart, dimensionLineEnd,
            lineOffset, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("add_dimensions", CommandNames.AddDimensions, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: 1, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "add_annotations", Title = "Add Text Notes & Detail Lines", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Add TextNotes (with optional straight leaders) and DetailLines in a 2D view. InfoWrite tier.")]
    public Task<string> AddAnnotationsAsync(
        [Description("Target 2D view name.")] string viewName,
        [Description("Optional text notes (point, text, optional textNoteTypeName, widthMm, leaderEndPoint).")] TextNoteSpec[]? textNotes = null,
        [Description("Optional 2D detail lines (start, end, optional lineStyleName).")] DetailLineSpec[]? detailLines = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new AddAnnotationsRequest(viewName, textNotes, detailLines, dryRun, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        var total = (textNotes?.Length ?? 0) + (detailLines?.Length ?? 0);
        return _exec.ExecuteWriteAsync("add_annotations", CommandNames.AddAnnotations, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, total), unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "set_view_overrides", Title = "Apply Graphic Color Overrides in View", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Non-destructively apply (or clear) per-element OverrideGraphicSettings (surface/cut solid fill hex color, projection line hex color, transparency, halftone) in a view — ideal for highlighting QA findings or design zones without changing 3D geometry. InfoWrite tier.")]
    public Task<string> SetViewOverridesAsync(
        [Description("Target view name.")] string viewName,
        [Description("Override groups (elementIds, surfaceFillHex '#RRGGBB', cutFillHex, projectionLineHex, surfaceTransparency 0-100, halftone, clearOverrides).")] ElementGraphicOverrideSpec[] overrides,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = overrides ?? [];
        var req = new SetViewOverridesRequest(viewName, list, dryRun, targetDocument);
        var elemCount = list.Sum(o => o.ElementIds?.Count ?? 0);
        return _exec.ExecuteWriteAsync("set_view_overrides", CommandNames.SetViewOverrides, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: Math.Max(1, elemCount), ct: ct);
    }

    // =====================================================================
    // Phase 5C: Optional Unsafe C# Script Escape Hatch (Out-of-process Roslyn)
    // Disabled by default! Requires VIBE_REVIT_ALLOW_SCRIPT=1 AND Ribbon 'Script: ON'
    // AND FullWrite AND non-protected doc (or Protected Override).
    // =====================================================================

    [McpServerTool(Name = "run_revit_script", Title = "Run Custom C# Revit Script (Unsafe Escape Hatch)", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("OPTIONAL UNSAFE ESCAPE HATCH (disabled by default): Compiles a C# snippet out-of-process with Roslyn against the running Revit's API and executes Run(UIApplication uiApp, Document doc, Action<string> log, CancellationToken ct) inside a collectible AssemblyLoadContext. Requires VIBE_REVIT_ALLOW_SCRIPT=1, Revit ribbon 'Script: ON', FullWrite mode, and non-protected document. Defaults to dryRun=true.")]
    public async Task<string> RunRevitScriptAsync(
        [Description("C# method body having access to (UIApplication uiApp, Document doc, Action<string> log, CancellationToken ct); may return any JSON-serializable object.")] string code,
        [Description("Wrap execution in a Revit TransactionGroup (default true; required for dryRun=true rollback).")] bool wrapInTransaction = true,
        [Description("Preview and roll back changes after running script (default true for safety!).")] bool dryRun = true,
        [Description("Optional target open document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();

        // 1. Run server-side safety pre-check BEFORE even invoking Roslyn!
        var liveSession = _exec.Bridge.GetActiveSession();
        var preErr = _exec.Safety.PreCheck(
            "run_revit_script",
            WriteTier.UnsafeScript,
            targetDocument,
            liveSession,
            dryRun: dryRun,
            affectedCount: 1);

        if (preErr is not null)
        {
            _exec.Safety.LogOperation("run_revit_script", WriteTier.UnsafeScript, dryRun, targetDocument ?? liveSession?.ActiveDocumentTitle, null, false, preErr, new { codeLength = code?.Length ?? 0 }, sw.ElapsedMilliseconds);
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: preErr, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        // 2. Reject forbidden zero-shift-violating patterns (e.g., .Flip())
        var forbidden = Phase5Helpers.CheckForbiddenScriptPatterns(code);
        if (forbidden is not null)
        {
            var err = new StructuredError(ErrorCodes.InvalidArguments, forbidden);
            return JsonSerializer.Serialize(new ToolEnvelope<object>(false, Error: err, ElapsedMs: sw.ElapsedMilliseconds), VibeJson.Options);
        }

        // 3. Compile C# out-of-process with Roslyn against the running Revit's exact RevitAPI.dll + .NET BCL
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

        // 4. Send compiled assembly payload over Named Pipe to Revit add-in
        var req = new RunRevitScriptRequest(
            code,
            Convert.ToBase64String(compiled.AssemblyBytes),
            compiled.EntryTypeName,
            wrapInTransaction,
            dryRun,
            targetDocument,
            unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);

        return await _exec.ExecuteWriteAsync(
            "run_revit_script",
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
