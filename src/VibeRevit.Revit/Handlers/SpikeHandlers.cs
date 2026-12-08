using System.Reflection;
using System.Runtime.InteropServices;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Bridge;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;
using VibeRevit.Revit.Units;

namespace VibeRevit.Revit.Handlers;

public static class SpikeHandlers
{
    public static void RegisterAll(
        CommandRegistry registry,
        RevitSafetyState safety,
        Func<CommandQueue?> getQueue,
        Func<PipeBridgeHost?> getHost)
    {
        registry.Register(new PingHandler(safety, getHost));
        registry.Register(new GetSessionInfoHandler(safety, getQueue, getHost));
        registry.Register(new GetProjectInfoHandler(safety));
        registry.Register(new CreateWallHandler(safety));
        registry.Register(new UndoLastGroupHandler(safety));
        registry.Register(new JobStatusHandler(getQueue));
        registry.Register(new CancelJobHandler(getQueue));
    }
}

internal sealed class PingHandler(RevitSafetyState safety, Func<PipeBridgeHost?> getHost) : ICommandHandler
{
    public string Method => CommandNames.Ping;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var app = ctx.UiApp.Application;
        var openCount = app.Documents.Cast<Document>().Count(d => !d.IsLinked);
        var host = getHost();
        var version = Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "2.0.0";

        var activeDoc = ctx.UiApp.ActiveUIDocument?.Document;
        host?.RefreshSessionFile(app, activeDoc?.Title);

        var data = new PingResult(
            Status: "ok",
            AddinVersion: version,
            RevitPid: Environment.ProcessId,
            PipeName: host?.PipeName ?? PipeLocations.GetPipeName(Environment.ProcessId),
            RevitVersion: app.VersionName,
            RevitVersionNumber: app.VersionNumber,
            RevitBuild: app.VersionBuild,
            DotNetRuntime: RuntimeInformation.FrameworkDescription,
            AccessMode: safety.AccessMode,
            AllowProtectedGeometry: safety.AllowProtectedGeometry,
            AllowUnsafeScript: safety.AllowUnsafeScript,
            ActiveDocument: activeDoc?.Title,
            ActiveView: ctx.UiApp.ActiveUIDocument?.ActiveView?.Name,
            OpenDocumentCount: openCount,
            TimestampUtc: DateTimeOffset.UtcNow);

        return new CommandExecutionResult(data, activeDoc?.Title);
    }
}

internal sealed class GetSessionInfoHandler(
    RevitSafetyState safety,
    Func<CommandQueue?> getQueue,
    Func<PipeBridgeHost?> getHost) : ICommandHandler
{
    public string Method => CommandNames.GetSessionInfo;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var app = ctx.UiApp.Application;
        var docs = app.Documents
            .Cast<Document>()
            .Where(d => !d.IsLinked)
            .Select(d => new OpenDocumentSummary(
                d.Title,
                d.PathName,
                d.IsFamilyDocument,
                d.IsWorkshared,
                d.IsModified,
                d.IsReadOnly,
                safety.DocumentGuard.IsProtectedDocument(d.Title, d.PathName)))
            .ToList();

        var activeDoc = ctx.UiApp.ActiveUIDocument?.Document;
        var activeView = ctx.UiApp.ActiveUIDocument?.ActiveView;
        var host = getHost();
        host?.RefreshSessionFile(app, activeDoc?.Title);

        var data = new SessionInfoResult(
            RevitPid: Environment.ProcessId,
            PipeName: host?.PipeName ?? PipeLocations.GetPipeName(Environment.ProcessId),
            RevitVersion: app.VersionName,
            RevitVersionNumber: app.VersionNumber,
            RevitBuild: app.VersionBuild,
            DotNetRuntime: RuntimeInformation.FrameworkDescription,
            AddinAccessMode: safety.AccessMode,
            ServerMaxAccessMode: safety.AccessMode, // Server overwrites with its own configured max + effective mode
            EffectiveAccessMode: safety.AccessMode,
            AllowProtectedGeometry: safety.AllowProtectedGeometry,
            AllowUnsafeScript: safety.AllowUnsafeScript,
            ActiveDocument: activeDoc?.Title,
            ActiveView: activeView?.Name,
            ActiveViewId: activeView is null ? null : activeView.Id.Value,
            LastMcpUndoGroup: safety.LastUndo.GroupName,
            RegisteredCommands: getQueue()?.RegisteredMethods.OrderBy(x => x).ToList() ?? [],
            Documents: docs);

        return new CommandExecutionResult(data, activeDoc?.Title);
    }
}

