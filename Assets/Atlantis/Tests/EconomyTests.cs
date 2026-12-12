using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;

namespace Atlantis.Tests.EditMode
{
    public sealed class EconomyTests
    {
        private OperationEconomy economy;

        private bool previousLegacySystems;

        [TearDown]
        public void RestoreGameplayRules() => GameplayRules.LegacySystems = previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            economy = new OperationEconomy();
            Assert.That(economy.TryAddCargo(new CargoEntry("chest", "salvage.def.treasure_chest", 100, false)), Is.True);
            Assert.That(economy.TryAddCargo(new CargoEntry("statue", "salvage.def.ancient_statue", 500, false)), Is.True);
            Assert.That(economy.TryAddCargo(new CargoEntry("tablet", "salvage.def.story", 900, true)), Is.True);
        }

        [Test]
        public void CreditIncomeIgnoresNonPositiveAndOverflowingAmounts()
        {
            GameplayRules.LegacySystems = false;
            int changes = 0;
            economy.Changed += () => changes++;
            Assert.That(economy.CreditIncome(0), Is.False);
            Assert.That(economy.CreditIncome(-1), Is.False);
            Assert.That(economy.CreditIncome(long.MaxValue), Is.True);
            Assert.That(economy.CreditIncome(1), Is.False);
            Assert.That(economy.Balance, Is.EqualTo(long.MaxValue));
            Assert.That(changes, Is.EqualTo(1));
        }

        [Test]
        public void V2SellingLeavesCargoAndMineralsUntouched()
        {
            GameplayRules.LegacySystems = false;
            economy.TryAddCargo(new CargoEntry("chest", "chest", 100, false));
            int cargoCount = economy.Cargo.Count;
            var inventory = new InventoryState(12);
            inventory.Bank.TryAdd("ore", 2);

            Assert.That(economy.TrySell("chest", out _), Is.EqualTo(EconomyResult.NotSellable));
            Assert.That(economy.SellAllCargo(), Is.Zero);
            Assert.That(economy.TrySellResource(inventory, "ore", 2, 10, out _), Is.EqualTo(EconomyResult.NotSellable));
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(economy.Cargo.Count, Is.EqualTo(cargoCount));
            Assert.That(inventory.Bank.Count("ore"), Is.EqualTo(2));
        }

        [Test]
        public void StartsAtZeroAndDeliveryAloneEarnsNothing()
        {
            Assert.That(new OperationEconomy().Balance, Is.Zero);
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(economy.SellableCount, Is.EqualTo(2));
            Assert.That(economy.SellableValue, Is.EqualTo(600));
        }

        [Test]
        public void CargoIsSoldExactlyOnce()
        {
            Assert.That(economy.TryAddCargo(new CargoEntry("chest", "salvage.def.treasure_chest", 100, false)), Is.False,
                "The same load cannot enter cargo twice.");
            Assert.That(economy.TrySell("chest", out int earned), Is.EqualTo(EconomyResult.Success));
            Assert.That(earned, Is.EqualTo(100));
            Assert.That(economy.TrySell("chest", out earned), Is.EqualTo(EconomyResult.UnknownItem));
            Assert.That(earned, Is.Zero);
            Assert.That(economy.Balance, Is.EqualTo(100));
        }

        [Test]
        public void StoryItemsAreNeverSold()
        {
            Assert.That(economy.TrySell("tablet", out _), Is.EqualTo(EconomyResult.NotSellable));
            Assert.That(economy.SellAllCargo(), Is.EqualTo(600));
            Assert.That(economy.Cargo.Select(entry => entry.Id), Is.EqualTo(new[] { "tablet" }));
            Assert.That(economy.SellAllCargo(), Is.Zero);
            Assert.That(economy.Balance, Is.EqualTo(600));
        }

        [Test]
        public void InvalidCargoIsRejected()
        {
            Assert.That(economy.TryAddCargo(null), Is.False);
            Assert.That(economy.TryAddCargo(new CargoEntry("", "salvage.def.x", 1, false)), Is.False);
            Assert.That(economy.TryAddCargo(new CargoEntry("neg", "salvage.def.x", -5, false)), Is.False);
        }

