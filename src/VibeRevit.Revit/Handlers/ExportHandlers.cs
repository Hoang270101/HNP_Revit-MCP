using System.IO;
using Autodesk.Revit.DB;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;

namespace VibeRevit.Revit.Handlers;

public static class ExportHandlers
{
    public static void RegisterAll(CommandRegistry registry)
    {
        registry.Register(new CaptureViewImageHandler());
        registry.Register(new ExportPdfHandler());
        registry.Register(new ExportDwgHandler());
        registry.Register(new ExportIfcHandler());
    }
}

internal sealed class CaptureViewImageHandler : ICommandHandler
{
    public string Method => CommandNames.CaptureViewImage;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CaptureViewImageRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        View? targetView = null;
        if (req.ViewId.HasValue && req.ViewId.Value > 0)
        {
            targetView = doc.GetElement(new ElementId(req.ViewId.Value)) as View;
        }
        else if (!string.IsNullOrWhiteSpace(req.ViewName))
        {
            var q = req.ViewName.Trim();
            var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Where(v => !v.IsTemplate).ToList();
            targetView = views.FirstOrDefault(v => string.Equals(v.Name, q, StringComparison.OrdinalIgnoreCase))
                         ?? views.FirstOrDefault(v => v.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            targetView = ctx.UiApp.ActiveUIDocument?.ActiveView;
        }

        if (targetView is null || targetView.IsTemplate)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "Target view not found or is a view template.",
                suggestion: "Call list_views to find a printable view ID or name, or activate a view in Revit.");
        }

        var pixelSize = Math.Clamp(req.PixelSize <= 0 ? 1920 : req.PixelSize, 256, 8192);
        var resolution = req.Dpi switch
        {
            <= 72 => ImageResolution.DPI_72,
            <= 150 => ImageResolution.DPI_150,
            <= 300 => ImageResolution.DPI_300,
            _ => ImageResolution.DPI_600
        };

        var folder = string.IsNullOrWhiteSpace(req.OutputPath)
            ? Path.Combine(PipeLocations.GetBaseDataDirectory(), "exports", "views")
            : (Path.HasExtension(req.OutputPath) ? Path.GetDirectoryName(req.OutputPath)! : req.OutputPath.Trim());

        var desiredName = !string.IsNullOrWhiteSpace(req.OutputPath) && Path.HasExtension(req.OutputPath)
            ? Path.GetFileNameWithoutExtension(req.OutputPath)
            : $"{Phase1Helpers.SanitizeFileName(targetView.Name)}_{DateTime.Now:yyyyMMdd_HHmmss}";

        Directory.CreateDirectory(folder);
        var basePath = Path.Combine(folder, desiredName);

        var existingBefore = new HashSet<string>(Directory.GetFiles(folder, "*.png"), StringComparer.OrdinalIgnoreCase);

        var opts = new ImageExportOptions
        {
            ExportRange = ExportRange.SetOfViews,
            FilePath = basePath,
            HLRandWFViewsFileType = ImageFileType.PNG,
            ShadowViewsFileType = ImageFileType.PNG,
            ImageResolution = resolution,
            ZoomType = ZoomFitType.FitToPage,
            PixelSize = pixelSize,
            FitDirection = FitDirectionType.Horizontal
        };
        opts.SetViewsAndSheets([targetView.Id]);

        doc.ExportImage(opts);

        // Revit appends view type/name suffix to FilePath; locate the newly created PNG file
        var createdFile = Directory.GetFiles(folder, "*.png")
            .Where(f => !existingBefore.Contains(f))
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault()
            ?? Directory.GetFiles(folder, $"{desiredName}*.png")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();

        if (createdFile is null)
        {
            throw new RevitCommandException(
                ErrorCodes.InternalError,
                $"Revit ExportImage completed for '{targetView.Name}', but no PNG file was found in '{folder}'.",
                suggestion: "Ensure the view is graphical (not a schedule/browser) and retry.");
        }

        // If caller requested an exact file path, normalize filename cleanly
        if (!string.IsNullOrWhiteSpace(req.OutputPath) && Path.HasExtension(req.OutputPath))
        {
            var requestedFull = Path.GetFullPath(req.OutputPath);
            if (!string.Equals(Path.GetFullPath(createdFile), requestedFull, StringComparison.OrdinalIgnoreCase))
            {
                File.Move(createdFile, requestedFull, overwrite: true);
                createdFile = requestedFull;
            }
        }

        var fi = new FileInfo(createdFile);
        var result = new CaptureViewImageResult(
            targetView.Id.Value,
            targetView.Name,
            createdFile,
            fi.Length,
            pixelSize,
            req.Dpi);

        return new CommandExecutionResult(result, doc.Title);
    }
}

