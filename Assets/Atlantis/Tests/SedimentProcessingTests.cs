using System;
using System.Linq;
using Atlantis.Core;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public sealed class SedimentProcessingTests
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

        private const string West = "excavation.west";
        private const string East = "excavation.east";
        private const string Copper = "item.mineral.copper";
        private const string Gold = "item.mineral.gold";
        private static readonly SedimentDistribution Distribution = new(1000, 800,
            new[] { new SedimentYield(Copper, 250), new SedimentYield(Gold, 30) });

        [Test]
        public void V2DeliveryPaysWholeLitresAndCarriesRemainder()
        {
            GameplayRules.LegacySystems = false;
            var boat = new SedimentProcessing(100_000, 7);
            var stock = Carried(2_750);
            var economy = new OperationEconomy();

            Assert.That(boat.Deliver(stock, 1000, 3, economy), Is.EqualTo((2750L, 2L, 6L)));
            Assert.That(boat.RawGrams, Is.EqualTo(750));
            Assert.That(stock.Grams, Is.Zero);
            Assert.That(boat.Deliver(stock, 1000, 3, economy), Is.EqualTo((0L, 0L, 0L)));
            Assert.That(boat.Deliver(Carried(250), 1000, 3, economy), Is.EqualTo((250L, 1L, 3L)));
            Assert.That(boat.RawGrams, Is.Zero);
            Assert.That(economy.Balance, Is.EqualTo(9));
        }

        [Test]
        public void CreatureDeliveryCyclesThroughSmallBoatStoreAndRecordsOnlyTheHomeLedger()
        {
            GameplayRules.LegacySystems = false;
            var boat = new SedimentProcessing(3_000, 7);
            var creature = Carried(10_750);
            var home = Carried(250);
            var economy = new OperationEconomy();

            Assert.That(boat.DeliverCreatureStock(creature, home, 1_000, 3, economy), Is.EqualTo((10_750L, 10L, 30L)));
            Assert.That(creature.Grams, Is.Zero);
            Assert.That(creature.DepositedGrams, Is.Zero);
            Assert.That(home.Grams, Is.EqualTo(250));
            Assert.That(home.DepositedGrams, Is.EqualTo(10_000));
            Assert.That(boat.RawGrams, Is.EqualTo(750));
            Assert.That(boat.DeliverCreatureStock(creature, home, 1_000, 3, economy), Is.EqualTo((0L, 0L, 0L)));
            Assert.That(economy.Balance, Is.EqualTo(30));
            Assert.That(boat.Deliver(home, 1_000, 3, economy), Is.EqualTo((250L, 1L, 3L)));
            Assert.That(home.DepositedGrams, Is.EqualTo(11_000));
            Assert.That(boat.RawGrams, Is.Zero);
        }

        [Test]
        public void V2FirstDeliveryPaysSavedRawSandWithoutAdvancingLegacyBatches()
        {
            var oldBoat = new SedimentProcessing(100_000, 7);
            oldBoat.Deposit(Carried(32_750));
            Assert.That(Start(oldBoat, SedimentStation.Manual, 30_000), Is.True);
            var boat = new SedimentProcessing(100_000, 42);
            boat.Restore(oldBoat.Capture());

            GameplayRules.LegacySystems = false;
            var stock = new SedimentStock(100_000);
            var economy = new OperationEconomy();
            Assert.That(boat.Tick(10), Is.False);
            Assert.That(boat.Deliver(stock, 1000, 1, economy), Is.EqualTo((0L, 2L, 2L)));
            Assert.That(boat.Deliver(stock, 1000, 1, economy), Is.EqualTo((0L, 0L, 0L)));
            Assert.That(boat.RawGrams, Is.EqualTo(750));
            Assert.That(stock.DepositedGrams, Is.EqualTo(2000));
            Assert.That(boat.Manual.elapsed, Is.Zero);
            Assert.That(boat.Manual.Grams, Is.EqualTo(30_000));
            Assert.That(economy.Balance, Is.EqualTo(2));
        }

        [Test]
        public void DepositMovesOnlyWhatFitsAndLeavesPlayerCapacityIndependent()
        {
            var boat = new SedimentProcessing(80_000, 7);
            var stock = Carried(120_000);
            Assert.That(boat.Deposit(stock), Is.EqualTo(80_000));
            Assert.That(boat.RawGrams, Is.EqualTo(80_000));
            Assert.That(stock.Grams, Is.EqualTo(40_000));
            Assert.That(stock.Free, Is.EqualTo(660_000));
            Assert.That(stock.DepositedGrams, Is.Zero);
            Assert.That(boat.Deposit(stock), Is.Zero);
            Assert.That(Start(boat, SedimentStation.Manual, 30_000), Is.True);
            Assert.That(boat.Deposit(stock), Is.EqualTo(30_000));
            Assert.That(stock.Grams, Is.EqualTo(10_000));
        }

        [Test]
        public void SharedLedgerBalancesDigDepositDisperseLegacyAndProcessingAcrossRegions()
        {
            var west = Region(West);
            var east = Region(East);
            var stock = new SedimentStock(700_000);
            var boat = new SedimentProcessing(100_000, 24);
            var dig = new DigBrush(2f, 2f, 0.8f, 0.12f);
            Assert.That(west.Dig(1, dig, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(stock.DepositAll(), Is.Positive);
            Assert.That(west.Dig(2, dig, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(east.Dig(1, dig, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(east.Dig(2, new DigBrush(2f, 2f, 0.8f, 0.03f, disperses: true), stock).Result,
                Is.EqualTo(DigResult.Dug));
            Assert.That(boat.Deposit(stock), Is.EqualTo(100_000));
            Assert.That(Start(boat, SedimentStation.Manual, 30_000), Is.True);
            boat.Tick(4);
            Assert.That(Start(boat, SedimentStation.Sluice, 50_000), Is.True);
            Assert.That(boat.ProcessedGrams, Is.EqualTo(30_000));
            Assert.That(boat.InProcessGrams, Is.EqualTo(50_000));
            Assert.That(boat.RawGrams, Is.EqualTo(20_000));
            var regions = new[] { west.Capture(stock, Array.Empty<string>(), true), east.Capture(stock, Array.Empty<string>(), true) };
            var carried = new SedimentSaveData
            {
                carriedGrams = stock.Grams, carriedRegions = stock.CaptureRegions(),
                depositedGrams = stock.DepositedGrams, dispersedGrams = stock.DispersedGrams
            };
            var recorded = boat.Capture();
            Assert.That(SedimentSaveData.Balances(regions, carried, recorded), Is.True);
            recorded.regions[0].rawGrams++;
            Assert.That(SedimentSaveData.Balances(regions, carried, recorded), Is.False);
        }

        [Test]
        public void SplittingSeededVolumeAcrossStationsAndReloadKeepsTotalYield()
        {
            var single = new SedimentProcessing(400_000, 7893);
            Assert.That(single.Deposit(Carried(300_000)), Is.EqualTo(300_000));
            Assert.That(Start(single, SedimentStation.Sluice, 300_000), Is.True);
            single.Tick(14);
            var singleBank = new ResourceStore(100);
            Assert.That(single.TryCollect(SedimentStation.Sluice, singleBank), Is.True);

            var split = new SedimentProcessing(400_000, 7893);
            split.Deposit(Carried(300_000));
            Assert.That(Start(split, SedimentStation.Manual, 30_000), Is.True);
            Assert.That(Start(split, SedimentStation.Sluice, 270_000), Is.True);
            var reloaded = new SedimentProcessing(400_000, 739);
            reloaded.Restore(split.Capture());
            Assert.That(reloaded.Manual.outputs, Is.EqualTo(split.Manual.outputs));
            Assert.That(reloaded.Sluice.outputs, Is.EqualTo(split.Sluice.outputs));
            reloaded.Tick(14);
            var splitBank = new ResourceStore(100);
            Assert.That(reloaded.TryCollect(SedimentStation.Manual, splitBank), Is.True);
            Assert.That(reloaded.TryCollect(SedimentStation.Sluice, splitBank), Is.True);
            CollectionAssert.AreEquivalent(singleBank.Items, splitBank.Items);
        }

        [Test]
        public void ManualBatchFinishesAfterLeavingAndCollectionIsAtomic()
        {
            var boat = new SedimentProcessing(100_000, 2);
            boat.Deposit(Carried(30_000));
            Assert.That(Start(boat, SedimentStation.Manual, 30_000), Is.True);
            Assert.That(Start(boat, SedimentStation.Manual, 30_000), Is.False);
            var bank = new ResourceStore(100);
            Assert.That(boat.TryCollect(SedimentStation.Manual, bank), Is.False);
            // Time advances with no actor or interactions. A departure leaves the job running.
            Assert.That(boat.Tick(4), Is.True);
            var completed = boat.Capture().manual;
            Assert.That(boat.TryCollect(SedimentStation.Manual, new ResourceStore(0)), Is.False);
            Assert.That(boat.TryCollect(SedimentStation.Manual, bank), Is.True);
            Assert.That(boat.TryCollect(SedimentStation.Manual, bank), Is.False);
            var collected = boat.Capture();
            collected.manual = completed;
            boat.Restore(collected);
            int credited = bank.Total;
            Assert.That(boat.TryCollect(SedimentStation.Manual, bank), Is.False);
            Assert.That(bank.Total, Is.EqualTo(credited));
            Assert.That(bank.Total, Is.Positive);
            Assert.That(boat.ProcessedGrams, Is.EqualTo(30_000));
        }

        [Test]
        public void SavedSluiceAndManualUseElapsedGameTimeAndKeepReservedOutputs()
        {
            var boat = new SedimentProcessing(450_000, 5);
            boat.Deposit(Carried(359_000));
            Assert.That(Start(boat, SedimentStation.Manual, 30_000), Is.True);
            Assert.That(Start(boat, SedimentStation.Sluice, 300_000), Is.True);
            boat.Tick(2.5);
            var snapshot = new SaveData
            {
                schemaVersion = SaveData.CurrentSchema, contentVersion = 1, worldId = "world.sediment_test",
                saveSequence = 1, worldClock = 2.5, sedimentProcessing = boat.Capture(),
                exploration = new ExplorationSaveData
                {
                    signals = Array.Empty<string>(), locations = Array.Empty<string>(), findings = Array.Empty<string>(),
                    journalEntries = Array.Empty<string>(), cells = Array.Empty<VisitedCell>(), markers = Array.Empty<MapMarker>()
                },
                campBank = Array.Empty<ItemAmount>(), nodeStates = Array.Empty<NodeSaveData>(),
                playerStates = Array.Empty<PlayerSaveData>(), creatureStates = Array.Empty<CreatureSaveData>(),
                recoveryBags = Array.Empty<RecoveryBagSaveData>()
            };
            var loaded = SaveData.ParseJson(JsonUtility.ToJson(snapshot)).sedimentProcessing;
            var resumed = new SedimentProcessing(450_000, 100);
            resumed.Restore(loaded);
            Assert.That(resumed.RawGrams, Is.EqualTo(29_000));
            Assert.That(resumed.Manual.elapsed, Is.EqualTo(2.5));
            Assert.That(resumed.Sluice.elapsed, Is.EqualTo(2.5));
            Assert.That(resumed.Sluice.outputs, Is.EqualTo(boat.Sluice.outputs));
            resumed.Tick(0);
            Assert.That(resumed.Sluice.elapsed, Is.EqualTo(2.5));
            resumed.Tick(11.25);
            Assert.That(resumed.Manual.IsComplete, Is.True);
            Assert.That(resumed.Sluice.IsComplete, Is.False);
            resumed.Tick(0.25);
            Assert.That(resumed.Sluice.IsComplete, Is.True);
        }

        [Test]
        public void RateRulesRetainLegacyReservationsAndDrainOverCapStores()
        {
            var legacy = new SedimentProcessing(6_000_000, 5);
            var stock = new SedimentStock(6_000_000);
            stock.Restore(5_500_000, 0, carriedRegions: new[] { new SedimentRegionMass { regionId = West, grams = 5_500_000 } });
            Assert.That(legacy.Deposit(stock), Is.EqualTo(5_500_000));
            Assert.That(Start(legacy, SedimentStation.Manual, 30_000), Is.True);
            legacy.Tick(2);
            var snapshot = legacy.Capture();
            var boat = new SedimentProcessing(4_800_000, 7);
            Assert.That(boat.IsValidSave(snapshot, Settings, _ => Distribution, LegacySettings), Is.False);
            Assert.That(boat.IsValidSave(snapshot, Settings, _ => Distribution, LegacySettings, legacySnapshot: true), Is.True);
            boat.Restore(snapshot, legacySnapshot: true);
            Assert.That(boat.RawGrams, Is.EqualTo(5_470_000));
            var draining = boat.Capture();
            Assert.That(draining.legacyRawGrams, Is.EqualTo(boat.RawGrams));
            Assert.That(boat.IsValidSave(draining, Settings, _ => Distribution, LegacySettings), Is.True);
            draining.regions[0].rawGrams++;
            Assert.That(boat.IsValidSave(draining, Settings, _ => Distribution, LegacySettings), Is.False);
            boat.Restore(boat.Capture());
            Assert.That(boat.Deposit(Carried(10_000)), Is.Zero);
            boat.Tick(2);
            Assert.That(boat.Manual.IsComplete, Is.True);
            Assert.That(boat.TryCollect(SedimentStation.Manual, new ResourceStore(10_000)), Is.True);
            Assert.That(boat.TryStart(SedimentStation.Manual, 600_000, 24, _ => Distribution, SedimentProcessing.RateRule), Is.True);
            Assert.That(boat.TryStart(SedimentStation.Sluice, 2_400_000, 12, _ => Distribution, SedimentProcessing.RateRule), Is.True);
            Assert.That(boat.Manual.duration, Is.EqualTo(24d));
            Assert.That(boat.Sluice.duration, Is.EqualTo(12d));
            Assert.That(boat.RawGrams, Is.EqualTo(2_470_000));
            Assert.That(boat.Deposit(Carried(10_000)), Is.EqualTo(10_000));
            Assert.That(boat.Capture().legacyRawGrams, Is.Zero);
            Assert.That(boat.IsValidSave(boat.Capture(), Settings, _ => Distribution), Is.True);

            (long, double) Settings(SedimentStation station) =>
                station == SedimentStation.Manual ? (600_000, 24d) : (2_400_000, 12d);

            (long, double) LegacySettings(SedimentStation station) =>
                station == SedimentStation.Manual ? (30_000, 4d) : (300_000, 14d);
        }

        [Test]
        public void SharedBalancePaysAndPurchasesOnlyOnce()
        {
            const string upgrade = "upgrade.sediment_processing";
            var economy = new OperationEconomy();
            var inventory = new InventoryState(12);
            Assert.That(economy.TryPurchase(upgrade, 2, 2, 70), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(economy.TrySellResource(inventory, "sediment.raw", 1, 70, out _), Is.EqualTo(EconomyResult.InvalidAmount));
            inventory.Bank.TryAdd(Copper, 10);
            Assert.That(economy.TrySellResource(inventory, Copper, 10, 8, out long earned), Is.EqualTo(EconomyResult.Success));
            Assert.That(earned, Is.EqualTo(80));
            Assert.That(economy.TrySellResource(inventory, Copper, 10, 8, out _), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(economy.TryPurchase(upgrade, 2, 2, 70), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.TryPurchase(upgrade, 2, 2, 70), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(economy.Balance, Is.EqualTo(10));
        }

        private static bool Start(SedimentProcessing boat, SedimentStation station, long mass) =>
            boat.TryStart(station, mass, station == SedimentStation.Manual ? 4d : 14d, _ => Distribution);

        private static SedimentStock Carried(long grams)
        {
            var stock = new SedimentStock(700_000);
            stock.Restore(grams, 0, carriedRegions: new[] { new SedimentRegionMass { regionId = West, grams = grams } });
            return stock;
        }

        private static ExcavationState Region(string id)
        {
            int samples = 33 * 33;
            var grid = new ExcavationGrid(1, 1, 125, new int[samples], Enumerable.Repeat(-1000, samples).ToArray());
            return new ExcavationState(id, 1, grid, 1000, slopePercent: 0);
        }
    }
}
