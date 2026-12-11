using System;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Persistence;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using TraversalBuilder = Atlantis.Player.Editor.TestTraversalSceneBuilder;

namespace Atlantis.Player.Editor
{
    public static class PrototypeCoralGardensBuilder
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string TraversalPath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string PlayerPath = "Assets/Atlantis/Player/Player.prefab";
        private const string ContentFolder = "Assets/Atlantis/Content";
        private static readonly Vector3 Camp = new(-36f, -11f, -62f);

        [MenuItem("Atlantis/Build Prototype_CoralGardens Scene")]
        private static void BuildFromMenu() => Build(confirm: true);

        [MenuItem("Atlantis/Build Large Dig Variant/16 m")]
        private static void BuildSmallLargeDig() => Build(confirm: false, largeDigEdge: 16);

        [MenuItem("Atlantis/Build Large Dig Variant/32 m")]
        private static void BuildMediumLargeDig() => Build(confirm: false, largeDigEdge: 32);

        [MenuItem("Atlantis/Build Large Dig Variant/64 m")]
        private static void BuildFullLargeDig() => Build(confirm: false, largeDigEdge: 64);

        [MenuItem("Atlantis/Set Prototype_CoralGardens as First Build Scene")]
        public static void SetFirstBuildScene()
        {
            Load<SceneAsset>(ScenePath);
            var first = new EditorBuildSettingsScene(ScenePath, true);
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            EditorBuildSettingsScene[] ordered = existing
                .Where(scene => scene.path != ScenePath)
                .OrderByDescending(scene => scene.path == TraversalPath)
                .Prepend(first).ToArray();
            if (!existing.Select(scene => (scene.path, scene.enabled))
                .SequenceEqual(ordered.Select(scene => (scene.path, scene.enabled))))
                EditorBuildSettings.scenes = ordered;
        }

        public static void Build(bool confirm) => Build(confirm, CoralGardensExcavationBuilder.DefaultLargeDigEdge);

        public static void Build(bool confirm, int largeDigEdge)
        {
            if (largeDigEdge is not (16 or 32 or 64))
                throw new ArgumentOutOfRangeException(nameof(largeDigEdge));
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Prototype_CoralGardens in Edit Mode with Prefab Mode closed.");

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene openScene = SceneManager.GetSceneAt(i);
                if (openScene.isDirty)
                    throw new InvalidOperationException($"Save the modified scene '{openScene.name}' before rebuilding.");
            }

            if (confirm && !EditorUtility.DisplayDialog("Build Prototype_CoralGardens Scene",
                    $"This will replace the contents of Prototype_CoralGardens with a {largeDigEdge} m large dig.", "Rebuild", "Cancel"))
                return;

            CreatureToolSetup.RequirePrefabs();
            AtlanteanCharacterSetup.RequirePrefabs();
            // Models are regenerated from code first, so a rebuild can never bring back old placeholders.
            VisualModels.BuildAll();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject prefab = Load<GameObject>(PlayerPath);
            if (!prefab.TryGetComponent(out PlayerVitals playerVitals) ||
                prefab.GetComponentInChildren<Camera>() == null)
                throw new InvalidOperationException($"Expected PlayerVitals and a camera on {PlayerPath}.");

            using var serializedVitals = new SerializedObject(playerVitals);
            var vitals = serializedVitals.FindProperty("profile").objectReferenceValue as VitalsProfile;
            if (vitals == null || vitals.settings == null || vitals.settings.waterSurfaceY != 0f)
                throw new InvalidOperationException("Coral Gardens requires a vitals profile with the water surface at Y = 0.");

            if (Shader.Find("Universal Render Pipeline/Lit") is not Shader lit)
                throw new InvalidOperationException("Missing URP Lit.");

            GameContent content = Load<GameContent>($"{ContentFolder}/Data/GameContent.asset");
            CreatureDefinition manta = Load<CreatureDefinition>($"{ContentFolder}/Data/Creature_Manta.asset");
            CreatureDefinition shark = Load<CreatureDefinition>($"{ContentFolder}/Data/Creature_Shark.asset");
            Material campMarker = Placeholder("MarkerA");
            Material refillMarker = Placeholder("MarkerB");

