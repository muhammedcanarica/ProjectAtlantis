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
    public sealed partial class CoralGardensPlayModeTests
    {
        private const string Prototype = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string Playground = "Assets/Atlantis/Scenes/Equipment_Playground.unity";
        private static readonly int[] FleetStressCounts = { 1, 5, 10, 25, 50 };
        private static readonly int[] GrowthCreatureSlots = { 0, 1 };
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
        private DiverEquipment Gear => vitals.GetComponent<DiverEquipment>();

        [UnityTest]
        public IEnumerator V2CoralGardensHidesLegacyContentAndPaysWhenSandIsDelivered()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            Assert.That(InScene<SalvageObject>().Any(), Is.True);
            AssertHidden<SalvageObject>();
            AssertHidden<SalvageSpawnPoint>();
            AssertHidden<BuriedSalvage>();
            AssertHidden<BuriedExcavationObject>();
            AssertHidden<LiftBalloonRack>();
            AssertHidden<SalvageDeliveryZone>();
            AssertHidden<CluePickup>();
            AssertHidden<TabletPickup>();
            AssertHidden<PlanPickup>();
            AssertHidden<CampWorkbench>();
            AssertHidden<ResourceNode>();
            AssertHidden<SedimentProcessingStation>();
            Assert.That(InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales)
                .gameObject.activeInHierarchy, Is.False);
            Assert.That(InScene<PointOfInterest>().Any(point => point.isActiveAndEnabled), Is.False);
            Assert.That(InScene<ExcavatedEntrance>().Any(entrance => entrance.gameObject.activeInHierarchy), Is.True);

            var dig = vitals.GetComponent<ExcavationTool>();
            var boat = InScene<BoatSedimentProcessor>().Single();
            var world = SalvageWorld.Find(scene);
            Assert.That(world.Economy.Balance, Is.Zero);
            Assert.That(world.Goals.Current, Is.EqualTo("dig"));
            var sand = dig.HomeSite.transform.position + new Vector3(3f, 0f, 4f);
            Assert.That(dig.HomeSite.Dig(sand, dig.ActiveTool).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(world.Goals.Current, Is.EqualTo("deliver"));
            long carried = dig.Stock.Grams;
            Assert.That(carried, Is.GreaterThanOrEqualTo(boat.Density));

            var deposit = InScene<SedimentDepositZone>().Single();
            yield return AimAt(deposit.GetComponent<Collider>(), deposit);
            yield return Tap(Key.E);
            // ATL-C01 pays the balance on delivery and retains only the fractional litre in raw storage.
            long earned = carried / boat.Density;
            Assert.That(world.Economy.Balance, Is.EqualTo(earned));
            Assert.That(inventory.LastMessage, Does.Contain($"+{earned}"));
            Assert.That(world.Goals.Current, Is.EqualTo("upgrade_crab"));
            Assert.That(dig.Stock.Grams, Is.Zero);
            Assert.That(boat.State.RawGrams, Is.EqualTo(carried % boat.Density));
            yield return Tap(Key.E);
            Assert.That(world.Economy.Balance, Is.EqualTo(earned));

            Saves.SaveOnExit();
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(SalvageWorld.Find(scene).Economy.Balance, Is.EqualTo(earned));
            Assert.That(InScene<BoatSedimentProcessor>().Single().State.RawGrams, Is.EqualTo(carried % boat.Density));

            void AssertHidden<T>() where T : Component =>
                Assert.That(InScene<T>().Any(component => component.gameObject.activeInHierarchy), Is.False, typeof(T).Name);
        }

        [UnityTest]
        public IEnumerator V2AssignedCrabResumesDeliveryAfterReloadAndReturnsToDigAgain()
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var dig = vitals.GetComponent<ExcavationTool>();
            var commands = dig.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var growth = inventory.Content.FindGrowth("creature.crab");
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.TryGetDeliveryPoint(out Vector3 shell), Is.True);
            Assert.That(shell.y, Is.LessThan(-2f));

            economy.CreditIncome(growth.fleetPrice * 2L);
            string first = FleetCreature.MakeId(growth.id, 2), second = FleetCreature.MakeId(growth.id, 3);
            Assert.That(commands.TryBuyExtra(growth, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.TryBuyExtra(growth, 3), Is.EqualTo(EconomyResult.Success));
            Vector3 centre = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, centre);
            boat.gameObject.SetActive(false);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 6f, out string area), Is.True);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 6f, out _), Is.False);
            Assert.That(commands.TryAssignArea(first, area, out string message), Is.True, message);
            Assert.That(commands.TryAssignArea(second, area, out message), Is.True, message);
            var actor = commands.Get(first);
            var other = commands.Get(second);
            const long testCapacity = 4_750;
            actor.Stock.CapacityGrams = testCapacity;

            yield return FleetWait(() => actor.ClaimedCell >= 0 && other.ClaimedCell >= 0, 5d, "two simultaneous cell claims");
            Assert.That(actor.ClaimedCell, Is.Not.EqualTo(other.ClaimedCell));
            Assert.That(commands.TryCancelArea(second), Is.True);
            Assert.That(other.ClaimedCell, Is.EqualTo(-1));
            Assert.That(other.AreaId, Is.Null);
            actor.enabled = false;
            Assert.That(actor.ClaimedCell, Is.EqualTo(-1));
            Assert.That(actor.AreaId, Is.EqualTo(area));
            actor.enabled = true;
            yield return FleetWait(() => actor.ClaimedCell >= 0, 5d, "re-enabled creature claims again");

            yield return FleetWait(() => actor.State == CompanionState.Waiting && actor.Reason == "Teslim kabuğu hazır değil",
                35d, "waiting for the unavailable shell");
            Assert.That(actor.ClaimedCell, Is.EqualTo(-1));
            boat.gameObject.SetActive(true);
            yield return FleetWait(() => actor.State == CompanionState.GoingToDelivery, 5d, "retry and outbound burrow");
            long firstLoad = actor.Stock.Grams;
            Assert.That(firstLoad, Is.GreaterThanOrEqualTo(boat.Density));
            Assert.That(actor.IsBurrowing, Is.True);
            for (int i = 0; i < 10; i++)
                yield return null;
            Assert.That(actor.State, Is.EqualTo(CompanionState.GoingToDelivery));
            var outboundPosition = actor.transform.position;
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            site = RequireLargeDig();
            dig = vitals.GetComponent<ExcavationTool>();
            commands = dig.Companions;
            actor = commands.Get(first);
            boat = InScene<BoatSedimentProcessor>().Single();
            economy = SalvageWorld.Find(scene).Economy;
            var restoredArea = commands.CaptureFleet().areas.Single();
            Assert.That(restoredArea.id, Is.EqualTo(area));
            Assert.That(restoredArea.regionId, Is.EqualTo(site.RegionId));
            Assert.That((restoredArea.x, restoredArea.z, restoredArea.sizeX, restoredArea.sizeZ),
                Is.EqualTo((centre.x, centre.z, 6f, 6f)));
            Assert.That(actor, Is.Not.Null);
            Assert.That(actor.AreaId, Is.EqualTo(area));
            Assert.That(actor.State, Is.EqualTo(CompanionState.GoingToDelivery));
            Assert.That(actor.IsBurrowing, Is.True);
            Assert.That(actor.Stock.Grams, Is.EqualTo(firstLoad));
            Assert.That(Vector2.Distance(new Vector2(actor.transform.position.x, actor.transform.position.z),
                new Vector2(outboundPosition.x, outboundPosition.z)), Is.LessThan(2f));
            actor.Stock.CapacityGrams = testCapacity;
            FreezeForEquipment();

            boat.enabled = false;
            yield return FleetWait(() => actor.State == CompanionState.Waiting && actor.Reason == "Teslim kabuğu hazır değil",
                50d, "shell unavailable when the creature arrived");
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(actor.Stock.Grams, Is.EqualTo(firstLoad));
            boat.enabled = true;
            yield return FleetWait(() => actor.State == CompanionState.ReturningToArea, 50d, "delivery and return");
            Assert.That(economy.Balance, Is.EqualTo(firstLoad / boat.Density * boat.PricePerLitre));
            Assert.That(boat.State.RawGrams, Is.EqualTo(firstLoad % boat.Density));
            Assert.That(actor.Stock.DepositedGrams, Is.Zero);
            AssertFleetMass(dig, boat, economy);

            yield return FleetWait(() => actor.Stock.Grams > 0 && site.Contains(actor.transform.position), 55d,
                "return to Large Dig and new excavation");
            Assert.That(commands.TryCancelArea(first), Is.True);
            Assert.That(actor.ClaimedCell, Is.EqualTo(-1));
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            long carried = actor.Stock.Grams;
            for (int i = 0; i < 20; i++)
                yield return null;
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried));
            AssertFleetMass(dig, boat, economy);
        }

        private static readonly bool[] MissingFleetSiteCases = { true, false };

        [UnityTest]
        public IEnumerator FleetSuspensionPreservesAssignmentsAndStock(
            [ValueSource(nameof(MissingFleetSiteCases))] bool missingSite)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = vitals.GetComponent<ExcavationTool>().Companions;
            var growth = inventory.Content.FindGrowth("creature.crab");
            SalvageWorld.Find(scene).Economy.CreditIncome(growth.fleetPrice);
            string id = FleetCreature.MakeId(growth.id, 2);
            Assert.That(commands.TryBuyExtra(growth, 2), Is.EqualTo(EconomyResult.Success));
            var centre = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 6f, out string area), Is.True);
            Assert.That(commands.TryAssignArea(id, area, out var message), Is.True, message);
            var actor = commands.Get(id);
            LoadFleetSand(site, actor, 8f, 51f, 2_750);
            long grams = actor.Stock.Grams;
            Saves.SaveOnExit();

            GameplayRules.LegacySystems = !missingSite;
            yield return Load(Prototype, missingSite ? DisableLargeDig : null);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            commands = vitals.GetComponent<ExcavationTool>().Companions;
            actor = commands.Get(id);
            for (int frame = 0; frame < 30; frame++)
                yield return null;
            Assert.That(actor.AreaId, Is.EqualTo(area));
            Assert.That(actor.ClaimedCell, Is.EqualTo(-1));
            Assert.That(actor.Stock.Grams, Is.EqualTo(grams));
            Assert.That(commands.CaptureFleet().areas.Single().number, Is.EqualTo(1));
            Saves.SaveOnExit();

            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            commands = vitals.GetComponent<ExcavationTool>().Companions;
            actor = commands.Get(id);
            Assert.That(actor.AreaId, Is.EqualTo(area));
            yield return FleetWait(() => actor.ClaimedCell >= 0, 5d, "reactivated assignment");
            site = RequireLargeDig();
            Assert.That(commands.TryCreateArea(site, centre + Vector3.right * 8f, Vector2.one * 6f, out var next), Is.True);
            Assert.That(next, Is.EqualTo("area.2"));

            static void DisableLargeDig(Scene loaded)
            {
                var large = loaded.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ExcavationSite>(true))
                    .Single(candidate => candidate.IsLargeDig);
                large.gameObject.SetActive(false);
            }
        }

        [UnityTest]
        public IEnumerator DestroyedFleetActorReleasesItsClaimAndPreservesCarriedSand()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = vitals.GetComponent<ExcavationTool>().Companions;
            var growth = inventory.Content.FindGrowth("creature.crab");
            SalvageWorld.Find(scene).Economy.CreditIncome(growth.fleetPrice);
            Assert.That(commands.TryBuyExtra(growth, 2), Is.EqualTo(EconomyResult.Success));
            string id = FleetCreature.MakeId(growth.id, 2);
            var centre = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 6f, out string area), Is.True);
            Assert.That(commands.TryAssignArea(id, area, out var message), Is.True, message);
            var actor = commands.Get(id);
            yield return FleetWait(() => actor.ClaimedCell >= 0, 5d, "initial cell claim");
            int claim = actor.ClaimedCell;
            LoadFleetSand(site, actor, 8f, 51f, 2_750);
            long grams = actor.Stock.Grams;
            UnityEngine.Object.Destroy(actor.gameObject);
            yield return null;

            Assert.That(commands.Get(id), Is.Null);
            Assert.That(commands.CaptureFleet().creatures.Single(saved => saved.id == id).state,
                Is.EqualTo((int)CompanionState.Held));
            Assert.That(commands.CaptureSediment().Single(saved => saved.creatureId == id).grams, Is.EqualTo(grams));
            Assert.That(commands.TryDeploy(id, out message), Is.True, message);
            actor = commands.Get(id);
            Assert.That(actor.Stock.Grams, Is.EqualTo(grams));
            Assert.That(commands.TryAssignArea(id, area, out message), Is.True, message);
            yield return FleetWait(() => actor.ClaimedCell >= 0, 5d, "renewed cell claim");
            Assert.That(actor.ClaimedCell, Is.EqualTo(claim));
        }

        [UnityTest]
        public IEnumerator V2FleetDeliveryThrottleWritesOneTrailingSnapshotAndReloadsItsLedger()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var dig = vitals.GetComponent<ExcavationTool>();
            var commands = dig.Companions;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var growth = inventory.Content.FindGrowth("creature.crab");
            var economy = SalvageWorld.Find(scene).Economy;
            var centre = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            PlaceForFleet(site, centre);
            economy.CreditIncome(3L * growth.fleetPrice);
            var actors = new CreatureCompanion[3];
            for (int i = 0; i < actors.Length; i++)
            {
                int number = i + 2;
                string id = FleetCreature.MakeId(growth.id, number);
                Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
                Assert.That(commands.TryDeploy(id, out string message), Is.True, message);
                Assert.That(commands.TryOrder(id, CompanionOrder.Wait, out message), Is.True, message);
                actors[i] = commands.Get(id);
                LoadFleetSand(site, actors[i], 8f + 2f * i, 51f, 2_750 + i * 400);
            }
            yield return null;

            // Use the processor entry point directly so two deliveries share exactly the same save window.
            var deliver = typeof(BoatSedimentProcessor).GetMethod("DeliverCompanion", PrivateInstance);
            Assert.That(deliver, Is.Not.Null);
            long total = actors.Sum(actor => actor.Stock.Grams);
            long baseline = Saves.SaveSequence;
            Deliver(actors[0]);
            yield return WaitForAutomaticSave(baseline);
            long first = Saves.SaveSequence;

            Deliver(actors[1]);
            Deliver(actors[2]);
            yield return null;
            Assert.That(Saves.SaveSequence, Is.EqualTo(first), "Deliveries inside the window must be coalesced.");
            yield return WaitForAutomaticSave(first);
            Assert.That(Saves.SaveSequence, Is.EqualTo(first + 1));

            var snapshot = SaveData.ParseJson(File.ReadAllText(Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile)));
            Assert.That(snapshot.economy.balance, Is.EqualTo(total / boat.Density * boat.PricePerLitre));
            Assert.That(snapshot.playerStates[0].sediment.depositedGrams, Is.EqualTo(total - total % boat.Density));
            Assert.That(snapshot.playerStates[0].companionSediment ?? Array.Empty<CompanionSedimentSaveData>(), Is.Empty);
            Assert.That(snapshot.sedimentProcessing?.regions?.Sum(region => region.rawGrams) ?? 0,
                Is.EqualTo(total % boat.Density));

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            dig = vitals.GetComponent<ExcavationTool>();
            boat = InScene<BoatSedimentProcessor>().Single();
            economy = SalvageWorld.Find(scene).Economy;
            Assert.That(boat.State.RawGrams, Is.EqualTo(total % boat.Density));
            Assert.That(economy.Balance, Is.EqualTo(snapshot.economy.balance));
            Assert.That(dig.Stock.DepositedGrams, Is.EqualTo(snapshot.playerStates[0].sediment.depositedGrams));
            Assert.That(dig.Companions.CaptureSediment(), Is.Null);
            AssertFleetMass(dig, boat, economy);

            void Deliver(CreatureCompanion actor)
            {
                long grams = actor.Stock.Grams;
                Assert.That((long)deliver.Invoke(boat, new object[] { actor.Stock }), Is.EqualTo(grams));
                Assert.That(actor.Stock.Grams, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator OpenFleetOfferBecomesPurchasableWhenTheBalanceIncreases()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var crab = inventory.Content.FindGrowth("creature.crab");
            var economy = SalvageWorld.Find(scene).Economy;
            economy.CreditIncome(crab.fleetPrice - 1);
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            shop.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Terminal));
            Assert.That(FleetOfferAction(), Is.Null);
            economy.CreditIncome(1);
            yield return null;
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Terminal));
            Assert.That(FleetOfferAction(), Is.Not.Null);

            var snail = inventory.Content.FindGrowth("creature.snail");
            var carry = inventory.Content.FindUpgrade(UpgradeStat.SedimentCarry);
            economy.CreditIncome(carry.At(2).price + snail.fleetPrice);
            yield return null;
            object[] rows = ShopRows();
            int carryIndex = Array.FindIndex(rows, row => ReadRow(row, "Id") as string == carry.id);
            Assert.That(carryIndex, Is.GreaterThanOrEqualTo(0));
            reader.SetMenuRows(rows.Length, carryIndex);
            Assert.That(economy.TryPurchase(snail.ownership.id, 2, snail.ownership.MaxLevel, 0), Is.EqualTo(EconomyResult.Success));
            // Submit before the open terminal has processed the pending refresh in Update.
            typeof(BoatTerminal).GetMethod("SelectRow", PrivateInstance).Invoke(shop, new object[] { carryIndex });
            Assert.That(economy.Level(carry.id), Is.EqualTo(2));
            Assert.That(vitals.GetComponent<ExcavationTool>().Companions.NextFleetNumber(snail), Is.EqualTo(2));
            Assert.That(reader.SelectedRow, Is.EqualTo(carryIndex + 1));
            Assert.That(ReadRow(ShopRows()[reader.SelectedRow], "Id"), Is.EqualTo(carry.id));

            object FleetOfferAction()
            {
                object offer = ShopRows().Single(row => Equals(ReadRow(row, "Title"), $"Yeni {crab.displayName}"));
                return ReadRow(offer, "Action");
            }

            object[] ShopRows() => ((IEnumerable)typeof(BoatTerminal).GetField("rows", PrivateInstance).GetValue(shop))
                .Cast<object>().ToArray();
            static object ReadRow(object row, string property) => row.GetType().GetProperty(property).GetValue(row);
        }

        [UnityTest]
        public IEnumerator FleetGamepadCanPlaceResizeAssignAndRecallInBulk()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var pad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { pad };
            try
            {
                var site = RequireLargeDig();
                PlaceForFleet(site, site.transform.position + new Vector3(9.0625f, 0f, 48.5625f));
                var commands = vitals.GetComponent<ExcavationTool>().Companions;
                var growth = inventory.Content.FindGrowth("creature.crab");
                var economy = SalvageWorld.Find(scene).Economy;
                var snail = inventory.Content.FindGrowth("creature.snail");
                Assert.That(economy.TryPurchase(snail.ownership.id, 2, snail.ownership.MaxLevel, 0), Is.EqualTo(EconomyResult.Success));
                economy.CreditIncome(2L * growth.fleetPrice);
                Assert.That(commands.TryBuyExtra(growth, 2), Is.EqualTo(EconomyResult.Success));
                Assert.That(commands.TryBuyExtra(growth, 3), Is.EqualTo(EconomyResult.Success));

                yield return OpenFleet();
                for (int i = 0; i < 6; i++)
                    yield return PressPad(GamepadButton.DpadDown);
                yield return PressPad(GamepadButton.South);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
                Assert.That(commands.IsPlacingArea, Is.True);
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.up });
                yield return null;
                yield return PressPad(GamepadButton.DpadUp);
                yield return PressPad(GamepadButton.DpadUp);
                var shrink = new GamepadState().WithButton(GamepadButton.DpadDown);
                InputSystem.QueueStateEvent(pad, shrink);
                yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.DpadDown)
                    .WithButton(GamepadButton.South));
                yield return null;
                InputSystem.QueueStateEvent(pad, shrink);
                yield return null;
                Assert.That(commands.IsPlacingArea, Is.False);
                Assert.That(reader.IsEquipmentWheelOpen, Is.False, "Placement Down must be released before the wheel can open.");
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                var area = commands.CaptureFleet().areas.Single();
                Assert.That(area.sizeX, Is.EqualTo(11f), "The stick moves the diver; only the D-pad resizes.");

                yield return OpenFleet();
                for (int i = 0; i < 5; i++)
                    yield return PressPad(GamepadButton.DpadUp);
                Assert.That(reader.SelectedRow, Is.EqualTo(8));
                yield return PressPad(GamepadButton.South);
                var first = commands.Get(FleetCreature.MakeId(growth.id, 2));
                var second = commands.Get(FleetCreature.MakeId(growth.id, 3));
                Assert.That(first.AreaId, Is.EqualTo(area.id));
                Assert.That(second.AreaId, Is.EqualTo(area.id));
                yield return PressPad(GamepadButton.DpadDown);
                yield return PressPad(GamepadButton.South);
                Assert.That(first.AreaId, Is.Null);
                Assert.That(second.AreaId, Is.Null);
                Assert.That(first.ClaimedCell, Is.EqualTo(-1));
                Assert.That(second.ClaimedCell, Is.EqualTo(-1));
            }
            finally
            {
                actions.devices = new InputDevice[] { keyboard, mouse };
                InputSystem.RemoveDevice(pad);
            }

            IEnumerator OpenFleet()
            {
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.LeftShoulder));
                yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.LeftShoulder)
                    .WithButton(GamepadButton.North));
                yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            }

            IEnumerator PressPad(GamepadButton button)
            {
                InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(button));
                yield return null;
                InputSystem.QueueStateEvent(pad, new GamepadState());
                yield return null;
            }
        }

        private static readonly CompanionState[] ManualDigSavePhases = { CompanionState.MovingToTarget, CompanionState.Digging };

        [UnityTest]
        public IEnumerator ManualDigResumesAtTheSavedTarget([ValueSource(nameof(ManualDigSavePhases))] CompanionState phase)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var commands = vitals.GetComponent<ExcavationTool>().Companions;
            var growth = inventory.Content.FindGrowth("creature.crab");
            SalvageWorld.Find(scene).Economy.CreditIncome(growth.fleetPrice);
            Assert.That(commands.TryBuyExtra(growth, 2), Is.EqualTo(EconomyResult.Success));
            string id = FleetCreature.MakeId(growth.id, 2);
            PlaceForFleet(site, site.transform.position + new Vector3(9.0625f, 0f, 48.5625f));
            Assert.That(commands.TryOrder(id, CompanionOrder.Dig, out var message), Is.True, message);
            var actor = commands.Get(id);
            yield return FleetWait(() => actor.State == phase, 15d, "manual dig phase before save");
            var order = commands.CaptureFleet().creatures.Single(entry => entry.id == id);
            Assert.That(order.digRegionId, Is.EqualTo(site.RegionId));
            Assert.That(order.digTarget, Is.Not.Null);
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            site = RequireLargeDig();
            commands = vitals.GetComponent<ExcavationTool>().Companions;
            actor = commands.Get(id);
            var resumed = commands.CaptureFleet().creatures.Single(entry => entry.id == id);
            Assert.That(resumed.digRegionId, Is.EqualTo(order.digRegionId));
            Assert.That(resumed.digTarget.x, Is.EqualTo(order.digTarget.x).Within(0.001f));
            Assert.That(resumed.digTarget.z, Is.EqualTo(order.digTarget.z).Within(0.001f));
            Assert.That(actor.State, Is.EqualTo(CompanionState.MovingToTarget).Or.EqualTo(CompanionState.Digging));
            long removed = site.State.RemovedGrams;
            yield return FleetWait(() => site.State.RemovedGrams > removed, 15d, "restored manual dig removes sand");
        }

        [UnityTest]
        public IEnumerator RideableCreatureRestoresOnSteepExcavationSupportAcrossTwoLoads()
        {
            GameplayRules.LegacySystems = false;
            ExcavationSite ramp = null;
            yield return Load(Prototype, AddSteepPatch);
            var growth = inventory.Content.FindGrowth("creature.crab");
            SalvageWorld.Find(scene).Economy.Restore(new EconomySaveData
            {
                upgrades = new[] { new UpgradeLevelSaveData { upgradeId = growth.id, level = CreatureGrowthDefinition.RideLevel } }
            });
            Assert.That(vitals.GetComponent<ExcavationTool>().Companions.CaptureFleet(), Is.Not.Null);
            var centre = ramp.transform.position + new Vector3(2.0625f, 0f, 2.0625f);
            Assert.That(ramp.TryGroundHeight(centre, out centre.y), Is.True);
            var hit = Physics.RaycastAll(centre + Vector3.up, Vector3.down, 2f)
                .Single(candidate => ExcavationSite.OwnerOf(candidate.collider) == ramp);
            Assert.That(hit.normal.y, Is.LessThan(0.67f), "The fixture must be too steep for ordinary walking.");

            Saves.SaveOnExit();
            string path = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
            var snapshot = SaveData.ParseJson(File.ReadAllText(path));
            var creature = snapshot.fleet.creatures.Single(entry => entry.id == growth.id);
            creature.state = (int)CompanionState.Ridden;
            creature.position = new SavePosition { x = centre.x, y = hit.point.y + 0.025f, z = centre.z };
            File.WriteAllText(path, JsonUtility.ToJson(snapshot));

            for (int reload = 0; reload < 2; reload++)
            {
                yield return Load(Prototype, AddSteepPatch);
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                var commands = vitals.GetComponent<ExcavationTool>().Companions;
                var actor = commands.Get(growth.id);
                Assert.That(actor, Is.Not.Null);
                Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting), $"reload {reload + 1}");
                Assert.That(commands.Mounted, Is.Null);
                Assert.That(Vector3.Distance(actor.transform.position, hit.point + Vector3.up * 0.025f), Is.LessThan(0.08f));
                Saves.SaveOnExit();
            }

            void AddSteepPatch(Scene loaded)
            {
                var roots = loaded.GetRootGameObjects();
                var home = roots.SelectMany(root => root.GetComponentsInChildren<ExcavationTool>()).Single().HomeSite;
                var terrain = roots.SelectMany(root => root.GetComponentsInChildren<Terrain>()).Single();
                var seabed = roots.SelectMany(root => root.GetComponentsInChildren<Seabed>()).Single();
                var origin = new Vector3(-70f, 0f, -42f);
                Assert.That(seabed.TryGetSeabedHeight(origin, out origin.y), Is.True);
                origin.y += 0.55f;
                var patchObject = new GameObject("Steep saved ride support");
                patchObject.SetActive(false);
                SceneManager.MoveGameObjectToScene(patchObject, loaded);
                patchObject.transform.position = origin;
                ramp = patchObject.AddComponent<ExcavationSite>();
                const int side = ExcavationGrid.ChunkCells + 1;
                var heights = Enumerable.Range(0, side * side).Select(i => i % side * 250).ToArray();
                ramp.Configure("excavation.test.steep-save", 1, 1, 1, 125, 1000, home.Stock.CapacityGrams,
                    null, heights, heights.Select(height => height - 1000).ToArray());
                ramp.ConfigureOcean(terrain, home.Profile, default, new Rect(origin.x, origin.z, 4f, 4f));
                patchObject.SetActive(true);
            }
        }

        [UnityTest]
        public IEnumerator V2FleetStressSharesNoCellsAndConservesPaidMass([ValueSource(nameof(FleetStressCounts))] int count)
        {
            GameplayRules.LegacySystems = false;
            Time.captureDeltaTime = 0.1f;
            yield return Load(Prototype);
            var site = RequireLargeDig();
            var dig = vitals.GetComponent<ExcavationTool>();
            var commands = dig.Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var growth = inventory.Content.FindGrowth("creature.crab");
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.TryGetDeliveryPoint(out Vector3 shell), Is.True);
            var grid = site.State.Grid;
            Vector3 centre = site.transform.position +
                new Vector3(grid.CellsX * 0.5f, 0f, grid.CellsZ * 0.5f) * grid.Spacing;
            PlaceForFleet(site, centre);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * commands.MaxDigAreaSize, out string area), Is.True);
            economy.CreditIncome(count * (long)growth.fleetPrice);
            var actors = new CreatureCompanion[count];
            for (int i = 0; i < count; i++)
            {
                int number = i + 2;
                string id = FleetCreature.MakeId(growth.id, number);
                Assert.That(commands.TryBuyExtra(growth, number), Is.EqualTo(EconomyResult.Success));
                Assert.That(commands.TryAssignArea(id, area, out string message), Is.True, message);
                actors[i] = commands.Get(id);
                // A small stock exercises the whole route during this fixed-duration stress sample.
                actors[i].Stock.CapacityGrams = 2_750;
            }
            Assert.That(economy.Balance, Is.Zero);
            var cells = new HashSet<int>();
            var timing = new List<double>();
            var previousStates = new CompanionState[actors.Length];
            var claimed = new bool[count];
            var returned = new bool[count];
            var deliveries = new int[count];
            var previousGrams = new long[count];
            int delivered = 0;
            int completed = 0;
            float distance = Vector2.Distance(new Vector2(centre.x, centre.z), new Vector2(shell.x, shell.z));
            double roundTrip = 2d * distance / growth.At(CreatureGrowthDefinition.CommandLevel).walkSpeed;
            double end = Time.timeAsDouble + Math.Max(60d, roundTrip + 25d);
            while (Time.timeAsDouble < end && completed < count)
            {
                double frameStart = Time.realtimeSinceStartupAsDouble;
                yield return null;
                timing.Add((Time.realtimeSinceStartupAsDouble - frameStart) * 1_000d);
                cells.Clear();
                for (int i = 0; i < actors.Length; i++)
                {
                    var actor = actors[i];
                    if (actor.ClaimedCell >= 0)
                    {
                        Assert.That(cells.Add(actor.ClaimedCell), Is.True, actor.CreatureId);
                        claimed[i] = true;
                    }
                    if (previousStates[i] == CompanionState.Delivering && actor.State == CompanionState.ReturningToArea &&
                        actor.Stock.Grams < previousGrams[i])
                    {
                        deliveries[i]++;
                        delivered++;
                    }
                    if (!returned[i] && deliveries[i] > 0 && previousStates[i] == CompanionState.ReturningToArea &&
                        actor.State == CompanionState.Assigned)
                    {
                        returned[i] = true;
                        completed++;
                    }
                    previousStates[i] = actor.State;
                    previousGrams[i] = actor.Stock.Grams;
                }
            }
            string[] stalled = Enumerable.Range(0, count).Where(i => !claimed[i] || !returned[i] || deliveries[i] == 0)
                .Select(i => $"{actors[i].CreatureId} (claim={claimed[i]}, deliveries={deliveries[i]}, return={returned[i]}, " +
                    $"state={actors[i].State}, sand={actors[i].Stock.Grams}g)").ToArray();
            Assert.That(stalled, Is.Empty, "Fleet did not finish a claim/delivery/return cycle: " + string.Join(", ", stalled));
            Assert.That(dig.Stock.DepositedGrams, Is.Positive);
            AssertFleetMass(dig, boat, economy);
            // Errors and exceptions already fail the test; editor builds log every creature state change.
            timing.Sort();
            int p99 = Mathf.CeilToInt(timing.Count * 0.99f) - 1;
            Debug.Log(FormattableString.Invariant($"[FleetStress] creatures={count} frames={timing.Count} avgMs={timing.Average():F2} p99Ms={timing[p99]:F2} maxMs={timing[timing.Count - 1]:F2} delivered={delivered} paid={economy.Balance}"));
        }

        private void PlaceForFleet(ExcavationSite site, Vector3 centre)
        {
            FreezeForEquipment();
            Assert.That(site.TryGroundHeight(centre, out centre.y), Is.True);
            PlaceEye(centre + new Vector3(-0.65f, 1.55f, 0f), centre);
        }

        private static IEnumerator FleetWait(Func<bool> reached, double seconds, string step)
        {
            double end = Time.timeAsDouble + seconds;
            while (!reached() && Time.timeAsDouble < end)
                yield return null;
            Assert.That(reached(), Is.True, step);
        }

        private IEnumerator WaitForAutomaticSave(long sequence)
        {
            double timeout = Time.realtimeSinceStartupAsDouble + 9d;
            while (Saves.SaveSequence <= sequence && Time.realtimeSinceStartupAsDouble < timeout)
                yield return null;
            Assert.That(Saves.SaveSequence, Is.GreaterThan(sequence), "The fleet must automatically save its delivery.");
        }

        private static void LoadFleetSand(ExcavationSite site, CreatureCompanion actor, float x, float z, long capacity)
        {
            long original = actor.Stock.CapacityGrams;
            actor.Stock.CapacityGrams = capacity;
            var cut = new DigBrush(x, z, 0.8f, 0.15f, targetGrams: capacity, mask: DigMask.Disc, falloffWidth: 0.1f);
            Assert.That(site.State.Dig(site.State.NextCommandId, cut, actor.Stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(actor.Stock.Grams, Is.Positive);
            actor.Stock.CapacityGrams = original;
        }

        private void AssertFleetMass(ExcavationTool dig, BoatSedimentProcessor boat, OperationEconomy economy)
        {
            long removed = InScene<ExcavationSite>().Sum(site => site.State.RemovedGrams);
            long dispersed = InScene<ExcavationSite>().Sum(site => site.State.DispersedGrams);
            long inCreatures = InScene<CreatureCompanion>().Sum(actor => actor.Stock.Grams) +
                InScene<WhaleCompanion>().Sum(actor => actor.Stock.Grams);
            Assert.That(removed, Is.EqualTo(dispersed + inCreatures + dig.Stock.Grams + dig.Stock.DepositedGrams +
                boat.State.RawGrams + boat.State.InProcessGrams + boat.State.ProcessedGrams));
            Assert.That(dig.Stock.DepositedGrams, Is.EqualTo(economy.Balance / boat.PricePerLitre * boat.Density));
            Assert.That(InScene<CreatureCompanion>().Sum(actor => actor.Stock.DepositedGrams) +
                InScene<WhaleCompanion>().Sum(actor => actor.Stock.DepositedGrams), Is.Zero);
        }

        [UnityTest]
        public IEnumerator V2ShopAndEquipmentSelectionOnlyOfferCreaturesAndSandCapacity()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var dig = vitals.GetComponent<ExcavationTool>();
            var world = SalvageWorld.Find(scene);
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            var carry = inventory.Content.FindUpgrade(UpgradeStat.SedimentCarry);
            world.Economy.CreditIncome(crab.At(2).price + snail.ownership.At(2).price);
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            shop.Interact(inventory);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Terminal));

            // ATL-C01 removes mechanical equipment from the existing shop list.
            var rows = (IEnumerable)typeof(BoatTerminal).GetField("rows", PrivateInstance).GetValue(shop);
            var titles = rows.Cast<object>()
                .Select(row => (string)row.GetType().GetProperty("Title").GetValue(row))
                .Where(title => !string.IsNullOrEmpty(title));
            var whale = inventory.Content.FindGrowth(FleetCreature.WhaleSpeciesId);
            Assert.That(whale, Is.Not.Null, "Run Atlantis > Setup Whale.");
            var ship = inventory.Content.ship;
            var octopus = inventory.Content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            var lobster = inventory.Content.FindGrowth(CreatureGrowthDefinition.LobsterId);
            Assert.That(titles, Is.EquivalentTo(new[] { crab.displayName, snail.displayName, octopus.displayName,
                lobster.displayName, carry.displayName, $"Yeni {crab.displayName}", $"Yeni {whale.displayName}",
                $"Gemi · {ship.At(1).name} (Sv 1)" }));
            reader.CloseMenu(PlayerMenu.Terminal);
            Assert.That(shop.Buy(inventory, inventory.Content.FindUpgrade(UpgradeStat.DetectorRange)),
                Is.EqualTo(EconomyResult.UnknownItem));

            Assert.That(dig.EquipmentSlotCount, Is.EqualTo(4));
            Assert.That(dig.EquipmentSlotKind(0), Is.EqualTo(EquipmentKind.Shovel));
            Assert.That(dig.EquipmentSlotKind(1), Is.EqualTo(EquipmentKind.Vacuum));
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
            Assert.That(shop.BuyGrowth(inventory, crab, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(world.Goals.IsDone("upgrade_crab"), Is.True);
            Assert.That(shop.Buy(inventory, snail.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(world.Goals.IsDone("buy_snail"), Is.True);

            FreezeForEquipment();
            yield return Tap(Key.R);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            foreach (DiverTool tool in Enum.GetValues(typeof(DiverTool)))
                if (tool != DiverTool.Excavation)
                {
                    Assert.That(Gear.Allows(tool), Is.False);
                    Gear.Select(tool);
                }
            Assert.That(dig.SelectEquipmentSlot(dig.EquipmentSlotForSpecies(octopus.id)), Is.False);
            Assert.That(dig.SelectEquipmentSlot(dig.EquipmentSlotForSpecies(lobster.id)), Is.False);
            Assert.That(dig.SelectEquipmentSlot(4), Is.False);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            Assert.That(vitals.GetComponent<DiverInstruments>().Scan(), Is.EqualTo(SonarScanResult.Unavailable));

            var sand = dig.HomeSite.transform.position + new Vector3(3f, 0f, 4f);
            Assert.That(dig.HomeSite.Dig(sand, dig.ActiveTool).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(world.Goals.IsDone("dig_snail"), Is.True);
            yield return Tap(Key.R);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
        }

        [UnityTest]
        public IEnumerator V2FleetCreaturesKeepIndependentOrdersLevelsPositionsAndStocksOnReload()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var dig = vitals.GetComponent<ExcavationTool>();
            var commands = dig.Companions;
            var growth = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            var economy = SalvageWorld.Find(scene).Economy;
            int upgradePrice = growth.At(CreatureGrowthDefinition.RideLevel).price;
            economy.CreditIncome(2L * growth.fleetPrice + upgradePrice);
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Assert.That(shop.BuyFleetCreature(inventory, snail, 2), Is.EqualTo(EconomyResult.MissingRequirement));
            Assert.That(shop.BuyFleetCreature(inventory, growth, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.BuyFleetCreature(inventory, growth, 2), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(shop.BuyFleetCreature(inventory, growth, 3), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.EqualTo(upgradePrice));
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(growth.kind));
            Assert.That(dig.CreatureLevel(growth), Is.EqualTo(1));

            FreezeForEquipment();
            var site = RequireLargeDig();
            string secondId = growth.id + ".2", thirdId = growth.id + ".3";
            Vector3 secondTarget = AimAtSand(9.0625f, 48.5625f);
            Assert.That(commands.TryDeploy(secondId, out string message), Is.True, message);
            Assert.That(commands.TryOrder(secondId, CompanionOrder.Dig, out message), Is.True, message);
            var second = commands.Get(secondId);
            Assert.That(second.State, Is.EqualTo(CompanionState.MovingToTarget));

            Vector3 thirdTarget = AimAtSand(16f, 48.5625f);
            Assert.That(commands.TryDeploy(thirdId, out message), Is.True, message);
            Assert.That(commands.TryOrder(thirdId, CompanionOrder.Wait, out message), Is.True, message);
            var third = commands.Get(thirdId);
            Assert.That(third.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(second.State, Is.EqualTo(CompanionState.MovingToTarget));
            Assert.That(commands.TryOrder(secondId, CompanionOrder.Wait, out message), Is.True, message);
            Assert.That(commands.TryUpgrade(secondId, CreatureGrowthDefinition.RideLevel), Is.EqualTo(EconomyResult.Success));
            Assert.That(second.IsRideable, Is.True);
            Assert.That(second.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(third.Level, Is.EqualTo(CreatureGrowthDefinition.CommandLevel));
            Assert.That(commands.Get(growth.kind), Is.Null);
            Assert.That(economy.Balance, Is.Zero);

            AddSand(second, secondTarget);
            AddSand(third, thirdTarget);
            var secondPosition = second.transform.position;
            var thirdPosition = third.transform.position;
            long secondGrams = second.Stock.Grams, thirdGrams = third.Stock.Grams;
            Assert.That(Vector3.Distance(secondPosition, thirdPosition), Is.GreaterThan(3f));
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            dig = vitals.GetComponent<ExcavationTool>();
            commands = dig.Companions;
            second = commands.Get(secondId);
            third = commands.Get(thirdId);
            AssertRestored(second, secondId, 5, secondPosition, secondGrams);
            AssertRestored(third, thirdId, 4, thirdPosition, thirdGrams);
            Assert.That(commands.NextFleetNumber(growth), Is.EqualTo(4));
            Assert.That(dig.CreatureLevel(growth), Is.EqualTo(1));

            Vector3 AimAtSand(float x, float z)
            {
                Vector3 point = site.transform.position + new Vector3(x, 0f, z);
                Assert.That(site.TryGroundHeight(point, out point.y), Is.True);
                PlaceEye(point + new Vector3(-0.65f, 1.55f, 0f), point);
                return point;
            }

            void AddSand(CreatureCompanion actor, Vector3 near)
            {
                Vector3 local = site.ToLocal(near) + 2f * Vector3.forward;
                var brush = new DigBrush(local.x, local.z, 1f, 0.18f, mask: DigMask.Disc, falloffWidth: 0.1f);
                Assert.That(site.State.Dig(site.State.NextCommandId, brush, actor.Stock).Result, Is.EqualTo(DigResult.Dug));
                Assert.That(actor.Stock.Grams, Is.Positive);
            }

            static void AssertRestored(CreatureCompanion actor, string id, int level, Vector3 position, long grams)
            {
                Assert.That(actor, Is.Not.Null, id);
                Assert.That(actor.CreatureId, Is.EqualTo(id));
                Assert.That(actor.Level, Is.EqualTo(level));
                Assert.That(actor.Stock.Grams, Is.EqualTo(grams));
                Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
                Assert.That(Vector3.Distance(actor.transform.position, position), Is.LessThan(0.15f));
            }
        }

        [UnityTest]
        public IEnumerator TerminalReservesCrystalsForUnownedRecipesAndSellsOnlySurplus()
        {
            yield return Load(Prototype);
            const string crystal = "item.crystal";
            var economy = SalvageWorld.Find().Economy;
            var sales = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales);
            yield return AimAt(sales.GetComponent<Collider>(), sales);
            var state = inventory.State;
            state.Bag.TryAdd(crystal, 1);
            state.Bank.TryAdd(crystal, 1);
            AssertCrystalRow(2, false);
            Assert.That(sales.SellItem(inventory, crystal), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(sales.SellAll(inventory), Is.Zero);
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(state.Bag.Count(crystal), Is.EqualTo(1));
            Assert.That(state.Bank.Count(crystal), Is.EqualTo(1));

            state.Bank.TryAdd(crystal, 5);
            AssertCrystalRow(4, true);
            Assert.That(sales.SellItem(inventory, crystal), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.EqualTo(36));
            Assert.That(state.Bag.Count(crystal), Is.Zero);
            Assert.That(state.Bank.Count(crystal), Is.EqualTo(4));
            state.Bank.TryAdd(crystal, 1);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(12));
            Assert.That(state.Bank.Count(crystal), Is.EqualTo(4));

            state.Equipment.Add("item.shark_sonar");
            Assert.That(sales.SellAll(inventory), Is.EqualTo(24));
            Assert.That(state.Bank.Count(crystal), Is.EqualTo(2), "The unlearned Depth Module plan still reserves its crystals.");

            void AssertCrystalRow(int reserved, bool canSell)
            {
                sales.Interact(inventory);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Terminal));
                var rows = (IEnumerable)typeof(BoatTerminal).GetField("rows", PrivateInstance).GetValue(sales);
                object row = rows.Cast<object>().Single(entry =>
                    (string)entry.GetType().GetProperty("Title").GetValue(entry) == inventory.DisplayName(crystal));
                Assert.That(row.GetType().GetProperty("Detail").GetValue(row), Does.Contain($"{reserved} adet üretime ayrıldı"));
                Assert.That(row.GetType().GetProperty("Button").GetValue(row), Is.EqualTo("Fazlayı sat"));
                Assert.That(row.GetType().GetProperty("Action").GetValue(row) != null, Is.EqualTo(canSell));
                reader.CloseMenu(PlayerMenu.Terminal);
            }
        }

        [UnityTest]
        public IEnumerator FreshBoatShopUnlocksVacuumForFiveHundredAndRejectsCrossSceneTrading()
        {
            yield return Load(Prototype);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(Refill("Boat Refill")));
            var world = SalvageWorld.Find();
            var dig = vitals.GetComponent<ExcavationTool>();
            Assert.That(world.Economy.Balance, Is.Zero);
            Assert.That(dig.HasVacuum, Is.False);
            Assert.That(dig.ActiveTool, Is.SameAs(dig.Shovel));
            Assert.That(dig.EquipmentSlotLockReason(1), Is.EqualTo("Terminal: 500"));
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var sales = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales);
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Assert.That(shop.Buy(inventory, dig.VacuumUpgrade), Is.EqualTo(EconomyResult.InsufficientFunds));
            AssertVacuumRow("Kilitli", "Yetersiz para");

            Scene foreign = SceneManager.CreateScene("Foreign terminal fixture");
            try
            {
                var root = new GameObject("Foreign economy");
                SceneManager.MoveGameObjectToScene(root, foreign);
                var foreignWorld = root.AddComponent<SalvageWorld>();
                foreignWorld.Economy.Restore(new EconomySaveData { balance = 1000 });
                var counter = new GameObject("Foreign counter");
                SceneManager.MoveGameObjectToScene(counter, foreign);
                counter.transform.position = shop.GetComponent<Collider>().bounds.center;
                var testCollider = counter.AddComponent<BoxCollider>();
                var foreignShop = counter.AddComponent<BoatTerminal>();
                foreignShop.Configure(BoatTerminalKind.Shop);
                Physics.SyncTransforms();
                Assert.That(interactor.IsInRange(testCollider), Is.True);
                Assert.That(foreignShop.Buy(inventory, dig.VacuumUpgrade), Is.EqualTo(EconomyResult.UnknownItem));
                Assert.That(foreignWorld.Economy.Balance, Is.EqualTo(1000));
            }
            finally
            {
                SceneManager.UnloadSceneAsync(foreign);
            }
            yield return null;

            inventory.State.Bank.TryAdd("item.fiber", 11); // Six for the saddle and bag recipes.
            inventory.State.Bank.TryAdd("item.crystal", 44); // Four for the Depth Module and shark sonar.
            yield return AimAt(sales.GetComponent<Collider>(), sales);
            Assert.That(sales.SellItem(inventory, "item.fiber"), Is.EqualTo(EconomyResult.Success));
            Assert.That(sales.SellItem(inventory, "item.crystal"), Is.EqualTo(EconomyResult.Success));
            Assert.That(world.Economy.Balance, Is.EqualTo(500));
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            AssertVacuumRow("500", "Satın al");
            Assert.That(shop.Buy(inventory, dig.VacuumUpgrade), Is.EqualTo(EconomyResult.Success));
            AssertVacuumRow("Sahip · Seviye 1/5", "Yetersiz para");
            Assert.That(dig.EquipmentSlotLockReason(1), Is.Null);
            Assert.That(dig.EquipmentSlotKind(2), Is.EqualTo(EquipmentKind.Detector));
            Assert.That(world.Economy.Balance, Is.Zero);

            FreezeForEquipment();
            yield return Tap(Key.R);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            var point = new Vector3(-88.75f, 0f, -43.75f);
            Assert.That(dig.HomeSite.TryGroundHeight(point, out float surface), Is.True);
            point.y = surface;
            PlaceEye(point + new Vector3(0f, 1.55f, -0.33f), point);
            yield return null;
            yield return HoldEquipment(24);
            Assert.That(dig.Stock.Grams, Is.Positive);
            Saves.SaveOnExit();
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(vitals.GetComponent<ExcavationTool>().SelectedToolId, Is.EqualTo(nameof(ExcavationToolKind.Vacuum)));
            sales = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales);
            yield return AimAt(sales.GetComponent<Collider>(), sales);
            Assert.That(sales.SellItem(inventory, "item.fiber"), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(sales.SellItem(inventory, "item.crystal"), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(SalvageWorld.Find().Economy.Balance, Is.Zero);

            void AssertVacuumRow(string detail, string button)
            {
                shop.Interact(inventory);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.Terminal));
                var rows = (IEnumerable)typeof(BoatTerminal).GetField("rows", PrivateInstance).GetValue(shop);
                object row = rows.Cast<object>().Single(entry => Text(entry, "Title") == "Emici Salyangoz");
                Assert.That(Text(row, "Detail"), Does.Contain(detail));
                Assert.That(Text(row, "Button"), Is.EqualTo(button));
                reader.CloseMenu(PlayerMenu.Terminal);

                static string Text(object row, string property) => (string)row.GetType().GetProperty(property).GetValue(row);
            }
        }

        [UnityTest]
        public IEnumerator CreatureGrowthUpdatesTheSelectedToolAndSurvivesReload()
        {
            yield return Load(Prototype);
            var economy = SalvageWorld.Find().Economy;
            economy.Restore(new EconomySaveData { balance = 20_000 });
            var dig = vitals.GetComponent<ExcavationTool>();
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            var starter = dig.ActiveTool;
            int growthEvents = 0;
            shop.CreatureGrowthPurchased += (_, previous, target) =>
            {
                Assert.That(target, Is.EqualTo(previous + 1));
                growthEvents++;
            };
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Assert.That(shop.BuyGrowth(inventory, snail, 2), Is.EqualTo(EconomyResult.MissingRequirement));
            Assert.That(shop.BuyGrowth(inventory, crab, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(dig.EquipmentSlot, Is.Zero);
            Assert.That(dig.ActiveTool, Is.Not.SameAs(starter));
            Assert.That(dig.ActiveTool.radius, Is.EqualTo(starter.radius * crab.At(2).width).Within(0.0001f));
            Assert.That(dig.EquipmentSlotName(0), Is.EqualTo("Kazıcı Yengeç · Sv 2"));
            Assert.That(shop.BuyGrowth(inventory, crab, 2), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(shop.Buy(inventory, snail.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            Assert.That(shop.BuyGrowth(inventory, snail, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.BuyGrowth(inventory, snail, 3), Is.EqualTo(EconomyResult.Success));
            Assert.That(dig.EquipmentSlot, Is.EqualTo(1));
            Assert.That(dig.ActiveCreatureSize, Is.EqualTo(snail.At(3).size));
            Assert.That(growthEvents, Is.EqualTo(3));

            Saves.SaveOnExit();
            yield return Load(Prototype);
            dig = vitals.GetComponent<ExcavationTool>();
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(dig.EquipmentSlot, Is.EqualTo(1));
            Assert.That(dig.EquipmentSlotName(1), Is.EqualTo("Emici Salyangoz · Sv 3"));
            Assert.That(dig.ActiveCreatureSize, Is.EqualTo(snail.At(3).size));
            Assert.That(dig.ActiveTool.ArcadeIntervalSeconds, Is.EqualTo(0.05f));
            Assert.That(dig.EquipmentSlotName(0), Is.EqualTo("Kazıcı Yengeç · Sv 2"));
        }

        [UnityTest]
        public IEnumerator CreatureGrowthKeepsEquipPoseAndPlaysFeedbackOncePerVisiblePurchase(
            [ValueSource(nameof(GrowthCreatureSlots))] int slot)
        {
            yield return Load(Prototype);
            SalvageWorld.Find().Economy.Restore(new EconomySaveData { balance = 20_000 });
            var dig = vitals.GetComponent<ExcavationTool>();
            var view = vitals.GetComponentInChildren<DiverViewModel>();
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var kind = slot == 0 ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum;
            var growth = inventory.Content.FindGrowth(kind);
            int feedbackCount = 0;
            int chimeCount = 0;
            var speaker = vitals.transform.Find("Excavation Audio").GetComponent<AudioSource>();
            vitals.GetComponent<ExcavationEffects>().GrowthChimePlayed += (source, clip) =>
            {
                Assert.That(source, Is.SameAs(speaker));
                Assert.That(clip, Is.SameAs(ProceduralAudio.CreatureGrowth));
                chimeCount++;
            };
            view.GrowthFeedbackStarted += (species, _) =>
            {
                Assert.That(species, Is.EqualTo(kind));
                feedbackCount++;
            };
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            if (slot == 1)
                Assert.That(shop.Buy(inventory, growth.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(dig.SelectEquipmentSlot(2), Is.True);
            yield return null;
            Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
            var starter = Model(1);
            for (int frame = 0; frame < 8 && starter.CurrentClip.name != "Equip"; frame++)
                yield return null;
            Assert.That(starter.CurrentClip.name, Is.EqualTo("Equip"));
            Assert.That(shop.BuyGrowth(inventory, growth, 2), Is.EqualTo(EconomyResult.Success));
            yield return null;
            yield return null;
            var grown = Model(2);
            Assert.That(dig.EquipmentSlot, Is.EqualTo(slot));
            Assert.That(dig.EquipmentSlotIcon(slot), Is.SameAs(growth.At(2).icon));
            Assert.That(starter.gameObject.activeSelf, Is.False);
            Assert.That(grown.gameObject.activeSelf, Is.True);
            Assert.That(grown.CurrentClip.name, Is.EqualTo("Equip"));
            Assert.That(feedbackCount, Is.EqualTo(1));
            Assert.That(chimeCount, Is.EqualTo(1));
            var particles = vitals.transform.Find("Creature Growth Sparkles").GetComponent<ParticleSystem>();
            Assert.That(particles.particleCount, Is.Positive);

            Assert.That(dig.SelectEquipmentSlot(2), Is.True);
            yield return null;
            Assert.That(shop.BuyGrowth(inventory, growth, 3), Is.EqualTo(EconomyResult.Success));
            yield return null;
            Assert.That(feedbackCount, Is.EqualTo(1));
            Assert.That(chimeCount, Is.EqualTo(1));
            Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
            yield return null;
            yield return null;
            Assert.That(Model(3).gameObject.activeSelf, Is.True);
            Assert.That(feedbackCount, Is.EqualTo(2));
            Assert.That(chimeCount, Is.EqualTo(2));
            Assert.That(dig.SelectEquipmentSlot(2), Is.True);
            yield return null;
            Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
            yield return null;
            Assert.That(feedbackCount, Is.EqualTo(2));
            Assert.That(chimeCount, Is.EqualTo(2));

            CreatureToolVisual Model(int level) => vitals.GetComponentsInChildren<CreatureToolVisual>(true)
                .Single(model => model.name == growth.At(level).prefab.name);
        }

        [UnityTest]
        public IEnumerator LegacyToolKindSelectionsRestoreCreatureViewModels()
        {
            yield return Load(Prototype);
            var oldDig = inventory.Content.FindUpgrade(UpgradeStat.DigPower);
            Assert.That(SalvageWorld.Find().Economy.TryPurchase(oldDig.id, 2, oldDig.MaxLevel, 0), Is.EqualTo(EconomyResult.Success));
            Saves.SaveOnExit();
            string main = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
            SaveData fixture = SaveData.ParseJson(File.ReadAllText(main));
            fixture.schemaVersion = 5;
            foreach (var (kind, modelName) in new[] { (ExcavationToolKind.Shovel, "Tool_Crab"), (ExcavationToolKind.Vacuum, "Tool_Snail") })
            {
                fixture.playerStates[0].selectedTool = kind.ToString();
                File.WriteAllText(main, JsonUtility.ToJson(fixture));
                yield return Load(Prototype);
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                var dig = vitals.GetComponent<ExcavationTool>();
                Assert.That(dig.ActiveTool.kind, Is.EqualTo(kind));
                FreezeForEquipment();
                var point = new Vector3(-88.75f, 0f, -43.75f);
                Assert.That(dig.HomeSite.TryGroundHeight(point, out float surface), Is.True);
                point.y = surface;
                PlaceEye(point + new Vector3(0f, 1.55f, -0.33f), point);
                yield return null;
                yield return null;
                var body = vitals.GetComponent<AtlanteanPlayerVisual>().Character;
                Assert.That(body.GetComponentsInChildren<CreatureToolVisual>().Single().name, Is.EqualTo(modelName));
            }
        }

        [UnityTest]
        public IEnumerator SchemaFiveKeepsVacuumCraftedDepthLegacyDigAndOverCapSediment()
        {
            yield return Load(Prototype);
            var dig = vitals.GetComponent<ExcavationTool>();
            var boat = InScene<BoatSedimentProcessor>().Single();
            var oldDig = inventory.Content.FindUpgrade(UpgradeStat.DigPower);
            Assert.That(SalvageWorld.Find().Economy.TryPurchase(oldDig.id, 2, oldDig.MaxLevel, 0), Is.EqualTo(EconomyResult.Success));
            var depth = inventory.Content.recipes.Single(recipe => recipe.effect == RecipeEffect.DepthTier);
            inventory.State.Equipment.Add(depth.output.id);
            inventory.State.Plans.Add(depth.requiredPlanId);
            vitals.Vitals.ApplyDepthTier(depth.oxygenCapacity, depth.safeDepth);
            dig.Stock.CapacityGrams = 20_000L * boat.Density;
            Fill(40L * boat.Density);
            Assert.That(boat.Deposit(inventory), Is.Positive);
            var settings = AssetDatabase.LoadAssetAtPath<BoatSedimentDefinition>(
                "Assets/Atlantis/Content/Data/Excavation/Boat_Sediment.asset");
            var distribution = settings.defaultRegion.Build();
            Assert.That(boat.State.TryStart(SedimentStation.Manual, 30L * boat.Density, 4d, _ => distribution), Is.True);
            Fill(650L * boat.Density);
            long carried = dig.Stock.Grams;
            Saves.SaveOnExit();
            string worldDirectory = Path.Combine(saveRoot, WorldId);
            string main = Path.Combine(worldDirectory, SaveFileStore.MainFile);
            SaveData fixture = SaveData.ParseJson(File.ReadAllText(main));
            fixture.schemaVersion = 5;
            fixture.playerStates[0].selectedTool = nameof(ExcavationToolKind.Vacuum);
            File.WriteAllText(main, JsonUtility.ToJson(fixture));

            yield return Load(Prototype);
            dig = vitals.GetComponent<ExcavationTool>();
            boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(dig.HasVacuum, Is.True);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            Assert.That(SalvageWorld.Find().Economy.Level(oldDig.id), Is.EqualTo(2));
            Assert.That(inventory.State.Equipment, Does.Contain(depth.output.id));
            Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(180f));
            Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(80f));
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Assert.That(shop.Buy(inventory, inventory.Content.FindUpgrade(UpgradeStat.SafeDepth)), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(dig.Stock.Grams, Is.EqualTo(carried));
            Assert.That(dig.Stock.CapacityGrams, Is.EqualTo(600L * boat.Density));
            Assert.That(dig.Stock.Free, Is.Zero);
            Assert.That(boat.State.Manual.duration, Is.EqualTo(4d));
            Assert.That(boat.State.Manual.ruleVersion, Is.Zero);
            var deposit = InScene<SedimentDepositZone>().Single();
            yield return AimAt(deposit.GetComponent<Collider>(), deposit);
            yield return Tap(Key.E);
            Assert.That(dig.Stock.Grams, Is.Zero);
            Saves.SaveOnExit();
            Assert.That(File.Exists(Path.Combine(worldDirectory, SaveFileStore.OlderSchemaFile(5))), Is.True);

            // Load the existing legacy fixture through the v2 scene path, then round-trip it.
            fixture.economy.balance = 743;
            fixture.goals = new[] { "swim", "carry", "deliver" };
            File.WriteAllText(main, JsonUtility.ToJson(fixture));
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            var restored = SalvageWorld.Find(scene);
            Assert.That(restored.Economy.Balance, Is.EqualTo(743));
            Assert.That(restored.Economy.Level(oldDig.id), Is.EqualTo(2));
            Assert.That(restored.Goals.IsDone("deliver"), Is.False);
            Assert.That(inventory.State.Equipment, Does.Contain(depth.output.id));
            Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(180f));
            Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(80f));
            boat = InScene<BoatSedimentProcessor>().Single();
            double elapsed = boat.State.Manual.elapsed;
            yield return null;
            Assert.That(boat.State.Manual.elapsed, Is.EqualTo(elapsed));
            Saves.SaveOnExit();
            var resaved = SaveData.ParseJson(File.ReadAllText(main));
            Assert.That(resaved.economy.balance, Is.EqualTo(743));
            Assert.That(resaved.economy.upgrades.Single(upgrade => upgrade.upgradeId == oldDig.id).level, Is.EqualTo(2));
            Assert.That(resaved.sedimentProcessing.manual.elapsed, Is.EqualTo(elapsed));

            void Fill(long target)
            {
                // The soft patch has enough depth to fill the fixture at one aim. Budget from the full-depth disc.
                var brush = dig.Vacuum.ArcadeBrush(3f, 4f);
                double gramsPerTick = Math.PI * brush.Radius * brush.Radius * brush.Depth * 1000d * boat.Density;
                int ticks = (int)Math.Ceiling((target - dig.Stock.Grams) / gramsPerTick) + 4;
                Vector3 point = dig.HomeSite.transform.position + new Vector3(brush.X, 0f, brush.Z);
                for (int i = 0; i < ticks && dig.Stock.Grams < target; i++)
                    Assert.That(dig.HomeSite.Dig(point, dig.Vacuum).Result, Is.EqualTo(DigResult.Dug));
                Assert.That(dig.Stock.Grams, Is.GreaterThanOrEqualTo(target));
            }
        }

        [UnityTest]
        public IEnumerator EquipmentCycleRoutesKeyboardAndGamepadWithoutChangingMenusOrDigging()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            var dig = vitals.GetComponent<ExcavationTool>();
            Assert.That(Gear, Is.Not.Null, "Regenerate Coral Gardens with PrototypeCoralGardensBuilder.Build(false).");
            Assert.That(dig.EquipmentSlotCount, Is.EqualTo(3));
            Assert.That(dig.EquipmentSlotLockReason(1), Is.EqualTo("Terminal: 500"));
            for (int cycle = 0; cycle < 2; cycle++)
            {
                AssertEquipmentSlot(dig, cycle);
                yield return Tap(Key.R);
            }
            AssertEquipmentSlot(dig, 0);

            Gamepad pad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { keyboard, mouse, pad };
            try
            {
                for (int cycle = 0; cycle < 2; cycle++)
                {
                    AssertEquipmentSlot(dig, cycle);
                    if (Gear.Selected == DiverTool.Detector)
                    {
                        InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f });
                        yield return null;
                        Assert.That(dig.IsWorking, Is.False);
                    }
                    InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.RightStick));
                    yield return null;
                    InputSystem.QueueStateEvent(pad, new GamepadState());
                    yield return null;
                }
                AssertEquipmentSlot(dig, 0);
                Assert.That(reader.UsesGamepad, Is.True);
                Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
                Assert.That(dig.Stock.Grams, Is.Zero);
            }
            finally
            {
                actions.devices = new InputDevice[] { keyboard, mouse };
                InputSystem.RemoveDevice(pad);
            }

            void AssertEquipmentSlot(ExcavationTool tool, int index)
            {
                Assert.That(Gear.Selected, Is.EqualTo(index == 0 ? DiverTool.Excavation : DiverTool.Detector));
                Assert.That(reader.CanUseResourceShortcut, Is.EqualTo(index == 0));
                if (index == 0)
                    Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
            }
        }

        [UnityTest]
        public IEnumerator WheelClickAndReleaseRejectLockedVacuumWithTerminalPrice()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            var dig = vitals.GetComponent<ExcavationTool>();
            yield return Tap(Key.R);
            Assert.That(dig.EquipmentSlotKind(dig.EquipmentSlot), Is.EqualTo(EquipmentKind.Detector));
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
            Assert.That(inventory.LastMessage, Does.Contain("Terminal: 500"));

            foreach (bool click in new[] { true, false })
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
                yield return null;
                Assert.That(reader.IsEquipmentWheelOpen, Is.True);
                Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(2));

                Vector2 direction = PlayerInputReader.EquipmentSlotDirection(1, 3);
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = direction * 40f });
                yield return null;
                Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(1));
                if (click)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState { delta = -direction * 20f });
                    yield return null;
                    Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(2));
                    InputSystem.QueueStateEvent(mouse, new MouseState { delta = direction * 40f });
                    yield return null;
                    Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(1));
                }
                inventory.Report("Bekleniyor");
                if (click)
                {
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                }
                else
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.That(reader.IsEquipmentWheelOpen, Is.False);
                Assert.That(dig.EquipmentSlot, Is.EqualTo(2));
                Assert.That(inventory.LastMessage, Does.Contain("Terminal: 500"));

                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator MainAndPlaygroundExposeTheirToolSetsAndHiddenSavedSelectionFallsBackToShovel()
        {
            yield return Load(Prototype);
            var dig = vitals.GetComponent<ExcavationTool>();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.True);
            var tools = Enumerable.Range(0, reader.EquipmentSlotCount).Select(reader.EquipmentSlotName).ToList();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(vitals.GetComponent<DiverInstruments>().Scan(), Is.EqualTo(SonarScanResult.Success));
            tools.Add("Sonar");
            var rack = InScene<LiftBalloonRack>().Single();
            yield return AimAt(rack.GetComponent<Collider>(), rack);
            yield return Tap(Key.E);
            Assert.That(vitals.GetComponent<SalvageCarrier>().BalloonCapacityKg, Is.Positive);
            tools.Add("Lift balloon");
            Assert.That(tools, Is.EqualTo(new[] { "Kazıcı Yengeç · Sv 1", "Emici Salyangoz · Sv 1",
                DiverEquipment.ToolName(DiverTool.Detector), "Sonar", "Lift balloon" }));

            foreach (var hidden in new[] { DiverTool.Scanner, DiverTool.Magnet, DiverTool.Cutter, DiverTool.Winch })
            {
                Assert.That(dig.SelectEquipmentSlot(2), Is.True);
                Gear.Select(hidden);
                Assert.That(Gear.Selected, Is.EqualTo(DiverTool.Excavation));
                Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
            }
            foreach (var hidden in new[] { ExcavationToolKind.Vacuum, ExcavationToolKind.Jet, ExcavationToolKind.Drill })
            {
                Assert.That(dig.SelectEquipmentSlot(2), Is.True);
                Assert.That(dig.SelectForEquipmentProbe(hidden), Is.True);
                Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
            }

            Assert.That(dig.SelectForEquipmentProbe(ExcavationToolKind.Vacuum, previewLockedVacuum: true), Is.True);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            Assert.That(dig.HasVacuum, Is.False);
            Assert.That(dig.EquipmentSlotLockReason(1), Is.EqualTo("Terminal: 500"));
            Assert.That(SalvageWorld.Find().Economy.Balance, Is.Zero);
            dig.RestoreSelectedTool(nameof(ExcavationToolKind.Vacuum));
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));

            Saves.SaveOnExit();
            string main = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
            CuttableBarrier grate = InScene<CuttableBarrier>().Single();
            SaveData previous = SaveData.ParseJson(File.ReadAllText(main));
            previous.cutBarriers = new[] { new CutBarrierSaveData { id = grate.Id, seconds = grate.CutSeconds / 2f } };
            foreach (string hidden in new[] { nameof(DiverTool.Cutter), nameof(ExcavationToolKind.Drill), nameof(ExcavationToolKind.Vacuum) })
            {
                previous.playerStates[0].selectedTool = hidden;
                File.WriteAllText(main, JsonUtility.ToJson(previous));
                yield return Load(Prototype);
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                Assert.That(vitals.GetComponent<ExcavationTool>().SelectedToolId, Is.EqualTo(nameof(ExcavationToolKind.Shovel)));
                Assert.That(InScene<CuttableBarrier>().Single().Opened, Is.True);
                var world = SalvageWorld.Find();
                Assert.That(world.FindObject("salvage.equipment.grate_coin").AccessBlocked, Is.False);
            }
            var coin = SalvageWorld.Find().FindObject("salvage.equipment.grate_coin");
            var openGrate = InScene<CuttableBarrier>().Single();
            FreezeForEquipment();
            PlaceEye(openGrate.transform.position + openGrate.transform.forward * 1.78f + Vector3.up * 0.24f,
                coin.GetComponent<Collider>().bounds.center);
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(coin));
            yield return Tap(Key.E);
            Saves.SaveOnExit();
            var updated = SaveData.ParseJson(File.ReadAllText(main));
            Assert.That(updated.recoveredSalvage, Does.Contain(coin.SalvageId));
            var savedCut = updated.cutBarriers.Single();
            Assert.That(savedCut.seconds, Is.EqualTo(previous.cutBarriers[0].seconds));
            Assert.That(savedCut.opened, Is.False);

            yield return Load(Playground);
            dig = vitals.GetComponent<ExcavationTool>();
            Assert.That(dig.EquipmentSlotCount, Is.EqualTo(EquipmentPlayground.StationCount));
            for (int slot = 0; slot < dig.EquipmentSlotCount; slot++)
            {
                Assert.That(dig.EquipmentSlotLockReason(slot), Is.Null);
                Assert.That(dig.EquipmentSlotKind(slot), Is.EqualTo((EquipmentKind)slot));
                Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
                Assert.That(dig.SelectedToolId, Is.EqualTo(slot < 4
                    ? ((ExcavationToolKind)slot).ToString() : ((DiverTool)(slot - 3)).ToString()));
            }
        }

        [UnityTest]
        public IEnumerator DetectorStrengthRisesNearMetalAndScannerMarksBuriedChestWithoutIdentity()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            var world = SalvageWorld.Find();
            var instruments = vitals.GetComponent<DiverInstruments>();
            var coin = world.FindObject("salvage.cache.old_coin").GetComponent<BuriedExcavationObject>();
            Gear.Select(DiverTool.Detector);
            var chest = world.FindObject("salvage.cache.small_chest").GetComponent<BuriedExcavationObject>();
            Gear.Select(DiverTool.Detector);
            Vector3 metal = coin.DetectorPosition;
            PlaceEye(metal + new Vector3(5f, 1.7f, 0f), metal);
            yield return null;
            Assert.That(instruments.DetectorTarget, Is.SameAs(coin));
            float far = instruments.DetectorStrength;
            PlaceEye(metal + new Vector3(0f, 1.55f, -0.8f), metal);
            yield return null;
            Assert.That(instruments.DetectorStrength, Is.GreaterThan(far));
            Assert.That(coin.Pinpointed, Is.True);
            Assert.That(chest.Pinpointed, Is.False);

            EnableAllToolsForFixture(scene);
            Gear.Select(DiverTool.Scanner);
            Vector3 surface = chest.DetectorPosition;
            PlaceEye(surface + new Vector3(0f, 1.5f, -2.5f), surface);
            yield return Click(MouseButton.Left);
            GroundContact mark = Gear.Contacts.Single(contact =>
                contact.Position.x == Mathf.Round(surface.x) && contact.Position.z == Mathf.Round(surface.z));
            Assert.That(mark.Size, Is.EqualTo(ScanSize.Large));
            Assert.That(mark.Depth, Is.EqualTo(EquipmentRules.Depth(chest.RemainingDepth(surface))));
            Assert.That(chest.IsExposed, Is.False);
            Assert.That(Gear.Contacts.Any(contact => contact.Position.x == Mathf.Round(metal.x) &&
                contact.Position.z == Mathf.Round(metal.z)), Is.False);
            yield return Click(MouseButton.Left);
            Assert.That(Gear.ScanCount, Is.EqualTo(1), "The second press is within the cooldown.");
            BuriedSalvage ceramic = InScene<BuriedSalvage>().Single(item => item.BuriedId == "buried.ruin.ceramic");
            Assert.That(ceramic.GetPrompt(inventory), Does.Not.Contain(ceramic.Definition.displayName));

            var mound = new GameObject("Legacy Metal Mound");
            mound.SetActive(false);
            mound.transform.position = metal + new Vector3(0f, 9f, 0f);
            mound.AddComponent<BoxCollider>();
            var hidden = new GameObject("Legacy Metal Salvage");
            hidden.transform.SetParent(mound.transform, false);
            hidden.SetActive(false);
            hidden.AddComponent<BoxCollider>();
            hidden.AddComponent<SalvageObject>().Configure(coin.Definition, "salvage.test.legacy_metal", 0f);
            var legacy = mound.AddComponent<BuriedSalvage>();
            legacy.Configure("buried.test.legacy_metal", "Metal", 1, hidden);
            mound.SetActive(true);
            Gear.Select(DiverTool.Detector);
            PlaceEye(mound.transform.position + new Vector3(0f, 1f, -1f), mound.transform.position);
            yield return null;
            Assert.That(instruments.DetectorTarget, Is.SameAs(legacy));
            Assert.That(legacy.Pinpointed, Is.True);
        }

        [UnityTest]
        public IEnumerator MagnetCollectsExposedScrapOnceAcrossReload()
        {
            const string id = "salvage.equipment.scrap.01";
            yield return Load(Prototype, EnableAllToolsForFixture);
            FreezeForEquipment();
            var world = SalvageWorld.Find();
            SalvageObject scrap = world.FindObject(id);
            Gear.Select(DiverTool.Magnet);
            Assert.That(Gear.CanMagnetPull(world, scrap), Is.True);
            Assert.That(Gear.CanMagnetPull(world, world.FindObject("salvage.cache.old_coin")), Is.False);
            Assert.That(Gear.CanMagnetPull(world, world.FindObject("salvage.equipment.anchor")), Is.False);
            Vector3 focus = scrap.GetComponent<Collider>().bounds.center;
            Vector3 eye = focus + new Vector3(0f, 1.05f, 2.7f);
            PlaceEye(eye, focus);
            yield return null;
            long beforeCollection = Saves.SaveSequence;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            for (int i = 0; i < 36 && !world.Authority.Get(id).IsGone; i++)
                yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(world.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(Gear.CanMagnetPull(world, scrap), Is.False);
            int scrapCount = inventory.State.Bag.Count("item.scrap");
            Assert.That(scrapCount, Is.Positive);
            yield return WaitForEquipmentSave(beforeCollection);
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(SalvageWorld.Find().Authority.Get(id).Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(scrapCount));
            Assert.That(Gear.CanMagnetPull(SalvageWorld.Find(), SalvageWorld.Find().FindObject(id)), Is.False);
        }

        [UnityTest]
        public IEnumerator CutterProgressAndOpenedLockerSurviveReloadWithOneCoin()
        {
            const string coinId = "salvage.equipment.grate_coin";
            yield return Load(Prototype, EnableLegacyGrateFixture);
            CuttableBarrier grate = AimAtGrate(out Vector3 eye);
            SalvageObject coin = SalvageWorld.Find().FindObject(coinId);
            Assert.That(coin.AccessBlocked, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            for (int i = 0; i < 28; i++)
                yield return null;
            Assert.That(grate.Seconds, Is.GreaterThan(0f).And.LessThan(grate.CutSeconds));
            long beforeRelease = Saves.SaveSequence;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return WaitForEquipmentSave(beforeRelease);
            float partial = grate.Seconds;
            yield return Load(Prototype, EnableLegacyGrateFixture);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            grate = AimAtGrate(out eye);
            Assert.That(grate.Seconds, Is.EqualTo(partial).Within(0.0001f));
            Assert.That(grate.Opened, Is.False);
            yield return HoldEquipment(82);
            Assert.That(grate.Opened, Is.True);
            coin = SalvageWorld.Find().FindObject(coinId);
            Assert.That(coin.AccessBlocked, Is.False);
            PlaceEye(eye, coin.GetComponent<Collider>().bounds.center);
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(coin));
            long beforeCollection = Saves.SaveSequence;
            yield return Tap(Key.E);
            yield return Tap(Key.E);
            string itemId = coin.Definition.inventoryItemId;
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));
            yield return WaitForEquipmentSave(beforeCollection);
            yield return Load(Prototype, EnableLegacyGrateFixture);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(InScene<CuttableBarrier>().Single().Opened, Is.True);
            Assert.That(SalvageWorld.Find().Authority.Get(coinId).Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));

            CuttableBarrier AimAtGrate(out Vector3 cameraPosition)
            {
                FreezeForEquipment();
                Gear.Select(DiverTool.Cutter);
                CuttableBarrier barrier = InScene<CuttableBarrier>().Single();
                Vector3 focus = barrier.transform.position;
                cameraPosition = focus + barrier.transform.forward * 1.78f + Vector3.up * 0.24f;
                PlaceEye(cameraPosition, focus);
                return barrier;
            }
        }

        [UnityTest]
        public IEnumerator InvalidGrateLootStateLoadsBackup()
        {
            const string coinId = "salvage.equipment.grate_coin";
            yield return Load(Prototype, EnableLegacyGrateFixture);
            SaveAtCamp();
            string worldPath = Path.Combine(saveRoot, WorldId);
            string main = Path.Combine(worldPath, SaveFileStore.MainFile);
            string backup = Path.Combine(worldPath, SaveFileStore.BackupFile);
            string valid = File.ReadAllText(main);
            foreach (string fault in new[] { "recovered", "cargo", "floating", "opened grate cargo" })
            {
                SaveData invalid = SaveData.ParseJson(valid);
                if (fault is "cargo" or "opened grate cargo")
                {
                    CuttableBarrier barrier = InScene<CuttableBarrier>().Single();
                    bool opened = fault == "opened grate cargo";
                    invalid.cutBarriers = new[]
                    {
                        new CutBarrierSaveData
                        {
                            id = barrier.Id, seconds = opened ? barrier.CutSeconds : barrier.CutSeconds / 2f, opened = opened
                        }
                    };
                    SalvageDefinition definition = SalvageWorld.Find().FindObject(coinId).Definition;
                    invalid.economy.cargo = new[]
                    {
                        new CargoSaveData { id = coinId, definitionId = definition.id, value = definition.baseValue }
                    };
                }
                else if (fault == "recovered")
                    invalid.recoveredSalvage = new[] { coinId };
                else
                    invalid.salvagePositions = new[]
                    {
                        new SalvagePositionSaveData { id = coinId, x = -32f, y = -16f, z = -69f, floating = 2, balloonKg = 150f }
                    };
                File.WriteAllText(backup, valid);
                File.WriteAllText(main, JsonUtility.ToJson(invalid));

                yield return Load(Prototype, EnableLegacyGrateFixture);
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedBackup), fault);
                Assert.That(InScene<CuttableBarrier>().Single().Opened, Is.False);
                var world = SalvageWorld.Find();
                Assert.That(world.Authority.Get(coinId).Status, Is.EqualTo(SalvageStatus.InWorld));
                Assert.That(world.Economy.Cargo.Any(entry => entry.Id == coinId), Is.False);
            }
        }

        [UnityTest]
        public IEnumerator WinchDragsAnchorBreaksAndRestoresPositionBeforeNormalCarryAndBalloon()
        {
            const string id = "salvage.equipment.anchor";
            yield return Load(Prototype, EnableAllToolsForFixture);
            FreezeForEquipment();
            var world = SalvageWorld.Find();
            var carrier = vitals.GetComponent<SalvageCarrier>();
            SalvageObject anchor = world.FindObject(id);
            Collider body = anchor.GetComponent<Collider>();
            Vector3 focus = body.bounds.center;
            Vector3 original = anchor.transform.position;
            Vector3 eye = focus + new Vector3(0f, 0.8f, -3.25f);
            Gear.Select(DiverTool.Winch);
            PlaceEye(eye, focus);
            yield return Click(MouseButton.Left);
            Assert.That(Gear.Towed, Is.SameAs(anchor));
            Assert.That(carrier.TryGrab(anchor), Is.EqualTo(SalvageResult.Unavailable));
            PlaceEye(eye + Vector3.back * 1.45f, focus);
            for (int i = 0; i < 24; i++)
            {
                Vector3 previous = anchor.transform.position;
                yield return null;
                Assert.That(Vector3.Distance(previous, anchor.transform.position), Is.LessThanOrEqualTo(2f * Time.deltaTime + 0.0001f));
                Assert.That(Physics.OverlapBox(body.bounds.center, body.bounds.extents, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OfType<TerrainCollider>(), Is.Empty);
            }
            Assert.That(Gear.Towed, Is.SameAs(anchor));
            Assert.That(Vector3.Distance(anchor.transform.position, original), Is.GreaterThan(0.5f));

            var obstruction = GameObject.CreatePrimitive(PrimitiveType.Cube);
            obstruction.transform.position = (eye + Vector3.back * 1.45f + Gear.RopeEnd) * 0.5f;
            obstruction.transform.localScale = Vector3.one * 0.4f;
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Gear.Towed, Is.Null);
            UnityEngine.Object.Destroy(obstruction);
            yield return null;
            PlaceEye(eye + Vector3.back * 1.45f, anchor.GetComponent<Collider>().bounds.center);
            yield return Click(MouseButton.Left);
            Assert.That(Gear.Towed, Is.SameAs(anchor));
            long beforeDetach = Saves.SaveSequence;
            PlaceEye(eye + Vector3.back * 12f, anchor.transform.position);
            yield return null;
            Assert.That(Gear.Towed, Is.Null);
            Assert.That(world.Authority.Get(id).TowOwner, Is.Null);
            Vector3 moved = anchor.transform.position;
            yield return WaitForEquipmentSave(beforeDetach);
            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            world = SalvageWorld.Find();
            anchor = world.FindObject(id);
            Assert.That(anchor.transform.position.z, Is.EqualTo(moved.z).Within(0.05f));
            Assert.That(world.Authority.Get(id).TowOwner, Is.Null);
            carrier = vitals.GetComponent<SalvageCarrier>();
            Assert.That(carrier.TryGrab(anchor), Is.EqualTo(SalvageResult.Success));
            carrier.Release();
            SalvageObject cannon = world.FindObject("salvage.wreck.bronze_cannon.01");
            carrier.GiveBalloon(cannon.Definition.requiredLiftKg);
            Assert.That(carrier.TryAttachBalloon(cannon), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(world.Authority.TryBeginTow(carrier.PlayerId, cannon.SalvageId), Is.False);
        }

        [UnityTest]
        public IEnumerator TowableAnchorSettlesAndReloadsClearOfEdgeRidgeAndOverhang()
        {
            const string id = "salvage.equipment.anchor", fixtureCarrier = "fixture-carrier";
            const float ridgeHeight = 0.1f;
            Vector3 tileOrigin = new(-19f, -12f, -83f);
            Vector3 groundCenter = tileOrigin + new Vector3(2f, 0f, 2f);
            var tile = new TerrainData { heightmapResolution = 33, size = new Vector3(4f, 1f, 4f) };
            var heights = new float[33, 33];
            heights[22, 16] = ridgeHeight; // 0.75 m off center, across the middle of the front edge.
            tile.SetHeights(0, 0, heights);
            GameObject terrain = null;
            try
            {
                yield return Load(Prototype, loaded => AddFixture(loaded, false));
                var world = SalvageWorld.Find();
                SalvageObject anchor = world.FindObject(id);
                Bounds bounds = anchor.GetComponent<Collider>().bounds;
                Assert.That(world.Authority.TryGrab(fixtureCarrier, id, 100f), Is.EqualTo(SalvageResult.Success));
                anchor.transform.position += groundCenter - bounds.center + Vector3.up * (bounds.extents.y + 0.35f);
                yield return null;
                Assert.That(world.Authority.Release(fixtureCarrier), Is.EqualTo(SalvageResult.Success));
                for (int i = 0; i < 24; i++)
                {
                    yield return null;
                    AssertAboveRidge(anchor);
                }
                float settledY = anchor.transform.position.y;
                Assert.That(anchor.GetComponent<Collider>().bounds.min.y,
                    Is.EqualTo(groundCenter.y + ridgeHeight + 0.035f).Within(0.01f));
                SaveAtCamp();

                string main = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
                SaveData olderPose = SaveData.ParseJson(File.ReadAllText(main));
                olderPose.salvagePositions.Single(position => position.id == id).y -= 0.115f;
                File.WriteAllText(main, JsonUtility.ToJson(olderPose));
                yield return Load(Prototype, loaded => AddFixture(loaded, false));
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                anchor = SalvageWorld.Find().FindObject(id);
                AssertAboveRidge(anchor);
                Assert.That(anchor.transform.position.y, Is.EqualTo(settledY).Within(0.01f));

                File.WriteAllText(main, JsonUtility.ToJson(olderPose));
                yield return Load(Prototype, loaded => AddFixture(loaded, true));
                Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                anchor = SalvageWorld.Find().FindObject(id);
                Assert.That(Vector3.Distance(anchor.transform.position, anchor.HomePosition), Is.LessThan(0.03f),
                    "The terrain correction would hit the overhang, so the anchor should return home.");
            }
            finally
            {
                if (terrain != null)
                    UnityEngine.Object.Destroy(terrain);
                UnityEngine.Object.Destroy(tile);
            }

            void AddFixture(Scene loaded, bool withOverhang)
            {
                terrain = Terrain.CreateTerrainGameObject(tile);
                if (terrain.scene != loaded)
                    SceneManager.MoveGameObjectToScene(terrain, loaded);
                terrain.transform.position = tileOrigin;
                if (withOverhang)
                {
                    GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    if (roof.scene != loaded)
                        SceneManager.MoveGameObjectToScene(roof, loaded);
                    roof.transform.SetParent(terrain.transform, true);
                    roof.transform.position = groundCenter + Vector3.up * 0.44f;
                    roof.transform.localScale = new Vector3(0.6f, 0.12f, 0.6f);
                }
                Physics.SyncTransforms();
            }

            void AssertAboveRidge(SalvageObject item)
            {
                Physics.SyncTransforms();
                Bounds box = item.GetComponent<Collider>().bounds;
                Assert.That(box.min.y, Is.GreaterThan(groundCenter.y + ridgeHeight));
                Assert.That(Physics.OverlapBox(box.center, box.extents, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).OfType<TerrainCollider>(), Is.Empty);
            }
        }

        [UnityTest]
        public IEnumerator TowableAnchorStopsOnDeckSharingColliderWithOverhang()
        {
            const string id = "salvage.equipment.anchor", fixtureCarrier = "fixture-carrier";
            yield return Load(Prototype);
            Vector3 deck = new(-17f, -12f, -81f);
            const float roofHeight = 1.6f;
            var hullMesh = new Mesh
            {
                vertices = new Vector3[]
                {
                    new(-2f, 0f, -2f), new(-2f, 0f, 2f), new(2f, 0f, 2f), new(2f, 0f, -2f),
                    new(-2f, roofHeight, -2f), new(-2f, roofHeight, 2f), new(2f, roofHeight, 2f), new(2f, roofHeight, -2f)
                },
                triangles = new[] { 0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7 }
            };
            var hull = new GameObject("Deck and overhang in one collider");
            hull.transform.position = deck;
            var collider = hull.AddComponent<MeshCollider>();
            collider.sharedMesh = hullMesh;
            try
            {
                Physics.SyncTransforms();
                Assert.That(collider.Raycast(new Ray(deck + Vector3.up * 3f, Vector3.down), out RaycastHit roof, 4f), Is.True);
                Assert.That(roof.point.y, Is.EqualTo(deck.y + roofHeight).Within(0.01f));
                Assert.That(collider.Raycast(new Ray(deck + Vector3.up, Vector3.down), out RaycastHit floor, 2f), Is.True);
                Assert.That(floor.point.y, Is.EqualTo(deck.y).Within(0.01f));

                var world = SalvageWorld.Find();
                SalvageObject anchor = world.FindObject(id);
                Collider body = anchor.GetComponent<Collider>();
                Bounds bounds = body.bounds;
                Assert.That(world.Authority.TryGrab(fixtureCarrier, id, 100f), Is.EqualTo(SalvageResult.Success));
                anchor.transform.position += deck - bounds.center + Vector3.up * (bounds.extents.y + 0.55f);
                yield return null;
                Assert.That(world.Authority.Release(fixtureCarrier), Is.EqualTo(SalvageResult.Success));
                for (int i = 0; i < 24; i++)
                {
                    yield return null;
                    Physics.SyncTransforms();
                    Assert.That(body.bounds.min.y, Is.GreaterThanOrEqualTo(deck.y));
                }
                Assert.That(body.bounds.min.y, Is.EqualTo(deck.y + 0.035f).Within(0.01f));
            }
            finally
            {
                UnityEngine.Object.Destroy(hull);
                UnityEngine.Object.Destroy(hullMesh);
            }
        }

        private void FreezeForEquipment()
        {
            vitals.FreezeVitals = true;
            swim.enabled = false;
        }

        private IEnumerator WaitForEquipmentSave(long before)
        {
            for (int i = 0; i < 60 && Saves.SaveSequence <= before; i++)
                yield return null;
            Assert.That(Saves.SaveSequence, Is.GreaterThan(before), "The action should save through SaveManager.LateUpdate.");
        }

        private void PlaceEye(Vector3 eye, Vector3 target)
        {
            var view = vitals.GetComponentInChildren<Camera>().transform;
            Vector3 angles = Quaternion.LookRotation(target - eye).eulerAngles;
            vitals.GetComponent<FirstPersonLook>().SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            Place(player.transform.position + eye - view.position, player.transform.rotation);
        }

        private IEnumerator HoldEquipment(int frames)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            for (int i = 0; i < frames; i++)
                yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
        }

        [UnityTest]
        public IEnumerator WestCacheRaycastsAndCapsuleCrossTheTerrainStripAndPatch()
        {
            yield return Load(Prototype);
            var site = player.GetComponent<ExcavationTool>().HomeSite;
            var seabed = InScene<Seabed>().Single();
            var terrain = InScene<Terrain>().Single();
            var strip = InScene<MeshCollider>().Single(collider => collider.name == "West Cache Seabed Transition");
            var terrains = terrain.GetComponent<TerrainCollider>();
            Assert.That(site.ProfileChoice, Is.EqualTo(DigProfileChoice.C));
            Assert.That(reader.ProfileSite, Is.Null);
            Assert.That(site.State.GridVersion, Is.EqualTo(1));

            VerifyGround(-85f, -40f, null, inHole: true);
            VerifyGround(-91.95f, -46.95f, null, inHole: true);
            foreach (Vector2 edge in new[]
            {
                new Vector2(-92.06f, -39f), new Vector2(-75.94f, -39f),
                new Vector2(-84f, -47.06f), new Vector2(-84f, -30.94f),
                new Vector2(-93.70f, -48.78f), new Vector2(-74.27f, -29.35f)
            })
                VerifyGround(edge.x, edge.y, strip, inHole: true);
            VerifyGround(-93.81f, -42f, terrains, inHole: false);

            // The world query stays on the published collider while a queued dig is still on the authority grid.
            Vector3 aim = new(-85.75f, 0f, -39.75f);
            Assert.That(seabed.TryGetSeabedHeight(aim, out float before), Is.True);
            Assert.That(site.Dig(aim, player.GetComponent<ExcavationTool>().Shovel).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(site.TryGroundHeight(aim, out float lowered), Is.True);
            Assert.That(lowered, Is.LessThan(before));
            Assert.That(seabed.TryGetSeabedHeight(aim, out float pending), Is.True);
            Assert.That(pending, Is.EqualTo(before).Within(0.001f));
            site.RebuildAll();
            Assert.That(seabed.TryGetSeabedHeight(aim, out float published), Is.True);
            Assert.That(published, Is.EqualTo(lowered).Within(0.001f));

            float clearance = player.height / 2f - player.center.y + 0.05f;
            Vector3 next = new(-94.2f, 0f, -42f);
            Assert.That(seabed.TryGetSeabedHeight(next, out float startY), Is.True);
            next.y = startY + clearance;
            Place(next);
            for (int step = 1; step <= 32; step++)
            {
                next.x = -94.2f + step * 0.12f;
                Assert.That(seabed.TryGetSeabedHeight(next, out float ground), Is.True, next.ToString());
                next.y = ground + clearance;
                CollisionFlags hit = player.Move(next - player.transform.position);
                Assert.That(hit.HasFlag(CollisionFlags.Sides), Is.False, next.ToString());
                Assert.That(player.transform.position.x, Is.EqualTo(next.x).Within(0.05f));
            }

            void VerifyGround(float x, float z, Collider expected, bool inHole)
            {
                var point = new Vector3(x, -5f, z);
                var ray = new Ray(point, Vector3.down);
                Assert.That(terrains.Raycast(ray, out _, 100f), Is.EqualTo(!inHole), point.ToString());
                var hit = Physics.RaycastAll(ray, 100f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Where(candidate => seabed.IsGround(candidate.collider)).OrderBy(candidate => candidate.distance).First();
                if (expected != null)
                    Assert.That(hit.collider, Is.SameAs(expected));
                else
                    Assert.That(ExcavationSite.OwnerOf(hit.collider), Is.SameAs(site));
                Assert.That(seabed.TryGetSeabedHeight(point, out float y), Is.True);
                Assert.That(y, Is.EqualTo(hit.point.y).Within(0.05f));
            }
        }

        [UnityTest]
        public IEnumerator WestCacheFourToolsUseProfileCAndBoatDepositEmptiesTheSameStock()
        {
            yield return Load(Prototype, EnableAllToolsForFixture);
            var tool = player.GetComponent<ExcavationTool>();
            var site = tool.HomeSite;
            var seabed = InScene<Seabed>().Single();
            var look = vitals.GetComponent<FirstPersonLook>();
            Transform camera = vitals.GetComponentInChildren<Camera>().transform;
            vitals.FreezeVitals = true;
            swim.enabled = false;

            foreach (var (kind, x, z) in new[]
            {
                (ExcavationToolKind.Shovel, -88.75f, -43.75f),
                (ExcavationToolKind.Vacuum, -85.75f, -39.75f),
                (ExcavationToolKind.Jet, -82.75f, -38.75f),
                (ExcavationToolKind.Drill, -78.75f, -36.75f)
            })
            {
                if (tool.ActiveTool.kind != kind)
                    Assert.That(tool.SwitchTool(), Is.True);
                Assert.That(tool.ActiveTool.kind, Is.EqualTo(kind));
                var point = new Vector3(x, 0f, z);
                Assert.That(seabed.TryGetSeabedHeight(point, out float before), Is.True);
                point.y = before;
                Vector3 offset = new(0f, 1.55f, -0.33f);
                Place(point + offset - (camera.position - player.transform.position));
                look.SetView(0f, Mathf.Atan2(offset.y, -offset.z) * Mathf.Rad2Deg);
                yield return null;
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable), kind.ToString());
                Assert.That(tool.Site, Is.SameAs(site));
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                for (int frame = 0; frame < 54; frame++)
                    yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return null;
                Assert.That(site.TryGroundHeight(point, out float after), Is.True);
                Assert.That(after, Is.LessThan(before - 0.002f), kind.ToString());
            }

            long carried = site.Stock.Grams;
            Assert.That(carried, Is.Positive);
            Assert.That(site.Stock.DispersedGrams, Is.Positive);
            var deposit = InScene<SedimentDepositZone>().Single();
            var processor = InScene<BoatSedimentProcessor>().Single();
            look.SetView(0f, 0f);
            yield return AimAt(deposit.GetComponent<Collider>(), deposit);
            yield return Tap(Key.E);
            long transferred = Math.Min(carried, processor.State.CapacityGrams);
            Assert.That(site.Stock.Grams, Is.EqualTo(carried - transferred));
            Assert.That(site.Stock.DepositedGrams, Is.Zero);
            Assert.That(processor.State.RawGrams, Is.EqualTo(transferred));
        }

        [UnityTest]
        public IEnumerator WestCacheSedimentPaysForSluiceAndBothBatchesSurviveReloadWithoutDuplication()
        {
            yield return Load(Prototype);
            string path = Path.Combine(saveRoot, Saves.WorldId, SaveFileStore.MainFile);
            vitals.FreezeVitals = true;
            swim.enabled = false;
            var tool = player.GetComponent<ExcavationTool>();
            var boat = InScene<BoatSedimentProcessor>().Single();
            var deposit = InScene<SedimentDepositZone>().Single();
            var manual = Station(SedimentStation.Manual);
            var sluice = Station(SedimentStation.Sluice);
            var sales = Terminal(BoatTerminalKind.Sales);
            var shop = Terminal(BoatTerminalKind.Shop);
            Assert.That(sluice.IsLocked, Is.True);
            Assert.That(boat.TryStart(inventory, SedimentStation.Sluice), Is.False);

            const int batches = 1;
            long needed = (long)(batches * boat.CapacityLitres(SedimentStation.Manual) +
                boat.CapacityLitres(SedimentStation.Sluice)) * boat.Density;
            for (int i = 0; i < 640 && boat.State.RawGrams < needed; i++)
            {
                Vector3 point = tool.HomeSite.transform.position + new Vector3(2.5f + i % 32 * 0.25f, 0f, 3f + i / 32 * 0.3f);
                DigOutcome cut = tool.HomeSite.Dig(point, tool.Shovel);
                if (cut.Result == DigResult.Full || tool.Stock.Free == 0 || boat.State.RawGrams + tool.Stock.Grams >= needed)
                {
                    yield return AimAt(deposit.GetComponent<Collider>(), deposit);
                    yield return Tap(Key.E);
                    Assert.That(tool.Stock.Grams, Is.Zero);
                }
                yield return null;
            }
            long dug = boat.State.RawGrams;
            Assert.That(dug, Is.GreaterThanOrEqualTo(needed));

            for (int i = 0; i < batches; i++)
            {
                yield return AimAt(manual.GetComponent<Collider>(), manual);
                yield return Tap(Key.E);
                Assert.That(boat.State.Manual, Is.Not.Null);
                Assert.That(boat.State.Manual.duration, Is.EqualTo(24d));
                if (i == 0)
                {
                    var reserved = boat.State.Manual.outputs;
                    Saves.SaveOnExit();
                    yield return Load(Prototype);
                    Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                    boat = InScene<BoatSedimentProcessor>().Single();
                    manual = Station(SedimentStation.Manual);
                    sales = Terminal(BoatTerminalKind.Sales);
                    shop = Terminal(BoatTerminalKind.Shop);
                    vitals.FreezeVitals = true;
                    swim.enabled = false;
                    Assert.That(boat.State.Manual.outputs, Is.EqualTo(reserved));
                    Assert.That(boat.CanReveal(SedimentStation.Manual), Is.False);
                }
                // Leaving/taking no interaction does not interrupt the loaded batch.
                Place(Camp);
                yield return WaitForResults(boat, SedimentStation.Manual);
                yield return AimAt(manual.GetComponent<Collider>(), manual);
                yield return Tap(Key.E);
                Assert.That(boat.State.Manual, Is.Null);
                Assert.That(boat.TryCollect(inventory, SedimentStation.Manual), Is.False);
            }

            yield return AimAt(sales.GetComponent<Collider>(), sales);
            var economy = SalvageWorld.Find().Economy;
            Assert.That(sales.SellItem(inventory, "sediment.raw"), Is.EqualTo(EconomyResult.NotSellable));
            long firstSale = sales.SellAll(inventory);
            var equipment = boat.Equipment;
            Assert.That(firstSale, Is.GreaterThanOrEqualTo(equipment.At(2).price));
            Assert.That(sales.SellAll(inventory), Is.Zero);
            Assert.That(economy.Balance, Is.EqualTo(firstSale));
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Assert.That(shop.Buy(inventory, equipment), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.Buy(inventory, equipment), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(economy.Balance, Is.EqualTo(firstSale - equipment.At(2).price));

            sluice = Station(SedimentStation.Sluice);
            Assert.That(sluice.IsLocked, Is.False);
            yield return AimAt(sluice.GetComponent<Collider>(), sluice);
            yield return Tap(Key.E);
            for (int i = 0; i < 30; i++)
                yield return null;
            Saves.SaveOnExit();
            var saved = SaveData.ParseJson(File.ReadAllText(path));
            Assert.That(saved.sedimentProcessing.sluice.duration, Is.EqualTo(12d));
            Assert.That(saved.sedimentProcessing.sluice.elapsed, Is.GreaterThan(0d).And.LessThan(12d));
            Assert.That(SedimentSaveData.Balances(saved.excavationRegions, saved.playerStates[0].sediment,
                saved.sedimentProcessing), Is.True);

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            boat = InScene<BoatSedimentProcessor>().Single();
            sluice = Station(SedimentStation.Sluice);
            sales = Terminal(BoatTerminalKind.Sales);
            Assert.That(sluice.IsLocked, Is.False);
            Assert.That(boat.State.Sluice.outputs, Is.EqualTo(saved.sedimentProcessing.sluice.outputs));
            Assert.That(boat.State.Sluice.elapsed, Is.EqualTo(saved.sedimentProcessing.sluice.elapsed).Within(0.15d));
            yield return WaitForResults(boat, SedimentStation.Sluice);
            yield return AimAt(sluice.GetComponent<Collider>(), sluice);
            yield return Tap(Key.E);
            Assert.That(boat.TryCollect(inventory, SedimentStation.Sluice), Is.False);
            yield return AimAt(sales.GetComponent<Collider>(), sales);
            long secondSale = sales.SellAll(inventory);
            Assert.That(secondSale, Is.Positive);
            Assert.That(sales.SellAll(inventory), Is.Zero);
            Assert.That(boat.State.ProcessedGrams, Is.EqualTo(needed));
            Assert.That(boat.State.RawGrams, Is.EqualTo(dug - needed));
            long expectedBalance = firstSale - equipment.At(2).price + secondSale;
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(SalvageWorld.Find().Economy.Balance, Is.EqualTo(expectedBalance));
            Assert.That(InScene<BoatSedimentProcessor>().Single().State.Sluice, Is.Null);
            Assert.That(inventory.State.Bank.Items.Keys.Any(id => id.StartsWith("item.mineral.", StringComparison.Ordinal)), Is.False);

            SedimentProcessingStation Station(SedimentStation kind) =>
                InScene<SedimentProcessingStation>().Single(station => station.Kind == kind);
            BoatTerminal Terminal(BoatTerminalKind kind) => InScene<BoatTerminal>().Single(terminal => terminal.Kind == kind);

            IEnumerator WaitForResults(BoatSedimentProcessor processor, SedimentStation kind)
            {
                float deadline = Time.time + (float)processor.State.Batch(kind).duration + 4f;
                while (!processor.CanReveal(kind) && Time.time < deadline)
                    yield return null;
                Assert.That(processor.CanReveal(kind), Is.True, $"{kind} did not finish and persist.");
                var processing = SaveData.ParseJson(File.ReadAllText(path)).sedimentProcessing;
                var persistedBatch = kind == SedimentStation.Manual ? processing.manual : processing.sluice;
                Assert.That(persistedBatch, Is.Not.Null);
                Assert.That(persistedBatch.IsComplete, Is.True, $"{kind} became visible before completion was written.");
                Assert.That(persistedBatch.outputs, Is.EqualTo(processor.State.Batch(kind).outputs));
            }
        }

        [UnityTest]
        public IEnumerator FirstSolidHitSelectsTheSecondPatchAndItsStructureFootprintStaysPinned()
        {
            Vector3 origin = new(-70f, 0f, -42f);
            ExcavationSite patch = null;
            MeshCollider prop = null;
            yield return Load(Prototype, AddSecondPatch);
            var tool = player.GetComponent<ExcavationTool>();
            Physics.SyncTransforms();
            Assert.That(patch.Stock, Is.SameAs(tool.HomeSite.Stock));
            Assert.That(patch.IsLocked, Is.False);

            vitals.FreezeVitals = true;
            swim.enabled = false;
            var look = vitals.GetComponent<FirstPersonLook>();
            Transform camera = vitals.GetComponentInChildren<Camera>().transform;
            Vector3 center = origin + new Vector3(2f, 0f, 2f);
            const float pitch = 78f;
            Aim(center);
            yield return null;
            Assert.That(ExcavationSite.OwnerOf(prop), Is.Null);
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Outside), "Solid prop blocks the tool's ray.");
            Assert.That(patch.Dig(center, tool.Shovel).Result, Is.EqualTo(DigResult.NothingToDig));
            Assert.That(patch.State.Grid.HeightMm(16, 16), Is.Zero);

            Vector3 open = origin + new Vector3(0.75f, 0f, 0.75f);
            Aim(open);
            yield return null;
            Assert.That(tool.Site, Is.SameAs(patch));
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));

            void AddSecondPatch(Scene loaded)
            {
                var roots = loaded.GetRootGameObjects();
                var home = roots.SelectMany(root => root.GetComponentsInChildren<ExcavationTool>()).Single().HomeSite;
                var seabed = roots.SelectMany(root => root.GetComponentsInChildren<Seabed>()).Single();
                var terrain = roots.SelectMany(root => root.GetComponentsInChildren<Terrain>()).Single();
                Assert.That(seabed.TryGetSeabedHeight(origin, out float terrainY), Is.True);
                origin.y = terrainY + 0.55f;

                var other = new GameObject("Second test patch");
                other.SetActive(false);
                SceneManager.MoveGameObjectToScene(other, loaded);
                other.transform.position = origin;
                patch = other.AddComponent<ExcavationSite>();
                const int side = ExcavationGrid.ChunkCells + 1;
                var floor = Enumerable.Repeat(-900, side * side).ToArray();
                for (int z = 12; z <= 20; z++)
                for (int x = 12; x <= 20; x++)
                    floor[z * side + x] = 0;
                patch.Configure("excavation.test.second", 1, 1, 1, 125, 1000, home.Stock.CapacityGrams, null,
                    new int[floor.Length], floor);
                patch.ConfigureOcean(terrain, home.Profile, default, new Rect(origin.x, origin.z, 4f, 4f));
                var structure = GameObject.CreatePrimitive(PrimitiveType.Cube);
                structure.name = "Protected test prop";
                structure.transform.SetParent(other.transform, false);
                structure.transform.localPosition = new Vector3(2f, 0.3f, 2f);
                structure.transform.localScale = Vector3.one * 0.6f;
                structure.GetComponent<BoxCollider>().enabled = false;
                prop = structure.AddComponent<MeshCollider>();
                prop.sharedMesh = structure.GetComponent<MeshFilter>().sharedMesh;
                other.SetActive(true);
            }

            void Aim(Vector3 target)
            {
                Vector3 eye = target + new Vector3(0f, 1.55f, -1.55f / Mathf.Tan(pitch * Mathf.Deg2Rad));
                Place(eye - (camera.position - player.transform.position));
                look.SetView(0f, pitch);
            }
        }

        // These fixtures exercise geometry and salvage, independently of the player's bag limit.
        private const long LargeDigGeometryCapacityGrams = 100_000_000;

        [UnityTest]
        public IEnumerator LargeDigWideBrushCrossesChunkSeamsToFourMetresAndDiverCanExit()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            ExcavationSite site = RequireLargeDig();
            site.Stock.CapacityGrams = LargeDigGeometryCapacityGrams;
            site.ColliderCookBudgetPerFrame = 2;
            ExcavationGrid grid = site.State.Grid;
            Vector3 probe = new(-76f, 0f, 25f); // Clear of the kelp footings that constrain the new wall slope.
            Assert.That(site.TryGroundHeight(probe, out float originalY), Is.True);
            int lastCooks = site.ColliderCookCount;
            for (int i = 0; i < 24; i++)
            {
                Vector3 world = probe + Vector3.right * (i % 2 == 0 ? -0.4f : 0.4f);
                site.DigWide(world);
                yield return null;
                AssertFrame();
            }
            for (int i = 0; i < 100 && site.HasPendingRebuilds; i++)
            {
                yield return null;
                AssertFrame();
            }
            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.MaxRenderMeshesPreparedPerFrame, Is.InRange(1, 2));
            Assert.That(site.TryPublishedGroundHeight(new Ray(probe, Vector3.down), out float dugY), Is.True);
            Assert.That(originalY - dugY, Is.EqualTo(4f).Within(0.002f));
            Assert.That(site.Stock.Grams, Is.Positive.And.EqualTo(site.State.RemovedGrams));
            Assert.That(site.State.DispersedGrams, Is.Zero);

            // Enter below the original surface, swim across the chunk seam, then ascend out of the pit.
            Place(new Vector3(probe.x - 0.5f, originalY + 1f, probe.z));
            player.Move(Vector3.down * 3f);
            Assert.That(player.transform.position.y, Is.LessThan(originalY - 1.5f));
            Assert.That(player.Move(Vector3.right).HasFlag(CollisionFlags.Sides), Is.False);
            Assert.That(player.transform.position.x, Is.GreaterThan(probe.x));
            player.Move(Vector3.up * 3f);
            Assert.That(player.transform.position.y, Is.GreaterThan(originalY));

            void AssertFrame()
            {
                Assert.That(site.ColliderCookCount - lastCooks, Is.InRange(0, 2));
                lastCooks = site.ColliderCookCount;
                for (int i = -2; i <= 2; i++)
                {
                    Vector3 adjacent = probe + Vector3.right * (i * grid.Spacing / 4f);
                    Assert.That(site.TryPublishedGroundHeight(new Ray(adjacent, Vector3.down), out _), Is.True);
                }
                Vector3 local = site.ToLocal(probe);
                int x = Mathf.RoundToInt(local.x / 4f), z = Mathf.FloorToInt(local.z / 4f);
                MeshCollider west = site.transform.Find($"Excavation Chunk {x - 1},{z}").GetComponent<MeshCollider>();
                MeshCollider east = site.transform.Find($"Excavation Chunk {x},{z}").GetComponent<MeshCollider>();
                Vector3[] a = west.sharedMesh.vertices, b = east.sharedMesh.vertices;
                Mesh westRender = west.GetComponent<MeshFilter>().sharedMesh;
                Mesh eastRender = east.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] renderA = westRender.vertices, renderB = eastRender.vertices;
                Vector3[] normalsA = westRender.normals, normalsB = eastRender.normals;
                for (int row = 0; row <= ExcavationGrid.ChunkCells; row++)
                {
                    const int side = ExcavationGrid.ChunkCells + 1;
                    Assert.That(a[row * side + side - 1].y, Is.EqualTo(b[row * side].y));
                    Assert.That(renderA[row * side + side - 1].y, Is.EqualTo(renderB[row * side].y));
                    Assert.That(renderA[row * side + side - 1].y, Is.EqualTo(a[row * side + side - 1].y).Within(0.00001f));
                    Assert.That(normalsA[row * side + side - 1], Is.EqualTo(normalsB[row * side]));
                }
            }
        }

        [UnityTest]
        public IEnumerator LargeDigSaveRestoresPublishedGeometryAndKeepsStarterCoinCollected()
        {
            const string coinId = "salvage.large_dig.coin.01";
            yield return Load(Prototype);
            FreezeForEquipment();
            ExcavationSite site = RequireLargeDig();
            site.Stock.CapacityGrams = LargeDigGeometryCapacityGrams;
            var world = SalvageWorld.Find();
            SalvageObject coin = world.FindObject(coinId);
            var burial = coin.GetComponent<BuriedExcavationObject>();
            Vector3 focus = coin.GetComponent<Collider>().bounds.center;
            Assert.That(burial.IsExposed, Is.False);
            for (int i = 0; i < 3; i++)
                Assert.That(site.DigWide(focus).Result, Is.EqualTo(DigResult.Dug));
            site.RebuildAll();
            Assert.That(burial.IsExposed, Is.True);
            yield return AimAt(coin.GetComponent<Collider>(), coin);
            coin.Interact(inventory);
            Assert.That(world.Authority.Get(coinId).Status, Is.EqualTo(SalvageStatus.Collected));
            string itemId = coin.Definition.inventoryItemId;
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));
            coin.Interact(inventory);
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));
            var ray = new Ray(new Vector3(focus.x, 0f, focus.z), Vector3.down);
            Assert.That(site.TryPublishedGroundHeight(ray, out float cutY), Is.True);
            site.Stock.DepositAll();
            Saves.SaveOnExit();
            var snapshot = SaveData.ParseJson(File.ReadAllText(Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile)));
            var savedRegion = snapshot.excavationRegions.Single(region => region.regionId == site.RegionId);
            Assert.That(savedRegion.chunks.Length, Is.InRange(1, 9));
            Assert.That(SedimentSaveData.Balances(snapshot.excavationRegions, snapshot.playerStates[0].sediment,
                snapshot.sedimentProcessing), Is.True);

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            site = RequireLargeDig();
            Assert.That(site.TryPublishedGroundHeight(ray, out float restoredY), Is.True);
            Assert.That(restoredY, Is.EqualTo(cutY).Within(0.001f));
            Assert.That(site.ColliderCookCount, Is.EqualTo(site.State.Grid.ChunksX * site.State.Grid.ChunksZ));
            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.IsExposed(coinId), Is.True);
            world = SalvageWorld.Find();
            Assert.That(world.Authority.Get(coinId).Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(world.FindObject(coinId).gameObject.activeSelf, Is.False);
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator LargeDigWithAFullBagLeavesTheSurfaceAndRemovedMassUnchanged()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            var site = RequireLargeDig();
            var tool = player.GetComponent<ExcavationTool>();
            var point = new Vector3(-76f, 0f, 25f);
            Assert.That(tool.SelectEquipmentSlot(0), Is.True);
            Assert.That(site.TryGroundHeight(point, out point.y), Is.True);
            PlaceEye(point + new Vector3(-0.65f, 1.55f, 0f), point);
            yield return null;
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));
            Assert.That(tool.DisplaySite, Is.SameAs(site));
            // Fill the real bag capacity with a cut elsewhere in the same region.
            Assert.That(site.DigWide(point + Vector3.right * 6f).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(site.State.HasDigCapacity(site.Stock), Is.False);
            var ray = new Ray(new Vector3(point.x, 0f, point.z), Vector3.down);
            Assert.That(site.TryPublishedGroundHeight(ray, out float publishedBefore), Is.True);
            long removedBefore = site.State.RemovedGrams;
            long carriedBefore = site.Stock.Grams;

            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            for (int frame = 0; frame < 60; frame++)
                yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;

            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Full));
            Assert.That(inventory.LastMessage, Is.EqualTo("Dolu"));
            Assert.That(tool.ShowOverflowNotice, Is.False);
            Assert.That(site.State.RemovedGrams, Is.EqualTo(removedBefore));
            Assert.That(site.Stock.Grams, Is.EqualTo(carriedBefore));
            Assert.That(site.State.DispersedGrams, Is.Zero);
            Assert.That(site.TryGroundHeight(point, out float groundAfter), Is.True);
            Assert.That(groundAfter, Is.EqualTo(point.y));
            Assert.That(site.TryPublishedGroundHeight(ray, out float publishedAfter), Is.True);
            Assert.That(publishedAfter, Is.EqualTo(publishedBefore));
        }

        [UnityTest]
        public IEnumerator LargeDigMountedCrabCrossesNorthStripWhileDigging()
        {
            Time.captureDeltaTime = 1f / DigBalanceFps;
            yield return Load(Prototype);
            Assert.That(Saves.IsIsolatedSaveRoot && Saves.LoadResult == SaveLoadResult.Missing, Is.True);
            FreezeForEquipment();

            var site = RequireLargeDig();
            var growth = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            const int level = CreatureGrowthDefinition.RideLevel;
            SalvageWorld.Find(scene).Economy.Restore(new EconomySaveData
            {
                upgrades = new[] { new UpgradeLevelSaveData { upgradeId = growth.id, level = level } }
            });
            Vector3 deploy = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            Assert.That(site.TryGroundHeight(deploy, out deploy.y), Is.True);
            PlaceEye(deploy + new Vector3(-0.65f, 1.55f, 0f), deploy);
            var commands = player.GetComponent<ExcavationTool>().Companions;
            Assert.That(commands.TryDeploy(growth, out string message), Is.True, message);
            Assert.That(commands.TryOrder(growth, CompanionOrder.Wait, out message), Is.True, message);
            var crab = commands.Get(growth.kind);

            Vector3 start = site.transform.position + new Vector3(8f, 0f, 53f);
            Assert.That(site.TryGroundHeight(start, out start.y), Is.True);
            start.y += 0.025f;
            crab.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
            Vector3 seat = start + Vector3.up * 1.1f;
            PlaceEye(seat - Vector3.right * 2.7f, seat);
            swim.enabled = true;
            Assert.That(crab.TryMount(out message), Is.True, message);
            yield return null;

            // Cross the x=20 m seam at the reported stall and the following x=24 m seam.
            const float finishX = 24.1f;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            for (int frame = 0; frame < 6 * DigBalanceFps && site.ToLocal(crab.transform.position).x < finishX; frame++)
                yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());

            Vector3 finish = site.ToLocal(crab.transform.position);
            if (finish.x < finishX)
                Assert.Fail($"The mounted crab stopped at {finish:F3}. {DescribeRideStall(crab, growth.At(level).walkSpeed)}");
            Assert.That(finish.z, Is.EqualTo(53f).Within(0.05f));
            Assert.That(crab.IsRidden, Is.True);
            Assert.That(crab.Stock.Grams, Is.GreaterThan(0));
        }

        private string DescribeRideStall(CreatureCompanion crab, float topSpeed)
        {
            // Recreate the first forward step from rest and report the ground and capsule hits independently.
            Vector3 feet = crab.transform.position;
            Vector3 heading = Vector3.ProjectOnPlane(crab.transform.forward, Vector3.up).normalized;
            Vector3 next = feet + heading * (topSpeed / (0.45f * DigBalanceFps * DigBalanceFps));
            const float probe = ExcavationSite.LargeDigDepthMm / 1000f + 0.42f;
            var seabed = InScene<Seabed>().Single();
            var landing = Physics.RaycastAll(next + Vector3.up * probe, Vector3.down, 120f + probe,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Where(hit => hit.normal.y > 0 && seabed.IsGround(hit.collider)).OrderBy(hit => hit.distance).FirstOrDefault();
            if (landing.collider != null)
                next.y = Mathf.Max(landing.point.y + 0.025f, feet.y - 5f / DigBalanceFps);
            Vector3 movement = next - feet;
            var hits = Physics.CapsuleCastAll(feet + Vector3.up * 1.33f, feet + Vector3.up * 1.35f, 1.25f,
                movement.normalized, movement.magnitude, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            string contacts = string.Join(", ", hits.Select(hit =>
                $"{hit.collider.name} d={hit.distance:F4} y={hit.point.y:F3} ny={hit.normal.y:F3}"));
            return $"Landing: {landing.collider?.name ?? "none"} y={landing.point.y:F3} ny={landing.normal.y:F3}. Sweep: [{contacts}].";
        }

        private ExcavationSite RequireLargeDig()
        {
            ExcavationSite site = InScene<ExcavationSite>().SingleOrDefault(candidate => candidate.RegionId == ExcavationSite.LargeDigRegionId);
            Assert.That(site, Is.Not.Null, "Rebuild Prototype_CoralGardens with the 64 m Large Dig variant.");
            Assert.That(site.State.Grid.ChunksX, Is.EqualTo(16));
            Assert.That(site.UsesArcadeMasks, Is.True);
            Assert.That(site.DiscardsOverflow, Is.False);
            return site;
        }

        private const int DigBalanceFps = 60;
        private const int DigBalanceRateSeconds = 10;
        private const int DigBalanceFillLimitSeconds = 300;
        private const int DigBalanceCrabRideFillLimitSeconds = 330;
        private const int DigBalanceFieldApproachFrames = 4 * DigBalanceFps;
        private const int DigBalanceMinPartialStrips = 3;
        private const double DigBalanceMinPartialFraction = 0.4d;
        private const double DigBalanceMinFieldRateRatio = 0.95d;
        // Three 48 m hand passes at the same pace as the short rate sample.
        private const int DigBalanceHandLaneSeconds = 24;
        private static readonly float[] DigBalanceHandLaneOffsets = { 0f, -2.5f, 2.5f };
        private static readonly (string Tier, int Litres)[] DigBalanceBags = { ("I", 600), ("II", 1200), ("III", 2400) };
        private static readonly (int Level, DigBalanceMode Mode, (int Min, int Max)? FillTarget)[] DigBalanceRows =
        {
            (1, DigBalanceMode.Hand, (20, 30)),
            (2, DigBalanceMode.Hand, (35, 45)),
            (3, DigBalanceMode.Hand, (50, 70)),
            (4, DigBalanceMode.Field, (120, 180)),
            (5, DigBalanceMode.Ride, (180, 300)),
            (5, DigBalanceMode.Field, null)
        };
        private static readonly Vector2Int[] DigBalanceFieldRatePads =
        {
            new(38, 11), new(41, 21), new(47, 21), new(50, 11), new(47, 33),
            new(41, 33), new(38, 39), new(38, 45), new(44, 45), new(39, 51)
        };

        private enum DigBalanceMode { Hand, Field, Ride }
        private enum DigBalanceWindow { Stroke, Rate, Fill }

        private sealed class DigBalanceSample
        {
            public long CapacityGrams, StockGrams, Ticks, FirstDigGrams;
            public long? FillStartGrams;
            public int SiteDigs, RideDigs, Density, SkippedFieldPads, SkippedBlockedStrips, RideTurns, FillStrips, FreshRideDigs;
            public double Litres, FirstDigLitres, FillElapsedSeconds;
            public float Interval;
            public double? FillSeconds;
            public string Failure, FillStopReason;
            public readonly List<string> BlockerNames = new();
        }

        private sealed class DigBalanceMeasurementException : Exception
        {
            public DigBalanceMeasurementException(string message) : base(message) { }
        }

        [UnityTest]
        [Explicit("ATL-D06.3.1-C1: opt-in digging balance report for the full Coral Gardens scene.")]
        [Category("Report")]
        public IEnumerator LargeDigBalanceAcrossCreatureLevels()
        {
            float previousCapture = Time.captureDeltaTime;
            float previousTimeScale = Time.timeScale;
            Time.captureDeltaTime = 1f / DigBalanceFps;
            Time.timeScale = 1f;
            try
            {
                var summary = new List<string>
                {
                    "Species | Level | Mode | Capacity (L) | Stroke (L) | L/s | Target | Est. fill (s) | Measured fill (s) | Status"
                };
                var failures = new List<string>();
                var fieldAtFour = new Dictionary<int, (double StrokeLitres, double RateLitres)>();
                foreach (int slot in GrowthCreatureSlots)
                foreach (var (level, digMode, fillTarget) in DigBalanceRows)
                {
                    bool crab = slot == 0;
                    string species = crab ? "crab" : "snail";
                    bool hand = digMode == DigBalanceMode.Hand;
                    bool ride = digMode == DigBalanceMode.Ride;
                    string mode = digMode.ToString().ToLowerInvariant();
                    string method = hand ? "handAimSweep2mps"
                        : ride ? (crab ? "rideSnakeHeld" : "rideForwardHeld") : "fieldDigOrderFreshPads";
                    bool compareField = !fillTarget.HasValue;
                    string fillTargetText = fillTarget is { } range ? $"{range.Min}-{range.Max}" : "-";
                    string target = compareField ? "≥ L4 L/tick, ≥ 95% L4 L/s" : $"{fillTargetText} s";
                    string prefix = $"species={species} level={level} mode={mode} targetFillS={fillTargetText}";
                    if (hand)
                    {
                        var (tier, litres) = DigBalanceBags[level - 1];
                        prefix += $" bagId=upgrade.sediment_carry bagTier={tier} bagL={litres}";
                    }
                    string summaryRow = $"{species} | {level} | {mode}";
                    var stroke = new DigBalanceSample();
                    var rate = new DigBalanceSample();
                    var fill = new DigBalanceSample();
                    var samples = new (DigBalanceWindow Window, DigBalanceSample Sample)[]
                    {
                        (DigBalanceWindow.Stroke, stroke), (DigBalanceWindow.Rate, rate), (DigBalanceWindow.Fill, fill)
                    };
                    var rowFailures = new List<string>();
                    foreach (var (window, sample) in samples)
                    {
                        yield return CaptureDigBalanceFailure(MeasureLargeDigBalance(slot, level, digMode, window, sample), sample);
                        if (sample.Failure != null && (window != DigBalanceWindow.Fill || !compareField))
                            rowFailures.Add($"{window} {sample.Failure}");
                        if (window == DigBalanceWindow.Rate)
                        {
                            string report = sample.Failure == null
                                ? FormattableString.Invariant($"[DigBalanceRate] {prefix} method={method} rateLps={sample.StockGrams / (double)sample.Density / DigBalanceRateSeconds:F3} status=PASS")
                                : $"[DigBalanceRate] {prefix} method={method} status=FAIL reason={sample.Failure}";
                            Debug.Log(report);
                            TestContext.WriteLine(report);
                        }
                    }
                    if (rate.Failure == null && fill.Failure == null && fill.CapacityGrams != rate.CapacityGrams)
                    {
                        fill.Failure = $"Capacity changed between rate ({rate.CapacityGrams} g) and fill ({fill.CapacityGrams} g).";
                        if (!compareField)
                            rowFailures.Add(fill.Failure);
                    }
                    string measuredFill = "-";
                    string fillDetails = $" fillMeasured=unavailable fillMeasuredS=- fillStartGrams={fill.FillStartGrams?.ToString() ?? "-"}";
                    double? fillTime = null;
                    if (fill.Failure is string fillFailure)
                    {
                        if (fill.FillStartGrams.HasValue)
                            fillDetails += FormattableString.Invariant($" fillElapsedS={fill.FillElapsedSeconds:F3} fillCollectedL={fill.StockGrams / (double)fill.Density:F3}");
                        fillDetails += $" fillStop=\"{fillFailure}\"";
                    }
                    else if (fill.FillSeconds is double seconds)
                    {
                        fillTime = seconds;
                        measuredFill = FormattableString.Invariant($"{seconds:F3}");
                        fillDetails = $" fillMeasured=actual fillMeasuredS={measuredFill} fillStartGrams={fill.FillStartGrams}";
                    }
                    else if (fill.FillStopReason is string fillStopReason)
                    {
                        double fillRate = fill.StockGrams / (double)fill.Density / fill.FillElapsedSeconds;
                        double remaining = (fill.CapacityGrams - fill.StockGrams) / (fill.Density * fillRate);
                        fillTime = fill.FillElapsedSeconds + remaining;
                        measuredFill = FormattableString.Invariant($"partial → {fillTime:F3}");
                        fillDetails = FormattableString.Invariant($" fillMeasured=partial fillMeasuredS=- fillStartGrams={fill.FillStartGrams} fillElapsedS={fill.FillElapsedSeconds:F3} fillCollectedL={fill.StockGrams / (double)fill.Density:F3} fillRateLps={fillRate:F3} fillRemainingEstS={remaining:F3} fillTotalEstS={fillTime:F3}") +
                            $" fillStop=\"{fillStopReason}\"";
                    }
                    if (compareField)
                        fillDetails += " fillStatus=info";
                    if (crab && ride)
                    {
                        fillDetails += $" skippedBlockedStrips={fill.SkippedBlockedStrips} rateSkippedBlockedStrips={rate.SkippedBlockedStrips}";
                        string blockers = string.Join(", ", fill.BlockerNames.Concat(rate.BlockerNames).Distinct());
                        if (blockers.Length > 0)
                            fillDetails += $" blocker=\"{blockers.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
                    }
                    if (fillTarget is { } measuredTarget && fillTime is double checkedFill &&
                        (checkedFill < measuredTarget.Min || checkedFill > measuredTarget.Max))
                        rowFailures.Add(FormattableString.Invariant($"Fill {checkedFill:F3} s is outside {target}."));
                    if (rate.Failure != null)
                    {
                        WriteRow($"{prefix} method={method}{fillDetails}", summaryRow + $" | - | - | - | {target} | - | {measuredFill}", rowFailures);
                        continue;
                    }
                    var site = RequireLargeDig();
                    var boat = InScene<BoatSedimentProcessor>().Single();
                    using var serializedBoat = new SerializedObject(boat);
                    var settings = (BoatSedimentDefinition)serializedBoat.FindProperty("definition").objectReferenceValue;
                    var distribution = settings.otherRegions.Single(region => region.regionId == site.RegionId);
                    double pricePerLitre = (1d - distribution.wastePermille / 1000d) *
                        distribution.yields.Sum(entry => (double)entry.unitsPerKiloLitre * entry.mineral.price) / 1000d;
                    double sieveRate = boat.CapacityLitres(SedimentStation.Manual) / (double)settings.sieveSeconds;
                    double chuteRate = boat.CapacityLitres(SedimentStation.Sluice) / (double)settings.sluiceSeconds;
                    int density = rate.Density;
                    double capacity = rate.CapacityGrams / (double)density;
                    double? strokeVolume = stroke.Failure != null ? null :
                        (crab ? stroke.FirstDigLitres : stroke.Litres / stroke.Ticks);
                    string strokeLitres = strokeVolume is double volume ? FormattableString.Invariant($"{volume:F3}") : "-";
                    double rateLitres = rate.StockGrams / (double)density / DigBalanceRateSeconds;
                    if (digMode == DigBalanceMode.Field && level == CreatureGrowthDefinition.CommandLevel && strokeVolume is double fieldVolume)
                        fieldAtFour[slot] = (fieldVolume, rateLitres);
                    if (compareField)
                    {
                        if (!fieldAtFour.TryGetValue(slot, out var baseline))
                            rowFailures.Add("No valid level 4 field stroke and rate samples.");
                        else
                        {
                            double minRate = baseline.RateLitres * DigBalanceMinFieldRateRatio;
                            target = FormattableString.Invariant($"≥ {baseline.StrokeLitres:F3} L/tick, ≥ {minRate:F3} L/s");
                            prefix += FormattableString.Invariant($" targetStrokeL={baseline.StrokeLitres:F3} targetRateLps={minRate:F3}");
                            if (strokeVolume is double measuredStroke && measuredStroke < baseline.StrokeLitres)
                                rowFailures.Add(FormattableString.Invariant($"Field volume {measuredStroke:F3} L is below the level 4 volume of {baseline.StrokeLitres:F3} L."));
                            if (rateLitres < minRate)
                                rowFailures.Add(FormattableString.Invariant($"Field rate {rateLitres:F3} L/s is below 95% of the level 4 rate ({minRate:F3} L/s)."));
                        }
                    }
                    double estimatedFill = capacity / rateLitres;
                    if (hand && fillTarget is { } handTarget && (estimatedFill < handTarget.Min || estimatedFill > handTarget.Max))
                        rowFailures.Add(FormattableString.Invariant($"Bag fill estimate {estimatedFill:F3} s is outside {target}."));
                    double income = rateLitres * 60d * pricePerLitre;
                    int bagTrips = (int)Math.Ceiling(capacity / DigBalanceBags[0].Litres);
                    string line = prefix + FormattableString.Invariant($" capacityL={capacity:0.###} strokeL={strokeLitres} rateLps={rateLitres:F3} fillS={estimatedFill:F3}") +
                        FormattableString.Invariant($" strokes={rate.Ticks} interval={rate.Interval:F3} method={method} incomePerMin={income:F3} moneyPerL={pricePerLitre:F6} sieveS={capacity / sieveRate:F3} chuteS={capacity / chuteRate:F3} bagTrips={bagTrips}") +
                        fillDetails;
                    if (digMode == DigBalanceMode.Field)
                        line += $" fillSkippedPads={fill.SkippedFieldPads}";
                    if (level == CreatureGrowthDefinition.RideLevel && (digMode == DigBalanceMode.Field || crab && ride))
                        line += $" fillStrips={fill.FillStrips}";
                    if (crab && ride)
                        line += $" rateFreshBites={rate.FreshRideDigs} fillFreshBites={fill.FreshRideDigs} fillTurns={fill.RideTurns}";
                    if (!crab && stroke.Failure == null)
                        line += FormattableString.Invariant($" perSecondL={stroke.Litres:F3} strokeTicks={stroke.Ticks}");
                    if (crab && ride && stroke.Failure == null)
                    {
                        bool massMatches = stroke.StockGrams == stroke.FirstDigGrams;
                        if (stroke.Ticks != 1 || stroke.SiteDigs != 1 || stroke.RideDigs != 1 || !massMatches)
                            rowFailures.Add("One mounted crab press must apply and credit one dig.");
                        line += FormattableString.Invariant($" singlePressDigs={stroke.SiteDigs} singlePressRideDigs={stroke.RideDigs} singlePressStockL={stroke.StockGrams / (double)density:F3} singlePressMassMatches={(massMatches ? "true" : "false")}");
                    }
                    WriteRow(line, summaryRow + FormattableString.Invariant($" | {capacity:0.###} | {strokeLitres} | {rateLitres:F3} | {target} | {estimatedFill:F3} | {measuredFill}"), rowFailures);
                }

                string table = string.Join("\n", summary);
                Debug.Log(table);
                TestContext.WriteLine(table);
                if (failures.Count > 0)
                    Assert.Fail("Invalid dig balance rows:\n" + string.Join("\n", failures));

                void WriteRow(string line, string tableRow, List<string> rowFailures)
                {
                    string status = rowFailures.Count == 0 ? "PASS" : "FAIL";
                    line += $" status={status}";
                    if (rowFailures.Count > 0)
                    {
                        string reason = string.Join(" | ", rowFailures).Replace('\r', ' ').Replace('\n', ' ');
                        line += $" reason=\"{reason.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"";
                        failures.Add(line);
                    }
                    string report = "[DigBalance] " + line;
                    Debug.Log(report);
                    TestContext.WriteLine(report);
                    summary.Add($"{tableRow} | {status}");
                }
            }
            finally
            {
                SaveManager.TestSaveRoot = saveRoot;
                Time.captureDeltaTime = previousCapture;
                Time.timeScale = previousTimeScale;
            }
        }

        private static IEnumerator CaptureDigBalanceFailure(IEnumerator measurement, DigBalanceSample sample)
        {
            using var cleanup = measurement as IDisposable;
            while (sample.Failure == null)
            {
                object next;
                try
                {
                    if (!measurement.MoveNext())
                        yield break;
                    next = measurement.Current;
                }
                catch (DigBalanceMeasurementException failure)
                {
                    sample.Failure = failure.Message;
                    yield break;
                }
                yield return next is IEnumerator nested ? CaptureDigBalanceFailure(nested, sample) : next;
            }
        }

        private static void RequireDigBalance(bool condition, string message)
        {
            if (!condition)
                throw new DigBalanceMeasurementException(message);
        }

        private IEnumerator MeasureLargeDigBalance(int slot, int level, DigBalanceMode mode, DigBalanceWindow window, DigBalanceSample sample)
        {
            string caseRoot = Path.Combine(saveRoot, $"dig-balance-{slot}-{level}-{mode}-{window}");
            SaveManager.TestSaveRoot = caseRoot;
            yield return Load(Prototype);
            var saves = Saves;
            RequireDigBalance(saves.IsIsolatedSaveRoot && saves.ResolvedSaveRoot == Path.GetFullPath(caseRoot) &&
                saves.LoadResult == SaveLoadResult.Missing, "The scene did not load with an empty isolated save root.");
            RequireDigBalance(Mathf.Abs(Time.deltaTime - 1f / DigBalanceFps) <= 0.00001f, "The frame step must be 1/60 s.");
            FreezeForEquipment();
            var site = RequireLargeDig();
            var grid = site.State.Grid;
            sample.Density = site.State.DensityKgPerM3;
            bool crab = slot == 0;
            bool hand = mode == DigBalanceMode.Hand;
            bool ride = mode == DigBalanceMode.Ride;
            bool field = mode == DigBalanceMode.Field;
            bool fieldFill = field && window == DigBalanceWindow.Fill;
            bool strictFieldFill = fieldFill && level == CreatureGrowthDefinition.RideLevel;
            bool wideFieldFill = fieldFill && (crab || strictFieldFill);
            bool repeatFieldPads = fieldFill && !wideFieldFill;
            bool snakeRide = crab && ride && window != DigBalanceWindow.Stroke;
            bool shortPress = crab && window == DigBalanceWindow.Stroke;
            if (!field && !snakeRide)
                RequireDigBalance(HasFreshSand(6f, 59f, 44f, 53f), "The original tool lane must have fresh sand.");
            float sizeX = grid.CellsX * grid.Spacing, sizeZ = grid.CellsZ * grid.Spacing;
            var fieldPads = wideFieldFill ? FillPads().ToArray() : DigBalanceFieldRatePads;
            int fieldTargetIndex = -1;
            int? fieldStripZ = null;
            long fieldStripStartGrams = 0, fieldPadStartGrams = 0;
            string lastFieldFailure = null;
            const float edgeMargin = 5f, rideInset = 8f, stripSpacing = 2.25f;
            const int dryStrikeLimit = 4;
            var rideCuts = snakeRide ? new List<Vector2>() : null;
            var rideStrips = snakeRide ? new List<float>() : null;
            var seabed = snakeRide ? InScene<Seabed>().Single() : null;
            Vector3 origin = site.transform.position;
            float rideWest = origin.x + rideInset, rideEast = origin.x + sizeX - rideInset;
            int rideStripIndex = 0;
            int rideFrame = 0, resumeRideFrame = 1, lastFreshBiteFrame = 0, lastRideProgressFrame = 0;
            float rideYaw = 90f, closestToLegEnd = float.PositiveInfinity;
            Vector3 rideLegEnd = default;
            bool turningRide = false, crossingRideStrip = false;
            (bool Forward, Key Steering) rideKeys = (false, Key.None);
            var dig = player.GetComponent<ExcavationTool>();
            var commands = hand ? null : dig.Companions;
            var growth = inventory.Content.FindGrowth(crab ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum);
            var upgrades = new List<UpgradeLevelSaveData> { new() { upgradeId = growth.id, level = level } };
            if (growth.ownership != null)
                upgrades.Add(new UpgradeLevelSaveData { upgradeId = growth.ownership.id, level = CreatureGrowthDefinition.OwnershipLevel });
            if (hand)
            {
                var bag = inventory.Content.FindUpgrade(UpgradeStat.SedimentCarry);
                RequireDigBalance(bag?.At(level)?.value == DigBalanceBags[level - 1].Litres,
                    $"SedimentCarry tier {DigBalanceBags[level - 1].Tier} must hold {DigBalanceBags[level - 1].Litres} L.");
                upgrades.Add(new UpgradeLevelSaveData { upgradeId = bag.id, level = level });
            }
            SalvageWorld.Find(scene).Economy.Restore(new EconomySaveData { upgrades = upgrades.ToArray() });
            RequireDigBalance(dig.CreatureLevel(growth) == level, "The requested creature level was not applied.");

            Vector3 start = field ? FieldTarget(DigBalanceFieldRatePads[0])
                : site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            AimAtSand(start);
            CreatureCompanion actor = null;
            if (hand)
            {
                RequireDigBalance(dig.SelectEquipmentSlot(slot) && dig.ActiveTool?.kind == growth.kind &&
                    dig.HeldCreatureLevel(growth) == level, "The requested hand tool could not be equipped.");
                sample.Interval = site.IntervalSeconds(dig.ActiveTool);
            }
            else
            {
                RequireDigBalance(commands.TryDeploy(growth, out string message), message);
                actor = commands.Get(growth.kind);
                if (ride)
                {
                    RequireDigBalance(commands.TryOrder(growth, CompanionOrder.Wait, out message), message);
                    if (snakeRide)
                    {
                        Physics.SyncTransforms();
                        // Leave extra space at the north rim for the structures beside the excavation.
                        for (float z = origin.z + sizeZ - rideInset - 3f; z >= origin.z + rideInset; z -= stripSpacing)
                        {
                            Collider blocker = FindRideBlocker(new Vector3(rideWest, origin.y, z), new Vector3(rideEast, origin.y, z));
                            if (blocker == null)
                                rideStrips.Add(z);
                            else
                                RecordBlockedRideStrip(blocker);
                        }
                        RequireDigBalance(rideStrips.Count > 0, "No clear Large Dig strip for the mounted crab.");
                        start = new Vector3(rideWest, origin.y, rideStrips[0]);
                        rideLegEnd = new Vector3(rideEast, origin.y, rideStrips[0]);
                    }
                    Vector3 heading = snakeRide ? RideHeading(rideYaw) : Vector3.right;
                    Vector3 seatAim = PlaceCompanion(start, heading) + Vector3.up * 1.1f;
                    PlaceEye(seatAim - heading * 2.7f, seatAim);
                    swim.enabled = true;
                    RequireDigBalance(actor.TryMount(out message), message);
                }
                sample.Interval = growth.At(level).digInterval;
            }

            SedimentStock stock = hand ? dig.Stock : actor.Stock;
            sample.CapacityGrams = stock.CapacityGrams;
            site.Dug += RecordDig;
            dig.RideDug += RecordRideDig;
            int measuredFrames = 0;
            try
            {
                long expectedCapacity = hand ? (long)DigBalanceBags[level - 1].Litres * sample.Density :
                    growth.At(level).CompanionCapacityGrams;
                RequireDigBalance(sample.CapacityGrams > 0 && sample.CapacityGrams == expectedCapacity,
                    $"Expected {expectedCapacity} g at the requested tier, got {sample.CapacityGrams} g.");
                if (window != DigBalanceWindow.Fill)
                    stock.CapacityGrams = long.MaxValue / 4;
                if (field)
                {
                    do
                    {
                        RequireDigBalance(TryOrderNextFieldDig(out string failure), failure);
                        for (int frame = 0; actor.State == CompanionState.MovingToTarget && frame < DigBalanceFieldApproachFrames; frame++)
                            yield return null;
                        if (actor.State == CompanionState.Digging)
                            break;
                        SkipFieldPad(actor.Reason ?? "approach timed out", routeFailure: true);
                    } while (fieldFill);
                }
                else
                    yield return null;
                if (hand)
                    RequireDigBalance(dig.DisplaySite == site && dig.Target == ExcavationTarget.Diggable,
                        $"The initial hand aim did not resolve to Large Dig sand ({dig.Target}).");
                if (window == DigBalanceWindow.Fill)
                    sample.FillStartGrams = stock.Grams;
                RequireDigBalance(stock.Grams == 0 && site.State.RemovedGrams == 0, "The measurement must start with empty stock and fresh sand.");

                long firstCommand = site.State.LastCommandId;
                int rateFrames = DigBalanceRateSeconds * DigBalanceFps;
                int fillSecondsLimit = hand ? DigBalanceHandLaneSeconds * DigBalanceHandLaneOffsets.Length :
                    snakeRide ? DigBalanceCrabRideFillLimitSeconds : DigBalanceFillLimitSeconds;
                int limit = window switch
                {
                    DigBalanceWindow.Rate => rateFrames,
                    DigBalanceWindow.Fill => fillSecondsLimit * DigBalanceFps,
                    _ => shortPress ? Mathf.CeilToInt(2f * sample.Interval * DigBalanceFps) : DigBalanceFps
                };
                Vector3 lastRideSample = start;
                int? fieldApproachFrame = null;
                if (ride && !snakeRide && window != DigBalanceWindow.Stroke)
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                if (!field)
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                string exhaustedFillRoute = null;
                for (int frame = 1; frame <= limit; frame++)
                {
                    if (hand && window != DigBalanceWindow.Stroke)
                    {
                        const int laneFrames = DigBalanceHandLaneSeconds * DigBalanceFps;
                        int lane = (frame - 1) / laneFrames;
                        float distance = 2f * ((frame - 1) % laneFrames) / DigBalanceFps;
                        if (lane % 2 != 0)
                            distance = 2f * DigBalanceHandLaneSeconds - distance;
                        AimAtSand(start + new Vector3(distance, 0f, DigBalanceHandLaneOffsets[lane]));
                    }
                    if (snakeRide && !SteerRideCourse(frame))
                    {
                        RequireDigBalance(window == DigBalanceWindow.Fill, "The crab exhausted the test route before the rate sample ended.");
                        exhaustedFillRoute = "The crab exhausted the planned test strips.";
                        break;
                    }
                    yield return null;
                    measuredFrames = frame;

                    if (ride && (actor == null || !actor.IsRidden))
                        throw new DigBalanceMeasurementException($"The ride ended at frame {frame}.");
                    if (shortPress && !field && frame == 1)
                        InputSystem.QueueStateEvent(mouse, new MouseState());
                    // A field order repeats by itself. Its first contact is the one-stroke sample.
                    if (shortPress && field && sample.SiteDigs > 0)
                        break;
                    if (window == DigBalanceWindow.Fill && !site.State.HasDigCapacity(stock))
                    {
                        bool reportedFull = mode switch
                        {
                            DigBalanceMode.Hand => dig.Target == ExcavationTarget.Full,
                            DigBalanceMode.Field => actor.Reason == "Dolu",
                            _ => inventory.LastMessage?.Contains("Dolu", StringComparison.Ordinal) == true
                        };
                        if (reportedFull)
                        {
                            sample.FillSeconds = frame / (double)DigBalanceFps;
                            break;
                        }
                    }
                    if (field)
                    {
                        if (actor.State == CompanionState.Digging)
                            fieldApproachFrame = null;
                        else if (fieldApproachFrame is not int approachStart || actor.State != CompanionState.MovingToTarget ||
                                 frame - approachStart >= DigBalanceFieldApproachFrames)
                        {
                            if (actor.State == CompanionState.Waiting && actor.Reason != "Çalışma alanı tamamlandı")
                                SkipFieldPad(actor.Reason ?? "stopped before digging", routeFailure: true);
                            else if (fieldApproachFrame.HasValue && actor.State == CompanionState.MovingToTarget)
                                SkipFieldPad("approach timed out", routeFailure: true);
                            else if (strictFieldFill)
                                RequireDigBalance(stock.Grams > fieldPadStartGrams,
                                    $"Field pad {fieldPads[fieldTargetIndex]} yielded no sediment.");
                            // Both windows pay for a new order and approach after the first work point.
                            if (window != DigBalanceWindow.Stroke && frame < limit)
                            {
                                if (!TryOrderNextFieldDig(out string failure))
                                {
                                    RequireDigBalance(strictFieldFill, failure);
                                    exhaustedFillRoute = failure;
                                    break;
                                }
                                fieldApproachFrame = frame;
                            }
                        }
                    }
                    if (ride && !snakeRide && window == DigBalanceWindow.Rate && frame % DigBalanceFps == 0)
                    {
                        RequireDigBalance(actor.transform.position.x - lastRideSample.x > grid.Spacing,
                            $"Forward input stopped reaching new sand at frame {frame}.");
                        lastRideSample = actor.transform.position;
                    }
                    if (ride && !snakeRide && window == DigBalanceWindow.Fill && frame == rateFrames)
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                }

                sample.Ticks = site.State.LastCommandId - firstCommand;
                sample.StockGrams = stock.Grams;
                RequireDigBalance(sample.Ticks > 0 && sample.StockGrams > 0, "No sediment was collected from Large Dig.");
                if (!ride || !shortPress)
                    RequireDigBalance(sample.StockGrams == site.State.RemovedGrams, "Collected mass differs from the mass removed from Large Dig.");
                if (shortPress && !ride)
                    RequireDigBalance(sample.SiteDigs == 1, $"The one-stroke window recorded {sample.SiteDigs} contacts.");
                if (snakeRide && window == DigBalanceWindow.Rate)
                    RequireDigBalance(sample.FreshRideDigs > 0 && limit - lastFreshBiteFrame < DryRideFrames(),
                        $"No fresh Large Dig bite in the last {dryStrikeLimit} strike intervals.");
                if (window == DigBalanceWindow.Fill)
                {
                    RequireDigBalance(stock.CapacityGrams == sample.CapacityGrams, "The stock capacity changed during the fill window.");
                    if (!sample.FillSeconds.HasValue)
                    {
                        RequireDigBalance(exhaustedFillRoute != null,
                            $"Reached the {fillSecondsLimit} s limit with {stock.Grams / (double)sample.Density:F1} L without filling or exhausting the test route.");
                        double collectedFraction = sample.StockGrams / (double)sample.CapacityGrams;
                        RequireDigBalance(collectedFraction >= DigBalanceMinPartialFraction && sample.FillStrips >= DigBalanceMinPartialStrips,
                            $"{exhaustedFillRoute} Collected {collectedFraction:P1} and completed {sample.FillStrips} productive strips. " +
                            $"A partial requires at least {DigBalanceMinPartialFraction:P0} and {DigBalanceMinPartialStrips} strips.");
                        sample.FillStopReason = exhaustedFillRoute;
                    }
                }
            }
            finally
            {
                site.Dug -= RecordDig;
                dig.RideDug -= RecordRideDig;
                if (window == DigBalanceWindow.Fill)
                {
                    sample.FillElapsedSeconds = measuredFrames / (double)DigBalanceFps;
                    sample.StockGrams = stock.Grams;
                }
                else
                    stock.CapacityGrams = sample.CapacityGrams;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                if (field)
                    commands.TryOrder(growth, CompanionOrder.Wait, out _);
                if (ride && actor != null)
                    actor.TryDismount(force: true);
            }

            IEnumerable<Vector2Int> FillPads()
            {
                const int inset = 5, spacing = 6;
                for (int z = inset; z <= sizeZ - inset; z += spacing)
                for (int x = inset; x <= sizeX - inset; x += spacing)
                    yield return new Vector2Int(x, z);
            }

            Vector3 FieldTarget(Vector2Int pad)
            {
                float offset = grid.Spacing * 0.5f;
                return site.transform.position + new Vector3(pad.x + offset, 0f, pad.y + offset);
            }

            bool TryOrderNextFieldDig(out string failure)
            {
                int lastIndex = repeatFieldPads ? fieldTargetIndex + fieldPads.Length : fieldPads.Length - 1;
                while (fieldTargetIndex < lastIndex)
                {
                    Vector2Int pad = fieldPads[++fieldTargetIndex % fieldPads.Length];
                    if (strictFieldFill && pad.y != fieldStripZ)
                    {
                        CompleteFieldStrip();
                        fieldStripZ = pad.y;
                    }
                    Vector3 target = FieldTarget(pad);
                    Vector3 local = site.ToLocal(target);
                    float halfWidth = fieldFill && crab ? 1.25f : 3f;
                    // The snail can repeat the same shallow work pads. TryOrder still previews the live cut on every visit.
                    if (fieldTargetIndex < fieldPads.Length &&
                        !HasFreshSand(local.x - halfWidth, local.x + halfWidth, local.z - halfWidth, local.z + halfWidth))
                    {
                        SkipFieldPad("no fresh sand under the work area");
                        continue;
                    }

                    Vector3 heading = Vector3.right;
                    if (wideFieldFill)
                    {
                        heading = new[] { Vector3.right, Vector3.left, Vector3.forward, Vector3.back }.FirstOrDefault(ClearApproach);
                        if (heading == Vector3.zero)
                        {
                            SkipFieldPad("no open approach");
                            continue;
                        }
                    }

                    PlaceCompanion(target - heading * 2.5f, heading);
                    AimAtSand(target);
                    if (commands.TryOrder(growth, CompanionOrder.Dig, out string message))
                    {
                        fieldPadStartGrams = stock.Grams;
                        failure = null;
                        return true;
                    }
                    SkipFieldPad(message, routeFailure: true);

                    bool ClearApproach(Vector3 direction)
                    {
                        for (float distance = 1f; distance <= 2.5f; distance += 0.5f)
                        {
                            Vector3 step = local - direction * distance;
                            if (!HasFreshSand(step.x - 0.5f, step.x + 0.5f, step.z - 0.5f, step.z + 0.5f))
                                return false;
                        }
                        return true;
                    }
                }

                if (strictFieldFill)
                    CompleteFieldStrip();
                failure = $"The field route exhausted its planned pads after {sample.SkippedFieldPads} skips. {lastFieldFailure}";
                return false;
            }

            void CompleteFieldStrip()
            {
                if (stock.Grams > fieldStripStartGrams)
                    sample.FillStrips++;
                fieldStripStartGrams = stock.Grams;
            }

            void SkipFieldPad(string reason, bool routeFailure = false)
            {
                lastFieldFailure = $"Field target {fieldTargetIndex + 1} at {fieldPads[fieldTargetIndex % fieldPads.Length]}: {reason}.";
                RequireDigBalance(fieldFill && !(strictFieldFill && routeFailure), lastFieldFailure);
                sample.SkippedFieldPads++;
            }

            bool SteerRideCourse(int frame)
            {
                rideFrame = frame;
                Vector3 position = actor.transform.position;
                Vector3 local = site.ToLocal(position);
                RequireDigBalance(local.x >= edgeMargin && local.x <= sizeX - edgeMargin &&
                    local.z >= edgeMargin && local.z <= sizeZ - edgeMargin,
                    $"The crab reached the {edgeMargin:0} m edge margin at {local}.");
                Vector3 heading = RideHeading(rideYaw);
                Vector3 toEnd = rideLegEnd - position;
                float remaining = Vector3.Dot(toEnd, heading);
                bool advanced = remaining < closestToLegEnd - 0.25f;
                if (advanced)
                {
                    closestToLegEnd = remaining;
                    lastRideProgressFrame = frame;
                }
                if (frame - lastRideProgressFrame >= 3 * DigBalanceFps)
                {
                    RequireDigBalance(!turningRide && rideKeys.Forward, $"The crab turn stalled toward {site.ToLocal(rideLegEnd)} at {local}.");
                    Collider blocker = actor.LastRideSweepBlocker;
                    RequireDigBalance(blocker != null, $"The crab stalled toward {site.ToLocal(rideLegEnd)} at {local} without a prop blocking its drive sweep.");
                    RecordBlockedRideStrip(blocker);
                    return AdvanceRideStrip(frame, blocked: true);
                }

                // Brake before the waypoint, then turn in place to a perpendicular connector or the next strip.
                if (!turningRide && frame >= resumeRideFrame && remaining <= 0.55f)
                {
                    if (crossingRideStrip)
                    {
                        BeginRideStrip(rideLegEnd, frame);
                        return true;
                    }
                    RequireDigBalance(lastFreshBiteFrame >= resumeRideFrame, $"No fresh crab bite along the strip ending at {local}.");
                    sample.FillStrips++;
                    return AdvanceRideStrip(frame);
                }

                float yaw = Bearing(actor.transform.forward);
                if (turningRide)
                {
                    float error = Mathf.DeltaAngle(yaw, rideYaw);
                    if (Mathf.Abs(error) > 11f)
                    {
                        QueueRideKeys(false, error > 0f ? Key.D : Key.A);
                        return true;
                    }
                    // Release the turn key before the target yaw so the mount can brake in place.
                    turningRide = false;
                    resumeRideFrame = frame + Mathf.CeilToInt(0.25f * DigBalanceFps);
                }
                if (frame < resumeRideFrame)
                {
                    QueueRideKeys(false, Key.None);
                    return true;
                }
                // A stationary block is handled by the progress watchdog. A moving strip must keep yielding fresh sand.
                RequireDigBalance(!advanced || crossingRideStrip || frame - Math.Max(lastFreshBiteFrame, resumeRideFrame) < DryRideFrames(),
                    $"No fresh crab bite after {dryStrikeLimit} strike intervals at {local}.");
                // Aim along the strip with a lateral correction so small steering errors do not accumulate.
                Vector3 lookAhead = heading * 6f + Vector3.ProjectOnPlane(toEnd, heading);
                float correction = Mathf.DeltaAngle(yaw, Bearing(lookAhead));
                QueueRideKeys(true, Mathf.Abs(correction) < 3f ? Key.None : correction > 0f ? Key.D : Key.A);
                return true;
            }

            bool AdvanceRideStrip(int frame, bool blocked = false)
            {
                if (++rideStripIndex >= rideStrips.Count)
                    return false;
                Vector3 startOfStrip = new(rideLegEnd.x, origin.y, rideStrips[rideStripIndex]);
                if (!blocked && FindRideBlocker(actor.transform.position, startOfStrip) == null)
                    BeginRideLeg(startOfStrip, 180f, frame, crossing: true);
                else
                {
                    // Relocate only between strips when an obstacle prevents driving the connector.
                    PlaceCompanion(startOfStrip, RideHeading(Bearing(actor.transform.forward)));
                    BeginRideStrip(startOfStrip, frame);
                }
                return true;
            }

            void BeginRideStrip(Vector3 startOfStrip, int frame)
            {
                bool atEast = startOfStrip.x == rideEast;
                startOfStrip.x = atEast ? rideWest : rideEast;
                BeginRideLeg(startOfStrip, atEast ? 270f : 90f, frame, crossing: false);
            }

            void BeginRideLeg(Vector3 end, float yaw, int frame, bool crossing)
            {
                rideLegEnd = end;
                rideYaw = yaw;
                crossingRideStrip = crossing;
                turningRide = true;
                sample.RideTurns++;
                closestToLegEnd = float.PositiveInfinity;
                lastRideProgressFrame = frame;
                QueueRideKeys(false, Key.None);
            }

            void RecordBlockedRideStrip(Collider blocker)
            {
                sample.SkippedBlockedStrips++;
                sample.BlockerNames.Add(blocker.name);
            }

            Collider FindRideBlocker(Vector3 startOfLeg, Vector3 endOfLeg)
            {
                // Match the mounted crab's body capsule and sample the support height along the leg.
                const float radius = 1.25f, height = 2.6f;
                float distance = Vector3.ProjectOnPlane(endOfLeg - startOfLeg, Vector3.up).magnitude;
                int steps = Mathf.Max(1, Mathf.CeilToInt(distance / 0.5f));
                for (int step = 0; step <= steps; step++)
                {
                    Vector3 feet = Vector3.Lerp(startOfLeg, endOfLeg, step / (float)steps);
                    if (!site.TryGroundHeight(feet, out feet.y))
                        throw new DigBalanceMeasurementException($"Ride clearance probe left Large Dig at {feet}.");
                    feet.y += 0.025f;
                    Vector3 low = feet + Vector3.up * (radius + 0.08f);
                    Vector3 high = feet + Vector3.up * (height - radius);
                    foreach (Collider hit in Physics.OverlapCapsule(low, high, radius, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                        if (!seabed.IsGround(hit) && !hit.transform.IsChildOf(actor.transform) && !hit.transform.IsChildOf(player.transform))
                            return hit;
                }
                return null;
            }

            int DryRideFrames() => dryStrikeLimit * (Mathf.CeilToInt(sample.Interval * DigBalanceFps) + 1);

            static Vector3 RideHeading(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;

            static float Bearing(Vector3 direction) => Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;

            bool IsFreshRideBite(Vector3 point)
            {
                var position = new Vector2(point.x, point.z);
                return !rideCuts.Any(cut => (position - cut).sqrMagnitude < 1f);
            }

            void QueueRideKeys(bool forward, Key steering)
            {
                if (rideKeys == (forward, steering))
                    return;
                rideKeys = (forward, steering);
                Key[] keys = (forward, steering) switch
                {
                    (true, Key.None) => new[] { Key.W },
                    (true, _) => new[] { Key.W, steering },
                    (false, Key.None) => Array.Empty<Key>(),
                    _ => new[] { steering }
                };
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            }

            Vector3 PlaceCompanion(Vector3 feet, Vector3 heading)
            {
                RequireDigBalance(site.TryGroundHeight(feet, out feet.y), $"The companion start is outside Large Dig at {feet}.");
                feet.y += 0.025f;
                actor.transform.SetPositionAndRotation(feet, Quaternion.LookRotation(heading));
                return feet;
            }

            bool HasFreshSand(float minX, float maxX, float minZ, float maxZ)
            {
                for (int z = Mathf.CeilToInt(minZ / grid.Spacing); z <= Mathf.FloorToInt(maxZ / grid.Spacing); z++)
                for (int x = Mathf.CeilToInt(minX / grid.Spacing); x <= Mathf.FloorToInt(maxX / grid.Spacing); x++)
                    if (grid.HeightMm(x, z) != grid.BaseMm(x, z) || grid.HeightMm(x, z) <= grid.HardTopMm(x, z))
                        return false;
                return true;
            }

            void AimAtSand(Vector3 point)
            {
                if (!site.TryGroundHeight(point, out point.y))
                    throw new DigBalanceMeasurementException($"The aim point is outside Large Dig at {point}.");
                PlaceEye(point + new Vector3(-0.65f, 1.55f, 0f), point);
            }

            void RecordDig(DigOutcome outcome, Vector3 point)
            {
                if (sample.SiteDigs++ == 0)
                {
                    sample.FirstDigGrams = outcome.Grams;
                    sample.FirstDigLitres = outcome.VolumeLitres;
                }
                sample.Litres += outcome.VolumeLitres;
            }

            void RecordRideDig(CreatureCompanion rider, DigOutcome outcome, Vector3 point, Vector3 normal)
            {
                if (rider != actor)
                    return;
                sample.RideDigs++;
                if (snakeRide && outcome.CarriedGrams > 0 && site.Contains(point) && IsFreshRideBite(point))
                {
                    rideCuts.Add(new Vector2(point.x, point.z));
                    if (!turningRide && !crossingRideStrip && rideFrame >= resumeRideFrame)
                    {
                        lastFreshBiteFrame = rideFrame;
                        sample.FreshRideDigs++;
                    }
                }
            }
        }

        [UnityTest]
        public IEnumerator StarterCrabEarnsAndBuysLevelTwoThroughLargeDigAndTheBoat()
        {
            yield return Load(Prototype);
            FreezeForEquipment();
            var site = RequireLargeDig();
            var dig = player.GetComponent<ExcavationTool>();
            var growth = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var economy = SalvageWorld.Find().Economy;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var deposit = InScene<SedimentDepositZone>().Single();
            var sieve = InScene<SedimentProcessingStation>().Single(station => station.Kind == SedimentStation.Manual);
            var sales = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales);
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            int price = growth.At(2).price;
            long batchGrams = (long)boat.CapacityLitres(SedimentStation.Manual) * boat.Density;
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(economy.Level(growth.id), Is.EqualTo(1));
            Assert.That(dig.SelectEquipmentSlot(0), Is.True);
            Assert.That(dig.ActiveTool, Is.SameAs(dig.Shovel));
            Assert.That(boat.State.RawGrams, Is.Zero);
            Assert.That(dig.Stock.Grams, Is.Zero);

            int nextSpot = 0;
            int bites = 0;
            dig.Dug += (definition, outcome, _) =>
            {
                Assert.That(definition, Is.SameAs(dig.Shovel));
                Assert.That(dig.DisplaySite, Is.SameAs(site));
                Assert.That(outcome.Result, Is.EqualTo(DigResult.Dug));
                bites++;
            };
            for (int batch = 0; batch < 8 && economy.Balance < price; batch++)
            {
                while (boat.State.RawGrams + dig.Stock.Grams < batchGrams && nextSpot < 400)
                {
                    // Fresh sand in the west strip, outside the central buried loads.
                    // 160 spots fit the west strip; later batches re-dig them deeper.
                    int spot = nextSpot++ % 160;
                    var point = new Vector3(-84f + spot % 10, 0f, 22f + spot / 10);
                    Assert.That(site.TryGroundHeight(point, out point.y), Is.True);
                    PlaceEye(point + new Vector3(0f, 1.55f, -0.65f), point);
                    yield return null;
                    if (dig.DisplaySite != site || dig.Target != ExcavationTarget.Diggable)
                        continue;

                    int before = bites;
                    InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                    for (int frame = 0; frame < 60 && bites == before; frame++)
                        yield return null;
                    InputSystem.QueueStateEvent(mouse, new MouseState());
                    yield return null;
                    Assert.That(bites, Is.EqualTo(before + 1), $"The crab should bite the sand at {point}.");
                }

                Assert.That(dig.Stock.Grams, Is.Positive);
                vitals.GetComponent<FirstPersonLook>().SetView(0f, 0f);
                yield return AimAt(deposit.GetComponent<Collider>(), deposit);
                yield return Tap(Key.E);
                Assert.That(dig.Stock.Grams, Is.Zero);
                Assert.That(boat.State.RawGrams, Is.GreaterThanOrEqualTo(batchGrams));
                yield return AimAt(sieve.GetComponent<Collider>(), sieve);
                yield return Tap(Key.E);
                Assert.That(boat.State.Manual, Is.Not.Null);
                float deadline = Time.time + (float)boat.State.Manual.duration + 4f;
                while (!boat.CanReveal(SedimentStation.Manual) && Time.time < deadline)
                    yield return null;
                Assert.That(boat.CanReveal(SedimentStation.Manual), Is.True);
                yield return Tap(Key.E);
                Assert.That(boat.State.Manual, Is.Null);

                yield return AimAt(sales.GetComponent<Collider>(), sales);
                long balance = economy.Balance;
                long earned = sales.SellAll(inventory);
                Assert.That(earned, Is.Positive);
                Assert.That(economy.Balance, Is.EqualTo(balance + earned));
            }

            yield return AimAt(shop.GetComponent<Collider>(), shop);
            long funds = economy.Balance;
            Assert.That(funds, Is.GreaterThanOrEqualTo(price), $"Earned after {bites} real crab bites.");
            Assert.That(shop.BuyGrowth(inventory, growth, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.EqualTo(funds - price));
            Assert.That(economy.Level(growth.id), Is.EqualTo(2));
            Assert.That(dig.HeldCreatureLevel(growth), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator RenewableSalvageStillSellsAfterTheStarterCrabHitsDepletedSand()
        {
            const string spawnId = "spawn.gold_coin.01";
            yield return Load(Prototype, loaded =>
            {
                var fixture = loaded.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<SalvageSpawnPoint>())
                    .Single(candidate => candidate.PointId == spawnId);
                // Resume a seed that rolls crafting scrap first and then three coins.
                fixture.Restore(new SpawnPointSaveData { pointId = spawnId, active = true, generation = 1, seed = 5 });
            });
            FreezeForEquipment();
            var site = RequireLargeDig();
            var dig = player.GetComponent<ExcavationTool>();
            var point = new Vector3(-76f, 0f, 25f);
            site.Stock.CapacityGrams = LargeDigGeometryCapacityGrams;
            for (int i = 0; i < 24; i++)
                site.DigWide(point + Vector3.right * (i % 2 == 0 ? -0.4f : 0.4f));
            Assert.That(site.Dig(point, dig.Shovel).Result, Is.EqualTo(DigResult.NothingToDig).Or.EqualTo(DigResult.HardLayer));

            var economy = SalvageWorld.Find().Economy;
            var spawn = InScene<SalvageSpawnPoint>().Single(candidate => candidate.PointId == spawnId);
            var sales = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Sales);
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.State.RawGrams, Is.Zero);
            Assert.That(economy.Balance, Is.Zero);

            string previousId = null;
            for (int generation = 1; generation <= 4; generation++)
            {
                Assert.That(spawn.Active, Is.True);
                Assert.That(spawn.Generation, Is.EqualTo(generation));
                SalvageObject item = spawn.Current;
                string itemId = item.Definition.inventoryItemId;
                bool reservedScrap = generation == 1;
                Assert.That(itemId, Is.EqualTo(reservedScrap ? "item.scrap" : "item.gold_coin"));
                long expectedSale = reservedScrap ? 0 : item.Definition.baseValue;
                Assert.That(item.SalvageId, Is.Not.EqualTo(previousId));
                previousId = item.SalvageId;
                Vector3 center = item.GetComponent<Collider>().bounds.center;
                PlaceEye(center + new Vector3(-1.8f, 0.6f, 0f), center);
                yield return null;
                Assert.That(interactor.Current, Is.SameAs(item));
                yield return Tap(Key.E);
                Assert.That(spawn.Active, Is.False);
                Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(1));

                vitals.GetComponent<FirstPersonLook>().SetView(0f, 0f);
                yield return AimAt(sales.GetComponent<Collider>(), sales);
                long balance = economy.Balance;
                long earned = sales.SellAll(inventory);
                Assert.That(earned, Is.EqualTo(expectedSale), $"Generation {generation} ({itemId}).");
                Assert.That(economy.Balance, Is.EqualTo(balance + earned));
                Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(1));
                Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.Zero);
                Assert.That(boat.State.ProcessedGrams, Is.Zero);
                if (generation == 4)
                    break;

                Place(spawn.transform.position + Vector3.up * 60f);
                spawn.ExpireTimer();
                yield return null;
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator EquippedVacuumUncoversLargeDigHoardAndKeepsBalloonAttachmentOnReload()
        {
            const string id = "salvage.large_dig.hoard.01";
            yield return Load(Prototype, EnableAllToolsForFixture);
            FreezeForEquipment();
            var site = RequireLargeDig();
            site.Stock.CapacityGrams = LargeDigGeometryCapacityGrams;
            var world = SalvageWorld.Find();
            SalvageObject hoard = world.FindObject(id);
            var burial = hoard.GetComponent<BuriedExcavationObject>();
            var carrier = player.GetComponent<SalvageCarrier>();
            Bounds loadBounds = hoard.GetComponent<Collider>().bounds;
            Vector3 point = loadBounds.center;
            var tool = player.GetComponent<ExcavationTool>();
            Assert.That(tool.SwitchTool(), Is.True);
            Assert.That(tool.ActiveTool, Is.SameAs(tool.Vacuum));
            Assert.That(site.TryGroundHeight(point, out float originalY), Is.True);
            carrier.GiveBalloon(250f);
            const float shallowDepth = 2.7f, handCut = 0.02f;
            var vacuum = tool.ActiveTool;
            float depthPerTick = vacuum.ArcadeBrush(0f, 0f).Depth;
            Vector3 shallowAim = point + Vector3.left * 0.2f;
            // Fast-forward the bulk of the cut through the equipped vacuum's real brush and sediment ledger.
            // Finish each stage through held input against the published collider.
            int shallowTicks = Mathf.FloorToInt((shallowDepth - handCut) / depthPerTick);
            for (int tick = 0; tick < shallowTicks; tick++)
                site.Dig(shallowAim, vacuum);
            yield return WaitForPublication();
            Assert.That(CurrentDepth(), Is.LessThan(shallowDepth));
            yield return FinishCut(shallowAim, () => CurrentDepth() >= shallowDepth);
            Assert.That(site.State.DispersedGrams, Is.Zero);
            Assert.That(site.Stock.Grams, Is.EqualTo(site.State.RemovedGrams));
            Assert.That(CurrentDepth(), Is.InRange(shallowDepth, 2.75f));
            Assert.That(carrier.TryAttachBalloon(hoard, "front"), Is.EqualTo(SalvageResult.Unavailable),
                "A published 2.7 m cut still leaves the hoard buried.");

            // Put a solid obstruction inside the lift sweep and away from the vacuum's aim.
            var blocker = new GameObject("Hoard lift clearance blocker").AddComponent<BoxCollider>();
            blocker.transform.SetParent(hoard.transform, worldPositionStays: true);
            blocker.transform.position = new Vector3(point.x + loadBounds.extents.x * 0.75f, loadBounds.max.y + 0.75f, point.z);
            blocker.size = Vector3.one * 0.2f;
            Physics.SyncTransforms();

            using var authored = new SerializedObject(burial);
            Bounds liftFootprint = authored.FindProperty("liftFootprint").boundsValue;
            liftFootprint.center = burial.transform.TransformPoint(liftFootprint.center);
            float clearanceY = liftFootprint.center.y;
            // Four overlapping aims keep each corner of the footprint in the full-depth disc.
            var sections = new List<Bounds>();
            foreach (int z in new[] { -1, 1 })
            foreach (int x in new[] { -1, 1 })
            {
                Vector3 offset = new(x * liftFootprint.extents.x * 0.5f, 0f, z * liftFootprint.extents.z * 0.5f);
                sections.Add(new Bounds(liftFootprint.center + offset, liftFootprint.size * 0.5f));
            }
            int deepTicks = Mathf.CeilToInt(4f / depthPerTick) + 1;
            foreach (Bounds section in sections)
            {
                for (int tick = 0; tick < deepTicks && site.ExposedFraction(section, clearanceY + handCut) < 1f; tick++)
                    site.Dig(section.center, vacuum);
                Assert.That(site.ExposedFraction(section, clearanceY + handCut), Is.EqualTo(1f));
            }
            yield return WaitForPublication();
            Assert.That(burial.ExposureFraction, Is.LessThan(1f), "The equipped hold should clear the final layer.");
            foreach (Bounds section in sections)
                if (site.ExposedFraction(section, clearanceY) < 1f)
                    yield return FinishCut(section.center, () => site.ExposedFraction(section, clearanceY) == 1f);
            Assert.That(burial.ExposureFraction, Is.EqualTo(1f));
            Assert.That(carrier.TryAttachBalloon(hoard, "front"), Is.EqualTo(SalvageResult.Unavailable),
                "A solid obstruction still blocks the fully uncovered load.");

            blocker.enabled = false;
            Place(new Vector3(point.x, loadBounds.max.y + 1.5f, point.z));
            Vector3 liftStart = new(point.x, loadBounds.max.y + 0.03f, point.z);
            var liftExtents = new Vector3(loadBounds.extents.x, 0.015f, loadBounds.extents.z);
            Assert.That(Physics.BoxCast(liftStart, liftExtents, Vector3.up, out RaycastHit hit, Quaternion.identity,
                1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True);
            Assert.That(hit.collider, Is.SameAs(player), "The diver must be standing in the lift sweep.");
            for (int i = 0; i < 90 && !burial.IsExposed; i++)
                yield return null;
            Assert.That(burial.IsExposed, Is.True, "The diver alone must not keep the published load buried.");
            Assert.That(carrier.TryAttachBalloon(hoard, "front"), Is.EqualTo(SalvageResult.Success));
            Assert.That(world.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.InWorld));
            site.Stock.DepositAll();
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            world = SalvageWorld.Find();
            hoard = world.FindObject(id);
            carrier = player.GetComponent<SalvageCarrier>();
            Assert.That(hoard.NeedsExcavation, Is.False);
            Assert.That(world.Authority.Get(id).Attachments.Count, Is.EqualTo(1));
            carrier.GiveBalloon(250f);
            Assert.That(carrier.TryAttachBalloon(hoard, "back"), Is.EqualTo(SalvageResult.Success));
            Assert.That(world.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.Lifting));

            float CurrentDepth()
            {
                Assert.That(site.TryGroundHeight(point, out float y), Is.True);
                return originalY - y;
            }

            IEnumerator FinishCut(Vector3 aim, Func<bool> finished)
            {
                Assert.That(site.TryGroundHeight(aim, out aim.y), Is.True);
                // The last few centimetres fit within reach without moving the aim during the hold.
                PlaceEye(aim + new Vector3(0f, 2.1f, -0.4f), aim);
                yield return null;
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));
                Assert.That(tool.DisplaySite, Is.SameAs(site));
                long before = site.State.LastCommandId;
                double deadline = Time.timeAsDouble + Mathf.CeilToInt(handCut / depthPerTick) * site.IntervalSeconds(vacuum) + 2d;
                InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
                while (!finished() && Time.timeAsDouble < deadline)
                    yield return null;
                InputSystem.QueueStateEvent(mouse, new MouseState());
                yield return WaitForPublication();
                Assert.That(site.State.LastCommandId, Is.GreaterThan(before));
                Assert.That(finished(), Is.True, $"The vacuum did not finish the cut at {aim}.");
            }

            IEnumerator WaitForPublication()
            {
                for (int i = 0; i < 120 && (i == 0 || site.HasPendingRebuilds); i++)
                    yield return null;
                Assert.That(site.HasPendingRebuilds, Is.False, "The last excavation group must publish.");
            }
        }

        [UnityTest]
        public IEnumerator LargeDigShovelAndVacuumReachTheAuthoredFloor()
        {
            yield return Load(Prototype);
            var site = RequireLargeDig();
            site.Stock.CapacityGrams = LargeDigGeometryCapacityGrams;
            var tool = player.GetComponent<ExcavationTool>();
            Check(tool.Shovel, new Vector3(-83f, 0f, 23f));
            Check(tool.Vacuum, new Vector3(-69f, 0f, 23f));

            void Check(ExcavationToolDefinition definition, Vector3 point)
            {
                const float depth = 4f;
                int strokes = Mathf.CeilToInt(depth / definition.ArcadeBrush(0f, 0f).Depth) + 1;
                Assert.That(site.TryGroundHeight(point, out float original), Is.True);
                for (int i = 0; i < strokes; i++)
                    site.Dig(point, definition);
                Assert.That(site.TryGroundHeight(point, out float cut), Is.True);
                Assert.That(original - cut, Is.EqualTo(depth).Within(0.001f));
            }
        }

        [UnityTest]
        public IEnumerator UnwiredPatchSharesPlayerStockAndBothRegionsSurviveReload()
        {
            const string id = "excavation.test.unwired";
            Vector3 origin = new(-70f, -18f, -42f);
            yield return Load(Prototype, AddUnwiredPatch);
            var tool = player.GetComponent<ExcavationTool>();
            var second = InScene<ExcavationSite>().Single(site => site.RegionId == id);
            Assert.That(second.Stock, Is.SameAs(tool.HomeSite.Stock));
            Assert.That(second.Stock.CapacityGrams, Is.EqualTo(600L * InScene<BoatSedimentProcessor>().Single().Density));
            Assert.That(tool.HomeSite.Dig(new Vector3(-85.75f, 0f, -39.75f), tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(second.Dig(origin + new Vector3(2f, 0f, 2f), 0.5f, 0.15f).Result, Is.EqualTo(DigResult.Dug));
            long grams = second.Stock.Grams;
            Saves.SaveOnExit();
            string path = Path.Combine(saveRoot, Saves.WorldId, SaveFileStore.MainFile);
            var saved = SaveData.ParseJson(File.ReadAllText(path));
            Assert.That(saved.excavationRegions.Select(region => region.regionId),
                Is.EquivalentTo(InScene<ExcavationSite>().Where(site => site.gameObject.activeInHierarchy)
                    .Select(site => site.RegionId)));
            Assert.That(saved.playerStates.Single().sediment.carriedGrams, Is.EqualTo(grams));

            yield return Load(Prototype, AddUnwiredPatch);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            tool = player.GetComponent<ExcavationTool>();
            second = InScene<ExcavationSite>().Single(site => site.RegionId == id);
            Assert.That(second.Stock, Is.SameAs(tool.HomeSite.Stock));
            Assert.That(second.Stock.Grams, Is.EqualTo(grams));
            Assert.That(second.State.Grid.HeightMm(16, 16), Is.LessThan(0));

            void AddUnwiredPatch(Scene loaded)
            {
                var root = new GameObject("Unwired test patch");
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, loaded);
                root.transform.position = origin;
                const int count = 33 * 33;
                root.AddComponent<ExcavationSite>().Configure(id, 1, 1, 1, 125, 1000, 123, null,
                    new int[count], Enumerable.Repeat(-1000, count).ToArray());
                root.SetActive(true);
            }
        }

        [UnityTest]
        public IEnumerator CreatingAnUnregisteredPatchAfterLoadKeepsTheSaveLedgerValid()
        {
            yield return Load(Prototype);
            var home = player.GetComponent<ExcavationTool>().HomeSite;
            string[] authoredRegions = InScene<ExcavationSite>().Where(site => site.gameObject.activeInHierarchy)
                .Select(site => site.RegionId).ToArray();
            foreach (string id in new[] { "excavation.test.late", home.RegionId })
            {
                var root = new GameObject("Late test patch " + id);
                root.SetActive(false);
                SceneManager.MoveGameObjectToScene(root, scene);
                root.transform.position = new Vector3(id == home.RegionId ? -64f : -70f, -18f, -42f);
                const int count = 33 * 33;
                var lateSite = root.AddComponent<ExcavationSite>();
                lateSite.Configure(id, 1, 1, 1, 125, 1000, 123, null,
                    new int[count], Enumerable.Repeat(-1000, count).ToArray());
                root.SetActive(true);

                Assert.That(lateSite.Stock, Is.SameAs(home.Stock));
                Assert.That(lateSite.IsLocked, Is.True, id);
                Assert.That(lateSite.Dig(root.transform.position + new Vector3(2f, 0f, 2f), 0.5f, 0.15f).Result,
                    Is.EqualTo(DigResult.Locked), id);
                Assert.That(lateSite.State.Dig(1, new DigBrush(2f, 2f, 0.5f, 0.15f), lateSite.Stock).Result,
                    Is.EqualTo(DigResult.Locked), id);
            }
            Assert.That(home.Dig(new Vector3(-85.75f, 0f, -39.75f), 0.5f, 0.15f).Result, Is.EqualTo(DigResult.Dug));
            Saves.SaveOnExit();
            var snapshot = SaveData.ParseJson(File.ReadAllText(Path.Combine(saveRoot, Saves.WorldId, SaveFileStore.MainFile)));
            Assert.That(snapshot.excavationRegions.Select(region => region.regionId), Is.EquivalentTo(authoredRegions));
            Assert.That(SedimentSaveData.Balances(snapshot.excavationRegions, snapshot.playerStates[0].sediment,
                snapshot.sedimentProcessing), Is.True);
        }

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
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
            GameplayRules.LegacySystems = previousLegacySystems;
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
        public IEnumerator MusicFollowsTheDiverAndMarksTheRuins()
        {
            if (MusicManager.Instance != null)
                UnityEngine.Object.Destroy(MusicManager.Instance.gameObject);
            yield return null;
            yield return Load(Prototype);
            yield return null;
            try
            {
                MusicManager music = MusicManager.Instance;
                Assert.That(music, Is.Not.Null);
                Assert.That(music.gameObject.scene.name, Is.EqualTo("DontDestroyOnLoad"));
                Assert.That(UnityEngine.Object.FindObjectsByType<MusicManager>().Length, Is.EqualTo(1));
                Transform eye = vitals.GetComponentInChildren<Camera>().transform;
                // The diver starts in the water beside the boat with the eyes under the surface.
                Assert.That(eye.position.y, Is.LessThan(-0.6f));
                Assert.That(music.Category, Is.EqualTo(MusicCategory.Underwater));
                Assert.That(music.IsUnderwater, Is.True);
                Assert.That(music.CurrentClip, Is.Not.Null);
                Assert.That(MusicManager.GroupFor(AudioChannel.Ambience), Is.Not.Null);
                Assert.That(MusicZone.At(new Vector3(-80f, -20f, 60f)), Is.EqualTo(MusicCategory.AncientRuins));
                Assert.That(MusicZone.At(new Vector3(-80f, 1f, 60f)), Is.EqualTo(MusicCategory.Surface));
                Terrain terrain = InScene<Terrain>().Single();
                foreach (Vector2 xz in new[] { new Vector2(-80f, 60f), new Vector2(-100f, 40f), new Vector2(-60f, 80f) })
                {
                    var ground = new Vector3(xz.x, 0f, xz.y);
                    ground.y = terrain.SampleHeight(ground) + terrain.transform.position.y;
                    Assert.That(MusicZone.At(ground + Vector3.up * 1.6f), Is.EqualTo(MusicCategory.AncientRuins),
                        $"A diver on the ruin floor at {xz} hears the ruins.");
                }
                Assert.That(MusicZone.At(vitals.CheckpointPosition), Is.EqualTo(MusicCategory.Surface));
            }
            finally
            {
                if (MusicManager.Instance != null)
                    UnityEngine.Object.Destroy(MusicManager.Instance.gameObject);
            }
        }

        [UnityTest]
        public IEnumerator GeneratedSceneStartsAtBoatWithAtmosphereAndStableContent()
        {
            yield return Load(Prototype);
            Assert.That(vitals.IsRefilling, Is.True);
            Assert.That(vitals.IsAtCamp, Is.False);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(Refill("Boat Refill")));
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
            Assert.That(player.transform.position, Is.EqualTo(Refill("Boat Refill")));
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
            Assert.That(player.transform.position, Is.EqualTo(Refill("Boat Refill")));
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
            Place(Camp);
            yield return null;
            yield return null;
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

        private IEnumerator Load(string path, Action<Scene> beforeStart = null)
        {
            if (keyboard == null)
            {
                actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                    "Assets/Atlantis/Player/Input/AtlantisControls.inputactions");
                if (actions.devices.HasValue)
                    originalDevices = actions.devices.Value.ToArray();
                inputSettings.Apply();
                keyboard = inputSettings.AddDevice<Keyboard>();
                mouse = inputSettings.AddDevice<Mouse>();
                actions.devices = new InputDevice[] { keyboard, mouse };
            }
            void Loaded(Scene loaded, LoadSceneMode mode) => beforeStart(loaded);
            if (beforeStart != null)
                SceneManager.sceneLoaded += Loaded;
            try
            {
                scene = EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
                yield return null;
            }
            finally
            {
                if (beforeStart != null)
                    SceneManager.sceneLoaded -= Loaded;
            }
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

        private static void EnableAllToolsForFixture(Scene loaded)
        {
            var tool = loaded.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<ExcavationTool>()).Single();
            typeof(ExcavationTool).GetMethod("ConfigureAvailableTools", PrivateInstance).Invoke(tool, new object[] { true });
        }

        private static void EnableLegacyGrateFixture(Scene loaded)
        {
            EnableAllToolsForFixture(loaded);
            var grate = loaded.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<CuttableBarrier>()).Single();
            grate.Configure(grate.Id, grate.transform.GetChild(0).gameObject);
        }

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
