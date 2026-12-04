# ATL-D06.0.1c — Atlantean male head prototypes

| Study | What to look for |
| --- | --- |
| A / Minimal | Compact oval, upright dot eyes and a small smile. The face reads at a glance and is the youngest-looking of the three. At 64 px the smile and ears carry more of the expression than the eyes. |
| B / Round | Full cheeks, a wider chin, bold brows and rounded eyes with a cream edge. This has the closest cheek and brow shapes to the concept and the strongest face read at 64 px. |
| C / Swept | Taller skull, tapered lower face, tilted almond eyes and higher ear tips. It has the strongest fantasy silhouette and the nose reads most clearly in profile. The common locks cover most of the added crown height. |

[Front lineup](Renders/Lineup_Front.png) ·
[Three-quarter lineup](Renders/Lineup_ThreeQuarter.png) ·
[Concept comparison](Renders/Lineup_Concept.png) ·
[128 px and 64 px contact sheet](Renders/Lineup_GameSize.png)

## Blender source and rebuild

Open [the Blender file](Source/Atlantean_Male_Head_Prototypes.blend) and choose scene
**A | Minimal**, **B | Round**, or **C | Swept**. All three scenes open with the
shared **ThreeQuarter** camera. **Front** and **Side** are in the same camera
collection. The four paint images are packed in the file.

Run from the repository root in PowerShell with Blender 5.3. The environment
setting disables the OptiX disk cache for this shell.

~~~powershell
$env:OPTIX_CACHE_MAXSIZE = '0'
& 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe' --background --factory-startup --python-exit-code 1 --python Art/Characters/Male_v3_Prototypes/Source/build_head_prototypes.py -- --device OPTIX
~~~

The command regenerates the Blender file, nine 1600 × 1600 Cycles portraits,
and the four comparison sheets. Use `--device CPU` on a system without an OptiX
device or omit the device option for automatic selection. Append `--blend-only`
to build the editable file without rendering. Use `--preview` for 512 × 512
test images and contact sheets in `Renders/_Preview`.

## Construction

A parameterized quad cage carries the head, neck and both ears in one closed
surface. The ears branch from openings in the side of the cage and taper around
a shallow bowl. A broad deformation in the front rows gives each nose its
profile. Eyes, brows, smile and cheek curls use a front-projected UV paint map
that fades around the temples. The ears share a separate bowl UV map. The maps
pack flat pigment and an emission mask for the turquoise strokes into four
PNG images. The chestnut lock blockout and two cream bands are the same
Blender objects in all scenes.

The three cameras are orthographic at 0°, 34° and 90°. Each study uses the same
framing, warm area key, broad near-camera fill, faint rim, blue-grey backdrop,
AgX look and exposure.

| Study | Head base / subdivided tris | Hair and bands base / subdivided tris | Total base / subdivided tris |
| --- | ---: | ---: | ---: |
| A | 1,760 / 28,160 | 2,724 / 10,624 | 4,484 / 38,784 |
| B | 1,760 / 28,160 | 2,724 / 10,624 | 4,484 / 38,784 |
| C | 1,760 / 28,160 | 2,724 / 10,624 | 4,484 / 38,784 |

Each control cage has 882 vertices and 880 quads. Blender evaluates the head at
subdivision level 2 and the shared hair at level 1.

## Assessment and verification

The painted faces give the set a consistent level of abstraction. The ear and
cheek motifs carry the Atlantean identity across all three shapes. The approach
is ready for an A/B/C direction choice. The concept still has a more nuanced
smile and stronger ear folds, and the shared blockout limits how much of the
silhouette can vary between studies. B comes closest to the concept overall.
Readability at 128 px and 64 px was assessed from the static portraits.

The headless Blender build checks that every head cage is connected, closed,
all-quad, and shares polygon indices with the other two. The production render
used Cycles OptiX on a GeForce RTX 3060 Laptop GPU in a private Windows desktop
with UOI_IO = False. The saved blend reopened with three scenes and four packed
paint maps. Regenerated cage coordinates, polygon indices and packed paint
bytes matched the saved source exactly. All 13 PNGs passed the resolution and
image data checks and were inspected visually. The repeated GPU renders had
different PNG checksums. Unity and in-game rendering were outside this task.
