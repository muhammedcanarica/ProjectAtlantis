#if UNITY_EDITOR
using System.Collections;
using System.IO;
using System.Reflection;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Persistence;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class TraversalInputPlayModeTests
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";

        private readonly PlayModeInputSettings inputSettings = new();
        private Scene traversalScene;
        private Keyboard keyboard;
        private Gamepad gamepad;
        private Mouse mouse;
        private string saveRoot;
        private float previousCaptureDeltaTime;
        private InputActionAsset actions;
        private PlayerInputReader reader;
        private ReadOnlyArray<InputDevice>? previousDevices;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;

        private bool previousLegacySystems;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousCaptureDeltaTime = Time.captureDeltaTime;
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            previousDevices = null;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "The traversal test requires normal game time.");

            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(actions, Is.Not.Null);
            if (actions.devices.HasValue)
                previousDevices = actions.devices.Value.ToArray();
            inputSettings.Apply();
            keyboard = inputSettings.AddDevice<Keyboard>();
            actions.devices = new InputDevice[] { keyboard };

            SaveManager.TestSaveRoot = string.Empty;
            yield return LoadTraversalScene();
        }

        private IEnumerator LoadTraversalScene()
        {
            traversalScene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Assert.That(traversalScene.isLoaded, Is.True, $"Could not load {ScenePath}.");

            reader = traversalScene.GetRootGameObjects()
                .Select(root => root.GetComponentInChildren<PlayerInputReader>())
                .FirstOrDefault(candidate => candidate != null);
            Assert.That(reader, Is.Not.Null, "The traversal scene must contain a player input reader.");
        }

        [UnityTest]
        public IEnumerator TraversalLagoonIsReachableAndSupportsKeyboardMountAndTravel()
        {
            GameObject lagoon = traversalScene.GetRootGameObjects().SingleOrDefault(root => root.name == "Lagoon");
            Assert.That(lagoon, Is.Not.Null);
            MantaCreature manta = lagoon.GetComponentInChildren<MantaCreature>();
            Assert.That(manta, Is.Not.Null);
            Assert.That(manta.isActiveAndEnabled, Is.True);
            var mantaController = manta.GetComponent<CharacterController>();
            Assert.That(mantaController, Is.Not.Null);
            Assert.That(mantaController.enabled, Is.True);
            RefillZone refill = lagoon.GetComponentInChildren<RefillZone>();
            Assert.That(refill, Is.Not.Null);
            Assert.That(refill.isActiveAndEnabled, Is.True);

            using var serializedManta = new SerializedObject(manta);
            var route = serializedManta.FindProperty("route").objectReferenceValue as WaypointRoute;
            Assert.That(route, Is.Not.Null);
            Assert.That(route.transform.IsChildOf(lagoon.transform), Is.True);
            Assert.That(route.points.Length, Is.GreaterThanOrEqualTo(4));
            Assert.That(route.points.All(point => point != null), Is.True);

            var controller = reader.GetComponent<CharacterController>();
            var swim = reader.GetComponent<PlayerSwimController>();
            var inventory = reader.GetComponent<PlayerInventory>();
            var interactor = reader.GetComponent<PlayerInteractor>();
            using var serializedInteractor = new SerializedObject(interactor);
            var view = serializedInteractor.FindProperty("view").objectReferenceValue as Transform;
            Assert.That(view, Is.Not.Null);

            // The doorway spans x = 20 to 21, centered at y = -10 and z = 0.
            Quaternion faceLagoon = Quaternion.LookRotation(Vector3.right);
            PlacePlayer(controller, new Vector3(17f, -10f, 0f), faceLagoon);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            float deadline = Time.time + 4f;
            while (reader.transform.position.x < 24f && Time.time < deadline)
                yield return null;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(reader.transform.position.x, Is.GreaterThanOrEqualTo(24f),
                "The player capsule must swim from the camp side through the opening into Lagoon.");
            yield return new WaitForSeconds(0.75f);
            Assert.That(swim.Velocity.magnitude, Is.LessThan(0.01f));

            Vector3 pivotOffset = faceLagoon * reader.transform.InverseTransformPoint(view.position);
            PlacePlayer(controller, mantaController.bounds.center - Vector3.right * 2.5f - pivotOffset, faceLagoon);
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(manta));

            yield return PressInteract();
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            for (int i = 0; i < 3; i++)
                manta.Bonding.Submit(i, true, Time.timeAsDouble);
            yield return null;
            Assert.That(manta.State.IsBonded, Is.True);

            inventory.State.Equipment.Add("item.saddle");
            yield return PressInteract();
            Assert.That(manta.State.Equipped, Does.Contain("item.saddle"));
            Assert.That(manta.IsMounted, Is.False);
            yield return PressInteract();
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(interactor.Override, Is.SameAs(manta));
            Assert.That(swim.enabled || controller.enabled, Is.False);

            float startX = manta.transform.position.x;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSeconds(0.6f);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(manta.transform.position.x - startX, Is.GreaterThan(0.4f));
            Assert.That(manta.CurrentSpeed, Is.Positive);

            yield return PressInteract();
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(interactor.Override, Is.Null);
            Assert.That(swim.enabled && controller.enabled, Is.True);
        }

        private IEnumerator PressInteract()
        {
            Cursor.lockState = CursorLockMode.Locked;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            for (int frame = 0; frame < 3; frame++)
                yield return null;
            Assert.That(keyboard.eKey.isPressed, Is.True);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator TraversalPlayerSwimsAndStopsUsingOnlyTestKeyboard()
        {
            Assert.That(reader.isActiveAndEnabled, Is.True);
            using var serializedReader = new SerializedObject(reader);
            Assert.That(serializedReader.FindProperty("actions").objectReferenceValue, Is.EqualTo(actions));
            PlayerSwimController swim = reader.GetComponent<PlayerSwimController>();
            Assert.That(swim, Is.Not.Null);
            Assert.That(swim.isActiveAndEnabled, Is.True);

            Transform player = swim.transform;
            Vector3 start = player.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return new WaitForSeconds(0.8f);
            Assert.That(player.position.z - start.z, Is.GreaterThan(0.5f), "W should move the player along +Z.");

            float startY = player.position.y;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return new WaitForSeconds(0.8f);
            Assert.That(player.position.y - startY, Is.GreaterThan(0.5f), "Space should move the player along +Y.");

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return new WaitForSeconds(0.85f);
            Assert.That(swim.Velocity.magnitude, Is.LessThan(0.01f));

            Vector3 stoppedPosition = player.position;
            yield return new WaitForSeconds(0.25f);
            Assert.That(Vector3.Distance(player.position, stoppedPosition), Is.LessThanOrEqualTo(0.001f));
        }

        [UnityTest]
        public IEnumerator TraversalSceneWiresVitalsAndConsumesOxygenAfterLeavingCamp()
        {
            PlayerVitals vitals = reader.GetComponent<PlayerVitals>();
            Assert.That(vitals, Is.Not.Null);
            Assert.That(vitals.isActiveAndEnabled, Is.True);
            using var serializedVitals = new SerializedObject(vitals);
            Assert.That(serializedVitals.FindProperty("profile").objectReferenceValue, Is.InstanceOf<VitalsProfile>());
            Assert.That(vitals.Vitals, Is.Not.Null);

            GameObject[] roots = traversalScene.GetRootGameObjects();
            VitalsHud hud = roots.SelectMany(root => root.GetComponentsInChildren<VitalsHud>())
                .FirstOrDefault(candidate => candidate.isActiveAndEnabled);
            Assert.That(hud, Is.Not.Null, "The traversal scene must contain an active vitals HUD.");
            using var serializedHud = new SerializedObject(hud);
            Assert.That(serializedHud.FindProperty("vitals").objectReferenceValue, Is.EqualTo(vitals));

            int activeStations = roots.SelectMany(root => root.GetComponentsInChildren<RefillZone>())
                .Count(zone => zone.isActiveAndEnabled);
            Assert.That(activeStations, Is.GreaterThanOrEqualTo(2));
            Physics.SyncTransforms();
            bool hasDeepSurface = roots.SelectMany(root => root.GetComponentsInChildren<Collider>())
                .Any(HasSurfaceBelowThirtyMetres);
            Assert.That(hasDeepSurface, Is.True, "The scene needs a solid collider surface below 30 m.");

            Assert.That(vitals.IsRefilling, Is.True, "The player spawns inside the camp refill zone.");
            float fullOxygen = vitals.Vitals.Settings.oxygenCapacity;
            Assert.That(vitals.Vitals.Oxygen, Is.EqualTo(fullOxygen));

            CharacterController controller = vitals.GetComponent<CharacterController>();
            Assert.That(controller, Is.Not.Null);
            controller.enabled = false;
            vitals.transform.position = new Vector3(0f, -10f, 0f);
            controller.enabled = true;
            Physics.SyncTransforms();

            yield return new WaitForSeconds(0.25f);
            Assert.That(vitals.IsRefilling, Is.False, "The arena center is outside the refill zones.");
            Assert.That(vitals.Vitals.Oxygen, Is.LessThan(fullOxygen), "Oxygen should drain outside camp.");
        }

        [UnityTest]
        public IEnumerator TraversalInventoryWiringAndStartingStockSupportKeyboardHarvest()
        {
            PlayerInventory inventory = reader.GetComponent<PlayerInventory>();
            PlayerInteractor interactor = reader.GetComponent<PlayerInteractor>();
            InventoryHud hud = reader.GetComponent<InventoryHud>();
            Assert.That(inventory, Is.Not.Null);
            Assert.That(interactor, Is.Not.Null);
            Assert.That(hud, Is.Not.Null);
            Assert.That(inventory.isActiveAndEnabled && interactor.isActiveAndEnabled && hud.isActiveAndEnabled, Is.True);
            Assert.That(inventory.State.Bag.Capacity, Is.EqualTo(12));
            Assert.That(inventory.State.ToolTier, Is.EqualTo(1));
            using var serializedReader = new SerializedObject(reader);
            using var serializedHud = new SerializedObject(hud);
            using var serializedInteractor = new SerializedObject(interactor);
            Assert.That(serializedReader.FindProperty("interactor").objectReferenceValue, Is.EqualTo(interactor));
            Assert.That(serializedHud.FindProperty("inventory").objectReferenceValue, Is.EqualTo(inventory));
            Assert.That(serializedHud.FindProperty("interactor").objectReferenceValue, Is.EqualTo(interactor));
            var view = serializedInteractor.FindProperty("view").objectReferenceValue as Transform;
            Assert.That(view, Is.Not.Null);

            GameObject[] roots = traversalScene.GetRootGameObjects();
            Assert.That(roots.SelectMany(root => root.GetComponentsInChildren<CampWorkbench>())
                .Count(bench => bench.isActiveAndEnabled), Is.EqualTo(1));
            PlanPickup[] plans = roots.SelectMany(root => root.GetComponentsInChildren<PlanPickup>()).ToArray();
            Assert.That(plans, Has.Length.EqualTo(1));
            Assert.That(plans[0].isActiveAndEnabled, Is.True);
            using var serializedPickup = new SerializedObject(plans[0]);
            Assert.That(serializedPickup.FindProperty("planId").stringValue, Is.EqualTo("plan.depth_module_1"));

            var ids = new HashSet<string>();
            var stocks = new Dictionary<string, int>
            {
                ["item.scrap"] = 0, ["item.fiber"] = 0, ["item.crystal"] = 0
            };
            var scrapNodes = new List<ResourceNode>();
            foreach (ResourceNode node in roots.SelectMany(root => root.GetComponentsInChildren<ResourceNode>(true)))
            {
                Assert.That(string.IsNullOrWhiteSpace(node.NodeId), Is.False, node.name);
                Assert.That(ids.Add(node.NodeId), Is.True, $"Duplicate node ID: {node.NodeId}");
                if (!node.isActiveAndEnabled)
                    continue;

                using var serializedNode = new SerializedObject(node);
                var item = serializedNode.FindProperty("item").objectReferenceValue as ItemDefinition;
                Assert.That(item, Is.Not.Null, node.NodeId);
                int stock = serializedNode.FindProperty("stock").intValue;
                int requiredTier = serializedNode.FindProperty("requiredToolTier").intValue;
                if (item.id == "item.crystal")
                    Assert.That(requiredTier, Is.EqualTo(1), node.NodeId);
                if (requiredTier <= inventory.State.ToolTier && stocks.ContainsKey(item.id))
                    stocks[item.id] += stock;
                if (item.id == "item.scrap" && stock > 0 && requiredTier <= inventory.State.ToolTier)
                    scrapNodes.Add(node);
            }

            Assert.That(stocks["item.scrap"], Is.GreaterThanOrEqualTo(5));
            Assert.That(stocks["item.fiber"], Is.GreaterThanOrEqualTo(2));
            Assert.That(stocks["item.crystal"], Is.GreaterThanOrEqualTo(2));
            yield return AimAtReachableNode(scrapNodes, view, interactor);
            var target = interactor.Current as ResourceNode;
            Assert.That(target, Is.Not.Null, "The player must be able to aim at a stocked scrap node.");
            Assert.That(scrapNodes, Does.Contain(target));
            using var serializedTarget = new SerializedObject(target);
            int stockBefore = serializedTarget.FindProperty("stock").intValue;
            int scrapBefore = inventory.State.Bag.Count("item.scrap");

            Assert.That(reader.TryOpenMenu(PlayerMenu.Inventory), Is.True);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            for (int frame = 0; frame < 5; frame++)
                yield return null;
            Assert.That(keyboard.eKey.isPressed, Is.True, "The test keyboard must deliver E while the cursor is free.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            serializedTarget.Update();
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(interactor.Current, Is.SameAs(target));
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(scrapBefore));
            Assert.That(serializedTarget.FindProperty("stock").intValue, Is.EqualTo(stockBefore));

            reader.CloseMenu(PlayerMenu.Inventory);
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            for (int frame = 0; frame < 5 && inventory.State.Bag.Count("item.scrap") == scrapBefore; frame++)
                yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;

            serializedTarget.Update();
            Assert.That(inventory.State.Bag.Count("item.scrap") - scrapBefore, Is.EqualTo(stockBefore));
            Assert.That(serializedTarget.FindProperty("stock").intValue, Is.Zero);
        }

        [UnityTest]
        public IEnumerator P02CraftsSaddleAndSonarFromSceneNodesAcrossFiveFreshLoads()
        {
            var required = new Dictionary<string, int>
            {
                ["item.scrap"] = 5, ["item.fiber"] = 2, ["item.crystal"] = 2
            };
            Dictionary<string, int> freshStock = null;

            for (int attempt = 1; attempt <= 5; attempt++)
            {
                if (attempt > 1)
                    yield return LoadTraversalScene();

                PlayerInventory inventory = reader.GetComponent<PlayerInventory>();
                PlayerInteractor interactor = reader.GetComponent<PlayerInteractor>();
                PlayerVitals vitals = reader.GetComponent<PlayerVitals>();
                PlayerSwimController swim = reader.GetComponent<PlayerSwimController>();
                InventoryState state = inventory.State;
                Vector3 camp = vitals.CheckpointPosition;
                Quaternion campRotation = reader.transform.rotation;
                Assert.That(vitals.IsRefilling, Is.True, $"Attempt {attempt} must start at camp.");
                Assert.That(state.Bag.Capacity, Is.EqualTo(12));
                Assert.That(state.Bag.Total + state.Bank.Total, Is.Zero);
                Assert.That(state.Equipment, Is.Empty);
                Assert.That(state.Plans, Is.Empty);
                Assert.That(state.AtRisk, Is.Empty);

                using var serializedInteractor = new SerializedObject(interactor);
                var view = (Transform)serializedInteractor.FindProperty("view").objectReferenceValue;
                Assert.That(view, Is.Not.Null);
                GameObject[] roots = traversalScene.GetRootGameObjects();
                CampWorkbench bench = roots.SelectMany(root => root.GetComponentsInChildren<CampWorkbench>())
                    .Single(candidate => candidate.isActiveAndEnabled);
                using var serializedBench = new SerializedObject(bench);
                var content = (GameContent)serializedBench.FindProperty("content").objectReferenceValue;
                Assert.That(content, Is.Not.Null);

                var nodes = roots.SelectMany(root => root.GetComponentsInChildren<ResourceNode>())
                    .Where(node => node.isActiveAndEnabled)
                    .GroupBy(NodeItemId)
                    .ToDictionary(group => group.Key, group => group.OrderBy(node => node.NodeId).ToArray());
                var initialStock = required.Keys.ToDictionary(id => id, id => nodes[id].Sum(NodeStock));
                if (freshStock == null)
                    freshStock = initialStock;
                else
                    Assert.That(initialStock, Is.EqualTo(freshStock), $"Attempt {attempt}: scene stock must reset.");
                var spent = required.Keys.ToDictionary(id => id, id => 0);

                void AssertConservation()
                {
                    foreach (string id in required.Keys)
                    {
                        int total = nodes[id].Sum(NodeStock) + state.Bag.Count(id) + state.Bank.Count(id) + spent[id];
                        Assert.That(total, Is.EqualTo(initialStock[id]), $"Attempt {attempt}: {id} conservation.");
                    }
                }

                IEnumerator OpenCampWorkbench()
                {
                    PlacePlayer(reader.GetComponent<CharacterController>(), camp, campRotation);
                    yield return null;
                    Assert.That(vitals.IsRefilling, Is.True);
                    Assert.That(reader.HasMenu, Is.False);
                    bench.Interact(inventory);
                    Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench), "The camp workbench must open at the camp checkpoint.");
                    Assert.That(swim.enabled, Is.False);
                }

                void DepositFullBag()
                {
                    int carried = state.Bag.Total;
                    Assert.That(state.DepositAllToBank(), Is.EqualTo(carried));
                    Assert.That(state.Bag.Total, Is.Zero);
                    AssertConservation();
                }

                foreach (var target in required)
                {
                    foreach (ResourceNode node in nodes[target.Key])
                    {
                        if (state.Bag.Count(target.Key) + state.Bank.Count(target.Key) >= target.Value)
                            break;
                        if (state.Bag.Total == state.Bag.Capacity)
                        {
                            yield return OpenCampWorkbench();
                            DepositFullBag();
                            bench.enabled = false;
                            bench.enabled = true;
                            Assert.That(reader.HasMenu, Is.False);
                        }

                        yield return AimAtReachableNode(new[] { node }, view, interactor);
                        if (!ReferenceEquals(interactor.Current, node))
                            continue;

                        int before = state.Bag.Count(target.Key);
                        int stock = NodeStock(node);
                        int accepted = Mathf.Min(stock, state.Bag.Capacity - state.Bag.Total);
                        interactor.Interact();
                        Assert.That(accepted, Is.Positive);
                        Assert.That(state.Bag.Count(target.Key) - before, Is.EqualTo(accepted));
                        Assert.That(NodeStock(node), Is.EqualTo(stock - accepted));
                        AssertConservation();
                    }

                    Assert.That(state.Bag.Count(target.Key) + state.Bank.Count(target.Key),
                        Is.GreaterThanOrEqualTo(target.Value), $"Attempt {attempt}: harvest {target.Key} from the scene.");
                }

                yield return OpenCampWorkbench();
                if (state.Bag.Total == state.Bag.Capacity)
                    DepositFullBag();

                RecipeDefinition saddle = content.recipes.Single(recipe => recipe.output.id == "item.saddle");
                Assert.That(InventoryPlayModeTests.InvokeCraftCommand(inventory, saddle), Is.EqualTo(CraftResult.Success));
                spent["item.scrap"] += 3;
                spent["item.fiber"] += 2;
                AssertConservation();

                RecipeDefinition sonar = content.recipes.Single(recipe => recipe.output.id == "item.shark_sonar");
                Assert.That(InventoryPlayModeTests.InvokeCraftCommand(inventory, sonar), Is.EqualTo(CraftResult.Success));
                spent["item.scrap"] += 2;
                spent["item.crystal"] += 2;
                AssertConservation();
                Assert.That(state.Equipment, Is.EquivalentTo(new[] { "item.saddle", "item.shark_sonar" }));
            }
        }

        [UnityTest]
        public IEnumerator P08GamepadOnlyCompletesBothExpeditionsAcrossReload()
        {
            gamepad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { gamepad };
            yield return CompleteTwoExpeditions(useGamepad: true);
        }

        [UnityTest]
        public IEnumerator P08KeyboardAndMouseCompleteBothExpeditionsAcrossReload()
        {
            mouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, mouse };
            yield return CompleteTwoExpeditions(useGamepad: false);
        }

        [UnityTest]
        public IEnumerator P08SwitchesPromptsAndRestoresFocusAfterBackAndPause()
        {
            gamepad = inputSettings.AddDevice<Gamepad>();
            mouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, gamepad, mouse };

            yield return TapControl(false, Key.Tab, GamepadButton.West);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Inventory));
            Assert.That(reader.Hint("E", "A"), Is.EqualTo("[E]"));
            Assert.That(reader.TryOpenMenu(PlayerMenu.Map), Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));

            yield return TapControl(true, Key.Escape, GamepadButton.East);
            Assert.That(reader.Hint("E", "A"), Is.EqualTo("[A]"));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));

            yield return TapControl(true, Key.Escape, GamepadButton.Start);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Pause));
            Assert.That(Time.timeScale, Is.Zero);
            InputSystem.QueueDeltaStateEvent(mouse.delta, Vector2.right * 90f);
            yield return null;
            yield return null;
            Assert.That(reader.Hint("E", "A"), Is.EqualTo("[A]"), "Pause ignores mouse look.");
            yield return TapControl(false, Key.Escape, GamepadButton.East);
            Assert.That(reader.Hint("E", "A"), Is.EqualTo("[E]"));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));

            yield return TapControl(false, Key.M, GamepadButton.Select);
            Assert.That(reader.IsMapOpen, Is.True);
            yield return TapControl(false, Key.Escape, GamepadButton.East);
            Assert.That(reader.IsMapOpen, Is.False);
            Assert.That(reader.GetComponent<PlayerSwimController>().enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator P08StartPausesMantaBondingAndContinueResumesTheSameSession()
        {
            gamepad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { gamepad };
            MantaCreature manta = FindTraversal<MantaCreature>().Single();
            yield return UseTarget(true, manta.GetComponent<Collider>(), manta);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            yield return TapControl(true, Key.DownArrow, GamepadButton.DpadDown);
            int selectedTarget = reader.SelectedRow;

            yield return TapControl(true, Key.Escape, GamepadButton.Start);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Pause));
            Assert.That(Time.timeScale, Is.Zero);
            double remaining = manta.Bonding.TimeRemaining(Time.timeAsDouble);
            yield return new WaitForSecondsRealtime(0.05f);
            Assert.That(manta.Bonding.TimeRemaining(Time.timeAsDouble), Is.EqualTo(remaining));
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));

            yield return TapControl(true, Key.Enter, GamepadButton.South);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            Assert.That(reader.SelectedRow, Is.EqualTo(selectedTarget));
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            yield return TapControl(true, Key.Escape, GamepadButton.East);
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Cancelled));
        }

        [UnityTest]
        public IEnumerator P08RightStickScrollsOverflowingJournalAndInventory()
        {
            gamepad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { gamepad };
            var inventory = reader.GetComponent<PlayerInventory>();
            var exploration = reader.GetComponent<PlayerExploration>();
            var map = reader.GetComponent<MapHud>();
            var hud = reader.GetComponent<InventoryHud>();
            string longText = string.Join(" ", Enumerable.Repeat("overflow", 1200));
            JournalEntry[] previousEntries = inventory.Content.journalEntries;
            const string entryId = "journal.t09_test";
            try
            {
                inventory.Content.journalEntries = previousEntries
                    .Append(new JournalEntry { id = entryId, title = "Test", text = longText }).ToArray();
                exploration.Discovery.AddJournalEntry(entryId);
                inventory.State.Equipment.Add(longText);

                yield return TapControl(true, Key.M, GamepadButton.Select);
                Assert.That(reader.IsMapOpen, Is.True);
                int layer = map.DisplayedDepthLayer;
                yield return ScrollDown();
                Assert.That(ScrollY(map, "journalScroll"), Is.Positive);
                Assert.That(map.DisplayedDepthLayer, Is.EqualTo(layer));
                yield return TapControl(true, Key.PageDown, GamepadButton.DpadRight);
                Assert.That(map.DisplayedDepthLayer, Is.EqualTo(layer + 1));
                yield return TapControl(true, Key.Escape, GamepadButton.East);

                yield return TapControl(true, Key.Tab, GamepadButton.West);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Inventory));
                yield return ScrollDown();
                Assert.That(ScrollY(hud, "inventoryScroll"), Is.Positive);
            }
            finally
            {
                inventory.Content.journalEntries = previousEntries;
                inventory.State.Equipment.Remove(longText);
            }
        }

        [UnityTest]
        public IEnumerator P08DisabledViewsReleaseFocusAndRejectReopening()
        {
            var map = reader.GetComponent<MapHud>();
            var hud = reader.GetComponent<InventoryHud>();
            yield return TapControl(false, Key.M, GamepadButton.Select);
            Assert.That(reader.IsMapOpen, Is.True);
            map.enabled = false;
            Assert.That(reader.HasMenu, Is.False);
            yield return TapControl(false, Key.M, GamepadButton.Select);
            Assert.That(reader.HasMenu, Is.False);

            yield return TapControl(false, Key.Tab, GamepadButton.West);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Inventory));
            hud.enabled = false;
            Assert.That(reader.HasMenu, Is.False);
            yield return TapControl(false, Key.Tab, GamepadButton.West);
            Assert.That(reader.HasMenu, Is.False);
            hud.enabled = true;
            yield return TapControl(false, Key.Escape, GamepadButton.Start);
            Assert.That(Time.timeScale, Is.Zero);
            hud.enabled = false;
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            yield return TapControl(false, Key.Escape, GamepadButton.Start);
            Assert.That(reader.HasMenu, Is.False);
        }

        private IEnumerator ScrollDown()
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = Vector2.down });
            for (int frame = 0; frame < 6; frame++)
                yield return null;
            ReleaseControls(true);
            yield return null;
        }

        private static float ScrollY(Component hud, string field) =>
            ((Vector2)hud.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(hud)).y;

        private IEnumerator CompleteTwoExpeditions(bool useGamepad)
        {
            Time.captureDeltaTime = 1f / 60f;
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-T09-" + System.Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            yield return LoadTraversalScene();

            PlayerInventory inventory = reader.GetComponent<PlayerInventory>();
            PlayerExploration exploration = reader.GetComponent<PlayerExploration>();
            PlayerVitals vitals = reader.GetComponent<PlayerVitals>();
            Vector3 camp = FindTraversal<RefillZone>().Single(zone => zone.IsCamp).RespawnPoint.position;
            var swim = reader.GetComponent<PlayerSwimController>();
            Assert.That(vitals.IsAtCamp, Is.True);
            Assert.That(inventory.State.Bag.Total, Is.Zero);

            yield return ApplyYaw(useGamepad, exploration);
            PlacePlayer(reader.GetComponent<CharacterController>(), camp, Quaternion.identity);

            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad,
                    new GamepadState { leftStick = Vector2.up }.WithButton(GamepadButton.LeftStick));
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
            // From rest the diver needs slightly over 0.7 s to cover the 1.5 m swim step.
            for (float waited = 0f; waited < 2f && !exploration.Tutorial.HasCompleted("swim"); waited += Time.deltaTime)
                yield return null;
            Assert.That(swim.IsSprinting, Is.True);
            Assert.That(exploration.Tutorial.HasCompleted("swim"), Is.True);
            ReleaseControls(useGamepad);
            yield return new WaitForSeconds(1f);
            PlacePlayer(reader.GetComponent<CharacterController>(), camp, Quaternion.identity);
            yield return HoldVertical(useGamepad, true);
            yield return new WaitForSeconds(0.7f);
            yield return HoldVertical(useGamepad, false);
            Assert.That(exploration.Tutorial.HasCompleted("ascend") && exploration.Tutorial.HasCompleted("descend"), Is.True);

            PlacePlayer(reader.GetComponent<CharacterController>(), camp, Quaternion.identity);
            yield return null;
            yield return TapControl(useGamepad, Key.M, GamepadButton.Select);
            Assert.That(reader.IsMapOpen, Is.True);
            yield return TapControl(useGamepad, Key.F, GamepadButton.DpadUp);
            Assert.That(exploration.Map.Markers, Has.Count.EqualTo(1));
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);
            yield return new WaitForSeconds(0.15f);

            yield return HarvestUntil(useGamepad, "item.scrap", 4);
            Assert.That(vitals.IsRefilling, Is.False);
            Assert.That(inventory.State.AtRisk, Is.Not.Empty);
            vitals.Vitals.Tick(new VitalsInput { Depth = vitals.Depth, DeltaTime = 132f });
            yield return null;
            yield return null;
            Assert.That(exploration.Tutorial.RecoverBag, Is.True);
            Assert.That(exploration.Tutorial.Expedition, Is.EqualTo(1));
            RecoveryBag dropped = FindTraversal<RecoveryBag>().Single();
            yield return UseTarget(useGamepad, dropped.GetComponent<Collider>(), dropped);
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(4));
            Assert.That(exploration.Tutorial.RecoverBag, Is.False);
            yield return HarvestUntil(useGamepad, "item.fiber", 2);

            yield return OpenWorkbench(useGamepad);
            yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
            yield return TapControl(useGamepad, Key.UpArrow, GamepadButton.DpadUp);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(inventory.State.Equipment, Does.Contain("item.saddle"));
            for (int row = 0; row < inventory.Content.recipes.Length; row++)
                yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(inventory.State.Bag.Total, Is.Zero);
            Assert.That(inventory.State.Bank.Count("item.scrap"), Is.EqualTo(1));
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);

            MantaCreature manta = FindTraversal<MantaCreature>().Single();
            yield return UseTarget(useGamepad, manta.GetComponent<Collider>(), manta);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            var targets = (bool[])typeof(MantaCreature).GetField("parasiteTargets", BindingFlags.Instance |
                BindingFlags.NonPublic).GetValue(manta);
            for (int row = 0; row < targets.Length && !manta.State.IsBonded; row++)
            {
                if (row > 0)
                    yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
                if (targets[row])
                    yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            }
            Assert.That(manta.State.IsBonded, Is.True);
            yield return UseTarget(useGamepad, manta.GetComponent<Collider>(), manta);
            yield return UseTarget(useGamepad, manta.GetComponent<Collider>(), manta);
            Assert.That(manta.IsMounted, Is.True);
            if (useGamepad)
                yield return ApplyYaw(true, null);
            yield return TapControl(useGamepad, Key.E, GamepadButton.South);
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(exploration.Tutorial.CurrentStep, Is.EqualTo("return_first"));

            PlacePlayer(reader.GetComponent<CharacterController>(), camp, Quaternion.identity);
            yield return null;
            yield return null;
            Assert.That(exploration.Tutorial.Expedition, Is.EqualTo(2));
            Assert.That(exploration.Tutorial.CurrentStep, Is.EqualTo("crystal_cave"));

            yield return TapControl(useGamepad, Key.Tab, GamepadButton.West);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Inventory));
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.Start);
            Assert.That(Time.timeScale, Is.Zero);
            SaveManager manager = FindTraversal<SaveManager>().Single();
            long sequence = manager.SaveSequence;
            yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(manager.SaveSequence, Is.GreaterThan(sequence));
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            if (!useGamepad)
            {
                sequence = manager.SaveSequence;
                yield return TapControl(false, Key.F5, GamepadButton.Start);
                Assert.That(manager.SaveSequence, Is.GreaterThan(sequence));
            }

            string[] completed = exploration.Tutorial.ToSaveData().completed;
            yield return LoadTraversalScene();
            inventory = reader.GetComponent<PlayerInventory>();
            exploration = reader.GetComponent<PlayerExploration>();
            Assert.That(FindTraversal<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(exploration.Tutorial.ToSaveData().completed, Is.EqualTo(completed));
            Assert.That(exploration.Tutorial.CurrentStep, Is.EqualTo("crystal_cave"));
            Assert.That(FindTraversal<MantaCreature>().Single().State.IsBonded, Is.True);

            yield return HarvestUntil(useGamepad, "item.crystal", 2, useTool: true);
            yield return new WaitForFixedUpdate();
            Assert.That(exploration.Discovery.HasLocation("location.crystal_cave"), Is.True);
            yield return HarvestUntil(useGamepad, "item.scrap", 2);
            SharkCreature shark = FindTraversal<SharkCreature>().Single();
            yield return UseTarget(useGamepad, shark.GetComponent<Collider>(), shark);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
            using var serializedShark = new SerializedObject(shark);
            var definition = (CreatureDefinition)serializedShark.FindProperty("definition").objectReferenceValue;
            double started = (double)typeof(SharkCreature).GetField("feedingStartedAt", BindingFlags.Instance |
                BindingFlags.NonPublic).GetValue(shark);
            if (useGamepad)
            {
                yield return TapControl(true, Key.Escape, GamepadButton.Start);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Pause));
                Assert.That(shark.Bonding.State, Is.EqualTo(BondingState.Active));
                Assert.That(Time.timeScale, Is.Zero);
                yield return TapControl(true, Key.Enter, GamepadButton.South);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
                Assert.That(Time.timeScale, Is.EqualTo(1f));
            }
            for (int step = 0; step < definition.bondSteps; step++)
            {
                double phase = (definition.feedingWindowStart + definition.feedingWindowEnd) * 0.5;
                double center = started + definition.feedingPeriod * (step + phase);
                yield return new WaitUntil(() => Time.timeAsDouble >= center);
                yield return TapControl(useGamepad, Key.Space, GamepadButton.South);
            }
            Assert.That(shark.State.IsBonded, Is.True);

            yield return OpenWorkbench(useGamepad);
            Assert.That(exploration.Tutorial.Underway, Is.True, "Intermediate camp refill keeps expedition 2 open.");
            yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(inventory.State.Equipment, Does.Contain("item.shark_sonar"));
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);

            yield return UseTarget(useGamepad, shark.GetComponent<Collider>(), shark);
            Assert.That(shark.HasSonar, Is.True);
            yield return TapControl(useGamepad, Key.Q, GamepadButton.North);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
            yield return TapControl(useGamepad, Key.DownArrow, GamepadButton.DpadDown);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));

            yield return TapSonar(useGamepad);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
            yield return TapControl(useGamepad, Key.Q, GamepadButton.North);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
            yield return TapControl(useGamepad, Key.UpArrow, GamepadButton.DpadUp);
            yield return TapControl(useGamepad, Key.UpArrow, GamepadButton.DpadUp);
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
            yield return TapSonar(useGamepad);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
            yield return new WaitForSeconds(1.2f);
            Assert.That(exploration.Discovery.HasSignal("signal.tablet_cave"), Is.True);

            TabletPickup tablet = FindTraversal<TabletPickup>().Single();
            yield return UseTarget(useGamepad, tablet.GetComponent<Collider>(), tablet);
            yield return new WaitForFixedUpdate();
            Assert.That(exploration.Discovery.HasLocation("location.tablet_cave"), Is.True);
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            yield return TapControl(useGamepad, Key.M, GamepadButton.Select);
            yield return TapControl(useGamepad, Key.Escape, GamepadButton.East);
            Assert.That(exploration.Tutorial.CurrentStep, Is.EqualTo("return_second"));
            PlacePlayer(reader.GetComponent<CharacterController>(), camp, Quaternion.identity);
            yield return null;
            yield return null;
            Assert.That(exploration.Tutorial.Finished, Is.True);
            Assert.That(exploration.Tutorial.Collected, Is.GreaterThanOrEqualTo(9));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.ExpeditionResult));
            yield return TapControl(useGamepad, Key.Enter, GamepadButton.South);
            Assert.That(reader.HasMenu, Is.False);
        }

        private IEnumerator HoldVertical(bool useGamepad, bool up)
        {
            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad,
                    new GamepadState().WithButton(up ? GamepadButton.RightShoulder : GamepadButton.LeftShoulder));
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(up ? Key.Space : Key.LeftCtrl));
            yield return new WaitForSeconds(0.9f);
            ReleaseControls(useGamepad);
            yield return null;
        }

        private IEnumerator ApplyYaw(bool useGamepad, PlayerExploration exploration)
        {
            float initialYaw = reader.transform.eulerAngles.y;
            bool turned = false;
            for (int frame = 0; frame < 30 && !turned; frame++)
            {
                if (useGamepad)
                    InputSystem.QueueStateEvent(gamepad, new GamepadState { rightStick = Vector2.right });
                else
                    InputSystem.QueueDeltaStateEvent(mouse.delta, Vector2.right * 90f);
                yield return null;
                turned = Mathf.Abs(Mathf.DeltaAngle(initialYaw, reader.transform.eulerAngles.y)) > 0.5f &&
                    (exploration == null || exploration.Tutorial.HasCompleted("look"));
            }

            if (useGamepad)
                ReleaseControls(true);
            yield return null;
            Assert.That(turned, Is.True, "The view and tutorial must react to the active look device.");
        }

        private IEnumerator TapSonar(bool useGamepad)
        {
            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad, new GamepadState { leftTrigger = 1f });
            else
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return null;
            if (useGamepad)
                ReleaseControls(true);
            else
                InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        private IEnumerator TapTool(bool useGamepad)
        {
            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad, new GamepadState { rightTrigger = 1f });
            else
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            if (useGamepad)
                ReleaseControls(true);
            else
                InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        private IEnumerator TapControl(bool useGamepad, Key key, GamepadButton button)
        {
            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(button));
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            ReleaseControls(useGamepad);
            yield return null;
        }

        private void ReleaseControls(bool useGamepad)
        {
            if (useGamepad)
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
            else
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }

        private IEnumerator OpenWorkbench(bool useGamepad)
        {
            CampWorkbench bench = FindTraversal<CampWorkbench>().Single();
            yield return UseTarget(useGamepad, bench.GetComponent<Collider>(), bench);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
        }

        private IEnumerator HarvestUntil(bool useGamepad, string itemId, int amount, bool useTool = false)
        {
            PlayerInventory inventory = reader.GetComponent<PlayerInventory>();
            PlayerInteractor interactor = reader.GetComponent<PlayerInteractor>();
            using var serializedInteractor = new SerializedObject(interactor);
            var view = (Transform)serializedInteractor.FindProperty("view").objectReferenceValue;
            foreach (ResourceNode node in FindTraversal<ResourceNode>().Where(node => node.ItemId == itemId && node.Stock > 0)
                .OrderBy(node => node.NodeId))
            {
                if (inventory.State.Bag.Count(itemId) >= amount)
                    yield break;
                yield return AimAtReachableNode(new[] { node }, view, interactor);
                if (ReferenceEquals(interactor.Current, node))
                {
                    if (useTool)
                        yield return TapTool(useGamepad);
                    else
                        yield return TapControl(useGamepad, Key.E, GamepadButton.South);
                }
            }
            Assert.That(inventory.State.Bag.Count(itemId), Is.GreaterThanOrEqualTo(amount));
        }

        private IEnumerator UseTarget(bool useGamepad, Collider target, IInteractable expected)
        {
            var interactor = reader.GetComponent<PlayerInteractor>();
            var controller = reader.GetComponent<CharacterController>();
            using var serializedInteractor = new SerializedObject(interactor);
            var view = (Transform)serializedInteractor.FindProperty("view").objectReferenceValue;
            foreach (Vector3 direction in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
            {
                Quaternion rotation = Quaternion.LookRotation(direction);
                Vector3 pivotOffset = rotation * reader.transform.InverseTransformPoint(view.position);
                PlacePlayer(controller, target.bounds.center - direction * 1.75f - pivotOffset, rotation);
                yield return null;
                if (!ReferenceEquals(interactor.Current, expected))
                    continue;
                if (expected is CampWorkbench && !reader.GetComponent<PlayerVitals>().IsAtCamp)
                    continue;
                yield return TapControl(useGamepad, Key.E, GamepadButton.South);
                yield break;
            }
            Assert.Fail($"Could not interact with {target.name}.");
        }

        private IEnumerable<T> FindTraversal<T>() where T : Component =>
            traversalScene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>());
        private static string NodeItemId(ResourceNode node)
        {
            using var serializedNode = new SerializedObject(node);
            var item = (ItemDefinition)serializedNode.FindProperty("item").objectReferenceValue;
            Assert.That(item, Is.Not.Null, node.NodeId);
            return item.id;
        }

        private static int NodeStock(ResourceNode node)
        {
            using var serializedNode = new SerializedObject(node);
            return serializedNode.FindProperty("stock").intValue;
        }

        private IEnumerator AimAtReachableNode(IEnumerable<ResourceNode> nodes, Transform view, PlayerInteractor interactor)
        {
            CharacterController controller = reader.GetComponent<CharacterController>();
            var directions = new[] { Vector3.forward, Vector3.right, Vector3.back, Vector3.left };
            foreach (ResourceNode node in nodes.OrderBy(candidate => candidate.NodeId))
            {
                Collider collider = node.GetComponentInChildren<Collider>();
                if (collider == null || !collider.enabled)
                    continue;

                foreach (Vector3 direction in directions)
                {
                    Quaternion rotation = Quaternion.LookRotation(direction);
                    Vector3 pivotOffset = rotation * reader.transform.InverseTransformPoint(view.position);
                    PlacePlayer(controller, collider.bounds.center - direction * 2f - pivotOffset, rotation);
                    yield return null;
                    if (ReferenceEquals(interactor.Current, node))
                        yield break;
                }
            }
        }

        private static void PlacePlayer(CharacterController controller, Vector3 position, Quaternion rotation)
        {
            controller.enabled = false;
            controller.transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private static bool HasSurfaceBelowThirtyMetres(Collider collider)
        {
            if (!collider.enabled || collider.isTrigger)
                return false;

            Bounds bounds = collider.bounds;
            Vector3 origin = new Vector3(bounds.center.x, bounds.max.y + 1f, bounds.center.z);
            return collider.Raycast(new Ray(origin, Vector3.down), out RaycastHit hit, bounds.size.y + 2f)
                && hit.point.y < -30f;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            try
            {
                if (traversalScene.IsValid() && traversalScene.isLoaded)
                {
                    // Unity needs a loaded scene to remain after unloading the scene loaded in Single mode.
                    Scene emptyScene = SceneManager.CreateScene("Traversal test cleanup");
                    SceneManager.SetActiveScene(emptyScene);
                    yield return SceneManager.UnloadSceneAsync(traversalScene);
                }
            }
            finally
            {
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                if (gamepad != null && gamepad.added)
                    InputSystem.RemoveDevice(gamepad);

                Time.timeScale = 1f;
                Time.captureDeltaTime = previousCaptureDeltaTime;
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisibility;
                // Restore global input state before filesystem cleanup, which can throw on a locked file.
                inputSettings.Restore();
                SaveManager.TestSaveRoot = null;

                if (saveRoot != null && Directory.Exists(saveRoot))
                    Directory.Delete(saveRoot, recursive: true);
                saveRoot = null;
            }
        }
    }
}
#endif
