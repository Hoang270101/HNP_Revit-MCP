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

    [McpServerTool(Name = "quantity_takeoff", Title = "Quantity Takeoff", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Compute element counts, total lengths, total areas (m2), and total volumes (m3) grouped by category, family, type, and/or level (with optional linked model aggregation).")]
    public Task<string> QuantityTakeoffAsync(
        [Description("Optional categories to include (defaults to Walls, Floors, Ceilings, Roofs, Doors, Windows, Rooms, StructuralColumns, StructuralFraming, StructuralFoundation).")] string[]? categories = null,
        [Description("Optional exact level filter (e.g., '1F').")] string? level = null,
        [Description("Comma-separated grouping dimensions: 'category', 'family', 'type', 'level' (default 'category,type,level').")] string groupBy = "category,type,level",
        [Description("Include elements from loaded Revit links (default false).")] bool includeLinked = false,
        [Description("Include up to 10 sample ElementIds per group (default false).")] bool includeSampleIds = false,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit for totalLength: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var req = new QuantityTakeoffRequest(
            categories, level, groupBy, includeLinked, includeSampleIds,
            offset, limit, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteReadAsync(CommandNames.QuantityTakeoff, req, unitSystem, timeoutMs: 90_000, ct: ct);
    }

    [McpServerTool(Name = "list_schedules", Title = "List Schedules", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("List all Revit schedules (ViewSchedule) with category, field count, and data row count.")]
    public Task<string> ListSchedulesAsync(
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
        => _exec.ExecuteReadAsync(CommandNames.ListSchedules, new ProjectInfoRequest(targetDocument), ct: ct);

    [McpServerTool(Name = "read_schedule", Title = "Read Schedule Rows", ReadOnly = true, Idempotent = true, OpenWorld = false)]
    [Description("Read headers and paginated rows of a Revit ViewSchedule by scheduleId or scheduleName.")]
    public Task<string> ReadScheduleAsync(
        [Description("64-bit ViewSchedule ElementId.")] long? scheduleId = null,
        [Description("Exact or partial schedule name.")] string? scheduleName = null,
        [Description("Pagination offset (default 0).")] int offset = 0,
        [Description("Pagination limit (default 100).")] int limit = 100,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ReadScheduleRequest(scheduleId, scheduleName, offset, limit, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ReadSchedule, req, ct: ct);
    }

    [McpServerTool(Name = "create_schedule", Title = "Create Schedule", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a new Revit ViewSchedule for a category (or 'Multi-Category') and add requested schedulable fields. Requires InfoWrite mode.")]
    public Task<string> CreateScheduleAsync(
        [Description("Schedule title (e.g., 'HNP_Room_Finish_Schedule').")] string name,
        [Description("Category name (e.g., 'Rooms', 'Doors', 'Windows', 'Walls', or 'Multi-Category').")] string category,
        [Description("Ordered list of field names to add (e.g., ['Number', 'Name', 'Area', 'Floor Finish']).")] string[] fields,
        [Description("Itemize every instance (default true).")] bool itemized = true,
        [Description("If true, previews schedule creation and rolls back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new CreateScheduleRequest(name, category, fields ?? [], itemized, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync(
            "create_schedule", CommandNames.CreateSchedule, WriteTier.InfoWrite, req,
            targetDocument, dryRun, affectedCount: 1, ct: ct);
    }

    [McpServerTool(Name = "export_schedule_csv", Title = "Export Schedule to CSV", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export a Revit ViewSchedule to a clean UTF-8 RFC-4180 CSV file on disk (non-destructive; does not modify the .rvt model).")]
    public Task<string> ExportScheduleCsvAsync(
        [Description("64-bit ViewSchedule ElementId.")] long? scheduleId = null,
        [Description("Exact or partial schedule name.")] string? scheduleName = null,
        [Description("Optional output .csv file path (defaults to %LOCALAPPDATA%/VibeRevitMcp/exports/schedules/).")] string? outputPath = null,
        [Description("Field delimiter (default ',').")] string delimiter = ",",
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ExportScheduleCsvRequest(scheduleId, scheduleName, outputPath, delimiter, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ExportScheduleCsv, req, ct: ct);
    }

    [McpServerTool(Name = "capture_view_image", Title = "Capture View Screenshot (PNG)", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export a Revit view or sheet (defaults to active view) to a PNG image via ImageExportOptions so the AI can visually inspect model geometry, annotations, or finishes.")]
    public Task<string> CaptureViewImageAsync(
        [Description("Optional 64-bit View ElementId (defaults to active view).")] long? viewId = null,
        [Description("Optional view name (exact or partial match).")] string? viewName = null,
        [Description("Optional output .png path or folder (defaults to %LOCALAPPDATA%/VibeRevitMcp/exports/views/).")] string? outputPath = null,
        [Description("Horizontal pixel resolution (default 1920, range 256..8192).")] int pixelSize = 1920,
        [Description("Image DPI: 72, 150 (default), 300, or 600.")] int dpi = 150,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new CaptureViewImageRequest(viewId, viewName, outputPath, pixelSize, dpi, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.CaptureViewImage, req, timeoutMs: 120_000, ct: ct);
    }

    [McpServerTool(Name = "export_pdf", Title = "Export Views/Sheets to PDF", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export one or more printable views or sheets (by viewIds, sheetNumbers, or active view) to PDF using Revit's native PDFExportOptions.")]
    public Task<string> ExportPdfAsync(
        [Description("Optional 64-bit View/Sheet ElementIds.")] long[]? viewIds = null,
        [Description("Optional sheet numbers (e.g., ['A.101', 'A.102']).")] string[]? sheetNumbers = null,
        [Description("Optional output folder (defaults to %LOCALAPPDATA%/VibeRevitMcp/exports/pdf/).")] string? outputFolder = null,
        [Description("Optional combined PDF filename (without .pdf).")] string? fileName = null,
        [Description("Combine all views/sheets into one PDF (default true).")] bool combine = true,
        [Description("Paper format (e.g., 'Default', 'ISO_A3', 'ISO_A1', 'ANSI_B').")] string paperFormat = "Default",
        [Description("Color depth: 'Color', 'GrayScale', or 'BlackLine'.")] string colorDepth = "Color",
        [Description("Raster quality: 'Low', 'Medium', 'High', or 'Presentation'.")] string rasterQuality = "High",
        [Description("Hide crop boundaries (default true).")] bool hideCropBoundaries = true,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ExportPdfRequest(viewIds, sheetNumbers, outputFolder, fileName, combine, paperFormat, colorDepth, rasterQuality, hideCropBoundaries, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ExportPdf, req, timeoutMs: 180_000, ct: ct);
    }

    [McpServerTool(Name = "export_dwg", Title = "Export Views/Sheets to DWG", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export one or more views or sheets to AutoCAD DWG (mm target units) using DWGExportOptions.")]
    public Task<string> ExportDwgAsync(
        [Description("Optional 64-bit View/Sheet ElementIds.")] long[]? viewIds = null,
        [Description("Optional sheet numbers (e.g., ['A.101']).")] string[]? sheetNumbers = null,
        [Description("Optional output folder (defaults to %LOCALAPPDATA%/VibeRevitMcp/exports/dwg/).")] string? outputFolder = null,
        [Description("Optional filename prefix.")] string? filePrefix = null,
        [Description("Merge views on sheets into single DWG (default true).")] bool mergedViews = true,
        [Description("Use shared coordinates instead of project internal origin (default false).")] bool sharedCoords = false,
        [Description("AutoCAD DWG version: 'R2018' (default), 'R2013', 'R2010', 'R2007'.")] string acadVersion = "R2018",
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ExportDwgRequest(viewIds, sheetNumbers, outputFolder, filePrefix, mergedViews, sharedCoords, acadVersion, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ExportDwg, req, timeoutMs: 180_000, ct: ct);
    }

    [McpServerTool(Name = "export_ifc", Title = "Export Model to IFC", ReadOnly = true, Idempotent = false, OpenWorld = false)]
    [Description("Export the Revit model (or filtered 3D view) to IFC. Runs inside a rolled-back Transaction per Revit API requirements so the .rvt model is never modified.")]
    public Task<string> ExportIfcAsync(
        [Description("Optional output folder (defaults to %LOCALAPPDATA%/VibeRevitMcp/exports/ifc/).")] string? outputFolder = null,
        [Description("Optional output .ifc filename.")] string? fileName = null,
        [Description("IFC schema: 'IFC4RV' (default), 'IFC4DTV', 'IFC2x3CV2', 'IFC4x3'.")] string ifcVersion = "IFC4RV",
        [Description("Export IFC base quantities (default true).")] bool exportBaseQuantities = true,
        [Description("Split walls and columns by level (default false).")] bool wallAndColumnSplitting = false,
        [Description("Optional 64-bit 3D view ElementId to filter exported elements.")] long? filterViewId = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var req = new ExportIfcRequest(outputFolder, fileName, ifcVersion, exportBaseQuantities, wallAndColumnSplitting, filterViewId, targetDocument);
        return _exec.ExecuteReadAsync(CommandNames.ExportIfc, req, timeoutMs: 240_000, ct: ct);
    }
}
