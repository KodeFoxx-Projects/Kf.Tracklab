# Fictional venue landmarks

The five infield designs are original geometry built from local game primitives. Their silhouettes follow each venue’s name and setting. They use no external meshes, photographs or textures.

| Venue | Flyover subject | Centre X, Z in metres | Height |
|---|---|---|---|
| Ardenne Park | Timber fire lookout with an open trestle and a wind-driven pennant | −215, −152 | 55 m |
| Porto Mare | Striped lighthouse overlooking a sheltered basin and two sailboats | −205, 43 | 52 m |
| Silver Basin | Two survey domes behind a reed-fringed lake | 40, −138 | 39 m |
| Highbank Oval | Parked observation wheel with 18 red and blue cabins | 113, −95 | 79 m |
| Meadow Club | Gambrel barn and corrugated grain silo | −152, 15 | 28 m |

The structures share the road mesh. The lookout flag joins the venue cloth batch. Water registers with the shared reflection pass, which remains off in economy mode. Camera targets, vegetation clearings and structures disappear together if the track, pits, terrain or a placed object makes a site unsuitable.

In the designer, open **Objects** and choose **Pond** (46 × 32 m) or **Lake** (152 × 94 m). Pick level ground away from the track. Use Q and R to turn the outline, M to move it, and Delete to remove it. Each shoreline follows its rotated footprint. The water surface stays level. Changing elevation beyond the bank tolerance hides the water until the site is suitable again.

## Verification

The isolated Godot 4.8 Compatibility renderer on macOS showed all five sites at 1280 × 800 from above and beside the nearest road. A placed tree suppressed each site. Removing it restored the landmark in economy mode. Silver Basin registered one water body by default and two after adding a pond. Placing a stand over the default lake suppressed it. On Highbank, a custom pond and lake stayed visible with the reflection pass disabled in economy mode. Windows GPU and frame pacing checks remain separate.
