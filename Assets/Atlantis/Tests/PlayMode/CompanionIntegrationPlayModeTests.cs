#if UNITY_EDITOR
using System.Collections;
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

        private bool previousLegacySystems;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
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
            keyboard = inputSettings.AddDevice<Keyboard>();
            mouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, mouse };

            SaveManager.TestSaveRoot = string.Empty;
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
            GameplayRules.LegacySystems = previousLegacySystems;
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
                SaveManager.TestSaveRoot = null;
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
            Transform cave = tablet.transform.parent;
            Bounds north = cave.Find("Tablet Tunnel North").GetComponent<BoxCollider>().bounds;
            Bounds south = cave.Find("Tablet Tunnel South").GetComponent<BoxCollider>().bounds;
            Bounds roof = cave.Find("Tablet Tunnel Roof").GetComponent<BoxCollider>().bounds;
            Bounds floor = cave.Find("Tablet Tunnel Floor").GetComponent<BoxCollider>().bounds;
            Vector3 marker = tablet.transform.position;
            Assert.That(marker.x, Is.EqualTo(north.min.x).Within(0.01f));
            Assert.That(marker.z, Is.EqualTo((north.min.z + south.max.z) * 0.5f).Within(0.01f));
            Assert.That(marker.y, Is.EqualTo((roof.min.y + floor.max.y) * 0.5f).Within(0.01f));
            foreach (float offset in new[] { -2f, 2f })
            {
                Vector3 outside = marker + new Vector3(-3f, 0f, offset);
                Assert.That(Physics.Linecast(outside, marker + Vector3.right, Physics.DefaultRaycastLayers,
                    QueryTriggerInteraction.Ignore), Is.False, $"Tunnel approach from z offset {offset} is blocked.");
            }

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
            yield return WaitUntil(() => reader.Menu == PlayerMenu.Shark, 0.75, "Q should open the shark menu while mounted.");
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return WaitUntil(() => reader.enabled && !reader.HasMenu, 0.75, "Escape should restore the reader.");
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
            yield return WaitUntil(() => !mouse.rightButton.isPressed, 0.25, "Release sonar to test a second press.");
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
            yield return WaitUntil(() => mouse.rightButton.isPressed, 0.25, "Press sonar a second time.");
            yield return null;
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return Tap(Key.Q);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
            yield return Tap(Key.UpArrow);
            yield return Tap(Key.UpArrow);
            yield return Tap(Key.Enter);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
            Assert.That(shark.Sonar.CooldownRemaining(Time.timeAsDouble), Is.Zero);
            Assert.That(shark.Sonar.WasRevealed(wreck.signalId), Is.False);
            Assert.That(manta.IsMounted, Is.True);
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

        [UnityTest]
        public IEnumerator CrystalCaveIsDiscoverableAndHarvestableWithoutSonar()
        {
            var exploration = inventory.GetComponent<PlayerExploration>();
            var interactor = inventory.GetComponent<PlayerInteractor>();
            var vitals = inventory.GetComponent<PlayerVitals>();
            ExplorationSite cave = FindInScene<ExplorationSite>().Single(site => site.LocationId == "location.crystal_cave");
            ResourceNode[] crystals = cave.transform.parent.GetComponentsInChildren<ResourceNode>();
            Assert.That(crystals.Select(node => node.NodeId), Is.EquivalentTo(new[] { "node.crystal.01", "node.crystal.02" }));
            ResourceNode target = crystals.Single(node => node.NodeId == "node.crystal.01");
            Vector3 position = target.transform.position - new Vector3(2.5f, 0.7f, 0f);
            PlaceDiver(inventory, position, Quaternion.LookRotation(Vector3.right));

            yield return WaitUntil(() => exploration.Discovery.HasLocation(cave.LocationId), 1,
                "Entering Kristal Mağarası must discover it without sonar.");
            Assert.That(exploration.Discovery.Signals, Is.Empty);
            Assert.That(exploration.Discovery.JournalEntries, Is.EqualTo(new[] { cave.JournalEntryId }));
            Assert.That(interactor.Current, Is.SameAs(target));
            Assert.That(inventory.State.ToolTier, Is.EqualTo(1));
            Assert.That(inventory.State.Equipment, Is.Empty);
            interactor.Interact();
            Assert.That(inventory.State.Bag.Count("item.crystal"), Is.EqualTo(2));
            Assert.That(vitals.Depth, Is.InRange(0f, 30f));
            Assert.That(vitals.Vitals.IsOverSafeDepth, Is.False);
        }

        private static readonly int[] TabletRouteAttempts = { 1, 2, 3, 4, 5 };

        [UnityTest]
        public IEnumerator TabletSignalGuidesFromRefillAndTabletIsCollectedOnceWithoutUsingBagSpace(
            [ValueSource(nameof(TabletRouteAttempts))] int attempt)
        {
            var exploration = inventory.GetComponent<PlayerExploration>();
            var mapHud = inventory.GetComponent<MapHud>();
            var interactor = inventory.GetComponent<PlayerInteractor>();
            var vitals = inventory.GetComponent<PlayerVitals>();
            var view = inventory.GetComponentInChildren<Camera>().transform;
            ExplorationSite cave = FindInScene<ExplorationSite>().Single(site => site.LocationId == "location.tablet_cave");
            SonarSignal signal = FindInScene<SonarSignal>().Single(candidate => candidate.signalId == cave.SignalId);
            TabletPickup tablet = FindInScene<TabletPickup>().Single();
            Renderer visual = tablet.GetComponent<Renderer>();
            Collider target = tablet.GetComponent<Collider>();
            Quaternion east = Quaternion.LookRotation(Vector3.right);
            Vector3 collectPosition = tablet.transform.position - new Vector3(2f, 0.7f, 0f);
            PlaceDiver(inventory, collectPosition, east);
            yield return new WaitForFixedUpdate();
            yield return null;

            Assert.That(exploration.Discovery.Locations, Is.Empty);
            Assert.That(exploration.Discovery.JournalEntries, Is.Empty);
            Assert.That(mapHud.SiteLabel(cave, shark, Time.timeAsDouble), Is.Null);
            Assert.That(mapHud.IsSignalVisible(cave.SignalId, shark, Time.timeAsDouble), Is.False);
            Assert.That(shark.RevealedSignals, Has.No.Member(signal));
            Assert.That(visual.enabled || target.enabled, Is.False);
            Assert.That(tablet.GetPrompt(inventory), Is.Empty);
            Assert.That(interactor.Current, Is.Not.SameAs(tablet));
            tablet.Interact(inventory);
            Assert.That(exploration.CollectedTablets, Is.Zero);

            inventory.State.Equipment.Add(SonarId);
            Approach(shark);
            yield return BondShark(shark, inventory, keyboard);
            shark.Interact(inventory);
            Assert.That(shark.HasSonar, Is.True);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Scan), Is.True);
            yield return WaitUntil(() => exploration.Discovery.HasSignal(cave.SignalId), 2, "Scan must mark the entrance.");
            Assert.That(exploration.Discovery.Locations, Is.Empty);
            Assert.That(exploration.Discovery.Findings, Is.Empty);
            double scannedAt = Time.timeAsDouble;
            Assert.That(mapHud.SiteLabel(cave, shark, scannedAt), Is.EqualTo("Sinyal: Tablet Mağarası"));
            Assert.That(mapHud.IsSignalVisible(cave.SignalId, shark, scannedAt), Is.True);
            Assert.That(mapHud.SiteLabel(cave, shark, scannedAt + 15.1), Is.Null);
            Assert.That(mapHud.IsSignalVisible(cave.SignalId, shark, scannedAt + 15.1), Is.False);
            Assert.That(exploration.Discovery.HasSignal(cave.SignalId), Is.True);
            Assert.That(shark.RevealedSignals, Does.Contain(signal));
            Assert.That(exploration.DiscoveredCaves, Is.Zero);

            RefillZone refill = FindInScene<RefillZone>().Single(zone => zone.name == "Lagoon Refill Station");
            PlaceDiver(inventory, refill.RespawnPoint.position, east);
            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            var reading = InventoryHud.MeasureSignal(view, signal.transform.position, exploration.SurfaceY);
            Vector3 delta = signal.transform.position - view.position;
            Assert.That(reading.Bearing, Is.EqualTo(-Mathf.Atan2(delta.z, delta.x) * Mathf.Rad2Deg).Within(0.01f));
            Assert.That(reading.Distance, Is.EqualTo(delta.magnitude).Within(0.01f));
            Assert.That(reading.Depth, Is.EqualTo(13f).Within(0.01f));

            double departed = Time.timeAsDouble;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftCtrl));
            yield return WaitUntil(() => vitals.Depth > 12.4f, 3, "Descend to the tunnel's depth.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return WaitUntil(() => inventory.transform.position.x >= collectPosition.x &&
                exploration.Discovery.HasLocation(cave.LocationId), 60, "Swim from the lagoon refill through the cave entrance.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(Time.timeAsDouble - departed, Is.LessThan(60), $"Tablet route attempt {attempt}.");
            Assert.That(vitals.Depth, Is.InRange(0f, 30f));
            Assert.That(vitals.Vitals.IsOverSafeDepth, Is.False);
            Assert.That(mapHud.SiteLabel(cave, shark, Time.timeAsDouble), Is.EqualTo(cave.DisplayName));

            // Line up the aim separately so the pickup assertions do not depend on swim braking distance.
            PlaceDiver(inventory, collectPosition, east);
            yield return null;
            Assert.That(visual.enabled && target.enabled, Is.True);
            Assert.That(interactor.Current, Is.SameAs(tablet));
            int bagBefore = inventory.State.Bag.Total;
            int capacityBefore = inventory.State.Bag.Capacity;
            interactor.Interact();
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            Assert.That(visual.enabled || target.enabled, Is.False);
            Assert.That(exploration.Discovery.JournalEntries,
                Is.EqualTo(new[] { cave.JournalEntryId, "journal.first_tablet" }));
            int revision = exploration.Discovery.Revision;
            tablet.Interact(inventory);
            Assert.That(exploration.Discovery.Revision, Is.EqualTo(revision));
            Assert.That(inventory.State.Bag.Total, Is.EqualTo(bagBefore));
            Assert.That(inventory.State.Bag.Capacity, Is.EqualTo(capacityBefore));

            exploration.LoadSaveData(exploration.ToSaveData());
            bool respawned = false;
            vitals.Respawned += () => respawned = true;
            vitals.Vitals.Tick(new VitalsInput { DeltaTime = 150f, Depth = vitals.Depth });
            yield return WaitUntil(() => respawned, 1, "A real death and respawn must preserve the tablet.");
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            Assert.That(visual.enabled || target.enabled, Is.False);
            Assert.That(exploration.Discovery.JournalEntries.Count(id => id == "journal.first_tablet"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator MapToggleBlocksSwimmingAndWorkbenchAndRejectsSixthMarker()
        {
            var exploration = inventory.GetComponent<PlayerExploration>();
            var map = inventory.GetComponent<MapHud>();
            var reader = inventory.GetComponent<PlayerInputReader>();
            var swim = inventory.GetComponent<PlayerSwimController>();
            CampWorkbench workbench = FindInScene<CampWorkbench>().Single();
            PlaceDiver(inventory, new Vector3(1f, -12f, -18.5f), Quaternion.identity);
            yield return null;
            workbench.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            yield return Tap(Key.M);
            Assert.That(map.IsOpen, Is.False);
            yield return Tap(Key.Escape);
            Assert.That(reader.HasMenu, Is.False);

            int revision = exploration.Map.Revision;
            PlaceDiver(inventory, inventory.transform.position + Vector3.forward, Quaternion.identity);
            yield return null;
            Assert.That(exploration.Map.Revision, Is.EqualTo(revision));
            PlaceDiver(inventory, new Vector3(-1f, -12f, -18f), Quaternion.identity);
            yield return null;
            Assert.That(exploration.Map.Revision, Is.EqualTo(revision + 1));

            yield return Tap(Key.M);
            Assert.That(map.IsOpen, Is.True);
            Assert.That(swim.enabled, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            int initialLayer = map.DisplayedDepthLayer;
            yield return Tap(Key.PageDown);
            Assert.That(map.DisplayedDepthLayer, Is.EqualTo(initialLayer + 1));
            yield return Tap(Key.PageUp);
            Assert.That(map.DisplayedDepthLayer, Is.EqualTo(initialLayer));

            Vector3 position = inventory.transform.position;
            yield return Tap(Key.W);
            Assert.That(inventory.transform.position, Is.EqualTo(position));
            for (int i = 0; i <= MapState.MarkerLimit; i++)
                yield return Tap(Key.F);
            Assert.That(exploration.Map.Markers, Has.Count.EqualTo(MapState.MarkerLimit));
            Assert.That(inventory.LastMessage, Is.EqualTo("Kişisel işaret sınırı dolu"));
            yield return Tap(Key.M);
            Assert.That(map.IsOpen, Is.False);
            Assert.That(swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator MountedMantaClearsTheCrystalCaveEntrance()
        {
            var controller = manta.GetComponent<CharacterController>();
            controller.enabled = false;
            manta.transform.SetPositionAndRotation(new Vector3(23f, -11.5f, -10f), Quaternion.LookRotation(Vector3.right));
            controller.enabled = true;
            inventory.State.Equipment.Add(SaddleId);
            manta.State.Bond(inventory.GetEntityId().ToString());
            Assert.That(manta.State.TryEquip(SaddleId, inventory.State.Equipment), Is.True);
            PlaceDiver(inventory, new Vector3(25f, -11.5f, -10f), Quaternion.LookRotation(Vector3.right));
            manta.Interact(inventory);
            Assert.That(manta.IsMounted, Is.True, inventory.LastMessage);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return WaitUntil(() => manta.transform.position.x > 30f, 4, "Manta should pass the cave mouth without stopping.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(manta.CurrentSpeed, Is.GreaterThan(2f));
            Assert.That(inventory.GetComponent<PlayerExploration>().Discovery.HasLocation("location.crystal_cave"), Is.True);
            Assert.That(inventory.GetComponent<PlayerVitals>().Vitals.IsOverSafeDepth, Is.False);
        }

        [UnityTest]
        public IEnumerator GamepadViewTogglesMapAndDpadUpPlacesMarker()
        {
            var map = inventory.GetComponent<MapHud>();
            var exploration = inventory.GetComponent<PlayerExploration>();
            ReadOnlyArray<InputDevice>? previous = null;
            if (actions.devices.HasValue)
                previous = actions.devices.Value.ToArray();
            Gamepad gamepad = inputSettings.AddDevice<Gamepad>();
            try
            {
                actions.devices = new InputDevice[] { gamepad };
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.Select));
                yield return WaitUntil(() => map.IsOpen, 1, "View should open the map.");
                int initialLayer = map.DisplayedDepthLayer;
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.DpadRight));
                yield return WaitUntil(() => map.DisplayedDepthLayer == initialLayer + 1, 1, "D-pad right should go deeper.");
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.DpadLeft));
                yield return WaitUntil(() => map.DisplayedDepthLayer == initialLayer, 1, "D-pad left should go shallower.");
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.DpadUp));
                yield return WaitUntil(() => exploration.Map.Markers.Count == 1, 1, "D-pad up should add a marker.");
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.Select));
                yield return WaitUntil(() => !map.IsOpen, 1, "View should close the map.");
            }
            finally
            {
                try
                {
                    actions.devices = previous;
                }
                finally
                {
                    InputSystem.RemoveDevice(gamepad);
                }
            }
        }

        [UnityTest]
        public IEnumerator MountedDeathWithMapOpenRestoresSwimming()
        {
            var map = inventory.GetComponent<MapHud>();
            var vitals = inventory.GetComponent<PlayerVitals>();
            var swim = inventory.GetComponent<PlayerSwimController>();
            inventory.State.Equipment.Add(SaddleId);
            manta.State.Bond(inventory.GetEntityId().ToString());
            Assert.That(manta.State.TryEquip(SaddleId, inventory.State.Equipment), Is.True);
            Approach(manta);
            manta.Interact(inventory);
            Assert.That(manta.IsMounted, Is.True, inventory.LastMessage);

            yield return Tap(Key.M);
            Assert.That(map.IsOpen && manta.IsMounted, Is.True);
            Assert.That(swim.enabled, Is.False);
            bool respawned = false;
            vitals.Respawned += () => respawned = true;
            vitals.Vitals.Tick(new VitalsInput { DeltaTime = 150f, Depth = vitals.Depth });
            Assert.That(vitals.Vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Vitals.IsDead, Is.True);
            yield return WaitUntil(() => respawned, 1, "The mounted diver should respawn.");

            Assert.That(map.IsOpen || manta.IsMounted, Is.False);
            Assert.That(swim.enabled, Is.True);
            Vector3 start = inventory.transform.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            yield return WaitUntil(() => inventory.transform.position.z > start.z + 0.5f, 2, "Swimming should move the respawned diver.");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
        }

        [UnityTest]
        public IEnumerator SharkCommandMenuAndMapRejectEachOthersInputs()
        {
            var map = inventory.GetComponent<MapHud>();
            var reader = inventory.GetComponent<PlayerInputReader>();
            var interactor = inventory.GetComponent<PlayerInteractor>();
            inventory.State.Equipment.Add(SonarId);
            Approach(shark);
            yield return BondShark(shark, inventory, keyboard);
            shark.Interact(inventory);
            Assert.That(shark.HasSonar, Is.True);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Wait), Is.True);

            ReadOnlyArray<InputDevice>? previous = null;
            if (actions.devices.HasValue)
                previous = actions.devices.Value.ToArray();
            Gamepad gamepad = inputSettings.AddDevice<Gamepad>();
            try
            {
                actions.devices = new InputDevice[] { keyboard, mouse, gamepad };
                Cursor.lockState = CursorLockMode.Locked;
                yield return Tap(Key.Q);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark), "The shark command menu should open.");
                yield return Tap(Key.M);
                Assert.That(map.IsOpen, Is.False);
                InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(GamepadButton.Select));
                yield return WaitUntil(() => gamepad.selectButton.isPressed, 1, "Press View.");
                yield return null;
                Assert.That(map.IsOpen, Is.False);
                InputSystem.QueueStateEvent(gamepad, new GamepadState());
                yield return WaitUntil(() => !gamepad.selectButton.isPressed, 1, "Release View.");
                yield return Tap(Key.Escape);
                Assert.That(reader.HasMenu, Is.False);

                yield return Tap(Key.M);
                Assert.That(map.IsOpen, Is.True);
                int commandPresses = 0;
                int sonarPresses = 0;
                reader.CommandPressed += () => commandPresses++;
                reader.SonarPressed += () => sonarPresses++;
                var probe = new InteractionProbe();
                interactor.Override = probe;
                yield return Tap(Key.Q);
                yield return Tap(Key.E);
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Right));
                yield return WaitUntil(() => mouse.rightButton.isPressed, 1, "Press sonar.");
                yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Map));
                Assert.That(commandPresses + sonarPresses + probe.Interactions, Is.Zero);
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
            }
            finally
            {
                interactor.Override = null;
                try
                {
                    actions.devices = previous;
                }
                finally
                {
                    InputSystem.RemoveDevice(gamepad);
                }
            }
        }

        [UnityTest]
        public IEnumerator OutlyingRefillPinRequiresVisitingItsCell()
        {
            var map = inventory.GetComponent<MapHud>();
            RefillZone[] stations = FindInScene<RefillZone>();
            RefillZone camp = stations.Single(zone => zone.IsCamp);
            RefillZone lagoon = stations.Single(zone => zone.name == "Lagoon Refill Station");
            Assert.That(map.IsRefillPinRevealed(camp), Is.True);
            Assert.That(map.IsRefillPinRevealed(lagoon), Is.False);
            PlaceDiver(inventory, lagoon.RespawnPoint.position, Quaternion.identity);
            yield return null;
            yield return null;
            Assert.That(map.IsRefillPinRevealed(lagoon), Is.True);
        }

        private sealed class InteractionProbe : IInteractable
        {
            public int Interactions { get; private set; }
            public string GetPrompt(PlayerInventory player) => string.Empty;
            public void Interact(PlayerInventory player) => Interactions++;
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return WaitUntil(() => keyboard[key].isPressed, 1, $"Press {key}.");
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitUntil(() => !keyboard[key].isPressed, 1, $"Release {key}.");
            yield return null;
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
