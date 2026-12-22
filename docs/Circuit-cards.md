# Built-in circuit previews

The Windows and macOS exports include the 14 Godot textures in `Assets/CircuitCards`. Each filename is derived from the scene inputs in `PostcardCache.Key`. A renamed copy can reuse the same picture. A geometry edit or a missing resource uses the normal background renderer and the player's local cache. Private previews bypass both stores.

To refresh the set, run a rendered Godot build from the project directory with `-- --smoke --cards-probe --bake-postcards`. This creates an isolated profile, ignores bundled images and writes only the built-in layouts to `Builds/CircuitCards`. Use a clean output directory. Review the 14 images, replace obsolete keys in `Assets/CircuitCards`, import with Godot and commit the PNG files and their import metadata. Keep personal cache folders outside the repository.

Run `-- --smoke --cards-probe` without the bake flag on the exported game. A fresh profile should show 14 bundled layouts with no initial generation. The rendered check then exercises a custom track, a geometry edit, a memory eviction with disk reuse and a simulated missing resource. The headless check verifies resource availability and menu navigation.
