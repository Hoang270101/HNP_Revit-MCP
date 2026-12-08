using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Plumbing;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class AdvancedCheckAndAutoFixHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new CheckClashesHandler());
        registry.Register(new CheckUnjoinedHandler());
        registry.Register(new CheckMepConnectorsHandler());
        registry.Register(new CheckPipeSlopeHandler());
        registry.Register(new RunRulePackHandler(safety));
        registry.Register(new AutoFixHandler(safety));
    }
}

internal sealed class CheckClashesHandler : ICommandHandler
{
    public string Method => CommandNames.CheckClashes;
    public WriteTier Tier => WriteTier.Read;

    private sealed class ClashItem
    {
        public required Element Element { get; init; }
        public required Document Doc { get; init; }
        public required BoundingBoxInfo BBoxMm { get; init; }
        public string? LinkName { get; init; }
        public Transform? Transform { get; init; }
        public List<Solid>? CachedSolids { get; set; }
    }

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CheckClashesRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        if (req.CategoriesA is null || req.CategoriesA.Count == 0 ||
            req.CategoriesB is null || req.CategoriesB.Count == 0)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "Both categoriesA and categoriesB must contain at least one category.",
                suggestion: "Example: categoriesA=['Walls','Doors'], categoriesB=['StructuralColumns','StructuralFraming'].");
        }

        var bicsA = req.CategoriesA.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray();
        var bicsB = req.CategoriesB.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray();

        var itemsA = CollectItems(doc, bicsA, req.IncludeLinked);
        var itemsB = CollectItems(doc, bicsB, req.IncludeLinked);

        var geomOpts = new Options { DetailLevel = ViewDetailLevel.Fine, IncludeNonVisibleObjects = false };
        var issues = new List<QaIssue>();
        var seenPairs = new HashSet<string>();
        var maxPairs = Math.Clamp(req.MaxPairs <= 0 ? 500 : req.MaxPairs, 1, 2000);
        var bboxOverlaps = 0;
        var solidClashes = 0;

        foreach (var a in itemsA)
        {
            if (ctx.CancellationToken.IsCancellationRequested || issues.Count >= maxPairs) break;

            foreach (var b in itemsB)
            {
                if (ctx.CancellationToken.IsCancellationRequested || issues.Count >= maxPairs) break;

                // Skip identical element
                if (ReferenceEquals(a.Doc, b.Doc) && a.Element.Id == b.Element.Id) continue;

                // Canonical dedupe key
                var keyA = $"{a.LinkName ?? "HOST"}:{a.Element.Id.Value}";
                var keyB = $"{b.LinkName ?? "HOST"}:{b.Element.Id.Value}";
                var pairKey = string.CompareOrdinal(keyA, keyB) <= 0 ? $"{keyA}|{keyB}" : $"{keyB}|{keyA}";
                if (!seenPairs.Add(pairKey)) continue;

                // Fast 3D AABB check
                if (!QaRuleEngine.BoxesOverlap3D(a.BBoxMm, b.BBoxMm, req.ToleranceMm)) continue;

                // Skip hosted insert vs its host wall/floor/ceiling, or already joined host geometry
                if (ReferenceEquals(a.Doc, b.Doc))
                {
                    if (IsHostedPair(a.Element, b.Element)) continue;
                    try
                    {
                        if (JoinGeometryUtils.AreElementsJoined(doc, a.Element, b.Element)) continue;
                    }
                    catch { }
                }

                bboxOverlaps++;
                double? clashVolCm3 = null;

                if (req.UseSolidIntersection)
                {
                    var volCuFt = ComputeIntersectionVolumeCuFt(a, b, geomOpts);
                    if (volCuFt <= 1e-5) // < ~0.28 cm3: touching face or hollow bbox only
                    {
                        continue;
                    }
                    solidClashes++;
                    clashVolCm3 = Math.Round(UnitUtils.ConvertFromInternalUnits(volCuFt, UnitTypeId.CubicCentimeters), 1);
                }

                var labelA = $"{(a.LinkName is not null ? $"[{a.LinkName}] " : "")}{a.Element.Category?.Name} '{a.Element.Name}' ({a.Element.Id.Value})";
                var labelB = $"{(b.LinkName is not null ? $"[{b.LinkName}] " : "")}{b.Element.Category?.Name} '{b.Element.Name}' ({b.Element.Id.Value})";
                var volText = clashVolCm3.HasValue ? $" (solid overlap {clashVolCm3.Value:0.0} cm³)" : " (bounding box overlap)";

                var hostIds = new List<long>();
                if (a.LinkName is null) hostIds.Add(a.Element.Id.Value);
                if (b.LinkName is null) hostIds.Add(b.Element.Id.Value);

                issues.Add(new QaIssue(
                    "CLASH",
                    clashVolCm3 is > 100.0 ? IssueSeverity.Critical : IssueSeverity.Major,
                    "Clash Detection",
                    $"Clash between {labelA} and {labelB}{volText}.",
                    hostIds,
                    "Inspect both elements in a 3D section box or highlight host IDs with set_selection.",
                    LinkName: a.LinkName ?? b.LinkName));
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_clashes", issues, req.Offset, req.Limit,
            new
            {
                itemsACount = itemsA.Count,
                itemsBCount = itemsB.Count,
                bboxOverlaps,
                solidClashes,
                useSolidIntersection = req.UseSolidIntersection,
                includeLinked = req.IncludeLinked,
                cappedAtMaxPairs = issues.Count >= maxPairs
            });

        return new CommandExecutionResult(summary, doc.Title);
    }

    private static List<ClashItem> CollectItems(Document doc, BuiltInCategory[] bics, bool includeLinked)
    {
        var list = new List<ClashItem>();
        AddFromDoc(doc, bics, null, null, list);

        if (includeLinked)
        {
            foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            {
                var linkDoc = link.GetLinkDocument();
                if (linkDoc is not null)
                {
                    AddFromDoc(linkDoc, bics, linkDoc.Title, link.GetTotalTransform(), list);
                }
            }
        }
        return list;
    }

    private static void AddFromDoc(Document doc, BuiltInCategory[] bics, string? linkName, Transform? transform, List<ClashItem> target)
    {
        foreach (var bic in bics)
        {
            foreach (var el in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
            {
                var bb = RevitElementInspector.GetBoundingBoxInfo(el, LengthUnit.Millimeters, transform);
                if (bb is null) continue;
                target.Add(new ClashItem
                {
                    Element = el,
                    Doc = doc,
                    BBoxMm = bb,
                    LinkName = linkName,
                    Transform = transform
                });
            }
        }
    }

    private static bool IsHostedPair(Element a, Element b)
    {
        if (a is FamilyInstance fia && fia.Host?.Id == b.Id) return true;
        if (b is FamilyInstance fib && fib.Host?.Id == a.Id) return true;
        return false;
    }

    private static double ComputeIntersectionVolumeCuFt(ClashItem a, ClashItem b, Options opts)
    {
        a.CachedSolids ??= ExtractSolids(a.Element, opts, a.Transform);
        b.CachedSolids ??= ExtractSolids(b.Element, opts, b.Transform);

        double totalVol = 0;
        foreach (var sa in a.CachedSolids)
        {
            foreach (var sb in b.CachedSolids)
            {
                try
                {
                    var inter = BooleanOperationsUtils.ExecuteBooleanOperation(sa, sb, BooleanOperationsType.Intersect);
                    if (inter is not null && inter.Volume > 0)
                    {
                        totalVol += inter.Volume;
                    }
                }
                catch
                {
                    // Non-manifold / degenerated solid boolean failed; skip cleanly.
                }
            }
        }
        return totalVol;
    }

    private static List<Solid> ExtractSolids(Element el, Options opts, Transform? linkTransform)
    {
        var solids = new List<Solid>();
        GeometryElement? geom;
        try { geom = el.get_Geometry(opts); } catch { return solids; }
        if (geom is null) return solids;

        CollectGeometrySolids(geom, linkTransform, solids);
        return solids;
    }

    private static void CollectGeometrySolids(GeometryElement geom, Transform? linkTransform, List<Solid> target)
    {
        foreach (var obj in geom)
        {
            if (obj is Solid s && s.Volume > 1e-6)
            {
                if (linkTransform is not null && !linkTransform.IsIdentity)
                {
                    try { target.Add(SolidUtils.CreateTransformed(s, linkTransform)); } catch { }
                }
                else
                {
                    target.Add(s);
                }
            }
            else if (obj is GeometryInstance gi)
            {
                var instGeom = gi.GetInstanceGeometry();
                if (instGeom is not null)
                {
                    CollectGeometrySolids(instGeom, linkTransform, target);
                }
            }
        }
    }
}

