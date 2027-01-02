# TrackLab driving preview credits

Copyright (c) 2026 KodeFoxx Projects

TrackLab's own software is distributed under the MIT License. See the accompanying `LICENSE` for the permission notice and warranty disclaimer. The engine, geographic data, fonts and other third-party content retain their respective terms.

The TrackLab team created the startup illustration, racing meshes, damage studies, pit crew and tools, pit buildings, barriers, wildlife, track shaders and particle effects. The driving preview synthesizes engine, shift, tyre, road, spray, collision and pit service sounds in real time.

The exterior GT idle blends a short loop from Joseph Sardin’s [AC Cobra Engine](https://bigsoundbank.com/ac-cobra-engine-s0534.html), [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). TrackLab trimmed the recording, removed the DC offset, crossfaded the loop and encoded it as mono Vorbis. Its pitch and level follow the car.

The Workshop and selectors use four effects from Kenney’s [Interface Sounds 1.0](https://kenney.nl/assets/interface-sounds), released under [CC0 1.0](https://creativecommons.org/publicdomain/zero/1.0/). TrackLab trimmed, pitched down, levelled and faded click_005 for focus, switch_004 for selection, switch_006 for Back and confirmation_001 for successful actions. The game decodes these 32 kHz mono Vorbis clips locally.

TrackLab wrote the three flatbed radio calls and rendered them locally with Piper using [John](https://huggingface.co/rhasspy/piper-voices/blob/58a8b9408e89ae616f72cdef2df05ebce43aa58d/en/en_US/john/medium/MODEL_CARD), a [public-domain voice by Bryce Beattie](https://brycebeattie.com/files/tts/). The team trimmed, levelled and resampled the recordings to 16 kHz mono. The player includes the stop advice from the Pit bank and the dispatch and loading confirmations from the Impact bank. No voice model or speech synthesis software ships with the game.

Optional sponsor labels use typeset text on the vehicle. Vehicle, circuit and selectable sponsor names identify the subjects represented. Their respective owners retain rights to their names and marks. This independent simulation has no official affiliation or endorsement.

## Engine

TrackLab uses Unreal® Engine. Unreal® is a trademark or registered trademark of Epic Games, Inc. in the United States of America and elsewhere.

Unreal® Engine, Copyright 1998 – 2027, Epic Games, Inc. All rights reserved.

The [Unreal Engine End User License Agreement](https://www.unrealengine.com/eula/unreal) governs Epic's technology. See also [Epic's release guidance](https://www.unrealengine.com/release).

## Windows runtime

The Licenses folder includes the upstream notices for [Draco 1.5.6](https://github.com/google/draco/blob/1.5.6/LICENSE), [OpenJPH 0.24.5](https://github.com/aous72/OpenJPH/blob/0.24.5/LICENSE) and [minizip-ng](https://github.com/zlib-ng/minizip-ng/blob/4.0.10/LICENSE). The installed minizip-ng patch version is unknown. Its 4.0.0 and 4.0.10 licence files are identical.

See `NOTICES.txt` and `Licenses/Runtime.txt` for component notices. They cover the engine's bundled libraries and dependencies, including Xiph.Org Ogg and Vorbis, oneTBB, MsQuic, ONNX Runtime, DirectML and the DirectX 12 Agility SDK. The archive also includes Microsoft Visual C++ redistributables, XAudio2, DbgHelp and [NVIDIA Nsight Aftermath](https://developer.nvidia.com/nsight-aftermath). These components retain their own licences. Their presence does not imply a particular feature is active.

This software is based in part on the work of the Independent JPEG Group.

This product includes software developed by the OpenSSL Project for use in the OpenSSL Toolkit (http://www.openssl.org/). This product includes cryptographic software written by Eric Young (eay@cryptsoft.com). This product includes software written by Tim Hudson (tjh@cryptsoft.com).

## Circuit gallery, Brands Hatch and Donington Park

TrackLab rendered the gallery images in its original circuit editor. The outlines show the fitted routes. Brands Hatch Indy and GP can be driven in this preview. The Workshop can open copies of Donington National and GP.

Map data © [OpenStreetMap contributors](https://www.openstreetmap.org/copyright). The fitted and resampled circuit coordinates are available under the [Open Database Licence 1.0](https://opendatacommons.org/licenses/odbl/1-0/). The accompanying `brands-hatch.json` contains both Brands Hatch driving layouts. `british-outlines.json` contains the exact gallery outlines and original control points (x, y, bend radius, local elevation) for those two routes and both Donington Park routes. Coordinates are local metres east and south from 51.36032° N, 0.26032° E at Brands Hatch and 52.82971° N, 1.37867° W at Donington Park.

Elevation samples come from the Environment Agency's 2022 LIDAR Composite Digital Terrain Model, 1 m, tiles TQ5560 (Brands Hatch) and SK4025 (Donington Park), available from the [Defra survey portal](https://environment.data.gov.uk/survey). TrackLab converted heights to a local datum and interpolated them along the fitted road.

© Environment Agency copyright and/or database right 2022. All rights reserved. Licensed under the [Open Government Licence v3.0](https://www.nationalarchives.gov.uk/doc/open-government-licence/version/3/).

## Environment

The following seven assets are available from [Poly Haven](https://polyhaven.com/license) under [CC0 1.0 Universal](https://creativecommons.org/publicdomain/zero/1.0/).

| Asset | Artists | Use in the preview |
| --- | --- | --- |
| [Asphalt 01](https://polyhaven.com/a/asphalt_01) | Dario Barresi and Charlotte Baglioni | Road material with procedural rubber, seams and wetness |
| [Grass Ground](https://polyhaven.com/a/grass_ground) | Charlotte Baglioni | Verge material with colour variation and mowing bands |
| [Zwartkops Curve Afternoon](https://polyhaven.com/a/zwartkops_curve_afternoon) | Dimitrios Savva and Jarod Guest | Clear sky and environment lighting |
| [Farmland Overcast](https://polyhaven.com/a/farmland_overcast) | Grzegorz Wronkowski | Overcast lighting and reflections |
| [Tree Small 02](https://polyhaven.com/a/tree_small_02) | Rico Cilliers | Reduced trunk and branches with foliage cards sampled from the leaf atlas |
| [Grass Medium 01](https://polyhaven.com/a/grass_medium_01) | Rob Tuytel and Rico Cilliers | Grass clumps with packed opacity masks |
| [Rock Moss Set 01](https://polyhaven.com/a/rock_moss_set_01) | Kless Gyzen | Moss-covered rock meshes and materials |

## Lettering

The dashboard and gallery headings use the bundled [Barlow Condensed SemiBold Italic](https://github.com/jpt/barlow) font. TrackLab also converted its outlines into mesh lettering on vehicles, uniforms and pit signs. See `Licenses/Barlow-LICENSE.txt`. Copyright 2017 The Barlow Project Authors. [SIL Open Font License 1.1](https://openfontlicense.org/open-font-license-official-text/).

The loading screen, most interface labels and customizable race plates use Unreal's default Slate typeface. Slate includes additional weights and fallback fonts.

| Typeface | Copyright and licence |
| --- | --- |
| Roboto, including Regular, Bold and Black Italic | Font data copyright Google 2011. The engine's Roboto notice also credits Google 2012. [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| Droid Sans Fallback and [Droid Sans Mono](https://android.googlesource.com/platform/frameworks/base/+/refs/heads/main/data/fonts/Android.bp) | Digitized data copyright © 2006, Google Corporation. Copyright (c) 2005–2008, The Android Open Source Project. [Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0) |
| Noto Naskh Arabic UI | Copyright 2013 Google Inc. All Rights Reserved. [SIL Open Font License 1.1](https://openfontlicense.org/open-font-license-official-text/) |
| Noto Sans Thai | Copyright 2016 Google Inc. All Rights Reserved. [SIL Open Font License 1.1](https://openfontlicense.org/open-font-license-official-text/) |
