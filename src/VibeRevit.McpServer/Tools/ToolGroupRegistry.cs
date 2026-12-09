using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using VibeRevit.Logic;
using VibeRevit.McpServer.Guides;
using VibeRevit.McpServer.Prompts;
using VibeRevit.McpServer.Resources;
using VibeRevit.McpServer.Safety;

namespace VibeRevit.McpServer.Tools;

public sealed record GroupCatalogEntry(string Group, string Prefix, int ToolCount, bool Active, string Description);

public sealed record GroupUpdateResult(
    string[] ActiveGroups,
    string[] AddedGroups,
    string[] RemovedGroups,
    string[] Warnings,
    int ActiveToolCount,
    string[] ActiveTools,
    GroupCatalogEntry[] AvailableGroups,
    Dictionary<string, string>? Guides);

/// <summary>
/// Builds and manages the filtered MCP Tool, Resource, and Prompt collections for a server instance.
/// Supports both static multi-server groups (<c>--groups info</c>) and live runtime group toggling
/// (<c>--dynamic</c> via <c>core_use_groups</c>, emitting <c>notifications/tools/list_changed</c>).
/// </summary>
public sealed class ToolGroupRegistry
{
    public static readonly IReadOnlyList<Type> AllToolTypes =
    [
        typeof(SpikeTools),
        typeof(QueryTools),
        typeof(InfoWriteTools),
        typeof(ScheduleAndExportTools),
        typeof(ModelCheckTools),
        typeof(ModellingTools),
        typeof(EditAndBatchTools),
        typeof(FamilyTools),
        typeof(MepTools),
        typeof(DocumentationAndScriptTools)
    ];

    private readonly object _sync = new();
    private readonly ToolServerOptions _options;
    private readonly ServerSafetyConfig _safetyConfig;
    private readonly GuideCatalog _guides;

    private readonly Dictionary<string, List<McpServerTool>> _toolsByGroup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<McpServerResource>> _resourcesByGroup = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<McpServerPrompt>> _promptsByGroup = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _activeGroups = new(StringComparer.OrdinalIgnoreCase);
    private readonly McpServerTool? _dynamicToggleTool;

    public McpServerPrimitiveCollection<McpServerTool> ToolCollection { get; } = new();
    public McpServerResourceCollection ResourceCollection { get; } = new();
    public McpServerPrimitiveCollection<McpServerPrompt> PromptCollection { get; } = new();

    public ToolServerOptions Options => _options;

    public ToolGroupRegistry(
        IServiceProvider services,
        ToolServerOptions options,
        ServerSafetyConfig safetyConfig,
        GuideCatalog guides,
        HousePlanResources housePlanResources)
    {
        _options = options;
        _safetyConfig = safetyConfig;
        _guides = guides;

        foreach (var group in ToolGroupCatalog.AllGroups)
        {
            _toolsByGroup[group] = [];
            _resourcesByGroup[group] = [];
            _promptsByGroup[group] = [];
        }

        BuildAllTools(services);
        BuildAllResources(services, housePlanResources);
        BuildAllPrompts(services);

        if (_options.DynamicGroupsEnabled)
        {
            var dynamicTools = new DynamicGroupTools(this, _guides);
            var method = typeof(DynamicGroupTools).GetMethod(nameof(DynamicGroupTools.UseGroups))!;
            _dynamicToggleTool = McpServerTool.Create(method, dynamicTools, new McpServerToolCreateOptions
            {
                Services = services
            });
        }

        foreach (var g in _options.EnabledGroups)
        {
            if (string.Equals(g, ToolGroupCatalog.Dev, StringComparison.OrdinalIgnoreCase) && !_safetyConfig.AllowUnsafeScript)
            {
                continue;
            }
            _activeGroups.Add(g);
        }

        SyncCollectionsLocked();
    }

    public IReadOnlyList<string> GetActiveGroups()
    {
        lock (_sync)
        {
            return OrderedGroups(_activeGroups);
        }
    }

    public GroupUpdateResult DescribeStatus(bool includeGuides = false)
    {
        lock (_sync)
        {
            return BuildResultLocked([], [], [], includeGuides ? OrderedGroups(_activeGroups) : []);
        }
    }

