# ATL-C04 · Ship growth art

Measurements are from the Blender 5.3.1 FBX round trip. Dimensions include the full silhouette, including rails, ornaments and masts. Keel Z is relative to the waterline.

| Level | Name | Length (m) | Width (m) | Height (m) | Triangles | Keel Z (m) |
|---|---|---:|---:|---:|---:|---:|
| L1 | Küçük Tekne | 8.079 | 4.075 | 3.364 | 2,780 | −0.564 |
| L2 | Balıkçı Teknesi | 11.079 | 4.861 | 5.837 | 5,432 | −1.035 |
| L3 | Araştırma Gemisi | 17.103 | 6.804 | 7.811 | 7,874 | −1.291 |
| L4 | Okyanus Gemisi | 26.139 | 9.680 | 13.534 | 13,228 | −1.434 |
| L5 | Atlantis Sefer Gemisi | 38.162 | 13.400 | 20.696 | 24,448 | −1.540 |

L1 has an open launch hull and a sheltered stern bench. L2 uses a broad fishing transom, a forward wheelhouse and an aft net deck. L3 has a raised observation deck behind the dive well and two creature pens forward. L4 adds a swept, raised bow, a forecastle and two rigs with different sails. L5 has a tiered stern gallery, a wide aft creature-care deck, three shell-marked sails and a wave frieze.

## Files and conventions

- `Source/build_ship.py` generates the five editable `Source/Ship_L#.blend` files and the Unity assets in `Assets/Atlantis/Content/Ships`. The blends keep hull, decking, deck architecture, cargo and rigging as named objects. Each FBX contains one triangulated static mesh at the origin.
- One Blender unit is one metre. The bow faces Blender +Y and the amidships pivot is on Z = 0. The FBX uses −Z Forward, Y Up, applied unit scale and global scale 1. Apply Transform is disabled and tangent export is enabled. In Unity the intended bow direction is +Z and the pivot is on Y = 0.
- All levels share one material and a 128 × 64 sRGB swatch atlas. The flat colors follow the environment style and the Art Bible's sea green, cream, sand gold, terracotta and lavender palette. The atlas is packed in each source and ships as `Ship_Palette.png`. The Unity FBX sidecars map the material to the shared URP Lit `Ship_Palette.mat`. The material renders both faces of the canvas.
- Each deck has a dive well. Every exported triangle clears the below-waterline 3 × 3 m centre shaft and the 5.92 × 5.12 m existing operation platform footprint, including its edge trim. The keel remains above −1.60 m on all five levels. The model importer does not generate colliders. Use separate simple hull colliders around the platform clearance if required by integration.

## Rebuild and verify

Run from the Unity project root in PowerShell with Blender 5.3.

```powershell
$shipBlender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
foreach ($level in 1..5) {
    & $shipBlender --background --factory-startup --python-exit-code 1 --python Art/Ships/Source/build_ship.py -- --level $level --no-render
    if ($LASTEXITCODE -ne 0) { throw "Ship L$level export failed" }
}
& $shipBlender --background --factory-startup --python-exit-code 1 --python Art/Ships/Source/build_ship.py -- --verify
& $shipBlender --background --factory-startup --python-exit-code 1 --python Art/Ships/Source/build_ship.py -- --growth-renders
```

`--level 1..5` selects a level and defaults to L1 for builds. Omit `--no-render` to generate that ship's three-quarter still after export. `--verify` defaults to all five and can be scoped with `--level`. It reopens the saved sources and reimports each FBX, checks scale and orientation, matches bounds and triangle counts, checks the packed and linked atlas, and clips triangles against both clearance volumes. `--growth-renders` defaults to L5 and reads saved sources through the selected level.

## Review images

- [Side](Renders/Ship_Lineup_L1-L5_Side.png), [bow](Renders/Ship_Lineup_L1-L5_Front.png) and [three-quarter](Renders/Ship_Lineup_L1-L5_ThreeQuarter.png) lineups share one orthographic scale.
- [Scale comparison](Renders/Ship_Lineup_L1-L5_Scale.png) shows all five hulls with the Nerisi Explorer Atlantean, L5 crab and 23 m L5 whale. The imported Atlantean mesh measures 1.390 m tall and is scaled to the 1.8 m player reference in the review scene. The crab and whale use their authored size. The reference FBXs and textures are read-only inputs.
- Three-quarter stills show [L1](Renders/Ship_L1_ThreeQuarter.png), [L2](Renders/Ship_L2_ThreeQuarter.png), [L3](Renders/Ship_L3_ThreeQuarter.png), [L4](Renders/Ship_L4_ThreeQuarter.png) and [L5](Renders/Ship_L5_ThreeQuarter.png).

Blender verified all five source/FBX pairs. A second build reproduced the mesh coordinates, face winding, UVs and palette bytes. Before/after SHA-256 hashes matched for all 597 files checked in the creature and character source and Unity asset folders, character selection and UI icons. Unity import, URP material remapping and live station reachability are pending integration checks.
