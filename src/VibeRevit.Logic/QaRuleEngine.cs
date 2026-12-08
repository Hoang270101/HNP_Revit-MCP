using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Pure .NET model snapshots passed from Revit (or synthetic test fixtures) into QaRuleEngine.
/// Zero Revit API dependency so all R1-R9 and generic QA rules are 100% unit-testable.
/// </summary>
public sealed record QaLevelSnapshot(long Id, string Name, double ElevationMm);

public sealed record QaRoomSnapshot(
    long Id,
    string Number,
    string Name,
    string? LevelName,
    string? VhKey,
    string? VhRoomId,
    bool IsPlaced,
    double AreaM2,
    double? TargetAreaM2,
    BoundingBoxInfo? BBoxMm);

public sealed record QaOpeningSnapshot(
    long Id,
    string Category, // "Doors" | "Windows"
    string? Mark,
    string? VhKey,
    string? FamilyName,
    string? TypeName,
    string? LevelName,
    double? WidthMm,
    double? HeightMm,
    double? HeadHeightAboveLevelMm,
    Point3D? LocationMm);

public sealed record QaCeilingSnapshot(
    long Id,
    string Name,
    string? LevelName,
    double HeightAboveLevelMm,
    string? RoomName);

public sealed record QaModelSnapshot(
    string DocumentTitle,
    int WarningCount,
    IReadOnlyList<QaLevelSnapshot> Levels,
    IReadOnlyList<QaRoomSnapshot> Rooms,
    IReadOnlyList<QaOpeningSnapshot> Openings,
    IReadOnlyList<QaCeilingSnapshot> Ceilings,
    int StructuralColumnCount,
    int KeyedColumnCount,
    int KeyedElementCount,
    int UnkeyedElementCount,
    IReadOnlyList<long> SampleUnkeyedIds);

/// <summary>
/// Evaluates House Plan 5 design rules (R1..R9) + configurable architectural/egress/warning checks
/// and produces a prioritized QA report (Critical -> Major -> Minor -> Info).
/// </summary>
public static class QaRuleEngine
{
    public static readonly string[] AllDefaultRules =
    [
        "R0_warnings",
        "R1_stacking",
        "R2_fan_clearance",
        "R3_head_vs_beam",
        "R4_room_area",
        "R5_column_schedule",
        "R6_levels",
        "R7_tag_coverage",
        "R8_south_operation",
        "R9_unkeyed",
        "R10_egress_distance"
    ];

    private static readonly HashSet<string> CompositeRoomNumbers = new(StringComparer.OrdinalIgnoreCase)
    {
        "RM-101", "RM-102", "RM-105", "RM-201", "RM-301"
    };

    private static readonly string[] AllowedSouthOperationTokens =
        ["sliding", "hopper", "awning", "top-hung", "louver", "fixed", "m_window-fixed", "m_window-sliding", "m_window-awning"];

    private static readonly Regex TypeDimRegex = new(@"(\d{3,4})\s*[xX×]\s*(\d{3,4})", RegexOptions.Compiled);

    public static bool BoxesOverlap2D(BoundingBoxInfo a, BoundingBoxInfo b, double toleranceMm = 50.0)
    {
        var ox = Math.Min(a.Max.X, b.Max.X) - Math.Max(a.Min.X, b.Min.X);
        var oy = Math.Min(a.Max.Y, b.Max.Y) - Math.Max(a.Min.Y, b.Min.Y);
        return ox > toleranceMm && oy > toleranceMm;
    }

    public static bool BoxesOverlap3D(BoundingBoxInfo a, BoundingBoxInfo b, double toleranceMm = 5.0)
    {
        var ox = Math.Min(a.Max.X, b.Max.X) - Math.Max(a.Min.X, b.Min.X);
        var oy = Math.Min(a.Max.Y, b.Max.Y) - Math.Max(a.Min.Y, b.Min.Y);
        var oz = Math.Min(a.Max.Z, b.Max.Z) - Math.Max(a.Min.Z, b.Min.Z);
        return ox > toleranceMm && oy > toleranceMm && oz > toleranceMm;
    }

