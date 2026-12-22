# Track Designer · Runoff and barriers

In plan view, choose **Barriers**, press **J**, or use **X** on an Xbox controller. Select **Prev** or **Next** to inspect the section leaving each point. Left and right follow the direction of travel. The white dot marks the start of the selected section. Arrow keys or the D-pad move focus. Enter or A chooses an option.

**Auto** updates each side from the road geometry. The figures describe the point of highest predicted risk along the section. “In” estimates approach speed and “normal” estimates the part of the remaining velocity aimed into the wall after a wet escape. Gravel width and wall distance are in metres. The distance starts at the edge of the road.

- **Open** deliberately leaves a gap. **Concrete** and **Rail** select a hard wall or a steel guardrail.
- **Tyres** and **Modular** select belted tyre packs and energy-absorbing blocks. **Foam** uses a steel face backed by foam. **End pack** uses the pit-end absorber response.
- **Space limited** flags reduced runoff or omitted protection. Auto checks nearby road and pit sections, object footprints and watercourses. A constrained manual choice stays saved so it can return when space permits.
- **Apply** commits all changes as one edit. **Cancel**, Escape or B discards pending choices. Undo and redo work after Apply. Choose **Auto** to remove an override. Older circuits open in Auto.

## Built-in plans

The game generates the layout from the same rules as an edited copy. Runoff is a surface, and debris fencing is drawn separately. The divider in each built-in pit lane has a concrete centre and an attenuator at each end. The counts below cover road-facing intervals on each side, excluding that divider. Zero on a side means the generated plan leaves it open.

| Layout | Left | Right | Roadside treatment |
|---|---:|---:|---|
| Ardenne Park | 326 | 619 | Outside tyre packs and modular blocks |
| Porto Mare | 236 | 551 | Outside tyre packs and modular blocks |
| Silver Basin | 0 | 535 | Open inside and belted outside |
| Eifel GP | 2,111 | 2,067 | Forest rails, tyre packs and modular blocks |
| Spa-Francorchamps | 3,013 | 3,090 | Forest rails, tyre packs and modular blocks |
| Circuit Zolder | 1,664 | 1,686 | Forest rails, tyre packs and modular blocks |
| Highbank Oval | 963 | 1,292 | Fenced steel-and-foam faces |
| Meadow Club | 48 | 334 | Outside tyre packs and modular blocks |
| Heathrow GP | 314 | 520 | Local tyre packs with open runway approaches |
| Heathrow Club | 86 | 216 | Local tyre packs with open runway approaches |
| Heathrow Runway | 48 | 208 | Local tyre packs with open runway approaches |
| Antwerp GP | 2,914 | 3,267 | Concrete, fencing and local tyre packs |
| Antwerp Historic | 1,329 | 1,682 | Concrete, fencing and local tyre packs |
| Antwerp Docks | 2,748 | 3,101 | Concrete, fencing and local tyre packs |

## Reproducing the checks

Run `dotnet run -c Release --project Tests/Racing -- --barriers` for the inventory, face and endpoint sweeps, clearance checks and per-strike vectors. Use `--signals` for in-game damage, flag and recovery simulations and `--pit-bays` for pit manoeuvres. The isolated Godot `--smoke --development-probe` covers designer navigation, Apply, cancellation and undo.

The preview and impact coefficients are gameplay estimates. Real sessions use the vehicle’s actual speed, heading, yaw and tyre contact history at impact. Visual camera checks and low/high detail timings belong in [Windows engineering evidence](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189). Record hands-on results in [player testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195).
