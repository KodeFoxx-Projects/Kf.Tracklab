# TrackLab 0.5 · Windows barrier review

The [built-in inventory](barrier-inventory.csv) covers both sides of all 14 layouts in 617 continuous runs. Distances follow the centreline from the geometry origin. Offsets measure from the road edge. Each row gives the highest estimated normal speed, widest gravel bed and whether the run includes fencing or a space constraint. The pit divider is separate, with a concrete centre and an attenuator at each end.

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

## Rendering measurements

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
