using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class DocumentationHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new CreateViewsHandler(safety));
        registry.Register(new ConfigureViewHandler(safety));
        registry.Register(new CreateSheetsHandler(safety));
        registry.Register(new PlaceViewsOnSheetHandler(safety));
        registry.Register(new TagElementsHandler(safety));
        registry.Register(new AddDimensionsHandler(safety));
        registry.Register(new AddAnnotationsHandler(safety));
        registry.Register(new SetViewOverridesHandler(safety));
    }
}

internal static class DocViewUtil
{
    public static View ResolveViewOrThrow(Document doc, string viewName)
    {
        if (string.IsNullOrWhiteSpace(viewName))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "viewName is required.");
        }

        var q = viewName.Trim();
        var views = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => !v.IsTemplate)
            .ToList();

        var match = views.FirstOrDefault(v => string.Equals(v.Name, q, StringComparison.OrdinalIgnoreCase))
                    ?? views.FirstOrDefault(v => v.Name.Contains(q, StringComparison.OrdinalIgnoreCase));

        if (match is not null) return match;

        var sample = string.Join(", ", views.Take(12).Select(v => $"'{v.Name}'"));
        throw new RevitCommandException(
            ErrorCodes.InvalidArguments,
            $"View '{viewName}' not found in '{doc.Title}'.",
            cause: $"Sample views: {sample}.",
            suggestion: "Call list_views to see available view names.");
    }

    public static View? FindViewTemplate(Document doc, string templateName)
    {
        var q = templateName.Trim();
        var templates = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => v.IsTemplate)
            .ToList();

        return templates.FirstOrDefault(t => string.Equals(t.Name, q, StringComparison.OrdinalIgnoreCase))
               ?? templates.FirstOrDefault(t => t.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    public static ViewFamilyType ResolveViewFamilyTypeOrThrow(Document doc, ViewFamily family)
    {
        var vft = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewFamilyType))
            .Cast<ViewFamilyType>()
            .FirstOrDefault(t => t.ViewFamily == family);

        if (vft is null)
        {
            throw new RevitCommandException(
                ErrorCodes.TypeNotFound,
                $"No ViewFamilyType for '{family}' exists in '{doc.Title}'.");
        }
        return vft;
    }

    public static ElementId? FindSolidFillPatternId(Document doc)
    {
        var fp = new FilteredElementCollector(doc)
            .OfClass(typeof(FillPatternElement))
            .Cast<FillPatternElement>()
            .FirstOrDefault(p => p.GetFillPattern().IsSolidFill);
        return fp?.Id;
    }
}

// =====================================================================
// 1. doc.create_views (FloorPlan, CeilingPlan, Section, Elevation, 3D)
// =====================================================================

