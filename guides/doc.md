# Revit Views, Sheets & Documentation Guide (`doc_*`)

2D/3D documentation authoring — `InfoWrite` tier (safe on production models when mode >= `InfoWrite`; creates/edits views, sheets, annotations, and overrides without modifying 3D building geometry).

## End-to-End Sheet Production Sequence
1. **Inspect Existing Setup:** Call `read_levels`, `read_views`, `read_sheets`, and `read_families_types(categories: ["Title Blocks", "Annotation Symbols"])` to get exact template, titleblock (`HNP_TB_*`), and tag family names.
2. **Create & Configure Views:**
   - `doc_create_views` — create `FloorPlan`, `CeilingPlan`, `Section`, `Elevation`, `3D`, `Callout`, or `Drafting` views (preview with `dryRun: true`).
   - `doc_configure_view` — apply scale, `detailLevel`, `displayStyle`, `viewTemplateName`, `cropBox`, and `viewRange`.
3. **Annotate & Dimension:**
   - `doc_add_dimensions` — chain-dimension grids (`grids: true`) or aligned element references (`elementIds`).
   - `doc_tag_elements` — batch-tag walls, doors, windows, rooms, fixtures, or MEP elements (`avoidDuplicates: true`).
   - `doc_add_annotations` — place text notes, room/area tags, or keynotes.
   - `doc_view_overrides` — apply per-element color/halftone/transparency overrides (ideal for QA review views; `reset: true` clears them).
4. **Assemble Sheets & Verify:**
   - `doc_create_sheets` -> `doc_place_views_on_sheet` (supports auto-grid placement when `x`/`y` are omitted).
   - Visually verify with `exp_view_image` or publish with `exp_pdf`.
