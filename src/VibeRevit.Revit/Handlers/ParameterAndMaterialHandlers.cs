using System.IO;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class ParameterAndMaterialHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new GetParametersHandler());
        registry.Register(new SetParametersHandler(safety));
        registry.Register(new EnsureSharedParametersHandler(safety));
        registry.Register(new ApplyParameterTableHandler(safety));
        registry.Register(new ListMaterialsHandler());
        registry.Register(new UpsertMaterialsHandler(safety));
        registry.Register(new ApplyFinishesHandler(safety));
    }
}

internal sealed class GetParametersHandler : ICommandHandler
{
    public string Method => CommandNames.GetParameters;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new GetParametersRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        var nameFilter = req.ParameterNames is { Count: > 0 }
            ? new HashSet<string>(req.ParameterNames.Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n.Trim()), StringComparer.OrdinalIgnoreCase)
            : null;

        var targets = new List<Element>();
        if (req.ElementIds is { Count: > 0 })
        {
            foreach (var id in req.ElementIds)
            {
                var el = doc.GetElement(new ElementId(id));
                if (el is not null)
                {
                    targets.Add(el);
                }
            }
        }
        else if (!string.IsNullOrWhiteSpace(req.VhKey))
        {
            var el = RevitElementInspector.ResolveElement(doc, null, null, req.VhKey);
            if (el is not null)
            {
                targets.Add(el);
            }
        }
        else
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "Provide at least one elementId or a vhKey.",
                suggestion: "Pass elementIds=[...] or vhKey='...' to inspect parameters.");
        }

        var records = new List<ElementParametersRecord>();
        foreach (var el in targets)
        {
            var parms = new List<ParameterValueInfo>(
                RevitElementInspector.ReadParameters(el, unit, nameFilter, req.IncludeReadOnly, isTypeParam: false));

            if (req.IncludeTypeParameters && doc.GetElement(el.GetTypeId()) is ElementType typeEl)
            {
                parms.AddRange(RevitElementInspector.ReadParameters(typeEl, unit, nameFilter, req.IncludeReadOnly, isTypeParam: true));
            }

            records.Add(new ElementParametersRecord(
                new ElementRef(el.Id.Value, el.UniqueId, el.Name, el.Category?.Name),
                parms));
        }

        return new CommandExecutionResult(new { documentTitle = doc.Title, count = records.Count, elements = records }, doc.Title);
    }
}

