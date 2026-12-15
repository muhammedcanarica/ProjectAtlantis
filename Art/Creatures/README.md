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

L1–L3 are held with two hands, L4 works on the seabed, and L5 carries a rider. The model units are metres, +Y points forward in Blender, and the sand surface is Z = 0. All source actions and FBX takes run at 30 fps. Blender frame 1 corresponds to FBX time zero.

Both builders export one material and three packed 2048 × 2048 PNG atlases per level with relative `//textures/` paths. The FBX uses −Z Forward, Y Up, applied units, tangents and no generated leaf bones. L4 and L5 include a skinned `_LOD1` mesh. The existing FBX names and take prefixes, `Creature_Octopus|` and `Creature_Lobster|`, are retained.

### Octopus

Each arm is a smoothly shaded loft with 41 rings on L1–L3, 51 on L4 and 61 on L5. A quadratic B-spline blends each ring and its paired underside suckers across adjacent bones. The centres are sampled at equal arc-length intervals to keep bends distributed along the taper. L4 and L5 have scalloped webbing between the proximal arms. Growth changes the mantle proportions, taper, sucker count and markings.

Arm numbering starts front-left (−X, +Y) and runs clockwise around the mantle when viewed from above with +Y at the top. The ten deform bones per arm are `Arm.<1–8>.<01–10>`. `ArmTip.1` through `ArmTip.8` retain their bind positions. `Grip` is the stationary root, `Grip_L` and `Grip_R` follow `Head`, `MouthTip` is the central underside outlet, and L5 `Seat` follows `Mantle`.

| Clip | Levels | Frames | Playback | Contact or action cue |
| --- | --- | --- | --- | --- |
| Idle | L1–L5 | 1–121 | Loop | Mantle breath, blink at 60, phase-offset waves down each arm |
| Wait | L1–L5 | 1–109 | Loop | Alert mantle, glances and alternating curled taps from the front pair |
| Equip | L1–L5 | 1–22 | Once | Arms gather and settle |
| DigStrike | L1–L5 | 1–36 | Once | ArmTip.1 presses at **16** (0.500 s), then scoops |
| DigHold | L1–L5 | 1–31 | Loop | ArmTip.1 at **13** (0.400 s) |
| MultiDig2 | L1–L5 | 1–37 | Loop | ArmTip.1–2 at **16** (0.500 s) |
| MultiDig4 | L1–L5 | 1–43 | Loop | ArmTip.1–4 at **19** (0.600 s) |
| MultiDig8 | L4–L5 | 1–49 | Loop | ArmTip.1–8 at **22** (0.700 s) |
| Transfer | L1–L5 | 1–49 | Once | Gather at **22**, gush at **29**, finish at **38** (0.700 / 0.933 / 1.233 s) |
| Walk | L4 / L5 | 1–33 / 1–41 | Loop | Slow crawl with six of eight tips planted |
| Run | L4 / L5 | 1–17 / 1–25 | Loop | Longer, faster crawl with the same contact phases as Walk |
| Swim | L4–L5 | 1–55 | Loop | Mantle contracts ahead of the trailing arms' recovery |
| Turn | L4 / L5 | 1–33 / 1–41 | Loop | Left pivot on planted tips with longer outside steps |
| TurnRight | L4 / L5 | 1–33 / 1–41 | Loop | Right pivot with mirrored step order and longer outside steps |
| Carry | L4 / L5 | 1–33 / 1–41 | Loop | Front pair hold the cargo. The other six keep Walk timing, with four in contact |

### Lobster

The six tail segments and fan, the antennae and antennules, mouthparts, eye stalks and dactyls move independently. The right crusher is broad and rounded, and the left cutter is narrower. The walking legs are paired into alternating tetrapods. The body shifts over the bracing legs before the claw load and recoils on the scoop.

`Grip` is the stationary root. `Grip_L`, `Grip_R`, `MouthTip` and L5 `Seat` follow `Carapace`. `ClawTip_L` and `ClawTip_R` follow their palms. `RostrumLength` and `TailLength` mark the body length at bind. Each walking leg has three bones, each long antenna has three, and each claw has arm, wrist, palm and dactyl bones.

