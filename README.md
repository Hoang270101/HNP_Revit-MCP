# VibeRevit MCP v2

**English** | [Tiếng Việt](README.vi.md)

C# MCP server and multi-version Autodesk Revit add-in (Revit 2025, 2026, and 2027+) for **Vibe Home / House Plan 5** and general BIM workflows.

## TL;DR

### What It Does (103 Tools in 7 Modular Groups)
Connects AI clients (**Antigravity IDE**, **Claude Desktop**, **Claude Code**) to a live Autodesk Revit session over a local current-user Named Pipe:
- **`revit-core` (`core_`, `read_`, `exp_` — 28 tools):** Session handshake, undo, model/element/level/grid/link/parameter/material/schedule queries, quantity takeoff, and PNG/PDF/DWG/IFC/CSV export.
- **`revit-info` (`info_` — 8 tools):** Information-First BIM — `VH_*` shared parameters, bulk Excel parameter sync, `MAT-01..14` materials, room finishes, schedules, viewport highlighting, and **zero-shift wall finish-side fix** (never flips walls).
- **`revit-qa` (`qa_` — 14 tools):** `R0–R10` rule pack, warning triage, room checks, 3D cross-link clash detection, naming/parameter compliance, and dry-run-first auto-fixes.
- **`revit-docs` (`doc_` — 8 tools):** Floor plans, sections, 3D views, view config, sheets, auto-grid viewports, batch tags, grid/element dimensions, annotations, and color overrides.
- **`revit-mep` (`mep_` — 6 tools):** MEP system listing, sloped gravity pipes (`TCVN 4474`), ducts, conduits, fixtures, and auto-connecting fittings.
- **`revit-family` (`fam_` — 13 tools):** Parametric `.rfa` Family Editor authoring, ref planes, formulas, solid/void forms, face-locking alignments, labeled dims, MEP connectors, non-destructive flex-testing, audit, and guarded load.
- **`revit-model` (`mod_` — 25 tools):** 3D architectural/structural/site modeling, edits, and atomic batches (restricted to scratch `*-mcp-test` models).
- **Safe & Token-Lean by Design:** Defaults to `ReadOnly` (server + Revit **Vibe MCP** ribbon), hard-blocks 3D edits on production models (`Home_ARC`/`Home_STR`/`Home_MEP`), ships **0 third-party DLLs** in Revit, and cuts idle tool-schema tokens by **76.5%** (grouped) to **87.7%** (`--dynamic` with `core_use_groups`).