internal sealed class SetParametersHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.SetParameters;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<SetParametersRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Assignments is null || req.Assignments.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "assignments list cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        // Pre-index VH_Key once if any assignment uses VhKey
        Dictionary<string, Element>? vhIndex = null;
        if (req.Assignments.Any(a => !string.IsNullOrWhiteSpace(a.VhKey)))
        {
            vhIndex = BuildVhKeyIndex(doc);
        }

        var txOutcome = TransactionRunner.Run(doc, "set_parameters", dryRun, _ =>
        {
            var outcomes = new List<ParameterUpdateOutcome>();
            foreach (var item in req.Assignments)
            {
                if (ctx.CancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var el = ResolveAssignmentElement(doc, item, vhIndex);
                if (el is null)
                {
                    outcomes.Add(new ParameterUpdateOutcome(item.ElementId, item.VhKey, item.ParameterName ?? "", false, null, null, "Element not found."));
                    continue;
                }

                Element target = item.SetOnType
                    ? (doc.GetElement(el.GetTypeId()) ?? el)
                    : el;

                var param = target.LookupParameter(item.ParameterName?.Trim() ?? "");
                if (param is null)
                {
                    outcomes.Add(new ParameterUpdateOutcome(el.Id.Value, item.VhKey, item.ParameterName ?? "", false, null, null,
                        $"Parameter '{item.ParameterName}' not found on {(item.SetOnType ? "type of " : "")}element {el.Id.Value}."));
                    continue;
                }

                var (ok, oldVal, newVal, err) = RevitElementInspector.SetParameterValue(param, item.Value, unit);
                outcomes.Add(new ParameterUpdateOutcome(el.Id.Value, item.VhKey, item.ParameterName ?? "", ok, oldVal, newVal, err));
            }
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new SetParametersResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    internal static Dictionary<string, Element> BuildVhKeyIndex(Document doc)
    {
        var dict = new Dictionary<string, Element>(StringComparer.OrdinalIgnoreCase);
        foreach (var el in new FilteredElementCollector(doc).WhereElementIsNotElementType())
        {
            var key = RevitElementInspector.GetVhKey(el);
            if (!string.IsNullOrWhiteSpace(key))
            {
                dict.TryAdd(key.Trim(), el);
            }
        }
        return dict;
    }

    private static Element? ResolveAssignmentElement(
        Document doc,
        ParameterAssignment item,
        Dictionary<string, Element>? vhIndex)
    {
        if (item.ElementId.HasValue && item.ElementId.Value > 0)
        {
            return doc.GetElement(new ElementId(item.ElementId.Value));
        }
        if (!string.IsNullOrWhiteSpace(item.UniqueId))
        {
            return doc.GetElement(item.UniqueId.Trim());
        }
        if (!string.IsNullOrWhiteSpace(item.VhKey) && vhIndex is not null &&
            vhIndex.TryGetValue(item.VhKey.Trim(), out var found))
        {
            return found;
        }
        return null;
    }
}

internal sealed class EnsureSharedParametersHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.EnsureSharedParameters;
    public WriteTier Tier => WriteTier.InfoWrite;

    private static readonly BuiltInCategory[] DefaultBindCategories =
    [
        BuiltInCategory.OST_Walls,
        BuiltInCategory.OST_Floors,
        BuiltInCategory.OST_Ceilings,
        BuiltInCategory.OST_Roofs,
        BuiltInCategory.OST_Doors,
        BuiltInCategory.OST_Windows,
        BuiltInCategory.OST_Rooms,
        BuiltInCategory.OST_Stairs,
        BuiltInCategory.OST_StairsRailing,
        BuiltInCategory.OST_StructuralColumns,
        BuiltInCategory.OST_StructuralFraming,
        BuiltInCategory.OST_StructuralFoundation,
        BuiltInCategory.OST_Levels,
        BuiltInCategory.OST_Grids,
        BuiltInCategory.OST_Furniture,
        BuiltInCategory.OST_Casework,
        BuiltInCategory.OST_GenericModel,
        BuiltInCategory.OST_PlumbingFixtures,
        BuiltInCategory.OST_MechanicalEquipment,
        BuiltInCategory.OST_ElectricalEquipment,
        BuiltInCategory.OST_ElectricalFixtures,
        BuiltInCategory.OST_LightingFixtures,
        BuiltInCategory.OST_PipeCurves,
        BuiltInCategory.OST_DuctCurves,
        BuiltInCategory.OST_Materials,
        BuiltInCategory.OST_Sheets,
        BuiltInCategory.OST_Views
    ];

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new EnsureSharedParametersRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var filePath = ResolveSharedParamFile(req.SharedParametersFile);
        if (!File.Exists(filePath))
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Shared parameters file not found at '{filePath}'.",
                suggestion: "Pass sharedParametersFile pointing to config/shared_parameters.txt.");
        }

        var bics = req.Categories is { Count: > 0 }
            ? req.Categories.Select(RevitElementInspector.ParseCategoryOrThrow).Distinct().ToArray()
            : DefaultBindCategories;

        var app = ctx.UiApp.Application;
        var originalFile = app.SharedParametersFilename;
        var dryRun = req.DryRun || ctx.Request.DryRun;

        try
        {
            app.SharedParametersFilename = filePath;
            var defFile = app.OpenSharedParameterFile()
                ?? throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"Revit could not parse shared parameter file '{filePath}'.");

            var catSet = app.Create.NewCategorySet();
            foreach (var bic in bics)
            {
                var cat = Category.GetCategory(doc, bic);
                if (cat is not null && cat.AllowsBoundParameters)
                {
                    catSet.Insert(cat);
                }
            }

            var txOutcome = TransactionRunner.Run(doc, "ensure_shared_parameters", dryRun, _ =>
            {
                var outcomes = new List<SharedParameterBindOutcome>();
                var map = doc.ParameterBindings;

                foreach (DefinitionGroup group in defFile.Groups)
                {
                    foreach (Definition def in group.Definitions)
                    {
                        if (def is not ExternalDefinition extDef)
                        {
                            continue;
                        }

                        var binding = app.Create.NewInstanceBinding(catSet);
                        var groupTypeId = GroupTypeId.IdentityData;

                        // Check if already bound
                        var existing = FindExistingDefinition(map, extDef.Name);
                        if (existing is null)
                        {
                            var ok = map.Insert(extDef, binding, groupTypeId);
                            outcomes.Add(new SharedParameterBindOutcome(
                                extDef.Name,
                                extDef.GUID.ToString(),
                                ok ? "bound" : "failed",
                                catSet.Size,
                                ok ? null : "BindingMap.Insert returned false."));
                        }
                        else
                        {
                            // Merge existing categories with requested categories so we never strip bindings
                            var mergedSet = app.Create.NewCategorySet();
                            if (map.get_Item(existing) is ElementBinding existingBinding)
                            {
                                foreach (Category c in existingBinding.Categories)
                                {
                                    mergedSet.Insert(c);
                                }
                            }
                            foreach (Category c in catSet)
                            {
                                mergedSet.Insert(c);
                            }

                            var mergedBinding = app.Create.NewInstanceBinding(mergedSet);
                            var ok = map.ReInsert(extDef, mergedBinding, groupTypeId);
                            outcomes.Add(new SharedParameterBindOutcome(
                                extDef.Name,
                                extDef.GUID.ToString(),
                                ok ? "updated_categories" : "already_bound",
                                mergedSet.Size));
                        }
                    }
                }

                return outcomes;
            });

            if (txOutcome.Committed)
            {
                safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
            }

            var result = new EnsureSharedParametersResult(
                doc.Title,
                filePath,
                txOutcome.DryRun,
                txOutcome.Committed,
                txOutcome.UndoGroup,
                txOutcome.Value);

            return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
        }
        finally
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(originalFile))
                {
                    app.SharedParametersFilename = originalFile;
                }
            }
            catch { }
        }
    }

    private string ResolveSharedParamFile(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested.Trim();
        }
        var asmDir = Path.GetDirectoryName(typeof(EnsureSharedParametersHandler).Assembly.Location) ?? AppContext.BaseDirectory;
        if (safety.Profile.Paths.TryGetValue("sharedParametersFile", out var fromProfile) && !string.IsNullOrWhiteSpace(fromProfile))
        {
            if (File.Exists(fromProfile)) return fromProfile;
            var relFromAsm = Path.Combine(asmDir, fromProfile);
            if (File.Exists(relFromAsm)) return relFromAsm;
        }
        var inAsm = Path.Combine(asmDir, "config", "shared_parameters.txt");
        if (File.Exists(inAsm)) return inAsm;
        return Path.Combine(AppContext.BaseDirectory, "config", "shared_parameters.txt");
    }

    private static Definition? FindExistingDefinition(BindingMap map, string name)
    {
        var it = map.ForwardIterator();
        it.Reset();
        while (it.MoveNext())
        {
            if (it.Key is Definition d && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return d;
            }
        }
        return null;
    }
}

