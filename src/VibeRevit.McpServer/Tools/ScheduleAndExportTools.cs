using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class ScheduleAndExportTools
{
    private readonly ToolExecutor _exec;

    public ScheduleAndExportTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "read_takeoff", Title = "Quantity Takeoff", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Aggregate counts, lengths, areas (m2), volumes (m3) by category/family/type/level (+ links).")]
    public Task<string> QuantityTakeoffAsync(
        string[]? categories = null,
        string? level = null,
        [Description("Comma list: category,family,type,level.")] string groupBy = "category,type,level",
        bool includeLinked = false,
        bool includeSampleIds = false,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new QuantityTakeoffRequest(
            categories, level, groupBy, includeLinked, includeSampleIds,
            offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.QuantityTakeoff, req, unitSystem, timeoutMs: 90_000, ct: ct);
    }

    [McpServerTool(Name = "read_schedules", Title = "List Schedules", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List schedules with category, field count, and row count.")]
    public Task<string> ListSchedulesAsync(
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListSchedules, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "read_schedule", Title = "Read Schedule", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read headers and paginated rows of a ViewSchedule by ID or name.")]
    public Task<string> ReadScheduleAsync(
        long? scheduleId = null,
        string? scheduleName = null,
        int offset = 0,
        int limit = 100,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ReadSchedule, new ReadScheduleRequest(scheduleId, scheduleName, offset, limit, targetDocument), ct: ct);

    [McpServerTool(Name = "info_create_schedule", Title = "Create Schedule", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a single- or multi-category ViewSchedule with requested fields (InfoWrite).")]
    public Task<string> CreateScheduleAsync(
        string name,
        [Description("Category or 'Multi-Category'.")] string category,
        string[] fields,
        bool itemized = true,
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new CreateScheduleRequest(name, category, fields ?? [], itemized, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "info_create_schedule", CommandNames.CreateSchedule, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "exp_schedule_csv", Title = "Export Schedule CSV", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export a ViewSchedule to UTF-8 CSV on disk (read-only).")]
    public Task<string> ExportScheduleCsvAsync(
        long? scheduleId = null,
        string? scheduleName = null,
        string? outputPath = null,
        string delimiter = ",",
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ExportScheduleCsv, new ExportScheduleCsvRequest(scheduleId, scheduleName, outputPath, delimiter, targetDocument), ct: ct);

    [McpServerTool(Name = "exp_view_image", Title = "Capture View PNG", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export a view/sheet (default active) to PNG for visual inspection.")]
    public Task<string> CaptureViewImageAsync(
        long? viewId = null,
        string? viewName = null,
        string? outputPath = null,
        [Description("Width px (256..8192).")] int pixelSize = 1920,
        [Description("72|150|300|600.")] int dpi = 150,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.CaptureViewImage, new CaptureViewImageRequest(viewId, viewName, outputPath, pixelSize, dpi, targetDocument), timeoutMs: 120_000, ct: ct);

    [McpServerTool(Name = "exp_pdf", Title = "Export PDF", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export views/sheets to combined or separate PDFs.")]
    public Task<string> ExportPdfAsync(
        long[]? viewIds = null,
        string[]? sheetNumbers = null,
        string? outputFolder = null,
        string? fileName = null,
        bool combine = true,
        string paperFormat = "Default",
        [Description("Color|GrayScale|BlackLine.")] string colorDepth = "Color",
        [Description("Low|Medium|High|Presentation.")] string rasterQuality = "High",
        bool hideCropBoundaries = true,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ExportPdf, new ExportPdfRequest(viewIds, sheetNumbers, outputFolder, fileName, combine, paperFormat, colorDepth, rasterQuality, hideCropBoundaries, targetDocument), timeoutMs: 180_000, ct: ct);

    [McpServerTool(Name = "exp_dwg", Title = "Export DWG", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export views/sheets to AutoCAD DWG (mm).")]
    public Task<string> ExportDwgAsync(
        long[]? viewIds = null,
        string[]? sheetNumbers = null,
        string? outputFolder = null,
        string? filePrefix = null,
        bool mergedViews = true,
        bool sharedCoords = false,
        [Description("R2018|R2013|R2010|R2007.")] string acadVersion = "R2018",
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ExportDwg, new ExportDwgRequest(viewIds, sheetNumbers, outputFolder, filePrefix, mergedViews, sharedCoords, acadVersion, targetDocument), timeoutMs: 180_000, ct: ct);

    [McpServerTool(Name = "exp_ifc", Title = "Export IFC", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export model (or 3D view) to IFC without modifying the .rvt.")]
    public Task<string> ExportIfcAsync(
        string? outputFolder = null,
        string? fileName = null,
        [Description("IFC4RV|IFC4DTV|IFC2x3CV2|IFC4x3.")] string ifcVersion = "IFC4RV",
        bool exportBaseQuantities = true,
        bool wallAndColumnSplitting = false,
        long? filterViewId = null,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ExportIfc, new ExportIfcRequest(outputFolder, fileName, ifcVersion, exportBaseQuantities, wallAndColumnSplitting, filterViewId, targetDocument), timeoutMs: 240_000, ct: ct);
}