| Clip | Levels | Frames | Playback | Contact or action cue |
| --- | --- | --- | --- | --- |
| Idle | L1–L5 | 1–121 | Loop | Antenna sway, mouthpart flicks, tail flex and blink at 59 |
| Wait | L1–L5 | 1–109 | Loop | Claws lift toward the front, antennae sweep and the body shifts |
| Equip | L1–L5 | 1–25 | Once | Claws tuck and settle |
| DigStrike | L1–L5 | 1–53 | Once | Crusher hits at **24** (0.767 s) and lifts |
| DigHold | L1–L5 | 1–45 | Loop | Crusher hits at **20** (0.633 s) |
| DualDig | L1–L5 | 1–55 | Loop | Staggered wind-up, both claws hit at **25** (0.800 s) |
| Transfer | L1–L5 | 1–58 | Once | Gather at **26**, dump at **35**, finish at **45** (0.833 / 1.133 / 1.467 s) |
| Walk | L4 / L5 | 1–33 / 1–45 | Loop | Left legs 1/3 and right legs 2/4 alternate with the opposite tetrapod |
| Run | L4 / L5 | 1–17 / 1–25 | Loop | Longer stride, quicker recovery and forward lean at the same contact phases as Walk |
| Swim | L4–L5 | 1–55 | Loop | Backward tail-flip propulsion with legs tucked |
| Turn | L4 / L5 | 1–33 / 1–37 | Loop | Left pivot on planted toes with longer outside steps |
| TurnRight | L4 / L5 | 1–33 / 1–37 | Loop | Right pivot with mirrored step order and longer outside steps |
| Carry | L4 / L5 | 1–33 / 1–45 | Loop | Both claws gather around the cargo at Walk timing |

The anatomy references informed the mantle, arm and siphon layout and the lobster's tail fan and asymmetric claws. [Monterey Bay Aquarium](https://www.montereybayaquarium.org/animals-the-ocean/animals-a-to-z/giant-pacific-octopus) · [NOAA Fisheries](https://www.fisheries.noaa.gov/species/american-lobster)

### ATL-C05-A-R02 locomotion playback

Walk and Run share touchdown and lift-off phases. The octopus anchors six tips at a time during Walk, Run and turns. Its front two arms wrap around cargo in Carry, leaving four supports. Each lobster tetrapod supports the body for half a cycle. The turn takes use signed yaw about the root and a wider arc for the outside limbs. All takes play in place with stationary Grip. The translation and yaw in the table are the motion to apply externally to hold the contacts on flat ground.

Cycle frames count the intervals between the first key and the repeated endpoint. Divide the cycle frames by 30 for the cycle duration. The Walk and Carry speeds are 45–47.4% of the respective field speeds. All four Run takes match their current `walkSpeed`, so R02 proposes no `walkSpeed` change.

| Creature | Level | Clip | Cycle frames | Stride (m) | Speed (m/s) | Yaw (°) | Peak drift (mm) | Min Z outside contact (mm) |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Octopus | L4 | Walk | 32 | 1.536 | 1.44 | 0 | 1.408 | 2.800 |
| Octopus | L4 | Run | 16 | 1.707 | 3.20 | 0 | 7.173 | 15.045 |
| Octopus | L4 | Carry | 32 | 1.536 | 1.44 | 0 | 1.408 | 2.853 |
| Octopus | L4 | Turn | 32 | 0 | 0 | +45 | 0.205 | 2.919 |
| Octopus | L4 | TurnRight | 32 | 0 | 0 | −45 | 0.196 | 2.732 |
| Octopus | L5 | Walk | 40 | 2.400 | 1.80 | 0 | 0.605 | 5.576 |
| Octopus | L5 | Run | 24 | 3.040 | 3.80 | 0 | 3.245 | 39.444 |
| Octopus | L5 | Carry | 40 | 2.400 | 1.80 | 0 | 0.605 | 6.150 |
| Octopus | L5 | Turn | 40 | 0 | 0 | +45 | 0.557 | 5.370 |
| Octopus | L5 | TurnRight | 40 | 0 | 0 | −45 | 0.537 | 5.145 |
| Lobster | L4 | Walk | 32 | 1.248 | 1.17 | 0 | 1.501 | 0.462 |
| Lobster | L4 | Run | 16 | 1.387 | 2.60 | 0 | 8.060 | 4.177 |
| Lobster | L4 | Carry | 32 | 1.248 | 1.17 | 0 | 1.501 | 0.462 |
| Lobster | L4 | Turn | 32 | 0 | 0 | +42 | 0.379 | 2.667 |
| Lobster | L4 | TurnRight | 32 | 0 | 0 | −42 | 0.311 | 2.620 |
| Lobster | L5 | Walk | 44 | 2.200 | 1.50 | 0 | 0.906 | 6.236 |
| Lobster | L5 | Run | 24 | 2.560 | 3.20 | 0 | 3.790 | 9.136 |
| Lobster | L5 | Carry | 44 | 2.200 | 1.50 | 0 | 0.906 | 6.236 |
| Lobster | L5 | Turn | 36 | 0 | 0 | +42 | 1.083 | 6.770 |
| Lobster | L5 | TurnRight | 36 | 0 | 0 | −42 | 0.891 | 6.765 |

