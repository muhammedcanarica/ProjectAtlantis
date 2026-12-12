using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.DevTools.Tests
{
    public sealed class DeveloperPanelTests
    {
        private const string Ocean = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";
        private string root;
        private string previousRoot;
        private float previousDelta;
        private InputSettings previousSettings;
        private InputSettings testSettings;
        private HideFlags previousFlags;
        private InputActionAsset actions;
        private UnityEngine.InputSystem.Utilities.ReadOnlyArray<InputDevice>? previousDevices;
        private Keyboard keyboard;
        private PlayerInputReader input;
        private DevSession session;

        private PlayerInventory Inventory => input.GetComponent<PlayerInventory>();
        private SaveManager Save => Find<SaveManager>();
        private ExcavationTool Tool => input.GetComponent<ExcavationTool>();
        private string MainFile => Path.Combine(root, Save.WorldId, SaveFileStore.MainFile);

        private bool previousLegacySystems;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            root = Path.Combine(Path.GetTempPath(), "AtlantisDevTests-" + Guid.NewGuid().ToString("N"));
            previousRoot = SaveManager.TestSaveRoot;
            SaveManager.TestSaveRoot = root;
            previousDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 0.05f;

            previousSettings = InputSystem.settings;
            testSettings = ScriptableObject.CreateInstance<InputSettings>();
            EditorUtility.CopySerialized(previousSettings, testSettings);
            // Input System 1.20 destroys a replaced settings object flagged HideAndDontSave; keep both alive.
            previousFlags = previousSettings.hideFlags;
            previousSettings.hideFlags = HideFlags.DontSave;
            testSettings.hideFlags = HideFlags.DontSave;
            testSettings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            testSettings.editorInputBehaviorInPlayMode =
                InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            InputSystem.settings = testSettings;
            keyboard = InputSystem.AddDevice<Keyboard>();
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            previousDevices = actions.devices;
            actions.devices = new InputDevice[] { keyboard };
            yield return LoadOcean();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            SaveManager.TestSaveRoot = string.Empty;
            try
            {
                Scene loaded = SceneManager.GetActiveScene();
                Scene empty = SceneManager.CreateScene("Developer panel test cleanup");
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(loaded);
            }
            finally
            {
                SaveManager.TestSaveRoot = previousRoot;
                Time.captureDeltaTime = previousDelta;
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (previousSettings != null)
                {
                    InputSystem.settings = previousSettings;
                    previousSettings.hideFlags = previousFlags;
                }
                if (testSettings != null)
                    UnityEngine.Object.Destroy(testSettings);
                if (Directory.Exists(root))
                    Directory.Delete(root, recursive: true);
            }
        }

        [UnityTest]
        public IEnumerator EconomyCommandsApplyAndPersist()
        {
            long balance = session.Balance;
            Run("+1.000");
            Run("+10.000");
            Run("+100.000");
            session.Amount = "-5";
            Assert.That(session.TryRun(Command("Ekle")), Is.False);
            session.Amount = "3456";
            Run("Ekle");
            Assert.That(session.Balance, Is.EqualTo(balance + 114_456));
            Assert.That(session.TryRun(Command("Bakiyeyi sıfırla")), Is.False);
            Run("Bakiyeyi sıfırla", confirmed: true);
            Assert.That(session.Balance, Is.Zero);

            Run("Tüm ekipmanları aç");
            foreach (var recipe in Inventory.Content.recipes)
                Assert.That(Inventory.State.Equipment, Does.Contain(recipe.output.id));
            foreach (var growth in Inventory.Content.creatureGrowth)
                Assert.That(growth.IsOwned(SalvageWorld.Find().Economy), Is.True);
            Assert.That(SalvageWorld.Find().Goals.IsDone("upgrade"), Is.False);
            Run("Tüm yükseltmeleri en yüksek seviyeye çıkar");
            Assert.That(SalvageWorld.Find().Goals.IsDone("upgrade"), Is.True);
            foreach (var upgrade in Inventory.Content.upgrades)
            {
                Assert.That(SalvageWorld.Find().Economy.Level(upgrade.id), Is.EqualTo(upgrade.MaxLevel));
                if (upgrade.grantsItem != null)
                    Assert.That(Inventory.State.Equipment, Does.Contain(upgrade.grantsItem.id));
            }
            Assert.That(Find<PlayerVitals>().Vitals.SafeDepth,
                Is.GreaterThanOrEqualTo(Inventory.Content.FindUpgrade(UpgradeStat.SafeDepth).levels.Last().value));
            Assert.That(Find<PlayerVitals>().Vitals.OxygenCapacity,
                Is.GreaterThanOrEqualTo(Inventory.Content.FindUpgrade(UpgradeStat.OxygenCapacity).levels.Last().value));
            SaveNow();
            yield return LoadOcean();
            Assert.That(Save.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(session.Balance, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CreatureLevelsChangeToolsSlotNamesAndVisibleModels()
        {
            var snail = Inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            Run("Ücretsiz aç", group: snail.id);
            Assert.That(snail.IsOwned(SalvageWorld.Find().Economy), Is.True);
            Assert.That(Tool.SelectEquipmentSlot(1), Is.True);
            yield return null;
            var original = Tool.ActiveTool;
            AssertModel(1);

            Run("Sv 3", group: snail.id);
            yield return null;
            Assert.That(Tool.ActiveTool.radius, Is.EqualTo(original.radius * snail.At(3).width).Within(0.0001f));
            Assert.That(Tool.EquipmentSlotName(1), Is.EqualTo(snail.displayName + " · Sv 3"));
            var grown = AssertModel(3);
            Assert.That(grown.CurrentClip, Is.Not.Null);

            Assert.That(session.TryRun(Command("Sv 1", snail.id)), Is.False);
            Run("Sv 1", true, snail.id);
            yield return null;
            Assert.That(Tool.ActiveTool, Is.SameAs(original));
            Assert.That(Tool.EquipmentSlotName(1), Is.EqualTo(snail.displayName + " · Sv 1"));
            AssertModel(1);

            CreatureToolVisual AssertModel(int level)
            {
                var model = input.GetComponentsInChildren<CreatureToolVisual>(true)
                    .Single(item => item.name == snail.At(level).prefab.name);
                Assert.That(model.gameObject.activeSelf, Is.True);
                return model;
            }
        }

        [UnityTest]
        public IEnumerator HandHoldCommandsFollowTheFieldOnlyMidSizeRule()
        {
            var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            Tool.RestoreSelectedTool(nameof(DiverTool.Detector));
            Assert.That(Find<DeveloperMode>().TryOpen(), Is.True);
            try
            {
                Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Developer));
                Assert.That(Tool.SelectEquipmentSlot(0), Is.False);
                Run("Elde tut", group: crab.id);
                yield return null;
                Assert.That(Tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
                Assert.That(Tool.EquipmentSlotKind(Tool.EquipmentSlot), Is.EqualTo(EquipmentKind.Shovel));
                Run("Aşağı bak 85°");
                Assert.That(input.GetComponent<FirstPersonLook>().Pitch, Is.EqualTo(85f).Within(0.01f));
                Run("Aşağı bak 0°");
                Assert.That(input.GetComponent<FirstPersonLook>().Pitch, Is.EqualTo(0f).Within(0.01f));

                Run("Sv 4", group: crab.id);
                yield return null;
                Assert.That(Tool.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
                Assert.That(session.TryRun(Command("Elde tut", crab.id)), Is.False);
                Assert.That(session.Message, Is.EqualTo(ExcavationTool.FieldOnlyReason));
                Run("Sahaya bırak", group: crab.id);
                var actor = Tool.Companions.Get(crab.kind);
                Assert.That(actor.State, Is.EqualTo(CompanionState.Following));
                Assert.That(session.TryRun(Command("Sv 3", crab.id), confirmed: true), Is.False);
                Assert.That(session.Message, Is.EqualTo("Önce canlıyı topla"));

                // The diver floats above the seabed here; step down beside the creature to be in pickup range.
                var capsule = input.GetComponent<CharacterController>();
                capsule.enabled = false;
                input.transform.position = actor.transform.position + Vector3.up * 0.4f + Vector3.right;
                capsule.enabled = true;
                Physics.SyncTransforms();
                Run("Topla", group: crab.id);
                Assert.That(actor.State, Is.EqualTo(CompanionState.Held), actor.Reason);
                Assert.That(session.CreatureSummary(crab.id), Does.Contain("Yanında"));
                Assert.That(Tool.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
                Run("Sv 3", confirmed: true, group: crab.id);
            }
            finally
            {
                input.CloseMenu(PlayerMenu.Developer);
            }
        }

        [UnityTest]
        public IEnumerator CompanionPanelDeploysRecallsAndBalancesDebugSediment()
        {
            var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            Run("Sv 4", group: crab.id);
            Run("Büyük kazı alanına ışınlan");
            yield return null;
            Run("Sahaya bırak", group: crab.id);
            var actor = Tool.Companions.Get(crab.kind);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following));
            Run("Konumu oyuncunun yanına al", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Run("Geri çağır", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Returning));
            Run("Tortuyu doldur", group: crab.id);
            var level = crab.At(4);
            long capacity = level.CompanionCapacityGrams;
            Assert.That(actor.Stock.Grams, Is.EqualTo(capacity));
            Assert.That(session.CreatureSummary(crab.id), Does.Contain($"{level.companionCapacityLitres}/{level.companionCapacityLitres} L")
                .And.Contain($"Son 5 sn {0d:0.0} L/sn"));
            Assert.That(session.TryRun(Command("Tortuyu boşalt", crab.id)), Is.False);
            long before = Tool.Stock.DepositedGrams;
            Run("Tortuyu boşalt", true, crab.id);
            Assert.That(actor.Stock.Grams, Is.Zero);
            Assert.That(Tool.Stock.DepositedGrams, Is.EqualTo(before + capacity));
            SaveNow();
            yield return LoadOcean();
            Assert.That(Save.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Tool.Stock.DepositedGrams, Is.EqualTo(before + capacity));
        }

        [UnityTest]
        public IEnumerator RideAutomationDismountsForTeleportOrdersDeathAndReload()
        {
            var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            const string prefix = "creatures.crab.ride.";
            bool RideCommand(string action) =>
                session.TryRun(session.Commands.Single(command => command.AutomationId == prefix + action));
            Assert.That(RideCommand("mount"), Is.False);
            Assert.That(RideCommand("autoDrive"), Is.False);
            Assert.That(RideCommand("demo"), Is.False);
            Run("Büyük kazı alanına ışınlan");
            Run("Sv 4", group: crab.id);
            Run("Sahaya bırak", group: crab.id);
            Run("Tortuyu doldur", group: crab.id);
            var actor = Tool.Companions.Get(crab.kind);
            Run("Sv 5", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(actor.Stock.Grams, Is.EqualTo(crab.At(4).CompanionCapacityGrams));
            Assert.That(input.TryOpenMenu(PlayerMenu.Inventory), Is.True);
            Assert.That(RideCommand("mount"), Is.False);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(Tool.Companions.ActiveCount, Is.Zero);
            input.CloseMenu(PlayerMenu.Inventory);

            Assert.That(RideCommand("spawn"), Is.True, session.Message);
            long rideCapacity = crab.At(5).CompanionCapacityGrams;
            Assert.That(actor.Stock.CapacityGrams, Is.EqualTo(rideCapacity));
            Assert.That(input.TryOpenMenu(PlayerMenu.Developer), Is.True);
            Assert.That(RideCommand("mount"), Is.True, session.Message);
            Assert.That(actor.IsRidden, Is.True);
            input.CloseMenu(PlayerMenu.Developer);
            Assert.That(input.GetComponent<PlayerSwimController>().enabled, Is.False);
            Assert.That(RideCommand("autoDrive"), Is.True, session.Message);
            yield return null;
            Assert.That(RideCommand("demo"), Is.True, session.Message);
            Assert.That(RideCommand("dismount"), Is.True, session.Message);
            Assert.That(input.GetComponent<CharacterController>().enabled, Is.True);

            Assert.That(RideCommand("mount"), Is.True, session.Message);
            Run("Büyük kazı alanına ışınlan");
            Assert.That(actor.IsRidden, Is.False);
            Assert.That(input.GetComponent<PlayerInteractor>().Override, Is.Null);

            Assert.That(RideCommand("mount"), Is.True, session.Message);
            Run("Topla", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(input.GetComponent<PlayerSwimController>().enabled, Is.True);
            Run("Sahaya bırak", group: crab.id);
            Assert.That(RideCommand("mount"), Is.True, session.Message);
            Run("Geri çağır", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Returning));
            Assert.That(input.GetComponent<CharacterController>().enabled, Is.True);

            Assert.That(RideCommand("mount"), Is.True, session.Message);
            var diver = input.GetComponent<PlayerVitals>();
            diver.Vitals.Tick(new VitalsInput { DeltaTime = 600f, Depth = diver.Vitals.SafeDepth + 20f });
            Assert.That(diver.Vitals.IsDead, Is.True);
            yield return null;
            Assert.That(actor.IsRidden, Is.False);
            Assert.That(diver.transform.position, Is.EqualTo(diver.CheckpointPosition));
            Assert.That(input.GetComponent<PlayerSwimController>().enabled, Is.True);

            if (actor.Stock.Free > 0)
                Run("Tortuyu doldur", group: crab.id);
            Assert.That(actor.Stock.Grams, Is.EqualTo(actor.Stock.CapacityGrams));
            Assert.That(RideCommand("mount"), Is.True, session.Message);
            // Make a refill trigger around the rider while retaining the authored checkpoint.
            var refill = new GameObject("Ride test refill");
            refill.transform.position = diver.CheckpointPosition;
            refill.AddComponent<RefillZone>();
            var trigger = refill.AddComponent<SphereCollider>();
            trigger.radius = 5f;
            trigger.center = diver.transform.position - refill.transform.position;
            trigger.isTrigger = true;
            diver.Vitals.ApplyDepthTier(diver.Vitals.OxygenCapacity, Mathf.Max(diver.Vitals.SafeDepth, -diver.transform.position.y + 1f));
            Physics.SyncTransforms();
            yield return null;
            Assert.That(diver.IsRefilling, Is.True);
            long sequence = Save.SaveSequence;
            Press(Key.F5);
            yield return null;
            Press();
            for (int i = 0; i < 60 && Save.SaveSequence <= sequence; i++)
                yield return null;
            Assert.That(Save.SaveSequence, Is.GreaterThan(sequence));
            yield return LoadOcean();
            Assert.That(Save.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            var restored = Tool.Companions.Get(crab.kind);
            // ATL-C02 restores the creature on the ground without restoring the rider.
            Assert.That(restored.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(restored.Stock.Grams, Is.EqualTo(rideCapacity));
            Assert.That(input.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(input.GetComponent<PlayerInteractor>().Override, Is.Null);
        }

        private static readonly long?[] RideMeasurementFreeGrams = { null, 0L, 1L };

        [UnityTest]
        public IEnumerator RideMeasurementRunsForTenSecondsAndReportsTheExcavatedVolume(
            [ValueSource(nameof(RideMeasurementFreeGrams))] long? freeGramsAtFull)
        {
            var measure = session.Commands.Single(command => command.AutomationId == "creatures.crab.ride.measure");
            Assert.That(session.CanRun(measure), Is.False);
            var (actor, site, start) = MountCrabForMeasurement();

            long capacity = actor.Stock.CapacityGrams;
            bool primed = false;
            bool filled = false;
            double litres = 0d;
            Tool.RideDug += (rider, outcome, _, _) => { if (rider == actor) litres += outcome.VolumeLitres; };
            Assert.That(input.TryOpenMenu(PlayerMenu.Developer), Is.True);
            double started = Time.timeAsDouble;
            Assert.That(session.TryRun(measure), Is.True, session.Message);
            Assert.That(input.HasMenu, Is.False);
            Assert.That(session.CanRun(measure), Is.False);
            for (int frame = 0; frame < 210 && session.IsMeasuringRide; frame++)
            {
                yield return null;
                session.UpdateRideMeasurement();
                if (freeGramsAtFull is not long free || filled)
                    continue;
                if (!primed && litres > 0d)
                {
                    actor.Stock.CapacityGrams = actor.Stock.Grams + free;
                    Assert.That(site.State.HasDigCapacity(actor.Stock), Is.False);
                    primed = true;
                }
                else if (primed && Inventory.LastMessage?.StartsWith("Yengeç · Dolu", StringComparison.Ordinal) == true)
                {
                    Assert.That(actor.Stock.Free, Is.EqualTo(free));
                    filled = true;
                    // Supply more free space after sampling the full stock to check that saturation stays recorded.
                    actor.Stock.CapacityGrams = capacity;
                }
            }

            double elapsed = Time.timeAsDouble - started;
            Assert.That(elapsed, Is.InRange(10d - 0.00001d, 10d + 2d * Time.captureDeltaTime + 0.00001d));
            Assert.That(litres, Is.Positive);
            Assert.That(actor.transform.position.x - start.x, Is.GreaterThan(0.5f));
            Assert.That(session.RideMeasurementResult?.Success, Is.True, session.Message);
            Assert.That(filled, Is.EqualTo(freeGramsAtFull.HasValue));
            Assert.That(actor.Stock.Free, Is.Positive);
            Assert.That(session.Message, Does.Contain($"{litres / 10d:0.0} L/sn"));
            if (freeGramsAtFull.HasValue)
                Assert.That(session.Message, Does.Contain("doygun").And.Not.Contain("Boştan doluma").And.Not.Contain("Kalan"));
            else
                Assert.That(session.Message, Does.Contain("Boştan doluma"));
            Assert.That(Inventory.LastMessage, Is.EqualTo(session.Message));
            Assert.That(session.CreatureSummary(actor.Growth.id), Does.Contain("Son 5 sn"));
        }

        [UnityTest]
        public IEnumerator RideMeasurementRecordsSaturationFromASuccessfulDigWithFreeGrams()
        {
            var (actor, site, _) = MountCrabForMeasurement();
            var measure = session.Commands.Single(command => command.AutomationId == "creatures.crab.ride.measure");
            long capacity = actor.Stock.CapacityGrams;
            // One movable sample drops by one millimetre and contributes to six triangle corners.
            long biteGrams = site.State.GramsForCornerSum(6);
            actor.Stock.CapacityGrams = biteGrams + 1L;
            Assert.That(site.State.HasDigCapacity(actor.Stock), Is.True);
            Assert.That(input.TryOpenMenu(PlayerMenu.Developer), Is.True);
            Assert.That(session.TryRun(measure), Is.True, session.Message);

            for (int frame = 0; frame < 60 && actor.Stock.Grams == 0; frame++)
            {
                yield return null;
                session.UpdateRideMeasurement();
            }
            Assert.That(actor.Stock.Grams, Is.EqualTo(biteGrams));
            Assert.That(actor.Stock.Free, Is.EqualTo(1L));
            Assert.That(site.State.HasDigCapacity(actor.Stock), Is.False);
            Assert.That(Inventory.LastMessage, Does.StartWith("Yengeç · Dolu"));

            // Restore capacity before the next bite so only the successful cut can register saturation.
            actor.Stock.CapacityGrams = capacity;
            for (int frame = 0; frame < 210 && session.IsMeasuringRide; frame++)
            {
                yield return null;
                session.UpdateRideMeasurement();
            }
            Assert.That(session.RideMeasurementResult?.Success, Is.True, session.Message);
            Assert.That(session.Message, Does.Contain("doygun"));
        }

        private (CreatureCompanion Actor, ExcavationSite Site, Vector3 Start) MountCrabForMeasurement()
        {
            var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            Run("Büyük kazı alanına ışınlan");
            Run("Binilebilir canlı oluştur", group: crab.id);
            var actor = Tool.Companions.Get(crab.kind);
            var site = UnityEngine.Object.FindObjectsByType<ExcavationSite>().Single(patch => patch.IsLargeDig);
            Vector3 start = site.transform.position + new Vector3(9.0625f, 0f, 48.5625f);
            Assert.That(site.TryGroundHeight(start, out start.y), Is.True);
            start.y += 0.025f;
            actor.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
            input.GetComponent<PlayerVitals>().FreezeVitals = true;
            Run("Bin", group: crab.id);
            return (actor, site, start);
        }

        [UnityTest]
        public IEnumerator RideDemoMovesAndStopsDuringFirstPause()
        {
            float originalDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
                Run("Büyük kazı alanına ışınlan");
                input.GetComponent<FirstPersonLook>().SetView(0f, 0f);
                Run("Binilebilir canlı oluştur", group: crab.id);
                DevCommand demo = Command("26 sn hareket gösterisi", crab.id);
                Assert.That(session.CanRun(demo), Is.False);
                Run("Bin", group: crab.id);
                var actor = Tool.Companions.Get(crab.kind);
                Vector3 start = actor.transform.position;
                Assert.That(input.TryOpenMenu(PlayerMenu.Developer), Is.True);
                Assert.That(session.TryRun(demo), Is.True, session.Message);
                Assert.That(input.HasMenu, Is.False);

                for (int frame = 0; frame < 90; frame++)
                    yield return null;
                Vector3 forwardTravel = actor.transform.position - start;
                Assert.That(Vector3.ProjectOnPlane(forwardTravel, Vector3.up).magnitude, Is.GreaterThan(0.5f),
                    "The mount should move during the first 1.5 seconds.");

                for (int frame = 90; frame < 210; frame++)
                    yield return null;
                Vector3 paused = actor.transform.position;
                yield return null;
                Assert.That(actor.IsRidden, Is.True);
                Vector3 pauseTravel = actor.transform.position - paused;
                Assert.That(Vector3.ProjectOnPlane(pauseTravel, Vector3.up).magnitude, Is.LessThan(0.001f),
                    "The mount should hold its horizontal position at 3.5 seconds.");
            }
            finally
            {
                Time.captureDeltaTime = originalDelta;
            }
        }

        [UnityTest]
        public IEnumerator CompanionCaptureCommandsUseLiveLevelsAndASeparateGroundProbe()
        {
            var crab = Inventory.Content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = Inventory.Content.FindGrowth(ExcavationToolKind.Vacuum);
            Run("Ücretsiz aç", group: snail.id);
            Run("Sv 4", group: crab.id);
            Run("Sv 4", group: snail.id);
            // Mid-size creatures are field-only: the slots name the level but cannot be held.
            Assert.That(Tool.SelectEquipmentSlot(0), Is.False);
            Assert.That(Tool.EquipmentSlotName(0), Is.EqualTo(crab.displayName + " · Sv 4"));

            Run("Büyük kazı alanına ışınlan");
            yield return null;
            Run("Sahaya bırak", group: crab.id);
            var actor = Tool.Companions.Get(crab.kind);
            Assert.That(Tool.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(Tool.EquipmentSlotName(1), Is.EqualTo(snail.displayName + " · Sv 4"));
            Assert.That(Tool.EquipmentSlotName(0), Is.EqualTo(crab.displayName + " · Sv 4 · Sahada"));
            Assert.That(Tool.IsEquipmentSlotDeployed(Tool.EquipmentSlot), Is.False);

            Run("Canlıya bak", group: crab.id);
            var look = input.GetComponent<FirstPersonLook>();
            var view = input.GetComponentInChildren<Camera>().transform;
            var target = actor.transform.position + Vector3.up * 0.32f;
            Assert.That(look.Pitch, Is.EqualTo(25f).Within(0.01f));
            Assert.That(Vector3.Distance(view.position, target), Is.EqualTo(3.6f).Within(0.02f));
            Assert.That(Vector3.Angle(view.forward, target - view.position), Is.LessThan(0.5f));
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));

            look.SetView(input.transform.eulerAngles.y, -75f);
            Run("3 m ileriyi kaz", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.MovingToTarget));
            Assert.That(look.Pitch, Is.EqualTo(-75f));
            Run("Canlıya bak", group: crab.id);
            Assert.That(actor.State, Is.EqualTo(CompanionState.MovingToTarget));
            Assert.That(look.Pitch, Is.EqualTo(25f).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator VitalsAndCapacityResumeNormallyAfterToggles()
        {
            var player = Find<PlayerVitals>();
            var vitals = player.Vitals;
            var settings = vitals.Settings;
            Run("Büyük kazı alanına ışınlan");
            Move(input, new Vector3(input.transform.position.x, settings.waterSurfaceY - vitals.SafeDepth - 3f,
                input.transform.position.z));
            SetToggle("Sınırsız oksijen", true);
            SetToggle("Basınç hasarı bağışıklığı", true);
            vitals.Tick(new VitalsInput { DeltaTime = settings.pressureGraceSeconds, Depth = vitals.SafeDepth + 3f });
            float healthy = vitals.Health;
            yield return null;
            yield return null;
            Assert.That(vitals.Oxygen, Is.EqualTo(vitals.OxygenCapacity));
            Assert.That(vitals.Health, Is.EqualTo(healthy));

            SetToggle("Sınırsız oksijen", false);
            SetToggle("Basınç hasarı bağışıklığı", false);
            yield return null;
            yield return null;
            Assert.That(vitals.Oxygen, Is.LessThan(vitals.OxygenCapacity));
            Assert.That(vitals.Health, Is.LessThan(healthy));

            int deaths = 0;
            player.Died += () => deaths++;
            SetToggle("Ölümsüzlük", true);
            vitals.Tick(new VitalsInput
            {
                DeltaTime = (vitals.Health - 0.05f) / settings.pressureDamage,
                Depth = vitals.SafeDepth + 3f,
                UnlimitedOxygen = true
            });
            yield return null;
            yield return null;
            Assert.That(deaths, Is.Zero);
            Assert.That(vitals.Health, Is.EqualTo(1f));
            SetToggle("Ölümsüzlük", false);
            for (int frame = 0; frame < 8 && deaths == 0; frame++)
                yield return null;
            Assert.That(deaths, Is.EqualTo(1));

            long capacity = Tool.Stock.CapacityGrams;
            SetToggle("Sınırsız tortu kapasitesi", true);
            Assert.That(Tool.Stock.CapacityGrams, Is.EqualTo(long.MaxValue));
            SetToggle("Sınırsız tortu kapasitesi", false);
            Assert.That(Tool.Stock.CapacityGrams, Is.EqualTo(capacity));
            SetToggle("Sınırsız sprint", true);
            SetToggle("Sınırsız sprint", false);
        }

        [UnityTest]
        public IEnumerator NoclipPassesThroughWallAndSpeedReturnsToNormal()
        {
            Run("Büyük kazı alanına ışınlan");
            var origin = input.transform.position + Vector3.up * 5f;
            Move(input, origin);
            input.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            var wall = new GameObject("Developer test wall").AddComponent<BoxCollider>();
            wall.transform.position = origin + Vector3.forward * 2f;
            wall.size = new Vector3(8f, 8f, 0.3f);
            Physics.SyncTransforms();
            SetToggle("Noclip", true);
            session.SetSpeed(2f);
            Press(Key.W);
            for (int frame = 0; frame < 13; frame++)
                yield return null;
            Assert.That(input.transform.position.z, Is.GreaterThan(wall.bounds.max.z + 0.4f));
            float distance = input.transform.position.z - origin.z;
            Assert.That(distance, Is.GreaterThan(input.GetComponent<PlayerSwimController>().SwimSpeed * 0.75f));

            Press();
            yield return null;
            Move(input, origin);
            SetToggle("Noclip", false);
            session.SetSpeed(1f);
            Press(Key.W);
            for (int frame = 0; frame < 30; frame++)
                yield return null;
            Assert.That(input.transform.position.z, Is.LessThan(wall.bounds.min.z));
            Assert.That(session.Speed, Is.EqualTo(1f));
            Press();
        }

        [UnityTest]
        public IEnumerator WorldCommandsTeleportResetSpawnAndPreserveAnIsolatedSave()
        {
            Run("Tekneye ışınlan");
            var camp = UnityEngine.Object.FindObjectsByType<RefillZone>(FindObjectsSortMode.None).First(zone => zone.IsCamp);
            Assert.That(input.transform.position, Is.EqualTo(camp.RespawnPoint.position));
            const string deepHoardCommand = "Derin hazine (gömülü nokta)";
            const string drainCommand = "Ham tortu stoklarını boşalt";
            var hoard = SalvageWorld.Find().FindObject("salvage.large_dig.hoard.01");
            var hoardBurial = hoard.GetComponent<BuriedExcavationObject>();
            var site = hoardBurial.Site;
            Assert.That(hoardBurial.IsExposed, Is.False);
            Assert.That(site.TryGroundHeight(hoard.transform.position, out float groundAboveHoard), Is.True);
            Run(deepHoardCommand);
            Assert.That(input.transform.position.x, Is.EqualTo(hoard.transform.position.x));
            Assert.That(input.transform.position.z, Is.EqualTo(hoard.transform.position.z));
            Assert.That(input.transform.position.y, Is.EqualTo(groundAboveHoard + 1.4f).Within(0.001f));

            site.MarkExposed(hoard.SalvageId);
            site.RefreshPublishedWorld();
            Assert.That(hoardBurial.IsExposed, Is.True);
            Vector3 exposedPosition = hoard.transform.position + new Vector3(2f, 8f, -2f);
            hoard.transform.position = exposedPosition;
            Run(deepHoardCommand);
            Assert.That(input.transform.position, Is.EqualTo(exposedPosition + Vector3.up * 1.4f));
            Run("Büyük kazı alanına ışınlan");
            Assert.That(site.Contains(input.transform.position), Is.True);
            Assert.That(session.CanRun(Command(drainCommand)), Is.False);
            Vector3 sample = input.transform.position + new Vector3(6f, 0f, 6f);
            Assert.That(site.TryGroundHeight(sample, out float originalY), Is.True);
            sample.y = originalY;
            Assert.That(site.DigWide(sample).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(site.State.RemovedGrams, Is.Positive);

            Run("Çantaya test mineralleri ekle");
            Assert.That(Inventory.State.Bag.Total, Is.Positive);
            Assert.That(session.CanRun(Command(drainCommand)), Is.True);
            Assert.That(session.TryRun(Command(drainCommand)), Is.False);
            Assert.That(Tool.Stock.Grams, Is.Positive);
            Run(drainCommand, confirmed: true);
            Run("100 L test tortusu ekle");
            Assert.That(Tool.Stock.Grams, Is.Positive);
            Run("Tortu stoklarını doldur");
            var boat = Find<BoatSedimentProcessor>().State;
            Assert.That(boat.RawGrams, Is.EqualTo(boat.CapacityGrams));
            Assert.That(Tool.Stock.Grams, Is.EqualTo(Tool.Stock.CapacityGrams));

            Run("Kazı alanını başlangıç durumuna döndür", confirmed: true);
            Assert.That(site.State.RemovedGrams, Is.Zero);
            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.TryGroundHeight(sample, out float restoredY), Is.True);
            Assert.That(restoredY, Is.EqualTo(originalY));

            Move(input, sample + Vector3.up * 2.5f);
            input.GetComponent<FirstPersonLook>().SetView(0f, 85f);
            Physics.SyncTransforms();
            Run("Nişan alınan yere test hazinesi göm");
            var treasure = SalvageWorld.Find().Objects.Single(item => item.SalvageId.StartsWith("salvage.dev.", StringComparison.Ordinal));
            Assert.That(treasure.GetComponent<BuriedExcavationObject>().IsExposed, Is.False);
            Assert.That(Vector3.Distance(treasure.transform.position, sample), Is.LessThan(2f));
            SaveNow();
            yield return LoadOcean();
            Assert.That(Save.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Find<BoatSedimentProcessor>().State.RawGrams, Is.Positive);
            Assert.That(Tool.Stock.Grams, Is.Zero, "Resetting the excavation patch clears the region's carried sediment.");
            Assert.That(session.CanRun(Command(drainCommand)), Is.True, "Boat sediment alone can be drained.");
            Assert.That(session.TryRun(Command(drainCommand)), Is.False);
            Assert.That(Find<BoatSedimentProcessor>().State.RawGrams, Is.Positive);
            Run(drainCommand, confirmed: true);
            Assert.That(Tool.Stock.Grams, Is.Zero);
            Assert.That(Find<BoatSedimentProcessor>().State.RawGrams, Is.Zero);
            Assert.That(session.CanRun(Command(drainCommand)), Is.False);
            SaveNow();

            Run("Eğitim alanına git");
            for (int frame = 0; frame < 240 && SceneManager.GetActiveScene().name != EquipmentPlayground.SceneName; frame++)
                yield return null;
            yield return null;
            Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo(EquipmentPlayground.SceneName));
            Assert.That(Save.ResolvedSaveRoot, Is.EqualTo(root));
            Assert.That(Save.WorldId, Is.EqualTo(EquipmentPlayground.WorldId));

            input = Find<PlayerInputReader>();
            session = new DevSession(input);
            var shovelStation = UnityEngine.Object.FindObjectsByType<EquipmentPracticeStation>(FindObjectsSortMode.None)
                .Single(station => station.Slot == 0);
            Vector3 spawnPoint = shovelStation.Position + new Vector3(0.6f, 2.5f, 0.6f);
            Move(input, spawnPoint);
            input.GetComponent<FirstPersonLook>().SetView(0f, 85f);
            Physics.SyncTransforms();
            Run("Nişan alınan yere test hazinesi göm");
            var practiceTreasure = SalvageWorld.Find().Objects.Single(item => item.SalvageId.StartsWith("salvage.dev.", StringComparison.Ordinal));
            Assert.That(practiceTreasure.GetComponent<BuriedExcavationObject>().Site, Is.SameAs(shovelStation.Patch));
            Run("Kazı alanını başlangıç durumuna döndür", confirmed: true);
            Assert.That(shovelStation.ResetCount, Is.EqualTo(1));
            Assert.That(practiceTreasure.gameObject.activeSelf, Is.False);
            yield return null;
            Assert.That(practiceTreasure == null, Is.True);
        }

        [UnityTest]
        public IEnumerator F10AndEscapeUseTheExistingMenuGate()
        {
            Assert.That(input.TryOpenMenu(PlayerMenu.Inventory), Is.True);
            Press(Key.F10);
            yield return null;
            yield return null;
            Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Inventory));
            input.CloseMenu(PlayerMenu.Inventory);
            Press();
            yield return null;
            Press(Key.F10, Key.W);
            yield return null;
            yield return null;
            Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Developer));
            Assert.That(input.GetComponent<PlayerSwimController>().enabled, Is.False);
            if (!Application.isBatchMode)
                Assert.That(Cursor.lockState, Is.EqualTo(CursorLockMode.None));

            Press(Key.Escape);
            yield return null;
            yield return null;
            Assert.That(input.HasMenu, Is.False);
            Assert.That(input.GetComponent<PlayerSwimController>().enabled, Is.True);
            Press();
            yield return null;
            Press(Key.F10);
            yield return null;
            yield return null;
            Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Developer));
            Press();
            yield return null;
            Press(Key.F10);
            yield return null;
            yield return null;
            Assert.That(input.HasMenu, Is.False);
        }

        [UnityTest]
        public IEnumerator ResetDeletesOnlyTheConfirmedWorldAndReloads()
        {
            Run("+1.000");
            SaveNow();
            Run("+10.000");
            SaveNow();
            string main = MainFile;
            string worldDirectory = Path.GetDirectoryName(main);
            string backup = Path.Combine(worldDirectory, SaveFileStore.BackupFile);
            Assert.That(SaveData.ParseJson(File.ReadAllText(main)).economy.balance, Is.EqualTo(11_000));
            Assert.That(SaveData.ParseJson(File.ReadAllText(backup)).economy.balance, Is.EqualTo(1_000));
            string sibling = Path.Combine(root, EquipmentPlayground.WorldId, "preserve.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(sibling));
            File.WriteAllText(sibling, "keep");
            Assert.That(session.TryRun(Command("Test kaydını sıfırla")), Is.False);
            Assert.That(File.Exists(main), Is.True);

            SaveManager originalSave = Save;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                // Hold the world directory itself without delete sharing so the rename fails.
                const uint listDirectory = 1;
                const uint backupSemantics = 0x02000000;
                using var heldDirectory = CreateFileW(worldDirectory, listDirectory, FileShare.ReadWrite, IntPtr.Zero,
                    FileMode.Open, backupSemantics, IntPtr.Zero);
                Assert.That(heldDirectory.IsInvalid, Is.False, $"Could not lock test directory (Win32 {Marshal.GetLastWin32Error()}).");
                Assert.That(session.TryRun(Command("Test kaydını sıfırla"), confirmed: true), Is.False);
                Assert.That(originalSave.CanUseDeveloperMode, Is.True);
                Assert.That(session.ReloadOperation, Is.Null);
                Assert.That(SaveData.ParseJson(File.ReadAllText(main)).economy.balance, Is.EqualTo(11_000));
                Assert.That(Directory.GetDirectories(root, "reset-*"), Is.Empty);
            }
            Inventory.RequestSave();
            bool started = session.TryRun(Command("Test kaydını sıfırla"), confirmed: true);
            Assert.That(started, Is.True, session.Message);
            Assert.That(originalSave.CanUseDeveloperMode, Is.False);
            originalSave.SaveOnExit();
            Assert.That(Directory.Exists(worldDirectory), Is.False, "The old writer must not recreate the moved world.");
            Assert.That(Directory.GetDirectories(root, "reset-*"), Has.Length.EqualTo(1));
            AsyncOperation reload = session.ReloadOperation;
            Assert.That(reload, Is.Not.Null, "Reset must start an asynchronous scene load.");
            float deadline = Time.realtimeSinceStartup + 15f;
            while (!reload.isDone && Time.realtimeSinceStartup < deadline)
                yield return null;
            Assert.That(reload.isDone, Is.True, "The scene reload did not complete.");
            yield return null;
            Assert.That(originalSave == null, Is.True, "The old scene's SaveManager was not unloaded.");
            Assert.That(Directory.GetDirectories(root, "reset-*"), Is.Empty, "The retired directory should be cleaned after the load.");
            Assert.That(SceneManager.GetActiveScene().path, Is.EqualTo(Ocean));
            Assert.That(Save.LoadResult, Is.EqualTo(SaveLoadResult.Missing));
            Assert.That(SalvageWorld.Find().Economy.Balance, Is.Zero);
            // Spawning in the boat's refill zone can already have saved the new world.
            Assert.That(Save.SaveDeveloperWorld(), Is.True);
            Assert.That(SaveData.ParseJson(File.ReadAllText(main)).economy.balance, Is.Zero);
            if (File.Exists(backup))
                Assert.That(SaveData.ParseJson(File.ReadAllText(backup)).economy.balance, Is.Zero);
            Assert.That(File.ReadAllText(sibling), Is.EqualTo("keep"));
        }

        [UnityTest]
        public IEnumerator ResetRollsBackWhenSceneReloadReturnsNullOrThrows()
        {
            Run("+1.000");
            SaveNow();
            Run("+10.000");
            SaveNow();
            string main = MainFile;
            string worldDirectory = Path.GetDirectoryName(main);
            string backup = Path.Combine(worldDirectory, SaveFileStore.BackupFile);
            byte[] originalMain = File.ReadAllBytes(main);
            byte[] originalBackup = File.ReadAllBytes(backup);
            SaveManager originalSave = Save;
            bool throwOnReload = false;
            bool worldMovedBeforeReload = false;
            session = new DevSession(input, reloadScene: () =>
            {
                worldMovedBeforeReload = !Directory.Exists(worldDirectory) &&
                    Directory.GetDirectories(root, "reset-*").Length == 1 && !originalSave.CanUseDeveloperMode;
                if (throwOnReload)
                    throw new InvalidOperationException("forced reload start failure");
                return null;
            });
            Assert.That(Find<DeveloperMode>().TryOpen(), Is.True);
            Run("+100.000");
            DevCommand reset = Command("Test kaydını sıfırla");
            foreach (bool throws in new[] { false, true })
            {
                throwOnReload = throws;
                worldMovedBeforeReload = false;
                LogAssert.Expect(LogType.Warning, throws
                    ? "Developer save reset failed to start the scene reload: forced reload start failure"
                    : "Developer save reset failed: scene reload did not start.");
                Assert.That(session.TryRun(reset, confirmed: true), Is.False);
                Assert.That(worldMovedBeforeReload, Is.True);
                Assert.That(session.Message, Is.EqualTo("Test kaydı sıfırlanamadı"));
                Assert.That(session.ReloadOperation, Is.Null);
                Assert.That(originalSave.CanUseDeveloperMode, Is.True);
                Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Developer));
                Assert.That(session.CanRun(reset), Is.True);
                Assert.That(File.ReadAllBytes(main), Is.EqualTo(originalMain));
                Assert.That(File.ReadAllBytes(backup), Is.EqualTo(originalBackup));
                Assert.That(Directory.GetDirectories(root, "reset-*"), Is.Empty);
            }

            yield return null;
            yield return null;
            Assert.That(Save, Is.SameAs(originalSave));
            Assert.That(SaveData.ParseJson(File.ReadAllText(main)).economy.balance, Is.EqualTo(111_000),
                "The restored writer should flush the pending save in LateUpdate.");
        }

        [UnityTest]
        public IEnumerator LargeDigCenterTeleportLandsAboveSandAndFacesForward()
        {
            var site = UnityEngine.Object.FindObjectsByType<ExcavationSite>().Single(patch => patch.IsLargeDig);
            var look = input.GetComponent<FirstPersonLook>();
            look.SetView(95f, 15f);
            Assert.That(site.Contains(input.transform.position), Is.False);

            DevCommand teleport = Command("Büyük kazı alanı ortasına ışınlan");
            Assert.That(teleport.Category, Is.EqualTo(DevTab.World));
            Assert.That(teleport.AutomationId, Is.EqualTo("world.teleport.largeDigCenter"));
            Assert.That(session.CanRun(teleport), Is.True);
            Assert.That(session.TryRun(teleport), Is.True, session.Message);

            Vector3 destination = input.transform.position;
            Assert.That(site.Contains(destination), Is.True);
            Assert.That(site.TryGroundHeight(destination, out float ground), Is.True);
            Assert.That(destination.y - ground, Is.EqualTo(2f).Within(0.01f));
            Assert.That(Vector3.Angle(input.transform.forward, Vector3.forward), Is.LessThan(0.1f));
            yield return null;
        }

        [UnityTest]
        public IEnumerator HoardTeleportButtonRequiresAnActiveUnrecoveredTarget()
        {
            var world = SalvageWorld.Find();
            var hoard = world.FindObject("salvage.large_dig.hoard.01");
            DevCommand teleport = Command("Derin hazine (gömülü nokta)");
            Assert.That(session.CanRun(teleport), Is.True);
            Vector3 before = input.transform.position;
            hoard.gameObject.SetActive(false);
            Assert.That(session.CanRun(teleport), Is.False);
            Assert.That(session.TryRun(teleport), Is.False);
            hoard.gameObject.SetActive(true);
            world.Authority.MarkGone(hoard.SalvageId, SalvageStatus.Delivered);
            Assert.That(hoard.gameObject.activeInHierarchy, Is.True, "The delivery is recorded before LateUpdate hides the target.");
            Assert.That(session.CanRun(teleport), Is.False);
            Assert.That(session.TryRun(teleport), Is.False);
            Assert.That(input.transform.position, Is.EqualTo(before));
            yield return null;
        }

        [UnityTest]
        public IEnumerator StartupCommandsRunInOrderAgainstAReadOnlyIsolatedWorld()
        {
            Run("+1.000");
            SaveNow();
            string main = MainFile;
            byte[] original = File.ReadAllBytes(main);
            string[] files = Directory.GetFiles(Path.GetDirectoryName(main));

            SaveManager.ConfigureDeveloperAutomation(true);
            try
            {
                yield return LoadOcean();
                var startup = new DevSession(input, automation: true);
                Assert.That(startup.CanStartAutomation, Is.True);
                Assert.That(Save.CanUseDeveloperMode, Is.False);
                Assert.That(startup.Balance, Is.EqualTo(1_000));
                Assert.That(startup.RunAutomation("creatures.snail.level.3").Success, Is.False);
                Assert.That(startup.RunAutomation("money.add.100000").Success, Is.True);
                Assert.That(startup.RunAutomation("creatures.snail.unlock").Success, Is.True);
                Assert.That(startup.RunAutomation("creatures.snail.level.3").Success, Is.True);
                Assert.That(startup.RunAutomation("world.teleport.largeDig").Success, Is.True);
                const string hoardCommand = "world.teleport.deepHoard";
                var world = SalvageWorld.Find();
                var hoard = world.FindObject("salvage.large_dig.hoard.01");
                Assert.That(startup.RunAutomation(hoardCommand).Success, Is.True);
                Vector3 before = input.transform.position;
                hoard.gameObject.SetActive(false);
                DevResult inactive = startup.RunAutomation(hoardCommand);
                Assert.That(inactive.Success, Is.False);
                Assert.That(inactive.Message, Is.EqualTo("Derin hazine bu sahnede etkin değil"));
                hoard.gameObject.SetActive(true);
                world.Authority.MarkGone(hoard.SalvageId, SalvageStatus.Delivered);
                DevResult delivered = startup.RunAutomation(hoardCommand);
                Assert.That(delivered.Success, Is.False);
                Assert.That(delivered.Message, Is.EqualTo("Derin hazine zaten teslim edildi"));
                Assert.That(input.transform.position, Is.EqualTo(before));
                Assert.That(startup.RunAutomation("money.add.1000").Success, Is.True);
                Assert.That(startup.RunAutomation("missing.command").Message, Is.EqualTo("unknown command"));
                Assert.That(startup.Balance, Is.EqualTo(102_000));
                Assert.That(SalvageWorld.Find().Economy.Level("creature.snail"), Is.EqualTo(3));
                const string ride = "creatures.snail.ride.";
                Assert.That(startup.RunAutomation(ride + "mount").Success, Is.False);
                Assert.That(startup.RunAutomation(ride + "autoDrive").Success, Is.False);
                Assert.That(startup.RunAutomation(ride + "demo").Success, Is.False);
                Assert.That(startup.RunAutomation("world.teleport.largeDig").Success, Is.True);
                Assert.That(startup.RunAutomation(ride + "spawn").Success, Is.True, startup.Message);
                Assert.That(startup.RunAutomation(ride + "mount").Success, Is.True, startup.Message);
                Assert.That(startup.RunAutomation(ride + "autoDrive").Success, Is.True, startup.Message);
                Assert.That(startup.RunAutomation(ride + "demo").Success, Is.True, startup.Message);
                Assert.That(startup.RunAutomation(ride + "dismount").Success, Is.True, startup.Message);
                Assert.That(Save.SaveDeveloperWorld(), Is.False);
                bool resetStarted = false;
                Assert.That(Save.ResetDeveloperWorld(() =>
                {
                    resetStarted = true;
                    return null;
                }), Is.Null);
                Assert.That(resetStarted, Is.False);
                Save.SaveOnExit();
                yield return null;
                Assert.That(File.ReadAllBytes(main), Is.EqualTo(original));
                Assert.That(Directory.GetFiles(Path.GetDirectoryName(main)), Is.EquivalentTo(files));
            }
            finally
            {
                SaveManager.ConfigureDeveloperAutomation(false);
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string path, uint access, FileShare share, IntPtr security,
            FileMode disposition, uint flags, IntPtr template);

        [UnityTest]
        public IEnumerator DefaultRootDisablesAllCommandsAndLeavesItsFilesUntouched()
        {
            SaveManager.TestSaveRoot = string.Empty;
            yield return LoadOcean();
            string fakeDefault = Path.Combine(root, "FakeLocalLow", "saves");
            string world = Path.Combine(fakeDefault, Save.WorldId);
            Directory.CreateDirectory(world);
            string sentinel = Path.Combine(world, SaveFileStore.MainFile);
            File.WriteAllText(sentinel, "existing save");

            // Exercise the normal initializer with a stand-in for LocalLow, never the user's actual directory.
            typeof(SaveManager).GetMethod("Initialize", BindingFlags.NonPublic | BindingFlags.Instance)
                .Invoke(Save, new object[] { Array.Empty<string>(), fakeDefault, null });
            session = new DevSession(input);
            Assert.That(Save.ResolvedSaveRoot, Is.EqualTo(fakeDefault));
            Assert.That(Save.IsIsolatedSaveRoot, Is.False);
            Assert.That(Find<DeveloperMode>().TryOpen(), Is.True);
            foreach (var command in session.Commands)
                Assert.That(session.TryRun(command, true), Is.False, command.Label);
            foreach (var toggle in session.Toggles)
                Assert.That(session.TrySet(toggle, true), Is.False, toggle.Label);
            Assert.That(Save.RequestManualSave(), Is.False);
            Save.SaveOnExit();
            yield return null;
            Assert.That(Directory.GetFiles(world), Is.EqualTo(new[] { sentinel }));
            Assert.That(File.ReadAllText(sentinel), Is.EqualTo("existing save"));
        }

        private IEnumerator LoadOcean()
        {
            EditorSceneManager.LoadSceneInPlayMode(Ocean, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            input = Find<PlayerInputReader>();
            session = new DevSession(input);
        }

        private static T Find<T>() where T : Component =>
            UnityEngine.Object.FindObjectsByType<T>(FindObjectsSortMode.None).Single();

        private DevCommand Command(string label, string group = null) =>
            session.Commands.Single(command => command.Label == label && command.Group == group);

        private void Run(string label, bool confirmed = false, string group = null) =>
            Assert.That(session.TryRun(Command(label, group), confirmed), Is.True, label);

        private void SetToggle(string label, bool value)
        {
            var toggle = session.Toggles.Single(item => item.Label.StartsWith(label, StringComparison.Ordinal));
            Assert.That(session.TrySet(toggle, value), Is.True, label);
            Assert.That(toggle.Read(), Is.EqualTo(value), label);
        }

        private void SaveNow()
        {
            Run("Şimdi kaydet");
            Assert.That(session.Message, Is.EqualTo("Kaydedildi"));
            Assert.That(File.Exists(MainFile), Is.True);
        }

        private void Press(params Key[] keys) => InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));

        private static void Move(PlayerInputReader reader, Vector3 point)
        {
            var capsule = reader.GetComponent<CharacterController>();
            capsule.enabled = false;
            reader.transform.position = point;
            capsule.enabled = true;
            Physics.SyncTransforms();
        }
    }
}
