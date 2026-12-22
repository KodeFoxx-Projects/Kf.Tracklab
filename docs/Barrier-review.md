# TrackLab 0.5 · Windows barrier review

The [built-in inventory](https://github.com/KodeFoxx-Projects/Kf.Tracklab/blob/e49b612f3f5ccf67d94cbdccb4f1208c384c11f68bc9a73bdfd050905af298a4/docs/barrier-inventory.csv) covers both sides of all 14 layouts in 617 continuous runs. Distances follow the centreline from the geometry origin. Offsets measure from the road edge. Each row gives the highest estimated normal speed, widest gravel bed and whether the run includes fencing or a space constraint. The pit divider is separate, with a concrete centre and an attenuator at each end.

Weighted by centreline distance on both sides, Heathrow leaves 88.7–95.9% open. Antwerp uses concrete along 77.0–84.5% and tyre protection at selected bends. Highbank uses steel and foam along 87.2%. Silver Basin leaves the inside open. The [designer guide](Track-barriers.md) lists interval counts by layout.

![Dry and wet Formula approaches at Ardenne Park, Highbank Oval, Heathrow GP and Antwerp Historic in TV, chase and onboard views](media/05-barrier-comparison.jpg)

## Designer checks

Each of the six previews below matched its in-game plan at the sampled bend. The custom examples use 16 m of road width. Approach lengths in the captions give the spacing between control points before the corner is rounded.

- Shortening the approach from 820 m to 130 m at the same 48 m radius reduced predicted speed into the wall from 245 to 122 km/h. The modular section shrank from 29 to five sampled intervals.
- With the longer approach, widening the radius to 250 m changed the outside from modular blocks 27.5 m out to belted tyres 13 m out. Predicted normal speed fell to 85 km/h.
- Selecting **Open** removed the visible face and its collision in the long-approach example. Undo restored contact. Redo and save/reopen preserved the opening.

![In-game Runoff and barriers panels for Antwerp Historic, Heathrow Runway, long and short approaches, a wide bend and a hairpin](media/05-barrier-designer.png)

## New and saved circuit edits

An isolated Windows probe on [preview 71](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/136c7265b3dd75456bc9e827dbf29f19d633797237c6caa705b9fce5ffb880cb) called the editor methods on a new four-point circuit and a saved Meadow Club copy. The two columns show the initial plan, a longer straight, a shorter straight, a wider bend after undo, a moved layout and the reopened copy. The copy switched from modular protection to belted tyres when the bend opened up.

![Runoff and barriers on the fresh circuit at left and the saved Meadow Club copy at right](media/05-barrier-edits.jpg)

All 20 states agreed headlessly and offscreen at 960 × 600. Each run checked 35,002 intervals, 6,636 drawn road faces and 5,919 previous midpoints against car and loose-wheel contacts. All 4,566 midpoints expected to be clear were clear. On an RTX 4080 using OpenGL, the 16 synchronous edit and history calls took 7.93–20.00 ms with a median of 10.09 ms. This excludes file I/O, waiting for the next frame and display latency.

## Both sides, service and recovery

The [Windows preview 73 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/b9fa19f871a94bbf0b0dc98b4ce14eff0b212bd1d948e09b29f52a5f4406784f) and exported data, build `0.5-20261222.114041`, supplied the scenes below. An isolated diagnostic assembly ran offscreen at 960 × 600, Godot 4.8 OpenGL compatibility, RTX 4080, driver 621.47. The test selected the highest predicted normal speed with a wall on each side, or the highest estimate on an entirely open side. The inside of Silver Basin and the custom circuit remained open.

The rows show Silver Basin, Highbank Oval, Heathrow Club, Antwerp Docks and a new four-point circuit. Read across each row for left dry, left wet, right dry and right wet.

![TV approaches to five layouts showing open ground, oval walls, runway runoff, street fencing and a custom bend](media/05-barrier-sides.jpg)

All 336 built-in images agreed with the 617-run inventory at the selected point. A 16 m wide custom circuit added 24 images. Each of the 90 camera poses matched across heavy rain, dry weather and both scenery levels. The probe placed a Formula car at eleven successive centreline samples from roughly 40 m to 20 m before each point. At all 3,960 samples the target projected inside the frame and a plan-view ray to it crossed no barrier. TV and chase targeted the car. Onboard targeted the road 9 m ahead. The halo still obscures the middle of the picture. This checks selected approaches and camera paths, with no claim about every moving shot.

The rows below show Spa, Heathrow Runway, Antwerp Historic and the custom layout. Each row shows chase, onboard and the pit bay in heavy rain with lighter scenery.

![Wet chase and onboard views with matching overhead tyre exchanges](media/05-barrier-pits.jpg)

Across 60 pit scenes, the probe sampled the Formula crew every 0.1 s from 0.1 to 3.1 s. All 53,880 visible worker and equipment origins were at least 10.43 m from the nearby road and pit faces. This measures positions, excluding the outer edges of individual meshes. The independent [recovery path check](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/214#issuecomment-7947285738) sampled carrier footprints on 164 paths.

The following pairs give **full / lighter scenery**. For each pose, four warm-up draws preceded 15 synchronized timed draws. The table gives medians over both sides of 15 layouts. The custom layout ran separately after the first capture process retained its last timing rows in a buffer. Full detail ran first. Median wall time decreased in 117 of 180 matched pairs, with a median change of −0.067 ms. These timings exclude driving, file output and display presentation.

| View | Weather | Draw ms | GPU ms | Primitives |
|---|---|---:|---:|---:|
| TV | Dry | 1.208 / 1.172 | 0.833 / 0.785 | 786,051 / 739,648 |
| TV | Wet | 1.264 / 1.264 | 0.904 / 0.881 | 787,964 / 741,622 |
| Chase | Dry | 1.182 / 1.133 | 0.728 / 0.708 | 785,557 / 735,548 |
| Chase | Wet | 1.284 / 1.207 | 0.819 / 0.802 | 787,574 / 737,626 |
| Onboard | Dry | 1.179 / 1.088 | 0.710 / 0.685 | 767,952 / 718,428 |
| Onboard | Wet | 1.195 / 1.106 | 0.780 / 0.729 | 770,032 / 720,506 |

## Scrapes and direct strikes

The same preview 73 diagnostic set up the final 1/120 s of a 58 m/s Formula approach to a custom straight. The rows show concrete, rail, belted tyres, modular blocks, steel and foam, and pit-end absorbers. Each row pairs three dry strikes at 7°, 40° and 90° with the same three in rain. Each image captures the contact tick, before any loose wheel has rolled away.

![Six barrier families struck at three angles in dry and wet conditions](media/05-barrier-strikes.jpg)

| Angle to wall | Cases | Speed after contact | Damage level | Detached wheel and recovery |
|---|---:|---:|---:|---:|
| 7° | 12 | 54.19–56.71 m/s | 0 | 0 |
| 40° | 12 | 26.74–39.96 m/s | 2 | 12 |
| 90° | 12 | 1.60–11.02 m/s | 3 | 12 |

The incident handler returned from 8× to 1× in all 36 cases. The fixture controls the approach speed directly. These are game responses at the wall and exclude the preceding runoff, later debris motion and replay.

Run `dotnet run -c Release --project Tests/Racing -- --barriers` for the [preview 74 body checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/blob/96482130ffb47286be646dffab243d3d5e074111ea34d736ef670e13143512d1/Tests/Racing/BarrierChecks.cs). The 2,160 tests put each wheel corner at a join on a graded straight. They check closing speed with yaw, post-contact energy, separation and duplicate damage, alongside the 540 material checks. Grade affects incoming velocity. Collision faces are still two-dimensional.

The extended `--barriers` check stages 150 seeded impacts on the 14 built-ins and a fresh four-point circuit. Each of five car classes runs in the dry and wet. The Windows Release run matched all 23,513 paired steps at 120 Hz, grouping two or sixteen steps per frame. Position, heading, speed, yaw, hit, damage, corner, flag and all four wheel states matched through contact. The accelerated run then coasted to a red stop and tested the carrier path at the wreck. A second test rejected immediate duplicates and registered 240 fresh strikes after the cooldown. Each case progressed from a 10 m/s scrape to a 30 m/s strike at 40° with damage to the same corner.

The separate headless Godot check used the preview 76 source with the new cap meshes and temporary playback assertions. Across the same 150 combinations, the parked stunt started at 8× and returned to 1× at contact. Water measured 0 or 1. The impacts included 102 belted tyre packs, 20 concrete walls, 20 modular absorbers, four steel-and-foam faces, three pit ends and one steel rail. The check sampled all 84 recorded contact and coast poses per incident through the replay camera code. Each car position stayed within 2 mm of its recording. The assigned orientation or its forward axis matched within tolerance. The 50,400 wheel records included 15,708 damaged states, of which 12,180 were detached. Every wheel record matched exactly during playback, and the live position, speed, clock, flag and impact stayed unchanged. This check covers the in-memory replay and excludes rendered timing, radio and vehicle pickup.

Run `dotnet run -c Release --project Tests/Racing -- --pit-bays` for the [preview 75 pit test](https://github.com/KodeFoxx-Projects/Kf.Tracklab/blob/877de5a62f2fc6247b03f507eda603e5b3b3d9afa3fd258401d05c3c47dad803/Tests/Racing/PitChecks.cs). On the same 15 circuits, all five classes stopped and rejoined without a recorded impact. The worst final alignment error across 75 stops was 0.106 m.

## Exposed ends and escape surfaces

The [preview 77](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/68ad50c7a9132dcc85ea4e73443ea49e79e2e407f3a947b2b85b27e5ed6c7680) solver missed a wall tip between the centre and axle discs of a Formula car moving sideways by 8 cm. The new check sweeps the tip against each straight flank. The `--barriers` test covers 120 combinations of five classes, six materials, both sides and both ends of the car. Each combination checks an 8 cm crossing, an 8 m crossing, yaw alone, moving away and passing parallel in the clear.

The [edited-circuit test](../Tests/Racing/BarrierEndChecks.cs) approaches a finite wall at 68 m/s along the car's heading and 9.6 m/s sideways. Both heading directions, both wall tips and each half of the flank give 240 combinations across the five classes and six materials. Each glancing pass registered one yellow impact. The 240 parallel passes, 240 departures and 240 reruns after editing the wall to Open registered no impacts. All 30,720 paired steps at 1× and 8× matched. The test allows 1 mm of numerical tolerance at the tip for the body and wheel patches.

A separate set of 60 approaches starts the car's nose 10 m from concrete at 40 m/s and steps the live tyre model at 120 Hz. A street straight supplies paving. A second straight includes a grass verge. The outside bend uses its generated gravel bed. For all five classes, coasting slowed the car more on the grass approach than on the paved one and most on gravel. Full braking left less speed at the wall than coasting. For each of the 15 class and surface pairs, the wet run hit faster than its dry counterpart under full braking.

| Formula approach | Coast, dry or wet | Full brake, dry | Full brake, wet |
|---|---:|---:|---:|
| Paving | 39.32 m/s | 33.14 m/s | 34.19 m/s |
| Grass verge | 39.09 m/s | 34.47 m/s | 35.27 m/s |
| Gravel bed | 38.18 m/s | 35.54 m/s | 36.01 m/s |

These are game tuning checks. The approaches cover different distances on each surface and do not estimate real-world braking or crash safety.

## Elevation and service roads

The two straights by the Eifel GP hairpin are close together at different heights. The old landscape could place the car under the gravel. The protected verge now extends the road grade and banking to the barrier. A spatial index lets the car and cameras query the same two triangles drawn under each section.

The Windows x64 check used the [preview 77 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/68ad50c7a9132dcc85ea4e73443ea49e79e2e407f3a947b2b85b27e5ed6c7680) with the [preview 79 wall changes](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/e49b612f3f5ccf67d94cbdccb4f1208c384c11f68bc9a73bdfd050905af298a4), the new verge and an isolated camera. Among 211,110 endpoints and midpoints, 901 previously differed from the wall grade by more than 40 cm. The largest error was 9.397 m in the fast rebuild. The [permanent check](../Editor/CircuitChecks.cs) adds a sample 1.6 m inside every face. Run `--smoke --circuit-probe` with an isolated profile. All 281,480 samples passed in full and fast rebuilds of the 14 layouts and a graded four-point circuit. Maximum error was 0.008 mm against a 2 mm limit.

The three rows show Eifel GP road samples 445, 456 and 661. Each row pairs the old and corrected full rebuild, followed by the old and corrected fast rebuild with lighter scenery. The car previously sat 2.25–6.97 m below its intended height at these six poses.

![Formula car sinking below Eifel GP gravel in the old views and resting beside the tyre belt in the corrected views](media/05-barrier-terrain.jpg)

Godot 4.8 .NET, RTX 4080, OpenGL, dry, 960 × 600. Four warm-up draws preceded 31 synchronized draws per pose. The median of the three median draw times changed from 2.276 to 1.495 ms at full detail and from 0.902 to 0.793 ms in fast rebuilds. The corrected views used 261–262 draws at full detail and 261 in fast rebuilds. The old version ran first, and the change in visibility affects the work submitted. These stationary shots exclude loading, driving and presentation.

The same isolated check tested the 16 rendered service roads at each of Heathrow GP, Club and Runway in both rebuilds. All 44,832 road and wall bounds comparisons cleared the pit and course barriers by at least 80.44 m after reserving 1.12 m for the barrier and allowing for pit wall thickness.

## Surface marks and compression

The latest strike leaves a scuff along the sliding direction. Its strength follows closing speed. The solver's compression controls a local visual crease of up to 18 cm. Concrete has zero compression and keeps its shape. The physical collision face stays fixed. A later impact replaces the mark. The replay hides it until the contact frame, and ending the session clears it.

The Windows x64 probe used [preview 77 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/68ad50c7a9132dcc85ea4e73443ea49e79e2e407f3a947b2b85b27e5ed6c7680) with the [flank correction](https://github.com/KodeFoxx-Projects/Kf.Tracklab/blob/60569bbc38e2ae274a9c96f48407dd7bfc24786615adca0946ad6aa622be587c/Racing/BarrierContact.cs), the wall changes and a temporary inspection camera. All 150 headless replay cases above passed again, including checks of the material parameters at impact, during playback and after leaving. The rendered check compared 36 Formula strikes at 58 m/s against the same views with the effect cleared. It covered six materials at 7°, 40° and 90° in dry and wet conditions on an RTX 4080 running OpenGL at 960 × 600. The inspection camera hid the car to expose the contact patch.

The first pair shows a dry 7° scrape and the second a dry 90° impact. Each pair shows the clear face followed by its marked state. Rows show concrete, rail, belted tyres, modular blocks, steel and foam, and pit-end absorbers.

![Clean and marked wall faces after a scrape and a square strike](media/05-barrier-marks.jpg)

## Tyre packs and modular absorbers

The [Blender source](../tools/blender/Barriers/caps.py) generates two levels of detail for the tyre shoulders and rounded modular caps. Run `blender --background --factory-startup --python-exit-code 1 --python tools/blender/Barriers/caps.py` from the repository root. The exporter checks the four meshes, bounds, vertex colours and triangle budgets. The tyres have 112 and 48 triangles, the modular tops 106 and 22. Both sit behind the existing collision face. Tight transitions can omit the top detail. The continuous belt, fence and openings stay in place.

The Windows x64 check used an isolated [preview 76 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/e807d9adaccb14f13e23cf6afdd90c313eb071fbd0100131cbaa4e134d7dbd88) build with the new caps and a temporary inspection camera. The check rebuilt 14 layouts at two detail levels in headless and rendered Godot. All 38 expected groups appeared and the other 18 stayed hidden in both runs. A distant camera cut and clearing the layout retired the old groups.

The columns show full scenery without and with the caps, followed by lighter scenery without and with them. Rows show Ardenne Park tyres and modules, Spa tyres and modules, and Antwerp GP tyres behind the fence.

![Belt detail comparison at both scenery levels](media/05-barrier-caps.jpg)

Godot 4.8 .NET, OpenGL 3.3, RTX 4080, 960 × 600, dry, 2× MSAA. Each of ten pairs used 50 warm-up draws followed by 31 synchronized draws per setting. The camera stayed fixed within each pair. The caps added one or two draw calls and 1,056–97,322 primitives. The median change across paired median draw times was +0.018 ms. Individual changes ranged from −0.661 to +0.567 ms. This short stationary check excludes moving camera upload cost and cannot establish a gameplay FPS change.

## Earlier rendering measurements

Windows x64 development snapshot based on `a093fa9` with the barrier changes, Godot 4.8 .NET, OpenGL 3.3 compatibility, RTX 4080, native 960 × 600, 2× MSAA. The isolated offscreen probe captured 168 images. Each of the 42 camera poses matched across dry and heavy rain with full and lighter scenery. The car was placed roughly 20 m before the protected point of highest predicted normal speed on each layout. All 14 selected sides and materials matched the inventory.

The Formula car held a fixed pose with a simulated speed of 33 m/s. TV used the rear tracking shot and onboard used the existing service camera. The halo obscures the middle of the onboard view. The sample covers one approach per layout. Other transitions, moving cameras, pit crews and recovery need separate visual checks.

Each pair shows **full / lighter scenery**. Four warm-up draws preceded 15 timed draws with renderer synchronization. Draw time gives the median of the 14 layout medians. GPU time gives the median of the 14 viewport means. These whole-scene measurements exclude simulation, presentation, loading and image saving.

| View | Weather | Draw ms | GPU ms | Draw calls | Primitives |
|---|---|---:|---:|---:|---:|
| TV | Dry | 0.700 / 0.659 | 0.312 / 0.265 | 319.5 / 318.5 | 811,491 / 740,821 |
| TV | Wet | 0.752 / 0.696 | 0.348 / 0.297 | 321.5 / 321.5 | 813,403 / 742,795 |
| Chase | Dry | 0.686 / 0.660 | 0.234 / 0.237 | 326.0 / 325.5 | 811,738 / 742,287 |
| Chase | Wet | 0.717 / 0.680 | 0.270 / 0.261 | 328.5 / 328.5 | 813,754 / 744,365 |
| Onboard | Dry | 0.702 / 0.724 | 0.229 / 0.226 | 295.5 / 295.0 | 783,992 / 710,272 |
| Onboard | Wet | 0.639 / 0.659 | 0.248 / 0.238 | 298.0 / 298.0 | 786,008 / 712,350 |

Lighter scenery reduced primitive counts in 81 of 84 pairs by a median 2.0% across all pairs. It reduced median draw time in 51 pairs, with a median change of −0.030 ms across all pairs. Full scenery ran first throughout. This comparison alone does not establish a gameplay FPS improvement.

Related work includes [barrier placement](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/225), [impact response](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/226), [Windows engineering evidence](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189) and [hands-on testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195).
