using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using VibeRevit.Logic;
using VibeRevit.McpServer.Bridge;
using VibeRevit.McpServer.Safety;

var builder = Host.CreateApplicationBuilder(args);

// CRITICAL for stdio MCP transport: route ALL logs to stderr so stdout carries pure JSON-RPC frames only.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(options =>
{
    options.LogToStandardErrorThreshold = LogLevel.Trace;
});

var profile = ProjectProfile.LoadOrDefault();
var safetyConfig = ServerSafetyConfig.FromEnvironment(profile);

builder.Services.AddSingleton(profile);
builder.Services.AddSingleton(safetyConfig);
builder.Services.AddSingleton<ConfirmationTokenService>();
builder.Services.AddSingleton<OperationLogger>();
builder.Services.AddSingleton<ServerSafetyGate>();
builder.Services.AddSingleton<IPipeBridgeClient, NamedPipeBridgeClient>();
builder.Services.AddSingleton<VibeRevit.McpServer.Scripting.RevitScriptCompiler>();
builder.Services.AddSingleton<VibeRevit.McpServer.Tools.ToolExecutor>();

builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation
        {
            Name = "vibe-revit",
            Version = "2.5.0-phase5"
        };
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithResourcesFromAssembly()
    .WithPromptsFromAssembly();

using var host = builder.Build();
await host.RunAsync();
