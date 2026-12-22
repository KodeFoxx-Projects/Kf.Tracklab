# Track Designer · Runoff and barriers

In plan view, choose **Barriers**, press **J**, or use **X** on an Xbox controller. Select **Prev** or **Next** to inspect the section leaving each point. Left and right follow the direction of travel. The white dot marks the start of the selected section. Arrow keys or the D-pad move focus. Enter or A chooses an option.

**Auto** updates each side from the road geometry. The figures describe the point of highest predicted risk along the section. “In” estimates approach speed and “normal” estimates the part of the remaining velocity aimed into the wall after a wet escape. Gravel width and wall distance are in metres. The distance starts at the edge of the road.

- **Open** deliberately leaves a gap. **Concrete** and **Rail** select a hard wall or a steel guardrail.
- **Tyres** and **Modular** select belted tyre packs and energy-absorbing blocks. **Foam** uses a steel face backed by foam. **End pack** uses the pit-end absorber response.
- **Space limited** flags reduced runoff or omitted protection. Auto checks nearby road and pit sections, object footprints and watercourses. **Gap required** means a manual choice conflicts with clearance. Apply keeps the choice. If you move the obstruction, the missing section can return.
- **Apply** commits all changes as one edit. **Cancel**, Escape or B discards pending choices. Undo and redo work after Apply. Choose **Auto** to remove an override. Older circuits open in Auto.

## How Auto estimates an escape

The designer compares the incoming, local and outgoing headings at each sample. It keeps both sides of an S-bend even when the approach and exit are parallel. A missed apex and a smaller slide compete for the higher normal speed on each side. The estimate allows for braking before the second turn. A long approach, a tight bend or a crest can increase the demand for runoff.

Auto fits the escape to the available space. It uses the actual widths of paving, gravel and grass to estimate wet braking along the escape direction, including road grade and banking. The higher remaining speed guides the barrier choice. A straight can stay open. Heathrow uses local tyre packs only over 16 m/s of estimated normal speed with room for a gravel bed.

## Built-in plans

The game generates the layout from the same rules as an edited copy. Runoff is a surface, and debris fencing is drawn separately. The divider in each built-in pit lane has a concrete centre and an attenuator at each end. The [segment inventory](barrier-inventory.csv) contains 613 continuous runs. The counts below cover road-facing intervals on each side, excluding that divider. Zero on a side means the generated plan leaves it open.

| Layout | Left | Right | Roadside treatment |
|---|---:|---:|---|
| Ardenne Park | 331 | 624 | Outside tyre packs and modular blocks |
| Porto Mare | 236 | 551 | Outside tyre packs and modular blocks |
| Silver Basin | 0 | 535 | Open inside and belted outside |
| Eifel GP | 2,111 | 2,066 | Forest rails, tyre packs and modular blocks |
| Spa-Francorchamps | 3,003 | 3,078 | Forest rails, tyre packs and modular blocks |
| Circuit Zolder | 1,655 | 1,674 | Forest rails, tyre packs and modular blocks |
| Highbank Oval | 963 | 1,292 | Fenced steel-and-foam faces |
| Meadow Club | 48 | 334 | Outside tyre packs and modular blocks |
| Heathrow GP | 315 | 517 | Local tyre packs with open runway approaches |
| Heathrow Club | 87 | 217 | Local tyre packs with open runway approaches |
| Heathrow Runway | 49 | 208 | Local tyre packs with open runway approaches |
| Antwerp GP | 2,914 | 3,267 | Concrete, fencing and local tyre packs |
| Antwerp Historic | 1,329 | 1,682 | Concrete, fencing and local tyre packs |
| Antwerp Docks | 2,748 | 3,101 | Concrete, fencing and local tyre packs |

## Windows regression checks

The Release test compares six mirrored S-bends. The old rule left both sides unprotected at the midpoint of the tight examples. With 24 or 35 m of travel along each axis between the two turns, the new rule predicts 37.08 m/s into modular blocks for a missed first apex and 29.60 m/s into belted tyres for the second. At 50 m it predicts 8.59 m/s with tyres on both sides. The test samples the live gravel and collision faces in all six cases. Six straight profiles check uphill, downhill, both banks, a flat verge and street paving.

Across the 14 built-ins, 34,935 faces and 34,751 joins matched, with 30,850 clear centreline segments. Rebuilding the custom test 50 times averaged 0.77 ms per edit, excluding rendering. The 150 seeded dry and wet pairs matched over 23,623 steps at 1× and 8×. Seventy forced crash and recovery cases and 75 pit stops and rejoins passed. These checks cover gameplay estimates on Windows x64.

The isolated Windows terrain check sampled 281,216 face and car positions over the 14 layouts and a graded custom circuit, using both the full and fast rebuilds. The maximum vertical error was 0.008 mm. All 44,864 Heathrow service road and wall bounds comparisons cleared by at least 80.44 m. [Earlier comparisons](Barrier-review.md) retain their original inventories and timings.

## Reproducing the checks

Run `dotnet run -c Release --project Tests/Racing -- --barriers` for the inventory, face and endpoint sweeps, clearance checks and per-strike vectors. Use `--signals` for in-game damage, flag and recovery simulations and `--pit-bays` for pit manoeuvres. The isolated Godot `--smoke --development-probe` covers designer navigation, Apply, cancellation and undo.

The preview and impact coefficients are gameplay estimates. Real sessions use the vehicle’s actual speed, heading, yaw and tyre contact history at impact. Visual camera checks and low/high detail timings belong in [Windows engineering evidence](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). Record hands-on results in [player testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195).