Each stance was sampled 81 times for each foot or tip in both the saved blend and the reimported FBX. Peak drift is the greatest 3D displacement from touchdown after applying the measured stride or yaw. The minimum clearance includes LOD0 and LOD1 at quarter frames, excluding the distal skin of limbs in stance. The six octopus Carry supports are measured for drift. Its two cargo arms were checked for clearance.

The largest loop endpoint transform difference was 0.0000024 in absolute matrix components. Grip was stationary. The skinned tips can extend slightly below the plane while planted, up to 10.5 mm for Octopus and 4.5 mm for Lobster. The 36 untouched FBX takes matched the R01 animation key bytes. The source curves, meshes, weights, bind data, sockets, textures and both LODs also matched.

<details>
<summary>Per-limb stance drift in millimetres</summary>

Octopus columns follow ArmTip.1–8. Lobster columns list left legs 1–4 followed by right legs 1–4. Each value is the greater of the blend and FBX measurements.

| Creature | Clip | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 |
| --- | --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Octopus L4 | Walk | 1.201 | 1.049 | 0.518 | 0.565 | 1.408 | 0.910 | 0.473 | 0.568 |
| Octopus L4 | Run | 6.705 | 5.855 | 2.961 | 3.203 | 7.173 | 4.870 | 2.642 | 2.998 |
| Octopus L4 | Carry | — | — | 0.518 | 0.565 | 1.408 | 0.910 | 0.473 | 0.568 |
| Octopus L4 | Turn | 0.138 | 0.122 | 0.197 | 0.205 | 0.162 | 0.179 | 0.133 | 0.165 |
| Octopus L4 | TurnRight | 0.113 | 0.144 | 0.143 | 0.143 | 0.156 | 0.164 | 0.196 | 0.181 |
| Octopus L5 | Walk | 0.485 | 0.512 | 0.375 | 0.372 | 0.598 | 0.605 | 0.341 | 0.353 |
| Octopus L5 | Run | 2.604 | 2.698 | 1.786 | 1.800 | 3.245 | 3.021 | 1.638 | 1.776 |
| Octopus L5 | Carry | — | — | 0.375 | 0.372 | 0.598 | 0.605 | 0.341 | 0.353 |
| Octopus L5 | Turn | 0.381 | 0.332 | 0.534 | 0.557 | 0.466 | 0.485 | 0.364 | 0.467 |
| Octopus L5 | TurnRight | 0.296 | 0.395 | 0.404 | 0.388 | 0.422 | 0.469 | 0.537 | 0.484 |
| Lobster L4 | Walk | 0.981 | 0.895 | 1.136 | 0.849 | 0.987 | 0.881 | 1.501 | 0.842 |
| Lobster L4 | Run | 4.666 | 4.316 | 5.614 | 4.096 | 5.659 | 4.242 | 8.060 | 5.045 |
| Lobster L4 | Carry | 0.981 | 0.895 | 1.136 | 0.849 | 0.987 | 0.881 | 1.501 | 0.842 |
| Lobster L4 | Turn | 0.255 | 0.163 | 0.187 | 0.154 | 0.379 | 0.256 | 0.240 | 0.308 |
| Lobster L4 | TurnRight | 0.300 | 0.256 | 0.243 | 0.311 | 0.259 | 0.163 | 0.186 | 0.154 |
| Lobster L5 | Walk | 0.889 | 0.642 | 0.670 | 0.607 | 0.906 | 0.643 | 0.675 | 0.605 |
| Lobster L5 | Run | 3.702 | 2.606 | 2.516 | 2.524 | 3.790 | 2.594 | 2.514 | 2.519 |
| Lobster L5 | Carry | 0.889 | 0.642 | 0.670 | 0.607 | 0.906 | 0.643 | 0.675 | 0.605 |
| Lobster L5 | Turn | 0.744 | 0.475 | 0.546 | 0.452 | 1.083 | 0.733 | 0.680 | 0.884 |
| Lobster L5 | TurnRight | 0.848 | 0.733 | 0.688 | 0.891 | 0.755 | 0.474 | 0.543 | 0.451 |