            UnderwaterAtmosphereSetup.EnsureWorldFolder();
            Terrain terrain = CoralGardensGeometry.BuildTerrain();
            TraversalBuilder.BuildRefillStation("Camp", Camp, campMarker, isCamp: true);
            TraversalBuilder.BuildRefillStation("Reef Refill", new Vector3(-14f, -15f, -24f), refillMarker);
            TraversalBuilder.BuildRefillStation("Cave Refill", new Vector3(27f, -18f, 25f), refillMarker);
            TraversalBuilder.BuildRefillStation("Outer Refill", new Vector3(66f, -20f, 70f), refillMarker);
            Transform reef = new GameObject("Coral Gardens").transform;
            var salvage = SalvageTestAreaBuilder.Build(reef, terrain, content, refillMarker);
            Transform boatCheckpoint = salvage.Refill.RespawnPoint;
            GameObject player = TraversalBuilder.SpawnPlayer(prefab, scene, boatCheckpoint, boatCheckpoint.position);
            WorldBoundary boundary = player.AddComponent<WorldBoundary>();
            using (var serializedBoundary = new SerializedObject(boundary))
            {
                serializedBoundary.FindProperty("terrain").objectReferenceValue = terrain;
                serializedBoundary.ApplyModifiedPropertiesWithoutUndo();
            }
            UnderwaterAtmosphereSetup.Build(player.GetComponentInChildren<Camera>(), vitals);

            BuildContents(reef, terrain, content, manta, shark, boundary, campMarker, lit);
            player.AddComponent<SalvageCarrier>();
            player.AddComponent<DiverInstruments>().Configure(Placeholder("SonarPulse"));
            player.AddComponent<DiverEquipment>();
            Transform cache = ExpeditionAreaBuilder.Build(reef, salvage.Area, terrain, content, lit, salvage.Definitions,
                out Transform merchantHull);
            DressCamp(reef, terrain);
            var terrainData = terrain.terrainData;
            var originalHoles = terrainData.GetHoles(0, 0, terrainData.holesResolution, terrainData.holesResolution);
            var strips = CoralGardensExcavationBuilder.TransitionPaths.Select(path =>
            {
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                return (path, mesh, snapshot: mesh != null ? UnityEngine.Object.Instantiate(mesh) : null);
            }).ToArray();
            try
            {
                ExcavationSite patch = CoralGardensExcavationBuilder.Build(reef, terrain, player, salvage.Area, boundary,
                    lit, content, merchantHull, salvage.Definitions, largeDigEdge);
                ExpeditionAreaBuilder.BuildCacheLoot(cache, terrain, salvage.Definitions, patch);
                var buried = reef.GetComponentsInChildren<BuriedExcavationObject>(true);
                AddPlayerVisuals(player, salvage.Area, buried, reef.GetComponentInChildren<ExcavatedEntrance>());

                var saveManager = new GameObject("Save Manager").AddComponent<SaveManager>();
                using var serializedSave = new SerializedObject(saveManager);
                serializedSave.FindProperty("worldId").stringValue = "world.prototype_coral_gardens";
                SerializedProperty legacy = serializedSave.FindProperty("legacyCheckpoints");
                legacy.arraySize = 3;
                legacy.GetArrayElementAtIndex(0).vector3Value = TraversalBuilder.CampPosition;
                legacy.GetArrayElementAtIndex(1).vector3Value = TraversalBuilder.RefillPosition;
                legacy.GetArrayElementAtIndex(2).vector3Value = TraversalBuilder.LagoonRefillPosition;
                serializedSave.ApplyModifiedPropertiesWithoutUndo();

                MusicSetup.AddToScene(scene);
                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                    throw new InvalidOperationException($"Could not save {ScenePath}.");
            }
            catch
            {
                terrainData.SetHoles(0, 0, originalHoles);
                EditorUtility.SetDirty(terrainData);
                AssetDatabase.SaveAssetIfDirty(terrainData);
                foreach (var (path, mesh, snapshot) in strips)
                {
                    if (snapshot != null)
                    {
                        snapshot.name = mesh.name;
                        EditorUtility.CopySerialized(snapshot, mesh);
                        EditorUtility.SetDirty(mesh);
                        AssetDatabase.SaveAssetIfDirty(mesh);
                    }
                    else if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
                        AssetDatabase.DeleteAsset(path);
                }
                throw;
            }
            finally
            {
                foreach (var (_, _, snapshot) in strips)
                    if (snapshot != null)
                        UnityEngine.Object.DestroyImmediate(snapshot);
            }

