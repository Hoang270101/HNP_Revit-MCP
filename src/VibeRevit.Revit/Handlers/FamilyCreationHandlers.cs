using System.IO;
using System.Reflection;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class FamilyCreationHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new FamilyListTemplatesHandler());
        registry.Register(new FamilyNewFromTemplateHandler(safety));
        registry.Register(new FamilyAddReferencePlanesHandler(safety));
        registry.Register(new FamilyAddParametersHandler(safety));
        registry.Register(new FamilyCreateFormHandler(safety));
    }
}

/// <summary>
/// Shared Family Editor utilities used across Phase 4 handlers (Revit 2025, 2026, 2027+).
/// </summary>
internal static class FamilyEditorUtil
{
    public static Document ResolveFamilyDocument(UIApplication uiApp, string? targetDoc)
    {
        var doc = TransactionRunner.ResolveDocument(uiApp, targetDoc);
        if (!doc.IsFamilyDocument)
        {
            var openFamilies = uiApp.Application.Documents
                .Cast<Document>()
                .Where(d => !d.IsLinked && d.IsFamilyDocument)
                .Select(d => $"'{d.Title}'")
                .ToList();

            var suggestion = openFamilies.Count > 0
                ? $"Pass targetDocument set to an open family ({string.Join(", ", openFamilies)}), or switch to a family tab in Revit."
                : "Create or open an .rfa family first using family_new_from_template (or open an existing .rfa in Revit).";

            throw new RevitCommandException(
                ErrorCodes.NotFamilyDocument,
                $"Document '{doc.Title}' is a project (.rvt), not a Family Editor document (.rfa).",
                cause: "Family Editor authoring commands require an active or targeted .rfa family document.",
                suggestion: suggestion);
        }

        return doc;
    }

    public static string GetTemplateRoot(Autodesk.Revit.ApplicationServices.Application app)
    {
        var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var versionRoot = Path.Combine(programData, "Autodesk", $"RVT {app.VersionNumber}", "Family Templates");
        if (Directory.Exists(versionRoot))
        {
            return versionRoot;
        }

        // Fallback: scan other RVT * directories if needed
        var autodeskRoot = Path.Combine(programData, "Autodesk");
        if (Directory.Exists(autodeskRoot))
        {
            var fallback = Directory.EnumerateDirectories(autodeskRoot, "RVT *")
                .Select(d => Path.Combine(d, "Family Templates"))
                .FirstOrDefault(Directory.Exists);
            if (fallback is not null)
            {
                return fallback;
            }
        }

        return versionRoot;
    }

    public static ForgeTypeId MapSpecTypeId(string canonicalSpec) => canonicalSpec switch
    {
        "Length" => SpecTypeId.Length,
        "Area" => SpecTypeId.Area,
        "Volume" => SpecTypeId.Volume,
        "Angle" => SpecTypeId.Angle,
        "Number" => SpecTypeId.Number,
        "Integer" => SpecTypeId.Int.Integer,
        "Text" => SpecTypeId.String.Text,
        "YesNo" => SpecTypeId.Boolean.YesNo,
        "Material" => SpecTypeId.Reference.Material,
        "Url" => SpecTypeId.String.Url,
        "Currency" => SpecTypeId.Currency,
        "Slope" => SpecTypeId.Slope,
        _ => SpecTypeId.Length
    };

    public static ForgeTypeId MapGroupTypeId(string canonicalGroup) => canonicalGroup switch
    {
        "Geometry" => GroupTypeId.Geometry,
        "Data" => GroupTypeId.Data,
        "IdentityData" => GroupTypeId.IdentityData,
        "Materials" => GroupTypeId.Materials,
        "Constraints" => GroupTypeId.Constraints,
        "Graphics" => GroupTypeId.Graphics,
        "Visibility" => GroupTypeId.Visibility,
        "Text" => GroupTypeId.Text,
        "General" => GroupTypeId.General,
        "Electrical" => GroupTypeId.Electrical,
        "Mechanical" => GroupTypeId.Mechanical,
        "Plumbing" => GroupTypeId.Plumbing,
        "Structural" => GroupTypeId.Structural,
        "Construction" => GroupTypeId.Construction,
        _ => GroupTypeId.Geometry
    };

    public static FamilyParameter? FindFamilyParameter(FamilyManager fm, string name)
    {
        var q = name.Trim();
        return fm.Parameters
            .Cast<FamilyParameter>()
            .FirstOrDefault(p => string.Equals(p.Definition.Name, q, StringComparison.OrdinalIgnoreCase));
    }

