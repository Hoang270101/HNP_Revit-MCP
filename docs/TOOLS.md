# VibeRevit MCP v2.6 — Prefixed Tool Groups, Resources & Guides

All **103** MCP tools (102 safe + 1 opt-in `dev_run_script`) use short group prefixes (`core_`, `read_`, `info_`, `exp_`, `qa_`, `doc_`, `mod_`, `mep_`, `fam_`, `dev_`) and return a consistent JSON `ToolEnvelope`:

```json
{
  "ok": true,
  "data": { ... },
  "error": null,
  "page": null,
  "warnings": [ ... ],
  "undoGroup": "MCP: set_parameters",
  "units": "mm",
  "elapsedMs": 14
}
```

On failure, `ok` is `false` and `error` contains `{ code, message, cause, suggestion, elementIds }`.

---

## Modular 1-Click Server Groups & Token Footprint

| MCP Server Entry | CLI `--groups` | Prefix(es) | Tools | Schema (~Tokens) | Default | Guide Resource / Skill |
|---|---|---|---:|---:|---|---|
| **`revit-core`** | `core,read,exp` | `core_`, `read_`, `exp_` | 28 | ~4,156 | **ON** | `vibe://guide/{core,read,exp}` |
| **`revit-info`** | `info` | `info_` | 8 | ~1,842 | **ON** | `vibe://guide/info` / `revit-info-bim` |
| **`revit-qa`** | `qa` | `qa_` | 14 | ~2,535 | **ON** | `vibe://guide/qa` / `revit-qa` |
| **`revit-docs`** | `doc` | `doc_` | 8 | ~2,525 | OFF | `vibe://guide/doc` / `revit-docs` |
| **`revit-mep`** | `mep` | `mep_` | 6 | ~1,735 | OFF | `vibe://guide/mep` / `revit-mep` |
| **`revit-family`** | `fam` | `fam_` | 13 | ~3,790 | OFF | `vibe://guide/fam` / `revit-family` |
| **`revit-model`** | `mod` | `mod_` | 25 | ~6,922 | OFF | `vibe://guide/mod` / `revit-modeling` |
| *(`dev`, opt-in)* | `dev` *(requires `VIBE_REVIT_ALLOW_SCRIPT=1`)* | `dev_` | 1 | — | Hidden | `vibe://guide/dev` |

