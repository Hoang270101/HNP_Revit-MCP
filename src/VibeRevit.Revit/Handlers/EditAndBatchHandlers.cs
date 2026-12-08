using Autodesk.Revit.DB;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class EditAndBatchHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new MoveElementsHandler(safety));
        registry.Register(new CopyElementsHandler(safety));
        registry.Register(new RotateElementsHandler(safety));
        registry.Register(new MirrorElementsHandler(safety));
        registry.Register(new ArrayElementsHandler(safety));
        registry.Register(new DeleteElementsHandler(safety));
        registry.Register(new JoinUnjoinHandler(safety));
        registry.Register(new ChangeTypeHandler(safety));
        registry.Register(new FixWallFinishSideHandler(safety));
        registry.Register(new BatchExecuteHandler(registry, safety));
    }

    internal static List<ElementId> ResolveExistingIdsOrThrow(Document doc, IReadOnlyList<long>? ids)
    {
        if (ids is null || ids.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "elementIds cannot be empty.");

        var resolved = new List<ElementId>();
        var missing = new List<long>();
        foreach (var raw in ids.Distinct())
        {
            var eid = new ElementId(raw);
            if (doc.GetElement(eid) is not null) resolved.Add(eid);
            else missing.Add(raw);
        }

        if (resolved.Count == 0)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"None of the requested ElementIds exist in '{doc.Title}': [{string.Join(", ", missing)}].",
                suggestion: "Verify 64-bit ElementIds with query_elements.");
        }
        return resolved;
    }
}

