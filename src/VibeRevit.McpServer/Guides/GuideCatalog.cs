using VibeRevit.Logic;

namespace VibeRevit.McpServer.Guides;

/// <summary>
/// Loads concise per-group Markdown workflow guides from the <c>guides/</c> folder alongside the server binary
/// (with parent-directory fallback for unit tests). Single source of truth for MCP guide resources, prompts,
/// and <c>core_use_groups</c> inline instructions.
/// </summary>
public sealed class GuideCatalog
{
    private readonly string? _guidesDirectory;

    public GuideCatalog(string? guidesDirectory = null)
    {
        _guidesDirectory = guidesDirectory ?? FindGuidesDirectory();
    }

    public static string GetTitle(string group) => group.ToLowerInvariant() switch
    {
        ToolGroupCatalog.Core   => "Revit Core & Session Guide",
        ToolGroupCatalog.Read   => "Revit Read & Query Guide",
        ToolGroupCatalog.Info   => "Revit Information-First BIM Guide",
        ToolGroupCatalog.Export => "Revit Export & Visual Capture Guide",
        ToolGroupCatalog.Qa     => "Revit Model QA & Clash Audit Guide",
        ToolGroupCatalog.Docs   => "Revit Views, Sheets & Documentation Guide",
        ToolGroupCatalog.Model  => "Revit 3D Modeling & Editing Guide",
        ToolGroupCatalog.Mep    => "Revit MEP Systems & Routing Guide",
        ToolGroupCatalog.Family => "Revit Family Editor Authoring Guide",
        ToolGroupCatalog.Dev    => "Revit C# Script Execution Guide (Unsafe)",
        _ => $"Revit Group Guide ({group})"
    };

    public static string GetDescription(string group)
    {
        var desc = ToolGroupCatalog.GroupDescriptions.TryGetValue(group, out var d) ? d : $"Tools in group '{group}'.";
        return $"Task workflow guide for '{group}_*' tools: {desc}";
    }

    public string GetGuide(string group)
    {
        var norm = ToolGroupCatalog.NormalizeGroupToken(group) ?? group.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(_guidesDirectory))
        {
            var path = Path.Combine(_guidesDirectory, $"{norm}.md");
            if (File.Exists(path))
            {
                return File.ReadAllText(path);
            }
        }

        return $"""
            # {GetTitle(norm)}

            {GetDescription(norm)}

            - Always verify active document & safety mode with `core_session_info` before writing.
            - Preview mutations with `dryRun=true` before committing.
            """;
    }

    private static string? FindGuidesDirectory()
    {
        var direct = Path.Combine(AppContext.BaseDirectory, "guides");
        if (Directory.Exists(direct))
        {
            return direct;
        }

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var depth = 0; depth < 7 && dir is not null; depth++)
        {
            var candidate = Path.Combine(dir.FullName, "guides");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }
            dir = dir.Parent;
        }

        return null;
    }
}
