#if UNITY_EDITOR
using System.Collections;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class MantaPlayModeTests
    {
        private const string SaddleId = "item.saddle";
        private const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";
        private const float PositionTolerance = 0.001f;
        private static readonly Vector3 MantaStart = new(1000f, -10f, 1000f);
        private static readonly Vector3 Approach = Vector3.back * 2.5f;

        private readonly PlayModeInputSettings inputSettings = new();
        private GameObject arena;
        private CreatureDefinition definition;
        private GameContent content;
        private ItemDefinition saddle;
        private VitalsProfile profile;
        private InputActionAsset actions;
        private Keyboard keyboard;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;

        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private PlayerSwimController swim;
        private CharacterController controller;
        private Transform view;
        private PlayerInteractor interactor;
        private PlayerInputReader reader;
        private MantaCreature manta;
        private Transform seat;
        private WaypointRoute route;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "P03 uses normal game time.");

            arena = new GameObject("Manta test arena");
            definition = ScriptableObject.CreateInstance<CreatureDefinition>();
            definition.requiredMountItemId = SaddleId;
            definition.arriveDistance = 0.25f;
            saddle = ScriptableObject.CreateInstance<ItemDefinition>();
            saddle.id = SaddleId;
            saddle.kind = ItemKind.Equipment;
            saddle.mountSpeed = 6f;
            content = ScriptableObject.CreateInstance<GameContent>();
            content.items = new[] { saddle };
            profile = ScriptableObject.CreateInstance<VitalsProfile>();

            var sourceActions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(sourceActions, Is.Not.Null, ActionsPath);
            actions = Object.Instantiate(sourceActions);
            inputSettings.Apply();
            keyboard = InputSystem.AddDevice<Keyboard>();
            actions.devices = new InputDevice[] { keyboard };

            var diver = new GameObject("Test diver");
            diver.SetActive(false);
            diver.transform.SetParent(arena.transform, false);
            diver.transform.position = MantaStart + Approach;
            controller = diver.AddComponent<CharacterController>();
            controller.height = 2f;
            controller.radius = 0.5f;
            swim = diver.AddComponent<PlayerSwimController>();
            var look = diver.AddComponent<FirstPersonLook>();
            view = new GameObject("View pivot").transform;
            view.SetParent(diver.transform, false);
            vitals = diver.AddComponent<PlayerVitals>();
            var checkpoint = new GameObject("Test checkpoint").transform;
            checkpoint.SetParent(arena.transform, false);
            checkpoint.position = MantaStart + Vector3.back * 10f;
            inventory = diver.AddComponent<PlayerInventory>();
            interactor = diver.AddComponent<PlayerInteractor>();
            reader = diver.AddComponent<PlayerInputReader>();

            using (var serialized = new SerializedObject(look))
            {
                serialized.FindProperty("cameraPivot").objectReferenceValue = view;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            using (var serialized = new SerializedObject(vitals))
            {
                serialized.FindProperty("profile").objectReferenceValue = profile;
                serialized.FindProperty("initialCheckpoint").objectReferenceValue = checkpoint;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            using (var serialized = new SerializedObject(interactor))
            {
                serialized.FindProperty("view").objectReferenceValue = view;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            using (var serialized = new SerializedObject(reader))
            {
                serialized.FindProperty("actions").objectReferenceValue = actions;
                serialized.FindProperty("swim").objectReferenceValue = swim;
                serialized.FindProperty("look").objectReferenceValue = look;
                serialized.FindProperty("interactor").objectReferenceValue = interactor;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            diver.SetActive(true);
            CreateManta();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            try
            {
                if (arena != null)
                    Object.Destroy(arena);
                yield return null;
            }
            finally
            {
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                foreach (Object asset in new Object[] { definition, saddle, content, profile, actions })
                    if (asset != null)
                        Object.Destroy(asset);
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisible;
                inputSettings.Restore();
            }
        }

        [UnityTest]
        public IEnumerator WildMantaVisitsWaypointsInOrderAndLoops()
        {
            PlaceDiver(vitals.CheckpointPosition);
            Vector3[] offsets = { Vector3.forward * 3f, new(3f, 1f, 3f), Vector3.right * 3f, new(-2f, 0f, -2f) };
            route.points = new Transform[offsets.Length];
            for (int i = 0; i < offsets.Length; i++)
            {
                var point = new GameObject($"Waypoint {i}").transform;
                point.SetParent(arena.transform, false);
                point.position = MantaStart + offsets[i];
                route.points[i] = point;
            }

            int next = 0;
            float deadline = Time.time + 15f;
            while (next <= route.points.Length && Time.time < deadline)
            {
                yield return null;
                for (int i = 0; i < route.points.Length; i++)
                {
                    if (Vector3.Distance(manta.transform.position, route.points[i].position) > definition.arriveDistance)
                        continue;
                    if (i == next % route.points.Length)
                        next++;
                    else
                        Assert.That(i, Is.EqualTo((next - 1) % route.points.Length),
                            $"Waypoint {i} reached while waiting for waypoint {next % route.points.Length}.");
                    break;
                }
            }

            Assert.That(next, Is.EqualTo(route.points.Length + 1));
            Assert.That(manta.State.IsBonded, Is.False);
        }

        [UnityTest]
        public IEnumerator FailedBondCanBeRetriedAfterTenSecondsWithoutInventoryLoss()
        {
            InventoryState state = inventory.State;
            int scrapStock = 3;
            Assert.That(state.Harvest("item.scrap", ref scrapStock, 1).Accepted, Is.EqualTo(3));
            Assert.That(state.Bank.TryAdd("item.fiber", 2), Is.EqualTo(2));
            state.Equipment.Add(SaddleId);

            OpenBonding();
            double failedAt = Time.timeAsDouble;
            manta.Bonding.Submit(0, false, failedAt);
            yield return null;

            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Failed));
            Assert.That(manta.State.IsBonded, Is.False);
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);
            AssertBondingStock();

            while (Time.timeAsDouble - failedAt < 9.5)
                yield return null;
            Assert.That(Time.timeAsDouble - failedAt, Is.LessThan(10.0), "Retry must be attempted inside the cooldown.");
            interactor.Interact();
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Failed));
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);

            while (Time.timeAsDouble - failedAt < 10.0)
                yield return null;
            yield return BondManta();
            AssertBondingStock();
        }

        [UnityTest]
        public IEnumerator MantaBondsOnlyAfterThreeDifferentTargets()
        {
            OpenBonding();
            Assert.That(manta.Bonding.Submit(0, true, Time.timeAsDouble), Is.True);
            Assert.That(manta.Bonding.Submit(0, true, Time.timeAsDouble), Is.False);
            Assert.That(manta.Bonding.Submit(0, true, Time.timeAsDouble), Is.False);
            yield return null;
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            Assert.That(manta.Bonding.Progress, Is.EqualTo(1));
            Assert.That(manta.State.IsBonded, Is.False);

            Assert.That(manta.Bonding.Submit(1, true, Time.timeAsDouble), Is.True);
            Assert.That(manta.Bonding.Submit(2, true, Time.timeAsDouble), Is.True);
            yield return null;
            Assert.That(manta.State.IsBonded, Is.True);
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator CampWorkbenchCannotOpenWhileMantaBondingOwnsControls()
        {
            Vector3 diverPosition = swim.transform.position;
            BoxCollider refill = CreateBox("Camp refill zone", diverPosition, Vector3.one * 2f);
            refill.isTrigger = true;
            refill.gameObject.AddComponent<RefillZone>();
            BoxCollider benchCollider = CreateBox("Camp workbench", diverPosition + Vector3.right * 2f,
                Vector3.one * 0.5f);
            var bench = benchCollider.gameObject.AddComponent<CampWorkbench>();
            content.recipes = System.Array.Empty<RecipeDefinition>();
            using var serializedBench = new SerializedObject(bench);
            serializedBench.FindProperty("content").objectReferenceValue = content;
            serializedBench.ApplyModifiedPropertiesWithoutUndo();
            Physics.SyncTransforms();
            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(interactor.IsInRange(benchCollider), Is.True);

            OpenBonding();
            bench.Interact(inventory);
            yield return null;
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            Assert.That(swim.enabled, Is.False);
            SubmitValidBondSteps();
            yield return null;
            Assert.That(manta.State.IsBonded, Is.True);
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);

            // The same workbench must be able to open now that bonding has released the controls.
            bench.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            Assert.That(swim.enabled, Is.False);
            bench.enabled = false;
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator BondsEquipsMountsAndDismountsOnFiveFreshMantas()
        {
            for (int attempt = 1; attempt <= 5; attempt++)
            {
                if (attempt > 1)
                {
                    Object.Destroy(manta.gameObject);
                    yield return null;
                    PlaceDiver(MantaStart + Approach);
                    CreateManta();
                }

                inventory.State.Equipment.Clear();
                yield return BondManta();
                interactor.Interact();
                Assert.That(manta.State.Equipped, Is.Empty, $"Attempt {attempt}: the diver has no saddle.");
                AssertDismounted(false);

                EquipSaddle();
                interactor.Interact();
                AssertMounted();
                interactor.Interact();
                AssertDismounted(true);
                Assert.That(manta.State.IsBonded, Is.True);
                Assert.That(manta.State.Equipped, Does.Contain(SaddleId));
            }
        }

        [UnityTest]
        public IEnumerator UnbondedUnsaddledAndDeadDiversCannotMount()
        {
            inventory.State.Equipment.Add(SaddleId);
            OpenBonding();
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(interactor.Override, Is.Null);
            SubmitValidBondSteps();
            yield return null;

            interactor.Interact();
            Assert.That(manta.State.Equipped, Does.Contain(SaddleId));
            AssertDismounted(false);

            KillDiver();
            interactor.Interact();
            AssertDismounted(false);
        }

        [UnityTest]
        public IEnumerator SeatObstructionPreventsMounting()
        {
            yield return BondManta();
            EquipSaddle();
            Vector3 start = swim.transform.position;
            BoxCollider blocker = CreateBox("Occupied seat", seat.position, Vector3.one * 0.5f);

            interactor.Interact();
            AssertDismounted(false);
            Assert.That(swim.transform.position, Is.EqualTo(start));

            blocker.enabled = false;
            interactor.Interact();
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator MountedAscentKeepsDiverCapsuleAndViewBelowCeiling()
        {
            BoxCollider ceiling = CreateBox("Low ceiling", MantaStart + Vector3.up * 6f, new Vector3(10f, 0.25f, 10f));
            yield return BondAndMount();
            view.localPosition = Vector3.up * 0.75f;
            reader.enabled = false;
            float startY = swim.transform.position.y;
            float ceilingBottom = ceiling.bounds.min.y;

            swim.VerticalInput = 1f;
            float deadline = Time.time + 1.75f;
            do
            {
                yield return null;
                Assert.That(PlayerCapsuleTop(swim.transform.position), Is.LessThanOrEqualTo(ceilingBottom + PositionTolerance));
                Assert.That(view.position.y, Is.LessThan(ceilingBottom));
                Assert.That(vitals.Depth, Is.Positive);
            }
            while (Time.time < deadline);

            Assert.That(swim.transform.position.y - startY, Is.GreaterThan(1f));
            Assert.That(ceilingBottom - PlayerCapsuleTop(swim.transform.position), Is.LessThan(0.5f),
                "The rider must reach the ceiling clearance, then stop below it.");
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator DismountRejectsClearExitBeyondThinCeiling()
        {
            yield return BondAndMount();
            BlockSideAndRearDismountExits();
            BoxCollider ceiling = CreateBox("Thin dismount ceiling", seat.position + Vector3.up * 1.25f,
                new Vector3(2f, 0.25f, 2f));
            Vector3 destination = seat.position + Vector3.up * 2.5f;
            Physics.SyncTransforms();
            Assert.That(PlayerCapsuleTop(seat.position), Is.LessThan(ceiling.bounds.min.y));
            Assert.That(destination.y + controller.center.y - controller.height * 0.5f,
                Is.GreaterThan(ceiling.bounds.max.y), "The destination capsule is entirely beyond the ceiling.");
            Assert.That(PlayerCapsuleTop(destination), Is.LessThan(vitals.Vitals.Settings.waterSurfaceY));
            AssertDismountDestinationIsClear(destination);

            interactor.Interact();
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator DismountRejectsClearExitAboveWaterSurface()
        {
            manta.transform.position += Vector3.up * 6f;
            PlaceDiver(manta.transform.position + Approach);
            yield return BondAndMount();
            BlockSideAndRearDismountExits();
            float surfaceY = vitals.Vitals.Settings.waterSurfaceY;
            Vector3 destination = seat.position + Vector3.up * 2.5f;
            Assert.That(PlayerCapsuleTop(seat.position), Is.LessThan(surfaceY));
            Assert.That(destination.y, Is.GreaterThan(surfaceY));
            AssertDismountDestinationIsClear(destination);

            interactor.Interact();
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator DismountWithAllExitsBlockedKeepsTheDiverInTheSeat()
        {
            yield return BondAndMount();
            BlockDismountExits(arena.transform);
            interactor.Interact();
            AssertMounted();
            yield return null;
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator DismountRejectsExitsOccupiedBySolidMantaColliders()
        {
            yield return BondAndMount();
            BlockDismountExits(manta.transform);
            interactor.Interact();
            Assert.That(manta.IsMounted, Is.True, "A solid collider on the mount also blocks a dismount exit.");
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator SteadyForwardTravelMeetsSwimAndMountSpeeds()
        {
            reader.enabled = false;
            PlaceDiver(MantaStart + Vector3.left * 20f);
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(1.25f);
            yield return AssertSpeed(swim.transform, 3f);

            swim.enabled = false;
            PlaceDiver(MantaStart + Approach);
            swim.enabled = true;
            reader.enabled = true;
            yield return BondAndMount();
            reader.enabled = false;
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(1.25f);
            yield return AssertSpeed(manta.transform, 6f);
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator SprintInputOnMantaConsumesFiveOxygenOverFiveSeconds()
        {
            yield return BondAndMount();
            reader.enabled = false;
            swim.MoveInput = Vector2.up;
            swim.SprintInput = true;
            yield return null;
            Assert.That(swim.IsSprinting, Is.True, "The movement and sprint inputs must both be present.");
            Assert.That(vitals.IsRefilling, Is.False);

            double start = Time.timeAsDouble;
            float oxygen = vitals.Vitals.Oxygen;
            while (Time.timeAsDouble - start < 5.0)
                yield return null;

            double usedOverFiveSeconds = (oxygen - vitals.Vitals.Oxygen) * 5.0 / (Time.timeAsDouble - start);
            Assert.That(usedOverFiveSeconds, Is.EqualTo(5.0).Within(0.3));
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator MountedDeathReleasesSeatAndRespawnsDiverWhoCanSwimAndRideAgain()
        {
            yield return BondAndMount();
            Vector3 checkpoint = vitals.CheckpointPosition;
            int deaths = 0;
            int respawns = 0;
            vitals.Died += () => deaths++;
            vitals.Respawned += () => respawns++;

            KillDiver();
            yield return null;

            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(respawns, Is.EqualTo(1));
            Assert.That(vitals.Vitals.IsDead, Is.False);
            AssertDismounted(true);
            Assert.That(Vector3.Distance(swim.transform.position, checkpoint), Is.LessThan(PositionTolerance));
            Assert.That(manta.State.IsBonded, Is.True);
            Assert.That(manta.State.Equipped, Does.Contain(SaddleId));

            reader.enabled = false;
            swim.MoveInput = Vector2.up;
            yield return new WaitForSeconds(0.4f);
            Assert.That(swim.transform.position.z - checkpoint.z, Is.GreaterThan(0.1f));

            swim.MoveInput = Vector2.zero;
            PlaceDiver(manta.transform.position + Approach);
            interactor.Interact();
            AssertMounted();
        }

        [UnityTest]
        public IEnumerator MountedDescentCarriesDiverAndTriggersPressureBelowSafeDepth()
        {
            manta.transform.position += Vector3.down * 18f;
            PlaceDiver(manta.transform.position + Approach);
            yield return BondAndMount();
            reader.enabled = false;
            yield return null;

            float startingDepth = vitals.Depth;
            Assert.That(vitals.Vitals.IsOverSafeDepth, Is.False);
            int warnings = 0;
            vitals.VitalsChanged += events =>
            {
                if ((events & VitalsEvents.PressureWarningStarted) != 0)
                    warnings++;
            };

            swim.VerticalInput = -1f;
            yield return new WaitForSeconds(1.6f);
            AssertMounted();
            Assert.That(seat.position.y, Is.LessThan(-vitals.Vitals.SafeDepth));
            // Vitals.Update samples the rider before the seat position is copied in LateUpdate.
            float movingDepth = vitals.Vitals.Settings.waterSurfaceY - seat.position.y;
            Assert.That(vitals.Depth, Is.EqualTo(movingDepth).Within(manta.CurrentSpeed * Time.deltaTime + PositionTolerance));
            swim.VerticalInput = 0f;
            yield return new WaitForSeconds(1.4f);

            AssertMounted();
            Assert.That(vitals.Depth, Is.EqualTo(vitals.Vitals.Settings.waterSurfaceY - seat.position.y)
                .Within(PositionTolerance));
            Assert.That(vitals.Depth, Is.GreaterThan(startingDepth + 4f));
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(vitals.Vitals.IsOverSafeDepth, Is.True);
        }

        private void CreateManta()
        {
            var creature = new GameObject("Test manta");
            creature.SetActive(false);
            creature.transform.SetParent(arena.transform, false);
            creature.transform.position = MantaStart;
            var body = creature.AddComponent<CharacterController>();
            body.radius = 1f;
            body.height = 4.2f;
            body.center = Vector3.up * 1.1f;
            body.stepOffset = 0f;
            route = creature.AddComponent<WaypointRoute>();
            seat = new GameObject("Seat").transform;
            seat.SetParent(creature.transform, false);
            seat.localPosition = Vector3.up * 2f;
            manta = creature.AddComponent<MantaCreature>();
            using var serialized = new SerializedObject(manta);
            serialized.FindProperty("creatureId").stringValue = "creature.manta.test";
            serialized.FindProperty("definition").objectReferenceValue = definition;
            serialized.FindProperty("content").objectReferenceValue = content;
            serialized.FindProperty("route").objectReferenceValue = route;
            serialized.FindProperty("seat").objectReferenceValue = seat;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            creature.SetActive(true);
            Physics.SyncTransforms();
        }

        private void PlaceDiver(Vector3 position)
        {
            controller.enabled = false;
            controller.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private void BlockDismountExits(Transform sideBlockerParent)
        {
            var directions = new[] { Vector3.up, Vector3.left, Vector3.right, Vector3.back };
            foreach (Vector3 direction in directions)
            {
                var obstacle = new GameObject("Blocked dismount point");
                obstacle.transform.SetParent(direction == Vector3.up ? arena.transform : sideBlockerParent, false);
                obstacle.transform.position = seat.position + direction * 2.5f;
                obstacle.AddComponent<BoxCollider>().size = Vector3.one * 1.5f;
            }
        }

        private void BlockSideAndRearDismountExits()
        {
            CreateBox("Left dismount wall", seat.position + Vector3.left * 2.5f, new Vector3(0.2f, 2.25f, 1.5f));
            CreateBox("Right dismount wall", seat.position + Vector3.right * 2.5f, new Vector3(0.2f, 2.25f, 1.5f));
            CreateBox("Rear dismount wall", seat.position + Vector3.back * 2.5f, new Vector3(1.5f, 2.25f, 0.2f));
        }

        private BoxCollider CreateBox(string name, Vector3 position, Vector3 size)
        {
            var box = new GameObject(name);
            box.transform.SetParent(arena.transform, false);
            box.transform.position = position;
            var collider = box.AddComponent<BoxCollider>();
            collider.size = size;
            return collider;
        }

        private float PlayerCapsuleTop(Vector3 rootPosition) =>
            rootPosition.y + controller.center.y + controller.height * 0.5f;

        private void AssertDismountDestinationIsClear(Vector3 position)
        {
            Physics.SyncTransforms();
            Vector3 center = position + controller.center;
            Vector3 axis = Vector3.up * (controller.height * 0.5f - controller.radius);
            Assert.That(Physics.CheckCapsule(center - axis, center + axis, controller.radius,
                Physics.AllLayers, QueryTriggerInteraction.Ignore), Is.False,
                "The destination itself must be clear so the test exercises the path or surface restriction.");
        }

        private void OpenBonding()
        {
            Random.State state = Random.state;
            try
            {
                Random.InitState(12345);
                interactor.Interact();
            }
            finally
            {
                Random.state = state;
            }
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.MantaBond));
            Assert.That(swim.enabled, Is.False);
        }

        private void SubmitValidBondSteps()
        {
            for (int step = 0; step < 3; step++)
                manta.Bonding.Submit(step, true, Time.timeAsDouble);
        }

        private IEnumerator BondManta()
        {
            OpenBonding();
            SubmitValidBondSteps();
            yield return null;
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Succeeded));
            Assert.That(manta.State.IsBonded, Is.True);
            Assert.That(manta.State.OwnerId, Is.EqualTo(inventory.GetEntityId().ToString()));
            Assert.That(reader.enabled && !reader.HasMenu && swim.enabled, Is.True);
        }

        private void EquipSaddle()
        {
            Assert.That(inventory.State.Equipment.Add(SaddleId), Is.True);
            interactor.Interact();
            Assert.That(manta.State.Equipped, Does.Contain(SaddleId));
            Assert.That(inventory.State.Equipment, Does.Contain(SaddleId));
            AssertDismounted(false);
        }

        private IEnumerator BondAndMount()
        {
            yield return BondManta();
            EquipSaddle();
            interactor.Interact();
            AssertMounted();
        }

        private void AssertMounted()
        {
            Assert.That(manta.IsMounted, Is.True);
            Assert.That(swim.enabled, Is.False);
            Assert.That(controller.enabled, Is.False);
            Assert.That(interactor.Override, Is.SameAs(manta));
            // The coroutine may resume before the LateUpdate that copies this frame's seat position.
            float tolerance = PositionTolerance + manta.CurrentSpeed * Time.deltaTime;
            Assert.That(Vector3.Distance(swim.transform.position, seat.position), Is.LessThanOrEqualTo(tolerance));
        }

        private void AssertDismounted(bool requireClearance)
        {
            Assert.That(manta.IsMounted, Is.False);
            Assert.That(swim.enabled && controller.enabled, Is.True);
            Assert.That(interactor.Override, Is.Null);
            if (!requireClearance)
                return;

            Physics.SyncTransforms();
            Vector3 center = controller.transform.TransformPoint(controller.center);
            Vector3 axis = controller.transform.up * (controller.height * 0.5f - controller.radius);
            foreach (Collider hit in Physics.OverlapCapsule(center - axis, center + axis, controller.radius,
                         Physics.AllLayers, QueryTriggerInteraction.Ignore))
                Assert.That(hit, Is.SameAs(controller), $"Diver overlaps {hit.name} after leaving the mount.");
        }

        private void AssertBondingStock()
        {
            InventoryState state = inventory.State;
            Assert.That(state.Bag.Total, Is.EqualTo(3));
            Assert.That(state.Bag.Count("item.scrap"), Is.EqualTo(3));
            Assert.That(state.Bank.Total, Is.EqualTo(2));
            Assert.That(state.Bank.Count("item.fiber"), Is.EqualTo(2));
            Assert.That(state.AtRisk["item.scrap"], Is.EqualTo(3));
            Assert.That(state.Equipment, Is.EquivalentTo(new[] { SaddleId }));
        }

        private void KillDiver()
        {
            vitals.Vitals.Tick(new VitalsInput { DeltaTime = 200f, Depth = vitals.Depth });
            Assert.That(vitals.Vitals.IsDead, Is.True);
        }

        private static IEnumerator AssertSpeed(Transform subject, float expected)
        {
            Vector3 start = subject.position;
            double startTime = Time.timeAsDouble;
            while (Time.timeAsDouble - startTime < 1.0)
                yield return null;

            double speed = Vector3.Dot(subject.position - start, Vector3.forward) / (Time.timeAsDouble - startTime);
            Assert.That(speed, Is.EqualTo(expected).Within(expected * 0.1f));
        }
    }
}
#endif
