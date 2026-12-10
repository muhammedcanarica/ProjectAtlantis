using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Atlantis.Player.Editor
{
    public static class NerisiSetup
    {
        public const string Folder = "Assets/Atlantis/Content/Characters/Nerisi/";
        public const string Model = Folder + "Nerisi_Explorer.fbx";
        public const string Prefab = Folder + "Character_Nerisi_Explorer.prefab";
        public const string ReefPrefab = Folder + "ReefKeeper/Character_Nerisi_ReefKeeper.prefab";
        private sealed class CharacterAssets
        {
            public readonly string Folder, Prefix, Model, Prefab, Label;
            public readonly bool Reef;

            public CharacterAssets(string folder, string prefix, string model, string prefab, string label, bool reef)
            {
                Folder = folder;
                Prefix = prefix;
                Model = model;
                Prefab = prefab;
                Label = label;
                Reef = reef;
            }

            public string Controller => Folder + Prefix + ".controller";
            public string Mask => Folder + Prefix + "_Equipment.mask";
        }

        private static readonly CharacterAssets Explorer = new(Folder, "Nerisi", Model, Prefab,
            "Nerisi Explorer", false);
        private static readonly CharacterAssets ReefKeeper = new(Folder + "ReefKeeper/", "ReefKeeper",
            Folder + "ReefKeeper/Nerisi_ReefKeeper.fbx", ReefPrefab, "Nerisi Reef Keeper", true);
        private static readonly NerisiClip[] Clips = (NerisiClip[])Enum.GetValues(typeof(NerisiClip));
        private static readonly NerisiClip[] Equipment =
        {
            NerisiClip.CrabHold, NerisiClip.CrabDig, NerisiClip.SnailHold, NerisiClip.SnailSuction,
            NerisiClip.Equip, NerisiClip.Release
        };
        private static readonly string[] Scenes =
        {
            "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity"
        };

        [MenuItem("Atlantis/Setup Nerisi Explorer")]
        public static void Install()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                Enumerable.Range(0, UnityEngine.SceneManagement.SceneManager.sceneCount)
                    .Any(index => UnityEngine.SceneManagement.SceneManager.GetSceneAt(index).isDirty))
                throw new InvalidOperationException("Save open scene changes before setting up Nerisi.");

            var body = InstallCharacter(Explorer);
            var reef = AssetDatabase.LoadAssetAtPath<GameObject>(ReefKeeper.Model) != null
                ? InstallCharacter(ReefKeeper) : null;
            var open = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (string path in Scenes)
                {
                    var scene = EditorSceneManager.OpenScene(path);
                    var visual = scene.GetRootGameObjects()
                        .SelectMany(root => root.GetComponentsInChildren<AtlanteanPlayerVisual>(true)).Single();
                    visual.ConfigureNerisi(body, reef);
                    EditorUtility.SetDirty(visual);
                    EditorSceneManager.MarkSceneDirty(scene);
                    EditorSceneManager.SaveScene(scene);
                }
            }
            finally
            {
                if (open.Length > 0)
                    EditorSceneManager.RestoreSceneManagerSetup(open);
            }
            AssetDatabase.SaveAssets();
            Debug.Log("[ATL-ART05] Nerisi characters registered in Coral Gardens.");
        }

        private static AtlanteanCharacter InstallCharacter(CharacterAssets asset)
        {
            ConfigureModel(asset);
            Material opaque = ConfigureAtlas(asset);
            Material bubble = GetMaterial(asset, "Bubble", "Atlantis/Oxygen Bubble");
            bubble.SetColor("_Tint", asset.Reef ? new Color(0.64f, 0.81f, 0.96f, 1f) :
                new Color(0.51f, 0.81f, 0.91f, 1f));
            bubble.SetFloat("_RimOpacity", 0.46f);
            EditorUtility.SetDirty(bubble);
            return CreateBody(asset, opaque, bubble, asset.Reef ? null : ConfigureGlass());
        }

        private static void ConfigureModel(CharacterAssets asset)
        {
            if (AssetImporter.GetAtPath(asset.Model) is not ModelImporter importer)
                throw new InvalidOperationException("Copy the approved ART02 FBX and four atlas maps to " + Folder);
            importer.animationType = ModelImporterAnimationType.Generic;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.importBlendShapes = true;
            importer.importCameras = false;
            importer.importLights = false;
            importer.importNormals = ModelImporterNormals.Import;
            importer.importTangents = ModelImporterTangents.CalculateMikk;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
            importer.optimizeGameObjects = false;
            importer.preserveHierarchy = true;
            importer.animationCompression = ModelImporterAnimationCompression.Off;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.weldVertices = true;
            importer.isReadable = false;
            importer.SaveAndReimport();
            var clips = importer.defaultClipAnimations;
            if (clips.Length != Clips.Length)
                throw new InvalidOperationException("Expected 19 Nerisi takes. FBX offers " + string.Join(", ", clips.Select(clip => clip.name)));
            foreach (ModelImporterClipAnimation take in clips)
            {
                if (!Enum.TryParse(take.name, out NerisiClip clip))
                    throw new InvalidOperationException("Unexpected FBX take " + take.name);
                take.loopTime = NerisiMotion.IsLoop(clip);
                take.loopPose = false;
                take.keepOriginalOrientation = true;
                take.keepOriginalPositionY = true;
                take.keepOriginalPositionXZ = true;
                take.lockRootRotation = true;
                take.lockRootHeightY = true;
                take.lockRootPositionXZ = true;
            }
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }

        private static Texture2D ImportTexture(CharacterAssets asset, string name, bool color, bool normal = false)
        {
            string path = asset.Folder + asset.Prefix + "_" + name + ".png";
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException("Missing atlas " + path);
            importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = color;
            importer.maxTextureSize = 2048;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.isReadable = false;
            importer.alphaIsTransparency = false;
            importer.alphaSource = name == "MetallicSmoothness" ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            importer.SetPlatformTextureSettings(new TextureImporterPlatformSettings
            {
                name = "Standalone", overridden = true, maxTextureSize = 2048,
                format = normal ? TextureImporterFormat.BC5 : TextureImporterFormat.BC7
            });
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static Material GetMaterial(CharacterAssets asset, string name, string shaderName)
        {
            string path = asset.Folder + asset.Prefix + "_" + name + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException("Missing shader " + shaderName);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
                material.shader = shader;
            return material;
        }

        private static Material ConfigureAtlas(CharacterAssets asset)
        {
            Material material = GetMaterial(asset, "Atlas", "Atlantis/Nerisi Atlas");
            material.SetTexture("_BaseMap", ImportTexture(asset, "BaseColor", true));
            material.SetTexture("_BumpMap", ImportTexture(asset, "Normal", false, true));
            material.SetTexture("_MetallicGlossMap", ImportTexture(asset, "MetallicSmoothness", false));
            material.SetTexture("_EmissionMap", ImportTexture(asset, "Emission", true));
            material.SetColor("_BaseColor", Color.white);
            material.SetColor("_EmissionColor", Color.white * 1.15f);
            material.SetFloat("_Smoothness", 1f);
            material.SetFloat("_Metallic", 1f);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material ConfigureGlass()
        {
            Material material = GetMaterial(Explorer, "LanternGlass", "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", new Color(0.56f, 0.85f, 0.78f, 0.22f));
            material.SetFloat("_Surface", 1);
            material.SetFloat("_SrcBlend", (int)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0);
            material.SetFloat("_Smoothness", 0.63f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
            material.SetShaderPassEnabled("ShadowCaster", false);
            EditorUtility.SetDirty(material);
            return material;
        }

        private static AtlanteanCharacter CreateBody(CharacterAssets asset, Material opaque, Material bubble, Material glass)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(asset.Model);
            var controller = CreateController(asset, prefab);
            AssetDatabase.SaveAssets();
            var parent = new GameObject(asset.Label);
            try
            {
                GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
                Animator rig = model.GetComponent<Animator>();
                if (rig == null || rig.avatar == null || !rig.avatar.isValid || rig.avatar.isHuman)
                    throw new InvalidOperationException($"The Nerisi FBX requires a valid Generic avatar: Animator={rig != null}, Avatar={rig?.avatar}, valid={rig?.avatar?.isValid}");
                rig.runtimeAnimatorController = controller;
                rig.applyRootMotion = false;
                rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var skeleton = model.GetComponentsInChildren<Transform>(true);
                Transform Bone(string name)
                {
                    var found = skeleton.Where(item => item.name == name || item.name == name.Replace('.', '_')).ToArray();
                    return found.Length == 1 ? found[0] :
                        throw new InvalidOperationException("Missing or ambiguous Nerisi bone " + name + ": " +
                            string.Join(", ", skeleton.Select(item => item.name)));
                }

                int headLayer = LayerMask.NameToLayer(AtlanteanPlayerVisual.HeadLayer);
                if (headLayer < 0)
                    throw new InvalidOperationException("The existing AtlanteanHead layer is missing.");
                SkinnedMeshRenderer eyes = null;
                GameObject membrane = null;
                foreach (var skin in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    bool film = skin.name.StartsWith("Oxygen", StringComparison.Ordinal) ||
                        skin.name.EndsWith("_OxygenFilm", StringComparison.Ordinal);
                    bool lantern = skin.name.StartsWith("Lantern", StringComparison.Ordinal);
                    skin.sharedMaterial = film ? bubble : lantern ? glass : opaque;
                    if (film || lantern)
                        skin.shadowCastingMode = ShadowCastingMode.Off;
                    if (film || skin.name == asset.Prefix + "_Eyes" || skin.name == asset.Prefix + "_Head" ||
                        skin.name == asset.Prefix + (asset.Reef ? "_Crown" : "_Hood"))
                        skin.gameObject.layer = headLayer;
                    if (skin.name == asset.Prefix + "_Eyes")
                        eyes = skin;
                    if (film)
                        membrane = skin.gameObject;
                    if (skin.name == asset.Prefix + "_Body")
                        skin.renderingLayerMask |= DiverViewModel.HandFillLayer;
                }
                if (eyes == null || membrane == null ||
                    new[] { "Mutlu", "Şaşkın", "Kızgın", "Üzgün" }.Any(shape => NerisiMotion.FindExpression(eyes.sharedMesh, shape) < 0))
                    throw new InvalidOperationException("Nerisi's oxygen membrane and four expression channels are required.");

                Vector3 eye = parent.transform.InverseTransformPoint(eyes.bounds.center);
                if (Mathf.Abs(eye.z) < 0.05f || eye.y < 0.75f || eye.y > 1.08f)
                    throw new InvalidOperationException($"Unexpected model eye point {eye:F3}. Inspect FBX units and orientation.");
                if (eye.z < 0f)
                {
                    model.transform.localRotation = Quaternion.Euler(0, 180, 0);
                    eye.z = -eye.z;
                }

                Transform Support(string side)
                {
                    Transform hand = Bone("Hand." + side);
                    Transform source = Bone("PalmContact." + side);
                    var grip = new GameObject("Hand_" + side + "_Grip").transform;
                    grip.SetParent(hand, false);
                    grip.position = source.position;
                    grip.rotation = source.rotation;
                    return grip;
                }

                var left = Support("L");
                var right = Support("R");
                if (left.position.x > right.position.x)
                    (left, right) = (right, left);
                string l = left.parent == Bone("Hand.L") ? "L" : "R";
                string r = l == "L" ? "R" : "L";
                Transform[] Leg(string side) => new[] { Bone("Thigh." + side), Bone("Shin." + side), Bone("Foot." + side) };
                Transform[] Digits(string side) => new[] { Bone("Middle_01." + side), Bone("Thumb_01." + side),
                    Bone("Index_01." + side), Bone("Outer_01." + side) };
                Transform[] sockets = { Bone("Tool.Crab"), Bone("Tool.Snail"), Bone("Shell"), Bone("Lantern") };
                membrane.SetActive(false);
                var motion = parent.AddComponent<NerisiMotion>();
                motion.Configure(rig, eyes, Bone("Hips"), Leg(l), Leg(r), Digits(l), Digits(r), eye.y);
                parent.AddComponent<AtlanteanCharacter>().Configure(rig, Bone("Chest"), left, right, membrane, sockets,
                    eye.z + 0.034f, controller.animationClips.Single(clip => clip.name == "Wave").length);
                GameObject result = PrefabUtility.SaveAsPrefabAsset(parent, asset.Prefab);
                Debug.Log($"[ATL-ART05] {asset.Label}, Generic rig, eye height {eye.y:F3} m, forward {eye.z:F3} m, " +
                    $"avatar {rig.avatar.name}, 19 source takes.");
                return result.GetComponent<AtlanteanCharacter>();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(parent);
            }
        }

        private static AnimatorController CreateController(CharacterAssets asset, GameObject model)
        {
            var imported = AssetDatabase.LoadAllAssetsAtPath(asset.Model).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(clip => clip.name, StringComparer.Ordinal);
            if (Clips.Any(clip => !imported.ContainsKey(clip.ToString())))
                throw new InvalidOperationException("Missing named clips: " + string.Join(", ", imported.Keys));
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(asset.Controller);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(asset.Controller);

            var arms = AssetDatabase.LoadAssetAtPath<AvatarMask>(asset.Mask);
            if (arms == null)
            {
                arms = new AvatarMask { name = "Nerisi Equipment" };
                AssetDatabase.CreateAsset(arms, asset.Mask);
            }
            arms.transformCount = 0;
            arms.AddTransformPath(model.transform, true);
            for (int i = 0; i < arms.transformCount; i++)
            {
                string bone = arms.GetTransformPath(i).Split('/').Last();
                arms.SetTransformActive(i, new[] { "Clavicle", "UpperArm", "Forearm", "Hand", "Thumb", "Index", "Middle", "Outer", "PalmContact" }
                    .Any(prefix => bone.StartsWith(prefix, StringComparison.Ordinal)));
            }
            EditorUtility.SetDirty(arms);

            if (!controller.parameters.Any(item => item.name == NerisiMotion.StrideParameter))
                controller.AddParameter(NerisiMotion.StrideParameter, AnimatorControllerParameterType.Float);
            if (!controller.parameters.Any(item => item.name == NerisiMotion.BiteParameter))
                controller.AddParameter(NerisiMotion.BiteParameter, AnimatorControllerParameterType.Float);
            if (controller.layers.Length == 0)
                controller.AddLayer("Base Layer");
            if (!controller.layers.Any(layer => layer.name == NerisiMotion.EquipmentLayer))
                controller.AddLayer(NerisiMotion.EquipmentLayer);
            var layers = controller.layers;
            var equipment = layers[1];
            equipment.avatarMask = arms;
            equipment.defaultWeight = 0f;
            controller.layers = layers;

            AnimatorState Bind(AnimatorStateMachine machine, NerisiClip clip)
            {
                string name = clip.ToString();
                AnimatorState state = machine.states.FirstOrDefault(entry => entry.state.name == name).state ??
                    machine.AddState(name, new Vector3(250 + (int)clip % 4 * 210, 50 + (int)clip / 4 * 60));
                state.motion = imported[name];
                return state;
            }
            foreach (NerisiClip clip in Clips)
                Bind(layers[0].stateMachine, clip);
            foreach (NerisiClip clip in Equipment)
                Bind(equipment.stateMachine, clip);
            layers[0].stateMachine.defaultState = Bind(layers[0].stateMachine, NerisiClip.Idle);
            foreach (NerisiClip clip in new[] { NerisiClip.Walk, NerisiClip.Run })
            {
                var state = Bind(layers[0].stateMachine, clip);
                state.speedParameter = NerisiMotion.StrideParameter;
                state.speedParameterActive = true;
            }
            var dig = Bind(equipment.stateMachine, NerisiClip.CrabDig);
            dig.timeParameter = NerisiMotion.BiteParameter;
            dig.timeParameterActive = true;
            EditorUtility.SetDirty(controller);
            return controller;
        }
    }
}
