using System.IO;
using System.Text.RegularExpressions;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Electrical;
using Autodesk.Revit.DB.Mechanical;
using Autodesk.Revit.DB.Plumbing;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class FamilyConstraintAndAuditHandlers
{
    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new FamilyAddDimensionHandler(safety));
        registry.Register(new FamilyAddAlignmentHandler(safety));
        registry.Register(new FamilySetTypesHandler(safety));
        registry.Register(new FamilySetAppearanceHandler(safety));
        registry.Register(new FamilyAddMepConnectorHandler(safety));
        registry.Register(new FamilyFlexTestHandler());
        registry.Register(new FamilyLoadIntoProjectHandler(safety));
        registry.Register(new FamilyAuditHandler(safety));
    }
}

// =====================================================================
// 6. family.add_dimension
// =====================================================================

internal sealed class FamilyAddDimensionHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAddDimension;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyAddDimensionRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Reference1 is null || req.Reference2 is null)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "reference1 and reference2 are required.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_add_dimension", dryRun, _ =>
        {
            var r1 = ResolveDimReference(doc, req.Reference1);
            var r2 = ResolveDimReference(doc, req.Reference2);

            if (Math.Abs(r1.Normal.DotProduct(r2.Normal)) < 0.99)
            {
                throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    "reference1 and reference2 are not parallel and cannot be linearly dimensioned.");
            }

            var refArray = new ReferenceArray();
            refArray.Append(r1.Ref);
            refArray.Append(r2.Ref);

            if (req.Reference3 is not null)
            {
                var r3 = ResolveDimReference(doc, req.Reference3);
                if (Math.Abs(r1.Normal.DotProduct(r3.Normal)) < 0.99)
                {
                    throw new RevitCommandException(
                        ErrorCodes.InvalidArguments,
                        "reference3 is not parallel to reference1.");
                }
                refArray.Append(r3.Ref);
            }

            var view = FamilyEditorUtil.ResolveView(doc, req.ViewName, perpendicularToNormal: r1.Normal);

            Line dimLine;
            if (req.DimensionLineStart is not null && req.DimensionLineEnd is not null)
            {
                var p0 = RevitUnitConverter.ToInternalXyz(req.DimensionLineStart.X, req.DimensionLineStart.Y, req.DimensionLineStart.Z, unit);
                var p1 = RevitUnitConverter.ToInternalXyz(req.DimensionLineEnd.X, req.DimensionLineEnd.Y, req.DimensionLineEnd.Z, unit);
                dimLine = Line.CreateBound(p0, p1);
            }
            else
            {
                // Build a line along r1.Normal passing between the two reference origins
                var dir = r1.Normal.Normalize();
                var mid = (r1.Origin + r2.Origin).Multiply(0.5);
                var p0 = mid - dir.Multiply(5.0);
                var p1 = mid + dir.Multiply(5.0);
                dimLine = Line.CreateBound(p0, p1);
            }

            var dim = doc.FamilyCreate.NewLinearDimension(view, dimLine, refArray);
            if (dim is null)
            {
                throw new RevitCommandException(
                    ErrorCodes.TransactionRolledBack,
                    "Revit returned null from NewLinearDimension (references may be coincident or not visible in the selected view).");
            }

            if (req.Equality && refArray.Size >= 3)
            {
                dim.AreSegmentsEqual = true;
            }

            string? labeledName = null;
            if (!string.IsNullOrWhiteSpace(req.LabelParameterName))
            {
                var fp = FamilyEditorUtil.FindFamilyParameter(doc.FamilyManager, req.LabelParameterName);
                if (fp is null)
                {
                    throw new RevitCommandException(
                        ErrorCodes.InvalidArguments,
                        $"Family parameter '{req.LabelParameterName}' not found for dimension label.",
                        suggestion: "Add the Length parameter first with family_add_parameters.");
                }
                dim.FamilyLabel = fp;
                labeledName = fp.Definition.Name;
            }
            else if (req.Lock)
            {
                dim.IsLocked = true;
            }

            doc.Regenerate();

            double? valInUnits = dim.Value.HasValue
                ? RevitUnitConverter.FromInternalFeetRounded(dim.Value.Value, unit)
                : null;

            return (dim.Id.Value, valInUnits, dim.IsLocked, labeledName, view.Name);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (dimId, val, locked, label, viewUsed) = txOutcome.Value;
        var result = new FamilyAddDimensionResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            dimId,
            val,
            locked,
            label,
            viewUsed,
            txOutcome.UndoGroup);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static (Reference Ref, XYZ Normal, XYZ Origin) ResolveDimReference(Document doc, FamilyDimensionReference spec)
    {
        var kind = (spec.Kind ?? "ReferencePlane").Trim().ToLowerInvariant();
        if (kind is "referenceplane" or "refplane" or "plane")
        {
            if (string.IsNullOrWhiteSpace(spec.ReferencePlaneName))
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, "referencePlaneName is required when kind='ReferencePlane'.");
            }

            var rp = FamilyEditorUtil.FindReferencePlaneByName(doc, spec.ReferencePlaneName)
                ?? throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"Reference plane '{spec.ReferencePlaneName}' not found in family '{doc.Title}'.");

            var mid = (rp.BubbleEnd + rp.FreeEnd).Multiply(0.5);
            return (rp.GetReference(), rp.Normal.Normalize(), mid);
        }

        if (kind is "formface" or "face")
        {
            if (!spec.FormElementId.HasValue || spec.FormElementId.Value <= 0)
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, "formElementId is required when kind='FormFace'.");
            }

            var el = doc.GetElement(new ElementId(spec.FormElementId.Value))
                ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Form element {spec.FormElementId.Value} not found.");

            var pf = FamilyEditorUtil.FindPlanarFaceByDirection(doc, el, spec.FaceDirection ?? "+X");
            return (pf.Reference, pf.FaceNormal.Normalize(), pf.Origin);
        }

        throw new RevitCommandException(
            ErrorCodes.InvalidArguments,
            $"Unsupported dimension reference kind '{spec.Kind}'. Use 'ReferencePlane' or 'FormFace'.");
    }
}

