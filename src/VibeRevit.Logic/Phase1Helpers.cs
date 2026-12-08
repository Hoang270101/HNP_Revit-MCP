using System.Globalization;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET utilities for hex RGB parsing, CSV escaping, and friendly category name mapping.
/// </summary>
public static class Phase1Helpers
{
    private static readonly Dictionary<string, string> FriendlyCategoryToBuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        ["walls"] = "OST_Walls",
        ["wall"] = "OST_Walls",
        ["floors"] = "OST_Floors",
        ["floor"] = "OST_Floors",
        ["ceilings"] = "OST_Ceilings",
        ["ceiling"] = "OST_Ceilings",
        ["roofs"] = "OST_Roofs",
        ["roof"] = "OST_Roofs",
        ["doors"] = "OST_Doors",
        ["door"] = "OST_Doors",
        ["windows"] = "OST_Windows",
        ["window"] = "OST_Windows",
        ["rooms"] = "OST_Rooms",
        ["room"] = "OST_Rooms",
        ["areas"] = "OST_Areas",
        ["stairs"] = "OST_Stairs",
        ["stair"] = "OST_Stairs",
        ["railings"] = "OST_StairsRailing",
        ["railing"] = "OST_StairsRailing",
        ["furniture"] = "OST_Furniture",
        ["casework"] = "OST_Casework",
        ["genericmodels"] = "OST_GenericModel",
        ["genericmodel"] = "OST_GenericModel",
        ["generic models"] = "OST_GenericModel",
        ["columns"] = "OST_Columns",
        ["structuralcolumns"] = "OST_StructuralColumns",
        ["structural columns"] = "OST_StructuralColumns",
        ["structuralframing"] = "OST_StructuralFraming",
        ["structural framing"] = "OST_StructuralFraming",
        ["beams"] = "OST_StructuralFraming",
        ["structuralfoundations"] = "OST_StructuralFoundation",
        ["structural foundations"] = "OST_StructuralFoundation",
        ["foundations"] = "OST_StructuralFoundation",
        ["levels"] = "OST_Levels",
        ["grids"] = "OST_Grids",
        ["views"] = "OST_Views",
        ["sheets"] = "OST_Sheets",
        ["curtainpanels"] = "OST_CurtainWallPanels",
        ["curtainmullions"] = "OST_CurtainWallMullions",
        ["plumbingfixtures"] = "OST_PlumbingFixtures",
        ["plumbing fixtures"] = "OST_PlumbingFixtures",
        ["mechanicalequipment"] = "OST_MechanicalEquipment",
        ["mechanical equipment"] = "OST_MechanicalEquipment",
        ["electricalequipment"] = "OST_ElectricalEquipment",
        ["electrical equipment"] = "OST_ElectricalEquipment",
        ["electricalfixtures"] = "OST_ElectricalFixtures",
        ["electrical fixtures"] = "OST_ElectricalFixtures",
        ["lightingfixtures"] = "OST_LightingFixtures",
        ["lighting fixtures"] = "OST_LightingFixtures",
        ["pipes"] = "OST_PipeCurves",
        ["ducts"] = "OST_DuctCurves",
        ["conduits"] = "OST_Conduit",
        ["specialtyequipment"] = "OST_SpecialityEquipment",
        ["toposolid"] = "OST_Toposolid",
        ["site"] = "OST_Site",
        ["planting"] = "OST_Planting",
        ["parking"] = "OST_Parking",
        ["multicategory"] = "MULTI_CATEGORY",
        ["multi-category"] = "MULTI_CATEGORY"
    };

    public static string NormalizeCategoryName(string input)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            throw new ArgumentException("Category name cannot be empty.");
        }

        var trimmed = input.Trim();
        if (trimmed.StartsWith("OST_", StringComparison.OrdinalIgnoreCase))
        {
            return trimmed;
        }

        if (FriendlyCategoryToBuiltIn.TryGetValue(trimmed, out var mapped))
        {
            return mapped;
        }

        var compact = trimmed.Replace(" ", "").Replace("_", "").Replace("-", "");
        if (FriendlyCategoryToBuiltIn.TryGetValue(compact, out mapped))
        {
            return mapped;
        }

        return "OST_" + compact;
    }

    public static (byte R, byte G, byte B) ParseHexColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            throw new ArgumentException("Hex color cannot be empty.");
        }

        var s = hex.Trim();
        if (s.StartsWith('#'))
        {
            s = s[1..];
        }

        if (s.Length == 3)
        {
            s = string.Concat(s[0], s[0], s[1], s[1], s[2], s[2]);
        }

        if (s.Length != 6 ||
            !byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            throw new ArgumentException($"Invalid hex color '{hex}'. Expected format '#RRGGBB' (e.g., '#2F4B3C').");
        }

        return (r, g, b);
    }

    public static string ToHexColor(byte r, byte g, byte b) => $"#{r:X2}{g:X2}{b:X2}";

    public static string EscapeCsvCell(string? value, string delimiter = ",")
    {
        var text = value ?? "";
        var needsQuotes = text.Contains(delimiter, StringComparison.Ordinal) ||
                          text.Contains('"') ||
                          text.Contains('\r') ||
                          text.Contains('\n');
        if (!needsQuotes)
        {
            return text;
        }
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    public static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        var sanitized = new string(chars).Trim('_', ' ', '.');
        return string.IsNullOrWhiteSpace(sanitized) ? "export" : sanitized;
    }

    public static bool MatchesStringFilter(string? actual, string? expected, string matchMode)
    {
        var mode = (matchMode ?? "contains").Trim().ToLowerInvariant();
        return mode switch
        {
            "empty" => string.IsNullOrWhiteSpace(actual),
            "notempty" or "not_empty" => !string.IsNullOrWhiteSpace(actual),
            "equals" or "exact" => string.Equals(actual?.Trim(), expected?.Trim(), StringComparison.OrdinalIgnoreCase),
            "startswith" or "starts_with" => actual?.StartsWith(expected ?? "", StringComparison.OrdinalIgnoreCase) ?? false,
            _ => actual?.Contains(expected ?? "", StringComparison.OrdinalIgnoreCase) ?? false
        };
    }

    public static double NormalizeZero(double value) => value == 0.0 ? 0.0 : value;
}
