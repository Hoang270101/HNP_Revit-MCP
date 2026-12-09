using System.ComponentModel;
using ModelContextProtocol.Server;

namespace VibeRevit.McpServer.Prompts;

[McpServerPromptType]
public sealed class HouseWorkflowPrompts
{
    [McpServerPrompt(Name = "house_workflow", Title = "House-Modelling Step-by-Step Guide")]
    [Description("Guides the AI through modelling or auditing a house in the right discipline sequence while respecting Information-First BIM and protected-model rules.")]
    public static string HouseWorkflow(
        [Description("Current phase or focus area (e.g., 'levels', 'structure', 'arch', 'interior', 'mep', 'qa').")] string stage = "qa")
    {
        return $"""
            You are assisting with **Vibe Home / House Plan 5** in Autodesk Revit via VibeRevit MCP v2.
            Requested focus stage: **{stage}**.

            Follow these rules strictly:
            1. First read `vibe://profile` and call `core_session_info` + `core_project_info` to confirm the active Revit document, units (default mm), and whether the model is protected (`Home_ARC.rvt`, `Home_STR.rvt`, `Home_MEP.rvt`).
            2. Respect the Information-First boundary: never attempt 3D geometry mutations on protected production models; use `*-mcp-test.rvt*` scratch copies for geometry work, and always preview with `dryRun=true` first.
            3. Follow the House Plan 5 conventions:
               - Vietnamese `SSL` level datums (`FFL = SSL + h_fin`); use `useFflBase=true` when placing FFL-referenced elements.
               - Origin at Grid `1-A` (`X_site = x_h`, `Y_site = -y_h`).
               - Naming standard `HNP_<ABBR>_<Name>`.
               - Never flip walls to change finish sides (always use `info_fix_wall_finish_side` with `dryRun=true` first).
            4. Follow the build sequence (`levels/grids -> structure -> architectural shell -> interior -> MEP -> furniture -> site -> model checks`) and verify each increment before advancing.
            """;
    }

    [McpServerPrompt(Name = "qa_review", Title = "Read-Only BIM QA Review")]
    [Description("Runs a structured non-destructive BIM audit on the active Revit model.")]
    public static string QaReview(
        [Description("Optional target document title (defaults to active document).")] string targetDocument = "active")
    {
        return $"""
            Perform a **read-only BIM QA review** on document `{targetDocument}`:
            1. Call `core_session_info` and `core_project_info` (verify levels match `vibe://profile` SSL elevations, check links, confirm active safety mode).
            2. Run `qa_rule_pack` (or targeted `qa_warnings`, `qa_rooms`, `qa_clashes`, `qa_naming`, `qa_required_params`).
            3. Summarize model health, level alignment, naming compliance (`vibe://standards/naming`), and any anomalies with exact 64-bit ElementIds and actionable fixes.
            4. Do not invoke any write tools during a QA review.
            """;
    }

    [McpServerPrompt(Name = "info_sync", Title = "Information-First Metadata & Finishes Sync")]
    [Description("Guides non-destructive metadata, material, and schedule updates on production or scratch models.")]
    public static string InfoSync()
    {
        return """
            Perform an **Information-First BIM** pass:
            1. Verify `core_session_info` shows effective mode `InfoWrite` (or higher) before modifying parameters, materials, or room finish metadata.
            2. Inspect `vibe://standards/parameters` (`VH_*` shared parameters) and `vibe://profile`.
            3. Use `info_ensure_shared_params`, `info_apply_param_table`, `info_upsert_materials`, `info_apply_finishes`, and `info_fix_wall_finish_side` (always `dryRun=true` first; verify `0.0000 mm` shift).
            4. Never modify 3D geometry or flip walls; keep all edits at the parameter, type, material, room metadata, or schedule layer.
            """;
    }
}
