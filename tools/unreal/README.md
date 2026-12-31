# TrackLab candidate assets

[The CC0 inventory](asset-intake.json) records 54 files (237,371,249 bytes), their creators, sources and SHA-256 digests. These are review copies. The player, builds and CI do not require them.

Run from the repository root with Python 3.10 or newer. Use `python3` on macOS and `python` on Windows.

```sh
python3 -B tools/unreal/asset-intake.py
python3 -B tools/unreal/asset-intake.py --fetch
```

Both commands skip the rejected Spectral GT RS. This leaves 53 active entries from the 54-file intake. The first command verifies existing files offline. The second retrieves only missing files from the listed HTTPS sources. It rejects redirects, limits each response to the expected size plus one byte (128 MiB maximum file size), and checks length and SHA-256 before creating a file. It leaves mismatches untouched and returns a nonzero exit code for incomplete verification. If a publisher changes a file, review the new source and licence before updating the inventory.

- `.tools/asset-intake/` contains the environment, water, vehicle, sound and ambience candidates. Kenney Input Prompts stays zipped. Its publisher issues a temporary link at download time.
- `.tools/polyhaven-review/` holds the diffuse, DirectX normal and packed ARM maps for [Asphalt 01](https://polyhaven.com/a/asphalt_01) and [Grass Ground](https://polyhaven.com/a/grass_ground). Both directories are ignored by Git.
- The [CC0 dedication](https://creativecommons.org/publicdomain/zero/1.0/) covers the selected assets. Review branding and incidental content separately. The Ogg and MP3 files are compressed audition copies. Check the original masters before production use.

Keep the source and credit trail in the [asset audit](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/346). No extraction, import or Unreal conversion occurs here.
