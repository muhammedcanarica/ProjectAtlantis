using System;
using System.IO;
using System.Linq;
using System.Text;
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

        public static string GrowthPrefabPath(ExcavationToolKind kind, int level)
        {
            string basePath = kind == ExcavationToolKind.Shovel ? CrabPrefab : SnailPrefab;
            return level == 1 ? basePath : basePath.Replace(".prefab", $"_L{level}.prefab");
        }

        [MenuItem("Atlantis/Export Growth Chime")]
        public static void ExportGrowthChime()
        {
            AudioClip clip = ProceduralAudio.CreatureGrowth;
            var samples = new float[clip.samples * clip.channels];
            if (!clip.GetData(samples, 0))
                throw new InvalidOperationException("Could not read the growth chime samples.");

            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Reports", "D06.1"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "Buyume_Sesi.wav");
            const short bitsPerSample = 16;
            int blockAlign = clip.channels * sizeof(short);
            int dataSize = samples.Length * sizeof(short);
            using (var writer = new BinaryWriter(File.Create(path)))
            {
                writer.Write(Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(36 + dataSize);
                writer.Write(Encoding.ASCII.GetBytes("WAVE"));
                writer.Write(Encoding.ASCII.GetBytes("fmt "));
                writer.Write(16);
                writer.Write((short)1); // PCM
                writer.Write((short)clip.channels);
                writer.Write(clip.frequency);
                writer.Write(clip.frequency * blockAlign);
                writer.Write((short)blockAlign);
                writer.Write(bitsPerSample);
                writer.Write(Encoding.ASCII.GetBytes("data"));
                writer.Write(dataSize);
                foreach (float sample in samples)
                    writer.Write((short)Mathf.Clamp(Mathf.RoundToInt(sample * 32768f), short.MinValue, short.MaxValue));
            }
            Debug.Log($"Exported growth chime to {path}");
        }

        [MenuItem("Atlantis/Setup Creature Growth")]
        public static void SetupGrowth()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Set up creature growth in Edit Mode.");

            const string data = "Assets/Atlantis/Content/Data";
            const string folder = data + "/Creatures";
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(data + "/GameContent.asset");
            var ownership = content != null ? content.FindUpgrade(UpgradeStat.Vacuum) : null;
            if (ownership == null || ownership.id != "upgrade.vacuum" || ownership.At(CreatureGrowthDefinition.OwnershipLevel) == null)
                throw new InvalidOperationException("GameContent must reference the vacuum upgrade with its ownership level.");

            if (!AssetDatabase.IsValidFolder(folder))
                AssetDatabase.CreateFolder(data, "Creatures");
            var crab = Create("Crab", "creature.crab", "Kazıcı Yengeç", ExcavationToolKind.Shovel, null,
                // Prices ≈ two minutes of measured active income at the previous level (TDD §27).
                Level("Kum Kazıcısı", 0), Level("Resif Kazıcısı", 2000, 1.35f, 1.2f, 1.2f, 1.15f),
                Level("Derinlik Kazıcısı", 3000, 1.75f, 1.4f, 1.4f, 1.3f),
                Companion("Orta Kazıcı", 5000, 1.75f, 1.4f, 1.4f, 3.6f, 0.7f, 300),
                Ride("Dev Binek Kazıcı", 12000, 3.2f, 2.6f, 1f, 4.5f, 0.9f, 1500));
            var snail = Create("Snail", "creature.snail", "Emici Salyangoz", ExcavationToolKind.Vacuum, ownership,
                Level("Kum Emicisi", 0), Level("Akıntı Emicisi", 1500, 1.3f, 1.2f, 1.25f, 1.15f),
                Level("Derinlik Emicisi", 2500, 1.6f, 1.45f, 1.5f, 1.3f),
                Companion("Orta Emici", 4000, 1.6f, 1.45f, 1.5f, 3.25f, 0.10f, 600),
                Ride("Dev Binek Emici", 10000, 2.6f, 2.3f, 1.8f, 3.8f, 0.10f, 3000));
            var tracks = new[] { crab, snail };
            foreach (var growth in tracks)
            {
                bool changed = false;
                for (int level = 1; level <= Mathf.Min(growth.MaxLevel, CreatureGrowthDefinition.RideLevel); level++)
                {
                    CreatureGrowthLevel dataAtLevel = growth.At(level);
                    string path = GrowthPrefabPath(growth.kind, level);
                    GameObject prefab = level == CreatureGrowthDefinition.RideLevel
                        ? AssetDatabase.LoadAssetAtPath<GameObject>(path) : LoadPrefab(path);
                    if (prefab == null)
                        continue;
                    if (dataAtLevel.prefab == prefab)
                        continue;
                    dataAtLevel.prefab = prefab;
                    changed = true;
                }
                if (changed)
                {
                    EditorUtility.SetDirty(growth);
                    AssetDatabase.SaveAssetIfDirty(growth);
                }
            }
            if (content.creatureGrowth == null || !content.creatureGrowth.SequenceEqual(tracks))
            {
                content.creatureGrowth = tracks;
                EditorUtility.SetDirty(content);
                AssetDatabase.SaveAssetIfDirty(content);
            }

            static CreatureGrowthLevel Level(string name, int price, float power = 1f, float width = 1f,
                float speed = 1f, float size = 1f) => new()
                { name = name, price = price, power = power, width = width, speed = speed, size = size };

            static CreatureGrowthLevel Companion(string name, int price, float power, float width,
                float speed, float walkSpeed, float interval, int capacity)
            {
                var level = Level(name, price, power, width, speed, 1.625f);
                level.commandable = true;
                level.walkSpeed = walkSpeed;
                level.digInterval = interval;
                level.companionCapacityLitres = capacity;
                return level;
            }

            static CreatureGrowthDefinition Create(string file, string id, string displayName, ExcavationToolKind kind,
                EquipmentUpgradeDefinition ownership, params CreatureGrowthLevel[] levels)
            {
                string path = $"{folder}/Growth_{file}.asset";
                var growth = AssetDatabase.LoadAssetAtPath<CreatureGrowthDefinition>(path);
                if (growth != null)
                {
                    bool changed = growth.levels.Length < levels.Length;
                    if (changed)
                    {
                        int previousCount = growth.levels.Length;
                        Array.Resize(ref growth.levels, levels.Length);
                        Array.Copy(levels, previousCount, growth.levels, previousCount, levels.Length - previousCount);
                    }
                    for (int level = 1; level <= Mathf.Min(growth.MaxLevel, levels.Length); level++)
                    {
                        CreatureGrowthLevel existing = growth.At(level);
                        var authored = levels[level - 1];
                        if (authored.rideable && existing != null)
                        {
                            changed |= !existing.rideable || !existing.commandable;
                            existing.rideable = existing.commandable = true;
                        }
                        else if (authored.commandable)
                        {
                            authored.prefab = existing?.prefab;
                            authored.icon = existing?.icon;
                            growth.levels[level - 1] = authored;
                            changed = true;
                        }
                        else if (existing.price != authored.price)
                        {
                            existing.price = authored.price;
                            changed = true;
                        }
                    }
                    if (changed)
                    {
                        EditorUtility.SetDirty(growth);
                        AssetDatabase.SaveAssetIfDirty(growth);
                    }
                    return growth;
                }
                growth = ScriptableObject.CreateInstance<CreatureGrowthDefinition>();
                growth.id = id;
                growth.displayName = displayName;
                growth.kind = kind;
                growth.ownership = ownership;
                growth.levels = levels;
                AssetDatabase.CreateAsset(growth, path);
                return growth;
            }

            static CreatureGrowthLevel Ride(string name, int price, float power, float width,
                float speed, float walkSpeed, float interval, int capacity)
            {
                var level = Companion(name, price, power, width, speed, walkSpeed, interval, capacity);
                level.rideable = true;
                return level;
            }
        }

        [MenuItem("Atlantis/Setup Creature Tools")]
        public static void Setup() => Setup(1);

        [MenuItem("Atlantis/Setup Rideable Creature Tools")]
        public static void SetupRideable() => Setup(CreatureGrowthDefinition.RideLevel);

        private static void Setup(int firstLevel)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Set up creature tools in Edit Mode with Prefab Mode closed.");

            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null)
                throw new InvalidOperationException("Missing URP Lit.");

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                const string crabModel = Content + "Crab/Creature_DiggerCrab";
                const string snailModel = Content + "Snail/Creature_SuctionSnail";
                Material crabMaterial = firstLevel == 1 ? SetUpMaterial(crabModel, lit) : null;
                for (int level = firstLevel; level <= CreatureGrowthDefinition.RideLevel; level++)
                {
                    string suffix = level == 1 ? "" : $"_L{level}";
                    bool companion = level >= CreatureGrowthDefinition.CommandLevel;
                    string crab = crabModel + suffix;
                    Build(GrowthPrefabPath(ExcavationToolKind.Shovel, level), crab,
                        companion ? SetUpMaterial(crab, lit) : crabMaterial, "DigStrike", "DigHold", null, level);
                    string snail = snailModel + suffix;
                    Build(GrowthPrefabPath(ExcavationToolKind.Vacuum, level), snail,
                        SetUpMaterial(snail, lit), "SuckStart", "SuckLoop", "SuckStop", level);
                }
                Debug.Log("Creature tools are ready for icon baking and scene rebuilds.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            void Build(string prefabPath, string modelPath, Material material, string start, string loop, string stop,
                int level)
            {
                ConfigureModel(modelPath + ".fbx", loop);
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
                if (level == CreatureGrowthDefinition.RideLevel && bones.Count(bone => bone.name == "Seat") != 1)
                    throw new InvalidOperationException($"Expected one Seat socket in {modelPath}.");
                bool companion = level >= CreatureGrowthDefinition.CommandLevel;
                bool snail = stop != null;
                Transform tip = Bone(snail ? "MouthTip" : "ClawTip");
                Transform parent = tip.parent;
                var socket = new GameObject(snail ? "Mouth Socket" : "Claw Socket").transform;
                socket.SetParent(parent, false);
                // Blender's primary FBX bone axis is +Y. Expose a +Z axis for the effects and aiming code.
                Vector3 forward = snail ? tip.position - parent.position : tip.up;
                socket.SetPositionAndRotation(tip.position, Quaternion.LookRotation(forward, root.transform.up));
                if (snail)
                    FaceForward(forward);
                else
                    FaceForward((Bone("Scoop.R").position + Bone("Scoop.L").position) * 0.5f - Bone("Grip").position);
                root.AddComponent<CreatureToolVisual>().Configure(animator, socket, Clip("Idle"), Clip("Equip"),
                    Clip(start), Clip(loop), snail ? Clip(stop) : null, Bone("Grip_L"), Bone("Grip_R"),
                    companion ? Clip("Walk") : null, companion ? Clip("Swim") : null);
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
                clip.loopTime = clip.name is "Idle" or "Walk" or "Swim" || clip.name == loop;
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

        internal static Texture2D ImportTexture(string path, TextureImporterType type, bool srgb)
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
