# ATL-D06.0.1b · Atlantean male head

This Blender study covers the head, face, ears, and neck stub. The source starts from an empty scene and generates both the editable head cage and the studio setup.

## Rebuild

Run from the repository root in PowerShell with Blender 5.3.

```powershell
$blender = 'C:\Program Files (x86)\Steam\steamapps\common\Blender\blender.exe'
Push-Location 'Art/Characters/Male_v2'
try {
    & $blender --background --factory-startup --python-exit-code 1 --python 'Source/build_male_head.py' -- --device OPTIX --jaw-test
    if ($LASTEXITCODE -ne 0) { throw "Blender exited with code $LASTEXITCODE" }
} finally {
    Pop-Location
}
```

`--device CPU` uses the same Cycles scene and seed on a machine without OptiX. Add `--preview` for 640 × 640 previews of the front and three-quarter views. A partial `--views` build saves the new scene and leaves omitted renders and comparisons stale. Run the full command above to refresh the complete set. `--comparison-only` rebuilds the three panels from the existing PNGs and the repository concept. `--jaw-test` adds neutral and open-mouth close-ups after saving the neutral scene.

Open [Atlantean_Male_Head.blend](Source/Atlantean_Male_Head.blend) in Blender to inspect the cage in Edit Mode, choose a camera, or rerender. Both pigment masks are packed in the file. The approved concept is read by the comparison step only. The saved render path is relative to the blend file.

## Geometry and materials

| Geometry | Base triangles | Evaluated triangles |
| --- | ---: | ---: |
| Head, face, ears, and neck | 7,588 | 122,752 |
| Both eyes | 12,672 | 12,672 |
| Both clear corneas | 3,648 | 3,648 |
| Both brows | 520 | 8,064 |
| **Total** | **24,428** | **147,136** |

- The connected skin cage has 3,838 vertices and 3,710 quads out of 3,878 faces. The build checks connectivity, the two intentional eyelid openings, and the absence of n-gons. Catmull–Clark subdivision is set to level 2. Separate upper and lower lip arcs turn inward through supporting loops to a recessed quad wall.
- Skin uses a warm painted complexion, subsurface scattering, and a fine, low-amplitude bump. Skin roughness varies within a nominal 0.52–0.65 range. The brows sit in shallow relief on the skin. The scalp is a matte stubble shader. Separate face and ear UV layers and surface weights keep the cyan markings attached as the head rotates.
- The corneas sit 0.042 Blender units behind the sampled skin brow. The eye openings are rounder, with visible ivory sclera and an elevated gaze. Front-facing rays through the iris centers measured 18–19% upper-lid coverage. A small glint is painted in iris UV space, overlaid with a soft physical corneal reflection.

## Renders

The five portraits are 1600 × 1600 Cycles PNGs made with the same soft key, fill and rim setup.

- [Front](Renders/Head_Front.png)
- [Profile](Renders/Head_Side.png)
- [Back](Renders/Head_Back.png)
- [Three-quarter](Renders/Head_ThreeQuarter.png)
- [Opposite three-quarter](Renders/Head_ThreeQuarter_Left.png)
- [Three-quarter comparison](Renders/Concept_Comparison.png), [front comparison](Renders/Concept_Comparison_Front.png), and [profile comparison](Renders/Concept_Comparison_Profile.png) show the concept on the left and the corresponding render on the right. The front and profile use the male turnaround sketches at approximately the same eye-to-chin scale. The profile sketch is mirrored to match the camera direction.
- [Neutral mouth](Renders/Test_JawNeutral.png) and [temporary jaw-open test](Renders/Test_JawOpen.png) are 960 × 960 close-ups. The temporary shape key exercises the lip loops and lining. The saved model opens in the neutral pose.

## Review notes

The concept's three-quarter portrait looks further to the right and has a taller visible opening on the far eye. The model has a more defined jaw underside and a deeper eye socket in profile. The subtle lip vermilion remains visible around the smile. The sculpt's ear tips sit higher in the front turnaround, and the UV curls are an interpretation of the drawn marks. The broad scalp area reflects the short shading used for this stage.

The jaw-open image validates a single deformation of the skin cage and lined cavity. Teeth, tongue, production deformation, and production UVs remain future work. Final likeness and age read require visual approval.
