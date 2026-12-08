using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class QueryHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new QueryElementsHandler());
        registry.Register(new GetElementHandler());
        registry.Register(new ListLevelsHandler(safety));
        registry.Register(new ListGridsHandler());
        registry.Register(new ListViewsHandler());
        registry.Register(new ListSheetsHandler());
        registry.Register(new ListLinksHandler());
        registry.Register(new ListFamiliesTypesHandler(safety));
        registry.Register(new GetSelectionHandler());
        registry.Register(new SetSelectionHandler());
        registry.Register(new GetModelSummaryHandler(safety));
        registry.Register(new GetPhasesHandler());
        registry.Register(new GetWorksetsHandler());
        registry.Register(new GetProjectParametersHandler());
    }
}

internal sealed class QueryElementsHandler : ICommandHandler
{
    public string Method => CommandNames.QueryElements;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new QueryElementsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        BuiltInCategory? bic = null;
        if (!string.IsNullOrWhiteSpace(req.Category))
        {
            bic = RevitElementInspector.ParseCategoryOrThrow(req.Category);
        }

        var matched = new List<QueriedElementItem>();
        ScanDocument(doc, bic, req, unit, linkName: null, linkInstanceId: null, linkTransform: null, matched);

        if (req.IncludeLinked)
        {
            var links = new FilteredElementCollector(doc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .ToList();

            foreach (var link in links)
            {
                var linkDoc = link.GetLinkDocument();
                if (linkDoc is null)
                {
                    continue;
                }
                ScanDocument(linkDoc, bic, req, unit, link.Name, link.Id.Value, link.GetTotalTransform(), matched);
            }
        }

        var (items, page) = Pagination.Slice(matched, req.Offset, req.Limit);
        var result = new QueryElementsResult(doc.Title, req.Detail, items, page);
        return new CommandExecutionResult(result, doc.Title);
    }