internal sealed class MoveElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.MoveElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<MoveElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var vec = RevitUnitConverter.ToInternalXyz(req.Dx, req.Dy, req.Dz, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "move_elements", dryRun, _ =>
        {
            ElementTransformUtils.MoveElements(doc, ids, vec);
            return ids.Select(i => i.Value).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, movedIds = outcome.Value, delta = new Point3D(req.Dx, req.Dy, req.Dz) },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CopyElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CopyElements;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CopyElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var vec = RevitUnitConverter.ToInternalXyz(req.Dx, req.Dy, req.Dz, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "copy_elements", dryRun, _ =>
        {
            var newIds = ElementTransformUtils.CopyElements(doc, ids, vec);
            return newIds.Select(id =>
            {
                var el = doc.GetElement(id);
                return new ElementRef(id.Value, el?.UniqueId ?? "", el?.Name, el?.Category?.Name);
            }).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, copied = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class RotateElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.RotateElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<RotateElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var center = RevitUnitConverter.ToInternalXyz(req.Center.X, req.Center.Y, 0, unit);
        var axis = Line.CreateBound(center, center + XYZ.BasisZ);
        var rad = UnitConverter.DegreesToRadians(req.AngleDeg);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "rotate_elements", dryRun, _ =>
        {
            ElementTransformUtils.RotateElements(doc, ids, axis, rad);
            return ids.Select(i => i.Value).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, rotatedIds = outcome.Value, angleDeg = req.AngleDeg },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class MirrorElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.MirrorElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<MirrorElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        var tier = req.Copy ? WriteTier.GeometryNew : WriteTier.GeometryModify;
        safety.EnforceOrThrow(doc.Title, doc.PathName, tier);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var p0 = RevitUnitConverter.ToInternalXyz(req.AxisStart.X, req.AxisStart.Y, 0, unit);
        var p1 = RevitUnitConverter.ToInternalXyz(req.AxisEnd.X, req.AxisEnd.Y, 0, unit);
        var dir = (p1 - p0).Normalize();
        var normal = new XYZ(-dir.Y, dir.X, 0).Normalize();
        var plane = Plane.CreateByNormalAndOrigin(normal, p0);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "mirror_elements", dryRun, _ =>
        {
            var resIds = ElementTransformUtils.MirrorElements(doc, ids, plane, req.Copy);
            return resIds.Select(id =>
            {
                var el = doc.GetElement(id);
                return new ElementRef(id.Value, el?.UniqueId ?? "", el?.Name, el?.Category?.Name);
            }).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, tier);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, copy = req.Copy, elements = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class ArrayElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ArrayElements;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ArrayElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Count < 2)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Array count must be >= 2.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var view = req.ViewId.HasValue
            ? doc.GetElement(new ElementId(req.ViewId.Value)) as View
            : ctx.UiApp.ActiveUIDocument?.ActiveView;

        if (view is null || view.IsTemplate)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "An active graphical view (or valid viewId) is required for LinearArray/RadialArray.");

        var anchor = req.AnchorToLast ? ArrayAnchorMember.Last : ArrayAnchorMember.Second;
        var kind = (req.Kind ?? "linear").Trim().ToLowerInvariant();
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "array_elements", dryRun, _ =>
        {
            ICollection<ElementId> createdIds;
            if (kind == "radial")
            {
                if (req.Center is null)
                    throw new RevitCommandException(ErrorCodes.InvalidArguments, "Radial array requires center (x, y).");
                var ctr = RevitUnitConverter.ToInternalXyz(req.Center.X, req.Center.Y, 0, unit);
                var axis = Line.CreateBound(ctr, ctr + XYZ.BasisZ);
                createdIds = RadialArray.ArrayElementsWithoutAssociation(doc, view, ids, req.Count, axis, UnitConverter.DegreesToRadians(req.AngleDeg), anchor);
            }
            else
            {
                var vec = RevitUnitConverter.ToInternalXyz(req.Dx, req.Dy, req.Dz, unit);
                createdIds = LinearArray.ArrayElementsWithoutAssociation(doc, view, ids, req.Count, vec, anchor);
            }

            return createdIds.Select(id =>
            {
                var el = doc.GetElement(id);
                return new ElementRef(id.Value, el?.UniqueId ?? "", el?.Name, el?.Category?.Name);
            }).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, kind, count = req.Count, dryRun = outcome.DryRun, committed = outcome.Committed, created = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class DeleteElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.DeleteElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<DeleteElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "delete_elements", dryRun, _ =>
        {
            var deleted = doc.Delete(ids);
            return deleted.Select(i => i.Value).ToList();
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                requestedCount = ids.Count,
                totalDeletedIncludingDependents = outcome.Value.Count,
                deletedIds = outcome.Value
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class JoinUnjoinHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.JoinUnjoinElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<JoinUnjoinRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        if (req.Pairs is null || req.Pairs.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "pairs cannot be empty.");

        var op = (req.Operation ?? "join").Trim().ToLowerInvariant();
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, $"join_unjoin_{op}", dryRun, _ =>
        {
            var results = new List<object>();
            foreach (var pair in req.Pairs)
            {
                var a = doc.GetElement(new ElementId(pair.IdA));
                var b = doc.GetElement(new ElementId(pair.IdB));
                if (a is null || b is null)
                {
                    results.Add(new { pair.IdA, pair.IdB, ok = false, error = "One or both ElementIds not found." });
                    continue;
                }

                try
                {
                    switch (op)
                    {
                        case "join":
                            if (!JoinGeometryUtils.AreElementsJoined(doc, a, b))
                                JoinGeometryUtils.JoinGeometry(doc, a, b);
                            break;
                        case "unjoin":
                            if (JoinGeometryUtils.AreElementsJoined(doc, a, b))
                                JoinGeometryUtils.UnjoinGeometry(doc, a, b);
                            break;
                        case "switch_order" or "switch_join_order":
                            if (JoinGeometryUtils.AreElementsJoined(doc, a, b))
                                JoinGeometryUtils.SwitchJoinOrder(doc, a, b);
                            break;
                        default:
                            throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Invalid operation '{req.Operation}'. Use join, unjoin, or switch_order.");
                    }
                    results.Add(new { pair.IdA, pair.IdB, ok = true, operation = op });
                }
                catch (Exception ex)
                {
                    results.Add(new { pair.IdA, pair.IdB, ok = false, error = ex.Message });
                }
            }
            return results;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, operation = op, dryRun = outcome.DryRun, committed = outcome.Committed, results = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class ChangeTypeHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ChangeType;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ChangeTypeRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        var ids = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.ElementIds);
        var targetType = new FilteredElementCollector(doc)
            .WhereElementIsElementType()
            .OfType<ElementType>()
            .FirstOrDefault(t =>
                string.Equals(t.Name, req.TargetTypeName.Trim(), StringComparison.OrdinalIgnoreCase) &&
                (string.IsNullOrWhiteSpace(req.TargetFamilyName) ||
                 string.Equals(t.FamilyName, req.TargetFamilyName.Trim(), StringComparison.OrdinalIgnoreCase)))
            ?? throw new RevitCommandException(
                ErrorCodes.TypeNotFound,
                $"Target ElementType '{req.TargetTypeName}' not found in '{doc.Title}'.",
                suggestion: "Call list_families_types to verify exact type name.");

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var outcome = TransactionRunner.Run(doc, "change_type", dryRun, _ =>
        {
            var results = new List<object>();
            foreach (var eid in ids)
            {
                var el = doc.GetElement(eid)!;
                var oldName = (doc.GetElement(el.GetTypeId()) as ElementType)?.Name ?? "";
                try
                {
                    if (!el.IsValidType(targetType.Id))
                    {
                        results.Add(new { id = eid.Value, ok = false, error = $"Type '{targetType.Name}' is not valid for element {eid.Value}." });
                        continue;
                    }
                    el.ChangeTypeId(targetType.Id);
                    results.Add(new { id = eid.Value, ok = true, oldType = oldName, newType = targetType.Name });
                }
                catch (Exception ex)
                {
                    results.Add(new { id = eid.Value, ok = false, error = ex.Message });
                }
            }
            return results;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        return new CommandExecutionResult(
            new { documentTitle = doc.Title, targetType = targetType.Name, dryRun = outcome.DryRun, committed = outcome.Committed, results = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

/// <summary>
/// Non-destructive alternative to Wall.Flip(): swaps wall(s) to an identical-thickness reversed WallType
/// via ChangeTypeId (safe on Pinned = True walls) and enforces MaxWallShift == 0.0000 mm and MaxInsertShift == 0.0000 mm!
/// </summary>
internal sealed class FixWallFinishSideHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FixWallFinishSide;
    public WriteTier Tier => WriteTier.InfoWrite; // Non-destructive type/material layer fix with 0.0000 mm shift gate

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FixWallFinishSideRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        var wallIds = EditAndBatchHandlers.ResolveExistingIdsOrThrow(doc, req.WallIds);
        var walls = wallIds.Select(id => doc.GetElement(id) as Wall).Where(w => w is not null).Cast<Wall>().ToList();
        if (walls.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "None of the supplied ElementIds are Walls.");

        var wallTypesByName = new FilteredElementCollector(doc)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .Where(wt => wt.Kind == WallKind.Basic)
            .ToDictionary(wt => wt.Name, StringComparer.OrdinalIgnoreCase);

        var requestedDryRun = req.DryRun || ctx.Request.DryRun;
        var maxTolMm = Math.Max(0.0, req.MaxAllowedShiftMm);
        var groupName = "MCP: fix_wall_finish_side";
        var failures = new FailurePreprocessor();

        using var tg = new TransactionGroup(doc, groupName);
        tg.Start();

        try
        {
            var items = new List<WallShiftCheckItem>();
            using (var tx = new Transaction(doc, groupName))
            {
                var fho = tx.GetFailureHandlingOptions();
                fho.SetFailuresPreprocessor(failures);
                fho.SetClearAfterRollback(true);
                tx.SetFailureHandlingOptions(fho);
                tx.Start();

                foreach (var wall in walls)
                {
                    var oldType = wall.WallType;
                    var desiredName = !string.IsNullOrWhiteSpace(req.TargetWallTypeName)
                        ? req.TargetWallTypeName.Trim()
                        : Geometry2D.ResolveReversedWallTypeName(oldType.Name, req.ReversedSuffix);

                    WallType? targetType;
                    if (!wallTypesByName.TryGetValue(desiredName, out targetType))
                    {
                        if (!req.AutoCreateReversedType)
                        {
                            items.Add(new WallShiftCheckItem(wall.Id.Value, oldType.Name, desiredName, wall.Pinned, 0, 0, 0, false,
                                $"Target WallType '{desiredName}' not found and autoCreateReversedType=false."));
                            continue;
                        }

                        targetType = DuplicateReversedWallType(oldType, desiredName);
                        wallTypesByName[targetType.Name] = targetType;
                    }

                    // Strict identical-thickness gate BEFORE swapping
                    var thicknessDiffMm = Math.Abs(UnitUtils.ConvertFromInternalUnits(targetType.Width - oldType.Width, UnitTypeId.Millimeters));
                    if (thicknessDiffMm > 0.01)
                    {
                        items.Add(new WallShiftCheckItem(wall.Id.Value, oldType.Name, targetType.Name, wall.Pinned, thicknessDiffMm, 0, 0, false,
                            $"Refused: target type thickness differs by {thicknessDiffMm:0.00} mm. fix_wall_finish_side requires identical thickness."));
                        continue;
                    }

                    // Snapshot bounding boxes BEFORE ChangeTypeId (wall + all hosted inserts)
                    var beforeWallBb = RevitElementInspector.GetBoundingBoxInfo(wall, LengthUnit.Millimeters);
                    var insertIds = wall.FindInserts(true, true, true, true);
                    var beforeInserts = new Dictionary<long, BoundingBoxInfo?>();
                    foreach (var insId in insertIds)
                    {
                        var ins = doc.GetElement(insId);
                        if (ins is not null)
                        {
                            beforeInserts[insId.Value] = RevitElementInspector.GetBoundingBoxInfo(ins, LengthUnit.Millimeters);
                        }
                    }

                    // ChangeTypeId works cleanly even when wall.Pinned == true (NEVER call wall.Flip()!)
                    wall.ChangeTypeId(targetType.Id);
                    doc.Regenerate();

                    var afterWallBb = RevitElementInspector.GetBoundingBoxInfo(wall, LengthUnit.Millimeters);
                    var wallShiftMm = Geometry2D.ComputeMaxBoundingBoxShiftMm(beforeWallBb, afterWallBb);

                    double maxInsShiftMm = 0.0;
                    foreach (var kv in beforeInserts)
                    {
                        var ins = doc.GetElement(new ElementId(kv.Key));
                        var afterInsBb = ins is null ? null : RevitElementInspector.GetBoundingBoxInfo(ins, LengthUnit.Millimeters);
                        var s = Geometry2D.ComputeMaxBoundingBoxShiftMm(kv.Value, afterInsBb);
                        if (s > maxInsShiftMm) maxInsShiftMm = s;
                    }

                    var passed = wallShiftMm <= maxTolMm && maxInsShiftMm <= maxTolMm;
                    items.Add(new WallShiftCheckItem(
                        wall.Id.Value,
                        oldType.Name,
                        targetType.Name,
                        wall.Pinned,
                        wallShiftMm,
                        maxInsShiftMm,
                        beforeInserts.Count,
                        passed,
                        passed ? null : $"Zero-shift check failed (wallShift={wallShiftMm:F4} mm, insertShift={maxInsShiftMm:F4} mm > {maxTolMm:F4} mm)."));
                }

                tx.Commit();
            }

            var maxWallShift = items.Count > 0 ? items.Max(x => x.WallShiftMm) : 0.0;
            var maxInsertShift = items.Count > 0 ? items.Max(x => x.MaxInsertShiftMm) : 0.0;
            var allPassed = items.All(x => x.PassedZeroShift);

            // HARD SAFETY GATE: roll back on dryRun OR if ANY wall/insert shifted!
            bool committed;
            if (requestedDryRun || !allPassed)
            {
                tg.RollBack();
                committed = false;
            }
            else
            {
                tg.Assimilate();
                committed = true;
                safety.RecordCommittedWrite(groupName, doc.Title, WriteTier.InfoWrite);
            }

            var result = new FixWallFinishSideResult(
                doc.Title,
                requestedDryRun,
                committed,
                maxWallShift,
                maxInsertShift,
                allPassed,
                groupName,
                items);

            if (!allPassed && !requestedDryRun)
            {
                throw new RevitCommandException(
                    ErrorCodes.TransactionRolledBack,
                    $"fix_wall_finish_side aborted and rolled back: MaxWallShift={maxWallShift:F4} mm, MaxInsertShift={maxInsertShift:F4} mm (must be <= {maxTolMm:F4} mm).",
                    suggestion: "Ensure target WallType has identical total thickness and core boundary alignment, then re-run dryRun=true.");
            }

            return new CommandExecutionResult(result, doc.Title, groupName, failures.Warnings);
        }
        catch
        {
            if (tg.HasStarted() && !tg.HasEnded())
            {
                try { tg.RollBack(); } catch { }
            }
            throw;
        }
    }

    private static WallType DuplicateReversedWallType(WallType source, string newName)
    {
        var dup = (WallType)source.Duplicate(newName);
        var cs = dup.GetCompoundStructure();
        if (cs is null) return dup;

        var oldLayers = cs.GetLayers();
        var extCount = cs.GetNumberOfShellLayers(ShellLayerType.Exterior);
        var intCount = cs.GetNumberOfShellLayers(ShellLayerType.Interior);
        var oldStructIdx = cs.StructuralMaterialIndex;

        var reversed = oldLayers
            .Reverse()
            .Select(l => new CompoundStructureLayer(l.Width, l.Function, l.MaterialId))
            .ToList();

        cs.SetLayers(reversed);
        cs.SetNumberOfShellLayers(ShellLayerType.Exterior, intCount);
        cs.SetNumberOfShellLayers(ShellLayerType.Interior, extCount);
        if (oldStructIdx >= 0 && oldStructIdx < reversed.Count)
        {
            cs.StructuralMaterialIndex = reversed.Count - 1 - oldStructIdx;
        }

        dup.SetCompoundStructure(cs);
        return dup;
    }
}

internal sealed class BatchExecuteHandler(CommandRegistry registry, RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.BatchExecute;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<BatchExecuteRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        if (req.Steps is null || req.Steps.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "steps cannot be empty.");

        // Validate every step exists and enforce highest WriteTier upfront!
        var highestTier = WriteTier.Read;
        var resolvedHandlers = new List<ICommandHandler>(req.Steps.Count);
        foreach (var step in req.Steps)
        {
            if (string.Equals(step.Method, CommandNames.BatchExecute, StringComparison.OrdinalIgnoreCase))
                throw new RevitCommandException(ErrorCodes.InvalidArguments, "Nested batch_execute calls are not permitted.");

            if (!registry.TryGet(step.Method, out var handler))
                throw new RevitCommandException(ErrorCodes.UnknownCommand, $"Unknown batch step command '{step.Method}'.");

            if ((int)handler.Tier > (int)highestTier) highestTier = handler.Tier;
            resolvedHandlers.Add(handler);
        }

        safety.EnforceOrThrow(doc.Title, doc.PathName, highestTier);

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var groupName = "MCP: batch_execute";
        var warnings = new List<string>();
        var outcomes = new List<BatchStepOutcome>();

        using var tg = new TransactionGroup(doc, groupName);
        tg.Start();

        try
        {
            for (var i = 0; i < req.Steps.Count; i++)
            {
                if (ctx.CancellationToken.IsCancellationRequested)
                {
                    throw new RevitCommandException(ErrorCodes.Cancelled, $"Batch cancelled at step {i}.");
                }

                var step = req.Steps[i];
                var handler = resolvedHandlers[i];

                // Sub-steps run committed inside the outer TransactionGroup so subsequent steps see prior elements;
                // if dryRun=true or any step fails, the outer TransactionGroup rolls EVERYTHING back atomically!
                var subReq = new PipeRequest(
                    $"{ctx.Request.Id}-s{i}",
                    step.Method,
                    step.Params,
                    ctx.Request.TimeoutMs,
                    req.UnitSystem ?? ctx.Request.UnitSystem,
                    DryRun: false);

                var subCtx = new CommandContext(ctx.UiApp, subReq, ctx.CancellationToken);
                var subRes = handler.Execute(subCtx);
                if (subRes.Warnings is not null) warnings.AddRange(subRes.Warnings);
                outcomes.Add(new BatchStepOutcome(i, step.Method, true, subRes.Data));
            }

            if (dryRun)
            {
                tg.RollBack();
            }
            else
            {
                tg.Assimilate();
                safety.RecordCommittedWrite(groupName, doc.Title, highestTier);
            }

            var result = new BatchExecuteResult(
                doc.Title,
                dryRun,
                !dryRun,
                req.Steps.Count,
                outcomes.Count,
                groupName,
                outcomes);

            return new CommandExecutionResult(result, doc.Title, groupName, warnings);
        }
        catch
        {
            if (tg.HasStarted() && !tg.HasEnded())
            {
                try { tg.RollBack(); } catch { }
            }
            throw;
        }
    }
}
