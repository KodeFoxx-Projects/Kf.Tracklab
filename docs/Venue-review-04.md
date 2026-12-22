# 0.4 venue review

The [art review](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/171) covered all 14 built-in layouts at ten venues. These are matched Godot renders of [4ce05d6](https://github.com/KodeFoxx-Projects/Kf.Tracklab/commit/4ce05d6) and the 0.4 pit and river revisions on an Apple M5. [Windows testing](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/189) still needs motion, rain, cold starts, frame times and memory measurements.

## What drivers see

Each pair shows the new start-line chase and the pit lane through a long lens. From top to bottom the pairs are Ardenne Park and Porto Mare, Silver Basin and Eifel GP, Spa and Zolder, Highbank and Meadow, Heathrow and Antwerp. Heathrow and Antwerp each share a start straight across three layouts.

![Chase and TV camera at each of ten venues](media/04-venue-grid.jpg)

The racing view still repeats the same gantry, checkerboard and dark doors. Flags and a city skyline identify Antwerp immediately. Ardenne, Silver Basin and Eifel depend more heavily on colour and signage. Highbank and Meadow have similarly flat rooflines. A useful next test would hide the lettering and ask a driver to tell these straights apart.

## Pit silhouette

Rows show Spa, Heathrow and Antwerp. Read across from the original full setting to the revised full and economy views.

![Three matching pit cameras comparing original, revised and economy garages](media/04-pit-venues.jpg)

The folded ridges at Spa and brick gables in Antwerp remain clear on economy. The narrower Heathrow roof and flags read best at TV distance. Economy drops the fine trusses, numbers and shutter glass while keeping the open service bay visible.

## Scheldt river

Original on the left, revision on the right. The first two rows show full scenery. The final row repeats the pier on economy.

![Passenger ship and ferry in matching full and economy renders](media/04-scheldt-vessels.jpg)

The stepped decks and curved bridge break up the passenger ship’s flat profile. The smaller ferry keeps a rounded bow with reflections disabled. The quay itself is still very rectangular. At wide broadcast distance its outline matters more than individual railings.

## Geometry checks

All 116 before/after pairs matched eye, aim and field of view to two decimals. Each version had 14 chase, 14 TV, 14 roof, 13 landmark and three river views at each of two settings. Eifel GP had no dedicated flyover landmark in this sample.

| Candidate camera | Full visible calls | Economy visible calls | Change in calls from baseline |
|---|---:|---:|---:|
| Chase | 219–413 | 60–96 | 0 |
| TV | 194–356 | 63–96 | 0 |
| Roof | 142–315 | 35–69 | 0 |
| Landmark | 13–358 | 5–102 | 0 |
| River | 57–112 | 31–34 | 0 |

Godot’s main viewport visible pass reported the same call count in every pair. It includes padded geometry. The largest increase was 3,342 submitted primitives at Highbank on full. Eifel GP had the heaviest chase view at 1,134,878 visible primitives on full. The table below counts the active track mesh separately, using two triangles per quad before [batch padding](../Scenery/CircuitWorld.cs). It excludes separate cars, trees and shadow and reflection passes.

| Venue | Full triangles before → after | Economy triangles before → after |
|---|---:|---:|
| Spa | 64,828 → 64,932 | 63,036 → 62,386 |
| Heathrow GP | 58,806 → 59,156 | 49,152 → 48,620 |
| Antwerp GP including vessels | 198,312 → 200,446 | 129,000 → 127,690 |

## Matching the shots

- Use Godot 4.8 Compatibility, dry surface, venue lighting, a stationary Formula car and no HUD. Hold 1152 × 720, 100% render scale and 2× MSAA fixed to isolate scenery. Full uses lighting 2, shadows and crowd level 3. Economy uses lighting 0 and disables shadows and crowds. Sample the fifth completed frame at each angle.
- Use the pit bay’s forward axis and the perpendicular pointing toward the garages. Heights are metres above the ground at each point. Chase sits 8.4 m behind the stripe at 3.26 m, aimed 9 m ahead at −0.51 m, 59°.
- TV sits 95 m behind the bay and 29 m toward the track at 8 m, aimed 2 m toward the garages at 4 m, 26°. Roof uses 60 m behind, 35 m toward the track at 12 m, aimed 6 m toward the garages at 5 m, 32°.
- Antwerp GP world positions use metres. Ship uses (−465, 40, 520) → (−313, 8, 586) at 34°. Pier uses (−232, 18, 151) → (−108, 4, 43) at 32°. Wide uses (−466, 82, 290) → (−92, 14, 68) at 39°.
