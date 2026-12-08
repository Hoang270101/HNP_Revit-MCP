# Phase 5 — In-Revit Verification Checklist (MEP, Documentation & Script Escape Hatch)

Run this checklist after restarting Revit 2025 and reloading Antigravity IDE so both run `v2.5.0-phase5` (**104 MCP tools**).

## Pre-Flight
- [ ] `ping` returns `ok: true` and `get_session_info` shows `vibe-revit` connected with `revitApiDllPath` populated and **5 ribbon buttons** (`Mode`, `Protected`, `Script: OFF`, `Bridge`, `Status & Logs`).
- [ ] `Home_ARC_mcp-test.rvt.rvt` is open; switch ribbon mode to **`InfoWrite`** (or **`FullWrite`** for MEP tests), keeping **`Protected: BLOCKED`** and **`Script: OFF`**.

## 1. Phase 4 `.rfa` `audit_families` Re-Verification
- [ ] Open `scratch\HNP_FN_ParamBox_Test.rfa` and run `audit_families(targetDocument="HNP_FN_ParamBox_Test")` — confirm `documentMode="FamilyDocument"`, `unusedParameters: []`, `healthRating="Healthy"`, and zero `Dimension.FamilyLabel` errors.

## 2. Phase 5B — Documentation Suite (`InfoWrite`, non-destructive `dryRun` + commit on scratch)
- [ ] `create_views` — create a `FloorPlan` or `Section` or `3D` view (`dryRun=true`, then commit on scratch).
- [ ] `configure_view` — set `scale=50`, `detailLevel="Fine"`, `displayStyle="ConsistentColors"`, `cropBoxActive=true`.
- [ ] `create_sheets` — create sheet `A-990` `"MCP Phase 5 Verification"` using `HNP_TB_*` titleblock.
- [ ] `place_views_on_sheet` — place the new view onto `A-990` using automatic sheet positioning (`420×297 mm`).
- [ ] `add_dimensions` — run `mode="Grids", gridAxis="Both"` on a plan view (`dryRun=true`).
- [ ] `tag_elements` — tag untagged `Rooms` or `Doors` in a plan view (`dryRun=true`).
- [ ] `add_annotations` — add a `TextNote` with straight leader + a `DetailLine` (`dryRun=true`).
- [ ] `set_view_overrides` — highlight flagged elements with `#FF3B30` solid surface fill + `30%` transparency, visually inspect via `capture_view_image`, then clear overrides (`clearOverrides=true`).

## 3. Phase 5A — MEP Systems & Routing (`FullWrite` on scratch / MEP model)
- [ ] `list_mep_systems` — inspect loaded Pipe/Duct/Conduit types and active systems.
- [ ] `create_pipes` (`dryRun=true` on scratch; verify `-2.0%` sanitary drain slope calculation when PipeType/PipingSystemType are loaded).
- [ ] `create_pipes(targetDocument="Home_MEP", dryRun=true)` — confirm **HARD-BLOCKED** (`PROTECTED_DOCUMENT_BLOCKED`).

## 4. Phase 5C — Optional Unsafe C# Script Escape Hatch (`run_revit_script`)
- [ ] With defaults (`Script: OFF` and no `VIBE_REVIT_ALLOW_SCRIPT`), call `run_revit_script(code="return doc.Title;")` — confirm **BLOCKED** (`INSUFFICIENT_WRITE_TIER`).
- [ ] *(Optional opt-in test)* Only if you intentionally test scripting: set `VIBE_REVIT_ALLOW_SCRIPT=1`, click **`Script: OFF -> ON`** on ribbon, verify `run_revit_script(code="return doc.Title;", dryRun=true)` returns `"Home_ARC_mcp-test.rvt"`, verify `run_revit_script(code="wall.Flip();")` is **BLOCKED**, and verify `run_revit_script(code="return doc.Title;", targetDocument="Home_ARC")` is **HARD-BLOCKED** (`PROTECTED_DOCUMENT_BLOCKED`). Click **`Script: ON -> OFF`** afterward.
