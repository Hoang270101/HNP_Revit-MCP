# Revit API Limitations & Honest Workarounds

This document tracks Revit API limitations discovered and verified across Revit 2025, 2026, and 2027+, along with how VibeRevit MCP v2 handles them.

## Phase 0 (Verified)
1. **No synchronous `Document.Undo()` API:**
   - **Limit:** Autodesk Revit API intentionally does not expose a direct programmatic `Document.Undo()` method.
   - **Workaround:** Every write runs inside a single `TransactionGroup("MCP: <operation>")` so a single `Ctrl+Z` in Revit undoes the whole operation cleanly. `undo_last_mcp_group` posts `PostableCommand.Undo` via `UIApplication.PostCommand`, which runs asynchronously after the ExternalEvent completes (and assumes no manual user edit occurred in between).
2. **No direct `Document.IsInSketchEditMode` property:**
   - **Limit:** Revit does not provide a single boolean property covering all modal edit modes (sketch edit, group edit, stair edit, in-place edit).
   - **Workaround:** `TransactionRunner` checks `doc.IsReadOnly` and `doc.IsModifiable` first, then catches `Autodesk.Revit.Exceptions.InvalidOperationException` when starting the `TransactionGroup` and returns a structured `EDIT_MODE_BLOCKED` error instructing the user to finish/cancel edit mode.
3. **Revit 2026 / 2027 runtime verification:**
   - **Status:** Compiled cleanly against `Nice3point.Revit.Api` `2025.4.60` (`net8.0-windows`), `2026.4.10` (`net8.0-windows`), and `2027.4.0` (`net10.0-windows`). Only Revit 2025 is installed on the current workstation; 2026 and 2027 are compile-verified until installed.
   - **Revit 2027 add-in isolation manifest:** Revit 2027 introduced manifest-level dependency isolation tags. Because `VibeRevit.Addin` ships zero third-party runtime NuGet DLLs, it already avoids dependency collisions; verify 2027 manifest tags against the 2027 SDK when adopting Revit 2027.

## Phase 3 (Verified Across Revit 2025, 2026 & 2027)
1. **`PropertyLine.Create` is Revit 2027+ only:**
   - **Limit:** Verified directly against Nice3point `RevitAPI.xml`: `PropertyLine.Create(Document, IList<CurveLoop>)` and `PropertyLine.Create(Document, IList<PropertyTableEntry>)` exist in Revit **2027** (`2027.4.0`), NOT in Revit **2025** or **2026**.
   - **Workaround:** `create_property_line` compiles natively under `#if REVIT2027_OR_GREATER`, and on Revit 2025/2026 creates closed site-boundary Model Lines on the requested level work plane when `fallbackToModelLinesOnPre2027=true` (or returns an actionable explanation if disabled).
2. **Never `Wall.Flip()` for Finish-Side Fixes:**
   - **Limit:** Calling `Wall.Flip()` on walls anchored to `Finish Face: Exterior`/`Interior` pivots the wall by its full thickness (e.g., `230 mm`), shifting geometry and breaking joins.
   - **Solution:** VibeRevit intentionally exposes **no `Wall.Flip()` tool**. Use `fix_wall_finish_side`, which duplicates/swaps an identical-thickness reversed `WallType` (`HNP_WA_*_Rev`) via `ChangeTypeId` (works on `Pinned = True` walls) and mathematically verifies `MaxWallShift <= 0.0001 mm` & `MaxInsertShift <= 0.0001 mm` before allowing commit.
3. **Topography:** `TopographySurface` is legacy in Revit 2024+; `create_toposolid` uses `Toposolid.Create` exclusively.

## Phase 4 — Family Editor & Audit (Verified Across Revit 2025, 2026 & 2027)
1. **Cannot create a `.rfa` from nothing without an `.rft` template:**
   - **Limit:** `Application.NewFamilyDocument(string templateFileName)` requires an existing `.rft` template file matching the intended family category and hosting behavior.
   - **Workaround:** Use `family_list_templates` (prioritizes English Metric `.rft` files under `C:\ProgramData\Autodesk\RVT <ver>\Family Templates\English`) followed by `family_new_from_template`.
