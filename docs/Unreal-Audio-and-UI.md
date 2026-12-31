# Unreal sound, interface and pit crew review

Use the [first playable lap](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/328) to compare the Unreal player with the [existing mix](Sound-and-interface.md) and [desktop workflows](Desktop-UX.md). The intake checks cover provenance, file integrity and formats. Listening, Unreal import and gameplay validation remain open.

## What is available

The [CC0 inventory](../tools/unreal/asset-intake.json) includes 13 compressed audition copies and the unextracted [Kenney Input Prompts](https://kenney.nl/assets/input-prompts) 1.5A ZIP. Follow the [retrieval guide](../tools/unreal/README.md) to verify or fetch them. Check for incidental voices or music before using any recording.

| Local candidates | What to audition |
| --- | --- |
| 4 BigSoundBank Ogg files · Joseph Sardin | [AC Cobra start and stop](https://bigsoundbank.com/ac-cobra-engine-s0534.html), [windscreen rain](https://bigsoundbank.com/rain-on-car-windshield-s1295.html), [glass burst](https://bigsoundbank.com/glass-burst-s0148.html) and [impact wrench](https://bigsoundbank.com/impact-wrench-2-s0965.html). The existing pit cues already use excerpts from this wrench recording. |
| 4 Freesound MP3 previews | TheLittleCrow’s [engine vibration](https://freesound.org/people/TheLittleCrow/sounds/669618/) and [gear shift](https://freesound.org/people/TheLittleCrow/sounds/669623/), squareal’s [crash foley](https://freesound.org/people/squareal/sounds/237375/) and Heigh-hoo’s [wheel gun](https://freesound.org/people/Heigh-hoo/sounds/33191/). |
| 5 BigSoundBank Ogg files | Joseph Sardin’s stream, creaking tree, wind in leaves and dawn birds, plus DenisChardonnet’s water swirls and drops. Compare trackside ambience with the same scene from the closed cockpit. |

The separate [AustralWaves starter pack](https://yorgenmusic.itch.io/australwaves-cc0-field-recordings), curated by yörgen, is staged locally under `.tools/asset-intake/extra`. The archive contains six FLACs, four MP3s and a [CC0](https://creativecommons.org/publicdomain/zero/1.0/) notice. Compare its rain, wind, wilderness, surf, stream, birds, frogs, fire, object handling and metal clanks individually. On another machine use the creator’s free download option. Itch issues temporary links. The reviewed ZIP has SHA-256 `875868e56a3551effeb224047eb536b16c3a04b89cb7e0a487598345ce36f56b`.

## Free Fab candidates

The public listings advertised these packs as free at review. Check price, licence, included formats and Windows and Mac compatibility again before acquisition. For [Fab Standard](https://www.fab.com/eula) assets, keep source files in private project storage. Publish links and integration instructions in Git. Distribute incorporated content under the applicable terms. Record the actual grant, creator, version, edits, credit and intended use in the [asset audit](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/346).

| Listing and publisher | Trial and limits |
| --- | --- |
| [Vehicle SFX Free](https://www.fab.com/listings/c45d74ba-4434-4739-8a37-47b518120a70) · heyheythere | **Not acquired.** The listing advertises 30 mono WAVs and a Unity demo. If acquired, confirm [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/) in the supplied licence, credit heyheythere, link the source and licence and describe changes. |
| [SFX Essentials](https://www.fab.com/listings/c1913024-9011-41c6-95e9-3273724c3bd0) · InspectorJ | **Added to the Fab library. Installation pending.** Screen the 50 sample cues for ambience and tool transients once installed. The larger libraries are separate. |
| [UI Material Lab](https://www.fab.com/listings/69680f34-e5d2-44e6-b023-f054bbf629eb) · Epic Education Learning and Training | Try procedural gauges, focus rings and progress bars in UMG. Check material cost as HUD values change. |
| [Game Animation Sample](https://www.fab.com/listings/880e319a-a59e-4ed2-b268-b32dac7fa016) · Epic Games | Study motion matching for approach, braking to a stop and retreat. |
| [MC Sample Animation Pack](https://www.fab.com/listings/fba58a40-dc18-475a-b726-b04345f39697) · MoCap Central | Use the wall drill action to study two-hand tool contact. The pack omits the preview MetaHuman. Bespoke wheel service is still required. |
| [Niagara Examples Pack](https://www.fab.com/listings/0e188eca-4e54-4fb2-a9ed-d8b8a565e600) · Epic Games | Prototype contact-driven emitters and compare particle costs. |
| [Realistic Fire & Explosion VFX](https://www.fab.com/listings/2adf4e4e-5f1d-4543-9e8c-192fe3c9a8ed) · DeepBlues | Ten Niagara effects. Modular sparks and debris are excluded. Reserve fire for an actual simulated ignition. |
| [Free VFX Sampler Vol. 1](https://www.fab.com/listings/6a42f65b-2c0a-45c4-bae3-1f6da3849fad) · TaprootSolutions | Test SubUV playback with 24 frames in a 5 × 5 PNG sheet. Skip the unused cell. Use original tyre smoke for realism. The listing prohibits pack redistribution. |

## Sound and service animation

For [vehicle audio](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/333), compare the staged recordings with the [current layers](../Assets/Audio-LICENSE.txt). Record missing RPM and load ranges per vehicle class. The [vintage start](https://freesound.org/people/timothyd4y/sounds/472610/), [tyre squeal](https://bigsoundbank.com/screeching-tires-3-s2370.html) and [wet pass](https://freesound.org/people/Breviceps/sounds/462862/) remain listing references only.

For the [tyre inspection trial](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/351), record a clean lap, then run only the left wheels through wet grass and dirt before rejoining dry asphalt. Compare the same corner and speed in cockpit, chase and replay.

- **Impact** — Trigger a short thump from the actual strike. Sustain a scrape only during sliding contact. Gate glass, fracture and detachment on the corresponding damage events.
- **Water** — Separate rain against glass from wheel spray. Drive spray from water depth, speed and loaded contact so a stationary car in rain still hears drops.
- **Pickup** — Blend [grass rustle and granular contact](../Assets/SurfaceAudio-LICENSE.txt) at the affected wheels. Compare the current bicycle gravel reference with purpose-recorded car tyres on dirt before approval.
- **Clean-off** — End grass contact at the verge. Play intermittent ticks against the wheel arch only as debris sheds, tapering with measured pickup. A flat spot should keep its wheel-speed pulse after the debris clears. Replacing one tyre should reset only that wheel’s tyre sounds.

Align wheel ID, surface, slip, pickup, shedding, wear and impact timestamps with isolated audio traces and replay frames. Verify the untouched wheels stay clean and seeking never repeats an impact.

For [pit crews](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/334), choreograph the jack operator, tyre carriers, mechanics and release signal around each vehicle’s actual hubs and lift points. Use Control Rig to plant feet and align gloves, tools and sockets. Drive wheel removal, gun bursts and replay from the same service events. Test an offset stop and a missing wheel. Crew must clear the car before release. Check for sliding feet, clipped hoses, floating tools and duplicate sounds after seeking.

## Interface and evidence

Rebuild the [desktop UI](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/338) in UMG. Trial Common UI for navigation. Keep [Inter](../Assets/Inter-LICENSE.txt) for labels and [Barlow](../Assets/Barlow-LICENSE.txt) for headings with their OFL notices. Test fixed-width lap digits. Pair [Kenney input prompts](https://kenney.nl/assets/input-prompts) (CC0) and optional [Lucide icons](https://lucide.dev/icons/) with text. Retain [Lucide’s ISC and MIT notices](https://github.com/lucide-icons/lucide/blob/main/LICENSE).

On Windows x64 and macOS, attach the build, commit, settings and actual resolution to each result. Use disposable profiles. Separate editor diagnostics from packaged evidence and [physical checks](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330).

- **Interface** — At 960 × 600, high scaling and fullscreen, switch devices during a garage edit, cancel and return. Confirm focus returns, input fires once and no text clips. Attach [Widget Reflector](https://dev.epicgames.com/documentation/unreal-engine/using-the-slate-widget-reflector-in-unreal-engine) snapshots and [Slate Insights](https://dev.epicgames.com/documentation/unreal-engine/slate-insights-in-unreal-engine) update timings.
- **Sound** — Trace MetaSounds with [Audio Insights](https://dev.epicgames.com/documentation/unreal-engine/getting-started-with-audio-insights-in-unreal-engine). Report peak level, voice count, CPU cost and event-to-sound delay. Check that speech remains clear through impacts and that mute, pause and focus changes leave no stale effects.
- **Motion** — Supply matched approach, contact and recovery frames, plus slow replay. Check [Niagara](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/342) spray, grit and sparks against slip, surface and contact timestamps. Record GPU cost and verify that effects settle without obscuring braking markers.