    private static void ScanDocument(
        Document doc,
        BuiltInCategory? bic,
        QueryElementsRequest req,
        LengthUnit unit,
        string? linkName,
        long? linkInstanceId,
        Transform? linkTransform,
        List<QueriedElementItem> output)
    {
        var collector = new FilteredElementCollector(doc).WhereElementIsNotElementType();
        if (bic.HasValue)
        {
            collector = collector.OfCategory(bic.Value);
        }

        foreach (var el in collector)
        {
            if (el.Category is null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(req.VhKey))
            {
                var k = RevitElementInspector.GetVhKey(el);
                if (!string.Equals(k, req.VhKey.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            if (!string.IsNullOrWhiteSpace(req.Level))
            {
                var lvl = RevitElementInspector.GetLevelName(doc, el);
                if (!string.Equals(lvl, req.Level.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            ElementType? typeEl = null;
            if (!string.IsNullOrWhiteSpace(req.FamilyName) || !string.IsNullOrWhiteSpace(req.TypeName))
            {
                typeEl = doc.GetElement(el.GetTypeId()) as ElementType;
                if (!string.IsNullOrWhiteSpace(req.FamilyName) &&
                    !(typeEl?.FamilyName?.Contains(req.FamilyName.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    continue;
                }
                if (!string.IsNullOrWhiteSpace(req.TypeName) &&
                    !(typeEl?.Name?.Contains(req.TypeName.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
                {
                    continue;
                }
            }

            if (!string.IsNullOrWhiteSpace(req.Room))
            {
                var roomLabel = RevitElementInspector.GetRoomLabel(doc, el);
                if (roomLabel is null || !roomLabel.Contains(req.Room.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
            }

            if (!string.IsNullOrWhiteSpace(req.ParameterName))
            {
                var p = el.LookupParameter(req.ParameterName.Trim());
                if (p is null)
                {
                    typeEl ??= doc.GetElement(el.GetTypeId()) as ElementType;
                    p = typeEl?.LookupParameter(req.ParameterName.Trim());
                }

                var text = p is null ? null : RevitElementInspector.GetParameterText(p);
                if (!Phase1Helpers.MatchesStringFilter(text, req.ParameterValue, req.MatchMode))
                {
                    continue;
                }
            }

            output.Add(RevitElementInspector.BuildQueriedItem(
                doc, el, req.Detail, unit, linkName, linkInstanceId, linkTransform));
        }
    }
}

internal sealed class GetElementHandler : ICommandHandler
{
    public string Method => CommandNames.GetElement;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new GetElementRequest());
        var hostDoc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        Document searchDoc = hostDoc;
        string? resolvedLinkName = null;
        long? linkInstanceId = null;
        Transform? linkTransform = null;

        if (!string.IsNullOrWhiteSpace(req.LinkName))
        {
            var link = new FilteredElementCollector(hostDoc)
                .OfClass(typeof(RevitLinkInstance))
                .Cast<RevitLinkInstance>()
                .FirstOrDefault(l => l.Name.Contains(req.LinkName.Trim(), StringComparison.OrdinalIgnoreCase));

            var linkDoc = link?.GetLinkDocument();
            if (link is null || linkDoc is null)
            {
                throw new RevitCommandException(
                    ErrorCodes.DocumentNotFound,
                    $"Loaded Revit link matching '{req.LinkName}' was not found in '{hostDoc.Title}'.",
                    suggestion: "Call list_links to inspect loaded RevitLinkInstance names.");
            }

            searchDoc = linkDoc;
            resolvedLinkName = link.Name;
            linkInstanceId = link.Id.Value;
            linkTransform = link.GetTotalTransform();
        }

        var el = RevitElementInspector.ResolveElement(searchDoc, req.ElementId, req.UniqueId, req.VhKey);
        if (el is null)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Element not found in '{searchDoc.Title}' (id={req.ElementId}, uniqueId='{req.UniqueId}', vhKey='{req.VhKey}').",
                suggestion: "Verify the 64-bit ElementId, UniqueId, or VH_Key using query_elements.");
        }

        var item = RevitElementInspector.BuildQueriedItem(
            searchDoc, el, DetailLevel.Full, unit, resolvedLinkName, linkInstanceId, linkTransform);

        var instanceParams = item.Parameters ?? [];
        IReadOnlyList<ParameterValueInfo>? typeParams = null;
        if (req.IncludeTypeParameters && searchDoc.GetElement(el.GetTypeId()) is ElementType typeEl)
        {
            typeParams = RevitElementInspector.ReadParameters(typeEl, unit, null, includeReadOnly: true, isTypeParam: true);
        }

        var result = new GetElementResult(
            hostDoc.Title,
            resolvedLinkName,
            item with { Parameters = null },
            instanceParams,
            typeParams);

        return new CommandExecutionResult(result, hostDoc.Title);
    }
}

internal sealed class ListLevelsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ListLevels;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListLevelsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var unitCode = UnitConverter.ToShortCode(unit);

        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .Select(l =>
            {
                var spec = req.IncludeProfileFfl ? safety.Profile.FindLevel(l.Name) : null;
                return new LevelDetailItem(
                    l.Id.Value,
                    l.UniqueId,
                    l.Name,
                    RevitUnitConverter.FromInternalFeetRounded(l.Elevation, unit),
                    spec?.SslMm,
                    spec?.FflMm,
                    spec?.FinishMm,
                    spec?.ClearHeightMm,
                    unitCode);
            })
            .ToList();

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = levels.Count, levels }, doc.Title);
    }
}

internal sealed class ListGridsHandler : ICommandHandler
{
    public string Method => CommandNames.ListGrids;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListGridsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        var grids = new FilteredElementCollector(doc)
            .OfClass(typeof(Grid))
            .Cast<Grid>()
            .OrderBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var curve = g.Curve;
                var p0 = curve.GetEndPoint(0);
                var p1 = curve.GetEndPoint(1);
                var dx = Math.Abs(p1.X - p0.X);
                var dy = Math.Abs(p1.Y - p0.Y);
                var orientation = g.IsCurved
                    ? "curved"
                    : dx < 1e-4 ? "vertical_X" : dy < 1e-4 ? "horizontal_Y" : "angled";

                return new GridItem(
                    g.Id.Value,
                    g.UniqueId,
                    g.Name,
                    g.IsCurved,
                    orientation,
                    RevitUnitConverter.FromInternalXyz(p0, unit),
                    RevitUnitConverter.FromInternalXyz(p1, unit),
                    RevitUnitConverter.FromInternalFeetRounded(curve.Length, unit));
            })
            .ToList();

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = grids.Count, grids }, doc.Title);
    }
}

