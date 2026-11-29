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
        public const string WorldId = DigProfileArgument.LegacyWorldId;
        private const string RegionId = "excavation.test";
        private const string ChestId = "salvage.excavation.chest";
        private const string PlayerPath = "Assets/Atlantis/Player/Player.prefab";
        private const string DataPath = "Assets/Atlantis/Content/Data";
        private const string ToolPath = DataPath + "/Excavation";
        private const string Materials = "Assets/Atlantis/Content/Models/Materials/";

        private const int ChunksX = 8, ChunksZ = 4, SpacingMm = 125;
        private const float ChunkSize = ExcavationGrid.ChunkCells * SpacingMm / 1000f;
        private const float DeepZoneStart = ChunksX * ChunkSize / 2f;
        private const float FloorY = -7f;
        private static readonly Vector3 SiteOrigin = new(-16f, FloorY, -4f);
        private static readonly Vector2 CoinSpot = new(15f, 2.75f);
        private static readonly Vector2 ChestSpot = new(18.5f, 3.5f);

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
            ModelKit.Prefab("Gear_Shovel");
            ModelKit.Prefab("Gear_SandPump");
            Material sand = RequireAsset<Material>(Materials + "Visual_Sand.mat");
            Material darkWood = RequireAsset<Material>(Materials + "Visual_WoodWreck.mat");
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
                ExcavationToolMode.Press, ExcavationToolKind.Shovel, 0.28f, 0.045f, 1500, 0.55f);
            ExcavationToolDefinition vacuum = GetOrCreateTool("Tool_Vacuum", "tool.excavation.vacuum", "Vakum",
                ExcavationToolMode.Hold, ExcavationToolKind.Vacuum, 0.55f, 0.006f, 4500, 0.05f);
            ExcavationToolDefinition jet = RequireAsset<ExcavationToolDefinition>(ToolPath + "/Tool_Jet.asset");
            ExcavationToolDefinition drill = RequireAsset<ExcavationToolDefinition>(ToolPath + "/Tool_Drill.asset");
            ExcavationProfile balanced = RequireAsset<ExcavationProfile>(ToolPath + "/Profile_A_Balanced.asset");
            ExcavationProfile arcade = RequireAsset<ExcavationProfile>(ToolPath + "/Profile_B_Arcade.asset");
            ExcavationProfile simpleArcade = RequireAsset<ExcavationProfile>(ToolPath + "/Profile_C_SimpleArcade.asset");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            ExcavationSite site = BuildSeabed(GetOrCreateExcavationSand(sand));
            BuildExcavationMarkers(stakes, deepStakes, labelMaterial);
            new GameObject("Salvage World").AddComponent<SalvageWorld>();
            ExcavationRock[] covers = BuildHardGroundRocks(site);
            ExcavationRock hardLayerCover = BuildRock(site, ExcavationTool.HardProbeOffset + Vector3.down * 0.04f,
                32f, 0.42f, "rock.excavation.hard-layer", 8);
            BuildCleaningSurface(site.transform, ExcavationTool.SurfaceProbeOffset);
            var buried = new List<BuriedExcavationObject>
            {
                BuildBuriedItem(site, "Buried Small Chest", "SmallChest", ChestId, ChestSpot.x, ChestSpot.y,
                    ExcavationLoot.Chest, balanced, darkWood),
                BuildBuriedItem(site, "Buried Gold Coin", "GoldCoin", "salvage.excavation.coin", CoinSpot.x, CoinSpot.y,
                    ExcavationLoot.Coin, balanced),
                BuildBuriedItem(site, "Buried Ancient Ceramic", "AncientCeramic", "salvage.excavation.ceramic", 22f, 9f,
                    ExcavationLoot.Ceramic, balanced),
                BuildBuriedItem(site, "Buried Ancient Ring", "AncientRing", "salvage.excavation.ring", 25f, 10f,
                    ExcavationLoot.Ring, balanced),
                BuildBuriedItem(site, "Crust Artifact", "AncientRing", "salvage.excavation.surface",
                    ExcavationTool.SurfaceProbeOffset.x, ExcavationTool.SurfaceProbeOffset.z,
                    ExcavationLoot.None, balanced, depthOverride: 0.03f),
                BuildBuriedItem(site, "Hard Layer Artifact", "AncientRing", "salvage.excavation.hard",
                    ExcavationTool.HardProbeOffset.x, ExcavationTool.HardProbeOffset.z,
                    ExcavationLoot.None, balanced, depthOverride: 0.14f, covers: new[] { hardLayerCover }),
                BuildBuriedItem(site, "Rock Covered Coin", "GoldCoin", "salvage.excavation.rock",
                    26.9f, 4.25f, ExcavationLoot.None, balanced, depthOverride: -0.05f, covers: covers)
            };
            GameObject testPoints = BuildArcadeTestPoints(site, buried, simpleArcade, stakes, labelMaterial);
            site.ConfigureProfiles(balanced, arcade, simpleArcade, testPoints, new Rect(26f, 9f, 3f, 3f));

            RefillZone refill = TestTraversalSceneBuilder.BuildRefillStation("Oxygen and Checkpoint",
                new Vector3(0f, -5.75f, -7.5f), blue, isCamp: true);
            BuildStations(site, gold, bronze, blue);

            GameObject player = TestTraversalSceneBuilder.SpawnPlayer(playerPrefab, scene, refill.RespawnPoint,
                refill.RespawnPoint.position);
            ConfigurePlayer(player, site, buried.ToArray(), shovel, vacuum, jet, drill, particles);

            using (var manager = new SerializedObject(new GameObject("Save Manager").AddComponent<SaveManager>()))
            {
                manager.FindProperty("worldId").stringValue = WorldId;
                manager.ApplyModifiedPropertiesWithoutUndo();
            }

            ConfigureLighting();
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}.");

            Debug.Log($"Built {ScenePath}.");
        }

        private static T RequireAsset<T>(string path) where T : UnityEngine.Object =>
            AssetDatabase.LoadAssetAtPath<T>(path) ?? throw new InvalidOperationException($"Missing asset at {path}.");

        private static ExcavationToolDefinition GetOrCreateTool(string name, string id, string displayName,
            ExcavationToolMode mode, ExcavationToolKind kind, float radius, float maxDepth, int targetGrams, float interval)
        {
            string path = $"{ToolPath}/{name}.asset";
            ExcavationToolDefinition tool = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(path);
            if (tool != null)
                return tool;

            tool = ScriptableObject.CreateInstance<ExcavationToolDefinition>();
            tool.id = id;
            tool.displayName = displayName;
            tool.mode = mode;
            tool.kind = kind;
            tool.radius = radius;
            tool.maxDepth = maxDepth;
            tool.targetGrams = targetGrams;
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

            sand = new Material(bankSand) { color = new Color(0.8f, 0.66f, 0.44f) };
            AssetDatabase.CreateAsset(sand, path);
            return sand;
        }

        private static ExcavationSite BuildSeabed(Material sand)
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
                    new Vector3(maxX - minX, 1f, maxZ - minZ), sand);
            }

            int cellsX = ChunksX * ExcavationGrid.ChunkCells, cellsZ = ChunksZ * ExcavationGrid.ChunkCells;
            var surface = new int[(cellsX + 1) * (cellsZ + 1)];
            var floor = new int[surface.Length];
            var hard = new int[surface.Length];
            for (int z = 1; z < cellsZ; z++)
            for (int x = 1; x < cellsX; x++)
            {
                int depth = 600;
                if (x > cellsX / 2)
                {
                    int edge = Mathf.Min(x - cellsX / 2, cellsX - x, z, cellsZ - z);
                    depth = Mathf.RoundToInt(Mathf.Lerp(600f, 2500f, Mathf.Clamp01(edge * SpacingMm / 3000f)));
                }
                int sample = z * (cellsX + 1) + x;
                floor[sample] = -depth;
                float metresX = x * SpacingMm / 1000f, metresZ = z * SpacingMm / 1000f;
                hard[sample] = metresX >= 23f && metresX <= 29f && metresZ >= 2f && metresZ <= 6.75f
                    ? -35 : floor[sample];
            }

            var site = new GameObject("Excavation Site").AddComponent<ExcavationSite>();
            site.transform.position = SiteOrigin;
            // Keep the D01.2 height/floor and grid version so its saved cuts still apply.
            site.Configure(RegionId, 2, ChunksX, ChunksZ, SpacingMm, 1600, 60_000, sand, surface, floor,
                depthShading: true, hardMm: hard);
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
                Stake(x, 0f, x >= DeepZoneStart);
                Stake(x, length, x >= DeepZoneStart);
            }
            for (float z = spacing; z < length; z += spacing)
            {
                Stake(0f, z, deep: false);
                Stake(DeepZoneStart, z, deep: true);
                Stake(width, z, deep: true);
            }
            Guide(CoinSpot);
            Guide(ChestSpot);

            Guide(new Vector2(ExcavationTool.SurfaceProbeOffset.x, ExcavationTool.SurfaceProbeOffset.z));
            Guide(new Vector2(ExcavationTool.HardProbeOffset.x, ExcavationTool.HardProbeOffset.z));
            Sign("Yumuşak kum · Kürek / Vakum", 16.5f, 0.65f, new Color(1f, 0.78f, 0.42f));
            Sign("Yüzey temizliği · Su jeti", 10.25f, 1.8f, new Color(0.49f, 0.93f, 1f));
            Sign("Sert zemin · Matkap", 25.75f, 1.8f, new Color(1f, 0.64f, 0.45f));

            void Sign(string caption, float x, float z, Color color)
            {
                Stake(x, z, deep: true);
                BuildSign(markers, caption, new Vector3(x, 0.55f, z), color, labelMaterial);
            }

            void Stake(float x, float z, bool deep)
            {
                float thickness = deep ? 0.18f : 0.12f;
                CreateBox(markers, deep ? "Deep Zone Stake" : "Boundary Stake", new Vector3(x, 0.15f, z),
                    new Vector3(thickness, 0.3f, thickness), deep ? deepStakes : stakes, collidable: false);
            }

            void Guide(Vector2 point)
            {
                foreach (float side in new[] { -0.8f, 0.8f })
                    CreateBox(markers, "Dig Guide Stake", new Vector3(point.x + side, 0.12f, point.y - 0.9f),
                        new Vector3(0.10f, 0.24f, 0.1f), stakes, collidable: false);
            }
        }

        private static GameObject BuildArcadeTestPoints(ExcavationSite site, List<BuriedExcavationObject> buried,
            ExcavationProfile profile, Material stakes, Material labelMaterial)
        {
            var points = new GameObject("Basit Arcade Test Points");
            points.transform.SetParent(site.transform, false);
            points.SetActive(false);
            AddPoint(ExcavationToolKind.Shovel, "Kürek", new Color(1f, 0.78f, 0.42f), "GoldCoin", 0.26f);
            AddPoint(ExcavationToolKind.Vacuum, "Vakum", new Color(0.98f, 0.85f, 0.5f), "GoldCoin", 0.22f);
            AddPoint(ExcavationToolKind.Jet, "Su jeti", new Color(0.49f, 0.93f, 1f), "AncientRing", 0.036f);
            AddPoint(ExcavationToolKind.Drill, "Matkap", new Color(1f, 0.64f, 0.45f), "AncientRing", 0.14f);
            BuildCleaningSurface(points.transform, ExcavationTool.ProbeOffset(ExcavationToolKind.Jet, arcade: true));
            return points;

            void AddPoint(ExcavationToolKind kind, string label, Color color, string model, float depth)
            {
                Vector3 aim = ExcavationTool.ProbeOffset(kind, arcade: true);
                BuildSign(points.transform, label, aim + new Vector3(0f, 0.48f, 1.25f), color, labelMaterial);
                foreach (float side in new[] { -0.72f, 0.72f })
                    CreateBox(points.transform, "Test Point Stake", aim + new Vector3(side, 0.1f, -0.9f),
                        new Vector3(0.08f, 0.2f, 0.08f), stakes, collidable: false);
                string id = $"salvage.excavation.arcade.{kind.ToString().ToLowerInvariant()}";
                BuriedExcavationObject item = BuildBuriedItem(site, label + " Test Loot", model, id, aim.x, aim.z,
                    ExcavationLoot.None, profile, depthOverride: depth);
                item.transform.SetParent(points.transform, true);
                buried.Add(item);
            }
        }

        private static void BuildSign(Transform parent, string caption, Vector3 position, Color color, Material material)
        {
            var label = new GameObject(caption);
            label.transform.SetParent(parent, false);
            label.transform.localPosition = position;
            TextMesh text = label.AddComponent<TextMesh>();
            text.text = caption;
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 64;
            text.characterSize = 0.027f;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.color = color;
            label.GetComponent<MeshRenderer>().sharedMaterial = material;
            label.AddComponent<WorldLabel>();
        }

        private static void BuildCleaningSurface(Transform parent, Vector3 aim)
        {
            for (int i = 0; i < 3; i++)
            {
                GameObject plank = ModelKit.Place("Decor_Plank", parent,
                    new Vector3(aim.x + (i - 1) * 0.32f, 0f, aim.z + 0.54f), new Vector3(0f, 12f, 0f), 1.5f);
                float top = plank.GetComponent<Renderer>().bounds.max.y;
                plank.transform.position += Vector3.up * (SiteOrigin.y - 0.022f - top);
            }
        }

        private static ExcavationRock[] BuildHardGroundRocks(ExcavationSite site)
        {
            // Give the three covers separate aim points. The middle rock covers the coin.
            const float rockSpacing = 0.72f;
            var covers = new ExcavationRock[3];
            for (int i = 0; i < covers.Length; i++)
                covers[i] = BuildRock(site, new Vector3(26.9f + (i - 1) * rockSpacing, -0.04f, 4.25f + i * 0.06f),
                    32f + i * 31f, 0.47f - 0.05f * i, $"rock.excavation.{i + 1}", 12 - i * 2);
            return covers;
        }

        private static ExcavationRock BuildRock(ExcavationSite site, Vector3 position, float yaw, float scale,
            string id, int hitPoints)
        {
            GameObject rock = ModelKit.Place("Decor_ReefRock", site.transform, position, new Vector3(0f, yaw, 0f), scale);
            Bounds bounds = rock.GetComponent<MeshFilter>().sharedMesh.bounds;
            var body = rock.AddComponent<BoxCollider>();
            body.center = bounds.center;
            body.size = bounds.size;
            var cover = rock.AddComponent<ExcavationRock>();
            cover.Configure(id, hitPoints);
            return cover;
        }

        private static BuriedExcavationObject BuildBuriedItem(ExcavationSite site, string name, string assetName,
            string id, float x, float z, ExcavationLoot kind, ExcavationProfile balanced, Material chestWood = null,
            float? depthOverride = null, ExcavationRock[] covers = null)
        {
            SalvageDefinition definition = RequireAsset<SalvageDefinition>($"{DataPath}/Salvage/Salvage_{assetName}.asset");
            var root = new GameObject(name);
            GameObject model = ModelKit.Place($"Loot_{assetName}", root.transform, Vector3.zero, Vector3.zero);
            if (chestWood != null)
            {
                Renderer renderer = model.GetComponent<Renderer>();
                Material[] materials = renderer.sharedMaterials;
                materials[1] = chestWood;
                renderer.sharedMaterials = materials;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
            Bounds bounds = model.GetComponent<MeshFilter>().sharedMesh.bounds;
            float depth = depthOverride ?? balanced.LootDepth(kind);
            root.transform.position = SiteOrigin + new Vector3(x, -depth - bounds.max.y, z);
            BoxCollider body = root.AddComponent<BoxCollider>();
            body.center = bounds.center;
            body.size = bounds.size;
            SalvageObject salvage = root.AddComponent<SalvageObject>();
            salvage.Configure(definition, id, 0f);
            salvage.enabled = false;
            BuriedExcavationObject buried = root.AddComponent<BuriedExcavationObject>();
            buried.Configure(site, kind, depth, covers);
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

        private static void ConfigurePlayer(GameObject player, ExcavationSite site, BuriedExcavationObject[] buried,
            ExcavationToolDefinition shovel, ExcavationToolDefinition vacuum, ExcavationToolDefinition jet,
            ExcavationToolDefinition drill, Material particles)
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
            tool.Configure(site, camera, shovel, vacuum, jet, drill);
            player.AddComponent<ExcavationHud>();
            InventoryHud inventoryHud = player.GetComponent<InventoryHud>();
            inventoryHud.HideGoal();
            PrefabUtility.RecordPrefabInstancePropertyModifications(inventoryHud);

            var gear = new GameObject("Excavation View Model").transform;
            gear.SetParent(camera, false);
            DiverViewModel viewModel = gear.gameObject.AddComponent<DiverViewModel>();
            GameObject shovelModel = PlaceTool("Gear_Shovel", new Vector3(10f, -15f, 0f));
            GameObject pumpModel = PlaceTool("Gear_SandPump", new Vector3(5f, -10f, 0f));
            viewModel.Configure(null, null, shovelModel, pumpModel, null);
            BuildContinuousGear(gear, viewModel);
            Mesh stone = RequireAsset<Mesh>(ModelKit.ModelFolder + "/Meshes/Wreck_ImpactRock.asset");
            player.AddComponent<ExcavationEffects>().Configure(buried, viewModel, particles,
                RequireAsset<Material>(Materials + "Fx_Bubble.mat"), stone);

            GameObject PlaceTool(string name, Vector3 euler)
            {
                GameObject model = ModelKit.Place(name, gear, Vector3.zero, euler);
                model.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
                return model;
            }
        }

        internal static void BuildContinuousGear(Transform gear, DiverViewModel viewModel)
        {
            Material steel = RequireAsset<Material>(Materials + "Visual_Steel.mat");
            Material rubber = RequireAsset<Material>(Materials + "Visual_Leather.mat");
            Material blue = RequireAsset<Material>(Materials + "Visual_TankBlue.mat");
            Material yellow = RequireAsset<Material>(Materials + "Visual_SafetyYellow.mat");
            Material iron = RequireAsset<Material>(Materials + "Visual_Iron.mat");

            Transform jet = PartRoot("Water Jet", gear, Vector3.zero);
            Tube(jet, "Pressure body", new Vector3(0f, 0.055f, 0.08f), 0.071f, 0.22f, blue);
            Tube(jet, "Nozzle", new Vector3(0f, 0.055f, 0.25f), 0.039f, 0.18f, steel);
            Tube(jet, "Outlet collar", new Vector3(0f, 0.055f, 0.345f), 0.056f, 0.027f, iron);
            Grip(jet);
            Tube(jet, "Hose stub", new Vector3(0f, -0.07f, -0.12f), 0.031f, 0.22f, rubber, 117f);
            Transform outlet = PartRoot("Outlet", jet, new Vector3(0f, 0.055f, 0.36f));

            Transform drill = PartRoot("Hydraulic Drill", gear, Vector3.zero);
            Tube(drill, "Hydraulic motor", new Vector3(0f, 0.06f, 0.08f), 0.09f, 0.24f, yellow);
            Tube(drill, "Drive collar", new Vector3(0f, 0.06f, 0.21f), 0.079f, 0.06f, iron);
            Grip(drill);
            Transform bit = PartRoot("Drill Bit", drill, new Vector3(0f, 0.06f, 0.235f));
            Tube(bit, "Bit shaft", new Vector3(0f, 0f, 0.12f), 0.026f, 0.25f, steel);
            for (int i = 0; i < 4; i++)
            {
                GameObject flute = CreateBox(bit, "Cutting flute", Vector3.forward * (0.06f + i * 0.045f),
                    new Vector3(0.105f, 0.026f, 0.035f), iron, collidable: false);
                flute.transform.localRotation = Quaternion.Euler(0f, 0f, i * 42f);
                flute.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
            viewModel.ConfigureExcavationGear(jet.gameObject, outlet, drill.gameObject, bit);

            void Grip(Transform parent)
            {
                GameObject grip = CreateBox(parent, "Grip", new Vector3(0f, -0.045f, 0.015f),
                    new Vector3(0.079f, 0.16f, 0.08f), rubber, collidable: false);
                grip.transform.localRotation = Quaternion.Euler(18f, 0f, 0f);
                grip.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }

            static Transform PartRoot(string name, Transform parent, Vector3 localPosition)
            {
                var part = new GameObject(name).transform;
                part.SetParent(parent, false);
                part.localPosition = localPosition;
                return part;
            }

            static void Tube(Transform parent, string name, Vector3 position, float radius, float length,
                Material material, float pitch = 90f)
            {
                GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                part.name = name;
                part.transform.SetParent(parent, false);
                part.transform.SetLocalPositionAndRotation(position, Quaternion.Euler(pitch, 0f, 0f));
                part.transform.localScale = new Vector3(radius * 2f, length * 0.5f, radius * 2f);
                var renderer = part.GetComponent<Renderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                UnityEngine.Object.DestroyImmediate(part.GetComponent<Collider>());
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
