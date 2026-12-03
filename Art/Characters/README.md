# ATL-D06.0.1 · Atlantean characters, Blender turn 2

Two characters built from the approved [Atlantean character concept](../../docs/references/Atlantean_Character_Concept_v1.png) and [Art Bible](../../docs/Project_Atlantis_Art_Bible.md). Blender sources are in [Source](Source), review images in [Renders](Renders), and Unity handoff files in [Characters](../../Assets/Atlantis/Content/Characters).

| Character | Base triangles | Bind height | Eye center height | Materials |
|---|---:|---:|---:|---:|
| Atlantean Male | 37,640 | 1.264 m | 1.055 m | 2 |
| Atlantean Female | 38,368 | 1.309 m | 1.055 m | 2 |

The base count includes the skinned face, ears, hair, body, clothing, hands, and sandals. The default swappable accessories add 17,988 male or 21,300 female triangles. The optional tiara adds 2,666 triangles and the oxygen bubble adds 4,992. One character atlas material covers the body and accessories. The bubble has a separate transparent Fresnel preview material. Its horizontal radius increased from 0.287 m to 0.322 m to clear the extended ear tips. Hair accounts for The change in bind height.`n`nThe skin palette uses cheek, forehead, and arm samples from the concept as targets under the review lighting. Both meshes have almond eye openings, dark brown irises with a slight sideways glance, longer swept ears, cheek and ear swirls, and faint forearm marks. The male has 16 swept rope locks with wraps on six, cream spiral-print sleeves, a long meander sash, leather spiral cuffs, and gathered trousers. The female has a brown high bun with lavender and teal strands, pearl and shell ornaments, two beaded side braids, shoulder-length curls, and a slit skirt over teal and lavender layers. Both sandals have cloth ankle cuffs and beaded cord ties.

## Review

| Character | Concept and render | Neutral turnaround | Face and accessories | First person |
|---|---|---|---|---|
| Male | [Comparison](Renders/Atlantean_Male_Concept_Comparison.png) | [Front](Renders/Atlantean_Male_Front.png) · [Side](Renders/Atlantean_Male_Side.png) · [Back](Renders/Atlantean_Male_Back.png) · [¾](Renders/Atlantean_Male_ThreeQuarter.png) | [Expressions](Renders/Atlantean_Male_Expressions.png) · [Accessories](Renders/Atlantean_Male_Accessories.png) · [Bubble](Renders/Atlantean_Male_Bubble.png) | [Crab](Renders/Atlantean_Male_FirstPerson_HoldCrab.png) · [Snail](Renders/Atlantean_Male_FirstPerson_HoldSnail.png) · [−60°](Renders/Atlantean_Male_FirstPerson_HoldCrab_PitchMinus60.png) · [+60°](Renders/Atlantean_Male_FirstPerson_HoldCrab_PitchPlus60.png) |
| Female | [Comparison](Renders/Atlantean_Female_Concept_Comparison.png) | [Front](Renders/Atlantean_Female_Front.png) · [Side](Renders/Atlantean_Female_Side.png) · [Back](Renders/Atlantean_Female_Back.png) · [¾](Renders/Atlantean_Female_ThreeQuarter.png) | [Expressions](Renders/Atlantean_Female_Expressions.png) · [Accessories](Renders/Atlantean_Female_Accessories.png) · [Bubble](Renders/Atlantean_Female_Bubble.png) | [Crab](Renders/Atlantean_Female_FirstPerson_HoldCrab.png) · [Snail](Renders/Atlantean_Female_FirstPerson_HoldSnail.png) · [−60°](Renders/Atlantean_Female_FirstPerson_HoldCrab_PitchMinus60.png) · [+60°](Renders/Atlantean_Female_FirstPerson_HoldCrab_PitchPlus60.png) |

The expression sheets read left to right, top to bottom as Joy, Surprise, AngryPuff, StarEyes. The first-person views use the midpoint of the eye bones and hide the three head meshes, earrings, hair ornament, and bubble. The smooth proxies mark approximate creature contact points. The accessories view enables the optional coral tiara.

## Shared skeleton

The two models and animation FBX use the same 85 bones, hierarchy and rest transforms. Blender works in meters, with front along −Y and Z up. FBX uses −Z Forward, Y Up, scale 1, applied unit scale and disabled leaf bones.

| Group | Bones |
|---|---|
| Torso and head | `Hips → Spine → Chest → UpperChest → Neck → Head`; `Jaw`, `LeftEye`, `RightEye` under `Head` |
| Arms | `{Left,Right}Shoulder → UpperArm → LowerArm → Hand`; each shoulder starts under `UpperChest` |
| Fingers | `{Left,Right}{Thumb,Index,Middle,Ring,Little}{1,2,3}`; proximal to distal, rooted at each hand |
| Legs | `{Left,Right}UpperLeg → LowerLeg → Foot → Toes`; each thigh starts under `Hips` |
| Ears | `Ear_{L,R}_01 → Ear_{L,R}_02` under `Head` |
| Hair | `{FrontHair,BackHair,SideBraid}_{L,R}_01 → _02` under `Head` |
| Cloth | `Cloth_{L,R}_01 → Cloth_{L,R}_02` under `Hips` |