// =====================================================================
// 7. family.add_alignment
// =====================================================================

internal sealed class FamilyAddAlignmentHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAddAlignment;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyAddAlignmentRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (req.Alignments is null || req.Alignments.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "alignments array cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_add_alignment", dryRun, _ =>
        {
            var outcomes = new List<FamilyAlignmentOutcome>();
            foreach (var spec in req.Alignments)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(spec.ReferencePlaneName))
                    {
                        outcomes.Add(new FamilyAlignmentOutcome("", spec.FormElementId, spec.FaceDirection ?? "", false, false, null, "referencePlaneName is required."));
                        continue;
                    }

                    var rp = FamilyEditorUtil.FindReferencePlaneByName(doc, spec.ReferencePlaneName);
                    if (rp is null)
                    {
                        outcomes.Add(new FamilyAlignmentOutcome(spec.ReferencePlaneName, spec.FormElementId, spec.FaceDirection ?? "", false, false, null, $"Reference plane '{spec.ReferencePlaneName}' not found."));
                        continue;
                    }

                    var form = doc.GetElement(new ElementId(spec.FormElementId));
                    if (form is null)
                    {
                        outcomes.Add(new FamilyAlignmentOutcome(spec.ReferencePlaneName, spec.FormElementId, spec.FaceDirection ?? "", false, false, null, $"Form element {spec.FormElementId} not found."));
                        continue;
                    }

                    var faceDir = string.IsNullOrWhiteSpace(spec.FaceDirection) ? "+X" : spec.FaceDirection;
                    var face = FamilyEditorUtil.FindPlanarFaceByDirection(doc, form, faceDir);
                    var view = FamilyEditorUtil.ResolveView(doc, spec.ViewName, perpendicularToNormal: rp.Normal);

                    var dim = doc.FamilyCreate.NewAlignment(view, rp.GetReference(), face.Reference);
                    if (spec.Lock && dim is not null)
                    {
                        dim.IsLocked = true;
                    }

                    outcomes.Add(new FamilyAlignmentOutcome(
                        rp.Name,
                        spec.FormElementId,
                        faceDir,
                        true,
                        dim?.IsLocked ?? false,
                        view.Name));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new FamilyAlignmentOutcome(
                        spec.ReferencePlaneName ?? "",
                        spec.FormElementId,
                        spec.FaceDirection ?? "",
                        false,
                        false,
                        null,
                        ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var result = new FamilyAddAlignmentResult(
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
// 8. family.set_types
// =====================================================================

internal sealed class FamilySetTypesHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilySetTypes;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilySetTypesRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Types is null || req.Types.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "types array cannot be empty.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_set_types", dryRun, _ =>
        {
            var fm = doc.FamilyManager;
            var outcomes = new List<FamilyTypeOutcome>();

            foreach (var spec in req.Types)
            {
                if (string.IsNullOrWhiteSpace(spec.TypeName))
                {
                    outcomes.Add(new FamilyTypeOutcome("", "failed", 0, 1, ["typeName is required."]));
                    continue;
                }

                var trimmed = spec.TypeName.Trim();
                var existing = fm.Types
                    .Cast<FamilyType>()
                    .FirstOrDefault(t => string.Equals(t.Name, trimmed, StringComparison.OrdinalIgnoreCase));

                string status;
                if (existing is not null)
                {
                    fm.CurrentType = existing;
                    status = "updated";
                }
                else
                {
                    var created = fm.NewType(trimmed);
                    fm.CurrentType = created;
                    status = "created";
                }

                var setCount = 0;
                var failCount = 0;
                var errs = new List<string>();

                if (spec.Values is not null)
                {
                    foreach (var (paramName, rawVal) in spec.Values)
                    {
                        var fp = FamilyEditorUtil.FindFamilyParameter(fm, paramName);
                        if (fp is null)
                        {
                            failCount++;
                            errs.Add($"Parameter '{paramName}' not found.");
                            continue;
                        }

                        var (ok, err) = FamilyEditorUtil.SetFamilyParameterValue(doc, fm, fp, rawVal, unit);
                        if (ok)
                        {
                            setCount++;
                        }
                        else
                        {
                            failCount++;
                            errs.Add(err ?? $"Failed to set '{paramName}'.");
                        }
                    }
                }

                outcomes.Add(new FamilyTypeOutcome(trimmed, status, setCount, failCount, errs.Count > 0 ? errs : null));
            }

            if (!string.IsNullOrWhiteSpace(req.ActiveTypeName))
            {
                var active = fm.Types
                    .Cast<FamilyType>()
                    .FirstOrDefault(t => string.Equals(t.Name, req.ActiveTypeName.Trim(), StringComparison.OrdinalIgnoreCase));
                if (active is not null)
                {
                    fm.CurrentType = active;
                }
            }

            doc.Regenerate();
            return (fm.CurrentType?.Name, outcomes);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var (activeName, typeOutcomes) = txOutcome.Value;
        var result = new FamilySetTypesResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            activeName,
            txOutcome.UndoGroup,
            typeOutcomes);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }
}

// =====================================================================
// 9. family.set_appearance
// =====================================================================

internal sealed class FamilySetAppearanceHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilySetAppearance;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilySetAppearanceRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.InfoWrite);

        if (req.Items is null || req.Items.Count == 0)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "items array cannot be empty.");
        }

        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_set_appearance", dryRun, _ =>
        {
            var fm = doc.FamilyManager;
            var outcomes = new List<FamilyAppearanceOutcome>();

            foreach (var item in req.Items)
            {
                var el = doc.GetElement(new ElementId(item.ElementId));
                if (el is null)
                {
                    outcomes.Add(new FamilyAppearanceOutcome(item.ElementId, false, null, null, false, $"Element {item.ElementId} not found."));
                    continue;
                }

                try
                {
                    string? subAssigned = null;
                    string? matAssoc = null;
                    var visUpdated = false;

                    if (!string.IsNullOrWhiteSpace(item.SubcategoryName))
                    {
                        var subCat = FamilyEditorUtil.EnsureSubcategory(doc, item.SubcategoryName);
                        if (el is GenericForm gf)
                        {
                            gf.Subcategory = subCat;
                            subAssigned = subCat.Name;
                        }
                        else
                        {
                            var subParam = el.get_Parameter(BuiltInParameter.CLINE_SUBCATEGORY);
                            if (subParam is not null && !subParam.IsReadOnly)
                            {
                                subParam.Set(subCat.Id);
                                subAssigned = subCat.Name;
                            }
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(item.MaterialParameterName))
                    {
                        var fp = FamilyEditorUtil.FindFamilyParameter(fm, item.MaterialParameterName)
                            ?? throw new RevitCommandException(
                                ErrorCodes.InvalidArguments,
                                $"Family parameter '{item.MaterialParameterName}' not found.");

                        var matParam = el.get_Parameter(BuiltInParameter.MATERIAL_ID_PARAM);
                        if (matParam is null || !fm.CanElementParameterBeAssociated(matParam))
                        {
                            throw new RevitCommandException(
                                ErrorCodes.InvalidArguments,
                                $"Element {item.ElementId} does not expose an associable Material parameter.");
                        }

                        fm.AssociateElementParameterToFamilyParameter(matParam, fp);
                        matAssoc = fp.Definition.Name;
                    }

                    var hasVisFlags =
                        item.VisibleInCoarse.HasValue ||
                        item.VisibleInMedium.HasValue ||
                        item.VisibleInFine.HasValue ||
                        item.VisibleInPlanRcpCut.HasValue ||
                        item.VisibleInFrontBack.HasValue ||
                        item.VisibleInLeftRight.HasValue ||
                        item.VisibleInTopBottom.HasValue ||
                        item.VisibleOnlyWhenCut.HasValue;

                    if (hasVisFlags && el is GenericForm form)
                    {
                        var vis = form.GetVisibility();
                        if (item.VisibleInCoarse.HasValue) vis.IsShownInCoarse = item.VisibleInCoarse.Value;
                        if (item.VisibleInMedium.HasValue) vis.IsShownInMedium = item.VisibleInMedium.Value;
                        if (item.VisibleInFine.HasValue) vis.IsShownInFine = item.VisibleInFine.Value;
                        if (item.VisibleInPlanRcpCut.HasValue) vis.IsShownInPlanRCPCut = item.VisibleInPlanRcpCut.Value;
                        if (item.VisibleInFrontBack.HasValue) vis.IsShownInFrontBack = item.VisibleInFrontBack.Value;
                        if (item.VisibleInLeftRight.HasValue) vis.IsShownInLeftRight = item.VisibleInLeftRight.Value;
                        if (item.VisibleInTopBottom.HasValue) vis.IsShownInTopBottom = item.VisibleInTopBottom.Value;
                        if (item.VisibleOnlyWhenCut.HasValue) vis.IsShownOnlyWhenCut = item.VisibleOnlyWhenCut.Value;
                        form.SetVisibility(vis);
                        visUpdated = true;
                    }

                    outcomes.Add(new FamilyAppearanceOutcome(item.ElementId, true, subAssigned, matAssoc, visUpdated));
                }
                catch (Exception ex)
                {
                    outcomes.Add(new FamilyAppearanceOutcome(item.ElementId, false, null, null, false, ex.Message));
                }
            }

            doc.Regenerate();
            return outcomes;
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.InfoWrite);
        }

        var result = new FamilySetAppearanceResult(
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
// 10. family.add_mep_connector
// =====================================================================

internal sealed class FamilyAddMepConnectorHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAddMepConnector;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyAddMepConnectorRequest>();
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (string.IsNullOrWhiteSpace(req.Domain))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "domain is required (Pipe, Duct, Electrical, Conduit, or CableTray).");
        }

        var host = doc.GetElement(new ElementId(req.HostFormElementId))
            ?? throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Host form element {req.HostFormElementId} not found.");

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var txOutcome = TransactionRunner.Run(doc, "family_add_mep_connector", dryRun, _ =>
        {
            var notes = new List<string>();
            var face = FamilyEditorUtil.FindPlanarFaceByDirection(doc, host, req.FaceDirection);
            var domainKey = req.Domain.Trim().ToLowerInvariant();
            string resolvedSystem = req.SystemType ?? "(default)";
            string resolvedProfile = req.ProfileShape ?? "Round";

            ConnectorElement conn;
            switch (domainKey)
            {
                case "pipe" or "piping" or "plumbing":
                {
                    var pipeSys = ParseEnum(req.SystemType, PipeSystemType.DomesticColdWater);
                    resolvedSystem = pipeSys.ToString();
                    resolvedProfile = "Round";
                    conn = ConnectorElement.CreatePipeConnector(doc, pipeSys, face.Reference);
                    break;
                }
                case "duct" or "hvac" or "mechanical":
                {
                    var ductSys = ParseEnum(req.SystemType, DuctSystemType.SupplyAir);
                    var profile = ParseEnum(req.ProfileShape, ConnectorProfileType.Round);
                    resolvedSystem = ductSys.ToString();
                    resolvedProfile = profile.ToString();
                    conn = ConnectorElement.CreateDuctConnector(doc, ductSys, profile, face.Reference);
                    break;
                }
                case "electrical" or "elec" or "power":
                {
                    var elecSys = ParseEnum(req.SystemType, ElectricalSystemType.PowerBalanced);
                    resolvedSystem = elecSys.ToString();
                    resolvedProfile = "None";
                    conn = ConnectorElement.CreateElectricalConnector(doc, elecSys, face.Reference);
                    break;
                }
                case "conduit":
                {
                    resolvedSystem = "Conduit";
                    resolvedProfile = "Round";
                    conn = ConnectorElement.CreateConduitConnector(doc, face.Reference);
                    break;
                }
                case "cabletray" or "cable_tray":
                {
                    resolvedSystem = "CableTray";
                    resolvedProfile = "Rectangular";
                    conn = ConnectorElement.CreateCableTrayConnector(doc, face.Reference);
                    break;
                }
                default:
                    throw new RevitCommandException(
                        ErrorCodes.InvalidArguments,
                        $"Unsupported MEP connector domain '{req.Domain}'. Use Pipe, Duct, Electrical, Conduit, or CableTray.");
            }

            // Set sizing parameters
            if (req.Diameter.HasValue && req.Diameter.Value > 0)
            {
                var diamFt = RevitUnitConverter.ToInternalFeet(req.Diameter.Value, unit);
                var dp = conn.get_Parameter(BuiltInParameter.CONNECTOR_DIAMETER);
                if (dp is not null && !dp.IsReadOnly)
                {
                    dp.Set(diamFt);
                }
                else
                {
                    var rp = conn.get_Parameter(BuiltInParameter.CONNECTOR_RADIUS);
                    if (rp is not null && !rp.IsReadOnly)
                    {
                        rp.Set(diamFt / 2.0);
                    }
                }
            }

            if (req.Width.HasValue && req.Width.Value > 0)
            {
                var wp = conn.get_Parameter(BuiltInParameter.CONNECTOR_WIDTH);
                if (wp is not null && !wp.IsReadOnly)
                {
                    wp.Set(RevitUnitConverter.ToInternalFeet(req.Width.Value, unit));
                }
            }

            if (req.Height.HasValue && req.Height.Value > 0)
            {
                var hp = conn.get_Parameter(BuiltInParameter.CONNECTOR_HEIGHT);
                if (hp is not null && !hp.IsReadOnly)
                {
                    hp.Set(RevitUnitConverter.ToInternalFeet(req.Height.Value, unit));
                }
            }

            if (!string.IsNullOrWhiteSpace(req.FlowDirection))
            {
                var flow = ParseEnum(req.FlowDirection, FlowDirectionType.Bidirectional);
                var flowParam = conn.get_Parameter(BuiltInParameter.RBS_PIPE_FLOW_DIRECTION_PARAM)
                    ?? conn.get_Parameter(BuiltInParameter.RBS_DUCT_FLOW_DIRECTION_PARAM);
                if (flowParam is not null && !flowParam.IsReadOnly)
                {
                    flowParam.Set((int)flow);
                }
                else
                {
                    notes.Add($"FlowDirection parameter not writable on {domainKey} connector.");
                }
            }

            // Optional parameter associations
            var fm = doc.FamilyManager;
            TryAssociateConnectorParam(fm, conn, BuiltInParameter.CONNECTOR_DIAMETER, req.DiameterParameterName, notes);
            TryAssociateConnectorParam(fm, conn, BuiltInParameter.CONNECTOR_WIDTH, req.WidthParameterName, notes);
            TryAssociateConnectorParam(fm, conn, BuiltInParameter.CONNECTOR_HEIGHT, req.HeightParameterName, notes);

            doc.Regenerate();

            var origin = RevitUnitConverter.FromInternalXyz(conn.Origin, unit);
            return (conn.Id.Value, resolvedSystem, resolvedProfile, origin, notes);
        });

        if (txOutcome.Committed)
        {
            safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var (connId, sysUsed, profUsed, orig, outNotes) = txOutcome.Value;
        var result = new FamilyAddMepConnectorResult(
            doc.Title,
            txOutcome.DryRun,
            txOutcome.Committed,
            connId,
            req.Domain,
            sysUsed,
            profUsed,
            orig,
            txOutcome.UndoGroup,
            outNotes.Count > 0 ? outNotes : null);

        return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
    }

    private static void TryAssociateConnectorParam(
        FamilyManager fm,
        ConnectorElement conn,
        BuiltInParameter bip,
        string? familyParamName,
        List<string> notes)
    {
        if (string.IsNullOrWhiteSpace(familyParamName))
        {
            return;
        }

        var fp = FamilyEditorUtil.FindFamilyParameter(fm, familyParamName);
        var p = conn.get_Parameter(bip);
        if (fp is not null && p is not null && fm.CanElementParameterBeAssociated(p))
        {
            fm.AssociateElementParameterToFamilyParameter(p, fp);
        }
        else
        {
            notes.Add($"Could not associate {bip} to family parameter '{familyParamName}'.");
        }
    }

    private static TEnum ParseEnum<TEnum>(string? raw, TEnum fallback) where TEnum : struct, Enum
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }
        var cleaned = raw.Trim().Replace(" ", "", StringComparison.Ordinal).Replace("_", "", StringComparison.Ordinal);
        return Enum.TryParse<TEnum>(cleaned, ignoreCase: true, out var parsed) ? parsed : fallback;
    }
}

