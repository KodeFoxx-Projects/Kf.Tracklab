# TrackLab 0.5 · Driver portrait

The [Blender source](../tools/blender/Driver/portrait.py) builds two adult heads, fitted jackets and suits. Each head has a crop, waves, tied hair or a bare scalp. The [portrait](../Scenery/DriverPortrait.cs) uses the profile colours for the eyes, skin, hair and suit. Chest fit changes the jacket surface independently of the driver's build.

![Four adult driver portraits with front and side views, followed by their full racing suits](media/05-driver-portrait.jpg)

Run `blender --background --factory-startup --python-exit-code 1 --python tools/blender/Driver/portrait.py` from the repository root. The model faces −Z in Godot. Height measures from the sole to the crown, excluding hair. The driver uses 32,064–43,168 source triangles before Godot selects its mesh detail.

## Windows x64 check

An isolated Godot 4.8 .NET scene checked all 648 combinations of adult model, build, chest fit, height, suit and hair. It verified the selected meshes, jacket fit, applied material tints and 1.64, 1.76 or 1.88 m crown height. Eight example looks supplied 48 full and close views from three angles.

Each timing pair used the same pose and camera on an RTX 4080 running OpenGL at 640 × 800 with 2× MSAA. Six warm-up draws preceded 31 synchronized draws. The table gives the median of eight draw-time medians. Each view used 25–28 calls.

| View | Mesh LOD threshold | Draw time | Submitted primitives |
|---|---:|---:|---:|
| Face | 0.7 px | 0.135 ms | 21,988–33,060 |
| Face | 2.5 px | 0.129 ms | 13,102–24,158 |
| Full figure | 0.7 px | 0.123 ms | 13,102–23,870 |
| Full figure | 2.5 px | 0.122 ms | 10,086–16,702 |

These are stationary model checks. The garage UI, in-car fit, player input and presentation time require separate testing.
