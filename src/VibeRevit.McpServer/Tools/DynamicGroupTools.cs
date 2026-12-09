using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;
using VibeRevit.McpServer.Guides;

namespace VibeRevit.McpServer.Tools;

/// <summary>
/// Runtime tool-group loader exposed ONLY when <c>--dynamic</c> (or <c>VIBE_REVIT_DYNAMIC_GROUPS=1</c>) is active.
/// Enables 0-click on-demand loading of Revit tool groups and immediately returns the group's workflow guide.
/// </summary>
public sealed class DynamicGroupTools
{
    private readonly ToolGroupRegistry _registry;
    private readonly GuideCatalog _guides;

    public DynamicGroupTools(ToolGroupRegistry registry, GuideCatalog guides)
    {
        _registry = registry;
        _guides = guides;
    }

    [McpServerTool(Name = "core_use_groups", Title = "Load/Unload Tool Groups", ReadOnly = true, Destructive = false, Idempotent = true, OpenWorld = false)]
    [Description("Inspect or switch active Revit tool groups at runtime (triggers tools/list_changed and returns task guides). Groups: core, read, info, exp, qa, doc, mod, mep, fam. Presets: minimal, info-bim, read-qa, docs-kit, family-kit, mep-kit, modeling-kit, all.")]
    public string UseGroups(
        [Description("Groups or presets to enable (e.g., ['qa'], ['fam'], ['info','doc']).")] string[]? enable = null,
        [Description("Groups to unload to save tokens (cannot disable 'core').")] string[]? disable = null,
        [Description("Optional preset replacing active groups (minimal|info-bim|read-qa|docs-kit|family-kit|mep-kit|modeling-kit|all).")] string? preset = null,
        [Description("Include markdown workflow guides for newly enabled groups (default true).")] bool includeGuides = true)
    {
        var noMutation = (enable is null || enable.Length == 0)
            && (disable is null || disable.Length == 0)
            && string.IsNullOrWhiteSpace(preset);

        var result = noMutation
            ? _registry.DescribeStatus(includeGuides: false)
            : _registry.UpdateGroups(enable, disable, preset, includeGuides);

        return JsonSerializer.Serialize(new
        {
            ok = true,
            dynamicGroups = true,
            activeGroups = result.ActiveGroups,
            addedGroups = result.AddedGroups,
            removedGroups = result.RemovedGroups,
            warnings = result.Warnings,
            activeToolCount = result.ActiveToolCount,
            activeTools = result.ActiveTools,
            availableGroups = result.AvailableGroups,
            guides = result.Guides
        }, VibeJson.Options);
    }
}
