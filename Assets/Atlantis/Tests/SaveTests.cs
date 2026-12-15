using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public sealed class SaveTests
    {
        private bool previousLegacySystems;
        private string directory;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            directory = Path.Combine(Path.GetTempPath(), "Atlantis-save-tests-" + Guid.NewGuid().ToString("N"));
        }

        [TearDown]
        public void TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }

        [Test]
        public void JsonUtilityRoundTripKeepsAtRiskEquipmentAndMap()
        {
            SaveData original = Snapshot();
            var loaded = SaveData.ParseJson(JsonUtility.ToJson(original));
            Assert.That(Validator().Validate(loaded), Is.Empty);
            Assert.That(loaded.playerStates[0].atRisk[0].amount, Is.EqualTo(1));
            Assert.That(loaded.creatureStates[0].equipped, Is.EqualTo(new[] { "saddle" }));
            Assert.That(loaded.exploration.cells, Is.EqualTo(original.exploration.cells));
            Assert.That(loaded.recoveryBags[0].id, Is.EqualTo(original.recoveryBags[0].id));
            Assert.That(loaded.recoveryBags[0].createdAt, Is.EqualTo(11));
            Assert.That(loaded.worldClock, Is.EqualTo(12.5));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void CreatureGrowthSaveKeepsEquipmentRightsAndDefaultsAbsentLevels(bool hasGrowth)
        {
            GameContent content = CreatureGrowthTests.LoadContent();
            var crab = content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
            var economy = new OperationEconomy();
            economy.Restore(new EconomySaveData { balance = 20_000 });
            var oxygen = content.FindUpgrade(UpgradeStat.OxygenCapacity);
            foreach (var upgrade in new[] { snail.ownership, oxygen })
                Assert.That(economy.TryPurchase(upgrade.id, 2, upgrade.MaxLevel, upgrade.At(2).price),
                    Is.EqualTo(EconomyResult.Success));
            if (hasGrowth)
            {
                Assert.That(crab.TryPurchase(economy, 2), Is.EqualTo(EconomyResult.Success));
                Assert.That(snail.TryPurchase(economy, 2), Is.EqualTo(EconomyResult.Success));
                Assert.That(snail.TryPurchase(economy, 3), Is.EqualTo(EconomyResult.Success));
            }

            var snapshot = Snapshot();
            snapshot.economy = economy.ToSaveData(null);
            string json = JsonUtility.ToJson(snapshot).Replace("\"companionSediment\":[],", string.Empty)
                .Replace("\"companionSediment\":null,", string.Empty);
            Assert.That(json, Does.Not.Contain("\"companionSediment\""));
            if (!hasGrowth)
            {
                Assert.That(json, Does.Not.Contain(crab.id));
                Assert.That(json, Does.Not.Contain(snail.id));
            }
            var validator = Validator();
            validator.UpgradeMaxLevels = content.UpgradeMaxLevels();
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), json);
            var store = new SaveFileStore(directory, value => JsonUtility.ToJson(value), SaveData.ParseJson,
                value => validator.Validate(value).Count == 0);
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));

            Assert.That(loaded.playerStates[0].companionSediment, Is.Null);
            var restored = new OperationEconomy();
            restored.Restore(loaded.economy);
            Assert.That(restored.Balance, Is.EqualTo(economy.Balance));
            Assert.That(crab.IsOwned(restored), Is.True);
            Assert.That(snail.IsOwned(restored), Is.True);
            Assert.That(restored.Level(oxygen.id), Is.EqualTo(2));
            Assert.That(restored.Level(snail.ownership.id), Is.EqualTo(2));
            Assert.That(restored.Level(crab.id), Is.EqualTo(hasGrowth ? 2 : 1));
            Assert.That(restored.Level(snail.id), Is.EqualTo(hasGrowth ? 3 : 1));
        }

        [TestCase("creature.crab", 1, true)]
        [TestCase("creature.snail", 3, true)]
        [TestCase("creature.crab", 4, true)]
        [TestCase("creature.crab", 5, true)]
        [TestCase("creature.crab", 6, false)]
        [TestCase("creature.snail", 4, true)]
        [TestCase("creature.snail", 5, true)]
        [TestCase("creature.snail", 6, false)]
        [TestCase("creature.unknown", 2, false)]
        public void CreatureGrowthSaveValidatesIdsAndLevelRange(string id, int level, bool valid)
        {
            var validator = Validator();
            validator.UpgradeMaxLevels = CreatureGrowthTests.LoadContent().UpgradeMaxLevels();
            var save = Snapshot();
            save.economy = new OperationEconomy().ToSaveData(null);
            save.economy.upgrades = new[]
            {
                new UpgradeLevelSaveData { upgradeId = "upgrade.vacuum", level = 2 },
                new UpgradeLevelSaveData { upgradeId = id, level = level }
            };
            bool accepted = validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))).Count == 0;
            Assert.That(accepted, Is.EqualTo(valid));
        }

        [TestCase(4, 300_000, 300_000, true)]
        [TestCase(3, 300_000, 300_000, false)]
        [TestCase(4, 300_001, 300_001, false)]
        [TestCase(4, 300_000, 299_999, false)]
        [TestCase(5, 1_500_000, 1_500_000, true)]
        [TestCase(5, 1_500_001, 1_500_001, false)]
        public void CompanionSedimentRequiresCapacityLevelAndRegionalMass(int level, long grams, long regional, bool valid)
        {
            var validator = Validator();
            const string crab = "creature.crab", region = "region.test";
            validator.UpgradeMaxLevels = new Dictionary<string, int> { [crab] = 5 };
            validator.CompanionCapacities = new Dictionary<(string, int), long>
                { [(crab, 4)] = 300_000, [(crab, 5)] = 1_500_000 };
            var save = Snapshot();
            save.economy = new OperationEconomy().ToSaveData(null);
            save.economy.upgrades = new[] { new UpgradeLevelSaveData { upgradeId = crab, level = level } };
            save.excavationRegions = new[] { new ExcavationSaveData { regionId = region, gridVersion = 1,
                removedGrams = grams, chunks = Array.Empty<ExcavationChunkSaveData>(), exposed = Array.Empty<string>() } };
            save.playerStates[0].companionSediment = new[] { new CompanionSedimentSaveData { creatureId = crab,
                grams = grams, regions = new[] { new SedimentRegionMass { regionId = region, grams = regional } } } };
            var reloaded = SaveData.ParseJson(JsonUtility.ToJson(save));

            Assert.That(validator.Validate(reloaded).Count == 0, Is.EqualTo(valid));
        }

        [TestCase("valid", true)]
        [TestCase("duplicate", false)]
        [TestCase("unknown species", false)]
        [TestCase("wrong id", false)]
        [TestCase("invalid level", false)]
        [TestCase("invalid position", false)]
        [TestCase("unknown stock id", false)]
        [TestCase("over capacity", false)]
        public void FleetSaveValidatesCreaturesAndTheirSediment(string variation, bool valid)
        {
            const string crab = "creature.crab", region = "region.test";
            var validator = Validator();
            validator.FleetSpeciesMaxLevels = new Dictionary<string, int> { [crab] = 5 };
            validator.CompanionCapacities = new Dictionary<(string, int), long> { [(crab, 4)] = 500 };
            var save = Snapshot();
            var creature = new FleetCreatureSaveData
            {
                id = variation == "wrong id" ? crab : crab + ".2",
                speciesId = variation == "unknown species" ? "creature.unknown" : crab,
                number = 2,
                level = variation == "invalid level" ? 3 : 4,
                position = new SavePosition { x = variation == "invalid position" ? float.NaN : 1f },
                state = (int)CompanionState.Waiting
            };
            save.fleet = new FleetSaveData { creatures = variation == "duplicate" ? new[] { creature, creature } : new[] { creature } };
            long grams = variation == "over capacity" ? 501 : 500;
            save.excavationRegions = new[] { new ExcavationSaveData { regionId = region, gridVersion = 1,
                removedGrams = grams, chunks = Array.Empty<ExcavationChunkSaveData>(), exposed = Array.Empty<string>() } };
            save.playerStates[0].companionSediment = new[] { new CompanionSedimentSaveData
            {
                creatureId = variation == "unknown stock id" ? crab + ".3" : crab + ".2", grams = grams,
                regions = new[] { new SedimentRegionMass { regionId = region, grams = grams } }
            } };

            if (variation == "invalid position")
                Assert.That(validator.Validate(save), Is.Not.Empty);
            else
                Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))).Count == 0, Is.EqualTo(valid));
        }

        [Test]
        public void ContactDiggerSaveValidatesOldLocksAndNewInstanceOwnershipAndStocks()
        {
            var content = UnityEditor.AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
            var octopus = content.FindGrowth(CreatureGrowthDefinition.OctopusId);
            var lobster = content.FindGrowth(CreatureGrowthDefinition.LobsterId);
            var growths = new[] { octopus, lobster };
            var validator = Validator();
            validator.UpgradeMaxLevels = content.UpgradeMaxLevels();
            validator.FleetSpeciesMaxLevels = growths.ToDictionary(growth => growth.id, growth => growth.MaxLevel);
            validator.GrowthOwnershipRequirements = growths.ToDictionary(growth => growth.id,
                growth => (growth.ownership.id, CreatureGrowthDefinition.OwnershipLevel));
            validator.CompanionCapacities = growths.ToDictionary(growth => (growth.id, 4),
                growth => growth.At(4).CompanionCapacityGrams);

            var save = Snapshot();
            Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))), Is.Empty);
            Assert.That(growths.All(growth => !growth.IsOwned(new OperationEconomy())), Is.True);

            save.economy = new OperationEconomy().ToSaveData(null);
            save.economy.upgrades = growths.Select(growth => new UpgradeLevelSaveData
                { upgradeId = growth.ownership.id, level = 2 }).ToArray();
            save.fleet = new FleetSaveData
            {
                creatures = growths.Select(growth => new FleetCreatureSaveData
                {
                    id = FleetCreature.MakeId(growth.id, 2), speciesId = growth.id, number = 2, level = 4,
                    position = new SavePosition(), state = (int)CompanionState.Waiting
                }).ToArray()
            };
            save.excavationRegions = new[] { new ExcavationSaveData
            {
                regionId = "region.test", gridVersion = 1, removedGrams = 2_000,
                chunks = Array.Empty<ExcavationChunkSaveData>(), exposed = Array.Empty<string>()
            } };
            save.playerStates[0].companionSediment = save.fleet.creatures.Select(creature => new CompanionSedimentSaveData
            {
                creatureId = creature.id, grams = 1_000,
                regions = new[] { new SedimentRegionMass { regionId = "region.test", grams = 1_000 } }
            }).ToArray();
            Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))), Is.Empty);

            save.economy.upgrades = save.economy.upgrades.Take(1).ToArray();
            Assert.That(validator.Validate(save), Is.Not.Empty, "The lobster cannot exist in a save without its unlock.");
        }

        [TestCase(1, "creature.whale.1", false, 4000, true)]
        [TestCase(1, "creature.whale", false, 4000, false)]
        [TestCase(1, "creature.whale.1", true, 4000, false)]
        [TestCase(4, "creature.whale.1", true, 24000, true)]
        [TestCase(4, "creature.whale.1", true, 24001, false)]
        [TestCase(6, "creature.whale.1", true, 24000, false)]
        public void WhaleFleetSaveValidatesNumberLevelTaskAndStock(int level, string id, bool auto, int litres, bool valid)
        {
            const string whale = FleetCreature.WhaleSpeciesId, region = "region.test";
            var validator = Validator();
            validator.FleetSpeciesMaxLevels = new Dictionary<string, int> { [whale] = 5 };
            validator.CompanionCapacities = new Dictionary<(string, int), long>
                { [(whale, 1)] = 4_000_000, [(whale, 4)] = 24_000_000 };
            var save = Snapshot();
            save.fleet = new FleetSaveData
            {
                creatures = new[] { new FleetCreatureSaveData
                {
                    id = id, speciesId = whale, number = 1, level = level, position = new SavePosition(),
                    whalePhase = WhalePhase.GoingToShip, autoHaul = auto, autoHaulRound = auto
                } }
            };
            long grams = litres * 1000L;
            save.excavationRegions = new[] { new ExcavationSaveData { regionId = region, gridVersion = 1,
                removedGrams = grams, chunks = Array.Empty<ExcavationChunkSaveData>(), exposed = Array.Empty<string>() } };
            save.playerStates[0].companionSediment = new[] { new CompanionSedimentSaveData
            {
                creatureId = id, grams = grams,
                regions = new[] { new SedimentRegionMass { regionId = region, grams = grams } }
            } };

            var reloaded = SaveData.ParseJson(JsonUtility.ToJson(save));
            Assert.That(reloaded.schemaVersion, Is.EqualTo(7));
            Assert.That(validator.Validate(reloaded).Count == 0, Is.EqualTo(valid));
        }

        [TestCase("digger", true)]
        [TestCase("missing", false)]
        [TestCase("whale", false)]
        [TestCase("duplicate", false)]
        public void WhaleFleetSaveRequiresExclusiveSavedDiggerTargets(string target, bool valid)
        {
            const string diggerId = "creature.crab.2";
            const string whale = FleetCreature.WhaleSpeciesId;
            var validator = Validator();
            validator.FleetSpeciesMaxLevels = new Dictionary<string, int> { [whale] = 5, ["creature.crab"] = 5 };
            var digger = new FleetCreatureSaveData
            {
                id = diggerId, speciesId = "creature.crab", number = 2, level = 4,
                position = new SavePosition(), state = (int)CompanionState.Waiting
            };
            var first = Pickup(1, target == "whale" ? $"{whale}.2" : target == "missing" ? "creature.crab.9" : diggerId);
            var second = Pickup(2, diggerId);
            var save = Snapshot();
            save.fleet = new FleetSaveData
            {
                creatures = target is "duplicate" or "whale" ? new[] { first, second, digger } : new[] { first, digger }
            };

            var restored = SaveData.ParseJson(JsonUtility.ToJson(save));
            Assert.That(validator.Validate(restored).Contains("Invalid creature fleet"), Is.EqualTo(!valid));

            static FleetCreatureSaveData Pickup(int number, string diggerTarget) => new()
            {
                id = FleetCreature.MakeId(FleetCreature.WhaleSpeciesId, number), speciesId = FleetCreature.WhaleSpeciesId,
                number = number, level = 4, position = new SavePosition(), whalePhase = WhalePhase.Collecting,
                targetDiggerId = diggerTarget
            };
        }

        [TestCase("valid", true)]
        [TestCase("duplicate area", false)]
        [TestCase("bad geometry", false)]
        [TestCase("missing assignment", false)]
        public void FleetAreaSaveValidatesTheAreaAndTheDeliveryAssignment(string variation, bool valid)
        {
            const string crab = "creature.crab", region = "region.test";
            var validator = Validator();
            validator.FleetSpeciesMaxLevels = new Dictionary<string, int> { [crab] = 5 };
            validator.IsDigAreaValid = area => area.regionId == region && area.sizeX >= 4f && area.sizeZ >= 4f;
            var save = Snapshot();
            var area = new DigAreaSaveData
            {
                id = "area.1", number = 1, regionId = region, x = 10f, z = -10f,
                sizeX = variation == "bad geometry" ? 3f : 10f, sizeZ = 10f
            };
            save.fleet = new FleetSaveData
            {
                areas = variation == "duplicate area" ? new[] { area, area } : new[] { area },
                creatures = new[] { new FleetCreatureSaveData
                {
                    id = crab + ".2", number = 2, speciesId = crab, level = 4, position = new SavePosition(),
                    state = (int)CompanionState.GoingToDelivery, areaId = variation == "missing assignment" ? "area.2" : area.id
                } }
            };
            Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))).Count == 0, Is.EqualTo(valid));
        }

        [TestCase(CompanionState.MovingToTarget, true, true)]
        [TestCase(CompanionState.Digging, true, true)]
        [TestCase(CompanionState.Waiting, true, false)]
        [TestCase(CompanionState.Digging, false, false)]
        public void FleetManualDigSaveRequiresAValidPhaseAndFiniteTarget(CompanionState phase, bool finiteTarget, bool valid)
        {
            const string crab = "creature.crab";
            var validator = Validator();
            validator.FleetSpeciesMaxLevels = new Dictionary<string, int> { [crab] = 5 };
            var save = Snapshot();
            save.fleet = new FleetSaveData
            {
                creatures = new[]
                {
                    new FleetCreatureSaveData
                    {
                        id = crab + ".2", speciesId = crab, number = 2, level = 4, state = (int)phase,
                        position = new SavePosition(), digRegionId = "excavation.test",
                        digTarget = new SavePosition { x = finiteTarget ? 1f : float.NaN }
                    }
                }
            };
            if (finiteTarget)
                save = SaveData.ParseJson(JsonUtility.ToJson(save));
            Assert.That(validator.Validate(save).Count == 0, Is.EqualTo(valid));
        }

        [TestCase(0, 1, true)]
        [TestCase(0, 2, false)]
        [TestCase(1, 3, false)]
        [TestCase(2, 3, true)]
        public void SaveRequiresVacuumOwnershipForGrownSnail(int vacuumLevel, int snailLevel, bool valid)
        {
            GameContent content = CreatureGrowthTests.LoadContent();
            var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
            var validator = Validator();
            validator.UpgradeMaxLevels = content.UpgradeMaxLevels();
            validator.GrowthOwnershipRequirements = new Dictionary<string, (string, int)>
            {
                [snail.id] = (snail.ownership.id, CreatureGrowthDefinition.OwnershipLevel)
            };
            var save = Snapshot();
            save.economy = new OperationEconomy().ToSaveData(null);
            var upgrades = new List<UpgradeLevelSaveData> { new() { upgradeId = snail.id, level = snailLevel } };
            if (vacuumLevel > 0)
                upgrades.Add(new UpgradeLevelSaveData { upgradeId = snail.ownership.id, level = vacuumLevel });
            save.economy.upgrades = upgrades.ToArray();

            Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))).Count == 0, Is.EqualTo(valid));
        }

        [Test]
        public void SchemaSevenRoundTripsPartialAndFullLiftSocketsAndRejectsBadAttachments()
        {
            const string id = "salvage.operation", regionId = "operation";
            var save = Snapshot();
            var validator = Validator();
            validator.BalloonLiftRequirements = new Dictionary<string, float> { [id] = 400f };
            validator.SalvageSockets = new Dictionary<string, IReadOnlyCollection<string>>
                { [id] = new[] { "front", "back" } };
            validator.SocketExcavationRegions = new Dictionary<string, string> { [id] = regionId };
            save.excavationRegions = new[] { Region(regionId).Capture(new SedimentStock(1000), new[] { id }, shared: true) };
            save.salvagePositions = new[]
            {
                new SalvagePositionSaveData
                {
                    id = id, x = 2f, y = -22f, z = 3f,
                    attachments = new[] { new BalloonAttachmentSaveData { socketId = "front", capacityKg = 150f } }
                }
            };
            save = SaveData.ParseJson(JsonUtility.ToJson(save));
            var pose = save.salvagePositions.Single();
            Assert.That(save.schemaVersion, Is.EqualTo(7));
            Assert.That(validator.Validate(save), Is.Empty);
            Assert.That(pose.attachments.Single().socketId, Is.EqualTo("front"));
            Assert.That(pose.attachments.Single().capacityKg, Is.EqualTo(150f));

            var authority = new SalvageAuthority();
            var load = authority.Register(id, 400f, SalvageTransport.Balloon, new[] { "front", "back" });
            Assert.That(authority.RestoreAttachments(id, pose.attachments, pose.floating), Is.True);
            Assert.That(load.Status, Is.EqualTo(SalvageStatus.InWorld));

            var second = new BalloonAttachmentSaveData { socketId = "back", capacityKg = 500f };
            pose.attachments = pose.attachments.Append(second).ToArray();
            pose.floating = 1;
            Assert.That(validator.Validate(SaveData.ParseJson(JsonUtility.ToJson(save))), Is.Empty);
            second.socketId = "missing";
            Assert.That(validator.Validate(save), Does.Contain("Invalid expedition"));
            second.socketId = "front";
            Assert.That(validator.Validate(save), Does.Contain("Invalid expedition"));
            second.socketId = "back";
            second.capacityKg = float.PositiveInfinity;
            Assert.That(validator.Validate(save), Does.Contain("Invalid expedition"));
            second.capacityKg = 150f;
            Assert.That(validator.Validate(save), Does.Contain("Invalid expedition"));
            second.capacityKg = 500f;
            save.excavationRegions[0].exposed = Array.Empty<string>();
            Assert.That(validator.Validate(save), Does.Contain("Invalid expedition"));
        }

        [Test]
        public void SchemaSixFixturesKeepRecoveryIdsCargoPricesAndFloatingOrMovedPoses()
        {
            const string cannon = "salvage.wreck.bronze_cannon.01", statue = "salvage.ancient_statue.01";
            var save = Snapshot();
            save.schemaVersion = 6;
            save.recoveredSalvage = new[] { cannon, statue };
            save.economy = new EconomySaveData
            {
                balance = 700,
                cargo = new[] { new CargoSaveData { id = cannon, definitionId = "salvage.def.bronze_cannon", value = 1100 } },
                upgrades = Array.Empty<UpgradeLevelSaveData>(),
                spawnPoints = Array.Empty<SpawnPointSaveData>()
            };
            var validator = Validator();
            validator.SalvageDefinitions = new HashSet<string> { "salvage.def.bronze_cannon" };
            validator.BalloonLiftRequirements = new Dictionary<string, float> { [cannon] = 140f, [statue] = 400f };
            var recovered = SaveData.Migrate(SaveData.ParseJson(JsonUtility.ToJson(save)));
            Assert.That(validator.Validate(recovered), Is.Empty);
            Assert.That(recovered.MigratedFromBeforeSchemaSeven, Is.True);
            Assert.That(recovered.MigratedFromBeforeSchemaSix, Is.False);
            Assert.That(recovered.recoveredSalvage, Is.EquivalentTo(new[] { cannon, statue }));
            Assert.That(recovered.economy.balance, Is.EqualTo(700));
            Assert.That(recovered.economy.cargo.Single().value, Is.EqualTo(1100));

            save.recoveredSalvage = Array.Empty<string>();
            save.economy = null;
            save.salvagePositions = new[]
            {
                new SalvagePositionSaveData { id = cannon, x = 38f, y = -15f, z = -69f, floating = 1, balloonKg = 1000f },
                new SalvagePositionSaveData { id = statue, x = 7f, y = -19f, z = -84f }
            };
            var moved = SaveData.Migrate(SaveData.ParseJson(JsonUtility.ToJson(save)));
            Assert.That(validator.Validate(moved), Is.Empty);
            Assert.That(moved.salvagePositions[0].balloonKg, Is.EqualTo(1000f));
            Assert.That(moved.salvagePositions[0].floating, Is.EqualTo(1));
            Assert.That(moved.salvagePositions[0].attachments, Is.Null.Or.Empty);
            Assert.That((moved.salvagePositions[1].x, moved.salvagePositions[1].y, moved.salvagePositions[1].z),
                Is.EqualTo((7f, -19f, -84f)));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        [TestCase(SaveData.CurrentSchema)]
        public void WorldWithoutExcavationAcceptsDefaultProcessingBlocks(int version)
        {
            var save = Snapshot();
            save.schemaVersion = version;
            save.sedimentProcessing = new SedimentProcessingSaveData
            {
                manual = new SedimentBatchSaveData(),
                sluice = new SedimentBatchSaveData()
            };

            var validator = Validator();
            string json = JsonUtility.ToJson(save);
            Assert.That(validator.Validate(SaveData.Migrate(save)), Is.Empty);
            var loaded = SaveData.Migrate(SaveData.ParseJson(json));

            Assert.That(loaded.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(loaded.sedimentProcessing, Is.Null);
            Assert.That(validator.Validate(loaded), Is.Empty);
        }

        [TestCase("outputs")]
        [TestCase("duration")]
        [TestCase("raw-capacity")]
        [TestCase("batch-capacity")]
        [TestCase("offset")]
        [TestCase("manual-replay")]
        [TestCase("sluice-replay")]
        public void SemanticallyCorruptSedimentMainLoadsValidBackup(string fault)
        {
            const long storeCapacity = 100_000, batchCapacity = 30_000;
            const double duration = 4d;
            var region = Region("west");
            var stock = new SedimentStock(700_000);
            var brush = new DigBrush(2f, 2f, 0.8f, 0.12f);
            Assert.That(region.Dig(1, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(region.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            var processor = new SedimentProcessing(storeCapacity, 42);
            Assert.That(processor.Deposit(stock), Is.EqualTo(storeCapacity));
            var unloaded = processor.Capture();
            var distribution = new SedimentDistribution(1000, 0, new[] { new SedimentYield("ore", 100) });
            var station = fault == "sluice-replay" ? SedimentStation.Sluice : SedimentStation.Manual;
            Assert.That(processor.TryStart(station, batchCapacity, duration, _ => distribution), Is.True);

            var save = Snapshot();
            save.excavationRegions = new[] { region.Capture(stock, null, shared: true) };
            var sediment = new SedimentSaveData { carriedGrams = stock.Grams, carriedRegions = stock.CaptureRegions() };
            save.playerStates[0].sediment = sediment;
            var validator = Validator();
            validator.SedimentOutputs = new HashSet<string> { "ore" };
            validator.IsSedimentProcessingValid = (data, legacySnapshot) =>
                processor.IsValidSave(data, _ => (batchCapacity, duration), _ => distribution, legacySnapshot: legacySnapshot);
            if (station == SedimentStation.Sluice)
            {
                const string upgradeId = "upgrade.sediment_processing";
                var economy = new OperationEconomy();
                Assert.That(economy.TryPurchase(upgradeId, 2, 2, 0), Is.EqualTo(EconomyResult.Success));
                save.economy = economy.ToSaveData(Array.Empty<SpawnPointSaveData>());
                validator.SluiceUpgradeId = upgradeId;
                validator.UpgradeMaxLevels = new Dictionary<string, int> { [upgradeId] = 2 };
            }
            SedimentBatchSaveData collectedBatch = null;
            if (fault is "manual-replay" or "sluice-replay")
            {
                processor.Tick(duration);
                collectedBatch = processor.Batch(station);
                var bank = new ResourceStore(100);
                foreach (var item in save.campBank)
                    bank.TryAdd(item.itemId, item.amount);
                Assert.That(processor.TryCollect(station, bank), Is.True);
                save.campBank = bank.Items.Select(item => new ItemAmount(item.Key, item.Value)).ToArray();
            }
            save.sedimentProcessing = processor.Capture();
            Assert.That(validator.Validate(save), Is.Empty);
            string validBackup = JsonUtility.ToJson(save);

            var processing = save.sedimentProcessing;
            switch (fault)
            {
                case "outputs": processing.manual.outputs[0].amount = 1_000_000; break;
                case "duration": processing.manual.duration = 1e100; break;
                case "raw-capacity":
                    long excess = storeCapacity - processing.regions[0].rawGrams + 1;
                    processing.regions[0].rawGrams += excess;
                    sediment.carriedGrams -= excess;
                    sediment.carriedRegions[0].grams -= excess;
                    break;
                case "batch-capacity":
                    processor.Restore(unloaded);
                    Assert.That(processor.TryStart(SedimentStation.Manual, batchCapacity + 1, duration, _ => distribution), Is.True);
                    save.sedimentProcessing = processor.Capture();
                    break;
                case "offset":
                    processing.manual.input[0].startGrams = processing.regions[0].committedGrams;
                    break;
                case "manual-replay": processing.manual = collectedBatch; break;
                case "sluice-replay": processing.sluice = collectedBatch; break;
            }
            save.saveSequence++;
            Assert.That(validator.Validate(save), Does.Contain("Invalid excavation"));
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), JsonUtility.ToJson(save));
            File.WriteAllText(Path.Combine(directory, SaveFileStore.BackupFile), validBackup);
            var store = new SaveFileStore(directory, value => JsonUtility.ToJson(value), SaveData.ParseJson,
                value => validator.Validate(value).Count == 0);
            Assert.That(store.Load(out var loaded), Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(loaded.saveSequence, Is.EqualTo(1));
            if (collectedBatch == null)
                Assert.That(loaded.sedimentProcessing.manual.outputs, Is.EqualTo(new[] { new ItemAmount("ore", 3) }));
            else
            {
                Assert.That(loaded.sedimentProcessing.manual, Is.Null);
                Assert.That(loaded.sedimentProcessing.sluice, Is.Null);
                Assert.That(loaded.sedimentProcessing.manualCollectedThrough, Is.EqualTo(station == SedimentStation.Manual ? 1 : 0));
                Assert.That(loaded.sedimentProcessing.sluiceCollectedThrough, Is.EqualTo(station == SedimentStation.Sluice ? 1 : 0));
                Assert.That(loaded.campBank, Is.EqualTo(new[] { new ItemAmount("ore", 7) }));
            }
        }

        [TestCase("negative")]
        [TestCase("capacity")]
        [TestCase("duplicate")]
        [TestCase("unknown")]
        [TestCase("missing")]
        [TestCase("risk")]
        [TestCase("owner")]
        [TestCase("double-equip")]
        [TestCase("node")]
        [TestCase("map")]
        public void ValidatorRejectsInvalidSnapshots(string fault)
        {
            SaveData save = Snapshot();
            PlayerSaveData player = save.playerStates[0];
            switch (fault)
            {
                case "negative": player.bag[0].amount = -1; break;
                case "capacity": player.bagCapacity = 1; break;
                case "duplicate": player.bag = new[] { player.bag[0], player.bag[0] }; break;
                case "unknown": save.campBank[0].itemId = "unknown"; break;
                case "missing": save.exploration = null; break;
                case "risk": player.atRisk[0].amount = 3; break;
                case "owner": save.creatureStates[0].ownerId = "someone-else"; break;
                case "double-equip":
                    save.creatureStates[1].ownerId = "local";
                    save.creatureStates[1].equipped = new[] { "saddle" };
                    break;
                case "node": save.nodeStates[0].stock = 3; break;
                case "map": save.exploration.cells[0].regionId = "other-region"; break;
            }

            Assert.That(Validator().Validate(save), Is.Not.Empty, fault);
        }

        [Test]
        public void MissingStockIsRejectedEvenThoughZeroStockIsValid()
        {
            SaveData save = Snapshot();
            save.nodeStates[0].stock = 0;
            string json = JsonUtility.ToJson(save);
            Assert.That(Validator().Validate(SaveData.ParseJson(json)), Is.Empty);
            string incomplete = json.Replace(",\"stock\":0", "");
            Assert.That(incomplete, Is.Not.EqualTo(json));
            Assert.Throws<InvalidDataException>(() => SaveData.ParseJson(incomplete));
        }

        [Test]
        public void AtomicWritesRotateBackupAndContinueSequenceAfterRestart()
        {
            SaveFileStore writer = Store();
            writer.Write(Snapshot());
            var second = Snapshot();
            second.worldClock = 20;
            writer.Write(second);
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            string backup = Path.Combine(directory, SaveFileStore.BackupFile);
            Assert.That(Read(main).saveSequence, Is.EqualTo(2));
            Assert.That(Read(backup).saveSequence, Is.EqualTo(1));
            Assert.That(Directory.GetFiles(directory, SaveFileStore.TemporaryFile + "*"), Is.Empty);

            SaveFileStore restarted = Store();
            Assert.That(restarted.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(loaded.worldClock, Is.EqualTo(20));
            restarted.Write(loaded);
            Assert.That(loaded.saveSequence, Is.EqualTo(3));
            Assert.That(Read(backup).saveSequence, Is.EqualTo(2));
        }

        [Test]
        public void InvalidTemporaryWriteLeavesPreviousMainAndBackupIntact()
        {
            Store().Write(Snapshot());
            Store().Write(Snapshot());
            var invalid = Snapshot();
            invalid.campBank[0].amount = -1;
            Assert.Throws<InvalidDataException>(() => Store().Write(invalid));
            Assert.That(Store().Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(loaded.saveSequence, Is.EqualTo(2));
            Assert.That(Read(Path.Combine(directory, SaveFileStore.BackupFile)).saveSequence, Is.EqualTo(1));
            Assert.That(Directory.GetFiles(directory, SaveFileStore.TemporaryFile + "*"), Is.Empty);
        }

        [Test]
        public void HalfWrittenTemporaryFileIsIgnored()
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.TemporaryFile), "{\"schemaVersion\":");
            Assert.That(Store().Load(out _), Is.EqualTo(SaveLoadResult.Missing));
        }

        [Test]
        public void CorruptMainUsesBackupAndNextWritePreservesGoodBackup()
        {
            Store().Write(Snapshot());
            Store().Write(Snapshot());
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            string backup = Path.Combine(directory, SaveFileStore.BackupFile);
            File.WriteAllText(main, "{");
            SaveFileStore restarted = Store();
            Assert.That(restarted.Load(out SaveData save), Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(save.saveSequence, Is.EqualTo(1));
            restarted.Write(save);
            Assert.That(Read(main).saveSequence, Is.EqualTo(2));
            Assert.That(Read(backup).saveSequence, Is.EqualTo(1));
            Assert.That(File.ReadAllText(Directory.GetFiles(directory, "world.json.corrupt-*")[0]), Is.EqualTo("{"));
        }

        [Test]
        public void BothInvalidSavesAreQuarantinedBeforeStartingNewWorld()
        {
            Directory.CreateDirectory(directory);
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            string backup = Path.Combine(directory, SaveFileStore.BackupFile);
            File.WriteAllText(main, "{\"schemaVersion\":0}");
            File.WriteAllText(backup, "{}");

            SaveFileStore restarted = Store();
            Assert.That(restarted.Load(out SaveData save), Is.EqualTo(SaveLoadResult.Corrupt));
            Assert.That(save, Is.Null);
            Assert.That(File.Exists(main) || File.Exists(backup), Is.False);
            restarted.Write(Snapshot());
            var originals = Directory.GetFiles(directory, "*.corrupt-*");
            Assert.That(originals, Has.Length.EqualTo(2));
            CollectionAssert.AreEquivalent(new[] { "{\"schemaVersion\":0}", "{}" },
                Array.ConvertAll(originals, File.ReadAllText));
        }

        [TestCase(false)]
        [TestCase(true)]
        public void ReadOnlyStorePreservesWorldFilesAndRejectsWrites(bool corrupt)
        {
            Directory.CreateDirectory(directory);
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            string backup = Path.Combine(directory, SaveFileStore.BackupFile);
            SaveData snapshot = Snapshot();
            snapshot.saveSequence = 2;
            File.WriteAllText(main, corrupt ? "{" : JsonUtility.ToJson(snapshot));
            snapshot.saveSequence = 1;
            File.WriteAllText(backup, corrupt ? "{}" : JsonUtility.ToJson(snapshot));
            byte[] mainBefore = File.ReadAllBytes(main), backupBefore = File.ReadAllBytes(backup);

            SaveFileStore reader = Store(readOnly: true);
            Assert.That(reader.Load(out _), Is.EqualTo(corrupt ? SaveLoadResult.Corrupt : SaveLoadResult.LoadedMain));
            Assert.Throws<InvalidOperationException>(() => reader.Write(Snapshot()));
            Assert.That(File.ReadAllBytes(main), Is.EqualTo(mainBefore));
            Assert.That(File.ReadAllBytes(backup), Is.EqualTo(backupBefore));
            CollectionAssert.AreEquivalent(new[] { main, backup }, Directory.GetFiles(directory));
        }

        [TestCase(SaveFileStore.MainFile)]
        [TestCase(SaveFileStore.BackupFile)]
        public void NewerSchemaIsPreservedAndDisablesWrites(string filename)
        {
            Store().Write(Snapshot());
            string path = Path.Combine(directory, filename);
            string future = $"{{\"schemaVersion\":{SaveData.CurrentSchema + 1},\"newSchemaField\":[1,2]}}";
            File.WriteAllText(path, future);
            SaveFileStore restarted = Store();
            Assert.That(restarted.Load(out _), Is.EqualTo(SaveLoadResult.NewerVersion));
            Assert.Throws<InvalidOperationException>(() => restarted.Write(Snapshot()));
            Assert.That(File.ReadAllText(path), Is.EqualTo(future));
        }

        [TestCase(2)]
        [TestCase(3)]
        [TestCase(4)]
        public void SaveWithoutExcavationMigratesAndKeepsAnUntouchedCopy(int version)
        {
            string legacy = JsonUtility.ToJson(Snapshot())
                .Replace($"\"schemaVersion\":{SaveData.CurrentSchema}", $"\"schemaVersion\":{version}");
            legacy = System.Text.RegularExpressions.Regex.Replace(legacy, ",\"excavation\":\\{.*?\"exposed\":\\[[^\\]]*\\]\\}", "");
            Assert.That(legacy, Does.Not.Contain("\"excavation\""));
            Directory.CreateDirectory(directory);
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            File.WriteAllText(main, legacy);

            SaveFileStore store = Store();
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(loaded.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(loaded.excavation, Is.Null);
            Assert.That(loaded.excavationRegions, Is.Null.Or.Empty);
            store.Write(loaded);
            store.Write(loaded);
            store.Write(loaded);

            string copy = Path.Combine(directory, SaveFileStore.OlderSchemaFile(version));
            Assert.That(File.ReadAllText(copy), Is.EqualTo(legacy), "the older file is kept byte for byte");
            Assert.That(SaveData.ParseJson(File.ReadAllText(main)).schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(SaveData.ParseJson(File.ReadAllText(Path.Combine(directory, SaveFileStore.BackupFile))).schemaVersion,
                Is.EqualTo(SaveData.CurrentSchema));
        }

        [Test]
        public void VersionThreeSingleBlockMigratesToRegionAndPlayerSediment()
        {
            var legacy = Snapshot();
            legacy.schemaVersion = 3;
            var state = Region("test.legacy");
            var stock = new SedimentStock(2_000_000);
            var brush = new DigBrush(2f, 2f, 0.5f, 0.15f);
            Assert.That(state.Dig(1, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            long deposited = stock.DepositAll();
            Assert.That(state.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            legacy.excavation = state.Capture(stock, new[] { "salvage.legacy" });
            var migrated = SaveData.Migrate(SaveData.ParseJson(JsonUtility.ToJson(legacy)));
            var region = migrated.excavationRegions[0];
            Assert.That(migrated.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(region.regionId, Is.EqualTo("test.legacy"));
            Assert.That(region.exposed, Is.EqualTo(new[] { "salvage.legacy" }));
            Assert.That(migrated.playerStates[0].sediment.carriedGrams, Is.EqualTo(stock.Grams));
            Assert.That(migrated.playerStates[0].sediment.depositedGrams, Is.EqualTo(deposited));
            Assert.That(state.IsValid(region, shared: true), Is.True);
            Assert.That(Validator().Validate(migrated), Is.Empty);
        }

        [Test]
        public void VersionFourOceanSaveKeepsLegacyDepositsAndBeginsWithEmptyProcessing()
        {
            var old = Snapshot();
            old.schemaVersion = 4;
            var state = Region("excavation.coral_gardens.west_cache");
            var stock = new SedimentStock(2_000_000);
            var brush = new DigBrush(2f, 2f, 0.5f, 0.15f);
            Assert.That(state.Dig(1, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            long deposited = stock.DepositAll();
            Assert.That(state.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            old.excavationRegions = new[] { state.Capture(stock, Array.Empty<string>(), shared: true) };
            old.playerStates[0].sediment = new SedimentSaveData { carriedGrams = stock.Grams, depositedGrams = deposited };
            string original = JsonUtility.ToJson(old);
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), original);

            var store = Store();
            Assert.That(store.Load(out SaveData migrated), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(migrated.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(migrated.sedimentProcessing, Is.Null);
            Assert.That(migrated.playerStates[0].sediment.depositedGrams, Is.EqualTo(deposited));
            Assert.That(migrated.playerStates[0].sediment.carriedGrams, Is.EqualTo(stock.Grams));
            store.Write(migrated);
            Assert.That(File.ReadAllText(Path.Combine(directory, "world.v4.json")), Is.EqualTo(original));
        }

        [TestCase("sedimentGrams")]
        [TestCase("depositedGrams")]
        public void VersionThreePendingRegionWithMissingBalanceUsesValidBackup(string missingField)
        {
            var legacy = Snapshot();
            legacy.schemaVersion = 3;
            legacy.saveSequence = 2;
            var oldRegion = Region("pending.region");
            var stock = new SedimentStock(2_000_000);
            var brush = new DigBrush(2f, 2f, 0.5f, 0.15f);
            Assert.That(oldRegion.Dig(1, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            long deposited = stock.DepositAll();
            Assert.That(oldRegion.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            legacy.excavation = oldRegion.Capture(stock, null);
            string field = $",\"{missingField}\":{(missingField == "sedimentGrams" ? stock.Grams : deposited)}";
            string valid = JsonUtility.ToJson(legacy);
            Assert.That(valid, Does.Contain(field));
            string main = valid.Replace(field, "");
            legacy.saveSequence = 1;
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), main);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.BackupFile), JsonUtility.ToJson(legacy));

            var current = Region("pending.region", revision: 2);
            SaveValidator validator = Validator();
            validator.IsExcavationValid = region => current.IsValid(region, shared: true);
            var store = new SaveFileStore(directory, save => JsonUtility.ToJson(save), SaveData.ParseJson,
                save => validator.Validate(save).Count == 0);
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(loaded.playerStates[0].sediment.carriedGrams, Is.EqualTo(stock.Grams));
            Assert.That(loaded.playerStates[0].sediment.depositedGrams, Is.EqualTo(deposited));
        }

        [Test]
        public void TwoRegionsShareCapacityAndPendingLayoutKeepsExactMass()
        {
            var west = Region("west");
            var east = Region("east");
            var stock = new SedimentStock(1700);
            var scoop = new DigBrush(4f, 2f, 0.6f, 0.2f);
            Assert.That(west.Dig(1, scoop, stock).Result, Is.EqualTo(DigResult.Dug));
            long afterWest = stock.Grams;
            east.Dig(1, scoop, stock);
            Assert.That(stock.Grams, Is.GreaterThanOrEqualTo(afterWest).And.LessThanOrEqualTo(1700));
            long deposited = stock.DepositAll();
            Assert.That(east.Dig(2, new DigBrush(3f, 2f, 0.5f, 0.16f, disperses: true), stock).Result,
                Is.EqualTo(DigResult.Dug));
            Assert.That(east.Dig(3, new DigBrush(2f, 2f, 0.5f, 0.16f), stock).Result, Is.EqualTo(DigResult.Dug));
            var regions = new[] { west.Capture(stock, null, shared: true), east.Capture(stock, null, shared: true) };
            var sediment = new SedimentSaveData
            {
                carriedGrams = stock.Grams, depositedGrams = deposited, dispersedGrams = stock.DispersedGrams
            };
            Assert.That(SedimentSaveData.Balances(regions, sediment), Is.True);
            var movedWest = Region("west", revision: 2);
            var sameEast = Region("east");
            Assert.That(movedWest.Restore(regions[0], stock, shared: true), Is.False);
            Assert.That(sameEast.Restore(regions[1], stock, shared: true), Is.True);
            Assert.That(movedWest.Locked, Is.True);
            Assert.That(sameEast.Locked, Is.False);
            Assert.That(movedWest.Capture(stock, null, shared: true), Is.SameAs(regions[0]));
            sediment.carriedGrams++;
            Assert.That(SedimentSaveData.Balances(regions, sediment), Is.False);
            sediment.carriedGrams--;
            regions[0].removedGrams++;
            sediment.depositedGrams++;
            Assert.That(SedimentSaveData.Balances(regions, sediment), Is.False, "Pending mass is checked against its deltas.");
        }

        private static ExcavationState Region(string id, int revision = 1)
        {
            int count = 65 * 33;
            var floors = Enumerable.Repeat(-1000, count).ToArray();
            return new ExcavationState(id, revision, new ExcavationGrid(2, 1, 125, new int[count], floors), 1000, slopePercent: 0);
        }

        [Test]
        public void VersionTwoBackupIsKeptWhenOnlyTheBackupIsReadable()
        {
            string legacy = JsonUtility.ToJson(Snapshot())
                .Replace($"\"schemaVersion\":{SaveData.CurrentSchema}", "\"schemaVersion\":2");
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), "{\"schemaVersion\":");
            File.WriteAllText(Path.Combine(directory, SaveFileStore.BackupFile), legacy);

            SaveFileStore store = Store();
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedBackup));
            store.Write(loaded);
            Assert.That(File.ReadAllText(Path.Combine(directory, SaveFileStore.OlderSchemaFile(2))), Is.EqualTo(legacy));
        }

        private SaveFileStore Store(bool readOnly = false, string saveDirectory = null, bool strictLinks = false)
        {
            SaveValidator validator = Validator();
            return new SaveFileStore(saveDirectory ?? directory, save => JsonUtility.ToJson(save), SaveData.ParseJson,
                save => validator.Validate(save).Count == 0, readOnly: readOnly, strictLinks: strictLinks);
        }

        [TestCase(SaveFileStore.MainFile, long.MaxValue)]
        [TestCase(SaveFileStore.MainFile, -1L)]
        [TestCase(SaveFileStore.BackupFile, long.MaxValue)]
        [TestCase(SaveFileStore.BackupFile, -1L)]
        public void InvalidSequenceUsesOtherValidFile(string invalidFile, long sequence)
        {
            Directory.CreateDirectory(directory);
            SaveData main = Snapshot();
            SaveData backup = Snapshot();
            main.saveSequence = invalidFile == SaveFileStore.MainFile ? sequence : 2;
            backup.saveSequence = invalidFile == SaveFileStore.BackupFile ? sequence : 1;
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), JsonUtility.ToJson(main));
            File.WriteAllText(Path.Combine(directory, SaveFileStore.BackupFile), JsonUtility.ToJson(backup));

            bool invalidMain = invalidFile == SaveFileStore.MainFile;
            Assert.That(Store().Load(out SaveData loaded),
                Is.EqualTo(invalidMain ? SaveLoadResult.LoadedBackup : SaveLoadResult.LoadedMain));
            Assert.That(loaded.saveSequence, Is.EqualTo(invalidMain ? 1L : 2L));
        }

        [TestCase(true)]
        [TestCase(false)]
        public void MissingLinkedJournalEntryUsesBackup(bool missingTabletJournal)
        {
            Directory.CreateDirectory(directory);
            SaveData valid = Snapshot();
            SaveData invalid = Snapshot();
            invalid.saveSequence = 2;
            invalid.exploration.journalEntries = new[]
            {
                missingTabletJournal ? "journal.cave" : "journal.tablet"
            };
            File.WriteAllText(Path.Combine(directory, SaveFileStore.MainFile), JsonUtility.ToJson(invalid));
            File.WriteAllText(Path.Combine(directory, SaveFileStore.BackupFile), JsonUtility.ToJson(valid));
            Assert.That(Store().Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(loaded.exploration.journalEntries, Is.EqualTo(valid.exploration.journalEntries));
        }

        [Test]
        public void NewTemporaryFileDoesNotTruncateAnExistingCandidate()
        {
            Directory.CreateDirectory(directory);
            string candidate = Path.Combine(directory, SaveFileStore.TemporaryFile + "-collision");
            File.WriteAllText(candidate, "keep existing content");
            Assert.Throws<IOException>(() => { using var stream = SaveFileStore.OpenNewTemporaryFile(candidate); });
            Assert.That(File.ReadAllText(candidate), Is.EqualTo("keep existing content"));
            Store().Write(Snapshot());
            Assert.That(File.ReadAllText(candidate), Is.EqualTo("keep existing content"));
            Assert.That(Directory.GetFiles(directory, SaveFileStore.TemporaryFile + "*"), Is.EquivalentTo(new[] { candidate }));
        }

        [TestCase(SaveFileStore.TemporaryFile, true)]
        [TestCase(SaveFileStore.TemporaryFile, false)]
        [TestCase(SaveFileStore.MainFile, false)]
        [TestCase(SaveFileStore.BackupFile, false)]
        public void LinkedSaveFileCannotModifyADummyLiveSave(string name, bool symbolic)
        {
            if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Assert.Ignore("Windows link fixture.");

            string isolated = Path.Combine(directory, "isolated");
            Directory.CreateDirectory(isolated);
            string dummyLive = Path.Combine(directory, "dummy-live.json");
            const string original = "outside the isolated save directory";
            File.WriteAllText(dummyLive, original);
            string linked = Path.Combine(isolated, name);
            bool created = symbolic
                ? CreateSymbolicLinkW(linked, dummyLive, 2) || CreateSymbolicLinkW(linked, dummyLive, 0)
                : CreateHardLinkW(linked, dummyLive, IntPtr.Zero);
            if (!created)
                Assert.Ignore($"Cannot create the link on this filesystem (Win32 error {Marshal.GetLastWin32Error()}).");

            SaveFileStore store = Store(saveDirectory: isolated, strictLinks: true);
            Assert.Throws<IOException>(() => store.Load(out _));
            Assert.Throws<IOException>(() => store.Write(Snapshot()));
            Assert.That(File.ReadAllText(dummyLive), Is.EqualTo(original));
            Assert.That(Directory.GetFiles(isolated), Is.EquivalentTo(new[] { linked }));
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.U1)]
        private static extern bool CreateSymbolicLinkW(string link, string target, uint flags);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLinkW(string link, string target, IntPtr security);

        private static SaveData Read(string path) => SaveData.ParseJson(File.ReadAllText(path));

        private static SaveValidator Validator() => new()
        {
            WorldId = "world.test", ContentVersion = 1, PlayerId = "local", RegionId = "region.test",
            Resources = new HashSet<string> { "ore" },
            Equipment = new HashSet<string> { "saddle" },
            Plans = new HashSet<string> { "plan" },
            Signals = new HashSet<string>(),
            LocationJournals = new Dictionary<string, string> { ["cave"] = "journal.cave" },
            FindingJournals = new Dictionary<string, string> { ["tablet"] = "journal.tablet" },
            JournalEntries = new HashSet<string> { "journal.tablet", "journal.cave" },
            NodeStocks = new Dictionary<string, int> { ["node.one"] = 2 },
            CreatureSlots = new Dictionary<string, string> { ["manta.one"] = "saddle", ["manta.two"] = "saddle" },
            IsCheckpoint = point => point.y == -10,
            IsPlayerProgressionValid = (_, _) => true
        };

        [Test]
        public void TutorialSkipAndDuplicateActionsDoNotAdvanceExpeditions()
        {
            var tutorial = new TutorialState();
            tutorial.Skipped = true;
            Assert.That(tutorial.CurrentStep, Is.EqualTo(TutorialState.Steps[0]));
            Assert.That(tutorial.Complete("look"), Is.True);
            Assert.That(tutorial.Complete("look"), Is.False);
            Assert.That(tutorial.ReturnToCamp(), Is.False);

            tutorial.LeaveCamp();
            foreach (string step in new[] { "equip_saddle", "dismount", "mount" })
                tutorial.Complete(step);
            Assert.That(tutorial.ReturnToCamp(), Is.True);
            Assert.That(tutorial.Expedition, Is.EqualTo(2));
            Assert.That(tutorial.HasCompleted("marker"), Is.False);
            Assert.That(tutorial.ReturnToCamp(), Is.False);
            tutorial.LeaveCamp();
            tutorial.Complete("tablet");
            Assert.That(tutorial.ReturnToCamp(), Is.True);
            Assert.That(tutorial.CurrentStep, Is.Null);
            Assert.That(tutorial.HasCompleted("journal"), Is.False);
            Assert.That(TutorialState.IsValid(tutorial.ToSaveData()), Is.True);
        }

        [Test]
        public void TabletCompletesPrototypeBeforeCampAndQueuesOneResultWithoutFirstReturn()
        {
            var tutorial = new TutorialState();
            Assert.That(tutorial.Complete("tablet"), Is.True);
            Assert.That(tutorial.PrototypeGoalCompleted, Is.True);
            Assert.That(tutorial.CurrentStep, Is.EqualTo("return_second"));
            Assert.That(tutorial.Finished, Is.False);
            Assert.That(tutorial.ResultPending, Is.False);

            tutorial = TutorialState.FromSaveData(tutorial.ToSaveData());
            Assert.That(tutorial.ReturnToCamp(), Is.True);
            Assert.That(tutorial.HasCompleted("return_first"), Is.False);
            Assert.That(tutorial.Finished, Is.True);
            Assert.That(tutorial.Underway, Is.False);
            Assert.That(TutorialState.IsValid(tutorial.ToSaveData()), Is.True);
            tutorial = TutorialState.FromSaveData(tutorial.ToSaveData());
            Assert.That(tutorial.ResultPending, Is.True);
            Assert.That(tutorial.MarkResultShown(), Is.True);

            tutorial = TutorialState.FromSaveData(tutorial.ToSaveData());
            Assert.That(tutorial.PrototypeGoalCompleted, Is.True);
            Assert.That(tutorial.ResultPending, Is.False);
            Assert.That(tutorial.ReturnToCamp(), Is.False);
            Assert.That(tutorial.MarkResultShown(), Is.False);
        }

        [TestCase("tablet")]
        [TestCase("crystal_cave")]
        [TestCase("tablet_cave")]
        [TestCase("saddle")]
        [TestCase("equip_sonar")]
        [TestCase("manta")]
        [TestCase("shark")]
        public void TutorialStepsWithoutMatchingWorldStateUseBackup(string step)
        {
            Store().Write(Snapshot());
            Store().Write(Snapshot());
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            SaveData invalid = Read(main);
            invalid.tutorial.completed = new[] { step };
            File.WriteAllText(main, JsonUtility.ToJson(invalid));

            Assert.That(Store().Load(out SaveData restored), Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(restored.tutorial.completed, Is.Empty);
        }

        [Test]
        public void TutorialMigratesFromVersionOneAndRoundTrips()
        {
            // Unity's field order is stable, but the tutorial field need not be the last field in the JSON.
            string legacyJson = JsonUtility.ToJson(Snapshot()).Replace($"\"schemaVersion\":{SaveData.CurrentSchema}", "\"schemaVersion\":1");
            legacyJson = System.Text.RegularExpressions.Regex.Replace(legacyJson, ",\"tutorial\":\\{[^{}]*\\}", "");
            Assert.That(legacyJson, Does.Not.Contain("\"tutorial\""));
            SaveData migrated = SaveData.Migrate(SaveData.ParseJson(legacyJson));
            Assert.That(migrated.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(migrated.tutorial.completed, Is.Empty);
            Assert.That(Validator().Validate(migrated), Is.Empty);
            var tutorial = new TutorialState();
            tutorial.Complete("look");
            tutorial.Skipped = true;
            SaveData snapshot = Snapshot();
            snapshot.tutorial = tutorial.ToSaveData();
            Assert.That(Validator().Validate(snapshot), Is.Empty);
            SaveData restored = SaveData.ParseJson(UnityEngine.JsonUtility.ToJson(snapshot));
            Assert.That(restored.tutorial.skipped, Is.True);
            CollectionAssert.AreEqual(new[] { "look" }, restored.tutorial.completed);
            restored.tutorial.completed = new[] { "invalid" };
            CollectionAssert.Contains(Validator().Validate(restored), "Invalid tutorial progression");
        }

        private static SaveData Snapshot() => new()
        {
            schemaVersion = SaveData.CurrentSchema, contentVersion = 1, worldId = "world.test",
            saveSequence = 1, worldClock = 12.5,
            campBank = new[] { new ItemAmount("ore", 4) },
            nodeStates = new[] { new NodeSaveData { nodeId = "node.one", stock = 1 } },
            playerStates = new[]
            {
                new PlayerSaveData
                {
                    stablePlayerId = "local", checkpoint = new SavePosition { y = -10 },
                    bag = new[] { new ItemAmount("ore", 2) }, atRisk = new[] { new ItemAmount("ore", 1) },
                    equipment = new[] { "saddle" }, plans = new[] { "plan" },
                    toolTier = 1, bagCapacity = 12, oxygenCapacity = 120, safeDepth = 30
                }
            },
            creatureStates = new[]
            {
                new CreatureSaveData { creatureId = "manta.one", ownerId = "local", equipped = new[] { "saddle" } },
                new CreatureSaveData { creatureId = "manta.two", ownerId = "", equipped = Array.Empty<string>() }
            },
            exploration = new ExplorationSaveData
            {
                signals = Array.Empty<string>(), locations = new[] { "cave" },
                findings = new[] { "tablet" }, journalEntries = new[] { "journal.tablet", "journal.cave" },
                cells = new[] { new VisitedCell { regionId = "region.test", depthLayer = 1, x = -1 } },
                markers = new[] { new MapMarker { regionId = "region.test", x = 3, y = -10, z = 4 } }
            },
            recoveryBags = new[]
            {
                new RecoveryBagSaveData
                {
                    id = Guid.NewGuid().ToString("N"), position = new SavePosition { y = -12 },
                    resources = new[] { new ItemAmount("ore", 3) }, createdAt = 11
                }
            }
        };
    }
}