internal sealed class ListViewsHandler : ICommandHandler
{
    public string Method => CommandNames.ListViews;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListViewsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        // Map ViewId -> SheetNumber for placed views
        var viewToSheet = new Dictionary<long, string>();
        foreach (var sheet in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
        {
            foreach (var vid in sheet.GetAllPlacedViews())
            {
                viewToSheet[vid.Value] = sheet.SheetNumber;
            }
        }

        var allViews = new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => v is not ViewSheet && v is not ViewSchedule)
            .Where(v => req.IncludeTemplates || !v.IsTemplate)
            .Where(v => string.IsNullOrWhiteSpace(req.ViewType) ||
                        string.Equals(v.ViewType.ToString(), req.ViewType.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(v => string.IsNullOrWhiteSpace(req.NameContains) ||
                        v.Name.Contains(req.NameContains.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(v => v.ViewType.ToString())
            .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(v =>
            {
                var tmplName = v.ViewTemplateId != ElementId.InvalidElementId
                    ? doc.GetElement(v.ViewTemplateId)?.Name
                    : null;
                viewToSheet.TryGetValue(v.Id.Value, out var sheetNum);
                return new ViewItem(
                    v.Id.Value,
                    v.UniqueId,
                    v.Name,
                    v.ViewType.ToString(),
                    v.Scale,
                    v.GenLevel?.Name,
                    v.IsTemplate,
                    tmplName,
                    sheetNum);
            })
            .ToList();

        var (items, page) = Pagination.Slice(allViews, req.Offset, req.Limit);
        return new CommandExecutionResult(new { documentTitle = doc.Title, views = items, page }, doc.Title);
    }
}

internal sealed class ListSheetsHandler : ICommandHandler
{
    public string Method => CommandNames.ListSheets;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListSheetsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        // Map SheetId -> TitleBlock family/type name
        var tbBySheet = new Dictionary<long, string>();
        foreach (var tb in new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_TitleBlocks)
            .WhereElementIsNotElementType())
        {
            if (tb.OwnerViewId != ElementId.InvalidElementId)
            {
                var t = doc.GetElement(tb.GetTypeId()) as ElementType;
                tbBySheet[tb.OwnerViewId.Value] = t is null ? tb.Name : $"{t.FamilyName}: {t.Name}";
            }
        }

        var allSheets = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSheet))
            .Cast<ViewSheet>()
            .Where(s => !s.IsPlaceholder)
            .Where(s => string.IsNullOrWhiteSpace(req.NumberContains) ||
                        s.SheetNumber.Contains(req.NumberContains.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(s => string.IsNullOrWhiteSpace(req.NameContains) ||
                        s.Name.Contains(req.NameContains.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(s => s.SheetNumber, StringComparer.OrdinalIgnoreCase)
            .Select(s =>
            {
                var placedNames = s.GetAllPlacedViews()
                    .Select(id => doc.GetElement(id)?.Name ?? id.Value.ToString())
                    .ToList();
                tbBySheet.TryGetValue(s.Id.Value, out var tbName);
                return new SheetItem(
                    s.Id.Value,
                    s.UniqueId,
                    s.SheetNumber,
                    s.Name,
                    placedNames.Count,
                    placedNames,
                    tbName);
            })
            .ToList();

        var (items, page) = Pagination.Slice(allSheets, req.Offset, req.Limit);
        return new CommandExecutionResult(new { documentTitle = doc.Title, sheets = items, page }, doc.Title);
    }
}

internal sealed class ListLinksHandler : ICommandHandler
{
    public string Method => CommandNames.ListLinks;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListLinksRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        var links = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .Cast<RevitLinkInstance>()
            .Select(inst =>
            {
                var linkType = doc.GetElement(inst.GetTypeId()) as RevitLinkType;
                var linkDoc = inst.GetLinkDocument();
                var xform = inst.GetTotalTransform();
                var angleDeg = Phase1Helpers.NormalizeZero(Math.Round(
                    UnitConverter.RadiansToDegrees(Math.Atan2(xform.BasisX.Y, xform.BasisX.X)), 3));

                string status = linkType is not null
                    ? linkType.GetLinkedFileStatus().ToString()
                    : (linkDoc is not null ? "Loaded" : "Unloaded");

                int? elemCount = null;
                if (linkDoc is not null)
                {
                    try
                    {
                        elemCount = new FilteredElementCollector(linkDoc).WhereElementIsNotElementType().GetElementCount();
                    }
                    catch { }
                }

                return new RevitLinkInfo(
                    inst.Id.Value,
                    inst.UniqueId,
                    inst.GetTypeId().Value,
                    inst.Name,
                    status,
                    linkDoc is not null,
                    linkDoc?.Title,
                    linkDoc?.PathName,
                    elemCount,
                    RevitUnitConverter.FromInternalXyz(xform.Origin, unit),
                    angleDeg);
            })
            .ToList();

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = links.Count, links }, doc.Title);
    }
}

