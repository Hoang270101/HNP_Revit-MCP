---
name: revit-docs
description: Revit 2D documentation production — creating/configuring floor plans, sections, and 3D views, building sheets, placing viewports, chain-dimensioning grids/elements, batch tagging, annotations, and color overrides.
---

# Revit Views, Sheets & Documentation (`revit-core` + `revit-docs`)

## Required MCP Group
- **Grouped layout:** Enable `revit-docs` in MCP Servers (1 click, OFF by default) alongside `revit-core`.
- **Dynamic single-server layout:** call `core_use_groups(enable: ["doc"])`.
- *Safety tier:* `InfoWrite` (allowed on production models when effective mode >= `InfoWrite`; never modifies 3D building geometry).

## Standard Documentation Workflow
1. **Discover Existing Setup:**
   - Call `core_session_info` (verify `InfoWrite`+), `read_levels`, `read_views`, `read_sheets`, and `read_families_types(categories: ["Title Blocks", "Annotation Symbols"])`.
2. **Create & Configure Views:**
   - `doc_create_views` (`FloorPlan`, `CeilingPlan`, `Section`, `Elevation`, `3D`, `Callout`, `Drafting`; preview with `dryRun: true`).
   - `doc_configure_view` (scale, `detailLevel`, `displayStyle`, `viewTemplateName`, `cropBox`, `viewRange`).
3. **Annotate & Dimension:**
   - `doc_add_dimensions` — chain grid dimensions (`grids: true`) or aligned element dimensions (`elementIds`).
   - `doc_tag_elements` — batch-tag categories (`avoidDuplicates: true`; supports Room tags via `SpatialElementTag`).
   - `doc_add_annotations` — place text notes, room/area tags, or keynotes.
   - `doc_view_overrides` — per-element color/halftone/transparency overrides (use `reset: true` to clear).
4. **Assemble Sheets & Export:**
   - `doc_create_sheets` (using `HNP_TB_*` titleblock) -> `doc_place_views_on_sheet` (auto-grid if `x`/`y` omitted).
   - Capture visual verification with `exp_view_image` or publish deliverables via `exp_pdf` / `exp_dwg`.
