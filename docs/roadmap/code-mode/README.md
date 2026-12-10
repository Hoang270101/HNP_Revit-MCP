# Roadmap RFC: Safe Code Mode (`v2.7+` Placeholder)

> **Status:** Deferred / Placeholder for future evaluation.
> **Current production approach (v2.6):** 1-click 7-server grouped layout (`-Layout grouped`) + 0-click dynamic loader (`-Layout single --dynamic` with `core_use_groups`), which already cuts tool-schema tokens by **76.5%–87.7%**.

## When Is Code Mode Worth Building?
Build this **only if** daily Revit workflows regularly hit **intermediate data-payload bloat** (not tool-schema bloat):
- Querying hundreds of elements (`read_elements`, `read_materials`, `read_takeoff`, `read_schedule`), filtering/joining them across multiple calls, and feeding results into batch writes (`info_apply_param_table`, `info_set_parameters`, `doc_tag_elements`).
- Multi-step conditional loops that currently take 4–8 LLM turns and dump 15k–50k tokens of raw JSON into chat context.

If most sessions are interactive 1–2 step QA, metadata, documentation, or family tasks, v2.6 (`--dynamic` or 7 grouped servers) is simpler, easier to audit in the IDE tool UI, and avoids script syntax retries.

## Proposed Safe Architecture (Out-of-Process Sandbox Only)
**Never** expose raw `Autodesk.Revit.DB` to Code Mode (keep raw C# isolated behind opt-in `dev_run_script`).

Instead, run Safe Code Mode strictly **inside `VibeRevit.McpServer.exe`**:
1. **CLI flag:** `--mode code` (or `-Layout code` in `register-client.ps1`).
2. **Only 2 MCP tools exposed (~1.2k tokens fixed):**
   - `revit_search(query, group?)` — searches all 102 typed commands + `guides/*.md` and returns compact typed JS/TS signatures + workflow tips.
   - `revit_execute(code)` — runs a short JavaScript snippet in a sandboxed **`Jint`** engine (pure .NET, zero native deps, strict timeout e.g. `15s`, strict memory/statement caps, zero filesystem/network/process APIs).
3. **Single injected global object (`revit`):**
   - Exposes ONLY our existing 102 typed commands (`revit.read_elements({...})`, `revit.info_set_parameters({...})`, etc.), routed directly through `ToolExecutor` + `ServerSafetyGate`.
   - **Zero changes to `VibeRevit.Addin`** (Revit still ships zero third-party NuGet DLLs).
   - **100% of existing safety boundaries remain enforced on every call inside the script:**
     - `effectiveMode = min(serverMax, revitRibbonMode)` (`ReadOnly` / `InfoWrite` / `FullWrite`)
     - Hard `DocumentGuard` blocking 3D geometry on `Home_ARC`, `Home_STR`, `Home_MEP`
     - Zero `Wall.Flip()` (only `revit.info_fix_wall_finish_side`)
     - Bulk `confirmToken` (>20 elements) & `MCP: <op>` undo groups + JSONL audit logs

## Expected Impact vs v2.6
| Metric | v2.5 Monolithic | v2.6 Grouped Default | v2.6 Dynamic Minimal | v2.7 Safe Code Mode (Est.) |
|---|---:|---:|---:|---:|
| Tool schema tokens | ~36,326 | ~8,533 (-76.5%) | ~4,458 (-87.7%) | ~1,200 (-96.7%) |
| Multi-step 200-element batch data tokens | ~25k–50k | ~25k–50k | ~25k–50k | ~1k–3k (-90%+) |
| Simple 1-step UX clarity | High | High | High | Medium |

## Implementation Checklist (When Ready)
- [ ] Add `Jint` package to `src/VibeRevit.McpServer/VibeRevit.McpServer.csproj` only (never in `VibeRevit.Addin`).
- [ ] Build `CodeModeSandbox.cs` wrapping `ToolGroupRegistry` / `ToolExecutor` with statement/memory/timeout limits and a `console.log` capture buffer.
- [ ] Expose `revit_search` + `revit_execute` when `--mode code` is passed in `Program.cs`.
- [ ] Add xUnit safety tests proving `revit_execute` cannot bypass `ReadOnly`, `DocumentGuard`, `AllowUnsafeScript`, or timeout/memory caps.
- [ ] Add `-Layout code` option to `scripts/register-client.ps1` and `scripts/install.ps1`.
