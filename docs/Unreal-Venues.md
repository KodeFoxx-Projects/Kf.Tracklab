# TrackLab venues in Unreal

**One Unreal world per venue, with a choice of routes and conditions.** [The venue rebuild](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/331) starts from 21 venues and 40 timed layouts. The table audits the shipped [0.7 source](https://github.com/KodeFoxx-Projects/Kf.Tracklab/tree/v0.7/Core). The Unreal paths and architecture below are proposed. No venue conversion or Unreal playtest is implied.

## Stock inventory

[StockCircuits](../Editor/VenueLayouts.cs) defines the route order. The [library](../Editor/LibraryFilter.cs) groups them by venue and the [40 bundled previews](Circuit-cards.md) provide a second count. **Lommel Test Ground** is a separate [untimed Free Drive activity](../Core/Lommel.cs) inside Ford Lommel. Its hidden sampling loop earns no laps and adds no venue.

The eight [original examples](../Core/Examples.cs) have no stored venue ID. Their arrows give proposed permanent keys. Preserve the other 13 IDs exactly. The short keys before each original layout name are proposed route IDs. Store the complete key as `<venue>/<route>`, for example `brands-hatch/indy`. Keep it stable across translations, renames, library sorting and artwork revisions.

| Venue and source | Existing VenueId → proposed if missing | Timed | Route key and exact original name |
| --- | --- | ---: | --- |
| [Briarfall Park](../Core/Examples.cs) | `null` → `briarfall-park` | 1 | `main` Briarfall Park |
| [Porto Mare](../Core/Examples.cs) | `null` → `porto-mare` | 1 | `main` Porto Mare |
| [Silver Basin](../Core/Examples.cs) | `null` → `silver-basin` | 1 | `main` Silver Basin |
| [Eifel GP](../Core/Examples.cs) | `null` → `eifel-gp` | 1 | `main` Eifel GP |
| [Spa-Francorchamps](../Core/Examples.cs) | `null` → `spa-francorchamps` | 1 | `main` Spa-Francorchamps |
| [Circuit Zolder](../Core/Examples.cs) | `null` → `circuit-zolder` | 1 | `main` Circuit Zolder |
| [Highbank Oval](../Core/Examples.cs) | `null` → `highbank-oval` | 1 | `main` Highbank Oval |
| [Meadow Club](../Core/Examples.cs) | `null` → `meadow-club` | 1 | `main` Meadow Club |
| [Heathrow](../Core/Heathrow.cs) | `heathrow` | 3 | `gp` Heathrow GP<br>`club` Heathrow Club<br>`runway` Heathrow Runway |
| [Antwerp](../Core/Antwerp.cs) | `antwerp` | 3 | `gp` Antwerp GP<br>`historic` Antwerp Historic<br>`docks` Antwerp Docks |
| [Snetterton](../Core/Snetterton.cs) | `snetterton` | 3 | `300` Snetterton 300<br>`200` Snetterton 200<br>`100` Snetterton 100 |
| [Kyalami](../Core/Kyalami.cs) | `kyalami` | 1 | `main` Kyalami |
| [Suzuka](../Core/Suzuka.cs) | `suzuka` | 1 | `main` Suzuka |
| [Kestrel Ridge](../Core/Kestrel.cs) | `kestrel-ridge` | 2 | `gp` Kestrel Ridge GP<br>`club` Kestrel Ridge Club |
| [Monza](../Core/Monza.cs) | `monza` | 3 | `gp` Monza GP<br>`1955` Monza 1955<br>`oval` Monza Oval |
| [Fiorano](../Core/Fiorano.cs) | `fiorano` | 2 | `veloce` Fiorano Veloce<br>`lenta` Fiorano Lenta |
| [Ford Lommel](../Core/Lommel.cs) | `lommel` | 2 | `handling` Lommel Handling<br>`high-speed` Lommel High Speed |
| [Indianapolis Motor Speedway](../Core/Indianapolis.cs) | `indianapolis` | 5 | `oval` Indianapolis Oval<br>`grand-prix` Indianapolis Grand Prix<br>`us-gp-2002-07` Indianapolis US GP 2002–07<br>`sports-car-2008-13` Indianapolis Sports Car 2008–13<br>`runoffs-2017-2021` Indianapolis Runoffs 2017 / 2021 |
| [Daytona International Speedway](../Core/Daytona.cs) | `daytona` | 3 | `oval` Daytona Speedway<br>`sports-car` Daytona Sports Car<br>`nascar-road-2021` Daytona NASCAR Road 2021 |
| [Brands Hatch](../Core/BrandsHatch.cs) | `brands-hatch` | 2 | `indy` Brands Hatch Indy<br>`gp` Brands Hatch GP |
| [Donington Park](../Core/Donington.cs) | `donington` | 2 | `national` Donington National<br>`gp` Donington GP |

Carry the [SpeedwayRoute](../Core/Circuit.cs) aliases through migration. In table order Indianapolis uses `IndyOval`, `IndyGrandPrix`, `IndyUsGp`, `IndySportsCar`, `IndyRunoffs`. Daytona uses `DaytonaOval`, `DaytonaSportsCar`, `DaytonaNascar2021`. Preserve the [banking and timing conventions](Speedway-Layouts.md) when a route traverses a shared section in the opposite direction.

## What loads when the player chooses a layout

- **Venue.** The catalogue maps each venue key to a single world, for example `/Game/Venues/BrandsHatch/World`. Keep one surveyed origin and orientation, height datum, terrain, watercourses, permanent buildings, trees, bridges and road network. Instance common guardrails, fencing, signs and grandstand pieces from shared assets. Stream distant scenery with [World Partition](https://dev.epicgames.com/documentation/en-us/unreal-engine/world-partition-in-unreal-engine) where measurement justifies it. Preload the driving corridor, grid, pit lane and recovery destinations before enabling motion.
- **Physical revision.** Where a historic variant genuinely changes paving, elevation, banking, barriers or structures, select a documented revision with the route. Share unchanged terrain and assets. Swap only changed sections and their matching collision. Monza 1955 needs its combined course and banked sections even when driven on a modern calendar date. Preserve the source approximations and [survey credits](Circuit-survey.md).
- **Route.** Store an ordered list of directed road segments, junctions, legal limits, timing gates, sectors, grid and pit rules in a layout asset such as `/Game/Venues/BrandsHatch/Layouts/Indy`. Derive the active AI line, marshal signals, lap validation, navigation arrows, respawns and replay cameras from the same route. Use [runtime Data Layers](https://dev.epicgames.com/documentation/unreal-engine/world-partition-data-layers-in-unreal-engine) for route closures, temporary barriers and event dressing. Keep inactive pavement visible where appropriate. Block shortcuts and grant no timing credit. Pause starts during changes, remove stale blockers and gates and verify the replacement collision before resuming.
- **Conditions.** Let the player choose date, local time, time progression, weather and event independently. Retain the same clock, weather seed, wind, wetness and event selection on every layout switch within a venue. Drive [sun position](https://dev.epicgames.com/documentation/en-us/unreal-engine/sun-and-sky-actor-in-unreal-engine) and shadows from venue latitude, longitude, north, date and time zone. Use an explicit reference location for fictional sites. Let season and local climate affect vegetation. Wind moves foliage and spray. Rain, drainage and drying affect the same road state sampled by tyre grip, materials and sound. Apply event banners, lighting and crowd overlays to the active route without resetting the conditions. A date change alone never rebuilds the track.

## Two acceptance cases

**[Brands Hatch](British-Circuits.md).** Run the Fun Cup 1.8 on Indy, then GP, then Indy again. Keep the Brabham Straight, Paddock Hill drop, Druids, pit lane and finish aligned. Near Surtees, Indy returns through McLaren and Clearways. GP heads into the woodland loop via Pilgrims Drop. Switch with a frozen wet sunset. The same puddles, wind phase and shadow positions should remain at the shared timing line. Only the selected route should count a lap.

**[Snetterton](Snetterton-survey.md).** Use the 300 as the common pavement, adding the 200 and 100 links once. The 300 and 200 share Bentley Straight. The 100 runs sections of the infield in reverse, uses its own pits and reverses the pit side. Verify the 40 m ODN datum, bridge clearance, closure positions, correct gate direction and service rejoin using the [existing route checks](../Tests/Racing/SnettertonChecks.cs). Do not stack duplicate drivable surfaces.

## Edits and verification

Follow [New layout](../Storage/ProjectStore.cs) when branching. Keep stock data immutable and preserve existing local venue associations. Give each copy its own ID, base revision, edit history and lap records. Save only its local overrides. Rebuild changed road spans, adjoining transitions, collision and dependent AI and timing data together. On cancel or failure restore the previous working revision. Reject incompatible ghosts after geometry changes. Never overwrite an original save, infer ownership from a display name or include private maps, player names, local paths or telemetry in an exchange.

1. On Windows x64 and macOS, use isolated profiles and the same packaged Unreal commit. Enumerate 21 venue worlds and 40 unique timed keys. Test the untimed pad separately. Verify all routes load, permit a valid lap and reject missed or reversed gates. Inspect AI, kerbs, junctions, crossings, pits, collision and recovery.
2. Repeat both acceptance cases above. Change only time, then only weather and then an event. Confirm the route and personal best stay correctly associated. Save, reopen and exchange a synthetic edited copy across desktops. Check that the other layouts and stock geometry remain unchanged.
3. Attach matched approach, junction and exit screenshots plus timings for streaming, memory and frame stalls to [#331](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/331). State build, platform, resolution, settings, route, revision and conditions. Limit each benchmark to one minute. Use the [QA media workflow](Release-and-QA-Lifecycle.md) for redacted captures. Record physical player results in [#330](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330).
