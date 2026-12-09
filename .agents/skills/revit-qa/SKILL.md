---
name: revit-qa
description: Non-destructive Revit BIM QA audits — running R0-R10 rule packs, Revit warning triage, room enclosure/area checks, 3D cross-link clash detection, naming/parameter compliance, and dry-run-first auto-fixes.
---

# Revit BIM QA & Clash Audit (`revit-core` + `revit-qa`)

## Required MCP Group
- **Grouped layout:** `revit-core` + `revit-qa` enabled (both ON by default).
- **Dynamic single-server layout:** call `core_use_groups(enable: ["qa"])`.

## Standard Audit Sequence
1. **Session & Context:** Call `core_session_info` + `core_project_info` + `read_links` to confirm active document, levels (`SSL`), and loaded links.
2. **Baseline Rule Pack:** Run `qa_rule_pack` (evaluates `R0..R10`: level alignment, naming standard, room areas, warnings, unjoined walls, door/window schedule parity, ceiling heights, South setback openings, MEP slope/connectors).
3. **Targeted Checks (All ReadOnly):**
   - `qa_warnings` — group warnings by severity/description (target: `0` critical warnings).
   - `qa_rooms` — detect unplaced, not-enclosed, or redundant rooms and area deviations.
   - `qa_clashes(includeLinked: true)` — 3D solid intersection checks inside host or across links (e.g., `Home_STR` vs `Home_MEP`).
   - `qa_duplicates` & `qa_unjoined` — overlapping elements and unjoined wall/floor/beam intersections.
   - `qa_naming`, `qa_required_params`, `qa_unused_types` — verify `HNP_<ABBR>_<Name>` and `VH_*` metadata completeness.
   - `qa_door_window_schedule`, `qa_ceiling_heights`, `qa_mep_connectors`, `qa_pipe_slope` — discipline checks.
4. **Report & Visual Highlight (No 3D Edits):**
   - Always list exact 64-bit `ElementId`s, category, level, and actionable fixes.
   - Optionally highlight flagged elements with `info_set_selection(zoomToSelection: true)` or color them in a review view (`doc_view_overrides` if `revit-docs` is ON).
5. **Auto-Fix (`qa_auto_fix`):**
   - Always preview with `dryRun: true` first. Never commit geometry auto-fixes on protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`).
