# Speedway modules

Run `blender --background --factory-startup --python tools/blender/Speedway/venues.py` from the repository root with Blender 5.3. Reimport `Assets/TrackEdge/Speedway.glb` in Godot. This script resets the Blender scene. Use a separate background process.

All six meshes are original TrackLab geometry with vertex colours. They contain no outside textures, logos or simulator data. Dimensions and sightlines are artistic approximations. The same contemporary buildings appear on the historic route variants.

| Module | Triangles | Use |
| --- | ---: | --- |
| Pagoda | 864 | Indianapolis race control behind the Yard of Bricks |
| Mullions | 1,260 | Full-detail glazing and entrance frames |
| Terrace | 534 | Three seating decks per block at Daytona |
| Club | 36 | Upper suites at the centre of the tri-oval |
| Balcony | 636 | Full-detail posts and glazing at those suites |
| Cabinet | 232 | Full-detail service tools behind selected garage bays |

The circuit batch reconstructs quads from UV0 and applies its existing weather and lighting. Keep local −Y facing the track, the four corner codes intact and each module under 1,024 quads. The rows have 1.6 m depth and 0.86 m rise to align with the audience in `Scenery/Terraces.cs`. The Pagoda flag uses the game's wind shader.

## Visual references

The [IMS staff guide](https://www.indianapolismotorspeedway.com/-/media/IMS/pdf/seasonalstaff/2022/2022-GaragePits.pdf?la=en#page=11) gives the 199 ft overall height including the flagpole. [INDYCAR's race control article](https://www.indycar.com/News/2018/05/05-26-INDYCAR-Race-Control-Kyle-Novak-Max-Papis-Arie-Luyendyk) places the nine-storey Pagoda at the start and finish.

The [Daytona venue map](https://www.daytonainternationalspeedway.com/maps/) and [Daytona Rising project](https://www.daytonainternationalspeedway.com/daytona-rising/) informed the curved seating, central suites and three concourse levels. [The structural engineer](https://www.walterpmoore.com/projects/daytona-rising) describes a 120 ft frontstretch grandstand.
