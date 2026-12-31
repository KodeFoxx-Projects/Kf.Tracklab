# Unreal vehicle review

The garage has **23 named models across eight classes**. This is a work list for [#325](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/325). Every Unreal model still needs evidence. The approved part of [#349](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/349) is the **indigo GT concept, image 2**, which sets the visual direction. The Spectral GT RS import was rejected. The concept does not add a 24th garage slot.

Use the GT to establish the finish of the wheel assembly, reflections and trim. Prove the complete [Fun Cup lap at Brands Hatch](Release-0.8.md#what-a-successful-lap-looks-like) before extending production to the grid. Aim for the 2025 Forza Horizon level of detail across original TrackLab designs, including older vehicles with simpler construction.

## Garage identities and inspection targets

Each ID combines the numeric [CarClass](../Racing/Vehicle.cs) and zero-based [showroom variant](../Editor/Showroom.cs), written here as `class/variant`. Row is the existing [Garage.ModelRow](../Storage/Garage.cs) paint lookup. Preserve both when the showroom tabs change order. The fourth column describes proposed work.

| ID | Row | Class and model | What must distinguish the model in motion and up close |
|---|---:|---|---|
| 0/0 | 0 | Formula · Vela F26 | Follow the halo, layered front wing, sidepod inlet and airbox in a moving reflection. Steer to full lock and trace the wishbones into their mounts. |
| 0/1 | 1 | Formula · Montier 79 | Shape the low screen, radiator opening, formed bonnet shoulders and individual intake trumpets. Check exhaust bends, heat tint and roll hoop behind the helmet. |
| 0/2 | 2 | Formula · Aster X1 | Carry the long nose into a curved canopy with a visible seal. Keep wing sweep, endplates and attachment points readable from trackside. |
| 1/0 | 3 | GT · Aldera GT | Check the coupé under a moving strip light. Resolve front corner curvature, slim pillars, wheel-arch lips, lamp depth and wing supports. |
| 1/1 | 4 | GT · Volante RS | Retain the squared fastback stance with radiused edges, recessed round lamps, separate grille slats, side pipes and rear louvres. |
| 1/2 | 5 | GT · Mirage LM | Run highlights over both prototype pods and the central scoop. Keep lamp banks clear of the skin and inspect the underside of the rear wing. |
| 2/0 | 6 | Truck · Kessel T8 | Show cab-over hinges, step treads, bumper corners and front tyre clearance under braking. Inspect cab movement relative to the frame. |
| 2/1 | 7 | Truck · Ironvale RT | Follow the long bonnet, brows and panel latches over the front axle. Check exhaust routing, mirror braces and the driver's forward sightline. |
| 2/2 | 8 | Truck · Boreal HX | Resolve the tall roof crown, fairing returns, windscreen seals and supports. Watch the roof silhouette and mirror vibration through a cambered bend. |
| 3/0 | 9 | Clio Cup · Renault Clio Cup | Rebuild hatch seams, short overhangs, cage and front wheel wells. Check the driven front shafts through combined steering and bump travel. |
| 4/0 | 10 | M2 CS · BMW M2 CS Racing | Check the coupé waistline, flared rear quarters, lamp optics and rear-drive hardware. Inspect disc and caliper clearance through the spokes. |
| 5/0 | 11 | Monster Truck · Ridgeback | Separate the pickup bed, roll bar and lamp brackets. Watch the rear tyres clear the bed at full articulation. |
| 5/1 | 12 | Monster Truck · Nightjar | Inspect the long panel wagon roof under moving light and the junction between the rear shell and cage. |
| 5/2 | 13 | Monster Truck · Breakwater | Shape the marine fastback's tapered shoulders and deck edges. Preserve its profile through a landing. |
| 5/3 | 14 | Monster Truck · Firewatch | Build the rescue cab's lamp optics, equipment doors, hinges and mounting brackets. Verify attachments after impact. |
| 5/4 | 15 | Monster Truck · Copperhead | Give the hot rod twin hollow stacks, heat shields and clamps. Check cab and pipe clearance during rebound. |
| 5/5 | 16 | Monster Truck · Icebreaker | Build overlapping armour with thickness, fasteners and recessed glazing. Reveal the supporting frame under torn panels. |
| 5/6 | 17 | Monster Truck · Sandcat | Expose the buggy cage, welded junctions, suspension and filtered intakes. Follow dust collection behind the front tyres. |
| 5/7 | 18 | Monster Truck · Thunderhead | Preserve the low aero coupé roof and flowing shoulders above the high chassis. Inspect canopy reflections during roll. |
| 5/8 | 19 | Monster Truck · Sawtooth | Inspect the forestry cab's protective rails, grille and roof mounts. Keep the driver's view through the guards usable. |
| 5/9 | 20 | Monster Truck · Wild Comet | Give the jet-tail shell distinct sculpted outlets, inner surfaces and bracing. Check the tail during rear steering and landing. |
| 6/0 | 21 | Stadium Truck · Apex Runner | Build the short race deck, long-travel suspension and left-seat cage. Follow a one-wheel landing from full droop through compression and rebound. |
| 7/0 | 22 | Fun Cup · Fun Cup 1.8 | Sweep a highlight across the domed roof, compound-curved glass and rounded wings. Check the mid-engine bay, cage, hatch fasteners and tyre compression down Paddock Hill Bend. |

## What to share

- **Materials and motion.** Share layered clearcoat, metal, glass and rubber shaders, the three editable paint channels, sponsor projection tools and [per-tyre wear and pickup](Unreal-Tyre-Wear.md). Fit UVs, seals, lamp optics and wear masks to each panel. Repaint one variant, change its sponsor, switch models and return. Confirm neighbouring paint rows remain unchanged in a disposable profile.
- **Running gear.** Reuse the [wheel generator](../tools/blender/gt_wheel.py) techniques for rounded shoulders, hollow rims, fixed calipers and rotating discs. Derive axle centres, offsets, tread, sidewalls and brake dimensions for each class. Compare wheelbase and contact positions to [Vehicle.For](../Racing/Vehicle.cs) before attaching the body. Explain any revision in the model record.
- **Chassis and cabs.** Consult the [Formula](../Scenery/OpenWheelModels.cs), [GT](../Scenery/GtModels.cs), [Cup](../Scenery/CupCars.cs), [truck](../tools/blender/Trucks/README.md) and [off-road](../Scenery/OffRoadModels.cs) sources. A shared monster chassis can carry ten individually fitted shells. Preserve the centre seat and rear steering. Give the Stadium Truck its own travel geometry and the road trucks their own cab mounts, frame rails and brake plumbing.
- **Impacts.** Share [collision and replay events](Unreal-Physics.md). Author each vehicle's load paths, beam sections, crush zones, wheel tethers where fitted and breakable joints. Remove a panel and inspect the exposed rails, seams and fasteners. Repeat an offset strike after a scrape and confirm damage, sound, steering pull and replay agree with recorded contacts.

## Evidence per ID

1. Record source and rights, owner, revision, scale, rig, wheel centres, material slots, damage surfaces, detail levels and replacement status in #325. Keep concept art, Blender renders, Unreal development captures and packaged player results separately labelled.
2. Match garage, cockpit, chase and TV views before and after each change. Hold camera, lens, time, weather and exposure fixed per pair. Repeat dry and wet at full and reduced detail. Include moving highlights, locked-wheel wear, impact and recovery. Reject floating tyres, faceted arcs, flickering decals, clipping and visible detail jumps.
3. For the #349 GT comparison, score body and silhouette, wheels and contact, materials, glass and interior, and lighting separately. Show a close-up for each deduction. An 8/10 stays provisional. Aim for at least 9.5/10 in game.
4. Attach redacted evidence at a fixed commit. Record Windows x64 DX12 and macOS Metal separately with GPU, output resolution, render scale, settings, triangles, draws, memory and median, p95 and p99 frame times. Follow the [rendering review](Rendering-review.md) and keep each benchmark under one minute. Track hands-on checks in [#330](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/330).

## Crash damage by class

These reports identify failure modes for [#335](https://github.com/KodeFoxx-Projects/Kf.Tracklab/issues/335). They give no measured break loads. The [C++ crush model](../Unreal/Source/TrackLab/CrashZone.h) tracks one axial load path. The [Blender GT study](../tools/blender/gt_impact.py) illustrates a fold and splitter separation. The following comparisons extend the [physics review](Unreal-Physics.md) and still need in-game evidence.

| Class | Reported incident | Proposed TrackLab comparison |
|---|---|---|
| GT3 | At [Spa in 2021, Klaus Bachler told Porsche](https://newsroom.porsche.com/en/2021/motorsports/porsche-24-hour-race-spa-francorchamps-belgium-25256.html) that light contact damaged the No. 54 car’s front splitter. The car continued running well. | At Antwerp, compare a low splitter strike with an offset barrier hit. Inspect the lip, mounts and rail separately. A damaged lip alone should leave steering intact. Record the first frame a mount releases. |
| Formula 1 | At [Singapore in 2025, Gabriel Bortoleto told Formula 1](https://www.formula1.com/en/latest/article/not-our-day-not-our-race-hulkenberg-and-bortoleto-lament-saubers-point-less.1uGvdYh64P45mNHDMXXHjP) that first-lap contact broke a front wing endplate and cost him time through the first stint. | Before the Heathrow wheel-loss test, clip just the Vela F26 endplate. Inspect the surviving wing and wishbones. Compare front axle load and steering angle with an intact run through the same bend at matched speed. |
| Fun Cup | The [BRSCC Silverstone National report](https://brscc.co.uk/tcr-uk-delights-as-brscc-and-co-rock-silverstone-national/) records two separate retirements after contact damaged the rear suspension of Team Olympian and UVio. | At Brands Hatch, compare a rear body rub with a direct rear-wheel hit. Measure rear toe, wheel travel and yaw on the next straight. Verify replay preserves any displaced mount after the body settles. |
| Monster truck | [Monster Jam’s 2026 World Finals freestyle report](https://www.monsterjam.com/en-us/news/dalton-widner-leads-freestyle-after-friday-action-at-monster-jam-world-finals/) records Tyler Menninga losing a wheel after his first jump. It does not identify which part failed. | Repeat the off-axis landing with Ridgeback’s own suspension. Compare full compression and rebound with wheel separation. Trace joint failure, detached mass and ground forces. A loose wheel must cease driving the chassis. |

## Damage coverage by model

These are authoring targets. The GT study and the Ironvale RT cab have [Blender part maps](../tools/blender/vehicle_damage.py). On an intact copy, map each mesh once to a corner or the centre. Declare empty groups for absent parts. A printed lamp belongs to the panel. A combined lamp uses one emitter mesh with separate material slots for the lens and light source. Keep a shared grille, splitter or rain light independent of either corner.

Compare four states from the same camera where applicable. Start intact, switch off one emitter group, remove the damaged housing with its emitters, then inspect the exposed mounting points after panel loss. Check the opposite lamp, reflections, wiring and surviving fasteners at each step. The Blender helper hides lost parts for inspection. Check their detached motion, collision and replay separately in Unreal.

| ID and model | Lighting and air openings | Inspect after local damage |
|---|---|---|
| 0/0 Vela F26 | No headlights or nose grille. Keep the rear rain light independent. | Wing endplate, flap tips, nose pins and exposed pushrod. |
| 0/1 Montier 79 | No headlights. Keep the front radiator opening and core distinct. | Bent nose lip, radiator supports and steering links. |
| 0/2 Aster X1 | No headlights or grille across the delta nose. | Swept wing tip, nose skin and twin tail pylons. Check canopy clearance. |
| 1/0 Aldera GT | LED blades and projectors, centre mesh, side ducts and separate rain light. | Bezel, gasket, duct lip, dive planes, bumper return and splitter mounts. |
| 1/1 Volante RS | Recessed round lamps and individual grille slats. | Lamp bucket, bent slats, fastback rear louvres and side pipe hangers. |
| 1/2 Mirage LM | Separate pod lamps and ducts. Keep the upper intake clear. | Pod skin, inner lamp mounts, floor edge and wing stays. |
| 2/0 Kessel T8 | Low cab lamps and cooling grille. | Cab hinge, corner step, bumper brackets and frame rail. |
| 2/1 Ironvale RT | Round lamps and plated radiator surround. | Bonnet latch, wheel brow, radiator stays and stack clamps. |
| 2/2 Boreal HX | Angled light strips and ram-air inlet. | Mirror arms, cab corner, fairing seams and spoiler supports. |
| 3/0 Renault Clio Cup | C-shaped lamps, lower intake and wraparound tail lamps. | Bumper tabs, hatch seam and front half-shaft clearance under lock. |
| 4/0 BMW M2 CS Racing | Paired light rings, projector cups and twin grille inserts. | Splitter corners, arch liner, rear quarter and rear hub alignment. |
| 5/0 Ridgeback | Twin rounds, upright grille bars and separate roll-bar lamps. | Bed corners, light brackets and rear-steer links at full droop. |
| 5/1 Nightjar | Twin rounds and horizontal slats. | Roof edge, wagon tail, rear shell clips and cage clearance. |
| 5/2 Breakwater | Slender corner lights and slatted nose. | Scalloped side rails and stern fins after a tail strike. |
| 5/3 Firewatch | Keep the amber roof bar independent of the front lamps. | Light mounts, shutter guides and rescue canopy clips. |
| 5/4 Copperhead | Round lamps and upright grille bars. | Blower cover, hot stack shields and clamps under rebound. |
| 5/5 Icebreaker | Recessed light strips and armoured intake. | Layered nose plates, retainers, rear slats and exposed frame. |
| 5/6 Sandcat | Corner strips and separate snorkel mouths. | Nose clips and snorkel brackets. Keep the braced cage visible. |
| 5/7 Thunderhead | Low lamp strips and horizontal inlet slats. | Buttress seams, canopy edge and full-width wing mounts. |
| 5/8 Sawtooth | Twin round lamps behind guards and upright grille bars. | Guard rail fasteners, cab protection and rack feet. |
| 5/9 Wild Comet | Nose strips and swept intake openings. | Separate cosmetic turbine cowls and split tail surfaces from the frame. |
| 6/0 Apex Runner | Inspect the actual race nose for decals or working lamps before assigning power. | Short deck, removable front clip, shock mounts and loaded steering arm. |
| 7/0 Fun Cup 1.8 | Round lamp buckets, narrow front intake and separate rear cooling grille. | Curved wing, hatch pins, rear wing stays and rear suspension pickups. |

### Ironvale RT panel inspection

Open a disposable copy of [Ironvale.blend](../tools/blender/Trucks/Ironvale.blend). In Edit Mode select all, then choose **Separate → By Loose Parts**. Return to Object Mode and update the view layer. The nose points along +Y. The four shells are the roof, bonnet and two front wheel brows. The bare kit has no lamps, so the helper rejects an electrical failure on it. Run the following in Blender with the [damage helper](../tools/blender/vehicle_damage.py) loaded.

```python
scene = bpy.context.scene
groups = ironvale_groups(scene)
print(apply_damage(scene, groups, "FL", detach=("panels",)))
```

The matched Windows study added temporary lamps, grille and running gear using [Ironvale’s runtime dimensions](../Scenery/TruckModels.cs), plus illustrative brackets and wiring. With `ironvale_groups(scene, optics=True)`, failing both left beams used one local material copy. Removing the two emitters, three housing pieces and left brow exposed the support and wiring. Both right beams stayed lit. The roof and bonnet remained visible.

The captures used Blender 5.3.1, Cycles GPU, 10 samples with denoising, 1440 × 900, a fixed 54 mm lens, AgX Medium High Contrast and Zwartkops pit lighting. Subdivision level 3 replaced the simplified export settings on the review copy only. The temporary assembly is absent from the source kit. These views establish part selection and visibility. Dynamic separation, forces, collision and replay still need Unreal tests.
