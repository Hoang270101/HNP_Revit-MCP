using System.ComponentModel;
using System.Text.Json;
using ModelContextProtocol.Server;
using VibeRevit.Contracts;
using VibeRevit.Logic;

namespace VibeRevit.McpServer.Resources;

[McpServerResourceType]
public sealed class HousePlanResources
{
    private readonly ProjectProfile _profile;

    public HousePlanResources(ProjectProfile profile)
    {
        _profile = profile;
    }

    [McpServerResource(UriTemplate = "vibe://profile", Name = "house_plan_profile", Title = "House Plan 5 BIM Profile", MimeType = "application/json")]
    [Description("Active project profile: Vietnamese SSL/FFL level table, structural grid coordinates, origin convention, protected production models, and naming standard.")]
    public string GetProfile()
        => JsonSerializer.Serialize(_profile, VibeJson.IndentedOptions);

    [McpServerResource(UriTemplate = "vibe://standards/naming", Name = "naming_standard", Title = "HNP Family & Type Naming Standard", MimeType = "text/markdown")]
    [Description("House Plan 5 HNP_<ABBR>_<Name> naming rules, regex pattern, and category abbreviations.")]
    public string GetNamingStandard()
    {
        var rows = _profile.NamingStandard.Abbreviations
            .OrderBy(kv => kv.Key)
            .Select(kv => $"| `{kv.Key}` | `{kv.Value}` | `HNP_{kv.Value}_<DescriptiveName>` |");

        return $"""
            # House Plan 5 — Naming Standard (`{_profile.NamingStandard.Prefix}`)

            Pattern: `{_profile.NamingStandard.Pattern}`

            | Category | Abbr | Example |
            |---|---|---|
            {string.Join(Environment.NewLine, rows)}

            ## Wall Finish-Side Rule
            - **Never** call `Wall.Flip()` on placed walls to fix finish sides.
            - Always swap to an identical-thickness reversed type (`HNP_WA_*_Rev` or `HNP_WA_STAIR-INT-230`) via `ChangeTypeId` and verify `0.0000 mm` wall/insert shift in dry-run preview.
            """;
    }

    [McpServerResource(UriTemplate = "vibe://standards/parameters", Name = "shared_parameters", Title = "VH_* Shared Parameter Definitions", MimeType = "text/plain")]
    [Description("House Plan 5 shared_parameters.txt with preserved GUIDs for VH_Key, VH_Tag, VH_SSL_Elev, VH_FFL_Elev, finishes, and VH_TargetArea.")]
    public string GetSharedParameters()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "config", "shared_parameters.txt");
        if (File.Exists(path))
        {
            return File.ReadAllText(path);
        }

        if (_profile.Paths.TryGetValue("sharedParametersFile", out var configured) && File.Exists(configured))
        {
            return File.ReadAllText(configured);
        }

        return "# shared_parameters.txt not found alongside server binary.";
    }

    [McpServerResource(UriTemplate = "vibe://workflow/checklist", Name = "workflow_checklist", Title = "House-Modelling & Information-First Checklist", MimeType = "text/markdown")]
    [Description("Recommended modelling sequence, Information-First BIM rules, and protected-model boundaries for House Plan 5.")]
    public string GetWorkflowChecklist() => """
        # Vibe Home / House Plan 5 — Modelling & QA Workflow

        ## Protected Production Model Boundary (Enforced in Code)
        - **Protected models:** `Home_ARC.rvt`, `Home_STR.rvt`, `Home_MEP.rvt`
          - Read & QA checks: always allowed
          - Information writes (`InfoWrite`: parameters, materials, finishes, views/sheets): allowed when mode >= `InfoWrite`
          - 3D Geometry writes (`GeometryNew` / `GeometryModify`): **hard-blocked in code** unless BOTH `VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1` AND the Revit ribbon override are enabled.
        - **Scratch test models (`*-mcp-test.rvt*`):** open for full geometry testing when mode = `FullWrite`.

        ## Recommended House-Modelling Order
        1. **Levels & Grids** — Vietnamese `SSL` datums (`Yard -100`, `1F +400`, `2F +4000`, `3F +7280`, `Tum +10180` mm); Grid 1-A = Internal Origin `(0,0)`, `X_site = x_h`, `Y_site = -y_h`.
        2. **Structure (`Home_STR`)** — Foundations -> Columns -> Beams -> RC Slabs (incl. `-50 mm` WC recesses & Shaft `S1` opening).
        3. **Architectural Shell (`Home_ARC`)** — Link `Home_STR`, Copy/Monitor levels/grids, exterior/interior walls, doors/windows, stairs, railings, roof/coping.
        4. **Interior & Finishes** — Finish floors (`+h_fin`), ceilings, rooms (`RM-001..RM-302`), `MAT-01..MAT-14` materials, finish metadata.
        5. **MEP (`Home_MEP`)** — Link `Home_ARC` + `Home_STR`, Shaft `S1` risers, sanitary/water/vent pipes, electrical panels/lighting/PV, HVAC.
        6. **Furniture & Fixtures** — Millwork, sanitaryware, furniture families, curtains.
        7. **Exterior / Site** — Toposolid, yard apron, boundary fences/gates, pergola, solar PV.
        8. **Model Checks & Documentation** — Revit warnings (`0` target), room enclosure & area parity, cross-link clashes, R1–R9 design rules, tags, schedules, sheets.
        """;
}