### Quick Install (Windows)
**Requires:** Autodesk Revit 2025 / 2026 / 2027, Git, and [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```powershell
# 1. Install .NET 10 SDK (skip if already installed)
winget install Microsoft.DotNet.SDK.10

# 2. Clone and run the installer (change 2025 to 2026 or 2027 if needed)
git clone https://github.com/Hoang270101/HNP_Revit-MCP.git
cd HNP_Revit-MCP
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite
```

**3. Finish setup:** Restart Revit (click **Always Load** if prompted), reload MCP in Antigravity IDE (or Claude Desktop), open a model, and run `core_ping`. *(The Revit ribbon still starts safely in **ReadOnly** until you click `Mode`.)*

---

> **Current Milestone:** **v2.6 (Modular Prefixed Tool Groups & Task Guides)** — **103 MCP tools** organized into clean short-prefix groups (`core_`, `read_`, `info_`, `exp_`, `qa_`, `doc_`, `mod_`, `mep_`, `fam_`, opt-in `dev_`) with **1-click grouped servers** (~76.5% fewer idle tokens) AND optional **0-click dynamic loading** (`--dynamic` / `core_use_groups`, ~87.7% fewer boot tokens), plus per-group workflow guides (`guides/*.md`, `vibe://guide/<group>`) and progressive-disclosure `.agents/skills/`.

## Architecture

```
MCP Client (Antigravity / Claude Desktop / Claude Code)
   │  MCP over stdio (JSON-RPC 2.0, stderr-only logs)
   │  7 lightweight revit-* group servers OR 1 dynamic server (--groups minimal --dynamic)
   ▼
VibeRevit.McpServer.exe (.NET 10, official ModelContextProtocol C# SDK)
   │  4-byte length-prefixed JSON over Named Pipe (PipeOptions.CurrentUserOnly)
   ▼
VibeRevit.Addin (net8.0-windows for R2025/R2026, net10.0-windows for R2027)
   │  CommandQueue -> ExternalEvent -> TransactionGroup("MCP: <op>") + FailurePreprocessor + DialogSuppressor
   ▼
Autodesk Revit API (64-bit ElementId.Value, ForgeTypeId/UnitUtils)
```

### Projects
- `src/VibeRevit.Contracts` (`net8.0`, 0 NuGet deps): DTOs, error codes, `PipeFraming`, `ToolEnvelope<T>`.
- `src/VibeRevit.Logic` (`net8.0`, 0 NuGet deps): unit conversions, House Plan 5 profile (`SSL/FFL`, grids, `HNP_` naming), hard-enforced `DocumentGuard`, `ToolGroupCatalog`, confirmation tokens, JSONL `OperationLogger`, pagination.
- `src/VibeRevit.Revit` (`R2025`/`R2026` `net8.0-windows`, `R2027` `net10.0-windows`): compile-only `Nice3point.Revit.Api.*` refs, `PipeBridgeHost`, `CommandQueue`, `TransactionRunner`, `FailurePreprocessor`, `DialogSuppressor`, `RevitSafetyState`, command handlers.
- `src/VibeRevit.Addin`: thin per-version `IExternalApplication` + Revit **Vibe MCP** ribbon panel. Ships **zero** third-party NuGet DLLs and **zero** `RevitAPI*.dll` files to avoid plugin conflicts.
- `src/VibeRevit.McpServer` (`net10.0`): stdio MCP server, `ToolGroupRegistry` (`--groups`, `--name`, `--dynamic`), `NamedPipeBridgeClient`, `ServerSafetyGate`, prefixed tools, scoped resources/guides, and workflow prompts.
- `guides/*.md` & `.agents/skills/revit-*/SKILL.md`: concise per-group task instructions loaded only for active groups / relevant tasks.
- `tests/VibeRevit.Tests` (`net10.0`, xUnit): `116` automated unit & fake-pipe integration tests.

## Modular Tool Groups (Low Token Footprint, Less Clicking)

Instead of loading all 100+ tool schemas (~36k tokens) into every chat, `VibeRevit.McpServer.exe` filters tools, resources, and prompts by `--groups`:

| Server Entry | `--groups` | Prefixes | Tools | ~Tokens | Default | Purpose |
|---|---|---|---:|---:|---|---|
| `revit-core` | `core,read,exp` | `core_`, `read_`, `exp_` | 28 | ~4.2k | **ON** | Session, read queries, takeoff, schedules, PNG/PDF/DWG/IFC export |
| `revit-info` | `info` | `info_` | 8 | ~1.8k | **ON** | Parameters, `VH_*` shared params, Excel sync, materials, finishes, zero-shift wall fix |
| `revit-qa` | `qa` | `qa_` | 14 | ~2.5k | **ON** | `R0–R10` rule pack, warnings, rooms, 3D cross-link clashes, naming, auto-fix |
| `revit-docs` | `doc` | `doc_` | 8 | ~2.5k | OFF | Views, view config, sheets, viewports, tags, dimensions, annotations, overrides |
| `revit-mep` | `mep` | `mep_` | 6 | ~1.7k | OFF | MEP systems, sloped pipes (`TCVN 4474`), ducts, conduits, fixtures, auto-fittings |
| `revit-family` | `fam` | `fam_` | 13 | ~3.8k | OFF | Family Editor authoring, constraints, types, connectors, flex-test, audit, load |
| `revit-model` | `mod` | `mod_` | 25 | ~6.9k | OFF | 3D architectural/structural/site modeling, edits & atomic batch (scratch models) |

- **1-Click Grouped Layout (Default):** Only `revit-core`, `revit-info`, and `revit-qa` start enabled (~8.5k tokens — **-76.5%** vs v2.5). Toggle `revit-docs`, `revit-family`, `revit-mep`, or `revit-model` ON/OFF in 1 click in the MCP manager (disabled servers spawn no process and cost 0 tokens), or switch presets in 1 command:
  ```powershell
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Status
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Preset family
  powershell -ExecutionPolicy Bypass -File ".\scripts\set-groups.ps1" -Enable docs,mep
  ```
- **0-Click Dynamic Single-Server Layout (`-Layout single`):** Boots a single lean `vibe-revit` process with `--groups minimal --dynamic` (29 tools, ~4.5k tokens — **-87.7%** vs v2.5). The AI calls `core_use_groups(enable: ["fam"])` on demand, triggering `notifications/tools/list_changed` and receiving `guides/fam.md` inline.

## Safety & Protected Production Models (Enforced in Code)

1. **ReadOnly by default:** Both `VIBE_REVIT_MAX_MODE` (server) and the Revit **Vibe MCP** ribbon default to `ReadOnly`. Effective mode is strictly `min(serverMax, revitRibbonMode)` — the AI cannot escalate write permissions.
2. **Three Write Tiers:**
   - `Read` — always allowed
   - `InfoWrite` — parameters, materials, finishes, schedules, views/sheets, `info_fix_wall_finish_side` (allowed on both production and scratch models when effective mode >= `InfoWrite`)
   - `GeometryNew` / `GeometryModify` — 3D geometry creation/editing (requires effective mode == `FullWrite` **and** Document Guard clearance)
3. **Hard-Enforced Document Guard (Server + Revit Add-in):**
   - Production models **`Home_ARC.rvt`**, **`Home_STR.rvt`**, and **`Home_MEP.rvt`** are hard-blocked from geometry writes in code, even in `FullWrite` mode and even for `dryRun=true`.
   - Scratch copies (`*-mcp-test.rvt*`, `*-sandbox*`) are permitted for geometry writes in `FullWrite` mode.
   - Overriding protection on a production model requires **both** `VIBE_REVIT_ALLOW_PROTECTED_GEOMETRY=1` in the client config **and** clicking `Protected: BLOCKED` -> `OVERRIDE` on the Revit ribbon (which prompts a confirmation dialog and resets to `BLOCKED` on every Revit restart).
4. **Undo Groups & Logs:** Every committed write runs inside a single Revit `TransactionGroup` named `MCP: <operation>` and logs a JSONL record to `logs/ops-YYYYMMDD.jsonl`.

## Installation (Windows)

### 1. Prerequisites
- **Autodesk Revit 2025, 2026, or 2027**
- **.NET 10 SDK** (builds both the `net8.0-windows`/`net10.0-windows` add-in and the `net10.0` MCP server):
  ```powershell
  winget install Microsoft.DotNet.SDK.10
  ```
- **Git** (`winget install Git.Git`)

### 2. Clone & Install
Open PowerShell in the folder where you want to store the repo:

```powershell
git clone https://github.com/Hoang270101/HNP_Revit-MCP.git
cd HNP_Revit-MCP

# Default: Revit 2025 + 1-click grouped layout (revit-core, revit-info, revit-qa ON; others 1 click away)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025
```

Common install variants:

```powershell
# Allow write modes up to FullWrite from server (Revit ribbon still starts in ReadOnly until clicked)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite

# Optional 0-click dynamic single-server mode (--groups minimal --dynamic)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite -Layout single
```

What `install.ps1` does automatically:
1. Compiles the Revit add-in (NuGet restores compile-only `Nice3point.Revit.Api.*` refs automatically) and publishes `dist\server\VibeRevit.McpServer.exe` with `guides\*.md`.
2. Runs the xUnit test suite (`116` tests).
3. Deploys the add-in DLLs and `VibeRevit.addin` manifest to `%APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\` (lock-safe side-by-side folder if Revit is currently running).
4. Registers the grouped `revit-*` entries (or single dynamic `vibe-revit`) in Antigravity IDE (`%USERPROFILE%\.gemini\config\mcp_config.json` and `%USERPROFILE%\.gemini\antigravity\mcp_config.json`, with timestamped backups in `backups\`) and generates local config snippets in `docs\clients\`.

### 3. First Launch & Verify
1. Start (or restart) **Autodesk Revit** — click **Always Load** if prompted for the locally built add-in.
2. Reload MCP in **Antigravity IDE** (or restart Claude Desktop).
3. Confirm the **Vibe MCP** ribbon panel appears with 5 buttons (`Mode`, `Protected`, `Script`, `Bridge`, `Status & Logs`), open a model, and call `core_ping` from chat.

### Updating & Uninstalling
```powershell
# Update to latest from GitHub
git pull
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite

# Switch layouts or update MCP client config only (no Revit restart needed)
powershell -ExecutionPolicy Bypass -File ".\scripts\register-client.ps1" -ServerMaxMode FullWrite -Layout grouped

# Uninstall add-in from Revit 2025
powershell -ExecutionPolicy Bypass -File ".\scripts\uninstall.ps1" -RevitVersion 2025
```

### Multi-Version Compile Check (2025, 2026, 2027)

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\build.ps1" -RevitVersion all
```

## Client Configurations

- **Antigravity IDE:** configured automatically by `install.ps1` (UTF-8 without BOM; disables legacy `vibe-revit` so no duplicate tools appear). Workspace skills in `.agents/skills/revit-*/SKILL.md` are discovered automatically with progressive disclosure.
- **Claude Desktop:** pass `-UpdateClaudeDesktop` to `install.ps1`, or copy one of the generated snippets in `docs\clients\` (`claude_desktop_config.snippet.json`, `claude_desktop_all_groups.snippet.json`, or `claude_desktop_dynamic.snippet.json`) into `%APPDATA%\Claude\claude_desktop_config.json`.
- **Claude Code:** copy `docs\clients\claude_code.mcp.json` to `.mcp.json` in your project root, or add a single group directly:
  ```powershell
  claude mcp add --transport stdio revit-core --env VIBE_REVIT_MAX_MODE=ReadOnly -- "<REPO_DIR>\dist\server\VibeRevit.McpServer.exe" --groups core,read,exp --name revit-core
  ```

## Documentation
- [Tiếng Việt (`README.vi.md`)](README.vi.md)
- [Prefixed Tool Groups & Reference (103 tools)](docs/TOOLS.md)
- [Per-Group Task Guides (`guides/`)](guides/core.md)
- [House-Modelling Workflow & Standards](docs/HOUSE_WORKFLOW.md)
- [Revit API Limits & Workarounds](docs/API_LIMITS.md)
- [Phase 0–5 In-Revit Verification Checklists](docs/CHECKLIST_PHASE5.md)
- [Roadmap RFC: Safe Code Mode (Placeholder)](docs/roadmap/code-mode/README.md)
