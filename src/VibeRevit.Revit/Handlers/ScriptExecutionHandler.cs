using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using VibeRevit.Contracts;
using VibeRevit.Logic;
using VibeRevit.Revit.Safety;
using VibeRevit.Revit.Tx;

namespace VibeRevit.Revit.Handlers;

/// <summary>
/// Phase 5C: Optional unsafe C# script execution handler inside Revit.
/// Zero Roslyn or third-party NuGet dependencies in the Revit add-in: the MCP server compiles the C#
/// script out-of-process against this Revit instance's own RevitAPI.dll + .NET BCL and sends the
/// compiled assembly bytes over the named pipe. This handler loads the assembly into a collectible
/// AssemblyLoadContext, executes it inside TransactionRunner (default dryRun=true), and unloads it.
/// </summary>
public sealed class ScriptExecutionHandler(RevitSafetyState safety) : ICommandHandler
{
    public string Method => CommandNames.RunRevitScript;
    public WriteTier Tier => WriteTier.UnsafeScript;

    public static void RegisterAll(CommandRegistry registry, RevitSafetyState safety)
    {
        registry.Register(new ScriptExecutionHandler(safety));
    }

    public CommandExecutionResult Execute(CommandContext ctx)
    {
        var req = ctx.DeserializeRequiredParams<RunRevitScriptRequest>();
        var doc = TransactionRunner.ResolveDocument(ctx.UiApp, req.TargetDocument);

        // Enforce AllowUnsafeScript + FullWrite + Protected Document Guard inside Revit (defense in depth!)
        safety.EnforceOrThrow(doc.Title, doc.PathName, WriteTier.UnsafeScript);

        var forbidden = Phase5Helpers.CheckForbiddenScriptPatterns(req.Code);
        if (forbidden is not null)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, forbidden);
        }

        if (string.IsNullOrWhiteSpace(req.CompiledAssemblyBase64))
        {
            throw new RevitCommandException(
                ErrorCodes.ScriptCompilationFailed,
                "No compiled script assembly payload was supplied by the MCP server.",
                suggestion: "Ensure VibeRevit.McpServer compiled the C# script via Roslyn before invoking script.run_csharp.");
        }

        byte[] assemblyBytes;
        try
        {
            assemblyBytes = Convert.FromBase64String(req.CompiledAssemblyBase64);
        }
        catch (FormatException ex)
        {
            throw new RevitCommandException(ErrorCodes.InvalidArguments, $"Invalid base64 assembly payload: {ex.Message}");
        }

        var entryTypeName = string.IsNullOrWhiteSpace(req.EntryTypeName)
            ? "VibeRevit.DynamicScripts.VibeDynamicScript"
            : req.EntryTypeName.Trim();

        var dryRun = req.DryRun || ctx.Request.DryRun;
        var logs = new List<string>();
        Action<string> logCallback = msg =>
        {
            if (logs.Count < 500)
            {
                logs.Add(msg ?? string.Empty);
            }
        };

        var alc = new CollectibleScriptContext();
        try
        {
            Assembly asm;
            using (var ms = new MemoryStream(assemblyBytes))
            {
                asm = alc.LoadFromStream(ms);
            }

            var type = asm.GetType(entryTypeName)
                ?? throw new RevitCommandException(
                    ErrorCodes.ScriptRuntimeError,
                    $"Compiled script assembly does not contain type '{entryTypeName}'.");

            var runMethod = type.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)
                ?? throw new RevitCommandException(
                    ErrorCodes.ScriptRuntimeError,
                    $"Type '{entryTypeName}' does not expose public static Run(UIApplication, Document, Action<string>, CancellationToken).");

            if (req.WrapInTransaction)
            {
                var txOutcome = TransactionRunner.Run(doc, "run_revit_script", dryRun, _ =>
                {
                    var rawResult = InvokeScript(runMethod, ctx.UiApp, doc, logCallback, ctx.CancellationToken);
                    doc.Regenerate();
                    return FormatScriptReturn(rawResult);
                });

                if (txOutcome.Committed)
                {
                    safety.RecordCommittedWrite(txOutcome.UndoGroup, doc.Title, WriteTier.UnsafeScript);
                }

                var result = new RunRevitScriptResult(
                    doc.Title,
                    txOutcome.DryRun,
                    txOutcome.Committed,
                    txOutcome.Value,
                    logs,
                    txOutcome.UndoGroup);

                return new CommandExecutionResult(result, doc.Title, txOutcome.UndoGroup, txOutcome.Warnings);
            }
            else
            {
                if (dryRun)
                {
                    throw new RevitCommandException(
                        ErrorCodes.InvalidArguments,
                        "dryRun=true requires wrapInTransaction=true so Revit can roll back script changes cleanly.");
                }

                var rawResult = InvokeScript(runMethod, ctx.UiApp, doc, logCallback, ctx.CancellationToken);
                var result = new RunRevitScriptResult(
                    doc.Title,
                    DryRun: false,
                    Committed: true,
                    FormatScriptReturn(rawResult),
                    logs,
                    UndoGroup: "(script-managed)");

                return new CommandExecutionResult(result, doc.Title);
            }
        }
        finally
        {
            alc.Unload();
        }
    }

    private static object? InvokeScript(
        MethodInfo runMethod,
        UIApplication uiApp,
        Document doc,
        Action<string> logCallback,
        CancellationToken ct)
    {
        try
        {
            return runMethod.Invoke(null, [uiApp, doc, logCallback, ct]);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            var inner = tie.InnerException;
            throw new RevitCommandException(
                ErrorCodes.ScriptRuntimeError,
                $"Script threw {inner.GetType().Name}: {inner.Message}",
                cause: inner.StackTrace,
                suggestion: "Review your script body and re-test with dryRun=true.",
                inner: inner);
        }
    }

    private static string? FormatScriptReturn(object? value)
    {
        if (value is null) return null;
        if (value is string s) return s;
        try
        {
            return JsonSerializer.Serialize(value, VibeJson.Options);
        }
        catch
        {
            return value.ToString();
        }
    }

    private sealed class CollectibleScriptContext : AssemblyLoadContext
    {
        public CollectibleScriptContext() : base("VibeRevitScript", isCollectible: true)
        {
        }

        protected override Assembly? Load(AssemblyName assemblyName) => null;
    }
}
