# ATL-D06.1 / ATL-D06.2 / ATL-D06.3 · Biological tool growth

| Creature | Level | FBX | Triangles | Bones | Bind size X × Y × Z (m) | 2K atlases |
| --- | --- | --- | ---: | ---: | --- | --- |
| Kazıcı Yengeç | L1 | `Creature_DiggerCrab.fbx` | 14,704 | 33 | 0.447 × 0.535 × 0.264 | Base set |
| Güçlü Yengeç | L2 | `Creature_DiggerCrab_L2.fbx` | 17,368 | 33 | 0.525 × 0.636 × 0.314 | Base set |
| Dev Kazıcı | L3 | `Creature_DiggerCrab_L3.fbx` | 20,032 | 33 | 0.615 × 0.736 × 0.364 | Base set |
| Orta Kazıcı | L4 | `Creature_DiggerCrab_L4.fbx` | 26,488 | 41 | 0.975 × 1.069 × 0.436 | L4 set |
| Kazıcı Yengeç | L5 | `Creature_DiggerCrab_L5.fbx` | 29,448 | 42 | 3.905 × 3.806 × 1.574 | L5 set |
| Emici Salyangoz | L1 | `Creature_SuctionSnail.fbx` | 14,976 | 26 | 0.217 × 0.413 × 0.246 | Base set |
| Geniş Ağızlı | L2 | `Creature_SuctionSnail_L2.fbx` | 18,612 | 26 | 0.250 × 0.478 × 0.305 | L2 set |
| Büyük Emici | L3 | `Creature_SuctionSnail_L3.fbx` | 21,436 | 26 | 0.295 × 0.536 × 0.359 | L3 set |
| Orta Emici | L4 | `Creature_SuctionSnail_L4.fbx` | 27,948 | 31 | 0.467 × 0.807 × 0.495 | L4 set |
| Emici Salyangoz | L5 | `Creature_SuctionSnail_L5.fbx` | 36,280 | 32 | 2.432 × 3.603 × 1.787 | L5 set |

Sizes are full mesh extents in Blender local axes, including extended claws and feelers. The crab's carapace measures 0.299, 0.350, 0.390 and 0.594 m wide at L1–L4. Bone counts include the two grip sockets and the tool-tip socket on each rig, plus the rider's `Seat` socket at L5. Each level has one material.

- **Crab L1** preserves the approved shell, face, claws and articulation.
- **Crab L2** has a raised rim, two rounded front spines, thicker legs and a wider stance. From the wrist, the large and small pincers grow 1.25× and 1.15× in length.
- **Crab L3** adds three overlapping shell bands, a low back crest and four rounded spines. The heavy scoop is deeper and the cutting edge has more rounded teeth. Pincer lengths are 1.50× and 1.30×.
- **Crab L4** has a broad, cupped shovel with a thicker hinge and darker worn ends, a stockier pick claw, a full armoured rim, a back crest and six rounded studs. Six legs have broad sand pads for the walking cycle. The rear pair fold behind them and paddle during `Swim`.
- **Crab L5** has a deeper rounded shovel with a thicker hinge, worn lip and a stronger second pincer. Both claws angle outward and the eyes stand higher above them. Five rounded armour bands surround a low saddle dish on the carapace. Thicker legs and wider sand pads support the scuttle.
- **Snail L1** preserves the original shell, continuous foot and mouth.
- **Snail L2** adds half a whorl, raised shell growth lines, a broader foot and one frill row behind the wider lip.
- **Snail L3** adds a full whorl, a taller spire and a knobbled spiral ridge. The mouth flares into a trumpet with two frill rows and a fuller throat. Both grown mouths compress to a narrow seam at `SuckStop` frame 12.
- **Snail L4** adds 1½ whorls over L1, a raised spiral ridge with rounded knobs, a wide intake with two staggered frills and a raised inner ring, and a broader sole with a wavy skirt. Five foot bones drive the glide. The mouth closes at `SuckStop` frame 12.
- **Snail L5** adds two whorls over L1 and a more pronounced spiral ridge. The shell reaches 1.787 m above the contact plane. A third staggered frill and a thicker inner ring surround the flared intake. The broad foot has a longer tail and a fuller skirt. The rider sits in a shallow pad on the neck ahead of the shell.

Each creature uses three 2048 × 2048 atlases. BaseColor is sRGB, Normal is tangent space (+Y), and Roughness is linear grayscale. The Blender sources pack the same PNGs that ship next to each FBX. The normal maps are generated from painted height fields. The snail shell uses measured arc length along the coil for U and measured distance around each whorl for V. Spot scale follows the changing whorl circumference.

The crab shares the base atlases across L1–L3. Its L4 and L5 atlases contain worn claw tips and a dedicated UV chart for the foot pads. The snail recalculates its arc-length UVs for each longer coil. Both L5 models use their own `_L5_` atlas filenames. Blender sources have relative `//textures/` paths.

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

