# VibeRevit MCP v2 — Tool, Resource & Prompt Reference (Phases 0–5 Complete)

All 104 tools return a consistent JSON `ToolEnvelope`:

```json
{
  "ok": true,
  "data": { ... },
  "error": null,
  "page": null,
  "warnings": [ ... ],
  "undoGroup": "MCP: set_parameters",
  "units": "mm",
  "elapsedMs": 14
}
```

On failure, `ok` is `false` and `error` contains `{ code, message, cause, suggestion, elementIds }`.

---

## Phase 0 — Session, Spike & Safety (6 tools)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `ping` | `Read` | `Application.VersionName/Number/Build`, `Documents`, `UIDocument.ActiveView` | Verifies named-pipe connection, .NET runtime, active doc, and safety mode. |
| `get_session_info` | `Read` | `Application.Documents`, `ElementId.Value` | Reports server vs Revit ribbon access modes, effective mode, protected-doc flags, open docs, and PIDs. |
| `revit_select_session` | `Read` | *(Server-side session selector)* | Targets a specific running Revit PID when multiple Revit windows are open. |
| `get_project_info` | `Read` | `Document.ProjectInformation`, `BasePoint.GetProjectBasePoint/GetSurveyPoint`, `UnitUtils.ConvertFromInternalUnits` | Project metadata, base/survey points, units, protection flag, link count, sorted levels. |
| `create_wall` | `GeometryNew` | `Wall.Create`, `Line.CreateBound`, `UnitUtils.ConvertToInternalUnits`, `BuiltInParameter.WALL_KEY_REF_PARAM`, `TransactionGroup`, `IFailuresPreprocessor` | Creates a straight wall (`dryRun`, `useFflBase`). **Hard-blocked on protected models (`Home_ARC/STR/MEP`).** |
| `undo_last_mcp_group` | `InfoWrite` | `RevitCommandId.LookupPostableCommandId(PostableCommand.Undo)`, `UIApplication.PostCommand` | Posts Revit's native Undo for the most recent committed `MCP: <op>` undo group. |

---

## Phase 1A — Query & Discovery (14 tools)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `query_elements` | `Read` | `FilteredElementCollector`, `RevitLinkInstance.GetLinkDocument`, `GetTotalTransform`, `Document.GetRoomAtPoint`, `FamilyInstance.Room` | Filter by category, family, type, level, room, `VH_Key`, or parameter; optional linked models; paged (`ids`/`summary`/`full`). |
| `get_element` | `Read` | `Document.GetElement`, `Element.Parameters`, `Element.get_BoundingBox` | Full single-element inspection by `elementId`, `uniqueId`, or `vhKey` (also inside named links). |
| `list_levels` | `Read` | `FilteredElementCollector(Level)`, `Level.Elevation` | All levels sorted by elevation + House Plan 5 `SSL/FFL/h_fin` annotations. |
| `list_grids` | `Read` | `FilteredElementCollector(Grid)`, `Grid.Curve` | All grids with start/end points, length, and orientation (`vertical_X`/`horizontal_Y`/`angled`/`curved`). |
| `list_views` | `Read` | `FilteredElementCollector(View)`, `ViewSheet.GetAllPlacedViews` | Paged view list with type, scale, level, template, and placed sheet number. |
| `list_sheets` | `Read` | `FilteredElementCollector(ViewSheet)`, `OST_TitleBlocks` | Paged sheet list with sheet number, title, titleblock, and placed view names. |
| `list_links` | `Read` | `RevitLinkInstance`, `RevitLinkType.GetLinkedFileStatus`, `GetTotalTransform` | Loaded status, path, element count, origin offset, and rotation of linked models. |
| `list_families_types` | `Read` | `WhereElementIsElementType`, `ElementType.FamilyName` | Loaded families/types with placed instance counts, unused filter, and `HNP_<ABBR>_<Name>` compliance flag. |
| `get_selection` | `Read` | `UIDocument.Selection.GetElementIds` | Returns elements currently selected in Revit. |
| `set_selection` | `Read` | `UIDocument.Selection.SetElementIds`, `UIDocument.ShowElements` | Highlights specific 64-bit ElementIds in Revit (optional zoom to fit). |
| `get_model_summary` | `Read` | `FilteredElementCollector`, `Document.GetWarnings`, `Room` | Compact counts by category, levels, grids, rooms, views, sheets, schedules, links, warnings. |
| `get_phases` | `Read` | `Document.Phases` | Lists construction phases in chronological order. |
| `get_worksets` | `Read` | `Document.IsWorkshared`, `FilteredWorksetCollector`, `WorksetTable` | Lists user worksets (or reports `isWorkshared: false`). |
| `get_project_parameters` | `Read` | `Document.ParameterBindings`, `SharedParameterElement`, `LabelUtils.GetLabelForSpec/Group` | Lists all project & shared parameter bindings, GUIDs, Instance/Type kind, and bound categories. |

