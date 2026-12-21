# Trackside flags

| Venue | What to look for |
|---|---|
| Antwerp GP, Historic and Docks | The city flag above Het Steen. Local, Belgian and Flemish flags along the historic façades and pit deck. City Hall retains its international row. |
| Circuit Zolder | The Heusden-Zolder oak leaf, Belgian tricolour and Flemish lion repeat above the garages. The hospitality tower flies Belgium’s colours. |
| Heathrow GP, Club and Runway | Union Flags and St George’s crosses alternate over the pit deck. The windsocks share their direction. |

The [Antwerp municipal flag description](https://www.crwflags.com/fotw/flags/be-vanan.html) gives three horizontal red, white and red bands in proportions of 1, 3 and 1. The [Heusden-Zolder design](https://nl.wikipedia.org/wiki/Vlag_van_Heusden-Zolder) places an upright green oak leaf with two acorns on yellow. [Flanders’ official protocol](https://www.vlaanderen.be/intern/hulp-bij-je-werk/protocol/vlaggen) and the [Flemish Parliament](https://www.vlaamsparlement.be/nl/parlementair-werk/dossiers/dossiers/vlaamse-symbolen) describe a black rampant lion with a red tongue and claws on yellow.

The game reuses its national flag palette, including [Belgium’s black, yellow and red](https://www.monarchie.be/de/node/14166). British flags use the [Flag Institute’s land proportions](https://www.flaginstitute.org/pdfs/Flying_Flags_in_the_United_Kingdom.pdf#page=18) and the [Union Flag’s offset diagonals](https://flaginstitute.org/uk-flags/union-flag-specification/).

These are original drawings for a racing camera. The regional artwork lives in `Scenery/VenueStandards.cs`. All cloth shares one mesh and atlas per scene. Wind drives a broad wave and smaller ripples at the loose edge. In calm air the fabric hangs motionless. Strong wind stretches it out along the direction of travel.

The isolated Godot 4.8 Compatibility check on macOS loaded all seven layouts above and inspected 1280 × 800 renders of each venue. Zolder held the same scene draw count in calm, breeze and strong wind from a fixed camera. Windows rendering remains a separate release check.