| Socket | Parent | Default accessory / use |
|---|---|---|
| `Earring_L`, `Earring_R` | `Ear_L_01`, `Ear_R_01` | Shell earrings |
| `Necklace` | `UpperChest` | Bead and shell necklace |
| `Bracelet_L`, `Bracelet_R` | `LeftLowerArm`, `RightLowerArm` | Patterned cuffs |
| `Head_Top` | `Head` | Optional coral tiara |
| `Hair_Ornament` | `Head` | Hair beads, flower and shell ornaments |
| `Belt` | `Hips` | Belt, shell, pouch and tassels |
| `Hand_R_Grip`, `Hand_L_Grip` | `RightHand`, `LeftHand` | Creature and prop attachment points |

The oxygen bubble is rigidly parented to `Head`. Head visibility can be controlled independently from the first-person body by toggling `Head_Facial`, `Head_Ears`, `Head_Hair`, and their accessories.

## Clips and expressions

The animation library lives in `Atlantean_Animations.fbx`. At 30 fps, Blender frame 1 corresponds to time 0. Durations are inclusive frame endpoints. Hips bob vertically during cycles. Playback is in place.

| Action | Frames | Playback | Note |
|---|---:|---|---|
| Idle | 1–121 | Loop | Weighted breathing and hair movement, paired with IdleBlink |
| Swim | 1–61 | Loop | Forward underwater stroke and kicks |
| SwimIdle | 1–91 | Loop | Treading water |
| Walk | 1–41 | Loop | Alternate footfalls with arm swing |
| HoldCrab | 1–31 | Loop | Right hand lower, left hand supports from the side |
| DigCrab | 1–31 | Once | Contact on **frame 13**, **0.400 s / 40%**, followed by lift |
| HoldSnail | 1–31 | Loop | Two-handed forward support |
| SuckSnail | 1–49 | Loop | Two braced pulses |
| Equip | 1–25 | Once | Lifts grip into working position |
| Carry | 1–41 | Loop | Wider two-handed hold with stepping motion |
| Wave | 1–61 | Once | Right arm raises, waves, and lowers |

`Head_Facial` exports `Blink_L`, `Blink_R`, `Joy`, `Surprise`, `AngryPuff`, `StarEyes`, `Mouth_A`, `Smile`, and `Frown`. Each has its own take in each model FBX. Blink takes span frames 1–8 with peak at 5. Face expressions span 1–30 with full expression at 8–20. The separate `IdleBlink` take spans 1–121 with full blink at frame 57. Layer it on `Idle` at the same normalized time. Eye rotation uses the eye bones. In Blender, keep the armature action on the rig and select shape actions on the `Head_Facial` shape-key datablock. The Blender source opens with `Idle` and `IdleBlink` selected together. Clear the active shape action to inspect a shape with its slider.

## Unity handoff

- Import the two models as Humanoid and use Configure Avatar to check the torso, jaw, eyes, and fingers. The animation FBX carries matching bones and no geometry. Check playback on both Avatars and preserve attachment and extra deformation transforms if Optimize Game Objects is enabled.
- For URP, use `BaseColor` in sRGB and `Normal` as a tangent-space normal map (+Y). `Emission`, `Roughness`, `TintMask`, and `PatternMask` are linear. Convert roughness with `smoothness = 1 − roughness`. TintMask R controls skin, G hair, B clothing. PatternMask supplies independent border tint. The emission mask supports its own color.
- Assign a transparent Fresnel/iridescent shader to `Oxygen_Bubble` and control its visibility in the prefab and camera layers. Blender's review state hides the bubble and optional tiara. The FBX retains both objects for integration.
- Check root orientation, Humanoid/avatar import, eye rotation extremes, actual creature pivots and finger contact, sleeve deformation through camera pitch, and clip transitions in the Unity Editor. This turn uses Blender plausibility checks and stand-in contacts.

## Rebuild and verify

From the Unity project root, run Blender 5.3.0 from Steam. The script overwrites only its own source, export and render assets.

```powershell
$atlantisBlender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Characters/Source/build_characters.py -- --keep-animations
& $atlantisBlender --background --factory-startup --python-exit-code 1 --python Art/Characters/Source/verify_characters.py
```

Add `--no-render` after `--` for source, atlas and FBX changes only, or `--preview` for 42% review renders. Use `--character male` or `--character female` to rebuild one character. Omit `--keep-animations` when rebuilding the shared animation library. The turn 2 export retained the turn 1 animation FBX byte for byte. Atlases are packed into the Blender sources with project-relative export paths.
