using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class ModelCheckHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new CheckWarningsHandler());
        registry.Register(new CheckRoomsHandler());
        registry.Register(new CheckDuplicatesHandler());
        registry.Register(new CheckNamingHandler(safety));
        registry.Register(new CheckRequiredParamsHandler());
        registry.Register(new CheckUnusedTypesHandler());
        registry.Register(new CheckDoorWindowScheduleHandler());
        registry.Register(new CheckCeilingHeightsHandler(safety));
    }

    internal static QaCheckSummary BuildSummary(
        string docTitle,
        string checkName,
        List<QaIssue> issues,
        int offset,
        int limit,
        object? metrics = null)
    {
        var sorted = issues
            .OrderBy(i => (int)i.Severity)
            .ThenBy(i => i.RuleId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var crit = sorted.Count(i => i.Severity == IssueSeverity.Critical);
        var maj = sorted.Count(i => i.Severity == IssueSeverity.Major);
        var min = sorted.Count(i => i.Severity == IssueSeverity.Minor);
        var info = sorted.Count(i => i.Severity == IssueSeverity.Info);
        var status = crit > 0 || maj > 0 ? "FAIL" : (min > 0 ? "WARN" : "PASS");
        var (paged, page) = Pagination.Slice(sorted, offset, limit);

        return new QaCheckSummary(docTitle, checkName, status, crit, maj, min, info, sorted.Count, paged, page, metrics);
    }
}

internal sealed class CheckWarningsHandler : ICommandHandler
{
    public string Method => CommandNames.CheckWarnings;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckWarningsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var warnings = doc.GetWarnings();

