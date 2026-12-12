#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Atlantis.Core;
using Atlantis.Creatures;
using Atlantis.Persistence;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using static Atlantis.Tests.PlayMode.SharkPlayModeTests;

namespace Atlantis.Tests.PlayMode
{
    public sealed class SavePlayModeTests
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Traversal.unity";
        private const string CleanupSceneName = "Save test cleanup";
        private const string WorldId = "world.test_traversal";
        private const string ScrapId = "item.scrap";
        private const string SaddleId = "item.saddle";
        private const string TabletId = "finding.first_tablet";
        private const string TabletJournal = "journal.first_tablet";
        private static readonly Vector3 RecoveryCheckpoint = new(1000f, -12f, 1000f);
        private static readonly Vector3 RecoveryObstacle = RecoveryCheckpoint + Vector3.right * 6f;
        private static readonly Vector3 OtherRefill = RecoveryCheckpoint + Vector3.right * 40f;
        private readonly PlayModeInputSettings inputSettings = new();
        private Scene scene;
        private string testDirectory;
        private InputActionAsset actions;
        private ReadOnlyArray<InputDevice>? previousDevices;
        private Keyboard keyboard;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;

        private SaveManager manager;
        private PlayerInventory inventory;
        private PlayerExploration exploration;
        private PlayerVitals vitals;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            testDirectory = Path.Combine(Path.GetTempPath(), "Atlantis-play-save-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = testDirectory;
            Time.captureDeltaTime = 1f / 60f;
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(actions, Is.Not.Null);
            // devices aliases a reused internal array; copy it before reassigning.
            previousDevices = null;
            if (actions.devices.HasValue)
                previousDevices = actions.devices.Value.ToArray();
            inputSettings.Apply();
            keyboard = InputSystem.AddDevice<Keyboard>();
            actions.devices = new InputDevice[] { keyboard };
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            try
            {
                if (scene.IsValid() && scene.isLoaded)
                {
                    Scene empty = SceneManager.GetSceneByName(CleanupSceneName);
                    if (!empty.IsValid() || !empty.isLoaded)
                        empty = SceneManager.CreateScene(CleanupSceneName);

                    SceneManager.SetActiveScene(empty);
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
            finally
            {
                SaveManager.TestSaveRoot = null;
                Time.captureDeltaTime = 0f;
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisibility;
                inputSettings.Restore();
                if (Directory.Exists(testDirectory))
                    Directory.Delete(testDirectory, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator P06_ThreeReloadsPreserveProgressWithoutDuplicatingRewards()
        {
            yield return LoadTraversal();
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.IsCamp));

            PlanPickup plan = Find<PlanPickup>().Single();
            plan.Interact(inventory);
            Assert.That(plan.gameObject.activeSelf, Is.False);
            foreach (RecipeDefinition recipe in inventory.Content.recipes)
            {
                foreach (ItemAmount item in recipe.costs)
                    inventory.State.Bank.TryAdd(item.itemId, item.amount);
                Assert.That(InventoryPlayModeTests.InvokeCraftCommand(inventory, recipe), Is.EqualTo(CraftResult.Success),
                    recipe.id);
            }

            MantaCreature manta = Find<MantaCreature>().Single();
            PlaceDiver(inventory, manta.transform.position + Vector3.back * 2.5f, Quaternion.identity);
            manta.Interact(inventory);
            Assert.That(manta.Bonding.State, Is.EqualTo(BondingState.Active));
            for (int step = 0; step < 3; step++)
                Assert.That(manta.Bonding.Submit(step, true, Time.timeAsDouble), Is.True);
            yield return WaitUntil(() => manta.State.IsBonded, 1, "Manta should finish bonding.");
            manta.Interact(inventory);
            Assert.That(manta.State.Equipped, Is.EquivalentTo(new[] { SaddleId }));

            SharkCreature shark = Find<SharkCreature>().Single();
            PlaceDiver(inventory, shark.transform.position + Vector3.back * 2.5f, Quaternion.identity);
            yield return BondShark(shark, inventory, keyboard);
            shark.Interact(inventory);
            Assert.That(shark.HasSonar, Is.True);
            Assert.That(shark.TryCommand(inventory, CreatureCommand.Follow), Is.True);

            TabletPickup tablet = Find<TabletPickup>().Single();
            exploration.MarkSignal(tablet.RequiredSignalId);
            PlaceDiver(inventory, tablet.transform.position + Vector3.left * 1.4f,
                Quaternion.LookRotation(Vector3.right));
            yield return null;
            yield return null;
            Assert.That(manager.RequestManualSave(), Is.False, "Manual save must require a safe refill point.");
            long beforeTablet = manager.SaveSequence;
            tablet.Interact(inventory);
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1), inventory.LastMessage);
            yield return WaitUntil(() => manager.SaveSequence > beforeTablet, 1, "Tablet should trigger a save.");
            exploration.PlaceMarker();

            ResourceNode node = Find<ResourceNode>().First(candidate => candidate.NodeId.StartsWith("node.scrap."));
            string nodeId = node.NodeId;
            node.Interact(inventory);
            Assert.That(node.Stock, Is.Zero);
            Assert.That(inventory.State.DepositAllToBank(), Is.GreaterThan(0));
            inventory.State.Bag.TryAdd("item.fiber", 2);
            RefillZone checkpoint = Find<RefillZone>().Single(zone => zone.name == "Lagoon Refill Station");
            Vector3 safePosition = checkpoint.RespawnPoint.position;
            yield return ArriveAt(checkpoint);
            Assert.That(vitals.CheckpointPosition, Is.EqualTo(safePosition));
            yield return null;

            long beforeManual = manager.SaveSequence;
            Assert.That(manager.RequestManualSave(), Is.True);
            Assert.That(manager.RequestManualSave(), Is.True);
            yield return WaitUntil(() => manager.SaveSequence > beforeManual, 1, "F5 request did not save.");
            Assert.That(manager.SaveSequence, Is.EqualTo(beforeManual + 1));
            SaveData expected = ReadMain();
            Assert.That(expected.exploration.markers, Has.Length.EqualTo(1));

            for (int reload = 0; reload < 3; reload++)
            {
                yield return LoadTraversal();
                Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                Assert.That(inventory.transform.position, Is.EqualTo(safePosition));
                Assert.That(vitals.Vitals.Health, Is.EqualTo(vitals.Vitals.Settings.maxHealth));
                Assert.That(vitals.Vitals.Oxygen, Is.EqualTo(expected.playerStates[0].oxygenCapacity));
                Assert.That(vitals.Vitals.SafeDepth, Is.EqualTo(expected.playerStates[0].safeDepth));
                Assert.That(inventory.State.Bag.Capacity, Is.EqualTo(expected.playerStates[0].bagCapacity));
                Assert.That(inventory.State.ToolTier, Is.EqualTo(expected.playerStates[0].toolTier));
                Assert.That(inventory.State.Equipment, Is.EquivalentTo(expected.playerStates[0].equipment));
                Assert.That(inventory.State.Plans, Is.EquivalentTo(expected.playerStates[0].plans));
                Assert.That(Find<PlanPickup>(includeInactive: true).Single().gameObject.activeSelf, Is.False);
                Assert.That(inventory.State.Bank.Count(ScrapId), Is.EqualTo(expected.campBank.Single().amount));
                Assert.That(inventory.State.Bag.Count("item.fiber"), Is.EqualTo(2));
                Assert.That(Find<ResourceNode>().Single(candidate => candidate.NodeId == nodeId).Stock, Is.Zero);

                manta = Find<MantaCreature>().Single();
                shark = Find<SharkCreature>().Single();
                Assert.That(manta.State.IsBonded && shark.State.IsBonded, Is.True);
                Assert.That(manta.State.Equipped, Is.EquivalentTo(new[] { SaddleId }));
                Assert.That(shark.State.Equipped, Is.EquivalentTo(new[] { SonarId }));
                Assert.That(manta.IsMounted, Is.False);
                Assert.That(shark.CurrentCommand, Is.EqualTo(CreatureCommand.Wait));
                Assert.That(SharkCreature.FindOwnedBy(inventory), Is.SameAs(shark));
                Assert.That(shark.HasSonar, Is.True);

                int revision = exploration.Discovery.Revision;
                int bagTotal = inventory.State.Bag.Total;
                Find<TabletPickup>().Single().Interact(inventory);
                Assert.That(exploration.Discovery.Revision, Is.EqualTo(revision));
                Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
                Assert.That(exploration.Discovery.JournalEntries, Is.EqualTo(expected.exploration.journalEntries));
                Assert.That(exploration.Map.VisitedCells, Is.EquivalentTo(expected.exploration.cells));
                Assert.That(exploration.Map.Markers, Is.EqualTo(expected.exploration.markers));
                Assert.That(inventory.State.Bag.Total, Is.EqualTo(bagTotal));
                long sequence = manager.SaveSequence;
                Assert.That(manager.WorldClock, Is.GreaterThanOrEqualTo(expected.worldClock));
                Assert.That(manager.RequestManualSave(), Is.True);
                yield return WaitUntil(() => manager.SaveSequence > sequence, 1, "Resave after reload.");
            }
        }

        [UnityTest]
        public IEnumerator VersionTwoSaveLoadsThroughSaveManagerAndKeepsTheOldFile()
        {
            yield return LoadTraversal();
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.name == "Lagoon Refill Station"));
            inventory.State.Bag.TryAdd(ScrapId, 3);
            yield return ManualSave();

