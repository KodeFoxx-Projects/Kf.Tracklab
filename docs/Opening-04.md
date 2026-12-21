# TrackLab 0.4 opening · One bend, two outcomes

The player opens the radius of a bend. Three Formula cars show what fits. A GT car uses the last strip of painted kerb to get out cleanly. The next driver asks too much of the rear tyres, catches a slide once, then runs out of room. Hold the silence just long enough for the wall to arrive.

This is the [#143](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/143) cut plan. Keep the existing 14 camera cues on Ardenne Park. The matching kerb paint, revised framing and contrast between exits below are directions for the next picture pass. The timing and score references are from the current build. No new release capture is approved by this document.

## Picture and sound

Seconds start on the first frame of the blueprint. The KodeFoxx ident runs for 2.40 s beforehand. Let its voice decay over the first violin. [OpeningShots.cs](../Editor/OpeningShots.cs) owns the cut times, [Opening.cs](../Editor/Opening.cs) the staging and [intro.mjs](../tools/intro.mjs) the mix. Section numbers below are zero-based geometry indices.

| Start | Camera | Direction and audible cue |
| ---: | --- | --- |
| 0.000 | Blueprint | Start on the moving grid. Track the white centreline around the first bend as the solo bow enters at 0.08. Leave space above the music for the last breath of the ident. |
| 2.200 | Livery | Keep the GT wheels registered through three paints. Change on the bass at 2.875 and 3.550. Follow the leading stripe into the next shot. |
| 4.450 | LowFront | Introduce two Formula cars. Hold the nose of the closing car in the right third as the first violin section joins. |
| 5.800 | FlyBy | Cut on wheel rotation to the quicker car. The lead has shrunk from 9 m to 2.52 m. Preserve travel direction and let the pass cross the stereo field. |
| 6.500 | Chase | Chase the GT pair into section 1. Leave an open strip of road ahead so the viewer can anticipate the apex. |
| 7.670 | Truck | Match the previous lane and bend. Hold the truck's slower body roll for one bass figure, then cut on the outside wheel. |
| 8.390 | CornerEdit | Pick the handle at 8.950. Drag section 4 from a 19 m radius to its actual radius over 9.080–10.060. Use the paired clicks at 8.950 and 9.021 to audition **Classic → Tricolour** on the preview circuit. Leave the final pattern visible. |
| 10.390 | Overhead | Fly over that same section 4 in the same orientation. Keep the last shape and painted apex fixed under the cut. Follow three cars from 63 m down to 41 m, banking gently across the bend. |
| 11.195 | Braking | Match the front wheel to a low view on section 1. Let the nose settle under braking. Friction starts on the cut, with blips at 11.290 and 11.645. Release pressure around 11.855. Heat should rise and decay in the swept band. Keep the hub dark. |
| 12.000 | Approach | Two Formula cars arrive through rain. Preserve the lead car and the second spray trail as lightning hits at 12.680. Let the score give way to the approaching engines. |
| 13.540 | TracksidePass | Continue the same pan without a lens reset. Cross alongside at 13.860, swing behind and hold the green gantry at 14.620. Keep both brake lights readable in the spray. |
| 14.720 | Kerb | Follow the GT's inside wheels over the 85 mm strip. The apex splash lands at 15.920. At 34 m/s and 2.79 m wheelbase, rear-axle sound follows front by 82 ms. Match the earlier paint. Stay until the suspension settles and the car straightens. |
| 17.120 | Contact | Match the GT's exit angle with a Formula car losing the rear. Show the driver's correction and the remaining barrier distance in one frame. Cut the scrub at 19.020, exactly when the body hits. Debris leaves after contact. |
| 19.990 | TitleBoom | Resolve the rebound into the TrackLab mark. Keep the climbing string figures clear of the impact tail. The three strokes at 20.834, 21.256 and 21.678 carry the underline, studio mark and final hold. Use **Designed by Yves Schelpe and Codex · KodeFoxx**. |
| 22.100 | Menu | Land the last chord with the menu. Fade under the player's mix from 22.160. The film clock ends at 23.100. Check the first menu input and the absence of a second music attack. |

Use [the editor's preview geometry](../Editor/OpeningEditor.cs), [the axle and spray paths](../Editor/OpeningKerb.cs) and [the braking and contact choreography](../Editor/OpeningMontage.cs). Change only the film copy. Keep saved tracks and player colours intact. Compare a clean exit and a failed correction at full speed before adding shake or blur.

## Score rehearsal

[The arrangement](../tools/orchestra.mjs) already uses the soft VSCO Community Edition solo violin recordings listed in the [opening credits](../Assets/Intro-LICENSE.txt). Listen for the broad upper A5 → E5 → F♯5 over the editor. The answer starts early at 9.980 with solo E4, then A4, B4 and C♯5. Its attacks cross the overhead cut. Leave the cello and kick to mark the cut itself. If the answer sounds doubled, isolate the synthetic hook before raising the solo.

Run from the repository root with Node. The preview stays under `.tools`.

```sh
node tools/orchestra.mjs --download
node tools/intro.mjs --preview
node --test tools/check-opening.test.mjs
```

For an orchestra-only audition, reuse the preview's WAV header and allow 6 dB of headroom for the unmastered peaks. This excludes the engine, electronic rhythm, final mastering and menu automation. The preview stays intact.

```sh
node --input-type=module -e "import { orchestra } from './tools/orchestra.mjs'; import { readFileSync,writeFileSync } from 'node:fs'; const wav=readFileSync('.tools/orchestra/preview.wav'); orchestra(23.1).forEach((v,i)=>wav.writeInt16LE(Math.round(32767*v*.08553141737202286/2),44+2*i)); writeFileSync('.tools/orchestra/bows.wav',wav)"
```

The current 48 kHz preview matches `Assets/Intro.wav` byte for byte. Its peak is −1.26 dBFS and RMS is −15.54 dBFS. These reference RMS readings use the orchestra at its calibrated mix gain, before the audition file's extra 6 dB of headroom.

| Window | Orchestra alone, dBFS | Full mix, dBFS |
| --- | ---: | ---: |
| First half second | −26.4 | −37.7 |
| Editor 8.39–10.00 | −13.4 | −15.2 |
| Aerial answer 10.39–12.00 | −16.2 | −16.2 |
| Reveal 22.10–22.50 | −7.6 | −10.1 |
| Tail 22.80–23.10 | −12.1 | −26.1 |

## Rehearse on Windows

1. Run `./tools/preview.ps1 --headless '--' '--smoke' '--intro-controls-probe'`. Check pointer, Escape, Space, F6, music gain and persisted mute. Repeat a real skip during the wet pass. No drops, debris or engine tail should survive into the menu.
2. Keep the game visible and focused. Run `./tools/preview.ps1 --windowed --resolution 1280x800 --log-file "$PWD/Builds/intro-probe.log" '--' '--smoke' '--intro-probe' '--hold-size'` with the local Builds folder present. Repeat without `--hold-size` to exercise resizing. For the exported game use `-- --smoke --intro-probe --hold-size --package-display` without window overrides.
3. Use the printed `TRACKLAB_RUN_LOG` path and the matching probe log with `node tools/check-opening.mjs "<run.jsonl>" "<intro-probe.log>"`. The 14 cues following the opening frame must land within 50 ms of their targets. A frame at or above 150 ms fails the checker. A passing checker can still hide a visible hitch.
4. Compare a cold start and a repeat on the same display. Review 60 FPS Windows and 30 FPS Mac pacing, particularly the edit rebuild, the first rain and the title. Check [Mac probe instructions](Release.md) for the corresponding live run. Record late cues, speed changes, missed sound events and any visible hitches in the testing issue.
5. Listen through the menu with music at normal level and again muted. Sign off on both controls and the moving picture before replacing any release GIF or video.
