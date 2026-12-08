using System.IO;
using System.Text;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class TakeoffAndScheduleHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new QuantityTakeoffHandler());
        registry.Register(new ListSchedulesHandler());
        registry.Register(new ReadScheduleHandler());
        registry.Register(new CreateScheduleHandler(safety));
        registry.Register(new ExportScheduleCsvHandler());
    }
}

internal sealed class QuantityTakeoffHandler : ICommandHandler
{
    public string Method => CommandNames.QuantityTakeoff;
    public WriteTier Tier => WriteTier.Read;

    private static readonly BuiltInCategory[] DefaultTakeoffCategories =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation
    ];

    private sealed class Accumulator
    {
        public string? Category;
        public string? FamilyName;
        public string? TypeName;
        public string? LevelName;
        public string? LinkName;
        public int Count;
        public double LengthFeet;
        public double AreaSqFeet;
        public double VolumeCuFeet;
        public List<long> SampleIds = [];
    }

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new QuantityTakeoffRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var unitCode = UnitConverter.ToShortCode(unit);

        var bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : DefaultTakeoffCategories;

        var groupTokens = (req.GroupBy ?? "category,type,level")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => t.ToLowerInvariant())
            .ToHashSet();

        var byCategory = groupTokens.Contains("category") || groupTokens.Count == 0;
        var byType = groupTokens.Contains("type");
        var byFamily = groupTokens.Contains("family") || byType;
        var byLevel = groupTokens.Contains("level");

        var groups = new Dictionary<string, Accumulator>(StringComparer.OrdinalIgnoreCase);
        var scanned = 0;

        AccumulateDoc(doc, bics, req.Level, byCategory, byFamily, byType, byLevel, req.IncludeSampleIds, linkName: null, groups, ref scanned);

        if (req.IncludeLinked)
        {
            foreach (var link in new FilteredElementCollector(doc).OfClass(typeof(RevitLinkInstance)).Cast<RevitLinkInstance>())
            {
                var linkDoc = link.GetLinkDocument();
                if (linkDoc is not null)
                {
                    AccumulateDoc(linkDoc, bics, req.Level, byCategory, byFamily, byType, byLevel, req.IncludeSampleIds, link.Name, groups, ref scanned);
                }
            }
        }

        var rows = groups.Values
            .OrderBy(a => a.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.LevelName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(a => a.TypeName, StringComparer.OrdinalIgnoreCase)
            .Select(a => new QuantityGroupRow(
                a.Category,
                a.FamilyName,
                a.TypeName,
                a.LevelName,
                a.LinkName,
                a.Count,
                RevitUnitConverter.FromInternalFeetRounded(a.LengthFeet, unit, 2),
                Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(a.AreaSqFeet, UnitTypeId.SquareMeters), 3)),
                Phase1Helpers.NormalizeZero(Math.Round(UnitUtils.ConvertFromInternalUnits(a.VolumeCuFeet, UnitTypeId.CubicMeters), 3)),
                req.IncludeSampleIds ? a.SampleIds : null))
            .ToList();

        var (paged, pageInfo) = Pagination.Slice(rows, req.Offset, req.Limit);
        var result = new QuantityTakeoffResult(doc.Title, unitCode, scanned, paged, pageInfo);
        return new CommandExecutionResult(result, doc.Title);
    }

    private static void AccumulateDoc(
        Document doc,
        BuiltInCategory[] bics,
        string? levelFilter,
        bool byCategory,
        bool byFamily,
        bool byType,
        bool byLevel,
        bool includeSampleIds,
        string? linkName,
        Dictionary<string, Accumulator> groups,
        ref int scanned)
    {
        foreach (var bic in bics)
        {
            var collector = new FilteredElementCollector(doc)
                .OfCategory(bic)
                .WhereElementIsNotElementType();

            foreach (var el in collector)
            {
                var lvl = RevitElementInspector.GetLevelName(doc, el);
                if (!string.IsNullOrWhiteSpace(levelFilter) &&
                    !string.Equals(lvl, levelFilter.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                scanned++;
                var typeEl = doc.GetElement(el.GetTypeId()) as ElementType;
                var catName = byCategory ? (el.Category?.Name ?? bic.ToString()) : null;
                var famName = byFamily ? (typeEl?.FamilyName ?? "") : null;
                var typeName = byType ? (typeEl?.Name ?? el.Name) : null;
                var lvlKey = byLevel ? (lvl ?? "(no level)") : null;

                var key = $"{linkName ?? ""}|{catName}|{famName}|{typeName}|{lvlKey}";
                if (!groups.TryGetValue(key, out var acc))
                {
                    acc = new Accumulator
                    {
                        Category = catName,
                        FamilyName = famName,
                        TypeName = typeName,
                        LevelName = lvlKey,
                        LinkName = linkName
                    };
                    groups[key] = acc;
                }

                acc.Count++;
                acc.LengthFeet += ReadDoubleParam(el, BuiltInParameter.CURVE_ELEM_LENGTH, BuiltInParameter.INSTANCE_LENGTH_PARAM);
                acc.AreaSqFeet += el is Room rm
                    ? rm.Area
                    : ReadDoubleParam(el, BuiltInParameter.HOST_AREA_COMPUTED, BuiltInParameter.ROOM_AREA);
                acc.VolumeCuFeet += el is Room rmv
                    ? rmv.Volume
                    : ReadDoubleParam(el, BuiltInParameter.HOST_VOLUME_COMPUTED, BuiltInParameter.ROOM_VOLUME);

                if (includeSampleIds && acc.SampleIds.Count < 10)
                {
                    acc.SampleIds.Add(el.Id.Value);
                }
            }
        }
    }

    private static double ReadDoubleParam(Element el, params BuiltInParameter[] bips)
    {
        foreach (var bip in bips)
        {
            var p = el.get_Parameter(bip);
            if (p is not null && p.StorageType == StorageType.Double && p.HasValue)
            {
                return p.AsDouble();
            }
        }
        return 0.0;
    }
}

internal sealed class ListSchedulesHandler : ICommandHandler
{
    public string Method => CommandNames.ListSchedules;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var schedules = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSchedule))
            .Cast<ViewSchedule>()
            .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule)
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Select(s =>
            {
                var body = s.GetTableData().GetSectionData(SectionType.Body);
                var catName = s.Definition.CategoryId == ElementId.InvalidElementId
                    ? "Multi-Category"
                    : Category.GetCategory(doc, s.Definition.CategoryId)?.Name ?? s.Definition.CategoryId.Value.ToString();
                var dataRows = Math.Max(0, body.NumberOfRows - (s.Definition.ShowHeaders ? 1 : 0));

                return new ScheduleSummaryItem(
                    s.Id.Value,
                    s.UniqueId,
                    s.Name,
                    catName,
                    s.Definition.GetFieldCount(),
                    dataRows);
            })
            .ToList();

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = schedules.Count, schedules }, doc.Title);
    }
}

