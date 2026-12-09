---
name: revit-family
description: Authoring parametric Revit .rfa families in the Family Editor — templates, reference planes, parameters/formulas, solid/void forms, face-locking alignments, labeled dimensions, types, materials, MEP connectors, flex-testing, auditing, and guarded loading.
---

# Revit Family Editor Authoring (`revit-core` + `revit-family`)

## Required MCP Group
- **Grouped layout:** Enable `revit-family` in MCP Servers (1 click, OFF by default) alongside `revit-core`.
- **Dynamic single-server layout:** call `core_use_groups(enable: ["fam"])`.

## Recommended Family Authoring Sequence
1. **Create from Template:**
   - Call `fam_list_templates` to find the appropriate metric `.rft` template.
   - Call `fam_new(templatePath, saveAsPath, openInUi: true)` using `HNP_<ABBR>_<Name>.rfa` naming.
2. **Skeleton & Parameters:**
   - `fam_ref_planes` — create named reference planes (`Left`, `Right`, `Front`, `Back`, `Top`, `Bottom`) with `isReference` & `definesOrigin`.
   - `fam_parameters` — define dimensional, material, yes/no, and `VH_*` metadata parameters + formulas.
3. **Geometry & Parametric Locking:**
   - `fam_create_form` — build `Extrusion`, `Blend`, `Revolve`, `Sweep` (profile curves must lie in XY plane `Z = 0`), or `SweptBlend`.
   - `fam_alignment` — lock form faces (`+X/-X/+Y/-Y/+Z/-Z`) onto named reference planes.
   - `fam_dimension` — place aligned dimensions between reference planes with `isEqual: true` (EQ) and `labelParameterName`.
4. **Types, Appearance & Connectors:**
   - `fam_types` — author catalog types and parameter values.
   - `fam_appearance` — assign subcategories, material parameters, and Coarse/Medium/Fine visibility.
   - `fam_mep_connector` — add Piping, Duct, or Electrical connectors on faces for MEP equipment/fixtures.
5. **Flex-Test, Audit & Load:**
   - `fam_flex_test` — non-destructively flex across min/mid/max cases (rolls back automatically, reports warnings/failures).
   - `fam_audit` — inspect constraints, naming, locked dims, and nested families.
   - `fam_load` — load into target project (blocked on protected production models unless explicitly unlocked).