internal sealed class ExportPdfHandler : ICommandHandler
{
    public string Method => CommandNames.ExportPdf;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ExportPdfRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var viewIds = ResolveExportViewIds(ctx, doc, req.ViewIds, req.SheetNumbers);

        var folder = string.IsNullOrWhiteSpace(req.OutputFolder)
            ? Path.Combine(PipeLocations.GetBaseDataDirectory(), "exports", "pdf")
            : req.OutputFolder.Trim();
        Directory.CreateDirectory(folder);

        var before = new HashSet<string>(Directory.GetFiles(folder, "*.pdf"), StringComparer.OrdinalIgnoreCase);

        var opts = new PDFExportOptions
        {
            Combine = req.Combine,
            HideCropBoundaries = req.HideCropBoundaries,
            HideReferencePlane = true,
            HideScopeBoxes = true,
            HideUnreferencedViewTags = true
        };

        if (!string.IsNullOrWhiteSpace(req.FileName))
        {
            opts.FileName = Path.GetFileNameWithoutExtension(req.FileName.Trim());
        }
        else if (req.Combine)
        {
            opts.FileName = $"{Phase1Helpers.SanitizeFileName(doc.Title)}_{DateTime.Now:yyyyMMdd_HHmmss}";
        }

        if (Enum.TryParse<ExportPaperFormat>(req.PaperFormat, ignoreCase: true, out var pf))
        {
            opts.PaperFormat = pf;
        }
        if (Enum.TryParse<ColorDepthType>(req.ColorDepth, ignoreCase: true, out var cd))
        {
            opts.ColorDepth = cd;
        }
        if (Enum.TryParse<RasterQualityType>(req.RasterQuality, ignoreCase: true, out var rq))
        {
            opts.RasterQuality = rq;
        }

        var ok = doc.Export(folder, viewIds, opts);
        if (!ok)
        {
            throw new RevitCommandException(
                ErrorCodes.InternalError,
                $"Revit PDF export returned false for {viewIds.Count} view(s).",
                suggestion: "Check that views/sheets are printable and the output folder is writable.");
        }

        var exported = Directory.GetFiles(folder, "*.pdf")
            .Where(f => !before.Contains(f))
            .OrderBy(f => f)
            .ToList();

        if (exported.Count == 0 && !string.IsNullOrWhiteSpace(opts.FileName))
        {
            var expected = Path.Combine(folder, opts.FileName + ".pdf");
            if (File.Exists(expected))
            {
                exported.Add(expected);
            }
        }

        return new CommandExecutionResult(new ExportFilesResult("PDF", folder, viewIds.Count, exported), doc.Title);
    }

    internal static IList<ElementId> ResolveExportViewIds(
        CommandContext ctx,
        Document doc,
        IReadOnlyList<long>? viewIds,
        IReadOnlyList<string>? sheetNumbers)
    {
        var ids = new List<ElementId>();

        if (viewIds is { Count: > 0 })
        {
            foreach (var rawId in viewIds)
            {
                var eid = new ElementId(rawId);
                if (doc.GetElement(eid) is View v && !v.IsTemplate && v.CanBePrinted)
                {
                    ids.Add(eid);
                }
            }
        }

        if (sheetNumbers is { Count: > 0 })
        {
            var wanted = new HashSet<string>(sheetNumbers.Select(s => s.Trim()), StringComparer.OrdinalIgnoreCase);
            foreach (var s in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
            {
                if (!s.IsPlaceholder && wanted.Contains(s.SheetNumber))
                {
                    ids.Add(s.Id);
                }
            }
        }

        if (ids.Count == 0)
        {
            var active = ctx.UiApp.ActiveUIDocument?.ActiveView;
            if (active is not null && !active.IsTemplate && active.CanBePrinted)
            {
                ids.Add(active.Id);
            }
        }

        if (ids.Count == 0)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "No printable views or sheets were resolved for export.",
                suggestion: "Pass viewIds or sheetNumbers from list_views / list_sheets, or activate a printable view.");
        }

        return ids.Distinct().ToList();
    }
}

