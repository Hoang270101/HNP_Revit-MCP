# House-Modelling Workflow & Project Standards (House Plan 5)

## 1. Discipline Build Order
1. **Levels & Grids** — Establish Vietnamese `SSL` datums and Grid `1–4` / `A–C`.
2. **Structure (`Home_STR.rvt`)** — Foundations -> Columns -> Beams -> RC Slabs (including `-50 mm` WC recesses and Shaft `S1` openings).
3. **Architectural Shell (`Home_ARC.rvt`)** — Link `Home_STR.rvt`, Copy/Monitor levels & grids, walls, doors/windows, stairs, railings, roof/coping.
4. **Interior & Finishes (`Home_ARC.rvt`)** — Finish floors (`+h_fin`), ceilings, rooms (`RM-001..RM-302`), `MAT-01..MAT-14` material specs.
5. **MEP (`Home_MEP.rvt`)** — Link `Home_ARC` + `Home_STR`, Shaft `S1` risers, sanitary/water/vent pipes, electrical panels/lighting/PV, HVAC.
6. **Furniture & Fixtures** — Millwork, sanitaryware, furniture families, curtains.
7. **Exterior / Site** — `Toposolid`, yard apron, fences/gates, pergola, solar PV.
8. **Model Checks & Documentation** — Zero-warning check, room enclosure/area parity, cross-link clash check, R1–R9 design rules, tagging, schedules, sheets.

## 2. Vietnamese SSL Level Convention (`FFL = SSL + h_fin`)

| Level | `SSL` Datum (Revit Level) | Target `FFL` | Finish (`h_fin`) |
|---|---:|---:|---:|
| `Yard` | `-100 mm` | `±0.00 m` | `+100 mm` |
| `1F` | `+400 mm` | `+0.45 m` | `+50 mm` |
| `2F` | `+4000 mm` | `+4.05 m` | `+50 mm` |
| `3F` | `+7280 mm` | `+7.35 m` | `+70 mm` |
| `Tum` | `+10180 mm` | `+10.25 m` | `+70 mm` |

Pass `useFflBase=true` on `create_wall` (and future placement tools) to automatically add `h_fin` above the `SSL` host level.

## 3. Coordinate Origin & Naming
- **Origin:** Revit Internal Origin / Project Base Point `(0, 0)` sits at Grid `1-A`. `X_site = x_h` (+X East), `Y_site = -y_h` (+Y True North).
- **Naming:** `HNP_<ABBR>_<Name>` (`SC`, `SF`, `FD`, `SL`, `WA`, `FL`, `CL`, `DR`, `WN`, `FN`, `CW`, `RL`, `ME`, `PF`, `EE`, `LF`, `EF`, `TG`, `TB`).
- **Wall Finish-Side Rule:** Never call `Wall.Flip()` on placed walls. Swap to an identical-thickness reversed `WallType` (`HNP_WA_*_Rev`) via `ChangeTypeId` and verify `0.0000 mm` shift in dry-run preview.
