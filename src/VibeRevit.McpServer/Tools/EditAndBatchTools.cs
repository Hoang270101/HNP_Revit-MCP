using System.ComponentModel;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;

namespace VibeRevit.McpServer.Tools;

[McpServerToolType]
public sealed class EditAndBatchTools
{
    private readonly ToolExecutor _exec;

    public EditAndBatchTools(ToolExecutor exec)
    {
        _exec = exec;
    }

    [McpServerTool(Name = "mod_move", Title = "Move Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Translate elements by (dx, dy, dz). Scratch models only; >20 requires confirmToken.")]
    public Task<string> MoveElementsAsync(
        long[] elementIds,
        double dx,
        double dy,
        double dz = 0.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new MoveElementsRequest(ids, dx, dy, dz, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_move", CommandNames.MoveElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_copy", Title = "Copy Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Copy elements by (dx, dy, dz) and return new ElementRefs. Scratch models only.")]
    public Task<string> CopyElementsAsync(
        long[] elementIds,
        double dx,
        double dy,
        double dz = 0.0,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new CopyElementsRequest(ids, dx, dy, dz, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_copy", CommandNames.CopyElements, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_rotate", Title = "Rotate Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Rotate elements around vertical Z axis through center by angleDeg. Scratch models only.")]
    public Task<string> RotateElementsAsync(
        long[] elementIds,
        Point2D center,
        double angleDeg,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new RotateElementsRequest(ids, center, angleDeg, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_rotate", CommandNames.RotateElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_mirror", Title = "Mirror Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Mirror elements across 2D axis (copy=true or in-place). Scratch models only.")]
    public Task<string> MirrorElementsAsync(
        long[] elementIds,
        Point2D axisStart,
        Point2D axisEnd,
        bool copy = true,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var tier = copy ? WriteTier.GeometryNew : WriteTier.GeometryModify;
        var req = new MirrorElementsRequest(ids, axisStart, axisEnd, copy, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_mirror", CommandNames.MirrorElements, tier, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_array", Title = "Array Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create unassociated linear or radial array. Scratch models only.")]
    public Task<string> ArrayElementsAsync(
        long[] elementIds,
        [Description("linear|radial.")] string kind,
        int count,
        double dx = 0.0,
        double dy = 0.0,
        double dz = 0.0,
        Point2D? center = null,
        double angleDeg = 90.0,
        bool anchorToLast = false,
        long? viewId = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new ArrayElementsRequest(ids, kind, count, dx, dy, dz, center, angleDeg, anchorToLast, viewId, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_array", CommandNames.ArrayElements, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: ids.Length * Math.Max(1, count - 1), confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mod_delete", Title = "Delete Elements", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Delete elements reporting cascaded IDs (default dryRun=true; >20 confirmToken). Scratch models only.")]
    public Task<string> DeleteElementsAsync(
        long[] elementIds,
        [Description("Dry-run preview (default true).")] bool dryRun = true,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new DeleteElementsRequest(ids, dryRun, confirmToken, targetDocument);
        return _exec.ExecuteWriteAsync("mod_delete", CommandNames.DeleteElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, ct: ct);
    }

    [McpServerTool(Name = "mod_join_unjoin", Title = "Join / Unjoin Elements", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Join, unjoin, or switch join order for element pairs. Scratch models only.")]
    public Task<string> JoinUnjoinElementsAsync(
        ElementPairSpec[] pairs,
        [Description("join|unjoin|switch_order.")] string operation = "join",
        [Description("Dry-run preview.")] bool dryRun = false,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = pairs ?? [];
        var req = new JoinUnjoinRequest(list, operation, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("mod_join_unjoin", CommandNames.JoinUnjoinElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }

    [McpServerTool(Name = "mod_change_type", Title = "Change Element Type", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Swap elements to another compatible ElementType (use info_fix_wall_finish_side for walls). Scratch models only.")]
    public Task<string> ChangeTypeAsync(
        long[] elementIds,
        string targetTypeName,
        string? targetFamilyName = null,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new ChangeTypeRequest(ids, targetTypeName, targetFamilyName, dryRun, confirmToken, targetDocument);
        return _exec.ExecuteWriteAsync("mod_change_type", CommandNames.ChangeType, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, ct: ct);
    }

    [McpServerTool(Name = "info_fix_wall_finish_side", Title = "Zero-Shift Wall Finish Fix", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Zero-shift replacement for Wall.Flip(): swaps to identical-thickness _Rev WallType (safe on Pinned walls, enforces <=0.0001mm shift, default dryRun=true, InfoWrite).")]
    public Task<string> FixWallFinishSideAsync(
        long[] wallIds,
        string? targetWallTypeName = null,
        bool autoCreateReversedType = true,
        string reversedSuffix = "_Rev",
        double maxAllowedShiftMm = 0.0001,
        [Description("Dry-run preview (default true).")] bool dryRun = true,
        [Description("Target doc.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = wallIds ?? [];
        var req = new FixWallFinishSideRequest(ids, targetWallTypeName, autoCreateReversedType, reversedSuffix, maxAllowedShiftMm, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("info_fix_wall_finish_side", CommandNames.FixWallFinishSide, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: ids.Length, ct: ct);
    }

    [McpServerTool(Name = "mod_batch", Title = "Atomic Batch Execute", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Run multiple commands atomically in one TransactionGroup (rolls back all on error or dryRun).")]
    public Task<string> BatchExecuteAsync(
        BatchStepSpec[] steps,
        [Description("Dry-run preview.")] bool dryRun = false,
        string? confirmToken = null,
        [Description("Target doc.")] string? targetDocument = null,
        [Description("Unit (mm/cm/m/ft/in).")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = steps ?? [];
        var tier = ClassifyBatchTier(list);
        var req = new BatchExecuteRequest(list, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mod_batch", CommandNames.BatchExecute, tier, req, targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, timeoutMs: 180_000, ct: ct);
    }

    private static WriteTier ClassifyBatchTier(BatchStepSpec[] steps)
    {
        var highest = WriteTier.Read;
        foreach (var s in steps)
        {
            var m = (s.Method ?? "").Trim().ToLowerInvariant();
            var stepTier = m switch
            {
                _ when m == CommandNames.FixWallFinishSide => WriteTier.InfoWrite,
                _ when m.StartsWith("edit.") || m == CommandNames.ConnectMepElements => WriteTier.GeometryModify,
                _ when m.StartsWith("model.") || m.StartsWith("mep.create") || m == CommandNames.PlaceMepFixtures || m == CommandNames.CreateWall => WriteTier.GeometryNew,
                _ when m.StartsWith("params.set") || m.StartsWith("params.ensure") || m.StartsWith("params.apply") ||
                       m.StartsWith("materials.upsert") || m.StartsWith("finishes.") || m == CommandNames.CreateSchedule || m.StartsWith("doc.") => WriteTier.InfoWrite,
                _ when m == CommandNames.AutoFix => WriteTier.GeometryModify,
                _ => WriteTier.Read
            };
            if ((int)stepTier > (int)highest) highest = stepTier;
        }
        return highest;
    }
}