### L5 clips

All L5 clips run in place at 30 fps. `Grip` stays at the origin. `Walk` and `Swim` repeat their initial pose at the end of each loop.

| Creature | Action | Frames | Playback | Timing |
| --- | --- | --- | --- | --- |
| Crab | Idle | 1–121 | Loop | Blink at 58 |
| Crab | Walk | 1–31 | Loop | Alternating tripods, review frames 9 and 24 |
| Crab | Swim | 1–37 | Loop | Tucked legs paddle |
| Crab | DigStrike | 1–29 | Once | Open 7, sand contact **12** (0.367 s, 39%), close 15, lift 22 |
| Crab | DigHold | 1–21 | Loop | Sand contact **9** (0.267 s, 40%), close 11, lift 15 |
| Crab | Equip | 1–17 | Once | |
| Snail | Idle | 1–133 | Loop | Blink at 62 |
| Snail | Walk | 1–49 | Loop | Sole stays planted during the glide, review frames 13 and 37 |
| Snail | Swim | 1–43 | Loop | Sole tucks and body undulates |
| Snail | SuckStart | 1–19 | Once | Mouth fully open at **14** (0.433 s) |
| Snail | SuckLoop | 1–37 | Loop | Pulse peaks at 6 and 24 |
| Snail | SuckStop | 1–21 | Once | Lips close at 12 |
| Snail | Equip | 1–20 | Once | |

## Export and review

FBX 7.4 contains the skinned mesh, one material, and separate animation takes, sampled every frame. The exporter uses −Z Forward, Y Up, applied unit scale, global scale 1, tangent export, and no leaf bones. Mesh and rig object transforms are identity at authoring time. Axis conversion uses the normal rig exporter path with Blender's experimental Apply Transform option disabled. The `Grip` bone stays at the origin throughout each clip. FBX takes carry the rig name as a prefix to the action name.

Export folders are `Assets/Atlantis/Content/Creatures/Crab` and `Assets/Atlantis/Content/Creatures/Snail`. For URP, use BaseColor as sRGB and Normal as a Normal Map. If the material uses a smoothness channel, use `1 - Roughness`. Unity needs to generate the import metadata and verify the +Z facing direction, scale, and grip placement with the view model.

L4 bind-pose socket heads use Blender local X, Y, Z in metres.

| Model | Grip | Grip_L | Grip_R | Tool tip |
| --- | --- | --- | --- | --- |
| Crab | (0, 0, 0) | (−0.112195, −0.059160, 0.114840) | (0.112195, −0.059160, 0.114840) | `ClawTip` (0.301742, 0.826953, 0.113827) |
| Snail | (0, 0, 0) | (−0.109170, −0.061200, 0.066600) | (0.109170, −0.061200, 0.066600) | `MouthTip` (0, 0.401400, 0.158400) |

L5 bind-pose socket heads use Blender local X, Y, Z in metres. Both rigs use +Y forward and stand on Z = 0. The non-deforming `Seat` bone follows the indicated parent.

| Model | Seat (X, Y, Z) | Parent |
| --- | --- | --- |
| Crab L5 | (0.000000, 0.010000, 1.080000) | `Body` |
| Snail L5 | (0.000000, 0.774800, 1.192000) | `Spine.02` |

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

The L5 review adds six `Growth_Lineup_L1-L5` stills at 2400 × 1000. Both species use the same orthographic scale and a 1.6 m silhouette. Eight 1280 × 1280 stills show the crab contacting the sand, the snail at full suction opening, two Walk poses per species and both marked Seat sockets.

The L1 rebuild was exported to a scratch destination. The FBX mesh, UV, skin and bone data matched the shipped files. Animation records matched by take, bone and channel after resolving FBX IDs. All six 2K texture hashes matched. FBX timestamp, object IDs, animation record order and the scratch export paths can change the file bytes. These checks use Blender and the FBX exporter.