internal sealed class ListFamiliesTypesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ListFamiliesTypes;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListFamiliesTypesRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        BuiltInCategory? bic = null;
        if (!string.IsNullOrWhiteSpace(req.Category))
        {
            bic = RevitElementInspector.ParseCategoryOrThrow(req.Category);
        }

        // Count instances per TypeId in one fast pass
        var usageCounts = new Dictionary<long, int>();
        var instCollector = new FilteredElementCollector(doc).WhereElementIsNotElementType();
        if (bic.HasValue)
        {
            instCollector = instCollector.OfCategory(bic.Value);
        }

        foreach (var inst in instCollector)
        {
            var tid = inst.GetTypeId();
            if (tid != ElementId.InvalidElementId)
            {
                usageCounts[tid.Value] = usageCounts.TryGetValue(tid.Value, out var c) ? c + 1 : 1;
            }
        }

        var typeCollector = new FilteredElementCollector(doc).WhereElementIsElementType();
        if (bic.HasValue)
        {
            typeCollector = typeCollector.OfCategory(bic.Value);
        }

        var matched = new List<FamilyTypeItem>();
        foreach (var el in typeCollector.OfType<ElementType>())
        {
            if (el.Category is null)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(req.FamilyName) &&
                !(el.FamilyName?.Contains(req.FamilyName.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(req.TypeName) &&
                !el.Name.Contains(req.TypeName.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var count = usageCounts.TryGetValue(el.Id.Value, out var c) ? c : 0;
            if (req.OnlyUnused && count > 0)
            {
                continue;
            }

            var compliant = safety.Profile.IsValidHnpName(el.Name) || safety.Profile.IsValidHnpName(el.FamilyName);
            if (req.OnlyNonCompliantHnp && compliant)
            {
                continue;
            }

            matched.Add(new FamilyTypeItem(
                el.Id.Value,
                el.UniqueId,
                el.Category.Name,
                el.FamilyName ?? "",
                el.Name,
                count,
                compliant));
        }

        var sorted = matched
            .OrderBy(x => x.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.FamilyName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.TypeName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var (items, page) = Pagination.Slice(sorted, req.Offset, req.Limit);
        return new CommandExecutionResult(new { documentTitle = doc.Title, types = items, page }, doc.Title);
    }
}

internal sealed class GetSelectionHandler : ICommandHandler
{
    public string Method => CommandNames.GetSelection;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var uiDoc = ctx.UiApp.ActiveUIDocument
            ?? throw new RevitCommandException(ErrorCodes.NoActiveDocument, "No active Revit UI document.");

        var doc = uiDoc.Document;
        var refs = uiDoc.Selection.GetElementIds()
            .Select(id => doc.GetElement(id))
            .Where(el => el is not null)
            .Select(el => new ElementRef(el!.Id.Value, el.UniqueId, el.Name, el.Category?.Name))
            .ToList();

        return new CommandExecutionResult(new SelectionResult(doc.Title, refs.Count, refs), doc.Title);
    }
}

internal sealed class SetSelectionHandler : ICommandHandler
{
    public string Method => CommandNames.SetSelection;
    public WriteTier Tier => WriteTier.Read; // UI highlight only; does not modify model geometry or DB

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new SetSelectionRequest([]));
        var uiDoc = ctx.UiApp.ActiveUIDocument
            ?? throw new RevitCommandException(ErrorCodes.NoActiveDocument, "No active Revit UI document.");

        var doc = uiDoc.Document;
        var validIds = new List<ElementId>();
        var missingIds = new List<long>();

        foreach (var rawId in req.ElementIds ?? [])
        {
            var eid = new ElementId(rawId);
            if (doc.GetElement(eid) is not null)
            {
                validIds.Add(eid);
            }
            else
            {
                missingIds.Add(rawId);
            }
        }

        uiDoc.Selection.SetElementIds(validIds);
        if (req.ZoomToFit && validIds.Count > 0)
        {
            try { uiDoc.ShowElements(validIds); } catch { }
        }

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                selectedCount = validIds.Count,
                selectedIds = validIds.Select(i => i.Value).ToList(),
                missingIds
            },
            doc.Title);
    }
}

