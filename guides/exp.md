# Revit Export & Visual Capture Guide (`exp_*`)

Non-destructive read-only exports and visual verification snapshots.

## Recommended Usage
- **Visual Verification (`exp_view_image`):** Export any floor plan, section, elevation, or 3D view as a PNG (`pixelSize: 1920`) after modeling, documentation, or override changes to visually verify the result.
- **Schedules to Excel (`exp_schedule_csv`):** Export Revit schedules as UTF-8 CSV for BOQ / Drawing List comparison.
- **Deliverables:**
  - `exp_pdf` — batch-export sheets/views (`combine: true` for a single set PDF, `paperSize: "A3"`).
  - `exp_dwg` — CAD export using optional saved Revit DWG export setup (`setupName`).
  - `exp_ifc` — OpenBIM IFC export (`ifcVersion: "IFC4"`, optional `viewId` filter).

## Notes
- Always specify clean output paths inside the workspace export/reports directory (never overwrite production `.rvt` files).
- Check `read_views` or `read_sheets` first to get exact `viewIds` / `sheetIds`.
