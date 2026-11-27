using System;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Persistence;
using Atlantis.Presentation;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Atlantis.Player.Editor
{
    public static class TestTraversalSceneBuilder
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string PrefabPath = "Assets/Atlantis/Player/Player.prefab";
        public const string WorldId = "world.test_traversal";
        private const string InputPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";
        private const string ContentPath = "Assets/Atlantis/Content";
        private const string MaterialFolder = ContentPath + "/Placeholder";
        private const string DataFolder = ContentPath + "/Data";
        private const string VitalsProfilePath = DataFolder + "/StartingVitals.asset";

        internal static readonly Vector3 CampPosition = new(0f, -12f, -17f);
        internal static readonly Vector3 RefillPosition = new(12f, -15f, 12f);
        internal static readonly Vector3 LagoonRefillPosition = new(60f, -10f, 7f);

        private const float HalfWidth = 20f;
        private const float FloorY = -20f;
        private const float WaterY = 0f;
        private const float WallThickness = 1f;
        private const float ShaftX = 10f;
        private const float ShaftZ = -10f;
        private const float ShaftHalfWidth = 4f;
        private const float ShaftFloorY = -50f;

        [MenuItem("Atlantis/Build Test_Traversal Scene")]
        private static void BuildFromMenu()
        {
            Build(confirm: true);
        }

        public static void Build(bool confirm)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Build Test_Traversal in Edit Mode with Prefab Mode closed.");

            for (int index = 0; index < SceneManager.sceneCount; index++)
            {
                Scene openScene = SceneManager.GetSceneAt(index);
                if (openScene.isDirty)
                    throw new InvalidOperationException($"Save the modified scene '{openScene.name}' before rebuilding Test_Traversal.");
            }

            if (confirm && !Application.isBatchMode &&
                !EditorUtility.DisplayDialog("Build Test_Traversal Scene",
                    "This will replace the contents of Test_Traversal.",
                    "Rebuild", "Cancel"))
                return;

            // Opening a scene in Single mode can unload unused assets.
            Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            InputActionAsset actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);
            if (actions == null)
                throw new InvalidOperationException($"Missing input actions at {InputPath}.");

            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new InvalidOperationException("The Universal Render Pipeline/Lit shader is unavailable.");

            VitalsProfile profile = GetOrCreateVitalsProfile();
            if (actions.FindAction("Gameplay/Interact") == null)
                throw new InvalidOperationException("Missing Gameplay/Interact input action.");

            GameContent content = GetOrCreateGameContent();
            var manta = AssetDatabase.LoadAssetAtPath<CreatureDefinition>(DataFolder + "/Creature_Manta.asset");
            if (manta == null || content.FindItem(manta.requiredMountItemId) is not ItemDefinition saddle ||
                !float.IsFinite(saddle.mountSpeed) || saddle.mountSpeed <= 0f)
                throw new InvalidOperationException("Expected Creature_Manta and its mount item with a positive speed.");
            var shark = AssetDatabase.LoadAssetAtPath<CreatureDefinition>(DataFolder + "/Creature_Shark.asset");
            if (shark == null || content.FindItem(shark.requiredEquipmentId) is not ItemDefinition sonar ||
                sonar.kind != ItemKind.Equipment || !(sonar.sonarRadius > 0f) ||
                !(sonar.sonarCooldown > 0f) || !(sonar.signalDuration > 0f))
                throw new InvalidOperationException("Expected Creature_Shark and a configured sonar item in GameContent.");
            Shader pulseShader = Shader.Find("Sprites/Default");
            if (pulseShader == null)
                throw new InvalidOperationException("The Sprites/Default sonar pulse shader is unavailable.");

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            if (prefab == null)
                prefab = BuildPlayerPrefab(actions, profile, content);
            else
                prefab = UpdateExplorationPrefab(prefab);

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(ContentPath, "Placeholder");

            Material arena = GetOrCreateMaterial("Traversal_Arena", shader, new Color(0.11f, 0.26f, 0.30f));
            Material obstacle = GetOrCreateMaterial("Traversal_Obstacle", shader, new Color(0.38f, 0.43f, 0.47f));
            Material markerA = GetOrCreateMaterial("Traversal_MarkerA", shader, new Color(1f, 0.65f, 0.16f));
            Material markerB = GetOrCreateMaterial("Traversal_MarkerB", shader, new Color(0.21f, 0.87f, 1f));
            Material mantaMaterial = GetOrCreateMaterial("Traversal_Manta", shader, new Color(0.38f, 0.19f, 0.52f));
            Material sharkMaterial = GetOrCreateMaterial("Traversal_Shark", shader, new Color(0.34f, 0.39f, 0.44f));
            Material pulseMaterial = GetOrCreateMaterial("Traversal_SonarPulse", pulseShader, Color.white);

            foreach (GameObject root in scene.GetRootGameObjects())
                Object.DestroyImmediate(root);

            BuildArena(arena);
            BuildShaft(arena, markerA, profile);
            BuildObstacles(obstacle);
            BuildMarkers(markerA, markerB);
            RefillZone camp = BuildRefillStation("Camp", CampPosition, markerA, isCamp: true);
            BuildRefillStation("Refill Station", RefillPosition, markerB);
            Transform lagoon = BuildLagoon(arena, mantaMaterial, markerB, manta, content);
            BuildSharkArea(lagoon, shark, content, sharkMaterial, pulseMaterial, obstacle);
            BuildInventoryObjects(content, shader, obstacle, markerA);
            BuildCrystalCave(lagoon, content, shader, obstacle);
            SpawnPlayer(prefab, scene, camp.RespawnPoint);
            // Own save world: opened without an isolated root it must never read or quarantine Coral Gardens' save.
            var saveManager = new SerializedObject(new GameObject("Save Manager").AddComponent<SaveManager>());
            saveManager.FindProperty("worldId").stringValue = WorldId;
            saveManager.ApplyModifiedPropertiesWithoutUndo();
            ConfigureLighting();

            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException($"Could not save {ScenePath}.");

            Debug.Log($"Built {ScenePath} using {PrefabPath}.");
        }

        private static VitalsProfile GetOrCreateVitalsProfile()
        {
            if (AssetDatabase.LoadMainAssetAtPath(VitalsProfilePath) is Object existing)
            {
                if (existing is VitalsProfile profile && profile.settings != null)
                    return profile;

                throw new InvalidOperationException($"Expected a Vitals Profile with settings at {VitalsProfilePath}.");
            }

            if (!AssetDatabase.IsValidFolder(DataFolder))
                AssetDatabase.CreateFolder(ContentPath, "Data");

            VitalsProfile newProfile = ScriptableObject.CreateInstance<VitalsProfile>();
            AssetDatabase.CreateAsset(newProfile, VitalsProfilePath);
            return newProfile;
        }

        private static GameContent GetOrCreateGameContent()
        {
            ItemDefinition scrap = GetOrCreateItem("Scrap", "item.scrap", "Hurda", ItemKind.Resource);
            ItemDefinition fiber = GetOrCreateItem("Fiber", "item.fiber", "Lif", ItemKind.Resource);
            ItemDefinition crystal = GetOrCreateItem("Crystal", "item.crystal", "Kristal", ItemKind.Resource);
            ItemDefinition saddle = GetOrCreateItem("Saddle", "item.saddle", "Vatoz eyeri", ItemKind.Equipment);
            ItemDefinition sonar = GetOrCreateItem("SharkSonar", "item.shark_sonar", "Temel köpek balığı sonarı", ItemKind.Equipment);
            ItemDefinition expansion = GetOrCreateItem("BagExpansion", "item.bag_expansion", "Çanta genişletme", ItemKind.Upgrade);
            ItemDefinition module = GetOrCreateItem("DepthModule1", "item.depth_module_1", "Derinlik modülü I", ItemKind.Upgrade);
            ItemDefinition plan = GetOrCreateItem("PlanDepthModule1", "plan.depth_module_1", "Derinlik modülü I planı", ItemKind.Plan);

            RecipeDefinition[] recipes =
            {
                GetOrCreateRecipe("Saddle", "recipe.saddle", saddle,
                    new[] { new ItemAmount(scrap.id, 3), new ItemAmount(fiber.id, 2) }),
                GetOrCreateRecipe("SharkSonar", "recipe.shark_sonar", sonar,
                    new[] { new ItemAmount(scrap.id, 2), new ItemAmount(crystal.id, 2) }),
                GetOrCreateRecipe("BagExpansion", "recipe.bag_expansion", expansion,
                    new[] { new ItemAmount(fiber.id, 4), new ItemAmount(scrap.id, 2) },
                    recipe =>
                    {
                        recipe.effect = RecipeEffect.BagCapacity;
                        recipe.bagCapacity = 20;
                    }),
                GetOrCreateRecipe("DepthModule1", "recipe.depth_module_1", module,
                    new[] { new ItemAmount(scrap.id, 4), new ItemAmount(crystal.id, 2) },
                    recipe =>
                    {
                        recipe.requiredPlanId = plan.id;
                        recipe.effect = RecipeEffect.DepthTier;
                        recipe.oxygenCapacity = 180f;
                        recipe.safeDepth = 80f;
                    })
            };

            GameContent content = GetOrCreateData<GameContent>("GameContent", asset =>
            {
                asset.items = new[] { scrap, fiber, crystal, saddle, sonar, expansion, module, plan };
                asset.recipes = recipes;
            });

            if (content.items == null || content.recipes == null ||
                Array.Exists(content.items, item => item == null) ||
                Array.Exists(content.recipes, recipe => recipe == null || recipe.output == null || recipe.costs == null))
                throw new InvalidOperationException("GameContent contains missing item or recipe references.");

            return content;
        }

        private static ItemDefinition GetOrCreateItem(string filename, string id, string label, ItemKind kind) =>
            GetOrCreateData<ItemDefinition>("Item_" + filename, item =>
            {
                item.id = id;
                item.displayName = label;
                item.kind = kind;
            });

        private static RecipeDefinition GetOrCreateRecipe(string filename, string id, ItemDefinition output,
            ItemAmount[] costs, Action<RecipeDefinition> setEffect = null) =>
            GetOrCreateData<RecipeDefinition>("Recipe_" + filename, recipe =>
            {
                recipe.id = id;
                recipe.displayName = output.displayName;
                recipe.output = output;
                recipe.costs = costs;
                setEffect?.Invoke(recipe);
            });

        private static T GetOrCreateData<T>(string filename, Action<T> initialize) where T : ScriptableObject
        {
            string path = $"{DataFolder}/{filename}.asset";
            if (AssetDatabase.LoadMainAssetAtPath(path) is Object existing)
            {
                if (existing is T asset)
                    return asset;

                throw new InvalidOperationException($"Expected {typeof(T).Name} at {path}.");
            }

            T created = ScriptableObject.CreateInstance<T>();
            initialize(created);
            AssetDatabase.CreateAsset(created, path);
            return created;
        }

        private static GameObject BuildPlayerPrefab(InputActionAsset actions, VitalsProfile profile, GameContent content)
        {
            var player = new GameObject("Player");
            try
            {
                CharacterController controller = player.AddComponent<CharacterController>();
                controller.height = 1.8f;
                controller.radius = 0.4f;
                controller.center = Vector3.zero;
                controller.stepOffset = 0.3f;
                controller.skinWidth = 0.08f;
                controller.slopeLimit = 45f;
                controller.minMoveDistance = 0f;

                PlayerSwimController swim = player.AddComponent<PlayerSwimController>();
                FirstPersonLook look = player.AddComponent<FirstPersonLook>();
                PlayerInputReader input = player.AddComponent<PlayerInputReader>();
                PlayerVitals vitals = player.AddComponent<PlayerVitals>();
                VitalsHud hud = player.AddComponent<VitalsHud>();
                PlayerInventory inventory = player.AddComponent<PlayerInventory>();
                PlayerInteractor interactor = player.AddComponent<PlayerInteractor>();
                InventoryHud inventoryHud = player.AddComponent<InventoryHud>();
                player.AddComponent<PlayerExploration>();
                player.AddComponent<MapHud>();

                var pivot = new GameObject("CameraPivot");
                pivot.transform.SetParent(player.transform, false);
                pivot.transform.localPosition = new Vector3(0f, 0.7f, 0f);
                pivot.tag = "MainCamera";
                Camera camera = pivot.AddComponent<Camera>();
                camera.fieldOfView = 70f;
                camera.nearClipPlane = 0.05f;
                pivot.AddComponent<AudioListener>();

                using var serializedLook = new SerializedObject(look);
                serializedLook.FindProperty("cameraPivot").objectReferenceValue = pivot.transform;
                serializedLook.ApplyModifiedPropertiesWithoutUndo();

                using var serializedInput = new SerializedObject(input);
                serializedInput.FindProperty("actions").objectReferenceValue = actions;
                serializedInput.FindProperty("swim").objectReferenceValue = swim;
                serializedInput.FindProperty("look").objectReferenceValue = look;
                serializedInput.FindProperty("interactor").objectReferenceValue = interactor;
                serializedInput.ApplyModifiedPropertiesWithoutUndo();

                using var serializedVitals = new SerializedObject(vitals);
                serializedVitals.FindProperty("profile").objectReferenceValue = profile;
                serializedVitals.ApplyModifiedPropertiesWithoutUndo();

                using var serializedHud = new SerializedObject(hud);
                serializedHud.FindProperty("vitals").objectReferenceValue = vitals;
                serializedHud.ApplyModifiedPropertiesWithoutUndo();

                using var serializedInventory = new SerializedObject(inventory);
                serializedInventory.FindProperty("content").objectReferenceValue = content;
                serializedInventory.ApplyModifiedPropertiesWithoutUndo();

                using var serializedInteractor = new SerializedObject(interactor);
                serializedInteractor.FindProperty("view").objectReferenceValue = pivot.transform;
                serializedInteractor.ApplyModifiedPropertiesWithoutUndo();

                using var serializedInventoryHud = new SerializedObject(inventoryHud);
                serializedInventoryHud.FindProperty("inventory").objectReferenceValue = inventory;
                serializedInventoryHud.FindProperty("interactor").objectReferenceValue = interactor;
                serializedInventoryHud.ApplyModifiedPropertiesWithoutUndo();

                GameObject prefab = PrefabUtility.SaveAsPrefabAsset(player, PrefabPath);
                if (prefab == null)
                    throw new InvalidOperationException($"Could not save {PrefabPath}.");

                if (!prefab.TryGetComponent(out PlayerInputReader savedInput))
                    throw new InvalidOperationException($"Missing PlayerInputReader on saved prefab {PrefabPath}.");

                using var serializedSavedInput = new SerializedObject(savedInput);
                if (serializedSavedInput.FindProperty("actions").objectReferenceValue == null)
                    throw new InvalidOperationException($"Missing PlayerInputReader.actions on saved prefab {PrefabPath}.");

                if (!prefab.TryGetComponent(out PlayerVitals savedVitals) || !prefab.TryGetComponent(out VitalsHud savedHud))
                    throw new InvalidOperationException($"Missing vitals components on saved prefab {PrefabPath}.");

                using var serializedSavedVitals = new SerializedObject(savedVitals);
                using var serializedSavedHud = new SerializedObject(savedHud);
                if (serializedSavedVitals.FindProperty("profile").objectReferenceValue != profile ||
                    serializedSavedHud.FindProperty("vitals").objectReferenceValue != savedVitals)
                    throw new InvalidOperationException($"Missing or incorrect vitals references on saved prefab {PrefabPath}.");

                if (!prefab.TryGetComponent(out PlayerInventory savedInventory) ||
                    !prefab.TryGetComponent(out PlayerInteractor savedInteractor) ||
                    !prefab.TryGetComponent(out InventoryHud savedInventoryHud))
                    throw new InvalidOperationException($"Missing inventory components on saved prefab {PrefabPath}.");

                using var serializedSavedInventory = new SerializedObject(savedInventory);
                using var serializedSavedInteractor = new SerializedObject(savedInteractor);
                using var serializedSavedInventoryHud = new SerializedObject(savedInventoryHud);
                Camera savedCamera = prefab.GetComponentInChildren<Camera>();
                if (savedCamera == null ||
                    serializedSavedInventory.FindProperty("content").objectReferenceValue != content ||
                    serializedSavedInteractor.FindProperty("view").objectReferenceValue != savedCamera.transform ||
                    serializedSavedInput.FindProperty("interactor").objectReferenceValue != savedInteractor ||
                    serializedSavedInventoryHud.FindProperty("inventory").objectReferenceValue != savedInventory ||
                    serializedSavedInventoryHud.FindProperty("interactor").objectReferenceValue != savedInteractor)
                    throw new InvalidOperationException($"Missing or incorrect inventory references on saved prefab {PrefabPath}.");

                return prefab;
            }
            finally
            {
                Object.DestroyImmediate(player);
            }
        }

        private static GameObject UpdateExplorationPrefab(GameObject prefab)
        {
            if (prefab.GetComponent<PlayerExploration>() != null && prefab.GetComponent<MapHud>() != null)
                return prefab;

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                if (root.GetComponent<PlayerExploration>() == null)
                    root.AddComponent<PlayerExploration>();
                if (root.GetComponent<MapHud>() == null)
                    root.AddComponent<MapHud>();

                GameObject updated = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                if (updated == null)
                    throw new InvalidOperationException($"Could not add exploration components to {PrefabPath}.");

                return updated;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void BuildArena(Material material)
        {
            Transform parent = new GameObject("Arena").transform;
            float width = 2f * HalfWidth;
            float height = WaterY - FloorY;
            float outerWidth = width + 2f * WallThickness;
            float wallCenter = HalfWidth + WallThickness / 2f;
            float midDepth = (FloorY + WaterY) / 2f;
            var slabSize = new Vector3(outerWidth, WallThickness, outerWidth);
            var sideWallSize = new Vector3(WallThickness, height, outerWidth);
            var endWallSize = new Vector3(width, height, WallThickness);

            float outerEdge = HalfWidth + WallThickness;
            float shaftWest = ShaftX - ShaftHalfWidth;
            float shaftEast = ShaftX + ShaftHalfWidth;
            float shaftSouth = ShaftZ - ShaftHalfWidth;
            float shaftNorth = ShaftZ + ShaftHalfWidth;
            CreateFloorSection(parent, "Floor West", -outerEdge, shaftWest, -outerEdge, outerEdge, material);
            CreateFloorSection(parent, "Floor East", shaftEast, outerEdge, -outerEdge, outerEdge, material);
            CreateFloorSection(parent, "Floor South", shaftWest, shaftEast, -outerEdge, shaftSouth, material);
            CreateFloorSection(parent, "Floor North", shaftWest, shaftEast, shaftNorth, outerEdge, material);

            CreateBox(parent, "Ceiling", new Vector3(0f, WaterY + WallThickness / 2f, 0f), slabSize, material);
            CreateBox(parent, "West Wall", new Vector3(-wallCenter, midDepth, 0f), sideWallSize, material);
            const float doorHalfWidth = 4f;
            const float doorTop = -6f;
            const float doorBottom = -14f;
            float sideLength = outerEdge - doorHalfWidth;
            float sideCenter = (outerEdge + doorHalfWidth) / 2f;
            var eastSideSize = new Vector3(WallThickness, height, sideLength);
            CreateBox(parent, "East Wall", new Vector3(wallCenter, midDepth, -sideCenter), eastSideSize, material);
            CreateBox(parent, "East Wall North", new Vector3(wallCenter, midDepth, sideCenter), eastSideSize, material);
            CreateBox(parent, "East Wall Above Door", new Vector3(wallCenter, (WaterY + doorTop) / 2f, 0f),
                new Vector3(WallThickness, WaterY - doorTop, 2f * doorHalfWidth), material);
            CreateBox(parent, "East Wall Below Door", new Vector3(wallCenter, (FloorY + doorBottom) / 2f, 0f),
                new Vector3(WallThickness, doorBottom - FloorY, 2f * doorHalfWidth), material);
            CreateBox(parent, "South Wall", new Vector3(0f, midDepth, -wallCenter), endWallSize, material);
            CreateBox(parent, "North Wall", new Vector3(0f, midDepth, wallCenter), endWallSize, material);
        }

        private static Transform BuildLagoon(Material arena, Material mantaMaterial, Material marker, CreatureDefinition definition,
            GameContent content)
        {
            Transform lagoon = new GameObject("Lagoon").transform;
            const float west = HalfWidth + WallThickness;
            const float east = 100f;
            const float halfDepth = 15f;
            float length = east - west;
            float centerX = (west + east) / 2f;
            float centerY = (FloorY + WaterY) / 2f;
            float height = WaterY - FloorY;
            var slab = new Vector3(length + WallThickness, WallThickness, 2f * (halfDepth + WallThickness));
            CreateBox(lagoon, "Lagoon Floor", new Vector3(centerX + WallThickness / 2f, FloorY - WallThickness / 2f, 0f),
                slab, arena);
            CreateBox(lagoon, "Lagoon Ceiling", new Vector3(centerX + WallThickness / 2f, WaterY + WallThickness / 2f, 0f),
                slab, arena);
            CreateBox(lagoon, "Lagoon East Wall", new Vector3(east + WallThickness / 2f, centerY, 0f),
                new Vector3(WallThickness, height, slab.z), arena);
            var longWall = new Vector3(length, height, WallThickness);
            float wallZ = halfDepth + WallThickness / 2f;
            CreateBox(lagoon, "Lagoon North Wall", new Vector3(centerX, centerY, wallZ), longWall, arena);
            CreateBox(lagoon, "Lagoon South Wall", new Vector3(centerX, centerY, -wallZ), longWall, arena);
            BuildRefillStation("Lagoon Refill Station", LagoonRefillPosition, marker, lagoon);

            Vector3[] positions =
            {
                new(40f, -10f, 0f), new(48f, -8f, 8f), new(70f, -11f, 6f),
                new(68f, -14f, -8f), new(46f, -12f, -9f)
            };
            BuildManta(lagoon, definition, content, mantaMaterial, positions);
            return lagoon;
        }

        internal static void BuildManta(Transform lagoon, CreatureDefinition definition, GameContent content,
            Material mantaMaterial, Vector3[] positions)
        {
            var routeObject = new GameObject("Manta Waypoints");
            routeObject.transform.SetParent(lagoon, false);
            WaypointRoute route = routeObject.AddComponent<WaypointRoute>();
            route.points = new Transform[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                Transform point = new GameObject($"Waypoint {i + 1}").transform;
                point.SetParent(routeObject.transform, false);
                point.localPosition = positions[i];
                route.points[i] = point;
            }

            var manta = new GameObject("Manta");
            manta.transform.SetParent(lagoon, false);
            manta.transform.localPosition = positions[0];
            CharacterController controller = manta.AddComponent<CharacterController>();
            controller.radius = 1f;
            // Preserve the original clearance below the manta and cover the rider above it.
            controller.height = 4.2f;
            controller.center = Vector3.up * 1.1f;
            controller.stepOffset = 0f;
            controller.minMoveDistance = 0f;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "Manta Body";
            body.transform.SetParent(manta.transform, false);
            body.transform.localScale = new Vector3(3.2f, 0.45f, 1.8f);
            body.GetComponent<Renderer>().sharedMaterial = mantaMaterial;
            Object.DestroyImmediate(body.GetComponent<Collider>());

            Transform seat = new GameObject("Seat").transform;
            seat.SetParent(manta.transform, false);
            seat.localPosition = Vector3.up * 2f;

            using var serializedManta = new SerializedObject(manta.AddComponent<MantaCreature>());
            serializedManta.FindProperty("creatureId").stringValue = "creature.manta.traversal";
            serializedManta.FindProperty("definition").objectReferenceValue = definition;
            serializedManta.FindProperty("content").objectReferenceValue = content;
            serializedManta.FindProperty("route").objectReferenceValue = route;
            serializedManta.FindProperty("seat").objectReferenceValue = seat;
            serializedManta.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildSharkArea(Transform lagoon, CreatureDefinition definition, GameContent content,
            Material sharkMaterial, Material pulseMaterial, Material rock)
        {
            Vector3[] positions =
            {
                new(76f, -11f, -10f), new(83f, -9f, -8f),
                new(90f, -12f, -6f), new(83f, -14f, -11f)
            };
            BuildShark(lagoon, definition, content, sharkMaterial, pulseMaterial, positions);
            BuildTabletCave(lagoon, rock);

            GameObject wreck = CreateBox(lagoon, "Lagoon Wreck", new Vector3(26f, -18.5f, -10f),
                new Vector3(4f, 3f, 3f), rock);
            CreateSonarSignal(lagoon, "Batık enkaz", "signal.lagoon_wreck",
                wreck.transform.localPosition + Vector3.up * 2f, hidden: false);
            CreateBox(lagoon, "Shark Route Wall", new Vector3(86f, -12f, 1f),
                new Vector3(1.5f, 7f, 7f), rock);
            CreateBox(lagoon, "Shark Route Rock", new Vector3(91f, -16f, -1f),
                new Vector3(3f, 5f, 4f), rock);
        }

        internal static void BuildShark(Transform lagoon, CreatureDefinition definition, GameContent content,
            Material sharkMaterial, Material pulseMaterial, Vector3[] positions, WorldBoundary worldBoundary = null)
        {
            Transform routeRoot = new GameObject("Shark Waypoints").transform;
            routeRoot.SetParent(lagoon, false);
            WaypointRoute route = routeRoot.gameObject.AddComponent<WaypointRoute>();
            route.points = new Transform[positions.Length];
            for (int i = 0; i < positions.Length; i++)
            {
                Transform point = new GameObject($"Waypoint {i + 1}").transform;
                point.SetParent(routeRoot, false);
                point.localPosition = positions[i];
                route.points[i] = point;
            }

            var shark = new GameObject("Shark");
            shark.transform.SetParent(lagoon, false);
            shark.transform.localPosition = positions[0];
            CharacterController controller = shark.AddComponent<CharacterController>();
            controller.radius = 0.75f;
            controller.height = 1.5f;
            controller.stepOffset = 0f;
            controller.minMoveDistance = 0f;

            GameObject body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Shark Body";
            body.transform.SetParent(shark.transform, false);
            body.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            body.transform.localScale = new Vector3(1.4f, 1.7f, 1.2f);
            body.GetComponent<Renderer>().sharedMaterial = sharkMaterial;
            Object.DestroyImmediate(body.GetComponent<Collider>());
            CreateBox(shark.transform, "Shark Fin", new Vector3(0f, 0.78f, -0.2f),
                new Vector3(0.2f, 0.55f, 0.7f), sharkMaterial, collidable: false);

            using var serializedShark = new SerializedObject(shark.AddComponent<SharkCreature>());
            serializedShark.FindProperty("creatureId").stringValue = "creature.shark.traversal";
            serializedShark.FindProperty("definition").objectReferenceValue = definition;
            serializedShark.FindProperty("content").objectReferenceValue = content;
            serializedShark.FindProperty("route").objectReferenceValue = route;
            serializedShark.FindProperty("homePoint").objectReferenceValue = route.points[0];
            serializedShark.FindProperty("pulseMaterial").objectReferenceValue = pulseMaterial;
            if (worldBoundary != null)
                serializedShark.FindProperty("worldBoundary").objectReferenceValue = worldBoundary;
            serializedShark.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildCrystalCave(Transform lagoon, GameContent content, Shader shader, Material rock)
        {
            const string label = "Kristal Mağarası";
            Transform cave = new GameObject(label).transform;
            cave.SetParent(lagoon, false);
            cave.localPosition = new Vector3(31f, -11f, -10f);
            BuildCaveSection(cave, "Crystal Room", Vector3.zero, new Vector3(10f, 7f, 8f), rock, closedEnd: true);
            BuildExplorationSite(cave, label, "location.crystal_cave", "journal.crystal_cave",
                Vector3.zero, new Vector3(10f, 7f, 8f));

            Material crystal = GetOrCreateMaterial("Traversal_Crystal", shader, new Color(0.62f, 0.36f, 0.95f));
            BuildResourceNodes(cave, content, "crystal", crystal, 1, new[]
            {
                new Vector3(2f, 0f, -2f), new Vector3(2f, 0f, 2f)
            });
        }

        private static void BuildTabletCave(Transform lagoon, Material rock)
        {
            const string label = "Tablet Mağarası";
            const string signalId = "signal.tablet_cave";
            Transform cave = new GameObject(label).transform;
            cave.SetParent(lagoon, false);
            cave.localPosition = new Vector3(94f, -13f, 8f);

            Vector3 tunnelCenter = new(-6f, 0f, 0f);
            Vector3 tunnelClearance = new(4f, 6f, 5f);
            BuildCaveSection(cave, "Tablet Tunnel", tunnelCenter, tunnelClearance, rock);
            BuildCaveSection(cave, "Cave", Vector3.zero, new Vector3(8f, 6f, 7f), rock, closedEnd: true);
            BuildExplorationSite(cave, label, "location.tablet_cave", "journal.tablet_cave",
                new Vector3(-2f, 0f, 0f), new Vector3(12f, 6f, 5f), signalId);
            Vector3 entrance = tunnelCenter - Vector3.right * (tunnelClearance.x * 0.5f);
            CreateSonarSignal(cave, label, signalId, entrance, hidden: true);

            Material tabletMaterial = GetOrCreateMaterial("Traversal_Tablet", rock.shader, new Color(0.77f, 0.52f, 0.24f));
            BuildTablet(cave, new Vector3(2.5f, 0.7f, 0f), tabletMaterial, signalId);
        }

        internal static void BuildTablet(Transform cave, Vector3 position, Material material, string signalId)
        {
            GameObject tablet = CreateBox(cave, "First Tablet", position,
                new Vector3(0.3f, 0.9f, 0.7f), material);
            tablet.GetComponent<BoxCollider>().isTrigger = true;
            using var pickup = new SerializedObject(tablet.AddComponent<TabletPickup>());
            pickup.FindProperty("findingId").stringValue = "finding.first_tablet";
            pickup.FindProperty("displayName").stringValue = "Yol gözcüsünün tableti";
            pickup.FindProperty("journalEntryId").stringValue = "journal.first_tablet";
            pickup.FindProperty("requiredSignalId").stringValue = signalId;
            pickup.ApplyModifiedPropertiesWithoutUndo();
        }

        // Sections are open on the west side. A tunnel can also open into a room to the east.
        private static void BuildCaveSection(Transform parent, string label, Vector3 center, Vector3 clearance,
            Material rock, bool closedEnd = false)
        {
            const float thickness = 0.5f;
            float wall = (clearance.z + thickness) * 0.5f;
            float slab = (clearance.y + thickness) * 0.5f;
            Vector3 side = new(clearance.x, clearance.y, thickness);
            Vector3 horizontal = new(clearance.x, thickness, clearance.z + 2f * thickness);
            CreateBox(parent, label + " North", center + Vector3.forward * wall, side, rock);
            CreateBox(parent, label + " South", center + Vector3.back * wall, side, rock);
            CreateBox(parent, label + " Roof", center + Vector3.up * slab, horizontal, rock);
            CreateBox(parent, label + " Floor", center + Vector3.down * slab, horizontal, rock);
            if (closedEnd)
                CreateBox(parent, label + " Back", center + Vector3.right * ((clearance.x + thickness) * 0.5f),
                    new Vector3(thickness, clearance.y, clearance.z + 2f * thickness), rock);
        }

        internal static void BuildExplorationSite(Transform parent, string label, string locationId, string journalEntryId,
            Vector3 center, Vector3 size, string signalId = "")
        {
            var volume = new GameObject("Exploration Site");
            volume.transform.SetParent(parent, false);
            volume.transform.localPosition = center;
            ExplorationSite site = volume.AddComponent<ExplorationSite>();
            BoxCollider trigger = volume.GetComponent<BoxCollider>();
            trigger.size = size;
            trigger.isTrigger = true;
            Rigidbody body = volume.GetComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            using var serializedSite = new SerializedObject(site);
            serializedSite.FindProperty("locationId").stringValue = locationId;
            serializedSite.FindProperty("displayName").stringValue = label;
            serializedSite.FindProperty("journalEntryId").stringValue = journalEntryId;
            serializedSite.FindProperty("signalId").stringValue = signalId;
            serializedSite.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void CreateSonarSignal(Transform parent, string label, string id, Vector3 position, bool hidden)
        {
            var signal = new GameObject(label).AddComponent<SonarSignal>();
            signal.transform.SetParent(parent, false);
            signal.transform.localPosition = position;
            signal.signalId = id;
            signal.displayName = label;
            signal.hiddenUntilScanned = hidden;
        }

        private static void CreateFloorSection(Transform parent, string name, float west, float east,
            float south, float north, Material material)
        {
            var center = new Vector3((west + east) / 2f, FloorY - WallThickness / 2f, (south + north) / 2f);
            var size = new Vector3(east - west, WallThickness, north - south);
            CreateBox(parent, name, center, size, material);
        }

        private static void BuildShaft(Material material, Material marker, VitalsProfile profile)
        {
            Transform parent = new GameObject("Deep Shaft").transform;
            parent.position = new Vector3(ShaftX, 0f, ShaftZ);
            float width = 2f * ShaftHalfWidth;
            float outerWidth = width + 2f * WallThickness;
            float wallCenter = ShaftHalfWidth + WallThickness / 2f;
            float wallTop = FloorY - WallThickness;
            float height = wallTop - ShaftFloorY;
            float midDepth = (wallTop + ShaftFloorY) / 2f;
            var sideWallSize = new Vector3(WallThickness, height, outerWidth);
            var endWallSize = new Vector3(width, height, WallThickness);

            CreateBox(parent, "Shaft Floor", new Vector3(0f, ShaftFloorY - WallThickness / 2f, 0f),
                new Vector3(outerWidth, WallThickness, outerWidth), material);
            CreateBox(parent, "Shaft West Wall", new Vector3(-wallCenter, midDepth, 0f), sideWallSize, material);
            CreateBox(parent, "Shaft East Wall", new Vector3(wallCenter, midDepth, 0f), sideWallSize, material);
            CreateBox(parent, "Shaft South Wall", new Vector3(0f, midDepth, -wallCenter), endWallSize, material);
            CreateBox(parent, "Shaft North Wall", new Vector3(0f, midDepth, wallCenter), endWallSize, material);

            float safeDepth = profile.settings.safeDepth;
            float markerY = profile.settings.waterSurfaceY - safeDepth;
            if (markerY > ShaftFloorY && markerY < wallTop)
            {
                string name = $"Safe depth {safeDepth:0.##} m";
                var stripeSize = new Vector3(width, 0.2f, 0.05f);
                CreateBox(parent, name + " South", new Vector3(0f, markerY, -ShaftHalfWidth), stripeSize, marker, collidable: false);
                CreateBox(parent, name + " North", new Vector3(0f, markerY, ShaftHalfWidth), stripeSize, marker, collidable: false);
            }
        }

        internal static RefillZone BuildRefillStation(string name, Vector3 position, Material material,
            Transform parent = null, bool isCamp = false)
        {
            var station = new GameObject(name);
            station.transform.SetParent(parent, false);
            station.transform.position = position;
            BoxCollider trigger = station.AddComponent<BoxCollider>();
            trigger.size = Vector3.one * 4f;
            trigger.isTrigger = true;

            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            marker.name = "Refill Station Marker";
            marker.transform.SetParent(station.transform, false);
            marker.transform.localPosition = Vector3.down * 1.5f;
            marker.transform.localScale = new Vector3(1.5f, 0.35f, 1.5f);
            marker.GetComponent<Renderer>().sharedMaterial = material;
            Object.DestroyImmediate(marker.GetComponent<Collider>());

            var respawnPoint = new GameObject("RespawnPoint").transform;
            respawnPoint.SetParent(station.transform, false);
            RefillZone zone = station.AddComponent<RefillZone>();
            using var serializedZone = new SerializedObject(zone);
            serializedZone.FindProperty("respawnPoint").objectReferenceValue = respawnPoint;
            serializedZone.FindProperty("isCamp").boolValue = isCamp;
            serializedZone.ApplyModifiedPropertiesWithoutUndo();
            return zone;
        }

        private static void BuildInventoryObjects(GameContent content, Shader shader, Material obstacle, Material planMaterial)
        {
            Transform parent = new GameObject("Inventory Objects").transform;
            BuildWorkbench(parent, content, CampPosition, obstacle);

            Material scrap = GetOrCreateMaterial("Traversal_Scrap", shader, new Color(0.70f, 0.34f, 0.18f));
            Material fiber = GetOrCreateMaterial("Traversal_Fiber", shader, new Color(0.28f, 0.75f, 0.34f));
            BuildResourceNodes(parent, content, "scrap", scrap, 0, new[]
            {
                new Vector3(-3f, -11f, -12f), new Vector3(-7f, -12f, -8f), new Vector3(-12f, -15f, -4f),
                new Vector3(6f, -16f, 3f), new Vector3(16f, -12f, -8f), new Vector3(-12f, -13f, 13f)
            });
            BuildResourceNodes(parent, content, "fiber", fiber, 0, new[]
            {
                new Vector3(-4f, -14f, -8f), new Vector3(-11f, -17f, 3f), new Vector3(13f, -11f, 6f)
            });
            BuildPlanPickup(parent, content, new Vector3(5f, -9f, 5.5f), planMaterial);
        }

        internal static void BuildWorkbench(Transform parent, GameContent content, Vector3 camp, Material material)
        {
            GameObject bench = CreateBox(parent, "Camp Workbench", camp + new Vector3(1.2f, 0f, -0.35f),
                new Vector3(1.2f, 1.4f, 1f), material);
            using var serializedBench = new SerializedObject(bench.AddComponent<CampWorkbench>());
            serializedBench.FindProperty("content").objectReferenceValue = content;
            serializedBench.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void BuildPlanPickup(Transform parent, GameContent content, Vector3 position, Material material)
        {
            ItemDefinition plan = content.FindItem("plan.depth_module_1");
            if (plan == null)
                throw new InvalidOperationException("GameContent is missing plan.depth_module_1.");

            GameObject pickup = CreateBox(parent, "Depth Module I Plan", position,
                new Vector3(0.6f, 0.4f, 0.3f), material);
            using var serializedPickup = new SerializedObject(pickup.AddComponent<PlanPickup>());
            serializedPickup.FindProperty("planId").stringValue = plan.id;
            serializedPickup.FindProperty("displayName").stringValue = plan.displayName;
            serializedPickup.ApplyModifiedPropertiesWithoutUndo();
        }

        internal static void BuildResourceNodes(Transform parent, GameContent content, string resource, Material material,
            int toolTier, Vector3[] positions)
        {
            ItemDefinition item = content.FindItem("item." + resource);
            if (item == null)
                throw new InvalidOperationException($"GameContent is missing item.{resource}.");

            for (int i = 0; i < positions.Length; i++)
            {
                string id = $"node.{resource}.{i + 1:00}";
                GameObject node = CreateBox(parent, id, positions[i], Vector3.one * 0.6f, material);
                using var serializedNode = new SerializedObject(node.AddComponent<ResourceNode>());
                serializedNode.FindProperty("nodeId").stringValue = id;
                serializedNode.FindProperty("item").objectReferenceValue = item;
                serializedNode.FindProperty("stock").intValue = 2;
                serializedNode.FindProperty("requiredToolTier").intValue = toolTier;
                serializedNode.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void BuildObstacles(Material material)
        {
            Transform parent = new GameObject("Obstacles").transform;
            CreateBox(parent, "Pillar", new Vector3(0f, FloorY + 5f, -4f), new Vector3(1f, 10f, 1f), material);

            var passageBlockSize = new Vector3(2f, 4f, 5f);
            CreateBox(parent, "Narrow Passage Left", new Vector3(-9.5f, FloorY + 2f, -3f), passageBlockSize, material);
            CreateBox(parent, "Narrow Passage Right", new Vector3(-6.5f, FloorY + 2f, -3f), passageBlockSize, material);

            const float tunnelHeight = 2.2f;
            const float panelThickness = 0.5f;
            var tunnelWallSize = new Vector3(panelThickness, tunnelHeight, 6f);
            CreateBox(parent, "Low Tunnel Left", new Vector3(8.25f, FloorY + tunnelHeight / 2f, 1f), tunnelWallSize, material);
            CreateBox(parent, "Low Tunnel Right", new Vector3(11.75f, FloorY + tunnelHeight / 2f, 1f), tunnelWallSize, material);
            CreateBox(parent, "Low Tunnel Roof", new Vector3(10f, FloorY + tunnelHeight + panelThickness / 2f, 1f),
                new Vector3(4f, panelThickness, 6f), material);

            const float rampAngle = 30f;
            var rampSize = new Vector3(4f, 0.5f, 6f);
            Quaternion rampRotation = Quaternion.Euler(-rampAngle, 0f, 0f);
            // Put the lower edge of the top face at floor level.
            Vector3 lowerTopEdge = rampRotation * new Vector3(0f, rampSize.y / 2f, -rampSize.z / 2f);
            GameObject ramp = CreateBox(parent, "Ramp", new Vector3(-9f, FloorY - lowerTopEdge.y, 11f), rampSize, material);
            ramp.transform.localRotation = rampRotation;

            CreateBox(parent, "Suspended Box", new Vector3(5f, -9f, 8f), new Vector3(3f, 3f, 3f), material);
        }

        private static void BuildMarkers(Material markerA, Material markerB)
        {
            Transform parent = new GameObject("Reference Markers").transform;
            const int gridSpacing = 5;
            for (int x = -15; x <= 15; x += gridSpacing)
            {
                for (int z = -15; z <= 15; z += gridSpacing)
                {
                    CreateBox(parent, $"Grid ({x}, {z})", new Vector3(x, FloorY + 0.025f, z),
                        new Vector3(0.25f, 0.05f, 0.25f), markerB, collidable: false);
                }
            }

            const float corner = HalfWidth - 1f;
            var markerSize = Vector3.one * 0.75f;
            foreach (float x in new[] { -corner, corner })
            {
                foreach (float z in new[] { -corner, corner })
                {
                    string cornerName = (z < 0f ? "South" : "North") + (x < 0f ? "west" : "east");
                    Material lower = x < 0f ? markerA : markerB;
                    Material upper = z < 0f ? markerA : markerB;
                    CreateBox(parent, $"{cornerName} Lower", new Vector3(x, -15f, z), markerSize, lower, collidable: false);
                    CreateBox(parent, $"{cornerName} Upper", new Vector3(x, -5f, z), markerSize, upper, collidable: false);
                }
            }
        }

        internal static GameObject SpawnPlayer(GameObject prefab, Scene scene, Transform initialCheckpoint,
            Vector3? spawnPosition = null)
        {
            Transform spawn = new GameObject("PlayerSpawn").transform;
            spawn.position = spawnPosition ?? new Vector3(0f, -10f, -15f);
            var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            player.transform.SetPositionAndRotation(spawn.position, Quaternion.identity);
            using var vitals = new SerializedObject(player.GetComponent<PlayerVitals>());
            vitals.FindProperty("initialCheckpoint").objectReferenceValue = initialCheckpoint;
            vitals.ApplyModifiedPropertiesWithoutUndo();
            return player;
        }

        private static void ConfigureLighting()
        {
            var lightObject = new GameObject("Directional Light");
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Directional;
            light.shadows = LightShadows.None;
            light.intensity = 1f;
            RenderSettings.sun = light;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.06f, 0.28f, 0.34f);
            RenderSettings.fogDensity = 0.03f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.06f, 0.11f, 0.20f);
        }

        private static Material GetOrCreateMaterial(string name, Shader shader, Color color)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
                return existing;

            var material = new Material(shader) { color = color };
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        private static GameObject CreateBox(Transform parent, string name, Vector3 position, Vector3 size,
            Material material, bool collidable = true)
        {
            GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            if (!collidable)
                Object.DestroyImmediate(box.GetComponent<BoxCollider>());

            return box;
        }
    }
}