For L5, Blender 5.3 reopened both sources and reimported both FBXs. The check verified the mesh and rig budgets, stationary Grip, Walk and Swim loop endpoints, Seat surface placement and packed atlas bytes. The crab's cutting edge reached within 1 mm of Z = 0 on both contact beats. The snail's vertical lip spacing peaked at SuckStart frame 14. SHA-256 hashes matched for all 155 existing creature files checked. In-memory L1–L4 rebuilds for both species matched the geometry, UVs, weights, rig, animation keys and sampled atlas fields from `68ecff6`.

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
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 5 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 5 --no-render
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_crab.py -- --level 5 --growth-renders
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_snail.py -- --level 5 --growth-renders
```

`--level 1` is the default and rebuilds the original filenames. Use `--no-render` for asset export alone. Removing it on a level 2–5 build also renders that level's stills. `--growth-renders` reads the saved Blender sources and regenerates the L1–L3 review set by default. With `--level 4` or `--level 5`, it reads the sources through that level and writes the corresponding lineups and highest-level stills. The scripts use Blender 5.3.0 and select OptiX for Cycles when available.

## ATL-C03-R01 · Whale carrier

| Level | FBX | Triangles | Bones | Length × width × height (m) | Fin span | Max BellyFull (m) | Growth details |
| --- | --- | ---: | ---: | --- | ---: | ---: | --- |
| L1 · Yavru Balina | `Creature_Whale.fbx` | 9,040 | 25 | 3.000000 × 1.080000 × 0.596831 | 36.0% | 0.032826 | Round shoulders, short rostrum, large eyes and pale blue skin |
| L2 · Genç Balina | `Creature_Whale_L2.fbx` | 9,040 | 25 | 5.000000 × 1.900000 × 0.993005 | 38.0% | 0.054615 | Seafoam skin, a longer muzzle and the first swept flank mark |
| L3 · Yetişkin Balina | `Creature_Whale_L3.fbx` | 9,040 | 25 | 8.000000 × 3.200001 × 1.586068 | 40.0% | 0.087234 | Slate-blue back, longer fins and paired flank markings |
| L4 · Büyük Balina | `Creature_Whale_L4.fbx` | 9,040 | 25 | 14.000000 × 5.768001 × 2.772767 | 41.2% | 0.152502 | Slimmer front body, deeper blue back, longer flukes and a pale ribbon |
| L5 · Dev Balina | `Creature_Whale_L5.fbx` | 9,488 | 26 | 23.000000 × 9.982000 × 4.740004 | 43.4% | 0.260700 | Longest rostrum, lavender back, pearlescent and gold ribbons, small organic rider pad |

Measurements include the full flukes, pectoral fins and L5 pad in the bind pose. Blender uses +Y forward and Z up. Width is the full pectoral span. The whale flanks taper to a narrow peduncle, and the upper jaw, lower jaw and ventral pleats continue the mouth line into the throat. The rig has seven spine bones, a tail joint, a head, a jaw, a throat, two-stage pectoral fins and flukes, and two hinged lids. The `BellyFull` shape moves the ventral skin down by up to 5.5% of bind height at full cargo. Unity drives the shape from 0 to 100 and the five takes leave its weight available.

Each level uses one material and three packed 2048 × 2048 atlases. Relative `//textures/` paths link the source PNGs. Identical PNGs ship beside the FBX in `Assets/Atlantis/Content/Creatures/Whale/`. BaseColor is sRGB, Normal is tangent space (+Y), and Roughness is linear. The FBXs follow the shared export rules above, with metre units and five separate takes.

### Whale clips

Frame ranges are inclusive at 30 fps. Frame 1 is time zero. In-place loops have equal first and last poses on all bones.

| Clip | Frames | Playback | Timing |
| --- | --- | --- | --- |
| `Idle` | 1–121 | Loop | Gentle hover and fin sway. Blink closes at **60** (1.967 s). |
| `Swim` | 1–49 | Loop | The delayed spine wave drives vertical fluke beats. The pectorals steer through each stroke. Review frame **19** (0.600 s). |
| `Turn` | 1–49 | Loop | The whale banks and bends along the body, peaking at **25** (0.800 s). |
| `Collect` | 1–37 | Once, 1.200 s | The jaw starts opening at **4** (0.100 s), holds its full 38° rotation at **12–29** (0.367–0.933 s), then closes by **36** (1.167 s). Hold this pose during an extended transfer and aim the intake at `MouthTip`. |
| `Deliver` | 1–46 | Once, 1.500 s | The head lifts and the throat contracts into a forward release. Cue the outward flow from `MouthTip` at **21–29** (0.667–0.933 s), with peak at **24** (0.767 s). |

### Whale sockets

| Socket | Levels | Parent | Placement |
| --- | --- | --- | --- |
| `Grip` | L1–L5 | Root | Stationary at (0, 0, 0), at the bind-pose belly plane. |
| `Grip_L`, `Grip_R` | L1–L5 | `Spine.01` | Paired side grip landmarks. |
| `MouthTip` | L1–L5 | `Head` | On the centreline at the front lip, pointing +Y in the bind pose. |
| `Seat` | L5 | `Spine.01` | Pad centre at (0.000000, 2.415000, 4.660626) m in Blender axes. |

### Whale rebuild and review

Run from the Unity project root with Blender 5.3.

```powershell
$atlantisBlender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
foreach ($level in 1..5) {
    & $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_whale.py -- --level $level --no-render
    if ($LASTEXITCODE -ne 0) { throw "Whale L$level export failed" }
}
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_whale.py -- --verify
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Creatures/Source/build_whale.py -- --level 5 --growth-renders
```

