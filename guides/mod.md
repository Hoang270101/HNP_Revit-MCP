# Revit 3D Modeling & Editing Guide (`mod_*`)

3D architectural, structural, site, and editing tools (`GeometryNew` / `GeometryModify` — **requires `FullWrite` mode and a non-protected `*-mcp-test` scratch model**).

## Strict Safety Boundaries
- Production models (`Home_ARC`, `Home_STR`, `Home_MEP`) are **hard-blocked** for 3D geometry writes unless explicit dual overrides are enabled. Do all rough massing/scripting tests on a `*-mcp-test.rvt` copy.
- Always preview destructive/bulk edits with `dryRun: true` first.
- Bulk mutations (`> 20` elements) return a 60-second `confirmToken` — inspect the preview summary before re-calling with `confirmToken`.
- **Never** flip placed walls to fix finishes; use `info_fix_wall_finish_side` instead.

## Recommended Build Order
1. **Datum & Grid:** `mod_create_levels` (Vietnamese `SSL` elevations) -> `mod_create_grids` (Grid `1-A` at `(0,0)`).
2. **Structure:** `mod_create_foundations` -> `mod_create_columns` -> `mod_create_beams` -> `mod_create_floors` (`structural: true`).
3. **Architecture:** `mod_create_walls` -> `mod_place_family_instance` (doors/windows/furniture; set `useFflBase: true` for FFL-referenced elements) -> `mod_create_stair` / `mod_create_railing` -> `mod_create_opening` -> `mod_create_roof` / `mod_create_ceilings` -> `mod_create_rooms`.
4. **Site:** `mod_create_property_line` -> `mod_create_toposolid`.
5. **Edits & Atomic Batches:** `mod_move`, `mod_copy`, `mod_rotate`, `mod_mirror`, `mod_array`, `mod_join_unjoin`, `mod_change_type`, `mod_delete` (default `dryRun: true`), or combine multi-step operations atomically in `mod_batch` (rolls back completely on any error).
6. **Verify:** Capture a 3D/plan snapshot with `exp_view_image` and run `qa_warnings`.
