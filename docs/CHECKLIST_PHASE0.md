# Phase 0 — Manual In-Revit Verification Checklist

Run these steps after `scripts\install.ps1 -RevitVersion 2025` (with `-ServerMaxMode FullWrite` when testing Step 4–6).

## 1. Add-in Load & Runtime Check
- [ ] Restart **Autodesk Revit 2025**.
- [ ] Confirm no assembly load errors or modal warnings appear on startup.
- [ ] Open the **Add-Ins** tab -> **Vibe MCP** panel. Confirm 4 buttons appear:
  - `Mode: ReadOnly`
  - `Protected: BLOCKED`
  - `Bridge: ON`
  - `Status & Logs`
- [ ] Click **Status & Logs** and confirm:
  - Named Pipe shows `\\.\pipe\vibe-revit-mcp-<pid>`
  - `.NET Runtime` logs `.NET 8.0.x`
  - Access Mode is `ReadOnly` and Protected Models Guard is `BLOCKED`
- [ ] Verify `%LOCALAPPDATA%\VibeRevitMcp\sessions\<pid>.json` exists.

## 2. Read-Only Pipeline (`ping`, `get_session_info`, `get_project_info`)
- [ ] Open `Home_ARC_mcp-test.rvt.rvt` in Revit 2025.
- [ ] Restart/reload your MCP client (Antigravity / Claude Desktop / Claude Code) so it picks up `vibe-revit`.
- [ ] Call `ping` -> confirm `ok: true`, Revit 2025 version/build, `.NET 8.0.x`, `accessMode: "readOnly"`.
- [ ] Call `get_session_info` -> confirm `effectiveAccessMode: "readOnly"` and `Home_ARC_mcp-test.rvt` shows `isProtected: false`.
- [ ] Call `get_project_info` -> confirm levels (`Yard`, `1F`, `2F`, `3F`, `Tum`) match Vietnamese `SSL` elevations (`-100`, `400`, `4000`, `7280`, `10180` mm).

## 3. ReadOnly Mode Guard Verification
- [ ] With Revit ribbon still at `Mode: ReadOnly`, call `create_wall(startX=1000, startY=-1000, endX=3000, endY=-1000, level="1F")`.
- [ ] Confirm it is **refused** with `error.code == "READ_ONLY_MODE"`.

## 4. Protected Production Model Guard Verification (Hard-Enforced in Code)
- [ ] In Revit, switch ribbon `Mode` to **`FullWrite`** (and ensure client has `VIBE_REVIT_MAX_MODE=FullWrite`).
- [ ] Open production **`Home_ARC.rvt`** (leave `Protected: BLOCKED`).
- [ ] Call `get_project_info(targetDocument="Home_ARC")` -> confirm `isProtected: true`.
- [ ] Call `create_wall(startX=1000, startY=-1000, endX=3000, endY=-1000, level="1F", targetDocument="Home_ARC", dryRun=true)`.
- [ ] Confirm it is **HARD-BLOCKED** with `error.code == "PROTECTED_DOCUMENT_BLOCKED"` and `Home_ARC.rvt` remains completely unmodified (`isModified: false`).

## 5. Scratch Model Wall Creation (`dryRun` -> Commit -> Undo)
- [ ] Switch active Revit window to **`Home_ARC_mcp-test.rvt.rvt`**.
- [ ] Call `create_wall(startX=1000, startY=-1000, endX=3500, endY=-1000, level="1F", height=3000, useFflBase=true, dryRun=true)`.
- [ ] Confirm `ok: true`, `dryRun: true`, `committed: false`, `appliedFflFinishOffset: 50`, `baseOffset: 50`, and NO wall appears in Revit.
- [ ] Call the same `create_wall` with `dryRun=false`.
- [ ] Confirm `ok: true`, `committed: true`, 64-bit `element.id` + `element.uniqueId` returned, `undoGroup: "MCP: create_wall"`, and the 2500 mm wall appears in Revit on `1F` (+50 mm FFL offset).
- [ ] Check Revit's Undo dropdown -> confirm top item is **`MCP: create_wall`**.
- [ ] Press `Ctrl+Z` (or call `undo_last_mcp_group`) -> confirm the wall disappears in a single undo step.
- [ ] Check `Revit MCP v2\logs\ops-YYYYMMDD.jsonl` -> confirm all attempts (blocked + dryRun + committed) were logged.

## 6. Clean Shutdown Check
- [ ] Switch Revit ribbon back to `Mode: ReadOnly`.
- [ ] Close Revit 2025 and verify `%LOCALAPPDATA%\VibeRevitMcp\sessions\<pid>.json` is deleted cleanly.