internal sealed class GetProjectInfoHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.GetProjectInfo;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new ProjectInfoRequest());
        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var pInfo = doc.IsFamilyDocument ? null : doc.ProjectInformation;
        Point3D? projectBasePoint = null;
        Point3D? surveyPoint = null;

        if (!doc.IsFamilyDocument)
        {
            try
            {
                var pbp = BasePoint.GetProjectBasePoint(doc);
                if (pbp is not null)
                {
                    projectBasePoint = RevitUnitConverter.FromInternalXyz(pbp.Position, unit);
                }

                var sp = BasePoint.GetSurveyPoint(doc);
                if (sp is not null)
                {
                    surveyPoint = RevitUnitConverter.FromInternalXyz(sp.Position, unit);
                }
            }
            catch
            {
                // Some template documents may not expose base points cleanly.
            }
        }

        var levels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .Select(l => new LevelSummary(
                l.Id.Value,
                l.UniqueId,
                l.Name,
                RevitUnitConverter.FromInternalFeetRounded(l.Elevation, unit)))
            .ToList();

        var linkCount = new FilteredElementCollector(doc)
            .OfClass(typeof(RevitLinkInstance))
            .GetElementCount();

        var data = new ProjectInfoResult(
            DocumentTitle: doc.Title,
            PathName: doc.PathName,
            IsFamilyDocument: doc.IsFamilyDocument,
            IsWorkshared: doc.IsWorkshared,
            IsModified: doc.IsModified,
            IsReadOnly: doc.IsReadOnly,
            IsProtected: safety.DocumentGuard.IsProtectedDocument(doc.Title, doc.PathName),
            ProjectName: pInfo?.Name,
            ProjectNumber: pInfo?.Number,
            BuildingName: pInfo?.BuildingName,
            ClientName: pInfo?.ClientName,
            Author: pInfo?.Author,
            Address: pInfo?.Address,
            Status: pInfo?.Status,
            IssueDate: pInfo?.IssueDate,
            OrganizationName: pInfo?.OrganizationName,
            LengthDisplayUnit: RevitUnitConverter.GetDocumentLengthUnitLabel(doc),
            ResponseUnitSystem: UnitConverter.ToShortCode(unit),
            ProjectBasePoint: projectBasePoint,
            SurveyPoint: surveyPoint,
            RevitLinkCount: linkCount,
            Levels: levels);

        return new CommandExecutionResult(data, doc.Title);
    }
}