        [Test]
        public void BagSalvageSellsFromBagThenBankWithoutOverselling()
        {
            var inventory = new InventoryState(12);
            inventory.Bag.TryAdd("item.gold_coin", 2);
            inventory.Bank.TryAdd("item.gold_coin", 1);
            Assert.That(economy.TrySellResource(inventory, "item.gold_coin", 4, 150, out long earned),
                Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(inventory.Bag.Count("item.gold_coin"), Is.EqualTo(2), "A rejected sale changes nothing.");
            Assert.That(economy.TrySellResource(inventory, "item.gold_coin", 1, -1, out _), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(economy.TrySellResource(inventory, "item.gold_coin", 0, 150, out _), Is.EqualTo(EconomyResult.InvalidAmount));

            Assert.That(economy.TrySellResource(inventory, "item.gold_coin", 3, 150, out earned), Is.EqualTo(EconomyResult.Success));
            Assert.That(earned, Is.EqualTo(450));
            Assert.That(inventory.Bag.Count("item.gold_coin") + inventory.Bank.Count("item.gold_coin"), Is.Zero);
            Assert.That(economy.TrySellResource(inventory, "item.gold_coin", 1, 150, out _), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(economy.Balance, Is.EqualTo(450));
        }

        [Test]
        public void PurchasesNeedFundsOrderAndHappenOnce()
        {
            Assert.That(economy.Level("upgrade.carry"), Is.EqualTo(1));
            Assert.That(economy.TryPurchase("upgrade.carry", 2, 3, 200), Is.EqualTo(EconomyResult.InsufficientFunds));
            economy.SellAllCargo();
            Assert.That(economy.TryPurchase("upgrade.carry", 3, 3, 200), Is.EqualTo(EconomyResult.RequiresPreviousLevel));
            Assert.That(economy.TryPurchase("upgrade.carry", 2, 3, -1), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(economy.TryPurchase("", 2, 3, 0), Is.EqualTo(EconomyResult.UnknownItem));
            Assert.That(economy.TryPurchase("upgrade.carry", 2, 3, 200), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.TryPurchase("upgrade.carry", 2, 3, 200), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(economy.Balance, Is.EqualTo(400));
            Assert.That(economy.TryPurchase("upgrade.fins", 2, 2, 100, "upgrade.carry", 3),
                Is.EqualTo(EconomyResult.MissingRequirement));
            Assert.That(economy.TryPurchase("upgrade.fins", 2, 2, 100), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.TryPurchase("upgrade.fins", 3, 2, 0), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(economy.Balance, Is.EqualTo(300));
        }

        [Test]
        public void SaveRoundTripKeepsBalanceCargoAndLevels()
        {
            economy.TrySell("chest", out _);
            economy.TryPurchase("upgrade.bag", 2, 2, 50);
            EconomySaveData saved = economy.ToSaveData(new[]
            {
                new SpawnPointSaveData { pointId = "spawn.a", generation = 3, active = false, remainingSeconds = 40f }
            });

            var restored = new OperationEconomy();
            restored.Restore(saved);
            Assert.That(restored.Balance, Is.EqualTo(50));
            Assert.That(restored.Cargo.Select(entry => entry.Id), Is.EquivalentTo(new[] { "statue", "tablet" }));
            Assert.That(restored.Cargo.Single(entry => entry.Id == "tablet").IsSellable, Is.False);
            Assert.That(restored.Level("upgrade.bag"), Is.EqualTo(2));
            Assert.That(saved.spawnPoints.Single().generation, Is.EqualTo(3));

            restored.Restore(null);
            Assert.That(restored.Balance, Is.Zero);
            Assert.That(restored.Cargo, Is.Empty);
        }

        [Test]
        public void OldSaveJsonHasNoEconomyBlock()
        {
            SaveData save = SaveData.ParseJson("{\"schemaVersion\":2,\"contentVersion\":1,\"worldId\":\"w\",\"saveSequence\":1," +
                "\"worldClock\":0,\"exploration\":{\"signals\":[],\"locations\":[],\"findings\":[],\"journalEntries\":[]," +
                "\"cells\":[],\"markers\":[]},\"campBank\":[],\"nodeStates\":[],\"playerStates\":[],\"creatureStates\":[]," +
                "\"recoveryBags\":[]}");
            Assert.That(save, Is.Not.Null);
            Assert.That(save.economy, Is.Null);
            Assert.That(Validator().Validate(save), Has.No.Member("Invalid economy"));
        }

        [TestCase(-1L, "salvage.def.treasure_chest", 0, "upgrade.carry", 2, "spawn.a")]
        [TestCase(0L, "salvage.def.unknown", 0, "upgrade.carry", 2, "spawn.a")]
        [TestCase(0L, "salvage.def.treasure_chest", -3, "upgrade.carry", 2, "spawn.a")]
        [TestCase(0L, "salvage.def.treasure_chest", 0, "upgrade.unknown", 2, "spawn.a")]
        [TestCase(0L, "salvage.def.treasure_chest", 0, "upgrade.carry", 4, "spawn.a")]
        [TestCase(0L, "salvage.def.treasure_chest", 0, "upgrade.carry", 2, "spawn.unknown")]
        public void ValidatorRejectsTamperedEconomy(long balance, string definition, int value, string upgrade, int level,
            string point)
        {
            Assert.That(Validator().Validate(SaveWith(balance, definition, value, upgrade, level, point)),
                Has.Member("Invalid economy"));
        }

        [Test]
        public void ValidatorAcceptsAValidEconomy()
        {
            Assert.That(Validator().Validate(SaveWith(10, "salvage.def.treasure_chest", 100, "upgrade.carry", 3, "spawn.a")),
                Has.No.Member("Invalid economy"));
        }

        [TestCase("Copper", 4)]
        [TestCase("Silver", 8)]
        [TestCase("Gold", 20)]
        [TestCase("Ruby", 40)]
        [TestCase("OldCoin", 60)]
        public void SedimentMineralPricesMatchTheFirstLoop(string name, int price)
        {
            var mineral = AssetDatabase.LoadAssetAtPath<SedimentMineralDefinition>(
                $"Assets/Atlantis/Content/Data/Excavation/Mineral_{name}.asset");
            Assert.That(mineral.price, Is.EqualTo(price));
        }

        [TestCase("Carry", "upgrade.carry", UpgradeStat.CarryCapacity, new[] { 0, 250, 650 }, new[] { 50f, 100f, 200f })]
        [TestCase("Balloon", "upgrade.balloon", UpgradeStat.BalloonCapacity, new[] { 0, 450, 1200 }, new[] { 150f, 500f, 1000f })]
        [TestCase("Fins", "upgrade.fins", UpgradeStat.SwimSpeed, new[] { 0, 250 }, new[] { 1f, 1.25f })]
        [TestCase("Oxygen", "upgrade.oxygen", UpgradeStat.OxygenCapacity, new[] { 0, 350, 950 }, new[] { 120f, 160f, 220f })]
        [TestCase("Bag", "upgrade.bag", UpgradeStat.BagCapacity, new[] { 0, 180 }, new[] { 12f, 24f })]
        [TestCase("Vacuum", "upgrade.vacuum", UpgradeStat.Vacuum, new[] { 0, 500 }, new[] { 0f, 1f })]
        [TestCase("Pressure", "upgrade.pressure", UpgradeStat.SafeDepth, new[] { 0, 450, 1000 }, new[] { 30f, 50f, 80f })]
        [TestCase("SedimentCarry", "upgrade.sediment_carry", UpgradeStat.SedimentCarry, new[] { 0, 550, 1150 }, new[] { 600f, 1200f, 2400f })]
        [TestCase("Sediment", "upgrade.sediment_processing", UpgradeStat.SedimentProcessing, new[] { 0, 150 }, new[] { 600f, 2400f })]
        [TestCase("Saddle", "upgrade.saddle", UpgradeStat.EquipmentItem, new[] { 0, 150 }, new[] { 0f, 1f })]
        [TestCase("SharkSonar", "upgrade.shark_sonar", UpgradeStat.EquipmentItem, new[] { 0, 200 }, new[] { 0f, 1f })]
        public void UpgradeDefinitionsMatchTheBrief(string file, string id, UpgradeStat stat, int[] prices, float[] values)
        {
            var upgrade = AssetDatabase.LoadAssetAtPath<EquipmentUpgradeDefinition>(
                $"Assets/Atlantis/Content/Data/Upgrades/Upgrade_{file}.asset");
            Assert.That(upgrade, Is.Not.Null, "Rebuild Prototype_CoralGardens to create upgrade data.");
            Assert.That(upgrade.id, Is.EqualTo(id));
            Assert.That(upgrade.stat, Is.EqualTo(stat));
            Assert.That(upgrade.levels.Select(level => level.price), Is.EqualTo(prices));
            Assert.That(upgrade.levels.Select(level => level.value), Is.EqualTo(values));
            Assert.That(string.IsNullOrWhiteSpace(upgrade.displayName) || string.IsNullOrWhiteSpace(upgrade.description), Is.False);
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            Assert.That(content.upgrades, Does.Contain(upgrade));
            Assert.That(content.salvage.Length, Is.GreaterThanOrEqualTo(5));
        }

        // Carry upgrades and the first paid balloon unlock more recoveries in this operation set.
        [Test]
        public void EconomyBalanceKeepsEveryRecoveryMethodWorthwhile()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            SalvageDefinition Find(string id) => content.FindSalvage(id);
            int coin = Find("salvage.def.gold_coin").baseValue, chest = Find("salvage.def.treasure_chest").baseValue;
            Assert.That(coin * 4, Is.LessThan(chest), "Carrying a chest pays more than picking up a handful of coins.");
            Assert.That(Find("salvage.def.heavy_metal").baseValue, Is.GreaterThan(chest));
            Assert.That(Find("salvage.def.operation_statue").baseValue,
                Is.GreaterThan(content.FindUpgrade(UpgradeStat.BalloonCapacity).At(2).price), "Balloon II pays back on one statue.");
            Assert.That(Find("salvage.def.ancient_ring").baseValue, Is.GreaterThan(chest), "Rare buried finds are exciting.");

            foreach (EquipmentUpgradeDefinition upgrade in content.upgrades)
                for (int level = 2; level <= upgrade.MaxLevel; level++)
                    Assert.That(upgrade.At(level).value, Is.GreaterThan(upgrade.At(level - 1).value), upgrade.id);

            float[] carry = content.FindUpgrade(UpgradeStat.CarryCapacity).levels.Select(level => level.value).ToArray();
            float[] balloon = content.FindUpgrade(UpgradeStat.BalloonCapacity).levels.Select(level => level.value).ToArray();
            for (int level = 1; level < carry.Length; level++)
                Assert.That(content.salvage.Any(item => item.requiredLiftKg > carry[level - 1] && item.requiredLiftKg <= carry[level] &&
                    (item.methods & (SalvageTransport.Carry | SalvageTransport.CoopCarry)) != 0),
                    Is.True, $"Carry level {level + 1} must open a new recovery.");
            SalvageDefinition statue = Find("salvage.def.operation_statue");
            int sockets = statue.liftSockets.Length;
            Assert.That(balloon[0] * sockets, Is.LessThan(statue.requiredLiftKg));
            Assert.That(balloon[0] * (sockets - 1) + balloon[1], Is.GreaterThanOrEqualTo(statue.requiredLiftKg));

            int starting = 4 * coin + 3 * chest;
            Assert.That(starting, Is.GreaterThanOrEqualTo(content.upgrades.Where(upgrade => upgrade.MaxLevel > 1)
                .Min(upgrade => upgrade.At(2).price)), "The camp field alone pays for a first upgrade.");
        }

        private static SaveValidator Validator() => new()
        {
            WorldId = "w", ContentVersion = 1, PlayerId = "p", RegionId = "r",
            Resources = new HashSet<string>(), Equipment = new HashSet<string>(), Plans = new HashSet<string>(),
            Signals = new HashSet<string>(), JournalEntries = new HashSet<string>(),
            LocationJournals = new Dictionary<string, string>(), FindingJournals = new Dictionary<string, string>(),
            NodeStocks = new Dictionary<string, int>(), CreatureSlots = new Dictionary<string, string>(),
            IsCheckpoint = _ => true, IsPlayerProgressionValid = (_, _) => true,
            SalvageDefinitions = new HashSet<string> { "salvage.def.treasure_chest" },
            UpgradeMaxLevels = new Dictionary<string, int> { ["upgrade.carry"] = 3 },
            SpawnPoints = new HashSet<string> { "spawn.a" }
        };

        private static SaveData SaveWith(long balance, string definition, int value, string upgrade, int level, string point) => new()
        {
            schemaVersion = SaveData.CurrentSchema, contentVersion = 1, worldId = "w", saveSequence = 1, worldClock = 0,
            tutorial = new TutorialSaveData(),
            economy = new EconomySaveData
            {
                balance = balance,
                cargo = new[] { new CargoSaveData { id = "salvage.x", definitionId = definition, value = value } },
                upgrades = new[] { new UpgradeLevelSaveData { upgradeId = upgrade, level = level } },
                spawnPoints = new[] { new SpawnPointSaveData { pointId = point, generation = 1, remainingSeconds = 0f } }
            }
        };
    }
}
