# ATL-D06.1 / ATL-D06.2 · Biological tool growth

| Creature | Level | FBX | Triangles | Bones | Bind size X × Y × Z (m) | 2K atlases |
| --- | --- | --- | ---: | ---: | --- | --- |
| Kazıcı Yengeç | L1 | `Creature_DiggerCrab.fbx` | 14,704 | 33 | 0.447 × 0.535 × 0.264 | Base set |
| Güçlü Yengeç | L2 | `Creature_DiggerCrab_L2.fbx` | 17,368 | 33 | 0.525 × 0.636 × 0.314 | Base set |
| Dev Kazıcı | L3 | `Creature_DiggerCrab_L3.fbx` | 20,032 | 33 | 0.615 × 0.736 × 0.364 | Base set |
| Orta Kazıcı | L4 | `Creature_DiggerCrab_L4.fbx` | 26,488 | 41 | 0.975 × 1.069 × 0.436 | L4 set |
| Emici Salyangoz | L1 | `Creature_SuctionSnail.fbx` | 14,976 | 26 | 0.217 × 0.413 × 0.246 | Base set |
| Geniş Ağızlı | L2 | `Creature_SuctionSnail_L2.fbx` | 18,612 | 26 | 0.250 × 0.478 × 0.305 | L2 set |
| Büyük Emici | L3 | `Creature_SuctionSnail_L3.fbx` | 21,436 | 26 | 0.295 × 0.536 × 0.359 | L3 set |
| Orta Emici | L4 | `Creature_SuctionSnail_L4.fbx` | 27,948 | 31 | 0.467 × 0.807 × 0.495 | L4 set |

Sizes are full mesh extents in Blender local axes, including extended claws and feelers. The crab's carapace measures 0.299, 0.350, 0.390 and 0.594 m wide. Bone counts include the three D06.0.1 sockets on each rig. Each level has one material.

- **Crab L1** preserves the approved shell, face, claws and articulation.
- **Crab L2** has a raised rim, two rounded front spines, thicker legs and a wider stance. From the wrist, the large and small pincers grow 1.25× and 1.15× in length.
- **Crab L3** adds three overlapping shell bands, a low back crest and four rounded spines. The heavy scoop is deeper and the cutting edge has more rounded teeth. Pincer lengths are 1.50× and 1.30×.
- **Crab L4** has a broad, cupped shovel with a thicker hinge and darker worn ends, a stockier pick claw, a full armoured rim, a back crest and six rounded studs. Six legs have broad sand pads for the walking cycle. The rear pair fold behind them and paddle during `Swim`.
- **Snail L1** preserves the original shell, continuous foot and mouth.
- **Snail L2** adds half a whorl, raised shell growth lines, a broader foot and one frill row behind the wider lip.
- **Snail L3** adds a full whorl, a taller spire and a knobbled spiral ridge. The mouth flares into a trumpet with two frill rows and a fuller throat. Both grown mouths compress to a narrow seam at `SuckStop` frame 12.
- **Snail L4** adds 1½ whorls over L1, a raised spiral ridge with rounded knobs, a wide intake with two staggered frills and a raised inner ring, and a broader sole with a wavy skirt. Five foot bones drive the glide. The mouth closes at `SuckStop` frame 12.

Each creature uses three 2048 × 2048 atlases. BaseColor is sRGB, Normal is tangent space (+Y), and Roughness is linear grayscale. The Blender sources pack the same PNGs that ship next to each FBX. The normal maps are generated from painted height fields. The snail shell uses measured arc length along the coil for U and measured distance around each whorl for V. Spot scale follows the changing whorl circumference.

The crab shares the base atlases across L1–L3. Its L4 atlases contain worn claw tips and a new UV chart for the foot pads. The snail recalculates its arc-length UVs for each longer coil and uses the corresponding `_L2_`, `_L3_` or `_L4_` atlas filenames. Blender sources have relative `//textures/` paths.

The quad lofts have closed surface components and padded UV charts. Skin weights blend over the joints with up to four influences per vertex. Both crab pincers have a shaped wrist, a rounded palm that grows into the fixed finger, and a hinged dactyl. The large pincer cups inward between the rounded teeth. The crab has two bones per leg through L3, and L4 adds a pad bone to each existing leg. The snail's frilled foot, neck, lips, and throat share one continuous mesh surface driven by four spine bones, eight lip controls, a throat bone and the L4 foot controls. Both creatures have colored eye sockets and upper lids that rotate around fixed eyeballs during a blink.

## Clips

All ranges are inclusive at 30 fps. Blender frame 1 corresponds to time 0 in each FBX take. Set Loop Time on the loop clips during Unity import.

| Creature | Action | Frames | Playback | Timing |
| --- | --- | --- | --- | --- |
| Crab | Idle | 1–121 | Loop | Blink at frame 58 |
| Crab | DigStrike | 1–29 | Once | Open 7, **sand contact 12** (0.367 s, 39%), close 15, lift 22 |
| Crab | DigHold | 1–21 | Loop | **Sand contact 9** (0.267 s, 40%), close 11, lift 15 |
| Crab | Equip | 1–17 | Once | |
| Crab L4 | Walk | 1–31 | Loop | 1.00 s sideways scuttle. Tripod A (R1, L2, R3) contacts on 1–18 and 31. Tripod B (L1, R2, L3) contacts on 1–3 and 16–31. |
| Crab L4 | Swim | 1–37 | Loop | 1.20 s tucked paddle. |
| Snail | Idle | 1–133 | Loop | Blink at frame 62 |
| Snail | SuckStart | 1–19 | Once | Mouth fully opens at frame 14 (0.433 s) |
| Snail | SuckLoop | 1–37 | Loop | Pulse peaks at frames 6 and 24 (0.167 s and 0.767 s) |
| Snail | SuckStop | 1–21 | Once | Lips close at frame 12 |
| Snail | Equip | 1–20 | Once | |
| Snail L4 | Walk | 1–49 | Loop | 1.60 s glide. The sole stays in contact on 1–49 as the skirt wave travels from tail to front. |
| Snail L4 | Swim | 1–43 | Loop | 1.40 s tucked foot and body undulation. |

