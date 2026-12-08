using System.Globalization;
using System.Text;
using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET helpers for Phase 5 (MEP slope calculation, viewport sheet grid layout,
/// hex color parsing, and C# script wrapper code generation).
/// Zero Revit API dependencies so every helper is unit-tested in VibeRevit.Tests.
/// </summary>
public static class Phase5Helpers
{
    /// <summary>
    /// Computes the sloped end Z coordinate (in the same unit as start/end) when an explicit slopePercent is provided.
    /// Negative slopePercent slopes downward from start to end (e.g., -2.0 = -2% sanitary drain).
    /// Positive slopePercent slopes upward from start to end (e.g., +2.0 = +2%).
    /// </summary>
    public static Point3D ApplySlopeToEndPoint(Point3D start, Point3D end, double? slopePercent)
    {
        if (!slopePercent.HasValue)
        {
            return end;
        }

        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var horizDist = Math.Sqrt(dx * dx + dy * dy);
        if (horizDist < 1e-6)
        {
            return end;
        }

        var dz = horizDist * (slopePercent.Value / 100.0);
        return new Point3D(end.X, end.Y, Math.Round(start.Z + dz, 4));
    }

    /// <summary>
    /// Computes the actual slope percentage (%) of a 3D pipe segment (null for vertical risers).
    /// </summary>
    public static double? ComputeSlopePercent(Point3D start, Point3D end)
    {
        var dx = end.X - start.X;
        var dy = end.Y - start.Y;
        var horiz = Math.Sqrt(dx * dx + dy * dy);
        if (horiz < 1e-6)
        {
            return null;
        }
        return Math.Round(((end.Z - start.Z) / horiz) * 100.0, 3);
    }

    /// <summary>
    /// Parses a CSS/HTML hex color string ("#RRGGBB" or "RRGGBB") into (R, G, B) bytes.
    /// </summary>
    public static (byte R, byte G, byte B) ParseHexColor(string hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            throw new ArgumentException("Hex color string cannot be empty.");
        }

        var s = hex.Trim();
        if (s.StartsWith('#'))
        {
            s = s[1..];
        }

        if (s.Length != 6 ||
            !byte.TryParse(s[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) ||
            !byte.TryParse(s[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) ||
            !byte.TryParse(s[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            throw new ArgumentException($"Invalid hex color '{hex}'. Expected '#RRGGBB' (e.g., '#FF3B30').");
        }

        return (r, g, b);
    }

    /// <summary>
    /// Computes clean automatic grid positions (in sheet mm, origin bottom-left) for placing N views on a sheet
    /// when explicit SheetPositionMm coordinates are omitted. Reserves margin for titleblock border & right info strip.
    /// </summary>
    public static IReadOnlyList<Point2D> ComputeAutoSheetPositionsMm(int count, double sheetWidthMm = 420.0, double sheetHeightMm = 297.0)
    {
        if (count <= 0)
        {
            return Array.Empty<Point2D>();
        }

        var leftMargin = Math.Min(25.0, sheetWidthMm * 0.08);
        var rightMargin = Math.Min(65.0, sheetWidthMm * 0.16); // Reserve title block strip on right
        var topMargin = Math.Min(20.0, sheetHeightMm * 0.08);
        var bottomMargin = Math.Min(20.0, sheetHeightMm * 0.08);

        var usableW = Math.Max(50.0, sheetWidthMm - leftMargin - rightMargin);
        var usableH = Math.Max(50.0, sheetHeightMm - topMargin - bottomMargin);

        var cols = count == 1 ? 1 : (int)Math.Ceiling(Math.Sqrt(count));
        var rows = (int)Math.Ceiling((double)count / cols);

        var cellW = usableW / cols;
        var cellH = usableH / rows;

        var result = new List<Point2D>(count);
        for (var i = 0; i < count; i++)
        {
            var col = i % cols;
            var row = i / cols; // row 0 = top row
            var x = leftMargin + (col + 0.5) * cellW;
            var y = sheetHeightMm - topMargin - (row + 0.5) * cellH;
            result.Add(new Point2D(Math.Round(x, 2), Math.Round(y, 2)));
        }

        return result;
    }

    /// <summary>
    /// Wraps a user-supplied C# script body into a complete compilable class with standard Revit + .NET usings.
    /// The script body receives (UIApplication uiApp, Document doc, Action&lt;string&gt; log, CancellationToken ct)
    /// and may return any object (or nothing).
    /// </summary>
    public static string WrapScriptSource(string userCode, string className = "VibeDynamicScript")
    {
        if (string.IsNullOrWhiteSpace(userCode))
        {
            throw new ArgumentException("Script code cannot be empty.");
        }

        var trimmed = userCode.Trim();
        var hasReturn = trimmed.Contains("return ", StringComparison.Ordinal) ||
                        trimmed.Contains("return;", StringComparison.Ordinal);

        var sb = new StringBuilder();
        sb.AppendLine("using System;");
        sb.AppendLine("using System.Collections.Generic;");
        sb.AppendLine("using System.Linq;");
        sb.AppendLine("using System.Text;");
        sb.AppendLine("using System.Threading;");
        sb.AppendLine("using Autodesk.Revit.DB;");
        sb.AppendLine("using Autodesk.Revit.DB.Architecture;");
        sb.AppendLine("using Autodesk.Revit.DB.Structure;");
        sb.AppendLine("using Autodesk.Revit.DB.Plumbing;");
        sb.AppendLine("using Autodesk.Revit.DB.Mechanical;");
        sb.AppendLine("using Autodesk.Revit.DB.Electrical;");
        sb.AppendLine("using Autodesk.Revit.UI;");
        sb.AppendLine();
        sb.AppendLine("namespace VibeRevit.DynamicScripts;");
        sb.AppendLine();
        sb.AppendLine($"public static class {className}");
        sb.AppendLine("{");
        sb.AppendLine("    public static object? Run(UIApplication uiApp, Document doc, Action<string> log, CancellationToken ct)");
        sb.AppendLine("    {");
        sb.AppendLine(trimmed);
        if (!hasReturn)
        {
            sb.AppendLine("        return null;");
        }
        sb.AppendLine("    }");
        sb.AppendLine("}");
        return sb.ToString();
    }

    /// <summary>
    /// Static advisory check rejecting calls to Wall.Flip() inside custom scripts to protect House Plan 5 wall joins.
    /// </summary>
    public static string? CheckForbiddenScriptPatterns(string userCode)
    {
        if (string.IsNullOrWhiteSpace(userCode))
        {
            return "Script code cannot be empty.";
        }

        if (System.Text.RegularExpressions.Regex.IsMatch(userCode, @"\.\s*Flip\s*\(", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
        {
            return "Calling .Flip() in custom scripts is blocked by the Vibe Home zero-shift rule (flipping Finish-Face walls shifts geometry by full wall thickness). Use fix_wall_finish_side instead.";
        }

        return null;
    }
}
