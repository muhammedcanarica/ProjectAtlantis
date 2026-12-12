using System;
using System.Collections.Generic;
using Atlantis.Core;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public class InventoryTests
    {
        private bool previousLegacySystems;

        [TearDown]
        public void RestoreGameplayRules() => GameplayRules.LegacySystems = previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
        }

        private const string Scrap = "item.scrap";
        private const string Fiber = "item.fiber";
        private const string Crystal = "item.crystal";
        private const string Saddle = "item.saddle";
        private const string Sonar = "item.shark_sonar";
        private const string DepthPlan = "plan.depth_module_1";

        private static readonly ItemAmount[] SaddleCost = { new(Scrap, 3), new(Fiber, 2) };
        private static readonly ItemAmount[] SonarCost = { new(Scrap, 2), new(Crystal, 2) };

        [Test]
        public void ResourceStoreAddsOnlyWhatFitsAndRejectsInsufficientRemoval()
        {
            var store = new ResourceStore(12);
            Assert.That(store.TryAdd(Scrap, 9), Is.EqualTo(9));
            Assert.That(store.TryAdd(Fiber, 5), Is.EqualTo(3));
            Assert.That(store.TryAdd(Crystal, 1), Is.Zero);
            Assert.That(store.Remove(Fiber, 4), Is.False);
            Assert.That(store.Total, Is.EqualTo(12));
            Assert.That(store.Items, Is.EqualTo(new Dictionary<string, int> { [Scrap] = 9, [Fiber] = 3 }));

            Assert.That(store.Remove(Fiber, 3), Is.True);
            Assert.That(store.Total, Is.EqualTo(9));
            Assert.That(store.Items.ContainsKey(Fiber), Is.False);
        }

        [TestCase(0)]
        [TestCase(-1)]
        public void ResourceStoreRejectsNonPositiveAmounts(int amount)
        {
            var store = new ResourceStore(12);
            store.TryAdd(Scrap, 2);
            Assert.That(store.TryAdd(Scrap, amount), Is.Zero);
            Assert.That(store.Remove(Scrap, amount), Is.False);
            Assert.That(store.Count(Scrap), Is.EqualTo(2));
            Assert.That(store.Total, Is.EqualTo(2));
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase(" ")]
        public void ResourceStoreRejectsBlankIds(string id)
        {
            var store = new ResourceStore(12);
            Assert.Throws<ArgumentException>(() => store.TryAdd(id, 1));
            Assert.Throws<ArgumentException>(() => store.Remove(id, 1));
            Assert.Throws<ArgumentException>(() => store.Count(id));
            Assert.That(store.Total, Is.Zero);
        }

        [TestCase(0, 2, 1, HarvestResult.Success, 2)]
        [TestCase(11, 2, 1, HarvestResult.Partial, 1)]
        [TestCase(12, 2, 1, HarvestResult.BagFull, 0)]
        [TestCase(0, 0, 1, HarvestResult.NodeEmpty, 0)]
        [TestCase(0, 2, 2, HarvestResult.ToolTooLow, 0)]
        public void HarvestPreservesBagPlusStock(int bagBefore, int stockBefore, int requiredTier,
            HarvestResult expected, int accepted)
        {
            var state = new InventoryState(12);
            state.Bag.TryAdd(Scrap, bagBefore);
            int stock = stockBefore;

            HarvestOutcome outcome = state.Harvest(Crystal, ref stock, requiredTier);

            Assert.That(outcome.Result, Is.EqualTo(expected));
            Assert.That(outcome.Accepted, Is.EqualTo(accepted));
            Assert.That(stock, Is.EqualTo(stockBefore - accepted));
            Assert.That(state.Bag.Count(Crystal), Is.EqualTo(accepted));
            Assert.That(state.Bag.Total + stock, Is.EqualTo(bagBefore + stockBefore));
            if (accepted > 0)
                Assert.That(state.AtRisk[Crystal], Is.EqualTo(accepted));
            else
                Assert.That(state.AtRisk, Is.Empty);
        }

        [TestCase(CraftResult.InsufficientResources)]
        [TestCase(CraftResult.MissingPlan)]
        [TestCase(CraftResult.AlreadyOwned)]
        public void FailedCraftKeepsBagBankRiskAndEquipment(CraftResult expected)
        {
            var state = new InventoryState(12);
            HarvestAll(state, Scrap, 3);
            state.Bank.TryAdd(Fiber, expected == CraftResult.InsufficientResources ? 1 : 2);
            state.Equipment.Add(Sonar);
            if (expected == CraftResult.AlreadyOwned)
                state.Equipment.Add(Saddle);
            string requiredPlan = expected == CraftResult.MissingPlan ? DepthPlan : null;
            var bag = new Dictionary<string, int>(state.Bag.Items);
            var bank = new Dictionary<string, int>(state.Bank.Items);
            var risk = new Dictionary<string, int>(state.AtRisk);
            var equipment = new HashSet<string>(state.Equipment);

            Assert.That(state.TryCraft(Saddle, SaddleCost, requiredPlan), Is.EqualTo(expected));

            Assert.That(state.Bag.Items, Is.EqualTo(bag));
            Assert.That(state.Bank.Items, Is.EqualTo(bank));
            Assert.That(state.AtRisk, Is.EqualTo(risk));
            Assert.That(state.Equipment, Is.EquivalentTo(equipment));
        }

        [Test]
        public void CraftPaysRiskyBagThenSafeBagThenBank()
        {
            var state = new InventoryState(12);
            state.Bag.TryAdd(Scrap, 4);
            state.Bank.TryAdd(Scrap, 5);
            state.Bank.TryAdd(Fiber, 2);
            HarvestAll(state, Scrap, 2);

            Assert.That(state.TryCraft(Saddle, SaddleCost, null), Is.EqualTo(CraftResult.Success));
            Assert.That(state.Equipment, Is.EquivalentTo(new[] { Saddle }));
            Assert.That(state.AtRisk, Is.Empty);
            Assert.That(state.Bag.Count(Scrap), Is.EqualTo(3));
            Assert.That(state.Bank.Count(Scrap), Is.EqualTo(5));
            Assert.That(state.Bank.Count(Fiber), Is.Zero);

            Assert.That(state.TryCraft(Sonar, new[] { new ItemAmount(Scrap, 4) }, null),
                Is.EqualTo(CraftResult.Success));
            Assert.That(state.Bag.Total, Is.Zero);
            Assert.That(state.Bank.Count(Scrap), Is.EqualTo(4));
            Assert.That(state.Equipment, Is.EquivalentTo(new[] { Saddle, Sonar }));
        }

        [Test]
        public void DepositMovesSafeAndRiskyResourcesAndClearsRisk()
        {
            var state = new InventoryState(12);
            state.Bank.TryAdd(Scrap, 1);
            state.Bag.TryAdd(Fiber, 2);
            HarvestAll(state, Scrap, 3);

            Assert.That(state.DepositAllToBank(), Is.EqualTo(5));
            Assert.That(state.Bag.Total, Is.Zero);
            Assert.That(state.AtRisk, Is.Empty);
            Assert.That(state.Bank.Items, Is.EqualTo(new Dictionary<string, int> { [Scrap] = 4, [Fiber] = 2 }));
            Assert.That(state.DepositAllToBank(), Is.Zero);
        }

        [Test]
        public void ClearAtRiskKeepsResourcesAndTakeAtRiskDropsOnlyLaterHarvest()
        {
            var state = new InventoryState(12);
            state.Bank.TryAdd(Scrap, 4);
            HarvestAll(state, Scrap, 5);
            HarvestAll(state, Fiber, 2);

            state.ClearAtRisk();
            Assert.That(state.AtRisk, Is.Empty);
            Assert.That(state.Bag.Total, Is.EqualTo(7));
            HarvestAll(state, Scrap, 2);
            HarvestAll(state, Crystal, 1);

            Assert.That(state.TakeAtRisk(), Is.EqualTo(new Dictionary<string, int> { [Scrap] = 2, [Crystal] = 1 }));
            Assert.That(state.Bag.Items, Is.EqualTo(new Dictionary<string, int> { [Scrap] = 5, [Fiber] = 2 }));
            Assert.That(state.Bank.Count(Scrap), Is.EqualTo(4));
            Assert.That(state.AtRisk, Is.Empty);
            Assert.That(state.TakeAtRisk(), Is.Empty);
        }

        [Test]
        public void TakeFromMovesOnlyWhatFitsAndMarksItAtRisk()
        {
            var state = new InventoryState(12);
            state.Bag.TryAdd(Fiber, 10);
            var recovery = new ResourceStore(8);
            recovery.TryAdd(Scrap, 5);

            Assert.That(state.TakeFrom(recovery), Is.EqualTo(2));
            Assert.That(state.TakeFrom(recovery), Is.Zero);
            Assert.That(state.Bag.Total, Is.EqualTo(12));
            Assert.That(state.Bag.Count(Scrap), Is.EqualTo(2));
            Assert.That(recovery.Count(Scrap), Is.EqualTo(3));
            Assert.That(state.AtRisk[Scrap], Is.EqualTo(2));
        }

        [Test]
        public void DeterministicHarvestDepositDeathRecoveryAndCraftConserveEachResource()
        {
            var state = new InventoryState(12);
            var recovery = new ResourceStore(12);
            int firstScrapNode = 3;
            int secondScrapNode = 4;
            int fiberNode = 2;
            int spentScrap = 0;
            int spentFiber = 0;

            void AssertConserved(string step)
            {
                Assert.That(firstScrapNode + secondScrapNode + state.Bag.Count(Scrap) +
                    state.Bank.Count(Scrap) + recovery.Count(Scrap) + spentScrap, Is.EqualTo(7), step);
                Assert.That(fiberNode + state.Bag.Count(Fiber) + state.Bank.Count(Fiber) +
                    recovery.Count(Fiber) + spentFiber, Is.EqualTo(2), step);
            }

            Assert.That(state.Harvest(Scrap, ref firstScrapNode, 1).Accepted, Is.EqualTo(3));
            AssertConserved("First harvest");
            Assert.That(state.DepositAllToBank(), Is.EqualTo(3));
            AssertConserved("Deposit");
            Assert.That(state.Harvest(Scrap, ref secondScrapNode, 1).Accepted, Is.EqualTo(4));
            Assert.That(state.Harvest(Fiber, ref fiberNode, 1).Accepted, Is.EqualTo(2));
            AssertConserved("Second harvest");
            foreach (var item in state.TakeAtRisk())
                Assert.That(recovery.TryAdd(item.Key, item.Value), Is.EqualTo(item.Value));
            AssertConserved("Death");
            Assert.That(state.TakeFrom(recovery), Is.EqualTo(6));
            AssertConserved("Recovery");

            Assert.That(state.TryCraft(Saddle, SaddleCost, null), Is.EqualTo(CraftResult.Success));
            spentScrap = 3;
            spentFiber = 2;
            AssertConserved("Craft");
            Assert.That(state.TryCraft(Saddle, SaddleCost, null), Is.EqualTo(CraftResult.AlreadyOwned));
            AssertConserved("Repeated craft");
        }

        [Test]
        [Repeat(5)]
        public void P02FreshInventoryCraftsSaddleAndSonarFromGuaranteedRoute()
        {
            var state = new InventoryState(12);
            // Traversal uses stock-2 nodes. Leave unused surplus in the world after crafting.
            HarvestAll(state, Scrap, 2, requiredTier: 0);
            HarvestAll(state, Scrap, 2, requiredTier: 0);
            HarvestAll(state, Fiber, 2, requiredTier: 0);
            Assert.That(state.TryCraft(Saddle, SaddleCost, null), Is.EqualTo(CraftResult.Success));

            HarvestAll(state, Scrap, 2, requiredTier: 0);
            HarvestAll(state, Crystal, 2);
            Assert.That(state.TryCraft(Sonar, SonarCost, null), Is.EqualTo(CraftResult.Success));
            Assert.That(state.Equipment, Is.EquivalentTo(new[] { Saddle, Sonar }));
            Assert.That(state.Bag.Items, Is.EqualTo(new Dictionary<string, int> { [Scrap] = 1 }));
        }

        [Test]
        public void ApplyDepthTierChangesRuntimeLimitsPreservesOxygenAndClearsPressureOnTick()
        {
            var settings = new VitalsSettings();
            var vitals = new DiverVitals(settings);
            var dive = new VitalsInput { DeltaTime = 10f, Depth = 55f };
            vitals.Tick(dive);
            Assert.That(vitals.IsTakingPressureDamage, Is.True);
            float oxygen = vitals.Oxygen;
            float health = vitals.Health;

            vitals.ApplyDepthTier(180f, 80f);

            Assert.That(vitals.Settings, Is.SameAs(settings));
            Assert.That(settings.oxygenCapacity, Is.EqualTo(120f));
            Assert.That(settings.safeDepth, Is.EqualTo(30f));
            Assert.That(vitals.OxygenCapacity, Is.EqualTo(180f));
            Assert.That(vitals.SafeDepth, Is.EqualTo(80f));
            Assert.That(vitals.Oxygen, Is.EqualTo(oxygen));
            Assert.That(vitals.Tick(dive), Is.EqualTo(VitalsEvents.PressureCleared));
            dive.Depth = 80f;
            Assert.That(vitals.Tick(dive), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.PressureSeconds, Is.Zero);
            Assert.That(vitals.Health, Is.EqualTo(health));

            vitals.RestoreFull();
            Assert.That(vitals.Oxygen, Is.EqualTo(180f));
            vitals.ApplyDepthTier(140f, 60f);
            Assert.That(vitals.Oxygen, Is.EqualTo(140f), "Reducing capacity clamps current oxygen.");
        }

        private static void HarvestAll(InventoryState state, string id, int amount, int requiredTier = 1)
        {
            int stock = amount;
            HarvestOutcome result = state.Harvest(id, ref stock, requiredTier);
            Assert.That(result.Result, Is.EqualTo(HarvestResult.Success));
            Assert.That(result.Accepted, Is.EqualTo(amount));
            Assert.That(stock, Is.Zero);
        }
    }
}
