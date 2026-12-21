# Trackside flags

| Venue | What to look for |
|---|---|
| Antwerp GP, Historic and Docks | The red, white and red city flag above Het Steen. City, Belgian and Flemish flags along the historic façades and pit deck. In the centre of City Hall, five flags follow the entrance protocol. |
| Circuit Zolder | The Heusden-Zolder oak leaf, Belgian tricolour and Flemish lion repeat above the garages. The hospitality tower flies Belgium’s colours. |
| Heathrow GP, Club and Runway | Union Flags and St George’s crosses alternate over the pit deck. The windsocks share their direction. |

Facing City Hall from Grote Markt, read the [five central flags from left to right](https://tripbytrip.org/2024/07/21/which-flags-get-to-fly-at-antwerp-city-hall/). The [province of Antwerp](https://commons.wikimedia.org/wiki/File:Flag_of_Antwerp.svg) flies a multicolour check, followed by [Flanders](https://commons.wikimedia.org/wiki/File:Flag_of_Flanders.svg), Belgium, [Europe](https://commons.wikimedia.org/wiki/File:Flag_of_Europe.svg) and [the city of Antwerp](https://commons.wikimedia.org/wiki/File:Flag_of_Antwerp_%28City%29.svg). The [municipal design](https://www.crwflags.com/fotw/flags/be-vanan.html) has three horizontal bands in proportions of 1, 3 and 1. The provincial check appears only on that protocol row. Low power keeps the central five. Full detail adds a selection of international flags on either side.

The [Heusden-Zolder artwork by A. ter Hoek](https://commons.wikimedia.org/wiki/File:Heusden-Zolder_vlag.svg) shows an upright green oak leaf with two acorns on yellow. The [municipal flag proportions](https://nl.wikipedia.org/wiki/Vlag_van_Heusden-Zolder) are 2 to 3. [Flanders’ official protocol](https://www.vlaanderen.be/intern/hulp-bij-je-werk/protocol/vlaggen) and the [Flemish Parliament](https://www.vlaamsparlement.be/nl/parlementair-werk/dossiers/dossiers/vlaamse-symbolen) describe a black rampant lion with a red tongue and claws on yellow.

The game reuses its national flag palette, including [Belgium’s black, yellow and red](https://www.monarchie.be/de/node/14166). British flags use the [Flag Institute’s land proportions](https://www.flaginstitute.org/pdfs/Flying_Flags_in_the_United_Kingdom.pdf#page=18) and the [Union Flag’s offset diagonals](https://flaginstitute.org/uk-flags/union-flag-specification/).

The [five source SVGs](../Assets/Flags) and their [individual credits and licences](../Assets/Flags-LICENSE.txt) ship with TrackLab. Godot imports the SVGs as CPU images. [VenueStandards](../Scenery/VenueStandards.cs) prepares each design once as a 120 × 80 RGB row. All cloth shares one mesh, material and atlas per scene. Wind drives a broad wave and smaller ripples at the loose edge. In calm air the fabric hangs motionless. Strong wind stretches it out along the direction of travel.

An isolated Godot 4.8 check loaded the seven layouts in both normal and economy detail. It verified a single cloth mesh surface per scene, the same atlas after switching wind strengths, and the exact red (`#da121a`) and white bands across all 9,600 city flag pixels. Check the row order, flutter, colour and readability from the track on Windows.
