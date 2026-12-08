using VibeRevit.Contracts;

namespace VibeRevit.Logic;

/// <summary>
/// Hard-enforced safety policy protecting production models (Home_ARC.rvt, Home_STR.rvt, Home_MEP.rvt)
/// against geometry writes. Executed independently inside BOTH the MCP server AND the Revit add-in.
/// </summary>
public sealed class DocumentGuard
{
    private static readonly string[] BuiltInProtectedTitles = ["Home_ARC", "Home_STR", "Home_MEP"];
    private static readonly string[] BuiltInScratchMarkers = ["-mcp-test", "_mcp-test", "-sandbox", "_sandbox"];

    private readonly HashSet<string> _protectedBaseNames;
    private readonly List<string> _scratchMarkers;

    public DocumentGuard(ProtectedDocumentsConfig? config = null)
    {
        _protectedBaseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var builtIn in BuiltInProtectedTitles)
        {
            _protectedBaseNames.Add(NormalizeBaseName(builtIn));
        }

        if (config is not null)
        {
            foreach (var title in config.ExactTitles)
            {
                if (!string.IsNullOrWhiteSpace(title))
                {
                    _protectedBaseNames.Add(NormalizeBaseName(title));
                }
            }

            foreach (var fileName in config.ExactFileNames)
            {
                if (!string.IsNullOrWhiteSpace(fileName))
                {
                    _protectedBaseNames.Add(NormalizeBaseName(fileName));
                }
            }
        }

        _scratchMarkers = new List<string>(BuiltInScratchMarkers);
        if (config?.ScratchMarkers is not null)
        {
            foreach (var marker in config.ScratchMarkers)
            {
                if (!string.IsNullOrWhiteSpace(marker) &&
                    !_scratchMarkers.Any(m => string.Equals(m, marker, StringComparison.OrdinalIgnoreCase)))
                {
                    _scratchMarkers.Add(marker);
                }
            }
        }
    }

    public bool IsProtectedDocument(string? documentTitle, string? documentPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(documentPath))
        {
            candidates.Add(Path.GetFileName(documentPath));
        }
        if (!string.IsNullOrWhiteSpace(documentTitle))
        {
            candidates.Add(documentTitle.Trim());
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        // Scratch/test copies (e.g., Home_ARC_mcp-test.rvt.rvt) are explicitly non-protected.
        foreach (var raw in candidates)
        {
            if (_scratchMarkers.Any(m => raw.Contains(m, StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }
        }

        foreach (var raw in candidates)
        {
            var baseName = NormalizeBaseName(raw);
            if (_protectedBaseNames.Contains(baseName))
            {
                return true;
            }

            // Also protect detached copies such as "Home_ARC_detached"
            foreach (var protectedName in _protectedBaseNames)
            {
                if (baseName.StartsWith(protectedName + "_detached", StringComparison.OrdinalIgnoreCase) ||
                    baseName.StartsWith(protectedName + " (detached", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public DocumentGuardDecision Evaluate(
        string documentTitle,
        string? documentPath,
        WriteTier requestedTier,
        AccessMode effectiveAccessMode,
        bool allowProtectedGeometry = false,
        bool allowUnsafeScript = false)
    {
        var isProtected = IsProtectedDocument(documentTitle, documentPath);

        if (requestedTier == WriteTier.Read)
        {
            return new DocumentGuardDecision(true, isProtected, documentTitle, documentPath, requestedTier);
        }

        if (requestedTier == WriteTier.UnsafeScript)
        {
            if (!allowUnsafeScript)
            {
                return new DocumentGuardDecision(
                    false,
                    isProtected,
                    documentTitle,
                    documentPath,
                    requestedTier,
                    ErrorCodes.InsufficientWriteTier,
                    "Unsafe C# script execution is disabled.",
                    "Enable VIBE_REVIT_ALLOW_SCRIPT=1 in client config AND turn on 'Allow Script' on the Revit 'Vibe MCP' ribbon.");
            }
        }

        if (effectiveAccessMode == AccessMode.ReadOnly)
        {
            return new DocumentGuardDecision(
                false,
                isProtected,
                documentTitle,
                documentPath,
                requestedTier,
                ErrorCodes.ReadOnlyMode,
                $"Operation requires {requestedTier}, but the session is currently in ReadOnly mode.",
                "Set VIBE_REVIT_MAX_MODE=info or full in your MCP client config AND switch the Revit 'Vibe MCP' ribbon mode from ReadOnly.");
        }

        if (requestedTier == WriteTier.InfoWrite && effectiveAccessMode < AccessMode.InfoWrite)
        {
            return new DocumentGuardDecision(
                false,
                isProtected,
                documentTitle,
                documentPath,
                requestedTier,
                ErrorCodes.InsufficientWriteTier,
                $"Operation requires InfoWrite, but effective mode is {effectiveAccessMode}.",
                "Switch both server max mode and Revit ribbon mode to InfoWrite or FullWrite.");
        }

        if (requestedTier is WriteTier.GeometryNew or WriteTier.GeometryModify or WriteTier.UnsafeScript)
        {
            if (effectiveAccessMode < AccessMode.FullWrite)
            {
                return new DocumentGuardDecision(
                    false,
                    isProtected,
                    documentTitle,
                    documentPath,
                    requestedTier,
                    ErrorCodes.InsufficientWriteTier,
                    $"Geometry write ({requestedTier}) requires FullWrite mode, but effective mode is {effectiveAccessMode}.",
                    "Set VIBE_REVIT_MAX_MODE=full in client config AND click the 'Mode' button on the Revit 'Vibe MCP' ribbon until it shows FullWrite.");
            }

            if (isProtected && !allowProtectedGeometry)
            {
                return new DocumentGuardDecision(
                    false,
                    true,
                    documentTitle,
                    documentPath,
                    requestedTier,
                    ErrorCodes.ProtectedDocumentBlocked,
                    $"Protected production model '{documentTitle}' is blocked from {requestedTier} operations by the Information-First BIM Document Guard.",
                    "Switch to a scratch copy such as 'Home_ARC_mcp-test.rvt.rvt' or 'Home_STR_mcp-test.rvt.rvt'. Production geometry overrides require VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1 AND enabling 'Protected Geom' on the Revit ribbon.");
            }
        }

        return new DocumentGuardDecision(true, isProtected, documentTitle, documentPath, requestedTier);
    }

    public static AccessMode CombineAccessModes(AccessMode serverMaxMode, AccessMode addinMode)
        => (AccessMode)Math.Min((int)serverMaxMode, (int)addinMode);

    public static AccessMode ParseAccessMode(string? value, AccessMode fallback = AccessMode.ReadOnly)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return fallback;
        }

        return value.Trim().ToLowerInvariant() switch
        {
            "readonly" or "read" or "ro" => AccessMode.ReadOnly,
            "infowrite" or "info" => AccessMode.InfoWrite,
            "fullwrite" or "full" or "write" => AccessMode.FullWrite,
            _ => fallback
        };
    }

    private static string NormalizeBaseName(string nameOrPath)
    {
        var name = Path.GetFileName(nameOrPath.Trim());
        // Strip repeated .rvt / .rfa extensions (handles e.g. Home_ARC_mcp-test.rvt.rvt)
        while (name.EndsWith(".rvt", StringComparison.OrdinalIgnoreCase) ||
               name.EndsWith(".rfa", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }
        return name.Trim();
    }
}
