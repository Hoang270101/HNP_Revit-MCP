# VibeRevit MCP v2

Production-quality C# MCP server and multi-version Autodesk Revit add-in (Revit 2025, 2026, and 2027+) for **Vibe Home / House Plan 5** and general house-modelling workflows.

> **Current Milestone:** **v2.5 Complete (Phases 0–5)** — **104 MCP tools** covering Query & Inspection, InfoWrite Parameters/Materials/Finishes/Schedules/Exports, QA Rule Pack (`R0..R10`) & 3D Clash Detection, Core Architectural/Structural/Site Modelling & Zero-Shift `fix_wall_finish_side`, Parametric Family Editor & Audit, MEP Routing, Documentation (Views/Sheets/Tags/Dimensions/Overrides), and an opt-in out-of-process Roslyn C# script escape hatch.

## Architecture

```
MCP Client (Antigravity / Claude Desktop / Claude Code)
   │  MCP over stdio (JSON-RPC 2.0, stderr-only logs)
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
- `src/VibeRevit.Logic` (`net8.0`, 0 NuGet deps): unit conversions, House Plan 5 profile (`SSL/FFL`, grids, `HNP_` naming), hard-enforced `DocumentGuard`, confirmation tokens, JSONL `OperationLogger`, pagination.
- `src/VibeRevit.Revit` (`R2025`/`R2026` `net8.0-windows`, `R2027` `net10.0-windows`): compile-only `Nice3point.Revit.Api.*` refs, `PipeBridgeHost`, `CommandQueue`, `TransactionRunner`, `FailurePreprocessor`, `DialogSuppressor`, `RevitSafetyState`, command handlers.
- `src/VibeRevit.Addin`: thin per-version `IExternalApplication` + Revit **Vibe MCP** ribbon panel. Ships **zero** third-party NuGet DLLs and **zero** `RevitAPI*.dll` files to avoid plugin conflicts.
- `src/VibeRevit.McpServer` (`net10.0`): stdio MCP server, `NamedPipeBridgeClient`, `ServerSafetyGate`, tools, MCP resources, and workflow prompts.
- `tests/VibeRevit.Tests` (`net10.0`, xUnit): automated unit tests + fake-pipe server integration tests.

## Safety & Protected Production Models (Enforced in Code)

1. **ReadOnly by default:** Both `VIBE_REVIT_MAX_MODE` (server) and the Revit **Vibe MCP** ribbon default to `ReadOnly`. Effective mode is strictly `min(serverMax, revitRibbonMode)` — the AI cannot escalate write permissions.
2. **Three Write Tiers:**
   - `Read` — always allowed
   - `InfoWrite` — parameters, materials, finishes, schedules, views/sheets (allowed on both production and scratch models when effective mode >= `InfoWrite`)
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

# Install for Revit 2025 (replace 2025 with 2026 or 2027 if needed)
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025
```

To allow write modes up to `FullWrite` from the MCP server (the Revit ribbon still boots safely in **`ReadOnly`**, **`Protected: BLOCKED`**, **`Script: OFF`** until you click it):

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite
```

What `install.ps1` does automatically:
1. Compiles the Revit add-in (NuGet restores compile-only `Nice3point.Revit.Api.*` refs automatically) and publishes `dist\server\VibeRevit.McpServer.exe`.
2. Runs the xUnit test suite (`111` tests).
3. Deploys the add-in DLLs and `VibeRevit.addin` manifest to `%APPDATA%\Autodesk\Revit\Addins\<RevitVersion>\` (lock-safe side-by-side folder if Revit is currently running).
4. Registers `vibe-revit` in Antigravity IDE (`%USERPROFILE%\.gemini\config\mcp_config.json` and `%USERPROFILE%\.gemini\antigravity\mcp_config.json`, with timestamped backups in `backups\`) and generates local config snippets in `docs\clients\`.

### 3. First Launch & Verify
1. Start (or restart) **Autodesk Revit** — click **Always Load** if prompted for the locally built add-in.
2. Reload MCP in **Antigravity IDE** (or restart Claude Desktop).
3. Confirm the **Vibe MCP** ribbon panel appears with 5 buttons (`Mode`, `Protected`, `Script`, `Bridge`, `Status & Logs`), open a model, and call `ping` from chat.

### Updating & Uninstalling
```powershell
# Update to latest from GitHub
git pull
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite

# Uninstall add-in from Revit 2025
powershell -ExecutionPolicy Bypass -File ".\scripts\uninstall.ps1" -RevitVersion 2025
```

### Multi-Version Compile Check (2025, 2026, 2027)

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\build.ps1" -RevitVersion all
```

## Client Configurations

- **Antigravity IDE:** configured automatically by `install.ps1` (UTF-8 without BOM; sets `"disabled": true` on legacy broken entries if present).
- **Claude Desktop:** pass `-UpdateClaudeDesktop` to `install.ps1`, or copy the generated `docs\clients\claude_desktop_config.snippet.json` into `%APPDATA%\Claude\claude_desktop_config.json`.
- **Claude Code:** copy the generated `docs\clients\claude_code.mcp.json` to `.mcp.json` in your project root, or run:
  ```powershell
  claude mcp add --transport stdio vibe-revit --env VIBE_REVIT_MAX_MODE=ReadOnly -- "<REPO_DIR>\dist\server\VibeRevit.McpServer.exe"
  ```

## Documentation
- [Tool Reference (104 tools)](docs/TOOLS.md)
- [House-Modelling Workflow & Standards](docs/HOUSE_WORKFLOW.md)
- [Revit API Limits & Workarounds](docs/API_LIMITS.md)
- [Phase 0 In-Revit Verification Checklist](docs/CHECKLIST_PHASE0.md)
- [Phase 1 In-Revit Verification Checklist](docs/CHECKLIST_PHASE1.md)
- [Phase 2 In-Revit Verification Checklist](docs/CHECKLIST_PHASE2.md)
- [Phase 3 In-Revit Verification Checklist](docs/CHECKLIST_PHASE3.md)
- [Phase 4 In-Revit Verification Checklist](docs/CHECKLIST_PHASE4.md)
- [Phase 5 In-Revit Verification Checklist](docs/CHECKLIST_PHASE5.md)