- **Default ON total (`revit-core` + `revit-info` + `revit-qa`):** 50 tools ≈ **~8,533 tokens** (down **76.5%** from v2.5's 36,326 tokens).
- **Dynamic single-server mode (`--groups minimal --dynamic`):** boots with **29 tools** (`core_`, `read_`, `exp_` + `core_use_groups`) ≈ **~4,458 tokens** (down **87.7%**) and loads/unloads specialist groups at runtime via `core_use_groups`, emitting `notifications/tools/list_changed` and returning the group's workflow guide inline.

---

## `core_` — Session, Safety & Dynamic Loader (5 tools + optional `core_use_groups`)

| Tool | Write Tier | Description |
|---|---|---|
| `core_ping` | `Read` | Verify named-pipe connection, Revit version, runtime, active doc, and safety mode. |
| `core_session_info` | `Read` | Report server vs Revit ribbon modes, effective mode, protected-doc flags, open docs, and PIDs. |
| `core_select_session` | `Read` | Target a specific running Revit PID when multiple Revit windows are open. |
| `core_project_info` | `Read` | Project metadata, Project Base / Survey points, units, protection flag, link count, sorted levels. |
| `core_undo` | `InfoWrite` | Post Revit's native Undo for the most recent committed `MCP: <op>` undo group. |
| `core_use_groups` | `Read` | *(Only with `--dynamic`)* Enable/disable tool groups or presets at runtime (`tools/list_changed`) and return guides inline. |

---

## `read_` — Read-Only Queries, Parameters, Materials, Schedules & Takeoff (18 tools)

| Tool | Write Tier | Description |
|---|---|---|
| `read_elements` | `Read` | Filter elements by category, family, type, level, room, `VH_Key`, or parameter; optional links; `detail=ids\|summary\|full`. |
| `read_element` | `Read` | Full single-element inspection by `elementId`, `uniqueId`, or `vhKey` (host or named link). |
| `read_levels` | `Read` | Sorted levels with elevations + House Plan 5 `SSL/FFL/h_fin` annotations. |
| `read_grids` | `Read` | Grids with start/end points, length, and orientation. |
| `read_views` | `Read` | Paged views with type, scale, level, template, and placed sheet number. |
| `read_sheets` | `Read` | Paged sheets with number, title, titleblock, and placed view names. |
| `read_links` | `Read` | Loaded status, path, element count, origin offset, and rotation of linked models. |
| `read_families_types` | `Read` | Loaded families/types with instance counts, unused filter, and `HNP_<ABBR>_<Name>` compliance. |
| `read_selection` | `Read` | Elements currently selected in the Revit viewport. |
| `read_model_summary` | `Read` | Compact counts by category, levels, grids, rooms, views, sheets, schedules, links, warnings. |
| `read_phases` | `Read` | Chronological construction phases. |
| `read_worksets` | `Read` | User worksets (or `isWorkshared: false`). |
| `read_project_parameters` | `Read` | Project & shared parameter bindings, GUIDs, Instance/Type kind, and bound categories. |
| `read_parameters` | `Read` | Batch-read instance (+ optional type) parameters for one or more elements. |
| `read_materials` | `Read` | Materials with class, HEX/RGB color, transparency, cost, `VH_MatId`, and thermal properties. |
| `read_takeoff` | `Read` | Quantity takeoff (count, length, area `m²`, volume `m³`) grouped by category/family/type/level (+ optional links). |
| `read_schedules` | `Read` | List schedules with category, field count, and row count. |
| `read_schedule` | `Read` | Read schedule headers and paginated body rows. |

---

## `exp_` — Non-Destructive Exports & Visual Capture (5 tools)

| Tool | Write Tier | Description |
|---|---|---|
| `exp_schedule_csv` | `Read` | Export schedule to UTF-8 RFC-4180 CSV without modifying the `.rvt`. |
| `exp_view_image` | `Read` | Export a view or sheet PNG (`pixelSize`, `dpi`) for visual verification. |
| `exp_pdf` | `Read` | Batch-export views/sheets to combined or separate PDFs. |
| `exp_dwg` | `Read` | Export views/sheets to mm DWG files. |
| `exp_ifc` | `Read` | Export IFC (`IFC4RV`/`IFC2x3CV2`/`IFC4x3`) inside a rolled-back transaction. |

---

## `info_` — Information-First BIM Writes (8 tools)

> Allowed on protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`) when effective mode >= `InfoWrite`. Never alters 3D construction geometry.

| Tool | Write Tier | Description |
|---|---|---|
| `info_set_selection` | `Read` | Highlight specific 64-bit ElementIds in Revit (optional zoom to fit). |
| `info_set_parameters` | `InfoWrite` | Batch-set parameters by `elementId`/`uniqueId`/`vhKey` (`dryRun`, bulk >20 `confirmToken`). |
| `info_ensure_shared_params` | `InfoWrite` | Load `config/shared_parameters.txt` (preserving `VH_*` GUIDs) and bind missing categories. |
| `info_apply_param_table` | `InfoWrite` | Bulk-apply tabular rows keyed by `vhKey`/`mark`/`roomNumber`/`elementId`/`uniqueId` (Excel sync). |
| `info_upsert_materials` | `InfoWrite` | Create/update materials (e.g. `MAT-01..MAT-14` RGB, transparency, class, metadata). |
| `info_apply_finishes` | `InfoWrite` | Assign Room `Floor`/`Wall`/`Ceiling`/`Base` finish metadata + `VH_*` finish parameters. |
| `info_create_schedule` | `InfoWrite` | Create a single- or multi-category schedule with requested fields (`dryRun`). |
| `info_fix_wall_finish_side` | `InfoWrite` | **Zero-shift replacement for `Wall.Flip()`** (`dryRun=true` default): swaps to identical-thickness `_Rev` type (safe on Pinned walls) and enforces `MaxWallShift <= 0.0001 mm` & `MaxInsertShift <= 0.0001 mm`. |

---

## `qa_` — Model Checking, Clashes & Rule Pack (14 tools)

| Tool | Write Tier | Description |
|---|---|---|
| `qa_warnings` | `Read` | Group Revit warnings with counts, severity, failing ElementIds, and fixes. |
| `qa_rooms` | `Read` | Flag unplaced, unenclosed, redundant, tiny, and out-of-tolerance rooms (`VH_TargetArea`). |
| `qa_duplicates` | `Read` | Find identical same-type overlapping elements within tolerance. |
| `qa_clashes` | `Read` | Two-stage AABB + Solid boolean 3D clash detection across host + loaded links. |
| `qa_unjoined` | `Read` | Find overlapping Wall–Floor and Wall–Wall pairs missing geometry joins. |
| `qa_naming` | `Read` | Validate placed (and optional unused) types against `HNP_<ABBR>_<Name>` or custom regex. |
| `qa_required_params` | `Read` | Scan categories for missing/empty required parameters (default `VH_Key`, `Mark`). |
| `qa_unused_types` | `Read` | List zero-instance types, flagging loadable `FamilySymbol`s as safely purgeable. |
| `qa_door_window_schedule` | `Read` | Check missing/duplicate Marks, Mark vs `VH_Tag`, type-name `WxH` vs actual size, and BOQ parity. |
| `qa_ceiling_heights` | `Read` | Check FFL clear heights (`SSL - h_fin`) against wet (`2400 mm`) and fan (`2550 mm`) minimums. |
| `qa_mep_connectors` | `Read` | Report unconnected physical Piping/HVAC/Electrical connectors with 3D coordinates. |
| `qa_pipe_slope` | `Read` | Check horizontal pipe slopes against min/max % (default `1.0%–5.0%`, `TCVN 4474`). |
| `qa_rule_pack` | `Read` | Run House Plan 5 `R0..R10` + custom thresholds, prioritize `Critical -> Major -> Minor`, save `.md`/`.json`. |
| `qa_auto_fix` | `InfoWrite` / `GeometryModify` | Dry-run-first fixes (`delete_unplaced_rooms`, `purge_unused_loadable_types`, `populate_missing_vh_keys` [`InfoWrite`]; `join_unjoined_walls_floors` [`GeometryModify`, blocked on protected models]). |

---

## `doc_` — Documentation: Views, Sheets, Tags, Dimensions & Overrides (8 tools)

> All `doc_*` tools are classified **`InfoWrite`** (non-destructive 2D documentation layer).

| Tool | Write Tier | Description |
|---|---|---|
| `doc_create_views` | `InfoWrite` | Batch-create FloorPlan, CeilingPlan, Section, Elevation, or 3D isometric views. |
| `doc_configure_view` | `InfoWrite` | Set view scale, detail level, display style, template, crop box, hidden categories, or reset temp modes. |
| `doc_create_sheets` | `InfoWrite` | Batch-create sheets with titleblock (auto-prefers `HNP_TB_*`), Drawn/Checked/Date, and `VH_Key`. |
| `doc_place_views_on_sheet` | `InfoWrite` | Place views or schedules on a sheet at explicit mm coordinates or automatic grid layout. |
| `doc_tag_elements` | `InfoWrite` | Batch-tag explicit IDs or all untagged visible elements of a category (Doors, Windows, Rooms, etc.). |
| `doc_add_dimensions` | `InfoWrite` | Auto-dimension X/Y/Both grid chains or parallel walls/elements in a 2D view. |
| `doc_add_annotations` | `InfoWrite` | Add text notes (with optional leaders) and detail lines in a 2D view. |
| `doc_view_overrides` | `InfoWrite` | Apply or clear per-element RGB fill/line color, transparency, and halftone in a review view. |

---

## `mod_` — 3D Modelling, Edits & Atomic Batch (25 tools)

> All `mod_*` geometry tools are **hard-blocked in code** on protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`) — use on `*-mcp-test` scratch models in `FullWrite` mode.