An export defaults to L1. Omit `--no-render` to render that level's stills. `--growth-renders` uses the saved sources through the specified level and defaults to L5. `--verify` reopens each source and reimports each FBX. It checks the mesh and rig, bind dimensions, named sockets, stationary root, loop endpoints, the Collect hold, the Deliver head lift, the cargo shape and packed atlas bytes.

The 16 review images are in `Renders/Whale/`. The front, side and three-quarter `Whale_Growth_Lineup_L1-L5_*.png` share a metres-per-pixel scale. `Whale_Scale_Comparison.png` uses the existing Nerisi Explorer Atlantean, L5 crab and L5 snail FBXs at their authored size alongside L1 and L5 whales. Each whale has a three-quarter still, and L3 and L5 have Swim, Collect and Deliver stills. `Whale_L5_Seat.png` shows the ride socket close up. Sand and socket markers are studio elements.

Blender 5.3.1 verified all five sources and all five FBXs. Unity import, in-game scale, transfer effects and riding await the integration check.

## ATL-C05-A · Octopus (Ahtapot) and Lobster (Istakoz)

L1–L3 are two-hand creatures, L4 is deployed on the seabed, and L5 carries a rider. Model coordinates are metres with Blender +Y forward and Z = 0 at the sand. All takes are sampled at 30 fps, and Blender frame 1 is FBX time zero. Set Unity Loop Time on the loop takes.

The two builders reuse the existing loft, skinning, atlas and FBX conventions. Every level ships one material and three 2048 × 2048 RGB PNGs. BaseColor is sRGB, Normal is tangent-space +Y, and Roughness is linear. Each source packs the three PNGs and refers to them with relative `//textures/` paths. FBX 7.4 exports with −Z Forward, Y Up, applied units, scale 1, tangents, no generated leaf bones and Apply Transform disabled. L4 and L5 each ship a skinned `_LOD1` mesh and share their rig and material between LODs. Take names start with `Creature_Octopus|` or `Creature_Lobster|`.

### Octopus

The hatchling has a round lavender mantle, pale-pink undersides and short, upturned arms. L2 adds longer tapered arms, a rose shift on the underside and stronger turquoise markings. L3 increases reach relative to mantle height and adds denser sucker rows and more teal chevrons. L4 adds a scalloped membrane between each pair of proximal arms and deeper purple markings. The L5 mantle is 2.20 m tall and carries a small fluted saddle on its crown. Sucker rims run in two shrinking geometric rows per arm. The mantle/head chain, siphon and two lids are independently animated.

Arm numbers run clockwise when viewed from +Z, with the head toward the top of the view (+Y). Arm 1 starts at front-left (−X, +Y), then arms 2–8 follow around the body toward +X first. Each arm has five deform bones named `Arm.<1–8>.<01–05>` and ends in the non-deforming `ArmTip.<1–8>` socket. `MouthTip` is the central underside outlet for the sand handoff. `Grip` is the root. `Grip_L` and `Grip_R` follow `Head`. L5 `Seat` follows `Mantle`.

| Clip | Levels | Frames | Playback | Contact or action cue |
| --- | --- | --- | --- | --- |
| Idle | L1–L5 | 1–121 | Loop | Curl wave and blink on 60 |
| Equip | L1–L5 | 1–22 | Once | Arms gather and settle |
| DigStrike | L1–L5 | 1–36 | Once | ArmTip.1 on **16** (0.500 s), followed by a lifted scoop |
| DigHold | L1–L5 | 1–31 | Loop | ArmTip.1 on **13** (0.400 s) |
| MultiDig2 | L1–L5 | 1–37 | Loop | ArmTip.1–2 together on **16** (0.500 s) |
| MultiDig4 | L1–L5 | 1–43 | Loop | ArmTip.1–4 together on **19** (0.600 s) |
| MultiDig8 | L4–L5 | 1–49 | Loop | ArmTip.1–8 together on **22** (0.700 s) |
| Transfer | L1–L5 | 1–49 | Once | Start **22**, peak **29**, end **38** (0.700 / 0.933 / 1.233 s) |
| Walk | L4–L5 | 1–49 | Loop | Eight phased crawling steps. Each arm supports the body during the first half of its wave, staggered by six frames from arm 1. |
| Swim | L4–L5 | 1–55 | Loop | Mantle pulse and siphon motion with arms swept backward |

### Lobster

The body has a rostrum, a low carapace and six overlapping tail segments. The five-lobed fan includes the central telson and paired uropod surfaces. There are two long antennae, short bifurcated antennules, eight walking legs and two stalked eyes with upper lids. The left claw is the narrow cutter and the right claw is the rounded crusher. L1 has a blue-grey shell and apricot claw tips. L2 adds a broader taper to the claws and the first rounded carapace spines. L3 develops a dorsal ridge, warmer claw edges and stronger jade mottling. L4 adds broader digging faces and deeper teal shell bands. At L5 the crusher is 44.3% and the cutter 40.4% of the body length. A coral-tinted hinge and a small folded-tissue saddle break up the blue-teal silhouette.