            SetFirstBuildScene();
            Debug.Log($"Built {ScenePath} using {PlayerPath}.");
        }

        // Camp: the workbench and the bank get their own models; every refill point shows the oxygen station.
        private static void DressCamp(Transform reef, Terrain terrain)
        {
            CampWorkbench bench = reef.GetComponentInChildren<CampWorkbench>();
            Renderer block = bench.GetComponent<Renderer>();
            Bounds bounds = block.bounds;
            block.enabled = false;
            GameObject table = ModelKit.Place("Station_Workbench", reef, Vector3.zero, Vector3.zero);
            table.name = "Workbench Model";
            table.transform.position = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            ModelKit.Label(table.transform, "TEZGÂH", new Vector3(0f, 2.1f, 0f), 180f, new Color(0.95f, 0.85f, 0.6f), 0.4f);
            GameObject bank = ModelKit.Place("Station_Bank", reef, Vector3.zero, Vector3.zero);
            bank.name = "Bank Model";
            bank.transform.position = new Vector3(bounds.center.x + 1.6f, bounds.min.y, bounds.center.z);
            ModelKit.Label(bank.transform, "BANKA", new Vector3(0f, 1.25f, 0f), 180f, new Color(0.8f, 0.85f, 0.9f), 0.35f);

            // Harvest nodes keep their gameplay object (and its Hide on depletion); the model is a child.
            foreach (ResourceNode node in reef.GetComponentsInChildren<ResourceNode>(true))
            {
                string model = node.ItemId switch
                {
                    "item.scrap" => "Node_ScrapPile",
                    "item.fiber" => "Node_FiberKelp",
                    "item.crystal" => "Node_Crystal",
                    _ => null
                };
                if (model == null)
                    continue;
                node.GetComponent<Renderer>().enabled = false;
                GameObject visual = ModelKit.Place(model, node.transform, new Vector3(0f, -0.5f, 0f), Vector3.zero,
                    1f / node.transform.lossyScale.x);
                visual.name = "Model";
            }

            foreach (RefillZone zone in UnityEngine.Object.FindObjectsByType<RefillZone>(FindObjectsSortMode.None))
            {
                if (zone.name == "Boat Refill")
                    continue;
                Vector3 p = zone.transform.position;
                float ground = SalvageTestAreaBuilder.Ground(terrain, new Vector2(p.x, p.z));
                SalvageTestAreaBuilder.DressRefill(zone, zone.IsCamp ? "KAMP · OKSİJEN" : "İKMAL", Mathf.Max(ground, p.y - 2.2f));
            }
        }

        // Purely visual player parts: target highlight, event effects and the first-person gear.
        private static void AddPlayerVisuals(GameObject player, Transform salvageArea, BuriedExcavationObject[] buried,
            ExcavatedEntrance entrance)
        {
            player.AddComponent<Atlantis.Presentation.InteractionHighlight>();
            player.AddComponent<Atlantis.Presentation.AmbientAudio>();
            player.AddComponent<Atlantis.Presentation.CarrySway>();
            Transform cradle = salvageArea.Find("Salvage Delivery Zone/Delivery Cradle");
            player.AddComponent<Atlantis.Presentation.SalvageEffects>().Configure(ModelKit.FxMaterial("Sand", new Color(0.75f, 0.68f, 0.52f)),
                ModelKit.FxMaterial("Glow", new Color(1f, 0.85f, 0.45f)), cradle != null ? new[] { cradle.GetComponent<Renderer>() } : null);
            AddEquipmentVisuals(player, buried, entrance);
        }

        internal static void AddEquipmentVisuals(GameObject player, BuriedExcavationObject[] buried,
            ExcavatedEntrance entrance = null)
        {
            Camera camera = player.GetComponentInChildren<Camera>();
            Transform view = camera.transform;
            var gear = new GameObject("First Person Gear").transform;
            gear.SetParent(view, false);
            GameObject Tool(string model, Vector3 euler)
            {
                GameObject tool = ModelKit.Place(model, gear, Vector3.zero, euler);
                foreach (Renderer renderer in tool.GetComponentsInChildren<Renderer>())
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                return tool;
            }
            var viewModel = gear.gameObject.AddComponent<Atlantis.Presentation.DiverViewModel>();
            viewModel.Configure(
                Tool("Gear_Sonar", new Vector3(-20f, -10f, 0f)), Tool("Gear_Detector", new Vector3(-15f, -5f, 0f)),
                CreatureToolSetup.Place(CreatureToolSetup.CrabPrefab, gear),
                CreatureToolSetup.Place(CreatureToolSetup.SnailPrefab, gear),
                Tool("Gear_FoldedBalloon", new Vector3(0f, 20f, 10f)));
            TestExcavationSceneBuilder.BuildContinuousGear(gear, viewModel);
            viewModel.ConfigureEquipment(
                Tool("Gear_GroundScanner", Vector3.zero), Tool("Gear_Magnet", Vector3.zero),
                Tool("Gear_Cutter", Vector3.zero), Tool("Gear_Winch", Vector3.zero));
            camera.cullingMask &= ~LayerMask.GetMask(Atlantis.Presentation.AtlanteanPlayerVisual.HeadLayer);
            var playerVisual = player.AddComponent<Atlantis.Presentation.AtlanteanPlayerVisual>();
            playerVisual.Configure(
                AtlanteanCharacterSetup.Load(AtlanteanCharacterSetup.MalePrefab),
                AtlanteanCharacterSetup.Load(AtlanteanCharacterSetup.FemalePrefab), camera, viewModel);
            playerVisual.ConfigureNerisi(AtlanteanCharacterSetup.Load(NerisiSetup.Prefab),
                AtlanteanCharacterSetup.Load(NerisiSetup.ReefPrefab));
            const string materials = "Assets/Atlantis/Content/Models/Materials/";
            player.AddComponent<Atlantis.Presentation.EquipmentEffects>().Configure(viewModel,
                Load<Material>(materials + "Fx_EquipmentGlow.mat"), Load<Material>(materials + "Visual_Rope.mat"));
            player.AddComponent<Atlantis.Presentation.ExcavationEffects>().Configure(buried, viewModel,
                AssetDatabase.LoadAssetAtPath<Material>(materials + "Fx_Sand.mat"),
                AssetDatabase.LoadAssetAtPath<Material>(materials + "Fx_Bubble.mat"),
                AssetDatabase.LoadAssetAtPath<Mesh>(ModelKit.ModelFolder + "/Meshes/Wreck_ImpactRock.asset"), entrance);
        }

        private static void BuildContents(Transform reef, Terrain terrain, GameContent content, CreatureDefinition manta,
            CreatureDefinition shark, WorldBoundary boundary, Material planMaterial, Shader lit)
        {
            Material limestone = CoralGardensGeometry.RockMaterial("Limestone", lit, new Color(0.37f, 0.46f, 0.37f));
            Material basalt = CoralGardensGeometry.RockMaterial("Basalt", lit, new Color(0.23f, 0.31f, 0.34f),
                smoothness: 0.04f);
            Material coral = CoralGardensGeometry.RockMaterial("Coral", lit, new Color(0.57f, 0.33f, 0.29f));
            CoralGardensGeometry.BuildOutcrops(reef, terrain, limestone, basalt, coral);
            CoralGardensGeometry.BuildSouthernRidge(reef, terrain, basalt);
            CoralGardensGeometry.BuildDistantSilhouettes(reef, basalt);
            TraversalBuilder.BuildWorkbench(reef, content, Camp, Placeholder("Obstacle"));

            TraversalBuilder.BuildResourceNodes(reef, content, "scrap", Placeholder("Scrap"), 0, new Vector3[]
            {
                new(-35.7f, -12f, -55f), new(-33f, -13f, -50f), new(-28f, -14f, -44f),
                new(22f, -20f, 8f), new(34f, -21f, 19f), new(49f, -22f, 36f)
            });
            TraversalBuilder.BuildResourceNodes(reef, content, "fiber", Placeholder("Fiber"), 0, new Vector3[]
            {
                new(-40f, -11.5f, -54f), new(-38f, -12.5f, -48f), new(-24f, -15f, -36f)
            });
            TraversalBuilder.BuildPlanPickup(reef, content, new Vector3(60f, -21f, 64f), planMaterial);

            TraversalBuilder.BuildManta(reef, manta, content, Placeholder("Manta"), new Vector3[]
            {
                new(-20f, -13f, -36f), new(-11f, -12f, -32f), new(0f, -14f, -22f),
                new(-5f, -15f, -12f), new(-18f, -14f, -20f)
            });
            TraversalBuilder.BuildShark(reef, shark, content, Placeholder("Shark"), Placeholder("SonarPulse"), new Vector3[]
            {
                new(36f, -19f, 30f), new(42f, -17f, 35f), new(56f, -20f, 36f),
                new(52f, -19f, 28f), new(41f, -21f, 25f)
            }, boundary);
            CreatureVisuals.Dress(reef);

            TraversalBuilder.CreateSonarSignal(reef, "Batık enkaz", "signal.lagoon_wreck",
                new Vector3(-28f, -17f, -12f), hidden: false);

            Transform crystal = CoralGardensGeometry.BuildShell(reef, "Kristal Mağarası", "CrystalCave", limestone, 5.9f, 5.8f,
                new Vector3(4f, -18f, 19f), new Vector3(10f, -18.3f, 20f), new Vector3(17f, -18.6f, 20f),
                new Vector3(20f, -18.6f, 19f));
            CoralGardensGeometry.BuildRock(crystal, "Crystal Cave Back", new Vector3(20.6f, -21f, 19f),
                new Vector3(3.1f, 10f, 7.2f), 0f, limestone, 1);
            TraversalBuilder.BuildExplorationSite(crystal, "Kristal Mağarası", "location.crystal_cave",
                "journal.crystal_cave", new Vector3(11f, -18.5f, 19.5f), new Vector3(12f, 7f, 8.3f));
            TraversalBuilder.BuildResourceNodes(crystal, content, "crystal", Placeholder("Crystal"), 1, new Vector3[]
            {
                new(8f, -19f, 17f), new(10f, -19f, 22f)
            });
            CoralGardensGeometry.CaveLight(crystal, new Vector3(11f, -15f, 20f), new Color(0.55f, 0.69f, 0.93f));

            const string tabletSignal = "signal.tablet_cave";
            Transform tablet = CoralGardensGeometry.BuildShell(reef, "Tablet Mağarası", "TabletCave", basalt, 4.2f, 4.5f,
                new Vector3(60f, -20f, 44f), new Vector3(65f, -20f, 45f), new Vector3(71f, -20.5f, 49f),
                new Vector3(77f, -20f, 51f), new Vector3(82f, -20f, 51f));
            CoralGardensGeometry.BuildRock(tablet, "Tablet Cave Back", new Vector3(82.7f, -22f, 51f),
                new Vector3(3.3f, 9f, 5.8f), 0f, basalt, 0);
            TraversalBuilder.CreateSonarSignal(tablet, "Tablet Mağarası", tabletSignal,
                new Vector3(60f, -20f, 44f), hidden: true);
            TraversalBuilder.BuildExplorationSite(tablet, "Tablet Mağarası", "location.tablet_cave",
                "journal.tablet_cave", new Vector3(74f, -20f, 50f), new Vector3(10f, 6f, 4f), tabletSignal);
            TraversalBuilder.BuildTablet(tablet, new Vector3(77.5f, -19.5f, 51f), Placeholder("Tablet"), tabletSignal);
            CoralGardensGeometry.CaveLight(tablet, new Vector3(75f, -17.5f, 50f), new Color(0.62f, 0.78f, 0.72f));
        }

        private static Material Placeholder(string name) => Load<Material>($"{ContentFolder}/Placeholder/Traversal_{name}.mat");
        private static T Load<T>(string path) where T : UnityEngine.Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            return asset != null ? asset : throw new InvalidOperationException($"Missing asset at {path}.");
        }
    }
}