    public static ReferencePlane? FindReferencePlaneByName(Document doc, string name)
    {
        var q = name.Trim();
        return new FilteredElementCollector(doc)
            .OfClass(typeof(ReferencePlane))
            .Cast<ReferencePlane>()
            .FirstOrDefault(rp => string.Equals(rp.Name, q, StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<View> Get2DViews(Document doc)
    {
        return new FilteredElementCollector(doc)
            .OfClass(typeof(View))
            .Cast<View>()
            .Where(v => !v.IsTemplate &&
                        v.ViewType is ViewType.FloorPlan or ViewType.CeilingPlan or ViewType.Elevation or ViewType.Section)
            .ToList();
    }

    /// <summary>
    /// Selects a 2D view either by explicit name, or automatically picking one whose ViewDirection is
    /// perpendicular to a reference normal (for dimensions/alignments) or parallel to a cut vector (for NewReferencePlane).
    /// </summary>
    public static View ResolveView(
        Document doc,
        string? requestedViewName,
        XYZ? parallelToDirection = null,
        XYZ? perpendicularToNormal = null)
    {
        var views = Get2DViews(doc);
        if (views.Count == 0)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Family document '{doc.Title}' has no 2D plan or elevation views.");
        }

        if (!string.IsNullOrWhiteSpace(requestedViewName))
        {
            var q = requestedViewName.Trim();
            var match = views.FirstOrDefault(v => string.Equals(v.Name, q, StringComparison.OrdinalIgnoreCase))
                        ?? views.FirstOrDefault(v => v.Name.Contains(q, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                var names = string.Join(", ", views.Select(v => $"'{v.Name}'"));
                throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"View '{requestedViewName}' not found in family '{doc.Title}'.",
                    cause: $"Available 2D views: {names}.");
            }
            return match;
        }

        if (parallelToDirection is not null && !parallelToDirection.IsZeroLength())
        {
            var unitDir = parallelToDirection.Normalize();
            var best = views
                .OrderByDescending(v => Math.Abs(v.ViewDirection.Normalize().DotProduct(unitDir)))
                .ThenByDescending(v => v.ViewType == ViewType.FloorPlan)
                .First();
            return best;
        }

        if (perpendicularToNormal is not null && !perpendicularToNormal.IsZeroLength())
        {
            var unitNorm = perpendicularToNormal.Normalize();
            // Prefer a view whose ViewDirection is perpendicular to the plane normal (|dot| ~ 0)
            // so the plane/face appears edge-on as a line in that view.
            var candidates = views
                .Where(v => Math.Abs(v.ViewDirection.Normalize().DotProduct(unitNorm)) < 0.05)
                .OrderByDescending(v => v.ViewType == ViewType.FloorPlan)
                .ThenBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (candidates.Count > 0)
            {
                return candidates[0];
            }
        }

        return views.FirstOrDefault(v => v.ViewType == ViewType.FloorPlan) ?? views[0];
    }

    public static PlanarFace FindPlanarFaceByDirection(Document doc, Element form, string faceDirection)
    {
        var (dx, dy, dz) = FamilyHelpers.ParseFaceDirection(faceDirection);
        var targetDir = new XYZ(dx, dy, dz).Normalize();

        var opt = new Options
        {
            ComputeReferences = true,
            IncludeNonVisibleObjects = false,
            DetailLevel = ViewDetailLevel.Fine
        };

        var geom = form.get_Geometry(opt);
        if (geom is null)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Form element {form.Id.Value} returned no solid geometry.");
        }

        PlanarFace? bestFace = null;
        double bestProjection = double.NegativeInfinity;
        double bestDot = 0.9;

        foreach (var gObj in geom)
        {
            if (gObj is not Solid solid || solid.Faces.Size == 0)
            {
                continue;
            }

            foreach (Face face in solid.Faces)
            {
                if (face is not PlanarFace pf || pf.Reference is null)
                {
                    continue;
                }

                var normal = pf.FaceNormal.Normalize();
                var dot = normal.DotProduct(targetDir);
                if (dot < 0.9)
                {
                    continue;
                }

                var proj = pf.Origin.DotProduct(targetDir);
                if (bestFace is null || dot > bestDot + 1e-4 || (Math.Abs(dot - bestDot) <= 1e-4 && proj > bestProjection))
                {
                    bestFace = pf;
                    bestDot = dot;
                    bestProjection = proj;
                }
            }
        }

        if (bestFace is null)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"No planar face aligned with direction '{faceDirection}' was found on form element {form.Id.Value}.",
                suggestion: "Verify the form is regenerated and check its orientation (+X, -X, +Y, -Y, +Z, -Z).");
        }