---

## Phase 1B — Parameters, Materials & Finishes (`Read` + `InfoWrite`, 7 tools)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `get_parameters` | `Read` | `Element.Parameters`, `Parameter.GetUnitTypeId`, `UnitUtils.ConvertFromInternalUnits` | Reads instance (+ optional type) parameters for one or more elements. |
| `set_parameters` | `InfoWrite` | `Element.LookupParameter`, `Parameter.Set`, `UnitUtils.ConvertToInternalUnits` | Batch-sets parameters by `elementId`/`uniqueId`/`vhKey` (`dryRun`, bulk >20 `confirmToken`). Permitted on production models in `InfoWrite`. |
| `ensure_shared_parameters` | `InfoWrite` | `Application.OpenSharedParameterFile`, `BindingMap.Insert/ReInsert`, `GroupTypeId.IdentityData` | Loads `config/shared_parameters.txt` (preserving `VH_*` GUIDs) and binds missing categories. |
| `apply_parameter_table` | `InfoWrite` | `FilteredElementCollector`, `Parameter.Set` | Bulk-applies tabular rows keyed by `vhKey`/`mark`/`roomNumber`/`elementId`/`uniqueId` (Revit side of Excel sync). |
| `list_materials` | `Read` | `Material`, `PropertySetElement.GetThermalAsset`, `AppearanceAssetElement` | Lists materials with class, HEX/RGB color, transparency, cost, `VH_MatId`, and thermal properties. |
| `upsert_materials` | `InfoWrite` | `Material.Create`, `Material.Color`, `BuiltInParameter.ALL_MODEL_*` | Creates or updates materials (e.g., `MAT-01..MAT-14`) inside `"MCP: upsert_materials"`. |
| `apply_finishes` | `InfoWrite` | `Room`, `BuiltInParameter.ROOM_FINISH_*`, `VH_Finish*`, `VH_TargetArea` | Sets Room finish metadata + `VH_*` finish parameters matched by ID, Room Number, or `VH_RoomId`. |

---

## Phase 1C — Quantities, Schedules & Exports (9 tools)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `quantity_takeoff` | `Read` | `FilteredElementCollector`, `CURVE_ELEM_LENGTH`, `HOST_AREA_COMPUTED`, `HOST_VOLUME_COMPUTED`, `Room.Area/Volume` | Aggregates count, length, area (`m²`), volume (`m³`) by category/family/type/level (+ optional linked models). |
| `list_schedules` | `Read` | `FilteredElementCollector(ViewSchedule)`, `TableSectionData` | Lists schedules with category, field count, and data row count. |
| `read_schedule` | `Read` | `TableView.GetCellText(SectionType.Body, r, c)` | Reads schedule headers and paginated rows. |
| `create_schedule` | `InfoWrite` | `ViewSchedule.CreateSchedule`, `ScheduleDefinition.GetSchedulableFields/AddField` | Creates a single- or multi-category schedule with requested fields (`dryRun`). |
| `export_schedule_csv` | `Read` | `TableView.GetCellText` | Writes clean UTF-8 RFC-4180 CSV to disk without modifying the `.rvt`. |
| `capture_view_image` | `Read` | `Document.ExportImage(ImageExportOptions)` | Exports a view/sheet PNG (`pixelSize`, `dpi`) so the AI can visually inspect its work. |
| `export_pdf` | `Read` | `Document.Export(folder, viewIds, PDFExportOptions)` | Exports views/sheets to combined or separate PDFs. |
| `export_dwg` | `Read` | `Document.Export(folder, prefix, viewIds, DWGExportOptions)` | Exports views/sheets to mm DWG files. |
| `export_ifc` | `Read` | `Document.Export(folder, name, IFCExportOptions)` inside a rolled-back `Transaction` | Exports IFC (`IFC4RV`/`IFC2x3CV2`/`IFC4x3`) without dirtying the `.rvt`. |

