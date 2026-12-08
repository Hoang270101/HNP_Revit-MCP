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

## Quick Start (Revit 2025)

```powershell
# Build R2025 add-in, publish MCP server, run unit tests, deploy to Revit 2025, register Antigravity & generate snippets
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025
```

To allow testing `create_wall` on scratch models (`Home_ARC_mcp-test.rvt.rvt`), pass `-ServerMaxMode FullWrite` (the Revit ribbon still boots in `ReadOnly` until you click it to `FullWrite`):

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\install.ps1" -RevitVersion 2025 -ServerMaxMode FullWrite
```

### Multi-Version Compile Check (2025, 2026, 2027)

```powershell
powershell -ExecutionPolicy Bypass -File ".\scripts\build.ps1" -RevitVersion all
```

## Client Configurations

Running `install.ps1` updates Antigravity (`%USERPROFILE%\.gemini\antigravity\mcp_config.json`, with a timestamped backup in `backups\`) and generates ready-to-paste configs in `docs\clients\`:

- **Antigravity:** updated automatically (`vibe-revit` registered; broken `vibe-revit-mcp` and `mcp-server-for-revit` moved to `_disabled_mcpServers`).
- **Claude Desktop:** copy `docs\clients\claude_desktop_config.snippet.json` into `%APPDATA%\Claude\claude_desktop_config.json` (or run `scripts\register-client.ps1 -UpdateClaudeDesktop`).
- **Claude Code:** copy `docs\clients\claude_code.mcp.json` to `.mcp.json` in your repo root, or run:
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
