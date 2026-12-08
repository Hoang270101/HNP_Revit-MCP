using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class ShellModellingHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new CreateLevelsHandler(safety));
        registry.Register(new CreateGridsHandler(safety));
        registry.Register(new CreateWallsHandler(safety));
        registry.Register(new CreateFloorsHandler(safety));
        registry.Register(new CreateCeilingsHandler(safety));
        registry.Register(new CreateRoofHandler(safety));
        registry.Register(new CreateStairHandler(safety));
        registry.Register(new CreateRailingHandler(safety));
        registry.Register(new CreateOpeningHandler(safety));
    }
}

internal sealed class CreateLevelsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateLevels;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateLevelsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Levels is null || req.Levels.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "levels cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var existingByName = new FilteredElementCollector(doc).OfClass(typeof(Level)).Cast<Level>()
            .ToDictionary(l => l.Name, StringComparer.OrdinalIgnoreCase);

        var floorPlanType = new FilteredElementCollector(doc).OfClass(typeof(ViewFamilyType)).Cast<ViewFamilyType>()
            .FirstOrDefault(v => v.ViewFamily == ViewFamily.FloorPlan);

        var outcome = TransactionRunner.Run(doc, "create_levels", dryRun, _ =>
        {
            var created = new List<object>();
            foreach (var spec in req.Levels)
            {
                var elevFt = RevitUnitConverter.ToInternalFeet(spec.Elevation, unit);
                Level lvl;
                string action;
                if (existingByName.TryGetValue(spec.Name.Trim(), out var existing))
                {
                    existing.Elevation = elevFt;
                    lvl = existing;
                    action = "updated";
                }
                else
                {
                    lvl = Level.Create(doc, elevFt);
                    lvl.Name = spec.Name.Trim();
                    existingByName[lvl.Name] = lvl;
                    action = "created";

                    if (spec.CreatePlanView && floorPlanType is not null)
                    {
                        ViewPlan.Create(doc, floorPlanType.Id, lvl.Id);
                    }
                }

                ModellingHelpers.TrySetMetadata(lvl, spec.VhKey);
                created.Add(new { id = lvl.Id.Value, uniqueId = lvl.UniqueId, name = lvl.Name, elevation = spec.Elevation, action });
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, levels = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateGridsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateGrids;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateGridsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Grids is null || req.Grids.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "grids cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_grids", dryRun, _ =>
        {
            var created = new List<ElementRef>();
            foreach (var spec in req.Grids)
            {
                var p0 = RevitUnitConverter.ToInternalXyz(spec.Start.X, spec.Start.Y, 0, unit);
                var p1 = RevitUnitConverter.ToInternalXyz(spec.End.X, spec.End.Y, 0, unit);
                Grid grid;
                if (spec.ArcMidPoint is not null)
                {
                    var pm = RevitUnitConverter.ToInternalXyz(spec.ArcMidPoint.X, spec.ArcMidPoint.Y, 0, unit);
                    grid = Grid.Create(doc, Arc.Create(p0, p1, pm));
                }
                else
                {
                    grid = Grid.Create(doc, Line.CreateBound(p0, p1));
                }

                if (!string.IsNullOrWhiteSpace(spec.Name))
                {
                    grid.Name = spec.Name.Trim();
                }
                created.Add(new ElementRef(grid.Id.Value, grid.UniqueId, grid.Name, "Grids"));
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, grids = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateWallsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateWalls;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateWallsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var baseLevel = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        Level? topLevel = string.IsNullOrWhiteSpace(req.TopLevel) ? null : ModellingHelpers.ResolveLevelOrThrow(doc, req.TopLevel);

        var segments = new List<WallSegmentSpec>();
        if (req.Segments is { Count: > 0 })
        {
            segments.AddRange(req.Segments);
        }
        else if (req.Polyline is { Count: >= 2 })
        {
            var expanded = Geometry2D.ExpandPolyline(req.Polyline, req.ClosedPolyline);
            var idx = 0;
            foreach (var (s, e) in expanded)
            {
                idx++;
                var key = string.IsNullOrWhiteSpace(req.VhKeyPrefix) ? null : $"{req.VhKeyPrefix}-{idx:00}";
                segments.Add(new WallSegmentSpec(s, e, VhKey: key));
            }
        }
        else
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Provide either segments[] or polyline[] (at least 2 points).");
        }

        var defaultWallType = ModellingHelpers.ResolveElementTypeOrThrow<WallType>(
            doc, req.WallType, ElementTypeGroup.WallType, wt => wt.Kind == WallKind.Basic);

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var outcome = TransactionRunner.Run(doc, "create_walls", dryRun, _ =>
        {
            var refs = new List<ElementRef>();
            foreach (var seg in segments)
            {
                var wt = string.IsNullOrWhiteSpace(seg.WallType)
                    ? defaultWallType
                    : ModellingHelpers.ResolveElementTypeOrThrow<WallType>(doc, seg.WallType, ElementTypeGroup.WallType, w => w.Kind == WallKind.Basic);

                var effOffset = ModellingHelpers.ApplyFflOffset(safety, baseLevel.Name, seg.BaseOffset ?? req.BaseOffset, req.UseFflBase, unit);
                var p0 = RevitUnitConverter.ToInternalXyz(seg.Start.X, seg.Start.Y, 0, unit);
                var p1 = RevitUnitConverter.ToInternalXyz(seg.End.X, seg.End.Y, 0, unit);
                var line = Line.CreateBound(p0, p1);
                var heightFt = RevitUnitConverter.ToInternalFeet(seg.Height ?? req.Height, unit);
                var offsetFt = RevitUnitConverter.ToInternalFeet(effOffset, unit);

                var wall = Wall.Create(doc, line, wt.Id, baseLevel.Id, heightFt, offsetFt, flip: false, structural: seg.Structural ?? req.Structural);

                if (topLevel is not null)
                {
                    var topParam = wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE);
                    if (topParam is not null && !topParam.IsReadOnly) topParam.Set(topLevel.Id);
                }

                var locStr = seg.LocationLine ?? req.LocationLine;
                if (!string.IsNullOrWhiteSpace(locStr) && Enum.TryParse<WallLocationLine>(locStr.Trim(), true, out var locEnum))
                {
                    var lp = wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM);
                    if (lp is not null && !lp.IsReadOnly) lp.Set((int)locEnum);
                }

                ModellingHelpers.TrySetMetadata(wall, seg.VhKey);
                refs.Add(new ElementRef(wall.Id.Value, wall.UniqueId, wt.Name, "Walls"));
            }
            return refs;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, walls = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateFloorsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateFloors;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateFloorsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var floorType = ModellingHelpers.ResolveElementTypeOrThrow<FloorType>(doc, req.FloorType, ElementTypeGroup.FloorType);

        var loops = new List<CurveLoop> { ModellingHelpers.BuildClosedCurveLoop(req.Boundary, 0.0, unit) };
        if (req.Openings is { Count: > 0 })
        {
            foreach (var hole in req.Openings)
            {
                loops.Add(ModellingHelpers.BuildClosedCurveLoop(hole, 0.0, unit));
            }
        }

        var effOffset = ModellingHelpers.ApplyFflOffset(safety, level.Name, req.HeightOffset, req.UseFflBase, unit);
        var offsetFt = RevitUnitConverter.ToInternalFeet(effOffset, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_floors", dryRun, _ =>
        {
            Floor floor;
            if (req.SlopeStart is not null && req.SlopeEnd is not null && req.SlopeAngleDeg.HasValue)
            {
                var sp0 = RevitUnitConverter.ToInternalXyz(req.SlopeStart.X, req.SlopeStart.Y, 0, unit);
                var sp1 = RevitUnitConverter.ToInternalXyz(req.SlopeEnd.X, req.SlopeEnd.Y, 0, unit);
                var slopeArrow = Line.CreateBound(sp0, sp1);
                var slopeTan = Math.Tan(UnitConverter.DegreesToRadians(req.SlopeAngleDeg.Value));
                floor = Floor.Create(doc, loops, floorType.Id, level.Id, req.Structural, slopeArrow, slopeTan);
            }
            else
            {
                floor = Floor.Create(doc, loops, floorType.Id, level.Id);
                if (req.Structural)
                {
                    var sp = floor.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
                    if (sp is not null && !sp.IsReadOnly) sp.Set(1);
                }
            }

            if (Math.Abs(offsetFt) > 1e-6)
            {
                var hp = floor.get_Parameter(BuiltInParameter.FLOOR_HEIGHTABOVELEVEL_PARAM);
                if (hp is not null && !hp.IsReadOnly) hp.Set(offsetFt);
            }

            ModellingHelpers.TrySetMetadata(floor, req.VhKey);
            return new { floor.Id, floor.UniqueId, floor.Name };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", floorType.Name, "Floors"),
                levelName = level.Name,
                heightOffset = effOffset,
                openingCount = req.Openings?.Count ?? 0
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateCeilingsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateCeilings;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateCeilingsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var ceilingType = ModellingHelpers.ResolveElementTypeOrThrow<CeilingType>(doc, req.CeilingType, ElementTypeGroup.CeilingType);

        var loops = new List<CurveLoop> { ModellingHelpers.BuildClosedCurveLoop(req.Boundary, 0.0, unit) };
        if (req.Openings is { Count: > 0 })
        {
            foreach (var hole in req.Openings)
            {
                loops.Add(ModellingHelpers.BuildClosedCurveLoop(hole, 0.0, unit));
            }
        }

        var effHeight = ModellingHelpers.ApplyFflOffset(safety, level.Name, req.HeightAboveLevel, req.UseFflBase, unit);
        var heightFt = RevitUnitConverter.ToInternalFeet(effHeight, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_ceilings", dryRun, _ =>
        {
            var ceiling = Ceiling.Create(doc, loops, ceilingType.Id, level.Id);
            var hp = ceiling.get_Parameter(BuiltInParameter.CEILING_HEIGHTABOVELEVEL_PARAM);
            if (hp is not null && !hp.IsReadOnly) hp.Set(heightFt);
            ModellingHelpers.TrySetMetadata(ceiling, req.VhKey);
            return new { ceiling.Id, ceiling.UniqueId };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", ceilingType.Name, "Ceilings"),
                levelName = level.Name,
                heightAboveSsl = effHeight
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateRoofHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateRoof;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateRoofRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var roofType = ModellingHelpers.ResolveElementTypeOrThrow<RoofType>(doc, req.RoofType, ElementTypeGroup.RoofType);
        var footprint = ModellingHelpers.BuildClosedCurveArray(req.Footprint, 0.0, unit);
        var offsetFt = RevitUnitConverter.ToInternalFeet(req.BaseOffset, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_roof", dryRun, _ =>
        {
            var modelCurves = new ModelCurveArray();
            var roof = doc.Create.NewFootPrintRoof(footprint, level, roofType, out modelCurves);

            for (var i = 0; i < modelCurves.Size; i++)
            {
                var mc = modelCurves.get_Item(i);
                double? edgeSlope = (req.EdgeSlopesDeg is not null && i < req.EdgeSlopesDeg.Count)
                    ? req.EdgeSlopesDeg[i]
                    : req.UniformSlopeDeg;

                if (edgeSlope is > 0.001)
                {
                    roof.set_DefinesSlope(mc, true);
                    roof.set_SlopeAngle(mc, Math.Tan(UnitConverter.DegreesToRadians(edgeSlope.Value)));
                }
                else
                {
                    roof.set_DefinesSlope(mc, false);
                }
            }

            if (Math.Abs(offsetFt) > 1e-6)
            {
                var p = roof.get_Parameter(BuiltInParameter.ROOF_LEVEL_OFFSET_PARAM);
                if (p is not null && !p.IsReadOnly) p.Set(offsetFt);
            }

            ModellingHelpers.TrySetMetadata(roof, req.VhKey);
            return new { roof.Id, roof.UniqueId };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", roofType.Name, "Roofs"),
                levelName = level.Name
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateStairHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateStair;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateStairRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Runs is null || req.Runs.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "At least one stair run is required.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var baseLevel = ModellingHelpers.ResolveLevelOrThrow(doc, req.BaseLevel);
        var topLevel = ModellingHelpers.ResolveLevelOrThrow(doc, req.TopLevel);

        var effBaseOffset = ModellingHelpers.ApplyFflOffset(safety, baseLevel.Name, req.BaseOffset, req.UseFflOffsets, unit);
        var effTopOffset = ModellingHelpers.ApplyFflOffset(safety, topLevel.Name, req.TopOffset, req.UseFflOffsets, unit);

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var groupName = "MCP: create_stair";
        var failures = new FailurePreprocessor();

        using var tg = new TransactionGroup(doc, groupName);
        tg.Start();

        try
        {
            ElementId stairId;
            string stairUniqueId;
            int runCount = 0;
            int landingCount = 0;

            using (var scope = new StairsEditScope(doc, groupName))
            {
                stairId = scope.Start(baseLevel.Id, topLevel.Id);
                using (var tx = new Transaction(doc, "Create stair runs"))
                {
                    var fho = tx.GetFailureHandlingOptions();
                    fho.SetFailuresPreprocessor(failures);
                    tx.SetFailureHandlingOptions(fho);
                    tx.Start();

                    var stairs = (Stairs)doc.GetElement(stairId);
                    var baseOffParam = stairs.get_Parameter(BuiltInParameter.STAIRS_BASE_OFFSET);
                    if (baseOffParam is not null && !baseOffParam.IsReadOnly)
                        baseOffParam.Set(RevitUnitConverter.ToInternalFeet(effBaseOffset, unit));

                    var topOffParam = stairs.get_Parameter(BuiltInParameter.STAIRS_TOP_OFFSET);
                    if (topOffParam is not null && !topOffParam.IsReadOnly)
                        topOffParam.Set(RevitUnitConverter.ToInternalFeet(effTopOffset, unit));

                    if (req.DesiredRisers.HasValue && req.DesiredRisers.Value > 0)
                    {
                        stairs.DesiredRisersNumber = req.DesiredRisers.Value;
                    }

                    var runIds = new List<ElementId>();
                    foreach (var runSpec in req.Runs)
                    {
                        var zFt = baseLevel.Elevation + RevitUnitConverter.ToInternalFeet(effBaseOffset + runSpec.BaseElevationOffset, unit);
                        var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(runSpec.Start.X, unit), RevitUnitConverter.ToInternalFeet(runSpec.Start.Y, unit), zFt);
                        var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(runSpec.End.X, unit), RevitUnitConverter.ToInternalFeet(runSpec.End.Y, unit), zFt);
                        var just = Enum.TryParse<StairsRunJustification>(runSpec.Justification, true, out var j) ? j : StairsRunJustification.Center;

                        var run = StairsRun.CreateStraightRun(doc, stairId, Line.CreateBound(p0, p1), just);
                        var w = runSpec.Width ?? req.Width;
                        if (w > 0) run.ActualRunWidth = RevitUnitConverter.ToInternalFeet(w, unit);
                        runIds.Add(run.Id);
                        runCount++;
                    }

                    if (req.AutoLandingBetweenRuns && runIds.Count >= 2)
                    {
                        for (var i = 0; i < runIds.Count - 1; i++)
                        {
                            var landings = StairsLanding.CreateAutomaticLanding(doc, runIds[i], runIds[i + 1]);
                            landingCount += landings.Count;
                        }
                    }

                    ModellingHelpers.TrySetMetadata(stairs, req.VhKey);
                    stairUniqueId = stairs.UniqueId;
                    tx.Commit();
                }

                scope.Commit(failures);
            }

            if (dryRun)
            {
                tg.RollBack();
            }
            else
            {
                tg.Assimilate();
                safety.RecordCommittedWrite(groupName, doc.Title, WriteTier.GeometryNew);
            }

            return new CommandExecutionResult(
                new
                {
                    documentTitle = doc.Title,
                    dryRun,
                    committed = !dryRun,
                    element = new ElementRef(dryRun ? -1 : stairId.Value, dryRun ? "(dry-run)" : stairUniqueId, "Stairs", "Stairs"),
                    baseLevel = baseLevel.Name,
                    topLevel = topLevel.Name,
                    runCount,
                    landingCount
                },
                doc.Title, groupName, failures.Warnings);
        }
        catch (Exception ex)
        {
            if (tg.HasStarted() && !tg.HasEnded())
            {
                try { tg.RollBack(); } catch { }
            }
            throw new RevitCommandException(
                ErrorCodes.TransactionRolledBack,
                $"Failed creating stair: {ex.Message}",
                cause: ex.Message,
                suggestion: "Verify run lengths, riser count, and level elevations allow valid stair geometry.",
                inner: ex);
        }
    }
}

internal sealed class CreateRailingHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateRailing;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateRailingRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var railingType = ModellingHelpers.ResolveElementTypeOrThrow<RailingType>(doc, req.RailingType);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_railing", dryRun, _ =>
        {
            var created = new List<ElementRef>();
            if (req.HostStairsId.HasValue && req.HostStairsId.Value > 0)
            {
                var pos = Enum.TryParse<RailingPlacementPosition>(req.PlacementPosition, true, out var pp)
                    ? pp : RailingPlacementPosition.Treads;
                var ids = Railing.Create(doc, new ElementId(req.HostStairsId.Value), railingType.Id, pos);
                foreach (var id in ids)
                {
                    var r = doc.GetElement(id);
                    if (r is not null)
                    {
                        ModellingHelpers.TrySetMetadata(r, req.VhKey);
                        created.Add(new ElementRef(r.Id.Value, r.UniqueId, railingType.Name, "Railings"));
                    }
                }
            }
            else if (req.Path is { Count: >= 2 })
            {
                var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
                var segs = Geometry2D.ExpandPolyline(req.Path, closed: false);
                var loop = new CurveLoop();
                foreach (var (s, e) in segs)
                {
                    var p0 = RevitUnitConverter.ToInternalXyz(s.X, s.Y, 0, unit);
                    var p1 = RevitUnitConverter.ToInternalXyz(e.X, e.Y, 0, unit);
                    loop.Append(Line.CreateBound(p0, p1));
                }

                var railing = Railing.Create(doc, loop, railingType.Id, level.Id);
                if (Math.Abs(req.BaseOffset) > 1e-6)
                {
                    var bp = railing.get_Parameter(BuiltInParameter.STAIRS_RAILING_HEIGHT_OFFSET);
                    if (bp is not null && !bp.IsReadOnly) bp.Set(RevitUnitConverter.ToInternalFeet(req.BaseOffset, unit));
                }
                ModellingHelpers.TrySetMetadata(railing, req.VhKey);
                created.Add(new ElementRef(railing.Id.Value, railing.UniqueId, railingType.Name, "Railings"));
            }
            else
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, "Provide either hostStairsId or path[] (+ level).");
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, railings = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateOpeningHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateOpening;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateOpeningRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var kind = (req.Kind ?? "").Trim().ToLowerInvariant();
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_opening", dryRun, _ =>
        {
            Opening op;
            switch (kind)
            {
                case "shaft":
                    if (req.Boundary is null) throw new RevitCommandException(ErrorCodes.InvalidArguments, "shaft opening requires boundary[].");
                    var baseLvl = ModellingHelpers.ResolveLevelOrThrow(doc, req.BaseLevel);
                    var topLvl = ModellingHelpers.ResolveLevelOrThrow(doc, req.TopLevel);
                    var shaftArr = ModellingHelpers.BuildClosedCurveArray(req.Boundary, 0.0, unit);
                    op = doc.Create.NewOpening(baseLvl, topLvl, shaftArr);
                    var bo = op.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET);
                    if (bo is not null && !bo.IsReadOnly && Math.Abs(req.BaseOffset) > 1e-6)
                        bo.Set(RevitUnitConverter.ToInternalFeet(req.BaseOffset, unit));
                    var to = op.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET);
                    if (to is not null && !to.IsReadOnly && Math.Abs(req.TopOffset) > 1e-6)
                        to.Set(RevitUnitConverter.ToInternalFeet(req.TopOffset, unit));
                    break;

                case "floor" or "slab" or "roof" or "ceiling":
                    if (req.HostElementId is null || req.Boundary is null)
                        throw new RevitCommandException(ErrorCodes.InvalidArguments, "floor/roof opening requires hostElementId and boundary[].");
                    var host = doc.GetElement(new ElementId(req.HostElementId.Value))
                        ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Host element {req.HostElementId.Value} not found.");
                    var hostArr = ModellingHelpers.BuildClosedCurveArray(req.Boundary, 0.0, unit);
                    op = doc.Create.NewOpening(host, hostArr, bPerpendicularFace: true);
                    break;

                case "wall":
                    if (req.HostElementId is null || req.WallCorner1 is null || req.WallCorner2 is null)
                        throw new RevitCommandException(ErrorCodes.InvalidArguments, "wall opening requires hostElementId, wallCorner1, and wallCorner2.");
                    var wall = doc.GetElement(new ElementId(req.HostElementId.Value)) as Wall
                        ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Host wall {req.HostElementId.Value} not found.");
                    var c1 = RevitUnitConverter.ToInternalXyz(req.WallCorner1.X, req.WallCorner1.Y, req.WallCorner1.Z, unit);
                    var c2 = RevitUnitConverter.ToInternalXyz(req.WallCorner2.X, req.WallCorner2.Y, req.WallCorner2.Z, unit);
                    op = doc.Create.NewOpening(wall, c1, c2);
                    break;

                default:
                    throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Unknown opening kind '{req.Kind}'. Use 'shaft', 'floor', or 'wall'.");
            }

            ModellingHelpers.TrySetMetadata(op, req.VhKey);
            return new { op.Id, op.UniqueId, op.Name };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                kind,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", outcome.Value.Name, "Openings")
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}
