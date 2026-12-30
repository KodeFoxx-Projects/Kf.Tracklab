# Snetterton elevation review

The [three layouts](https://www.snetterton.co.uk/about/circuit-layouts) in [Snetterton.cs](../Core/Snetterton.cs) share a local datum of **40 m above Ordnance Datum Newlyn**. Heights are rounded to 0.1 m. The existing corner positions, radii, road widths and pit routes remain in place. Extra handles along the straights control the vertical profile without adding numbered turns.

## What changed

| Landmark | Approximate height above Newlyn | Driving direction |
|---|---:|---|
| Senna low point → Riches | 40.1 → 43.5 m | Both long layouts climb out of the dip, passing the pits. |
| Riches → crest → Wilson entry | 43.5 → 44.8 → 43.6 m | The road falls again before the hairpin. |
| Wilson exit → crest → Palmer | 43.9 → 45.3 → 44.1 m | The 100 climbs the same crest from Palmer toward Firmans. |
| Palmer → Agostini | 44.1 → 45.7 m | The 100 runs downhill in reverse. |
| Bentley Straight → Brundle | 44.6 → 45.8 → 44.0 m | The 300 and 200 share the crest and descent. The access bridge remains separate scenery above the road. |
| Nelson → Bomb Hole → Coram → Murrays | 45.0 → 43.0 → 44.1 → 41.2 m | Bomb Hole is a local dip. Senna lies lower. |

## Source and alignment

The [Environment Agency 2022 composite terrain model](https://environment.data.gov.uk/dataset/13787b9a-26a4-4775-8523-806d13af58fc) supplies the heights. The 1 m raster covers both halves of the site in [TL9585](https://environment.data.gov.uk/tiles/collections/survey/lidar_composite_dtm/2022/1/TL9585) and [TM0085](https://environment.data.gov.uk/tiles/collections/survey/lidar_composite_dtm/2022/1/TM0085). © Environment Agency copyright and/or database right 2022. All rights reserved. Used under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).

For the comparison, join the [mapped raceway ways](https://www.openstreetmap.org/#map=16/52.464/0.945) by their endpoints, excluding the pit lane. The 200 takes the Wilson link and the 100 runs the infield backwards via Firmans. The map labels Wilson as Montreal. Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright), [ODbL 1.0](https://opendatacommons.org/licenses/odbl/1-0/). The map identified landmarks for sampling. The game retains its own plan.

1. Transform the mapped line into British National Grid (EPSG:27700) using the [OSTN15 grid](https://www.ordnancesurvey.co.uk/geodesy-positioning/coordinate-transformations/resources) via [PROJ](https://raw.githubusercontent.com/OSGeo/PROJ-data/master/uk_os/uk_os_README.txt). Treat the mapped longitude and latitude as approximate ETRS89 positions.
2. Match bends by name and sequence. For each landmark take the median of 15 bilinear terrain readings, at five stations 2.5 m apart centred on the landmark and at lateral offsets of −2, 0 and +2 m. Check intermediate crests and dips before fitting the editor's cubic height profile.
3. Compare the old and revised profiles every 5 m along the mapped line, scaling station distance separately between corresponding original landmarks. At each station use the median of the three lateral terrain readings. Remove each profile's median vertical offset before computing mean absolute error so the previous local datum does not bias the comparison.

## Results and limits

| Route | Game length | Mapped line | Stations | Mean absolute error before → after | Steepest descent / climb |
|---|---:|---:|---:|---:|---:|
| 300 | 4,783.9 m | 4,801.0 m | 961 | 0.971 → 0.159 m | −2.09% / +1.63% |
| 200 | 3,219.4 m | 3,202.0 m | 641 | 1.022 → 0.141 m | −2.09% / +1.63% |
| 100 | 1,576.2 m | 1,565.6 m | 314 | 0.473 → 0.169 m | −0.75% / +1.27% |

These are fit residuals against the same terrain used to select the heights. The agency reports 0.15 m vertical RMSE for the contributing surveys. Capture dates vary across the composite. The 95th percentile of the three lateral readings' spread was 0.12 m on each route. Line placement, the station mapping and smoothing add uncertainty. Individual residuals reached 0.77 m, particularly between Palmer and Agostini. The comparison does not establish road camber or kerb heights.

The isolated `--snetterton` racing check passed 96 dry and wet stints across eight classes, three layouts and their edited copies. Each stint covered two flying laps, service and rejoining. All 96 record keys reloaded independently. The 1,916 stations moved less than 1 mm in plan. All ten new height controls returned turn number zero. Rendered clearances and player feel require separate checks.