internal sealed class ApplyParameterTableHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ApplyParameterTable;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ApplyParameterTableRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Rows is null || req.Rows.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "rows cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var matchBy = (req.MatchBy ?? "vhKey").Trim().ToLowerInvariant();
        var dryRun = req.DryRun || ctx.Request.DryRun;

        // Build lookup index for the requested match mode
        var collector = new FilteredElementCollector(doc).WhereElementIsNotElementType();
        if (!string.IsNullOrWhiteSpace(req.Category))
        {
            collector = collector.OfCategory(RevitElementInspector.ParseCategoryOrThrow(req.Category));
        }

        var lookup = new Dictionary<string, List<Element>>(StringComparer.OrdinalIgnoreCase);
        if (matchBy is not ("elementid" or "uniqueid"))
        {
            foreach (var el in collector)
            {
                string? key = matchBy switch
                {
                    "vhkey" => RevitElementInspector.GetVhKey(el),
                    "mark" => RevitElementInspector.GetMark(el),
                    "roomnumber" => (el as Room)?.Number,
                    _ => throw new RevitCommandException(
                        ErrorCodes.InvalidArguments,
                        $"Unsupported matchBy '{req.MatchBy}'.",
                        suggestion: "Use one of: elementId, uniqueId, vhKey, mark, roomNumber.")
                };

                if (!string.IsNullOrWhiteSpace(key))
                {
                    if (!lookup.TryGetValue(key.Trim(), out var list))
                    {
                        list = [];
                        lookup[key.Trim()] = list;
                    }
                    list.Add(el);
                }
            }
        }

        var txOutcome = TransactionRunner.Run(doc, "apply_parameter_table", dryRun, _ =>
        {
            var outcomes = new List<ParameterUpdateOutcome>();
            foreach (var row in req.Rows)
            {
                if (ctx.CancellationToken.IsCancellationRequested)
                {
                    break;
                }

                var targets = ResolveRowTargets(doc, matchBy, row.Key, lookup);
                if (targets.Count == 0)
                {
                    outcomes.Add(new ParameterUpdateOutcome(null, row.Key, "*", false, null, null, $"No element matched {matchBy}='{row.Key}'."));
                    continue;
                }

                foreach (var el in targets)
                {
                    Element target = req.SetOnType ? (doc.GetElement(el.GetTypeId()) ?? el) : el;
                    foreach (var kv in row.Values)
                    {
                        var param = target.LookupParameter(kv.Key);
                        if (param is null)
                        {
                            outcomes.Add(new ParameterUpdateOutcome(el.Id.Value, row.Key, kv.Key, false, null, null, $"Parameter '{kv.Key}' not found."));
                            continue;
                        }

                        var (ok, oldVal, newVal, err) = RevitElementInspector.SetParameterValue(param, kv.Value, unit);
                        outcomes.Add(new ParameterUpdateOutcome(el.Id.Value, row.Key, kv.Key, ok, oldVal, newVal, err));
                    }
                }
            }
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new SetParametersResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static List<Element> ResolveRowTargets(
        Document doc,
        string matchBy,
        string key,
        Dictionary<string, List<Element>> lookup)
    {
        if (matchBy == "elementid" && long.TryParse(key.Trim(), out var id))
        {
            var el = doc.GetElement(new ElementId(id));
            return el is null ? [] : [el];
        }
        if (matchBy == "uniqueid")
        {
            var el = doc.GetElement(key.Trim());
            return el is null ? [] : [el];
        }
        return lookup.TryGetValue(key.Trim(), out var list) ? list : [];
    }
}

internal sealed class ListMaterialsHandler : ICommandHandler
{
    public string Method => CommandNames.ListMaterials;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListMaterialsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var all = new FilteredElementCollector(doc)
            .OfClass(typeof(Material))
            .Cast<Material>()
            .Where(m => string.IsNullOrWhiteSpace(req.NameContains) ||
                        m.Name.Contains(req.NameContains.Trim(), StringComparison.OrdinalIgnoreCase))
            .Where(m => string.IsNullOrWhiteSpace(req.MaterialClass) ||
                        (m.MaterialClass?.Contains(req.MaterialClass.Trim(), StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase)
            .Select(m => BuildMaterialInfo(doc, m, req.IncludeThermal))
            .ToList();

        var (items, page) = Pagination.Slice(all, req.Offset, req.Limit);
        return new CommandExecutionResult(new { documentTitle = doc.Title, materials = items, page }, doc.Title);
    }

    private static MaterialInfo BuildMaterialInfo(Document doc, Material m, bool includeThermal)
    {
        var c = m.Color;
        byte r = c.IsValid ? c.Red : (byte)128;
        byte g = c.IsValid ? c.Green : (byte)128;
        byte b = c.IsValid ? c.Blue : (byte)128;

        ThermalPropertiesInfo? thermal = null;
        if (includeThermal && m.ThermalAssetId != ElementId.InvalidElementId)
        {
            try
            {
                if (doc.GetElement(m.ThermalAssetId) is PropertySetElement pse)
                {
                    var ta = pse.GetThermalAsset();
                    if (ta is not null)
                    {
                        thermal = new ThermalPropertiesInfo(
                            pse.Name,
                            Math.Round(ta.ThermalConductivity, 4),
                            Math.Round(ta.Density, 2),
                            Math.Round(ta.SpecificHeat, 2),
                            Math.Round(ta.Emissivity, 3));
                    }
                }
            }
            catch { }
        }

        return new MaterialInfo(
            m.Id.Value,
            m.UniqueId,
            m.Name,
            m.MaterialClass ?? "",
            m.MaterialCategory ?? "",
            Phase1Helpers.ToHexColor(r, g, b),
            r,
            g,
            b,
            m.Transparency,
            m.Shininess,
            m.Smoothness,
            m.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION)?.AsString(),
            m.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString(),
            m.get_Parameter(BuiltInParameter.ALL_MODEL_COST)?.AsValueString(),
            m.get_Parameter(BuiltInParameter.ALL_MODEL_MANUFACTURER)?.AsString(),
            m.LookupParameter("VH_MatId")?.AsString(),
            m.AppearanceAssetId != ElementId.InvalidElementId,
            thermal);
    }
}

internal sealed class UpsertMaterialsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.UpsertMaterials;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<UpsertMaterialsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Materials is null || req.Materials.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "materials list cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var existingByName = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
        foreach (var mat in new FilteredElementCollector(doc).OfClass(typeof(Material)).Cast<Material>())
        {
            existingByName.TryAdd(mat.Name, mat);
        }

        var txOutcome = TransactionRunner.Run(doc, "upsert_materials", dryRun, _ =>
        {
            var outcomes = new List<MaterialUpsertOutcome>();
            foreach (var spec in req.Materials)
            {
                if (string.IsNullOrWhiteSpace(spec.Name))
                {
                    outcomes.Add(new MaterialUpsertOutcome("(empty)", -1, "", "failed", "Material name is required."));
                    continue;
                }

                try
                {
                    string action;
                    Material mat;
                    if (existingByName.TryGetValue(spec.Name.Trim(), out var found))
                    {
                        mat = found;
                        action = "updated";
                    }
                    else
                    {
                        var newId = Material.Create(doc, spec.Name.Trim());
                        mat = (Material)doc.GetElement(newId);
                        existingByName[mat.Name] = mat;
                        action = "created";
                    }

                    if (!string.IsNullOrWhiteSpace(spec.MaterialClass))
                    {
                        mat.MaterialClass = spec.MaterialClass.Trim();
                    }

                    if (!string.IsNullOrWhiteSpace(spec.HexColor))
                    {
                        var (r, g, b) = Phase1Helpers.ParseHexColor(spec.HexColor);
                        mat.Color = new Color(r, g, b);
                    }

                    if (spec.Transparency.HasValue)
                    {
                        mat.Transparency = Math.Clamp(spec.Transparency.Value, 0, 100);
                    }
                    if (spec.Shininess.HasValue)
                    {
                        mat.Shininess = Math.Clamp(spec.Shininess.Value, 0, 128);
                    }
                    if (spec.Smoothness.HasValue)
                    {
                        mat.Smoothness = Math.Clamp(spec.Smoothness.Value, 0, 100);
                    }

                    SetStringIfPresent(mat.get_Parameter(BuiltInParameter.ALL_MODEL_DESCRIPTION), spec.Description);
                    SetStringIfPresent(mat.get_Parameter(BuiltInParameter.ALL_MODEL_MARK), spec.Mark);
                    SetStringIfPresent(mat.get_Parameter(BuiltInParameter.ALL_MODEL_MANUFACTURER), spec.Manufacturer);
                    SetStringIfPresent(mat.LookupParameter("VH_MatId"), spec.VhMatId);

                    if (spec.Cost.HasValue)
                    {
                        var costParam = mat.get_Parameter(BuiltInParameter.ALL_MODEL_COST);
                        if (costParam is not null && !costParam.IsReadOnly)
                        {
                            costParam.Set(spec.Cost.Value);
                        }
                    }

                    outcomes.Add(new MaterialUpsertOutcome(mat.Name, mat.Id.Value, mat.UniqueId, action));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new MaterialUpsertOutcome(spec.Name, -1, "", "failed", ex.Message));
                }
            }
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new UpsertMaterialsResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Action == "created"),
            txOutcome.Value.Count(o => o.Action == "updated"),
            txOutcome.Value.Count(o => o.Action == "failed"),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static void SetStringIfPresent(Parameter? param, string? value)
    {
        if (param is not null && !param.IsReadOnly && value is not null)
        {
            param.Set(value);
        }
    }
}

