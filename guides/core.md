# Revit Core & Session Guide (`core_*`)

Use `core_*` tools first in every Revit session to verify connectivity, active document, units, and safety mode.

## Standard Session Handshake
1. `core_ping` — confirms the named pipe bridge to the active Revit instance is alive.
2. `core_session_info` — inspect `effectiveMode` (`ReadOnly` | `InfoWrite` | `FullWrite`), `activeDocument`, `isProtectedDocument`, and open documents.
3. `core_project_info` — check Revit version, project title/number, levels, and unit conventions (default `mm`).
4. `core_select_session` — switch PID if multiple Revit instances are open.
5. `core_undo` — undo the last MCP transaction group cleanly (requires write mode).

## Project Conventions (House Plan 5 / BIM Standards)
- **Datums (`SSL` vs `FFL`):** Revit `Level` elements sit at top of structural concrete (`SSL`). Finished floor elevation is `FFL = SSL + h_fin`.
- **Origin:** Internal Origin / Project Base Point `(0, 0)` = Grid `1-A` (`X_site = x_h`, `Y_site = -y_h`).
- **Protected Models:** `Home_ARC`, `Home_STR`, `Home_MEP` allow Read, QA, and Information-First (`InfoWrite`) edits only; 3D geometry mutations require a `*-mcp-test` scratch copy.
- **Dynamic Mode (if enabled):** call `core_use_groups(enable: ["qa"])` or `preset: "family-kit"` to load specialist tools on demand and unload them when done.
