using System;
using System.IO;
using System.Linq;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class CreatureToolSetup
    {
        private const string Content = "Assets/Atlantis/Content/Creatures/";
        public const string CrabPrefab = Content + "Crab/Tool_Crab.prefab";
        public const string SnailPrefab = Content + "Snail/Tool_Snail.prefab";

        [MenuItem("Atlantis/Setup Creature Tools")]
        public static void Setup()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Set up creature tools in Edit Mode with Prefab Mode closed.");

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
                throw new InvalidOperationException("Missing URP Lit.");

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                Build(CrabPrefab, "Creature_DiggerCrab", lit, "DigStrike", "DigHold", null);
                Build(SnailPrefab, "Creature_SuctionSnail", lit, "SuckStart", "SuckLoop", "SuckStop");
                Debug.Log("Creature tools are ready for icon baking and scene rebuilds.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            void Build(string prefabPath, string name, Shader shader, string start, string loop, string stop)
            {
                string modelPath = Path.GetDirectoryName(prefabPath).Replace('\\', '/') + "/" + name;
                ConfigureModel(modelPath + ".fbx", loop);
                Material material = SetUpMaterial(modelPath, shader);
                var modelAsset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath + ".fbx");
                var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath + ".fbx").OfType<AnimationClip>().ToArray();
                AnimationClip Clip(string clipName) => clips.Single(clip => clip.name == clipName);

                var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
                var visual = new GameObject("Model Orientation").transform;
                visual.SetParent(root.transform, false);
                var model = (GameObject)PrefabUtility.InstantiatePrefab(modelAsset, visual);
                // Unity's fake-null defeats ??, so test with TryGetComponent.
                if (!model.TryGetComponent(out Animator animator))
                    animator = model.AddComponent<Animator>();
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.fireEvents = false;

                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
                skin.sharedMaterial = material;
                skin.shadowCastingMode = ShadowCastingMode.Off;
                skin.receiveShadows = false;

                var bones = model.GetComponentsInChildren<Transform>();
                Transform Bone(string boneName) => bones.Single(bone => bone.name == boneName);
                bool snail = stop != null;
                Transform parent = Bone(snail ? "Mouth" : "Scoop.R");
                var socket = new GameObject(snail ? "Mouth Socket" : "Claw Socket").transform;
                socket.SetParent(parent, false);
                if (snail)
                {
                    Vector3 lips = (Bone("Lip.01").position + Bone("Lip.05").position) * 0.5f;
                    Vector3 forward = lips - parent.position;
                    socket.SetPositionAndRotation(lips, Quaternion.LookRotation(forward, root.transform.up));
                    FaceForward(forward);
                }
                else
                {
                    socket.localPosition = Bone("Hinge.R").localPosition * 1.75f;
                    FaceForward((Bone("Scoop.R").position + Bone("Scoop.L").position) * 0.5f - Bone("Grip").position);
                }
                root.AddComponent<CreatureToolVisual>().Configure(animator, socket, Clip("Idle"), Clip("Equip"),
                    Clip(start), Clip(loop), snail ? Clip(stop) : null);
                if (PrefabUtility.SaveAsPrefabAsset(root, prefabPath) == null)
                    throw new InvalidOperationException($"Could not save {prefabPath}.");
                Object.DestroyImmediate(root);

                void FaceForward(Vector3 forward)
                {
                    Vector3 flat = Vector3.ProjectOnPlane(forward, root.transform.up);
                    visual.localRotation = Quaternion.Inverse(Quaternion.LookRotation(flat, root.transform.up));
                }
            }
        }

        private static void ConfigureModel(string path, string loop)
        {
            if (AssetImporter.GetAtPath(path) is not ModelImporter model)
                throw new InvalidOperationException($"Missing creature model {path}.");

            if (model.animationType != ModelImporterAnimationType.Generic || !model.importAnimation ||
                model.importCameras || model.importLights || model.globalScale != 1f || !model.useFileScale ||
                model.optimizeGameObjects || model.materialImportMode != ModelImporterMaterialImportMode.None)
            {
                model.animationType = ModelImporterAnimationType.Generic;
                model.importAnimation = true;
                model.importCameras = model.importLights = false;
                model.globalScale = 1f;
                model.useFileScale = true;
                model.optimizeGameObjects = false;
                model.materialImportMode = ModelImporterMaterialImportMode.None;
                model.SaveAndReimport();
            }

            var configured = model.clipAnimations;
            var clips = model.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                // The FBX takes already carry the inclusive ranges from the art README.
                clip.name = clip.takeName.Split('|')[^1];
                clip.loopTime = clip.name == "Idle" || clip.name == loop;
            }
            if (!configured.Select(ClipSettings).SequenceEqual(clips.Select(ClipSettings)))
            {
                model.clipAnimations = clips;
                model.SaveAndReimport();
            }

            static (string, string, float, float, bool) ClipSettings(ModelImporterClipAnimation clip) =>
                (clip.takeName, clip.name, clip.firstFrame, clip.lastFrame, clip.loopTime);
        }

        private static Material SetUpMaterial(string modelPath, Shader lit)
        {
            Texture2D baseMap = ImportTexture(modelPath + "_BaseColor.png", TextureImporterType.Default, true);
            Texture2D normal = ImportTexture(modelPath + "_Normal.png", TextureImporterType.NormalMap, false);
            string roughness = modelPath + "_Roughness.png";
            ImportTexture(roughness, TextureImporterType.Default, false);

            string path = modelPath + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(lit);
                AssetDatabase.CreateAsset(material, path);
            }
            material.shader = lit;
            material.SetColor("_BaseColor", Color.white);
            material.SetTexture("_BaseMap", baseMap);
            material.SetTexture("_BumpMap", normal);
            material.EnableKeyword("_NORMALMAP");
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", MeanSmoothness(roughness));
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssetIfDirty(material);
            return material;
        }

        private static Texture2D ImportTexture(string path, TextureImporterType type, bool srgb)
        {
            if (AssetImporter.GetAtPath(path) is not TextureImporter importer)
                throw new InvalidOperationException($"Missing creature texture {path}.");
            if (importer.textureType != type || importer.sRGBTexture != srgb || importer.convertToNormalmap)
            {
                importer.textureType = type;
                importer.sRGBTexture = srgb;
                importer.convertToNormalmap = false;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        private static float MeanSmoothness(string path)
        {
            var image = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!image.LoadImage(File.ReadAllBytes(path)))
                    throw new InvalidOperationException($"Could not read roughness map {path}.");
                Color32[] pixels = image.GetPixels32();
                // Sample on a regular grid. Use a material scalar so the runtime needs two textures.
                int sum = 0, count = 0;
                for (int y = 4; y < image.height; y += 8)
                for (int x = 4; x < image.width; x += 8)
                {
                    sum += pixels[y * image.width + x].r;
                    count++;
                }
                return 1f - sum / (255f * count);
            }
            finally
            {
                Object.DestroyImmediate(image);
            }
        }

        internal static GameObject LoadPrefab(string path) =>
            AssetDatabase.LoadAssetAtPath<GameObject>(path) ??
                throw new InvalidOperationException($"Missing {path}. Run Atlantis > Setup Creature Tools first.");

        internal static void RequirePrefabs()
        {
            LoadPrefab(CrabPrefab);
            LoadPrefab(SnailPrefab);
        }

        internal static GameObject Place(string path, Transform parent)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(LoadPrefab(path), parent);
            foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = parent.gameObject.layer;
            return instance;
        }
    }
}