---

## Phase 2 — Model Checking & QA Engine (14 tools)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `check_warnings` | `Read` | `Document.GetWarnings`, `FailureMessage.GetFailingElements` | Groups all Revit warnings with counts, severity, failing ElementIds, and fixes. |
| `check_rooms` | `Read` | `Room`, `SpatialElement.GetBoundarySegments`, `VH_TargetArea` | Flags unplaced, unenclosed, redundant, tiny, and out-of-tolerance rooms. |
| `check_duplicates` | `Read` | `LocationPoint`, `LocationCurve`, `Element.get_BoundingBox` | Finds identical same-type overlapping elements within tolerance (order-independent curves). |
| `check_clashes` | `Read` | `RevitLinkInstance.GetLinkDocument`, `SolidUtils.CreateTransformed`, `BooleanOperationsUtils.ExecuteBooleanOperation`, `JoinGeometryUtils.AreElementsJoined` | Two-stage AABB + Solid boolean intersection clash check across host + loaded links (cm³ overlap volume). |
| `check_unjoined` | `Read` | `JoinGeometryUtils.AreElementsJoined` | Finds overlapping Wall–Floor and Wall–Wall pairs missing geometry joins. |
| `check_naming` | `Read` | `ElementType.FamilyName/Name` | Validates placed (and optional unused) types against `HNP_<ABBR>_<Name>` or custom regex. |
| `check_required_params` | `Read` | `Element.LookupParameter` | Scans categories for missing/empty required parameters (default `VH_Key`, `Mark`). |
| `check_unused_types` | `Read` | `WhereElementIsElementType`, `FamilySymbol` | Lists zero-instance types, marking loadable `FamilySymbol`s as safely auto-purgeable. |
| `check_door_window_schedule` | `Read` | `DOOR_WIDTH/HEIGHT`, `WINDOW_WIDTH/HEIGHT`, `ALL_MODEL_MARK`, `VH_Tag` | Checks missing/duplicate Marks, Mark vs `VH_Tag`, type-name `WxH` vs actual size, and optional BOQ marks. |
| `check_ceiling_heights` | `Read` | `CEILING_HEIGHTABOVELEVEL_PARAM`, House Plan 5 `h_fin` | Checks FFL clear heights (`SSL - h_fin`) against wet (`2400 mm`) and ceiling-fan (`2550 mm`) minimums. |
| `check_mep_connectors` | `Read` | `MEPCurve.ConnectorManager`, `MEPModel.ConnectorManager`, `Connector.IsConnected` | Reports unconnected physical Piping/HVAC/Electrical connectors with 3D coordinates. |
| `check_pipe_slope` | `Read` | `Pipe`, `BuiltInParameter.RBS_PIPE_SLOPE` | Checks horizontal pipe slopes against min/max % (default `1.0%–5.0%`, `TCVN 4474`). |
| `run_rule_pack` | `Read` | All QA snapshot extractors + `QaRuleEngine` (`VibeRevit.Logic`) | Runs House Plan 5 `R0..R10` + custom thresholds, prioritizes `Critical -> Major -> Minor`, and saves `.md` + `.json` reports. |
| `auto_fix` | `InfoWrite` / `GeometryModify` | `Document.Delete`, `Parameter.Set`, `JoinGeometryUtils.JoinGeometry` | Safe dry-run-first fixes (`delete_unplaced_rooms`, `purge_unused_loadable_types`, `populate_missing_vh_keys` [`InfoWrite`]; `join_unjoined_walls_floors` [`GeometryModify` — hard-blocked on protected models]). |

