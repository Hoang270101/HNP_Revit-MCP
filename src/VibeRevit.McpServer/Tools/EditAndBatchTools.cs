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

    [McpServerTool(Name = "move_elements", Title = "Move Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Translate elements by (dx, dy, dz) in unitSystem. Hard-blocked on protected production models; requires confirmToken when moving >20 elements.")]
    public Task<string> MoveElementsAsync(
        [Description("64-bit ElementIds to move.")] long[] elementIds,
        [Description("Delta X in unitSystem.")] double dx,
        [Description("Delta Y in unitSystem.")] double dy,
        [Description("Delta Z in unitSystem (default 0).")] double dz = 0.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk moves (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new MoveElementsRequest(ids, dx, dy, dz, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("move_elements", CommandNames.MoveElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "copy_elements", Title = "Copy Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Copy elements by translation (dx, dy, dz) and return the new 64-bit ElementRefs. Hard-blocked on protected production models.")]
    public Task<string> CopyElementsAsync(
        [Description("64-bit ElementIds to copy.")] long[] elementIds,
        [Description("Delta X in unitSystem.")] double dx,
        [Description("Delta Y in unitSystem.")] double dy,
        [Description("Delta Z in unitSystem (default 0).")] double dz = 0.0,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk copies (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new CopyElementsRequest(ids, dx, dy, dz, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("copy_elements", CommandNames.CopyElements, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "rotate_elements", Title = "Rotate Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Rotate elements around a vertical Z axis through center (x, y) by angleDeg degrees. Hard-blocked on protected production models.")]
    public Task<string> RotateElementsAsync(
        [Description("64-bit ElementIds to rotate.")] long[] elementIds,
        [Description("Rotation center point (x, y) in unitSystem.")] Point2D center,
        [Description("Counter-clockwise rotation angle in degrees.")] double angleDeg,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk rotations (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new RotateElementsRequest(ids, center, angleDeg, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("rotate_elements", CommandNames.RotateElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "mirror_elements", Title = "Mirror Elements", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Mirror elements across a vertical 2D axis line (axisStart -> axisEnd), either copying (copy=true) or moving in place (copy=false). Hard-blocked on protected production models.")]
    public Task<string> MirrorElementsAsync(
        [Description("64-bit ElementIds to mirror.")] long[] elementIds,
        [Description("Mirror axis start point in unitSystem.")] Point2D axisStart,
        [Description("Mirror axis end point in unitSystem.")] Point2D axisEnd,
        [Description("Keep originals and create mirrored copies (default true).")] bool copy = true,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk mirror (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var tier = copy ? WriteTier.GeometryNew : WriteTier.GeometryModify;
        var req = new MirrorElementsRequest(ids, axisStart, axisEnd, copy, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("mirror_elements", CommandNames.MirrorElements, tier, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "array_elements", Title = "Array Elements (Linear / Radial)", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Create a linear or radial array of elements (unassociated copies). Hard-blocked on protected production models.")]
    public Task<string> ArrayElementsAsync(
        [Description("64-bit ElementIds to array.")] long[] elementIds,
        [Description("Array kind: 'linear' or 'radial'.")] string kind,
        [Description("Total number of items including original (>= 2).")] int count,
        [Description("Linear spacing/total X in unitSystem.")] double dx = 0.0,
        [Description("Linear spacing/total Y in unitSystem.")] double dy = 0.0,
        [Description("Linear spacing/total Z in unitSystem.")] double dz = 0.0,
        [Description("Radial center point (required for radial array).")] Point2D? center = null,
        [Description("Radial angle in degrees (default 90).")] double angleDeg = 90.0,
        [Description("If true, vector/angle is to the Last member; if false (default), to the Second member.")] bool anchorToLast = false,
        [Description("Optional graphical View ElementId (defaults to active view).")] long? viewId = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk arrays (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new ArrayElementsRequest(ids, kind, count, dx, dy, dz, center, angleDeg, anchorToLast, viewId, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("array_elements", CommandNames.ArrayElements, WriteTier.GeometryNew, req, targetDocument, dryRun, affectedCount: ids.Length * Math.Max(1, count - 1), confirmToken: confirmToken, unitSystem: unitSystem, ct: ct);
    }

    [McpServerTool(Name = "delete_elements", Title = "Delete Elements (Destructive)", ReadOnly = false, Destructive = true, Idempotent = false, OpenWorld = false)]
    [Description("Delete elements by 64-bit ElementId and report all cascaded deleted IDs. Defaults to dryRun=true; requires confirmToken when deleting more than threshold elements. Hard-blocked on protected production models.")]
    public Task<string> DeleteElementsAsync(
        [Description("64-bit ElementIds to delete.")] long[] elementIds,
        [Description("Defaults to TRUE for safety: previews cascaded deletions inside Revit, rolls back, and issues confirmToken when > threshold.")] bool dryRun = true,
        [Description("Confirmation token from dryRun=true when deleting more than threshold elements.")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new DeleteElementsRequest(ids, dryRun, confirmToken, targetDocument);
        return _exec.ExecuteWriteAsync("delete_elements", CommandNames.DeleteElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, ct: ct);
    }

    [McpServerTool(Name = "join_unjoin_elements", Title = "Join / Unjoin / Switch Join Order", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Join, unjoin, or switch join order for pairs of overlapping Revit elements. Hard-blocked on protected production models.")]
    public Task<string> JoinUnjoinElementsAsync(
        [Description("Element pairs [{idA, idB}] to join/unjoin.")] ElementPairSpec[] pairs,
        [Description("Operation: 'join' (default), 'unjoin', or 'switch_order'.")] string operation = "join",
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var list = pairs ?? [];
        var req = new JoinUnjoinRequest(list, operation, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("join_unjoin_elements", CommandNames.JoinUnjoinElements, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: list.Length, ct: ct);
    }

    [McpServerTool(Name = "change_type", Title = "Change Element Type", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Change elements to another compatible ElementType via ChangeTypeId. Hard-blocked on protected production models (use fix_wall_finish_side for zero-shift wall finish swaps).")]
    public Task<string> ChangeTypeAsync(
        [Description("64-bit ElementIds to swap.")] long[] elementIds,
        [Description("Exact target ElementType name.")] string targetTypeName,
        [Description("Optional exact target FamilyName to disambiguate.")] string? targetFamilyName = null,
        [Description("Preview and roll back.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true for bulk swaps (>20 elements).")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = elementIds ?? [];
        var req = new ChangeTypeRequest(ids, targetTypeName, targetFamilyName, dryRun, confirmToken, targetDocument);
        return _exec.ExecuteWriteAsync("change_type", CommandNames.ChangeType, WriteTier.GeometryModify, req, targetDocument, dryRun, affectedCount: ids.Length, confirmToken: confirmToken, ct: ct);
    }

    [McpServerTool(Name = "fix_wall_finish_side", Title = "Fix Wall Finish Side (Zero-Shift, No Wall.Flip)", ReadOnly = false, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Non-destructive replacement for Wall.Flip(): swaps wall(s) to an identical-thickness reversed WallType (e.g., HNP_WA_*_Rev) via ChangeTypeId (safe on Pinned walls) and enforces MaxWallShift <= 0.0001 mm and MaxInsertShift <= 0.0001 mm (auto-rolls back on any shift). Allowed in InfoWrite mode; defaults to dryRun=true.")]
    public Task<string> FixWallFinishSideAsync(
        [Description("64-bit Wall ElementIds whose finish side needs reversing.")] long[] wallIds,
        [Description("Optional explicit target WallType name (must have identical total thickness).")] string? targetWallTypeName = null,
        [Description("Automatically duplicate and reverse CompoundStructure layers into '<Type>_Rev' if target doesn't exist (default true).")] bool autoCreateReversedType = true,
        [Description("Suffix toggled for reversed types (default '_Rev').")] string reversedSuffix = "_Rev",
        [Description("Maximum allowed wall/insert bounding-box shift in mm (default 0.0001 mm = 0.0000 mm).")] double maxAllowedShiftMm = 0.0001,
        [Description("Defaults to TRUE: previews shift measurements and rolls back first.")] bool dryRun = true,
        [Description("Optional target document title.")] string? targetDocument = null,
        CancellationToken ct = default)
    {
        var ids = wallIds ?? [];
        var req = new FixWallFinishSideRequest(ids, targetWallTypeName, autoCreateReversedType, reversedSuffix, maxAllowedShiftMm, dryRun, targetDocument);
        return _exec.ExecuteWriteAsync("fix_wall_finish_side", CommandNames.FixWallFinishSide, WriteTier.InfoWrite, req, targetDocument, dryRun, affectedCount: ids.Length, ct: ct);
    }

    [McpServerTool(Name = "batch_execute", Title = "Execute Atomic Multi-Step Batch", ReadOnly = false, Destructive = false, Idempotent = false, OpenWorld = false)]
    [Description("Execute multiple pipe commands sequentially inside ONE atomic 'MCP: batch_execute' TransactionGroup (all commit together or all roll back together). Enforces the highest WriteTier across all steps.")]
    public Task<string> BatchExecuteAsync(
        [Description("Ordered steps [{method, params}] using internal command names (e.g., 'model.create_walls', 'params.set').")] BatchStepSpec[] steps,
        [Description("If true, executes all steps sequentially and rolls the entire TransactionGroup back for an exact multi-step preview.")] bool dryRun = false,
        [Description("Confirmation token from dryRun=true when batch exceeds threshold steps.")] string? confirmToken = null,
        [Description("Optional target document title.")] string? targetDocument = null,
        [Description("Length unit: mm (default), cm, m, ft, or in.")] string? unitSystem = null,
        CancellationToken ct = default)
    {
        var list = steps ?? [];
        var tier = ClassifyBatchTier(list);
        var req = new BatchExecuteRequest(list, dryRun, confirmToken, targetDocument, unitSystem ?? _exec.Safety.Config.DefaultUnitSystem);
        return _exec.ExecuteWriteAsync("batch_execute", CommandNames.BatchExecute, tier, req, targetDocument, dryRun, affectedCount: list.Length, confirmToken: confirmToken, unitSystem: unitSystem, timeoutMs: 180_000, ct: ct);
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
                _ when m.StartsWith("edit.") => WriteTier.GeometryModify,
                _ when m.StartsWith("model.") || m == CommandNames.CreateWall => WriteTier.GeometryNew,
                _ when m.StartsWith("params.set") || m.StartsWith("params.ensure") || m.StartsWith("params.apply") ||
                       m.StartsWith("materials.upsert") || m.StartsWith("finishes.") || m == CommandNames.CreateSchedule => WriteTier.InfoWrite,
                _ when m == CommandNames.AutoFix => WriteTier.GeometryModify, // conservative on server side
                _ => WriteTier.Read
            };
            if ((int)stepTier > (int)highest) highest = stepTier;
        }
        return highest;
    }
}
