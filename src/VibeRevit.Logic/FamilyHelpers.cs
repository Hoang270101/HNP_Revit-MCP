using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET helpers for Phase 4 (Family Editor template resolution, parameter type/group normalization,
/// reference-plane role mapping, face-direction vectors, and family audit heuristics).
/// Zero Revit API dependencies so everything here is covered by fast unit tests.
/// </summary>
public static class FamilyHelpers
{
    /// <summary>
    /// Canonical SpecType tokens supported by family_add_parameters.
    /// </summary>
    public static string NormalizeSpecType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Length";
        }

        var key = raw.Trim().Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();
        return key switch
        {
            "length" or "len" or "distance" or "mm" or "m" => "Length",
            "area" or "m2" => "Area",
            "volume" or "m3" => "Volume",
            "angle" or "deg" or "degrees" => "Angle",
            "number" or "double" or "float" or "real" => "Number",
            "integer" or "int" or "count" => "Integer",
            "text" or "string" => "Text",
            "yesno" or "bool" or "boolean" => "YesNo",
            "material" or "mat" => "Material",
            "url" or "link" => "Url",
            "currency" or "cost" => "Currency",
            "slope" => "Slope",
            _ => throw new ArgumentException(
                $"Unsupported family parameter specType '{raw}'. Supported values: Length, Area, Volume, Angle, Number, Integer, Text, YesNo, Material, Url, Currency, Slope.")
        };
    }

    /// <summary>
    /// Canonical Revit 2025+ GroupTypeId tokens supported by family_add_parameters.
    /// Note: "Dimensions" maps to Revit 2025+ GroupTypeId.Geometry ("Dimensions" UI group).
    /// </summary>
    public static string NormalizeGroupType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "Geometry";
        }

        var key = raw.Trim().Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal).ToLowerInvariant();
        return key switch
        {
            "geometry" or "dimensions" or "dimension" or "dims" => "Geometry",
            "data" => "Data",
            "identitydata" or "identity" => "IdentityData",
            "materials" or "material" or "materialsfinishes" => "Materials",
            "constraints" or "constraint" => "Constraints",
            "graphics" => "Graphics",
            "visibility" => "Visibility",
            "text" => "Text",
            "general" => "General",
            "electrical" => "Electrical",
            "mechanical" => "Mechanical",
            "plumbing" => "Plumbing",
            "structural" => "Structural",
            "construction" => "Construction",
            "other" => "General",
            _ => throw new ArgumentException(
                $"Unsupported family parameter groupType '{raw}'. Supported values: Geometry (Dimensions), Data, IdentityData, Materials, Constraints, Graphics, Visibility, Text, General, Electrical, Mechanical, Plumbing, Structural, Construction.")
        };
    }

    /// <summary>
    /// Maps friendly ReferencePlane "Is Reference" names to Revit's BuiltInParameter.ELEM_REFERENCE_NAME integer values.
    /// Standard Revit enum values:
    /// 0=Left, 1=Center (Left/Right), 2=Right, 3=Front, 4=Center (Front/Back), 5=Back,
    /// 6=Bottom, 7=Center (Elevation), 8=Top, 12=Not a Reference, 13=Strong Reference, 14=Weak Reference.
    /// </summary>
    public static int ParseIsReferenceValue(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return 14; // Weak Reference
        }

        var key = raw.Trim()
            .Replace(" ", "", StringComparison.Ordinal)
            .Replace("_", "", StringComparison.Ordinal)
            .Replace("-", "", StringComparison.Ordinal)
            .Replace("(", "", StringComparison.Ordinal)
            .Replace(")", "", StringComparison.Ordinal)
            .Replace("/", "", StringComparison.Ordinal)
            .ToLowerInvariant();

        return key switch
        {
            "left" => 0,
            "centerlr" or "centerleftright" => 1,
            "right" => 2,
            "front" => 3,
            "centerfb" or "centerfrontback" => 4,
            "back" => 5,
            "bottom" => 6,
            "centerelevation" or "centerelev" => 7,
            "top" => 8,
            "notareference" or "none" or "notref" => 12,
            "strongreference" or "strong" => 13,
            "weakreference" or "weak" => 14,
            _ => throw new ArgumentException(
                $"Unknown IsReference value '{raw}'. Use one of: NotAReference, StrongReference, WeakReference, Left, CenterLR, Right, Front, CenterFB, Back, Bottom, CenterElevation, Top.")
        };
    }

    public static string FormatIsReferenceValue(int value) => value switch
    {
        0 => "Left",
        1 => "Center (Left/Right)",
        2 => "Right",
        3 => "Front",
        4 => "Center (Front/Back)",
        5 => "Back",
        6 => "Bottom",
        7 => "Center (Elevation)",
        8 => "Top",
        12 => "Not a Reference",
        13 => "Strong Reference",
        14 => "Weak Reference",
        _ => value.ToString()
    };

    /// <summary>
    /// Converts face direction shorthand (+X, -X, +Y, -Y, +Z, -Z, Left, Right, Front, Back, Top, Bottom)
    /// into a unit 3D direction vector.
    /// </summary>
    public static (double X, double Y, double Z) ParseFaceDirection(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            throw new ArgumentException("faceDirection is required (e.g., '+X', '-X', '+Y', '-Y', '+Z', '-Z', 'Top', 'Bottom', 'Left', 'Right', 'Front', 'Back').");
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "+x" or "x" or "right" or "east" => (1, 0, 0),
            "-x" or "left" or "west" => (-1, 0, 0),
            "+y" or "y" or "back" or "north" => (0, 1, 0),
            "-y" or "front" or "south" => (0, -1, 0),
            "+z" or "z" or "top" or "up" => (0, 0, 1),
            "-z" or "bottom" or "down" => (0, 0, -1),
            _ => throw new ArgumentException(
                $"Unsupported faceDirection '{raw}'. Use +X, -X, +Y, -Y, +Z, -Z, Right, Left, Back, Front, Top, or Bottom.")
        };
    }

    /// <summary>
    /// Discovers .rft templates under a Revit Family Templates root directory, prioritizing English Metric templates.
    /// </summary>
    public static IReadOnlyList<FamilyTemplateInfo> DiscoverTemplates(
        string templateRoot,
        string? search = null,
        string? language = "English",
        bool metricOnly = false,
        int limit = 100)
    {
        if (string.IsNullOrWhiteSpace(templateRoot) || !Directory.Exists(templateRoot))
        {
            return Array.Empty<FamilyTemplateInfo>();
        }

        var files = Directory.EnumerateFiles(templateRoot, "*.rft", SearchOption.AllDirectories);
        var list = new List<FamilyTemplateInfo>();

        foreach (var file in files)
        {
            var rel = Path.GetRelativePath(templateRoot, file);
            var firstSep = rel.IndexOfAny([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar]);
            var lang = firstSep > 0 ? rel[..firstSep] : "(root)";
            var name = Path.GetFileNameWithoutExtension(file);
            var isMetric = IsMetricTemplate(name, lang);

            if (!string.IsNullOrWhiteSpace(language) &&
                !string.Equals(language.Trim(), "all", StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(lang, language.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (metricOnly && !isMetric)
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(search) &&
                !name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase) &&
                !rel.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            long size = 0;
            try { size = new FileInfo(file).Length; } catch { /* ignore */ }

            list.Add(new FamilyTemplateInfo(name, lang, file, isMetric, size));
        }

        return list
            .OrderByDescending(t => string.Equals(t.Language, "English", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(t => t.IsMetric)
            .ThenBy(t => t.Language, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(limit, 1, 500))
            .ToList();
    }

    /// <summary>
    /// Resolves a user-provided template path or short name (e.g., "Metric Generic Model" or "Generic Model")
    /// against an installed Revit Family Templates root, preferring English Metric templates.
    /// </summary>
    public static string? ResolveTemplatePath(string templateNameOrPath, string templateRoot)
    {
        if (string.IsNullOrWhiteSpace(templateNameOrPath))
        {
            return null;
        }

        var trimmed = templateNameOrPath.Trim();
        if (File.Exists(trimmed))
        {
            return Path.GetFullPath(trimmed);
        }

        var all = DiscoverTemplates(templateRoot, search: null, language: "all", metricOnly: false, limit: 500);
        if (all.Count == 0)
        {
            return null;
        }

        var stripped = trimmed.EndsWith(".rft", StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^4]
            : trimmed;

        // 1. Exact name match (English Metric first due to DiscoverTemplates sort order)
        var exact = all.FirstOrDefault(t => string.Equals(t.Name, stripped, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            return exact.FullPath;
        }

        // 2. Exact match with "Metric " prefix if user passed "Generic Model", "Furniture", "Door", etc.
        var metricPrefixed = all.FirstOrDefault(t =>
            string.Equals(t.Name, $"Metric {stripped}", StringComparison.OrdinalIgnoreCase));
        if (metricPrefixed is not null)
        {
            return metricPrefixed.FullPath;
        }

        // 3. Contains match (English Metric prioritized)
        var contains = all.FirstOrDefault(t =>
            t.Name.Contains(stripped, StringComparison.OrdinalIgnoreCase));
        return contains?.FullPath;
    }

    public static bool IsMetricTemplate(string templateName, string languageFolder)
    {
        if (languageFolder.Contains("Imperial", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (templateName.Contains("Metric", StringComparison.OrdinalIgnoreCase) ||
            templateName.Contains("公制", StringComparison.Ordinal))
        {
            return true;
        }

        // In Revit's "English" folder (separate from "English-Imperial"), templates are Metric.
        return string.Equals(languageFolder, "English", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Evaluates family document health from collected metrics (unused parameters, unconstrained forms, file size).
    /// </summary>
    public static (string HealthRating, List<string> Findings) EvaluateFamilyAudit(
        long? fileSizeBytes,
        long oversizedThresholdBytes,
        int highComplexityFormThreshold,
        int solidFormCount,
        int voidFormCount,
        int typeCount,
        int totalParameters,
        IReadOnlyList<string> unusedParameters,
        IReadOnlyList<long> unconstrainedFormIds)
    {
        var findings = new List<string>();
        var totalForms = solidFormCount + voidFormCount;

        if (fileSizeBytes.HasValue && fileSizeBytes.Value > oversizedThresholdBytes)
        {
            findings.Add($"Oversized family file ({fileSizeBytes.Value / 1024.0 / 1024.0:F2} MB > {oversizedThresholdBytes / 1024.0 / 1024.0:F2} MB threshold).");
        }

        if (totalForms > highComplexityFormThreshold)
        {
            findings.Add($"High geometry complexity ({totalForms} forms > {highComplexityFormThreshold} threshold); consider simplifying or using symbolic lines in plan.");
        }

        if (totalForms == 0)
        {
            findings.Add("Family contains zero 3D solid/void forms.");
        }

        if (unusedParameters.Count > 0)
        {
            findings.Add($"{unusedParameters.Count} user parameter(s) are not referenced by any labeled dimension, formula, or element parameter association.");
        }

        if (unconstrainedFormIds.Count > 0)
        {
            findings.Add($"{unconstrainedFormIds.Count} form(s) appear unconstrained (no locked alignment or dimension reference detected). Run family_flex_test to verify behavior.");
        }

        if (typeCount == 0 && totalParameters > 0)
        {
            findings.Add("Family defines parameters but has no explicit named FamilyTypes (only unnamed default type).");
        }

        var rating = findings.Count switch
        {
            0 => "Healthy",
            <= 2 => "Warning",
            _ => "NeedsCleanup"
        };

        return (rating, findings);
    }
}
