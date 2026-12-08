using Autodesk.Revit.DB;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

internal static class ModellingHelpers
{
    public static Level ResolveLevelOrThrow(Document doc, string? levelName)
    {
        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .ToList();

        if (!string.IsNullOrWhiteSpace(levelName))
        {
            var match = levels.FirstOrDefault(l =>
                string.Equals(l.Name, levelName.Trim(), StringComparison.OrdinalIgnoreCase));
            if (match is not null) return match;
        }

        var available = string.Join(", ", levels.Select(l => $"'{l.Name}'"));
        throw new RevitCommandException(
            ErrorCodes.LevelNotFound,
            $"Level '{levelName}' not found in '{doc.Title}'.",
            cause: $"Available levels: {available}.",
            suggestion: "Call list_levels and pass an exact level name.");
    }

    public static CurveLoop BuildClosedCurveLoop(IReadOnlyList<Point2D> rawPoints, double zFeet, LengthUnit unit)
    {
        var poly = Geometry2D.NormalizePolygon(rawPoints);
        var loop = new CurveLoop();
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(a.X, unit), RevitUnitConverter.ToInternalFeet(a.Y, unit), zFeet);
            var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(b.X, unit), RevitUnitConverter.ToInternalFeet(b.Y, unit), zFeet);
            loop.Append(Line.CreateBound(p0, p1));
        }
        return loop;
    }

    public static CurveArray BuildClosedCurveArray(IReadOnlyList<Point2D> rawPoints, double zFeet, LengthUnit unit)
    {
        var poly = Geometry2D.NormalizePolygon(rawPoints);
        var arr = new CurveArray();
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(a.X, unit), RevitUnitConverter.ToInternalFeet(a.Y, unit), zFeet);
            var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(b.X, unit), RevitUnitConverter.ToInternalFeet(b.Y, unit), zFeet);
            arr.Append(Line.CreateBound(p0, p1));
        }
        return arr;
    }

    public static T ResolveElementTypeOrThrow<T>(
        Document doc,
        string? requestedName,
        ElementTypeGroup? defaultGroup = null,
        Func<T, bool>? filter = null) where T : ElementType
    {
        var all = new FilteredElementCollector(doc)
            .OfClass(typeof(T))
            .Cast<T>()
            .Where(t => filter is null || filter(t))
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrWhiteSpace(requestedName))
        {
            if (defaultGroup.HasValue)
            {
                var defId = doc.GetDefaultElementTypeId(defaultGroup.Value);
                if (doc.GetElement(defId) is T defType && (filter is null || filter(defType)))
                {
                    return defType;
                }
            }

            if (all.Count > 0) return all[0];
            throw new RevitCommandException(
                ErrorCodes.TypeNotFound,
                $"No {typeof(T).Name} exists in '{doc.Title}'.",
                suggestion: "Load or create a matching type in the Revit model first.");
        }

        var q = requestedName.Trim();
        var match = all.FirstOrDefault(t => string.Equals(t.Name, q, StringComparison.OrdinalIgnoreCase))
                    ?? all.FirstOrDefault(t => t.Name.Contains(q, StringComparison.OrdinalIgnoreCase));

        if (match is not null) return match;

        var sample = string.Join(", ", all.Take(12).Select(t => $"'{t.Name}'"));
        throw new RevitCommandException(
            ErrorCodes.TypeNotFound,
            $"{typeof(T).Name} '{requestedName}' not found in '{doc.Title}'.",
            cause: $"Sample available types: {sample}.",
            suggestion: "Call list_families_types and pass an existing type name.");
    }

    public static FamilySymbol ResolveFamilySymbolOrThrow(
        Document doc,
        BuiltInCategory? category,
        string? familyName,
        string? typeName)
    {
        var collector = new FilteredElementCollector(doc).OfClass(typeof(FamilySymbol));
        if (category.HasValue)
        {
            collector = collector.OfCategory(category.Value);
        }

        var all = collector.Cast<FamilySymbol>().ToList();
        IEnumerable<FamilySymbol> q = all;

        if (!string.IsNullOrWhiteSpace(familyName))
        {
            var fn = familyName.Trim();
            var exactFam = q.Where(s => string.Equals(s.FamilyName, fn, StringComparison.OrdinalIgnoreCase)).ToList();
            q = exactFam.Count > 0
                ? exactFam
                : q.Where(s => s.FamilyName.Contains(fn, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(typeName))
        {
            var tn = typeName.Trim();
            var list = q.ToList();
            var exactType = list.Where(s => string.Equals(s.Name, tn, StringComparison.OrdinalIgnoreCase)).ToList();
            q = exactType.Count > 0
                ? exactType
                : list.Where(s => s.Name.Contains(tn, StringComparison.OrdinalIgnoreCase));
        }

        var sym = q.FirstOrDefault();
        if (sym is not null)
        {
            if (!sym.IsActive)
            {
                sym.Activate();
                doc.Regenerate();
            }
            return sym;
        }

        var sample = string.Join(", ", all.Take(10).Select(s => $"'{s.FamilyName}: {s.Name}'"));
        throw new RevitCommandException(
            ErrorCodes.TypeNotFound,
            $"FamilySymbol not found (category={category}, family='{familyName}', type='{typeName}').",
            cause: $"Sample loaded symbols: {sample}.",
            suggestion: "Call list_families_types to inspect loaded family and type names.");
    }

    public static double ApplyFflOffset(
        RevitSafetyState safety,
        string levelName,
        double userOffset,
        bool useFflBase,
        LengthUnit unit)
    {
        if (!useFflBase) return userOffset;
        var spec = safety.Profile.FindLevel(levelName);
        if (spec is null) return userOffset;
        return userOffset + UnitConverter.ConvertLength(spec.FinishMm, LengthUnit.Millimeters, unit);
    }

    public static void TrySetMetadata(Element el, string? vhKey, string? mark = null)
    {
        if (!string.IsNullOrWhiteSpace(vhKey))
        {
            var p = el.LookupParameter("VH_Key");
            if (p is not null && !p.IsReadOnly) p.Set(vhKey.Trim());
        }
        if (!string.IsNullOrWhiteSpace(mark))
        {
            var m = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
            if (m is not null && !m.IsReadOnly) m.Set(mark.Trim());
        }
    }

    public static ElementRef ToRef(Element el, bool committed) => new(
        committed ? el.Id.Value : -1,
        committed ? el.UniqueId : "(dry-run-rolled-back)",
        el.Name,
        el.Category?.Name);
}