internal sealed class ReadScheduleHandler : ICommandHandler
{
    public string Method => CommandNames.ReadSchedule;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ReadScheduleRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var schedule = ResolveSchedule(doc, req.ScheduleId, req.ScheduleName);

        var (headers, allRows, catName) = ExtractScheduleTable(doc, schedule);
        var (pagedRows, page) = Pagination.Slice(allRows, req.Offset, req.Limit);

        var result = new ReadScheduleResult(
            schedule.Id.Value,
            schedule.Name,
            catName,
            headers,
            pagedRows,
            page);

        return new CommandExecutionResult(result, doc.Title);
    }

    internal static ViewSchedule ResolveSchedule(Document doc, long? scheduleId, string? scheduleName)
    {
        if (scheduleId.HasValue && scheduleId.Value > 0)
        {
            if (doc.GetElement(new ElementId(scheduleId.Value)) is ViewSchedule byId)
            {
                return byId;
            }
            throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Schedule with id {scheduleId.Value} not found.");
        }

        if (string.IsNullOrWhiteSpace(scheduleName))
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "Provide scheduleId or scheduleName.",
                suggestion: "Call list_schedules to see available schedules.");
        }

        var schedules = new FilteredElementCollector(doc)
            .OfClass(typeof(ViewSchedule))
            .Cast<ViewSchedule>()
            .Where(s => !s.IsTemplate && !s.IsTitleblockRevisionSchedule)
            .ToList();

        var q = scheduleName.Trim();
        var match = schedules.FirstOrDefault(s => string.Equals(s.Name, q, StringComparison.OrdinalIgnoreCase))
                    ?? schedules.FirstOrDefault(s => s.Name.Contains(q, StringComparison.OrdinalIgnoreCase));

        if (match is not null)
        {
            return match;
        }

        var available = string.Join(", ", schedules.Take(15).Select(s => $"'{s.Name}'"));
        throw new RevitCommandException(
            ErrorCodes.InvalidArguments,
            $"Schedule '{scheduleName}' not found in '{doc.Title}'.",
            cause: $"Available schedules: {available}.",
            suggestion: "Call list_schedules and pass an exact schedule name or id.");
    }

    internal static (List<string> Headers, List<IReadOnlyList<string>> Rows, string CategoryName) ExtractScheduleTable(
        Document doc,
        ViewSchedule schedule)
    {
        var body = schedule.GetTableData().GetSectionData(SectionType.Body);
        var cols = body.NumberOfColumns;
        var rows = body.NumberOfRows;

        var headers = new List<string>(cols);
        var dataRows = new List<IReadOnlyList<string>>();

        int startRow = 0;
        if (rows > 0 && schedule.Definition.ShowHeaders)
        {
            for (var c = 0; c < cols; c++)
            {
                headers.Add(schedule.GetCellText(SectionType.Body, 0, c));
            }
            startRow = 1;
        }
        else
        {
            for (var c = 0; c < cols; c++)
            {
                headers.Add(c < schedule.Definition.GetFieldCount()
                    ? schedule.Definition.GetField(c).GetName()
                    : $"Col{c + 1}");
            }
        }

        for (var r = startRow; r < rows; r++)
        {
            var rowCells = new List<string>(cols);
            var anyNonEmpty = false;
            for (var c = 0; c < cols; c++)
            {
                var cell = schedule.GetCellText(SectionType.Body, r, c);
                if (!string.IsNullOrWhiteSpace(cell))
                {
                    anyNonEmpty = true;
                }
                rowCells.Add(cell);
            }
            if (anyNonEmpty)
            {
                dataRows.Add(rowCells);
            }
        }

        var catName = schedule.Definition.CategoryId == ElementId.InvalidElementId
            ? "Multi-Category"
            : Category.GetCategory(doc, schedule.Definition.CategoryId)?.Name ?? "Unknown";

        return (headers, dataRows, catName);
    }
}

