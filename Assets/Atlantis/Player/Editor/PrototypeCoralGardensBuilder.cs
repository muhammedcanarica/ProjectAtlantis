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

        public static void Build(bool confirm)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Prototype_CoralGardens in Edit Mode with Prefab Mode closed.");

            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                Scene openScene = SceneManager.GetSceneAt(i);
                if (openScene.isDirty)
                    throw new InvalidOperationException($"Save the modified scene '{openScene.name}' before rebuilding.");
            }

            if (confirm && !EditorUtility.DisplayDialog("Build Prototype_CoralGardens Scene",
                    "This will replace the contents of Prototype_CoralGardens.", "Rebuild", "Cancel"))
                return;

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
            RefillZone camp = TraversalBuilder.BuildRefillStation("Camp", Camp, campMarker, isCamp: true);
            TraversalBuilder.BuildRefillStation("Reef Refill", new Vector3(-14f, -15f, -24f), refillMarker);
            TraversalBuilder.BuildRefillStation("Cave Refill", new Vector3(27f, -18f, 25f), refillMarker);
            TraversalBuilder.BuildRefillStation("Outer Refill", new Vector3(66f, -20f, 70f), refillMarker);
            GameObject player = TraversalBuilder.SpawnPlayer(prefab, scene, camp.RespawnPoint, Camp);
            WorldBoundary boundary = player.AddComponent<WorldBoundary>();
            using (var serializedBoundary = new SerializedObject(boundary))
            {
                serializedBoundary.FindProperty("terrain").objectReferenceValue = terrain;
                serializedBoundary.ApplyModifiedPropertiesWithoutUndo();
            }
            UnderwaterAtmosphereSetup.Build(player.GetComponentInChildren<Camera>(), vitals);

            Transform reef = new GameObject("Coral Gardens").transform;
            BuildContents(reef, terrain, content, manta, shark, boundary, campMarker, lit);
            player.AddComponent<SalvageCarrier>();
            player.AddComponent<DiverInstruments>().Configure(Placeholder("SonarPulse"));
            var salvage = SalvageTestAreaBuilder.Build(reef, terrain, content, lit, refillMarker);
            ExpeditionAreaBuilder.Build(reef, salvage.Area, terrain, content, lit, salvage.Definitions, salvage.Materials);

            var saveManager = new GameObject("Save Manager").AddComponent<SaveManager>();
            using var serializedSave = new SerializedObject(saveManager);
            serializedSave.FindProperty("worldId").stringValue = "world.prototype_coral_gardens";
            SerializedProperty legacy = serializedSave.FindProperty("legacyCheckpoints");
            legacy.arraySize = 3;
            legacy.GetArrayElementAtIndex(0).vector3Value = TraversalBuilder.CampPosition;
            legacy.GetArrayElementAtIndex(1).vector3Value = TraversalBuilder.RefillPosition;
            legacy.GetArrayElementAtIndex(2).vector3Value = TraversalBuilder.LagoonRefillPosition;
            serializedSave.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"Could not save {ScenePath}.");

            SetFirstBuildScene();
            Debug.Log($"Built {ScenePath} using {PlayerPath}.");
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
