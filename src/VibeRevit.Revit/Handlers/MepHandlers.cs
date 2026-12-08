using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using Autodesk.Revit.DB.Structure;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class MepHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new ListMepSystemsHandler());
        registry.Register(new CreatePipesHandler(safety));
        registry.Register(new CreateDuctsHandler(safety));
        registry.Register(new CreateConduitsHandler(safety));
        registry.Register(new PlaceMepFixturesHandler(safety));
        registry.Register(new ConnectMepElementsHandler(safety));
    }
}

internal static class MepUtil
{
    public static IReadOnlyList<Connector> GetPhysicalConnectors(Element el, bool onlyUnconnected = true)
    {
        ConnectorSet? set = null;
        if (el is MEPCurve curve)
        {
            set = curve.ConnectorManager?.Connectors;
        }
        else if (el is FamilyInstance fi)
        {
            set = fi.MEPModel?.ConnectorManager?.Connectors;
        }

        if (set is null)
        {
            return Array.Empty<Connector>();
        }

        var list = new List<Connector>();
        foreach (Connector c in set)
        {
            if (c.ConnectorType is not (ConnectorType.End or ConnectorType.Curve or ConnectorType.Physical))
            {
                continue;
            }
            if (onlyUnconnected && c.IsConnected)
            {
                continue;
            }
            list.Add(c);
        }
        return list;
    }

    public static (Connector? C1, Connector? C2, double GapMm) FindClosestConnectorPair(Element e1, Element e2, double maxGapMm)
    {
        var list1 = GetPhysicalConnectors(e1, onlyUnconnected: true);
        var list2 = GetPhysicalConnectors(e2, onlyUnconnected: true);

        Connector? best1 = null;
        Connector? best2 = null;
        var bestDistFt = double.PositiveInfinity;

        foreach (var c1 in list1)
        {
            foreach (var c2 in list2)
            {
                if (c1.Domain != c2.Domain) continue;
                var d = c1.Origin.DistanceTo(c2.Origin);
                if (d < bestDistFt)
                {
                    bestDistFt = d;
                    best1 = c1;
                    best2 = c2;
                }
            }
        }

        if (best1 is null || best2 is null)
        {
            return (null, null, double.PositiveInfinity);
        }

        var gapMm = UnitConverter.FromInternalFeet(bestDistFt, LengthUnit.Millimeters);
        return gapMm <= maxGapMm ? (best1, best2, Math.Round(gapMm, 3)) : (null, null, Math.Round(gapMm, 3));
    }

    public static (bool Ok, string MethodUsed, long? FittingId, string? Error) ConnectTwo(
        Document doc,
        Connector c1,
        Connector c2,
        double gapMm,
        string mode)
    {
        var m = (mode ?? "Auto").Trim().ToLowerInvariant();
        var z1 = c1.CoordinateSystem.BasisZ.Normalize();
        var z2 = c2.CoordinateSystem.BasisZ.Normalize();
        var dot = z1.DotProduct(z2);

        try
        {
            if (m == "connect")
            {
                c1.ConnectTo(c2);
                return (true, "DirectConnect", null, null);
            }

            if (m == "elbow" || (m == "auto" && Math.Abs(dot) < 0.98))
            {
                var fit = doc.Create.NewElbowFitting(c1, c2);
                return (fit is not null, "ElbowFitting", fit?.Id.Value, fit is null ? "NewElbowFitting returned null." : null);
            }

            if (m == "transition")
            {
                var fit = doc.Create.NewTransitionFitting(c1, c2);
                return (fit is not null, "TransitionFitting", fit?.Id.Value, fit is null ? "NewTransitionFitting returned null." : null);
            }

            // Auto collinear case: direct connect if nearly touching, otherwise transition fitting
            if (gapMm < 2.0)
            {
                try
                {
                    c1.ConnectTo(c2);
                    return (true, "DirectConnect", null, null);
                }
                catch
                {
                    var fit = doc.Create.NewTransitionFitting(c1, c2);
                    return (fit is not null, "TransitionFitting", fit?.Id.Value, null);
                }
            }
            else
            {
                var fit = doc.Create.NewTransitionFitting(c1, c2);
                return (fit is not null, "TransitionFitting", fit?.Id.Value, fit is null ? "NewTransitionFitting returned null." : null);
            }
        }
        catch (Exception ex)
        {
            return (false, m, null, ex.Message);
        }
    }