internal sealed class CreateScheduleHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateSchedule;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateScheduleRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (string.IsNullOrWhiteSpace(req.Name))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Schedule name cannot be empty.");
        }

        var normalizedCat = Phase1Helpers.NormalizeCategoryName(req.Category);
        ElementId categoryId = string.Equals(normalizedCat, "MULTI_CATEGORY", StringComparison.OrdinalIgnoreCase)
            ? ElementId.InvalidElementId
            : new ElementId(RevitElementInspector.ParseCategoryOrThrow(req.Category));

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var txOutcome = TransactionRunner.Run(doc, "create_schedule", dryRun, _ =>
        {
            var sched = ViewSchedule.CreateSchedule(doc, categoryId);
            sched.Name = req.Name.Trim();
            sched.Definition.IsItemized = req.Itemized;

            var schedulable = sched.Definition.GetSchedulableFields().ToList();
            var added = new List<string>();
            var missing = new List<string>();

            foreach (var fieldName in req.Fields ?? [])
            {
                var q = fieldName.Trim();
                var sf = schedulable.FirstOrDefault(f => string.Equals(f.GetName(doc), q, StringComparison.OrdinalIgnoreCase))
                         ?? schedulable.FirstOrDefault(f => f.GetName(doc).Contains(q, StringComparison.OrdinalIgnoreCase));

                if (sf is null)
                {
                    missing.Add(q);
                    continue;
                }

                sched.Definition.AddField(sf);
                added.Add(sf.GetName(doc));
            }

            var catLabel = categoryId == ElementId.InvalidElementId
                ? "Multi-Category"
                : Category.GetCategory(doc, categoryId)?.Name ?? req.Category;

            return new { sched.Id, sched.UniqueId, sched.Name, catLabel, added, missing };
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new CreateScheduleResult(
            new ElementRef(
                txOutcome.Committed ? txOutcome.Value.Id.Value : -1,
                txOutcome.Committed ? txOutcome.Value.UniqueId : "(dry-run-rolled-back)",
                txOutcome.Value.Name,
                "Schedules"),
            doc.Title,
            txOutcome.Value.catLabel,
            txOutcome.Value.added,
            txOutcome.Value.missing,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.UndoGroup);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

internal sealed class ExportScheduleCsvHandler : ICommandHandler
{
    public string Method => CommandNames.ExportScheduleCsv;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ExportScheduleCsvRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var schedule = ReadScheduleHandler.ResolveSchedule(doc, req.ScheduleId, req.ScheduleName);

        var (headers, rows, _) = ReadScheduleHandler.ExtractScheduleTable(doc, schedule);
        var delimiter = string.IsNullOrEmpty(req.Delimiter) ? "," : req.Delimiter;

        var outPath = string.IsNullOrWhiteSpace(req.OutputPath)
            ? Path.Combine(PipeLocations.GetBaseDataDirectory(), "exports", "schedules",
                $"{Phase1Helpers.SanitizeFileName(schedule.Name)}_{DateTime.Now:yyyyMMdd_HHmmss}.csv")
            : req.OutputPath.Trim();

        Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(delimiter, headers.Select(h => Phase1Helpers.EscapeCsvCell(h, delimiter))));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(delimiter, row.Select(c => Phase1Helpers.EscapeCsvCell(c, delimiter))));
        }

        File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        var fi = new FileInfo(outPath);

        var result = new ExportScheduleCsvResult(
            schedule.Name,
            outPath,
            headers.Count,
            rows.Count,
            fi.Length);

        return new CommandExecutionResult(result, doc.Title);
    }
}