// =====================================================================
// 11. family.flex_test (Non-destructive: runs inside rolled-back TransactionGroup)
// =====================================================================

internal sealed class FamilyFlexTestHandler : ICommandHandler
{
    public string Method => CommandNames.FamilyFlexTest;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new FamilyFlexTestRequest());
        var doc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.TargetDocument);
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);

        if (doc.IsModifiable)
        {
            throw new RevitCommandException(ErrorCodes.EditModeBlocked, $"Family '{doc.Title}' already has an active edit scope or transaction.");
        }

        var fm = doc.FamilyManager;
        var casesToRun = new List<FamilyFlexCaseSpec>();

        if (req.Cases is { Count: > 0 })
        {
            casesToRun.AddRange(req.Cases);
        }
        else if (req.TestAllTypes)
        {
            foreach (FamilyType ft in fm.Types)
            {
                if (!string.IsNullOrWhiteSpace(ft.Name))
                {
                    casesToRun.Add(new FamilyFlexCaseSpec($"Type:{ft.Name}", TypeName: ft.Name));
                }
            }
        }

        if (casesToRun.Count == 0)
        {
            casesToRun.Add(new FamilyFlexCaseSpec("CurrentState", TypeName: fm.CurrentType?.Name));
        }

        // Capture baseline bounding boxes for all GenericForm elements
        var baselineBoxes = CaptureFormBoxesMm(doc);
        var caseResults = new List<FamilyFlexCaseResult>();

        using (var tg = new TransactionGroup(doc, "MCP: family_flex_test (rolled back)"))
        {
            tg.Start();
            try
            {
                foreach (var flexCase in casesToRun)
                {
                    var failures = new FailurePreprocessor();
                    var localErrors = new List<string>();
                    var passed = true;

                    using var tx = new Transaction(doc, $"Flex: {flexCase.CaseName}");
                    var fho = tx.GetFailureHandlingOptions();
                    fho.SetFailuresPreprocessor(failures);
                    fho.SetClearAfterRollback(true);
                    fho.SetDelayedMiniWarnings(false);
                    tx.SetFailureHandlingOptions(fho);

                    try
                    {
                        tx.Start();

                        if (!string.IsNullOrWhiteSpace(flexCase.TypeName))
                        {
                            var ft = fm.Types
                                .Cast<FamilyType>()
                                .FirstOrDefault(t => string.Equals(t.Name, flexCase.TypeName.Trim(), StringComparison.OrdinalIgnoreCase));
                            if (ft is null)
                            {
                                localErrors.Add($"FamilyType '{flexCase.TypeName}' not found.");
                                passed = false;
                            }
                            else
                            {
                                fm.CurrentType = ft;
                            }
                        }

                        if (passed && flexCase.ParameterOverrides is { Count: > 0 })
                        {
                            foreach (var (paramName, rawVal) in flexCase.ParameterOverrides)
                            {
                                var fp = FamilyEditorUtil.FindFamilyParameter(fm, paramName);
                                if (fp is null)
                                {
                                    localErrors.Add($"Parameter '{paramName}' not found.");
                                    passed = false;
                                    continue;
                                }

                                var (ok, err) = FamilyEditorUtil.SetFamilyParameterValue(doc, fm, fp, rawVal, unit);
                                if (!ok)
                                {
                                    localErrors.Add(err ?? $"Failed to set '{paramName}'.");
                                    passed = false;
                                }
                            }
                        }

                        if (passed)
                        {
                            doc.Regenerate();
                            var commitStatus = tx.Commit();
                            if (commitStatus != TransactionStatus.Committed)
                            {
                                passed = false;
                                localErrors.Add($"Revit rolled back flex case (status={commitStatus}).");
                            }
                        }
                        else
                        {
                            tx.RollBack();
                        }
                    }
                    catch (Exception ex)
                    {
                        passed = false;
                        localErrors.Add(ex.Message);
                        if (tx.HasStarted())
                        {
                            try { tx.RollBack(); } catch { /* ignore */ }
                        }
                    }

                    if (failures.Errors.Count > 0)
                    {
                        passed = false;
                        localErrors.AddRange(failures.Errors);
                    }

                    var afterBoxes = CaptureFormBoxesMm(doc);
                    var (changedCount, maxDeltaMm, overallBb) = CompareBoxes(baselineBoxes, afterBoxes, unit);

                    caseResults.Add(new FamilyFlexCaseResult(
                        flexCase.CaseName,
                        passed,
                        failures.Warnings.Count,
                        localErrors.Count,
                        changedCount,
                        Math.Round(maxDeltaMm, 3),
                        overallBb,
                        failures.Warnings.Count > 0 ? failures.Warnings : null,
                        localErrors.Count > 0 ? localErrors : null));
                }
            }
            finally
            {
                // Always roll back so flex_test is strictly non-destructive
                tg.RollBack();
            }
        }

        var flexed = caseResults.Any(c => c.Passed && c.MaxDeltaMm > 0.1);
        var result = new FamilyFlexTestResult(
            doc.Title,
            caseResults.Count,
            caseResults.Count(c => c.Passed),
            caseResults.Count(c => !c.Passed),
            flexed,
            caseResults);

        return new CommandExecutionResult(result, doc.Title);
    }

    private static Dictionary<long, (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)> CaptureFormBoxesMm(Document doc)
    {
        var map = new Dictionary<long, (double, double, double, double, double, double)>();
        foreach (var form in new FilteredElementCollector(doc).OfClass(typeof(GenericForm)).Cast<GenericForm>())
        {
            var bb = form.get_BoundingBox(null);
            if (bb is null) continue;
            map[form.Id.Value] = (
                UnitConverter.FromInternalFeet(bb.Min.X, LengthUnit.Millimeters),
                UnitConverter.FromInternalFeet(bb.Min.Y, LengthUnit.Millimeters),
                UnitConverter.FromInternalFeet(bb.Min.Z, LengthUnit.Millimeters),
                UnitConverter.FromInternalFeet(bb.Max.X, LengthUnit.Millimeters),
                UnitConverter.FromInternalFeet(bb.Max.Y, LengthUnit.Millimeters),
                UnitConverter.FromInternalFeet(bb.Max.Z, LengthUnit.Millimeters));
        }
        return map;
    }

    private static (int ChangedCount, double MaxDeltaMm, BoundingBoxInfo? OverallBb) CompareBoxes(
        Dictionary<long, (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)> before,
        Dictionary<long, (double MinX, double MinY, double MinZ, double MaxX, double MaxY, double MaxZ)> after,
        LengthUnit outputUnit)
    {
        var changed = 0;
        var maxDelta = 0.0;
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, minZ = double.PositiveInfinity;
        double maxX = double.NegativeInfinity, maxY = double.NegativeInfinity, maxZ = double.NegativeInfinity;

        foreach (var (id, a) in after)
        {
            minX = Math.Min(minX, a.MinX);
            minY = Math.Min(minY, a.MinY);
            minZ = Math.Min(minZ, a.MinZ);
            maxX = Math.Max(maxX, a.MaxX);
            maxY = Math.Max(maxY, a.MaxY);
            maxZ = Math.Max(maxZ, a.MaxZ);

            if (before.TryGetValue(id, out var b))
            {
                var d = new[]
                {
                    Math.Abs(a.MinX - b.MinX), Math.Abs(a.MinY - b.MinY), Math.Abs(a.MinZ - b.MinZ),
                    Math.Abs(a.MaxX - b.MaxX), Math.Abs(a.MaxY - b.MaxY), Math.Abs(a.MaxZ - b.MaxZ)
                }.Max();

                if (d > 0.1) changed++;
                if (d > maxDelta) maxDelta = d;
            }
        }

        BoundingBoxInfo? overall = null;
        if (after.Count > 0 && !double.IsInfinity(minX))
        {
            var scale = UnitConverter.ConvertLength(1.0, LengthUnit.Millimeters, outputUnit);
            overall = new BoundingBoxInfo(
                new Point3D(Math.Round(minX * scale, 3), Math.Round(minY * scale, 3), Math.Round(minZ * scale, 3)),
                new Point3D(Math.Round(maxX * scale, 3), Math.Round(maxY * scale, 3), Math.Round(maxZ * scale, 3)));
        }

        return (changed, maxDelta, overall);
    }
}

