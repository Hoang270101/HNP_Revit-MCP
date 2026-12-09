---
name: revit-modeling
description: Revit 3D architectural, structural, and site modeling and editing on scratch *-mcp-test models — levels, grids, walls, floors, roofs, stairs, columns, beams, foundations, toposolids, edits, and atomic batches.
---

# Revit 3D Modeling & Editing (`revit-core` + `revit-model`)

## Required MCP Group
- **Grouped layout:** Enable `revit-model` in MCP Servers (1 click, OFF by default) alongside `revit-core`.
- **Dynamic single-server layout:** call `core_use_groups(enable: ["mod"])`.
- *Safety tier:* `GeometryNew` / `GeometryModify` — **requires `FullWrite` mode and a non-protected `*-mcp-test` scratch model**.

## Hard Boundaries
- Never remodel or overwrite production models (`Home_ARC`, `Home_STR`, `Home_MEP`) — they are hard-blocked in code.
- Always preview destructive or large changes with `dryRun: true` first. Bulk ops (`> 20` elements) require the returned 60s `confirmToken`.
- Never flip walls to change finishes; use `info_fix_wall_finish_side` instead.

## Recommended Build Sequence
1. **Verify Scratch Model:** Confirm `core_session_info` shows `isProtectedDocument: false` and `effectiveMode: FullWrite`.
2. **Datums:** `mod_create_levels` (`SSL` elevations) -> `mod_create_grids` (Grid `1-A` at `(0,0)`, `X_site = x_h`, `Y_site = -y_h`).
3. **Structure:** `mod_create_foundations` -> `mod_create_columns` -> `mod_create_beams` -> `mod_create_floors(structural: true)`.
4. **Architecture:** `mod_create_walls` -> `mod_place_family_instance` (`useFflBase: true` for FFL-referenced doors/windows/furniture) -> `mod_create_stair` / `mod_create_railing` -> `mod_create_opening` -> `mod_create_roof` / `mod_create_ceilings` -> `mod_create_rooms`.
5. **Site:** `mod_create_property_line` -> `mod_create_toposolid`.
6. **Transforms & Batches:** `mod_move`, `mod_copy`, `mod_rotate`, `mod_mirror`, `mod_array`, `mod_join_unjoin`, `mod_change_type`, `mod_delete` (default `dryRun: true`), or group multi-step operations atomically in `mod_batch`.
7. **Verify:** Capture a PNG via `exp_view_image` and check warnings (`qa_warnings`).
