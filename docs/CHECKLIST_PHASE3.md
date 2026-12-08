# Phase 3 — Manual In-Revit Verification Checklist

Run after `scripts\install.ps1 -RevitVersion 2025 -ServerMaxMode FullWrite`, restarting Revit 2025, switching Revit ribbon to **`Mode: FullWrite`** (keeping **`Protected: BLOCKED`**), and reloading MCP in Antigravity / Claude Desktop / Claude Code.

## 1. Protected Production Model Guard (`Home_ARC.rvt` / `Home_STR.rvt`)
- [ ] Confirm `create_walls`, `create_floors`, `delete_elements`, and `batch_execute` (containing any `model.*` step) targeting `Home_ARC` are **HARD-BLOCKED** (`PROTECTED_DOCUMENT_BLOCKED`) even in `FullWrite`.
- [ ] Confirm `fix_wall_finish_side(wallIds=[...], dryRun=true)` IS allowed in `InfoWrite` mode.

## 2. Shell, Structure, Site & Placement on Scratch Model (`Home_ARC_mcp-test.rvt`)
- [ ] `create_walls` with a 4-point closed polyline outside the house footprint (e.g., `X=[14000..16000], Y=[-1000..-3000]` on `1F`, `useFflBase=true`, `dryRun=true` -> `dryRun=false`) -> 4 walls created in `"MCP: create_walls"`; `undo_last_mcp_group` removes all 4 cleanly.
- [ ] `create_floors` with outer polygon + interior opening cutout (`dryRun=true` -> verify `0` errors).
- [ ] `create_ceilings` with `heightAboveLevel=2800, useFflBase=true` (`dryRun=true` -> confirms `heightAboveSsl=2850` on `1F`).
- [ ] `create_opening(kind="shaft", baseLevel="1F", topLevel="3F", boundary=[...], dryRun=true)`.
- [ ] `create_property_line(boundary=[...], level="Yard", dryRun=true)` -> confirms pre-2027 Model Lines fallback works cleanly on Revit 2025.
- [ ] `place_family_instance` (furniture on `1F` with `rotationDeg=90`, `dryRun=true` -> `dryRun=false`) -> `move_elements` -> `copy_elements` -> `rotate_elements` -> `delete_elements(dryRun=true)` -> `delete_elements(dryRun=false)`.

## 3. Zero-Shift `fix_wall_finish_side` Verification
- [ ] Run `fix_wall_finish_side(wallIds=[<an exterior wall ID with a window/door insert>], dryRun=true)`.
- [ ] Verify `allPassedZeroShift: true`, `maxWallShiftMm: 0`, `maxInsertShiftMm: 0`, `insertCount >= 1`, and original wall unchanged after dry-run rollback.

## 4. Atomic `batch_execute` Verification
- [ ] Run `batch_execute` combining `model.create_walls` + `params.set` with `dryRun=true` -> confirm both steps succeed inside one `TransactionGroup("MCP: batch_execute")` and roll back completely cleanly.
