# Unreal driving audio

[TrackLabAudio.cpp](../Unreal/Source/TrackLab/TrackLabAudio.cpp) generates stereo PCM16 at 48 kHz. The game thread snapshots the drivetrain, wheel loads, slip, surface and impacts. The audio thread owns the oscillators, filters and envelopes. No external sound pack or music is required.

## What to listen for

- Engine pitch follows the four-stroke firing rate for four, six or eight cylinders. Load changes the exhaust harmonics. Shifts briefly cut the engine level. The close camera softens high frequencies.
- Each tyre contributes to its side. Grass rustles, gravel adds intermittent stone hits and dirt blends both at reduced level. Kerb height affects a synthetic rumble at two pulses per metre up to 65 m/s. A braked, nearly stationary rim at high slip produces a rubber rasp in place of slide squeal. Unloaded and detached wheels contribute neither.
- Rain patter follows the same wetness used for visible rain, even at rest. It recedes with speed as tyre spray rises. The open Vela cockpit receives less patter. The Workshop keeps the wheels dry.
- Energy loss sets the thump, peak load sharpens its attack and the struck corner sets the stereo balance. The range tyre stack is damped. Circuit steel rails ring, the pit wall hits harder and another vehicle has a shorter, softer edge. These are sound profiles for the known obstacle IDs.
- The [contact solver](../Unreal/Source/TrackLab/RaceDynamics.cpp) reports peak sliding friction power on each side per frame, even below the damage threshold. The scrape fades when sliding stops. Tyre skid and lock remain independent.
- Loose parts use Chaos hit notifications. Normal impulse, part mass, side and distance shape each bounce. Low support impulses are ignored. The earlier fixed 125 ms knock has been removed.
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

## Crash and debris checks

At 85 kJ energy loss, 180 kN peak load and 15 m/s closing speed, first 100 ms left-channel differences were −19.93 dBFS for the tyre stack, −15.57 for a pit wall, −14.74 for steel and −16.21 for vehicle contact. Lowering just the pit-wall load to 12 kN changed the first 25 ms by −21.21 dBFS RMS. The wall entries in the table above use the original zero-load fixture.

A GT at 18 m/s with 0.8 m/s lateral motion and 24% steering into a straight rail produced contact friction in 120/120 frames at 60 Hz without generating a damage event. Removing the rail cleared the signal. At 35 kW steady scrape on the right, the last 100 ms measured −22.15 dBFS. A simultaneous left skid measured −23.94 dBFS. At 2 m, an injected 6 N·s bounce on a 1.4 kg lamp and a 64 N·s bounce on a 24 kg wheel measured −31.55 and −23.15 dBFS respectively. Moving the wheel to 28 m reduced its level to −36.78 dBFS.

The stress run combined a six-cylinder engine in fourth gear, four wet surfaces, skid, lock, scrape, both sides struck and bouncing parts. At 0%, 25%, 65% and 100% volume the peaks were silence, −5.38, −1.37 and −0.95 dBFS. Splitting the render into 128, 257, 512, 1,024, 2,048 or 4,096 frame blocks produced identical PCM. Mute reached digital silence within 65 ms. Muted impacts and bounces did not replay on unmute.

## Chassis contact after wheel loss

When a wheel separates, the tyre channel goes quiet. The exposed corner starts scraping only when the floor solver reports positive load, speed and drag. Its level follows the square root of friction power (`Ground.DragN × Ground.SpeedMps`), reaching full level at 48 kW. A dry road adds brief metallic ticks above 3 m/s, following the same speed and wetness criteria as the spark effect. Wet pavement softens the grind. Grass, dirt and gravel share a dull ploughing sound. The mixer combines front and rear power on each side. It never schedules a second strike for the chassis.

The Windows x64 offline check started the GT at 34 m/s with its front left wheel removed and no barriers. Over 120 physics steps the floor was clear for 13 steps and loaded for 107, with zero impact events. Repair cleared the contact signal.

For the stereo comparison, use the dry controls above with the front left wheel released and tyre load zero. Inject 3,200 N floor load, 1,024 N drag and 34 m/s contact speed. Subtract a render with no floor contact and the same wetness. Measure the full second after warm-up.

| Left corner | Left RMS difference | Right RMS difference |
|---|---:|---:|
| Dry asphalt, 34.816 kW | −23.88 dBFS | Silence |
| Dry asphalt, 800 N load and 256 N drag | −29.86 dBFS | Silence |
| Fully wet asphalt at the same 34.816 kW | −27.94 dBFS | Silence |
| Dirt at 34.816 kW | −27.10 dBFS | Silence |
| Unloaded, stationary or zero drag | Silence | Silence |

With dirt on the left and metal on the right added to the earlier crash stress run, the four volume settings peaked at silence, −4.89, −1.25 and −0.93 dBFS. The same six callback sizes produced identical PCM. Mute reached digital silence within 65 ms. The metallic layer decayed after losing contact, with the last differing sample at 161 ms.

## Remaining checks

The circuit and Workshop currently supply asphalt, grass and kerbs. Dirt and gravel were injected in the offline check. Verify live Chaos callbacks and compare the timing of front and rear debris against the first bounce. Vehicle-specific recordings, pit and radio cues remain separate work. Verify packaged Windows and macOS playback on speakers and headphones, including rapid mute, pause, focus loss and recovery. The offline checks measure the generator before Unreal mixing and device buffering.