---

## Phase 3 — Core Modelling, Safe Edits & Batch (26 tools)

> All `GeometryNew` and `GeometryModify` tools are **hard-blocked in code** on protected production models (`Home_ARC.rvt`, `Home_STR.rvt`, `Home_MEP.rvt`) in both server and add-in. `fix_wall_finish_side` is classified `InfoWrite` because it performs zero-shift (`0.0000 mm`) type/material swaps without ever flipping geometry.

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `create_levels` | `GeometryNew` | `Level.Create`, `ViewPlan.Create` | Create/update levels at elevations (with optional floor plans & `VH_Key`). |
| `create_grids` | `GeometryNew` | `Grid.Create(Line/Arc)` | Create straight or curved structural/architectural grids. |
| `create_walls` | `GeometryNew` | `Wall.Create`, `WALL_HEIGHT_TYPE`, `WALL_KEY_REF_PARAM` | Batch/polyline walls (open or closed), top level, `useFflBase`, location line, `VH_Key`. |
| `create_floors` | `GeometryNew` | `Floor.Create` (outer + opening loops, optional slope arrow) | Create architectural finish floors (`+h_fin`) or structural slabs with openings. |
| `create_ceilings` | `GeometryNew` | `Ceiling.Create`, `CEILING_HEIGHTABOVELEVEL_PARAM` | Create ceilings with cutout loops and FFL clear height (`useFflBase=true`). |
| `create_roof` | `GeometryNew` | `Document.Create.NewFootPrintRoof`, `FootPrintRoof.set_DefinesSlope/SlopeAngle` | Create flat or sloped footprint roofs (uniform or per-edge slopes). |
| `create_stair` | `GeometryNew` | `StairsEditScope`, `StairsRun.CreateStraightRun`, `StairsLanding.CreateAutomaticLanding` | Create straight or multi-run (L/U) stairs with auto landings & FFL offsets. |
| `create_railing` | `GeometryNew` | `Railing.Create(CurveLoop / stairsId)` | Create freestanding polyline railings or auto-hosted stair railings. |
| `create_opening` | `GeometryNew` | `Document.Create.NewOpening` (shaft, host floor/roof, rectangular wall) | Create shaft openings (e.g., Shaft `S1`), floor/roof cutouts, or wall openings. |
| `create_columns` | `GeometryNew` | `Document.Create.NewFamilyInstance(..., StructuralType.Column)` | Batch-place structural/architectural columns between base/top levels. |
| `create_beams` | `GeometryNew` | `Document.Create.NewFamilyInstance(Line, ..., StructuralType.Beam)` | Batch-place structural framing beams along start -> end lines. |
| `create_foundations` | `GeometryNew` | `Document.Create.NewFamilyInstance(..., StructuralType.Footing)` | Batch-place isolated footings at XY coordinates on a level. |
| `create_toposolid` | `GeometryNew` | `Toposolid.Create` | Create Revit 2024+ `Toposolid` from boundary + optional 3D elevation points. |
| `create_property_line` | `GeometryNew` | `#if REVIT2027_OR_GREATER PropertyLine.Create` / Model Lines fallback | Native `PropertyLine` on Revit 2027+; closed boundary Model Lines fallback on 2025/2026. |
| `create_rooms` | `GeometryNew` | `Document.Create.NewRoom(Level, UV)` | Batch-place rooms with Number, Name, `VH_RoomId`, `VH_Key`, `VH_TargetArea`. |
| `place_family_instance` | `GeometryNew` | `Document.Create.NewFamilyInstance` (hosted or level-based) | Place doors/windows (wall-hosted) or furniture/fixtures/casework with FFL offset & rotation. |
| `move_elements` | `GeometryModify` | `ElementTransformUtils.MoveElements` | Translate elements by `(dx, dy, dz)` (bulk >20 `confirmToken`). |
| `copy_elements` | `GeometryNew` | `ElementTransformUtils.CopyElements` | Copy elements by `(dx, dy, dz)`, returning new 64-bit `ElementRef`s. |
| `rotate_elements` | `GeometryModify` | `ElementTransformUtils.RotateElements` | Rotate elements around vertical Z axis through `center (x, y)`. |
| `mirror_elements` | `GeometryNew` / `Modify` | `ElementTransformUtils.MirrorElements` | Mirror elements across 2D axis line (`copy=true|false`). |
| `array_elements` | `GeometryNew` | `LinearArray/RadialArray.ArrayElementsWithoutAssociation` | Create unassociated linear or radial element arrays. |
| `delete_elements` | `GeometryModify` | `Document.Delete` | Destructive delete (`dryRun=true` default, bulk `confirmToken`, reports cascaded IDs). |
| `join_unjoin_elements` | `GeometryModify` | `JoinGeometryUtils.JoinGeometry/UnjoinGeometry/SwitchJoinOrder` | Join, unjoin, or switch join order for element pairs. |
| `change_type` | `GeometryModify` | `Element.ChangeTypeId` | Swap compatible `ElementType` on elements. |
| `fix_wall_finish_side` | `InfoWrite` | `WallType.Duplicate`, `CompoundStructure.SetLayers`, `Wall.ChangeTypeId`, `HostObject.FindInserts` | **Zero-shift replacement for `Wall.Flip()`** (`dryRun=true` default): swaps to identical-thickness `_Rev` type (safe on Pinned walls) and aborts/rolls back unless `MaxWallShift <= 0.0001 mm` & `MaxInsertShift <= 0.0001 mm`. |
| `batch_execute` | *(highest step tier)* | Nested `TransactionGroup("MCP: batch_execute")` | Executes multiple commands atomically in one undo group with full rollback on error or `dryRun=true`. |

