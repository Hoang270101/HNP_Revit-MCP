using System.Reflection;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Guides;
using VibeRevit.McpServer.Resources;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Scripting;
using VibeRevit.McpServer.Tools;
using Xunit;

namespace VibeRevit.Tests;

public sealed class ToolGroupCatalogTests
{
    private static (ServiceProvider Sp, ToolGroupRegistry Registry) BuildRegistry(
        string? groupsSpec,
        bool dynamicGroups = false,
        bool allowUnsafeScript = false,
        string serverName = "test-revit")
    {
        var profile = ProjectProfile.CreateDefault();
        var safetyConfig = new ServerSafetyConfig(
            MaxAccessMode: AccessMode.FullWrite,
            AllowProtectedGeometry: false,
            AllowUnsafeScript: allowUnsafeScript,
            DestructiveElementThreshold: 20,
            DefaultUnitSystem: "mm");

        var args = new List<string> { "--name", serverName };
        if (!string.IsNullOrWhiteSpace(groupsSpec))
        {
            args.Add("--groups");
            args.Add(groupsSpec);
        }
        if (dynamicGroups)
        {
            args.Add("--dynamic");
        }

        var options = ToolGroupCatalog.ParseCliAndEnv(args.ToArray(), null, null, allowUnsafeScript);

        var services = new ServiceCollection();
        services.AddSingleton(profile);
        services.AddSingleton(safetyConfig);
        services.AddSingleton(options);
        services.AddSingleton<ConfirmationTokenService>();
        services.AddSingleton<OperationLogger>();
        services.AddSingleton<ServerSafetyGate>();
        services.AddSingleton<IPipeBridgeClient, DummyPipeClient>();
        services.AddSingleton<RevitScriptCompiler>();
        services.AddSingleton<ToolExecutor>();
        services.AddSingleton<GuideCatalog>();
        services.AddSingleton<HousePlanResources>();

        foreach (var t in ToolGroupRegistry.AllToolTypes)
        {
            services.AddSingleton(t);
        }

        services.AddSingleton<ToolGroupRegistry>();

        var sp = services.BuildServiceProvider();
        return (sp, sp.GetRequiredService<ToolGroupRegistry>());
    }

    [Fact]
    public void ParseCliAndEnv_HandlesPresetsGroupsDynamicAndDevGuard()
    {
        var minimal = ToolGroupCatalog.ParseCliAndEnv(["--groups", "minimal", "--name", "revit-core"], null, null, allowUnsafeScript: false);
        Assert.Equal("revit-core", minimal.ServerName);
        Assert.False(minimal.DynamicGroupsEnabled);
        Assert.Equal(["core", "exp", "read"], minimal.EnabledGroups.OrderBy(x => x).ToArray());

        var allNoScript = ToolGroupCatalog.ParseCliAndEnv(["--groups=all"], null, null, allowUnsafeScript: false);
        Assert.DoesNotContain(ToolGroupCatalog.Dev, allNoScript.EnabledGroups);
        Assert.Contains(ToolGroupCatalog.Family, allNoScript.EnabledGroups);

        var allWithScript = ToolGroupCatalog.ParseCliAndEnv(["--groups=all"], null, null, allowUnsafeScript: true);
        Assert.Contains(ToolGroupCatalog.Dev, allWithScript.EnabledGroups);

        var envFallback = ToolGroupCatalog.ParseCliAndEnv([], "fam", "true", allowUnsafeScript: false);
        Assert.True(envFallback.DynamicGroupsEnabled);
        Assert.Contains(ToolGroupCatalog.Core, envFallback.EnabledGroups);
        Assert.Contains(ToolGroupCatalog.Family, envFallback.EnabledGroups);
    }

    [Fact]
    public void AllRegisteredMcpTools_HaveValidCanonicalGroupPrefixesAndExactCounts()
    {
        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in ToolGroupRegistry.AllToolTypes)
        {
            foreach (var method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                var attr = method.GetCustomAttribute<McpServerToolAttribute>();
                if (attr is null) continue;

                Assert.False(string.IsNullOrWhiteSpace(attr.Name), $"{type.Name}.{method.Name} must specify Name.");
                Assert.True(seenNames.Add(attr.Name!), $"Duplicate MCP tool name: {attr.Name}");

                var underscore = attr.Name!.IndexOf('_');
                Assert.True(underscore > 0, $"Tool '{attr.Name}' must have a '<group>_' prefix.");

                var prefix = attr.Name[..underscore];
                var normalized = ToolGroupCatalog.NormalizeGroupToken(prefix);
                Assert.NotNull(normalized);
                Assert.Equal(normalized, prefix); // enforce canonical short prefix (e.g. 'fam_', not 'family_')

                counts[normalized!] = counts.GetValueOrDefault(normalized!) + 1;
            }
        }

