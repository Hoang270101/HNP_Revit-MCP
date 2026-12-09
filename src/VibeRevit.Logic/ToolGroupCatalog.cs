namespace VibeRevit.Logic;

public sealed record ToolServerOptions(
    string ServerName,
    IReadOnlySet<string> EnabledGroups,
    bool DynamicGroupsEnabled);

/// <summary>
/// Canonical tool group definitions, presets, CLI/env parsing, and prefix-to-group classification
/// for VibeRevit MCP v2 modular server filtering (Option C: 1-click multi-server groups + optional 0-click dynamic mode).
/// </summary>
public static class ToolGroupCatalog
{
    public const string Core = "core";
    public const string Read = "read";
    public const string Info = "info";
    public const string Export = "exp";
    public const string Qa = "qa";
    public const string Docs = "doc";
    public const string Model = "mod";
    public const string Mep = "mep";
    public const string Family = "fam";
    public const string Dev = "dev";

    public static readonly IReadOnlyList<string> AllGroups =
    [
        Core, Read, Info, Export, Qa, Docs, Model, Mep, Family, Dev
    ];

    public static readonly IReadOnlyDictionary<string, string[]> Presets =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["minimal"]       = [Core, Read, Export],
            ["info-bim"]      = [Core, Read, Info, Qa, Export],
            ["read-qa"]       = [Core, Read, Qa, Export],
            ["docs-kit"]      = [Core, Read, Docs, Export],
            ["family-kit"]    = [Core, Read, Family, Export],
            ["mep-kit"]       = [Core, Read, Mep, Qa, Export],
            ["modeling-kit"]  = [Core, Read, Info, Model, Export],
            ["all"]           = [Core, Read, Info, Export, Qa, Docs, Model, Mep, Family, Dev]
        };

    public static readonly IReadOnlyDictionary<string, string> GroupDescriptions =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [Core]   = "Session ping, info, PID selection, project info, and undo",
            [Read]   = "Read-only queries, levels, grids, views, sheets, links, parameters, materials, schedules, and takeoff",
            [Info]   = "Information-First BIM writes: parameters, shared params, materials, finishes, schedules, selection, zero-shift wall fix",
            [Export] = "Non-destructive view PNG capture and PDF/DWG/IFC/CSV exports",
            [Qa]     = "Model QA audits, 3D clash detection, R0-R10 rule pack, and dry-run-first auto-fix",
            [Docs]   = "2D documentation: views, view config, sheets, viewports, tags, dimensions, annotations, color overrides",
            [Model]  = "3D architectural/structural/site modeling, edits, and atomic batch execution (scratch models)",
            [Mep]    = "MEP systems inspection, pipes (with slope), ducts, conduits, fixtures, and auto-fittings",
            [Family] = "Family Editor authoring, constraints, types, appearance, MEP connectors, flex-test, load, and audit",
            [Dev]    = "Optional unsafe out-of-process Roslyn C# script execution (disabled by default)"
        };

    /// <summary>
    /// Maps a prefixed MCP tool name (e.g., "qa_clashes", "fam_flex_test") to its canonical group key.
    /// </summary>
    public static string GetGroupForToolName(string toolName)
    {
        if (string.IsNullOrWhiteSpace(toolName))
        {
            return Core;
        }

        var idx = toolName.IndexOf('_');
        var prefix = idx > 0 ? toolName[..idx].ToLowerInvariant() : toolName.ToLowerInvariant();
        return NormalizeGroupToken(prefix) ?? Core;
    }

    public static string? NormalizeGroupToken(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "core" or "session" => Core,
            "read" or "query" => Read,
            "info" or "infowrite" or "meta" => Info,
            "exp" or "export" or "exports" => Export,
            "qa" or "check" or "checks" or "audit" => Qa,
            "doc" or "docs" or "documentation" => Docs,
            "mod" or "model" or "modeling" or "modelling" => Model,
            "mep" => Mep,
            "fam" or "family" or "families" => Family,
            "dev" or "script" or "scripts" => Dev,
            _ => null
        };
    }

    /// <summary>
    /// Parses a comma/semicolon-separated list of groups or preset names.
    /// Defaults to "all" when empty (minus "dev" unless allowUnsafeScript is true).
    /// </summary>
    public static HashSet<string> ParseGroups(string? spec, bool allowUnsafeScript)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(spec))
        {
            foreach (var g in Presets["all"])
            {
                result.Add(g);
            }
        }
        else
        {
            var tokens = spec.Split([',', ';', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var token in tokens)
            {
                // Single group tokens always take precedence over multi-group presets (so --groups mep == ONLY mep).
                var norm = NormalizeGroupToken(token);
                if (norm is not null)
                {
                    result.Add(norm);
                    continue;
                }

                if (Presets.TryGetValue(token, out var presetGroups))
                {
                    foreach (var pg in presetGroups)
                    {
                        result.Add(pg);
                    }
                }
            }
        }

        if (!allowUnsafeScript)
        {
            result.Remove(Dev);
        }

        if (result.Count == 0)
        {
            result.Add(Core);
        }

        return result;
    }

    public static ToolServerOptions ParseCliAndEnv(string[] args, string? envGroups, string? envDynamic, bool allowUnsafeScript)
    {
        string? cliGroups = null;
        string? cliName = null;
        var dynamicEnabled = IsTruthy(envDynamic);

        for (var i = 0; i < args.Length; i++)
        {
            var a = args[i];
            if (string.Equals(a, "--groups", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                cliGroups = args[++i];
            }
            else if (a.StartsWith("--groups=", StringComparison.OrdinalIgnoreCase))
            {
                cliGroups = a["--groups=".Length..];
            }
            else if (string.Equals(a, "--name", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
            {
                cliName = args[++i];
            }
            else if (a.StartsWith("--name=", StringComparison.OrdinalIgnoreCase))
            {
                cliName = a["--name=".Length..];
            }
            else if (string.Equals(a, "--dynamic", StringComparison.OrdinalIgnoreCase))
            {
                dynamicEnabled = true;
            }
        }

        var groupSpec = cliGroups ?? envGroups;
        var groups = ParseGroups(groupSpec, allowUnsafeScript);
        if (dynamicEnabled)
        {
            groups.Add(Core);
        }

        var name = string.IsNullOrWhiteSpace(cliName) ? "vibe-revit" : cliName.Trim();
        return new ToolServerOptions(name, groups, dynamicEnabled);
    }

    private static bool IsTruthy(string? value)
        => string.Equals(value?.Trim(), "1", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value?.Trim(), "true", StringComparison.OrdinalIgnoreCase)
           || string.Equals(value?.Trim(), "yes", StringComparison.OrdinalIgnoreCase);
}
