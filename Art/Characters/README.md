# Atlantean characters

## Status (2026-12-05): character modelling deferred

Final 3D character modelling is **deferred to the last development phase** of the game. The approved concept (`docs/references/Atlantean_Character_Concept_v1.png`) and the Art Bible stay valid and unchanged; only the 3D translation is postponed.

No image-to-3D or model-generation tool (TRELLIS.2, ComfyUI, etc.) is installed for now. The option study is kept in `docs/research/ATL-D06.0.1_ImageTo3D.md`.

### Rejected attempts (archived, not deleted)

| Attempt | Method | Verdict | Archive |
|---|---|---|---|
| v1 (ATL-D06.0.1) | Assembled primitives, full body + rig | Toy/doll look | `Archive/D06.0.1_v1_rejected/` |
| v2 (ATL-D06.0.1b) | Scripted subdivision cage, realistic eyes/skin | Creepy, artificial | `Archive/D06.0.1b_v2_rejected/` |
| v3 (ATL-D06.0.1c) | Scripted stylized head prototypes A/B/C | Toy-like, far from concept | `Archive/D06.0.1c_v3_rejected/` |

Paths inside the archived READMEs refer to their old locations.

### What stays in the game

- The Unity FBX files in `Assets/Atlantis/Content/Characters/` are a **temporary placeholder** body. They are not visually accepted.
- The working first-person infrastructure stays: hands, IK grips holding the crab and snail, body and oxygen bubble (`AtlanteanCharacter.cs`, `AtlanteanCharacterSetup.cs`). A future accepted character must keep the same Humanoid rig and grip sockets.
