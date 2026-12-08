# Phase 4 — In-Revit Verification Checklist (Family Creation & Audit)

Run this checklist after restarting Revit 2025 and reloading Antigravity IDE so both run `v2.4.0-phase4` (**89 MCP tools**).

## Pre-Flight
- [ ] `ping` returns `ok: true` and `get_session_info` shows `vibe-revit` connected.
- [ ] `Home_ARC_mcp-test.rvt.rvt` is open in Revit 2025; switch ribbon mode to **`FullWrite`** (keep **`Protected: BLOCKED`**).

## 1. Template Discovery & Project Family Audit (`Read`)
- [ ] Call `family_list_templates(search="Generic Model", language="English")` — confirm `Metric Generic Model.rft` is returned first.
- [ ] Call `audit_families(targetDocument="Home_ARC_mcp-test.rvt", limit=20)` — confirm `documentMode="ProjectDocument"` with in-place, unused, and `HNP_*` naming findings.

## 2. End-to-End Parametric Family Creation (House Plan 5 Test Family)
- [ ] Call `family_new_from_template(templateNameOrPath="Metric Generic Model", savePath="<REPO_DIR>/scratch/HNP_FN_ParamBox_Test.rfa", openInUi=true, overwriteExisting=true)` — confirm the `.rfa` opens visibly in a Revit Family Editor tab.
- [ ] Call `family_add_reference_planes` to add `Right_Edge` (`X=600 mm`), `Back_Edge` (`Y=400 mm`), and `Top_Edge` (`Z=800 mm`) as `StrongReference`.
- [ ] Call `family_add_parameters` to add `Width` (`Length`, `Geometry`, `600`), `Depth` (`Length`, `Geometry`, `400`), `Height` (`Length`, `Geometry`, `800`), `Area_Calc` (`Area`, `Data`, formula `Width * Depth`), and `Finish_Mat` (`Material`, `Materials`).
- [ ] Call `family_create_form(formKind="Extrusion", isSolid=true, profilePoints=[[0,0],[600,0],[600,400],[0,400]], startOffset=0, endOffset=800, subcategoryName="Cabinet_Body", materialParameterName="Finish_Mat")`.
- [ ] Call `family_add_alignment` locking `+X -> Right_Edge`, `+Y -> Back_Edge`, `+Z -> Top_Edge`, `-X -> Center (Left/Right)`, `-Y -> Center (Front/Back)`.
- [ ] Call `family_add_dimension` labeling `Center (Left/Right) <-> Right_Edge` as `Width`, `Center (Front/Back) <-> Back_Edge` as `Depth`, and `Ref. Level` / elevation planes as `Height`.
- [ ] Call `family_set_appearance` setting `visibleInCoarse=false, visibleInMedium=true, visibleInFine=true`.
- [ ] Call `family_add_mep_connector(domain="Pipe", hostFormElementId=<formId>, faceDirection="-Y", systemType="DomesticColdWater", diameter=25, flowDirection="In")`.

## 3. Types, Non-Destructive Flex-Test & `.rfa` Audit
- [ ] Call `family_set_types` creating `Small_600x400x800` and `Large_1200x600x1000`.
- [ ] Call `family_flex_test(testAllTypes=true)` — confirm both types **PASS** with `0` errors, `geometryFlexedAcrossCases: true`, and `maxDeltaMm >= 600` (proving geometry flexed cleanly without dirtying the family!).
- [ ] Call `audit_families` on the open `.rfa` — confirm `documentMode="FamilyDocument"`, `unusedParameters` empty, and `healthRating="Healthy"`.

## 4. Protected-Model Guard & Load Into Scratch Project
- [ ] Call `family_load_into_project(targetProjectDocument="Home_ARC", dryRun=true)` — confirm **HARD-BLOCKED** (`PROTECTED_DOCUMENT_BLOCKED`) before touching Revit!
- [ ] Call `family_load_into_project(targetProjectDocument="Home_ARC_mcp-test.rvt")` — confirm family loads into the scratch model and returns its symbol names (`Small_600x400x800`, `Large_1200x600x1000`).
- [ ] Optionally call `place_family_instance` on `Home_ARC_mcp-test.rvt` to place an instance and `capture_view_image` to inspect it visually!
