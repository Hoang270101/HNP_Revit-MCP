# Revit Information-First BIM Guide (`info_*`)

Non-destructive **Information ("I" in BIM)** edits — allowed on production models when effective mode >= `InfoWrite`. Never alters 3D construction geometry.

## Core Workflows
1. **Verify Mode:** Confirm `core_session_info` shows `effectiveMode >= InfoWrite`.
2. **Shared Parameters (`VH_*`):** Run `info_ensure_shared_params(dryRun: true)` first to verify bindings/GUIDs from `vibe://standards/parameters`, then commit with `dryRun: false`.
3. **Bulk Parameter / Excel Sync:**
   - Match rows by `elementId`, `VH_Key`, or `Mark` using `info_apply_param_table(dryRun: true)` to preview exact diffs before committing.
   - For targeted updates, use `info_set_parameters(dryRun: true)` -> `dryRun: false`.
4. **Materials & Room Finishes:**
   - `info_upsert_materials` — create/update `MAT-01..MAT-14` RGB/transparency/appearance metadata.
   - `info_apply_finishes` — assign room `Floor Finish`, `Wall Finish`, `Ceiling Finish`, `Base Finish` + `VH_*` metadata.
5. **Schedules & Visual Selection:**
   - `info_create_schedule` — build multi-field schedules with filters, sorting, and grouping.
   - `info_set_selection` — highlight audited/updated `ElementId`s in the Revit UI (optionally `zoomToSelection: true`).

## Mandatory Zero-Shift Wall Finish-Side Rule
- **NEVER flip walls** (`Wall.Flip()` pivots finish-face walls by full thickness and breaks joins).
- Always run `info_fix_wall_finish_side(wallIds, dryRun: true)` first, confirm `MaxWallShift == 0.0000 mm` and `MaxInsertShift == 0.0000 mm` (swaps to identical-thickness `_Rev` type via `ChangeTypeId`, even on `Pinned` walls), then commit with `dryRun: false`.
