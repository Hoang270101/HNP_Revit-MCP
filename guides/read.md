# Revit Read & Query Guide (`read_*`)

Read-only model inspection tools — always safe on production models (`ReadOnly` mode).

## Token-Efficient Query Pattern
1. Start with `read_model_summary` (or `read_levels`, `read_grids`, `read_links`) to get the structural skeleton before querying elements.
2. When calling `read_elements`:
   - Pass `categories` and `levelName` filters to narrow scope.
   - Use `detail: "ids"` or `"summary"` first; use `"full"` only for a small filtered batch (`limit <= 50`).
   - Set `includeLinked: true` when inspecting linked `Home_STR` / `Home_ARC` / `Home_MEP` models.
3. Call `read_element` on specific 64-bit `ElementId`s for exact geometry, bounding box, host, and parameters.
4. Use `read_selection` to inspect what the user currently selected in the Revit viewport.

## Parameters, Materials, & Schedules
- `read_parameters` — batch-read named parameters across up to hundreds of `elementIds` (set `includeTypeParams: true` for type metadata).
- `read_project_parameters` — audit existing `VH_*` shared/project parameter bindings and GUIDs.
- `read_materials` — inspect `MAT-01..MAT-14` RGB colors, transparency, and classes.
- `read_takeoff` — fast count / length / area / volume quantity takeoff grouped by category, family, type, and level.
- `read_schedules` -> `read_schedule` — enumerate and parse live Revit schedule tables for Excel parity checks.