internal sealed class CreateWallHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.CreateWall;
    public WriteTier Tier => WriteTier.GeometryNew;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<CreateWallRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        // HARD-ENFORCED IN CODE inside Revit (independent of MCP server gate!)
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.GeometryNew);

        if (doc.IsFamilyDocument)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Cannot create a project Wall in family document '{doc.Title}'.",
                suggestion: "Open a project (.rvt) scratch model such as 'Home_ARC_mcp-test.rvt.rvt'.");
        }

        var unit = RevitUnitConverter.ParseOrDefault(req.UnitSystem ?? ctx.Request.UnitSystem);
        var unitCode = UnitConverter.ToShortCode(unit);

        if (req.Height <= 0)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Wall height must be positive (got {req.Height} {unitCode}).",
                suggestion: "Provide a positive wall height, e.g., 3000 mm.");
        }

        var allLevels = new FilteredElementCollector(doc)
            .OfClass(typeof(Level))
            .Cast<Level>()
            .OrderBy(l => l.Elevation)
            .ToList();

        var level = allLevels.FirstOrDefault(l =>
            string.Equals(l.Name, req.Level?.Trim(), StringComparison.OrdinalIgnoreCase));

        if (level is null)
        {
            var available = string.Join(", ", allLevels.Select(l => $"'{l.Name}'"));
            throw new RevitCommandException(
                ErrorCodes.LevelNotFound,
                $"Level '{req.Level}' not found in '{doc.Title}'.",
                cause: $"Available levels: {available}.",
                suggestion: "Pass an exact level name returned by get_project_info.");
        }

        var allWallTypes = new FilteredElementCollector(doc)
            .OfClass(typeof(WallType))
            .Cast<WallType>()
            .Where(wt => wt.Kind == WallKind.Basic)
            .OrderBy(wt => wt.Name)
            .ToList();

        WallType? wallType;
        if (string.IsNullOrWhiteSpace(req.WallType))
        {
            var defaultId = doc.GetDefaultElementTypeId(ElementTypeGroup.WallType);
            wallType = (doc.GetElement(defaultId) as WallType) ?? allWallTypes.FirstOrDefault();
        }
        else
        {
            var query = req.WallType.Trim();
            wallType = allWallTypes.FirstOrDefault(wt => string.Equals(wt.Name, query, StringComparison.OrdinalIgnoreCase))
                       ?? allWallTypes.FirstOrDefault(wt => wt.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        if (wallType is null)
        {
            var sample = string.Join(", ", allWallTypes.Take(12).Select(wt => $"'{wt.Name}'"));
            throw new RevitCommandException(
                ErrorCodes.TypeNotFound,
                $"WallType '{req.WallType}' not found in '{doc.Title}'.",
                cause: $"Sample available Basic Wall types: {sample}.",
                suggestion: "Specify an existing wall type name or omit wallType to use the document default.");
        }

        WallLocationLine? parsedLocationLine = null;
        if (!string.IsNullOrWhiteSpace(req.LocationLine))
        {
            if (!Enum.TryParse<WallLocationLine>(req.LocationLine.Trim(), ignoreCase: true, out var locEnum))
            {
                throw new RevitCommandException(
                    ErrorCodes.InvalidArguments,
                    $"Invalid locationLine '{req.LocationLine}'.",
                    suggestion: "Valid values: WallCenterline, CoreCenterline, FinishFaceExterior, FinishFaceInterior, CoreExterior, CoreInterior.");
            }
            parsedLocationLine = locEnum;
        }

        // Optional Vietnamese SSL -> FFL finish allowance from project profile
        double appliedFinishInUserUnits = 0.0;
        if (req.UseFflBase)
        {
            var levelSpec = safety.Profile.FindLevel(level.Name);
            if (levelSpec is not null)
            {
                appliedFinishInUserUnits = UnitConverter.ConvertLength(levelSpec.FinishMm, LengthUnit.Millimeters, unit);
            }
        }

        var effectiveBaseOffset = req.BaseOffset + appliedFinishInUserUnits;
        var p0 = RevitUnitConverter.ToInternalXyz(req.Start.X, req.Start.Y, 0.0, unit);
        var p1 = RevitUnitConverter.ToInternalXyz(req.End.X, req.End.Y, 0.0, unit);
        var distFt = p0.DistanceTo(p1);
        var minFt = doc.Application.ShortCurveTolerance;

        if (distFt <= minFt)
        {
            var minUser = RevitUnitConverter.FromInternalFeetRounded(minFt, unit, 2);
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Wall start and end points are too close ({RevitUnitConverter.FromInternalFeetRounded(distFt, unit, 2)} {unitCode}).",
                cause: $"Minimum Revit curve length is {minUser} {unitCode}.",
                suggestion: "Provide distinct start and end points separated by more than the minimum curve length.");
        }

        var heightFt = RevitUnitConverter.ToInternalFeet(req.Height, unit);
        var baseOffsetFt = RevitUnitConverter.ToInternalFeet(effectiveBaseOffset, unit);
        var line = Line.CreateBound(p0, p1);
        var dryRun = req.DryRun || ctx.Request.DryRun;

        var outcome = TransactionRunner.Run(doc, "create_wall", dryRun, _ =>
        {
            var wall = Wall.Create(
                doc,
                line,
                wallType.Id,
                level.Id,
                heightFt,
                baseOffsetFt,
                flip: false,
                structural: req.Structural);

            if (parsedLocationLine.HasValue)
            {
                var locParam = wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM);
                if (locParam is not null && !locParam.IsReadOnly)
                {
                    locParam.Set((int)parsedLocationLine.Value);
                }
            }

            var actualLocLine = wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM)?.AsInteger() is int locVal
                ? ((WallLocationLine)locVal).ToString()
                : "WallCenterline";

            return new
            {
                Id = wall.Id.Value,
                wall.UniqueId,
                wall.Name,
                ActualLocationLine = actualLocLine
            };
        });

        if (outcome.Committed)
        {
            safety.RecordCommittedWrite(outcome.UndoGroup, doc.Title, WriteTier.GeometryNew);
        }

        var result = new CreateWallResult(
            Element: new ElementRef(
                outcome.Committed ? outcome.Value.Id : -1,
                outcome.Committed ? outcome.Value.UniqueId : "(dry-run-rolled-back)",
                outcome.Value.Name,
                "Walls"),
            DocumentTitle: doc.Title,
            DryRun: outcome.DryRun,
            Committed: outcome.Committed,
            WallTypeName: wallType.Name,
            WallTypeId: wallType.Id.Value,
            LevelName: level.Name,
            LevelId: level.Id.Value,
            Length: RevitUnitConverter.FromInternalFeetRounded(distFt, unit),
            Height: Math.Round(req.Height, 3),
            BaseOffset: Math.Round(effectiveBaseOffset, 3),
            UsedFflBase: req.UseFflBase,
            AppliedFflFinishOffset: Math.Round(appliedFinishInUserUnits, 3),
            Start: req.Start,
            End: req.End,
            LocationLine: outcome.Value.ActualLocationLine,
            Structural: req.Structural,
            UnitSystem: unitCode,
            UndoGroup: outcome.UndoGroup,
            Warnings: outcome.Warnings);

        return new CommandExecutionResult(result, doc.Title, outcome.UndoGroup, outcome.Warnings);
    }
}

