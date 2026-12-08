using System.Collections.Concurrent;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using VibeRevit.Contracts;
using VibeRevit.Logic;

namespace VibeRevit.McpServer.Scripting;

public sealed record ScriptCompilationOutcome(
    bool Succeeded,
    byte[]? AssemblyBytes,
    string EntryTypeName,
    IReadOnlyList<ScriptDiagnosticInfo> Diagnostics);

/// <summary>
/// Out-of-process Roslyn C# compiler hosted inside VibeRevit.McpServer (NOT inside Revit),
/// keeping VibeRevit.Addin 100% free of third-party NuGet DLLs while compiling scripts against
/// the live Revit instance's exact RevitAPI.dll, RevitAPIUI.dll, and .NET runtime BCL.
/// </summary>
public sealed class RevitScriptCompiler
{
    private static readonly string[] CoreBclAssemblies =
    [
        "System.Private.CoreLib.dll",
        "System.Runtime.dll",
        "System.Collections.dll",
        "System.Linq.dll",
        "System.Text.RegularExpressions.dll",
        "System.Console.dll",
        "System.ComponentModel.Primitives.dll",
        "System.ObjectModel.dll",
        "netstandard.dll"
    ];

    private readonly ConcurrentDictionary<string, MetadataReference> _refCache = new(StringComparer.OrdinalIgnoreCase);

    public ScriptCompilationOutcome Compile(
        string userCode,
        string? revitApiDllPath,
        string? revitApiUiDllPath,
        string? dotNetAssemblyDir)
    {
        var className = $"VibeDynamicScript_{Guid.NewGuid():N}"[..26];
        var wrapped = Phase5Helpers.WrapScriptSource(userCode, className);
        var entryTypeName = $"VibeRevit.DynamicScripts.{className}";

        // Calculate wrapper header line count so diagnostics point to the user's code lines
        var headerMarker = "    {";
        var headerLines = 0;
        var lines = wrapped.Split('\n');
        var seenRun = false;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Contains("public static object? Run(", StringComparison.Ordinal))
            {
                seenRun = true;
            }
            else if (seenRun && lines[i].TrimEnd('\r') == headerMarker)
            {
                headerLines = i + 1;
                break;
            }
        }

        var references = ResolveReferences(revitApiDllPath, revitApiUiDllPath, dotNetAssemblyDir);
        var syntaxTree = CSharpSyntaxTree.ParseText(wrapped, CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.CSharp12));

        var compilation = CSharpCompilation.Create(
            assemblyName: $"VibeScript_{Guid.NewGuid():N}",
            syntaxTrees: [syntaxTree],
            references: references,
            options: new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                optimizationLevel: OptimizationLevel.Release,
                allowUnsafe: false,
                nullableContextOptions: NullableContextOptions.Enable));

        using var ms = new MemoryStream();
        var emitResult = compilation.Emit(ms);

        var diags = emitResult.Diagnostics
            .Where(d => d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
            .Select(d =>
            {
                var span = d.Location.GetLineSpan();
                var rawLine = span.StartLinePosition.Line + 1;
                var userLine = Math.Max(1, rawLine - headerLines);
                return new ScriptDiagnosticInfo(
                    d.Id,
                    d.Severity.ToString(),
                    d.GetMessage(),
                    userLine,
                    span.StartLinePosition.Character + 1);
            })
            .ToList();

        if (!emitResult.Success)
        {
            return new ScriptCompilationOutcome(false, null, entryTypeName, diags);
        }

        return new ScriptCompilationOutcome(true, ms.ToArray(), entryTypeName, diags);
    }

    private IReadOnlyList<MetadataReference> ResolveReferences(
        string? revitApiDllPath,
        string? revitApiUiDllPath,
        string? dotNetAssemblyDir)
    {
        var refs = new List<MetadataReference>();
        var bclDir = !string.IsNullOrWhiteSpace(dotNetAssemblyDir) && Directory.Exists(dotNetAssemblyDir)
            ? dotNetAssemblyDir
            : Path.GetDirectoryName(typeof(object).Assembly.Location)!;

        foreach (var dll in CoreBclAssemblies)
        {
            var full = Path.Combine(bclDir, dll);
            if (File.Exists(full))
            {
                refs.Add(GetCachedRef(full));
            }
        }

        if (!string.IsNullOrWhiteSpace(revitApiDllPath) && File.Exists(revitApiDllPath))
        {
            refs.Add(GetCachedRef(revitApiDllPath));
        }

        if (!string.IsNullOrWhiteSpace(revitApiUiDllPath) && File.Exists(revitApiUiDllPath))
        {
            refs.Add(GetCachedRef(revitApiUiDllPath));
        }

        return refs;
    }

    private MetadataReference GetCachedRef(string path)
        => _refCache.GetOrAdd(path, p => MetadataReference.CreateFromFile(p));
}