---

## Phase 4 — Family Creation (Family Editor) & Family Audit (13 tools)

> Family Editor authoring tools (`family_add_*`, `family_create_form`, `family_set_*`, `family_flex_test`) operate on open `.rfa` family documents and return `NOT_FAMILY_DOCUMENT` with actionable guidance if called on a `.rvt` project. `family_load_into_project` enforces the hard `DocumentGuard` on `targetProjectDocument`, blocking protected production models (`Home_ARC/STR/MEP`) unless explicitly overridden.

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `family_list_templates` | `Read` | Filesystem discovery (`RVT <ver>\Family Templates`) | Lists installed `.rft` family templates, prioritizing English Metric. |
| `family_new_from_template` | `GeometryNew` | `Application.NewFamilyDocument`, `Document.SaveAs`, `UIApplication.OpenAndActivateDocument` | Creates a new `.rfa` from a template name/path; optionally saves and opens visibly in Revit UI. |
| `family_add_reference_planes` | `GeometryNew` | `FamilyCreate.NewReferencePlane`, `ELEM_REFERENCE_NAME`, `DATUM_PLANE_DEFINES_ORIGIN` | Creates named `ReferencePlane`s with `IsReference` role (`StrongReference`, `Left`, `Right`, etc.) and origin flag. |
| `family_add_parameters` | `InfoWrite` | `FamilyManager.AddParameter(ForgeTypeId/ExternalDefinition)`, `SetFormula`, `SetDescription` | Adds type/instance family or shared parameters (2025+ `SpecTypeId`/`GroupTypeId`), initial values, and two-pass formulas. |
| `family_create_form` | `GeometryNew` | `FamilyCreate.NewExtrusion/NewBlend/NewSweep/NewRevolution`, `Document.CombineElements`, `FAMILY_ALLOW_CUT_WITH_VOIDS` | Creates solid or void parametric forms on named ref planes or XY/XZ/YZ work planes, with optional void cuts, subcategory & material association. |
| `family_add_dimension` | `GeometryNew` | `FamilyCreate.NewLinearDimension`, `Dimension.IsLocked`, `FamilyLabel`, `AreSegmentsEqual` | Dimensions parallel `ReferencePlane`s or `FormFace`s, with optional lock, `EQ` symmetry (3 refs), or `FamilyParameter` label. |
| `family_add_alignment` | `GeometryNew` | `FamilyCreate.NewAlignment`, `PlanarFace.Reference`, `Dimension.IsLocked` | Aligns and locks form faces (`+X/-X/+Y/-Y/+Z/-Z`) to named `ReferencePlane`s so forms flex cleanly. |
| `family_set_types` | `InfoWrite` | `FamilyManager.NewType`, `CurrentType`, `FamilyManager.Set` | Creates/updates `FamilyType`s and sets unit-converted parameter values (Length/Area/Volume/Angle/YesNo/Material). |
| `family_set_appearance` | `InfoWrite` | `Categories.NewSubcategory`, `GenericForm.Subcategory`, `GetVisibility/SetVisibility`, `AssociateElementParameterToFamilyParameter` | Assigns subcategories, associates Material parameters, and configures Coarse/Medium/Fine & view visibility. |
| `family_add_mep_connector` | `GeometryNew` | `ConnectorElement.CreatePipe/Duct/Electrical/Conduit/CableTrayConnector` | Places MEP connectors on host form planar faces with system type, sizing, flow direction, and optional parameter associations. |
| `family_flex_test` | `Read` | Rolled-back `TransactionGroup`, `FamilyManager.CurrentType`, `Document.Regenerate`, `IFailuresPreprocessor` | Non-destructively flexes all `FamilyType`s (or custom overrides), reporting warnings/errors and measured 3D form bounding-box deltas (mm). |
| `family_load_into_project` | `GeometryNew` | `Document.LoadFamily(Document/string, IFamilyLoadOptions)` | Loads an open `.rfa` or `.rfa` file on disk into an open `.rvt` project (**hard-blocked on protected `Home_ARC/STR/MEP`**). |
| `audit_families` | `Read` | `FamilyManager`, `Dimension.References`, `GenericForm`, `Family.IsInPlace` | Dual-mode audit: `.rfa` (unused params, unconstrained-form heuristic, file size, health rating) OR `.rvt` (in-place, unused, type bloat, `HNP_*` naming). |