internal sealed class GetModelSummaryHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.GetModelSummary;
    public WriteTier Tier => WriteTier.Read;

    private static readonly (string Label, BuiltInCategory Bic)[] SummaryCategories =
    [
        ("Walls", BuiltInCategory.OST_Walls),
        ("Floors", BuiltInCategory.OST_Floors),
        ("Ceilings", BuiltInCategory.OST_Ceilings),
        ("Roofs", BuiltInCategory.OST_Roofs),
        ("Doors", BuiltInCategory.OST_Doors),
        ("Windows", BuiltInCategory.OST_Windows),
        ("Stairs", BuiltInCategory.OST_Stairs),
        ("Railings", BuiltInCategory.OST_StairsRailing),
        ("StructuralColumns", BuiltInCategory.OST_StructuralColumns),
        ("StructuralFraming", BuiltInCategory.OST_StructuralFraming),
        ("StructuralFoundations", BuiltInCategory.OST_StructuralFoundation),
        ("Furniture", BuiltInCategory.OST_Furniture),
        ("Casework", BuiltInCategory.OST_Casework),
        ("PlumbingFixtures", BuiltInCategory.OST_PlumbingFixtures),
        ("MechanicalEquipment", BuiltInCategory.OST_MechanicalEquipment),
        ("ElectricalEquipment", BuiltInCategory.OST_ElectricalEquipment),
        ("LightingFixtures", BuiltInCategory.OST_LightingFixtures),
        ("Pipes", BuiltInCategory.OST_PipeCurves),
        ("Ducts", BuiltInCategory.OST_DuctCurves)
    ];

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var counts = new Dictionary<string, int>();
        foreach (var (label, bic) in SummaryCategories)
        {
            var c = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .GetElementCount();
            if (c > 0)
            {
                counts[label] = c;
            }
        }

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .ToList();

        var placedRooms = rooms.Count(r => r.Location is not null && r.Area > 0);
        var unplacedRooms = rooms.Count - placedRooms;

        var levels = new FilteredElementCollector(doc).OfClass(typeof(Level)).GetElementCount();
        var grids = new FilteredElementCollector(doc).OfClass(typeof(Grid)).GetElementCount();
        var sheets = new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Count(s => !s.IsPlaceholder);
        var schedules = new FilteredElementCollector(doc).OfClass(typeof(ViewSchedule)).Cast<ViewSchedule>().Count(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule);
        var views = new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Count(v => !v.IsTemplate && v is not ViewSheet && v is not ViewSchedule);
        var links = new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).GetElementCount();
        var warnings = doc.GetWarnings().Count;

        var summary = new ModelSummaryResult(
            doc.Title,
            doc.PathName,
            safety.DocumentGuard.IsProtectedDocument(doc.Title, doc.PathName),
            doc.IsWorkshared,
            warnings,
            levels,
            grids,
            placedRooms,
            unplacedRooms,
            views,
            sheets,
            schedules,
            links,
            counts);

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class GetPhasesHandler : ICommandHandler
{
    public string Method => CommandNames.GetPhases;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var phases = doc.Phases
            .Cast<Phase>()
            .Select(p => new PhaseInfo(p.Id.Value, p.UniqueId, p.Name))
            .ToList();

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = phases.Count, phases }, doc.Title);
    }
}

