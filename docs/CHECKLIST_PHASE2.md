# Phase 2 — Manual In-Revit Verification Checklist

Run after `scripts\install.ps1 -RevitVersion 2025`, restarting Revit 2025, and reloading MCP in Antigravity / Claude Desktop / Claude Code.

## 1. Core Read-Only Checks (`Mode: ReadOnly`)
- [ ] `check_warnings("Home_ARC_mcp-test")` -> confirms `0` warnings (`PASS`).
- [ ] `check_rooms("Home_ARC_mcp-test")` -> confirms all 20 rooms placed & enclosed (`0` unplaced, `0` unenclosed, `0` redundant) and inspects any `VH_TargetArea` variances.
- [ ] `check_duplicates("Home_ARC_mcp-test")` -> checks walls/doors/windows/floors/ceilings for identical overlapping instances.
- [ ] `check_naming("Home_ARC_mcp-test")` -> flags placed non-`HNP_` types (e.g., `"Walls 1"`).
- [ ] `check_required_params(categories=["Doors","Windows","Rooms"], requiredParameters=["VH_Key","Mark"])`.
- [ ] `check_unused_types(loadableFamiliesOnly=true)` -> lists unused loadable family types eligible for safe purge.
- [ ] `check_door_window_schedule("Home_ARC_mcp-test")` -> verifies Marks, `VH_Tag` alignment, and type-name `WxH` vs actual dimensions.
- [ ] `check_ceiling_heights("Home_ARC_mcp-test")` -> confirms FFL clear heights (`SSL - h_fin`) meet `2550 mm` fan / `2400 mm` wet minimums.
- [ ] `check_unjoined("Home_ARC_mcp-test")` -> checks overlapping wall–floor and wall–wall joins.

## 2. Cross-Link Clash Check
- [ ] In Revit, reload the `Home_STR_mcp-test.rvt.rvt` link inside `Home_ARC_mcp-test.rvt.rvt` (if unloaded).
- [ ] Run `check_clashes(categoriesA=["Doors","Windows","Stairs"], categoriesB=["StructuralColumns","StructuralFraming"], includeLinked=true, useSolidIntersection=true)`.
- [ ] Confirm linked structural columns/beams are scanned cleanly using link transforms and solid intersection volumes.

## 3. Configurable Rule Pack (`R0–R10`) & Reports
- [ ] Run `run_rule_pack(targetDocument="Home_ARC_mcp-test", writeReport=true)`.
- [ ] Verify prioritized `.md` and `.json` report files are created in `Revit MCP v2\reports\`.
- [ ] Confirm `R1_stacking`, `R2_fan_clearance`, `R6_levels`, `R7_tag_coverage`, `R8_south_operation` evaluate cleanly on live Revit data.

## 4. Safe Auto-Fix & Guard Checks
- [ ] With Revit ribbon in `Mode: InfoWrite`, call `auto_fix(action="populate_missing_vh_keys", categories=["Walls"], dryRun=true)` -> confirm preview & `confirmToken` returned and model unchanged.
- [ ] Confirm `auto_fix(action="join_unjoined_walls_floors", targetDocument="Home_ARC", dryRun=true)` is **HARD-BLOCKED** (`PROTECTED_DOCUMENT_BLOCKED`) even in `FullWrite` mode.
