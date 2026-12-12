using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;

namespace Atlantis.Tests.EditMode
{
    public sealed class ExpeditionTests
    {
        private ExpeditionState state;

        private bool previousLegacySystems;

        [TearDown]
        public void RestoreGameplayRules() => GameplayRules.LegacySystems = previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            state = new ExpeditionState();
            state.RegisterPoi(new PoiRule("poi.field", null, startsLocated: true));
            state.RegisterPoi(new PoiRule("poi.wreck", null, startsLocated: false));
            state.RegisterPoi(new PoiRule("poi.vessel", "clue.log", startsLocated: false));
            state.RegisterPoi(new PoiRule("poi.ruin", "clue.record", startsLocated: false));
            state.RegisterClue(new ClueRule("clue.log", "poi.wreck", null, new[] { "poi.vessel" }));
            state.RegisterClue(new ClueRule("clue.record", "poi.vessel", new[] { "clue.log" }, new[] { "poi.ruin" }));
            state.RegisterClue(new ClueRule("clue.tablet", "poi.ruin", new[] { "clue.record" }, null));
            state.RegisterDig("dig.coin", 2);
            state.RegisterDig("dig.tablet", 5);
        }

        [Test]
        public void OnlyOpenPointsStartVisibleAndLockedOnesCannotBeLocated()
        {
            Assert.That(state.Status("poi.field"), Is.EqualTo(PoiStatus.Located));
            Assert.That(state.Status("poi.wreck"), Is.EqualTo(PoiStatus.Unknown));
            Assert.That(state.TryLocate("poi.vessel"), Is.EqualTo(ExpeditionResult.Locked));
            Assert.That(state.TryDiscover("poi.vessel"), Is.EqualTo(ExpeditionResult.Locked));
            Assert.That(state.TryLocate("poi.missing"), Is.EqualTo(ExpeditionResult.UnknownTarget));
            Assert.That(state.TryLocate(null), Is.EqualTo(ExpeditionResult.UnknownTarget));
            Assert.That(state.TryLocate("poi.wreck"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.TryLocate("poi.wreck"), Is.EqualTo(ExpeditionResult.AlreadyDone));
        }

        [Test]
        public void ThreeClueChainUnlocksInOrderAndCountsOnce()
        {
            Assert.That(state.TryFindClue("clue.record"), Is.EqualTo(ExpeditionResult.MissingPrerequisite));
            Assert.That(state.TryFindClue("clue.log"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.Status("poi.vessel"), Is.EqualTo(PoiStatus.Located), "The log gives the vessel's position.");
            Assert.That(state.TryFindClue("clue.log"), Is.EqualTo(ExpeditionResult.AlreadyDone), "A second diver gets no extra progress.");
            Assert.That(state.Status("poi.ruin"), Is.EqualTo(PoiStatus.Unknown));
            Assert.That(state.TryFindClue("clue.tablet"), Is.EqualTo(ExpeditionResult.MissingPrerequisite));
            Assert.That(state.TryFindClue("clue.record"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.Status("poi.ruin"), Is.EqualTo(PoiStatus.Located));
            Assert.That(state.TryFindClue("clue.tablet"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.FoundClues, Is.EqualTo(new[] { "clue.log", "clue.record", "clue.tablet" }));
            Assert.That(state.TryFindClue("clue.unknown"), Is.EqualTo(ExpeditionResult.UnknownTarget));
        }

        [Test]
        public void DiscoveryAndCompletionFollowEachOther()
        {
            Assert.That(state.TryComplete("poi.wreck"), Is.EqualTo(ExpeditionResult.MissingPrerequisite));
            Assert.That(state.TryDiscover("poi.wreck"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.TryDiscover("poi.wreck"), Is.EqualTo(ExpeditionResult.AlreadyDone));
            Assert.That(state.TryLocate("poi.wreck"), Is.EqualTo(ExpeditionResult.AlreadyDone), "Sonar never downgrades a visit.");
            Assert.That(state.TryComplete("poi.wreck"), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(state.TryComplete("poi.wreck"), Is.EqualTo(ExpeditionResult.AlreadyDone));
        }

        [Test]
        public void DigCompletesOnceAndRejectsInvalidWork()
        {
            Assert.That(state.TryDig("dig.coin", 0, out _), Is.EqualTo(ExpeditionResult.InvalidRequest));
            Assert.That(state.TryDig("dig.none", 1, out _), Is.EqualTo(ExpeditionResult.UnknownTarget));
            Assert.That(state.TryDig("dig.coin", 1, out bool done), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(done, Is.False);
            Assert.That(state.DigProgress("dig.coin"), Is.EqualTo(1));
            Assert.That(state.TryDig("dig.coin", 3, out done), Is.EqualTo(ExpeditionResult.Success));
            Assert.That(done, Is.True);
            Assert.That(state.DigProgress("dig.coin"), Is.EqualTo(2), "Progress is capped at the requirement.");
            Assert.That(state.TryDig("dig.coin", 1, out done), Is.EqualTo(ExpeditionResult.AlreadyDone));
            Assert.That(done, Is.False, "The same buried find cannot be dug out twice.");
        }

        [Test]
        public void SaveRoundTripReplaysTheChainAndIgnoresSkippedClues()
        {
            state.TryFindClue("clue.log");
            state.TryDiscover("poi.wreck");
            state.TryDig("dig.tablet", 3, out _);
            state.TryDig("dig.coin", 2, out _);
            ExpeditionSaveData saved = state.ToSaveData();

            ExpeditionState restored = Fresh();
            restored.Restore(saved);
            Assert.That(restored.HasClue("clue.log"), Is.True);
            Assert.That(restored.Status("poi.wreck"), Is.EqualTo(PoiStatus.Discovered));
            Assert.That(restored.Status("poi.vessel"), Is.EqualTo(PoiStatus.Located));
            Assert.That(restored.DigProgress("dig.tablet"), Is.EqualTo(3));
            Assert.That(restored.IsExcavated("dig.coin"), Is.True);

            // An edited save naming a later clue without its prerequisite does not skip the chain.
            ExpeditionState tampered = Fresh();
            tampered.Restore(new ExpeditionSaveData
            {
                clues = new[] { "clue.tablet" }, pois = new[] { new PoiSaveData { poiId = "poi.ruin", status = 2 } },
                digs = new DigSaveData[0]
            });
            Assert.That(tampered.HasClue("clue.tablet"), Is.False);
            Assert.That(tampered.Status("poi.ruin"), Is.EqualTo(PoiStatus.Unknown));

            // Older saves have no expedition block.
            ExpeditionState legacy = Fresh();
            legacy.Restore(null);
            Assert.That(legacy.Status("poi.field"), Is.EqualTo(PoiStatus.Located));
            Assert.That(legacy.FoundClues, Is.Empty);
        }

        [TestCase("poi.unknown", 2, "clue.log", "dig.coin", 1)]
        [TestCase("poi.wreck", 0, "clue.log", "dig.coin", 1)]
        [TestCase("poi.wreck", 4, "clue.log", "dig.coin", 1)]
        [TestCase("poi.wreck", 2, "clue.unknown", "dig.coin", 1)]
        [TestCase("poi.wreck", 2, "clue.log", "dig.unknown", 1)]
        [TestCase("poi.wreck", 2, "clue.log", "dig.coin", 0)]
        public void ValidatorRejectsTamperedExpedition(string poi, int status, string clue, string dig, int progress)
        {
            Assert.That(Validator().Validate(Save(poi, status, clue, dig, progress)), Has.Member("Invalid expedition"));
        }

        [Test]
        public void ValidatorAcceptsValidExpeditionAndOldSaves()
        {
            Assert.That(Validator().Validate(Save("poi.wreck", 3, "clue.log", "dig.coin", 2)), Has.No.Member("Invalid expedition"));
            SaveData old = Save("poi.wreck", 3, "clue.log", "dig.coin", 2);
            old.expedition = null;
            old.salvagePositions = null;
            Assert.That(Validator().Validate(old), Has.No.Member("Invalid expedition"));
            old.salvagePositions = new[] { new SalvagePositionSaveData { id = "salvage.x", x = float.NaN } };
            Assert.That(Validator().Validate(old), Has.Member("Invalid expedition"));
            old.salvagePositions = new[] { new SalvagePositionSaveData { id = "salvage.x", floating = 3 } };
            Assert.That(Validator().Validate(old), Has.Member("Invalid expedition"));
            old.salvagePositions = null;
            old.goals = new[] { "sell", "level.up" };
            Assert.That(Validator().Validate(old), Has.Member("Invalid expedition"), "Unknown goals are rejected.");
            old.goals = new[] { "sell", "clue" };
            Assert.That(Validator().Validate(old), Has.No.Member("Invalid expedition"));
        }

        [TestCase("Sonar", "upgrade.sonar", UpgradeStat.SonarRange, new[] { 0, 300, 900 }, new[] { 40f, 100f, 200f })]
        [TestCase("Detector", "upgrade.detector", UpgradeStat.DetectorRange, new[] { 0, 200 }, new[] { 8f, 16f })]
        [TestCase("Dig", "upgrade.dig", UpgradeStat.DigPower, new[] { 0, 200 }, new[] { 1f, 3f })]
        public void ExplorationUpgradesAreInTheShop(string file, string id, UpgradeStat stat, int[] prices, float[] values)
        {
            var upgrade = AssetDatabase.LoadAssetAtPath<EquipmentUpgradeDefinition>(
                $"Assets/Atlantis/Content/Data/Upgrades/Upgrade_{file}.asset");
            Assert.That(upgrade, Is.Not.Null, "Rebuild Prototype_CoralGardens to create upgrade data.");
            Assert.That(upgrade.id, Is.EqualTo(id));
            Assert.That(upgrade.stat, Is.EqualTo(stat));
            Assert.That(upgrade.levels.Select(level => level.price), Is.EqualTo(prices));
            Assert.That(upgrade.levels.Select(level => level.value), Is.EqualTo(values));
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            Assert.That(content.upgrades, Does.Contain(upgrade));
            Assert.That(content.UpgradeValue(new OperationEconomy(), stat, -1f), Is.EqualTo(values[0]), "Level 1 is free.");
        }

        [Test]
        public void ClueChainDataIsLinkedAndStoryCluesAreNotSalvage()
        {
            ClueDefinition Load(string file) =>
                AssetDatabase.LoadAssetAtPath<ClueDefinition>($"Assets/Atlantis/Content/Data/Expedition/Clue_{file}.asset");
            ClueDefinition log = Load("CaptainsLog"), record = Load("ResearchRecord"), tablet = Load("AncientTablet");
            Assert.That(log.unlocks.Single().id, Is.EqualTo("poi.research_vessel"));
            Assert.That(record.requiredClues.Single(), Is.SameAs(log));
            Assert.That(record.unlocks.Single().id, Is.EqualTo("poi.ancient_ruin"));
            Assert.That(tablet.requiredClues.Single(), Is.SameAs(record));
            Assert.That(record.unlocks.Single().requiredClue, Is.SameAs(record));
            var content = AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            Assert.That(content.salvage.Any(item => item.id.Contains("clue")), Is.False,
                "Clues never become sellable salvage.");
            Assert.That(content.FindItem("item.ancient_ring"), Is.Not.Null);
        }

        private ExpeditionState Fresh()
        {
            var fresh = new ExpeditionState();
            foreach (string id in new[] { "poi.field", "poi.wreck", "poi.vessel", "poi.ruin" })
                fresh.RegisterPoi(id switch
                {
                    "poi.field" => new PoiRule(id, null, true),
                    "poi.vessel" => new PoiRule(id, "clue.log", false),
                    "poi.ruin" => new PoiRule(id, "clue.record", false),
                    _ => new PoiRule(id, null, false)
                });
            fresh.RegisterClue(new ClueRule("clue.log", "poi.wreck", null, new[] { "poi.vessel" }));
            fresh.RegisterClue(new ClueRule("clue.record", "poi.vessel", new[] { "clue.log" }, new[] { "poi.ruin" }));
            fresh.RegisterClue(new ClueRule("clue.tablet", "poi.ruin", new[] { "clue.record" }, null));
            fresh.RegisterDig("dig.coin", 2);
            fresh.RegisterDig("dig.tablet", 5);
            return fresh;
        }

        private static SaveValidator Validator() => new()
        {
            WorldId = "w", ContentVersion = 1, PlayerId = "p", RegionId = "r",
            Resources = new HashSet<string>(), Equipment = new HashSet<string>(), Plans = new HashSet<string>(),
            Signals = new HashSet<string>(), JournalEntries = new HashSet<string>(),
            LocationJournals = new Dictionary<string, string>(), FindingJournals = new Dictionary<string, string>(),
            NodeStocks = new Dictionary<string, int>(), CreatureSlots = new Dictionary<string, string>(),
            IsCheckpoint = _ => true, IsPlayerProgressionValid = (_, _) => true,
            PointsOfInterest = new HashSet<string> { "poi.wreck" },
            Clues = new HashSet<string> { "clue.log" },
            Digs = new HashSet<string> { "dig.coin" }
        };

        private static SaveData Save(string poi, int status, string clue, string dig, int progress) => new()
        {
            schemaVersion = SaveData.CurrentSchema, contentVersion = 1, worldId = "w", saveSequence = 1, worldClock = 0,
            tutorial = new TutorialSaveData(),
            expedition = new ExpeditionSaveData
            {
                pois = new[] { new PoiSaveData { poiId = poi, status = status } },
                clues = new[] { clue },
                digs = new[] { new DigSaveData { buriedId = dig, progress = progress } }
            },
            salvagePositions = new[] { new SalvagePositionSaveData { id = "salvage.x", x = 1f, y = -10f, z = 2f } }
        };
    }
}
