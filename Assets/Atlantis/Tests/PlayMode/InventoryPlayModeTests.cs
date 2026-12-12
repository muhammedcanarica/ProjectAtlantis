#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using System.Reflection;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class InventoryPlayModeTests
    {
        private const string Scrap = "item.scrap";
        private const string Fiber = "item.fiber";
        private const string Crystal = "item.crystal";
        private const string DepthPlan = "plan.depth_module_1";
        private const string Saddle = "item.saddle";
        private const string Sonar = "item.shark_sonar";
        private const string BagExpansion = "item.bag_expansion";
        private const string DepthModule = "item.depth_module_1";
        private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

        private GameObject arena;
        private GameContent content;
        private InputActionAsset actions;
        private PlayerInventory inventory;
        private PlayerInteractor interactor;
        private PlayerInputReader reader;
        private PlayerVitals vitals;
        private PlayerSwimController swim;
        private CharacterController controller;
        private Transform view;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;
        private InventoryState State => inventory.State;
        private Vector3 Checkpoint => arena.transform.position;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            content = LoadAsset<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            VitalsProfile profile = LoadAsset<VitalsProfile>("Assets/Atlantis/Content/Data/StartingVitals.asset");
            actions = Object.Instantiate(LoadAsset<InputActionAsset>(
                "Assets/Atlantis/Player/Input/AtlantisControls.inputactions"));
            actions.devices = System.Array.Empty<InputDevice>();

            arena = new GameObject("Inventory test arena");
            arena.transform.position = new Vector3(2000f, -10f, 2000f);
            GameObject player = CreateObject("Test diver", Vector3.zero);
            controller = player.AddComponent<CharacterController>();
            swim = player.AddComponent<PlayerSwimController>();
            var look = player.AddComponent<FirstPersonLook>();
            view = new GameObject("Camera pivot").transform;
            view.SetParent(player.transform, false);
            view.localPosition = Vector3.up * 0.5f;
            SetField(look, "cameraPivot", view);

            vitals = player.AddComponent<PlayerVitals>();
            SetField(vitals, "profile", profile);
            inventory = player.AddComponent<PlayerInventory>();
            SetField(inventory, "content", content);
            interactor = player.AddComponent<PlayerInteractor>();
            SetField(interactor, "view", view);
            reader = player.AddComponent<PlayerInputReader>();
            SetField(reader, "actions", actions);
            SetField(reader, "swim", swim);
            SetField(reader, "look", look);
            SetField(reader, "interactor", interactor);
            player.SetActive(true);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            if (arena != null)
            {
                foreach (RecoveryBag bag in ArenaRecoveryBags())
                    Object.Destroy(bag.gameObject);
                Object.Destroy(arena);
            }
            if (actions != null)
                Object.Destroy(actions);
            yield return null;
            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisibility;
        }

        [UnityTest]
        public IEnumerator InteractorChecksRangeAndWallAndIgnoresRefillTrigger()
        {
            ResourceNode node = CreateNode(Crystal, 2, new Vector3(0f, 0.5f, 5f), requiredTier: 1);
            yield return null;
            Assert.That(interactor.Current, Is.Null, "The node is outside the interaction range.");
            interactor.Interact();
            Assert.That(Stock(node), Is.EqualTo(2));

            node.transform.position = Checkpoint + new Vector3(0f, 0.5f, 2.5f);
            GameObject wall = CreateBox("Wall", new Vector3(0f, 0.5f, 1.5f), Vector3.one);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(interactor.Current, Is.Null, "The solid wall occludes the node.");
            interactor.Interact();
            Assert.That(Stock(node), Is.EqualTo(2));

            wall.SetActive(false);
            // A trigger hit before the node must not occlude it. A second trigger is behind it.
            CreateRefillZone(new Vector3(0f, 0.5f, 1.5f), Vector3.one * 0.5f);
            CreateRefillZone(new Vector3(0f, 0.5f, 2.9f), Vector3.one * 0.3f);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(node));
            interactor.Interact();
            Assert.That(State.Bag.Count(Crystal), Is.EqualTo(2));
            Assert.That(Stock(node), Is.Zero);
            Assert.That(interactor.Current, Is.Null, "An exhausted node stops being selectable.");
        }

        [UnityTest]
        public IEnumerator FullBagLeavesNodeIntactAndPartialHarvestMovesOnlyFreeUnits()
        {
            ResourceNode node = CreateNode(Scrap, 3, new Vector3(0f, 0.5f, 2f));
            yield return null;
            Assert.That(State.Bag.Capacity, Is.EqualTo(12));
            Assert.That(State.ToolTier, Is.EqualTo(1));
            Assert.That(State.Bag.TryAdd(Fiber, 12), Is.EqualTo(12));

            interactor.Interact();
            Assert.That(interactor.Current, Is.SameAs(node));
            Assert.That(State.Bag.Count(Scrap), Is.Zero);
            Assert.That(State.AtRisk, Is.Empty);
            Assert.That(Stock(node), Is.EqualTo(3));

            Assert.That(State.Bag.Remove(Fiber, 2), Is.True);
            interactor.Interact();
            Assert.That(State.Bag.Total, Is.EqualTo(12));
            Assert.That(State.Bag.Count(Scrap), Is.EqualTo(2));
            Assert.That(State.AtRisk[Scrap], Is.EqualTo(2));
            Assert.That(Stock(node), Is.EqualTo(1));
            Assert.That(interactor.Current, Is.SameAs(node));
        }

        [UnityTest]
        public IEnumerator WorkbenchRequiresRangeAndCraftsEquipmentAndUpgradesWithPlan()
        {
            CampWorkbench bench = CreateWorkbench(new Vector3(0f, 0.5f, 2.5f));
            PlanPickup pickup = CreatePlan(new Vector3(0f, 0.5f, 2f));
            pickup.gameObject.SetActive(false);
            yield return null;

            Assert.That(State.Bank.TryAdd(Scrap, 11), Is.EqualTo(11));
            Assert.That(State.Bank.TryAdd(Crystal, 4), Is.EqualTo(4));
            Assert.That(State.Bank.TryAdd(Fiber, 2), Is.EqualTo(2));
            int scrapStock = 1;
            Assert.That(State.Harvest(Scrap, ref scrapStock, 1).Accepted, Is.EqualTo(1));
            Assert.That(vitals.IsRefilling, Is.False);
            Assert.That(interactor.Current, Is.SameAs(bench), "The workbench is in range outside the refill zone.");
            interactor.Interact();
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(swim.enabled, Is.True);
            Assert.That(State.Equipment, Is.Empty);
            Assert.That(State.Bag.Count(Scrap), Is.EqualTo(1));
            Assert.That(State.Bank.Total, Is.EqualTo(17));
            Assert.That(State.AtRisk[Scrap], Is.EqualTo(1));

            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            bench.transform.position = Checkpoint + new Vector3(0f, 0.5f, 5f);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(State.AtRisk, Is.Empty);
            bench.Interact(inventory);
            Assert.That(reader.HasMenu, Is.False, "Refilling does not bypass the workbench range.");
            Assert.That(swim.enabled, Is.True);
            Assert.That(State.Bank.Total, Is.EqualTo(17));

            bench.transform.position = Checkpoint + new Vector3(0f, 0.5f, 2.5f);
            Physics.SyncTransforms();
            interactor.Interact();
            Assert.That(interactor.Current, Is.SameAs(bench));
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            Assert.That(swim.enabled, Is.False);

            Assert.That(State.Bank.Remove(Fiber, 2), Is.True);
            Assert.That(CraftAt(Saddle), Is.EqualTo(CraftResult.InsufficientResources));
            Assert.That(State.Bag.Total, Is.EqualTo(1));
            Assert.That(State.Bank.Count(Scrap), Is.EqualTo(11));
            Assert.That(State.Bank.Count(Crystal), Is.EqualTo(4));
            Assert.That(State.AtRisk, Is.Empty);
            Assert.That(State.Equipment, Is.Empty);

            Assert.That(State.Bank.TryAdd(Fiber, 6), Is.EqualTo(6));
            Assert.That(CraftAt(Saddle), Is.EqualTo(CraftResult.Success));
            Assert.That(CraftAt(Sonar), Is.EqualTo(CraftResult.Success));
            Assert.That(CraftAt(BagExpansion), Is.EqualTo(CraftResult.Success));
            Assert.That(State.Bag.Capacity, Is.EqualTo(20));
            Assert.That(State.Bag.Total, Is.Zero);
            Assert.That(State.Bank.Count(Scrap), Is.EqualTo(5));
            Assert.That(State.Bank.Count(Crystal), Is.EqualTo(2));
            Assert.That(State.Bank.Count(Fiber), Is.Zero);

            Assert.That(CraftAt(DepthModule), Is.EqualTo(CraftResult.MissingPlan));
            Assert.That(State.Bank.Total, Is.EqualTo(7));
            Assert.That(State.Equipment, Is.EquivalentTo(new[] { Saddle, Sonar, BagExpansion }));
            Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(120f));
            Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(30f));

            MovePlayerTo(Checkpoint + Vector3.back * 4f);
            yield return null;
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(swim.enabled, Is.True);
            Assert.That(State.Bank.Total, Is.EqualTo(7));
            MovePlayerTo(Checkpoint);

            pickup.gameObject.SetActive(true);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            interactor.Interact();
            Assert.That(State.Plans, Is.EquivalentTo(new[] { DepthPlan }));
            Assert.That(pickup.gameObject.activeSelf, Is.False);
            interactor.Interact();
            Assert.That(CraftAt(DepthModule), Is.EqualTo(CraftResult.Success));
            Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(180f));
            Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(80f));
            Assert.That(State.Equipment, Is.EquivalentTo(new[] { Saddle, Sonar, BagExpansion, DepthModule }));
            Assert.That(State.Bank.Count(Scrap), Is.EqualTo(1));
            Assert.That(State.Bank.Total, Is.EqualTo(1));
            Assert.That(CraftAt(Saddle), Is.EqualTo(CraftResult.AlreadyOwned));
            Assert.That(State.Bank.Total, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ClosedWorkbenchDoesNotRestoreControlsAgainWhenDisabled()
        {
            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            CampWorkbench bench = CreateWorkbench(new Vector3(0f, 0.5f, 2f));
            yield return null;
            interactor.Interact();
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            Assert.That(swim.enabled, Is.False);

            MovePlayerTo(Checkpoint + Vector3.back * 4f);
            yield return null;
            Assert.That(reader.HasMenu, Is.False, "Leaving range closes the workbench.");
            Assert.That(swim.enabled, Is.True);

            // Another system suspends the controls after the workbench has already closed.
            reader.enabled = false;
            swim.enabled = false;
            bench.enabled = false;
            Assert.That(reader.enabled, Is.False, "Disabling an already closed workbench must not unlock input.");
            Assert.That(swim.enabled, Is.False, "Disabling an already closed workbench must not unlock swimming.");
        }

        [UnityTest]
        public IEnumerator LeavingRefillWhileInRangeClosesMenuAndLocksCursor()
        {
            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            CampWorkbench bench = CreateWorkbench(new Vector3(0f, 0.5f, 2f));
            yield return null;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = false;
            interactor.Interact();
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(Cursor.visible, Is.True);

            Vector3 outside = Checkpoint + Vector3.left * 2f;
            controller.transform.rotation = Quaternion.LookRotation(bench.transform.position - outside - view.localPosition);
            MovePlayerTo(outside);
            yield return null;
            Assert.That(vitals.IsRefilling, Is.False);
            Assert.That(interactor.Current, Is.SameAs(bench), "The workbench is still in range.");
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(swim.enabled, Is.True);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(Cursor.visible, Is.False);
            interactor.Interact();
            Assert.That(reader.HasMenu, Is.False, "The menu cannot reopen outside refill.");
        }

        [UnityTest]
        public IEnumerator DepthModuleRaisesEitherLimitWithoutDowngradingPurchasedEquipment()
        {
            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            CreateWorkbench(new Vector3(0f, 0.5f, 2f));
            yield return null;
            interactor.Interact();

            foreach (var (oxygen, depth, expectedOxygen) in new[] { (120f, 80f, 180f), (220f, 30f, 220f) })
            {
                inventory.RestoreInventory(new InventoryState(12));
                vitals.Vitals.ApplyDepthTier(oxygen, depth);
                State.AddPlan(DepthPlan);
                State.Bag.TryAdd(Scrap, 4);
                State.Bank.TryAdd(Crystal, 2);

                Assert.That(CraftAt(DepthModule), Is.EqualTo(CraftResult.Success), $"Before crafting: {oxygen} s, {depth} m");
                Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(expectedOxygen));
                Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(80f));
                Assert.That(State.Equipment, Does.Contain(DepthModule));
                Assert.That(State.Bag.Count(Scrap), Is.Zero);
                Assert.That(State.Bank.Count(Crystal), Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator InvalidBagUpgradeLeavesBagBankAndRiskUnchanged()
        {
            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            CreateWorkbench(new Vector3(0f, 0.5f, 2f));
            yield return null;
            interactor.Interact();
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));

            int stock = 2;
            Assert.That(State.Harvest(Scrap, ref stock, 1).Accepted, Is.EqualTo(2));
            Assert.That(State.Bank.TryAdd(Fiber, 4), Is.EqualTo(4));
            RecipeDefinition recipe = Object.Instantiate(content.recipes.Single(candidate => candidate.output.id == BagExpansion));
            try
            {
                recipe.bagCapacity = 8;
                Assert.That(InvokeCraftCommand(inventory, recipe), Is.Null);
                Assert.That(State.Bag.Capacity, Is.EqualTo(12));
                Assert.That(State.Bag.Total, Is.EqualTo(2));
                Assert.That(State.Bag.Count(Scrap), Is.EqualTo(2));
                Assert.That(State.Bank.Total, Is.EqualTo(4));
                Assert.That(State.Bank.Count(Fiber), Is.EqualTo(4));
                Assert.That(State.AtRisk[Scrap], Is.EqualTo(2));
                Assert.That(State.Equipment, Is.Empty);
            }
            finally
            {
                Object.Destroy(recipe);
            }
        }

        [UnityTest]
        public IEnumerator DeathWithWorkbenchOpenClosesMenuAndDropsRiskExactlyOnce()
        {
            CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            CampWorkbench bench = CreateWorkbench(new Vector3(0f, 0.5f, 2f));
            yield return null;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
            interactor.Interact();
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench));
            Assert.That(swim.enabled, Is.False);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));
            Assert.That(Cursor.visible, Is.True);
            Assert.That(State.Bank.TryAdd(Scrap, 1), Is.EqualTo(1));

            // Arrange a lethal frame outside refill before the workbench gets its next Update.
            Vector3 deathPosition = Checkpoint + Vector3.left * 2f;
            MovePlayerTo(deathPosition);
            int stock = 3;
            Assert.That(State.Harvest(Scrap, ref stock, 1).Accepted, Is.EqualTo(3));
            VitalsEvents events = vitals.Vitals.Tick(new VitalsInput { Depth = 10f, DeltaTime = 132f });
            Assert.That(events.HasFlag(VitalsEvents.Died), Is.True);
            bool readerEnabledAtRespawn = false;
            int respawns = 0;
            vitals.Respawned += () =>
            {
                readerEnabledAtRespawn = reader.enabled && !reader.HasMenu;
                respawns++;
            };
            yield return null;
            yield return null;

            Assert.That(respawns, Is.EqualTo(1));
            Assert.That(readerEnabledAtRespawn, Is.True, "The death event closes the menu before respawn.");
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(swim.enabled, Is.True);
            Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.Locked));
            Assert.That(Cursor.visible, Is.False);
            Assert.That(vitals.transform.position, Is.EqualTo(Checkpoint));
            Assert.That(State.Bag.Total, Is.Zero);
            Assert.That(State.AtRisk, Is.Empty);
            Assert.That(State.Bank.Count(Scrap), Is.EqualTo(1));
            RecoveryBag[] bags = ArenaRecoveryBags();
            Assert.That(bags, Has.Length.EqualTo(1));
            Assert.That(bags[0].transform.position, Is.EqualTo(deathPosition));
            Assert.That(stock + State.Bag.Count(Scrap) + State.Bank.Count(Scrap) +
                GetField<ResourceStore>(bags[0], "resources").Count(Scrap), Is.EqualTo(4));
            bench.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench), "The menu can be opened again after respawn.");
        }

        [UnityTest]
        public IEnumerator P07SuffocationDropsOnlyRiskyResourcesAndRecoversAtomicallyThreeTimes()
        {
            yield return AssertRecoveryAcrossThreeDeaths(pressure: false);
        }

        [UnityTest]
        public IEnumerator P07PressureDropsOnlyRiskyResourcesAndRecoversAtomicallyThreeTimes()
        {
            yield return AssertRecoveryAcrossThreeDeaths(pressure: true);
        }

        private IEnumerator AssertRecoveryAcrossThreeDeaths(bool pressure)
        {
            State.Equipment.Add(Saddle);
            State.AddPlan(DepthPlan);
            State.Bank.TryAdd(Crystal, 2);
            RefillZone refill = CreateRefillZone(Vector3.zero, Vector3.one * 2f);
            Vector3 failurePosition = Checkpoint + new Vector3(8f, pressure ? -25f : 0f, 0f);
            Vector3 expectedBagPosition = failurePosition;
            if (pressure)
            {
                RefillZone nearer = CreateRefillZone(Vector3.right * 8f, Vector3.one * 2f);
                var safePoint = new GameObject("Safe respawn point").transform;
                safePoint.SetParent(nearer.transform, false);
                safePoint.localPosition = Vector3.forward;
                SetField(nearer, "respawnPoint", safePoint);
                RefillZone unsafeZone = CreateRefillZone(Vector3.right * 20f, Vector3.one * 2f);
                var unsafePoint = new GameObject("Unsafe respawn point").transform;
                unsafePoint.SetParent(unsafeZone.transform, false);
                unsafePoint.position = failurePosition + Vector3.up;
                SetField(unsafeZone, "respawnPoint", unsafePoint);
                expectedBagPosition = nearer.RespawnPoint.position + Vector3.up * 1.25f;
            }
            var bagIds = new System.Collections.Generic.HashSet<string>();
            int respawns = 0;
            vitals.Respawned += () => respawns++;

            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(refill.RespawnPoint.position));

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                Assert.That(State.Bag.Total, Is.Zero);
                int bankScrap = State.Bank.Count(Scrap);
                int bankFiber = State.Bank.Count(Fiber);
                ResourceNode safeNode = CreateNode(Fiber, 9, new Vector3(0f, 0.5f, 2f));
                ResourceNode riskNode = CreateNode(Scrap, 3, failurePosition - Checkpoint + new Vector3(0f, 0.5f, 2f));
                ResourceNode extraNode = CreateNode(Fiber, 1, new Vector3(5f, 0.5f, 2f));
                yield return null;
                interactor.Interact();
                Assert.That(State.Bag.Count(Fiber), Is.EqualTo(9));
                Assert.That(State.AtRisk, Is.Empty);

                MovePlayerTo(failurePosition);
                yield return null;
                Assert.That(vitals.IsRefilling, Is.False);
                interactor.Interact();
                Assert.That(State.AtRisk[Scrap], Is.EqualTo(3));

                float depth = vitals.Depth;
                Assert.That(vitals.Vitals.IsDead, Is.False);
                VitalsEvents events = vitals.Vitals.Tick(new VitalsInput { Depth = depth, DeltaTime = pressure ? 26f : 132f });
                Assert.That(events.HasFlag(VitalsEvents.Died), Is.True);
                if (pressure)
                {
                    Assert.That(vitals.Vitals.Oxygen, Is.Positive);
                    Assert.That(vitals.Vitals.IsTakingPressureDamage, Is.True);
                }
                else
                {
                    Assert.That(vitals.Vitals.Oxygen, Is.Zero);
                }
                yield return null;

                Assert.That(respawns, Is.EqualTo(attempt));
                Assert.That(vitals.transform.position, Is.EqualTo(Checkpoint));
                Assert.That(State.Bag.Count(Fiber), Is.EqualTo(9));
                Assert.That(State.Bag.Count(Scrap), Is.Zero);
                Assert.That(State.AtRisk, Is.Empty);
                Assert.That(State.Bank.Count(Scrap), Is.EqualTo(bankScrap));
                Assert.That(State.Bank.Count(Fiber), Is.EqualTo(bankFiber));
                Assert.That(State.Bank.Count(Crystal), Is.EqualTo(2));
                Assert.That(State.Equipment, Is.EquivalentTo(new[] { Saddle }));
                Assert.That(State.Plans, Is.EquivalentTo(new[] { DepthPlan }));
                RecoveryBag[] bags = ArenaRecoveryBags();
                Assert.That(bags, Has.Length.EqualTo(1));
                RecoveryBag bag = bags[0];
                Assert.That(bag.transform.position, Is.EqualTo(expectedBagPosition));
                Assert.That(string.IsNullOrWhiteSpace(bag.Id), Is.False);
                Assert.That(bagIds.Add(bag.Id), Is.True);

                ResourceStore dropped = GetField<ResourceStore>(bag, "resources");
                Assert.That(dropped.Total, Is.EqualTo(3));
                Assert.That(dropped.Count(Scrap), Is.EqualTo(3));

                MovePlayerTo(Checkpoint + Vector3.right * 5f);
                yield return null;
                interactor.Interact();
                Assert.That(State.Bag.Total, Is.EqualTo(10));
                Assert.That(State.AtRisk[Fiber], Is.EqualTo(1));

                controller.transform.rotation = Quaternion.LookRotation(Vector3.right);
                MovePlayerTo(bag.transform.position - Vector3.right * 2f - view.localPosition);
                yield return null;
                Assert.That(vitals.IsRefilling, Is.False);
                Assert.That(interactor.Current, Is.SameAs(bag));
                interactor.Interact();
                Assert.That(State.Bag.Total, Is.EqualTo(12));
                Assert.That(State.AtRisk[Scrap], Is.EqualTo(2));
                Assert.That(dropped.Count(Scrap), Is.EqualTo(1));
                Assert.That(bag.isActiveAndEnabled, Is.True);
                interactor.Interact();
                Assert.That(dropped.Count(Scrap), Is.EqualTo(1));

                Assert.That(State.DepositAllToBank(), Is.EqualTo(12));
                interactor.Interact();
                Assert.That(State.Bag.Count(Scrap), Is.EqualTo(1));
                Assert.That(State.AtRisk[Scrap], Is.EqualTo(1));
                Assert.That(dropped.Total, Is.Zero);
                Assert.That(bag.gameObject.activeSelf, Is.False);
                yield return null;
                Assert.That(ArenaRecoveryBags(), Is.Empty);

                controller.transform.rotation = Quaternion.identity;
                MovePlayerTo(Checkpoint);
                yield return null;
                Assert.That(vitals.IsRefilling, Is.True);
                Assert.That(State.AtRisk, Is.Empty);
                Assert.That(State.Bag.Count(Scrap), Is.EqualTo(1));
                Assert.That(State.DepositAllToBank(), Is.EqualTo(1));
                Assert.That(Stock(riskNode) + State.Bank.Count(Scrap) - bankScrap, Is.EqualTo(3));
                Assert.That(Stock(safeNode) + Stock(extraNode) + State.Bank.Count(Fiber) - bankFiber, Is.EqualTo(10));
            }
        }

        private GameObject CreateObject(string name, Vector3 localPosition)
        {
            var instance = new GameObject(name);
            instance.SetActive(false);
            instance.transform.SetParent(arena.transform, false);
            instance.transform.localPosition = localPosition;
            return instance;
        }

        private GameObject CreateBox(string name, Vector3 localPosition, Vector3 size)
        {
            GameObject instance = CreateObject(name, localPosition);
            instance.AddComponent<BoxCollider>().size = size;
            instance.SetActive(true);
            return instance;
        }

        private ResourceNode CreateNode(string itemId, int stock, Vector3 localPosition, int requiredTier = 0)
        {
            GameObject instance = CreateObject("Test node", localPosition);
            instance.AddComponent<BoxCollider>().size = Vector3.one * 0.5f;
            var node = instance.AddComponent<ResourceNode>();
            SetField(node, "item", content.FindItem(itemId));
            SetField(node, "stock", stock);
            SetField(node, "requiredToolTier", requiredTier);
            instance.SetActive(true);
            return node;
        }

        private RefillZone CreateRefillZone(Vector3 localPosition, Vector3 size)
        {
            GameObject instance = CreateBox("Refill zone", localPosition, size);
            instance.GetComponent<BoxCollider>().isTrigger = true;
            return instance.AddComponent<RefillZone>();
        }

        private CampWorkbench CreateWorkbench(Vector3 localPosition)
        {
            GameObject instance = CreateBox("Test workbench", localPosition, Vector3.one * 0.5f);
            var bench = instance.AddComponent<CampWorkbench>();
            SetField(bench, "content", content);
            return bench;
        }

        private PlanPickup CreatePlan(Vector3 localPosition)
        {
            GameObject instance = CreateBox("Depth module plan", localPosition, Vector3.one * 0.5f);
            var pickup = instance.AddComponent<PlanPickup>();
            SetField(pickup, "planId", DepthPlan);
            SetField(pickup, "displayName", content.FindItem(DepthPlan).displayName);
            return pickup;
        }

        private void MovePlayerTo(Vector3 position)
        {
            controller.enabled = false;
            controller.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private RecoveryBag[] ArenaRecoveryBags() =>
            Object.FindObjectsByType<RecoveryBag>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(bag => Vector3.Distance(bag.transform.position, Checkpoint) < 50f).ToArray();

        private static int Stock(ResourceNode node) => GetField<int>(node, "stock");

        private CraftResult? CraftAt(string outputId)
        {
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Workbench), "The workbench menu must be open.");
            RecipeDefinition recipe = content.recipes.Single(candidate => candidate.output.id == outputId);
            return InvokeCraftCommand(inventory, recipe);
        }

        // The IMGUI production button has no public command entry point.
        internal static CraftResult? InvokeCraftCommand(PlayerInventory playerInventory, RecipeDefinition recipe) =>
            (CraftResult?)typeof(PlayerInventory).GetMethod("TryCraft", PrivateInstance)
                .Invoke(playerInventory, new object[] { recipe });

        private static T LoadAsset<T>(string path) where T : Object
        {
            T asset = AssetDatabase.LoadAssetAtPath<T>(path);
            Assert.That(asset, Is.Not.Null, path);
            return asset;
        }

        private static T GetField<T>(object target, string name) =>
            (T)target.GetType().GetField(name, PrivateInstance).GetValue(target);

        private static void SetField(object target, string name, object value) =>
            target.GetType().GetField(name, PrivateInstance).SetValue(target, value);
    }
}
#endif
