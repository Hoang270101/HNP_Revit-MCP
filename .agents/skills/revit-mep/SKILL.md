---
name: revit-mep
description: Revit MEP systems inspection and 3D routing — listing piping/duct/electrical systems, routing sloped gravity pipes (TCVN 4474), ducts, and conduits, placing FFL fixtures, auto-connecting fittings, and verifying connectors/slopes.
---

# Revit MEP Systems & Routing (`revit-core` + `revit-mep`)

## Required MCP Group
- **Grouped layout:** Enable `revit-mep` in MCP Servers (1 click, OFF by default) alongside `revit-core` (and `revit-qa` for slope/connector checks).
- **Dynamic single-server layout:** call `core_use_groups(enable: ["mep", "qa"])`.

## Standard MEP Workflow
1. **Discover Systems & Types (ReadOnly):**
   - Call `core_session_info` + `mep_list_systems` to enumerate exact piping/duct/electrical system types, pipe/duct/conduit types, and existing systems.
   - Call `read_levels` and `read_families_types` for fixture families/types.
2. **Route Piping, Ducts & Conduits (`FullWrite`, non-protected models):**
   - `mep_create_pipes` — supply `systemTypeName`, `pipeTypeName`, `diameter`, and `slopePercent` (e.g., `-2.0` for TCVN 4474 sanitary drainage).
   - `mep_create_ducts` — rectangular (`width` × `height`) or round (`diameter`).
   - `mep_create_conduits` — electrical conduits with exact `diameter` and start/end `Point3D`.
3. **Fixtures & Auto-Fittings:**
   - `mep_place_fixtures` — place plumbing, electrical, lighting, or mechanical fixtures (`useFflBase: true` for FFL mounting heights).
   - `mep_connect` — auto-insert elbows, tees, and transitions across nearby open connectors (`maxGapMm`).
4. **Post-Routing Verification:**
   - Run `qa_mep_connectors` (open/unconnected ends), `qa_pipe_slope` (verify gravity slopes), and `qa_clashes(includeLinked: true)` against `Home_STR`, then capture a 3D view with `exp_view_image`.