internal sealed class CheckUnjoinedHandler : ICommandHandler
{
    public string Method => CommandNames.CheckUnjoined;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckUnjoinedRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var maxPairs = Math.Clamp(req.MaxPairs <= 0 ? 300 : req.MaxPairs, 1, 1000);
        var tolMm = Math.Max(1.0, req.ToleranceMm);

        var walls = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Walls)
            .WhereElementIsNotElementType()
            .Select(e => (El: e, BBox: RevitElementInspector.GetBoundingBoxInfo(e, LengthUnit.Millimeters)))
            .Where(x => x.BBox is not null)
            .ToList();

        var floors = req.CheckWallFloor
            ? new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Floors)
                .WhereElementIsNotElementType()
                .Select(e => (El: e, BBox: RevitElementInspector.GetBoundingBoxInfo(e, LengthUnit.Millimeters)))
                .Where(x => x.BBox is not null)
                .ToList()
            : [];

        var issues = new List<QaIssue>();

        // Wall <-> Floor unjoined intersections
        if (req.CheckWallFloor)
        {
            foreach (var w in walls)
            {
                if (issues.Count >= maxPairs) break;
                foreach (var f in floors)
                {
                    if (issues.Count >= maxPairs) break;
                    if (!QaRuleEngine.BoxesOverlap3D(w.BBox!, f.BBox!, tolMm)) continue;

                    bool joined;
                    try { joined = JoinGeometryUtils.AreElementsJoined(doc, w.El, f.El); }
                    catch { continue; }

                    if (!joined)
                    {
                        issues.Add(new QaIssue(
                            "UNJOINED_WALL_FLOOR",
                            IssueSeverity.Minor,
                            "Geometry Joins",
                            $"Wall '{w.El.Name}' ({w.El.Id.Value}) overlaps Floor '{f.El.Name}' ({f.El.Id.Value}) without a geometry join.",
                            [w.El.Id.Value, f.El.Id.Value],
                            "Join in Revit or run auto_fix('join_unjoined_walls_floors') on a scratch model.",
                            AutoFixable: true,
                            AutoFixAction: "join_unjoined_walls_floors"));
                    }
                }
            }
        }

        // Wall <-> Wall unjoined overlaps (excluding walls on different levels with non-overlapping Z)
        if (req.CheckWallWall)
        {
            for (var i = 0; i < walls.Count && issues.Count < maxPairs; i++)
            {
                for (var j = i + 1; j < walls.Count && issues.Count < maxPairs; j++)
                {
                    var a = walls[i];
                    var b = walls[j];
                    if (!QaRuleEngine.BoxesOverlap3D(a.BBox!, b.BBox!, tolMm)) continue;

                    bool joined;
                    try { joined = JoinGeometryUtils.AreElementsJoined(doc, a.El, b.El); }
                    catch { continue; }

                    if (!joined)
                    {
                        // Filter out mere corner/end touches by requiring meaningful XY overlap
                        if (!QaRuleEngine.BoxesOverlap2D(a.BBox!, b.BBox!, tolMm * 2.0)) continue;

                        issues.Add(new QaIssue(
                            "UNJOINED_WALL_WALL",
                            IssueSeverity.Minor,
                            "Geometry Joins",
                            $"Wall '{a.El.Name}' ({a.El.Id.Value}) overlaps Wall '{b.El.Name}' ({b.El.Id.Value}) without a geometry join.",
                            [a.El.Id.Value, b.El.Id.Value],
                            "Verify whether walls should be joined or trimmed.",
                            AutoFixable: true,
                            AutoFixAction: "join_unjoined_walls_floors"));
                    }
                }
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_unjoined", issues, req.Offset, req.Limit,
            new { wallCount = walls.Count, floorCount = floors.Count, unjoinedPairs = issues.Count });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckMepConnectorsHandler : ICommandHandler
{
    public string Method => CommandNames.CheckMepConnectors;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckMepConnectorsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        var domainFilter = req.Domains is { Count: > 0 }
            ? new HashSet<string>(req.Domains.Select(d => d.Trim()), StringComparer.OrdinalIgnoreCase)
            : null;

        var issues = new List<QaIssue>();
        var totalConnectors = 0;
        var openConnectors = 0;

        // 1. MEPCurves (pipes, ducts, conduits, cable trays)
        foreach (var curve in new FilteredElementCollector(doc).OfClass(typeof(MEPCurve)).Cast<MEPCurve>())
        {
            InspectConnectorManager(curve, curve.ConnectorManager, domainFilter, unit, issues, ref totalConnectors, ref openConnectors);
        }

        // 2. MEP FamilyInstances (fittings, fixtures, equipment, lighting)
        foreach (var fi in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
        {
            var cm = fi.MEPModel?.ConnectorManager;
            if (cm is not null)
            {
                InspectConnectorManager(fi, cm, domainFilter, unit, issues, ref totalConnectors, ref openConnectors);
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_mep_connectors", issues, req.Offset, req.Limit,
            new { totalPhysicalConnectors = totalConnectors, unconnectedCount = openConnectors });

        return new CommandExecutionResult(summary, doc.Title);
    }

    private static void InspectConnectorManager(
        Element owner,
        ConnectorManager? cm,
        HashSet<string>? domainFilter,
        LengthUnit unit,
        List<QaIssue> issues,
        ref int totalConnectors,
        ref int openConnectors)
    {
        if (cm is null) return;
        foreach (Connector conn in cm.Connectors)
        {
            if (conn.ConnectorType == ConnectorType.Logical) continue;

            var domainStr = conn.Domain.ToString();
            if (domainFilter is not null && !domainFilter.Any(d => domainStr.Contains(d, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            totalConnectors++;
            if (conn.IsConnected) continue;

            openConnectors++;
            var pt = RevitUnitConverter.FromInternalXyz(conn.Origin, unit, 1);
            var sys = conn.MEPSystem?.Name ?? "(unassigned system)";
            issues.Add(new QaIssue(
                "MEP_OPEN_CONNECTOR",
                IssueSeverity.Major,
                owner.Category?.Name ?? "MEP",
                $"Unconnected {domainStr} connector on '{owner.Name}' (id={owner.Id.Value}, system='{sys}') at ({pt.X}, {pt.Y}, {pt.Z}) {UnitConverter.ToShortCode(unit)}.",
                [owner.Id.Value],
                "Connect to adjacent pipe/duct/conduit or cap the open end."));
        }
    }
}

internal sealed class CheckPipeSlopeHandler : ICommandHandler
{
    public string Method => CommandNames.CheckPipeSlope;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckPipeSlopeRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var pipes = new FilteredElementCollector(doc)
            .OfClass(typeof(Pipe))
            .Cast<Pipe>()
            .ToList();

        var issues = new List<QaIssue>();
        var checkedHorizontal = 0;

        foreach (var pipe in pipes)
        {
            var sysName = pipe.MEPSystem?.Name ?? pipe.get_Parameter(BuiltInParameter.RBS_SYSTEM_NAME_PARAM)?.AsString() ?? "";
            if (!string.IsNullOrWhiteSpace(req.SystemNameContains) &&
                !sysName.Contains(req.SystemNameContains.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            // Skip vertical risers
            if (pipe.Location is LocationCurve lc && lc.Curve is Line line)
            {
                var len = line.Length;
                var dz = Math.Abs(line.GetEndPoint(1).Z - line.GetEndPoint(0).Z);
                if (len > 1e-6 && dz / len > 0.7)
                {
                    continue;
                }
            }

            checkedHorizontal++;
            var slopeParam = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_SLOPE);
            var slopePct = slopeParam is not null && slopeParam.HasValue ? slopeParam.AsDouble() * 100.0 : 0.0;

            if (slopePct < req.MinSlopePercent - 0.01)
            {
                issues.Add(new QaIssue(
                    "PIPE_SLOPE_LOW",
                    IssueSeverity.Major,
                    "Pipes",
                    $"Pipe id={pipe.Id.Value} (system '{sysName}') has slope {slopePct:0.2}% < minimum {req.MinSlopePercent:0.2}%.",
                    [pipe.Id.Value],
                    $"Adjust pipe slope to {req.MinSlopePercent:0.1}%–{req.MaxSlopePercent:0.1}% (TCVN 4474 drainage minimum)."));
            }
            else if (req.MaxSlopePercent > 0 && slopePct > req.MaxSlopePercent + 0.01)
            {
                issues.Add(new QaIssue(
                    "PIPE_SLOPE_HIGH",
                    IssueSeverity.Minor,
                    "Pipes",
                    $"Pipe id={pipe.Id.Value} (system '{sysName}') has slope {slopePct:0.2}% > maximum {req.MaxSlopePercent:0.2}%.",
                    [pipe.Id.Value],
                    "Verify whether steep slope is intentional or exceeds drainage velocity limits."));
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_pipe_slope", issues, req.Offset, req.Limit,
            new { totalPipes = pipes.Count, checkedHorizontalPipes = checkedHorizontal, minSlopePercent = req.MinSlopePercent, maxSlopePercent = req.MaxSlopePercent });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class RunRulePackHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.RunRulePack;
    public WriteTier Tier => WriteTier.Read;

    private static readonly BuiltInCategory[] TrackedKeyCategories =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation
    ];

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new RunRulePackRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var snapshot = CaptureSnapshot(doc, req.IncludeLinked);
        var report = QaRuleEngine.Evaluate(snapshot, safety.Profile, req.Rules, req.Thresholds, req.Offset, req.Limit);

        if (req.WriteReport)
        {
            var reportDir = req.ReportDirectory;
            if (string.IsNullOrWhiteSpace(reportDir) &&
                safety.Profile.Paths.TryGetValue("workspaceRoot", out var wsRoot) &&
                Directory.Exists(wsRoot))
            {
                reportDir = Path.Combine(wsRoot, "Revit MCP v2", "reports");
            }

            var (mdPath, jsonPath) = QaRuleEngine.WriteReportFiles(report, reportDir, req.ReportBaseName);
            report = report with { ReportMarkdownPath = mdPath, ReportJsonPath = jsonPath };
        }

        return new CommandExecutionResult(report, doc.Title);
    }

    private static QaModelSnapshot CaptureSnapshot(Document doc, bool includeLinked)
    {
        var warningCount = doc.GetWarnings().Count;

        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .Select(l => new QaLevelSnapshot(
                l.Id.Value,
                l.Name,
                RevitUnitConverter.FromInternalFeetRounded(l.Elevation, LengthUnit.Millimeters)))
            .ToList();

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .Select(r =>
            {
                double? targetArea = null;
                var tp = r.LookupParameter("VH_TargetArea");
                if (tp is not null && tp.StorageType == StorageType.Double && tp.HasValue)
                {
                    targetArea = UnitUtils.ConvertFromInternalUnits(tp.AsDouble(), UnitTypeId.SquareMeters);
                }

                return new QaRoomSnapshot(
                    r.Id.Value,
                    r.Number ?? "",
                    r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name,
                    RevitElementInspector.GetLevelName(doc, r),
                    RevitElementInspector.GetVhKey(r),
                    r.LookupParameter("VH_RoomId")?.AsString(),
                    r.Location is not null,
                    UnitUtils.ConvertFromInternalUnits(r.Area, UnitTypeId.SquareMeters),
                    targetArea,
                    RevitElementInspector.GetBoundingBoxInfo(r, LengthUnit.Millimeters));
            })
            .ToList();

        var openings = new List<QaOpeningSnapshot>();
        foreach (var (bic, catName) in new[] { (BuiltInCategory.OST_Doors, "Doors"), (BuiltInCategory.OST_Windows, "Windows") })
        {
            foreach (var el in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
            {
                var typeEl = doc.GetElement(el.GetTypeId()) as ElementType;
                var w = CheckDoorWindowScheduleHandler.ReadDimMm(el, typeEl, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM, BuiltInParameter.GENERIC_WIDTH);
                var h = CheckDoorWindowScheduleHandler.ReadDimMm(el, typeEl, BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.WINDOW_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM, BuiltInParameter.GENERIC_HEIGHT);
                double? headMm = null;
                var hp = el.get_Parameter(BuiltInParameter.INSTANCE_HEAD_HEIGHT_PARAM);
                if (hp is not null && hp.HasValue)
                {
                    headMm = RevitUnitConverter.FromInternalFeetRounded(hp.AsDouble(), LengthUnit.Millimeters);
                }
                else if (h.HasValue)
                {
                    var sp = el.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
                    var sillMm = sp is not null && sp.HasValue ? RevitUnitConverter.FromInternalFeetRounded(sp.AsDouble(), LengthUnit.Millimeters) : 0.0;
                    headMm = sillMm + h.Value;
                }

                var rawPt = RevitElementInspector.GetRawLocationPoint(el);
                openings.Add(new QaOpeningSnapshot(
                    el.Id.Value,
                    catName,
                    RevitElementInspector.GetMark(el),
                    RevitElementInspector.GetVhKey(el),
                    typeEl?.FamilyName,
                    typeEl?.Name ?? el.Name,
                    RevitElementInspector.GetLevelName(doc, el),
                    w,
                    h,
                    headMm,
                    rawPt is null ? null : RevitUnitConverter.FromInternalXyz(rawPt, LengthUnit.Millimeters)));
            }
        }

        var ceilings = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Ceilings)
            .WhereElementIsNotElementType()
            .Select(c =>
            {
                var p = c.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM);
                var hMm = p is not null && p.HasValue ? RevitUnitConverter.FromInternalFeetRounded(p.AsDouble(), LengthUnit.Millimeters) : 0.0;
                return new QaCeilingSnapshot(
                    c.Id.Value,
                    c.Name,
                    RevitElementInspector.GetLevelName(doc, c),
                    hMm,
                    RevitElementInspector.GetRoomLabel(doc, c));
            })
            .ToList();

        // Structural columns (local + optional loaded links)
        var colCount = 0;
        var keyedColCount = 0;
        foreach (var col in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType())
        {
            colCount++;
            if (!string.IsNullOrWhiteSpace(RevitElementInspector.GetVhKey(col))) keyedColCount++;
        }
        if (includeLinked && colCount == 0)
        {
            foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            {
                var linkDoc = link.GetLinkDocument();
                if (linkDoc is null) continue;
                foreach (var col in new FilteredElementCollector(linkDoc).OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType())
                {
                    colCount++;
                    if (!string.IsNullOrWhiteSpace(RevitElementInspector.GetVhKey(col))) keyedColCount++;
                }
            }
        }

        // Keyed vs unkeyed model elements
        var keyed = 0;
        var unkeyed = 0;
        var sampleUnkeyed = new List<long>();
        foreach (var bic in TrackedKeyCategories)
        {
            foreach (var el in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
            {
                if (!string.IsNullOrWhiteSpace(RevitElementInspector.GetVhKey(el)))
                {
                    keyed++;
                }
                else
                {
                    unkeyed++;
                    if (sampleUnkeyed.Count < 30) sampleUnkeyed.Add(el.Id.Value);
                }
            }
        }

        return new QaModelSnapshot(
            doc.Title,
            warningCount,
            levels,
            rooms,
            openings,
            ceilings,
            colCount,
            keyedColCount,
            keyed,
            unkeyed,
            sampleUnkeyed);
    }
}

internal sealed class AutoFixHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.AutoFix;
    public WriteTier Tier => WriteTier.InfoWrite; // Geometry actions escalate inside Execute()

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<AutoFixRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var action = (req.Action ?? "").Trim().ToLowerInvariant();

        var requiredTier = action == "join_unjoined_walls_floors"
            ? WriteTier.GeometryModify
            : WriteTier.InfoWrite;

        // Hard-enforced inside Revit (blocks join_unjoined_walls_floors on protected Home_ARC/STR/MEP!)
        safety.EnforceOrThrow(doc.Title, doc.PathName, requiredTier);

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var txOutcome = TransactionRunner.Run(doc, $"auto_fix_{action}", dryRun, _ => action switch
        {
            "delete_unplaced_rooms" => FixDeleteUnplacedRooms(doc, req.ElementIds),
            "purge_unused_loadable_types" => FixPurgeUnusedLoadableTypes(doc, req.ElementIds, req.NameFilter),
            "populate_missing_vh_keys" => FixPopulateMissingVhKeys(doc, req.Categories, req.ElementIds),
            "join_unjoined_walls_floors" => FixJoinUnjoinedWallsFloors(doc, req.ElementIds),
            _ => throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Unknown auto_fix action '{req.Action}'.",
                suggestion: "Valid safe actions: delete_unplaced_rooms, purge_unused_loadable_types, populate_missing_vh_keys, join_unjoined_walls_floors.")
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, requiredTier);
        }

        var result = new AutoFixResult(
            doc.Title,
            action,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static List<AutoFixItemOutcome> FixDeleteUnplacedRooms(Document doc, IReadOnlyList<long>? filterIds)
    {
        var idSet = filterIds is { Count: > 0 } ? new HashSet<long>(filterIds) : null;
        var targets = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .Where(r => r.Location is null && r.Area <= 0.001)
            .Where(r => idSet is null || idSet.Contains(r.Id.Value))
            .ToList();

        var outcomes = new List<AutoFixItemOutcome>();
        foreach (var r in targets)
        {
            var label = $"{r.Number} - {r.Name}";
            try
            {
                doc.Delete(r.Id);
                outcomes.Add(new AutoFixItemOutcome(r.Id.Value, label, "deleted_unplaced_room", true));
            }
            catch (Exception ex)
            {
                outcomes.Add(new AutoFixItemOutcome(r.Id.Value, label, "delete_failed", false, ex.Message));
            }
        }
        return outcomes;
    }

    private static List<AutoFixItemOutcome> FixPurgeUnusedLoadableTypes(Document doc, IReadOnlyList<long>? filterIds, string? nameFilter)
    {
        var idSet = filterIds is { Count: > 0 } ? new HashSet<long>(filterIds) : null;
        var usedTypeIds = new HashSet<long>();
        foreach (var el in new FilteredElementCollector(doc).WhereElementIsNotElementType())
        {
            var tid = el.GetTypeId();
            if (tid != ElementId.InvalidElementId) usedTypeIds.Add(tid.Value);
        }

        var candidates = new FilteredElementCollector(doc)
            .OfClass(typeof(FamilySymbol))
            .Cast<FamilySymbol>()
            .Where(fs => fs.Category is not null && fs.Category.CategoryType == CategoryType.Model)
            .Where(fs => !usedTypeIds.Contains(fs.Id.Value))
            .Where(fs => idSet is null || idSet.Contains(fs.Id.Value))
            .Where(fs => string.IsNullOrWhiteSpace(nameFilter) ||
                         fs.Name.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase) ||
                         fs.FamilyName.Contains(nameFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();

        var outcomes = new List<AutoFixItemOutcome>();
        foreach (var sym in candidates)
        {
            var label = $"{sym.FamilyName}: {sym.Name}";
            try
            {
                doc.Delete(sym.Id);
                outcomes.Add(new AutoFixItemOutcome(sym.Id.Value, label, "purged_unused_type", true));
            }
            catch (Exception ex)
            {
                outcomes.Add(new AutoFixItemOutcome(sym.Id.Value, label, "purge_failed", false, ex.Message));
            }
        }
        return outcomes;
    }

    private static List<AutoFixItemOutcome> FixPopulateMissingVhKeys(Document doc, IReadOnlyList<string>? categories, IReadOnlyList<long>? filterIds)
    {
        var idSet = filterIds is { Count: > 0 } ? new HashSet<long>(filterIds) : null;
        var bics = categories is { Count: > 0 }
            ? categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : [BuiltInCategory.OST_Walls, BuiltInCategory.OST_Floors, BuiltInCategory.OST_Ceilings, BuiltInCategory.OST_Doors, BuiltInCategory.OST_Windows, BuiltInCategory.OST_Rooms];

        var outcomes = new List<AutoFixItemOutcome>();
        foreach (var bic in bics)
        {
            var prefix = bic switch
            {
                BuiltInCategory.OST_Walls => "WALL",
                BuiltInCategory.OST_Floors => "FLR",
                BuiltInCategory.OST_Ceilings => "CLG",
                BuiltInCategory.OST_Doors => "DOOR",
                BuiltInCategory.OST_Windows => "WIN",
                BuiltInCategory.OST_Rooms => "ROOM",
                BuiltInCategory.OST_StructuralColumns => "COL",
                BuiltInCategory.OST_StructuralFraming => "BEAM",
                _ => "ELM"
            };

            foreach (var el in new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsNotElementType())
            {
                if (idSet is not null && !idSet.Contains(el.Id.Value)) continue;
                var p = el.LookupParameter("VH_Key");
                if (p is null || p.IsReadOnly) continue;
                if (!string.IsNullOrWhiteSpace(p.AsString())) continue;

                var mark = RevitElementInspector.GetMark(el)?.Trim();
                var roomNum = (el as Room)?.Number?.Trim();
                var suffix = !string.IsNullOrWhiteSpace(roomNum)
                    ? roomNum
                    : !string.IsNullOrWhiteSpace(mark) ? $"{mark}-{el.Id.Value}" : el.Id.Value.ToString();
                var newKey = $"{prefix}-{suffix}";

                var ok = p.Set(newKey);
                outcomes.Add(new AutoFixItemOutcome(el.Id.Value, el.Name, $"set_vh_key:{newKey}", ok, ok ? null : "Parameter.Set returned false."));
            }
        }
        return outcomes;
    }

    private static List<AutoFixItemOutcome> FixJoinUnjoinedWallsFloors(Document doc, IReadOnlyList<long>? filterIds)
    {
        var idSet = filterIds is { Count: > 0 } ? new HashSet<long>(filterIds) : null;
        var walls = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Walls).WhereElementIsNotElementType()
            .Select(e => (El: e, BBox: RevitElementInspector.GetBoundingBoxInfo(e, LengthUnit.Millimeters)))
            .Where(x => x.BBox is not null).ToList();
        var floors = new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Floors).WhereElementIsNotElementType()
            .Select(e => (El: e, BBox: RevitElementInspector.GetBoundingBoxInfo(e, LengthUnit.Millimeters)))
            .Where(x => x.BBox is not null).ToList();

        var outcomes = new List<AutoFixItemOutcome>();
        foreach (var w in walls)
        {
            foreach (var f in floors)
            {
                if (idSet is not null && !idSet.Contains(w.El.Id.Value) && !idSet.Contains(f.El.Id.Value)) continue;
                if (!QaRuleEngine.BoxesOverlap3D(w.BBox!, f.BBox!, 10.0)) continue;
                if (JoinGeometryUtils.AreElementsJoined(doc, w.El, f.El)) continue;

                try
                {
                    JoinGeometryUtils.JoinGeometry(doc, w.El, f.El);
                    outcomes.Add(new AutoFixItemOutcome(w.El.Id.Value, $"Wall {w.El.Id.Value} <-> Floor {f.El.Id.Value}", "joined", true));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new AutoFixItemOutcome(w.El.Id.Value, $"Wall {w.El.Id.Value} <-> Floor {f.El.Id.Value}", "join_failed", false, ex.Message));
                }
            }
        }
        return outcomes;
    }
}
