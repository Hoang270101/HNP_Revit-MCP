# Phase 1 — Manual In-Revit Verification Checklist

Run after `scripts\install.ps1 -RevitVersion 2025` (restart Revit 2025 to load the new Phase 1 add-in folder, then reload MCP in Antigravity / Claude Desktop / Claude Code).

## 1. Read & Discovery (works in `Mode: ReadOnly`)
- [ ] `get_model_summary("Home_ARC_mcp-test")` -> returns category counts, 20 placed rooms, 40+ sheets, 1 Revit link, `0` warnings.
- [ ] `list_levels("Home_ARC_mcp-test")` -> confirms `Yard -100`, `1F 400`, `2F 4000`, `3F 7280`, `Tum 10180` with `profileFflMm` & `profileFinishMm`.
- [ ] `list_grids("Home_ARC_mcp-test")` -> confirms grids `1..4` (`vertical_X`) and `A..C` (`horizontal_Y`).
- [ ] `list_links("Home_ARC_mcp-test")` -> confirms linked `Home_STR_mcp-test` status, origin `(0,0,0)`, element count.
- [ ] `query_elements(category="Doors", level="1F", detail="summary")` -> returns paged doors with 64-bit `id` + `uniqueId` + `vhKey`.
- [ ] `query_elements(category="StructuralColumns", includeLinked=true, limit=10)` -> returns columns straight from linked `Home_STR`!
- [ ] `list_families_types(category="Walls", onlyNonCompliantHnp=true)` -> flags any non-`HNP_WA_*` wall types.
- [ ] `set_selection(elementIds=[<one door id>], zoomToFit=true)` -> highlights and zooms to that door in Revit; `get_selection` returns it.
- [ ] `quantity_takeoff(categories=["Walls","Rooms"], groupBy="category,level")` -> returns lengths, areas (`m²`), volumes (`m³`).
- [ ] `list_materials(limit=20)` -> lists materials with HEX colors, transparency, and thermal properties.
- [ ] `get_phases`, `get_worksets`, `get_project_parameters`, `list_views`, `list_sheets`, `list_schedules`.

## 2. Visual Capture & Exports (non-destructive, works in `Mode: ReadOnly`)
- [ ] `capture_view_image(viewName="ARCH_1F_Furniture", pixelSize=1920, dpi=150)` -> writes PNG on disk; open/inspect image to verify readability.
- [ ] `export_pdf(sheetNumbers=["A.101"], combine=true)` -> writes PDF cleanly.
- [ ] `export_schedule_csv(scheduleName=<existing schedule>)` -> writes clean UTF-8 CSV.

## 3. Information-First Writes (requires `Mode: InfoWrite` on BOTH server and Revit ribbon)
- [ ] Switch Revit ribbon to **`Mode: InfoWrite`** (keep `Protected: BLOCKED`).
- [ ] `ensure_shared_parameters(dryRun=true)` -> verifies all 12 `VH_*` shared parameters match `shared_parameters.txt` GUIDs.
- [ ] `upsert_materials(materials=[{name:"HNP_MAT_TestPreview", materialClass:"Paint", hexColor:"#2F4B3C"}], dryRun=true)` -> previews `"created"` and rolls back cleanly.
- [ ] `apply_finishes(finishes=[{roomNumber:"RM-101", floorFinish:"MAT-03 Test"}], dryRun=true)` -> previews room finish update and rolls back cleanly.
- [ ] Confirm `set_parameters` with >20 items and `dryRun=false` without a `confirmToken` returns `CONFIRMATION_REQUIRED`; re-running with `dryRun=true` issues a `confirmToken`.
- [ ] Confirm `create_wall` is still **blocked** in `Mode: InfoWrite` (`INSUFFICIENT_WRITE_TIER`).
