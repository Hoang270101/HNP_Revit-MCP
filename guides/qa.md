# Revit Model QA & Clash Audit Guide (`qa_*`)

Non-destructive quality assurance, clash detection, and rule-pack verification. All `qa_*` checks except `qa_auto_fix` are strictly `ReadOnly`.

## Standard QA Sequence
1. **Baseline Rule Pack:** Run `qa_rule_pack` (covers `R0..R10`: level SSL alignment, naming compliance, room areas, warnings, unjoined walls, door/window schedules, ceiling clearances, South setback rules, MEP slopes/connectors).
2. **Deep-Dive Diagnostics:**
   - `qa_warnings` — group and prioritize Revit model warnings (target: `0` critical warnings).
   - `qa_rooms` — catch unplaced, not-enclosed, redundant rooms and compare against target areas.
   - `qa_duplicates` & `qa_unjoined` — detect overlapping geometry and unjoined wall/floor/beam intersections.
   - `qa_clashes` — 3D solid intersection clash detection within host or across linked models (`includeLinked: true`, e.g., `Home_STR` vs `Home_MEP`).
   - `qa_naming`, `qa_required_params`, `qa_unused_types` — BIM standard hygiene (`HNP_<ABBR>_<Name>`, `VH_*` completeness).
   - `qa_door_window_schedule`, `qa_ceiling_heights`, `qa_mep_connectors`, `qa_pipe_slope` — discipline checks.
3. **Visual Triage (No Geometry Edits):**
   - Select flagged IDs in Revit with `info_set_selection(zoomToSelection: true)` or color-code them in a review view via `doc_view_overrides`.
4. **Auto-Fix (`qa_auto_fix`):**
   - Always preview first (`dryRun: true`). Review affected element IDs before committing (`dryRun: false`). Never run geometry auto-fixes on protected production models.
