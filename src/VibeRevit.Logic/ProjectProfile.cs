using System.Text.Json;
using System.Text.RegularExpressions;
using VibeRevit.Contracts;

namespace VibeRevit.Logic;

public sealed class ProtectedDocumentsConfig
{
    public List<string> ExactTitles { get; set; } = ["Home_ARC", "Home_STR", "Home_MEP"];
    public List<string> ExactFileNames { get; set; } = ["Home_ARC.rvt", "Home_STR.rvt", "Home_MEP.rvt"];
    public List<string> ScratchMarkers { get; set; } = ["-mcp-test", "_mcp-test", "-sandbox", "_sandbox"];
}

public sealed class LevelSpec
{
    public string Name { get; set; } = "";
    public double SslMm { get; set; }
    public double FflMm { get; set; }
    public double FinishMm { get; set; }
    public double? ClearHeightMm { get; set; }
    public double RcSlabMm { get; set; }
    public double WcRecessMm { get; set; }
}

public sealed class GridLineSpec
{
    public string Name { get; set; } = "";
    public double HouseMm { get; set; }
    public double SiteMm { get; set; }
}

public sealed class GridsSpec
{
    public List<GridLineSpec> X { get; set; } = [];
    public List<GridLineSpec> Y { get; set; } = [];
}

public sealed class CoordinatesSpec
{
    public double PlotWidthMm { get; set; } = 18000;
    public double PlotDepthMm { get; set; } = 10000;
    public double HouseWidthMm { get; set; } = 12000;
    public double HouseDepthMm { get; set; } = 8000;
    public string OriginDescription { get; set; } =
        "Revit Internal Origin / Project Base Point (0,0) sits at Grid 1-A; X_site = x_h (+X East), Y_site = -y_h (+Y True North).";
}

public sealed class NamingStandardSpec
{
    public string Prefix { get; set; } = "HNP";
    public string Pattern { get; set; } =
        @"^HNP_(SC|SF|FD|SL|WA|FL|CL|DR|WN|FN|CW|RL|ME|PF|EE|LF|EF|TG|TB)_[A-Za-z0-9][A-Za-z0-9_\-\.]+$";
    public Dictionary<string, string> Abbreviations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public sealed class ProjectProfile
{
    public string ProjectName { get; set; } = "Vibe home - House Plan 5";
    public string ProjectCode { get; set; } = "HNP";
    public string DefaultUnitSystem { get; set; } = "mm";
    public string DefaultRevitVersion { get; set; } = "2025";
    public ProtectedDocumentsConfig ProtectedDocuments { get; set; } = new();
    public CoordinatesSpec Coordinates { get; set; } = new();
    public GridsSpec Grids { get; set; } = new();
    public List<LevelSpec> Levels { get; set; } =
    [
        new() { Name = "Yard", SslMm = -100, FflMm = 0, FinishMm = 100, RcSlabMm = 100 },
        new() { Name = "1F", SslMm = 400, FflMm = 450, FinishMm = 50, ClearHeightMm = 3100, RcSlabMm = 120, WcRecessMm = -50 },
        new() { Name = "2F", SslMm = 4000, FflMm = 4050, FinishMm = 50, ClearHeightMm = 2800, RcSlabMm = 120, WcRecessMm = -50 },
        new() { Name = "3F", SslMm = 7280, FflMm = 7350, FinishMm = 70, ClearHeightMm = 2500, RcSlabMm = 120 },
        new() { Name = "Tum", SslMm = 10180, FflMm = 10250, FinishMm = 70, RcSlabMm = 100 }
    ];
    public NamingStandardSpec NamingStandard { get; set; } = new();
    public Dictionary<string, string> Paths { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public static ProjectProfile CreateDefault() => new();

    public static ProjectProfile LoadOrDefault(string? explicitPath = null)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            candidates.Add(explicitPath);
        }

        var envPath = Environment.GetEnvironmentVariable("VIBE_REVIT_PROFILE");
        if (!string.IsNullOrWhiteSpace(envPath))
        {
            candidates.Add(envPath);
        }

        var asmDir = Path.GetDirectoryName(typeof(ProjectProfile).Assembly.Location);
        if (!string.IsNullOrWhiteSpace(asmDir))
        {
            candidates.Add(Path.Combine(asmDir, "profiles", "house-plan-5.json"));
            candidates.Add(Path.Combine(asmDir, "house-plan-5.json"));
        }

        var baseDir = AppContext.BaseDirectory;
        candidates.Add(Path.Combine(baseDir, "profiles", "house-plan-5.json"));
        candidates.Add(Path.Combine(baseDir, "house-plan-5.json"));

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                try
                {
                    var json = File.ReadAllText(path);
                    var loaded = JsonSerializer.Deserialize<ProjectProfile>(json, VibeJson.Options);
                    if (loaded is not null)
                    {
                        return loaded;
                    }
                }
                catch
                {
                    // Fall through to next candidate or built-in safe defaults.
                }
            }
        }

        return CreateDefault();
    }

    public LevelSpec? FindLevel(string? levelName)
    {
        if (string.IsNullOrWhiteSpace(levelName))
        {
            return null;
        }
        return Levels.FirstOrDefault(l => string.Equals(l.Name, levelName.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Converts a height measured from Finished Floor Level (FFL) into an offset above the Vietnamese SSL Revit Level.
    /// SSL_offset = FFL_height + h_fin.
    /// </summary>
    public double FflOffsetToSslOffsetMm(string levelName, double fflOffsetMm)
    {
        var level = FindLevel(levelName);
        return level is null ? fflOffsetMm : fflOffsetMm + level.FinishMm;
    }

    /// <summary>
    /// Converts house-local coordinates (x_h East, y_h South) to Revit Site coordinates (X_site = x_h, Y_site = -y_h).
    /// </summary>
    public static Point2D HouseToSiteMm(double houseXMm, double houseYMm) => new(houseXMm, -houseYMm);

    public bool IsValidHnpName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }
        return Regex.IsMatch(name, NamingStandard.Pattern);
    }
}