    public static void SetComments(Element el, string? comments)
    {
        if (string.IsNullOrWhiteSpace(comments)) return;
        var p = el.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS);
        if (p is not null && !p.IsReadOnly)
        {
            p.Set(comments.Trim());
        }
    }
}

// =====================================================================
// 1. mep.list_systems
// =====================================================================

internal sealed class ListMepSystemsHandler : ICommandHandler
{
    public string Method => CommandNames.ListMepSystems;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ListMepSystemsRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var pipeTypes = new FilteredElementCollector(doc).OfClass(typeof(PipeType)).Cast<PipeType>()
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => new MepTypeSummary(t.Id.Value, t.Name, t.FamilyName))
            .ToList();

        var pipeSysTypes = new FilteredElementCollector(doc).OfClass(typeof(PipingSystemType)).Cast<PipingSystemType>()
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => new MepTypeSummary(t.Id.Value, t.Name, t.FamilyName, t.SystemClassification.ToString()))
            .ToList();

        var ductTypes = new FilteredElementCollector(doc).OfClass(typeof(DuctType)).Cast<DuctType>()
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => new MepTypeSummary(t.Id.Value, t.Name, t.FamilyName))
            .ToList();

        var mechSysTypes = new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystemType)).Cast<MechanicalSystemType>()
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => new MepTypeSummary(t.Id.Value, t.Name, t.FamilyName, t.SystemClassification.ToString()))
            .ToList();

        var conduitTypes = new FilteredElementCollector(doc).OfClass(typeof(ConduitType)).Cast<ConduitType>()
            .OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .Select(t => new MepTypeSummary(t.Id.Value, t.Name, t.FamilyName))
            .ToList();

        var activeSystems = new List<MepSystemInstanceSummary>();

        foreach (var ps in new FilteredElementCollector(doc).OfClass(typeof(PipingSystem)).Cast<PipingSystem>())
        {
            var typeName = doc.GetElement(ps.GetTypeId())?.Name;
            activeSystems.Add(new MepSystemInstanceSummary(
                ps.Id.Value, ps.Name, "Piping", typeName, ps.SystemType.ToString(), ps.Elements.Size));
        }

        foreach (var ms in new FilteredElementCollector(doc).OfClass(typeof(MechanicalSystem)).Cast<MechanicalSystem>())
        {
            var typeName = doc.GetElement(ms.GetTypeId())?.Name;
            activeSystems.Add(new MepSystemInstanceSummary(
                ms.Id.Value, ms.Name, "HVAC", typeName, ms.SystemType.ToString(), ms.Elements.Size));
        }

        foreach (var es in new FilteredElementCollector(doc).OfClass(typeof(ElectricalSystem)).Cast<ElectricalSystem>())
        {
            var typeName = doc.GetElement(es.GetTypeId())?.Name;
            activeSystems.Add(new MepSystemInstanceSummary(
                es.Id.Value, es.Name, "Electrical", typeName, es.SystemType.ToString(), es.Elements.Size));
        }

        var result = new ListMepSystemsResult(
            doc.Title,
            pipeTypes,
            pipeSysTypes,
            ductTypes,
            mechSysTypes,
            conduitTypes,
            activeSystems);

        return new CommandExecutionResult(result, doc.Title);
    }
}

// =====================================================================
// 2. mep.create_pipes
// =====================================================================