2. **`NewFamilyDocument` opens headless (background) in Revit:**
   - **Limit:** Revit's `Application.NewFamilyDocument` returns an open `Document` handle without creating a visible UI window/tab.
   - **Workaround:** Passing `savePath` + `openInUi=true` to `family_new_from_template` runs `SaveAs`, closes the headless handle, and calls `UIApplication.OpenAndActivateDocument(savePath)` so the family opens visibly in the Family Editor UI.
3. **Cannot programmatically create in-place families:**
   - **Limit:** Revit API does not expose in-place family creation (`Family.IsInPlace` is read-only). Loadable `.rfa` families are also best practice for House Plan 5 performance and reuse; `audit_families` explicitly flags any in-place families found in a `.rvt` project.
4. **No single API flag for "fully constrained geometry":**
   - **Limit:** Revit does not expose a boolean `IsFullyConstrained` property on `GenericForm` elements, and sketch-level constraints inside `Sweep`/`Blend`/`Revolve` profiles are limited compared to reference-plane alignments.
   - **Workaround:** `audit_families` combines locked alignment/dimension reference inspection with associated-parameter checks as a heuristic (`potentiallyUnconstrainedFormIds`), and `family_flex_test` non-destructively flexes every `FamilyType` (or custom overrides) inside a rolled-back `TransactionGroup`, reporting warnings/errors and measured 3D bounding-box deltas in mm to definitively prove parametric flexing.
5. **Sweep profile plane convention:**
   - **Limit:** `FamilyItemFactory.NewSweep` requires the `SweepProfile` `CurveArrArray` to lie in the XY plane (`Z = 0`), which Revit automatically transforms onto the profile plane perpendicular to the path.
   - **Handled automatically:** `family_create_form(formKind="Sweep")` maps `profilePoints`/`profileLoops` onto the XY plane automatically while building the 3D path on the derived path plane.

## Phase 5 — MEP, Documentation & Optional Roslyn Script (Verified Across Revit 2025, 2026 & 2027)
1. **MEP Auto-Fitting Connections Require Loaded Fitting Families in Routing Preferences:**
   - **Limit:** `Document.Create.NewElbowFitting`, `NewTeeFitting`, and `NewTransitionFitting` succeed only when the target `PipeType`/`DuctType`/`ConduitType` has matching fitting families configured in its Routing Preferences (architectural-only templates without MEP routing tables may fail to auto-insert elbows).
   - **Workaround:** Call `list_mep_systems` first to check loaded `PipeType`/`DuctType`/`ConduitType` and system types; use `Home_MEP.rvt` (or a scratch copy with MEP routing preferences loaded) for full multi-bend routing.
2. **Zero-DLL-Conflict Roslyn Script Architecture (`run_revit_script`):**
   - **Limit:** Loading Roslyn (`Microsoft.CodeAnalysis.CSharp`) inside the Revit process adds 20+ assemblies that frequently conflict with other Revit plugins' Roslyn/Immutable versions.
   - **Solution:** `VibeRevit.McpServer` compiles C# snippets **out-of-process** against the running Revit instance's own `RevitAPI.dll`, `RevitAPIUI.dll`, and `.NET` runtime BCL directory (reported via `PipeSessionRecord`), then streams the compiled assembly bytes over the named pipe to `VibeRevit.Addin`, which executes it inside a collectible `AssemblyLoadContext(isCollectible: true)` and immediately unloads it. `VibeRevit.Addin` ships **zero** third-party NuGet DLLs.
3. **Optional Script Safety Boundaries:**
   - Disabled by default; requires **both** `VIBE_REVIT_ALLOW_SCRIPT=1` in MCP client config **and** clicking **`Script: OFF -> ON`** on the Revit ribbon (resets to `OFF` on every restart), plus **`FullWrite`** mode.
   - Protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`) remain **hard-blocked** even when Script is ON unless Protected Override is also enabled.
   - Static pattern guard rejects `.Flip()` calls to uphold the zero-shift wall-finish rule, and `dryRun=true` is the default so scripts preview and roll back unless explicitly committed.
4. **Dimension & Alignment Getter Quirks (Phase 4 Live Finding):**
   - On alignment constraints created via `NewAlignment`, reading `Dimension.FamilyLabel`, `Dimension.AreSegmentsEqual`, or `Dimension.IsLocked` (on multi-segment dimensions) can throw `InvalidOperationException`; `audit_families` wraps each getter individually.
