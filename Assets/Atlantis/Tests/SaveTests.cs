using System;
using System.Collections.Generic;
using System.IO;
using Atlantis.Core;
using NUnit.Framework;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public sealed class SaveTests
    {
        private string directory;

        [SetUp]
        public void SetUp() =>
            directory = Path.Combine(Path.GetTempPath(), "Atlantis-save-tests-" + Guid.NewGuid().ToString("N"));

        [TearDown]
        public void TearDown()
        {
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
            Assert.That(File.Exists(Path.Combine(directory, SaveFileStore.TemporaryFile)), Is.False);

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

        [Test]
        public void VersionTwoSaveMigratesThroughTheRealReaderAndKeepsAnUntouchedCopy()
        {
            string legacy = JsonUtility.ToJson(Snapshot())
                .Replace($"\"schemaVersion\":{SaveData.CurrentSchema}", "\"schemaVersion\":2");
            legacy = System.Text.RegularExpressions.Regex.Replace(legacy, ",\"excavation\":\\{.*?\"exposed\":\\[[^\\]]*\\]\\}", "");
            Assert.That(legacy, Does.Not.Contain("\"excavation\""));
            Directory.CreateDirectory(directory);
            string main = Path.Combine(directory, SaveFileStore.MainFile);
            File.WriteAllText(main, legacy);

            SaveFileStore store = Store();
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(loaded.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(loaded.excavation, Is.Null);
            store.Write(loaded);
            store.Write(loaded);
            store.Write(loaded);

            string copy = Path.Combine(directory, SaveFileStore.OlderSchemaFile(2));
            Assert.That(File.ReadAllText(copy), Is.EqualTo(legacy), "the v2 file is kept byte for byte");
            Assert.That(SaveData.ParseJson(File.ReadAllText(main)).schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            Assert.That(SaveData.ParseJson(File.ReadAllText(Path.Combine(directory, SaveFileStore.BackupFile))).schemaVersion,
                Is.EqualTo(SaveData.CurrentSchema));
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

        private SaveFileStore Store()
        {
            SaveValidator validator = Validator();
            return new SaveFileStore(directory, save => JsonUtility.ToJson(save), SaveData.ParseJson,
                save => validator.Validate(save).Count == 0);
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
        public void LockedTemporaryFileCanBeWrittenAfterRelease()
        {
            Directory.CreateDirectory(directory);
            SaveFileStore store = Store();
            SaveData save = Snapshot();
            using (File.Open(Path.Combine(directory, SaveFileStore.TemporaryFile), FileMode.Create,
                FileAccess.ReadWrite, FileShare.None))
            {
                Assert.Throws<IOException>(() => store.Write(save));
                Assert.That(store.Load(out _), Is.EqualTo(SaveLoadResult.Missing));
            }
            store.Write(save);
            Assert.That(store.Load(out SaveData loaded), Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(loaded.saveSequence, Is.EqualTo(1L));
        }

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