---

## Phase 5A — MEP Systems & Routing (6 tools)

> MEP geometry creation/connection tools (`GeometryNew` / `GeometryModify`) are **hard-blocked in code** on protected production models (`Home_ARC`, `Home_STR`, `Home_MEP`).

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `list_mep_systems` | `Read` | `PipeType`, `PipingSystemType`, `DuctType`, `MechanicalSystemType`, `ConduitType`, `Piping/Mechanical/ElectricalSystem` | Lists loaded MEP curve types, system types, and active MEP systems with element counts. |
| `create_pipes` | `GeometryNew` | `Pipe.Create`, `RBS_PIPE_DIAMETER_PARAM`, `NewElbowFitting`/`NewTransitionFitting` | Batch-creates plumbing pipes with diameter, optional `slopePercent` (e.g., `-2.0` for `TCVN 4474` sanitary drains), `useFflBase`, `VH_Key`, and optional sequential auto-connect. |
| `create_ducts` | `GeometryNew` | `Duct.Create`, `RBS_CURVE_DIAMETER/WIDTH/HEIGHT_PARAM` | Batch-creates round or rectangular HVAC ducts with optional sequential auto-connect. |
| `create_conduits` | `GeometryNew` | `Conduit.Create`, `RBS_CONDUIT_DIAMETER_PARAM` | Batch-creates electrical conduits with diameter and optional sequential auto-connect. |
| `place_mep_fixtures` | `GeometryNew` | `Document.Create.NewFamilyInstance`, `INSTANCE_ELEVATION_PARAM`, `ElementTransformUtils.RotateElement` | Batch-places plumbing/mechanical/electrical/lighting fixtures with FFL offset, rotation, `Mark`, and `VH_Key`. |
| `connect_mep_elements` | `GeometryModify` | `ConnectorManager`, `NewElbowFitting`, `NewTeeFitting`, `NewTransitionFitting`, `Connector.ConnectTo` | Connects 2 (or 3 for Tee) MEP elements at their closest unconnected same-domain connectors. |