    public static bool IsBedroomName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return name.Contains("bed", StringComparison.OrdinalIgnoreCase)
               || name.Contains("ngủ", StringComparison.OrdinalIgnoreCase)
               || name.Contains("master", StringComparison.OrdinalIgnoreCase) && !IsWcName(name) && !name.Contains("wic", StringComparison.OrdinalIgnoreCase) && !name.Contains("balcony", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsWcName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return false;
        return name.Contains("wc", StringComparison.OrdinalIgnoreCase)
               || name.Contains("bath", StringComparison.OrdinalIgnoreCase)
               || name.Contains("toilet", StringComparison.OrdinalIgnoreCase)
               || name.Contains("vệ sinh", StringComparison.OrdinalIgnoreCase);
    }

    public static (double WidthMm, double HeightMm)? TryExtractDimensionsFromTypeName(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }
        var m = TypeDimRegex.Match(typeName);
        if (!m.Success)
        {
            return null;
        }
        if (double.TryParse(m.Groups[1].Value, out var w) && double.TryParse(m.Groups[2].Value, out var h))
        {
            return (w, h);
        }
        return null;
    }

    public static RulePackReportResult Evaluate(
        QaModelSnapshot snapshot,
        ProjectProfile profile,
        IReadOnlyList<string>? requestedRules = null,
        CustomQaThresholds? thresholds = null,
        int offset = 0,
        int limit = 100)
    {
        var cfg = thresholds ?? new CustomQaThresholds();
        var selected = new HashSet<string>(
            requestedRules is { Count: > 0 } ? requestedRules : AllDefaultRules,
            StringComparer.OrdinalIgnoreCase);

        var ruleRows = new List<RuleOutcomeRow>();
        var allIssues = new List<QaIssue>();

        // R0: Revit warnings
        if (selected.Contains("R0_warnings"))
        {
            if (cfg.RequireZeroWarnings && snapshot.WarningCount > 0)
            {
                allIssues.Add(new QaIssue(
                    "R0_warnings",
                    IssueSeverity.Major,
                    "Warnings",
                    $"Model has {snapshot.WarningCount} unresolved Revit warning(s).",
                    [],
                    "Run check_warnings to inspect exact warning messages and failing element IDs."));
                ruleRows.Add(new RuleOutcomeRow("R0_warnings", "FAIL", "Document warnings", 1, $"{snapshot.WarningCount} Revit warning(s)."));
            }
            else
            {
                ruleRows.Add(new RuleOutcomeRow("R0_warnings", "PASS", "Document warnings", 0, "0 Revit warnings."));
            }
        }

        // R1: No bedroom above WC, no WC above bedroom across 1F & 2F
        if (selected.Contains("R1_stacking"))
        {
            var r1f = snapshot.Rooms.Where(r => string.Equals(r.LevelName, "1F", StringComparison.OrdinalIgnoreCase) && r.BBoxMm is not null).ToList();
            var r2f = snapshot.Rooms.Where(r => string.Equals(r.LevelName, "2F", StringComparison.OrdinalIgnoreCase) && r.BBoxMm is not null).ToList();
            if (r1f.Count == 0 || r2f.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R1_stacking", "SKIPPED", "1F vs 2F rooms", 0, "Requires placed 1F and 2F rooms with bounding boxes."));
            }
            else
            {
                var count = 0;
                foreach (var a in r1f)
                {
                    foreach (var b in r2f)
                    {
                        if (!BoxesOverlap2D(a.BBoxMm!, b.BBoxMm!, 100.0)) continue;
                        if ((IsBedroomName(a.Name) && IsWcName(b.Name)) || (IsWcName(a.Name) && IsBedroomName(b.Name)))
                        {
                            count++;
                            allIssues.Add(new QaIssue(
                                "R1_stacking",
                                IssueSeverity.Critical,
                                "Rooms",
                                $"Vertical stacking violation: 1F '{a.Number} {a.Name}' overlaps 2F '{b.Number} {b.Name}'.",
                                [a.Id, b.Id],
                                "Align wet WCs vertically over WCs/utility spaces, never over or under bedrooms."));
                        }
                    }
                }
                ruleRows.Add(new RuleOutcomeRow("R1_stacking", count == 0 ? "PASS" : "FAIL", $"{r1f.Count} 1F vs {r2f.Count} 2F rooms", count,
                    count == 0 ? "Zero bedroom/WC vertical stacking conflicts." : $"{count} vertical stacking violation(s)."));
            }
        }

        // R2: Ceiling clear height (general >= MinCeilingClearMm; habitable/fan rooms >= FanRoomMinClearMm)
        if (selected.Contains("R2_fan_clearance"))
        {
            if (snapshot.Ceilings.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R2_fan_clearance", "SKIPPED", "Ceilings", 0, "No ceilings found in target document."));
            }
            else
            {
                var count = 0;
                foreach (var c in snapshot.Ceilings)
                {
                    var fin = profile.FindLevel(c.LevelName)?.FinishMm ?? 0.0;
                    // Exterior slab-underside soffits sit below host SSL (negative height) — skip ceiling-fan rule
                    if (c.Name.Contains("soffit", StringComparison.OrdinalIgnoreCase) || c.HeightAboveLevelMm < 0)
                    {
                        continue;
                    }
                    var clearMm = c.HeightAboveLevelMm - fin;
                    var isWc = IsWcName(c.RoomName) || IsWcName(c.Name);
                    var lvlSpec = profile.FindLevel(c.LevelName);
                    var levelHasNoFan = string.Equals(c.LevelName, "3F", StringComparison.OrdinalIgnoreCase) ||
                                        string.Equals(c.LevelName, "Tum", StringComparison.OrdinalIgnoreCase);
                    var minReq = isWc || levelHasNoFan
                        ? Math.Min(cfg.MinCeilingClearMm, lvlSpec?.ClearHeightMm ?? cfg.MinCeilingClearMm)
                        : cfg.FanRoomMinClearMm;
                    if (clearMm < minReq - 1.0)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R2_fan_clearance",
                            IssueSeverity.Major,
                            "Ceilings",
                            $"Ceiling '{c.Name}' on {c.LevelName ?? "?"} has FFL clear height {clearMm:0} mm < {minReq:0} mm{(isWc || levelHasNoFan ? " (min)" : " (ceiling fan clearance)")}.",
                            [c.Id],
                            $"Raise ceiling height-above-SSL to at least {minReq + fin:0} mm."));
                    }
                }
                ruleRows.Add(new RuleOutcomeRow("R2_fan_clearance", count == 0 ? "PASS" : "FAIL", $"{snapshot.Ceilings.Count} ceilings", count,
                    count == 0 ? $"All {snapshot.Ceilings.Count} ceilings meet clear height clearance." : $"{count} ceiling(s) below clear height minimum."));
            }
        }

        // R3: Opening head height vs level clear/structural limit
        if (selected.Contains("R3_head_vs_beam"))
        {
            if (snapshot.Openings.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R3_head_vs_beam", "SKIPPED", "Doors & Windows", 0, "No doors or windows in target document."));
            }
            else
            {
                var count = 0;
                foreach (var o in snapshot.Openings)
                {
                    if (!o.HeadHeightAboveLevelMm.HasValue) continue;
                    var lvlSpec = profile.FindLevel(o.LevelName);
                    if (lvlSpec?.ClearHeightMm is null) continue;

                    // Beam soffit sits approximately at FFL clear height + 100mm tolerance above ceiling
                    var fflHead = o.HeadHeightAboveLevelMm.Value - lvlSpec.FinishMm;
                    var maxAllowed = lvlSpec.ClearHeightMm.Value + 100.0;
                    if (fflHead > maxAllowed)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R3_head_vs_beam",
                            IssueSeverity.Major,
                            o.Category,
                            $"Opening '{o.Mark ?? o.VhKey ?? o.Id.ToString()}' on {o.LevelName} has head height {fflHead:0} mm FFL exceeding structural soffit limit ({maxAllowed:0} mm).",
                            [o.Id],
                            "Verify beam depth on this grid line and lower opening head height or type height."));
                    }
                }
                ruleRows.Add(new RuleOutcomeRow("R3_head_vs_beam", count == 0 ? "PASS" : "FAIL", $"{snapshot.Openings.Count} openings", count,
                    count == 0 ? "All opening heads sit cleanly under level beam soffit limits." : $"{count} opening(s) exceed head height limit."));
            }
        }

        // R4: Room enclosure & net area vs VH_TargetArea
        if (selected.Contains("R4_room_area"))
        {
            if (snapshot.Rooms.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R4_room_area", "SKIPPED", "Rooms", 0, "No rooms found in target document."));
            }
            else
            {
                var count = 0;
                var rm204b = snapshot.Rooms.FirstOrDefault(r =>
                    string.Equals(r.Number, "RM-204B", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(r.VhRoomId, "RM-204B", StringComparison.OrdinalIgnoreCase));

                foreach (var r in snapshot.Rooms)
                {
                    if (!r.IsPlaced)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R4_room_area",
                            IssueSeverity.Major,
                            "Rooms",
                            $"Room '{r.Number} {r.Name}' is unplaced.",
                            [r.Id],
                            "Place the room in a plan view or remove it via auto_fix('delete_unplaced_rooms').",
                            AutoFixable: true,
                            AutoFixAction: "delete_unplaced_rooms"));
                        continue;
                    }

                    if (r.AreaM2 <= 0.001)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R4_room_area",
                            IssueSeverity.Critical,
                            "Rooms",
                            $"Room '{r.Number} {r.Name}' on {r.LevelName ?? "?"} is not enclosed or redundant (area = 0 m²).",
                            [r.Id],
                            "Close room-bounding walls/separation lines or remove duplicate room tag."));
                        continue;
                    }

                    if (r.AreaM2 < cfg.MinRoomAreaM2)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R4_room_area",
                            IssueSeverity.Minor,
                            "Rooms",
                            $"Room '{r.Number} {r.Name}' area ({r.AreaM2:0.00} m²) is below minimum threshold ({cfg.MinRoomAreaM2:0.00} m²).",
                            [r.Id],
                            "Confirm whether this is a shaft/chase or unintentionally small room."));
                    }

                    if (r.TargetAreaM2 is > 0 && !CompositeRoomNumbers.Contains(r.Number))
                    {
                        var actual = r.AreaM2;
                        if (string.Equals(r.Number, "RM-204", StringComparison.OrdinalIgnoreCase) && rm204b is not null)
                        {
                            actual += rm204b.AreaM2;
                        }
                        var pct = Math.Abs(actual - r.TargetAreaM2.Value) / r.TargetAreaM2.Value * 100.0;
                        if (pct > cfg.RoomAreaTolerancePercent)
                        {
                            count++;
                            allIssues.Add(new QaIssue(
                                "R4_room_area",
                                IssueSeverity.Minor,
                                "Rooms",
                                $"Room '{r.Number} {r.Name}' net area {actual:0.00} m² differs from VH_TargetArea {r.TargetAreaM2.Value:0.00} m² by {pct:F1}% (>{cfg.RoomAreaTolerancePercent:F0}%).",
                                [r.Id],
                                "Reconcile partition placement or update VH_TargetArea from the Excel room schedule."));
                        }
                    }
                }
                var hasCritOrMajor = allIssues.Any(i => i.RuleId == "R4_room_area" && i.Severity <= IssueSeverity.Major);
                var status = count == 0 ? "PASS" : (hasCritOrMajor ? "FAIL" : "WARN");
                ruleRows.Add(new RuleOutcomeRow("R4_room_area", status, $"{snapshot.Rooms.Count} rooms", count,
                    count == 0 ? $"All {snapshot.Rooms.Count} rooms enclosed and within area tolerances." : $"{count} room issue(s)."));
            }
        }

        // R5: Structural column coverage
        if (selected.Contains("R5_column_schedule"))
        {
            if (snapshot.StructuralColumnCount == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R5_column_schedule", "SKIPPED", "Structural Columns", 0, "No structural columns in active doc or loaded links (reload STR link if inspecting ARCH)."));
            }
            else
            {
                var missingKeys = snapshot.StructuralColumnCount - snapshot.KeyedColumnCount;
                if (missingKeys > 0)
                {
                    allIssues.Add(new QaIssue(
                        "R5_column_schedule",
                        IssueSeverity.Minor,
                        "Structural Columns",
                        $"{missingKeys} of {snapshot.StructuralColumnCount} structural columns are missing VH_Key.",
                        [],
                        "Populate VH_Key on structural columns (e.g., COL-C1-1F)."));
                    ruleRows.Add(new RuleOutcomeRow("R5_column_schedule", "WARN", $"{snapshot.StructuralColumnCount} columns", 1, $"{missingKeys} column(s) missing VH_Key."));
                }
                else
                {
                    ruleRows.Add(new RuleOutcomeRow("R5_column_schedule", "PASS", $"{snapshot.StructuralColumnCount} columns", 0, $"All {snapshot.StructuralColumnCount} structural columns keyed."));
                }
            }
        }

        // R6: Vietnamese SSL level datums vs profile
        if (selected.Contains("R6_levels"))
        {
            var byName = snapshot.Levels.ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase);
            var count = 0;
            foreach (var specLvl in profile.Levels)
            {
                if (!byName.TryGetValue(specLvl.Name, out var liveLvl))
                {
                    count++;
                    allIssues.Add(new QaIssue(
                        "R6_levels",
                        IssueSeverity.Critical,
                        "Levels",
                        $"Required Vietnamese SSL level '{specLvl.Name}' ({specLvl.SslMm:0} mm) is missing.",
                        [],
                        $"Create level '{specLvl.Name}' at elevation {specLvl.SslMm:0} mm SSL."));
                }
                else if (Math.Abs(liveLvl.ElevationMm - specLvl.SslMm) > 1.0)
                {
                    count++;
                    allIssues.Add(new QaIssue(
                        "R6_levels",
                        IssueSeverity.Critical,
                        "Levels",
                        $"Level '{specLvl.Name}' elevation is {liveLvl.ElevationMm:0.0} mm, expected Vietnamese SSL {specLvl.SslMm:0.0} mm.",
                        [liveLvl.Id],
                        $"Adjust level '{specLvl.Name}' datum to {specLvl.SslMm:0} mm SSL (do not use FFL for Revit Level datum)."));
                }
            }
            ruleRows.Add(new RuleOutcomeRow("R6_levels", count == 0 ? "PASS" : "FAIL", $"{profile.Levels.Count} SSL datums", count,
                count == 0 ? "All Revit levels match Vietnamese SSL datums within 1 mm." : $"{count} SSL level mismatch(es)."));
        }

        // R7: Door/window Mark & VH_Key coverage
        if (selected.Contains("R7_tag_coverage"))
        {
            if (snapshot.Openings.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R7_tag_coverage", "SKIPPED", "Doors & Windows", 0, "No doors/windows in document."));
            }
            else
            {
                var untagged = snapshot.Openings.Where(o => string.IsNullOrWhiteSpace(o.Mark) && string.IsNullOrWhiteSpace(o.VhKey)).ToList();
                foreach (var o in untagged)
                {
                    allIssues.Add(new QaIssue(
                        "R7_tag_coverage",
                        IssueSeverity.Major,
                        o.Category,
                        $"Opening {o.Id} ('{o.TypeName}') on {o.LevelName ?? "?"} has empty Mark and VH_Key.",
                        [o.Id],
                        "Assign schedule Mark and VH_Key (e.g., DOOR-D1 / WIN-W2) via set_parameters."));
                }
                ruleRows.Add(new RuleOutcomeRow("R7_tag_coverage", untagged.Count == 0 ? "PASS" : "FAIL", $"{snapshot.Openings.Count} openings", untagged.Count,
                    untagged.Count == 0 ? $"100% of {snapshot.Openings.Count} openings carry Mark/VH_Key." : $"{untagged.Count} untagged opening(s)."));
            }
        }

        // R8: South setback (Y ≈ -8000 mm) sliding/hopper/fixed operation rule
        if (selected.Contains("R8_south_operation"))
        {
            var southWindows = snapshot.Openings
                .Where(o => o.Category == "Windows" && o.LocationMm is not null &&
                            Math.Abs(o.LocationMm.Y - cfg.SouthFacadeYMm) <= cfg.SouthFacadeToleranceMm)
                .ToList();

            if (southWindows.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R8_south_operation", "SKIPPED", "South facade windows", 0, "No windows detected near South boundary (Y ≈ -8000 mm)."));
            }
            else
            {
                var count = 0;
                foreach (var w in southWindows)
                {
                    var desc = $"{w.FamilyName} {w.TypeName}".ToLowerInvariant();
                    var compliant = AllowedSouthOperationTokens.Any(t => desc.Contains(t, StringComparison.OrdinalIgnoreCase));
                    if (!compliant)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R8_south_operation",
                            IssueSeverity.Major,
                            "Windows",
                            $"South setback window '{w.Mark ?? w.Id.ToString()}' ('{w.FamilyName}: {w.TypeName}') at Y={w.LocationMm!.Y:0} mm may not be sliding/awning/hopper/fixed.",
                            [w.Id],
                            "South 0.50 m maintenance setback prohibits outward casement swing; use Sliding, Awning/Hopper, Louver, or Fixed window family."));
                    }
                }
                ruleRows.Add(new RuleOutcomeRow("R8_south_operation", count == 0 ? "PASS" : "FAIL", $"{southWindows.Count} South windows", count,
                    count == 0 ? $"All {southWindows.Count} South facade windows comply with sliding/awning/fixed setback rule." : $"{count} South window operation violation(s)."));
            }
        }

        // R9: Unkeyed elements
        if (selected.Contains("R9_unkeyed"))
        {
            if (snapshot.UnkeyedElementCount > 0)
            {
                allIssues.Add(new QaIssue(
                    "R9_unkeyed",
                    IssueSeverity.Minor,
                    "Parameters",
                    $"{snapshot.UnkeyedElementCount} model element(s) are missing VH_Key ({snapshot.KeyedElementCount} keyed).",
                    snapshot.SampleUnkeyedIds.Take(25).ToList(),
                    "Run auto_fix('populate_missing_vh_keys', dryRun=true) or check_required_params(requiredParameters=['VH_Key']) to inspect.",
                    AutoFixable: true,
                    AutoFixAction: "populate_missing_vh_keys"));
                ruleRows.Add(new RuleOutcomeRow("R9_unkeyed", "WARN", $"{snapshot.KeyedElementCount} keyed / {snapshot.UnkeyedElementCount} unkeyed", 1,
                    $"{snapshot.UnkeyedElementCount} unkeyed element(s)."));
            }
            else
            {
                ruleRows.Add(new RuleOutcomeRow("R9_unkeyed", "PASS", $"{snapshot.KeyedElementCount} elements", 0, "100% of tracked model elements carry VH_Key."));
            }
        }

        // R10: Egress travel distance (straight-line approximation from room center to nearest exit door on same level)
        if (selected.Contains("R10_egress_distance"))
        {
            var exitDoors = snapshot.Openings
                .Where(o => o.Category == "Doors" && o.LocationMm is not null &&
                            ((o.FamilyName?.Contains("Exterior", StringComparison.OrdinalIgnoreCase) ?? false) ||
                             (o.FamilyName?.Contains("Double-Glass", StringComparison.OrdinalIgnoreCase) ?? false) ||
                             string.Equals(o.Mark, "D1", StringComparison.OrdinalIgnoreCase)))
                .ToList();

            var rooms1F = snapshot.Rooms.Where(r => string.Equals(r.LevelName, "1F", StringComparison.OrdinalIgnoreCase) && r.BBoxMm is not null && r.IsPlaced).ToList();
            if (exitDoors.Count == 0 || rooms1F.Count == 0)
            {
                ruleRows.Add(new RuleOutcomeRow("R10_egress_distance", "SKIPPED", "1F egress", 0, "No 1F rooms or exterior exit door detected."));
            }
            else
            {
                var count = 0;
                foreach (var r in rooms1F)
                {
                    var cx = (r.BBoxMm!.Min.X + r.BBoxMm.Max.X) * 0.5;
                    var cy = (r.BBoxMm.Min.Y + r.BBoxMm.Max.Y) * 0.5;
                    var minDist = exitDoors.Min(d => double.Hypot(d.LocationMm!.X - cx, d.LocationMm.Y - cy));
                    if (minDist > cfg.MaxEgressDistanceMm)
                    {
                        count++;
                        allIssues.Add(new QaIssue(
                            "R10_egress_distance",
                            IssueSeverity.Major,
                            "Egress",
                            $"Room '{r.Number} {r.Name}' straight-line distance to nearest exit door is {minDist:0} mm (> {cfg.MaxEgressDistanceMm:0} mm limit).",
                            [r.Id],
                            "Verify actual walking egress path length against residential code."));
                    }
                }
                ruleRows.Add(new RuleOutcomeRow("R10_egress_distance", count == 0 ? "PASS" : "FAIL", $"{rooms1F.Count} 1F rooms vs {exitDoors.Count} exit(s)", count,
                    count == 0 ? $"All {rooms1F.Count} 1F rooms within {cfg.MaxEgressDistanceMm:0} mm of an exit door." : $"{count} room(s) exceed egress threshold."));
            }
        }

        // Prioritize: Critical -> Major -> Minor -> Info
        var prioritized = allIssues
            .OrderBy(i => (int)i.Severity)
            .ThenBy(i => i.RuleId, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var crit = prioritized.Count(i => i.Severity == IssueSeverity.Critical);
        var maj = prioritized.Count(i => i.Severity == IssueSeverity.Major);
        var min = prioritized.Count(i => i.Severity == IssueSeverity.Minor);
        var info = prioritized.Count(i => i.Severity == IssueSeverity.Info);

        var overall = crit > 0 || maj > 0 ? "FAIL" : (min > 0 ? "WARN" : "PASS");
        var (paged, page) = Pagination.Slice(prioritized, offset, limit);

        return new RulePackReportResult(
            snapshot.DocumentTitle,
            overall,
            crit,
            maj,
            min,
            info,
            prioritized.Count,
            ruleRows,
            paged,
            page);
    }

    public static (string MarkdownPath, string JsonPath) WriteReportFiles(
        RulePackReportResult report,
        string? outputDirectory = null,
        string? baseName = null)
    {
        var dir = !string.IsNullOrWhiteSpace(outputDirectory)
            ? outputDirectory.Trim()
            : Path.Combine(PipeLocations.GetBaseDataDirectory(), "reports");
        Directory.CreateDirectory(dir);

        var stem = string.IsNullOrWhiteSpace(baseName)
            ? $"qa_{Phase1Helpers.SanitizeFileName(report.DocumentTitle)}_{DateTime.Now:yyyyMMdd_HHmmss}"
            : Phase1Helpers.SanitizeFileName(baseName);

        var mdPath = Path.Combine(dir, stem + ".md");
        var jsonPath = Path.Combine(dir, stem + ".json");

        var sb = new StringBuilder();
        sb.AppendLine($"# BIM QA Report — {report.DocumentTitle}");
        sb.AppendLine();
        sb.AppendLine($"- **Generated:** `{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}`");
        sb.AppendLine($"- **Overall Status:** **{report.OverallStatus}**");
        sb.AppendLine($"- **Issue Counts:** Critical: `{report.CriticalCount}` | Major: `{report.MajorCount}` | Minor: `{report.MinorCount}` | Info: `{report.InfoCount}`");
        sb.AppendLine();
        sb.AppendLine("## Rule Summary");
        sb.AppendLine("| Rule | Status | Scope | Issues | Notes |");
        sb.AppendLine("|---|---|---|---:|---|");
        foreach (var r in report.Rules)
        {
            sb.AppendLine($"| `{r.RuleId}` | **{r.Status}** | {r.Scope} | {r.IssueCount} | {r.Summary} |");
        }

        if (report.PrioritizedIssues.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Prioritized Issues");
            sb.AppendLine("| Severity | Rule | Category | Element IDs | Issue | Suggested Fix |");
            sb.AppendLine("|---|---|---|---|---|---|");
            foreach (var i in report.PrioritizedIssues)
            {
                var ids = i.ElementIds.Count == 0
                    ? "—"
                    : string.Join(", ", i.ElementIds.Take(8)) + (i.ElementIds.Count > 8 ? $" (+{i.ElementIds.Count - 8})" : "");
                sb.AppendLine($"| **{i.Severity}** | `{i.RuleId}` | {i.Category} | `{ids}` | {i.Message} | {i.SuggestedFix ?? "—"} |");
            }
        }

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.WriteAllText(mdPath, sb.ToString(), utf8NoBom);
        File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, VibeJson.IndentedOptions), utf8NoBom);
        return (mdPath, jsonPath);
    }
}
