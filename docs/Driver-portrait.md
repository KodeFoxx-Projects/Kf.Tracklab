# TrackLab 0.5 · Driver portrait

In **Your driver**, choose a body, build, chest shape and height. On **Face**, choose Oval, Round or Defined, then try Crop, Waves, Tied, Shaved or Ponytail. The [Blender source](../tools/blender/Driver/portrait.py) shapes the skin, eyes, lids and eyebrows together. The [portrait](../Scenery/DriverPortrait.cs) and the helmet opening use the same face and colours. Long hair stays tucked away in the car. Older profiles keep their original hairstyle and start with the Oval face.

![Oval, Round and Defined faces on a woman and a man, with fixed lighting and colours within each row](media/05-driver-faces.png)

![Eight drivers with different builds, heights, hair and suits](media/05-driver-proportions.png)

![The same driver's suit in profile with Flat, Medium and Full selected](media/05-driver-fits.png)

In **Pit crew**, choose one of 14 people by their job and position. Change their build, fit, height, skin and hair colour. Save crew applies the roster independently of the driver. Each car supplies its own team colours.

Run `blender --background --factory-startup --python-exit-code 1 --python tools/blender/Driver/portrait.py` from the repository root. The model faces −Z in Godot. Height measures from the sole to the crown, excluding hair. The driver uses 37,024–50,848 source triangles before Godot selects its mesh detail.

## Windows x64 check

An isolated Godot 4.8 .NET scene checked all 2,430 combinations of adult model, face, build, chest fit, height, suit and hair. It verified the selected meshes, facial and jacket shapes, applied material tints and 1.64, 1.76 or 1.88 m crown height. Eight example looks supplied 48 full and close views from three angles.

Each timing pair used the same pose and camera on an RTX 4080 running OpenGL at 640 × 800 with 2× MSAA. Six warm-up draws preceded 31 synchronized draws. The table gives the median of eight draw-time medians. Each view used 25–28 calls.

| View | Mesh LOD threshold | Draw time | Submitted primitives |
|---|---:|---:|---:|
| Face | 0.7 px | 0.283 ms | 36,632–50,584 |
| Face | 2.5 px | 0.289 ms | 33,248–47,480 |
| Full figure | 0.7 px | 0.259 ms | 24,456–38,232 |
| Full figure | 2.5 px | 0.230 ms | 12,190–22,320 |

These stationary model checks ran under shared system load. The earlier face used fewer primitives and drew in 0.129–0.135 ms on the same machine. Run `-- --smoke --driver-look-probe` separately to check the garage, saved identity, controls, visor bounds, arm reach and steering poses on all eleven vehicles.
