# Unreal driving audio

[TrackLabAudio.cpp](../Unreal/Source/TrackLab/TrackLabAudio.cpp) generates stereo PCM16 at 48 kHz. The game thread snapshots the drivetrain, wheel loads, slip, surface and impacts. The audio thread owns the oscillators, filters and envelopes. The preview includes three recorded engineer calls. It needs no external audio installation.

In source builds after Preview 5, the four-, six- and eight-cylinder engines generate firing pulses at the simulated crank speed. A quick throttle application brings out the intake before revs rise. Listen for a rougher exhaust note on lift as the pressure varies from one firing to the next. The GT exterior adds a quiet [recorded idle](Unreal-Preview-Credits.md) around 950 rpm. It fades with load, speed or rising revs and drops out by 1,800 rpm. The cabin uses synthesis alone. Review follows the selected view and the same volume and mute controls. Listen for a metallic rub on the side of a damaged wheel that stays attached. Binding can lock the wheel even after you lift off the brake. The hub sound stops on separation.

## Driver settings and controls

- In **Quick drive** or **Paused**, open **Settings**. Use **Volume** to adjust the level in five-point steps and **Sound** to toggle mute. Use left and right on the keyboard or controller, or click the corresponding half of the row. During driving, **M** toggles mute and `[` and `]` adjust the level.
- Each [local driver](Unreal-Desktop.md#switch-drivers) starts at 65% with sound on. Mute and volume are saved separately in the driver's `Preferences.ini`. Raising the level leaves mute engaged. If the level is zero, unmuting alone still gives silence. Changing cars or liveries keeps the same preferences.
- The session menu, venue selector and Workshop share four [interface effects](Unreal-Preview-Credits.md). A short tick follows keyboard or controller focus changes. Selection, Back and confirmation have distinct sounds. The effects follow the game volume, mute and window focus. Repeating an action replaces its own sound. A focus change lets a confirmation finish.
- The session menu and Workshop editor fade driving audio out. Resume driving or start a Workshop test to hear the current mix. In a circuit session, **T** or the controller's **X** button exchanges control with the guide in place. The engine follows the same player car. In a live paired drive at Brands Hatch, the other engine follows the rival’s revs and load. A pass sounds quieter in a closed cabin. In TV view, each engine follows its own distance and speed relative to the microphone. Only the player car has tyre and collision layers.
- The [Godot sound guide](Sound-and-interface.md) describes a mix desk, music and team radio. The Unreal preview has one driving mix. **F6** opens diagnostics. There is no driver voice selector or menu soundtrack. **Watch a lap** drives the simulation live.

### Review audio in source builds after Preview 5

**Review** reconstructs the player car's stereo mix from the last 20 seconds of driving. The 30 Hz timeline stores vehicle and surface controls plus contact events. It stores no microphone or speaker recording. Engine speed, load, gear, rain and tyre contact follow the recorded car. Recorded cockpit views also reproduce the cabin filter and wiper. In TV view the player car moves across the stereo field and changes pitch and level as it passes each fixed microphone. Falling rain stays audible between passes. Chase and overhead switch to the exterior mix. Left and right impacts follow the side of the car.

Pause, seek or leave Review to fade the mix. A seek skips intervening impacts. Play through the same contact again to hear it once more. **M** and **[** / **]** control the same mute and volume as driving. Radio, pit tools, the rival and later bounces of hidden loose parts stay out of Review.

For a listening check, finish a wet drive soon after clipping a rail. Review the contact, pause during the sound, skip back twice and play through it. Compare the cockpit with chase, then leave Review and retry. Listen for stale impacts or repeated engineer calls after a seek or restart.

### Recovery radio

When a wheel detaches or the suspension breaks in manual circuit driving, the engineer advises a safe stop. Press **G** or pause and choose **Call flatbed**. Confirming ends the current lap. If the car is moving and you have not already received a stop warning, the engineer asks you to pull over. The truck leaves when the car stops. The engineer finishes the stop instruction before confirming dispatch and reports again when the car is secured. Captions follow the recovery state even with sound muted. Space or A requests a skip, which waits for the car to stop.

The [radio preparation tool](../tools/unreal/prepare_radio.py) selects John’s `park`, `flatbed` and `secured` takes from [TrackLab’s original banks](../Assets/Radio-LICENSE.txt). The mixer interpolates 16 kHz mono speech into both 48 kHz channels and lowers driving sounds during each call. Check speech over engine and spray, mute mid-call, then unmute and listen for a stale restart.

### Check a driver switch

With the [desktop development build](Unreal-Desktop.md) and prepared GT and Indy assets, run `python -B tools/unreal/check_desktop.py --profiles --size 960x600`. Repeat at `1440x900`. The [test](../tools/unreal/check_desktop.py) uses a fresh user directory for each size and keeps that directory through two restarts.

Driver 1 is muted at 60%. An unsaved Workshop edit blocks switching, so those values must remain active. After saving, Driver 2 starts unmuted at 65%. The test changes the GT paint, restarts, tries and cancels a gamepad colour edit, then switches back to Driver 1. Check for mute at 60% again. The test runs with `-NoSound` and measures saved settings and control state. For a listening check, repeat the switches with sound enabled and drive after each switch.

## What to listen for

- Engine pitch follows a four-stroke firing rate. The four-cylinder mix covers Fun Cup and Clio. The six-cylinder mix covers Vela, Ironvale, M2, Kessel, Boreal, Montier and Aster. The other 14 cars use the eight-cylinder mix. Load changes the exhaust harmonics. Upshifts briefly cut engine output. A forward downshift with rising crank speed gives a gentler cut and a short throttle blip. The sound follows the chassis and road speed, fades away near walking speed and stays within the redline. The simulation and tachometer are unchanged. The chase, front, TV, hood and aerial views all use exterior sound.
- Each tyre contributes to its side. Grass rustles, gravel adds intermittent stone hits and dirt blends both at reduced level. Kerb height affects a synthetic rumble at two pulses per metre up to 65 m/s. A braked, nearly stationary rim at high slip produces a rubber rasp in place of slide squeal. Unloaded and detached wheels contribute neither.
- Tyre squeal follows loaded wheels near the grip limit. Compare understeer with a rear slide, then repeat in the wet. The front tyres ring higher and wet tyres sound softer. Locked wheels keep their lower scrape.
- Gravel makes a brief strike in the wheel arch at entry, lighter taps as tyres cover ground and a softer scatter on exit. Underneath the taps, the rolling sound varies with the distance each side travels on loaded tyres. Dirt and stones already stuck to the tread use their own sounds.
- At speed the air rushing over the body rises in pitch and level. The wind follows car speed beyond 65 m/s, when the road rumble has reached its limit. Its stereo gusts use generated noise and stop at rest.
- Rain patter fades out when rain stops. At a trackside TV camera the shower stays local while the tyres pass the microphone. Starting or seeking mid-puddle keeps the spray without replaying the splash at the edge. On paved surfaces the spray rises smoothly from 3 to 56 m/s with wheel wetness and load. On wet grass the tyres play the grass contact sound. In a closed cockpit the blade swishes fastest mid-stroke. At each end its rubber lip briefly flexes. The last return sounds once when the rain stops. The wiper fades out when recovery moves the camera out of the cabin. The open Vela and Montier cockpits receive less patter than the enclosed Aster canopy. Use the separate road and shower controls to compare a wet Workshop surface with falling rain.
- Energy loss sets the thump, peak load sharpens its attack and the struck corner sets the stereo balance. The range tyre stack is damped. Circuit steel rails ring longer than another vehicle’s metalwork. The pitch stays fixed as a sliding tyre changes tone. The pit wall hits harder and the range perimeter uses the same rigid response. These are sound profiles for the known obstacle IDs.
- The [contact solver](../Unreal/Source/TrackLab/RaceDynamics.cpp) reports peak sliding friction power on each side per frame, even below the damage threshold. The scrape fades when sliding stops. Tyre skid and lock remain independent.
- Loose parts use Chaos hit notifications. Normal impulse, part mass, side and distance shape each bounce. Low support impulses are ignored. A bounce never repeats the original tear or shatter.
- Mute, focus loss and blocked controls fade the current mix and discard pending strikes. Keeping the last engine state during the fade avoids a false shift into first gear.

## Repeatable offline comparison

On Windows x64, compile the [MotorAudio declarations](../Unreal/Source/TrackLab/TrackLabAudio.h) and definitions against [RaceDynamics.h](../Unreal/Source/TrackLab/RaceDynamics.h) in a temporary MSVC C++20 harness. Include [RecoveryVoice.h](../Unreal/Source/TrackLab/RecoveryVoice.h) for the radio types. Leave the optional speech buffer empty for vehicle-only comparisons. The measurements below used MSVC 14.44 with optimization enabled. Run `FControls::Read` on a default car with equal quarter-weight loads, 34 m/s, 5,700 rpm, eight cylinders, exterior camera and gain 1. Start each comparison with a fresh `FGenerator` and its default seed. Render 48,000 warm-up frames, then 48,000 measurement frames. Supply any strike only at the start of measurement. For tyre squeal, set a positive grip limit and apply the corresponding force at the contact patch. A slip ratio without contact force does not produce a squeal.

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

## Braking and returning to pavement

A locked wheel at the frame's peak slip work triggers the brake rasp even if the rim recovers by the final physics step. It replaces that tyre's slide squeal. Once the wheel rolls again, each pass of the worn patch excites a low thump. Its level follows load, rolling speed and the square root of lock damage. The mixer estimates the next contact from rim speed and radius, then corrects the phase from wheel rotation relative to the flat spot.

On asphalt and kerbs, retained grass rustles while retained soil produces dry grit or a softer wet slap. The [pickup model](../Unreal/Source/TrackLab/TyrePickup.h) stores soil and gravel together. Wetness determines the blend. The existing surface voices cover direct off-road contact. Stopped, locked, unloaded and detached wheels add no rolling patch or retained debris sound.

The Windows offline GT check started at 30 m/s with two seconds of handbrake, followed by two seconds at half throttle. The mixer received lock signals in 117 of the first 120 frames and rolling flat spots in all 120 recovery frames. At constant 8 and 19 turns per second in either direction, two seconds of 60 Hz wheel updates produced exactly 16 and 38 patch contacts respectively. Timing differed from the ideal crossing by at most one 48 kHz sample.

For level checks, use the dry comparison above at 34 m/s. Set only the left front patch and compare a full second against clean tread with matching wetness. Each right channel was unchanged.

| Left front tread | Left RMS difference |
|---|---:|
| 1.5% lock damage | −39.51 dBFS |
| 25% lock damage | −27.32 dBFS |
| Full grass coverage | −32.64 dBFS |
| Full dry grit, then 75 m of pavement | −26.30 then −32.52 dBFS |
| Full wet soil, then 30 m of wet pavement | −31.24 then −37.41 dBFS |

After 150 m dry or 60 m wet the retained material cleared and the comparison reached digital silence. These distances refer to initially full tyres. A simultaneous tread, rain, scrape and crash render peaked at −0.96 dBFS and matched across all six callback sizes.

## Crash and debris checks

At 85 kJ energy loss, 180 kN peak load and 15 m/s closing speed, first 100 ms left-channel differences were −19.93 dBFS for the tyre stack, −15.57 for a pit wall, −14.74 for steel and −16.21 for vehicle contact. Lowering just the pit-wall load to 12 kN changed the first 25 ms by −21.21 dBFS RMS. The wall entries in the table above use the original zero-load fixture.

A GT at 18 m/s with 0.8 m/s lateral motion and 24% steering into a straight rail produced contact friction in 120/120 frames at 60 Hz without generating a damage event. Removing the rail cleared the signal. At 35 kW steady scrape on the right, the last 100 ms measured −22.15 dBFS. A simultaneous left skid measured −23.94 dBFS. At 2 m, an injected 6 N·s bounce on a 1.4 kg lamp and a 64 N·s bounce on a 24 kg wheel measured −30.74 and −20.93 dBFS respectively. Moving the wheel to 28 m reduced its level to −34.55 dBFS.

The stress run combined a six-cylinder engine in fourth gear, four wet surfaces, skid, lock, scrape, both sides struck and bouncing parts. Inject panel and lens separation on the left, wheel and composite separation on the right, plus the 2 m bounces above. At 0%, 25%, 65% and 100% volume the peaks were silence, −4.56, −1.18 and −0.92 dBFS. Splitting the render into 128, 257, 512, 1,024, 2,048 or 4,096 frame blocks produced identical PCM. Mute reached digital silence within 65 ms. Muted impacts and bounces did not replay on unmute.

## Tear, break and rebound

A front panel hanging on a single pin produces a short crease driven by hinge work. Full separation sounds start when a loose body spawns. A panel gives a series of sharp bursts over a falling metallic resonance. An optic produces scattered high ticks, then a short clink on landing. A lip, torn rear strip or wing piece makes a hollow slap. Vela, Montier and Aster use the wing sound in both lamp positions. A wheel tears out with a metallic accent, then bounces with a low thump. These are synthesized sound profiles. No windshield fracture event is assumed.

For the comparison below, inject each separation individually at 85 kJ. In a separate pass inject each rebound at the same 1.4 kg, 6 N·s and 2 m so only the material changes. Measure the first 100 ms against the dry baseline. All four left-side releases and rebounds left the right channel unchanged.

| Part | Separation RMS | Rebound RMS |
|---|---:|---:|
| Front panel | −22.73 dBFS | −32.58 dBFS |
| Lens | −22.33 dBFS | −30.74 dBFS |
| Composite | −21.35 dBFS | −28.09 dBFS |
| Wheel | −21.91 dBFS | −30.20 dBFS |

At 4 J of hinge work the crease measured −31.68 dBFS relative to an otherwise identical fixed panel strike. At 2 m a 95 g rear lens at 0.9 N·s measured −35.52 dBFS and a 360 g strip at 3 N·s measured −28.21 dBFS. The mixer retains the strongest excitation per voice and side in each callback. Two seconds after the last event it clears those resonators. Continuous wall and floor friction use separate signals.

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

With dirt on the left and metal on the right added to the earlier crash stress run, the four volume settings peaked at silence, −4.16, −1.10 and −0.90 dBFS. The same six callback sizes produced identical PCM. Mute reached digital silence within 65 ms. The metallic layer decayed after losing contact, with the last differing sample at 161 ms.

## Pit service

The [six animated workers](../Unreal/Source/TrackLab/TrackLabPitCrew.cpp) supply tool levels on each side during a stop. The four wheel technicians drive the pneumatic whirr and impact pulses from the wrench trigger and socket movement. The two body cleaners contribute only cloth. Wipes build as the pad contacts the panel or sidewall and soften at either end of each stroke. A hidden crew, inactive stop or Workshop drive supplies no tool input. Pausing or muting fades the mix. Resuming samples the current pose.

For the seven-second offline comparison, sample the animation at 60 Hz with a stationary eight-cylinder GT at 950 rpm and full gain. Compare against identical idle with the corresponding tool disabled. The guns were active from 1.50 to 3.15 seconds. From seconds 2 to 3 the gun layer measured −20.89 dBFS left and −21.07 right. From 3.5 to 4.5 seconds the cloth measured −29.51 and −29.46 dBFS. The first and last seconds matched dry idle exactly.

Across 30, 60 and 120 Hz animation samples, the last active gun frame varied by one 60 Hz frame. Cancelling during a burst at 32% progress cleared the last PCM difference in 46 ms. Six mixer callback sizes produced identical PCM for the same 60 Hz pose sequence. A simultaneous tool, impact, slide, scrape and rain mix peaked at −1.02 dBFS. A pause followed by resuming at 58% matched a fresh render of that wiping pose.

## Remaining checks

For a live comparison in the Workshop, run wide at Silver Basin. Listen for the change from paved apron to gravel to grass. Repeat with Apex and Ridgeback. Their wider treads lose less speed in the gravel. The earlier offline measurements used injected dirt and gravel contacts. Verify live Chaos callbacks and compare the timing of front and rear debris against the first bounce. Listen for tool timing against the visible wrench and cloth in a real stop. Verify packaged Windows and macOS playback on speakers and headphones, including rapid mute, pause, focus loss and recovery. The offline checks measure the generator before Unreal mixing and device buffering.