        return bestFace;
    }

    public static void EnsureCurrentTypeExists(FamilyManager fm)
    {
        if (fm.CurrentType is null)
        {
            fm.NewType("Default");
        }
    }

    public static (bool Ok, string? Error) SetFamilyParameterValue(
        Document doc,
        FamilyManager fm,
        FamilyParameter fp,
        object? rawValue,
        LengthUnit unit)
    {
        if (fp.IsReadOnly)
        {
            return (false, $"Parameter '{fp.Definition.Name}' is read-only.");
        }

        if (fp.IsDeterminedByFormula)
        {
            return (false, $"Parameter '{fp.Definition.Name}' is driven by formula '{fp.Formula}'.");
        }

        EnsureCurrentTypeExists(fm);

        var unwrapped = UnwrapJsonValue(rawValue);
        if (unwrapped is null)
        {
            return (false, $"Value for parameter '{fp.Definition.Name}' cannot be null.");
        }

        try
        {
            switch (fp.StorageType)
            {
                case StorageType.Double:
                {
                    if (!TryToDouble(unwrapped, out var num))
                    {
                        return (false, $"Expected numeric value for '{fp.Definition.Name}', got '{unwrapped}'.");
                    }

                    var dataType = fp.Definition.GetDataType();
                    double internalVal;
                    if (dataType == SpecTypeId.Length)
                    {
                        internalVal = RevitUnitConverter.ToInternalFeet(num, unit);
                    }
                    else if (dataType == SpecTypeId.Area)
                    {
                        internalVal = unit is LengthUnit.Feet or LengthUnit.Inches
                            ? num
                            : UnitConverter.SqMetersToSqFeet(num);
                    }
                    else if (dataType == SpecTypeId.Volume)
                    {
                        internalVal = unit is LengthUnit.Feet or LengthUnit.Inches
                            ? num
                            : num / UnitConverter.CubicMetersPerCubicFoot;
                    }
                    else if (dataType == SpecTypeId.Angle)
                    {
                        internalVal = UnitConverter.DegreesToRadians(num);
                    }
                    else
                    {
                        internalVal = num;
                    }

                    fm.Set(fp, internalVal);
                    return (true, null);
                }

                case StorageType.Integer:
                {
                    var dataType = fp.Definition.GetDataType();
                    if (dataType == SpecTypeId.Boolean.YesNo)
                    {
                        var boolVal = ParseYesNo(unwrapped);
                        fm.Set(fp, boolVal ? 1 : 0);
                        return (true, null);
                    }

                    if (!TryToInt(unwrapped, out var intVal))
                    {
                        return (false, $"Expected integer value for '{fp.Definition.Name}', got '{unwrapped}'.");
                    }

                    fm.Set(fp, intVal);
                    return (true, null);
                }

                case StorageType.String:
                {
                    fm.Set(fp, unwrapped.ToString() ?? string.Empty);
                    return (true, null);
                }

                case StorageType.ElementId:
                {
                    var dataType = fp.Definition.GetDataType();
                    if (TryToLong(unwrapped, out var idVal))
                    {
                        fm.Set(fp, new ElementId(idVal));
                        return (true, null);
                    }

                    if (dataType == SpecTypeId.Reference.Material)
                    {
                        var matName = unwrapped.ToString()?.Trim() ?? string.Empty;
                        var mat = new FilteredElementCollector(doc)
                            .OfClass(typeof(Material))
                            .Cast<Material>()
                            .FirstOrDefault(m => string.Equals(m.Name, matName, StringComparison.OrdinalIgnoreCase));
                        if (mat is null)
                        {
                            return (false, $"Material '{matName}' not found in family document '{doc.Title}'.");
                        }
                        fm.Set(fp, mat.Id);
                        return (true, null);
                    }

                    return (false, $"Expected ElementId or Material name for '{fp.Definition.Name}'.");
                }

                default:
                    return (false, $"Unsupported StorageType '{fp.StorageType}' for '{fp.Definition.Name}'.");
            }
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static Category EnsureSubcategory(Document doc, string subcategoryName)
    {
        var parentCat = doc.OwnerFamily?.FamilyCategory
            ?? throw new RevitCommandException(ErrorCodes.InternalError, "OwnerFamily category is unavailable.");

        var q = subcategoryName.Trim();
        foreach (Category sub in parentCat.SubCategories)
        {
            if (string.Equals(sub.Name, q, StringComparison.OrdinalIgnoreCase))
            {
                return sub;
            }
        }

        return doc.Settings.Categories.NewSubcategory(parentCat, q);
    }

    public static BoundingBoxInfo? ReadBoundingBox(Element el, LengthUnit unit)
    {
        var bb = el.get_BoundingBox(null);
        if (bb is null)
        {
            return null;
        }

        return new BoundingBoxInfo(
            RevitUnitConverter.FromInternalXyz(bb.Min, unit),
            RevitUnitConverter.FromInternalXyz(bb.Max, unit));
    }

    public static string ResolveSharedParamFile(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return requested.Trim();
        }

        var envPath = Environment.GetEnvironmentVariable("VIBE_REVIT_SHARED_PARAMS");
        if (!string.IsNullOrWhiteSpace(envPath) && File.Exists(envPath))
        {
            return envPath;
        }

        var asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(asmDir, "config", "shared_parameters.txt"),
            Path.Combine(AppContext.BaseDirectory, "config", "shared_parameters.txt"),
            Path.Combine(asmDir, "shared_parameters.txt")
        };

        return candidates.FirstOrDefault(File.Exists) ?? candidates[0];
    }

    public static object? UnwrapJsonValue(object? raw)
    {
        if (raw is JsonElement je)
        {
            return je.ValueKind switch
            {
                JsonValueKind.String => je.GetString(),
                JsonValueKind.Number => je.TryGetInt64(out var l) ? l : je.GetDouble(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => je.ToString()
            };
        }
        return raw;
    }

    private static bool TryToDouble(object val, out double result)
    {
        switch (val)
        {
            case double d: result = d; return true;
            case float f: result = f; return true;
            case int i: result = i; return true;
            case long l: result = l; return true;
            case decimal m: result = (double)m; return true;
            case string s: return double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out result);
            default: result = 0; return false;
        }
    }

    private static bool TryToInt(object val, out int result)
    {
        switch (val)
        {
            case int i: result = i; return true;
            case long l when l >= int.MinValue && l <= int.MaxValue: result = (int)l; return true;
            case double d: result = (int)Math.Round(d); return true;
            case bool b: result = b ? 1 : 0; return true;
            case string s: return int.TryParse(s, out result);
            default: result = 0; return false;
        }
    }

    private static bool TryToLong(object val, out long result)
    {
        switch (val)
        {
            case long l: result = l; return true;
            case int i: result = i; return true;
            case string s: return long.TryParse(s, out result);
            default: result = 0; return false;
        }
    }

    private static bool ParseYesNo(object val) => val switch
    {
        bool b => b,
        int i => i != 0,
        long l => l != 0,
        double d => Math.Abs(d) > 1e-9,
        string s => s.Trim().ToLowerInvariant() is "1" or "true" or "yes" or "y" or "on",
        _ => false
    };
}

// =====================================================================
// 1. family.list_templates
// =====================================================================

internal sealed class FamilyListTemplatesHandler : ICommandHandler
{
    public string Method => CommandNames.FamilyListTemplates;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new FamilyListTemplatesRequest());
        var app = ctx.UiApp.Application;
        var root = FamilyEditorUtil.GetTemplateRoot(app);

        var templates = FamilyHelpers.DiscoverTemplates(
            root,
            req.Search,
            req.Language,
            req.MetricOnly,
            req.Limit);

        var result = new FamilyListTemplatesResult(
            root,
            app.VersionNumber,
            templates.Count,
            templates);

        return new CommandExecutionResult(result, ctx.UiApp.ActiveUIDocument?.Document?.Title);
    }
}

