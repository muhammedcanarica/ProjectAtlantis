#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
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
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public sealed class ExcavationPlayModeTests
    {
        private const string ScenePath = "Assets/Atlantis/Scenes/Test_Excavation.unity";
        private const string WorldId = "world.test_excavation.a";
        private const string ActionsPath = "Assets/Atlantis/Player/Input/AtlantisControls.inputactions";
        private const string HardLayerCoverId = "rock.excavation.hard-layer";
        private const string HardLayerArtifactId = "salvage.excavation.hard";
        private readonly PlayModeInputSettings inputSettings = new();

        private Scene scene;
        private DigProfileChoice previousProfile;
        private string saveRoot;
        private float previousCaptureDeltaTime;
        private CursorLockMode previousCursorLock;
        private bool previousCursorVisibility;
        private ReadOnlyArray<InputDevice>? previousDevices;
        private InputActionAsset actions;
        private Keyboard keyboard;
        private Mouse mouse;
        private ExcavationTestGamepad gamepad;

        private ExcavationSite site;
        private ExcavationTool tool;
        private PlayerInputReader input;
        private PlayerInteractor interactor;
        private CharacterController controller;
        private Transform view;
        private BuriedExcavationObject buried;
        private SalvageObject chest;
        private SalvageCarrier carrier;

        private bool previousLegacySystems;

        [UnitySetUp]
        public IEnumerator SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousProfile = DigProfileArgument.Selected;
            previousCaptureDeltaTime = Time.captureDeltaTime;
            previousCursorLock = Cursor.lockState;
            previousCursorVisibility = Cursor.visible;
            Time.captureDeltaTime = 1f / 60f;

            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath), Is.Not.Null,
                "Run Atlantis/Build Test_Excavation Scene in Edit Mode before running these tests.");
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(ActionsPath);
            Assert.That(actions, Is.Not.Null);
            previousDevices = null;
            if (actions.devices.HasValue)
                previousDevices = actions.devices.Value.ToArray();
            inputSettings.Apply();
            keyboard = inputSettings.AddDevice<Keyboard>();
            mouse = inputSettings.AddDevice<Mouse>();
            InputSystem.RegisterLayout<ExcavationTestGamepad>();
            gamepad = inputSettings.AddDevice<ExcavationTestGamepad>();
            actions.devices = new InputDevice[] { keyboard, mouse, gamepad };

            SaveManager.TestSaveRoot = string.Empty;
            DigProfileArgument.Select(DigProfileChoice.A);
            yield return LoadScene();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            try
            {
                if (scene.IsValid() && scene.isLoaded)
                {
                    Scene empty = SceneManager.CreateScene("Excavation test cleanup");
                    SceneManager.SetActiveScene(empty);
                    yield return SceneManager.UnloadSceneAsync(scene);
                }
            }
            finally
            {
                if (actions != null)
                    actions.devices = previousDevices;
                if (keyboard != null && keyboard.added)
                    InputSystem.RemoveDevice(keyboard);
                if (mouse != null && mouse.added)
                    InputSystem.RemoveDevice(mouse);
                if (gamepad != null && gamepad.added)
                    InputSystem.RemoveDevice(gamepad);
                InputSystem.RemoveLayout(nameof(ExcavationTestGamepad));
                inputSettings.Restore();
                Time.timeScale = 1f;
                Time.captureDeltaTime = previousCaptureDeltaTime;
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisibility;
                SaveManager.TestSaveRoot = null;
                DigProfileArgument.Select(previousProfile);
                if (saveRoot != null && Directory.Exists(saveRoot))
                    Directory.Delete(saveRoot, recursive: true);
                saveRoot = null;
            }
        }

        private IEnumerator LoadScene()
        {
            scene = EditorSceneManager.LoadSceneInPlayMode(ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            Assert.That(scene.isLoaded, Is.True);
            tool = Find<ExcavationTool>();
            // Exercise the legacy profile fixtures with the full tool set used in the equipment playground.
            typeof(ExcavationTool).GetMethod("ConfigureAvailableTools", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(tool, new object[] { true });
            site = Find<ExcavationSite>();
            Assert.That(site.Profile, Is.Not.Null, "Regenerate the scene with Atlantis/Build Test_Excavation Scene.");
            input = tool.GetComponent<PlayerInputReader>();
            interactor = tool.GetComponent<PlayerInteractor>();
            controller = tool.GetComponent<CharacterController>();
            view = tool.GetComponentInChildren<Camera>().transform;
            tool.GetComponent<PlayerSwimController>().enabled = false;
            tool.GetComponent<FirstPersonLook>().enabled = false;
            tool.GetComponent<PlayerVitals>().FreezeVitals = true;
            carrier = tool.GetComponent<SalvageCarrier>();
            buried = BuriedItems().Single(item => item.GetComponent<SalvageObject>().SalvageId == "salvage.excavation.chest");
            chest = buried.GetComponent<SalvageObject>();
            yield return null;
        }

        [Test]
        public void ProfileArgumentDefaultsToCAndRejectsInvalidInput()
        {
            string flag = DigProfileArgument.Argument;
            Assert.That(DigProfileArgument.TryParse(Array.Empty<string>(), out DigProfileChoice choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.C));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "A" }, out choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.A));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "B" }, out choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.B));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "C" }, out choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.C));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "invalid" }, out _), Is.False);
            Assert.That(DigProfileArgument.TryParse(new[] { flag }, out _), Is.False);
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "B", flag, "A" }, out _), Is.False);
        }

        [UnityTest]
        public IEnumerator PauseProfileSwitchReloadsDifferentWorldAndRestoresOriginalOnReturn()
        {
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-excavation-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            yield return LoadScene();
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo(WorldId));
            Assert.That(site.State.GridVersion, Is.EqualTo(2));
            Vector3 point = At(8.375f, 8.375f);
            Assert.That(site.Dig(point, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            float dugHeight = HeightAt(point);
            long dugGrams = site.Stock.Grams;

            yield return SwitchProfile(input);
            ExcavationSite arcade = Find<ExcavationSite>();
            Assert.That(arcade.ProfileChoice, Is.EqualTo(DigProfileChoice.B));
            Assert.That(arcade.State.GridVersion, Is.EqualTo(2));
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo("world.test_excavation.b"));
            Assert.That(arcade.Stock.Grams, Is.Zero);
            Assert.That(arcade.TryGroundHeight(point, out float cleanHeight), Is.True);
            Assert.That(cleanHeight, Is.GreaterThan(dugHeight));

            yield return SwitchProfile(Find<ExcavationTool>().GetComponent<PlayerInputReader>());
            ExcavationSite simpleArcade = Find<ExcavationSite>();
            Assert.That(simpleArcade.ProfileChoice, Is.EqualTo(DigProfileChoice.C));
            Assert.That(simpleArcade.State.GridVersion, Is.EqualTo(3));
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo("world.test_excavation.c"));
            Assert.That(simpleArcade.Stock.Grams, Is.Zero);
            Assert.That(simpleArcade.Dig(point, Find<ExcavationTool>().Shovel).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(simpleArcade.TryGroundHeight(point, out float arcadeHeight), Is.True);
            long arcadeGrams = simpleArcade.Stock.Grams;

            yield return SwitchProfile(Find<ExcavationTool>().GetComponent<PlayerInputReader>());
            Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo(WorldId));
            ExcavationSite balanced = Find<ExcavationSite>();
            Assert.That(balanced.Stock.Grams, Is.EqualTo(dugGrams));
            Assert.That(balanced.TryGroundHeight(point, out float restoredHeight), Is.True);
            Assert.That(restoredHeight, Is.EqualTo(dugHeight));
            Assert.That(File.Exists(Path.Combine(saveRoot, "world.test_excavation.b", SaveFileStore.MainFile)), Is.True);
            Assert.That(File.Exists(Path.Combine(saveRoot, "world.test_excavation.c", SaveFileStore.MainFile)), Is.True);
            Assert.That(File.Exists(Path.Combine(saveRoot, DigProfileArgument.LegacyWorldId, SaveFileStore.MainFile)), Is.False);

            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(site.State.Locked, Is.False);
            Assert.That(site.Stock.Grams, Is.EqualTo(arcadeGrams));
            Assert.That(HeightAt(point), Is.EqualTo(arcadeHeight));
            Assert.That(RayHeight(point, out _), Is.EqualTo(arcadeHeight).Within(0.001f));
            Assert.That(site.IsSandSettling, Is.False, "Loading a C v3 save publishes it immediately.");
        }

        [UnityTest]
        public IEnumerator OlderArcadeLayoutStaysPendingAndKeepsItsSedimentInSchemaFour()
        {
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-excavation-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();

            Vector3 point = At(8.375f, 8.375f);
            float cleanHeight = HeightAt(point);
            // Use the old scoop on the shared soft layout, with no v3 hard-tile cuts in the fixture.
            var oldScoop = new DigBrush(8.375f, 8.375f, 0.225f, 0.18f, mask: DigMask.Scoop);
            Assert.That(site.State.Dig(site.State.NextCommandId, oldScoop, site.Stock).Result, Is.EqualTo(DigResult.Dug));
            SaveManager manager = Find<SaveManager>();
            manager.SaveOnExit();
            string path = Path.Combine(saveRoot, manager.WorldId, SaveFileStore.MainFile);
            SaveData pending = SaveData.ParseJson(File.ReadAllText(path));
            pending.excavationRegions.Single().gridVersion = 2;
            long carried = pending.playerStates[0].sediment.carriedGrams;
            Assert.That(carried, Is.Positive);
            File.WriteAllText(path, JsonUtility.ToJson(pending));

            LogAssert.Expect(LogType.Warning, "Excavation save belongs to another region layout; it is kept and digging is locked.");
            yield return LoadScene();
            manager = Find<SaveManager>();
            Assert.That(manager.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(site.State.GridVersion, Is.EqualTo(3));
            Assert.That(site.State.Locked, Is.True);
            Assert.That(HeightAt(point), Is.EqualTo(cleanHeight));
            Assert.That(RayHeight(point, out _), Is.EqualTo(cleanHeight).Within(0.001f));
            Assert.That(site.Stock.Grams, Is.EqualTo(carried));
            Assert.That(site.Dig(point, tool.Shovel).Result, Is.EqualTo(DigResult.Locked));
            manager.SaveOnExit();
            SaveData rewrote = SaveData.ParseJson(File.ReadAllText(path));
            Assert.That(JsonUtility.ToJson(rewrote.excavationRegions.Single()),
                Is.EqualTo(JsonUtility.ToJson(pending.excavationRegions.Single())));
        }

        [UnityTest]
        public IEnumerator UnsavedProfileSwitchRequiresSecondPressInTheSamePause()
        {
            Vector3 point = At(8.375f, 8.375f);
            Assert.That(site.Dig(point, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            long grams = site.Stock.Grams;

            for (int pause = 0; pause < 2; pause++)
            {
                Assert.That(input.TryOpenMenu(PlayerMenu.Pause, input.PauseOptionCount, input.SelectPauseOption), Is.True);
                input.SelectPauseOption(PlayerInputReader.ProfilePauseOption);
                yield return null;
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(scene));
                Assert.That(site.Stock.Grams, Is.EqualTo(grams));
                Assert.That(input.ProfileSwitchSaveWarning, Is.Not.Empty);
                Assert.That(input.AwaitingProfileSwitchConfirmation, Is.True);
                if (pause == 0)
                {
                    input.CloseMenu(PlayerMenu.Pause);
                    Assert.That(input.AwaitingProfileSwitchConfirmation, Is.False);
                }
            }

            Scene previous = scene;
            input.SelectPauseOption(PlayerInputReader.ProfilePauseOption);
            for (int frame = 0; frame < 120 && SceneManager.GetActiveScene() == previous; frame++)
                yield return null;
            scene = SceneManager.GetActiveScene();
            Assert.That(scene, Is.Not.EqualTo(previous));
            yield return null;
            Assert.That(Find<ExcavationSite>().ProfileChoice, Is.EqualTo(DigProfileChoice.B));
            Assert.That(Find<ExcavationSite>().Stock.Grams, Is.Zero);
        }

        [UnityTest]
        public IEnumerator AuthoredCoinAndChestMeetFirstExposureWindowsForBothToolsAndProfiles()
        {
            foreach (DigProfileChoice profile in new[] { DigProfileChoice.A, DigProfileChoice.B })
            foreach (ExcavationToolMode mode in new[] { ExcavationToolMode.Press, ExcavationToolMode.Hold })
            {
                DigProfileArgument.Select(profile);
                yield return LoadScene();
                Assert.That(site.ProfileChoice, Is.EqualTo(profile));
                Physics.SyncTransforms();
                AssertFirstExposure(ExcavationLoot.Coin, 10, 20, mode);
                AssertFirstExposure(ExcavationLoot.Chest, 30, 60, mode);
            }
        }

        [UnityTest]
        public IEnumerator ArcadeHoldsUncoverStarterLootWithShovelVacuumAndJet()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            foreach (var kind in new[] { ExcavationToolKind.Shovel, ExcavationToolKind.Vacuum, ExcavationToolKind.Jet })
            {
                yield return SelectTool(kind);
                Vector3 point = site.transform.position + ExcavationTool.ProbeOffset(kind, arcade: true);
                string id = $"salvage.excavation.arcade.{kind.ToString().ToLowerInvariant()}";
                var item = BuriedItems().Single(candidate => candidate.GetComponent<SalvageObject>().SalvageId == id);
                Quaternion rotation = item.transform.rotation;
                Assert.That(item.IsExposed, Is.False);
                AimAtGround(point);
                long before = site.State.LastCommandId;
                TriggerDown(true);
                // The vacuum coin is 220 mm deep, about 34 s at the new 6.4 mm/s centre rate.
                float timeout = kind == ExcavationToolKind.Vacuum ? 42f : 8f;
                yield return WaitFor(() => item.IsExposed, $"{kind} did not uncover its starter loot.", timeout);
                Assert.That(HeightAt(point), Is.LessThan(point.y));
                Assert.That(site.State.LastCommandId, Is.GreaterThanOrEqualTo(before + 2));
                if (kind == ExcavationToolKind.Jet)
                {
                    Assert.That(point.y - HeightAt(point), Is.EqualTo(0.04f).Within(0.001f));
                    Assert.That(item.transform.rotation, Is.EqualTo(rotation));
                    Assert.That(Find<SalvageWorld>().Authority.Get(id).Status, Is.EqualTo(SalvageStatus.InWorld));
                }
                TriggerDown(false);
                yield return null;
                Assert.That(tool.IsContinuousRunning, Is.False);
            }
            Assert.That(site.Stock.DepositedGrams, Is.Zero);
        }

        [UnityTest]
        public IEnumerator ArcadeDrillShowsCracksResetsOnReleaseAndBreaksBeforeExposingLoot()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            yield return SelectTool(ExcavationToolKind.Drill);
            Vector3 point = site.transform.position + ExcavationTool.ProbeOffset(ExcavationToolKind.Drill, arcade: true);
            var item = BuriedItems().Single(candidate =>
                candidate.GetComponent<SalvageObject>().SalvageId == "salvage.excavation.arcade.drill");
            Quaternion rotation = item.transform.rotation;
            AimAtGround(point);
            TriggerDown(true);
            yield return WaitFor(() => site.VisibleDrillStage == 1, "The first crack did not appear.");
            var crack = site.GetComponentInChildren<LineRenderer>();
            Assert.That(crack.enabled, Is.True);
            int firstCrackPoints = crack.positionCount;
            Assert.That(HeightAt(point), Is.EqualTo(point.y).Within(0.001f));
            Assert.That(item.IsExposed, Is.False);
            yield return WaitFor(() => site.VisibleDrillStage == 2, "The second crack did not appear.");
            Assert.That(crack.positionCount, Is.GreaterThan(firstCrackPoints));
            TriggerDown(false);
            yield return null;
            Assert.That(crack.enabled, Is.False);
            Assert.That(site.VisibleDrillStage, Is.Zero);
            long commandAfterRelease = site.State.LastCommandId;
            yield return new WaitForSeconds(0.5f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(commandAfterRelease));
            Assert.That(site.State.DispersedGrams, Is.Zero);

            TriggerDown(true);
            yield return WaitFor(() => site.VisibleDrillStage == 1, "A new hold must start the tile stroke over.");
            yield return WaitFor(() => item.IsExposed, "The broken tile must expose the artifact.");
            Assert.That(crack.enabled, Is.False);
            Assert.That(point.y - HeightAt(point), Is.EqualTo(0.3f).Within(0.001f));
            Assert.That(site.State.DispersedGrams, Is.EqualTo(75_000));
            Assert.That(site.IsSandSettling, Is.False, "Hard tiles drop immediately.");
            yield return WaitFor(() => tool.Target == ExcavationTarget.Protected, "The exposed artifact must be protected.");
            Assert.That(item.transform.rotation, Is.EqualTo(rotation));
            Assert.That(Find<SalvageWorld>().Authority.Get("salvage.excavation.arcade.drill").Status,
                Is.EqualTo(SalvageStatus.InWorld));
            TriggerDown(false);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArcadeHardBandEndsBetweenWholeTiles()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            yield return SelectTool(ExcavationToolKind.Drill);
            Vector3 outside = At(29.25f, 4.25f);
            Assert.That(site.Dig(outside, tool.ActiveTool).Result, Is.EqualTo(DigResult.NothingToDig));
            Assert.That(site.State.DrillStage, Is.Zero);
            Assert.That(site.State.LastCommandId, Is.Zero);

            Vector3 inside = At(28.75f, 4.25f);
            for (int i = 1; i < tool.ActiveTool.ArcadeTicksPerStage * 3; i++)
                Assert.That(site.Dig(inside, tool.ActiveTool).Result, Is.EqualTo(DigResult.Drilling));
            DigOutcome broken = site.Dig(inside, tool.ActiveTool);
            Assert.That(broken.ChangedSamples, Is.EqualTo(16));
            Assert.That(broken.VolumeLitres, Is.EqualTo(75d));
            Assert.That(HeightAt(outside), Is.EqualTo(outside.y).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ArcadeDrillRestartsWhenReleaseAndPressArriveInTheSameFrame()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            yield return SelectTool(ExcavationToolKind.Drill);
            Vector3 point = site.transform.position + ExcavationTool.ProbeOffset(ExcavationToolKind.Drill, arcade: true);
            AimAtGround(point);
            TriggerDown(true);
            yield return WaitFor(() => site.VisibleDrillStage == 2, "The second crack did not appear.");

            TriggerDown(false);
            TriggerDown(true);
            yield return null;
            Assert.That(input.IsUseToolHeld, Is.True);
            Assert.That(site.VisibleDrillStage, Is.Zero);
            yield return WaitFor(() => site.VisibleDrillStage == 1, "The re-press must start a fresh drill stroke.");
            Assert.That(HeightAt(point), Is.EqualTo(point.y).Within(0.001f));
            TriggerDown(false);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SyntheticInputSyncPreservesHeldKeyboardAndTrigger()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            TriggerDown(true);
            yield return null;
            Assert.That(keyboard.wKey.isPressed && gamepad.rightTrigger.isPressed, Is.True);

            Assert.That(InputSystem.TrySyncDevice(keyboard), Is.True);
            Assert.That(InputSystem.TrySyncDevice(gamepad), Is.True);
            yield return null;
            Assert.That(keyboard.wKey.isPressed && gamepad.rightTrigger.isPressed, Is.True);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            TriggerDown(false);
            yield return null;
        }

        [UnityTest]
        public IEnumerator ArcadeRockKeepsItsHitsAndOnlyShowsCracksDuringContact()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            yield return SelectTool(ExcavationToolKind.Drill);
            ExcavationRock cover = HardLayerCover();
            Bounds bounds = cover.GetComponent<Collider>().bounds;
            AimAtGround(new Vector3(bounds.center.x, bounds.max.y, bounds.center.z));
            TriggerDown(true);
            yield return WaitFor(() => site.VisibleDrillStage == 1, "The first rock crack did not appear.");
            int hits = site.State.HitsOnRock(cover.Id);
            TriggerDown(false);
            yield return null;
            Assert.That(site.VisibleDrillStage, Is.Zero);
            Assert.That(site.State.HitsOnRock(cover.Id), Is.EqualTo(hits));
            TriggerDown(true);
            yield return WaitFor(() => site.VisibleDrillStage == 2, "The second rock crack did not appear.");
            yield return WaitFor(() => !cover.gameObject.activeSelf, "A fully drilled cover must break.");
            Assert.That(site.VisibleDrillStage, Is.Zero);
            Assert.That(site.State.IsRockBroken(cover.Id), Is.True);
            TriggerDown(false);
            yield return null;
        }

        private void AssertFirstExposure(ExcavationLoot kind, double earliest, double latest, ExcavationToolMode mode)
        {
            BuriedExcavationObject item = BuriedItems().Single(candidate => candidate.Loot == kind);
            MeshFilter model = item.GetComponentInChildren<MeshFilter>();
            Vector3[] vertices = model.sharedMesh.vertices.Select(vertex => site.ToLocal(model.transform.TransformPoint(vertex))).ToArray();
            Vector3 aim = site.ToLocal(item.GetComponent<Collider>().bounds.center);
            DigBrush brush = site.Profile.Brush(mode, aim.x, aim.z);
            double cadence = site.Profile.Balance(mode).intervalSeconds;
            double time = mode == ExcavationToolMode.Press ? cadence * ExcavationTool.ShovelBiteProgress : 0;
            string context = $"{site.ProfileChoice} {mode} {kind}";
            for (; time <= latest; time += cadence)
            {
                Assert.That(site.State.Dig(site.State.NextCommandId, brush, site.Stock).Result, Is.EqualTo(DigResult.Dug), context);
                if (!vertices.Any(vertex => site.State.Grid.SampleHeight(vertex.x, vertex.z) < vertex.y - 0.0005f))
                    continue;
                Assert.That(time, Is.InRange(earliest, latest), context);
                return;
            }
            Assert.Fail($"{context} did not show a mesh vertex by {latest} seconds.");
        }

        private IEnumerator SwitchProfile(PlayerInputReader reader)
        {
            Scene previous = scene;
            Assert.That(reader.PauseOptionCount, Is.EqualTo(5));
            Assert.That(reader.TryOpenMenu(PlayerMenu.Pause, reader.PauseOptionCount, reader.SelectPauseOption), Is.True);
            reader.SelectPauseOption(PlayerInputReader.ProfilePauseOption);
            for (int frame = 0; frame < 120 && SceneManager.GetActiveScene() == previous; frame++)
                yield return null;
            scene = SceneManager.GetActiveScene();
            Assert.That(scene, Is.Not.EqualTo(previous), "The pause menu did not reload the excavation scene.");
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShovelLowersGridMeshAndColliderOnlyWhenFirstSolidHitIsDiggable()
        {
            Assert.That(site.State.GridVersion, Is.EqualTo(2));
            Assert.That(site.State.Grid.SpacingMm, Is.EqualTo(125));
            Assert.That((site.State.Grid.ChunksX, site.State.Grid.ChunksZ), Is.EqualTo((8, 4)));
            Vector3 target = At(8.375f, 8.375f);
            Vector3 eye = target + new Vector3(0f, 2f, -0.2f);
            AimAt(target, eye);
            GameObject blocker = GameObject.CreatePrimitive(PrimitiveType.Cube);
            blocker.transform.position = Vector3.Lerp(target, eye, 0.5f);
            blocker.transform.localScale = new Vector3(0.8f, 0.2f, 0.8f);
            Physics.SyncTransforms();

            yield return TapShovel();
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Outside));
            Assert.That(site.State.LastCommandId, Is.Zero);

            blocker.GetComponent<Collider>().isTrigger = true;
            yield return null;
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));
            yield return TapShovel();
            Assert.That(site.State.LastCommandId, Is.EqualTo(1));
            Assert.That(site.Stock.Grams, Is.InRange(500L, 2000L));

            float y = HeightAt(target);
            Assert.That(y, Is.LessThan(target.y));
            MeshCollider chunk = GetChunk(18);
            Assert.That(RayHeight(target, out Collider ground), Is.EqualTo(y).Within(0.001f));
            Assert.That(ground, Is.SameAs(chunk));
            Assert.That(VertexY(chunk, 3, 3), Is.EqualTo(y).Within(0.001f));

            site.Stock.DepositAll();
            Vector3 pit = new(target.x, y, target.z);
            AimAt(pit, pit + new Vector3(0f, tool.ActiveTool.reach + 0.6f, -0.2f));
            yield return TapShovel();
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.TooFar));
            Assert.That(site.State.LastCommandId, Is.EqualTo(1), "The distant pit must not be dug.");

            AimAtGround(pit);
            yield return null;
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable));
        }

        [UnityTest]
        public IEnumerator ChunkSeamPublishesMatchingMeshAndColliderHeights()
        {
            site.Stock.CapacityGrams = 500_000;
            Vector3 seam = At(16f, 8.375f);
            Assert.That(site.Dig(seam, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            yield return WaitFor(() => !site.HasPendingRebuilds, "The seam chunks did not publish.");

            MeshCollider left = GetChunk(19), right = GetChunk(20);
            float y = HeightAt(seam);
            Assert.That(y, Is.LessThan(seam.y));
            Assert.That(VertexY(left, ExcavationGrid.ChunkCells, 3), Is.EqualTo(y).Within(0.001f));
            Assert.That(VertexY(right, 0, 3), Is.EqualTo(y).Within(0.001f));
            Assert.That(site.BuiltRevision(19), Is.EqualTo(site.State.Grid.Revision(19)));
            Assert.That(site.BuiltRevision(20), Is.EqualTo(site.State.Grid.Revision(20)));

            Vector3 a = seam - Vector3.right * 0.05f, b = seam + Vector3.right * 0.05f;
            float leftY = RayHeight(a, out Collider leftHit);
            float rightY = RayHeight(b, out Collider rightHit);
            Assert.That(leftHit, Is.SameAs(left));
            Assert.That(rightHit, Is.SameAs(right));
            Assert.That(leftY, Is.EqualTo(HeightAt(a)).Within(0.001f));
            Assert.That(rightY, Is.EqualTo(HeightAt(b)).Within(0.001f));
            Assert.That(leftY, Is.EqualTo(rightY).Within(0.001f));
        }

        [UnityTest]
        public IEnumerator ArcadeVacuumPublishesRenderAndColliderAcrossFourChunksTogether()
        {
            const int stamps = 20;
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            yield return SelectTool(ExcavationToolKind.Vacuum);
            yield return AssertFourChunkJunction(tool.ActiveTool, stamps);
            Vector3 junction = At(16f, 8f);
            float depthPerStamp = tool.ActiveTool.ArcadeBrush(0f, 0f).Depth;
            float quantizedDrop = Mathf.Round(stamps * depthPerStamp * 1000f) / 1000f;
            Assert.That(HeightAt(junction), Is.EqualTo(junction.y - quantizedDrop).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator ArcadeChunkMeshesStayFiniteAndSeparateAcrossSceneLoads()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            for (int load = 0; load < 3; load++)
            {
                yield return LoadScene();
                ExcavationGrid grid = site.State.Grid;
                const int cells = ExcavationGrid.ChunkCells, side = cells + 1;
                for (int index = 0; index < grid.ChunksX * grid.ChunksZ; index++)
                {
                    MeshCollider collider = GetChunk(index);
                    Mesh physics = collider.sharedMesh, render = collider.GetComponent<MeshFilter>().sharedMesh;
                    Assert.That(physics, Is.Not.Null);
                    Assert.That(render, Is.Not.Null);
                    Assert.That(physics, Is.Not.SameAs(render));
                    Assert.That(physics.name, Does.EndWith(" Collision"));
                    Assert.That(physics.vertexCount, Is.EqualTo(side * side));
                    Assert.That(render.vertexCount, Is.EqualTo(side * side));
                    Vector3[] collisionVertices = physics.vertices, renderVertices = render.vertices;
                    int ox = index % grid.ChunksX * cells, oz = index / grid.ChunksX * cells;
                    for (int z = 0; z < side; z++)
                    for (int x = 0; x < side; x++)
                    {
                        var expected = new Vector3(x * grid.Spacing, grid.HeightMm(ox + x, oz + z) / 1000f,
                            z * grid.Spacing);
                        int vertex = z * side + x;
                        // Exact authored positions at startup also reject NaNs, infinities and stray vertices.
                        if (!collisionVertices[vertex].Equals(expected) || !renderVertices[vertex].Equals(expected))
                            Assert.Fail($"Load {load}, chunk {index}, vertex {vertex}: expected {expected}, " +
                                $"collision {collisionVertices[vertex]}, render {renderVertices[vertex]}.");
                    }
                }
                LogAssert.NoUnexpectedReceived();
            }
        }

        [UnityTest]
        public IEnumerator ArcadeVacuumMarksWaitForFrameZeroAndAdvancePastSlowWarmupFrames()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            Type probeType = typeof(ExcavationTool).Assembly.GetType("Atlantis.Player.ExcavationProbe", throwOnError: true);
            object probe = Activator.CreateInstance(probeType, BindingFlags.NonPublic | BindingFlags.Instance, null,
                new object[] { site, tool.Vacuum, "vacuum", 20d, true, null }, null);
            MethodInfo tick = probeType.GetMethod("Tick");
            PropertyInfo capture = probeType.GetProperty("CaptureSeconds");
            PropertyInfo pending = probeType.GetProperty("IsPending");
            MethodInfo hold = probeType.GetMethod("SetInitialCapturePending");
            hold.Invoke(probe, new object[] { true });
            tick.Invoke(probe, new object[] { 8f });
            Assert.That(capture.GetValue(probe), Is.EqualTo(0));
            Assert.That(site.State.LastCommandId, Is.Zero);
            hold.Invoke(probe, new object[] { false });
            var marks = new List<int>();
            for (int frame = 0; frame < 50 && (bool)pending.GetValue(probe); frame++)
            {
                tick.Invoke(probe, new object[] { 0.5f });
                int mark = (int)capture.GetValue(probe);
                if (marks.Count == 0 || marks[^1] != mark)
                    marks.Add(mark);
                yield return null;
            }
            CollectionAssert.AreEqual(new[] { 0, 1, 5, 10, 20 }, marks);
            Assert.That(pending.GetValue(probe), Is.False);
        }

        [UnityTest]
        public IEnumerator ArcadeSandRetargetsAndUpdatesNeighbourNormalsWithoutRecookingTheirCollider()
        {
            DigProfileArgument.Select(DigProfileChoice.C);
            yield return LoadScene();
            MeshCollider west = GetChunk(19), east = GetChunk(20);
            Mesh westRender = west.GetComponent<MeshFilter>().sharedMesh;
            Mesh eastRender = east.GetComponent<MeshFilter>().sharedMesh;
            const int side = ExcavationGrid.ChunkCells + 1;
            const int row = 16 * side, centre = row + 29, seam = row + side - 1;
            Vector3 point = At(15.625f, 10f);
            int initialCooks = site.ColliderCookCount;
            float initialHeight = westRender.vertices[centre].y;
            float shovelDepth = tool.Shovel.ArcadeBrush(0f, 0f).Depth;

            // The scoop reaches one sample from the border, leaving the east collider unchanged.
            Assert.That(site.Dig(point, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            yield return null;
            Assert.That(site.ColliderCookCount - initialCooks, Is.EqualTo(1));
            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.IsSandSettling, Is.True);
            Assert.That(west.sharedMesh.vertices[centre].y, Is.EqualTo(initialHeight - shovelDepth).Within(0.00001f));
            float beforeRetarget = westRender.vertices[centre].y;
            Assert.That(beforeRetarget, Is.GreaterThan(west.sharedMesh.vertices[centre].y));

            // A small overlapping cut extends the same transition from its current height.
            const float retargetDepth = 0.002f;
            Assert.That(site.Dig(point, 0.11f, retargetDepth).Result, Is.EqualTo(DigResult.Dug));
            double deadline = Time.unscaledTimeAsDouble + site.Profile.SandTransitionSeconds + 2f / 60f;
            yield return null;
            float finalHeight = west.sharedMesh.vertices[centre].y;
            Assert.That(finalHeight, Is.EqualTo(initialHeight - shovelDepth - retargetDepth).Within(0.00001f));
            Assert.That(westRender.vertices[centre].y, Is.InRange(finalHeight, beforeRetarget));
            Assert.That(site.ColliderCookCount - initialCooks, Is.EqualTo(2));
            while (site.IsSandSettling && Time.unscaledTimeAsDouble <= deadline)
            {
                float renderHeight = westRender.vertices[centre].y;
                Assert.That(renderHeight, Is.InRange(finalHeight - 0.00001f, beforeRetarget + 0.00001f));
                Assert.That(Vector3.Distance(westRender.normals[seam], eastRender.normals[row]), Is.LessThan(0.00001f));
                Assert.That(site.HasPendingRebuilds, Is.False);
                yield return null;
            }
            Assert.That(site.IsSandSettling, Is.False);
            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.ColliderCookCount - initialCooks, Is.EqualTo(2), "Interpolation must never recook a collider.");
            Assert.That(site.MaxSandVerticesPerFrame, Is.InRange(1, side * side - 1),
                "A small scoop and its border normals should update fewer vertices than one whole chunk.");
            CollectionAssert.AreEqual(west.sharedMesh.vertices, westRender.vertices);
            CollectionAssert.AreEqual(east.sharedMesh.vertices, eastRender.vertices);
            Vector3 borderNormal = eastRender.normals[row];
            Assert.That(Vector3.Distance(westRender.normals[seam], borderNormal), Is.LessThan(0.00001f));
            float westHeight = west.sharedMesh.vertices[seam - 1].y;
            float eastHeight = east.sharedMesh.vertices[row + 1].y;
            Vector3 expected = new Vector3((westHeight - eastHeight) / (2f * site.State.Grid.Spacing), 1f, 0f).normalized;
            Assert.That(Vector3.Distance(borderNormal, expected), Is.LessThan(0.00001f));
            Assert.That(Mathf.Abs(borderNormal.x), Is.GreaterThan(0.01f));
            yield return null;
            Assert.That(site.ColliderCookCount - initialCooks, Is.EqualTo(2));
            Assert.That(site.HasPendingRebuilds, Is.False);
        }

        [UnityTest]
        public IEnumerator FourChunkJunctionPublishesMatchingRenderAndColliderEdgesEveryFrame() =>
            AssertFourChunkJunction(tool.Shovel, stamps: 1);

        private IEnumerator AssertFourChunkJunction(ExcavationToolDefinition definition, int stamps)
        {
            site.DigBudgetPerFrame = 1;
            Vector3 junction = At(16f, 8f);
            MeshCollider sw = GetChunk(11), se = GetChunk(12), nw = GetChunk(19), ne = GetChunk(20);
            MeshCollider eastOfNe = GetChunk(21);
            // Leave a visible change in the other chunks, even when one vacuum tick only accumulates a fraction.
            int sideStamps = definition.kind == ExcavationToolKind.Vacuum
                ? Mathf.CeilToInt(0.002f / definition.ArcadeBrush(0f, 0f).Depth) : 1;
            for (int i = 0; i < sideStamps; i++)
                Assert.That(site.Dig(At(2f, 2f), definition).Result, Is.EqualTo(DigResult.Dug));
            for (int i = 0; i < stamps; i++)
                Assert.That(site.Dig(junction, definition).Result, Is.EqualTo(DigResult.Dug));
            // The second cut overlaps the pending corner cut and also extends into another chunk.
            for (int i = 0; i < sideStamps; i++)
                Assert.That(site.Dig(At(19.875f, 9f), definition).Result, Is.EqualTo(DigResult.Dug));

            bool sawLoweredRenderBorder = false;
            double deadline = Time.unscaledTimeAsDouble + 1d;
            do
            {
                AssertEdge(sw, se, east: true);
                AssertEdge(nw, ne, east: true);
                AssertEdge(sw, nw, east: false);
                AssertEdge(se, ne, east: false);
                AssertEdge(ne, eastOfNe, east: true);
                if (!site.HasPendingRebuilds && !site.IsSandSettling)
                    break;
                yield return null;
            } while (Time.unscaledTimeAsDouble <= deadline);

            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(site.IsSandSettling, Is.False);
            Assert.That(HeightAt(junction), Is.LessThan(junction.y));
            Assert.That(VertexY(ne, 0, 0), Is.EqualTo(HeightAt(junction)).Within(0.001f));
            Assert.That(sawLoweredRenderBorder, Is.True, "A rebuilt, lowered render edge was compared.");

            void AssertEdge(MeshCollider a, MeshCollider b, bool east)
            {
                const int cells = ExcavationGrid.ChunkCells;
                float spacing = site.State.Grid.Spacing;
                Vector3 normal = east ? Vector3.right : Vector3.forward;
                Vector3 tangent = east ? Vector3.forward : Vector3.right;
                Vector3 start = b.transform.position;
                Mesh meshA = a.sharedMesh;
                Mesh meshB = b.sharedMesh;
                var renderA = RenderEdge(a, start, normal, tangent);
                var renderB = RenderEdge(b, start, normal, tangent);
                Vector3[] normalsA = site.UsesArcadeMasks ? a.GetComponent<MeshFilter>().sharedMesh.normals : null;
                Vector3[] normalsB = site.UsesArcadeMasks ? b.GetComponent<MeshFilter>().sharedMesh.normals : null;
                Assert.That(renderA.Count, Is.EqualTo(cells + 1));
                Assert.That(renderB.Count, Is.EqualTo(cells + 1));
                Vector3[] verticesA = meshA.vertices, verticesB = meshB.vertices;
                for (int i = 0; i <= cells; i++)
                {
                    int ia = east ? i * (cells + 1) + cells : cells * (cells + 1) + i;
                    int ib = east ? i * (cells + 1) : i;
                    float yA = verticesA[ia].y, yB = verticesB[ib].y;
                    Assert.That(yA, Is.EqualTo(yB).Within(0.00001f));
                    Assert.That(renderA[i], Is.EqualTo(renderB[i]).Within(0.00001f));
                    if (site.UsesArcadeMasks)
                        Assert.That(Vector3.Distance(normalsA[ia], normalsB[ib]), Is.LessThan(0.00001f));
                    if (site.IsSandSettling)
                        Assert.That(renderB[i] - (start.y + yB), Is.InRange(-0.00001f, 0.18001f));
                    else
                        Assert.That(renderB[i], Is.EqualTo(start.y + yB).Within(0.00001f));
                    sawLoweredRenderBorder |= renderB[i] < start.y;
                    if (i == 0 || i == cells)
                        continue;
                    Vector3 rayStart = start + tangent * (i * spacing + 0.00025f) + Vector3.up;
                    Vector3 inset = normal * 0.0005f;
                    Assert.That(a.Raycast(new Ray(rayStart - inset, Vector3.down), out RaycastHit hitA, 3f), Is.True);
                    Assert.That(b.Raycast(new Ray(rayStart + inset, Vector3.down), out RaycastHit hitB, 3f), Is.True);
                    Assert.That(hitA.point.y, Is.EqualTo(hitB.point.y).Within(0.001f));
                    Assert.That(hitA.point.y, Is.EqualTo(start.y + yA).Within(0.001f));
                    Assert.That(hitB.point.y, Is.EqualTo(start.y + yB).Within(0.001f));
                }
            }

            Dictionary<int, float> RenderEdge(MeshCollider chunk, Vector3 start, Vector3 normal, Vector3 tangent)
            {
                Mesh render = chunk.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = render.vertices;
                var heights = new Dictionary<int, float>();
                foreach (int index in render.triangles)
                {
                    Vector3 world = chunk.transform.TransformPoint(vertices[index]);
                    Vector3 offset = world - start;
                    if (Mathf.Abs(Vector3.Dot(offset, normal)) > 0.00001f)
                        continue;
                    int sample = Mathf.RoundToInt(Vector3.Dot(offset, tangent) / site.State.Grid.Spacing);
                    if (heights.TryGetValue(sample, out float existing))
                        Assert.That(world.y, Is.EqualTo(existing).Within(0.00001f));
                    else
                        heights.Add(sample, world.y);
                }
                return heights;
            }
        }

        [UnityTest]
        public IEnumerator FacetedRenderTrianglesMatchColliderAndUseFlatNormals()
        {
            site.Stock.CapacityGrams = 500_000;
            // Several bites so the pit wall is steep enough to count as a sloped facet.
            for (int i = 0; i < 5; i++)
                Assert.That(site.Dig(At(10.25f, 10.25f), tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            yield return WaitFor(() => !site.HasPendingRebuilds, "Dig did not publish.");
            MeshCollider colliderMesh = GetChunk(18);
            Mesh render = colliderMesh.GetComponent<MeshFilter>().sharedMesh;
            Mesh physics = colliderMesh.sharedMesh;
            Assert.That(render, Is.Not.SameAs(physics));
            int[] corners = physics.triangles;
            Vector3[] samples = physics.vertices, vertices = render.vertices, normals = render.normals;
            Assert.That(vertices.Length, Is.EqualTo(corners.Length));
            bool hasSlopedFace = false;
            for (int i = 0; i < corners.Length; i += 3)
            {
                Assert.That(vertices[i], Is.EqualTo(samples[corners[i]]));
                Assert.That(vertices[i + 1], Is.EqualTo(samples[corners[i + 1]]));
                Assert.That(vertices[i + 2], Is.EqualTo(samples[corners[i + 2]]));
                Vector3 normal = Vector3.Cross(vertices[i + 1] - vertices[i], vertices[i + 2] - vertices[i]).normalized;
                Assert.That(Vector3.Distance(normals[i], normal), Is.LessThan(0.0001f));
                Assert.That(normals[i + 1], Is.EqualTo(normals[i]));
                Assert.That(normals[i + 2], Is.EqualTo(normals[i]));
                hasSlopedFace |= Vector3.Dot(normal, Vector3.up) < 0.99f;
            }
            Assert.That(hasSlopedFace, Is.True);
        }

        [UnityTest]
        public IEnumerator ShovelCancelsWindupOnSwitchMenuAndDeathWithoutEffects()
        {
            Vector3 target = At(8.375f, 8.375f);
            Transform audio = tool.transform.Find("Excavation Audio");
            AudioSource speaker = audio.GetComponents<AudioSource>().Single(source => !source.loop);
            ParticleSystem particles = tool.transform.Find("Excavation Particles").GetComponent<ParticleSystem>();
            int bites = 0;
            tool.Dug += (_, _, _) => bites++;
            for (int cancellation = 0; cancellation < 3; cancellation++)
            {
                AimAtGround(target);
                MouseDown(true);
                yield return null;
                Assert.That(tool.ShovelProgress, Is.LessThan(ExcavationTool.ShovelBiteProgress));
                switch (cancellation)
                {
                    case 0:
                        yield return TapKey(Key.R);
                        Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
                        yield return TapGamepad(GamepadButton.RightStick);
                        yield return TapKey(Key.R);
                        yield return TapKey(Key.R);
                        Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
                        break;
                    case 1:
                        Assert.That(input.TryOpenMenu(PlayerMenu.Inventory), Is.True);
                        break;
                    default:
                        KillDiverOnNextUpdate();
                        break;
                }
                float end = Time.time + site.IntervalSeconds(tool.Shovel);
                while (Time.time < end)
                {
                    yield return null;
                    Assert.That(speaker.isPlaying, Is.False);
                    Assert.That(particles.particleCount, Is.Zero);
                }
                Assert.That(tool.ShovelProgress, Is.EqualTo(1f));
                Assert.That(site.State.LastCommandId, Is.Zero);
                Assert.That(site.Stock.Grams, Is.Zero);
                Assert.That(bites, Is.Zero);
                if (cancellation == 2)
                    Assert.That(deaths, Is.EqualTo(1));
                MouseDown(false);
                yield return null;
                input.CloseMenu(PlayerMenu.Inventory);
            }
        }

        [UnityTest]
        public IEnumerator VacuumHoldMatchesConfiguredRateAndStopsAudioAndRumble()
        {
            Assert.That(tool.SwitchTool(), Is.True);
            AimAtGround(At(11.375f, 9.375f));
            AudioSource[] loops = tool.transform.Find("Excavation Audio").GetComponents<AudioSource>()
                .Where(source => source.clip == ProceduralAudio.ExcavationGurgle ||
                    source.clip == ProceduralAudio.ExcavationSuction).ToArray();
            Assert.That(loops.Length, Is.EqualTo(2));

            const float seconds = 2f;
            TriggerDown(true);
            yield return new WaitForSeconds(seconds);
            AssertRunning();
            double expected = site.Profile.Balance(ExcavationToolMode.Hold).targetLitres * site.State.DensityKgPerM3 * seconds;
            Assert.That((double)site.Stock.Grams, Is.InRange(expected * 0.85, expected * 1.15));
            TriggerDown(false);
            yield return null;
            AssertStopped();

            TriggerDown(true);
            yield return null;
            AssertRunning();
            yield return TapKey(Key.Tab);
            Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Inventory));
            AssertStopped();
            TriggerDown(false);
            yield return null;
            input.CloseMenu(PlayerMenu.Inventory);
            yield return null;

            TriggerDown(true);
            yield return null;
            AssertRunning();
            long beforeDeath = site.State.LastCommandId;
            KillDiverOnNextUpdate();
            yield return null;
            AssertStopped();
            Assert.That(deaths, Is.EqualTo(1));
            Assert.That(site.State.LastCommandId, Is.EqualTo(beforeDeath));

            void AssertRunning()
            {
                Assert.That(tool.IsSuctionActive, Is.True);
                Assert.That(loops.All(source => source.isPlaying), Is.True);
                Assert.That(gamepad.Motors.x, Is.GreaterThan(0f));
                Assert.That(gamepad.Motors.y, Is.GreaterThan(0f));
            }

            void AssertStopped()
            {
                Assert.That(tool.IsSuctionActive, Is.False);
                Assert.That(loops.All(source => !source.isPlaying), Is.True);
                Assert.That(gamepad.Motors, Is.EqualTo(Vector2.zero));
            }
        }

        private int deaths;

        private void KillDiverOnNextUpdate()
        {
            PlayerVitals vitals = tool.GetComponent<PlayerVitals>();
            deaths = 0;
            vitals.Died += CountDeath;
            vitals.Vitals.Tick(new VitalsInput { DeltaTime = 10_000f, Depth = vitals.Vitals.SafeDepth + 1f });
            Assert.That(vitals.Vitals.IsDead, Is.True);
            vitals.FreezeVitals = false;

            void CountDeath()
            {
                deaths++;
                vitals.Died -= CountDeath;
            }
        }

        [UnityTest]
        public IEnumerator ShovelHoldRepeatsAtBiteAndReleaseStopsBeforeSwitchingToVacuum()
        {
            site.Stock.CapacityGrams = 2_000_000;
            Vector3 ground = At(8.375f, 8.375f);
            AimAtGround(ground);
            int bites = 0;
            tool.Dug += (_, _, _) => bites++;
            MouseDown(true);
            yield return null;
            Assert.That(tool.ShovelProgress, Is.LessThan(ExcavationTool.ShovelBiteProgress));
            Assert.That(site.State.LastCommandId, Is.Zero);
            Assert.That(HeightAt(ground), Is.EqualTo(ground.y));
            Assert.That(bites, Is.Zero);
            yield return WaitFor(() => site.State.LastCommandId == 1, "The windup did not produce a bite.");
            Assert.That(tool.ShovelProgress, Is.InRange(ExcavationTool.ShovelBiteProgress, 0.5f));
            Assert.That(HeightAt(ground), Is.LessThan(ground.y));
            Assert.That(bites, Is.EqualTo(1));
            yield return WaitFor(() => site.State.LastCommandId == 2, "Holding the shovel must repeat after one cycle.");
            Assert.That(bites, Is.EqualTo(2));
            MouseDown(false);
            yield return new WaitForSeconds(2f * site.IntervalSeconds(tool.Shovel));
            Assert.That(bites, Is.EqualTo(2));
            Assert.That(tool.ShovelProgress, Is.EqualTo(1f));

            ToolSwitchStation station = Find<ToolSwitchStation>();
            yield return UseStation(station);
            Assert.That(tool.ActiveTool, Is.SameAs(tool.Vacuum));
            AimAtGround(At(11f, 8f));
            TriggerDown(true);
            yield return WaitFor(() => site.State.LastCommandId >= 5, "Holding RT should dig repeatedly.");
            Assert.That(tool.IsSuctionActive, Is.True);

            view.rotation = Quaternion.LookRotation(Vector3.up, Vector3.forward);
            yield return null;
            long offTarget = site.State.LastCommandId;
            Assert.That(tool.IsSuctionActive, Is.False);
            yield return new WaitForSeconds(0.2f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(offTarget), "Losing the target must stop vacuum ticks.");

            AimAtGround(At(11f, 8f));
            yield return WaitFor(() => tool.IsSuctionActive, "Reacquiring a target during an uninterrupted hold should resume.");
            TriggerDown(false);
            yield return null;
            long released = site.State.LastCommandId;
            Assert.That(tool.IsSuctionActive, Is.False);
            yield return new WaitForSeconds(0.2f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(released));

            TriggerDown(true);
            yield return WaitFor(() => tool.IsSuctionActive, "A fresh press should restart the vacuum.");
            yield return TapKey(Key.Tab);
            Assert.That(input.Menu, Is.EqualTo(PlayerMenu.Inventory));
            Assert.That(tool.IsSuctionActive, Is.False);
            long menuOpened = site.State.LastCommandId;
            yield return new WaitForSeconds(0.2f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(menuOpened));
            input.CloseMenu(PlayerMenu.Inventory);
            tool.GetComponent<PlayerSwimController>().enabled = false;
            yield return new WaitForSeconds(0.2f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(menuOpened), "Closing a menu must require a fresh press.");

            TriggerDown(false);
            yield return null;
            TriggerDown(true);
            yield return WaitFor(() => tool.IsSuctionActive, "Vacuum should work again after the menu.");
            tool.GetComponent<PlayerVitals>().Respawn();
            AimAtGround(At(11f, 8f));
            long respawned = site.State.LastCommandId;
            Assert.That(tool.IsSuctionActive, Is.False);
            yield return new WaitForSeconds(0.2f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(respawned), "Respawn must require a fresh press.");
        }

        [UnityTest]
        public IEnumerator JetAndDrillHoldStopTheirAudioAndRumbleWhenReleased()
        {
            var chips = tool.transform.Find("Drill Stone Chips").GetComponent<ParticleSystemRenderer>();
            Assert.That(chips.renderMode, Is.EqualTo(ParticleSystemRenderMode.Mesh));
            Assert.That(chips.mesh.subMeshCount, Is.EqualTo(1));

            yield return TapKey(Key.R);
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Vacuum));
            yield return TapGamepad(GamepadButton.RightStick);
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Jet));

            Vector3 surface = site.transform.position + ExcavationTool.SurfaceProbeOffset;
            AimAtGround(surface);
            long before = site.State.DispersedGrams;
            yield return CheckRelease(ProceduralAudio.ExcavationJet, rumbles: false);
            Assert.That(site.State.DispersedGrams, Is.GreaterThan(before));
            Assert.That(site.Stock.Grams, Is.Zero);

            Vector3 hard = site.transform.position + ExcavationTool.HardProbeOffset;
            AimAtGround(hard);
            before = site.State.DispersedGrams;
            yield return CheckRelease(ProceduralAudio.ExcavationDrill, rumbles: true, cycleOnPress: true);
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Drill));
            Assert.That(site.State.DispersedGrams, Is.GreaterThan(before));
            Assert.That(site.Stock.Grams, Is.Zero);

            TriggerDown(true);
            yield return WaitFor(() => tool.IsWorking, "Drill should restart on a new press.");
            yield return TapKey(Key.Tab);
            Assert.That(tool.IsWorking, Is.False);
            Assert.That(gamepad.Motors, Is.EqualTo(Vector2.zero));
            TriggerDown(false);
            yield return null;
            input.CloseMenu(PlayerMenu.Inventory);
            yield return TapKey(Key.R);
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));

            IEnumerator CheckRelease(AudioClip clip, bool rumbles, bool cycleOnPress = false)
            {
                AudioSource loop = tool.transform.Find("Excavation Audio").GetComponents<AudioSource>()
                    .Single(source => source.clip == clip);
                long commandBefore = site.State.LastCommandId;
                if (cycleOnPress)
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.R));
                TriggerDown(true);
                if (cycleOnPress)
                {
                    yield return null;
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                }
                yield return WaitFor(() => tool.IsWorking && site.State.LastCommandId >= commandBefore + 2,
                    "The held tool must apply multiple ticks.");
                Assert.That(loop.isPlaying, Is.True);
                Assert.That(gamepad.Motors.magnitude > 0f, Is.EqualTo(rumbles));
                TriggerDown(false);
                yield return null;
                Assert.That(loop.isPlaying, Is.False);
                Assert.That(tool.IsWorking, Is.False);
                Assert.That(gamepad.Motors, Is.EqualTo(Vector2.zero));
                long released = site.State.LastCommandId;
                yield return new WaitForSeconds(0.25f);
                Assert.That(site.State.LastCommandId, Is.EqualTo(released));
            }
        }

        [UnityTest]
        public IEnumerator DrillAndJetProtectExposedSalvageAndStillCutNearby()
        {
            yield return TapKey(Key.R);
            yield return TapKey(Key.R);
            AimAtGround(site.transform.position + ExcavationTool.SurfaceProbeOffset);
            BuriedExcavationObject artifact = BuriedItems().Single(item => item.name == "Crust Artifact");
            MouseDown(true);
            yield return WaitFor(() => artifact.IsExposed, "The jet should uncover the shallow artifact.", 4f);
            MouseDown(false);
            yield return null;
            yield return TapKey(Key.R);
            yield return new WaitForSeconds(0.3f);

            Vector3 artifactPosition = artifact.transform.position;
            Quaternion artifactOrientation = artifact.transform.rotation;
            Vector3 aim = artifactPosition + Vector3.right * 0.26f;
            aim.y = HeightAt(aim);
            AimAtGround(aim);
            TriggerDown(true);
            yield return null;
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Protected));
            long before = site.State.LastCommandId;
            yield return new WaitForSeconds(0.3f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(before));
            aim += Vector3.right * 0.62f;
            aim.y = HeightAt(aim);
            AimAtGround(aim);
            yield return WaitFor(() => site.State.LastCommandId > before, "The drill should cut nearby unoccupied terrain.");
            TriggerDown(false);
            yield return null;
            Assert.That(artifact.IsExposed, Is.True);
            Assert.That(artifact.transform.position, Is.EqualTo(artifactPosition));
            Assert.That(artifact.transform.rotation, Is.EqualTo(artifactOrientation));

            yield return DropChestOnFlatSand();
            Collider body = chest.GetComponent<Collider>();
            Vector3 support = body.bounds.center;
            Vector3 frontSupport = support + Vector3.back * (body.bounds.extents.z - 0.01f);
            float supportHeight = HeightAt(support);
            float frontSupportHeight = HeightAt(frontSupport);
            Vector3 settledPosition = chest.transform.position;
            yield return SelectTool(ExcavationToolKind.Jet);
            // The jet's shifted footprint reaches under the front of the chest from here.
            Vector3 jetAim = support + Vector3.back * 1.62f;
            jetAim.y = HeightAt(jetAim);
            AimAtGround(jetAim);
            before = site.State.LastCommandId;
            TriggerDown(true);
            yield return null;
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Protected));
            Assert.That(site.Dig(jetAim, tool.ActiveTool, view.forward).Result, Is.EqualTo(DigResult.Protected));
            yield return new WaitForSeconds(0.3f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(before));
            Assert.That(chest.transform.position, Is.EqualTo(settledPosition));
            Assert.That(HeightAt(support), Is.EqualTo(supportHeight));
            Assert.That(HeightAt(frontSupport), Is.EqualTo(frontSupportHeight));

            Vector3 freeSand = jetAim + Vector3.left * 1.5f;
            float freeHeight = HeightAt(freeSand);
            AimAtGround(freeSand);
            yield return WaitFor(() => HeightAt(freeSand) < freeHeight, "The held jet should cut nearby free sand.");
            TriggerDown(false);
            yield return null;
            // Rebuilding a nearby chunk re-settles loads on the same support; allow sub-millimetre float drift.
            Assert.That(Vector3.Distance(chest.transform.position, settledPosition), Is.LessThan(0.001f));
            Assert.That(HeightAt(support), Is.EqualTo(supportHeight));
            Assert.That(HeightAt(frontSupport), Is.EqualTo(frontSupportHeight));
        }

        [UnityTest]
        public IEnumerator OnlyDrillBreaksRockCoversAndReloadKeepsLootUnlocked()
        {
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-excavation-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            yield return LoadScene();
            ExcavationRock[] rocks = CoinCovers();
            Assert.That(rocks.Select(rock => rock.HitPoints), Is.EquivalentTo(new[] { 12, 10, 8 }));
            BuriedExcavationObject loot = BuriedItems().Single(item => item.name == "Rock Covered Coin");
            Assert.That(loot.IsExposed, Is.False);
            AimAtGround(rocks[0].GetComponent<Collider>().bounds.center);
            for (int i = 0; i < 3; i++)
            {
                MouseDown(true);
                yield return null;
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.HardLayer));
                Assert.That(rocks.All(rock => site.State.HitsOnRock(rock.Id) == 0), Is.True);
                MouseDown(false);
                yield return null;
                yield return TapKey(Key.R);
            }
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Drill));

            yield return DrillRockCovers(rocks);
            yield return WaitFor(() => loot.IsExposed, "Removing the last rock should unlock the covered coin.");
            Find<SaveManager>().SaveOnExit();
            string savePath = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
            Assert.That(File.Exists(savePath), Is.True, "The rock/exposure save was not written.");
            SaveData saved = SaveData.ParseJson(File.ReadAllText(savePath));
            Assert.That(saved.excavationRegions.Single().brokenRocks, Is.EquivalentTo(rocks.Select(rock => rock.Id)));
            Assert.That(saved.excavationRegions.Single().exposed, Does.Contain(loot.GetComponent<SalvageObject>().SalvageId));
            yield return LoadScene();
            Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(CoinCovers(), Is.Empty);
            Assert.That(BuriedItems().Single(item => item.name == "Rock Covered Coin").IsExposed, Is.True);
        }

        [UnityTest]
        public IEnumerator FpsProbeStyleDisabledInputHidesDigHint()
        {
            ExcavationHud hud = tool.GetComponent<ExcavationHud>();
            Assert.That(hud.ShowDigHint, Is.True);
            input.enabled = false;
            yield return null;
            Assert.That(tool.HasDigProbe, Is.False);
            Assert.That(hud.ShowDigHint, Is.False);
            input.enabled = true;
            yield return null;
            Assert.That(hud.ShowDigHint, Is.True);
        }

        [UnityTest]
        public IEnumerator NewLootIsTakeableOnlyAfterItsSurfaceIsExposed()
        {
            var expected = new (string key, ExcavationLoot kind, string inventoryItem, float? authoredDepth)[]
            {
                ("coin", ExcavationLoot.Coin, "item.gold_coin", null),
                ("chest", ExcavationLoot.Chest, null, null),
                ("ceramic", ExcavationLoot.Ceramic, null, null),
                ("ring", ExcavationLoot.Ring, "item.ancient_ring", null),
                ("surface", ExcavationLoot.None, "item.ancient_ring", 0.03f),
                ("hard", ExcavationLoot.None, "item.ancient_ring", 0.14f),
                ("rock", ExcavationLoot.None, "item.gold_coin", -0.05f)
            };
            BuriedExcavationObject[] items = BuriedItems();
            CollectionAssert.AreEquivalent(expected.Select(item => $"salvage.excavation.{item.key}"),
                items.Select(item => item.GetComponent<SalvageObject>().SalvageId));
            var bag = tool.GetComponent<PlayerInventory>().State.Bag;
            SalvageWorld world = Find<SalvageWorld>();
            foreach (var (key, kind, inventoryItem, authoredDepth) in expected)
            {
                string id = $"salvage.excavation.{key}";
                BuriedExcavationObject item = items.Single(candidate => candidate.GetComponent<SalvageObject>().SalvageId == id);
                SalvageObject loot = item.GetComponent<SalvageObject>();
                SalvageRecord record = world.Authority.Get(id);
                int countBefore = inventoryItem != null ? bag.Count(inventoryItem) : 0;
                Collider body = loot.GetComponent<Collider>();
                Bounds bounds = body.bounds;
                Assert.That(item.Loot, Is.EqualTo(kind), id);
                Assert.That(HeightAt(bounds.center) - bounds.max.y,
                    Is.EqualTo(authoredDepth ?? site.Profile.LootDepth(kind)).Within(0.001f), id);
                AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -0.09f));
                yield return TapKey(Key.E);
                Assert.That(item.IsExposed, Is.False, id);
                Assert.That(loot.enabled, Is.False);
                Assert.That(interactor.Current, Is.Not.SameAs(loot));
                Assert.That(carrier.Held, Is.Null);
                Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld), id);
                if (inventoryItem != null)
                    Assert.That(bag.Count(inventoryItem), Is.EqualTo(countBefore), id);

                switch (key)
                {
                    case "surface":
                        yield return UncoverWithHeldTool(item, ExcavationToolKind.Jet, ExcavationTool.SurfaceProbeOffset);
                        break;
                    case "hard":
                        yield return UncoverWithHeldTool(item, ExcavationToolKind.Drill, ExcavationTool.HardProbeOffset);
                        break;
                    case "rock":
                        yield return SelectTool(ExcavationToolKind.Drill);
                        yield return DrillRockCovers(CoinCovers());
                        yield return WaitFor(() => item.IsExposed, "The covered coin should unlock.");
                        break;
                    default:
                        // Leave the lift path clear while the collider is rebuilt.
                        AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -1.5f));
                        VacuumUntilExposed(item, bounds, sweep: kind == ExcavationLoot.Ring);
                        break;
                }
                Assert.That(loot.enabled, Is.True, id);
                Assert.That(site.IsExposed(id), Is.True, id);

                Vector3 center = body.bounds.center;
                AimAt(center, center + new Vector3(0f, 2.2f, -0.09f));
                yield return null;
                Assert.That(interactor.Current, Is.SameAs(loot), $"The exposed {id} should be targetable.");
                yield return TapKey(Key.E);
                if (inventoryItem != null)
                {
                    Assert.That(record.Status, Is.EqualTo(SalvageStatus.Collected), id);
                    Assert.That(bag.Count(inventoryItem), Is.EqualTo(countBefore + 1), id);
                    Assert.That(carrier.Held, Is.Null, id);
                }
                else
                {
                    Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried), id);
                    Assert.That(carrier.Held, Is.SameAs(loot), id);
                    carrier.Release();
                }
            }
            Assert.That(site.IsValidSave(site.Capture()), Is.True);
        }

        [UnityTest]
        public IEnumerator ArcadeCoinBecomesTakeableWithoutEmptyingSediment()
        {
            DigProfileArgument.Select(DigProfileChoice.B);
            yield return LoadScene();
            Assert.That(site.ProfileChoice, Is.EqualTo(DigProfileChoice.B));
            var bag = tool.GetComponent<PlayerInventory>().State.Bag;
            int countBefore = bag.Count("item.gold_coin");
            BuriedExcavationObject item = BuriedItems().Single(candidate => candidate.Loot == ExcavationLoot.Coin);
            SalvageObject coin = item.GetComponent<SalvageObject>();
            Bounds bounds = item.GetComponent<Collider>().bounds;
            AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -0.09f));
            yield return TapKey(Key.E);
            Assert.That(coin.enabled, Is.False);
            Assert.That(HeightAt(bounds.center) - bounds.max.y, Is.EqualTo(site.Profile.LootDepth(item.Loot)).Within(0.001f));

            AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -1.5f));
            VacuumUntilExposed(item, bounds, sweep: false);
            Assert.That(coin.enabled, Is.True);
            Assert.That(site.Stock.DepositedGrams, Is.Zero);
            AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -0.09f));
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(coin));
            yield return TapKey(Key.E);
            Assert.That(bag.Count("item.gold_coin"), Is.EqualTo(countBefore + 1));
        }

        [UnityTest]
        public IEnumerator ChestRequiresPublishedClearanceAndCanBeCarriedAndDelivered()
        {
            Bounds bounds = chest.GetComponent<Collider>().bounds;
            AimAt(bounds.center, bounds.center + new Vector3(0f, 1.8f, -1f));
            yield return TapKey(Key.E);
            Assert.That(chest.enabled, Is.False);
            Assert.That(interactor.Current, Is.Not.SameAs(chest));
            Assert.That(carrier.Held, Is.Null);

            GameObject roof = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roof.transform.position = new Vector3(bounds.center.x, bounds.max.y + 0.85f, bounds.center.z);
            roof.transform.localScale = new Vector3(1f, 0.2f, 1f);
            Physics.SyncTransforms();
            ClearChestFootprint();
            Assert.That(site.ExposedFraction(bounds, bounds.max.y), Is.GreaterThanOrEqualTo(0.6f));
            Assert.That(site.IsPublished(bounds), Is.False);
            Assert.That(chest.enabled, Is.False);
            site.RebuildAll();
            Assert.That(site.IsPublished(bounds), Is.True);
            Assert.That(chest.enabled, Is.False, "A solid above the chest still blocks its lift path.");

            // No further dig: the chest must open on its own once the blocker is gone.
            roof.SetActive(false);
            Physics.SyncTransforms();
            yield return new WaitForSeconds(0.7f);
            Assert.That(chest.enabled, Is.True);
            Assert.That(site.IsExposed(chest.SalvageId), Is.True);

            AimAt(bounds.center, bounds.center + new Vector3(0f, 1.1f, -0.8f));
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(chest));
            yield return TapKey(Key.E);
            Assert.That(carrier.Held, Is.SameAs(chest));

            SalvageDeliveryZone delivery = Find<SalvageDeliveryZone>();
            PlaceHoldPoint(delivery.transform.position);
            SalvageWorld world = Find<SalvageWorld>();
            yield return WaitFor(() => world.Authority.Get(chest.SalvageId).Status == SalvageStatus.Delivered,
                "The carried chest did not enter the delivery zone.", 5f);
            Assert.That(world.Economy.Cargo.Count, Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator DroppedLoadSettlesAgainAfterTheGroundUnderItIsDug()
        {
            yield return DropChestOnFlatSand();
            Vector3 ground = At(8f, 8f);
            Collider body = chest.GetComponent<Collider>();

            for (int i = 0; i < 4; i++)
            {
                site.Stock.DepositAll();
                Assert.That(site.Dig(ground, tool.Shovel.radius, 0.04f).Result, Is.EqualTo(DigResult.Dug));
            }
            site.RebuildAll();
            float lower = HeightAt(body.bounds.center);
            Assert.That(lower, Is.LessThan(ground.y - 0.1f));
            yield return new WaitForSeconds(0.5f);
            Assert.That(body.bounds.min.y, Is.EqualTo(ground.y).Within(0.025f),
                "The uncut rim supports the chest over the narrow pit.");

            const float fullCutDepth = 0.18f;
            Vector3 local = site.ToLocal(body.bounds.center);
            float halfWidth = Mathf.Max(body.bounds.extents.x, body.bounds.extents.z) + 2f * site.State.Grid.Spacing;
            var cut = new DigBrush(local.x, local.z, halfWidth, fullCutDepth, disperses: true, mask: DigMask.Strip);
            Assert.That(site.State.Dig(site.State.NextCommandId, cut, site.Stock).Result, Is.EqualTo(DigResult.Dug));
            site.RebuildAll();
            yield return WaitFor(() => Mathf.Abs(body.bounds.min.y - (ground.y - fullCutDepth)) < 0.025f,
                "The dropped chest did not settle on the new excavation surface.");
        }

        [UnityTest]
        public IEnumerator LegacyWorldSaveKeepsPitAndMassButRequiresHardArtifactCoverToBreak()
        {
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-excavation-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            foreach (var profile in new[] { DigProfileChoice.A, DigProfileChoice.B })
            {
                DigProfileArgument.Select(profile);
                yield return LoadScene();
                var manager = Find<SaveManager>();
                manager.SaveOnExit();
                string path = Path.Combine(saveRoot, manager.WorldId, SaveFileStore.MainFile);
                SaveData fixture = SaveData.ParseJson(File.ReadAllText(path));

                ExcavationGrid current = site.State.Grid;
                var surface = new int[current.SamplesX * current.SamplesZ];
                var floor = new int[surface.Length];
                for (int z = 0; z < current.SamplesZ; z++)
                for (int x = 0; x < current.SamplesX; x++)
                {
                    surface[current.Index(x, z)] = current.BaseMm(x, z);
                    floor[current.Index(x, z)] = current.FloorMm(x, z);
                }
                var oldGrid = new ExcavationGrid(current.ChunksX, current.ChunksZ, current.SpacingMm, surface, floor);
                var oldState = new ExcavationState(site.RegionId, site.State.GridVersion, oldGrid,
                    site.State.DensityKgPerM3, site.State.ProfileId, site.Profile.SlopePercent);
                var stock = new SedimentStock(site.Stock.CapacityGrams);
                Vector3 local = ExcavationTool.HardProbeOffset;
                var shovel = site.Profile.Brush(ExcavationToolMode.Press, local.x, local.z);
                Assert.That(oldState.Dig(oldState.NextCommandId, shovel, stock).Result, Is.EqualTo(DigResult.Dug));
                Assert.That(stock.DepositAll(), Is.Positive);
                for (int i = 0; i < 100 && oldGrid.SampleHeight(local.x, local.z) > -0.30f; i++)
                    Assert.That(oldState.Dig(oldState.NextCommandId, shovel, stock).Result, Is.EqualTo(DigResult.Dug));
                float legacyHeight = oldGrid.SampleHeight(local.x, local.z);
                Assert.That(legacyHeight, Is.LessThanOrEqualTo(-0.30f));
                Assert.That(stock.Grams, Is.Positive);
                fixture.schemaVersion = 3;
                fixture.excavationRegions = null;
                fixture.playerStates[0].sediment = null;
                fixture.excavation = oldState.Capture(stock, null);
                string json = Regex.Replace(JsonUtility.ToJson(fixture),
                    ",\"(?:brokenRocks|damagedRocks|dispersedGrams)\":(?:null|\\[\\]|0)", "");
                Assert.That(json, Does.Not.Contain("\"brokenRocks\""));
                Assert.That(json, Does.Not.Contain("\"damagedRocks\""));
                Assert.That(json, Does.Not.Contain("\"dispersedGrams\""));
                File.WriteAllText(path, json);

                yield return LoadScene();
                Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain), profile.ToString());
                Vector3 point = site.transform.position + local;
                Assert.That(HeightAt(point) - point.y, Is.EqualTo(legacyHeight).Within(0.001f));
                Assert.That(site.Stock.Grams, Is.EqualTo(stock.Grams));
                Assert.That(site.Stock.DepositedGrams, Is.EqualTo(stock.DepositedGrams));
                Assert.That(site.State.Remainder, Is.EqualTo(oldState.Remainder));
                BuriedExcavationObject artifact = BuriedItems().Single(item =>
                    item.GetComponent<SalvageObject>().SalvageId == HardLayerArtifactId);
                Bounds bounds = artifact.GetComponent<Collider>().bounds;
                Assert.That(site.ExposedFraction(bounds, bounds.max.y), Is.GreaterThanOrEqualTo(0.6f));
                Assert.That(artifact.IsExposed, Is.False);
                Assert.That(artifact.GetComponent<SalvageObject>().enabled, Is.False);

                yield return SelectTool(ExcavationToolKind.Drill);
                yield return DrillRockCovers(new[] { HardLayerCover() });
                yield return WaitFor(() => artifact.IsExposed, "The cleared legacy pit still needs its drill cover removed.");
                Assert.That(site.Stock.Grams, Is.EqualTo(stock.Grams));
                Assert.That(HeightAt(point) - point.y, Is.EqualTo(legacyHeight).Within(0.001f));
            }
        }

        [UnityTest]
        public IEnumerator RockSaveValidationChecksAuthoredIdsDamageAndEveryCover()
        {
            ExcavationSaveData data = site.Capture();
            ExcavationRock gate = HardLayerCover();
            data.brokenRocks = new[] { "rock.excavation.unknown" };
            Assert.That(site.IsValidSave(data), Is.False);
            data.brokenRocks = null;
            var damage = new ExcavationRockSaveData { id = "rock.excavation.unknown", hits = 1 };
            data.damagedRocks = new[] { damage };
            Assert.That(site.IsValidSave(data), Is.False);
            damage.id = gate.Id;
            damage.hits = gate.HitPoints - 1;
            Assert.That(site.IsValidSave(data), Is.True);
            damage.hits = gate.HitPoints;
            Assert.That(site.IsValidSave(data), Is.False);
            Assert.Throws<ArgumentException>(() => site.Restore(data));
            damage.hits++;
            Assert.That(site.IsValidSave(data), Is.False);

            data.damagedRocks = null;
            data.exposed = new[] { HardLayerArtifactId };
            Assert.That(site.IsValidSave(data), Is.False);
            data.brokenRocks = new[] { gate.Id };
            Assert.That(site.IsValidSave(data), Is.True);
            data.exposed = new[] { "salvage.excavation.rock" };
            string[] coinIds = CoinCovers().Select(rock => rock.Id).ToArray();
            data.brokenRocks = coinIds.Take(2).ToArray();
            Assert.That(site.IsValidSave(data), Is.False);
            data.brokenRocks = coinIds;
            Assert.That(site.IsValidSave(data), Is.True);
            yield return null;
        }

        [UnityTest]
        public IEnumerator SaveReloadPreservesHeightsSedimentDepositsAndExposedChest()
        {
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-excavation-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
            yield return LoadScene();

            ClearChestFootprint();
            site.RebuildAll();
            Assert.That(chest.enabled, Is.True);
            Find<SedimentDepositZone>().Interact(tool.GetComponent<PlayerInventory>());
            Vector3 sample = At(8f, 8f);
            Assert.That(site.Dig(sample, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            Vector3 chestSample = chest.GetComponent<Collider>().bounds.center;
            float height = HeightAt(sample), chestHeight = HeightAt(chestSample);
            long grams = site.Stock.Grams, deposited = site.Stock.DepositedGrams;
            Assert.That(grams, Is.GreaterThan(0));
            Assert.That(deposited, Is.GreaterThan(0));
            Assert.That(height, Is.LessThan(sample.y));

            SaveManager manager = Find<SaveManager>();
            long sequence = manager.SaveSequence;
            manager.SaveOnExit();
            Assert.That(manager.SaveSequence, Is.GreaterThan(sequence));
            string savePath = Path.Combine(saveRoot, WorldId, SaveFileStore.MainFile);
            SaveData snapshot = SaveData.ParseJson(File.ReadAllText(savePath));
            Assert.That(snapshot.excavationRegions.Single().exposed, Does.Contain(chest.SalvageId));
            yield return LoadScene();

            Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(HeightAt(sample), Is.EqualTo(height).Within(0.001f));
            Assert.That(HeightAt(chestSample), Is.EqualTo(chestHeight).Within(0.001f));
            Assert.That(RayHeight(sample, out _), Is.EqualTo(height).Within(0.01f));
            Assert.That(site.Stock.Grams, Is.EqualTo(grams));
            Assert.That(site.Stock.DepositedGrams, Is.EqualTo(deposited));
            Assert.That(site.IsExposed(chest.SalvageId), Is.True);
            Assert.That(chest.enabled, Is.True);
        }

        [UnityTest]
        public IEnumerator CapacityClipsDigAndDepositStationAllowsMoreAndRequestsSave()
        {
            Vector3 point = At(8f, 8f);
            Assert.That(site.Stock.CapacityGrams, Is.EqualTo(site.Profile.CapacityGrams));
            site.Stock.CapacityGrams = 1000;
            AimAtGround(point);
            yield return TapShovel();
            Assert.That(HeightAt(point), Is.LessThan(point.y));
            Assert.That(site.Stock.Grams, Is.EqualTo(1000), "The first dig should be clipped to remaining capacity.");
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Full));
            long grams = site.Stock.Grams;
            float height = HeightAt(point);
            yield return new WaitForSeconds(site.IntervalSeconds(tool.Shovel));
            yield return TapShovel();
            Assert.That(HeightAt(point), Is.EqualTo(height));
            Assert.That(site.Stock.Grams, Is.EqualTo(grams));

            int saves = 0;
            tool.GetComponent<PlayerInventory>().SaveRequested += () => saves++;
            SedimentDepositZone deposit = Find<SedimentDepositZone>();
            yield return UseStation(deposit);
            Assert.That(saves, Is.EqualTo(1));
            Assert.That(site.Stock.Grams, Is.Zero);
            Assert.That(site.Stock.DepositedGrams, Is.EqualTo(grams));

            AimAtGround(point);
            yield return TapShovel();
            Assert.That(HeightAt(point), Is.LessThan(height));
        }

        private void VacuumUntilExposed(BuriedExcavationObject item, Bounds bounds, bool sweep)
        {
            bool firstDiscovery = item.Loot is ExcavationLoot.Coin or ExcavationLoot.Chest;
            if (!firstDiscovery)
                site.Stock.DepositAll();
            float spacing = site.State.Grid.Spacing;
            Vector3[] offsets = sweep
                ? new[] { Vector3.zero, Vector3.right * spacing, Vector3.forward * spacing,
                    Vector3.left * spacing, Vector3.back * spacing }
                : new[] { Vector3.zero };
            for (int tick = 0; tick < 2400 && !item.IsExposed; tick++)
            {
                if (!site.State.HasDigCapacity(site.Stock))
                {
                    Assert.That(firstDiscovery, Is.False, $"Sediment capacity reached before uncovering {item.name}.");
                    site.Stock.DepositAll();
                }
                Vector3 target = bounds.center + offsets[tick % offsets.Length];
                Assert.That(site.Dig(target, tool.Vacuum).Result, Is.EqualTo(DigResult.Dug), item.name);
                if (tick == 0)
                {
                    Assert.That(site.IsPublished(bounds), Is.False, item.name);
                    Assert.That(item.IsExposed, Is.False, item.name);
                    site.RebuildAll();
                    Assert.That(item.IsExposed, Is.False, $"One tick cannot uncover {item.name}.");
                }
                else if ((tick + 1) % 20 == 0)
                    site.RebuildAll();
            }
            Assert.That(item.IsExposed, Is.True, $"The vacuum did not uncover {item.name}.");
        }

        private IEnumerator SelectTool(ExcavationToolKind kind)
        {
            for (int i = 0; i < 4 && tool.ActiveTool.kind != kind; i++)
                yield return TapKey(Key.R);
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(kind));
        }

        private ExcavationRock[] CoinCovers() => site.GetComponentsInChildren<ExcavationRock>()
            .Where(rock => rock.Id != HardLayerCoverId).ToArray();

        private ExcavationRock HardLayerCover() => site.GetComponentsInChildren<ExcavationRock>()
            .Single(rock => rock.Id == HardLayerCoverId);

        private IEnumerator DropChestOnFlatSand()
        {
            ClearChestFootprint();
            site.RebuildAll();
            Assert.That(chest.enabled, Is.True);
            Assert.That(carrier.TryGrab(chest), Is.EqualTo(SalvageResult.Success));
            Vector3 ground = At(8f, 8f);
            PlaceHoldPoint(ground + Vector3.up * 0.9f);
            yield return WaitFor(() => Vector3.Distance(chest.transform.position, carrier.HoldPoint) < 0.01f,
                "The carried chest did not follow the diver.", 5f);
            carrier.Release();
            Collider body = chest.GetComponent<Collider>();
            yield return WaitFor(() => Mathf.Abs(body.bounds.min.y - ground.y) < 0.001f, "The dropped chest did not settle.");
            yield return null;
        }

        private IEnumerator UncoverWithHeldTool(BuriedExcavationObject item, ExcavationToolKind kind, Vector3 offset)
        {
            yield return SelectTool(kind);
            AimAtGround(site.transform.position + offset);
            TriggerDown(true);
            yield return WaitFor(() => item.IsExposed, $"The {kind} should uncover {item.name}.", 5f);
            TriggerDown(false);
            yield return null;
        }

        private IEnumerator DrillRockCovers(ExcavationRock[] rocks)
        {
            Assert.That(tool.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Drill));
            float heldSeconds = 0f;
            foreach (ExcavationRock rock in rocks)
            {
                Assert.That(rock.gameObject.activeSelf, Is.True, $"{rock.Id} broke while aimed at another rock.");
                Collider body = rock.GetComponent<Collider>();
                AimAtGround(body.bounds.center);
                yield return null;
                Assert.That(Physics.Raycast(view.position, view.forward, out RaycastHit hit, tool.ActiveTool.reach,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore), Is.True, $"{rock.Id} is out of reach.");
                Assert.That(hit.collider, Is.SameAs(body), $"{rock.Id} must be the first solid hit.");
                Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Diggable), rock.Id);

                float start = Time.time;
                TriggerDown(true);
                yield return WaitFor(() => site.State.HitsOnRock(rock.Id) > 0,
                    $"{rock.Id} should take damage from a fresh RT press.", 0.5f);
                yield return WaitFor(() => !rock.gameObject.activeSelf,
                    $"The drill should break {rock.Id} ({rock.HitPoints} HP).", 5f - (Time.time - start));
                heldSeconds += Time.time - start;
                Assert.That(site.State.IsRockBroken(rock.Id), Is.True, rock.Id);
                TriggerDown(false);
                yield return null;
            }
            Assert.That(heldSeconds, Is.LessThanOrEqualTo(5f), "One full drill hold per rock should take at most five seconds total.");
        }

        private void ClearChestFootprint()
        {
            Bounds bounds = chest.GetComponent<Collider>().bounds;
            Vector3 at = bounds.center;
            float halfWidth = Mathf.Max(bounds.extents.x, bounds.extents.z);
            // Prepare enough clearance for the whole collider without waiting through hundreds of player ticks.
            for (int i = 0; i < 80 && HeightAt(at) > bounds.max.y - 0.2f; i++)
            {
                site.Stock.DepositAll();
                Assert.That(site.Dig(at, halfWidth + 0.6f, 0.16f).Result, Is.EqualTo(DigResult.Dug));
            }
        }

        private IEnumerator UseStation(Component station)
        {
            Vector3 at = station.GetComponent<Collider>().bounds.center;
            AimAt(at, at + Vector3.back * 2f);
            yield return null;
            Assert.That(interactor.Current, Is.SameAs(station));
            yield return TapKey(Key.E);
        }

        private void PlaceHoldPoint(Vector3 point)
        {
            Vector3 eye = point + Vector3.up * 0.85f - Vector3.forward * 1.8f;
            AimAt(eye + Vector3.forward, eye);
        }

        private void AimAtGround(Vector3 point) => AimAt(point, point + new Vector3(0f, 1.9f, -0.15f));

        private void AimAt(Vector3 target, Vector3 eye)
        {
            controller.enabled = false;
            controller.transform.position += eye - view.position;
            view.rotation = Quaternion.LookRotation(target - eye);
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private T Find<T>() where T : Component => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>()).Single();

        private BuriedExcavationObject[] BuriedItems() => scene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<BuriedExcavationObject>()).ToArray();

        private Vector3 At(float x, float z) => site.transform.position + new Vector3(x, 0f, z);

        private float HeightAt(Vector3 point)
        {
            Assert.That(site.TryGroundHeight(point, out float y), Is.True);
            return y;
        }

        private MeshCollider GetChunk(int index)
        {
            int columns = site.State.Grid.ChunksX;
            return site.transform.Find($"Excavation Chunk {index % columns},{index / columns}").GetComponent<MeshCollider>();
        }

        private static float VertexY(MeshCollider chunk, int x, int z)
        {
            Mesh mesh = chunk.sharedMesh;
            return chunk.transform.TransformPoint(mesh.vertices[z * (ExcavationGrid.ChunkCells + 1) + x]).y;
        }

        private static float RayHeight(Vector3 at, out Collider ground)
        {
            // The diver hovers above the target; only the ground below counts.
            RaycastHit[] hits = Physics.RaycastAll(at + Vector3.up * 2f, Vector3.down, 5f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider is CharacterController)
                    continue;
                ground = hit.collider;
                return hit.point.y;
            }
            Assert.Fail("No ground below the probe point.");
            ground = null;
            return 0f;
        }

        private void MouseDown(bool down) => InputSystem.QueueStateEvent(mouse,
            down ? new MouseState().WithButton(MouseButton.Left) : new MouseState());

        private void TriggerDown(bool down) => InputSystem.QueueStateEvent(gamepad, new GamepadState
        {
            rightTrigger = down ? 1f : 0f
        });

        private IEnumerator TapShovel()
        {
            MouseDown(true);
            yield return null;
            MouseDown(false);
            yield return new WaitForSeconds(site.IntervalSeconds(tool.Shovel));
        }

        private IEnumerator TapGamepad(GamepadButton button)
        {
            InputSystem.QueueStateEvent(gamepad, new GamepadState().WithButton(button));
            yield return null;
            InputSystem.QueueStateEvent(gamepad, new GamepadState());
            yield return null;
        }

        private IEnumerator TapKey(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private static IEnumerator WaitFor(Func<bool> condition, string failure, float seconds = 2f)
        {
            float deadline = Time.time + seconds;
            while (!condition() && Time.time < deadline)
                yield return null;
            Assert.That(condition(), Is.True, failure);
        }
    }

    public sealed class ExcavationTestGamepad : Gamepad
    {
        public Vector2 Motors { get; private set; }

        public override void SetMotorSpeeds(float lowFrequency, float highFrequency) =>
            Motors = new Vector2(lowFrequency, highFrequency);
    }
}
#endif
