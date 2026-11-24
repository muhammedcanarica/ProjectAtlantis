#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Atlantis.Tests.PlayMode.SharkPlayModeTests;

namespace Atlantis.Tests.PlayMode
{
    public class CompanionIntegrationPlayModeTests
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string SaddleId = "item.saddle";

        private readonly PlayModeInputSettings inputSettings = new();
        private Scene scene;
        private InputActionAsset actions;
        private ReadOnlyArray<InputDevice>? previousDevices;
        private Keyboard keyboard;
        private Mouse mouse;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private PlayerInventory inventory;
        private SharkCreature shark;
        private MantaCreature manta;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            previousDevices = null;
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            Time.captureDeltaTime = 1f / 60f;

            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(actions, Is.Not.Null, ActionsPath);
            if (actions.devices.HasValue)
                previousDevices = actions.devices.Value.ToArray();
            inputSettings.Apply();
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, mouse };

            scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Assert.That(scene.isLoaded, Is.True, ScenePath);
            inventory = FindInScene<PlayerInventory>().Single();
            shark = FindInScene<SharkCreature>().Single();
            manta = FindInScene<MantaCreature>().Single();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            try
            {
                if (scene.IsValid() && scene.isLoaded)
                {
                    var emptyScene = SceneManager.CreateScene("Companion integration cleanup");
                    SceneManager.SetActiveScene(emptyScene);
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
            finally
            {
                Time.captureDeltaTime = 0f;
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisible;
                inputSettings.Restore();
            }
        }

        [UnityTest]
        public IEnumerator TraversalWiresSharkRouteHomeAndHiddenTabletSignal()
        {
            var controller = shark.GetComponent<CharacterController>();
            Assert.That(shark.isActiveAndEnabled, Is.True);
            Assert.That(controller, Is.Not.Null);
            Assert.That(controller.enabled, Is.True);
            Assert.That(shark.State.IsBonded, Is.False);

            using var data = new SerializedObject(shark);
            var route = (WaypointRoute)data.FindProperty("route").objectReferenceValue;
            var home = (Transform)data.FindProperty("homePoint").objectReferenceValue;
            Assert.That(route, Is.Not.Null);
            Assert.That(route.isActiveAndEnabled, Is.True);
            Assert.That(route.points.Length, Is.GreaterThanOrEqualTo(2));
            Assert.That(route.points.All(point => point != null), Is.True);
            Assert.That(home, Is.Not.Null);

            // Place the range check at the first authored waypoint so wild movement cannot shift it.
            Vector3 start = route.points[0].position;
            Assert.That(Vector3.Distance(shark.transform.position, start), Is.LessThan(2f));
            var signals = FindInScene<SonarSignal>();
            var tablet = signals.Single(signal => signal.signalId == "signal.tablet_cave");
            Assert.That(tablet.displayName, Is.EqualTo("Tablet Mağarası"));
            Assert.That(tablet.hiddenUntilScanned, Is.True);
            Assert.That(shark.RevealedSignals, Has.No.Member(tablet));
            Assert.That(signals.Any(signal => signal != tablet), Is.True);
            Assert.That(signals.Any(signal => Vector3.Distance(start, signal.transform.position) > 40f), Is.True);

            // Equip using the scene's item data and perform the first scan close to the authored spawn.
            CraftBothItems();
            Approach(shark);
            yield return BondShark(shark, inventory, keyboard);
            shark.Interact(inventory);
            Assert.That(shark.HasSonar, Is.True);
            Assert.That(shark.Sonar.IsVisible(tablet.signalId, Time.timeAsDouble), Is.False);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Scan), Is.True);
            yield return WaitUntil(() => shark.Sonar.IsVisible(tablet.signalId, Time.timeAsDouble), 2,
                "The first scan near the shark start must reveal Tablet Mağarası.");
            Assert.That(shark.RevealedSignals, Does.Contain(tablet));
            Assert.That(shark.Sonar.WasRevealed("signal.lagoon_wreck"), Is.False);
        }

        [UnityTest]
        public IEnumerator TabletSignalMarksTheOpenEntranceWithinSonarRange()
        {
            SonarSignal tablet = FindInScene<SonarSignal>().Single(signal => signal.signalId == "signal.tablet_cave");
            SonarSignal wreck = FindInScene<SonarSignal>().Single(signal => signal.signalId == "signal.lagoon_wreck");
            Bounds sideWall = tablet.transform.parent.Find("Cave North").GetComponent<BoxCollider>().bounds;
            Vector3 marker = tablet.transform.position;
            Assert.That(marker.x, Is.EqualTo(sideWall.min.x).Within(1f), "The marker must be near the open end.");
            Vector3 outside = new(sideWall.min.x - 3f, marker.y, marker.z);
            Assert.That(Physics.Linecast(outside, marker, Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore), Is.False, "The corridor must have a clear view of the marker.");

            using var data = new SerializedObject(shark);
            var route = (WaypointRoute)data.FindProperty("route").objectReferenceValue;
            Vector3 start = route.points[0].position;
            Assert.That(Vector3.Distance(start, marker), Is.LessThanOrEqualTo(40f));
            Assert.That(Vector3.Distance(start, wreck.transform.position), Is.GreaterThan(40f));
            yield break;
        }

        [UnityTest]
        public IEnumerator CraftedGearSupportsMountedFollowAndScanAndSurvivesDeathAndRespawn()
        {
            var vitals = inventory.GetComponent<PlayerVitals>();
            var interactor = inventory.GetComponent<PlayerInteractor>();
            var controller = inventory.GetComponent<CharacterController>();
            var swim = inventory.GetComponent<PlayerSwimController>();
            var reader = inventory.GetComponent<PlayerInputReader>();

            CraftBothItems();
            Approach(manta);
            manta.Interact(inventory);
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            for (int step = 0; step < 3; step++)
                Assert.That(manta.Bonding.Submit(step, true, Time.timeAsDouble), Is.True);
            yield return WaitUntil(() => manta.State.IsBonded, 1, "Manta should finish bonding.");
            manta.Interact(inventory);
            Assert.That(manta.State.Equipped, Is.EquivalentTo(new[] { SaddleId }));

            Approach(shark);
            yield return BondShark(shark, inventory, keyboard);
            shark.Interact(inventory);
            Assert.That(shark.State.Equipped, Is.EquivalentTo(new[] { SonarId }));
            Assert.That(inventory.State.Equipment, Is.EquivalentTo(new[] { SaddleId, SonarId }));

            Approach(manta);
            manta.Interact(inventory);
            Assert.That(manta.IsMounted, Is.True, inventory.LastMessage);
            Assert.That(interactor.Override, Is.SameAs(manta));
            Assert.That(controller.enabled, Is.False);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Follow), Is.True);
            Vector3 mountStart = inventory.transform.position;
            Vector3 sharkStart = shark.transform.position;
            Vector3 initialFollowTarget = FollowTarget();

            Cursor.lockState = CursorLockMode.Locked;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return WaitUntil(() => inventory.transform.position.z - mountStart.z >= 2f, 2,
                "The mounted diver should move the manta.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitUntil(() => !keyboard.wKey.isPressed, 1, "Release W after the mounted swim.");
            yield return WaitUntil(() => Vector3.Distance(shark.transform.position, FollowTarget()) <= 1.6f, 15,
                "Shark should catch up to the mounted owner's follow position.");
            Assert.That(Vector3.Distance(shark.transform.position, sharkStart), Is.GreaterThan(3f));
            Assert.That(Vector3.Distance(initialFollowTarget, FollowTarget()), Is.GreaterThan(2f));
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Follow));
            Assert.That(manta.IsMounted, Is.True);

            Assert.That(vitals.IsRefilling, Is.False, "Measure oxygen away from refill stations.");
            Assert.That(vitals.Depth, Is.EqualTo(-inventory.transform.position.y).Within(0.1f));
            Assert.That(vitals.Vitals.IsOverSafeDepth, Is.False);
            double measuredAt = Time.timeAsDouble;
            float oxygenBefore = vitals.Vitals.Oxygen;
            float healthBefore = vitals.Vitals.Health;
            yield return WaitUntil(() => Time.timeAsDouble - measuredAt >= 2, 3, "Measure two seconds of mounted oxygen.");
            double elapsed = Time.timeAsDouble - measuredAt;
            Assert.That((oxygenBefore - vitals.Vitals.Oxygen) / elapsed, Is.EqualTo(1).Within(0.1));
            Assert.That(vitals.Vitals.Health, Is.EqualTo(healthBefore));
            Assert.That(vitals.Vitals.PressureSeconds, Is.Zero);
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Follow));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Q));
            yield return WaitUntil(() => !reader.enabled, 0.75, "Q should open the shark menu while mounted.");
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return WaitUntil(() => reader.enabled, 0.75, "Escape should restore the reader.");
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(interactor.Override, Is.SameAs(manta));
            Assert.That(swim.enabled, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitUntil(() => !keyboard.escapeKey.isPressed, 0.75, "Release Escape before the scan.");

            var wreck = FindInScene<SonarSignal>().Single(signal => signal.signalId == "signal.lagoon_wreck");
            Assert.That(Vector3.Distance(shark.transform.position, wreck.transform.position), Is.LessThan(40f));
            Assert.That(shark.Sonar.WasRevealed(wreck.signalId), Is.False);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitUntil(() => shark.CurrentCommand == CreatureCommand.Scan, 0.75,
                "Right mouse should start Scan while the player is mounted.");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitUntil(() => !mouse.rightButton.isPressed, 0.25, "Release right mouse before cancelling.");
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitUntil(() => shark.CurrentCommand == CreatureCommand.Wait, 0.5,
                "A second right mouse press must cancel before the scan completes.");
            Assert.That(shark.Sonar.CooldownRemaining(Time.timeAsDouble), Is.Zero);
            Assert.That(shark.Sonar.WasRevealed(wreck.signalId), Is.False);
            Assert.That(manta.IsMounted, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitUntil(() => !mouse.rightButton.isPressed, 0.25, "Release right mouse before retrying.");
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitUntil(() => shark.CurrentCommand == CreatureCommand.Scan, 0.75,
                "The cancelled charge should permit an immediate retry.");
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitUntil(() => shark.Sonar.IsVisible(wreck.signalId, Time.timeAsDouble), 2,
                "The mounted scan should reveal the wreck.");
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Follow), Is.True);

            bool died = false;
            bool respawned = false;
            vitals.Died += () => died = true;
            vitals.Respawned += () => respawned = true;
            Vector3 checkpoint = vitals.CheckpointPosition;
            // Set up lethal hypoxia through the same vitals rule that runs each frame.
            vitals.Vitals.Tick(new VitalsInput { DeltaTime = 150f, Depth = vitals.Depth });
            Assert.That(vitals.Vitals.IsDead, Is.True);
            yield return WaitUntil(() => died && respawned, 1, "The runtime must process death and respawn.");
            Assert.That(vitals.Vitals.IsDead, Is.False);
            Assert.That(Vector3.Distance(inventory.transform.position, checkpoint), Is.LessThan(0.1f));
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(interactor.Override, Is.Null);
            Assert.That(controller.enabled && swim.enabled && reader.enabled, Is.True);
            Assert.That(SharkCreature.FindOwnedBy(inventory), Is.SameAs(shark));
            Assert.That(shark.State.IsBonded, Is.True);
            Assert.That(manta.State.IsBonded, Is.True);
            Assert.That(shark.State.Equipped, Is.EquivalentTo(new[] { SonarId }));
            Assert.That(manta.State.Equipped, Is.EquivalentTo(new[] { SaddleId }));
            Assert.That(inventory.State.Equipment, Is.EquivalentTo(new[] { SaddleId, SonarId }));
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Return));

            Assert.That(shark.TryCommand(inventory, CreatureCommand.Follow), Is.True);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Follow));
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Wait), Is.True);
            yield return WaitUntil(() => shark.Sonar.CooldownRemaining(Time.timeAsDouble) == 0, 9,
                "The equipped sonar should recharge after respawn.");
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Scan), Is.True);
            yield return WaitUntil(() => shark.Sonar.CooldownRemaining(Time.timeAsDouble) > 0, 2,
                "Scan should complete after respawn.");
        }

        private void CraftBothItems()
        {
            Assert.That(inventory.State.Equipment, Is.Empty);
            foreach (var (itemId, required) in new[] { ("item.scrap", 5), ("item.fiber", 2), ("item.crystal", 2) })
            {
                foreach (ResourceNode node in FindInScene<ResourceNode>().OrderBy(node => node.NodeId))
                {
                    using var data = new SerializedObject(node);
                    var item = (ItemDefinition)data.FindProperty("item").objectReferenceValue;
                    if (item == null || item.id != itemId || !node.isActiveAndEnabled)
                        continue;
                    node.Interact(inventory);
                    if (inventory.State.Bag.Count(itemId) >= required)
                        break;
                }
                Assert.That(inventory.State.Bag.Count(itemId), Is.GreaterThanOrEqualTo(required), itemId);
            }

            using var workbench = new SerializedObject(FindInScene<CampWorkbench>().Single());
            var content = (GameContent)workbench.FindProperty("content").objectReferenceValue;
            Assert.That(content, Is.Not.Null);
            var saddle = content.recipes.Single(recipe => recipe.output.id == SaddleId);
            var sonar = content.recipes.Single(recipe => recipe.output.id == SonarId);
            Assert.That(InventoryPlayModeTests.InvokeCraftCommand(inventory, saddle), Is.EqualTo(CraftResult.Success));
            Assert.That(InventoryPlayModeTests.InvokeCraftCommand(inventory, sonar), Is.EqualTo(CraftResult.Success));
            Assert.That(inventory.State.Equipment, Is.EquivalentTo(new[] { SaddleId, SonarId }));
        }

        private Vector3 FollowTarget() => inventory.transform.position - inventory.transform.forward * 4f;

        private void Approach(Component creature)
        {
            PlaceDiver(inventory, creature.transform.position + Vector3.back * 2.5f, Quaternion.identity);
        }

        private T[] FindInScene<T>() where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>()).ToArray();
    }
}
#endif
