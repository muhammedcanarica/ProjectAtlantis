#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
    public sealed class CoralGardensPlayModeTests
    {
        private const string Prototype = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string Traversal = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string WorldId = "world.prototype_coral_gardens";
        private const BindingFlags PrivateInstance = BindingFlags.NonPublic | BindingFlags.Instance;

        private readonly PlayModeInputSettings inputSettings = new();
        private Scene scene;
        private string saveRoot;
        private float originalCaptureDelta;
        private CursorLockMode originalCursorLock;
        private bool originalCursorVisibility;
        private Keyboard keyboard;
        private Mouse mouse;
        private InputActionAsset actions;
        private ReadOnlyArray<InputDevice>? originalDevices;
        private PlayerVitals vitals;
        private PlayerInventory inventory;
        private PlayerExploration exploration;
        private CharacterController player;
        private PlayerSwimController swim;
        private PlayerInputReader reader;
        private PlayerInteractor interactor;

        private Vector3 Camp => InScene<RefillZone>().Single(zone => zone.IsCamp).RespawnPoint.position;
        private SaveManager Saves => InScene<SaveManager>().Single();

        [SetUp]
        public void SetUp()
        {
            originalCaptureDelta = Time.captureDeltaTime;
            originalCursorLock = Cursor.lockState;
            originalCursorVisibility = Cursor.visible;
            Time.captureDeltaTime = 1f / 30f;
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-W02-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            if (scene.IsValid() && scene.isLoaded)
            {
                Scene empty = SceneManager.CreateScene("Coral Gardens Test Cleanup");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(scene);
            }

            Time.captureDeltaTime = originalCaptureDelta;
            Cursor.lockState = originalCursorLock;
            Cursor.visible = originalCursorVisibility;
            SaveManager.TestSaveRoot = null;
            if (keyboard != null)
            {
                actions.devices = originalDevices;
                InputSystem.RemoveDevice(keyboard);
                if (mouse != null)
                    InputSystem.RemoveDevice(mouse);
                inputSettings.Restore();
                keyboard = null;
                mouse = null;
                originalDevices = null;
            }
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }

        [UnityTest]
        public IEnumerator GeneratedSceneStartsAtCampWithAtmosphereAndStableContent()
        {
            yield return Load(Prototype);
            Assert.That(vitals.IsAtCamp, Is.True);
            Assert.That(player.transform.position, Is.EqualTo(Camp));
            Assert.That(InScene<WorldBoundary>().Single().isActiveAndEnabled, Is.True);
            Assert.That(InScene<UnderwaterAtmosphere>().Single().isActiveAndEnabled, Is.True);
            Terrain terrain = InScene<Terrain>().Single();
            Assert.That(terrain.GetComponent<TerrainCollider>().enabled, Is.True);
            Assert.That(terrain.terrainData.size.x, Is.EqualTo(2000f));
            Assert.That(terrain.terrainData.size.z, Is.EqualTo(2000f));
            Assert.That(terrain.terrainData.terrainLayers.Length, Is.EqualTo(3));
            Assert.That(terrain.transform.position.y + terrain.SampleHeight(new Vector3(0f, 0f, 180f)),
                Is.InRange(-155f, -145f));
            Assert.That(InScene<MeshCollider>().Count(), Is.GreaterThan(20));

            ResourceNode[] nodes = InScene<ResourceNode>().ToArray();
            Assert.That(nodes.Select(node => node.NodeId), Is.EquivalentTo(
                Enumerable.Range(1, 6).Select(index => $"node.scrap.{index:00}")
                    .Concat(Enumerable.Range(1, 3).Select(index => $"node.fiber.{index:00}"))
                    .Concat(new[] { "node.crystal.01", "node.crystal.02" })));
            Assert.That(nodes.Where(node => node.ItemId == "item.scrap" && node.transform.position.z < -30f)
                .Sum(node => node.Stock), Is.GreaterThanOrEqualTo(5));
            Assert.That(nodes.Where(node => node.ItemId == "item.fiber" && node.transform.position.z < -30f)
                .Sum(node => node.Stock), Is.GreaterThanOrEqualTo(2));
            Assert.That(nodes.Where(node => node.ItemId == "item.crystal").Sum(node => node.Stock),
                Is.GreaterThanOrEqualTo(2));
            Assert.That(InScene<MantaCreature>().Single().State.Id, Is.EqualTo("creature.manta.traversal"));
            Assert.That(InScene<SharkCreature>().Single().State.Id, Is.EqualTo("creature.shark.traversal"));
            Assert.That(InScene<ExplorationSite>().Select(site => site.LocationId),
                Is.EquivalentTo(new[] { "location.crystal_cave", "location.tablet_cave" }));
            Assert.That(InScene<SonarSignal>().Select(signal => signal.signalId),
                Is.EquivalentTo(new[] { "signal.lagoon_wreck", "signal.tablet_cave" }));
            SonarSignal hidden = InScene<SonarSignal>().Single(signal => signal.signalId == "signal.tablet_cave");
            Assert.That(hidden.hiddenUntilScanned, Is.True);
            TabletPickup tablet = InScene<TabletPickup>().Single();
            Assert.That(tablet.FindingId, Is.EqualTo("finding.first_tablet"));
            Assert.That(tablet.IsAvailableTo(exploration), Is.False);
            PlanPickup plan = InScene<PlanPickup>().Single();
            using var serializedPlan = new SerializedObject(plan);
            Assert.That(serializedPlan.FindProperty("planId").stringValue, Is.EqualTo("plan.depth_module_1"));

            foreach (Component target in nodes.Cast<Component>().Concat(InScene<RefillZone>())
                .Concat(InScene<CampWorkbench>()).Concat(InScene<SonarSignal>()).Concat(InScene<ExplorationSite>())
                .Concat(InScene<MantaCreature>()).Concat(InScene<SharkCreature>()).Append(tablet).Append(plan))
                Assert.That(target.transform.position.y, Is.InRange(-30f, 0f), target.name);
            foreach (Transform point in InScene<WaypointRoute>().SelectMany(route => route.points))
            {
                Assert.That(point.position.y, Is.InRange(-30f, 0f), point.name);
                Assert.That(InScene<WorldBoundary>().Single().Contains(point.position), Is.True, point.name);
            }
        }

        [UnityTest]
        public IEnumerator AuthoredSwimRoutesClearCollidersAndFitRefillBudget()
        {
            yield return Load(Prototype);
            Physics.SyncTransforms();
            Vector3 reef = Refill("Reef Refill");
            Vector3 cave = Refill("Cave Refill");
            Vector3 outer = Refill("Outer Refill");
            Vector3 passSouth = new(-4f, -16f, -7f);
            Vector3 passNorth = new(0f, -16f, 9f);
            Vector3 crystalMouth = new(2f, -18f, 19f);
            Vector3 tabletMouth = new(58f, -20f, 44f);
            Vector3 tabletBend = new(65f, -20f, 45f);
            Vector3 tabletInner = new(71f, -20f, 49f);
            Vector3 tabletReach = new(76f, -20f, 50.5f);

            CheckRoute("Camp to reef", Camp, reef);
            CheckRoute("Reef to caves via arch", reef, passSouth, passNorth, new Vector3(7f, -16f, 10f),
                new Vector3(22f, -16f, 10f), cave);
            CheckRoute("Caves to outer refill", cave, new Vector3(45f, -17f, 24f),
                new Vector3(57f, -17f, 35f), new Vector3(53f, -17f, 51f), outer);
            CheckRoute("Crystal discovery", reef, passSouth, passNorth, crystalMouth,
                new Vector3(12f, -18f, 19.5f), crystalMouth, passNorth, passSouth, reef);
            CheckRoute("Tablet signal and pickup", cave, new Vector3(47f, -18f, 28f), tabletMouth, tabletBend,
                tabletInner, tabletReach, tabletInner, tabletBend, tabletMouth, new Vector3(53f, -18f, 54f), outer);
            CheckRoute("Depth plan", outer, new Vector3(60f, -19.5f, 64f), outer);
            CheckRoute("Wreck signal", reef, new Vector3(-28f, -17f, -12f), reef);
            CheckRoute("Workbench", Camp, new Vector3(-36f, -11f, -61.5f), Camp);
            CheckRoute("Manta area", reef, new Vector3(-20f, -12f, -34f), reef);
            CheckRoute("Shark area", cave, new Vector3(37f, -18f, 32f), cave);

            foreach (ResourceNode node in InScene<ResourceNode>())
            {
                Vector3 reach = node.transform.position + Vector3.up * 1.55f;
                if (node.ItemId == "item.crystal")
                    CheckRoute(node.NodeId, reef, passSouth, passNorth, crystalMouth, reach,
                        crystalMouth, passNorth, passSouth, reef);
                else if (reach.z < -30f)
                    CheckRoute(node.NodeId, Camp, reach, reef);
                else
                    CheckRoute(node.NodeId, cave, reach, cave);
            }

            CharacterController manta = InScene<MantaCreature>().Single().GetComponent<CharacterController>();
            CheckLeg(manta, "Mounted approach to Crystal Cave", new Vector3(1f, -18.7f, 19f),
                new Vector3(12f, -18.7f, 19.5f));
            CheckCreatureRoute("Manta Waypoints", manta);
            CheckCreatureRoute("Shark Waypoints", InScene<SharkCreature>().Single().GetComponent<CharacterController>());
        }

        [UnityTest]
        public IEnumerator DistantSilhouettesDoNotBlockThePlayerCapsule()
        {
            yield return Load(Prototype);
            Transform horizon = InScene<MeshRenderer>().First(renderer => renderer.transform.parent != null &&
                renderer.transform.parent.name == "Distant Ocean Silhouettes").transform.parent;
            Assert.That(horizon.GetComponentsInChildren<Collider>(true), Is.Empty);
            Physics.SyncTransforms();
            Vector3 axis = Vector3.up * (player.height * 0.5f - player.radius);
            foreach (MeshRenderer silhouette in horizon.GetComponentsInChildren<MeshRenderer>())
            {
                Bounds bounds = silhouette.bounds;
                Vector3 center = new(bounds.center.x, bounds.center.y, bounds.min.z - 1f);
                var hits = Physics.CapsuleCastAll(center - axis, center + axis, player.radius, Vector3.forward,
                    bounds.size.z + 2f, Physics.AllLayers, QueryTriggerInteraction.Ignore);
                Assert.That(hits.Any(hit => hit.collider.transform.IsChildOf(horizon)), Is.False, silhouette.name);
            }
        }

        [UnityTest]
        public IEnumerator FpsProbeRejectsBlockedAndOutOfRangePoses()
        {
            yield return Load(Prototype);
            WorldBoundary boundary = InScene<WorldBoundary>().Single();
            var check = typeof(FrameRateProbe).GetMethod("IsSafePose", BindingFlags.Static | BindingFlags.NonPublic);
            bool Accepts(Vector3 position) => (bool)check.Invoke(null, new object[] { boundary, vitals, player, position });

            Vector3 clear = new(48f, -5f, 110f);
            Assert.That(Accepts(clear), Is.True);
            Assert.That(Accepts(new Vector3(0f, 2.1f, 0f)), Is.False);
            Assert.That(Accepts(new Vector3(48f, -31f, 110f)), Is.False);
            Assert.That(Accepts(new Vector3(114f, -5f, 0f)), Is.False);
            Assert.That(Accepts(new Vector3(126f, -5f, 0f)), Is.False);
            Assert.That(Accepts(new Vector3(-36f, -29f, -62f)), Is.False);
            var blocker = new GameObject("FPS pose blocker");
            blocker.transform.position = clear;
            blocker.AddComponent<BoxCollider>();
            Assert.That(Accepts(clear), Is.False);

            Vector3 before = player.transform.position;
            var probe = new GameObject("Rejected FPS Probe").AddComponent<FrameRateProbe>();
            typeof(FrameRateProbe).GetField("arguments", PrivateInstance).SetValue(probe,
                new[] { "-atlantisFpsAt", "0,2.1,0,0,0" });
            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("FrameRateProbe.*Run invalid"));
            yield return null;
            Assert.That(probe.enabled, Is.False);
            Assert.That(player.transform.position, Is.EqualTo(before));
            Assert.That(vitals.FreezeVitals, Is.False);
        }

        [UnityTest]
        public IEnumerator FpsProbeDoesNotReadOrWriteDefaultSaveWithoutAnOverride()
        {
            SaveManager.TestSaveRoot = string.Empty;
            yield return Load(Prototype);
            string fallback = Path.Combine(saveRoot, "default");
            string main = Path.Combine(fallback, WorldId, SaveFileStore.MainFile);
            Directory.CreateDirectory(Path.GetDirectoryName(main));
            const string sentinel = "{\"schemaVersion\":999}";
            File.WriteAllText(main, sentinel);

            LogAssert.Expect(LogType.Log,
                new System.Text.RegularExpressions.Regex("SaveManager.*FPS probe saves are disabled"));
            InitializeProbeSaves(fallback, "-atlantisFpsProbe", "60");
            Assert.That(Saves.LoadResult, Is.Null);
            Assert.That(Saves.RequestManualSave(), Is.False);
            Saves.SaveOnExit();
            Assert.That(Saves.SaveSequence, Is.Zero);
            Assert.That(File.ReadAllText(main), Is.EqualTo(sentinel));
            Assert.That(Directory.GetFiles(Path.GetDirectoryName(main)), Is.EqualTo(new[] { main }));
        }

        [UnityTest]
        public IEnumerator PositionedFpsProbeWritesOnlyIsolatedRootWithoutChangingCheckpoint()
        {
            SaveManager.TestSaveRoot = string.Empty;
            yield return Load(Prototype);
            string fallback = Path.Combine(saveRoot, "default");
            string isolated = Path.Combine(saveRoot, "isolated");
            InitializeProbeSaves(fallback, "-atlantisFpsProbe", "60", "-atlantisSaveRoot", isolated);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.Missing));

            Vector3 originalCheckpoint = vitals.CheckpointPosition;
            Vector3 target = Refill("Outer Refill");
            Assert.That(target, Is.Not.EqualTo(originalCheckpoint));
            int checkpointEvents = 0;
            vitals.CheckpointReached += () => checkpointEvents++;
            FrameRateProbe probe = StartProbe("-atlantisFpsProbe", "60", "-atlantisFpsAt",
                FormattableString.Invariant($"{target.x},{target.y},{target.z},0,0"));
            yield return null;
            yield return null;
            Assert.That(probe.enabled, Is.True);
            Assert.That(player.transform.position, Is.EqualTo(target));
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(originalCheckpoint));
            Assert.That(checkpointEvents, Is.Zero);

            Saves.SaveOnExit();
            string path = Path.Combine(isolated, WorldId, SaveFileStore.MainFile);
            Assert.That(File.Exists(path), Is.True);
            var checkpoint = SaveData.ParseJson(File.ReadAllText(path)).playerStates.Single().checkpoint;
            Assert.That(new Vector3(checkpoint.x, checkpoint.y, checkpoint.z), Is.EqualTo(originalCheckpoint));
            Assert.That(Directory.Exists(fallback), Is.False);
        }

        [UnityTest]
        public IEnumerator FpsProbeWithoutPoseLocksInputAndSwimmingBeforeSamplingCamera()
        {
            yield return Load(Prototype);
            Camera camera = player.GetComponentInChildren<Camera>();
            Vector3 position = camera.transform.position;
            Quaternion rotation = camera.transform.rotation;
            FrameRateProbe probe = StartProbe("-atlantisFpsProbe", "60");
            yield return null;
            Assert.That(reader.enabled, Is.False);
            Assert.That(swim.enabled, Is.False);
            Assert.That(typeof(FrameRateProbe).GetField("initialCameraPosition", PrivateInstance).GetValue(probe),
                Is.EqualTo(position));
            Assert.That(typeof(FrameRateProbe).GetField("initialCameraRotation", PrivateInstance).GetValue(probe),
                Is.EqualTo(rotation));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = new Vector2(25f, -20f) });
            yield return null;
            yield return null;
            Assert.That(camera.transform.position, Is.EqualTo(position));
            Assert.That(camera.transform.rotation, Is.EqualTo(rotation));
            Assert.That(probe.enabled, Is.True);
            probe.enabled = false;
            Assert.That(reader.enabled && swim.enabled, Is.True);
        }

        private static FrameRateProbe StartProbe(params string[] args)
        {
            var probe = new GameObject("FPS Probe Test").AddComponent<FrameRateProbe>();
            typeof(FrameRateProbe).GetField("arguments", PrivateInstance).SetValue(probe, args);
            typeof(FrameRateProbe).GetField("duration", PrivateInstance).SetValue(probe, 60f);
            typeof(FrameRateProbe).GetField("frameTimes", PrivateInstance).SetValue(probe, new float[100]);
            return probe;
        }

        private void InitializeProbeSaves(string fallback, params string[] args) =>
            typeof(SaveManager).GetMethod("Initialize", PrivateInstance).Invoke(Saves, new object[] { args, fallback, null });

        [UnityTest]
        public IEnumerator PositionedFpsProbeFreezesVitalsAndInvalidatesACameraMove()
        {
            yield return Load(Prototype);
            FrameRateProbe probe = StartProbe("-atlantisFpsAt", "48,-5,110,67,6");
            yield return null;
            Assert.That(vitals.FreezeVitals, Is.True);
            Assert.That(player.transform.position, Is.EqualTo(new Vector3(48f, -5f, 110f)));
            Camera camera = player.GetComponentInChildren<Camera>();
            Assert.That(camera.transform.position.y, Is.EqualTo(-4.3f).Within(0.001f));
            float oxygen = vitals.Vitals.Oxygen;
            yield return null;
            Assert.That(vitals.Vitals.Oxygen, Is.EqualTo(oxygen));

            LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("FrameRateProbe.*camera moved.*Run invalid"));
            camera.transform.position += Vector3.right;
            yield return null;
            Assert.That(probe.enabled, Is.False);
            Assert.That(vitals.FreezeVitals, Is.False);
        }

        [UnityTest]
        public IEnumerator NormalMoveInputReachesBothCavesAndOuterRefillWithinBudget()
        {
            yield return Load(Prototype);
            Time.captureDeltaTime = 1f / 20f;
            reader.enabled = false;
            Vector3 passNorth = new(0f, -16f, 9f);
            Vector3 crystalMouth = new(2f, -18f, 19f);
            Vector3 tabletMouth = new(58f, -20f, 44f);
            Vector3 tabletBend = new(65f, -20f, 45f);
            yield return SwimBetweenRefills(Refill("Reef Refill"));
            yield return SwimBetweenRefills(new Vector3(-4f, -16f, -7f), passNorth, crystalMouth,
                new Vector3(12f, -18f, 19.5f), crystalMouth, passNorth, new Vector3(7f, -16f, 10f),
                new Vector3(22f, -16f, 10f), Refill("Cave Refill"));
            yield return SwimBetweenRefills(new Vector3(47f, -18f, 28f), tabletMouth, tabletBend,
                new Vector3(71f, -20f, 49f), tabletBend, tabletMouth, new Vector3(53f, -18f, 54f),
                Refill("Outer Refill"));
        }

        private IEnumerator SwimBetweenRefills(params Vector3[] route)
        {
            float started = Time.time;
            float leastOxygen = vitals.Vitals.Oxygen;
            foreach (Vector3 point in route)
            {
                float nearest = float.PositiveInfinity;
                float progressedAt = Time.time;
                while (Vector3.Distance(player.transform.position, point) > 0.65f)
                {
                    Vector3 offset = point - player.transform.position;
                    if (offset.magnitude < nearest - 0.05f)
                    {
                        nearest = offset.magnitude;
                        progressedAt = Time.time;
                    }
                    Assert.That(Time.time - progressedAt, Is.LessThan(3f), $"Stalled approaching {point}");
                    Assert.That(Time.time - started, Is.LessThan(60f), $"Refill leg exceeded 60s at {point}");
                    Vector3 direction = Vector3.ClampMagnitude(offset * 2f, 1f);
                    swim.MoveInput = new Vector2(direction.x, direction.z);
                    swim.VerticalInput = direction.y;
                    yield return null;
                    leastOxygen = Mathf.Min(leastOxygen, vitals.Vitals.Oxygen);
                    Assert.That(vitals.Depth, Is.LessThanOrEqualTo(30f));
                }
            }
            swim.MoveInput = Vector2.zero;
            swim.VerticalInput = 0f;
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(leastOxygen, Is.GreaterThan(0f));
            float arrival = Time.time;
            while (vitals.Vitals.Oxygen < vitals.Vitals.OxygenCapacity)
            {
                Assert.That(Time.time - arrival, Is.LessThan(10f), "Refill did not restore oxygen");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator SwimmingBeyondBoundaryWarnsAndReturnsWithoutResourceLoss()
        {
            yield return Load(Prototype);
            Vector3 checkpoint = Refill("Outer Refill");
            Place(checkpoint);
            yield return null;
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(checkpoint));

            reader.enabled = false;
            Place(new Vector3(66f, -12f, 111.5f));
            int stock = 2;
            Assert.That(inventory.State.Harvest("item.scrap", ref stock, 0).Accepted, Is.EqualTo(2));
            yield return CrossBoundary(() => swim.MoveInput = Vector2.up);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(checkpoint));
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator BoundaryWaitProtectsCriticalDiverAndFullAtRiskBag()
        {
            yield return Load(Prototype);
            Place(new Vector3(66f, -12f, 124.95f));
            int stock = inventory.State.Bag.Capacity;
            Assert.That(inventory.State.Harvest("item.scrap", ref stock, 0).Accepted,
                Is.EqualTo(inventory.State.Bag.Capacity));
            Assert.That(inventory.State.AtRisk["item.scrap"], Is.EqualTo(inventory.State.Bag.Capacity));
            var state = vitals.Vitals;
            state.Tick(new VitalsInput
            {
                Depth = 12f,
                DeltaTime = state.Oxygen / state.Settings.normalOxygenUse +
                    (state.Health - 0.1f) / state.Settings.suffocationDamage
            });
            Assert.That(state.Oxygen, Is.Zero);
            Assert.That(state.Health, Is.InRange(0.01f, 0.2f));
            player.Move(Vector3.forward * 0.4f);

            int deaths = 0;
            vitals.Died += () => deaths++;
            WorldBoundary boundary = InScene<WorldBoundary>().Single();
            yield return null;
            Assert.That(boundary.IsOutside, Is.True);
            for (float elapsed = 0f; boundary.IsOutside && elapsed < 3f; elapsed += Time.deltaTime)
                yield return null;
            Assert.That(player.transform.position, Is.EqualTo(Camp));
            Assert.That(deaths, Is.Zero);
            Assert.That(InScene<RecoveryBag>(), Is.Empty);
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(inventory.State.Bag.Capacity));
        }

        [UnityTest]
        public IEnumerator BoundaryReturnCancelsActiveBondingWithInputEnabled()
        {
            yield return Load(Prototype);
            MantaCreature manta = InScene<MantaCreature>().Single();
            yield return AimAt(manta.GetComponent<Collider>(), manta);
            yield return Tap(Key.E);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            Place(new Vector3(66f, -12f, 126f));
            for (float started = Time.unscaledTime; reader.HasMenu && Time.unscaledTime - started < 4f;)
                yield return null;
            Assert.That(reader.isActiveAndEnabled, Is.True);
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(manta.Bonding.State, Is.Not.EqualTo(BondingState.Active));
            Assert.That(player.transform.position, Is.EqualTo(Camp));
            Assert.That(swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator MountedBoundaryReturnReleasesRiderAndReturnsMantaHome()
        {
            yield return Load(Prototype);
            MantaCreature manta = InScene<MantaCreature>().Single();
            Vector3 home = InScene<WaypointRoute>().Single(route => route.name == "Manta Waypoints").points[0].position;
            inventory.State.Equipment.Add("item.saddle");
            manta.ApplySavedState(inventory, new CreatureSaveData { ownerId = "player.local", equipped = new[] { "item.saddle" } });
            CharacterController mount = manta.GetComponent<CharacterController>();
            mount.enabled = false;
            manta.transform.position = new Vector3(66f, -14f, 123f);
            mount.enabled = true;
            yield return AimAt(mount, manta);
            yield return Tap(Key.E);
            Assert.That(manta.IsMounted, Is.True);
            Camera view = player.GetComponentInChildren<Camera>();
            Transform surface = InScene<UnderwaterAtmosphere>().Single().transform.Find("Water Surface");
            Assert.That(surface.GetComponent<MeshFilter>().sharedMesh.vertexCount, Is.GreaterThan(4000));
            Assert.That(surface.position, Is.EqualTo(UnderwaterAtmosphere.SnapSurfacePosition(view.transform.position, 0f)));
            player.transform.rotation = Quaternion.identity;
            WorldBoundary boundary = InScene<WorldBoundary>().Single();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            Vector3 mountedSurfaceStart = surface.position;
            for (float departure = Time.time; !boundary.IsOutside && Time.time - departure < 3f;)
                yield return null;
            Assert.That(boundary.IsOutside, Is.True);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(surface.position, Is.Not.EqualTo(mountedSurfaceStart));
            Assert.That(surface.position, Is.EqualTo(UnderwaterAtmosphere.SnapSurfacePosition(view.transform.position, 0f)));
            bool menuClosedWhileMounted = false;
            Assert.That(reader.TryOpenMenu(PlayerMenu.Map, close: () => menuClosedWhileMounted = manta.IsMounted), Is.True);
            for (float started = Time.time; manta.IsMounted && Time.time - started < 3f;)
                yield return null;
            Assert.That(reader.isActiveAndEnabled, Is.True);
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(menuClosedWhileMounted, Is.True);
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(manta.transform.position, Is.EqualTo(home));
            Assert.That(player.enabled && swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator TraversalSaveLoadsAtNewCampAndPreservesProgress()
        {
            yield return Load(Traversal);
            string[] ids = StableIds().ToArray();
            ResourceNode node = InScene<ResourceNode>().Single(candidate => candidate.NodeId == "node.scrap.01");
            node.Interact(inventory);
            exploration.PlaceMarker();
            exploration.Discover(InScene<ExplorationSite>().Single(site => site.LocationId == "location.crystal_cave"));
            InScene<MantaCreature>().Single().ApplySavedState(inventory,
                new CreatureSaveData { ownerId = "player.local", equipped = Array.Empty<string>() });
            Vector3 oldCheckpoint = InScene<RefillZone>().First(zone => !zone.IsCamp).RespawnPoint.position;
            Place(oldCheckpoint);
            yield return null;
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(oldCheckpoint));
            string bagId = Guid.NewGuid().ToString("N");
            var oldBagPosition = new Vector3(95f, -18.5f, 1f);
            RecoveryBag.Restore(vitals, bagId, oldBagPosition, new[] { new ItemAmount("item.fiber", 1) }, Saves.WorldClock);
            Assert.That(InScene<RecoveryBag>().Single().transform.position, Is.EqualTo(oldBagPosition));
            exploration.Tutorial.RecoverBag = true;
            Saves.SaveOnExit();
            // Test_Traversal now has its own save world (D01). Saves from before shared Coral Gardens' id, so the
            // old-save path is reproduced by placing the traversal save where Coral Gardens reads it.
            string traversalSave = Path.Combine(saveRoot, "world.test_traversal", SaveFileStore.MainFile);
            Assert.That(File.Exists(traversalSave), Is.True);
            Directory.CreateDirectory(Path.Combine(saveRoot, WorldId));
            Assert.That(File.ReadAllText(traversalSave), Does.Contain("\"worldId\":\"world.test_traversal\""));
            File.WriteAllText(Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile),
                File.ReadAllText(traversalSave).Replace("\"worldId\":\"world.test_traversal\"", $"\"worldId\":\"{WorldId}\""));

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(StableIds(), Is.EquivalentTo(ids));
            Assert.That(vitals.IsAtCamp, Is.True);
            Assert.That(player.transform.position, Is.EqualTo(Camp));
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(2));
            Assert.That(exploration.Map.Markers, Has.Count.EqualTo(1));
            Assert.That(exploration.Discovery.HasLocation("location.crystal_cave"), Is.True);
            Assert.That(exploration.Tutorial.HasCompleted("crystal_cave"), Is.True);
            Assert.That(exploration.Tutorial.RecoverBag, Is.True);
            Assert.That(InScene<MantaCreature>().Single().State.IsBonded, Is.True);
            Assert.That(InScene<ResourceNode>().Single(candidate => candidate.NodeId == "node.scrap.01").Stock, Is.Zero);
            RecoveryBag bag = InScene<RecoveryBag>().Single();
            Assert.That(bag.Id, Is.EqualTo(bagId));
            Assert.That(bag.Resources["item.fiber"], Is.EqualTo(1));
            Assert.That(bag.transform.position, Is.Not.EqualTo(oldBagPosition));
            Assert.That(InScene<WorldBoundary>().Single().CanPlaceRecoveryBag(bag.transform.position, 0.3f), Is.True);
        }

        [UnityTest]
        public IEnumerator UnknownFiniteCheckpointLoadsValidBackup()
        {
            yield return Load(Prototype);
            SaveAtCamp();
            string world = Path.Combine(saveRoot, WorldId);
            string main = Path.Combine(world, SaveFileStore.MainFile);
            File.Copy(main, Path.Combine(world, SaveFileStore.BackupFile), overwrite: true);
            SaveData invalid = SaveData.ParseJson(File.ReadAllText(main));
            invalid.playerStates[0].checkpoint = new SavePosition { x = 4f, y = -13f, z = 9f };
            File.WriteAllText(main, JsonUtility.ToJson(invalid));

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(Camp));
        }

        [UnityTest]
        public IEnumerator P08KeyboardAndMouseCompleteTwoExpeditionsAndReloadTablet()
        {
            yield return Load(Prototype);
            yield return Harvest("node.scrap.01", "node.scrap.02", "node.fiber.01");
            yield return CraftAtCamp("item.saddle");
            MantaCreature manta = InScene<MantaCreature>().Single();
            yield return AimAt(manta.GetComponent<Collider>(), manta);
            yield return Tap(Key.E);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            var targets = (bool[])typeof(MantaCreature).GetField("parasiteTargets", PrivateInstance).GetValue(manta);
            for (int index = 0; index < targets.Length && !manta.State.IsBonded; index++)
            {
                if (index > 0)
                    yield return Tap(Key.DownArrow);
                if (targets[index])
                    yield return Tap(Key.Enter);
            }
            Assert.That(manta.State.IsBonded, Is.True);
            yield return AimAt(manta.GetComponent<Collider>(), manta);
            yield return Tap(Key.E);
            yield return Tap(Key.E);
            Assert.That(manta.IsMounted, Is.True);
            yield return Tap(Key.W);
            yield return Tap(Key.E);
            Assert.That(manta.IsMounted, Is.False);
            Place(Camp);
            yield return null;
            yield return null;
            Assert.That(exploration.Tutorial.Expedition, Is.EqualTo(2));
            SaveAtCamp();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(exploration.Tutorial.Expedition, Is.EqualTo(2));
            Assert.That(InScene<MantaCreature>().Single().State.Equipped, Does.Contain("item.saddle"));
            yield return Harvest("node.crystal.01", "node.scrap.04");
            Assert.That(exploration.Discovery.HasLocation("location.crystal_cave"), Is.True);
            SharkCreature shark = InScene<SharkCreature>().Single();
            yield return AimAt(shark.GetComponent<Collider>(), shark);
            yield return Tap(Key.E);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Shark));
            var definition = (CreatureDefinition)typeof(SharkCreature).GetField("definition", PrivateInstance).GetValue(shark);
            double started = (double)typeof(SharkCreature).GetField("feedingStartedAt", PrivateInstance).GetValue(shark);
            for (int step = 0; step < definition.bondSteps; step++)
            {
                double phase = (definition.feedingWindowStart + definition.feedingWindowEnd) * 0.5;
                double center = started + definition.feedingPeriod * (step + phase);
                yield return new WaitUntil(() => Time.timeAsDouble >= center);
                yield return Tap(Key.Space);
            }
            Assert.That(shark.State.IsBonded, Is.True);

            yield return CraftAtCamp("item.shark_sonar");
            yield return AimAt(shark.GetComponent<Collider>(), shark);
            yield return Tap(Key.E);
            Assert.That(shark.HasSonar, Is.True);
            yield return Click(MouseButton.Right);
            Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Scan));
            yield return new WaitForSeconds(1.2f);
            Assert.That(exploration.Discovery.HasSignal("signal.tablet_cave"), Is.True);

            TabletPickup tablet = InScene<TabletPickup>().Single();
            yield return AimAt(tablet.GetComponent<Collider>(), tablet);
            yield return Tap(Key.E);
            Assert.That(exploration.Discovery.HasLocation("location.tablet_cave"), Is.True);
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            yield return Tap(Key.M);
            yield return Tap(Key.Escape);
            Place(Camp);
            yield return null;
            yield return null;
            Assert.That(exploration.Tutorial.Finished, Is.True);
            SaveAtCamp();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(exploration.Tutorial.Finished, Is.True);
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            Assert.That(InScene<TabletPickup>().Single().IsAvailableTo(exploration), Is.False);
            Assert.That(InScene<SharkCreature>().Single().HasSonar, Is.True);
        }

        private IEnumerator Load(string path)
        {
            if (keyboard == null)
            {
                actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                    "Assets/Atlantis/Player/Input/AtlantisControls.inputactions");
                if (actions.devices.HasValue)
                    originalDevices = actions.devices.Value.ToArray();
                inputSettings.Apply();
                keyboard = InputSystem.AddDevice<Keyboard>();
                mouse = InputSystem.AddDevice<Mouse>();
                actions.devices = new InputDevice[] { keyboard, mouse };
            }
            scene = EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Assert.That(scene.isLoaded, Is.True);
            vitals = InScene<PlayerVitals>().Single();
            inventory = vitals.GetComponent<PlayerInventory>();
            exploration = vitals.GetComponent<PlayerExploration>();
            reader = vitals.GetComponent<PlayerInputReader>();
            interactor = vitals.GetComponent<PlayerInteractor>();
            player = vitals.GetComponent<CharacterController>();
            swim = vitals.GetComponent<PlayerSwimController>();
            if (path == Prototype)
                Assert.That(InScene<WorldBoundary>().Count(), Is.EqualTo(1), "Rebuild Prototype_CoralGardens from the Atlantis menu.");
        }

        private IEnumerable<T> InScene<T>() where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));

        private Vector3 Refill(string name) =>
            InScene<RefillZone>().Single(zone => zone.name == name).RespawnPoint.position;

        private IEnumerable<string> StableIds()
        {
            PlanPickup plan = InScene<PlanPickup>().Single();
            using var serializedPlan = new SerializedObject(plan);
            return InScene<ResourceNode>().Select(node => node.NodeId)
                .Concat(InScene<MantaCreature>().Select(manta => manta.State.Id))
                .Concat(InScene<SharkCreature>().Select(shark => shark.State.Id))
                .Concat(InScene<ExplorationSite>().SelectMany(site => new[] { site.LocationId, site.JournalEntryId }))
                .Concat(InScene<SonarSignal>().Select(signal => signal.signalId))
                .Concat(InScene<TabletPickup>().SelectMany(tablet => new[] { tablet.FindingId, tablet.JournalEntryId }))
                .Append(serializedPlan.FindProperty("planId").stringValue).ToArray();
        }

        private void CheckRoute(string label, params Vector3[] points)
        {
            WorldBoundary boundary = InScene<WorldBoundary>().Single();
            foreach (Vector3 point in points)
                Assert.That(boundary.Contains(point, boundary.WarningDistance), Is.True, $"{label} at {point}");
            float distance = 0f;
            for (int index = 1; index < points.Length; index++)
            {
                Vector3 start = points[index - 1];
                Vector3 end = points[index];
                CheckLeg(player, label, start, end);
                CheckLeg(player, label, end, start);
                distance += Vector3.Distance(start, end);
            }
            Assert.That(distance / 3f, Is.LessThanOrEqualTo(60f), label);
        }

        private static void CheckLeg(CharacterController shape, string label, Vector3 start, Vector3 end)
        {
            Assert.That(start.y, Is.InRange(-30f, 0f), label);
            Assert.That(end.y, Is.InRange(-30f, 0f), label);
            float radius = shape.radius;
            Vector3 center = start + shape.center;
            Vector3 axis = Vector3.up * (shape.height * 0.5f - radius);
            Vector3 direction = end - start;
            string leg = $"{label}, {start} → {end}";
            Assert.That(Physics.OverlapCapsule(center - axis, center + axis, radius,
                Physics.AllLayers, QueryTriggerInteraction.Ignore).Where(IsStaticObstacle).Select(hit => hit.name),
                Is.Empty, leg);
            Assert.That(Physics.CapsuleCastAll(center - axis, center + axis, radius, direction.normalized,
                direction.magnitude, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                .Select(hit => hit.collider).Where(IsStaticObstacle).Select(hit => hit.name), Is.Empty, leg);
        }

        private static bool IsStaticObstacle(Collider collider) => collider is not CharacterController;

        private void CheckCreatureRoute(string name, CharacterController shape)
        {
            Transform[] points = InScene<WaypointRoute>().Single(route => route.name == name).points;
            for (int index = 0; index < points.Length; index++)
                CheckLeg(shape, name, points[index].position, points[(index + 1) % points.Length].position);
        }

        private IEnumerator CrossBoundary(Action drive)
        {
            WorldBoundary boundary = InScene<WorldBoundary>().Single();
            Vector3 checkpoint = vitals.CheckpointPosition;
            int deaths = 0;
            int returns = 0;
            vitals.Died += () => deaths++;
            vitals.ReturnedToCheckpoint += () => returns++;
            bool warned = false;
            bool outside = false;
            for (float elapsed = 0f; elapsed < 12f && returns == 0; elapsed += Time.deltaTime)
            {
                drive();
                yield return null;
                warned |= boundary.IsNearBoundary && !boundary.IsOutside && boundary.Warning != null;
                outside |= boundary.IsOutside;
            }

            Assert.That(warned && outside, Is.True);
            Assert.That(returns, Is.EqualTo(1));
            Assert.That(deaths, Is.Zero);
            Assert.That(vitals.Vitals.Health, Is.EqualTo(vitals.Vitals.Settings.maxHealth));
            Assert.That(Vector3.Distance(player.transform.position, checkpoint), Is.LessThan(0.15f));
            Assert.That(InScene<RecoveryBag>(), Is.Empty);
        }

        private void SaveAtCamp()
        {
            Assert.That(Saves.RequestManualSave(), Is.True);
            Saves.SaveOnExit();
            Assert.That(Saves.SaveSequence, Is.Positive);
        }

        private IEnumerator Harvest(params string[] ids)
        {
            foreach (string id in ids)
            {
                ResourceNode node = InScene<ResourceNode>().Single(candidate => candidate.NodeId == id);
                yield return AimAt(node.GetComponent<Collider>(), node);
                if (node.ItemId == "item.crystal")
                    yield return Click(MouseButton.Left);
                else
                    yield return Tap(Key.E);
                Assert.That(node.Stock, Is.Zero, id);
                yield return new WaitForFixedUpdate();
            }
        }

        private IEnumerator CraftAtCamp(string equipment)
        {
            Place(Camp);
            yield return null;
            yield return null;
            CampWorkbench bench = InScene<CampWorkbench>().Single();
            bench.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            int row = Array.FindIndex(inventory.Content.recipes, recipe => recipe.output.id == equipment);
            Assert.That(row, Is.GreaterThanOrEqualTo(0));
            for (int index = 0; index < row; index++)
                yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.That(inventory.State.Equipment, Does.Contain(equipment));
            yield return Tap(Key.Escape);
        }

        private IEnumerator AimAt(Collider target, IInteractable expected)
        {
            Physics.SyncTransforms();
            Transform view = vitals.GetComponentInChildren<Camera>().transform;
            Vector3 localView = vitals.transform.InverseTransformPoint(view.position);
            foreach (Vector3 facing in new[] { Vector3.right, Vector3.forward, Vector3.left, Vector3.back })
            {
                Quaternion yaw = Quaternion.LookRotation(facing);
                Place(target.bounds.center - 1.75f * facing - yaw * localView, yaw);
                yield return null;
                if (ReferenceEquals(interactor.Current, expected))
                    yield break;
            }
            Assert.Fail($"No clear interaction position for {target.name}.");
        }

        private void Place(Vector3 position, Quaternion? rotation = null)
        {
            player.enabled = false;
            player.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            player.enabled = true;
            Physics.SyncTransforms();
        }

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator Click(MouseButton button)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }
    }
}
#endif