`Grip` is the root. `Grip_L`, `Grip_R`, `MouthTip` and the L5 `Seat` follow `Carapace`. `ClawTip_L` and `ClawTip_R` follow their respective palms. `RostrumLength` and `TailLength` are non-deforming measurements at the body endpoints. The walking legs have three bones each, the antennae have three bones each, and each claw has arm, wrist, palm and dactyl bones. The tail has six articulations plus `TailFan`.

| Clip | Levels | Frames | Playback | Contact or action cue |
| --- | --- | --- | --- | --- |
| Idle | L1–L5 | 1–121 | Loop | Antenna sway, soft tail flex and blink on 59 |
| Equip | L1–L5 | 1–25 | Once | Claws tuck and then settle in front |
| DigStrike | L1–L5 | 1–53 | Once | Crusher (ClawTip_R) on **24** (0.767 s), with a slower load and lift |
| DigHold | L1–L5 | 1–45 | Loop | Crusher on **20** (0.633 s) |
| DualDig | L1–L5 | 1–55 | Loop | Both ClawTip sockets together on **25** (0.800 s) |
| Transfer | L1–L5 | 1–58 | Once | Start **26**, peak **35**, end **45** (0.833 / 1.133 / 1.467 s) |
| Walk | L4–L5 | 1–61 | Loop | Eight-leg walk. L1/L3 and R2/R4 support on frames 1–16 and 46–61. The opposite legs support on 16–46. |
| Swim | L4–L5 | 1–55 | Loop | Tail-flap propulsion implies backward travel, with the legs tucked into a small paddle. |

The anatomy references informed the mantle, arm and siphon layout, and the lobster's long body, tail fan and asymmetric claws. [Monterey Bay Aquarium](https://www.montereybayaquarium.org/animals-the-ocean/animals-a-to-z/giant-pacific-octopus) · [NOAA Fisheries](https://www.fisheries.noaa.gov/species/american-lobster)

### Rebuild and review

Run both builders from the project root in Blender 5.3. `--verify` defaults to all five levels. Add `--level N` to verify one source and FBX. `--review` renders the saved source, and `--growth-renders` defaults to the complete growth lineup and character comparison.

```powershell
$atlantisBlender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
foreach ($species in 'octopus', 'lobster') {
    $builder = "Art/Creatures/Source/build_$species.py"
    foreach ($level in 1..5) {
        & $atlantisBlender --background --factory-startup --python-exit-code 1 --python $builder -- --level $level --no-render
        if ($LASTEXITCODE -ne 0) { throw "$species L$level export failed" }
    }
    & $atlantisBlender --background --factory-startup --python-exit-code 1 --python $builder -- --verify
    if ($LASTEXITCODE -ne 0) { throw "$species verification failed" }
    foreach ($level in 1..5) {
        & $atlantisBlender --background --factory-startup --python-exit-code 1 --python $builder -- --level $level --review
        if ($LASTEXITCODE -ne 0) { throw "$species L$level review failed" }
    }
    & $atlantisBlender --background --factory-startup --python-exit-code 1 --python $builder -- --growth-renders
    if ($LASTEXITCODE -ne 0) { throw "$species lineup failed" }
}
```

The [Octopus](Renders/Octopus/) and [Lobster](Renders/Lobster/) review sets include five three-quarter stills, three growth lineups at a common scale across views, a comparison with the existing Atlantean, L5 crab, L5 snail and L3 whale FBXs, sand contact and transfer-peak stills, and an L5 walk pose and saddle close-up. Sand grains and the backdrop are studio geometry. Use the transfer window and outlet sockets for the game-side sand effect.


### Verified geometry and motion

Blender 5.3.1 reopened all ten sources and reimported all ten FBXs. The checks passed for mesh counts, UV and material counts, LOD ratios, skin weights, socket positions, the ground clearance at frame and half-frame samples, stationary Grip and matching loop endpoints. The verifier compares the packed atlas hashes with the source and Unity copies. It reports clip floors and contact reach as separate measurements. SHA-256 matched all 524 pre-existing files checked under the protected creature, character and ship directories. Unity import, held pose fit, in-game effects and Seat alignment await integration.

#### Octopus measurements