</details>

<details>
<summary>Protected files and L1–L3 FBX SHA-256</summary>

These manifest digests match before and after R02. The manifests omit the two builders, eight L4/L5 exports and new reviews, and use the R01 README bytes for this document.

| Directory | SHA-256 of the sorted path-to-file-hash manifest |
| --- | --- |
| `Art/` | `9452248bc115526c6bb2724b3b366ba9619985f2423f5b6a8d03d17831960931` |
| `Assets/` | `cfd1d6643dc44756cc3c6024a039d22d19c0333c3a3a1c4caf6b2e64bdefb1c3` |
| `Packages/` | `92828e4510a91b1e48414a20f9720eb115602bdad76362e3cd2d4d9a149aa90e` |
| `ProjectSettings/` | `d884a23783cb3b501894b870cbb48c094f1574824eaa6e1f2f00fd6a07a66885` |

| FBX | Matching SHA-256 before and after R02 |
| --- | --- |
| `Creature_Lobster.fbx` | `a0629027352b0251d8e914f2d4e5b0b012b04dec46d91c227be4f8c3b06cf8e8` |
| `Creature_Lobster_L2.fbx` | `f3b0f339fdd01040f02b15395891f2a73e463fc924627e0c355382287d1ab24f` |
| `Creature_Lobster_L3.fbx` | `c2c950941123bdc8caf533ef00b4a967e8d6908fdf72525836d0e8077b040de4` |
| `Creature_Octopus.fbx` | `3f25492aa174eee9d3559c8736899cfc9eb4df7859d04ca0d16c8d870d66e372` |
| `Creature_Octopus_L2.fbx` | `a52e9d38e79669911290f665a5996668cfee8d8830bb903beac1097f9b9b66b6` |
| `Creature_Octopus_L3.fbx` | `a5f21d63389c01dc568de367013b0a9d27602c8865d968742df4f51f589717e6` |

</details>

Unity's explicit import lists need to expose `Run` and use the new end frames for the rebaked takes. The runtime should advance Walk and Run at a shared normalized phase and use the table stride and turn rates for playback. The Walk/Run pace values describe art playback and do not change the movement speed used by the field AI.

The [Octopus](Renders/Octopus/R02_Locomotion/) and [Lobster](Renders/Lobster/R02_Locomotion/) reviews contain five videos per level and two side views per Walk and Run at phases 12.5% and 62.5%. The videos use a translating or rotating ground grid to show world-space planting at the authored speed. Each L4 folder also contains `Before_Walk.mp4` (R01 at the field playback speed) and `After_Walk_Run.mp4` (R02 at the authored speeds). The 640 × 480 videos are 4.8 s at 15 fps.

### Rebuild and review

Run from the project root in Blender 5.3. The review renderer uses EEVEE on Vulkan. `--verify` reopens the five sources and reimports the five FBXs for each species. Add `--level N` to limit verification to one level. Use `--level 4 --clips --clip TurnRight` to render the L4 right turn. Repeat `--clip` to select multiple takes.

For an R02-only pass, use `--level 4 --locomotion` or `--level 5 --locomotion` with each builder. The pass reads the existing blend and replaces the five locomotion actions. Use `--locomotion-preview` in place of `--locomotion` to render its moving-grid review set. To capture the L4 before video from an R01 source, use `--level 4 --locomotion-before` before the rebake.