// =====================================================================
// 2. family.new_from_template
// =====================================================================

internal sealed class FamilyNewFromTemplateHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyNewFromTemplate;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyNewFromTemplateRequest>();
        // New family files are never protected project documents, but still obey ReadOnly/InfoWrite/FullWrite ribbon tier.
        var targetNameForGuard = string.IsNullOrWhiteSpace(req.SavePath)
            ? "NewFamily.rfa"
            : Path.GetFileName(req.SavePath);
        safety.EnforceOrThrow(targetNameForGuard, req.SavePath, WriteTier.GeometryNew);

        if (string.IsNullOrWhiteSpace(req.TemplateNameOrPath))
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "templateNameOrPath is required (e.g., 'Metric Generic Model' or full path to an .rft file).");
        }

        var app = ctx.UiApp.Application;
        var root = FamilyEditorUtil.GetTemplateRoot(app);
        var resolvedPath = FamilyHelpers.ResolveTemplatePath(req.TemplateNameOrPath, root);

        if (resolvedPath is null || !File.Exists(resolvedPath))
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Family template '{req.TemplateNameOrPath}' was not found.",
                cause: $"Searched exact path and template root '{root}'.",
                suggestion: "Call family_list_templates first to discover available .rft template names.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;
        if (dryRun)
        {
            var preview = new FamilyNewFromTemplateResult(
                resolvedPath,
                Path.GetFileNameWithoutExtension(req.SavePath ?? resolvedPath),
                req.SavePath,
                CategoryName: null,
                OpenedInUi: false,
                DryRun: true,
                Created: false,
                Note: "Dry-run verified template path exists. Re-run with dryRun=false to create the family document.");
            return new CommandExecutionResult(preview, preview.DocumentTitle);
        }

        var famDoc = app.NewFamilyDocument(resolvedPath);
        string? savedPath = null;
        var openedInUi = false;
        string? note = null;
        var categoryName = famDoc.OwnerFamily?.FamilyCategory?.Name;
        var docTitle = famDoc.Title;

        if (!string.IsNullOrWhiteSpace(req.SavePath))
        {
            var fullSavePath = Path.GetFullPath(req.SavePath.Trim());
            var dir = Path.GetDirectoryName(fullSavePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            if (File.Exists(fullSavePath) && !req.OverwriteExisting)
            {
                famDoc.Close(false);
                throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"File '{fullSavePath}' already exists and overwriteExisting=false.",
                    suggestion: "Pass overwriteExisting=true or choose a new savePath.");
            }

            var saveOpts = new SaveAsOptions
            {
                OverwriteExistingFile = req.OverwriteExisting
            };
            famDoc.SaveAs(fullSavePath, saveOpts);
            savedPath = fullSavePath;
            docTitle = famDoc.Title;

            if (req.OpenInUi)
            {
                // Revit's Application.NewFamilyDocument creates a headless (background) document.
                // Closing the headless handle after SaveAs and calling OpenAndActivateDocument makes it visible in Revit UI.
                famDoc.Close(false);
                var uiDoc = ctx.UiApp.OpenAndActivateDocument(fullSavePath);
                openedInUi = uiDoc is not null;
                docTitle = uiDoc?.Document?.Title ?? Path.GetFileName(fullSavePath);
                categoryName = uiDoc?.Document?.OwnerFamily?.FamilyCategory?.Name ?? categoryName;
            }
        }
        else
        {
            note = "Created as an open background family document (Revit API limitation: NewFamilyDocument is headless until saved and opened via OpenAndActivateDocument). Pass targetDocument='" + docTitle + "' on subsequent family_* calls, or pass savePath + openInUi=true to open in a Revit tab.";
        }

        var result = new FamilyNewFromTemplateResult(
            resolvedPath,
            docTitle,
            savedPath,
            categoryName,
            openedInUi,
            DryRun: false,
            Created: true,
            Note: note);

        return new CommandExecutionResult(result, docTitle);
    }
}

// =====================================================================
// 3. family.add_reference_planes
// =====================================================================

internal sealed class FamilyAddReferencePlanesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAddReferencePlanes;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyAddReferencePlanesRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Planes is null || req.Planes.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "planes array cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_add_reference_planes", dryRun, _ =>
        {
            var outcomes = new List<CreatedReferencePlaneInfo>();
            foreach (var spec in req.Planes)
            {
                if (string.IsNullOrWhiteSpace(spec.Name))
                {
                    outcomes.Add(new CreatedReferencePlaneInfo(-1, "", "Weak Reference", false, new Point3D(0, 0, 0), "failed", "Reference plane name is required."));
                    continue;
                }

                try
                {
                    var bubble = RevitUnitConverter.ToInternalXyz(spec.BubbleEnd.X, spec.BubbleEnd.Y, spec.BubbleEnd.Z, unit);
                    var free = RevitUnitConverter.ToInternalXyz(spec.FreeEnd.X, spec.FreeEnd.Y, spec.FreeEnd.Z, unit);
                    var lineVec = free - bubble;
                    if (lineVec.GetLength() < 1e-4)
                    {
                        outcomes.Add(new CreatedReferencePlaneInfo(-1, spec.Name, spec.IsReference ?? "WeakReference", spec.DefinesOrigin, new Point3D(0, 0, 0), "failed", "bubbleEnd and freeEnd are too close."));
                        continue;
                    }

                    XYZ cutVec;
                    if (spec.CutVector is not null)
                    {
                        cutVec = new XYZ(spec.CutVector.X, spec.CutVector.Y, spec.CutVector.Z);
                        if (cutVec.IsZeroLength())
                        {
                            cutVec = XYZ.BasisZ;
                        }
                    }
                    else
                    {
                        // Default cut vector: Z for XY plan lines; Y for XZ elevation lines; X otherwise.
                        cutVec = Math.Abs(lineVec.Normalize().DotProduct(XYZ.BasisZ)) < 0.99
                            ? XYZ.BasisZ
                            : XYZ.BasisY;
                    }

                    // Ensure cutVec is perpendicular to (bubbleEnd - freeEnd)
                    var dir = lineVec.Normalize();
                    var perp = cutVec - dir.Multiply(cutVec.DotProduct(dir));
                    if (perp.IsZeroLength())
                    {
                        perp = Math.Abs(dir.DotProduct(XYZ.BasisX)) < 0.9 ? XYZ.BasisX : XYZ.BasisY;
                        perp = (perp - dir.Multiply(perp.DotProduct(dir))).Normalize();
                    }
                    else
                    {
                        perp = perp.Normalize();
                    }

                    var view = FamilyEditorUtil.ResolveView(doc, spec.ViewName, parallelToDirection: perp);
                    var rp = doc.FamilyCreate.NewReferencePlane(bubble, free, perp, view);
                    rp.Name = spec.Name.Trim();

                    var isRefInt = FamilyHelpers.ParseIsReferenceValue(spec.IsReference);
                    var isRefParam = rp.get_Parameter(BuiltInParameter.ELEM_REFERENCE_NAME);
                    if (isRefParam is not null && !isRefParam.IsReadOnly)
                    {
                        isRefParam.Set(isRefInt);
                    }

                    if (spec.DefinesOrigin)
                    {
                        var originParam = rp.get_Parameter(BuiltInParameter.DATUM_PLANE_DEFINES_ORIGIN);
                        if (originParam is not null && !originParam.IsReadOnly)
                        {
                            originParam.Set(1);
                        }
                    }

                    var norm = rp.Normal;
                    outcomes.Add(new CreatedReferencePlaneInfo(
                        rp.Id.Value,
                        rp.Name,
                        FamilyHelpers.FormatIsReferenceValue(isRefInt),
                        spec.DefinesOrigin,
                        new Point3D(
                            Phase1Helpers.NormalizeZero(Math.Round(norm.X, 4)),
                            Phase1Helpers.NormalizeZero(Math.Round(norm.Y, 4)),
                            Phase1Helpers.NormalizeZero(Math.Round(norm.Z, 4))),
                        "created"));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new CreatedReferencePlaneInfo(-1, spec.Name, spec.IsReference ?? "WeakReference", spec.DefinesOrigin, new Point3D(0, 0, 0), "failed", ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var result = new FamilyAddReferencePlanesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Status == "created"),
            txOutcome.Value.Count(o => o.Status == "failed"),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 4. family.add_parameters
// =====================================================================

internal sealed class FamilyAddParametersHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAddParameters;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyAddParametersRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Parameters is null || req.Parameters.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "parameters array cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;
        var app = ctx.UiApp.Application;

        var txOutcome = TransactionRunner.Run(doc, "family_add_parameters", dryRun, _ =>
        {
            var fm = doc.FamilyManager;
            var outcomes = new List<FamilyParameterOutcome>();
            var pendingFormulas = new List<(FamilyParameter Param, string Formula, int OutcomeIndex)>();

            // Pass 1: Add/locate parameters and set initial values (formulas applied in Pass 2 so cross-references work)
            foreach (var spec in req.Parameters)
            {
                if (string.IsNullOrWhiteSpace(spec.Name))
                {
                    outcomes.Add(new FamilyParameterOutcome("", "failed", spec.IsInstance, spec.IsShared, spec.SpecType, spec.GroupType, spec.Formula, "Parameter name is required."));
                    continue;
                }

                try
                {
                    var canonicalGroup = FamilyHelpers.NormalizeGroupType(spec.GroupType);
                    var groupId = FamilyEditorUtil.MapGroupTypeId(canonicalGroup);
                    var existing = FamilyEditorUtil.FindFamilyParameter(fm, spec.Name);
                    string status;
                    FamilyParameter fp;
                    string? canonicalSpec = null;

                    if (existing is not null)
                    {
                        fp = existing;
                        status = "updated";
                    }
                    else if (spec.IsShared)
                    {
                        var spPath = FamilyEditorUtil.ResolveSharedParamFile(spec.SharedParametersFile);
                        if (!File.Exists(spPath))
                        {
                            outcomes.Add(new FamilyParameterOutcome(spec.Name, "failed", spec.IsInstance, true, spec.SpecType, canonicalGroup, spec.Formula, $"Shared parameter file not found at '{spPath}'."));
                            continue;
                        }

                        var origSp = app.SharedParametersFilename;
                        try
                        {
                            app.SharedParametersFilename = spPath;
                            var defFile = app.OpenSharedParameterFile();
                            ExternalDefinition? extDef = null;
                            if (defFile is not null)
                            {
                                foreach (DefinitionGroup g in defFile.Groups)
                                {
                                    foreach (Definition d in g.Definitions)
                                    {
                                        if (d is ExternalDefinition ed &&
                                            string.Equals(ed.Name, spec.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                                        {
                                            extDef = ed;
                                            break;
                                        }
                                    }
                                    if (extDef is not null) break;
                                }
                            }

                            if (extDef is null)
                            {
                                outcomes.Add(new FamilyParameterOutcome(spec.Name, "failed", spec.IsInstance, true, spec.SpecType, canonicalGroup, spec.Formula, $"Shared parameter '{spec.Name}' not found in '{spPath}'."));
                                continue;
                            }

                            fp = fm.AddParameter(extDef, groupId, spec.IsInstance);
                            status = "added";
                        }
                        finally
                        {
                            try { app.SharedParametersFilename = origSp; } catch { /* ignore */ }
                        }
                    }
                    else
                    {
                        canonicalSpec = FamilyHelpers.NormalizeSpecType(spec.SpecType);
                        var specId = FamilyEditorUtil.MapSpecTypeId(canonicalSpec);
                        fp = fm.AddParameter(spec.Name.Trim(), groupId, specId, spec.IsInstance);
                        status = "added";
                    }

                    if (!string.IsNullOrWhiteSpace(spec.Description))
                    {
                        try { fm.SetDescription(fp, spec.Description.Trim()); } catch { /* optional */ }
                    }

                    string? valErr = null;
                    if (spec.InitialValue is not null && string.IsNullOrWhiteSpace(spec.Formula))
                    {
                        var (ok, err) = FamilyEditorUtil.SetFamilyParameterValue(doc, fm, fp, spec.InitialValue, unit);
                        if (!ok)
                        {
                            valErr = err;
                        }
                    }

                    var idx = outcomes.Count;
                    outcomes.Add(new FamilyParameterOutcome(
                        fp.Definition.Name,
                        valErr is null ? status : "partial",
                        fp.IsInstance,
                        fp.IsShared,
                        canonicalSpec ?? spec.SpecType,
                        canonicalGroup,
                        fp.Formula,
                        valErr));

                    if (!string.IsNullOrWhiteSpace(spec.Formula))
                    {
                        pendingFormulas.Add((fp, spec.Formula.Trim(), idx));
                    }
                }
                catch (Exception ex)
                {
                    outcomes.Add(new FamilyParameterOutcome(spec.Name, "failed", spec.IsInstance, spec.IsShared, spec.SpecType, spec.GroupType, spec.Formula, ex.Message));
                }
            }

            // Pass 2: Set formulas after all parameters exist
            foreach (var (fp, formula, idx) in pendingFormulas)
            {
                try
                {
                    fm.SetFormula(fp, formula);
                    outcomes[idx] = outcomes[idx] with { Formula = fp.Formula };
                }
                catch (Exception ex)
                {
                    outcomes[idx] = outcomes[idx] with { Status = "partial", Error = $"Formula error: {ex.Message}" };
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new FamilyAddParametersResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Status == "added"),
            txOutcome.Value.Count(o => o.Status == "updated"),
            txOutcome.Value.Count(o => o.Status is "failed" or "partial"),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 5. family.create_form (Extrusion, Blend, Sweep, Revolve; Solid or Void)
// =====================================================================

internal sealed class FamilyCreateFormHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyCreateForm;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyCreateFormRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;
        var kind = (req.FormKind ?? "Extrusion").Trim();

        var txOutcome = TransactionRunner.Run(doc, $"family_create_{kind.ToLowerInvariant()}", dryRun, _ =>
        {
            var notes = new List<string>();
            var (plane, planeLabel) = ResolveWorkPlane(doc, req, unit);
            var sketchPlane = SketchPlane.Create(doc, plane);

            GenericForm form = kind.ToLowerInvariant() switch
            {
                "extrusion" => CreateExtrusion(doc, req, plane, sketchPlane, unit),
                "blend" => CreateBlend(doc, req, plane, sketchPlane, unit),
                "sweep" => CreateSweep(doc, req, plane, sketchPlane, unit),
                "revolve" or "revolution" => CreateRevolution(doc, req, plane, sketchPlane, unit),
                _ => throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"Unsupported formKind '{req.FormKind}'.",
                    suggestion: "Use one of: Extrusion, Blend, Sweep, Revolve.")
            };

            if (!string.IsNullOrWhiteSpace(req.SubcategoryName) && req.IsSolid)
            {
                var subCat = FamilyEditorUtil.EnsureSubcategory(doc, req.SubcategoryName);
                form.Subcategory = subCat;
            }

            if (!string.IsNullOrWhiteSpace(req.MaterialParameterName) && req.IsSolid)
            {
                var fm = doc.FamilyManager;
                var matParam = FamilyEditorUtil.FindFamilyParameter(fm, req.MaterialParameterName);
                var elemMatParam = form.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                if (matParam is not null && elemMatParam is not null && fm.CanElementParameterBeAssociated(elemMatParam))
                {
                    fm.AssociateElementParameterToFamilyParameter(elemMatParam, matParam);
                }
                else
                {
                    notes.Add($"Could not associate material parameter '{req.MaterialParameterName}' (ensure a Material family parameter with that name exists).");
                }
            }

            if (req.AllowCutWithVoidsWhenLoaded && doc.OwnerFamily is not null)
            {
                var cutParam = doc.OwnerFamily.get_Parameter(BuiltInParameter.FAMILY_ALLOW_CUT_WITH_VOIDS);
                if (cutParam is not null && !cutParam.IsReadOnly)
                {
                    cutParam.Set(1);
                }
            }

            doc.Regenerate();

            // Optional void cut combining with existing solid forms
            var voidCuts = 0;
            if (!req.IsSolid && req.CutTargetFormIds is { Count: > 0 })
            {
                foreach (var targetId in req.CutTargetFormIds)
                {
                    if (doc.GetElement(new ElementId(targetId)) is CombinableElement targetForm)
                    {
                        var arr = new CombinableElementArray();
                        arr.Append(targetForm);
                        arr.Append(form);
                        doc.CombineElements(arr);
                        voidCuts++;
                    }
                    else
                    {
                        notes.Add($"Cut target element {targetId} not found or not combinable.");
                    }
                }
                if (voidCuts > 0)
                {
                    doc.Regenerate();
                }
            }

            var bb = FamilyEditorUtil.ReadBoundingBox(form, unit);
            return (form.Id.Value, planeLabel, bb, voidCuts, notes);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (formId, wpLabel, bbox, cuts, outNotes) = txOutcome.Value;
        var result = new FamilyCreateFormResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            formId,
            kind,
            req.IsSolid,
            wpLabel,
            bbox,
            cuts,
            txOutcome.UndoGroup,
            outNotes.Count > 0 ? outNotes : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static (Plane Plane, string Label) ResolveWorkPlane(Document doc, FamilyCreateFormRequest req, LengthUnit unit)
    {
        if (!string.IsNullOrWhiteSpace(req.WorkPlaneName))
        {
            var rp = FamilyEditorUtil.FindReferencePlaneByName(doc, req.WorkPlaneName);
            if (rp is null)
            {
                throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"Work plane reference plane '{req.WorkPlaneName}' not found in '{doc.Title}'.");
            }
            return (rp.GetPlane(), $"ReferencePlane:{rp.Name}");
        }

        var elevFt = RevitUnitConverter.ToInternalFeet(req.WorkPlaneElevation, unit);
        var preset = (req.WorkPlanePreset ?? "XY").Trim().ToUpperInvariant();
        return preset switch
        {
            "XY" => (Plane.CreateByOriginAndBasis(new XYZ(0, 0, elevFt), XYZ.BasisX, XYZ.BasisY), $"XY@{req.WorkPlaneElevation}"),
            "XZ" => (Plane.CreateByOriginAndBasis(new XYZ(0, elevFt, 0), XYZ.BasisX, XYZ.BasisZ), $"XZ@{req.WorkPlaneElevation}"),
            "YZ" => (Plane.CreateByOriginAndBasis(new XYZ(elevFt, 0, 0), XYZ.BasisY, XYZ.BasisZ), $"YZ@{req.WorkPlaneElevation}"),
            _ => throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Unsupported workPlanePreset '{req.WorkPlanePreset}'. Use XY, XZ, or YZ (or pass workPlaneName).")
        };
    }

    private static Extrusion CreateExtrusion(Document doc, FamilyCreateFormRequest req, Plane plane, SketchPlane sketchPlane, LengthUnit unit)
    {
        var loops = CollectProfileLoops(req);
        var profile = BuildCurveArrArrayOnPlane(loops, plane, unit);
        var startFt = RevitUnitConverter.ToInternalFeet(req.StartOffset, unit);
        var endFt = RevitUnitConverter.ToInternalFeet(req.EndOffset, unit);
        if (Math.Abs(endFt - startFt) < 1e-4)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Extrusion endOffset must differ from startOffset.");
        }

        // NewExtrusion takes initial end offset (must be non-zero); then set exact StartOffset and EndOffset.
        var initialEnd = Math.Abs(endFt) > 1e-4 ? endFt : (endFt - startFt);
        var ext = doc.FamilyCreate.NewExtrusion(req.IsSolid, profile, sketchPlane, initialEnd);
        ext.StartOffset = startFt;
        ext.EndOffset = endFt;
        return ext;
    }

    private static Blend CreateBlend(Document doc, FamilyCreateFormRequest req, Plane plane, SketchPlane sketchPlane, LengthUnit unit)
    {
        if (req.ProfilePoints is null || req.ProfilePoints.Count < 3)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Blend requires profilePoints (base loop, >= 3 points).");
        }
        if (req.TopProfilePoints is null || req.TopProfilePoints.Count < 3)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Blend requires topProfilePoints (top loop, >= 3 points).");
        }

        var startFt = RevitUnitConverter.ToInternalFeet(req.StartOffset, unit);
        var endFt = RevitUnitConverter.ToInternalFeet(req.EndOffset, unit);
        if (Math.Abs(endFt - startFt) < 1e-4)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Blend endOffset must differ from startOffset.");
        }

        var basePlane = Plane.CreateByOriginAndBasis(plane.Origin + plane.Normal.Multiply(startFt), plane.XVec, plane.YVec);
        var topPlane = Plane.CreateByOriginAndBasis(plane.Origin + plane.Normal.Multiply(endFt), plane.XVec, plane.YVec);

        var baseLoop = BuildCurveArrayOnPlane(req.ProfilePoints, basePlane, unit);
        var topLoop = BuildCurveArrayOnPlane(req.TopProfilePoints, topPlane, unit);

        var baseSketchPlane = Math.Abs(startFt) > 1e-6 ? SketchPlane.Create(doc, basePlane) : sketchPlane;
        // Per Revit API: profile1 lies on sketchPlane (the base of the blend); profile2 lies on the parallel top plane.
        var blend = doc.FamilyCreate.NewBlend(req.IsSolid, baseLoop, topLoop, baseSketchPlane);
        blend.BottomOffset = 0.0;
        blend.TopOffset = endFt - startFt;
        return blend;
    }

    private static Sweep CreateSweep(Document doc, FamilyCreateFormRequest req, Plane plane, SketchPlane sketchPlane, LengthUnit unit)
    {
        if (req.SweepPathPoints is null || req.SweepPathPoints.Count < 2)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Sweep requires sweepPathPoints (>= 2 3D points).");
        }

        var loops = CollectProfileLoops(req);
        // Per Revit API: Sweep profile CurveArrArray MUST lie in the XY plane (Z=0); Revit transforms it onto the path profile plane.
        var xyPlane = Plane.CreateByOriginAndBasis(XYZ.Zero, XYZ.BasisX, XYZ.BasisY);
        var profileArrArr = BuildCurveArrArrayOnPlane(loops, xyPlane, unit);
        var sweepProfile = doc.Application.Create.NewCurveLoopsProfile(profileArrArr);

        var path = new CurveArray();
        var pts = req.SweepPathPoints.Select(p => RevitUnitConverter.ToInternalXyz(p.X, p.Y, p.Z, unit)).ToList();
        for (var i = 0; i < pts.Count - 1; i++)
        {
            if (pts[i].DistanceTo(pts[i + 1]) < 1e-4)
            {
                continue;
            }
            path.Append(Line.CreateBound(pts[i], pts[i + 1]));
        }

        if (path.Size == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Sweep path has zero non-degenerate segments.");
        }

        // Derive a sketch plane containing the path if possible, otherwise fall back to work plane
        var pathPlane = TryBuildPlaneFromPoints(pts) ?? plane;
        var pathSketchPlane = SketchPlane.Create(doc, pathPlane);

        var loc = (req.ProfilePlaneLocation ?? "Start").Trim().ToLowerInvariant() switch
        {
            "midpoint" or "mid" or "middle" => ProfilePlaneLocation.MidPoint,
            "end" => ProfilePlaneLocation.End,
            _ => ProfilePlaneLocation.Start
        };

        var idx = Math.Clamp(req.SweepPathIndex, 0, path.Size - 1);
        return doc.FamilyCreate.NewSweep(req.IsSolid, path, pathSketchPlane, sweepProfile, idx, loc);
    }

    private static Revolution CreateRevolution(Document doc, FamilyCreateFormRequest req, Plane plane, SketchPlane sketchPlane, LengthUnit unit)
    {
        if (req.AxisStart is null || req.AxisEnd is null)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Revolve requires axisStart and axisEnd (2D points on the work plane).");
        }

        var loops = CollectProfileLoops(req);
        var profile = BuildCurveArrArrayOnPlane(loops, plane, unit);

        var a0 = Map2DToPlane(req.AxisStart, plane, unit);
        var a1 = Map2DToPlane(req.AxisEnd, plane, unit);
        if (a0.DistanceTo(a1) < 1e-4)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Revolve axisStart and axisEnd cannot be identical.");
        }

        var axis = Line.CreateBound(a0, a1);
        var startRad = req.StartAngleDeg * Math.PI / 180.0;
        var endRad = req.EndAngleDeg * Math.PI / 180.0;
        if (Math.Abs(endRad - startRad) < 1e-4)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Revolve endAngleDeg must differ from startAngleDeg.");
        }

        return doc.FamilyCreate.NewRevolution(req.IsSolid, profile, sketchPlane, axis, startRad, endRad);
    }

    private static IReadOnlyList<IReadOnlyList<Point2D>> CollectProfileLoops(FamilyCreateFormRequest req)
    {
        if (req.ProfileLoops is { Count: > 0 })
        {
            return req.ProfileLoops;
        }
        if (req.ProfilePoints is { Count: >= 3 })
        {
            return [req.ProfilePoints];
        }
        throw new RevitCommandException(
            ErrorCodes.InvalidArguments,
            "Provide profilePoints (>= 3 closed loop points) or profileLoops (one or more closed 2D loops).");
    }

    private static CurveArrArray BuildCurveArrArrayOnPlane(IReadOnlyList<IReadOnlyList<Point2D>> loops, Plane plane, LengthUnit unit)
    {
        var arrArr = new CurveArrArray();
        foreach (var loop in loops)
        {
            arrArr.Append(BuildCurveArrayOnPlane(loop, plane, unit));
        }
        return arrArr;
    }

    private static CurveArray BuildCurveArrayOnPlane(IReadOnlyList<Point2D> points, Plane plane, LengthUnit unit)
    {
        if (points.Count < 3)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Each profile loop requires at least 3 distinct 2D points.");
        }

        var xyz = points.Select(p => Map2DToPlane(p, plane, unit)).ToList();
        // Remove duplicated closing vertex if caller repeated first point at the end
        if (xyz.Count > 3 && xyz[0].DistanceTo(xyz[^1]) < 1e-5)
        {
            xyz.RemoveAt(xyz.Count - 1);
        }

        var arr = new CurveArray();
        for (var i = 0; i < xyz.Count; i++)
        {
            var p0 = xyz[i];
            var p1 = xyz[(i + 1) % xyz.Count];
            if (p0.DistanceTo(p1) < 1e-4)
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Profile segment {i} is too short (< 0.03 mm).");
            }
            arr.Append(Line.CreateBound(p0, p1));
        }
        return arr;
    }

    private static XYZ Map2DToPlane(Point2D p, Plane plane, LengthUnit unit)
    {
        var u = RevitUnitConverter.ToInternalFeet(p.X, unit);
        var v = RevitUnitConverter.ToInternalFeet(p.Y, unit);
        return plane.Origin + plane.XVec.Multiply(u) + plane.YVec.Multiply(v);
    }

    private static Plane? TryBuildPlaneFromPoints(IReadOnlyList<XYZ> pts)
    {
        if (pts.Count < 2)
        {
            return null;
        }

        var v1 = (pts[1] - pts[0]);
        if (v1.IsZeroLength())
        {
            return null;
        }
        v1 = v1.Normalize();

        for (var i = 2; i < pts.Count; i++)
        {
            var v2 = pts[i] - pts[0];
            var cross = v1.CrossProduct(v2);
            if (cross.GetLength() > 1e-5)
            {
                return Plane.CreateByNormalAndOrigin(cross.Normalize(), pts[0]);
            }
        }

        // Single straight segment: choose a plane containing the segment (prefer XY if horizontal)
        var fallbackNormal = Math.Abs(v1.DotProduct(XYZ.BasisZ)) < 0.99 ? XYZ.BasisZ : XYZ.BasisY;
        var yAxis = fallbackNormal.CrossProduct(v1).Normalize();
        var normal = v1.CrossProduct(yAxis).Normalize();
        return Plane.CreateByNormalAndOrigin(normal, pts[0]);
    }
}