| Level | FBX | LOD0 triangles | LOD1 triangles | Bones | Bind X × Y × Z (m) | Idle span (m) |
| --- | --- | --- | --- | --- | --- | --- |
| L1 | `Creature_Octopus.fbx` | 14,600 | — | 57 | 0.496566 × 0.500628 × 0.206179 | 0.502719 |
| L2 | `Creature_Octopus_L2.fbx` | 15,340 | — | 57 | 0.596694 × 0.601577 × 0.230791 | 0.603343 |
| L3 | `Creature_Octopus_L3.fbx` | 16,080 | — | 57 | 0.746305 × 0.752419 × 0.273296 | 0.754275 |
| L4 | `Creature_Octopus_L4.fbx` | 24,932 | 11,916 | 57 | 1.790428 × 1.805143 × 0.643731 | 1.810483 |
| L5 | `Creature_Octopus_L5.fbx` | 29,064 | 13,892 | 58 | 7.549182 × 7.611165 × 2.706711 | 7.645176 |

Idle span is the largest horizontal socket-to-socket distance at frame 1. The L5 mantle loft spans 2.200 m vertically. Bind dimensions include the arm curls and saddle.

Socket heads are in Blender local metres, ordered X, Y, Z. L and R correspond to −X and +X at bind.

| Socket | L1 | L2 | L3 | L4 | L5 |
| --- | --- | --- | --- | --- | --- |
| `Grip` | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 |
| `Grip_L` | -0.074423, -0.004080, 0.036720 | -0.085204, -0.004560, 0.041040 | -0.103297, -0.005400, 0.048600 | -0.248577, -0.012700, 0.114300 | -0.880748, -0.044000, 0.396000 |
| `Grip_R` | 0.074423, -0.004080, 0.036720 | 0.085204, -0.004560, 0.041040 | 0.103297, -0.005400, 0.048600 | 0.248577, -0.012700, 0.114300 | 0.880748, -0.044000, 0.396000 |
| `MouthTip` | 0.000000, 0.005100, 0.016932 | 0.000000, 0.005700, 0.018924 | 0.000000, 0.006750, 0.022410 | 0.000000, 0.015875, 0.052705 | 0.000000, 0.055000, 0.182600 |
| `ArmTip.1` | -0.013383, 0.253712, 0.027261 | -0.007834, 0.304777, 0.032713 | 0.000496, 0.381097, 0.040892 | 0.025882, 0.914268, 0.098140 | 0.213451, 3.855886, 0.414369 |
| `ArmTip.2` | 0.169939, 0.188865, 0.029471 | 0.209971, 0.221050, 0.035366 | 0.269827, 0.269126, 0.044207 | 0.664786, 0.628184, 0.106097 | 2.877456, 2.575589, 0.447967 |
| `ArmTip.3` | 0.241534, 0.012740, 0.031682 | 0.290148, 0.007458, 0.038018 | 0.362805, -0.000472, 0.047523 | 0.870383, -0.024639, 0.114055 | 3.670802, -0.203206, 0.481565 |
| `ArmTip.4` | 0.182821, -0.164501, 0.027261 | 0.213976, -0.203252, 0.032713 | 0.260514, -0.261193, 0.040892 | 0.608082, -0.643513, 0.098140 | 2.493170, -2.785377, 0.414370 |
| `ArmTip.5` | 0.012955, -0.245594, 0.029472 | 0.007584, -0.295025, 0.035366 | -0.000480, -0.368902, 0.044207 | -0.025054, -0.885012, 0.106098 | -0.206622, -3.732497, 0.447968 |
| `ArmTip.6` | -0.161782, -0.179799, 0.031682 | -0.199892, -0.210439, 0.038018 | -0.256875, -0.256208, 0.047523 | -0.632876, -0.598031, 0.114055 | -2.739338, -2.451961, 0.481565 |
| `ArmTip.7` | -0.253712, -0.013383, 0.027261 | -0.304777, -0.007834, 0.032713 | -0.381097, 0.000496, 0.040892 | -0.914268, 0.025882, 0.098140 | -3.855886, 0.213452, 0.414370 |
| `ArmTip.8` | -0.188865, 0.169939, 0.029472 | -0.221050, 0.209971, 0.035366 | -0.269126, 0.269827, 0.044207 | -0.628184, 0.664786, 0.106097 | -2.575589, 2.877456, 0.447967 |
| `Seat` | — | — | — | — | -0.000000, -0.549999, 2.736800 |

Horizontal distances from Grip at each simultaneous dig contact, in metres. Unused arms are included to make the working pattern explicit.

