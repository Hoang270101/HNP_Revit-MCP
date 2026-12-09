# Revit MEP Systems & Routing Guide (`mep_*`)

MEP inspection (`mep_list_systems`, `ReadOnly`) and 3D pipe/duct/conduit/fixture routing (`GeometryNew`/`GeometryModify`, requires `FullWrite` on non-protected models).

## Standard MEP Workflow
1. **Discover Types & Systems First:**
   - Call `mep_list_systems` to list valid piping/duct/electrical system types, pipe/duct/conduit types, and existing systems.
   - Call `read_levels` and `read_families_types` to get exact level names and fixture family/type names.
2. **Route Mains & Risers:**
   - `mep_create_pipes` — specify `systemTypeName`, `pipeTypeName`, `diameter`, and `slopePercent` for gravity drainage (e.g., `-2.0` per TCVN 4474).
   - `mep_create_ducts` — specify rectangular `width`/`height` or round `diameter`.
   - `mep_create_conduits` — route electrical conduits with exact `diameter` and start/end `Point3D`.
3. **Place Fixtures & Connect:**
   - `mep_place_fixtures` — place plumbing/electrical/mechanical/lighting fixtures (use `useFflBase: true` for FFL mounting heights).
   - `mep_connect` — auto-insert elbows, tees, and transitions between nearby open connectors (`maxGapMm`).
4. **Post-Routing QA (Recommended):**
   - Run `qa_mep_connectors` (catch disconnected ends), `qa_pipe_slope` (verify gravity slopes), and `qa_clashes(includeLinked: true)` (check against `Home_STR` beams/slabs).