// =====================================================================
// 12. family.load_into_project
// =====================================================================

internal sealed class FamilyLoadIntoProjectHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyLoadIntoProject;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<FamilyLoadIntoProjectRequest>();

        if (string.IsNullOrWhiteSpace(req.TargetProjectDocument))
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                "targetProjectDocument is required (e.g., 'Home_ARC_mcp-test.rvt.rvt').");
        }

        var targetDoc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetProjectDocument);
        if (targetDoc.IsFamilyDocument)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Target document '{targetDoc.Title}' is a family document; specify an open .rvt project document.");
        }

        // Hard-enforce protected production model guard on the TARGET project document!
        safety.EnforceOrThrow(targetDoc.Title, targetDoc.PathName, WriteTier.GeometryNew);

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var loadOptions = new VibeFamilyLoadOptions(req.OverwriteExisting, req.OverwriteParameterValues);

        // Mode A: load from .rfa file on disk
        if (!string.IsNullOrWhiteSpace(req.FamilyFilePath))
        {
            var path = Path.GetFullPath(req.FamilyFilePath.Trim());
            if (!File.Exists(path))
            {
                throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Family file not found at '{path}'.");
            }

            if (dryRun)
            {
                return new CommandExecutionResult(
                    new FamilyLoadIntoProjectResult(path, targetDoc.Title, true, false, Path.GetFileNameWithoutExtension(path), null, 0),
                    targetDoc.Title);
            }

            var txOutcome = TransactionRunner.Run(targetDoc, "family_load_from_file", dryRun: false, _ =>
            {
                var ok = targetDoc.LoadFamily(path, loadOptions, out var loadedFam);
                if (!ok && loadedFam is null)
                {
                    // Family may already exist identically; try locating by filename
                    var baseName = Path.GetFileNameWithoutExtension(path);
                    loadedFam = new FilteredElementCollector(targetDoc)
                        .OfClass(typeof(Family))
                        .Cast<Family>()
                        .FirstOrDefault(f => string.Equals(f.Name, baseName, StringComparison.OrdinalIgnoreCase));
                }

                var symbolNames = loadedFam is null
                    ? new List<string>()
                    : loadedFam.GetFamilySymbolIds()
                        .Select(id => targetDoc.GetElement(id)?.Name ?? "")
                        .Where(n => !string.IsNullOrEmpty(n))
                        .ToList();

                return (ok || loadedFam is not null, loadedFam?.Name, loadedFam?.Id.Value, symbolNames);
            });

            if (txOutcome.Committed)
            {
                safety.RecordCommittedWrite(txOutcome.UndoGroup, targetDoc.Title, WriteTier.GeometryNew);
            }

            var (loaded, famName, famId, symNames) = txOutcome.Value;
            return new CommandExecutionResult(
                new FamilyLoadIntoProjectResult(path, targetDoc.Title, false, loaded, famName, famId, symNames.Count, symNames),
                targetDoc.Title,
                txOutcome.UndoGroup,
                txOutcome.Warnings);
        }

        // Mode B: load from an open .rfa document in Revit
        var sourceFamDoc = FamilyEditorUtil.ResolveFamilyDocument(ctx.UiApp, req.SourceFamilyDocument);

        if (dryRun)
        {
            return new CommandExecutionResult(
                new FamilyLoadIntoProjectResult(sourceFamDoc.Title, targetDoc.Title, true, false, Path.GetFileNameWithoutExtension(sourceFamDoc.Title), null, 0),
                targetDoc.Title);
        }

        // Note: Document.LoadFamily(Document targetDoc, IFamilyLoadOptions) manages its own transaction in targetDoc.
        var family = sourceFamDoc.LoadFamily(targetDoc, loadOptions);
        var loadedSymbols = family is null
            ? new List<string>()
            : family.GetFamilySymbolIds()
                .Select(id => targetDoc.GetElement(id)?.Name ?? "")
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();

        if (family is not null)
        {
            safety.RecordCommittedWrite($"LoadFamily:{family.Name}", targetDoc.Title, WriteTier.GeometryNew);
        }

        return new CommandExecutionResult(
            new FamilyLoadIntoProjectResult(
                sourceFamDoc.Title,
                targetDoc.Title,
                DryRun: false,
                Loaded: family is not null,
                family?.Name,
                family?.Id.Value,
                loadedSymbols.Count,
                loadedSymbols),
            targetDoc.Title);
    }

    private sealed class VibeFamilyLoadOptions(bool overwriteExisting, bool overwriteParamValues) : IFamilyLoadOptions
    {
        public bool OnFamilyFound(bool familyInUse, out bool overwriteParameterValues)
        {
            overwriteParameterValues = overwriteParamValues;
            return overwriteExisting;
        }

        public bool OnSharedFamilyFound(Family sharedFamily, bool familyInUse, out FamilySource source, out bool overwriteParameterValues)
        {
            source = FamilySource.Family;
            overwriteParameterValues = overwriteParamValues;
            return overwriteExisting;
        }
    }
}