---

## Phase 5B — Documentation: Views, Sheets, Tags, Dimensions, Annotations & Overrides (8 tools)

> All Documentation tools are classified **`InfoWrite`** (non-destructive 2D documentation layer — does not alter 3D building geometry).

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `create_views` | `InfoWrite` | `ViewPlan.Create`, `ViewSection.CreateSection`, `ElevationMarker.CreateElevationMarker`, `View3D.CreateIsometric` | Batch-creates FloorPlan, CeilingPlan, Section, Elevation, or 3D isometric views with scale & ViewTemplate. |
| `configure_view` | `InfoWrite` | `View.Scale/DetailLevel/DisplayStyle/ViewTemplateId/CropBoxActive`, `SetCategoryHidden`, `DisableTemporaryViewMode` | Configures view scale, detail level, display style, template, crop box, hidden categories, or resets temporary hide/isolate. |
| `create_sheets` | `InfoWrite` | `ViewSheet.Create`, `SHEET_DRAWN_BY/CHECKED_BY/ISSUE_DATE` | Batch-creates sheets with titleblock (auto-prefers `HNP_TB_*`), Drawn/Checked/Date metadata, `VH_Key`, and custom parameters. |
| `place_views_on_sheet` | `InfoWrite` | `Viewport.CanAddViewToSheet`, `Viewport.Create`, `ScheduleSheetInstance.Create` | Places views or schedules on a sheet at explicit mm coordinates or automatic A3/custom grid layout. |
| `tag_elements` | `InfoWrite` | `IndependentTag.Create`, `Document.Create.NewRoomTag`, `GetTaggedLocalElementIds` | Batch-tags explicit element IDs or all untagged visible elements of a category in a view (Doors, Windows, Rooms, etc.). |
| `add_dimensions` | `InfoWrite` | `Document.Create.NewDimension`, `HostObjectUtils.GetSideFaces` | Auto-dimensions X/Y/Both grid chains or explicit parallel walls/elements in a 2D view. |
| `add_annotations` | `InfoWrite` | `TextNote.Create`, `TextNote.AddLeader`, `Document.Create.NewDetailCurve` | Adds text notes (with optional straight leaders) and detail lines (with optional line styles) in a 2D view. |
| `set_view_overrides` | `InfoWrite` | `OverrideGraphicSettings`, `FillPattern.IsSolidFill`, `View.SetElementOverrides` | Applies or clears per-element RGB solid fill, projection line color, transparency, and halftone in a review view. |

---

## Phase 5C — Optional Unsafe C# Script Escape Hatch (1 tool)

| Tool | Write Tier | Revit API Members Used | Description |
|---|---|---|---|
| `run_revit_script` | `UnsafeScript` | Out-of-process Roslyn (`VibeRevit.McpServer`) + collectible `AssemblyLoadContext` (`VibeRevit.Revit`) | **Disabled by default.** Requires `VIBE_REVIT_ALLOW_SCRIPT=1`, Revit ribbon **`Script: ON`**, `FullWrite`, and non-protected model (`dryRun=true` default). Compiles C# out-of-process so Revit add-in ships zero Roslyn DLLs; blocks `.Flip()`. |

---

## MCP Resources & Prompts
- **Resources:** `vibe://profile`, `vibe://standards/naming`, `vibe://standards/parameters`, `vibe://workflow/checklist`
- **Prompts:** `house_workflow(stage)`, `qa_review(targetDocument)`, `info_sync()`