| Level | Clip | Frame | ArmTip.1 | ArmTip.2 | ArmTip.3 | ArmTip.4 | ArmTip.5 | ArmTip.6 | ArmTip.7 | ArmTip.8 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L1 | MultiDig2 | 16 | 0.287093 | 0.287094 | 0.247808 | 0.248585 | 0.245370 | 0.238682 | 0.248403 | 0.247131 |
| L1 | MultiDig4 | 19 | 0.287093 | 0.287094 | 0.287093 | 0.287093 | 0.245676 | 0.238942 | 0.248540 | 0.247013 |
| L2 | MultiDig2 | 16 | 0.344512 | 0.344512 | 0.297238 | 0.298220 | 0.294442 | 0.286450 | 0.298104 | 0.296577 |
| L2 | MultiDig4 | 19 | 0.344512 | 0.344512 | 0.344512 | 0.344512 | 0.294803 | 0.286761 | 0.298272 | 0.296437 |
| L3 | MultiDig2 | 16 | 0.430640 | 0.430640 | 0.371377 | 0.372671 | 0.368050 | 0.358106 | 0.372664 | 0.370754 |
| L3 | MultiDig4 | 19 | 0.430640 | 0.430640 | 0.430640 | 0.430640 | 0.368495 | 0.358493 | 0.372875 | 0.370583 |
| L4 | MultiDig2 | 16 | 1.033537 | 1.033537 | 0.890881 | 0.894153 | 0.883316 | 0.859569 | 0.894488 | 0.889906 |
| L4 | MultiDig4 | 19 | 1.033536 | 1.033537 | 1.033537 | 1.033537 | 0.884365 | 0.860492 | 0.895000 | 0.889504 |
| L4 | MultiDig8 | 22 | 1.143292 | 1.143293 | 1.143293 | 1.143293 | 1.143292 | 1.143293 | 1.143293 | 1.143293 |
| L5 | MultiDig2 | 16 | 4.363821 | 4.363821 | 3.759646 | 3.774200 | 3.729548 | 3.629805 | 3.777191 | 3.757868 |
| L5 | MultiDig4 | 19 | 4.363820 | 4.363822 | 4.363820 | 4.363817 | 3.733901 | 3.633680 | 3.779372 | 3.756207 |
| L5 | MultiDig8 | 22 | 4.827236 | 4.827234 | 4.827234 | 4.827232 | 4.827237 | 4.827235 | 4.827235 | 4.827236 |

Minimum skinned vertex Z in metres across both LODs and both formats. The verifier samples every frame and half frame and excludes the listed dig contact frames.

| Clip | L1 | L2 | L3 | L4 | L5 |
| --- | --- | --- | --- | --- | --- |
| Idle | 0.013116 | 0.013789 | 0.015924 | 0.035936 | 0.145561 |
| Equip | 0.007981 | 0.007297 | 0.007389 | 0.014216 | 0.050471 |
| DigStrike | 0.006022 | 0.007134 | 0.008727 | 0.020068 | 0.083569 |
| DigHold | 0.006007 | 0.007116 | 0.008704 | 0.020012 | 0.083333 |
| MultiDig2 | 0.005988 | 0.007062 | 0.008645 | 0.020049 | 0.082638 |
| MultiDig4 | 0.005944 | 0.007024 | 0.008591 | 0.019176 | 0.082305 |
| Transfer | 0.013299 | 0.014066 | 0.016295 | 0.036949 | 0.150109 |
| MultiDig8 | — | — | — | 0.019180 | 0.082340 |
| Walk | — | — | — | 0.004143 | 0.007668 |
| Swim | — | — | — | 0.053963 | 0.186959 |

| Level | BaseColor packed bytes | Normal packed bytes | Roughness packed bytes |
| --- | --- | --- | --- |
| L1 | 526,781 | 518,105 | 89,092 |
| L2 | 599,507 | 524,380 | 89,092 |
| L3 | 656,600 | 522,841 | 89,092 |
| L4 | 728,913 | 525,200 | 89,092 |
| L5 | 804,023 | 525,188 | 89,092 |

#### Lobster measurements

| Level | FBX | LOD0 triangles | LOD1 triangles | Bones | Bind X × Y × Z (m) | Body (m) | Crusher (m) | Cutter (m) | Antenna (m) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| L1 | `Creature_Lobster.fbx` | 14,404 | — | 58 | 1.110061 × 0.843669 × 0.278797 | 0.500000 | 0.132500 | 0.115000 | 0.687205 |
| L2 | `Creature_Lobster_L2.fbx` | 14,684 | — | 58 | 1.300029 × 1.016832 × 0.334407 | 0.620000 | 0.186000 | 0.165540 | 0.801261 |
| L3 | `Creature_Lobster_L3.fbx` | 15,652 | — | 58 | 1.491753 × 1.199049 × 0.392656 | 0.750000 | 0.253500 | 0.225750 | 0.915419 |
| L4 | `Creature_Lobster_L4.fbx` | 24,752 | 11,830 | 58 | 2.960716 × 2.473201 × 0.804687 | 1.600000 | 0.625600 | 0.566400 | 1.805196 |
| L5 | `Creature_Lobster_L5.fbx` | 26,348 | 12,594 | 59 | 9.246003 × 8.145988 × 2.626315 | 5.500000 | 2.436500 | 2.222000 | 5.584826 |