L4 `Walk` and `Swim` are authored in place. Return uses `Walk`. The contact plane is Blender Z = 0, which exports as Y = 0. The existing work clips retain their frame ranges and contact beats. L4 is deployed in the world. The equipped representation uses L3.

## Export and review

FBX 7.4 contains the skinned mesh, one material, and separate animation takes, sampled every frame. The exporter uses −Z Forward, Y Up, applied unit scale, global scale 1, tangent export, and no leaf bones. Mesh and rig object transforms are identity at authoring time. Axis conversion uses the normal rig exporter path with Blender's experimental Apply Transform option disabled. The `Grip` bone stays at the origin throughout each clip. FBX takes carry the rig name as a prefix to the action name.

Export folders are `Assets/Atlantis/Content/Creatures/Crab` and `Assets/Atlantis/Content/Creatures/Snail`. For URP, use BaseColor as sRGB and Normal as a Normal Map. If the material uses a smoothness channel, use `1 - Roughness`. Unity needs to generate the import metadata and verify the +Z facing direction, scale, and grip placement with the view model.

L4 bind-pose socket heads use Blender local X, Y, Z in metres.

| Model | Grip | Grip_L | Grip_R | Tool tip |
| --- | --- | --- | --- | --- |
| Crab | (0, 0, 0) | (−0.112195, −0.059160, 0.114840) | (0.112195, −0.059160, 0.114840) | `ClawTip` (0.301742, 0.826953, 0.113827) |
| Snail | (0, 0, 0) | (−0.109170, −0.061200, 0.066600) | (0.109170, −0.061200, 0.066600) | `MouthTip` (0, 0.401400, 0.158400) |

## Unity setup for L1–L3

| Creature | L1 | L2 | L3 |
| --- | ---: | ---: | ---: |
| Kazıcı Yengeç | Starter | 2000 | 3000 |
| Emici Salyangoz | 500 | 1500 | 2500 |

1. Run **Atlantis → Setup Creature Tools** in Edit Mode. It imports the six rigs and builds `Tool_Crab`, `Tool_Snail` and their `_L2` and `_L3` prefabs. Crab levels share the base material. Snail levels use their own atlases.
2. Run **Atlantis → Setup Creature Growth** to link the three prefabs for each species and apply the prices above. An existing growth definition retains its other tuning and icons.
3. Run **Atlantis → Bake Equipment Icons** with an active URP renderer. Each species uses one framing for its three levels. The bake updates the shop comparison, equipment wheel and HUD icons.

The existing Coral Gardens and Equipment Playground scenes resolve the grown prefabs from the shared growth data at runtime. To regenerate the starter tool placements, use **Atlantis → Build Prototype_CoralGardens Scene** or **Atlantis → Build Equipment_Playground Scene**.

The FBX geometry provides the permanent size at every level. The runtime applies the same hold scale within each species. On purchase, a 0.72-second pulse starts at the previous model's approximate span, overshoots slightly and returns to the new model's authored size. The model stays attached to the shared first-person and body grip rig through the change. The ring and chime play once when the upgraded creature next appears in the player's hands. Several purchases for one creature before it appears produce one transition to the latest level.

`Renders/` has the original D06.0 Cycles stills. The L1–L3 review in `Renders/Growth/` has 18 stills at 1024 × 1024. Each creature has labelled front, three-quarter and side lineups at a common scale, plus three grip-side `FirstPerson` stills and three action stills. Crab `Dig_Contact` uses `DigStrike` frame 12 and snail `Suck_Open` uses `SuckStart` frame 14. The crab's lifted sediment belongs to the Blender review scene.

The L4 review adds 11 studio stills at the same resolution. Both species have `Growth_Lineup_L1-L4` front, three-quarter and side views. The crab's `Walk_a` and `Walk_b` use frames 9 and 24, and `Dig_Contact` uses frame 12. The snail's `Glide` uses `Walk` frame 13 and `Suck_Open` uses `SuckStart` frame 14.

The L1 rebuild was exported to a scratch destination. The FBX mesh, UV, skin and bone data matched the shipped files. Animation records matched by take, bone and channel after resolving FBX IDs. All six 2K texture hashes matched. FBX timestamp, object IDs, animation record order and the scratch export paths can change the file bytes. These checks use Blender and the FBX exporter.

## Rebuild from the Unity project root

```powershell
$atlantisBlender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 2 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 3 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 2 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 3 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --growth-renders
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --growth-renders
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 4 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 4 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 4 --growth-renders
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 4 --growth-renders
```

`--level 1` is the default and rebuilds the original filenames. Use `--no-render` for asset export alone. Removing it on a level 2–4 build also renders that level's stills. `--growth-renders` reads the saved Blender sources and regenerates the L1–L3 review set. With `--level 4`, it reads all four sources and writes the L1–L4 lineups and L4 stills. The scripts use Blender 5.3.0 and select OptiX for Cycles when available.
