using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using Autodesk.Revit.DB.Structure;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class StructureSitePlacementHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new CreateColumnsHandler(safety));
        registry.Register(new CreateBeamsHandler(safety));
        registry.Register(new CreateFoundationsHandler(safety));
        registry.Register(new CreateToposolidHandler(safety));
        registry.Register(new CreatePropertyLineHandler(safety));
        registry.Register(new CreateRoomsHandler(safety));
        registry.Register(new PlaceFamilyInstanceHandler(safety));
    }
}

internal sealed class CreateColumnsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateColumns;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateColumnsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Columns is null || req.Columns.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "columns cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_columns", dryRun, _ =>
        {
            var created = new List<ElementRef>();
            foreach (var spec in req.Columns)
            {
                var baseLvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.BaseLevel);
                var topLvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.TopLevel);
                var bic = spec.Structural ? BuiltInCategory.OST_StructuralColumns : BuiltInCategory.OST_Columns;
                var sym = ModellingHelpers.ResolveFamilySymbolOrThrow(doc, bic, spec.FamilyName, spec.TypeName);

                var pt = RevitUnitConverter.ToInternalXyz(spec.Point.X, spec.Point.Y, 0, unit);
                var st = spec.Structural ? StructuralType.Column : StructuralType.NonStructural;
                var inst = doc.Create.NewFamilyInstance(pt, sym, baseLvl, st);

                var topParam = inst.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM);
                if (topParam is not null && !topParam.IsReadOnly) topParam.Set(topLvl.Id);

                var baseOff = inst.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM);
                if (baseOff is not null && !baseOff.IsReadOnly)
                    baseOff.Set(RevitUnitConverter.ToInternalFeet(spec.BaseOffset, unit));

                var topOff = inst.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM);
                if (topOff is not null && !topOff.IsReadOnly)
                    topOff.Set(RevitUnitConverter.ToInternalFeet(spec.TopOffset, unit));

                if (Math.Abs(spec.RotationDeg) > 1e-4)
                {
                    var axis = Line.CreateBound(pt, pt + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(doc, inst.Id, axis, UnitConverter.DegreesToRadians(spec.RotationDeg));
                }

                ModellingHelpers.TrySetMetadata(inst, spec.VhKey, spec.Mark);
                created.Add(new ElementRef(inst.Id.Value, inst.UniqueId, sym.Name, inst.Category?.Name));
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, columns = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateBeamsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateBeams;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateBeamsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Beams is null || req.Beams.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "beams cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_beams", dryRun, _ =>
        {
            var created = new List<ElementRef>();
            foreach (var spec in req.Beams)
            {
                var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.Level);
                var sym = ModellingHelpers.ResolveFamilySymbolOrThrow(doc, BuiltInCategory.OST_StructuralFraming, spec.FamilyName, spec.TypeName);
                var zFt = lvl.Elevation + RevitUnitConverter.ToInternalFeet(spec.ZOffset, unit);
                var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(spec.Start.X, unit), RevitUnitConverter.ToInternalFeet(spec.Start.Y, unit), zFt);
                var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(spec.End.X, unit), RevitUnitConverter.ToInternalFeet(spec.End.Y, unit), zFt);

                var inst = doc.Create.NewFamilyInstance(Line.CreateBound(p0, p1), sym, lvl, StructuralType.Beam);
                ModellingHelpers.TrySetMetadata(inst, spec.VhKey, spec.Mark);
                created.Add(new ElementRef(inst.Id.Value, inst.UniqueId, sym.Name, "Structural Framing"));
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, beams = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateFoundationsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateFoundations;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateFoundationsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Foundations is null || req.Foundations.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "foundations cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_foundations", dryRun, _ =>
        {
            var created = new List<ElementRef>();
            foreach (var spec in req.Foundations)
            {
                var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.Level);
                var sym = ModellingHelpers.ResolveFamilySymbolOrThrow(doc, BuiltInCategory.OST_StructuralFoundation, spec.FamilyName, spec.TypeName);
                var pt = new XYZ(
                    RevitUnitConverter.ToInternalFeet(spec.Point.X, unit),
                    RevitUnitConverter.ToInternalFeet(spec.Point.Y, unit),
                    RevitUnitConverter.ToInternalFeet(spec.ZOffset, unit));

                var inst = doc.Create.NewFamilyInstance(pt, sym, lvl, StructuralType.Footing);
                if (Math.Abs(spec.ZOffset) > 1e-6)
                {
                    var zp = inst.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM);
                    if (zp is not null && !zp.IsReadOnly) zp.Set(RevitUnitConverter.ToInternalFeet(spec.ZOffset, unit));
                }

                if (Math.Abs(spec.RotationDeg) > 1e-4)
                {
                    var axis = Line.CreateBound(pt, pt + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(doc, inst.Id, axis, UnitConverter.DegreesToRadians(spec.RotationDeg));
                }

                ModellingHelpers.TrySetMetadata(inst, spec.VhKey, spec.Mark);
                created.Add(new ElementRef(inst.Id.Value, inst.UniqueId, sym.Name, "Structural Foundations"));
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, foundations = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreateToposolidHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateToposolid;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateToposolidRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var topoType = ModellingHelpers.ResolveElementTypeOrThrow<ToposolidType>(doc, req.ToposolidType);
        var loop = ModellingHelpers.BuildClosedCurveLoop(req.Boundary, 0.0, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_toposolid", dryRun, _ =>
        {
            Toposolid topo;
            if (req.ElevationPoints is { Count: > 0 })
            {
                var pts = req.ElevationPoints
                    .Select(p => RevitUnitConverter.ToInternalXyz(p.X, p.Y, p.Z, unit))
                    .ToList();
                topo = Toposolid.Create(doc, [loop], pts, topoType.Id, lvl.Id);
            }
            else
            {
                topo = Toposolid.Create(doc, [loop], topoType.Id, lvl.Id);
            }

            ModellingHelpers.TrySetMetadata(topo, req.VhKey);
            return new { topo.Id, topo.UniqueId };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", topoType.Name, "Toposolid"),
                levelName = lvl.Name
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class CreatePropertyLineHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreatePropertyLine;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreatePropertyLineRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

#if REVIT2027_OR_GREATER
        var loop = ModellingHelpers.BuildClosedCurveLoop(req.Boundary, 0.0, unit);
        var outcome = TransactionRunner.Run(doc, "create_property_line", dryRun, _ =>
        {
            var pl = PropertyLine.Create(doc, [loop]);
            return new { pl.Id, pl.UniqueId, Mode = "native_property_line" };
        });
        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                mode = outcome.Value.Mode,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", "Property Line", "Site")
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
#else
        if (!req.FallbackToModelLinesOnPre2027)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "Native PropertyLine.Create API was introduced in Revit 2027 and is not available in Revit 2025/2026.",
                suggestion: "Pass fallbackToModelLinesOnPre2027=true to sketch the site boundary as Model Lines, or create the Property Line via Revit UI (Massing & Site -> Property Line).");
        }

        var poly = Geometry2D.NormalizePolygon(req.Boundary);
        var zFt = string.IsNullOrWhiteSpace(req.Level)
            ? 0.0
            : ModellingHelpers.ResolveLevelOrThrow(doc, req.Level).Elevation;

        var outcome = TransactionRunner.Run(doc, "create_property_line_fallback", dryRun, _ =>
        {
            var plane = Plane.CreateByNormalAndOrigin(XYZ.BasisZ, new XYZ(0, 0, zFt));
            var sp = SketchPlane.Create(doc, plane);
            var lines = new List<ElementRef>();
            for (var i = 0; i < poly.Count; i++)
            {
                var a = poly[i];
                var b = poly[(i + 1) % poly.Count];
                var p0 = new XYZ(RevitUnitConverter.ToInternalFeet(a.X, unit), RevitUnitConverter.ToInternalFeet(a.Y, unit), zFt);
                var p1 = new XYZ(RevitUnitConverter.ToInternalFeet(b.X, unit), RevitUnitConverter.ToInternalFeet(b.Y, unit), zFt);
                var mc = doc.Create.NewModelCurve(Line.CreateBound(p0, p1), sp);
                lines.Add(new ElementRef(mc.Id.Value, mc.UniqueId, "Property Boundary Line", "Lines"));
            }
            return lines;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                mode = "model_lines_fallback_pre_revit2027",
                note = "Native PropertyLine.Create requires Revit 2027+. Created closed boundary Model Lines on work plane.",
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                elements = outcome.Value
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
#endif
    }
}

internal sealed class CreateRoomsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateRooms;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateRoomsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Rooms is null || req.Rooms.Count == 0)
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "rooms cannot be empty.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_rooms", dryRun, _ =>
        {
            var created = new List<object>();
            foreach (var spec in req.Rooms)
            {
                var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, spec.Level);
                var uv = new UV(
                    RevitUnitConverter.ToInternalFeet(spec.Point.X, unit),
                    RevitUnitConverter.ToInternalFeet(spec.Point.Y, unit));
                var room = doc.Create.NewRoom(lvl, uv);

                if (!string.IsNullOrWhiteSpace(spec.Number)) room.Number = spec.Number.Trim();
                if (!string.IsNullOrWhiteSpace(spec.Name)) room.Name = spec.Name.Trim();
                ModellingHelpers.TrySetMetadata(room, spec.VhKey);

                if (!string.IsNullOrWhiteSpace(spec.VhRoomId))
                {
                    var rp = room.LookupParameter("VH_RoomId");
                    if (rp is not null && !rp.IsReadOnly) rp.Set(spec.VhRoomId.Trim());
                }

                if (spec.TargetAreaM2.HasValue)
                {
                    var tp = room.LookupParameter("VH_TargetArea");
                    if (tp is not null && !tp.IsReadOnly)
                        tp.Set(UnitUtils.ConvertToInternalUnits(spec.TargetAreaM2.Value, UnitTypeId.SquareMeters));
                }

                created.Add(new
                {
                    id = room.Id.Value,
                    uniqueId = room.UniqueId,
                    number = room.Number,
                    name = room.Name,
                    level = lvl.Name,
                    areaM2 = Math.Round(UnitUtils.ConvertFromInternalUnits(room.Area, UnitTypeId.SquareMeters), 3)
                });
            }
            return created;
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new { documentTitle = doc.Title, dryRun = outcome.DryRun, committed = outcome.Committed, count = outcome.Value.Count, rooms = outcome.Value },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class PlaceFamilyInstanceHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.PlaceFamilyInstance;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<PlaceFamilyInstanceRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var lvl = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        BuiltInCategory? bic = string.IsNullOrWhiteSpace(req.Category) ? null : RevitElementInspector.ParseCategoryOrThrow(req.Category);
        var effOffset = ModellingHelpers.ApplyFflOffset(safety, lvl.Name, req.ElevationOffset, req.UseFflBase, unit);
        var offsetFt = RevitUnitConverter.ToInternalFeet(effOffset, unit);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "place_family_instance", dryRun, _ =>
        {
            var sym = ModellingHelpers.ResolveFamilySymbolOrThrow(doc, bic, req.FamilyName, req.TypeName);
            var pt = new XYZ(
                RevitUnitConverter.ToInternalFeet(req.Point.X, unit),
                RevitUnitConverter.ToInternalFeet(req.Point.Y, unit),
                lvl.Elevation + offsetFt);

            FamilyInstance inst;
            if (req.HostElementId.HasValue && req.HostElementId.Value > 0)
            {
                var host = doc.GetElement(new ElementId(req.HostElementId.Value))
                    ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Host element {req.HostElementId.Value} not found.");
                inst = doc.Create.NewFamilyInstance(pt, sym, host, lvl, StructuralType.NonStructural);

                var sill = inst.get_Parameter(BuiltInParameter.INSTANCE_SILL_HEIGHT_PARAM);
                if (sill is not null && !sill.IsReadOnly && Math.Abs(offsetFt) > 1e-6)
                {
                    sill.Set(offsetFt);
                }
            }
            else
            {
                inst = doc.Create.NewFamilyInstance(
                    new XYZ(pt.X, pt.Y, offsetFt),
                    sym,
                    lvl,
                    StructuralType.NonStructural);

                var elev = inst.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM)
                           ?? inst.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM);
                if (elev is not null && !elev.IsReadOnly && Math.Abs(offsetFt) > 1e-6)
                {
                    elev.Set(offsetFt);
                }

                if (Math.Abs(req.RotationDeg) > 1e-4)
                {
                    var axis = Line.CreateBound(pt, pt + XYZ.BasisZ);
                    ElementTransformUtils.RotateElement(doc, inst.Id, axis, UnitConverter.DegreesToRadians(req.RotationDeg));
                }
            }

            ModellingHelpers.TrySetMetadata(inst, req.VhKey, req.Mark);
            return new { inst.Id, inst.UniqueId, Name = $"{sym.FamilyName}: {sym.Name}", Category = inst.Category?.Name };
        });

        if (outcome.Committed) safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);

        return new CommandExecutionResult(
            new
            {
                documentTitle = doc.Title,
                dryRun = outcome.DryRun,
                committed = outcome.Committed,
                element = new ElementRef(outcome.Committed ? outcome.Value.Id.Value : -1, outcome.Committed ? outcome.Value.UniqueId : "(dry-run)", outcome.Value.Name, outcome.Value.Category),
                levelName = lvl.Name,
                elevationOffset = effOffset
            },
            doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}