        var issues = new List<QaIssue>();
        var grouped = warnings.GroupBy(w => w.GetDescriptionText().Trim());
        var idx = 0;
        foreach (var grp in grouped.OrderByDescending(g => g.Count()))
        {
            idx++;
            var elemIds = grp
                .SelectMany(w => w.GetFailingElements().Concat(w.GetAdditionalElements()))
                .Where(id => id != ElementId.InvalidElementId)
                .Select(id => id.Value)
                .Distinct()
                .ToList();

            var text = grp.Key;
            var severity = text.Contains("identical instances", StringComparison.OrdinalIgnoreCase) ||
                           text.Contains("overlap", StringComparison.OrdinalIgnoreCase) ||
                           text.Contains("redundant", StringComparison.OrdinalIgnoreCase)
                ? IssueSeverity.Major
                : IssueSeverity.Minor;

            issues.Add(new QaIssue(
                $"WARN-{idx:00}",
                severity,
                "Revit Warnings",
                $"[x{grp.Count()}] {text}",
                elemIds,
                "Use set_selection(elementIds=[...]) to inspect failing elements in Revit and resolve the warning."));
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_warnings", issues, req.Offset, req.Limit,
            new { rawWarningCount = warnings.Count, uniqueWarningTypes = issues.Count });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckRoomsHandler : ICommandHandler
{
    public string Method => CommandNames.CheckRooms;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckRoomsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .OrderBy(r => r.Number, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var issues = new List<QaIssue>();
        var boundaryOpts = new SpatialElementBoundaryOptions();
        int placed = 0, unplaced = 0, unenclosed = 0, redundant = 0;

        foreach (var room in rooms)
        {
            if (room.Location is null)
            {
                unplaced++;
                issues.Add(new QaIssue(
                    "ROOM_UNPLACED",
                    IssueSeverity.Major,
                    "Rooms",
                    $"Room '{room.Number} - {room.Name}' (id={room.Id.Value}) is unplaced.",
                    [room.Id.Value],
                    "Place the room in a plan view or remove orphan unplaced rooms via auto_fix('delete_unplaced_rooms').",
                    AutoFixable: true,
                    AutoFixAction: "delete_unplaced_rooms"));
                continue;
            }

            placed++;
            var areaM2 = UnitUtils.ConvertFromInternalUnits(room.Area, UnitTypeId.SquareMeters);
            var segs = room.GetBoundarySegments(boundaryOpts);
            var hasBoundary = segs is not null && segs.Count > 0;

            if (areaM2 <= 0.001)
            {
                if (hasBoundary)
                {
                    redundant++;
                    issues.Add(new QaIssue(
                        "ROOM_REDUNDANT",
                        IssueSeverity.Critical,
                        "Rooms",
                        $"Room '{room.Number} - {room.Name}' on {RevitElementInspector.GetLevelName(doc, room) ?? "?"} appears redundant (duplicate room inside an already enclosed space).",
                        [room.Id.Value],
                        "Delete the duplicate room instance or separate the spaces with a room separation line."));
                }
                else
                {
                    unenclosed++;
                    issues.Add(new QaIssue(
                        "ROOM_UNENCLOSED",
                        IssueSeverity.Critical,
                        "Rooms",
                        $"Room '{room.Number} - {room.Name}' on {RevitElementInspector.GetLevelName(doc, room) ?? "?"} is not enclosed (area = 0 m²).",
                        [room.Id.Value],
                        "Verify surrounding walls have 'Room Bounding' enabled or close gaps with room separation lines."));
                }
                continue;
            }

            if (areaM2 < req.MinRoomAreaM2)
            {
                issues.Add(new QaIssue(
                    "ROOM_SMALL_AREA",
                    IssueSeverity.Minor,
                    "Rooms",
                    $"Room '{room.Number} - {room.Name}' area ({areaM2:0.00} m²) is below {req.MinRoomAreaM2:0.00} m².",
                    [room.Id.Value],
                    "Confirm whether this is intentional (e.g., chase/shaft) or a misplaced room separation line."));
            }

            var targetParam = room.LookupParameter("VH_TargetArea");
            if (targetParam is not null && targetParam.StorageType == StorageType.Double && targetParam.HasValue)
            {
                var targetM2 = UnitUtils.ConvertFromInternalUnits(targetParam.AsDouble(), UnitTypeId.SquareMeters);
                if (targetM2 > 0)
                {
                    var pct = Math.Abs(areaM2 - targetM2) / targetM2 * 100.0;
                    if (pct > req.AreaTolerancePercent)
                    {
                        issues.Add(new QaIssue(
                            "ROOM_AREA_VARIANCE",
                            IssueSeverity.Minor,
                            "Rooms",
                            $"Room '{room.Number} - {room.Name}' actual {areaM2:0.00} m² vs VH_TargetArea {targetM2:0.00} m² ({pct:F1}% diff > {req.AreaTolerancePercent:F0}%).",
                            [room.Id.Value],
                            "Verify partition geometry or update VH_TargetArea from the architectural room schedule."));
                    }
                }
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_rooms", issues, req.Offset, req.Limit,
            new { totalRooms = rooms.Count, placed, unplaced, unenclosed, redundant });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckDuplicatesHandler : ICommandHandler
{
    public string Method => CommandNames.CheckDuplicates;
    public WriteTier Tier => WriteTier.Read;

    private static readonly BuiltInCategory[] DefaultCategories =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation,
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_LightingFixtures
    ];

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckDuplicatesRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : DefaultCategories;

        var bucketMm = Math.Max(1.0, req.ToleranceMm);
        var issues = new List<QaIssue>();
        var scanned = 0;

        foreach (var bic in bics)
        {
            var buckets = new Dictionary<string, List<Element>>();
            var elems = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .ToList();

            foreach (var el in elems)
            {
                scanned++;
                var sig = BuildGeometrySignature(el, bucketMm);
                if (sig is null) continue;

                var key = $"{el.GetTypeId().Value}|{sig}";
                if (!buckets.TryGetValue(key, out var list))
                {
                    list = [];
                    buckets[key] = list;
                }
                list.Add(el);
            }

            foreach (var dupGroup in buckets.Values.Where(g => g.Count > 1))
            {
                var first = dupGroup[0];
                var ids = dupGroup.Select(e => e.Id.Value).OrderBy(x => x).ToList();
                var lvl = RevitElementInspector.GetLevelName(doc, first) ?? "?";
                issues.Add(new QaIssue(
                    "DUPLICATE_ELEMENT",
                    IssueSeverity.Major,
                    first.Category?.Name ?? bic.ToString(),
                    $"{dupGroup.Count} overlapping identical '{first.Name}' elements at the same location on {lvl} (within {bucketMm:0.#} mm).",
                    ids,
                    "Inspect with set_selection(elementIds=[...]) and delete the redundant duplicate instance(s)."));
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_duplicates", issues, req.Offset, req.Limit,
            new { scannedElements = scanned, duplicateGroups = issues.Count, toleranceMm = bucketMm });

        return new CommandExecutionResult(summary, doc.Title);
    }

    private static string? BuildGeometrySignature(Element el, double bucketMm)
    {
        long Q(double feet) => (long)Math.Round(UnitUtils.ConvertFromInternalUnits(feet, UnitTypeId.Millimeters) / bucketMm);

        if (el.Location is LocationPoint lp)
        {
            return $"P:{Q(lp.Point.X)},{Q(lp.Point.Y)},{Q(lp.Point.Z)}";
        }

        if (el.Location is LocationCurve lc && lc.Curve is not null)
        {
            var a = lc.Curve.GetEndPoint(0);
            var b = lc.Curve.GetEndPoint(1);
            var sa = $"{Q(a.X)},{Q(a.Y)},{Q(a.Z)}";
            var sb = $"{Q(b.X)},{Q(b.Y)},{Q(b.Z)}";
            // Order-independent endpoints so reversed duplicate walls are caught too!
            return string.CompareOrdinal(sa, sb) <= 0 ? $"C:{sa}|{sb}" : $"C:{sb}|{sa}";
        }

        var bb = el.get_BoundingBox(null);
        if (bb is not null)
        {
            return $"B:{Q(bb.Min.X)},{Q(bb.Min.Y)},{Q(bb.Min.Z)}|{Q(bb.Max.X)},{Q(bb.Max.Y)},{Q(bb.Max.Z)}";
        }

        return null;
    }
}

internal sealed class CheckNamingHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CheckNaming;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckNamingRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var pattern = string.IsNullOrWhiteSpace(req.CustomRegex)
            ? safety.Profile.NamingStandard.Pattern
            : req.CustomRegex.Trim();
        var regex = new Regex(pattern, RegexOptions.Compiled);

        BuiltInCategory[]? bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : null;

        // Count placed instances per type
        var usage = new Dictionary<long, List<long>>();
        var instCol = new FilteredElementCollector(doc).WhereElementIsNotElementType();
        foreach (var el in instCol)
        {
            if (el.Category is null) continue;
            var tid = el.GetTypeId();
            if (tid == ElementId.InvalidElementId) continue;
            if (!usage.TryGetValue(tid.Value, out var ids))
            {
                ids = [];
                usage[tid.Value] = ids;
            }
            if (ids.Count < 10) ids.Add(el.Id.Value);
        }

        var issues = new List<QaIssue>();
        var checkedTypes = 0;

        IEnumerable<ElementType> typeQuery;
        if (bics is not null)
        {
            var list = new List<ElementType>();
            foreach (var bic in bics)
            {
                list.AddRange(new FilteredElementCollector(doc).OfCategory(bic).WhereElementIsElementType().OfType<ElementType>());
            }
            typeQuery = list;
        }
        else
        {
            typeQuery = new FilteredElementCollector(doc).WhereElementIsElementType().OfType<ElementType>();
        }

        foreach (var et in typeQuery)
        {
            if (et.Category is null || et.Category.CategoryType != CategoryType.Model)
            {
                continue;
            }
            if (et is RevitLinkType ||
                et.Category.Id.Value == (long)BuiltInCategory.OST_RvtLinks ||
                et.Category.Name.EndsWith(".dwg", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(et.FamilyName, "Import Symbol", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var hasPlaced = usage.TryGetValue(et.Id.Value, out var sampleInstIds) && sampleInstIds.Count > 0;
            if (!hasPlaced && !req.IncludeUnusedTypes)
            {
                continue;
            }

            checkedTypes++;
            var compliant = regex.IsMatch(et.Name) || (!string.IsNullOrWhiteSpace(et.FamilyName) && regex.IsMatch(et.FamilyName));
            if (compliant) continue;

            var abbr = safety.Profile.NamingStandard.Abbreviations
                .FirstOrDefault(kv => kv.Key.Replace(" ", "").Equals(et.Category.Name.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)).Value ?? "<ABBR>";

            issues.Add(new QaIssue(
                "NAMING_CONVENTION",
                hasPlaced ? IssueSeverity.Major : IssueSeverity.Minor,
                et.Category.Name,
                $"{(hasPlaced ? "Placed" : "Unused")} type '{et.FamilyName}: {et.Name}' does not match '{pattern}'.",
                hasPlaced ? sampleInstIds! : [et.Id.Value],
                $"Rename or duplicate to 'HNP_{abbr}_<DescriptiveName>' (see vibe://standards/naming)."));
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_naming", issues, req.Offset, req.Limit,
            new { checkedTypes, pattern, nonCompliantCount = issues.Count });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckRequiredParamsHandler : ICommandHandler
{
    public string Method => CommandNames.CheckRequiredParams;
    public WriteTier Tier => WriteTier.Read;

    private static readonly BuiltInCategory[] DefaultCategories =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming
    ];

    private static readonly string[] DefaultParams = ["VH_Key", "Mark"];

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckRequiredParamsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : DefaultCategories;

        var paramNames = req.RequiredParameters is { Count: > 0 }
            ? req.RequiredParameters.Where(p => !string.IsNullOrWhiteSpace(p)).Select(p => p.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
            : DefaultParams;

        var issues = new List<QaIssue>();
        var scanned = 0;

        foreach (var bic in bics)
        {
            var elems = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType()
                .ToList();
            if (elems.Count == 0) continue;

            var catLabel = elems[0].Category?.Name ?? bic.ToString();
            foreach (var pName in paramNames)
            {
                var missingIds = new List<long>();
                foreach (var el in elems)
                {
                    scanned++;
                    var p = el.LookupParameter(pName);
                    var val = p is null ? null : RevitElementInspector.GetParameterText(p);
                    if (string.IsNullOrWhiteSpace(val))
                    {
                        missingIds.Add(el.Id.Value);
                    }
                }

                if (missingIds.Count > 0)
                {
                    var isVhKey = string.Equals(pName, "VH_Key", StringComparison.OrdinalIgnoreCase);
                    issues.Add(new QaIssue(
                        "MISSING_REQUIRED_PARAM",
                        IssueSeverity.Minor,
                        catLabel,
                        $"{missingIds.Count} of {elems.Count} {catLabel} element(s) are missing required parameter '{pName}'.",
                        missingIds.Take(30).ToList(),
                        isVhKey
                            ? "Run auto_fix('populate_missing_vh_keys', dryRun=true) or set_parameters to populate."
                            : $"Populate '{pName}' via set_parameters or apply_parameter_table.",
                        AutoFixable: isVhKey,
                        AutoFixAction: isVhKey ? "populate_missing_vh_keys" : null));
                }
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_required_params", issues, req.Offset, req.Limit,
            new { checkedParameters = paramNames, totalChecks = scanned });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckUnusedTypesHandler : ICommandHandler
{
    public string Method => CommandNames.CheckUnusedTypes;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckUnusedTypesRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        BuiltInCategory[]? bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : null;

        var usedTypeIds = new HashSet<long>();
        foreach (var el in new FilteredElementCollector(doc).WhereElementIsNotElementType())
        {
            var tid = el.GetTypeId();
            if (tid != ElementId.InvalidElementId)
            {
                usedTypeIds.Add(tid.Value);
            }
        }

        IEnumerable<ElementType> types = bics is not null
            ? bics.SelectMany(b => new FilteredElementCollector(doc).OfCategory(b).WhereElementIsElementType().OfType<ElementType>())
            : new FilteredElementCollector(doc).WhereElementIsElementType().OfType<ElementType>();

        var issues = new List<QaIssue>();
        var loadableUnused = 0;
        var systemUnused = 0;

        foreach (var et in types)
        {
            if (et.Category is null || et.Category.CategoryType != CategoryType.Model) continue;
            if (usedTypeIds.Contains(et.Id.Value)) continue;

            var isLoadable = et is FamilySymbol;
            if (req.LoadableFamiliesOnly && !isLoadable) continue;

            if (isLoadable) loadableUnused++; else systemUnused++;

            issues.Add(new QaIssue(
                "UNUSED_TYPE",
                IssueSeverity.Minor,
                et.Category.Name,
                $"Unused {(isLoadable ? "loadable" : "system")} type '{et.FamilyName}: {et.Name}' (0 placed instances).",
                [et.Id.Value],
                isLoadable
                    ? "Safe to purge via auto_fix('purge_unused_loadable_types', dryRun=true)."
                    : "Review and purge unused system family types if no longer needed.",
                AutoFixable: isLoadable,
                AutoFixAction: isLoadable ? "purge_unused_loadable_types" : null));
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_unused_types", issues, req.Offset, req.Limit,
            new { loadableUnused, systemUnused, totalUnused = issues.Count });

        return new CommandExecutionResult(summary, doc.Title);
    }
}

internal sealed class CheckDoorWindowScheduleHandler : ICommandHandler
{
    public string Method => CommandNames.CheckDoorWindowSchedule;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckDoorWindowScheduleRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var openings = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Doors)
            .WhereElementIsNotElementType()
            .Concat(new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Windows)
                .WhereElementIsNotElementType())
            .ToList();

        var issues = new List<QaIssue>();
        var markMap = new Dictionary<string, List<long>>(StringComparer.OrdinalIgnoreCase);

        foreach (var el in openings)
        {
            var cat = el.Category?.Name ?? "Opening";
            var mark = RevitElementInspector.GetMark(el)?.Trim();
            var vhTag = el.LookupParameter("VH_Tag")?.AsString()?.Trim();
            var typeEl = doc.GetElement(el.GetTypeId()) as ElementType;
            var typeName = typeEl?.Name ?? el.Name;

            if (string.IsNullOrWhiteSpace(mark))
            {
                issues.Add(new QaIssue(
                    "OPENING_MISSING_MARK",
                    IssueSeverity.Major,
                    cat,
                    $"{cat} id={el.Id.Value} ('{typeName}') has empty Mark.",
                    [el.Id.Value],
                    "Assign unique schedule Mark (e.g., D1, W2) via set_parameters."));
            }
            else
            {
                if (!markMap.TryGetValue(mark, out var list))
                {
                    list = [];
                    markMap[mark] = list;
                }
                list.Add(el.Id.Value);

                if (!string.IsNullOrWhiteSpace(vhTag) && !string.Equals(mark, vhTag, StringComparison.OrdinalIgnoreCase))
                {
                    issues.Add(new QaIssue(
                        "OPENING_MARK_TAG_MISMATCH",
                        IssueSeverity.Minor,
                        cat,
                        $"{cat} id={el.Id.Value} has Mark='{mark}' but VH_Tag='{vhTag}'.",
                        [el.Id.Value],
                        "Synchronize Mark and VH_Tag so schedules match the BOQ."));
                }
            }

            var widthMm = ReadDimMm(el, typeEl, BuiltInParameter.DOOR_WIDTH, BuiltInParameter.WINDOW_WIDTH, BuiltInParameter.FAMILY_WIDTH_PARAM, BuiltInParameter.GENERIC_WIDTH);
            var heightMm = ReadDimMm(el, typeEl, BuiltInParameter.DOOR_HEIGHT, BuiltInParameter.WINDOW_HEIGHT, BuiltInParameter.FAMILY_HEIGHT_PARAM, BuiltInParameter.GENERIC_HEIGHT);

            if (widthMm is <= 0 || heightMm is <= 0)
            {
                issues.Add(new QaIssue(
                    "OPENING_INVALID_DIMENSION",
                    IssueSeverity.Major,
                    cat,
                    $"{cat} '{mark ?? el.Id.ToString()}' ('{typeName}') has zero/missing width or height parameter.",
                    [el.Id.Value],
                    "Inspect family type width/height parameters."));
            }
            else if (widthMm.HasValue && heightMm.HasValue)
            {
                var parsed = QaRuleEngine.TryExtractDimensionsFromTypeName(typeName);
                if (parsed.HasValue)
                {
                    var dw = Math.Abs(widthMm.Value - parsed.Value.WidthMm);
                    var dh = Math.Abs(heightMm.Value - parsed.Value.HeightMm);
                    if (dw > req.DimensionToleranceMm || dh > req.DimensionToleranceMm)
                    {
                        issues.Add(new QaIssue(
                            "OPENING_TYPE_DIM_MISMATCH",
                            IssueSeverity.Major,
                            cat,
                            $"{cat} '{mark ?? el.Id.ToString()}' type name '{typeName}' implies {parsed.Value.WidthMm:0}×{parsed.Value.HeightMm:0} mm, but actual dimensions are {widthMm.Value:0}×{heightMm.Value:0} mm.",
                            [el.Id.Value],
                            "Update the family type Width/Height parameters or rename the type to match actual size."));
                    }
                }
            }
        }

        // Duplicate Marks (informational/minor — multiple identical window marks like W5 are sometimes intentional, flag as Minor)
        foreach (var kv in markMap.Where(kv => kv.Value.Count > 1))
        {
            issues.Add(new QaIssue(
                "OPENING_DUPLICATE_MARK",
                IssueSeverity.Minor,
                "Doors & Windows",
                $"Opening Mark '{kv.Key}' is shared by {kv.Value.Count} instances.",
                kv.Value,
                "Verify whether identical Mark is intentional (type-style tag) or should be unique per opening."));
        }

        // Optional expected BOQ mark parity
        if (req.ExpectedMarks is { Count: > 0 })
        {
            foreach (var expected in req.ExpectedMarks.Where(m => !string.IsNullOrWhiteSpace(m)).Select(m => m.Trim()))
            {
                if (!markMap.ContainsKey(expected))
                {
                    issues.Add(new QaIssue(
                        "OPENING_MISSING_FROM_MODEL",
                        IssueSeverity.Major,
                        "Doors & Windows",
                        $"Expected BOQ opening Mark '{expected}' was not found in '{doc.Title}'.",
                        [],
                        $"Verify whether '{expected}' is placed, untagged, or deferred to Site DWG."));
                }
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_door_window_schedule", issues, req.Offset, req.Limit,
            new { totalOpenings = openings.Count, uniqueMarks = markMap.Count });

        return new CommandExecutionResult(summary, doc.Title);
    }

    internal static double? ReadDimMm(Element inst, ElementType? typeEl, params BuiltInParameter[] bips)
    {
        foreach (var bip in bips)
        {
            var p = inst.get_Parameter(bip) ?? typeEl?.get_Parameter(bip);
            if (p is not null && p.StorageType == StorageType.Double && p.HasValue)
            {
                return UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters);
            }
        }
        return null;
    }
}

internal sealed class CheckCeilingHeightsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CheckCeilingHeights;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new CheckCeilingHeightsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var ceilings = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Ceilings)
            .WhereElementIsNotElementType()
            .ToList();

        var issues = new List<QaIssue>();
        foreach (var c in ceilings)
        {
            var p = c.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM);
            if (p is null || !p.HasValue) continue;

            var heightAboveSslMm = UnitUtils.ConvertFromInternalUnits(p.AsDouble(), UnitTypeId.Millimeters);
            if (c.Name.Contains("soffit", StringComparison.OrdinalIgnoreCase) || heightAboveSslMm < 0)
            {
                continue;
            }
            var levelName = RevitElementInspector.GetLevelName(doc, c);
            var lvlSpec = safety.Profile.FindLevel(levelName);
            var finishMm = req.SubtractProfileFinish && lvlSpec is not null ? lvlSpec.FinishMm : 0.0;
            var clearHeightMm = heightAboveSslMm - finishMm;

            var roomLabel = RevitElementInspector.GetRoomLabel(doc, c);
            var isWet = QaRuleEngine.IsWcName(roomLabel) || QaRuleEngine.IsWcName(c.Name);
            var noFanLevel = string.Equals(levelName, "3F", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(levelName, "Tum", StringComparison.OrdinalIgnoreCase);
            var minReq = isWet || noFanLevel ? req.MinClearHeightMm : req.FanRoomMinClearHeightMm;

            if (clearHeightMm < minReq - 1.0)
            {
                issues.Add(new QaIssue(
                    "CEILING_LOW_CLEARANCE",
                    IssueSeverity.Major,
                    "Ceilings",
                    $"Ceiling '{c.Name}' on {levelName ?? "?"} ({roomLabel ?? "unassigned room"}): clear height {clearHeightMm:0} mm FFL (SSL+{heightAboveSslMm:0} mm - {finishMm:0} mm) < {minReq:0} mm.",
                    [c.Id.Value],
                    $"Raise CEILING_HEIGHTABOVELEVEL_PARAM to at least {minReq + finishMm:0} mm."));
            }
            else if (lvlSpec?.ClearHeightMm is not null && !isWet && Math.Abs(clearHeightMm - lvlSpec.ClearHeightMm.Value) > 150.0)
            {
                issues.Add(new QaIssue(
                    "CEILING_PROFILE_VARIANCE",
                    IssueSeverity.Info,
                    "Ceilings",
                    $"Ceiling '{c.Name}' on {levelName} is {clearHeightMm:0} mm FFL vs House Plan 5 standard {lvlSpec.ClearHeightMm.Value:0} mm.",
                    [c.Id.Value],
                    "Confirm whether dropped soffit/bulkhead height is intentional."));
            }
        }

        var summary = ModelCheckHandlers.BuildSummary(
            doc.Title, "check_ceiling_heights", issues, req.Offset, req.Limit,
            new { totalCeilings = ceilings.Count, minClearHeightMm = req.MinClearHeightMm, fanRoomMinClearHeightMm = req.FanRoomMinClearHeightMm });

        return new CommandExecutionResult(summary, doc.Title);
    }
}
