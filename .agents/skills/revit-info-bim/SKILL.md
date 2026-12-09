---
name: revit-info-bim
description: Information-First BIM workflows in Revit — syncing VH_* shared parameters, Excel parameter tables, MAT-01..14 materials, room finishes, schedules, and zero-shift wall finish-side fixes without altering 3D geometry.
---

# Revit Information-First BIM (`revit-core` + `revit-info`)

## Required MCP Group
- **Grouped layout:** `revit-core` + `revit-info` enabled (both ON by default).
- **Dynamic single-server layout:** call `core_use_groups(enable: ["info"])`.

## Standard Workflow
1. **Verify Session:** Call `core_session_info` to confirm `activeDocument`, `isProtectedDocument`, and `effectiveMode >= InfoWrite`.
2. **Inspect First (`read_*`):**
   - Use `read_model_summary`, `read_project_parameters`, `read_materials`, and `read_elements(detail: "summary")` before writing.
   - Read `vibe://standards/parameters` (`VH_*` GUIDs) and `vibe://standards/naming` (`HNP_<ABBR>_<Name>`).
3. **Parameters & Excel Sync:**
   - Ensure shared parameters: `info_ensure_shared_params(dryRun: true)` -> review -> `dryRun: false`.
   - Bulk update from schedule/Excel tables: `info_apply_param_table(dryRun: true)` (matches by `elementId`, `VH_Key`, or `Mark`) -> review diff -> `dryRun: false`.
   - Targeted edits: `info_set_parameters(dryRun: true)` -> `dryRun: false`.
4. **Materials & Room Finishes:**
   - Manage `MAT-01..MAT-14` RGB/transparency/metadata with `info_upsert_materials`.
   - Write room `Floor Finish`, `Wall Finish`, `Ceiling Finish`, `Base Finish` via `info_apply_finishes`.
5. **Zero-Shift Wall Finish-Side Fix (Mandatory):**
   - **Never flip walls** (`Wall.Flip()` shifts finish-face walls by their full thickness and breaks joins).
   - Always run `info_fix_wall_finish_side(wallIds, dryRun: true)` first, confirm `MaxWallShift == 0.0000 mm` and `MaxInsertShift == 0.0000 mm` (swaps to identical-thickness `_Rev` type via `ChangeTypeId`, even on `Pinned` walls), then commit with `dryRun: false`.
6. **Verify & Export:** Highlight touched elements with `info_set_selection` or export updated schedules via `exp_schedule_csv`.