internal sealed class GetWorksetsHandler : ICommandHandler
{
    public string Method => CommandNames.GetWorksets;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        if (!doc.IsWorkshared)
        {
            return new CommandExecutionResult(new WorksetsResult(doc.Title, false, Array.Empty<WorksetItem>()), doc.Title);
        }

        var table = doc.GetWorksetTable();
        var activeId = table.GetActiveWorksetId();
        var list = new FilteredWorksetCollector(doc)
            .OfKind(WorksetKind.UserWorkset)
            .Select(ws => new WorksetItem(
                ws.Id.IntegerValue,
                ws.UniqueId.ToString(),
                ws.Name,
                ws.Kind.ToString(),
                ws.IsOpen,
                ws.Id == activeId,
                ws.Owner))
            .ToList();

        return new CommandExecutionResult(new WorksetsResult(doc.Title, true, list), doc.Title);
    }
}

internal sealed class GetProjectParametersHandler : ICommandHandler
{
    public string Method => CommandNames.GetProjectParameters;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var sharedLookup = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var sp in new FilteredElementCollector(doc).OfClass(typeof(SharedParameterElement)).Cast<SharedParameterElement>())
        {
            sharedLookup.TryAdd(sp.Name, sp.GuidValue.ToString());
        }

        var results = new List<ProjectParameterBindingInfo>();
        var map = doc.ParameterBindings;
        var iter = map.ForwardIterator();
        iter.Reset();
        while (iter.MoveNext())
        {
            if (iter.Key is not Definition def || iter.Current is not ElementBinding binding)
            {
                continue;
            }

            var cats = binding.Categories.Cast<Category>().Select(c => c.Name).OrderBy(n => n).ToList();
            var isShared = sharedLookup.TryGetValue(def.Name, out var guid);

            string dataType = "";
            string group = "";
            try { dataType = LabelUtils.GetLabelForSpec(def.GetDataType()); } catch { dataType = def.GetDataType()?.TypeId ?? ""; }
            try { group = LabelUtils.GetLabelForGroup(def.GetGroupTypeId()); } catch { group = def.GetGroupTypeId()?.TypeId ?? ""; }

            results.Add(new ProjectParameterBindingInfo(
                def.Name,
                isShared,
                guid,
                dataType,
                group,
                binding is InstanceBinding ? "Instance" : "Type",
                cats));
        }

        var sorted = results.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).ToList();
        return new CommandExecutionResult(new { documentTitle = doc.Title, count = sorted.Count, parameters = sorted }, doc.Title);
    }
}