            string legacyJson = JsonUtility.ToJson(ReadMain())
                .Replace($"\"schemaVersion\":{SaveData.CurrentSchema}", "\"schemaVersion\":2");
            legacyJson = Regex.Replace(legacyJson, ",\"excavation\":\\{.*?\"exposed\":\\[[^\\]]*\\]\\}", "");
            Assert.That(legacyJson, Does.Not.Contain("\"excavation\""));
            File.WriteAllText(MainPath(), legacyJson);

            yield return LoadTraversal();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(inventory.State.Bag.Count(ScrapId), Is.EqualTo(3));
            yield return ManualSave();
            Assert.That(ReadMain().schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            string copy = Path.Combine(Path.GetDirectoryName(MainPath()), SaveFileStore.OlderSchemaFile(2));
            Assert.That(File.ReadAllText(copy), Is.EqualTo(legacyJson));
        }

        [UnityTest]
        public IEnumerator ProgressedVersionOneSaveMigratesAndReloadsThroughSaveManager()
        {
            yield return LoadTraversal();
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.name == "Lagoon Refill Station"));
            yield return ManualSave();

            SaveData legacy = ReadMain();
            TabletPickup tablet = Find<TabletPickup>().Single();
            ExplorationSite cave = Find<ExplorationSite>().Single(site => site.LocationId == "location.crystal_cave");
            MantaCreature manta = Find<MantaCreature>().Single();
            legacy.schemaVersion = 1;
            legacy.playerStates[0].equipment = new[] { SaddleId, SonarId };
            legacy.exploration.locations = new[] { cave.LocationId };
            legacy.exploration.findings = new[] { tablet.FindingId };
            legacy.exploration.signals = new[] { tablet.RequiredSignalId };
            legacy.exploration.journalEntries = new[] { cave.JournalEntryId, tablet.JournalEntryId };
            foreach (CreatureSaveData creature in legacy.creatureStates)
            {
                creature.ownerId = legacy.playerStates[0].stablePlayerId;
                creature.equipped = new[] { creature.creatureId == manta.State.Id ? SaddleId : SonarId };
            }
            string legacyJson = Regex.Replace(JsonUtility.ToJson(legacy), ",\"tutorial\":\\{[^{}]*\\}", "");
            Assert.That(legacyJson, Does.Not.Contain("\"tutorial\""));
            File.WriteAllText(MainPath(), legacyJson);

            yield return LoadTraversal();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            CollectionAssert.IsSubsetOf(
                new[] { "saddle", "sonar", "manta", "shark", "equip_saddle", "equip_sonar", "crystal_cave", "scan", "tablet" },
                exploration.Tutorial.ToSaveData().completed);
            Assert.That(exploration.Tutorial.HasCompleted("mount"), Is.False);
            Assert.That(exploration.Tutorial.PrototypeGoalCompleted, Is.True);
            Assert.That(exploration.Tutorial.CurrentStep, Is.EqualTo("return_second"));
            Assert.That(exploration.Tutorial.Finished, Is.False);
            SharkCreature shark = Find<SharkCreature>().Single();
            Assert.That(shark.CancelTask(inventory), Is.False);
            Assert.That(exploration.Tutorial.HasCompleted("command"), Is.False);
            yield return ManualSave();
            SaveData persisted = ReadMain();
            Assert.That(persisted.schemaVersion, Is.EqualTo(SaveData.CurrentSchema));
            string[] expectedSteps = persisted.tutorial.completed;
            persisted.tutorial.completed = expectedSteps.Where(step => step != "tablet").ToArray();
            File.WriteAllText(MainPath(), JsonUtility.ToJson(persisted));

            yield return LoadTraversal();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(exploration.Tutorial.ToSaveData().completed, Is.EqualTo(expectedSteps));
            Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
            Assert.That(Find<MantaCreature>().Single().State.Equipped, Does.Contain(SaddleId));
            Assert.That(Find<SharkCreature>().Single().HasSonar, Is.True);

            var reader = inventory.GetComponent<PlayerInputReader>();
            Assert.That(reader.Menu, Is.Not.EqualTo(PlayerMenu.ExpeditionResult));
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.IsCamp));
            yield return WaitUntil(() => reader.Menu == PlayerMenu.ExpeditionResult, 1,
                "The tablet result should open on the first camp arrival.");
            Assert.That(exploration.Tutorial.Finished, Is.True);
            Assert.That(exploration.Tutorial.HasCompleted("return_first"), Is.False);
            Assert.That(exploration.Tutorial.ResultPending, Is.False);
            reader.CloseMenu(PlayerMenu.ExpeditionResult);
            yield return ManualSave();
            Assert.That(ReadMain().tutorial.resultPending, Is.False);

            yield return LoadTraversal();
            Assert.That(vitals.IsAtCamp, Is.True);
            Assert.That(exploration.Tutorial.Finished, Is.True);
            Assert.That(exploration.Tutorial.ResultPending, Is.False);
            Assert.That(inventory.GetComponent<PlayerInputReader>().Menu, Is.EqualTo(PlayerMenu.None));
        }

        [UnityTest]
        public IEnumerator P06_CorruptMainUsesBackupAndReportsIt()
        {
            yield return LoadTraversal();
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.IsCamp));
            inventory.State.Bag.TryAdd(ScrapId, 2);
            yield return ManualSave();
            inventory.State.Bag.TryAdd(ScrapId, 3);
            yield return ManualSave();
            File.WriteAllText(MainPath(), "{");

            yield return LoadTraversal();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedBackup));
            Assert.That(inventory.LastMessage, Is.EqualTo("Yedek kayıt yüklendi"));
            Assert.That(inventory.State.Bag.Count(ScrapId), Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator P06_LockedSaveRetriesAfterRelease()
        {
            yield return LoadRecoveryScene();
            yield return WaitUntil(() => manager.SaveSequence > 0, 1, "Initial checkpoint must save.");
            long previous = manager.SaveSequence;
            inventory.State.Bag.TryAdd(ScrapId, 2);
            // Each write uses a unique temporary file, so lock the main save against replacement instead (reads stay allowed).
            using (File.Open(MainPath(), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                LogAssert.Expect(LogType.Warning, new Regex("^Save write failed:"));
                Assert.That(manager.RequestManualSave(), Is.True);
                yield return null;
                yield return null;
                LogAssert.NoUnexpectedReceived();
                Assert.That(manager.SaveSequence, Is.EqualTo(previous));
                Assert.That(inventory.LastMessage, Is.EqualTo("Kayıt yazılamadı"));
            }

            double deadline = Time.realtimeSinceStartupAsDouble + 8;
            while (manager.SaveSequence == previous && Time.realtimeSinceStartupAsDouble < deadline)
                yield return null;
            Assert.That(manager.SaveSequence, Is.EqualTo(previous + 1));
            Assert.That(inventory.LastMessage, Is.EqualTo("Kaydedildi"));
            Assert.That(ReadMain().playerStates[0].bag.Single().amount, Is.EqualTo(2));
        }

        [UnityTest]
        public IEnumerator P06_ControlledExitPersistsProgressAfterAutosaveInSameFrame()
        {
            Time.captureDeltaTime = 0.25f;
            yield return LoadTraversal();
            yield return ArriveAt(Find<RefillZone>().Single(zone => zone.IsCamp));
            yield return null;
            long checkpointSequence = manager.SaveSequence;
            yield return WaitUntil(() => manager.WorldClock >= SaveManager.AutosaveSeconds &&
                manager.SaveSequence > checkpointSequence, SaveManager.AutosaveSeconds + 5,
                "Periodic autosave should write at 120 seconds.");
            long autosaveSequence = manager.SaveSequence;
            Assert.That(ReadMain().worldClock, Is.GreaterThanOrEqualTo(SaveManager.AutosaveSeconds));

            // A previous write in this frame must not suppress the final snapshot.
            manager.SaveOnExit();
            Assert.That(manager.SaveSequence, Is.EqualTo(autosaveSequence + 1));
            inventory.State.Bank.TryAdd(ScrapId, 5);
            manager.SaveOnExit();
            Assert.That(manager.SaveSequence, Is.EqualTo(autosaveSequence + 2));
            yield return LoadTraversal();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(inventory.State.Bank.Count(ScrapId), Is.EqualTo(5));
        }

        [UnityTest]
        public IEnumerator UnsafeRecoveryBagPositionsRelocateWithSameIdentityOnReload()
        {
            yield return LoadRecoveryScene();
            yield return null;
            string id = Guid.NewGuid().ToString("N");
            var resources = new[] { new ItemAmount(ScrapId, 3) };
            RecoveryBag.Restore(vitals, id, new Vector3(float.NaN, -12f, 0f), resources, 0);
            RecoveryBag dropped = Find<RecoveryBag>().Single();
            Vector3 safeDrop = RecoveryCheckpoint + Vector3.up * 1.25f;
            Assert.That(dropped.transform.position, Is.EqualTo(safeDrop));
            Assert.That(dropped.Id, Is.EqualTo(id));
            yield return ManualSave();

            foreach (var (unsafePosition, expectedPosition) in new[]
            {
                (RecoveryObstacle, safeDrop),
                (OtherRefill + Vector3.down * 25f, OtherRefill + Vector3.up * 1.25f),
                (new Vector3(float.NaN, -12f, 0f), safeDrop)
            })
            {
                SaveData save = ReadMain();
                string json;
                if (float.IsNaN(unsafePosition.x))
                {
                    json = Regex.Replace(JsonUtility.ToJson(save), "\"position\":\\{[^}]*\\}",
                        "\"position\":{\"x\":\"NaN\",\"y\":-12,\"z\":0}");
                    Assert.That(SaveData.ParseJson(json).recoveryBags[0].position.x, Is.NaN);
                }
                else
                {
                    save.recoveryBags[0].position = new SavePosition
                    {
                        x = unsafePosition.x, y = unsafePosition.y, z = unsafePosition.z
                    };
                    json = JsonUtility.ToJson(save);
                }
                File.WriteAllText(MainPath(), json);
                yield return LoadRecoveryScene();
                Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                RecoveryBag loaded = Find<RecoveryBag>().Single();
                Assert.That(loaded.transform.position, Is.EqualTo(expectedPosition));
                Assert.That(loaded.Id, Is.EqualTo(id));
                Assert.That(loaded.CreatedAt, Is.Zero);
                Assert.That(loaded.Resources[ScrapId], Is.EqualTo(3));
            }
        }

        [UnityTest]
        public IEnumerator P07_ThreeOxygenDeathsPersistExactlyOneRecoveryBag() =>
            CheckDeathRecovery(pressure: false);

        [UnityTest]
        public IEnumerator P07_ThreePressureDeathsPersistExactlyOneRecoveryBag() =>
            CheckDeathRecovery(pressure: true);

        private IEnumerator CheckDeathRecovery(bool pressure)
        {
            Time.captureDeltaTime = 0.25f;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                SaveManager.TestSaveRoot = Path.Combine(testDirectory, attempt.ToString());
                yield return LoadRecoveryScene();
                RefillZone camp = Find<RefillZone>().Single(zone => zone.IsCamp);
                yield return ArriveAt(camp);
                Vector3 checkpoint = camp.RespawnPoint.position;
                inventory.State.Bank.TryAdd(ScrapId, 4);
                TabletPickup tablet = Find<TabletPickup>().Single();
                string journalId = tablet.JournalEntryId;
                Assert.That(exploration.CollectTablet(tablet.FindingId, "Tablet", journalId), Is.True);
                yield return null;
                yield return null;

                Vector3 hazard = checkpoint + Vector3.forward * 8f + Vector3.down * (pressure ? 23f : 0f);
                bool warned = false;
                bool pressureDamage = false;
                int deaths = 0;
                float oxygenAtDeath = -1f;
                vitals.VitalsChanged += events =>
                {
                    warned |= (events & VitalsEvents.PressureWarningStarted) != 0;
                    pressureDamage |= (events & VitalsEvents.PressureDamageStarted) != 0;
                };
                vitals.Died += () =>
                {
                    deaths++;
                    oxygenAtDeath = vitals.Vitals.Oxygen;
                };
                PlaceDiver(inventory, hazard, Quaternion.identity);
                yield return null;
                yield return null;
                Assert.That(vitals.IsRefilling, Is.False);
                int stock = 3;
                Assert.That(inventory.State.Harvest(ScrapId, ref stock, 0).Accepted, Is.EqualTo(3));
                Assert.That(warned, Is.EqualTo(pressure));
                yield return WaitUntil(() => deaths > 0 && Find<RecoveryBag>().Any(bag => bag.CreatedAt >= 0),
                    pressure ? 28 : 133, "Natural vitals failure must produce a saved recovery bag.");
                Assert.That(deaths, Is.EqualTo(1));
                Assert.That(pressureDamage, Is.EqualTo(pressure));
                Assert.That(oxygenAtDeath > 0f, Is.EqualTo(pressure));
                Assert.That(inventory.transform.position, Is.EqualTo(checkpoint));
                Assert.That(vitals.Vitals.IsDead, Is.False);
                Assert.That(inventory.State.Bag.Total, Is.Zero);
                RecoveryBag first = Find<RecoveryBag>().Single();
                string id = first.Id;
                double createdAt = first.CreatedAt;
                Vector3 bagPosition = first.transform.position;
                Assert.That(bagPosition, Is.EqualTo(pressure ? checkpoint + Vector3.up * 1.25f : hazard));
                Assert.That(first.Resources[ScrapId], Is.EqualTo(3));
                Assert.That(ReadMain().recoveryBags.Single().id, Is.EqualTo(id));
                Assert.That(exploration.CollectedTablets, Is.EqualTo(1));
                Assert.That(inventory.State.Bank.Count(ScrapId), Is.EqualTo(4));

                for (int reload = 0; reload < 2; reload++)
                {
                    yield return LoadRecoveryScene();
                    Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                    RecoveryBag loaded = Find<RecoveryBag>().Single();
                    Assert.That(loaded.Id, Is.EqualTo(id));
                    Assert.That(loaded.CreatedAt, Is.EqualTo(createdAt));
                    Assert.That(loaded.transform.position, Is.EqualTo(bagPosition));
                    Assert.That(loaded.Resources[ScrapId], Is.EqualTo(3));
                    Assert.That(inventory.State.AtRisk, Is.Empty);
                    Assert.That(inventory.State.Bank.Count(ScrapId), Is.EqualTo(4));
                    Assert.That(exploration.Discovery.JournalEntries, Is.EqualTo(new[] { journalId }));
                }

                inventory.State.Bag.TryAdd("item.fiber", inventory.State.Bag.Capacity - 1);
                long beforePartial = manager.SaveSequence;
                Find<RecoveryBag>().Single().Interact(inventory);
                Assert.That(inventory.State.Bag.Count(ScrapId), Is.EqualTo(1));
                yield return WaitUntil(() => manager.SaveSequence > beforePartial, 1, "Partial recovery must save.");
                yield return LoadRecoveryScene();
                RecoveryBag remaining = Find<RecoveryBag>().Single();
                Assert.That(remaining.Id, Is.EqualTo(id));
                Assert.That(remaining.Resources[ScrapId], Is.EqualTo(2));
                Assert.That(inventory.State.Bag.Count(ScrapId), Is.EqualTo(1));

                inventory.State.DepositAllToBank();
                long beforeEmpty = manager.SaveSequence;
                remaining.Interact(inventory);
                yield return WaitUntil(() => manager.SaveSequence > beforeEmpty, 1, "Empty recovery must save.");
                yield return LoadRecoveryScene();
                Assert.That(Find<RecoveryBag>(), Is.Empty);
                Assert.That(inventory.State.Bag.Count(ScrapId), Is.EqualTo(2));
            }
        }

        private IEnumerator LoadTraversal()
        {
            scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            BindLoadedScene();
        }

        private IEnumerator LoadRecoveryScene()
        {
            Scene previous = scene;
            scene = SceneManager.CreateScene("ATL-T08 recovery " + Guid.NewGuid().ToString("N"));
            SceneManager.SetActiveScene(scene);
            if (previous.IsValid() && previous.isLoaded)
                yield return SceneManager.UnloadSceneAsync(previous);

            GameObject camp = new("Recovery test camp");
            camp.transform.position = RecoveryCheckpoint;
            BoxCollider refill = camp.AddComponent<BoxCollider>();
            refill.size = Vector3.one * 4f;
            refill.isTrigger = true;
            RefillZone zone = camp.AddComponent<RefillZone>();
            using (var serialized = new SerializedObject(zone))
            {
                serialized.FindProperty("isCamp").boolValue = true;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            GameObject otherRefill = new("Recovery test secondary refill");
            otherRefill.transform.position = OtherRefill;
            otherRefill.AddComponent<BoxCollider>().isTrigger = true;
            otherRefill.AddComponent<RefillZone>();

            GameObject obstacle = new("Recovery test solid");
            obstacle.transform.position = RecoveryObstacle;
            obstacle.AddComponent<BoxCollider>();

            GameObject player = new("Recovery test diver");
            player.SetActive(false);
            player.transform.position = RecoveryCheckpoint;
            player.AddComponent<CharacterController>();
            player.AddComponent<PlayerSwimController>();
            var playerVitals = player.AddComponent<PlayerVitals>();
            var playerInventory = player.AddComponent<PlayerInventory>();
            player.AddComponent<PlayerExploration>();
            using (var serialized = new SerializedObject(playerVitals))
            {
                serialized.FindProperty("profile").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<VitalsProfile>("Assets/Atlantis/Content/Data/StartingVitals.asset");
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            using (var serialized = new SerializedObject(playerInventory))
            {
                serialized.FindProperty("content").objectReferenceValue =
                    AssetDatabase.LoadAssetAtPath<GameContent>("Assets/Atlantis/Content/Data/GameContent.asset");
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            player.SetActive(true);

            GameObject tablet = new("Recovery test tablet");
            tablet.SetActive(false);
            tablet.transform.position = RecoveryCheckpoint + Vector3.back * 6f;
            using (var serialized = new SerializedObject(tablet.AddComponent<TabletPickup>()))
            {
                serialized.FindProperty("findingId").stringValue = TabletId;
                serialized.FindProperty("journalEntryId").stringValue = TabletJournal;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            tablet.SetActive(true);
            Physics.SyncTransforms();
            var saveObject = new GameObject("Recovery test save manager");
            saveObject.SetActive(false);
            using (var serialized = new SerializedObject(saveObject.AddComponent<SaveManager>()))
            {
                serialized.FindProperty("worldId").stringValue = WorldId;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            saveObject.SetActive(true);
            yield return null;
            yield return null;
            BindLoadedScene();
        }

        private void BindLoadedScene()
        {
            manager = Find<SaveManager>().SingleOrDefault();
            Assert.That(manager, Is.Not.Null, "The test scene must include a SaveManager.");
            Assert.That(manager.LoadResult.HasValue, Is.True, "The scene did not initialize the isolated save directory.");
            inventory = Find<PlayerInventory>().Single();
            exploration = inventory.GetComponent<PlayerExploration>();
            vitals = inventory.GetComponent<PlayerVitals>();
        }

        private IEnumerator ArriveAt(RefillZone zone)
        {
            PlaceDiver(inventory, zone.RespawnPoint.position, Quaternion.identity);
            yield return WaitUntil(() => vitals.IsRefilling && vitals.CheckpointPosition == zone.RespawnPoint.position,
                1, "Diver should reach the requested checkpoint.");
        }

        private IEnumerator ManualSave()
        {
            long previous = manager.SaveSequence;
            Assert.That(manager.RequestManualSave(), Is.True);
            yield return WaitUntil(() => manager.SaveSequence > previous, 1, "Manual save did not write.");
        }

        private static string MainPath() => Path.Combine(SaveManager.TestSaveRoot, WorldId, SaveFileStore.MainFile);
        private static SaveData ReadMain() => SaveData.ParseJson(File.ReadAllText(MainPath()));

        private T[] Find<T>(bool includeInactive = false) where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(includeInactive)).ToArray();
    }
}
#endif