internal sealed class CreateViewsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateViews;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateViewsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Views is null || req.Views.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "views list cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "create_views", dryRun, _ =>
        {
            var outcomes = new List<CreatedViewOutcome>();

            foreach (var spec in req.Views)
            {
                try
                {
                    var kind = (spec.ViewKind ?? "FloorPlan").Trim().ToLowerInvariant();
                    View created;

                    switch (kind)
                    {
                        case "floorplan" or "plan":
                        {
                            var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.LevelName);
                            var vft = DocViewUtil.ResolveViewFamilyTypeOrThrow(doc, ViewFamily.FloorPlan);
                            created = ViewPlan.Create(doc, vft.Id, lvl.Id);
                            break;
                        }
                        case "ceilingplan" or "rcp":
                        {
                            var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.LevelName);
                            var vft = DocViewUtil.ResolveViewFamilyTypeOrThrow(doc, ViewFamily.CeilingPlan);
                            created = ViewPlan.Create(doc, vft.Id, lvl.Id);
                            break;
                        }
                        case "3d" or "three_d" or "isometric":
                        {
                            var vft = DocViewUtil.ResolveViewFamilyTypeOrThrow(doc, ViewFamily.ThreeDimensional);
                            created = View3D.CreateIsometric(doc, vft.Id);
                            break;
                        }
                        case "section":
                        {
                            if (spec.SectionStart is null || spec.SectionEnd is null)
                            {
                                throw new RevitCommandException(ErrorCodes.InvalidArguments, "Section view requires sectionStart and sectionEnd (2D points).");
                            }

                            var vft = DocViewUtil.ResolveViewFamilyTypeOrThrow(doc, ViewFamily.Section);
                            var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(spec.SectionStart.X, unit), RevitUnitConverter.ToInternalFeet(spec.SectionStart.Y, unit), 0);
                            var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(spec.SectionEnd.X, unit), RevitUnitConverter.ToInternalFeet(spec.SectionEnd.Y, unit), 0);
                            var span = p1 - p0;
                            var widthFt = span.GetLength();
                            if (widthFt < 1e-3)
                            {
                                throw new RevitCommandException(ErrorCodes.InvalidArguments, "sectionStart and sectionEnd are too close.");
                            }

                            var rightDir = span.Normalize();
                            var upDir = XYZ.BasisZ;
                            var viewDir = upDir.CrossProduct(rightDir).Normalize(); // Section looks perpendicular to cut line

                            var mid = (p0 + p1).Multiply(0.5);
                            var minZFt = RevitUnitConverter.ToInternalFeet(spec.SectionMinZ, unit);
                            var maxZFt = RevitUnitConverter.ToInternalFeet(spec.SectionMaxZ, unit);
                            var depthFt = RevitUnitConverter.ToInternalFeet(Math.Max(100.0, spec.SectionDepth), unit);

                            var t = Transform.Identity;
                            t.Origin = new XYZ(mid.X, mid.Y, minZFt);
                            t.BasisX = rightDir;
                            t.BasisY = upDir;
                            t.BasisZ = viewDir;

                            var sectionBox = new BoundingBoxXYZ
                            {
                                Transform = t,
                                Min = new XYZ(-widthFt * 0.5, 0.0, 0.0),
                                Max = new XYZ(widthFt * 0.5, Math.Max(1.0, maxZFt - minZFt), depthFt)
                            };

                            created = ViewSection.CreateSection(doc, vft.Id, sectionBox);
                            break;
                        }
                        case "elevation":
                        {
                            var markerPt = spec.ElevationMarkerPoint ?? new Point2D(0, 0);
                            var planView = !string.IsNullOrWhiteSpace(spec.PlanViewNameForElevation)
                                ? DocViewUtil.ResolveViewOrThrow(doc, spec.PlanViewNameForElevation)
                                : new FilteredElementCollector(doc).OfClass(typeof(ViewPlan)).Cast<ViewPlan>().FirstOrDefault(v => !v.IsTemplate && v.ViewType == ViewType.FloorPlan)
                                    ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, "No FloorPlan view found to host the ElevationMarker.");

                            var vft = DocViewUtil.ResolveViewFamilyTypeOrThrow(doc, ViewFamily.Elevation);
                            var pt = new XYZ(
                                RevitUnitConverter.ToInternalFeet(markerPt.X, unit),
                                RevitUnitConverter.ToInternalFeet(markerPt.Y, unit),
                                0.0);

                            var scale = spec.Scale ?? 100;
                            var marker = ElevationMarker.CreateElevationMarker(doc, vft.Id, pt, scale);
                            var idx = Math.Clamp(spec.ElevationIndex, 0, 3);
                            created = marker.CreateElevation(doc, planView.Id, idx);
                            break;
                        }
                        default:
                            throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Unsupported viewKind '{spec.ViewKind}'. Use FloorPlan, CeilingPlan, Section, Elevation, or 3D.");
                    }

                    if (!string.IsNullOrWhiteSpace(spec.Name))
                    {
                        created.Name = spec.Name.Trim();
                    }

                    if (spec.Scale.HasValue && spec.Scale.Value > 0)
                    {
                        created.Scale = spec.Scale.Value;
                    }

                    if (!string.IsNullOrWhiteSpace(spec.ViewTemplateName))
                    {
                        var tpl = DocViewUtil.FindViewTemplate(doc, spec.ViewTemplateName);
                        if (tpl is not null)
                        {
                            created.ViewTemplateId = tpl.Id;
                        }
                    }

                    outcomes.Add(new CreatedViewOutcome(
                        dryRun ? -1 : created.Id.Value,
                        created.Name,
                        spec.ViewKind ?? "FloorPlan",
                        created.Scale,
                        true));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new CreatedViewOutcome(null, spec.Name ?? "", spec.ViewKind ?? "", spec.Scale, false, ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new CreateViewsResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 2. doc.configure_view
// =====================================================================

internal sealed class ConfigureViewHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ConfigureView;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ConfigureViewRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var view = DocViewUtil.ResolveViewOrThrow(doc, req.ViewName);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "configure_view", dryRun, _ =>
        {
            var changes = new List<string>();

            if (req.ClearViewTemplate && view.ViewTemplateId != ElementId.InvalidElementId)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
                changes.Add("Cleared ViewTemplate");
            }
            else if (!string.IsNullOrWhiteSpace(req.ViewTemplateName))
            {
                var tpl = DocViewUtil.FindViewTemplate(doc, req.ViewTemplateName)
                    ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"View template '{req.ViewTemplateName}' not found.");
                view.ViewTemplateId = tpl.Id;
                changes.Add($"Set ViewTemplate='{tpl.Name}'");
            }

            if (req.Scale.HasValue && req.Scale.Value > 0)
            {
                view.Scale = req.Scale.Value;
                changes.Add($"Scale=1:{req.Scale.Value}");
            }

            if (!string.IsNullOrWhiteSpace(req.DetailLevel))
            {
                var dl = req.DetailLevel.Trim().ToLowerInvariant() switch
                {
                    "coarse" => ViewDetailLevel.Coarse,
                    "medium" => ViewDetailLevel.Medium,
                    "fine" => ViewDetailLevel.Fine,
                    _ => throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Invalid detailLevel '{req.DetailLevel}'. Use Coarse, Medium, or Fine.")
                };
                view.DetailLevel = dl;
                changes.Add($"DetailLevel={dl}");
            }

            if (!string.IsNullOrWhiteSpace(req.DisplayStyle))
            {
                var ds = req.DisplayStyle.Trim().Replace(" ", "", StringComparison.Ordinal).ToLowerInvariant() switch
                {
                    "wireframe" => DisplayStyle.Wireframe,
                    "hiddenline" or "hlr" => DisplayStyle.HLR,
                    "shading" or "shaded" => DisplayStyle.Shading,
                    "shadingwithedges" => DisplayStyle.ShadingWithEdges,
                    "consistentcolors" or "flatcolors" => DisplayStyle.FlatColors,
                    "realistic" => DisplayStyle.Realistic,
                    "realisticwithedges" => DisplayStyle.RealisticWithEdges,
                    "textures" => DisplayStyle.Textures,
                    _ => throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Invalid displayStyle '{req.DisplayStyle}'. Use Wireframe, HiddenLine, Shaded, ConsistentColors, Realistic, or Textures.")
                };
                view.DisplayStyle = ds;
                changes.Add($"DisplayStyle={ds}");
            }

            if (req.CropBoxActive.HasValue)
            {
                view.CropBoxActive = req.CropBoxActive.Value;
                changes.Add($"CropBoxActive={req.CropBoxActive.Value}");
            }

            if (req.CropBoxVisible.HasValue)
            {
                view.CropBoxVisible = req.CropBoxVisible.Value;
                changes.Add($"CropBoxVisible={req.CropBoxVisible.Value}");
            }

            if (req.HideCategories is { Count: > 0 })
            {
                foreach (var catName in req.HideCategories)
                {
                    var bic = RevitElementInspector.ParseCategoryOrThrow(catName);
                    var cat = Category.GetCategory(doc, bic);
                    if (cat is not null && view.CanCategoryBeHidden(cat.Id))
                    {
                        view.SetCategoryHidden(cat.Id, true);
                        changes.Add($"Hidden category '{cat.Name}'");
                    }
                }
            }

            if (req.UnhideCategories is { Count: > 0 })
            {
                foreach (var catName in req.UnhideCategories)
                {
                    var bic = RevitElementInspector.ParseCategoryOrThrow(catName);
                    var cat = Category.GetCategory(doc, bic);
                    if (cat is not null && view.CanCategoryBeHidden(cat.Id))
                    {
                        view.SetCategoryHidden(cat.Id, false);
                        changes.Add($"Unhidden category '{cat.Name}'");
                    }
                }
            }

            if (req.ResetTemporaryHideIsolate)
            {
                try
                {
                    view.DisableTemporaryViewMode(TemporaryViewMode.TemporaryHideIsolate);
                    changes.Add("Disabled TemporaryHideIsolate");
                }
                catch { /* ignore if not active */ }
            }

            doc.Regenerate();
            var tplName = view.ViewTemplateId != ElementId.InvalidElementId
                ? doc.GetElement(view.ViewTemplateId)?.Name
                : null;
            return (changes, view.Scale, view.DetailLevel.ToString(), view.DisplayStyle.ToString(), tplName, view.CropBoxActive);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var (applied, scale, dlStr, dsStr, tplUsed, cropActive) = txOutcome.Value;
        var result = new ConfigureViewResult(
            doc.Title,
            view.Id.Value,
            view.Name,
            txOutcome.DryRun,
            txOutcome.Committed,
            scale,
            dlStr,
            dsStr,
            tplUsed,
            cropActive,
            applied,
            txOutcome.UndoGroup);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 3. doc.create_sheets