internal sealed class ExportDwgHandler : ICommandHandler
{
    public string Method => CommandNames.ExportDwg;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ExportDwgRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var viewIds = ExportPdfHandler.ResolveExportViewIds(ctx, doc, req.ViewIds, req.SheetNumbers);

        var folder = string.IsNullOrWhiteSpace(req.OutputFolder)
            ? Path.Combine(PipeLocations.GetBaseDataDirectory(), "exports", "dwg")
            : req.OutputFolder.Trim();
        Directory.CreateDirectory(folder);

        var before = new HashSet<string>(Directory.GetFiles(folder, "*.dwg"), StringComparer.OrdinalIgnoreCase);
        var prefix = string.IsNullOrWhiteSpace(req.FilePrefix)
            ? Phase1Helpers.SanitizeFileName(doc.Title)
            : Phase1Helpers.SanitizeFileName(req.FilePrefix);

        var opts = new DWGExportOptions
        {
            MergedViews = req.MergedViews,
            SharedCoords = req.SharedCoords,
            TargetUnit = ExportUnit.Millimeter
        };

        if (Enum.TryParse<ACADVersion>(req.AcadVersion, ignoreCase: true, out var ver))
        {
            opts.FileVersion = ver;
        }

        var ok = doc.Export(folder, prefix, viewIds, opts);
        if (!ok)
        {
            throw new RevitCommandException(
                ErrorCodes.InternalError,
                $"Revit DWG export returned false for {viewIds.Count} view(s).");
        }

        var exported = Directory.GetFiles(folder, "*.dwg")
            .Where(f => !before.Contains(f))
            .OrderBy(f => f)
            .ToList();

        return new CommandExecutionResult(new ExportFilesResult("DWG", folder, viewIds.Count, exported), doc.Title);
    }
}

internal sealed class ExportIfcHandler : ICommandHandler
{
    public string Method => CommandNames.ExportIfc;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ExportIfcRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        if (doc.IsReadOnly)
        {
            throw new RevitCommandException(
                ErrorCodes.DocumentReadOnly,
                $"Revit's IFC exporter requires an open transaction, which is unavailable on read-only document '{doc.Title}'.",
                suggestion: "Open a writable copy of the document to export IFC.");
        }

        var folder = string.IsNullOrWhiteSpace(req.OutputFolder)
            ? Path.Combine(PipeLocations.GetBaseDataDirectory(), "exports", "ifc")
            : req.OutputFolder.Trim();
        Directory.CreateDirectory(folder);

        var fileName = string.IsNullOrWhiteSpace(req.FileName)
            ? $"{Phase1Helpers.SanitizeFileName(doc.Title)}_{DateTime.Now:yyyyMMdd_HHmmss}.ifc"
            : (req.FileName.EndsWith(".ifc", StringComparison.OrdinalIgnoreCase) ? req.FileName.Trim() : req.FileName.Trim() + ".ifc");

        var opts = new IFCExportOptions
        {
            ExportBaseQuantities = req.ExportBaseQuantities,
            WallAndColumnSplitting = req.WallAndColumnSplitting
        };

        if (Enum.TryParse<IFCVersion>(req.IfcVersion, ignoreCase: true, out var ifcVer))
        {
            opts.FileVersion = ifcVer;
        }
        if (req.FilterViewId.HasValue && req.FilterViewId.Value > 0)
        {
            opts.FilterViewId = new ElementId(req.FilterViewId.Value);
        }

        // Revit API requires an active Transaction for IFC export.
        // We always roll it back immediately after export so the .rvt model is never dirtied!
        bool exported;
        using (var tx = new Transaction(doc, "MCP: export_ifc (read-only rollback)"))
        {
            tx.Start();
            try
            {
                exported = doc.Export(folder, fileName, opts);
            }
            finally
            {
                tx.RollBack();
            }
        }

        if (!exported)
        {
            throw new RevitCommandException(
                ErrorCodes.InternalError,
                $"Revit IFC export returned false for '{fileName}'.",
                suggestion: "Verify the requested IFC version is supported and the output folder is writable.");
        }

        var fullPath = Path.Combine(folder, fileName);
        var files = File.Exists(fullPath) ? new[] { fullPath } : Directory.GetFiles(folder, "*.ifc");
        return new CommandExecutionResult(new ExportFilesResult("IFC", folder, 1, files), doc.Title);
    }
}