    public GroupUpdateResult UpdateGroups(string[]? enable, string[]? disable, string? preset, bool includeGuides = true)
    {
        lock (_sync)
        {
            var warnings = new List<string>();
            var before = new HashSet<string>(_activeGroups, StringComparer.OrdinalIgnoreCase);
            var next = new HashSet<string>(before, StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(preset))
            {
                var trimmed = preset.Trim();
                if (!ToolGroupCatalog.Presets.ContainsKey(trimmed) && ToolGroupCatalog.NormalizeGroupToken(trimmed) is null)
                {
                    warnings.Add($"Unknown preset '{trimmed}'. Valid presets: {string.Join(", ", ToolGroupCatalog.Presets.Keys)}.");
                }
                else
                {
                    next = ToolGroupCatalog.ParseGroups(trimmed, _safetyConfig.AllowUnsafeScript);
                    next.Add(ToolGroupCatalog.Core);
                    if (string.Equals(trimmed, "all", StringComparison.OrdinalIgnoreCase) && !_safetyConfig.AllowUnsafeScript)
                    {
                        warnings.Add("Group 'dev' (dev_run_script) stays hidden unless VIBE_REVIT_ALLOW_SCRIPT=1.");
                    }
                }
            }

            if (enable is { Length: > 0 })
            {
                foreach (var raw in enable)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var token = raw.Trim();
                    var norm = ToolGroupCatalog.NormalizeGroupToken(token);
                    if (norm is not null)
                    {
                        if (norm == ToolGroupCatalog.Dev && !_safetyConfig.AllowUnsafeScript)
                        {
                            warnings.Add("Cannot enable 'dev' (dev_run_script) unless VIBE_REVIT_ALLOW_SCRIPT=1.");
                            continue;
                        }
                        next.Add(norm);
                        continue;
                    }

                    if (ToolGroupCatalog.Presets.TryGetValue(token, out var presetGroups))
                    {
                        foreach (var pg in presetGroups)
                        {
                            if (pg == ToolGroupCatalog.Dev && !_safetyConfig.AllowUnsafeScript)
                            {
                                warnings.Add("Skipped 'dev': requires VIBE_REVIT_ALLOW_SCRIPT=1.");
                                continue;
                            }
                            next.Add(pg);
                        }
                        continue;
                    }

                    warnings.Add($"Unknown group '{token}'. Valid groups: {string.Join(", ", ToolGroupCatalog.AllGroups)}.");
                }
            }

            if (disable is { Length: > 0 })
            {
                foreach (var raw in disable)
                {
                    if (string.IsNullOrWhiteSpace(raw)) continue;
                    var norm = ToolGroupCatalog.NormalizeGroupToken(raw);
                    if (norm is null)
                    {
                        warnings.Add($"Unknown group to disable: '{raw}'.");
                        continue;
                    }
                    if (norm == ToolGroupCatalog.Core)
                    {
                        warnings.Add("Group 'core' cannot be disabled in dynamic mode.");
                        continue;
                    }
                    next.Remove(norm);
                }
            }

            next.Add(ToolGroupCatalog.Core);

            var added = OrderedGroups(next.Where(g => !before.Contains(g)));
            var removed = OrderedGroups(before.Where(g => !next.Contains(g)));

            if (added.Length > 0 || removed.Length > 0)
            {
                _activeGroups.Clear();
                foreach (var g in next)
                {
                    _activeGroups.Add(g);
                }

                SyncCollectionsLocked();
            }

            var guideGroups = includeGuides ? added : [];
            return BuildResultLocked(added, removed, warnings.ToArray(), guideGroups);
        }
    }

    private void BuildAllTools(IServiceProvider services)
    {
        var createOptions = new McpServerToolCreateOptions { Services = services };

        foreach (var toolType in AllToolTypes)
        {
            var instance = services.GetRequiredService(toolType);
            foreach (var method in toolType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (method.GetCustomAttribute<McpServerToolAttribute>() is null)
                {
                    continue;
                }

                var tool = McpServerTool.Create(method, method.IsStatic ? null : instance, createOptions);
                var group = ToolGroupCatalog.GetGroupForToolName(tool.ProtocolTool.Name);
                _toolsByGroup[group].Add(tool);
            }
        }
    }

    private void BuildAllResources(IServiceProvider services, HousePlanResources housePlanResources)
    {
        var createOptions = new McpServerResourceCreateOptions { Services = services };

        // Project standards/profile resources attach to 'core' so grouped servers never duplicate them.
        foreach (var method in typeof(HousePlanResources).GetMethods(BindingFlags.Public | BindingFlags.Instance))
        {
            if (method.GetCustomAttribute<McpServerResourceAttribute>() is null)
            {
                continue;
            }

            var res = McpServerResource.Create(method, housePlanResources, createOptions);
            _resourcesByGroup[ToolGroupCatalog.Core].Add(res);
        }

        // Per-group task workflow guide resources: vibe://guide/<group>
        foreach (var group in ToolGroupCatalog.AllGroups)
        {
            var capturedGroup = group;
            Func<string> handler = () => _guides.GetGuide(capturedGroup);
            var guideRes = McpServerResource.Create(handler, new McpServerResourceCreateOptions
            {
                UriTemplate = $"vibe://guide/{capturedGroup}",
                Name = $"guide_{capturedGroup}",
                Title = GuideCatalog.GetTitle(capturedGroup),
                Description = GuideCatalog.GetDescription(capturedGroup),
                MimeType = "text/markdown",
                Services = services
            });
            _resourcesByGroup[capturedGroup].Add(guideRes);
        }
    }

    private void BuildAllPrompts(IServiceProvider services)
    {
        var createOptions = new McpServerPromptCreateOptions { Services = services };

        var promptGroupMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [nameof(HouseWorkflowPrompts.HouseWorkflow)] = ToolGroupCatalog.Core,
            [nameof(HouseWorkflowPrompts.QaReview)] = ToolGroupCatalog.Qa,
            [nameof(HouseWorkflowPrompts.InfoSync)] = ToolGroupCatalog.Info
        };

        foreach (var method in typeof(HouseWorkflowPrompts).GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (method.GetCustomAttribute<McpServerPromptAttribute>() is null)
            {
                continue;
            }

            var prompt = McpServerPrompt.Create(method, target: null, createOptions);
            var group = promptGroupMap.TryGetValue(method.Name, out var g) ? g : ToolGroupCatalog.Core;
            _promptsByGroup[group].Add(prompt);
        }

        // Per-group guide prompts: guide_<group>
        foreach (var group in ToolGroupCatalog.AllGroups)
        {
            var capturedGroup = group;
            Func<string> handler = () => _guides.GetGuide(capturedGroup);
            var guidePrompt = McpServerPrompt.Create(handler, new McpServerPromptCreateOptions
            {
                Name = $"guide_{capturedGroup}",
                Title = GuideCatalog.GetTitle(capturedGroup),
                Description = GuideCatalog.GetDescription(capturedGroup),
                Services = services
            });
            _promptsByGroup[capturedGroup].Add(guidePrompt);
        }
    }

    private void SyncCollectionsLocked()
    {
        var desiredTools = new List<McpServerTool>();
        var desiredResources = new List<McpServerResource>();
        var desiredPrompts = new List<McpServerPrompt>();

        foreach (var group in ToolGroupCatalog.AllGroups)
        {
            if (!_activeGroups.Contains(group))
            {
                continue;
            }

            desiredTools.AddRange(_toolsByGroup[group]);
            if (group == ToolGroupCatalog.Core && _dynamicToggleTool is not null)
            {
                desiredTools.Add(_dynamicToggleTool);
            }

            desiredResources.AddRange(_resourcesByGroup[group]);
            desiredPrompts.AddRange(_promptsByGroup[group]);
        }

        SyncPrimitiveCollection(ToolCollection, desiredTools);
        SyncPrimitiveCollection(ResourceCollection, desiredResources);
        SyncPrimitiveCollection(PromptCollection, desiredPrompts);
    }

    private static void SyncPrimitiveCollection<T>(McpServerPrimitiveCollection<T> collection, List<T> desired)
        where T : class, IMcpServerPrimitive
    {
        var desiredSet = new HashSet<T>(desired);
        var current = collection.ToArray();
        var toRemove = current.Where(item => !desiredSet.Contains(item)).ToList();
        var currentSet = new HashSet<T>(current);
        var toAdd = desired.Where(item => !currentSet.Contains(item)).ToList();

        if (toRemove.Count == 0 && toAdd.Count == 0)
        {
            return;
        }

        using (collection.DeferChangedEvents())
        {
            foreach (var item in toRemove)
            {
                collection.Remove(item);
            }
            foreach (var item in toAdd)
            {
                collection.TryAdd(item);
            }
        }
    }

    private GroupUpdateResult BuildResultLocked(string[] added, string[] removed, string[] warnings, string[] guideGroups)
    {
        var active = OrderedGroups(_activeGroups);
        var activeTools = ToolCollection.PrimitiveNames.OrderBy(n => n, StringComparer.Ordinal).ToArray();

        var catalog = ToolGroupCatalog.AllGroups
            .Where(g => g != ToolGroupCatalog.Dev || _safetyConfig.AllowUnsafeScript)
            .Select(g => new GroupCatalogEntry(
                Group: g,
                Prefix: $"{g}_",
                ToolCount: _toolsByGroup[g].Count + (g == ToolGroupCatalog.Core && _dynamicToggleTool is not null ? 1 : 0),
                Active: _activeGroups.Contains(g),
                Description: ToolGroupCatalog.GroupDescriptions.TryGetValue(g, out var d) ? d : ""))
            .ToArray();

        Dictionary<string, string>? guides = null;
        if (guideGroups.Length > 0)
        {
            guides = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var g in guideGroups)
            {
                guides[g] = _guides.GetGuide(g);
            }
        }

        return new GroupUpdateResult(
            ActiveGroups: active,
            AddedGroups: added,
            RemovedGroups: removed,
            Warnings: warnings,
            ActiveToolCount: activeTools.Length,
            ActiveTools: activeTools,
            AvailableGroups: catalog,
            Guides: guides);
    }

    private static string[] OrderedGroups(IEnumerable<string> groups)
    {
        var set = new HashSet<string>(groups, StringComparer.OrdinalIgnoreCase);
        return ToolGroupCatalog.AllGroups.Where(set.Contains).ToArray();
    }
}