// =====================================================================
// 13. family.audit (works on BOTH .rfa Family docs AND .rvt Project docs)
// =====================================================================

internal sealed class FamilyAuditHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.FamilyAudit;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new FamilyAuditRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        return doc.IsFamilyDocument
            ? AuditFamilyDocument(doc, req)
            : AuditProjectDocument(doc, req, safety.Profile);
    }

    private static CommandExecutionResult AuditFamilyDocument(Document doc, FamilyAuditRequest req)
    {
        var fm = doc.FamilyManager;
        var allParams = fm.Parameters.Cast<FamilyParameter>().ToList();
        var sharedCount = allParams.Count(p => p.IsShared);
        var formulaParams = allParams.Where(p => !string.IsNullOrWhiteSpace(p.Formula)).ToList();

        var types = fm.Types.Cast<FamilyType>().Where(t => !string.IsNullOrWhiteSpace(t.Name)).ToList();
        var refPlanes = new FilteredElementCollector(doc).OfClass(typeof(ReferencePlane)).Cast<ReferencePlane>().ToList();
        var dims = new FilteredElementCollector(doc).OfClass(typeof(Dimension)).Cast<Dimension>().ToList();
        var forms = new FilteredElementCollector(doc).OfClass(typeof(GenericForm)).Cast<GenericForm>().ToList();
        var connectors = new FilteredElementCollector(doc).OfClass(typeof(ConnectorElement)).Cast<ConnectorElement>().ToList();
        var nestedInstances = new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>().ToList();

        var labeledParamIds = new HashSet<long>();
        var constrainedElementIds = new HashSet<long>();
        var labeledDimCount = 0;
        var lockedDimCount = 0;

        foreach (var d in dims)
        {
            var isLocked = false;
            try { isLocked = d.IsLocked; } catch { /* multi-segment dimensions cannot be locked as a whole */ }

            FamilyParameter? familyLabel = null;
            try { familyLabel = d.FamilyLabel; } catch { /* alignment & non-labelable dimensions throw InvalidOperationException */ }

            var areEqual = false;
            try { areEqual = d.AreSegmentsEqual; } catch { /* single-segment dimensions throw InvalidOperationException */ }

            if (isLocked) lockedDimCount++;
            if (familyLabel is not null)
            {
                labeledDimCount++;
                labeledParamIds.Add(familyLabel.Id.Value);
            }

            if (isLocked || familyLabel is not null || areEqual)
            {
                foreach (Reference r in d.References)
                {
                    if (r is not null && r.ElementId != ElementId.InvalidElementId)
                    {
                        constrainedElementIds.Add(r.ElementId.Value);
                    }
                }
            }
        }

        // Also count elements driven by associated element parameters (e.g., Extrusion Start/End Offset)
        foreach (var fp in allParams)
        {
            foreach (Parameter assoc in fp.AssociatedParameters)
            {
                if (assoc?.Element is not null)
                {
                    constrainedElementIds.Add(assoc.Element.Id.Value);
                }
            }
        }

        // Unused user-defined parameters (exclude built-in/system parameters whose InternalDefinition.BuiltInParameter != INVALID)
        var allFormulasCombined = formulaParams.Select(p => p.Formula ?? "").ToList();
        var unusedParams = new List<string>();
        foreach (var fp in allParams)
        {
            var isBuiltIn = fp.Definition is InternalDefinition idDef && idDef.BuiltInParameter != BuiltInParameter.INVALID;
            if (isBuiltIn) continue;

            var isLabeled = labeledParamIds.Contains(fp.Id.Value);
            var isAssociated = fp.AssociatedParameters.Size > 0;
            var hasFormula = !string.IsNullOrWhiteSpace(fp.Formula);
            var name = fp.Definition.Name;
            var referencedInOtherFormula = allFormulasCombined.Any(f =>
                !string.IsNullOrWhiteSpace(f) &&
                Regex.IsMatch(f, $@"\b{Regex.Escape(name)}\b", RegexOptions.IgnoreCase));

            if (!isLabeled && !isAssociated && !hasFormula && !referencedInOtherFormula)
            {
                unusedParams.Add(name);
            }
        }

        var unconstrainedFormIds = forms
            .Where(f => !constrainedElementIds.Contains(f.Id.Value))
            .Select(f => f.Id.Value)
            .ToList();

        long? fileSize = null;
        if (!string.IsNullOrWhiteSpace(doc.PathName) && File.Exists(doc.PathName))
        {
            try { fileSize = new FileInfo(doc.PathName).Length; } catch { /* ignore */ }
        }

        var solidCount = forms.Count(f => f.IsSolid);
        var voidCount = forms.Count(f => !f.IsSolid);

        var (rating, findings) = FamilyHelpers.EvaluateFamilyAudit(
            fileSize,
            req.OversizedFileThresholdBytes,
            req.HighComplexityFormThreshold,
            solidCount,
            voidCount,
            types.Count,
            allParams.Count,
            unusedParams,
            unconstrainedFormIds);

        var detail = new FamilyDocAuditDetail(
            doc.Title,
            doc.OwnerFamily?.FamilyCategory?.Name,
            fileSize,
            allParams.Count,
            sharedCount,
            formulaParams.Count,
            types.Count,
            refPlanes.Count,
            refPlanes.Count(rp => !string.IsNullOrWhiteSpace(rp.Name)),
            dims.Count,
            labeledDimCount,
            lockedDimCount,
            solidCount,
            voidCount,
            connectors.Count,
            nestedInstances.Count,
            unusedParams,
            unconstrainedFormIds,
            findings,
            rating);

        var result = new FamilyAuditResult(
            doc.Title,
            DocumentMode: "FamilyDocument",
            FamilyDetail: detail,
            SummaryNotes:
            [
                "Unconstrained-form detection checks locked alignments, labeled dimensions, and associated parameters; run family_flex_test to definitively verify parametric behavior."
            ]);

        return new CommandExecutionResult(result, doc.Title);
    }

    private static CommandExecutionResult AuditProjectDocument(Document doc, FamilyAuditRequest req, ProjectProfile profile)
    {
        // Single pass to count placed instances per Family Id
        var instanceCounts = new Dictionary<long, int>();
        foreach (var fi in new FilteredElementCollector(doc).OfClass(typeof(FamilyInstance)).Cast<FamilyInstance>())
        {
            var famId = fi.Symbol?.Family?.Id.Value;
            if (famId.HasValue)
            {
                instanceCounts[famId.Value] = instanceCounts.GetValueOrDefault(famId.Value) + 1;
            }
        }

        var rawPrefix = string.IsNullOrWhiteSpace(profile.NamingStandard.Prefix) ? "HNP" : profile.NamingStandard.Prefix.TrimEnd('_');
        var prefix = $"{rawPrefix}_";
        var families = new FilteredElementCollector(doc).OfClass(typeof(Family)).Cast<Family>().ToList();
        var entries = new List<ProjectFamilyAuditEntry>();
        var totalMatching = 0;

        foreach (var fam in families)
        {
            var catName = fam.FamilyCategory?.Name ?? "(Uncategorized)";
            if (!string.IsNullOrWhiteSpace(req.CategoryFilter) &&
                !catName.Contains(req.CategoryFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(req.NameFilter) &&
                !fam.Name.Contains(req.NameFilter.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            totalMatching++;
            var typeCount = fam.GetFamilySymbolIds().Count;
            var placed = instanceCounts.GetValueOrDefault(fam.Id.Value);
            var followsNaming = fam.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

            var findings = new List<string>();
            if (fam.IsInPlace)
            {
                findings.Add("In-place family (hurts reuse/performance; prefer loadable .rfa).");
            }
            if (placed == 0)
            {
                findings.Add("Unused loaded family (0 placed instances in model).");
            }
            if (typeCount > 20)
            {
                findings.Add($"High type count ({typeCount} types); consider a Type Catalog (.txt).");
            }
            if (!followsNaming)
            {
                findings.Add($"Name does not start with project prefix '{prefix}'.");
            }

            entries.Add(new ProjectFamilyAuditEntry(
                fam.Id.Value,
                fam.Name,
                catName,
                fam.IsInPlace,
                fam.IsEditable,
                typeCount,
                placed,
                followsNaming,
                findings));
        }

        var ordered = entries
            .OrderByDescending(e => e.Findings.Count)
            .ThenByDescending(e => e.IsInPlace)
            .ThenBy(e => e.PlacedInstanceCount)
            .ThenBy(e => e.FamilyName, StringComparer.OrdinalIgnoreCase)
            .Take(Math.Clamp(req.Limit, 1, 500))
            .ToList();

        var flagged = entries.Count(e => e.Findings.Count > 0);
        var result = new FamilyAuditResult(
            doc.Title,
            DocumentMode: "ProjectDocument",
            TotalProjectFamilies: totalMatching,
            FlaggedProjectFamilies: flagged,
            ProjectFamilies: ordered,
            SummaryNotes:
            [
                $"Audited {totalMatching} loaded families in '{doc.Title}': {entries.Count(e => e.IsInPlace)} in-place, {entries.Count(e => e.PlacedInstanceCount == 0)} unused, {entries.Count(e => !e.FollowsNamingConvention)} non-{prefix} named.",
                "To inspect internal unused parameters, form count, file size, and flex behavior of a specific family, open its .rfa in the Family Editor and run audit_families + family_flex_test."
            ]);

        return new CommandExecutionResult(result, doc.Title);
    }
}