Body length is the rostrum-to-tail-fan distance along +Y. Claw length is the wrist-to-scoop-tip distance. Antenna length follows the three rest chain segments. Bind dimensions include both antennae and claws.

Socket heads are in Blender local metres, ordered X, Y, Z. L and R correspond to −X and +X at bind.

| Socket | L1 | L2 | L3 | L4 | L5 |
| --- | --- | --- | --- | --- | --- |
| `Grip` | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 | 0.000000, 0.000000, 0.000000 |
| `Grip_L` | -0.059500, -0.016000, 0.062000 | -0.073780, -0.019840, 0.076880 | -0.089250, -0.024000, 0.093000 | -0.190400, -0.051200, 0.198400 | -0.654500, -0.176000, 0.682000 |
| `Grip_R` | 0.059500, -0.016000, 0.062000 | 0.073780, -0.019840, 0.076880 | 0.089250, -0.024000, 0.093000 | 0.190400, -0.051200, 0.198400 | 0.654500, -0.176000, 0.682000 |
| `MouthTip` | 0.000000, 0.199000, 0.087000 | 0.000000, 0.246760, 0.107880 | 0.000000, 0.298500, 0.130500 | 0.000000, 0.636800, 0.278400 | 0.000000, 2.189000, 0.957000 |
| `ClawTip_R` | 0.196641, 0.327514, 0.060256 | 0.259910, 0.428201, 0.079960 | 0.333040, 0.547142, 0.103410 | 0.752108, 1.253301, 0.233869 | 2.712299, 4.600995, 0.856640 |
| `ClawTip_L` | -0.191735, 0.310870, 0.062533 | -0.254645, 0.408583, 0.082418 | -0.326549, 0.520334, 0.106457 | -0.739683, 1.195719, 0.239748 | -2.672524, 4.391073, 0.875643 |
| `RostrumLength` | 0.000000, 0.215000, 0.103000 | 0.000000, 0.266600, 0.127720 | 0.000000, 0.322500, 0.154500 | 0.000000, 0.688000, 0.329600 | 0.000000, 2.365000, 1.133000 |
| `TailLength` | 0.000000, -0.285000, 0.076500 | -0.000000, -0.353400, 0.094860 | 0.000000, -0.427500, 0.114750 | 0.000000, -0.912000, 0.244800 | -0.000000, -3.135000, 0.841501 |
| `Seat` | — | — | — | — | 0.000000, 0.236500, 2.249500 |

Horizontal distances from Grip at the claw contact beats, in metres. In the single-claw clips, only the crusher is the active contact.

| Level | Clip | Frame | ClawTip_R | ClawTip_L |
| --- | --- | --- | --- | --- |
| L1 | DigStrike | 24 | 0.354925 | 0.369342 |
| L1 | DigHold | 20 | 0.354925 | 0.369483 |
| L1 | DualDig | 25 | 0.354925 | 0.332767 |
| L2 | DigStrike | 24 | 0.468025 | 0.486506 |
| L2 | DigHold | 20 | 0.468025 | 0.486681 |
| L2 | DualDig | 25 | 0.468025 | 0.443790 |
| L3 | DigStrike | 24 | 0.601890 | 0.620430 |
| L3 | DigHold | 20 | 0.601890 | 0.620642 |
| L3 | DualDig | 25 | 0.601890 | 0.570414 |
| L4 | DigStrike | 24 | 1.385003 | 1.419112 |
| L4 | DigHold | 20 | 1.385003 | 1.419565 |
| L4 | DualDig | 25 | 1.385003 | 1.320943 |
| L5 | DigStrike | 24 | 5.096156 | 5.185637 |
| L5 | DigHold | 20 | 5.096156 | 5.187201 |
| L5 | DualDig | 25 | 5.096156 | 4.870530 |

Minimum skinned vertex Z in metres across both LODs and both formats. The verifier samples every frame and half frame and excludes the listed dig contact frames.

| Clip | L1 | L2 | L3 | L4 | L5 |
| --- | --- | --- | --- | --- | --- |
| Idle | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.042556 |
| Equip | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.042557 |
| DigStrike | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.040440 |
| DigHold | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.041079 |
| DualDig | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.040318 |
| Transfer | 0.004180 | 0.005122 | 0.006120 | 0.012507 | 0.042556 |
| Walk | — | — | — | 0.001818 | 0.005516 |
| Swim | — | — | — | 0.007690 | 0.024461 |

| Level | BaseColor packed bytes | Normal packed bytes | Roughness packed bytes |
| --- | --- | --- | --- |
| L1 | 491,690 | 451,015 | 171,953 |
| L2 | 530,636 | 451,015 | 171,953 |
| L3 | 562,035 | 451,015 | 171,953 |
| L4 | 600,429 | 451,015 | 171,953 |
| L5 | 645,809 | 451,015 | 171,953 |
