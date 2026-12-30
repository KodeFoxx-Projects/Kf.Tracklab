# Belgian circuit elevations

Spa-Francorchamps and Circuit Zolder use LiDAR terrain heights at recognisable landmarks. Their plan lengths, corner radii, pit entries and scenery positions stay the same. The largest change at Spa is a lower start to the Kemmel climb. At Zolder the descent after the first crest now drops 7.75 m to the next control.

![Original and revised heights compared with 21 intermediate LiDAR samples at Spa and 17 at Zolder](media/belgian-elevations.svg)

| Circuit | Plan length | Relief before → after | Steepest descent → revised | Steepest climb → revised | Mean absolute error before → after | Largest error before → after |
|---|---:|---:|---:|---:|---:|---:|
| Spa-Francorchamps | 7,003.7 m | 97 → 101.5 m | −7.71 → −8.99% | 13.91 → 12.74% | 3.89 → 0.80 m | 8.25 → 3.32 m |
| Circuit Zolder | 4,011.3 m | 13.5 → 10.5 m | −6.05 → −7.08% | 4.21 → 4.12% | 2.18 → 0.69 m | 5.73 → 2.36 m |

## How to read the measurements

We matched each editable apex or crest to the pavement by eye on regional orthophotos. A single rotation, translation and uniform scale left horizontal root mean square discrepancies of about 28 m at Spa and 36 m at Zolder. Both exceed the road width, so we used individual landmark matches. The race line can still diverge from the photographed course between landmarks.

The [profiles](../Core/Examples.cs) round relative heights to 0.5 m at Spa and 0.25 m at Zolder. The first two controls share a level pit straight at each circuit. This removes a real gradient, particularly on the approach to La Source. The same smooth interpolation between controls applies to both profiles. No bridge deck was set from bare earth.

For each check, we selected a separate pavement point between two landmarks, divided its straight-line distance from the preceding landmark by the sum of its distances to both landmarks, and used that fraction of the corresponding in-game segment. We compared `Geometry.HeightAt` with the terrain height minus the local reference. The checks cover segments 2–22 at Spa and 1–17 at Zolder, counting from zero. The figures describe the sampled stretches. They exclude the flat pit segment and do not establish survey accuracy, road camber or current resurfacing.

## Data and reproduction

- **Spa-Francorchamps.** Service public de Wallonie (SPW), [Relief de la Wallonie – Modèle Numérique de Terrain (MNT) 2021–2022, updated 2024-01-23](https://geodata.wallonie.be/id/a004e570-99d6-4fe5-b83d-49b774409278), [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Use [SPW orthophotos](https://geoservices.wallonie.be/arcgis/rest/services/IMAGERIE/ORTHO_LAST/MapServer) and the [0.5 m terrain service](https://geoservices.wallonie.be/arcgis/rest/services/RELIEF/WALLONIE_MNT_2021_2022/MapServer) in Lambert 2008 (EPSG 3812). Read the point value from layer 0 and subtract 367 m [DNG](https://geoportail.wallonie.be/lidar).
- **Circuit Zolder.** Bron: Digitaal Vlaanderen, [Digitaal Hoogtemodel Vlaanderen II, DTM, raster, 1 m, 2013–2015](https://metadata.vlaanderen.be/srv/api/records/f52b1a13-86bc-4b64-8256-88cc0d1a8735), [Modellicentie voor gratis hergebruik v1.0](https://data.vlaanderen.be/id/licentie/modellicentie-gratis-hergebruik/v1.0). Use [winter orthophotos](https://geo.api.vlaanderen.be/OMWRGBMRVL/wms?service=WMS&request=GetCapabilities) and [DHMVII_DTM_1m](https://geo.api.vlaanderen.be/DHMV/wcs?service=WCS&request=GetCapabilities) in Lambert 72 (EPSG 31370). Take the median of the central 5 × 5 cells and subtract 31 m TAW. The old flight and later changes to the chicanes add uncertainty.

The following pairs are metre offsets **east and south** of each upper-left reference. The first row of each pair follows the control order in the code. The second follows the check order above. The closing segment returns to control zero.

```text
Spa    (763010 E, 627540 N)
532.5,649.5 244.5,157.5 514.5,267 759,559.5 852,616.5 870,729 1036.5,990 1278,1776 1203,1846.5 1246.5,1972.5 928.5,2190 1035,1989 907.5,1485 699,1507.5 501,1896 352.5,1882.5 184.5,2094 15,1960.5 187.5,1647 483,1468.5 600,1197 501,909 468,646.5
645,436.5 810,582 862.5,672 960,858 1155,1378.5 1275,1815 1222.5,1906.5 1087.5,2116.5 969,2071.5 979.5,1737 804,1471.5 606,1713 427.5,1893 277.5,2013 70.5,2026.5 78,1767 349.5,1552.5 558,1336.5 552,1042.5 475.5,775.5 510,658.5

Zolder (211800 E, 187760 N)
722,683 236,1040 366,1331 167,1340 55,1060 525,710 535,672 613,532 674,366 629,204 657,174 636,119 753,40 911,147 1163,264 1099,324 1059,373 720,622
303,1155 262,1365 90,1220 260,900 528,690 574,611 657,451 655,285 642,189 649,148 684,68 838,78 1032,199 1132,303 1086,349 886,480 735,653
```

## Courses that retain their design

**Ford Lommel.** The [Ford track guide](https://www.fordlpg.ford.com/pages/lpgweb/tracks) and winter orthophotos confirm the wooded handling road, high-speed oval and circular dynamics area. The 4,200 m Handling route uses widened links and a designed 9 m profile. The 4,250 m High Speed route models the banks separately at 18°. The test ground spans about 83 pixels at 4 m per pixel, consistent with the 330 m driving pad. A 5 × 5 grid at 50 m intervals near its centre (216720 E, 209510 N in Lambert 72) measured 51.94 to 54.76 m TAW. The game keeps the pad level for repeatable braking and steering comparisons.

**Antwerp.** The GP, Historic and Docks routes share the south quay and pass Het Steen. Winter orthophotos show the Scheldt bank and the harbour basins, but these original courses link widened streets, squares and quays. Sampling the resulting curves would mix pavement, water and buildings. All three profiles stay level.

The game ships the adapted heights and [source credits](../Assets/Maps-LICENSE.txt). The photographs and elevation rasters remain outside the game.