internal sealed class CreatePipesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreatePipes;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreatePipesRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Pipes is null || req.Pipes.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "pipes list cannot be empty.");
        }

        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "create_pipes", dryRun, _ =>
        {
            var createdPipes = new List<Pipe>();
            var infos = new List<CreatedMepCurveInfo>();
            var errors = new List<string>();
            var connectedJoints = 0;

            foreach (var spec in req.Pipes)
            {
                try
                {
                    var pipeType = ModellingHelpers.ResolveElementTypeOrThrow<PipeType>(doc, spec.PipeTypeName);
                    var sysType = ModellingHelpers.ResolveElementTypeOrThrow<PipingSystemType>(doc, spec.SystemTypeName);

                    var zBaseOffset = ModellingHelpers.ApplyFflOffset(safety, level.Name, 0.0, req.UseFflBase, unit);
                    var levelElevInUnits = RevitUnitConverter.FromInternalFeet(level.Elevation, unit);

                    var startAdj = new Point3D(spec.Start.X, spec.Start.Y, levelElevInUnits + zBaseOffset + spec.Start.Z);
                    var rawEnd = new Point3D(spec.End.X, spec.End.Y, levelElevInUnits + zBaseOffset + spec.End.Z);
                    var endAdj = Phase5Helpers.ApplySlopeToEndPoint(startAdj, rawEnd, spec.SlopePercent);

                    var p0 = RevitUnitConverter.ToInternalXyz(startAdj.X, startAdj.Y, startAdj.Z, unit);
                    var p1 = RevitUnitConverter.ToInternalXyz(endAdj.X, endAdj.Y, endAdj.Z, unit);

                    if (p0.DistanceTo(p1) < 1e-3)
                    {
                        errors.Add("Skipped degenerate pipe segment (< 0.3 mm).");
                        continue;
                    }

                    var pipe = Pipe.Create(doc, sysType.Id, pipeType.Id, level.Id, p0, p1);
                    if (spec.Diameter > 0)
                    {
                        var dp = pipe.get_Parameter(BuiltInParameter.RBS_PIPE_DIAMETER_PARAM);
                        if (dp is not null && !dp.IsReadOnly)
                        {
                            dp.Set(RevitUnitConverter.ToInternalFeet(spec.Diameter, unit));
                        }
                    }

                    ModellingHelpers.TrySetMetadata(pipe, spec.VhKey);
                    MepUtil.SetComments(pipe, spec.Comments);
                    createdPipes.Add(pipe);

                    var lenInUnits = RevitUnitConverter.FromInternalFeetRounded(p0.DistanceTo(p1), unit);
                    var actualSlope = Phase5Helpers.ComputeSlopePercent(startAdj, endAdj);

                    infos.Add(new CreatedMepCurveInfo(
                        dryRun ? -1 : pipe.Id.Value,
                        dryRun ? "(dry-run)" : pipe.UniqueId,
                        "Piping",
                        pipeType.Name,
                        sysType.Name,
                        lenInUnits,
                        DiameterInUnits: spec.Diameter,
                        ActualSlopePercent: actualSlope,
                        VhKey: spec.VhKey));
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (req.AutoConnectSequential && createdPipes.Count > 1)
            {
                doc.Regenerate();
                for (var i = 0; i < createdPipes.Count - 1; i++)
                {
                    var (c1, c2, gapMm) = MepUtil.FindClosestConnectorPair(createdPipes[i], createdPipes[i + 1], 1000.0);
                    if (c1 is not null && c2 is not null)
                    {
                        var (ok, _, _, err) = MepUtil.ConnectTwo(doc, c1, c2, gapMm, "Auto");
                        if (ok) connectedJoints++;
                        else if (!string.IsNullOrEmpty(err)) errors.Add($"Auto-connect {i}->{i + 1}: {err}");
                    }
                }
            }

            doc.Regenerate();
            return (infos, connectedJoints, errors);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (outInfos, joints, outErrs) = txOutcome.Value;
        var result = new CreateMepCurvesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            outInfos.Count,
            joints,
            outErrs.Count,
            txOutcome.UndoGroup,
            outInfos,
            outErrs.Count > 0 ? outErrs : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 3. mep.create_ducts
// =====================================================================

internal sealed class CreateDuctsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateDucts;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateDuctsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Ducts is null || req.Ducts.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "ducts list cannot be empty.");
        }

        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "create_ducts", dryRun, _ =>
        {
            var createdDucts = new List<Duct>();
            var infos = new List<CreatedMepCurveInfo>();
            var errors = new List<string>();
            var connectedJoints = 0;

            foreach (var spec in req.Ducts)
            {
                try
                {
                    var ductType = ModellingHelpers.ResolveElementTypeOrThrow<DuctType>(doc, spec.DuctTypeName);
                    var sysType = ModellingHelpers.ResolveElementTypeOrThrow<MechanicalSystemType>(doc, spec.SystemTypeName);

                    var zBaseOffset = ModellingHelpers.ApplyFflOffset(safety, level.Name, 0.0, req.UseFflBase, unit);
                    var levelElevInUnits = RevitUnitConverter.FromInternalFeet(level.Elevation, unit);

                    var p0 = RevitUnitConverter.ToInternalXyz(spec.Start.X, spec.Start.Y, levelElevInUnits + zBaseOffset + spec.Start.Z, unit);
                    var p1 = RevitUnitConverter.ToInternalXyz(spec.End.X, spec.End.Y, levelElevInUnits + zBaseOffset + spec.End.Z, unit);

                    if (p0.DistanceTo(p1) < 1e-3)
                    {
                        errors.Add("Skipped degenerate duct segment (< 0.3 mm).");
                        continue;
                    }

                    var duct = Duct.Create(doc, sysType.Id, ductType.Id, level.Id, p0, p1);
                    if (spec.Diameter.HasValue && spec.Diameter.Value > 0)
                    {
                        var dp = duct.get_Parameter(BuiltInParameter.RBS_CURVE_DIAMETER_PARAM);
                        if (dp is not null && !dp.IsReadOnly) dp.Set(RevitUnitConverter.ToInternalFeet(spec.Diameter.Value, unit));
                    }
                    if (spec.Width.HasValue && spec.Width.Value > 0)
                    {
                        var wp = duct.get_Parameter(BuiltInParameter.RBS_CURVE_WIDTH_PARAM);
                        if (wp is not null && !wp.IsReadOnly) wp.Set(RevitUnitConverter.ToInternalFeet(spec.Width.Value, unit));
                    }
                    if (spec.Height.HasValue && spec.Height.Value > 0)
                    {
                        var hp = duct.get_Parameter(BuiltInParameter.RBS_CURVE_HEIGHT_PARAM);
                        if (hp is not null && !hp.IsReadOnly) hp.Set(RevitUnitConverter.ToInternalFeet(spec.Height.Value, unit));
                    }

                    ModellingHelpers.TrySetMetadata(duct, spec.VhKey);
                    MepUtil.SetComments(duct, spec.Comments);
                    createdDucts.Add(duct);

                    infos.Add(new CreatedMepCurveInfo(
                        dryRun ? -1 : duct.Id.Value,
                        dryRun ? "(dry-run)" : duct.UniqueId,
                        "HVAC",
                        ductType.Name,
                        sysType.Name,
                        RevitUnitConverter.FromInternalFeetRounded(p0.DistanceTo(p1), unit),
                        DiameterInUnits: spec.Diameter,
                        WidthInUnits: spec.Width,
                        HeightInUnits: spec.Height,
                        VhKey: spec.VhKey));
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (req.AutoConnectSequential && createdDucts.Count > 1)
            {
                doc.Regenerate();
                for (var i = 0; i < createdDucts.Count - 1; i++)
                {
                    var (c1, c2, gapMm) = MepUtil.FindClosestConnectorPair(createdDucts[i], createdDucts[i + 1], 1000.0);
                    if (c1 is not null && c2 is not null)
                    {
                        var (ok, _, _, err) = MepUtil.ConnectTwo(doc, c1, c2, gapMm, "Auto");
                        if (ok) connectedJoints++;
                        else if (!string.IsNullOrEmpty(err)) errors.Add($"Auto-connect {i}->{i + 1}: {err}");
                    }
                }
            }

            doc.Regenerate();
            return (infos, connectedJoints, errors);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (outInfos, joints, outErrs) = txOutcome.Value;
        var result = new CreateMepCurvesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            outInfos.Count,
            joints,
            outErrs.Count,
            txOutcome.UndoGroup,
            outInfos,
            outErrs.Count > 0 ? outErrs : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 4. mep.create_conduits
// =====================================================================

internal sealed class CreateConduitsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateConduits;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateConduitsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Conduits is null || req.Conduits.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "conduits list cannot be empty.");
        }

        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "create_conduits", dryRun, _ =>
        {
            var createdConduits = new List<Conduit>();
            var infos = new List<CreatedMepCurveInfo>();
            var errors = new List<string>();
            var connectedJoints = 0;

            foreach (var spec in req.Conduits)
            {
                try
                {
                    var conduitType = ModellingHelpers.ResolveElementTypeOrThrow<ConduitType>(doc, spec.ConduitTypeName);
                    var zBaseOffset = ModellingHelpers.ApplyFflOffset(safety, level.Name, 0.0, req.UseFflBase, unit);
                    var levelElevInUnits = RevitUnitConverter.FromInternalFeet(level.Elevation, unit);

                    var p0 = RevitUnitConverter.ToInternalXyz(spec.Start.X, spec.Start.Y, levelElevInUnits + zBaseOffset + spec.Start.Z, unit);
                    var p1 = RevitUnitConverter.ToInternalXyz(spec.End.X, spec.End.Y, levelElevInUnits + zBaseOffset + spec.End.Z, unit);

                    if (p0.DistanceTo(p1) < 1e-3)
                    {
                        errors.Add("Skipped degenerate conduit segment (< 0.3 mm).");
                        continue;
                    }

                    // Note: Conduit.Create takes levelId as the 5th argument (after start/end points)
                    var conduit = Conduit.Create(doc, conduitType.Id, p0, p1, level.Id);
                    if (spec.Diameter > 0)
                    {
                        var dp = conduit.get_Parameter(BuiltInParameter.RBS_CONDUIT_DIAMETER_PARAM);
                        if (dp is not null && !dp.IsReadOnly) dp.Set(RevitUnitConverter.ToInternalFeet(spec.Diameter, unit));
                    }

                    ModellingHelpers.TrySetMetadata(conduit, spec.VhKey);
                    MepUtil.SetComments(conduit, spec.Comments);
                    createdConduits.Add(conduit);

                    infos.Add(new CreatedMepCurveInfo(
                        dryRun ? -1 : conduit.Id.Value,
                        dryRun ? "(dry-run)" : conduit.UniqueId,
                        "Electrical",
                        conduitType.Name,
                        null,
                        RevitUnitConverter.FromInternalFeetRounded(p0.DistanceTo(p1), unit),
                        DiameterInUnits: spec.Diameter,
                        VhKey: spec.VhKey));
                }
                catch (Exception ex)
                {
                    errors.Add(ex.Message);
                }
            }

            if (req.AutoConnectSequential && createdConduits.Count > 1)
            {
                doc.Regenerate();
                for (var i = 0; i < createdConduits.Count - 1; i++)
                {
                    var (c1, c2, gapMm) = MepUtil.FindClosestConnectorPair(createdConduits[i], createdConduits[i + 1], 1000.0);
                    if (c1 is not null && c2 is not null)
                    {
                        var (ok, _, _, err) = MepUtil.ConnectTwo(doc, c1, c2, gapMm, "Auto");
                        if (ok) connectedJoints++;
                        else if (!string.IsNullOrEmpty(err)) errors.Add($"Auto-connect {i}->{i + 1}: {err}");
                    }
                }
            }

            doc.Regenerate();
            return (infos, connectedJoints, errors);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (outInfos, joints, outErrs) = txOutcome.Value;
        var result = new CreateMepCurvesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            outInfos.Count,
            joints,
            outErrs.Count,
            txOutcome.UndoGroup,
            outInfos,
            outErrs.Count > 0 ? outErrs : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 5. mep.place_fixtures
// =====================================================================

internal sealed class PlaceMepFixturesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.PlaceMepFixtures;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<PlaceMepFixturesRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Fixtures is null || req.Fixtures.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "fixtures list cannot be empty.");
        }

        var level = ModellingHelpers.ResolveLevelOrThrow(doc, req.Level);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "place_mep_fixtures", dryRun, _ =>
        {
            var outcomes = new List<PlacedMepFixtureOutcome>();
            foreach (var spec in req.Fixtures)
            {
                try
                {
                    BuiltInCategory? bic = !string.IsNullOrWhiteSpace(spec.Category)
                        ? RevitElementInspector.ParseCategoryOrThrow(spec.Category)
                        : null;

                    var symbol = ModellingHelpers.ResolveFamilySymbolOrThrow(doc, bic, spec.FamilyName, spec.TypeName);
                    var offsetInUnits = ModellingHelpers.ApplyFflOffset(safety, level.Name, spec.ElevationOffset, req.UseFflBase, unit);
                    var zFt = level.Elevation + RevitUnitConverter.ToInternalFeet(offsetInUnits, unit);
                    var pt = new XYZ(
                        RevitUnitConverter.ToInternalFeet(spec.Point.X, unit),
                        RevitUnitConverter.ToInternalFeet(spec.Point.Y, unit),
                        zFt);

                    var inst = doc.Create.NewFamilyInstance(pt, symbol, level, StructuralType.NonStructural);

                    // Ensure elevation from level is explicitly set for level-hosted MEP fixtures
                    var elevParam = inst.get_Parameter(BuiltInParameter.INSTANCE_ELEVATION_PARAM)
                                    ?? inst.get_Parameter(BuiltInParameter.INSTANCE_FREE_HOST_OFFSET_PARAM);
                    if (elevParam is not null && !elevParam.IsReadOnly)
                    {
                        elevParam.Set(RevitUnitConverter.ToInternalFeet(offsetInUnits, unit));
                    }

                    if (Math.Abs(spec.RotationDeg) > 1e-4)
                    {
                        var axis = Line.CreateBound(pt, pt + XYZ.BasisZ);
                        ElementTransformUtils.RotateElement(doc, inst.Id, axis, UnitConverter.DegreesToRadians(spec.RotationDeg));
                    }

                    ModellingHelpers.TrySetMetadata(inst, spec.VhKey, spec.Mark);
                    MepUtil.SetComments(inst, spec.Comments);

                    outcomes.Add(new PlacedMepFixtureOutcome(
                        dryRun ? -1 : inst.Id.Value,
                        dryRun ? "(dry-run)" : inst.UniqueId,
                        symbol.FamilyName,
                        symbol.Name,
                        inst.Category?.Name,
                        spec.Mark,
                        spec.VhKey,
                        true));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new PlacedMepFixtureOutcome(
                        null, null, spec.FamilyName, spec.TypeName, spec.Category, spec.Mark, spec.VhKey, false, ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var result = new PlaceMepFixturesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 6. mep.connect
// =====================================================================

internal sealed class ConnectMepElementsHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.ConnectMepElements;
    public WriteTier Tier => WriteTier.GeometryModify;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<ConnectMepElementsRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryModify);

        if (req.Connections is null || req.Connections.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "connections list cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "connect_mep_elements", dryRun, _ =>
        {
            var outcomes = new List<MepConnectionOutcome>();

            foreach (var pair in req.Connections)
            {
                var e1 = doc.GetElement(new ElementId(pair.ElementId1));
                var e2 = doc.GetElement(new ElementId(pair.ElementId2));
                if (e1 is null || e2 is null)
                {
                    outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, pair.Mode, false, null, null, "One or both MEP elements were not found."));
                    continue;
                }

                if (pair.ElementId3.HasValue && pair.ElementId3.Value > 0)
                {
                    var e3 = doc.GetElement(new ElementId(pair.ElementId3.Value));
                    if (e3 is null)
                    {
                        outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, "TeeFitting", false, null, null, $"Third element {pair.ElementId3.Value} not found."));
                        continue;
                    }

                    var (c1, c2, gap12) = MepUtil.FindClosestConnectorPair(e1, e2, req.MaxConnectorGapMm);
                    var (_, c3, _) = MepUtil.FindClosestConnectorPair(e1, e3, req.MaxConnectorGapMm);
                    if (c1 is null || c2 is null || c3 is null)
                    {
                        outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, "TeeFitting", false, null, gap12, "Could not find 3 matching unconnected connectors within maxConnectorGapMm."));
                        continue;
                    }

                    try
                    {
                        var tee = doc.Create.NewTeeFitting(c1, c2, c3);
                        outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, "TeeFitting", tee is not null, dryRun ? -1 : tee?.Id.Value, gap12));
                    }
                    catch (Exception ex)
                    {
                        outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, "TeeFitting", false, null, gap12, ex.Message));
                    }
                    continue;
                }

                var (ca, cb, gapMm) = MepUtil.FindClosestConnectorPair(e1, e2, req.MaxConnectorGapMm);
                if (ca is null || cb is null)
                {
                    outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, pair.Mode, false, null, double.IsInfinity(gapMm) ? null : gapMm,
                        $"No compatible unconnected connector pair found within {req.MaxConnectorGapMm} mm."));
                    continue;
                }

                var (ok, methodUsed, fitId, err) = MepUtil.ConnectTwo(doc, ca, cb, gapMm, pair.Mode);
                outcomes.Add(new MepConnectionOutcome(pair.ElementId1, pair.ElementId2, methodUsed, ok, dryRun && fitId.HasValue ? -1 : fitId, gapMm, err));
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryModify);
        }

        var result = new ConnectMepElementsResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            txOutcome.Value.Count(o => o.Succeeded),
            txOutcome.Value.Count(o => !o.Succeeded),
            txOutcome.UndoGroup,
            txOutcome.Value);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}
