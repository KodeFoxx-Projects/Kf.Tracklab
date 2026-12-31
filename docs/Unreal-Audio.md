# Unreal driving audio

[TrackLabAudio.cpp](../Unreal/Source/TrackLab/TrackLabAudio.cpp) generates stereo PCM16 at 48 kHz. The game thread snapshots the drivetrain, wheel loads, slip, surface and impacts. The audio thread owns the oscillators, filters and envelopes. No external sound pack or music is required.

## What to listen for

- Engine pitch follows the four-stroke firing rate for four, six or eight cylinders. Load changes the exhaust harmonics. Shifts briefly cut the engine level. The close camera softens high frequencies.
- Each tyre contributes to its side. Grass rustles, gravel adds intermittent stone hits and dirt blends both at reduced level. Kerb height affects a synthetic rumble at two pulses per metre up to 65 m/s. A braked, nearly stationary rim at high slip produces a rubber rasp in place of slide squeal. Unloaded and detached wheels contribute neither.
- Rain patter follows the same wetness used for visible rain, even at rest. It recedes with speed as tyre spray rises. The open Vela cockpit receives less patter. The Workshop keeps the wheels dry.
- Energy loss and corner determine impact strength and stereo balance. A wall scrape replaces some of the thump with a longer rasp when the attachment moves mostly along the wall. The attachment velocity approximates sliding speed. Moving opponent contacts retain the ordinary impact because the event lacks relative tangential speed. Part loss adds a secondary knock after 125 ms. Its timing is synthetic.
- Mute, focus loss and blocked controls fade the current mix and discard pending strikes. Keeping the last engine state during the fade avoids a false shift into first gear.

## Repeatable offline comparison

On Windows x64, compile the [MotorAudio declarations](../Unreal/Source/TrackLab/TrackLabAudio.h) and definitions against [RaceDynamics.h](../Unreal/Source/TrackLab/RaceDynamics.h) in a temporary MSVC C++20 harness. The measurements below used MSVC 14.44 with optimization enabled. Run `FControls::Read` on a default car with equal quarter-weight loads, 34 m/s, 5,700 rpm, eight cylinders, exterior camera and gain 1. Start each comparison with a fresh `FGenerator` and its default seed. Render 48,000 warm-up frames, then 48,000 measurement frames. Supply any strike only at the start of measurement.

Subtract the matching dry asphalt render sample by sample before calculating RMS relative to 32,768. Change only the front left wheel. For impacts, measure the first 4,800 frames. A dash means exact digital silence in the difference.

| Stimulus | Left dBFS | Right dBFS |
|---|---:|---:|
| Grass | −29.54 | — |
| Dirt | −31.64 | — |
| Gravel | −27.30 | — |
| Kerb at 35 mm | −26.89 | — |
| Slip ratio 0.4 | −23.80 | — |
| Locked rim, slip −1, brake force 2,000 N | −22.00 | — |
| Wall, 85 kJ, closing at 6 m/s, zero tangent | −17.23 | −24.41 |
| Same wall with 27 m/s along the wall | −18.80 | −33.71 |
| Stationary rain, all wheels wet at 950 rpm, compared with dry idle | −37.94 | −37.86 |

Before the change, gravel and grass, lock and slide, glancing and normal strikes, and wet and dry idle each produced identical pairs. Afterward the opposite tyre channel stayed unchanged. Surface differences disappeared at rest. Reversing the lock direction preserved the rasp.

The stress run used six cylinders in fourth gear at full load, four wet surfaces, sliding and locked tyres, both sides struck, loose panels and a glancing strike. At 0%, 25%, 65% and 100% volume the peaks were silence, −7.85, −2.30 and −1.25 dBFS. Splitting the render into 128, 257, 512, 1,024, 2,048 or 4,096 frame blocks produced identical PCM. Mute reached digital silence within 65 ms. A strike received while muted did not replay on unmute.

## Remaining checks

The circuit and Workshop currently supply asphalt, grass and kerbs. Dirt and gravel were injected in the offline check. The mixer has no barrier material or secondary debris collision signal. Vehicle-specific recordings, pit and radio cues remain separate work. Verify packaged Windows and macOS playback on speakers and headphones, including rapid mute, pause, focus loss and recovery. The offline checks measure the generator before Unreal mixing and device buffering.
