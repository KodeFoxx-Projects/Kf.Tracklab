# Speedway routes in TrackLab 0.7

The approved routes for [#300](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/300) and [#301](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/301) use editable curves. The tables compare the horizontal length of each fitted centreline with the published race distance converted at 1,609.344 metres per mile. Positive deltas mean a longer game route. Neither distance measures the line a driver takes.

## Indianapolis Motor Speedway

All five layouts use the same Yard of Bricks position at station zero. The oval heads south past the pits. Each road course heads north.

| Route | Direction | Event miles | Plan metres | Delta metres | Route choice |
|---|---|---:|---:|---:|---|
| Oval | CCW | 2.500 | 4,023.36 | 0.00 | Four left turns with short chutes |
| Grand Prix from 2014 | CW | 2.439 | 3,921.34 | −3.85 | Fast cut at 5–6, tight left at 7, infield finish |
| US GP 2002–07 | CW | 2.605 | 4,177.25 | −15.09 | Double hairpin, short chute and reversed oval Turn 1 |
| Sports Car 2008–13 | CW | 2.534 | 4,077.35 | −0.73 | Revised esses, same banked finish |
| Runoffs 2017 and 2021 | CW | 2.592 | 4,173.84 | +2.42 | Long loop through 6a, flowing left at 7, infield finish |

The [INDYCAR oval dimensions](https://www.indycar.com/News/2023/05/05-19-Setup-Indy) give four quarter-mile arcs, two five-eighth-mile straights and two eighth-mile chutes. A bank of 9°12′ equals 9.2°. Width rises from 15.24 m on the straights to 18.288 m at the turns. The [2014 infield description](https://www.autoweek.com/racing/indycar/a1944581/new-look-indianapolis-motor-speedway-road-course-feature-elevation-change/) gives 46 ft (14.0208 m) and the [US GP fact sheet](https://au.motorsport.com/f1/news/us-gp-fact-sheet/1926196/) reports a 14 m average. All four road courses use the 46 ft estimate away from the shared 50 ft straight. The infield widths, tapers, fillet radii and historic hairpin placement are approximations.

All widths here and at Daytona are horizontal distances between road edges, excluding kerbs and aprons. The across-slope distance is longer on a bank. For example, 12.192 m in plan spans 14.22 m of pavement at 31°. The reference specifications do not establish which measurement convention was used.

Route references include the [INDYCAR road course guide](https://www.indycar.com/news/2023/05/05-09-setup-gmrgp), [IMS Formula One history](https://www.indianapolismotorspeedway.com/history/formula-one), [2012 sports car race](https://www.indianapolismotorspeedway.com/news-multimedia/news/2012/07/27/bourdais-popow-team-to-win-inaugural-brickyard-grand-prix) and [SCCA Runoffs configuration](https://www.scca.com/indianapolis-scca-runoffs-course-layout-revealed/).

## Daytona International Speedway

All three routes run counterclockwise. The common start line lies at the crest of the tri-oval in plan. Pit entry is 245 m before that line and exit is 253 m after it. The pit centreline measures 487.7 m.

| Route | Event miles | Plan metres | Delta metres | Route choice |
|---|---:|---:|---:|---|
| Speedway | 2.500 | 4,027.19 | +3.83 | Stay on the oval |
| Sports Car | 3.560 | 5,762.17 | +32.91 | Infield, International and West Horseshoes, backstretch chicane |
| NASCAR Road 2021 | 3.610 | 5,773.19 | −36.54 | Sports car route plus the front chicane after oval Turn 4 |

The [speedway specifications](https://www.daytonainternationalspeedway.com/wp-content/uploads/sites/1003/2021/03/05/2020_DIS_Media_Guide.pdf#page=41) inform the 12.192 m pavement, 304.8 m requested end radii, 31° banks and 18° start. The Speedway backstretch midpoint uses a provisional 2°. The infield is flat. The road courses use widths within the guide’s 30–50 ft range. Both use a 14 m first turn opening to 15 m, 15 m International Horseshoe and 14.5 m West Horseshoe. The narrower approach and broader exit at Turn 6 follow the [SportsCar driving notes](https://sportscar.racer.com/sportscar/20150701/ID7TQ63AIMEU256IW525ACNVSE.pdf#page=36). These corner widths are gameplay choices. The back chicane stays at 10.8 m and the NASCAR front chicane at 11 m. A watercourse represents the long shape of Lake Lloyd.

The [IMSA course map](https://www.imsa.com/wp-content/uploads/sites/32/2026/01/07/Daytona-Roar-2026-Track-Map.pdf) and [NASCAR turn guide](https://www.nascar.com/news-media/2020/08/12/daytona-road-course-turn-by-turn-analysis/) identify the two chicanes. The front chicane adds 11.02 m in this reconstruction. The published distances differ by 80.47 m. The cause remains unresolved. The routes share an infield and banking geometry, so stretching the entire NASCAR route would separate common landmarks. The editor counts individual fitted bends, including the tri-oval sweep and several parts of each horseshoe, so its counts differ from event turn numbers.

## Editing a route

The saved `speedway` field identifies the source route. Editing the name or moving the infield preserves the opposite layout, closed gates and period kerb choice. The actual gate positions still follow clearance around the edited course and pit lane. Moving the whole circuit away from the venue also leaves its old junctions behind.

| Venue | IDs in table order |
|---|---|
| Indianapolis | `indyOval`, `indyGrandPrix`, `indyUsGp`, `indySportsCar`, `indyRunoffs` |
| Daytona | `daytonaOval`, `daytonaSportsCar`, `daytonaNascar2021` |

The Runoffs years share a single geometry. Only the layouts in the tables are in scope. Opening an earlier 0.7 preview without an ID infers the route once from the remaining control points. A heavily edited old preview may have lost the identifying corners. The next save records the inferred route.

### Map credit and limits

Location checks used [Indianapolis](https://www.openstreetmap.org/#map=16/39.795/-86.235) and [Daytona](https://www.openstreetmap.org/#map=16/29.18553/-81.0695) map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), available under the [Open Database License](https://opendatacommons.org/licenses/odbl/1-0/). The layouts are game approximations. Pit access, drainage, kerb profiles, elevation and protective barriers still require independent driving and visual checks. No survey accuracy is claimed.
