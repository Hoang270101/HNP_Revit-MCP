using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET 2D polygon validation, polyline expansion, and bounding-box shift calculations (unit-tested).
/// </summary>
public static class Geometry2D
{
    /// <summary>
    /// Cleans a polygon point loop: removes consecutive near-duplicate vertices and drops a redundant closing vertex.
    /// </summary>
    public static List<Point2D> NormalizePolygon(IReadOnlyList<Point2D> rawPoints, double epsilon = 1e-3)
    {
        if (rawPoints is null || rawPoints.Count < 3)
        {
            throw new ArgumentException("A closed boundary polygon requires at least 3 distinct points.");
        }

        var cleaned = new List<Point2D>(rawPoints.Count);
        foreach (var pt in rawPoints)
        {
            if (cleaned.Count == 0 || Distance(cleaned[^1], pt) > epsilon)
            {
                cleaned.Add(pt);
            }
        }

        if (cleaned.Count >= 2 && Distance(cleaned[0], cleaned[^1]) <= epsilon)
        {
            cleaned.RemoveAt(cleaned.Count - 1);
        }

        if (cleaned.Count < 3)
        {
            throw new ArgumentException("Boundary polygon collapsed to fewer than 3 distinct vertices.");
        }

        var area = Math.Abs(SignedArea(cleaned));
        if (area <= epsilon)
        {
            throw new ArgumentException("Boundary polygon is collinear or has zero area.");
        }

        return cleaned;
    }

    public static double SignedArea(IReadOnlyList<Point2D> poly)
    {
        double sum = 0;
        for (var i = 0; i < poly.Count; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % poly.Count];
            sum += (a.X * b.Y) - (b.X * a.Y);
        }
        return sum * 0.5;
    }

    public static double Distance(Point2D a, Point2D b)
        => double.Hypot(b.X - a.X, b.Y - a.Y);

    public static IReadOnlyList<(Point2D Start, Point2D End)> ExpandPolyline(
        IReadOnlyList<Point2D> points,
        bool closed,
        double minLength = 1e-3)
    {
        if (points is null || points.Count < 2)
        {
            throw new ArgumentException("A polyline requires at least 2 points.");
        }

        var segs = new List<(Point2D, Point2D)>();
        for (var i = 0; i < points.Count - 1; i++)
        {
            if (Distance(points[i], points[i + 1]) > minLength)
            {
                segs.Add((points[i], points[i + 1]));
            }
        }

        if (closed && points.Count >= 3 && Distance(points[^1], points[0]) > minLength)
        {
            segs.Add((points[^1], points[0]));
        }

        if (segs.Count == 0)
        {
            throw new ArgumentException("Polyline contains no segments above minimum length.");
        }

        return segs;
    }

    /// <summary>
    /// Computes the maximum coordinate shift (in mm) between two 3D bounding boxes.
    /// Used by fix_wall_finish_side to enforce 0.0000 mm wall/insert shift.
    /// </summary>
    public static double ComputeMaxBoundingBoxShiftMm(BoundingBoxInfo? before, BoundingBoxInfo? after)
    {
        if (before is null || after is null)
        {
            return 0.0;
        }

        var deltas = new[]
        {
            Math.Abs(after.Min.X - before.Min.X),
            Math.Abs(after.Min.Y - before.Min.Y),
            Math.Abs(after.Min.Z - before.Min.Z),
            Math.Abs(after.Max.X - before.Max.X),
            Math.Abs(after.Max.Y - before.Max.Y),
            Math.Abs(after.Max.Z - before.Max.Z)
        };
        return Math.Round(deltas.Max(), 4);
    }

    /// <summary>
    /// Resolves the reversed wall type name (toggles '_Rev' cleanly: 'HNP_WA_EXT-230' <-> 'HNP_WA_EXT-230_Rev').
    /// </summary>
    public static string ResolveReversedWallTypeName(string currentName, string suffix = "_Rev")
    {
        var trimmed = currentName.Trim();
        var suf = string.IsNullOrWhiteSpace(suffix) ? "_Rev" : suffix.Trim();
        return trimmed.EndsWith(suf, StringComparison.OrdinalIgnoreCase)
            ? trimmed[..^suf.Length]
            : trimmed + suf;
    }
}
