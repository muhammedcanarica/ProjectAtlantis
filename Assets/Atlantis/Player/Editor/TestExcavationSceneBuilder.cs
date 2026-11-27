using System;
using System.Collections.Generic;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Atlantis.Player.Editor
{
    public static class TestExcavationSceneBuilder
    {
        public const string ScenePath = "Assets/Atlantis/Scenes/Test_Excavation.unity";
        public const string WorldId = "world.test_excavation";
        private const string RegionId = "excavation.test";
        private const string ChestId = "salvage.excavation.chest";
        private const string PlayerPath = "Assets/Atlantis/Player/Player.prefab";
        private const string DataPath = "Assets/Atlantis/Content/Data";
        private const string ToolPath = DataPath + "/Excavation";
        private const string Materials = "Assets/Atlantis/Content/Models/Materials/";

        private const int ChunksX = 2, ChunksZ = 1, SpacingMm = 500;
        private const float ChunkSize = ExcavationGrid.ChunkCells * SpacingMm / 1000f;
        private const float FloorY = -7f;
        private static readonly Vector3 SiteOrigin = new(-16f, FloorY, -4f);

        [MenuItem("Atlantis/Build Test_Excavation Scene")]
        private static void BuildFromMenu() => Build(confirm: true);

        public static void Build(bool confirm)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Test_Excavation in Edit Mode with Prefab Mode closed.");

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene open = SceneManager.GetSceneAt(i);
                if (open.isDirty)
                    throw new InvalidOperationException($"Save the modified scene '{open.name}' before building Test_Excavation.");
            }

            if (confirm && !Application.isBatchMode && AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null &&
                !EditorUtility.DisplayDialog("Build Test_Excavation Scene",
                    "This will replace the contents of Test_Excavation.", "Rebuild", "Cancel"))
                return;

            GameObject playerPrefab = RequireAsset<GameObject>(PlayerPath);
            SalvageDefinition chestDefinition = RequireAsset<SalvageDefinition>(DataPath + "/Salvage/Salvage_SmallChest.asset");
            ModelKit.Prefab("Loot_SmallChest");
            ModelKit.Prefab("Gear_Shovel");
            ModelKit.Prefab("Gear_SandPump");
            Material sand = RequireAsset<Material>(Materials + "Visual_Sand.mat");
            Material gold = RequireAsset<Material>(Materials + "Visual_Gold.mat");
            Material bronze = RequireAsset<Material>(Materials + "Visual_Bronze.mat");
            Material blue = RequireAsset<Material>(Materials + "Visual_Gem.mat");
            Material particles = RequireAsset<Material>(Materials + "Fx_Sand.mat");
            Material stakes = RequireAsset<Material>(Materials + "Visual_Iron.mat");
            Material deepStakes = RequireAsset<Material>(Materials + "Visual_CoralOrange.mat");
            Material labelMaterial = RequireAsset<Material>(Materials + "Visual_LabelText.mat");

            if (!AssetDatabase.IsValidFolder(ToolPath))
                AssetDatabase.CreateFolder(DataPath, "Excavation");

            ExcavationToolDefinition shovel = GetOrCreateTool("Tool_Shovel", "tool.excavation.shovel", "Kürek",
                ExcavationToolMode.Press, ExcavationToolViewModel.Shovel, 0.55f, 0.12f, 0.35f);
            ExcavationToolDefinition vacuum = GetOrCreateTool("Tool_Vacuum", "tool.excavation.vacuum", "Vakum",
                ExcavationToolMode.Hold, ExcavationToolViewModel.Pump, 1.1f, 0.025f, 0.08f);

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ExcavationSite site = BuildSeabed(sand, GetOrCreateExcavationSand(sand));
            BuildExcavationMarkers(stakes, deepStakes, labelMaterial);
            new GameObject("Salvage World").AddComponent<SalvageWorld>();
            BuriedExcavationObject chest = BuildChest(site, chestDefinition);

            RefillZone refill = TestTraversalSceneBuilder.BuildRefillStation("Oxygen and Checkpoint",
                new Vector3(0f, -5.75f, -7.5f), blue, isCamp: true);
            BuildStations(site, gold, bronze, blue);

            GameObject player = TestTraversalSceneBuilder.SpawnPlayer(playerPrefab, scene, refill.RespawnPoint,
                refill.RespawnPoint.position);
            ConfigurePlayer(player, site, chest, shovel, vacuum, particles);

            using (var manager = new SerializedObject(new GameObject("Save Manager").AddComponent<SaveManager>()))
            {
                manager.FindProperty("worldId").stringValue = WorldId;
                manager.ApplyModifiedPropertiesWithoutUndo();
            }

            ConfigureLighting();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}.");

            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(entry => entry.path == ScenePath);
            scenes.Add(new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            Debug.Log($"Built {ScenePath} and appended it to Build Settings.");
        }

        private static T RequireAsset<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing asset at {path}.");

        private static ExcavationToolDefinition GetOrCreateTool(string name, string id, string displayName,
            ExcavationToolMode mode, ExcavationToolViewModel viewModel, float radius, float depth, float interval)
        {
            string path = $"{ToolPath}/{name}.asset";
            ExcavationToolDefinition tool = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(path);
            if (tool != null)
                return tool;

            tool = ScriptableObject.CreateInstance<ExcavationToolDefinition>();
            tool.id = id;
            tool.displayName = displayName;
            tool.mode = mode;
            tool.viewModel = viewModel;
            tool.radius = radius;
            tool.depth = depth;
            tool.intervalSeconds = interval;
            tool.reach = 3f;
            AssetDatabase.CreateAsset(tool, path);
            return tool;
        }

        private static Material GetOrCreateExcavationSand(Material bankSand)
        {
            const string path = ToolPath + "/Excavation_Sand.mat";
            Material sand = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (sand != null)
                return sand;

            sand = new Material(bankSand) { color = new Color(0.76f, 0.65f, 0.47f) };
            AssetDatabase.CreateAsset(sand, path);
            return sand;
        }

        private static ExcavationSite BuildSeabed(Material bankSand, Material excavationSand)
        {
            // Four banks meet the patch edge and leave its whole underside clear.
            var banks = new GameObject("Sand Banks").transform;
            Bank(-28f, 28f, -20f, -4f);
            Bank(-28f, 28f, 12f, 20f);
            Bank(-28f, -16f, -4f, 12f);
            Bank(16f, 28f, -4f, 12f);

            void Bank(float minX, float maxX, float minZ, float maxZ)
            {
                CreateBox(banks, "Sand", new Vector3((minX + maxX) * 0.5f, FloorY - 0.5f, (minZ + maxZ) * 0.5f),
                    new Vector3(maxX - minX, 1f, maxZ - minZ), bankSand);
            }

            int cellsX = ChunksX * ExcavationGrid.ChunkCells, cellsZ = ChunksZ * ExcavationGrid.ChunkCells;
            var surface = new int[(cellsX + 1) * (cellsZ + 1)];
            var floor = new int[surface.Length];
            for (int z = 1; z < cellsZ; z++)
            for (int x = 1; x < cellsX; x++)
            {
                int depth = 600;
                if (x > ExcavationGrid.ChunkCells)
                {
                    int edge = Mathf.Min(x - ExcavationGrid.ChunkCells, cellsX - x, z, cellsZ - z);
                    depth = Mathf.RoundToInt(Mathf.Lerp(600f, 2500f, Mathf.Clamp01(edge / 6f)));
                }
                floor[z * (cellsX + 1) + x] = -depth;
            }

            var site = new GameObject("Excavation Site").AddComponent<ExcavationSite>();
            site.transform.position = SiteOrigin;
            site.Configure(RegionId, 1, ChunksX, ChunksZ, SpacingMm, 1600, 60_000, excavationSand, surface, floor);
            return site;
        }

        private static void BuildExcavationMarkers(Material stakes, Material deepStakes, Material labelMaterial)
        {
            var markers = new GameObject("Excavation Markers").transform;
            markers.position = SiteOrigin;
            const float spacing = 4f;
            float width = ChunksX * ChunkSize, length = ChunksZ * ChunkSize;
            for (float x = 0f; x <= width; x += spacing)
            {
                Stake(x, 0f, x >= ChunkSize);
                Stake(x, length, x >= ChunkSize);
            }
            for (float z = spacing; z < length; z += spacing)
            {
                Stake(0f, z, deep: false);
                Stake(ChunkSize, z, deep: true);
                Stake(width, z, deep: true);
            }

            const string sign = "Derin kazı alanı";
            float signX = ChunkSize + 2f;
            Stake(signX, -0.3f, deep: true);
            var label = new GameObject(sign);
            label.transform.SetParent(markers, false);
            label.transform.localPosition = new Vector3(signX, 0.5f, -0.3f);
            TextMesh text = label.AddComponent<TextMesh>();
            text.text = sign;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 64;
            text.characterSize = 0.035f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = new Color(1f, 0.78f, 0.42f);
            label.GetComponent<MeshRenderer>().sharedMaterial = labelMaterial;
            label.AddComponent<WorldLabel>();

            void Stake(float x, float z, bool deep)
            {
                float thickness = deep ? 0.18f : 0.12f;
                CreateBox(markers, deep ? "Deep Zone Stake" : "Boundary Stake", new Vector3(x, 0.15f, z),
                    new Vector3(thickness, 0.3f, thickness), deep ? deepStakes : stakes, collidable: false);
            }
        }

        private static BuriedExcavationObject BuildChest(ExcavationSite site, SalvageDefinition definition)
        {
            var root = new GameObject("Buried Small Chest");
            GameObject model = ModelKit.Place("Loot_SmallChest", root.transform, Vector3.zero, Vector3.zero);
            Bounds bounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            root.transform.position = SiteOrigin + new Vector3(19f, -0.6f - bounds.max.y, 8f);
            BoxCollider body = root.AddComponent<BoxCollider>();
            body.center = bounds.center;
            body.size = bounds.size;
            SalvageObject salvage = root.AddComponent<SalvageObject>();
            salvage.Configure(definition, ChestId, 0f);
            salvage.enabled = false;
            BuriedExcavationObject buried = root.AddComponent<BuriedExcavationObject>();
            buried.Configure(site);
            return buried;
        }

        private static void BuildStations(ExcavationSite site, Material gold, Material bronze, Material blue)
        {
            var stations = new GameObject("Excavation Camp").transform;
            CreateBox(stations, "Tortu Boşaltma", new Vector3(-3.2f, -6.35f, -7.5f),
                new Vector3(1.5f, 1.3f, 1.3f), bronze).AddComponent<SedimentDepositZone>().Configure(site);
            CreateBox(stations, "Alet Değiştirme", new Vector3(3.2f, -6.35f, -7.5f),
                new Vector3(1.5f, 1.3f, 1.3f), gold).AddComponent<ToolSwitchStation>();

            var delivery = new GameObject("Salvage Delivery Zone");
            delivery.transform.SetParent(stations, false);
            delivery.transform.position = new Vector3(6.8f, -5.7f, -7.5f);
            BoxCollider trigger = delivery.AddComponent<BoxCollider>();
            trigger.size = new Vector3(3.6f, 2.4f, 3.6f);
            trigger.isTrigger = true;
            delivery.AddComponent<SalvageDeliveryZone>();
            GameObject pad = CreateBox(delivery.transform, "Teslim Platformu", new Vector3(0f, -1.23f, 0f),
                new Vector3(3.6f, 0.14f, 3.6f), blue);
            pad.GetComponent<BoxCollider>().enabled = false;
        }

        private static void ConfigurePlayer(GameObject player, ExcavationSite site, BuriedExcavationObject chest,
            ExcavationToolDefinition shovel, ExcavationToolDefinition vacuum, Material particles)
        {
            if (!player.TryGetComponent(out SalvageCarrier _))
                player.AddComponent<SalvageCarrier>();
            if (!player.TryGetComponent(out WorldBoundary boundary))
                boundary = player.AddComponent<WorldBoundary>();
            using (var settings = new SerializedObject(boundary))
            {
                settings.FindProperty("halfExtents").vector2Value = new Vector2(28f, 20f);
                settings.FindProperty("warningDistance").floatValue = 3f;
                settings.ApplyModifiedPropertiesWithoutUndo();
            }

            Transform camera = player.GetComponentInChildren<Camera>().transform;
            ExcavationTool tool = player.AddComponent<ExcavationTool>();
            tool.Configure(site, camera, shovel, vacuum);
            player.AddComponent<ExcavationHud>();

            var gear = new GameObject("Excavation View Model").transform;
            gear.SetParent(camera, false);
            DiverViewModel viewModel = gear.gameObject.AddComponent<DiverViewModel>();
            GameObject shovelModel = PlaceTool("Gear_Shovel", new Vector3(10f, -15f, 0f));
            GameObject pumpModel = PlaceTool("Gear_SandPump", new Vector3(5f, -10f, 0f));
            viewModel.Configure(null, null, shovelModel, pumpModel, null);
            player.AddComponent<ExcavationEffects>().Configure(chest, viewModel, particles);

            GameObject PlaceTool(string name, Vector3 euler)
            {
                GameObject model = ModelKit.Place(name, gear, Vector3.zero, euler);
                model.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                return model;
            }
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 position, Vector3 size, Material material,
            bool collidable = true)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!collidable)
                UnityEngine.Object.DestroyImmediate(box.GetComponent<BoxCollider>());
            return box;
        }

        private static void ConfigureLighting()
        {
            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            light.type = LightType.Directional;
            light.intensity = 1.25f;
            RenderSettings.sun = light;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.06f, 0.28f, 0.34f);
            RenderSettings.fogDensity = 0.035f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.24f, 0.34f, 0.38f);
        }
    }
}