```powershell
$atlantisBlender = "C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe"
$atlantisFlags = @("--background", "--factory-startup", "--gpu-backend", "vulkan", "--python-exit-code", "1")
foreach ($species in "octopus", "lobster") {
    $builder = "Art/Creatures/Source/build_$species.py"
    foreach ($level in 1..5) {
        & $atlantisBlender @atlantisFlags --python $builder -- --level $level --no-render
        if ($LASTEXITCODE -ne 0) { throw "$species L$level export failed" }
    }
    & $atlantisBlender @atlantisFlags --python $builder -- --verify
    if ($LASTEXITCODE -ne 0) { throw "$species verification failed" }
    foreach ($level in 1..5) {
        & $atlantisBlender @atlantisFlags --python $builder -- --level $level --review
        if ($LASTEXITCODE -ne 0) { throw "$species L$level stills failed" }
    }
    & $atlantisBlender @atlantisFlags --python $builder -- --growth-renders
    if ($LASTEXITCODE -ne 0) { throw "$species lineups failed" }
    foreach ($level in 3, 5) {
        & $atlantisBlender @atlantisFlags --python $builder -- --level $level --clips
        if ($LASTEXITCODE -ne 0) { throw "$species L$level MP4 export failed" }
    }
}
& $atlantisBlender @atlantisFlags --python Art/Creatures/Source/build_octopus.py -- --compare
if ($LASTEXITCODE -ne 0) { throw "Octopus comparison export failed" }
```

- [Octopus stills](Renders/Octopus/) · [L3 and L5 clips](Renders/Octopus/Clips/) · [Before captures](Renders/Octopus/R01_Before/) · [Side-by-side comparisons](Renders/Octopus/R01_Compare/)
- [Lobster stills](Renders/Lobster/) · [L3 and L5 clips](Renders/Lobster/Clips/) · [Before captures](Renders/Lobster/R01_Before/)

The 640 × 480 reviews play at 15 fps and preserve the action timing. Loop takes repeat for review and one-shot takes hold their final pose. The sand bundle, grains and backdrop belong to the review stage. In-game effects use the existing sockets and contact or transfer timing.

### R01 Blender 5.3.1 verification

The builders reopened all ten sources and reimported all ten FBXs. The checks passed for clip names and ranges, contact timing, socket placement, stationary Grip, loop endpoints, skin weights, triangle budgets and packed atlas SHA-256. The 102 documented socket bind positions match ATL-C05-A within 0.000002 m. The skin clearance column is the smallest vertex Z across Blender and FBX, including LOD1 when present, sampled at whole and half frames outside the declared dig-contact frames.

| Creature | Level | LOD0 triangles | LOD1 triangles | Bones | Bind X × Y × Z (m) | Min Z (m) |
| --- | --- | ---: | ---: | ---: | --- | ---: |
| Octopus | L1 | 16,472 | — | 99 | 0.496 × 0.501 × 0.213 | 0.001282 |
| Octopus | L2 | 17,188 | — | 99 | 0.596 × 0.601 × 0.239 | 0.001786 |
| Octopus | L3 | 17,904 | — | 99 | 0.746 × 0.752 × 0.281 | 0.001805 |
| Octopus | L4 | 24,364 | 11,644 | 99 | 1.789 × 1.804 × 0.667 | 0.000691 |
| Octopus | L5 | 28,776 | 13,754 | 100 | 7.546 × 7.608 × 2.744 | 0.021235 |
| Lobster | L1 | 14,404 | — | 62 | 1.110 × 0.844 × 0.279 | 0.004116 |
| Lobster | L2 | 14,684 | — | 62 | 1.300 × 1.017 × 0.334 | 0.005045 |
| Lobster | L3 | 15,652 | — | 62 | 1.492 × 1.199 × 0.393 | 0.00603 |
| Lobster | L4 | 24,752 | 11,830 | 62 | 2.961 × 2.473 × 0.805 | 0.009668 |
| Lobster | L5 | 26,348 | 12,594 | 63 | 9.246 × 8.146 × 2.626 | 0.011690 |

The octopus arm chains measure 1.84–2.35 times mantle height across the five levels. The triangle overlap check compares distal arm surfaces with one another and with the head and mantle on LOD0. It samples frame 1, every third frame, and all contact and transfer beats. The check found zero intersections outside the proximal head and web joins in those samples. A separate per-frame rig check confirmed two or three influences on the octopus arms and a maximum deform-bone rotation of 36° between consecutive frames in the source actions.
