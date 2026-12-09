# Revit Out-of-Process C# Script Guide (`dev_*`)

> **Disabled by default.** Only exposed when `VIBE_REVIT_ALLOW_SCRIPT=1` AND the Revit ribbon `Script` override is enabled.

## Usage Rules (`dev_run_script`)
1. Use built-in `core_*`, `read_*`, `info_*`, `qa_*`, `doc_*`, `mod_*`, `mep_*`, and `fam_*` tools first — reserve `dev_run_script` strictly for Revit API edge cases not covered by typed tools.
2. Always compile and test with `dryRun: true` first (`dryRun` rolls back the Revit transaction automatically).
3. Roslyn compilation runs **out-of-process** inside `VibeRevit.McpServer` and loads into a collectible `AssemblyLoadContext` inside Revit (zero extra DLLs in Revit).
4. Blocked on protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`) unless dual overrides are explicitly enabled.