| Tool | Write Tier | Description |
|---|---|---|
| `mod_create_levels` | `GeometryNew` | Create/update levels at elevations (with optional floor plans & `VH_Key`). |
| `mod_create_grids` | `GeometryNew` | Create straight or curved grids. |
| `mod_create_walls` | `GeometryNew` | Batch/polyline walls (open or closed), top level, `useFflBase`, location line, `VH_Key`. |
| `mod_create_floors` | `GeometryNew` | Create finish floors (`+h_fin`) or structural slabs with opening loops & slope arrow. |
| `mod_create_ceilings` | `GeometryNew` | Create ceilings with cutout loops and FFL clear height (`useFflBase=true`). |
| `mod_create_roof` | `GeometryNew` | Create flat or sloped footprint roofs. |
| `mod_create_stair` | `GeometryNew` | Create straight or multi-run (L/U) stairs with auto landings & FFL offsets. |
| `mod_create_railing` | `GeometryNew` | Create freestanding polyline railings or auto-hosted stair railings. |
| `mod_create_opening` | `GeometryNew` | Create shaft openings (e.g. Shaft `S1`), floor/roof cutouts, or rectangular wall openings. |
| `mod_create_columns` | `GeometryNew` | Batch-place structural/architectural columns between base/top levels. |
| `mod_create_beams` | `GeometryNew` | Batch-place structural framing beams along start -> end lines. |
| `mod_create_foundations` | `GeometryNew` | Batch-place isolated footings at XY coordinates on a level. |
| `mod_create_toposolid` | `GeometryNew` | Create Revit 2024+ `Toposolid` from boundary + elevation points. |
| `mod_create_property_line` | `GeometryNew` | Native `PropertyLine` on Revit 2027+; closed boundary Model Lines fallback on 2025/2026. |
| `mod_create_rooms` | `GeometryNew` | Batch-place rooms with Number, Name, `VH_RoomId`, `VH_Key`, `VH_TargetArea`. |
| `mod_place_family_instance` | `GeometryNew` | Place hosted doors/windows or level-based furniture/fixtures/casework with FFL offset & rotation. |
| `mod_move` | `GeometryModify` | Translate elements by `(dx, dy, dz)` (bulk >20 `confirmToken`). |
| `mod_copy` | `GeometryNew` | Copy elements by `(dx, dy, dz)`. |
| `mod_rotate` | `GeometryModify` | Rotate elements around vertical Z axis through `center (x, y)`. |
| `mod_mirror` | `GeometryNew` / `Modify` | Mirror elements across 2D axis line (`copy=true\|false`). |
| `mod_array` | `GeometryNew` | Create unassociated linear or radial element arrays. |
| `mod_delete` | `GeometryModify` | Destructive delete (`dryRun=true` default, bulk `confirmToken`, reports cascaded IDs). |
| `mod_join_unjoin` | `GeometryModify` | Join, unjoin, or switch join order for element pairs. |
| `mod_change_type` | `GeometryModify` | Swap compatible `ElementType` on elements (use `info_fix_wall_finish_side` for walls). |
| `mod_batch` | *(highest step tier)* | Execute multiple commands atomically in one `TransactionGroup` with rollback on error or `dryRun=true`. |

