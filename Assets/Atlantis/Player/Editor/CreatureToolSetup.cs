using System;
using System.IO;
using System.Linq;
using System.Text;
using Atlantis.Core;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Animations;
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
                Level("Kum Kazıcısı", 0), Level("Resif Kazıcısı", 2000, 1.10f, 1.05f, 1.03f, 1.15f),
                Level("Derinlik Kazıcısı", 3000, 1.25f, 1.10f, 1.10f, 1.3f),
                Companion("Orta Kazıcı", 5000, 1.58f, 1.20f, 1.4f, 3.6f, 0.7f, 6000),
                Ride("Dev Binek Kazıcı", 12000, 1.83f, 1.50f, 1f, 4.5f, 0.9f, 16000));
            var snail = Create("Snail", "creature.snail", "Emici Salyangoz", ExcavationToolKind.Vacuum, ownership,
                Level("Kum Emicisi", 0), Level("Akıntı Emicisi", 1500, 1f, 1.10f, 1.033f, 1.15f),
                Level("Derinlik Emicisi", 2500, 1.05f, 1.20f, 1.10f, 1.3f),
                Companion("Orta Emici", 4000, 3.6f, 1.60f, 3.6f, 3.25f, 0.10f, 7200),
                Ride("Dev Binek Emici", 10000, 3.50f, 1.80f, 3.50f, 3.8f, 0.40f, 21000));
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
            var otherSpecies = (content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>())
                .Where(growth => growth != null && growth.id != crab.id && growth.id != snail.id);
            var allTracks = tracks.Concat(otherSpecies).ToArray();
            if (content.creatureGrowth == null || !content.creatureGrowth.SequenceEqual(allTracks))
            {
                content.creatureGrowth = allTracks;
                EditorUtility.SetDirty(content);
                AssetDatabase.SaveAssetIfDirty(content);
            }

            SetupContactDiggers();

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
                    bool changed = (growth.levels?.Length ?? 0) < levels.Length;
                    if (changed)
                        Array.Resize(ref growth.levels, levels.Length);
                    for (int i = 0; i < levels.Length; i++)
                    {
                        CreatureGrowthLevel existing = growth.levels[i];
                        CreatureGrowthLevel authored = levels[i];
                        if (existing != null && existing.name == authored.name && existing.price == authored.price &&
                            existing.power == authored.power && existing.width == authored.width && existing.speed == authored.speed &&
                            existing.size == authored.size && existing.walkSpeed == authored.walkSpeed &&
                            existing.commandable == authored.commandable && existing.rideable == authored.rideable &&
                            existing.digInterval == authored.digInterval && existing.companionCapacityLitres == authored.companionCapacityLitres)
                            continue;

                        authored.prefab = existing?.prefab;
                        authored.icon = existing?.icon;
                        growth.levels[i] = authored;
                        changed = true;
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

        [MenuItem("Atlantis/Setup Whale")]
        public static void SetupWhale()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Set up whales in Edit Mode with Prefab Mode closed.");

            var content = AssetDatabase.LoadAssetAtPath<GameContent>(EquipmentIconBaker.ContentPath);
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/Atlantis/Content/Models/Materials/Fx_Sediment.mat");
            if (content == null || lit == null || sand == null)
                throw new InvalidOperationException("Whale setup requires GameContent, URP Lit and Fx_Sediment.");

            var growth = AssetDatabase.LoadAssetAtPath<CreatureGrowthDefinition>(WhaleGrowthPath);
            bool newGrowth = growth == null;
            if (newGrowth)
            {
                growth = ScriptableObject.CreateInstance<CreatureGrowthDefinition>();
                growth.id = FleetCreature.WhaleSpeciesId;
                growth.role = CreatureRole.Hauler;
                growth.displayName = growth.shortName = "Balina";
                growth.fleetPrice = 8000;
                growth.levels = new[]
                {
                    Level(1, "Yavru Balina", 0, 4000, 5f),
                    Level(2, "Genç Balina", 4000, 8000, 6f),
                    Level(3, "Yetişkin Balina", 8000, 14000, 7f),
                    Level(4, "Büyük Balina", 15000, 24000, LargeWhaleSpeed),
                    Level(5, "Dev Balina", 30000, 40000, GiantWhaleSpeed)
                };
            }

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                for (int level = 1; level <= CreatureGrowthDefinition.RideLevel; level++)
                {
                    const string basePath = Content + "Whale/Creature_Whale";
                    string path = level == 1 ? basePath : basePath + $"_L{level}";
                    ConfigureModel(path + ".fbx", "Turn");
                    growth.At(level).prefab = BuildWhalePrefab(path, preview, SetUpMaterial(path, lit), sand, level);
                }
                if (newGrowth)
                    AssetDatabase.CreateAsset(growth, WhaleGrowthPath);
                ApplyWhaleGrowthSizes(growth);
                var tracks = content.creatureGrowth ?? Array.Empty<CreatureGrowthDefinition>();
                if (content.FindGrowth(growth.id) != growth)
                {
                    content.creatureGrowth = tracks.Where(track => track != null && track.id != growth.id)
                        .Append(growth).ToArray();
                    EditorUtility.SetDirty(content);
                    AssetDatabase.SaveAssetIfDirty(content);
                }
                Debug.Log("Whale prefabs and Growth_Whale are ready for icon baking.", growth);
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            static CreatureGrowthLevel Level(int level, string name, int price, int capacity, float speed) => new()
            {
                name = name, price = price, companionCapacityLitres = capacity, swimSpeed = speed,
                multiPickup = level >= 3, autoHaul = level >= 4, rideable = level == 5
            };
        }

        private const string WhaleGrowthPath = "Assets/Atlantis/Content/Data/Creatures/Growth_Whale.asset";
        private const float LargeWhaleSpeed = 10f;
        private const float GiantWhaleSpeed = 11f;

        [MenuItem("Atlantis/Update Whale Growth Sizes")]
        public static void UpdateWhaleGrowthSizes()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Update whale growth sizes in Edit Mode.");
            var growth = AssetDatabase.LoadAssetAtPath<CreatureGrowthDefinition>(WhaleGrowthPath);
            if (growth == null)
                throw new InvalidOperationException("Run Setup Whale to create Growth_Whale first.");
            ApplyWhaleGrowthSizes(growth);
            Debug.Log($"Whale lengths updated. L4 cruise {LargeWhaleSpeed:0} m/s, L5 cruise {GiantWhaleSpeed:0} m/s.", growth);
        }

        private static void ApplyWhaleGrowthSizes(CreatureGrowthDefinition growth)
        {
            // Snout-to-fluke dimensions in Art/Creatures/README.md.
            float[] lengths = { 3f, 5f, 8f, 14f, 23f };
            for (int i = 0; i < lengths.Length; i++)
                growth.At(i + 1).size = lengths[i];
            growth.At(4).swimSpeed = LargeWhaleSpeed;
            growth.At(5).swimSpeed = GiantWhaleSpeed;
            EditorUtility.SetDirty(growth);
            AssetDatabase.SaveAssetIfDirty(growth);
        }

        private static GameObject BuildWhalePrefab(string path, UnityEngine.SceneManagement.Scene preview,
            Material bodyMaterial, Material sandMaterial, int level)
        {
            var clips = AssetDatabase.LoadAllAssetsAtPath(path + ".fbx").OfType<AnimationClip>().ToArray();
            string controllerPath = path + ".controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var machine = controller.layers[0].stateMachine;
            foreach (string name in new[] { "Idle", "Swim", "Turn", "Collect", "Deliver" })
            {
                var state = machine.states.FirstOrDefault(child => child.state.name == name).state;
                if (state == null)
                    state = machine.AddState(name);
                state.motion = clips.Single(clip => clip.name == name);
                if (name == "Idle")
                    machine.defaultState = state;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(machine);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);

            var root = new GameObject(Path.GetFileNameWithoutExtension(path));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
            try
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path + ".fbx");
                var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, root.transform);
                if (!model.TryGetComponent(out Animator animator))
                    animator = model.AddComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                animator.fireEvents = false;

                var skin = model.GetComponentsInChildren<SkinnedMeshRenderer>().Single();
                if (skin.sharedMesh.GetBlendShapeIndex("BellyFull") < 0)
                    throw new InvalidOperationException($"Missing BellyFull on {path}.");
                skin.sharedMaterial = bodyMaterial;
                skin.shadowCastingMode = ShadowCastingMode.Off;
                skin.receiveShadows = false;

                var bones = model.GetComponentsInChildren<Transform>();
                var mouth = bones.Single(bone => bone.name == "MouthTip");
                var grip = bones.Single(bone => bone.name == "Grip");
                if (level == CreatureGrowthDefinition.RideLevel)
                    _ = bones.Single(bone => bone.name == "Seat");
                Vector3 forward = Vector3.ProjectOnPlane(mouth.position - grip.position, Vector3.up);
                model.transform.rotation = Quaternion.Inverse(Quaternion.LookRotation(forward, Vector3.up)) * model.transform.rotation;

                var socket = new GameObject("Sand Stream").transform;
                socket.SetParent(mouth, false);
                socket.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(mouth.position - grip.position, Vector3.up),
                    Vector3.up);
                var streamRoot = new GameObject("Sand Particles").transform;
                streamRoot.SetParent(socket, false);
                var stream = streamRoot.gameObject.AddComponent<ParticleSystem>();
                stream.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var main = stream.main;
                main.playOnAwake = false;
                main.loop = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.startSpeed = 0f;
                main.startLifetime = 0.5f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.08f);
                main.startColor = new Color(0.72f, 0.55f, 0.32f, 0.85f);
                main.maxParticles = 2048;
                var shape = stream.shape;
                shape.enabled = false;
                var emission = stream.emission;
                emission.enabled = false;
                streamRoot.GetComponent<ParticleSystemRenderer>().sharedMaterial = sandMaterial;

                var prefab = PrefabUtility.SaveAsPrefabAsset(root, path + ".prefab");
                if (prefab == null)
                    throw new InvalidOperationException($"Could not save {path}.prefab.");
                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(root);
            }
        }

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

        public static void SetupContactDiggers()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Set up contact diggers in Edit Mode with Prefab Mode closed.");

            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (content == null || lit == null)
                throw new InvalidOperationException("Missing GameContent or URP Lit.");

            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                BuildSpecies(content.FindGrowth(CreatureGrowthDefinition.OctopusId), "Octopus");
                BuildSpecies(content.FindGrowth(CreatureGrowthDefinition.LobsterId), "Lobster");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }

            void BuildSpecies(CreatureGrowthDefinition growth, string species)
            {
                if (growth == null || growth.MaxLevel != CreatureGrowthDefinition.RideLevel)
                    throw new InvalidOperationException($"Missing five-level {species} growth asset.");

                bool octopus = growth.id == CreatureGrowthDefinition.OctopusId;
                for (int level = 1; level <= growth.MaxLevel; level++)
                {
                    bool field = level >= CreatureGrowthDefinition.CommandLevel;
                    string suffix = level == 1 ? "" : $"_L{level}";
                    string folder = Content + species;
                    string modelPath = $"{folder}/Creature_{species}{suffix}";
                    string prefabPath = $"{folder}/Tool_{species}{suffix}.prefab";
                    ConfigureModel(modelPath + ".fbx", "DigHold", contactRig: true);
                    var asset = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath + ".fbx");
                    var clips = AssetDatabase.LoadAllAssetsAtPath(modelPath + ".fbx").OfType<AnimationClip>().ToArray();
                    AnimationClip Clip(string name) => clips.Single(clip => clip.name == name);
                    var material = SetUpMaterial(modelPath, lit);

                    var root = new GameObject(Path.GetFileNameWithoutExtension(prefabPath));
                    UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
                    var orientation = new GameObject("Model Orientation").transform;
                    orientation.SetParent(root.transform, false);
                    var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, orientation);
                    var bones = model.GetComponentsInChildren<Transform>(true);
                    Transform Bone(string name) => bones.Single(bone => bone.name == name);
                    Transform grip = Bone("Grip");
                    Transform mouth = Bone("MouthTip");
                    Transform[] tips = octopus
                        ? Enumerable.Range(1, 8).Select(number => Bone($"ArmTip.{number}")).ToArray()
                        : new[] { Bone("ClawTip_R"), Bone("ClawTip_L") };
                    Vector3 forward = (tips[0].position + tips[1].position) * 0.5f - grip.position;
                    if (octopus)
                        forward = tips[0].position - tips[4].position;
                    orientation.rotation = Quaternion.Inverse(
                        Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, Vector3.up), Vector3.up));
                    if (level == CreatureGrowthDefinition.RideLevel)
                        _ = Bone("Seat");

                    if (!model.TryGetComponent(out Animator animator))
                        animator = model.AddComponent<Animator>();
                    animator.applyRootMotion = false;
                    animator.fireEvents = false;
                    animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    animator.runtimeAnimatorController = ContactController($"{folder}/Tool_{species}{suffix}.controller", clips);

                    var skins = model.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    foreach (var skin in skins)
                    {
                        skin.sharedMaterial = material;
                        skin.shadowCastingMode = ShadowCastingMode.Off;
                        skin.receiveShadows = false;
                    }
                    if (field)
                    {
                        var low = skins.Where(skin => skin.name.EndsWith("_LOD1", StringComparison.Ordinal)).ToArray();
                        var high = skins.Except(low).ToArray();
                        if (low.Length != 1 || high.Length != 1)
                            throw new InvalidOperationException($"Expected one primary and one _LOD1 renderer in {modelPath}.");
                        var lod = root.AddComponent<LODGroup>();
                        lod.SetLODs(new[] { new LOD(0.12f, high), new LOD(0.01f, low) });
                        lod.RecalculateBounds();
                    }
                    else if (skins.Length != 1)
                        throw new InvalidOperationException($"Expected one skinned renderer in {modelPath}.");

                    var tool = root.AddComponent<CreatureToolVisual>();
                    tool.Configure(animator, tips[0], Clip("Idle"), Clip("Equip"), Clip("DigStrike"),
                        Clip("DigHold"), leftHand: Bone("Grip_L"), rightHand: Bone("Grip_R"),
                        walkClip: field ? Clip("Walk") : null, swimClip: field ? Clip("Swim") : null);
                    tool.ConfigureContacts(growth.id, tips, mouth, Clip(octopus ? "MultiDig2" : "DualDig"),
                        octopus ? Clip("MultiDig4") : null, octopus && field ? Clip("MultiDig8") : null, Clip("Transfer"),
                        clips.SingleOrDefault(clip => clip.name == "Wait"),
                        field ? clips.SingleOrDefault(clip => clip.name == "Turn") : null,
                        field ? clips.SingleOrDefault(clip => clip.name == "Carry") : null,
                        field ? clips.SingleOrDefault(clip => clip.name == "TurnRight") : null,
                        runClip: field ? Clip("Run") : null);
                    var prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                    if (prefab == null)
                        throw new InvalidOperationException($"Could not save {prefabPath}.");
                    growth.At(level).prefab = prefab;
                    Object.DestroyImmediate(root);
                }
                EditorUtility.SetDirty(growth);
                AssetDatabase.SaveAssetIfDirty(growth);
            }
        }

        private static AnimatorController ContactController(string path, AnimationClip[] clips)
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            var states = controller.layers[0].stateMachine;
            foreach (var clip in clips.Where(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal)))
            {
                var state = states.states.FirstOrDefault(entry => entry.state.name == clip.name).state;
                if (state == null)
                    state = states.AddState(clip.name);
                state.motion = clip;
                if (clip.name == "Idle")
                    states.defaultState = state;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(states);
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssetIfDirty(controller);
            return controller;
        }

        private static void ConfigureModel(string path, string loop, bool contactRig = false)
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
                clip.loopTime = clip.name is "Idle" or "Walk" or "Swim" || clip.name == loop ||
                    contactRig && clip.name is ("MultiDig2" or "MultiDig4" or "MultiDig8" or "DualDig" or "Wait" or "Turn" or "TurnRight" or "Carry" or "Run");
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
