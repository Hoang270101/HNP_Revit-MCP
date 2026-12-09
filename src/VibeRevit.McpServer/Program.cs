using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Guides;
using VibeRevit.McpServer.Resources;
using VibeRevit.McpServer.Safety;
using VibeRevit.McpServer.Scripting;
using VibeRevit.McpServer.Tools;

// Parse MCP CLI switches ourselves; do NOT forward bare switches like --dynamic into .NET CommandLineConfigurationProvider.
var builder = Host.CreateApplicationBuilder();

// CRITICAL for stdio MCP transport: route ALL logs to stderr so stdout carries pure JSON-RPC frames only.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var profile = ProjectProfile.LoadOrDefault();
var safetyConfig = ServerSafetyConfig.FromEnvironment(profile);
var toolServerOptions = ToolGroupCatalog.ParseCliAndEnv(
    args,
    Environment.GetEnvironmentVariable("VIBE_REVIT_TOOL_GROUPS"),
    Environment.GetEnvironmentVariable("VIBE_REVIT_DYNAMIC_GROUPS"),
    safetyConfig.AllowUnsafeScript);

builder.Services.AddSingleton(profile);
builder.Services.AddSingleton(safetyConfig);
builder.Services.AddSingleton(toolServerOptions);
builder.Services.AddSingleton<ConfirmationTokenService>();
builder.Services.AddSingleton<OperationLogger>();
builder.Services.AddSingleton<ServerSafetyGate>();
builder.Services.AddSingleton<IPipeBridgeClient, NamedPipeBridgeClient>();
builder.Services.AddSingleton<RevitScriptCompiler>();
builder.Services.AddSingleton<ToolExecutor>();
builder.Services.AddSingleton<GuideCatalog>();
builder.Services.AddSingleton<HousePlanResources>();

// Register all tool handler classes for DI resolution by ToolGroupRegistry
foreach (var toolType in ToolGroupRegistry.AllToolTypes)
{
    builder.Services.AddSingleton(toolType);
}

builder.Services.AddSingleton<ToolGroupRegistry>();
builder.Services.AddSingleton<IConfigureOptions<McpServerOptions>, VibeMcpServerOptionsConfigurator>();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport();

using var host = builder.Build();
await host.RunAsync();

internal sealed class VibeMcpServerOptionsConfigurator : IConfigureOptions<McpServerOptions>
{
    private readonly ToolGroupRegistry _registry;
    private readonly ToolServerOptions _options;

    public VibeMcpServerOptionsConfigurator(ToolGroupRegistry registry, ToolServerOptions options)
    {
        _registry = registry;
        _options = options;
    }

    public void Configure(McpServerOptions options)
    {
        options.ServerInfo = new Implementation
        {
            Name = _options.ServerName,
            Version = "2.6.0"
        };

        options.ToolCollection = _registry.ToolCollection;
        options.ResourceCollection = _registry.ResourceCollection;
        options.PromptCollection = _registry.PromptCollection;

        if (_options.DynamicGroupsEnabled)
        {
            options.Capabilities ??= new ServerCapabilities();
            options.Capabilities.Tools ??= new ToolsCapability();
            options.Capabilities.Tools.ListChanged = true;
            options.Capabilities.Resources ??= new ResourcesCapability();
            options.Capabilities.Resources.ListChanged = true;
            options.Capabilities.Prompts ??= new PromptsCapability();
            options.Capabilities.Prompts.ListChanged = true;
        }
    }
}