---

## `fam_` — Family Editor Authoring & Family Audit (13 tools)

| Tool | Write Tier | Description |
|---|---|---|
| `fam_list_templates` | `Read` | List installed `.rft` family templates, prioritizing English Metric. |
| `fam_new` | `GeometryNew` | Create a new `.rfa` from a template; optionally save and open visibly in Revit UI. |
| `fam_ref_planes` | `GeometryNew` | Create named `ReferencePlane`s with `IsReference` role and origin flag. |
| `fam_parameters` | `InfoWrite` | Add type/instance family or shared parameters, initial values, and two-pass formulas. |
| `fam_create_form` | `GeometryNew` | Create solid/void `Extrusion`/`Blend`/`Sweep`/`Revolve` forms with void cuts & material binding. |
| `fam_dimension` | `GeometryNew` | Dimension parallel `ReferencePlane`s or `FormFace`s with lock, `EQ` symmetry, or parameter label. |
| `fam_alignment` | `GeometryNew` | Align and lock form faces (`+X/-X/+Y/-Y/+Z/-Z`) to named `ReferencePlane`s. |
| `fam_types` | `InfoWrite` | Create/update `FamilyType`s and set unit-converted parameter values. |
| `fam_appearance` | `InfoWrite` | Assign subcategories, bind Material parameters, and configure Coarse/Medium/Fine visibility. |
| `fam_mep_connector` | `GeometryNew` | Place Piping, Duct, Electrical, Conduit, or CableTray connectors on form faces. |
| `fam_flex_test` | `Read` | Non-destructively flex all types (or custom overrides) in a rolled-back transaction and report deltas/warnings. |
| `fam_load` | `GeometryNew` | Load `.rfa` into target `.rvt` (**hard-blocked on protected `Home_ARC/STR/MEP`**). |
| `fam_audit` | `Read` | Dual-mode audit: `.rfa` (unused params, constraints, size, health) OR `.rvt` (in-place, unused, type bloat, `HNP_*`). |