internal sealed class UndoLastGroupHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.UndoLastMcpGroup;
    public WriteTier Tier => WriteTier.InfoWrite;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeParams(new UndoLastGroupRequest());
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        var last = safety.LastUndo;
        var requiredTier = last.Tier == WriteTier.Read ? WriteTier.InfoWrite : last.Tier;
        safety.EnforceOrThrow(doc.Title, doc.PathName, requiredTier);

        if (string.IsNullOrWhiteSpace(last.GroupName))
        {
            throw new RevitCommandException(
                ErrorCodes.UndoNotAvailable,
                "No committed MCP write has been recorded in this Revit session.",
                suggestion: "Run a committed MCP write first, or press Ctrl+Z directly in Revit.");
        }

        var activeDoc = ctx.UiApp.ActiveUIDocument?.Document;
        if (activeDoc is null || !string.Equals(activeDoc.Title, last.DocumentTitle, StringComparison.OrdinalIgnoreCase))
        {
            throw new RevitCommandException(
                ErrorCodes.UndoNotAvailable,
                $"Last MCP write '{last.GroupName}' was on '{last.DocumentTitle}', but the active Revit window is '{activeDoc?.Title ?? "(none)"}'.",
                suggestion: $"Activate '{last.DocumentTitle}' in Revit and retry, or press Ctrl+Z there.");
        }

        var undoCmdId = RevitCommandId.LookupPostableCommandId(PostableCommand.Undo);
        if (undoCmdId is null || !ctx.UiApp.CanPostCommand(undoCmdId))
        {
            throw new RevitCommandException(
                ErrorCodes.UndoNotAvailable,
                "Revit cannot post the Undo command right now.",
                suggestion: "Ensure Revit is idle (not in sketch/edit mode) and press Ctrl+Z to undo '" + last.GroupName + "'.");
        }

        ctx.UiApp.PostCommand(undoCmdId);

        var data = new UndoLastGroupResult(
            UndoPosted: true,
            LastMcpUndoGroup: last.GroupName,
            LastUndoDocument: last.DocumentTitle,
            LastWriteTimestampUtc: last.TimestampUtc,
            Note: "Posted Revit PostableCommand.Undo asynchronously. Revit executes Undo immediately after this command returns (provided no manual Revit action occurred after the MCP write).");

        return new CommandExecutionResult(data, doc.Title, last.GroupName);
    }
}

internal sealed class JobStatusHandler(Func<CommandQueue?> getQueue) : ICommandHandler
{
    public string Method => CommandNames.GetJobStatus;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var queue = getQueue();
        string? jobId = null;
        if (ctx.Request.Params.HasValue &&
            ctx.Request.Params.Value.TryGetProperty("jobId", out var el) &&
            el.ValueKind == System.Text.Json.JsonValueKind.String)
        {
            jobId = el.GetString();
        }

        if (string.IsNullOrWhiteSpace(jobId))
        {
            return new CommandExecutionResult(new { jobs = queue?.GetRecentJobs(20) ?? [] });
        }

        var job = queue?.GetJob(jobId);
        if (job is null)
        {
            throw new RevitCommandException(
                ErrorCodes.InvalidArguments,
                $"Job '{jobId}' not found.",
                suggestion: "Call job.status with no jobId to list recent jobs.");
        }
        return new CommandExecutionResult(job);
    }
}

internal sealed class CancelJobHandler(Func<CommandQueue?> getQueue) : ICommandHandler
{
    public string Method => CommandNames.CancelJob;
    public WriteTier Tier => WriteTier.Read;

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        if (!ctx.Request.Params.HasValue ||
            !ctx.Request.Params.Value.TryGetProperty("jobId", out var el) ||
            el.ValueKind != System.Text.Json.JsonValueKind.String ||
            string.IsNullOrWhiteSpace(el.GetString()))
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, "Missing required 'jobId'.");
        }

        var jobId = el.GetString()!;
        var cancelled = getQueue()?.CancelJob(jobId) ?? false;
        return new CommandExecutionResult(new { jobId, cancelled });
    }
}
