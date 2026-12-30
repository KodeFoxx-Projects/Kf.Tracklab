# Built-in circuit previews

The 0.7 builds include 40 Godot textures in `Assets/CircuitCards`. The library groups them into 21 venues. Ford Lommel also has an untimed Test Ground card with a vehicle selector. Open Snetterton to choose the 300, 200 or 100. Each layout has its own image, timing line and lap records. Use **New layout** to edit a copy and reopen it alongside the originals.

Each filename is derived from the scene inputs in `PostcardCache.Key`. A renamed copy can reuse the same picture. A geometry edit or a missing resource uses the normal background renderer and the player's local cache. Private previews bypass both stores.

To refresh the set, run a rendered Godot build from the project directory with `-- --smoke --cards-probe --bake-postcards`. This creates an isolated profile, ignores bundled images and writes only the built-in layouts to `Builds/CircuitCards`. Use a clean output directory. Filter the engine log for `Stock card` to match each built-in layout to its generated PNG, including camera changes that leave the key unchanged. Review the 40 images, replace obsolete keys in `Assets/CircuitCards`, import with Godot and commit the PNG files and their import metadata. Keep personal cache folders outside the repository.

Run `-- --smoke --cards-probe` without the bake flag on the exported game. A fresh profile should show 40 bundled layouts with no initial generation. The rendered check then exercises a custom track, a geometry edit, a memory eviction with disk reuse and a simulated missing resource. The headless check verifies resource availability and menu navigation. Run `-- --smoke --layouts-probe` to open, copy, edit and reload each Snetterton layout with simulated mouse input.