// =====================================================================

internal sealed class CreateSheetsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateSheets;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateSheetsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Sheets is null || req.Sheets.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "sheets list cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "create_sheets", dryRun, _ =>
        {
            var titleBlocks = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .OfClass(typeof(FamilySymbol))
                .Cast<FamilySymbol>()
                .ToList();

            var outcomes = new List<CreatedSheetOutcome>();
            foreach (var spec in req.Sheets)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(spec.SheetNumber))
                    {
                        outcomes.Add(new CreatedSheetOutcome(null, "", spec.SheetName ?? "", null, false, "sheetNumber is required."));
                        continue;
                    }

                    FamilySymbol? tb = null;
                    if (!string.IsNullOrWhiteSpace(spec.TitleBlockName))
                    {
                        var q = spec.TitleBlockName.Trim();
                        tb = titleBlocks.FirstOrDefault(t =>
                                string.Equals(t.Name, q, StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(t.FamilyName, q, StringComparison.OrdinalIgnoreCase))
                             ?? titleBlocks.FirstOrDefault(t =>
                                t.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                                t.FamilyName.Contains(q, StringComparison.OrdinalIgnoreCase));
                    }
                    else
                    {
                        // Prefer HNP_TB_* if loaded, otherwise first titleblock or none
                        tb = titleBlocks.FirstOrDefault(t => t.FamilyName.StartsWith("HNP_TB_", StringComparison.OrdinalIgnoreCase))
                             ?? titleBlocks.FirstOrDefault();
                    }

                    var tbId = tb?.Id ?? ElementId.InvalidElementId;
                    var sheet = ViewSheet.Create(doc, tbId);
                    sheet.SheetNumber = spec.SheetNumber.Trim();
                    if (!string.IsNullOrWhiteSpace(spec.SheetName))
                    {
                        sheet.Name = spec.SheetName.Trim();
                    }

                    SetStringParam(sheet, BuiltInParameter.SHEET_DRAWN_BY, spec.DrawnBy);
                    SetStringParam(sheet, BuiltInParameter.SHEET_CHECKED_BY, spec.CheckedBy);
                    SetStringParam(sheet, BuiltInParameter.SHEET_ISSUE_DATE, spec.IssueDate);
                    ModellingHelpers.TrySetMetadata(sheet, spec.VhKey);

                    if (spec.CustomParameters is not null)
                    {
                        foreach (var (k, v) in spec.CustomParameters)
                        {
                            var p = sheet.LookupParameter(k);
                            if (p is not null && !p.IsReadOnly && p.StorageType == StorageType.String)
                            {
                                p.Set(v ?? "");
                            }
                        }
                    }

                    outcomes.Add(new CreatedSheetOutcome(
                        dryRun ? -1 : sheet.Id.Value,
                        sheet.SheetNumber,
                        sheet.Name,
                        tb is null ? "(none)" : $"{tb.FamilyName}: {tb.Name}",
                        true));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new CreatedSheetOutcome(null, spec.SheetNumber ?? "", spec.SheetName ?? "", spec.TitleBlockName, false, ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new CreateSheetsResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static void SetStringParam(Element el, BuiltInParameter bip, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;
        var p = el.get_Parameter(bip);
        if (p is not null && !p.IsReadOnly) p.Set(value.Trim());
    }
}

// =====================================================================
// 4. doc.place_views_on_sheet
// =====================================================================

internal sealed class PlaceViewsOnSheetHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.PlaceViewsOnSheet;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<PlaceViewsOnSheetRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (string.IsNullOrWhiteSpace(req.SheetNumber))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "sheetNumber is required.");
        }
        if (req.Placements is null || req.Placements.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "placements list cannot be empty.");
        }

        var sheet = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .FirstOrDefault(s => string.Equals(s.SheetNumber, req.SheetNumber.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Sheet '{req.SheetNumber}' not found in '{doc.Title}'.");

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var autoPositions = Phase5Helpers.ComputeAutoSheetPositionsMm(req.Placements.Count, req.SheetWidthMm, req.SheetHeightMm);

        var txOutcome = TransactionRunner.Run(doc, "place_views_on_sheet", dryRun, _ =>
        {
            var outcomes = new List<PlacedViewportOutcome>();

            for (var i = 0; i < req.Placements.Count; i++)
            {
                var spec = req.Placements[i];
                var posMm = spec.SheetPositionMm ?? autoPositions[i];
                var posFt = new XYZ(
                    RevitUnitConverter.ToInternalFeet(posMm.X, LengthUnit.Millimeters),
                    RevitUnitConverter.ToInternalFeet(posMm.Y, LengthUnit.Millimeters),
                    0.0);

                try
                {
                    var view = DocViewUtil.ResolveViewOrThrow(doc, spec.ViewOrScheduleName);
                    if (spec.IsSchedule || view is ViewSchedule)
                    {
                        var schedInst = ScheduleSheetInstance.Create(doc, sheet.Id, view.Id, posFt);
                        outcomes.Add(new PlacedViewportOutcome(view.Name, dryRun ? -1 : schedInst.Id.Value, posMm, true));
                    }
                    else
                    {
                        if (!Viewport.CanAddViewToSheet(doc, sheet.Id, view.Id))
                        {
                            outcomes.Add(new PlacedViewportOutcome(view.Name, null, posMm, false,
                                $"View '{view.Name}' cannot be added to sheet '{sheet.SheetNumber}' (already placed on another sheet or unsupported view type)."));
                            continue;
                        }

                        var vp = Viewport.Create(doc, sheet.Id, view.Id, posFt);
                        outcomes.Add(new PlacedViewportOutcome(view.Name, dryRun ? -1 : vp.Id.Value, posMm, true));
                    }
                }
                catch (Exception ex)
                {
                    outcomes.Add(new PlacedViewportOutcome(spec.ViewOrScheduleName ?? "", null, posMm, false, ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new PlaceViewsOnSheetResult(
            doc.Title,
            sheet.Id.Value,
            sheet.SheetNumber,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 5. doc.tag_elements
// =====================================================================

internal sealed class TagElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.TagElements;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<TagElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var view = DocViewUtil.ResolveViewOrThrow(doc, req.ViewName);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var targets = new List<Element>();
        if (req.ElementIds is { Count: > 0 })
        {
            foreach (var id in req.ElementIds)
            {
                var el = doc.GetElement(new ElementId(id));
                if (el is not null) targets.Add(el);
            }
        }
        else if (!string.IsNullOrWhiteSpace(req.Category))
        {
            var bic = RevitElementInspector.ParseCategoryOrThrow(req.Category);
            targets.AddRange(new FilteredElementCollector(doc, view.Id)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .ToElements());
        }
        else
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Provide elementIds or category to tag.");
        }

        // Identify already-tagged elements in this view when OnlyUntagged = true
        var alreadyTagged = new HashSet<long>();
        if (req.OnlyUntagged)
        {
            foreach (var tag in new FilteredElementCollector(doc, view.Id).OfClass(typeof(IndependentTag)).Cast<IndependentTag>())
            {
                foreach (var id in tag.GetTaggedLocalElementIds())
                {
                    alreadyTagged.Add(id.Value);
                }
            }
            foreach (var rtag in new FilteredElementCollector(doc, view.Id).OfClass(typeof(SpatialElementTag)).OfType<RoomTag>())
            {
                if (rtag.Room is not null) alreadyTagged.Add(rtag.Room.Id.Value);
            }
        }

        var orient = (req.Orientation ?? "Horizontal").Trim().ToLowerInvariant() switch
        {
            "vertical" => TagOrientation.Vertical,
            "anymodeldirection" or "model" => TagOrientation.AnyModelDirection,
            _ => TagOrientation.Horizontal
        };

        var dxFt = RevitUnitConverter.ToInternalFeet(req.OffsetX, unit);
        var dyFt = RevitUnitConverter.ToInternalFeet(req.OffsetY, unit);

        var txOutcome = TransactionRunner.Run(doc, "tag_elements", dryRun, _ =>
        {
            var createdIds = new List<long>();
            var notes = new List<string>();
            var skipped = 0;
            var failed = 0;

            FamilySymbol? explicitTagSymbol = null;
            if (!string.IsNullOrWhiteSpace(req.TagTypeName))
            {
                var q = req.TagTypeName.Trim();
                explicitTagSymbol = new FilteredElementCollector(doc)
                    .OfClass(typeof(FamilySymbol))
                    .Cast<FamilySymbol>()
                    .FirstOrDefault(s =>
                        string.Equals(s.Name, q, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(s.FamilyName, q, StringComparison.OrdinalIgnoreCase) ||
                        s.Name.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        s.FamilyName.Contains(q, StringComparison.OrdinalIgnoreCase));
            }

            foreach (var el in targets)
            {
                if (req.OnlyUntagged && alreadyTagged.Contains(el.Id.Value))
                {
                    skipped++;
                    continue;
                }

                try
                {
                    var pt = GetElementAnchorPoint(el, view);
                    if (pt is null)
                    {
                        failed++;
                        notes.Add($"Element {el.Id.Value} has no computable location in view '{view.Name}'.");
                        continue;
                    }

                    var tagPt = new XYZ(pt.X + dxFt, pt.Y + dyFt, pt.Z);

                    if (el is Room room)
                    {
                        var rt = doc.Create.NewRoomTag(new LinkElementId(room.Id), new UV(tagPt.X, tagPt.Y), view.Id);
                        if (rt is not null)
                        {
                            createdIds.Add(dryRun ? -1 : rt.Id.Value);
                        }
                        else
                        {
                            failed++;
                        }
                    }
                    else
                    {
                        IndependentTag? tag;
                        if (explicitTagSymbol is not null)
                        {
                            tag = IndependentTag.Create(doc, explicitTagSymbol.Id, view.Id, new Reference(el), req.AddLeader, orient, tagPt);
                        }
                        else
                        {
                            tag = IndependentTag.Create(doc, view.Id, new Reference(el), req.AddLeader, TagMode.TM_ADDBY_CATEGORY, orient, tagPt);
                        }

                        if (tag is not null)
                        {
                            createdIds.Add(dryRun ? -1 : tag.Id.Value);
                        }
                        else
                        {
                            failed++;
                        }
                    }
                }
                catch (Exception ex)
                {
                    failed++;
                    if (notes.Count < 10) notes.Add($"Element {el.Id.Value}: {ex.Message}");
                }
            }

            doc.Regenerate();
            return (createdIds, skipped, failed, notes);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var (ids, skipCount, failCount, outNotes) = txOutcome.Value;
        var result = new TagElementsResult(
            doc.Title,
            view.Id.Value,
            view.Name,
            txOutcome.DryRun,
            txOutcome.Committed,
            ids.Count,
            skipCount,
            failCount,
            ids,
            txOutcome.UndoGroup,
            outNotes.Count > 0 ? outNotes : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static XYZ? GetElementAnchorPoint(Element el, View view)
    {
        if (el.Location is LocationPoint lp) return lp.Point;
        if (el.Location is LocationCurve lc) return lc.Curve.Evaluate(0.5, true);
        var bb = el.get_BoundingBox(view) ?? el.get_BoundingBox(null);
        return bb is null ? null : (bb.Min + bb.Max).Multiply(0.5);
    }
}

// =====================================================================
// 6. doc.add_dimensions (Auto Grid Chain or Parallel Elements)
// =====================================================================

internal sealed class AddDimensionsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.AddDimensions;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<AddDimensionsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var view = DocViewUtil.ResolveViewOrThrow(doc, req.ViewName);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;
        var mode = (req.Mode ?? "Grids").Trim().ToLowerInvariant();

        var txOutcome = TransactionRunner.Run(doc, "add_dimensions", dryRun, _ =>
        {
            var created = new List<CreatedDimensionInfo>();
            var offsetFt = RevitUnitConverter.ToInternalFeet(req.LineOffset, unit);

            if (mode == "grids")
            {
                var axis = (req.GridAxis ?? "X").Trim().ToUpperInvariant();
                var grids = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(Grid))
                    .Cast<Grid>()
                    .Where(g => g.Curve is Line)
                    .ToList();

                // Vertical grids (running along Y -> separate along X) vs Horizontal grids (running along X -> separate along Y)
                var verticalGrids = grids
                    .Where(g => Math.Abs(((Line)g.Curve).Direction.Y) > 0.9)
                    .OrderBy(g => g.Curve.GetEndPoint(0).X)
                    .ToList();

                var horizontalGrids = grids
                    .Where(g => Math.Abs(((Line)g.Curve).Direction.X) > 0.9)
                    .OrderBy(g => g.Curve.GetEndPoint(0).Y)
                    .ToList();

                if ((axis == "X" || axis == "BOTH") && verticalGrids.Count >= 2)
                {
                    var refs = new ReferenceArray();
                    foreach (var g in verticalGrids) refs.Append(new Reference(g));

                    var minX = verticalGrids.First().Curve.GetEndPoint(0).X;
                    var maxX = verticalGrids.Last().Curve.GetEndPoint(0).X;
                    var maxY = verticalGrids.Max(g => Math.Max(g.Curve.GetEndPoint(0).Y, g.Curve.GetEndPoint(1).Y));

                    var dimLine = BuildDimLine(req, unit, new XYZ(minX, maxY + offsetFt, 0), new XYZ(maxX, maxY + offsetFt, 0));
                    var dim = doc.Create.NewDimension(view, dimLine, refs);
                    if (dim is not null)
                    {
                        created.Add(BuildDimInfo(dim, unit, dryRun, $"X Grid Chain ({verticalGrids.Count} grids)"));
                    }
                }

                if ((axis == "Y" || axis == "BOTH") && horizontalGrids.Count >= 2)
                {
                    var refs = new ReferenceArray();
                    foreach (var g in horizontalGrids) refs.Append(new Reference(g));

                    var minY = horizontalGrids.First().Curve.GetEndPoint(0).Y;
                    var maxY = horizontalGrids.Last().Curve.GetEndPoint(0).Y;
                    var minX = horizontalGrids.Min(g => Math.Min(g.Curve.GetEndPoint(0).X, g.Curve.GetEndPoint(1).X));

                    var dimLine = BuildDimLine(req, unit, new XYZ(minX - offsetFt, minY, 0), new XYZ(minX - offsetFt, maxY, 0));
                    var dim = doc.Create.NewDimension(view, dimLine, refs);
                    if (dim is not null)
                    {
                        created.Add(BuildDimInfo(dim, unit, dryRun, $"Y Grid Chain ({horizontalGrids.Count} grids)"));
                    }
                }

                if (created.Count == 0)
                {
                    throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Fewer than 2 aligned {axis} grids visible in view '{view.Name}'.");
                }
            }
            else if (mode == "elements")
            {
                if (req.ElementIds is null || req.ElementIds.Count < 2)
                {
                    throw new RevitCommandException(ErrorCodes.InvalidArguments, "elements mode requires at least 2 elementIds.");
                }

                var refs = new ReferenceArray();
                var centers = new List<XYZ>();

                foreach (var id in req.ElementIds)
                {
                    var el = doc.GetElement(new ElementId(id))
                        ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Element {id} not found.");

                    if (el is Grid g)
                    {
                        refs.Append(new Reference(g));
                        centers.Add(g.Curve.Evaluate(0.5, true));
                    }
                    else if (el is Wall w)
                    {
                        var wallRefs = HostObjectUtils.GetSideFaces(w, ShellLayerType.Exterior);
                        if (wallRefs.Count > 0) refs.Append(wallRefs[0]);
                        else refs.Append(new Reference(w));
                        centers.Add(((LocationCurve)w.Location).Curve.Evaluate(0.5, true));
                    }
                    else
                    {
                        refs.Append(new Reference(el));
                        var bb = el.get_BoundingBox(view) ?? el.get_BoundingBox(null);
                        if (bb is not null) centers.Add((bb.Min + bb.Max).Multiply(0.5));
                    }
                }

                var fallbackStart = centers.Count >= 2 ? new XYZ(centers[0].X, centers[0].Y, 0) : XYZ.Zero;
                var fallbackEnd = centers.Count >= 2 ? new XYZ(centers[^1].X, centers[^1].Y, 0) : new XYZ(10, 0, 0);
                var dimLine = BuildDimLine(req, unit, fallbackStart, fallbackEnd);
                var dim = doc.Create.NewDimension(view, dimLine, refs);
                if (dim is not null)
                {
                    created.Add(BuildDimInfo(dim, unit, dryRun, $"Elements ({req.ElementIds.Count})"));
                }
            }
            else
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Unsupported dimension mode '{req.Mode}'. Use 'Grids' or 'Elements'.");
            }

            doc.Regenerate();
            return created;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new AddDimensionsResult(
            doc.Title,
            view.Id.Value,
            view.Name,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count,
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static Line BuildDimLine(AddDimensionsRequest req, LengthUnit unit, XYZ fallbackP0, XYZ fallbackP1)
    {
        if (req.DimensionLineStart is not null && req.DimensionLineEnd is not null)
        {
            var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(req.DimensionLineStart.X, unit), RevitUnitConverter.ToInternalFeet(req.DimensionLineStart.Y, unit), 0);
            var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(req.DimensionLineEnd.X, unit), RevitUnitConverter.ToInternalFeet(req.DimensionLineEnd.Y, unit), 0);
            return Line.CreateBound(p0, p1);
        }
        return Line.CreateBound(fallbackP0, fallbackP1);
    }

    private static CreatedDimensionInfo BuildDimInfo(Dimension dim, LengthUnit unit, bool dryRun, string desc)
    {
        var segCount = Math.Max(1, dim.NumberOfSegments);
        double? totalFt = dim.Value;
        if (!totalFt.HasValue && dim.Segments.Size > 0)
        {
            var sum = 0.0;
            foreach (DimensionSegment seg in dim.Segments)
            {
                if (seg.Value.HasValue) sum += seg.Value.Value;
            }
            totalFt = sum;
        }

        double? totalUnits = totalFt.HasValue ? RevitUnitConverter.FromInternalFeetRounded(totalFt.Value, unit) : null;
        return new CreatedDimensionInfo(dryRun ? -1 : dim.Id.Value, segCount, totalUnits, desc);
    }
}

// =====================================================================
// 7. doc.add_annotations (TextNotes & DetailLines)
// =====================================================================

internal sealed class AddAnnotationsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.AddAnnotations;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<AddAnnotationsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var view = DocViewUtil.ResolveViewOrThrow(doc, req.ViewName);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        if ((req.TextNotes is null || req.TextNotes.Count == 0) &&
            (req.DetailLines is null || req.DetailLines.Count == 0))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Provide at least one textNote or detailLine.");
        }

        var txOutcome = TransactionRunner.Run(doc, "add_annotations", dryRun, _ =>
        {
            var createdIds = new List<long>();
            var notesCreated = 0;
            var linesCreated = 0;

            if (req.TextNotes is { Count: > 0 })
            {
                var defaultNoteTypeId = doc.GetDefaultElementTypeId(ElementTypeGroup.TextNoteType);
                var noteTypes = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).Cast<TextNoteType>().ToList();

                foreach (var spec in req.TextNotes)
                {
                    var typeId = defaultNoteTypeId;
                    if (!string.IsNullOrWhiteSpace(spec.TextNoteTypeName))
                    {
                        var found = noteTypes.FirstOrDefault(t => string.Equals(t.Name, spec.TextNoteTypeName.Trim(), StringComparison.OrdinalIgnoreCase))
                                    ?? noteTypes.FirstOrDefault(t => t.Name.Contains(spec.TextNoteTypeName.Trim(), StringComparison.OrdinalIgnoreCase));
                        if (found is not null) typeId = found.Id;
                    }

                    var pt = new XYZ(
                        RevitUnitConverter.ToInternalFeet(spec.Point.X, unit),
                        RevitUnitConverter.ToInternalFeet(spec.Point.Y, unit),
                        0.0);

                    TextNote note;
                    if (spec.WidthMm.HasValue && spec.WidthMm.Value > 5.0)
                    {
                        var widthFt = RevitUnitConverter.ToInternalFeet(spec.WidthMm.Value, LengthUnit.Millimeters);
                        note = TextNote.Create(doc, view.Id, pt, widthFt, spec.Text ?? "", typeId);
                    }
                    else
                    {
                        note = TextNote.Create(doc, view.Id, pt, spec.Text ?? "", typeId);
                    }

                    if (spec.LeaderEndPoint is not null)
                    {
                        var endPt = new XYZ(
                            RevitUnitConverter.ToInternalFeet(spec.LeaderEndPoint.X, unit),
                            RevitUnitConverter.ToInternalFeet(spec.LeaderEndPoint.Y, unit),
                            0.0);
                        var leader = note.AddLeader(endPt.X >= pt.X ? TextNoteLeaderTypes.TNLT_STRAIGHT_R : TextNoteLeaderTypes.TNLT_STRAIGHT_L);
                        leader.End = endPt;
                    }

                    notesCreated++;
                    createdIds.Add(dryRun ? -1 : note.Id.Value);
                }
            }

            if (req.DetailLines is { Count: > 0 })
            {
                var lineStyles = new FilteredElementCollector(doc)
                    .OfClass(typeof(GraphicsStyle))
                    .Cast<GraphicsStyle>()
                    .Where(gs => gs.GraphicsStyleCategory?.Parent?.Id.Value == (long)BuiltInCategory.OST_Lines)
                    .ToList();

                foreach (var lineSpec in req.DetailLines)
                {
                    var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(lineSpec.Start.X, unit), RevitUnitConverter.ToInternalFeet(lineSpec.Start.Y, unit), 0.0);
                    var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(lineSpec.End.X, unit), RevitUnitConverter.ToInternalFeet(lineSpec.End.Y, unit), 0.0);
                    if (p0.DistanceTo(p1) < 1e-4) continue;

                    var dc = doc.Create.NewDetailCurve(view, Line.CreateBound(p0, p1));
                    if (!string.IsNullOrWhiteSpace(lineSpec.LineStyleName))
                    {
                        var style = lineStyles.FirstOrDefault(gs => string.Equals(gs.Name, lineSpec.LineStyleName.Trim(), StringComparison.OrdinalIgnoreCase))
                                    ?? lineStyles.FirstOrDefault(gs => gs.Name.Contains(lineSpec.LineStyleName.Trim(), StringComparison.OrdinalIgnoreCase));
                        if (style is not null)
                        {
                            dc.LineStyle = style;
                        }
                    }

                    linesCreated++;
                    createdIds.Add(dryRun ? -1 : dc.Id.Value);
                }
            }

            doc.Regenerate();
            return (notesCreated, linesCreated, createdIds);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var (nNotes, nLines, ids) = txOutcome.Value;
        var result = new AddAnnotationsResult(
            doc.Title,
            view.Id.Value,
            view.Name,
            txOutcome.DryRun,
            txOutcome.Committed,
            nNotes,
            nLines,
            ids,
            txOutcome.UndoGroup);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 8. doc.view_overrides (Non-destructive QA / Color-fill Graphic Overrides)
// =====================================================================

internal sealed class SetViewOverridesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.SetViewOverrides;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<SetViewOverridesRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var view = DocViewUtil.ResolveViewOrThrow(doc, req.ViewName);
        if (req.Overrides is null || req.Overrides.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "overrides list cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var solidFillId = DocViewUtil.FindSolidFillPatternId(doc);

        var txOutcome = TransactionRunner.Run(doc, "set_view_overrides", dryRun, _ =>
        {
            var count = 0;
            foreach (var spec in req.Overrides)
            {
                if (spec.ElementIds is null || spec.ElementIds.Count == 0) continue;

                var ogs = new OverrideGraphicSettings();
                if (!spec.ClearOverrides)
                {
                    if (!string.IsNullOrWhiteSpace(spec.SurfaceFillHex))
                    {
                        var (r, g, b) = Phase5Helpers.ParseHexColor(spec.SurfaceFillHex);
                        ogs.SetSurfaceForegroundPatternColor(new Color(r, g, b));
                        ogs.SetSurfaceForegroundPatternVisible(true);
                        if (solidFillId is not null) ogs.SetSurfaceForegroundPatternId(solidFillId);
                    }

                    if (!string.IsNullOrWhiteSpace(spec.CutFillHex))
                    {
                        var (r, g, b) = Phase5Helpers.ParseHexColor(spec.CutFillHex);
                        ogs.SetCutForegroundPatternColor(new Color(r, g, b));
                        ogs.SetCutForegroundPatternVisible(true);
                        if (solidFillId is not null) ogs.SetCutForegroundPatternId(solidFillId);
                    }

                    if (!string.IsNullOrWhiteSpace(spec.ProjectionLineHex))
                    {
                        var (r, g, b) = Phase5Helpers.ParseHexColor(spec.ProjectionLineHex);
                        ogs.SetProjectionLineColor(new Color(r, g, b));
                    }

                    if (spec.SurfaceTransparency.HasValue)
                    {
                        ogs.SetSurfaceTransparency(Math.Clamp(spec.SurfaceTransparency.Value, 0, 100));
                    }

                    if (spec.Halftone.HasValue)
                    {
                        ogs.SetHalftone(spec.Halftone.Value);
                    }
                }

                foreach (var idVal in spec.ElementIds)
                {
                    var eid = new ElementId(idVal);
                    if (doc.GetElement(eid) is not null)
                    {
                        view.SetElementOverrides(eid, ogs);
                        count++;
                    }
                }
            }

            doc.Regenerate();
            return count;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new SetViewOverridesResult(
            doc.Title,
            view.Id.Value,
            view.Name,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value,
            txOutcome.UndoGroup);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}