internal sealed class ApplyFinishesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ApplyFinishes;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ApplyFinishesRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Finishes is null || req.Finishes.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "finishes list cannot be empty.");
        }

        var rooms = new FilteredElementCollector(doc)
            .OfCategory(BuiltInCategory.OST_Rooms)
            .WhereElementIsNotElementType()
            .OfType<Room>()
            .ToList();

        var byNumber = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
        var byVhRoom = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in rooms)
        {
            if (!string.IsNullOrWhiteSpace(r.Number))
            {
                byNumber.TryAdd(r.Number.Trim(), r);
            }
            var vh = r.LookupParameter("VH_RoomId")?.AsString();
            if (!string.IsNullOrWhiteSpace(vh))
            {
                byVhRoom.TryAdd(vh.Trim(), r);
            }
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var txOutcome = TransactionRunner.Run(doc, "apply_finishes", dryRun, _ =>
        {
            var outcomes = new List<RoomFinishOutcome>();
            foreach (var spec in req.Finishes)
            {
                Room? room = null;
                if (spec.RoomElementId.HasValue)
                {
                    room = doc.GetElement(new ElementId(spec.RoomElementId.Value)) as Room;
                }
                else if (!string.IsNullOrWhiteSpace(spec.VhRoomId) && byVhRoom.TryGetValue(spec.VhRoomId.Trim(), out var rVh))
                {
                    room = rVh;
                }
                else if (!string.IsNullOrWhiteSpace(spec.RoomNumber) && byNumber.TryGetValue(spec.RoomNumber.Trim(), out var rNum))
                {
                    room = rNum;
                }

                if (room is null)
                {
                    outcomes.Add(new RoomFinishOutcome(spec.RoomElementId, spec.RoomNumber ?? spec.VhRoomId, null, false, [], "Room not found."));
                    continue;
                }

                var updated = new List<string>();
                TrySet(room.get_Parameter(BuiltInParameter.ROOM_FINISH_FLOOR), spec.FloorFinish, "Floor Finish", updated);
                TrySet(room.get_Parameter(BuiltInParameter.ROOM_FINISH_WALL), spec.WallFinish, "Wall Finish", updated);
                TrySet(room.get_Parameter(BuiltInParameter.ROOM_FINISH_CEILING), spec.CeilingFinish, "Ceiling Finish", updated);
                TrySet(room.get_Parameter(BuiltInParameter.ROOM_FINISH_BASE), spec.BaseFinish, "Base Finish", updated);

                if (req.AlsoSetVhParameters)
                {
                    TrySet(room.LookupParameter("VH_FinishFloor"), spec.FloorFinish, "VH_FinishFloor", updated);
                    TrySet(room.LookupParameter("VH_FinishWall"), spec.WallFinish, "VH_FinishWall", updated);
                    TrySet(room.LookupParameter("VH_FinishCeiling"), spec.CeilingFinish, "VH_FinishCeiling", updated);
                    TrySet(room.LookupParameter("VH_RoomId"), spec.VhRoomId, "VH_RoomId", updated);

                    if (spec.TargetAreaM2.HasValue)
                    {
                        var areaParam = room.LookupParameter("VH_TargetArea");
                        if (areaParam is not null && !areaParam.IsReadOnly)
                        {
                            areaParam.Set(UnitUtils.ConvertToInternalUnits(spec.TargetAreaM2.Value, UnitTypeId.SquareMeters));
                            updated.Add("VH_TargetArea");
                        }
                    }
                }

                outcomes.Add(new RoomFinishOutcome(room.Id.Value, room.Number, room.Name, true, updated));
            }
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new ApplyFinishesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static void TrySet(Parameter? param, string? value, string label, List<string> updated)
    {
        if (param is not null && !param.IsReadOnly && value is not null)
        {
            param.Set(value);
            updated.Add(label);
        }
    }
}
