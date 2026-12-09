# Revit Family Editor Authoring Guide (`fam_*`)

Build, parameterize, constrain, flex-test, audit, and load `.rfa` families cleanly.

## Recommended Family Authoring Sequence
1. **Template & Create:**
   - `fam_list_templates` — locate the right metric `.rft` template (e.g., `Metric Generic Model.rft`, `Metric Furniture.rft`, `Metric Plumbing Fixture.rft`).
   - `fam_new(templatePath, saveAsPath, openInUi: true)` — follow `HNP_<ABBR>_<Name>.rfa` naming.
2. **Skeleton & Parameters:**
   - `fam_ref_planes` — create named reference planes (`Left`, `Right`, `Front`, `Back`, `Top`, `Bottom`, `Center`) with `isReference` & `definesOrigin`.
   - `fam_parameters` — add dimensional, material, yes/no, and `VH_*` metadata parameters with optional formulas (`W`, `D`, `H`, `Material_Main`, etc.).
3. **Geometry & Constraints:**
   - `fam_create_form` — build solid/void `Extrusion`, `Blend`, `Revolve`, `Sweep`, or `SweptBlend` (remember: `Sweep` profile curves must lie on the XY plane `Z = 0`).
   - `fam_alignment` — lock form faces (`+X/-X/+Y/-Y/+Z/-Z`) to named reference planes so flexing moves geometry cleanly.
   - `fam_dimension` — place aligned dimensions between reference planes with `isEqual: true` (EQ) and `labelParameterName`.
4. **Types, Materials & Connectors:**
   - `fam_types` — define catalog family types and parameter values.
   - `fam_appearance` — create subcategories, bind materials, and control Coarse/Medium/Fine visibility.
   - `fam_mep_connector` — add Piping, Duct, or Electrical connectors on faces when building MEP families.
5. **Verify & Load:**
   - `fam_flex_test` — non-destructively flex across min/mid/max sizes (rolls back inside transaction, reports any warnings/failures).
   - `fam_audit` — inspect naming, constraints, locked dims, and nested families before loading.
   - `fam_load` — load `.rfa` into target project (guarded against protected production models unless explicitly unlocked).
