#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    // ATL-C04: ship growth sets the fleet capacity without touching creatures, stores, tasks or deliveries.
    public sealed partial class CoralGardensPlayModeTests
    {
        [UnityTest]
        public IEnumerator V2ShipCapacityBlocksPurchasesUntilTheUpgradeChargesOnce()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var commands = vitals.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var ship = inventory.Content.ship;
            var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            var boat = InScene<BoatSedimentProcessor>().Single();
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            AssertShipShown(boat, 1);
            Assert.That(commands.FleetCount, Is.EqualTo(1), "The starter crab counts toward the ship.");
            Assert.That(commands.FleetCapacity, Is.EqualTo(3));

            yield return AimAt(shop.GetComponent<Collider>(), shop);
            economy.CreditIncome(2L * crab.fleetPrice);
            Assert.That(shop.BuyFleetCreature(inventory, crab, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.BuyFleetCreature(inventory, crab, 3), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.FleetFull, Is.True);

            economy.CreditIncome(crab.fleetPrice + snail.ownership.At(CreatureGrowthDefinition.OwnershipLevel).price);
            long reserve = economy.Balance;
            Assert.That(shop.BuyFleetCreature(inventory, crab, 4), Is.EqualTo(EconomyResult.CapacityFull));
            Assert.That(shop.Buy(inventory, snail.ownership), Is.EqualTo(EconomyResult.CapacityFull));
            Assert.That(inventory.LastMessage, Does.Contain("Filo kapasitesi dolu (3/3)"));
            Assert.That(economy.Balance, Is.EqualTo(reserve), "A blocked purchase charges nothing.");
            Assert.That(snail.IsOwned(economy), Is.False);
            Assert.That(commands.FleetCount, Is.EqualTo(3));

            economy.CreditIncome(ship.At(2).price);
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.EqualTo(reserve), "The ship price is charged exactly once.");
            Assert.That(commands.ShipLevel, Is.EqualTo(2));
            Assert.That(commands.FleetCapacity, Is.EqualTo(8));
            AssertShipShown(boat, 2);
            Assert.That(shop.BuyFleetCreature(inventory, crab, 4), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.Buy(inventory, snail.ownership), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.FleetCount, Is.EqualTo(5));
            Assert.That(economy.Balance, Is.Zero);

            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(commands.ShipLevel, Is.EqualTo(2));
            for (int level = 3; level <= ship.MaxLevel; level++)
            {
                economy.CreditIncome(ship.At(level).price);
                Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
                AssertShipShown(boat, level);
            }
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(commands.FleetCapacity, Is.EqualTo(64));
            Assert.That(economy.Balance, Is.Zero);
        }

        [UnityTest]
        public IEnumerator V2ShipLevelSavesAndOldFleetsOverCapacityStayButBlockPurchases()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var commands = vitals.GetComponent<ExcavationTool>().Companions;
            var economy = SalvageWorld.Find(scene).Economy;
            var crab = inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            // A save from before ship growth may hold more creatures than the starting boat carries.
            economy.CreditIncome(5L * crab.fleetPrice);
            for (int number = 2; number <= 6; number++)
                Assert.That(commands.TryBuyExtra(crab, number), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.FleetCount, Is.EqualTo(6));
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            commands = vitals.GetComponent<ExcavationTool>().Companions;
            economy = SalvageWorld.Find(scene).Economy;
            var ship = inventory.Content.ship;
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            Assert.That(commands.FleetCount, Is.EqualTo(6), "Creatures over capacity are never deleted.");
            Assert.That(commands.NextFleetNumber(crab), Is.EqualTo(7));
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            economy.CreditIncome(crab.fleetPrice + ship.At(2).price);
            Assert.That(shop.BuyFleetCreature(inventory, crab, 7), Is.EqualTo(EconomyResult.CapacityFull));
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.BuyFleetCreature(inventory, crab, 7), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.Zero);
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            commands = vitals.GetComponent<ExcavationTool>().Companions;
            Assert.That(commands.ShipLevel, Is.EqualTo(2));
            Assert.That(commands.FleetCount, Is.EqualTo(7));
            AssertShipShown(InScene<BoatSedimentProcessor>().Single(), 2);
        }

        [UnityTest]
        public IEnumerator V2ShipUpgradeMovesADiverOutOfTheNewHullOnly()
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var economy = SalvageWorld.Find(scene).Economy;
            var ship = inventory.Content.ship;
            var boat = InScene<BoatSedimentProcessor>().Single();
            var shop = InScene<BoatTerminal>().Single(terminal => terminal.Kind == BoatTerminalKind.Shop);
            var visual = boat.ShipVisual;
            FreezeForEquipment();

            // At the shop the diver stands on the platform, which every hull leaves clear.
            yield return AimAt(shop.GetComponent<Collider>(), shop);
            Vector3 atShop = player.transform.position;
            Assert.That(visual.InPlatformClearance(atShop), Is.True);
            economy.CreditIncome(ship.At(2).price + ship.At(3).price);
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
            Assert.That(shop.BuyShip(inventory), Is.EqualTo(EconomyResult.Success));
            Assert.That(Vector3.Distance(player.transform.position, atShop), Is.LessThan(0.01f));

            // Surfaced beside the small boat's bow, now inside the 17 m research ship.
            Transform anchor = boat.transform.Find("Salvage Boat");
            Place(anchor.position + anchor.forward * 7f + Vector3.down * 0.4f);
            var hull = visual.Model.GetComponentsInChildren<Renderer>().Select(renderer => renderer.bounds)
                .Aggregate((all, next) => { all.Encapsulate(next); return all; });
            Assert.That(visual.MovePlayerOutOfHull(inventory), Is.True,
                $"diver {player.transform.position} hull {hull} anchor {anchor.position} {anchor.eulerAngles}");
            Vector3 safe = Refill("Boat Refill");
            Assert.That(Vector3.Distance(player.transform.position, safe), Is.LessThan(0.01f));
            Assert.That(visual.InPlatformClearance(player.transform.position), Is.True);
            Assert.That(visual.MovePlayerOutOfHull(inventory), Is.False);

            Vector3 openWater = anchor.position + anchor.right * 30f + Vector3.down * 3f;
            Place(openWater);
            Assert.That(visual.MovePlayerOutOfHull(inventory), Is.False);
            Assert.That(Vector3.Distance(player.transform.position, openWater), Is.LessThan(0.01f));
        }

        // 1 starter crab + 55 diggers + 8 whales = 64, the Sv5 capacity. The ship is bought in the middle of the
        // run: creatures, tasks and stores stay as they are, deliveries continue, and sand and pay stay conserved.
        [UnityTest]
        public IEnumerator V2ShipUpgradeDuringA64CreatureRunKeepsTasksAndDeliveries()
        {
            long depositedAtUpgrade = -1;
            yield return RunWhaleFleet(55, 8, null, midRun: UpgradeMidRun);
            Assert.That(vitals.GetComponent<ExcavationTool>().Stock.DepositedGrams, Is.GreaterThan(depositedAtUpgrade),
                "Deliveries continue after the ship upgrade.");

            IEnumerator UpgradeMidRun()
            {
                var tool = vitals.GetComponent<ExcavationTool>();
                var commands = tool.Companions;
                var economy = SalvageWorld.Find(scene).Economy;
                var ship = inventory.Content.ship;
                Assert.That(commands.FleetCount, Is.EqualTo(64));
                Assert.That(commands.FleetFull, Is.True, "64 creatures overfill the starting boat.");
                yield return null;

                string Snapshot() => string.Join("|",
                    InScene<CreatureCompanion>().OrderBy(actor => actor.CreatureId).Select(actor =>
                        $"{actor.CreatureId}:{actor.State}:{actor.Level}:{actor.AreaId}:{actor.Stock.Grams}:{actor.transform.position}")
                    .Concat(InScene<WhaleCompanion>().OrderBy(whale => whale.CreatureId).Select(whale =>
                        $"{whale.CreatureId}:{whale.Phase}:{whale.TargetDiggerId}:{whale.Stock.Grams}:{whale.transform.position}")));
                string before = Snapshot();
                long balance = economy.Balance;
                long price = Enumerable.Range(2, ship.MaxLevel - 1).Sum(level => (long)ship.At(level).price);
                economy.CreditIncome(price);
                for (int level = 2; level <= ship.MaxLevel; level++)
                    Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.Success));
                Assert.That(economy.Balance, Is.EqualTo(balance), "Each ship is charged once.");
                Assert.That(Snapshot(), Is.EqualTo(before), "A ship upgrade leaves every creature as it was.");
                Assert.That(commands.FleetCapacity, Is.EqualTo(64));
                Assert.That(commands.FleetCount, Is.EqualTo(64));
                AssertShipShown(InScene<BoatSedimentProcessor>().Single(), ship.MaxLevel);
                depositedAtUpgrade = tool.Stock.DepositedGrams;
            }
        }

        private static void AssertShipShown(BoatSedimentProcessor boat, int level)
        {
            var visual = boat.ShipVisual;
            Assert.That(visual, Is.Not.Null);
            Assert.That(visual.ShownLevel, Is.EqualTo(level));
            Assert.That(visual.Model.name, Is.EqualTo($"Ship L{level}"));
            Assert.That(visual.Model.GetComponentsInChildren<Renderer>().Any(renderer => renderer.enabled), Is.True);
            Assert.That(visual.Model.GetComponentsInChildren<Collider>(), Is.Empty);
            // Upright with the bow along the boat's heading: longest along Z, keel just below the waterline.
            var hull = visual.Model.GetComponentsInChildren<Renderer>().Select(renderer => renderer.bounds)
                .Aggregate((all, next) => { all.Encapsulate(next); return all; });
            Assert.That(hull.size.z, Is.GreaterThan(hull.size.x).And.GreaterThan(hull.size.y * 0.9f), $"L{level} {hull}");
            Assert.That(hull.min.y, Is.InRange(-1.7f, -0.4f), $"L{level} {hull}");
            Assert.That(boat.transform.Find("Salvage Boat").GetComponentsInChildren<Renderer>().Any(renderer => renderer.enabled),
                Is.False, "The authored boat is replaced, not doubled.");
        }
    }
}
#endif
