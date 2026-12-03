using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class AtlanteanCharacterSetup
    {
        public const string Content = "Assets/Atlantis/Content/Characters/";
        public const string MalePrefab = Content + "Character_Atlantean_Male.prefab";
        public const string FemalePrefab = Content + "Character_Atlantean_Female.prefab";
        private const string Animations = Content + "Atlantean_Animations.fbx";
        private const string ControllerPath = Content + "Atlantean.controller";
        private static readonly string[] Locomotion = { "Idle", "Walk", "Swim", "SwimIdle" };
        private static readonly string[] Loops = { "HoldCrab", "HoldSnail", "SuckSnail", "Carry", "IdleBlink" };
        private static readonly string[] Sockets =
        {
            "Earring_L", "Earring_R", "Necklace", "Bracelet_L", "Bracelet_R", "Head_Top", "Hair_Ornament", "Belt",
            "Hand_L_Grip", "Hand_R_Grip"
        };

        [MenuItem("Atlantis/Setup Atlantean Characters")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Set up Atlantean characters in Edit Mode with Prefab Mode closed.");

            int headLayer = EnsureHeadLayer();
            string[] models = { Content + "Atlantean_Male.fbx", Content + "Atlantean_Female.fbx", Animations };
            // Try the shared Humanoid mapping first. All three files must use the same animation type.
            if (!models.All(path => ImportModel(path, ModelImporterAnimationType.Human)))
            {
                Debug.LogWarning("Atlantean Humanoid mapping failed. Importing both characters and their clips as Generic.");
                foreach (string path in models)
                    if (!ImportModel(path, ModelImporterAnimationType.Generic))
                        throw new InvalidOperationException($"Invalid Generic avatar for {path}.");
            }

            var clips = AssetDatabase.LoadAllAssetsAtPath(Animations).OfType<AnimationClip>()
                .Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                .ToDictionary(clip => clip.name);
            Shader skinShader = RequireShader("Atlantis/Atlantean Lit");
            Shader bubbleShader = RequireShader("Atlantis/Oxygen Bubble");
            Material bubble = SetMaterial(Content + "Atlantean_Bubble.mat", bubbleShader);
            Scene preview = EditorSceneManager.NewPreviewScene();
            try
            {
                GameObject male = CreateCharacter(models[0], MalePrefab, skinShader, bubble, headLayer, preview, clips["Wave"].length);
                GameObject female = CreateCharacter(models[1], FemalePrefab, skinShader, bubble, headLayer, preview, clips["Wave"].length);
                AnimatorController controller = SetUpController(male.transform.GetChild(0), clips);
                Save(male, MalePrefab, controller);
                Save(female, FemalePrefab, controller);
                AssetDatabase.SaveAssets();
                Debug.Log($"Atlantean characters ready. Rig type: {(male.GetComponent<AtlanteanCharacter>().Rig.isHuman ? "Humanoid" : "Generic")}.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        internal static AtlanteanCharacter Load(string path)
        {
            var body = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (body == null || !body.TryGetComponent(out AtlanteanCharacter character))
                throw new InvalidOperationException($"Missing {path}. Run Atlantis > Setup Atlantean Characters first.");
            return character;
        }

        internal static void RequirePrefabs()
        {
            Load(MalePrefab);
            Load(FemalePrefab);
            foreach (string path in new[] { CreatureToolSetup.CrabPrefab, CreatureToolSetup.SnailPrefab })
            {
                var creature = CreatureToolSetup.LoadPrefab(path).GetComponent<CreatureToolVisual>();
                if (creature == null || creature.LeftGrip == null || creature.RightGrip == null)
                    throw new InvalidOperationException("Run Atlantis > Setup Creature Tools to import the creature hand grips.");
            }
        }

        private static bool ImportModel(string path, ModelImporterAnimationType type)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                throw new InvalidOperationException($"Missing Atlantean model: {path}");
            bool changed = importer.animationType != type || importer.avatarSetup != ModelImporterAvatarSetup.CreateFromThisModel ||
                !importer.importAnimation || !importer.importBlendShapes || !importer.preserveHierarchy ||
                importer.optimizeGameObjects || importer.importCameras || importer.importLights || importer.globalScale != 1f ||
                !importer.useFileScale || importer.materialImportMode != ModelImporterMaterialImportMode.None;
            if (changed)
            {
                importer.animationType = type;
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                importer.importAnimation = importer.importBlendShapes = importer.preserveHierarchy = importer.useFileScale = true;
                importer.optimizeGameObjects = importer.importCameras = importer.importLights = false;
                importer.globalScale = 1f;
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
                importer.SaveAndReimport();
            }

            if (type == ModelImporterAnimationType.Human)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                var names = model.GetComponentsInChildren<Transform>(true).Select(bone => bone.name).ToHashSet();
                HumanDescription description = importer.humanDescription;
                var standardNames = HumanTrait.BoneName;
                var mapping = new List<HumanBone>(standardNames.Length);
                foreach (string standardName in standardNames)
                {
                    string bone = standardName.Replace(" ", "").Replace("Proximal", "1")
                        .Replace("Intermediate", "2").Replace("Distal", "3");
                    if (names.Contains(bone))
                        mapping.Add(new HumanBone { humanName = standardName, boneName = bone, limit = new HumanLimit { useDefaultValues = true } });
                }
                if (!mapping.Select(BoneNames).SequenceEqual(description.human.Select(BoneNames)))
                {
                    description.human = mapping.ToArray();
                    importer.humanDescription = description;
                    importer.SaveAndReimport();
                }
            }

            var configured = importer.clipAnimations;
            var clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = clip.takeName.Split('|')[^1];
                clip.loopTime = Locomotion.Contains(clip.name) || Loops.Contains(clip.name);
                clip.lockRootRotation = clip.lockRootHeightY = clip.lockRootPositionXZ = true;
            }
            if (!configured.Select(ClipSettings).SequenceEqual(clips.Select(ClipSettings)))
            {
                importer.clipAnimations = clips;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Avatar>()
                .Any(avatar => avatar.isValid && avatar.isHuman == (type == ModelImporterAnimationType.Human));

            static (string, string) BoneNames(HumanBone bone) => (bone.humanName, bone.boneName);
            static (string, string, float, float, bool, bool, bool, bool) ClipSettings(ModelImporterClipAnimation clip) =>
                (clip.takeName, clip.name, clip.firstFrame, clip.lastFrame, clip.loopTime,
                    clip.lockRootRotation, clip.lockRootHeightY, clip.lockRootPositionXZ);
        }

        private static GameObject CreateCharacter(string fbx, string prefabPath, Shader lit, Material bubbleMaterial,
            int headLayer, Scene preview, float waveDuration)
        {
            var root = new GameObject(System.IO.Path.GetFileNameWithoutExtension(prefabPath));
            SceneManager.MoveGameObjectToScene(root, preview);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(fbx), root.transform);
            if (!model.TryGetComponent(out Animator animator))
                animator = model.AddComponent<Animator>();
            animator.avatar = AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().First(avatar => avatar.isValid);
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            animator.fireEvents = false;

            Transform[] bones = model.GetComponentsInChildren<Transform>(true);
            Transform Bone(string name) => bones.Single(bone => bone.name == name);
            Vector3 Eyes() => (Bone("LeftEye").position + Bone("RightEye").position) * 0.5f;
            Vector3 front = Vector3.ProjectOnPlane(Eyes() - Bone("Head").position, root.transform.up);
            model.transform.localRotation = Quaternion.Inverse(Quaternion.LookRotation(front, root.transform.up)) *
                model.transform.localRotation;
            var material = CharacterMaterial(fbx[..^4], lit);
            var hiddenSockets = new[] { Bone("Earring_L"), Bone("Earring_R"), Bone("Hair_Ornament"), Bone("Head_Top"), Bone("Necklace") };
            GameObject bubble = Bone("Oxygen_Bubble").gameObject;
            foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>(true))
            {
                bool oxygen = renderer.gameObject == bubble;
                renderer.sharedMaterial = oxygen ? bubbleMaterial : material;
                if (oxygen || renderer.name.StartsWith("Head_", StringComparison.Ordinal) ||
                    hiddenSockets.Any(socket => renderer.transform.IsChildOf(socket)))
                    renderer.gameObject.layer = headLayer;
                if (renderer.name == "Body_Clothing_Hands" || renderer.name.StartsWith("Patterned_Cuff_", StringComparison.Ordinal))
                    renderer.renderingLayerMask = (renderer.renderingLayerMask & ~DiverViewModel.CreatureFillLayer) |
                        DiverViewModel.HandFillLayer;
                if (oxygen)
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            bubble.SetActive(false);
            foreach (Transform accessory in Bone("Head_Top"))
                accessory.gameObject.SetActive(false);
            SplitCollar(Bone("Body_Clothing_Hands").GetComponent<SkinnedMeshRenderer>(), Bone("Neck"), Bone("UpperChest"),
                fbx[..^4], headLayer);

            var anchor = new GameObject("Creature Chest Anchor").transform;
            anchor.SetParent(Bone("UpperChest"), false);
            root.AddComponent<AtlanteanCharacter>().Configure(animator, anchor, Bone("Hand_L_Grip"), Bone("Hand_R_Grip"),
                bubble, Sockets.Select(Bone).ToArray(), root.transform.InverseTransformPoint(Eyes()).z, waveDuration);
            return root;
        }

        private static AnimatorController SetUpController(Transform model, Dictionary<string, AnimationClip> clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            if (controller.layers.Length == 1)
                controller.AddLayer("Arms");
            if (!controller.parameters.Any(parameter => parameter.name == AtlanteanCharacter.StrokeTime))
                controller.AddParameter(AtlanteanCharacter.StrokeTime, AnimatorControllerParameterType.Float);

            var layers = controller.layers;
            var baseLayer = layers[0].stateMachine;
            foreach (string name in Locomotion)
                State(baseLayer, name).motion = clips[name];
            baseLayer.defaultState = State(baseLayer, "Idle");
            var arms = layers[1].stateMachine;
            arms.defaultState = State(arms, "Free");
            foreach (AtlanteanCharacter.Arms pose in Enum.GetValues(typeof(AtlanteanCharacter.Arms)))
                if (pose != AtlanteanCharacter.Arms.Free)
                    State(arms, pose.ToString()).motion = clips[pose.ToString()];
            var strike = State(arms, "DigCrab");
            strike.timeParameter = AtlanteanCharacter.StrokeTime;
            strike.timeParameterActive = true;
            layers[1].avatarMask = SetUpArmsMask(model);
            layers[1].defaultWeight = 0f;
            controller.layers = layers;
            EditorUtility.SetDirty(controller);
            return controller;

            static AnimatorState State(AnimatorStateMachine machine, string name)
            {
                var state = machine.states.FirstOrDefault(child => child.state.name == name).state;
                if (state == null)
                    state = machine.AddState(name);
                EditorUtility.SetDirty(state);
                return state;
            }
        }

        private static AvatarMask SetUpArmsMask(Transform model)
        {
            string path = Content + "Atlantean_Arms.mask";
            var mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
            if (mask == null)
            {
                mask = new AvatarMask();
                AssetDatabase.CreateAsset(mask, path);
            }
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, (AvatarMaskBodyPart)i is AvatarMaskBodyPart.LeftArm or
                    AvatarMaskBodyPart.RightArm or AvatarMaskBodyPart.LeftFingers or AvatarMaskBodyPart.RightFingers);
            Transform[] bones = model.GetComponentsInChildren<Transform>(true);
            var left = bones.Single(bone => bone.name == "LeftShoulder");
            var right = bones.Single(bone => bone.name == "RightShoulder");
            mask.transformCount = bones.Length;
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                mask.SetTransformPath(i, AnimationUtility.CalculateTransformPath(bone, model));
                mask.SetTransformActive(i, bone.IsChildOf(left) || bone.IsChildOf(right));
            }
            EditorUtility.SetDirty(mask);
            return mask;
        }

        private static void SplitCollar(SkinnedMeshRenderer skin, Transform neckBone, Transform upperChestBone,
            string path, int headLayer)
        {
            Mesh source = skin.sharedMesh;
            int neckIndex = Array.IndexOf(skin.bones, neckBone);
            int upperChestIndex = Array.IndexOf(skin.bones, upperChestBone);
            if (neckIndex < 0 || upperChestIndex < 0 || source.subMeshCount != 1)
                throw new InvalidOperationException($"Expected one body material and neck and upper chest weights on {skin.name}.");

            BoneWeight[] weights = source.boneWeights;
            int[] triangles = source.triangles;
            var body = new List<int>();
            var collar = new List<int>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int a = triangles[i], b = triangles[i + 1], c = triangles[i + 2];
                List<int> section = IsCollar(weights[a]) || IsCollar(weights[b]) || IsCollar(weights[c]) ? collar : body;
                section.Add(a);
                section.Add(b);
                section.Add(c);
            }
            if (collar.Count == 0 || body.Count == 0)
                throw new InvalidOperationException($"Could not identify collar triangles on {skin.name}.");

            var collarObject = new GameObject("Neck and Collar Mesh") { layer = headLayer };
            collarObject.transform.SetParent(skin.transform, false);
            var collarSkin = collarObject.AddComponent<SkinnedMeshRenderer>();
            collarSkin.rootBone = skin.rootBone;
            collarSkin.bones = skin.bones;
            collarSkin.localBounds = skin.localBounds;
            collarSkin.sharedMaterial = skin.sharedMaterial;
            collarSkin.sharedMesh = Section(collar, path + "_Neck.asset");
            skin.sharedMesh = Section(body, path + "_Body.asset");

            bool IsCollar(BoneWeight weight) =>
                WeightOn(weight, neckIndex) > 0f || WeightOn(weight, upperChestIndex) >= 0.35f;

            static float WeightOn(BoneWeight weight, int bone) =>
                (weight.boneIndex0 == bone ? weight.weight0 : 0f) + (weight.boneIndex1 == bone ? weight.weight1 : 0f) +
                (weight.boneIndex2 == bone ? weight.weight2 : 0f) + (weight.boneIndex3 == bone ? weight.weight3 : 0f);

            Mesh Section(List<int> indices, string assetPath)
            {
                var remap = new Dictionary<int, int>();
                var vertices = new List<int>();
                for (int i = 0; i < indices.Count; i++)
                {
                    int original = indices[i];
                    if (!remap.TryGetValue(original, out int mapped))
                    {
                        mapped = vertices.Count;
                        remap.Add(original, mapped);
                        vertices.Add(original);
                    }
                    indices[i] = mapped;
                }
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
                if (mesh == null)
                {
                    mesh = new Mesh { name = System.IO.Path.GetFileNameWithoutExtension(assetPath) };
                    AssetDatabase.CreateAsset(mesh, assetPath);
                }
                mesh.Clear();
                mesh.vertices = Select(source.vertices);
                mesh.normals = Select(source.normals);
                mesh.tangents = Select(source.tangents);
                mesh.uv = Select(source.uv);
                mesh.boneWeights = Select(weights);
                mesh.bindposes = source.bindposes;
                mesh.SetTriangles(indices, 0);
                mesh.bounds = source.bounds;
                EditorUtility.SetDirty(mesh);
                return mesh;

                T[] Select<T>(T[] values) => vertices.Select(index => values[index]).ToArray();
            }
        }

        private static Material CharacterMaterial(string prefix, Shader shader)
        {
            var material = SetMaterial(prefix + ".mat", shader);
            SetMap("_BaseMap", "BaseColor", true);
            SetMap("_BumpMap", "Normal", false, TextureImporterType.NormalMap);
            SetMap("_EmissionMap", "Emission", false);
            SetMap("_RoughnessMap", "Roughness", false);
            SetMap("_TintMask", "TintMask", false);
            SetMap("_PatternMask", "PatternMask", false);
            return material;

            void SetMap(string property, string texture, bool srgb, TextureImporterType type = TextureImporterType.Default) =>
                material.SetTexture(property, CreatureToolSetup.ImportTexture(prefix + "_" + texture + ".png", type, srgb));
        }

        private static Material SetMaterial(string path, Shader shader)
        {
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Shader RequireShader(string name)
        {
            Shader shader = Shader.Find(name);
            return shader != null ? shader : throw new InvalidOperationException($"Missing shader {name}.");
        }

        private static void Save(GameObject body, string path, RuntimeAnimatorController controller)
        {
            body.GetComponent<AtlanteanCharacter>().Rig.runtimeAnimatorController = controller;
            if (PrefabUtility.SaveAsPrefabAsset(body, path) == null)
                throw new InvalidOperationException($"Could not save {path}.");
        }

        private static int EnsureHeadLayer()
        {
            int present = LayerMask.NameToLayer(AtlanteanPlayerVisual.HeadLayer);
            if (present >= 0)
                return present;
            const string path = "ProjectSettings/TagManager.asset";
            using var tags = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(path)[0]);
            SerializedProperty layers = tags.FindProperty("layers");
            for (int i = 8; i < layers.arraySize; i++)
            {
                var layer = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(layer.stringValue))
                    continue;
                layer.stringValue = AtlanteanPlayerVisual.HeadLayer;
                tags.ApplyModifiedPropertiesWithoutUndo();
                return i;
            }
            throw new InvalidOperationException("Reserve an unused layer for AtlanteanHead.");
        }
    }
}
