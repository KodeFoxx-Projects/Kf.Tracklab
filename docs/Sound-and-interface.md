# Sound and interface review

## Opening film in 0.7

The [opening score](../Assets/Intro-LICENSE.txt) is an original 31.50 s instrumental generated with OpenAI Sound. It plays once on **Music** after the separate 2.40 s KodeFoxx signature. [The mastering script](../tools/intro.mjs) raises both channels by 1.25 dB, fades the edges and briefly lowers the music for the Stadium Truck landing, both pit guns, the GT shift, the barrier impact and the pit wall reply. The game plays the effects and speech separately.

The stereo PCM master measures −2.09 dBFS sample peak and −15.26 dBFS RMS before Godot import. Listen for the landing at 14.72 s, the wheel guns at 17.01 and 17.66 s, the shift at 24.10 s, impact at 27.42 s and the reply at 27.70 s. Count from the first blueprint frame. Check the [menu crossfade](Release.md#07-opening-capture) at normal and low music levels, then test mute, focus loss and skip.

## Circuit arrival in 0.7

`Assets/CircuitArrival.wav` is an original nine-second instrumental generated with OpenAI Sound for TrackLab. The soft opening chord repeats under the arpeggio at three seconds. The hit lands near eight seconds as the camera settles into the pit lane. The edit uses a short crossfade, a gain adjustment and a final fade. It plays once on the Music channel during the skippable circuit introduction. The opening film retains its separate score.

## Previous checks in 0.6

The bridge changes in [#270](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/270) reuse the current sounds. The designer confirms a successful bridge edit with a switch click and a short confirmation. On track, the engine reflects off the underside as the car passes beneath the span.

## Controls and listening check

Open **Mix desk** with **F6**. Use **Tab** or **↑/↓** to reach a channel, **←/→** to adjust it by five percentage points, or hold **Shift** for one point. On a controller use the D-pad, **LB** for channels, **RB** for music and **B** to close. A mouse or trackpad can set a level by clicking its rail. **M** toggles mute and **R** toggles music while racing. Closing the desk saves the mix.

- **Interface** controls bridge confirmation. Try a valid crossing, then a rejected edit. Only the successful edit should play the two sounds. The on-screen message remains available when muted.
- **Engine** controls both the direct motor and its reflection. Drive Fiorano Veloce in chase view, then onboard. Listen for a brief widening under the bridge, a softer reflection in the cockpit and a clean upper crossing. Pause beneath the span and check for silence.
- **Tyres**, **Effects**, **Crowd** and **Team radio** bypass the bridge effect. Check that the engineer stays intelligible during a pass. **Garage** and **Music** have independent levels.

## Sources and gaps

The middle column describes the game. The last column lists ideas for a later listening comparison. The candidates are unbundled. No music was downloaded for this review.

| Area | Current sounds and credits | Candidates or gaps |
|---|---|---|
| Controls and transitions | Kenney [Interface Sounds](https://kenney.nl/assets/interface-sounds), CC0. The game uses `focus.ogg`, `click.ogg`, `confirm.ogg`, `back.ogg` and `skip.ogg`. See [conversion and menu credits](../Assets/Interface-LICENSE.txt). | Reuse the short cues. Check rapid keyboard navigation and a single confirmation after a pointer click. |
| Racing engines and pass-bys | [vinish.dev, CC BY 4.0](../Assets/Audio-LICENSE.txt) supplied loops including `v12_supercar_loop.ogg`, `v8_rev_loop.ogg` and `diesel_truck_drive_loop.ogg`. [TV microphones](../Editor/BroadcastAudio.cs) add Doppler, range loss and stereo movement. | Heigh-hoo’s CC0 Suzuka recordings of a [single pass](https://freesound.org/people/Heigh-hoo/sounds/14828/) and [back straight](https://freesound.org/people/Heigh-hoo/sounds/14833/) offer timing and tone references. Avoid doubling the live car. |
| Gear train | [MotorSynth](../Editor/TrackAudio.cs) generates clutch engagement, load transfer and exhaust bursts. The bundled `gear_shift_clunk.ogg` has a vinish.dev credit. | No separate gearbox whine. Compare the [shift timing](Driving-feedback.md#gear-change) before adding another layer. |
| Tyres, kerbs and loose surfaces | `drift_skid_long.ogg` from vinish.dev and [CC0 surface recordings](../Assets/SurfaceAudio-LICENSE.txt) including `kerb.mp3`, `grass.mp3` and `gravel.mp3` combine with generated contact noise. | The gravel recording uses bicycle tyres. A car on gravel would give a closer comparison. |
| Collisions and repairs | [CollisionSynth](../Editor/TeamAudio.cs) layers material and damage responses with Joseph Sardin’s `panel_strike.wav` and DenisChardonnet’s `rim_strike.wav`, both CC0 from [BigSoundBank](../Assets/Audio-LICENSE.txt). | Both are metal impacts. Compare light scrapes and detached wheels separately. |
| Weather | `roof_rain.wav` from BigSoundBank, CC0, plus generated wind and spray. | BigSoundBank’s [windscreen drops](https://bigsoundbank.com/rain-on-car-windshield-s1295.html) for closed cars and Breviceps’ [wet road pass](https://freesound.org/people/Breviceps/sounds/462862/) for exterior reference, both CC0. |
| Crowd and surroundings | [benfree’s CC0 crowd](https://freesound.org/people/benfree/sounds/130568/) in `crowd.mp3` follows attendance and stand position. | Heigh-hoo’s [Suzuka warm-up](https://freesound.org/people/Heigh-hoo/sounds/14831/) includes cars and spectators. BigSoundBank’s [woodland](https://bigsoundbank.com/rambouillet-forest-s0136.html) and [departing aircraft](https://bigsoundbank.com/small-airplane-moving-away-s0501.html) could distinguish quiet venues. All three are CC0. |
| Pits and garage | BigSoundBank [impact wrench](https://bigsoundbank.com/impact-wrench-2-s0965.html) excerpts `gun_release.wav` and `gun_tighten.wav`, generated compressor and jack sounds, plus the [garage mix](../Assets/Interface-LICENSE.txt) of CC0 recordings. | BigSoundBank’s CC0 [V8 start and shutdown](https://bigsoundbank.com/ac-cobra-engine-s0534.html) could mark an engine transition in the garage. |
| Radio | Original dialogue and squelch. [Voice credits](../Assets/Radio-LICENSE.txt) cover public-domain models and the CC BY 4.0 VCTK dataset. `Engineer.wav` and related banks use [indexed captions](../Assets/Radio/Dialogue.json). | Keep calls separate from vehicle processing. Check caption timing with Team radio at zero. |

The ccMixter search yielded no adopted clips. [Generic Chase Scene](https://ccmixter.org/files/Zenboy1955/66806) mixes music with effects under noncommercial terms. [Coruscate’s Sound Pack 2](https://ccmixter.org/files/Coruscate/60852) is a broad ambience collection under CC BY 3.0. The [gurdonark lead](https://ccmixter.org/files/gurdonark/4751) remains unverified. Check the individual file, author, licence and edits before bundling any recording.

## Bridge measurements

The [driving update](../Editor/Driving.cs) reads the covered road sample at the car’s current station. A single reverb on the motor bus reaches 34% wet outside and 18% in the cabin. At full exterior strength the rise takes about 62 ms and the fade takes 136 ms. Pause, mute, engine cut and stop discard the delay line.

Two isolated macOS Debug runs of `0.6-20261228.220434` used Godot 4.8 .NET, 44.1 kHz Dummy output and the race mix after the limiter. Both ran the same dry Formula AI Push lap at Fiorano Veloce in exterior chase at 1× with default race levels. Each timed lap after warm-up took 60.08766 s over 7,211 physics ticks. The comparison used 2,650,042 stereo frames per lap with zero dropped or clipped frames.

| Measurement | Before | With reflection |
|---|---:|---:|
| Whole lap RMS, dBFS | −11.686 | −11.618 |
| Peak, linear | 0.841395 | 0.841395 |
| Beneath span, 29 ticks, RMS in dBFS | −9.330 | −9.426 |
| Beneath span, stereo side RMS | 0.017676 | 0.025764 |
| Upper deck, 113 ticks, stereo side RMS | 0.011786 | 0.011879 |

The stereo side signal, half the difference between left and right, rose **3.27 dB beneath the span**. Whole-lap level changed by 0.07 dB. The two runs had different audio callback sizes. Their samples were compared over matching simulation intervals.

Across both Fiorano layouts, all three Monza layouts, Suzuka and Zolder, the AI crossed 16 covered sections. The effect stayed off for all 981 upper-deck ticks and throughout Monza Oval. In a separate shift-pulse check, the 160–300 ms tail measured 0.002995 RMS outside, 0.001584 in the cabin and 0.000055 on open road. Halving Engine halved the exterior tail. Radio output was unchanged. Sustained engine output fell to zero after mute, pause and stop.

Mouse and keyboard bridge edits both peaked at 0.211782 with Interface at 80%, falling to 0.105891 at 40%. Rejection, mute, focus loss and 0% Interface produced silence. These are mixer measurements. Speaker and headphone listening on Windows and macOS remains a [player check](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/195).

## Interface references

| Resource | Use in TrackLab |
|---|---|
| [Inter](../Assets/Inter-LICENSE.txt) and [Barlow Condensed](../Assets/Barlow-LICENSE.txt), SIL OFL 1.1 | Bundled for controls and display headings respectively. Keep both notices. |
| [Tabler Icons](https://tabler.io/icons), MIT | Reference for consistent silhouettes and strokes. Pair unfamiliar icons with visible labels. |
| [Radix Colors](https://www.radix-ui.com/colors/docs/palette-composition/understanding-the-scale) | Compare text, borders, hover and focus across light and dark themes. |
| [draw.io](https://www.drawio.com/) and [Mermaid](https://mermaid.js.org/intro/) | Diagram menu paths, Back destinations and audio routing during review. |
| [Game Accessibility Guidelines](https://gameaccessibilityguidelines.com/basic/) | Pair sound with visible feedback, separate volume controls and test each input using the [desktop checklist](Desktop-UX.md). |