        Assert.Equal(5, counts[ToolGroupCatalog.Core]);
        Assert.Equal(18, counts[ToolGroupCatalog.Read]);
        Assert.Equal(5, counts[ToolGroupCatalog.Export]);
        Assert.Equal(8, counts[ToolGroupCatalog.Info]);
        Assert.Equal(14, counts[ToolGroupCatalog.Qa]);
        Assert.Equal(8, counts[ToolGroupCatalog.Docs]);
        Assert.Equal(25, counts[ToolGroupCatalog.Model]);
        Assert.Equal(13, counts[ToolGroupCatalog.Family]);
        Assert.Equal(6, counts[ToolGroupCatalog.Mep]);
        Assert.Equal(1, counts[ToolGroupCatalog.Dev]);
        Assert.Equal(103, seenNames.Count);
    }

    [Fact]
    public void ToolGroupRegistry_StaticGroupedServers_IsolateToolsResourcesAndPromptsWithoutDuplicates()
    {
        using var coreCtx = BuildRegistry("core,read,exp", serverName: "revit-core").Sp;
        var coreReg = coreCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(28, coreReg.ToolCollection.Count);
        Assert.DoesNotContain("core_use_groups", coreReg.ToolCollection.PrimitiveNames);
        Assert.True(coreReg.ToolCollection.TryGetPrimitive("core_ping", out var pingTool));
        Assert.Equal("core_ping", pingTool!.ProtocolTool.Name);
        Assert.True(pingTool.ProtocolTool.Annotations?.ReadOnlyHint);
        // Core carries 4 HousePlanResources + 3 group guides (core, read, exp) = 7
        Assert.Equal(7, coreReg.ResourceCollection.Count);

        using var famCtx = BuildRegistry("fam", serverName: "revit-family").Sp;
        var famReg = famCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(13, famReg.ToolCollection.Count);
        Assert.All(famReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("fam_", name));
        // Specialist group carries ONLY its own guide resource & prompt (zero duplicate profile/standards)
        Assert.Single(famReg.ResourceCollection);
        Assert.Single(famReg.PromptCollection);
        Assert.Contains("guide_fam", famReg.PromptCollection.PrimitiveNames);

        using var infoCtx = BuildRegistry("info", serverName: "revit-info").Sp;
        var infoReg = infoCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(8, infoReg.ToolCollection.Count);
        Assert.All(infoReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("info_", name));
        Assert.Single(infoReg.ResourceCollection);
        Assert.Equal(2, infoReg.PromptCollection.Count); // info_sync + guide_info

        using var qaCtx = BuildRegistry("qa", serverName: "revit-qa").Sp;
        var qaReg = qaCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(14, qaReg.ToolCollection.Count);
        Assert.All(qaReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("qa_", name));
        Assert.Single(qaReg.ResourceCollection);
        Assert.Equal(2, qaReg.PromptCollection.Count); // qa_review + guide_qa

        using var docCtx = BuildRegistry("doc", serverName: "revit-docs").Sp;
        var docReg = docCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(8, docReg.ToolCollection.Count);
        Assert.All(docReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("doc_", name));
        Assert.Single(docReg.ResourceCollection);
        Assert.Single(docReg.PromptCollection);

        using var modCtx = BuildRegistry("mod", serverName: "revit-model").Sp;
        var modReg = modCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(25, modReg.ToolCollection.Count);
        Assert.All(modReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("mod_", name));
        Assert.Single(modReg.ResourceCollection);
        Assert.Single(modReg.PromptCollection);

        using var mepCtx = BuildRegistry("mep", serverName: "revit-mep").Sp;
        var mepReg = mepCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(6, mepReg.ToolCollection.Count);
        Assert.All(mepReg.ToolCollection.PrimitiveNames, name => Assert.StartsWith("mep_", name));
        Assert.Single(mepReg.ResourceCollection);
        Assert.Single(mepReg.PromptCollection);

        using var allSafeCtx = BuildRegistry("all", allowUnsafeScript: false).Sp;
        Assert.Equal(102, allSafeCtx.GetRequiredService<ToolGroupRegistry>().ToolCollection.Count);

        using var allDevCtx = BuildRegistry("all", allowUnsafeScript: true).Sp;
        var allDevReg = allDevCtx.GetRequiredService<ToolGroupRegistry>();
        Assert.Equal(103, allDevReg.ToolCollection.Count);
        Assert.Contains("dev_run_script", allDevReg.ToolCollection.PrimitiveNames);
    }

    [Fact]
    public void DynamicGroupTools_TogglesGroupsAtomicallyReturnsGuidesAndGuardsDev()
    {
        var (sp, reg) = BuildRegistry("minimal", dynamicGroups: true, allowUnsafeScript: false, serverName: "vibe-revit");
        using var _ = sp;

        // minimal (28) + core_use_groups (1) = 29
        Assert.Equal(29, reg.ToolCollection.Count);
        Assert.Contains("core_use_groups", reg.ToolCollection.PrimitiveNames);

        var changedNotifications = 0;
        reg.ToolCollection.Changed += (_, _) => changedNotifications++;

        var dynamicTool = new DynamicGroupTools(reg, sp.GetRequiredService<GuideCatalog>());

        // Enable 'fam' -> adds 13 tools in ONE batched notification and returns the fam guide markdown
        var enableJson = dynamicTool.UseGroups(enable: ["fam"], includeGuides: true);
        using (var doc = JsonDocument.Parse(enableJson))
        {
            Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
            Assert.Equal(42, doc.RootElement.GetProperty("activeToolCount").GetInt32());
            var famGuide = doc.RootElement.GetProperty("guides").GetProperty("fam").GetString();
            Assert.NotNull(famGuide);
            Assert.Contains("fam_flex_test", famGuide);
        }
        Assert.Equal(1, changedNotifications);
        Assert.Contains("fam_flex_test", reg.ToolCollection.PrimitiveNames);

        // Attempt to enable 'dev' without VIBE_REVIT_ALLOW_SCRIPT=1 -> refused with warning
        var devJson = dynamicTool.UseGroups(enable: ["dev"]);
        using (var doc = JsonDocument.Parse(devJson))
        {
            var warnings = doc.RootElement.GetProperty("warnings").EnumerateArray().Select(e => e.GetString()).ToArray();
            Assert.Contains(warnings, w => w is not null && w.Contains("VIBE_REVIT_ALLOW_SCRIPT=1"));
        }
        Assert.DoesNotContain("dev_run_script", reg.ToolCollection.PrimitiveNames);
        Assert.Equal(1, changedNotifications); // no tool collection change occurred

        // Disable 'core' (protected) + 'fam' -> keeps core, unloads fam back to 29 in one notification
        var disableJson = dynamicTool.UseGroups(disable: ["core", "fam"]);
        using (var doc = JsonDocument.Parse(disableJson))
        {
            Assert.Equal(29, doc.RootElement.GetProperty("activeToolCount").GetInt32());
            var warnings = doc.RootElement.GetProperty("warnings").EnumerateArray().Select(e => e.GetString()).ToArray();
            Assert.Contains(warnings, w => w is not null && w.Contains("core"));
        }
        Assert.Equal(2, changedNotifications);
        Assert.DoesNotContain("fam_flex_test", reg.ToolCollection.PrimitiveNames);
        Assert.Contains("core_ping", reg.ToolCollection.PrimitiveNames);
    }

    [Fact]
    public void GuideCatalog_LoadsMarkdownGuideForEveryGroup()
    {
        var catalog = new GuideCatalog();
        foreach (var group in ToolGroupCatalog.AllGroups)
        {
            var guide = catalog.GetGuide(group);
            Assert.False(string.IsNullOrWhiteSpace(guide));
            Assert.Contains("# ", guide);
            Assert.Contains($"{group}_", guide);
        }
    }

    private sealed class DummyPipeClient : IPipeBridgeClient
    {
        public IReadOnlyList<PipeSessionRecord> DiscoverSessions() => [];
        public PipeSessionRecord? GetActiveSession(int? preferredPid = null) => null;
        public void SelectSession(int pid) { }
        public Task<PipeResponse> SendAsync(PipeRequest request, CancellationToken ct = default)
            => Task.FromResult(new PipeResponse(request.Id, true, null, null));
    }
}
