# Brands Hatch and Donington Park

The circuit library offers two editable layouts at each venue. Use **New layout** to keep an independent copy. The two routes share the opening section. The yellow crosses and blocks mark inactive pavement, which has no timing or lap credit.

| Route | Timing sheet length | MSV corners | Route choice |
|---|---:|---:|---|
| [Brands Hatch Indy](https://msvstatic.blob.core.windows.net/championship-results/Session-2678.pdf#page=2) | 1,944 m | 7 | Turn back through McLaren and Clearways. |
| [Brands Hatch GP](https://msvstatic.blob.core.windows.net/championship-results/Session-2658.pdf#page=2) | 3,916 m | 11 | Leave Surtees for Pilgrims Drop, Hawthorn and the woodland loop. |
| [Donington National](https://msvstatic.blob.core.windows.net/championship-results/Session-2657.pdf#page=2) | 3,185 m | 10 | Take the Roberts chicane to Wheatcroft Straight. |
| [Donington GP](https://msvstatic.blob.core.windows.net/documents/BSB%2024-10%20FINS%20FULL.pdf#page=9) | 4,003 m | 12 | Take Fogarty’s, the Melbourne hairpin and Goddards. |

The [Brands Hatch](https://www.brandshatch.co.uk/about/circuit-map) and [Donington Park](https://www.donington-park.co.uk/about/circuit-map) venue guides supply the corner counts. TrackLab can use several handles for one named bend. At Donington the venue guide gives 3.186 and 4.02 km. The fit targets the event documents above.

## Plan and scenery

The centreline fit uses connected raceway ways from [Brands Hatch](https://www.openstreetmap.org/#map=16/51.3571/0.2629) and [Donington Park](https://www.openstreetmap.org/#map=16/52.8311/-1.3742). The local axes point east and south in metres. The WGS84 origins are 51.36032° N, 0.26032° E and 52.82971° N, 1.37867° W respectively. The two layouts at each site were fitted together, adjusting the radii and positions of tangent arcs against the mapped nodes and the two lap lengths. The 12 m road width, pits, runoff and barriers are gameplay approximations. The engine builds them from the active course.

The [Brands Hatch aerial photographs](https://www.brandshatch.co.uk/about/gallery/aerial-view) and [grandstand guide](https://www.brandshatch.co.uk/grandstands) informed the wooded setting, the stands around Paddock Hill and the footbridge on the climb to Druids. The [Donington aerial photographs](https://www.donington-park.co.uk/about/gallery/aerials) informed the open infield, paddock and Hollywood stand. The three surviving arches of [Starkey’s Bridge](https://historicengland.org.uk/listing/the-list/list-entry/1101518) sit beside the modern road. The reference photographs remain on the owners’ sites.

The [Blender source](../tools/blender/BritishCircuits/landmarks.py) builds two original models. The rounded Brands race control tower sits at the east end of the generated garages, set back from the real building to keep the service lane clear. It uses 1,008 triangles with another 888 for window frames and rails at full detail. Starkey’s Bridge uses 666 triangles and another 756 for dressed stone at full detail. Both use the shared weather-aware scenery batch.

Rebuild with Blender 5.3 in a separate process from the repository root using `blender --background --factory-startup --python tools/blender/BritishCircuits/landmarks.py`. Reimport `Assets/TrackEdge/BritishCircuits.glb` in Godot.

## Elevation

The [Environment Agency 2022 composite terrain model](https://environment.data.gov.uk/dataset/13787b9a-26a4-4775-8523-806d13af58fc) supplies ground heights on a 1 m British National Grid (EPSG:27700) raster. The reference tiles are [TQ5560 at Brands Hatch](https://environment.data.gov.uk/tiles/collections/survey/lidar_composite_dtm/2022/1/TQ5560) and [SK4025 at Donington](https://environment.data.gov.uk/tiles/collections/survey/lidar_composite_dtm/2022/1/SK4025). The composite includes surveys made in different years.

Samples along the fitted racing surface include the dips at Paddock Hill and Pilgrims Drop and the descent through Craner Curves. Subtracting 114 m at Brands Hatch and 63 m at Donington sets each venue’s local datum. Elevation handles preserve crests and troughs between corners. The game interpolates between the handles, rounding their heights to 0.1 m. The models approximate the longitudinal road profile. Surrounding terrain, crossfall and kerbs remain procedural.

| Route | Model length | Plan RMS | Elevation RMS | Model relief |
|---|---:|---:|---:|---:|
| Brands Hatch Indy | 1,943.63 m | 0.93 m | 0.22 m | 23.6 m |
| Brands Hatch GP | 3,915.99 m | 0.76 m | 0.21 m | 35.0 m |
| Donington National | 3,184.93 m | 0.85 m | 0.23 m | 35.9 m |
| Donington GP | 4,002.89 m | 0.80 m | 0.22 m | 35.9 m |

Plan RMS measures lateral offsets of mapped nodes rounded to the nearest metre from the built centreline. Elevation RMS compares the interpolated road at matching plan distances against 404, 858, 702 and 889 terrain samples respectively. Both figures describe the fit to the source data. Neither establishes absolute survey accuracy.

© Environment Agency copyright and/or database right 2022. All rights reserved. Licensed under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).

## Map data

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright). The derived coordinate data are available under the [Open Database Licence 1.0](https://opendatacommons.org/licenses/odbl/1-0/) in the editable [Brands Hatch](../Core/BrandsHatch.cs), [Donington](../Core/Donington.cs) and [landmark](../Scenery/BritishCircuits.cs) sources. Each road control point gives east, south, bend radius and relative height in metres. The game requires no online map access.