---

## `mep_` — MEP Systems & Routing (6 tools)

| Tool | Write Tier | Description |
|---|---|---|
| `mep_list_systems` | `Read` | List loaded MEP curve types, system types, and active MEP systems with element counts. |
| `mep_create_pipes` | `GeometryNew` | Batch-create plumbing pipes with diameter, optional `slopePercent` (`-2.0` for `TCVN 4474`), and auto-connect. |
| `mep_create_ducts` | `GeometryNew` | Batch-create round or rectangular HVAC ducts with optional auto-connect. |
| `mep_create_conduits` | `GeometryNew` | Batch-create electrical conduits with diameter and optional auto-connect. |
| `mep_place_fixtures` | `GeometryNew` | Batch-place plumbing/mechanical/electrical/lighting fixtures with FFL offset and rotation. |
| `mep_connect` | `GeometryModify` | Connect 2 (or 3 for Tee) MEP elements at their closest unconnected same-domain connectors. |

---

## `dev_` — Optional Unsafe C# Script Escape Hatch (1 tool, Hidden by Default)

| Tool | Write Tier | Description |
|---|---|---|
| `dev_run_script` | `UnsafeScript` | **Hidden unless `VIBE_REVIT_ALLOW_SCRIPT=1`.** Also requires Revit ribbon **`Script: ON`**, `FullWrite`, and non-protected model (`dryRun=true` default). Compiles C# out-of-process via Roslyn in `VibeRevit.McpServer` and blocks `.Flip()`. |

---

## MCP Resources, Prompts & Antigravity Skills

- **Core Project Resources (`revit-core`):** `vibe://profile`, `vibe://standards/naming`, `vibe://standards/parameters`, `vibe://workflow/checklist`
- **Per-Group Task Guides (dynamically scoped to active groups only):**
  - Resources: `vibe://guide/<group>` (`core`, `read`, `info`, `exp`, `qa`, `doc`, `mod`, `mep`, `fam`, `dev`)
  - Prompts: `guide_<group>`, plus `house_workflow(stage)` (`core`), `info_sync()` (`info`), `qa_review(targetDocument)` (`qa`)
- **Progressive-Disclosure Antigravity Skills (`.agents/skills/`):** `revit-info-bim`, `revit-qa`, `revit-docs`, `revit-modeling`, `revit-family`, `revit-mep`
