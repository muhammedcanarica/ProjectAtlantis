using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;

namespace Atlantis.Tests.EditMode
{
    // ATL-C04: five ship levels set the fleet capacity; the level is an economy level saved with the operation.
    public sealed class ShipGrowthTests
    {
        private ShipGrowthDefinition ship;

        [SetUp]
        public void SetUp()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            ship = content.ship;
            Assert.That(ship, Is.Not.Null, "Run Atlantis > Setup Ships.");
            Assert.That(content.UpgradeMaxLevels()[ship.id], Is.EqualTo(5), "Saves validate the ship level.");
        }

        [Test]
        public void ShipLevelsMatchTheDraftBrief()
        {
            Assert.That(ship.id, Is.EqualTo("ship.expedition"));
            Assert.That(ship.levels.Select(level => level.name), Is.EqualTo(new[]
                { "Küçük Tekne", "Balıkçı Teknesi", "Araştırma Gemisi", "Okyanus Gemisi", "Atlantis Sefer Gemisi" }));
            Assert.That(ship.levels.Select(level => level.fleetCapacity), Is.EqualTo(new[] { 3, 8, 16, 32, 64 }));
            Assert.That(ship.At(1).price, Is.Zero, "The starting boat is free.");
            for (int level = 2; level <= ship.MaxLevel; level++)
                Assert.That(ship.At(level).price, Is.GreaterThan(ship.At(level - 1).price));
            foreach (var level in ship.levels)
            {
                Assert.That(level.prefab, Is.Not.Null, level.name);
                Assert.That(level.icon, Is.Not.Null, "Run Atlantis > Bake Ship Icons.");
            }
        }

        [Test]
        public void UpgradeChargesOnceAndStopsAtTheLargestShip()
        {
            var economy = new OperationEconomy();
            Assert.That(ship.Level(economy), Is.EqualTo(1));
            Assert.That(ship.Capacity(economy), Is.EqualTo(3));
            Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(ship.Level(economy), Is.EqualTo(1));

            Assert.That(economy.CreditIncome(ship.At(2).price + 1), Is.True);
            Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.Success));
            Assert.That(economy.Balance, Is.EqualTo(1), "The price is charged exactly once.");
            Assert.That(ship.Capacity(economy), Is.EqualTo(8));
            Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(economy.Balance, Is.EqualTo(1));

            for (int level = 3; level <= ship.MaxLevel; level++)
            {
                Assert.That(economy.CreditIncome(ship.At(level).price), Is.True);
                Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.Success));
            }
            Assert.That(ship.Capacity(economy), Is.EqualTo(64));
            Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(economy.Balance, Is.EqualTo(1));

            var restored = new OperationEconomy();
            restored.Restore(economy.ToSaveData(System.Array.Empty<SpawnPointSaveData>()));
            Assert.That(ship.Level(restored), Is.EqualTo(5));
        }
    }
}
