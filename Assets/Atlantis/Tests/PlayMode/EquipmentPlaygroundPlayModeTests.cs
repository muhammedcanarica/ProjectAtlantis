#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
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

namespace Atlantis.Tests.PlayMode
{
    public sealed class EquipmentPlaygroundPlayModeTests
    {
        private const string GrowthFlag = "-atlantisGrowthLevel";
        private const string PitchFlag = "-atlantisProbePitch";
        private const string SedimentToolFlag = SedimentLoopProbe.ToolArgument;
        private const string AudioFlag = EquipmentProbe.GrowthAudioArgument;

        [TestCase(GrowthFlag)]
        [TestCase(GrowthFlag + "=4")]
        [TestCase(PitchFlag)]
        [TestCase(PitchFlag + "=45")]
        [TestCase(AudioFlag)]
        [TestCase(AudioFlag + "=2")]
        public void StrayProbeOptionDisablesDefaultSaveRoot(string option)
        {
            Assert.That(EquipmentProbe.Requested(new[] { option }), Is.True);
            Assert.That(SaveManager.ResolveSaveRoot(new[] { option }, Path.GetTempPath()), Is.Null);
            Assert.That(EquipmentProbe.Requested(new[] { "-atlantisSaveRoot", "x" }), Is.False);
        }

        [Test]
        public void MalformedSedimentProbeSyntaxIsRejectedBeforeSavesOpen()
        {
            Assert.That(SedimentLoopProbe.TryParseSyntax(new[] { "-atlantisSedimentProbe", "3000", "1" }, out _, out _), Is.True);
            Assert.That(SedimentLoopProbe.TryParseSyntax(new[] { "-atlantisSedimentProbe=420" }, out _, out _), Is.False);
            Assert.That(SedimentLoopProbe.TryParseSyntax(new[] { "-atlantisSedimentProbe", "0", "1" }, out _, out _), Is.False);
        }

        [Test]
        public void SaveManagerKeepsMalformedOrGrowthSedimentProbesReadOnly()
        {
            Assert.That(SaveManager.SedimentProbeIsReadOnly(new[] { "-atlantisSedimentProbe=420", "-atlantisSaveRoot", "x" }), Is.True);
            Assert.That(SaveManager.SedimentProbeIsReadOnly(new[] { "-atlantisSedimentProbe", "3000", "1", "-atlantisGrowthLevel", "2" }), Is.True);
            Assert.That(SaveManager.SedimentProbeIsReadOnly(new[] { "-atlantisSedimentProbe", "3000", "1" }), Is.False);
        }

        [TestCase("shovel", ExcavationToolKind.Shovel)]
        [TestCase("vacuum", ExcavationToolKind.Vacuum)]
        public void SedimentToolSelectsToolInReadOnlySession(string value, ExcavationToolKind expected)
        {
            var args = new[] { SceneArgument.SedimentProbeArgument, "3000", "1", SedimentToolFlag, value };
            Assert.That(SedimentLoopProbe.TryParseTool(args, out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(expected));
            Assert.That(SaveManager.SedimentProbeIsReadOnly(args), Is.True);
        }

        [TestCase(SedimentToolFlag)]
        [TestCase(SedimentToolFlag + "=vacuum")]
        [TestCase(SedimentToolFlag, "drill")]
        [TestCase(SedimentToolFlag, "Vacuum")]
        [TestCase(SedimentToolFlag, "shovel", SedimentToolFlag, "vacuum")]
        [TestCase(SedimentToolFlag, "vacuum", SedimentToolFlag + "=vacuum")]
        public void SedimentToolRejectsMalformedOptions(params string[] options)
        {
            var args = new[] { SceneArgument.SedimentProbeArgument, "3000", "1" }.Concat(options).ToArray();
            Assert.That(SedimentLoopProbe.TryParseTool(args, out _), Is.False);
            Assert.That(SaveManager.SedimentProbeIsReadOnly(args), Is.True);
        }

        [Test]
        public void StraySedimentToolIsRejectedBeforeSavesOpen()
        {
            var args = new[] { SedimentToolFlag, "vacuum" };
            Assert.That(SedimentLoopProbe.Requested(args), Is.True);
            Assert.That(SedimentLoopProbe.TryParseTool(args, out _), Is.False);
            Assert.That(SaveManager.SedimentProbeIsReadOnly(args), Is.True);
            Assert.That(SaveManager.ResolveSaveRoot(args, Path.GetTempPath()), Is.Null);
        }

        [TestCase("2", 2)]
        [TestCase("3", 3)]
        public void GrowthAudioAcceptsCoralGardensCrabPurchaseLevels(string value, int expected)
        {
            var args = new[] { AudioFlag, value };
            Assert.That(EquipmentProbe.Requested(args), Is.True);
            Assert.That(EquipmentProbe.TryParseGrowthAudio(args, out int level), Is.True);
            Assert.That(level, Is.EqualTo(expected));
            Assert.That(EquipmentProbe.TryParseGrowthAudio(
                new[] { SceneArgument.EquipmentProbeArgument, "shovel", AudioFlag, value }, out _), Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void GrowthAudioRequiresTheChimeEvenWhenAnotherCueIsAudible(bool playChime)
        {
            AudioClip chime = ProceduralAudio.CreatureGrowth;
            AudioClip coin = ProceduralAudio.Coin;
            int rate = chime.frequency;
            int purchaseFrame = rate / 10;
            int chimeFrame = purchaseFrame + rate / 20;
            const int channels = 2;
            var mixed = new float[rate * channels];
            AddCue(coin, purchaseFrame, 0.25f);
            if (playChime)
                AddCue(chime, chimeFrame, 0.6f);

            int onset = GrowthAudioCapture.FindChime(mixed, rate, channels, rate, chime, purchaseFrame, out _);
            Assert.That(onset, playChime ? Is.EqualTo(chimeFrame).Within(1) : Is.EqualTo(-1));

            void AddCue(AudioClip clip, int start, float gain)
            {
                var cue = new float[clip.samples];
                Assert.That(clip.GetData(cue, 0), Is.True);
                for (int i = 0; i < cue.Length; i++)
                    for (int channel = 0; channel < channels; channel++)
                        mixed[(start + i) * channels + channel] += cue[i] * gain;
            }
        }

        [Test]
        public void GrowthAudioRejectsAChimeThatStartedBeforeThePurchase()
        {
            AudioClip chime = ProceduralAudio.CreatureGrowth;
            AudioClip coin = ProceduralAudio.Coin;
            int rate = chime.frequency;
            int purchaseFrame = rate / 10;
            const int channels = 2;
            var mixed = new float[rate * channels];
            Add(chime, purchaseFrame - rate / 100, 0.6f);
            Add(coin, purchaseFrame, 0.25f);
            Assert.That(GrowthAudioCapture.FindChime(mixed, rate, channels, rate, chime, purchaseFrame, out _), Is.EqualTo(-1));

            void Add(AudioClip clip, int start, float gain)
            {
                var cue = new float[clip.samples];
                Assert.That(clip.GetData(cue, 0), Is.True);
                for (int i = 0; i < cue.Length && start + i < rate; i++)
                    for (int channel = 0; channel < channels; channel++)
                        mixed[(start + i) * channels + channel] += cue[i] * gain;
            }
        }

        [TestCase(AudioFlag)]
        [TestCase(AudioFlag + "=2")]
        [TestCase(AudioFlag, "1")]
        [TestCase(AudioFlag, "4")]
        [TestCase(AudioFlag, "2.5")]
        [TestCase(AudioFlag, "2", AudioFlag, "3")]
        [TestCase(AudioFlag, "2", AudioFlag + "=3")]
        [TestCase(AudioFlag, "2", GrowthFlag, "3")]
        [TestCase(AudioFlag, "2", SceneArgument.EquipmentProbeArgument, "vacuum")]
        [TestCase(AudioFlag, "2", SceneArgument.SedimentProbeArgument, "3000", "1")]
        public void GrowthAudioRejectsInvalidLevelsAndConflictingProbes(params string[] args)
        {
            Assert.That(EquipmentProbe.TryParseGrowthAudio(args, out _), Is.False);
            Assert.That(SaveManager.ResolveSaveRoot(args, Path.GetTempPath()), Is.Null);
        }

        [Test]
        public void ProbePitchRejectsAnyStartPoseArgument()
        {
            Assert.That(EquipmentProbe.PitchConflictsWithStartPose(new[] { "-atlantisProbePitch", "45", "-atlantisStartAt", "0,-5,0,0,20" }), Is.True);
            Assert.That(EquipmentProbe.PitchConflictsWithStartPose(new[] { "-atlantisProbePitch", "45", "-atlantisStartAt=0,-5,0,0,20" }), Is.True);
            Assert.That(EquipmentProbe.PitchConflictsWithStartPose(new[] { "-atlantisProbePitch", "45" }), Is.False);
        }

        [TestCase("1", 1)]
        [TestCase("2", 2)]
        [TestCase("3", 3)]
        public void GrowthLevelIsAcceptedByTheSedimentAndEquipmentProbes(string value, int expected)
        {
            var sediment = new[] { SceneArgument.SedimentProbeArgument, "420", "4", GrowthFlag, value };
            var equipment = new[] { SceneArgument.EquipmentProbeArgument, "vacuum", GrowthFlag, value };
            Assert.That(SedimentLoopProbe.Requested(sediment), Is.True);
            Assert.That(EquipmentProbe.Requested(sediment), Is.False);
            Assert.That(EquipmentProbe.RequestsGrowthLevel(sediment), Is.True);
            Assert.That(EquipmentProbe.Requested(equipment), Is.True);
            foreach (var args in new[] { sediment, equipment })
            {
                Assert.That(EquipmentProbe.TryParseGrowthLevel(args, out int level, out string error), Is.True, error);
                Assert.That(level, Is.EqualTo(expected));
            }
        }

        [TestCase(GrowthFlag)]
        [TestCase(GrowthFlag + "=2")]
        [TestCase(GrowthFlag, "0")]
        [TestCase(GrowthFlag, "4")]
        [TestCase(GrowthFlag, "2.5")]
        [TestCase(GrowthFlag, "2", GrowthFlag, "3")]
        [TestCase(GrowthFlag, "2", GrowthFlag + "=3")]
        public void GrowthLevelRejectsInvalidOrRepeatedValues(params string[] args)
        {
            Assert.That(EquipmentProbe.TryParseGrowthLevel(args, out _, out string error), Is.False);
            Assert.That(error, Does.Contain(GrowthFlag));
        }

        [TestCase("0", 0f)]
        [TestCase("45", 45f)]
        [TestCase("45.5", 45.5f)]
        [TestCase("90", 90f)]
        public void ProbePitchAcceptsInvariantDegrees(string value, float expected)
        {
            Assert.That(EquipmentProbe.TryParsePitch(new[] { PitchFlag, value }, out float? pitch), Is.True);
            Assert.That(pitch, Is.EqualTo(expected));
        }

        [TestCase(PitchFlag)]
        [TestCase(PitchFlag + "=45")]
        [TestCase(PitchFlag, "-0.1")]
        [TestCase(PitchFlag, "90.1")]
        [TestCase(PitchFlag, "45,5")]
        [TestCase(PitchFlag, "NaN")]
        [TestCase(PitchFlag, "Infinity")]
        [TestCase(PitchFlag, "45", PitchFlag, "60")]
        [TestCase(PitchFlag, "45", PitchFlag + "=60")]
        public void ProbePitchRejectsInvalidOrRepeatedValues(params string[] args)
        {
            Assert.That(EquipmentProbe.TryParsePitch(args, out _), Is.False);
        }

        [Test]
        public void AbsentProbeOptionsLeaveTheDefaults()
        {
            Assert.That(EquipmentProbe.TryParseGrowthLevel(Array.Empty<string>(), out int level, out _), Is.True);
            Assert.That(level, Is.Zero);
            Assert.That(EquipmentProbe.TryParsePitch(Array.Empty<string>(), out float? pitch), Is.True);
            Assert.That(pitch, Is.Null);
            Assert.That(SedimentLoopProbe.TryParseTool(Array.Empty<string>(), out var kind), Is.True);
            Assert.That(kind, Is.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(EquipmentProbe.TryParseGrowthAudio(Array.Empty<string>(), out int audioLevel), Is.True);
            Assert.That(audioLevel, Is.Zero);
        }

        private const string SceneFolder = "Assets/Atlantis/Scenes/";
        private const string Playground = SceneFolder + EquipmentPlayground.SceneName + ".unity";
        private const string Coral = SceneFolder + "Prototype_CoralGardens.unity";
        private static readonly int[] Slots = Enumerable.Range(0, EquipmentPlayground.StationCount).ToArray();
        private static readonly float[] CrabBiteDistances = { 0.5f, 1.5f, 2.8f };
        private static readonly int[] CreatureLevels = { 1, 2, 3 };
        // The review angles from ATL-D06.2.1; the game caps the look-down pitch at 85°.
        private static readonly float[] HoldPitches = { 0f, 45f, 67f, 85f };
        private static readonly int[] CreatureSlots = { 0, 1 };
        private static readonly (int Slot, int Level, int Litres)[] LegacyCompanionCapacities =
        {
            (0, 4, 300), (0, 5, 1500), (1, 4, 600), (1, 5, 3000)
        };
        private static readonly bool[] CrabLongFrameCases = { false, true };
        private static readonly Vector3 RideLedgeStart = new(-1f, EquipmentPlayground.FloorY + 0.025f, 0f);
        private readonly PlayModeInputSettings inputSettings = new();
        private InputActionAsset actions;
        private InputDevice[] previousDevices;
        private Keyboard keyboard;
        private Mouse mouse;
        private Gamepad pad;
        private Scene scene;
        private Scene additiveScene;
        private PlayerInventory player;
        private SaveManager saves;
        private string root, previousRoot;
        private float previousCaptureDelta, previousScale;
        private CursorLockMode previousLock;
        private bool previousVisibility;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            previousCaptureDelta = Time.captureDeltaTime;
            previousScale = Time.timeScale;
            previousLock = Cursor.lockState;
            previousVisibility = Cursor.visible;
            Time.captureDeltaTime = 1f / 30f;
            Time.timeScale = 1f;
            previousRoot = SaveManager.TestSaveRoot;
            root = Path.Combine(Path.GetTempPath(), $"Atlantis-D03-Playground-{Guid.NewGuid():N}");
            SaveManager.TestSaveRoot = root;
            actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>("Assets/Atlantis/Player/Input/AtlantisControls.inputactions");
            previousDevices = actions.devices?.ToArray();
            inputSettings.Apply();
            keyboard = inputSettings.AddDevice<Keyboard>();
            mouse = inputSettings.AddDevice<Mouse>();
            pad = inputSettings.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { keyboard, mouse, pad };
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            bool mainLoaded = scene.IsValid() && scene.isLoaded;
            bool additiveLoaded = additiveScene.IsValid() && additiveScene.isLoaded;
            if (mainLoaded || additiveLoaded)
            {
                Scene empty = SceneManager.CreateScene("Equipment Playground Test Cleanup");
                SceneManager.SetActiveScene(empty);
                if (additiveLoaded)
                    yield return SceneManager.UnloadSceneAsync(additiveScene);
                if (mainLoaded)
                    yield return SceneManager.UnloadSceneAsync(scene);
            }

            actions.devices = previousDevices;
            InputSystem.RemoveDevice(pad);
            InputSystem.RemoveDevice(mouse);
            InputSystem.RemoveDevice(keyboard);
            inputSettings.Restore();
            Time.captureDeltaTime = previousCaptureDelta;
            Time.timeScale = previousScale;
            Cursor.lockState = previousLock;
            Cursor.visible = previousVisibility;
            SaveManager.TestSaveRoot = previousRoot;
            if (Directory.Exists(root))
                Directory.Delete(root, recursive: true);
        }

        [UnityTest]
        public IEnumerator CompletesAndResetsStationThroughInput([ValueSource(nameof(Slots))] int slot)
        {
            yield return Load(Playground);
            EquipmentPracticeStation[] all = InScene<EquipmentPracticeStation>();
            Assert.That(all.Select(station => station.Slot), Is.EquivalentTo(Slots));
            EquipmentPracticeStation station = all.Single(candidate => candidate.Slot == slot);
            Assert.That(station.Patch.TryGroundHeight(station.Position, out float initialHeight), Is.True);
            Vector3[] positions = station.Targets.Select(target => target.transform.position).ToArray();

            var run = new EquipmentPlaygroundRun(player, keyboard, mouse);
            yield return run.Run(slot, reset: true);

            Assert.That(run.Completed, Is.True, run.Failure);
            Assert.That(run.Reset, Is.True, run.Failure);
            Assert.That(station.Patch.TryGroundHeight(station.Position, out float resetHeight), Is.True);
            Assert.That(resetHeight, Is.EqualTo(initialHeight).Within(0.001f));
            Assert.That(station.Patch.Stock.Grams, Is.Zero);
            Assert.That(station.Patch.Stock.DispersedGrams, Is.Zero);
            Assert.That(player.GetComponent<DiverEquipment>().Towed, Is.Null);
            for (int i = 0; i < positions.Length; i++)
                Assert.That(Vector3.Distance(station.Targets[i].transform.position, positions[i]), Is.LessThan(0.12f));
            foreach (ExcavationRock rock in station.Patch.GetComponentsInChildren<ExcavationRock>(true))
                Assert.That(rock.gameObject.activeSelf, Is.True);
            if (slot == 2)
                Assert.That(InScene<EquipmentPracticeStatue>().Single().CleanSections, Is.Zero);
            Assert.That(all.Where(candidate => candidate != station).All(candidate =>
                candidate.ResetCount == 0 && candidate.Patch.State.LastCommandId == 0), Is.True);
        }

        [UnityTest]
        public IEnumerator AtlanteanBodyUsesLocalHeadCullingAndEyeDepthForBubble()
        {
            yield return Load(Playground);
            var control = player.GetComponent<AtlanteanPlayerVisual>();
            var character = control.Character;
            var camera = player.GetComponentInChildren<Camera>();
            int head = LayerMask.NameToLayer(AtlanteanPlayerVisual.HeadLayer);
            Assert.That(head, Is.GreaterThanOrEqualTo(8));
            Assert.That(camera.cullingMask & (1 << head), Is.Zero);
            Assert.That(player.GetComponentsInChildren<Camera>().Length, Is.EqualTo(1));
            Assert.That(player.GetComponentsInChildren<AtlanteanCharacter>().Length, Is.EqualTo(1));
            Assert.That(player.transform.InverseTransformPoint(camera.transform.position).y, Is.EqualTo(0.7f).Within(0.01f));

            var vitals = player.GetComponent<PlayerVitals>();
            var capsule = player.GetComponent<CharacterController>();
            player.GetComponent<PlayerSwimController>().enabled = false;
            capsule.enabled = false;
            vitals.FreezeVitals = true;
            float water = vitals.Vitals.Settings.waterSurfaceY;
            float refillDepth = vitals.Vitals.Settings.surfaceRefillDepth;
            player.transform.position = new Vector3(0f, water - refillDepth - 0.06f, 0f);
            yield return null;
            Assert.That(vitals.Depth, Is.GreaterThan(refillDepth));
            Assert.That(camera.transform.position.y, Is.GreaterThan(water));
            Assert.That(character.Bubble.activeSelf, Is.False);
            player.transform.position += Vector3.up * (water - camera.transform.position.y - 0.03f);
            yield return null;
            Assert.That(camera.transform.position.y, Is.LessThan(water));
            Assert.That(character.Bubble.activeSelf, Is.True);
        }

        [UnityTest]
        public IEnumerator AtlanteanFeetMeetTheDeckFromASideCamera()
        {
            yield return Load(Playground);
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            var capsule = player.GetComponent<CharacterController>();
            player.GetComponent<PlayerSwimController>().enabled = false;
            var vitals = player.GetComponent<PlayerVitals>();
            vitals.FreezeVitals = true;
            capsule.enabled = false;
            Vector3 deckTop = new(player.transform.position.x, vitals.Vitals.Settings.waterSurfaceY + 2f,
                player.transform.position.z);
            var deck = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deck.transform.SetPositionAndRotation(deckTop - Vector3.up * 0.25f, Quaternion.identity);
            deck.transform.localScale = new Vector3(3f, 0.5f, 3f);
            player.transform.position = deckTop - Vector3.up * (capsule.center.y - capsule.height * 0.5f);

            var side = new GameObject("Deck side camera").AddComponent<Camera>();
            side.enabled = false;
            side.orthographic = true;
            side.orthographicSize = 1.1f;
            side.transform.SetPositionAndRotation(deckTop + player.transform.right * 3f + Vector3.up,
                Quaternion.LookRotation(-player.transform.right));
            for (int frame = 0; frame < 10; frame++)
                yield return null;

            var mesh = new Mesh();
            try
            {
                var skin = body.GetComponentsInChildren<SkinnedMeshRenderer>().Single(renderer =>
                    renderer.name == "Body_Clothing_Hands");
                skin.BakeMesh(mesh);
                float sole = mesh.vertices.Min(vertex => side.WorldToViewportPoint(skin.transform.TransformPoint(vertex)).y);
                float floor = side.WorldToViewportPoint(deckTop).y;
                Assert.That(sole, Is.EqualTo(floor).Within(0.035f), "The rendered soles should meet the deck in side view.");
            }
            finally
            {
                UnityEngine.Object.Destroy(mesh);
                UnityEngine.Object.Destroy(side.gameObject);
                UnityEngine.Object.Destroy(deck);
            }
        }

        [UnityTest]
        public IEnumerator CreatureToolsFollowTapHoldReleaseSwitchAndWheel()
        {
            yield return Load(Playground);
            var dig = player.GetComponent<ExcavationTool>();
            var input = player.GetComponent<PlayerInputReader>();
            var swim = player.GetComponent<PlayerSwimController>();
            swim.enabled = false;
            var camera = player.GetComponentInChildren<Camera>();
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            var crab = Creature("Tool_Crab");
            var snail = Creature("Tool_Snail");
            CreatureToolVisual previousTool = null;
            Assert.That(dig.EquipmentSlotName(0), Is.EqualTo("Kazıcı Yengeç · Sv 1"));
            Assert.That(dig.EquipmentSlotName(1), Is.EqualTo("Emici Salyangoz · Sv 1"));

            AimAtStation(0);
            yield return WaitForClip(crab, "Equip");
            // The hold is camera-relative and posed in LateUpdate; let it follow the snapped test view once.
            yield return null;
            Assert.That(snail.gameObject.activeSelf, Is.False);
            AssertGrip(crab);
            AssertSocketInView(crab);
            AimAtPatch(Station(0).Position, Station(0).Patch, eyeHeight: 2.1f);
            swim.enabled = true;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
            for (int i = 0; i < 8; i++)
            {
                yield return null;
                AssertGrip(crab);
            }
            Assert.That(swim.Velocity.sqrMagnitude, Is.GreaterThan(0.04f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            swim.enabled = false;
            AimAtStation(0);
            int bites = 0;
            dig.Dug += (_, _, _) => bites++;
            Use(true);
            yield return WaitForClip(crab, "DigStrike", CheckVisibleGrips);
            AssertSocketInView(crab);
            Use(false);
            for (int i = 0; i < 30 && bites == 0; i++)
            {
                AssertGrip(crab);
                yield return null;
            }
            yield return null; // Let the view sample the bite in LateUpdate.
            Assert.That(bites, Is.EqualTo(1));
            AssertGrip(crab);
            AssertSocketInView(crab);
            yield return WaitForClip(crab, "Idle", CheckVisibleGrips);
            AssertHeldBelowRight(crab);
            Assert.That(bites, Is.EqualTo(1), "Releasing a tap must finish exactly one strike.");
            Use(true);
            yield return WaitForClip(crab, "DigHold", CheckVisibleGrips);
            AssertSocketInView(crab);
            Assert.That(bites, Is.GreaterThanOrEqualTo(2));
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            Use(false);
            AimAtStation(1);
            yield return WaitForClip(snail, "Equip", CheckVisibleGrips);
            Assert.That(body.Rig.IsInTransition(1), Is.True, "The arm states should crossfade across a tool switch.");
            Assert.That(crab.gameObject.activeSelf, Is.False);
            Assert.That(crab.CurrentClip.name, Is.EqualTo("Idle"));
            AssertSocketInView(snail);
            AssertGrip(snail);

            Use(true);
            yield return WaitForClip(snail, "SuckStart", CheckVisibleGrips);
            AssertGrip(snail);
            yield return WaitForClip(snail, "SuckLoop", CheckVisibleGrips);
            var view = player.GetComponentInChildren<DiverViewModel>();
            AssertSocketInView(snail);
            AssertHeldBelowRight(snail);

            var stream = player.transform.Find("Excavation Suction Particles").GetComponent<ParticleSystem>();
            var sand = new ParticleSystem.Particle[stream.main.maxParticles];
            bool entering = false;
            for (int frame = 0; frame < 18 && !entering; frame++)
            {
                Assert.That(view.TryGetExcavationIntake(out Vector3 mouth, out Vector3 forward), Is.True);
                int count = stream.GetParticles(sand);
                for (int i = 0; i < count && !entering; i++)
                    entering = (sand[i].position - mouth).sqrMagnitude < 0.14f * 0.14f &&
                        Vector3.Dot(sand[i].velocity.normalized, -forward) > 0.65f &&
                        sand[i].startSize < 0.028f;
                if (!entering)
                    yield return null;
            }
            Assert.That(entering, Is.True, "Sand near the lips should move into the funnel and shrink.");
            Use(false);
            yield return WaitForClip(snail, "SuckStop");
            Assert.That(stream.particleCount, Is.Zero);
            yield return WaitForClip(snail, "Idle");
            Use(true);
            yield return WaitForClip(snail, "SuckStart");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            yield return null;
            Assert.That(input.IsEquipmentWheelOpen, Is.True);
            Assert.That(dig.EquipmentSlotName(input.HighlightedEquipmentSlot), Is.EqualTo("Emici Salyangoz · Sv 1"));
            Assert.That(snail.gameObject.activeSelf, Is.False);
            Assert.That(snail.CurrentClip.name, Is.EqualTo("Idle"));
            Assert.That(body.Rig.GetLayerWeight(1), Is.InRange(0.01f, 0.99f), "The arms should fade out as the tool is hidden.");
            Use(false);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return WaitForClip(snail, "Equip");

            void AssertGrip(CreatureToolVisual model) => AssertGripAlignment(model, body);

            void CheckVisibleGrips()
            {
                CreatureToolVisual visible = crab.gameObject.activeSelf ? crab : snail.gameObject.activeSelf ? snail : null;
                CheckSampledGrip(visible, ref previousTool, body);
            }

            void AssertSocketInView(CreatureToolVisual model)
            {
                Vector3 socket = camera.WorldToViewportPoint(model.EffectSocket.position);
                Assert.That(socket.z, Is.InRange(camera.nearClipPlane, camera.farClipPlane), model.name);
                Assert.That(socket.x, Is.InRange(0.02f, 0.98f), model.name);
                Assert.That(socket.y, Is.InRange(0.02f, 0.98f), model.name);
            }

            void AssertHeldBelowRight(CreatureToolVisual model)
            {
                Vector3 grip = (model.LeftGrip.position + model.RightGrip.position) * 0.5f;
                Vector3 screen = camera.WorldToViewportPoint(grip);
                Assert.That(screen.x, Is.GreaterThan(0.52f), model.name);
                Assert.That(screen.y, Is.LessThan(0.5f), model.name);
            }
        }

        [UnityTest]
        public IEnumerator CrabClawTurnsToTheAimAndIsVisibleAtRestAndBite([ValueSource(nameof(CreatureLevels))] int level)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            var camera = player.GetComponentInChildren<Camera>();
            var crab = CreatureAtLevel(0, level);
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            AimAtStation(0);
            yield return WaitForClip(crab, "Idle");
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Diggable));
            AssertWorkingEndFacesTarget(camera, crab, dig.AimPoint, 90f);
            AssertGripAlignment(crab, body);
            AssertCrabClawUnoccluded(camera, crab);

            Vector3? bite = null;
            dig.Dug += (_, _, point) => bite = point;
            Use(true);
            for (int frame = 0; frame < 30 && !bite.HasValue; frame++)
                yield return null;
            yield return null;
            Use(false);
            Assert.That(bite.HasValue, Is.True);
            AssertWorkingEndFacesTarget(camera, crab, bite.Value, 30f);
            AssertGripAlignment(crab, body);
            AssertCrabClawUnoccluded(camera, crab);
        }

        [UnityTest]
        public IEnumerator SnailMouthTurnsToTheSandAtSteepAndLevelPitchDuringSuction([ValueSource(nameof(CreatureLevels))] int level)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            var camera = player.GetComponentInChildren<Camera>();
            var snail = CreatureAtLevel(1, level);
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            AimAtStation(1);
            yield return WaitForClip(snail, "Equip");
            Use(true);
            yield return WaitForClip(snail, "SuckLoop");
            Assert.That(dig.IsSuctionActive, Is.True);
            AssertWorkingEndFacesTarget(camera, snail, dig.AimPoint, 30f);
            Assert.That(Vector3.Angle(camera.transform.forward, Vector3.ProjectOnPlane(camera.transform.forward, Vector3.up)),
                Is.InRange(60f, 75f));
            AssertFunnelVisible(dig.AimPoint);
            Assert.That(SuctionParticles().particleCount, Is.Positive);

            // Shallow pitch: a level view has no sand in front, so suction (and the pose that follows it) would stop.
            player.GetComponent<FirstPersonLook>().SetView(player.transform.eulerAngles.y, 45f);
            yield return WaitForClip(snail, "SuckLoop");
            Assert.That(dig.IsSuctionActive, Is.True, "The shallow view must still aim at sand.");
            Assert.That(camera.transform.forward.y, Is.EqualTo(-0.7071f).Within(0.01f));
            // Update has the new hit, but the view model still has to pose the funnel in LateUpdate.
            Vector3 shallowAim = dig.AimPoint;
            yield return null;
            AssertWorkingEndFacesTarget(camera, snail, shallowAim, 30f);
            AssertFunnelVisible(shallowAim);
            Use(false);

            void AssertFunnelVisible(Vector3 aimPoint)
            {
                AssertGripAlignment(snail, body);
                Vector3 screenUp = Vector3.ProjectOnPlane(snail.Rig.transform.up, camera.transform.forward);
                Assert.That(Vector3.Angle(screenUp, camera.transform.up), Is.LessThanOrEqualTo(35f),
                    "The snail should be upright in the camera view during suction.");
                Transform mouth = snail.EffectSocket;
                Vector3 toSand = aimPoint - mouth.position;
                Vector3 toCamera = camera.transform.position - mouth.position;
                float sandAngle = Vector3.Angle(mouth.forward, toSand);
                float cameraAngle = Vector3.Angle(mouth.forward, toCamera);
                float sightSeparation = Vector3.Angle(toSand, toCamera);
                Vector3 grip = camera.WorldToViewportPoint((snail.LeftGrip.position + snail.RightGrip.position) * 0.5f);
                TestContext.WriteLine($"{snail.name} at {camera.transform.eulerAngles.x:F1}°: " +
                    $"sand {sandAngle:F1}°, camera {cameraAngle:F1}°, sight separation {sightSeparation:F1}°, " +
                    $"mouth distance {toCamera.magnitude:F2} m, grip viewport {grip:F3}.");
                Assert.That(sandAngle, Is.LessThan(30f),
                    $"{snail.name} should open toward the sand at {camera.transform.eulerAngles.x:F1} degrees of pitch " +
                    $"(camera angle {cameraAngle:F1}°, sight separation {sightSeparation:F1}°).");
                AssertSnailRimUnoccluded(camera, body, snail);
            }
        }

        [UnityTest]
        public IEnumerator SnailMouthIsInFrameAndTopDownCoverageStaysBelowThirtyPercent()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            var snail = CreatureAtLevel(1, 3);
            var camera = player.GetComponentInChildren<Camera>();
            AimAtStation(1);
            player.GetComponent<FirstPersonLook>().SetViewForEquipmentProbe(player.transform.eulerAngles.y, 88f);
            yield return WaitForClip(snail, "Equip");
            Use(true);
            yield return WaitForClip(snail, "SuckLoop");
            Assert.That(dig.IsSuctionActive, Is.True);

            Vector3 mouth = camera.WorldToViewportPoint(snail.EffectSocket.position);
            Assert.That(mouth.z, Is.GreaterThan(camera.nearClipPlane));
            Assert.That(mouth.x, Is.InRange(0.5f, 0.98f));
            Assert.That(mouth.y, Is.InRange(0.02f, 0.55f));

            var skin = snail.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            try
            {
                skin.BakeMesh(baked);
                var projected = baked.vertices.Select(vertex =>
                    camera.WorldToViewportPoint(skin.transform.TransformPoint(vertex))).ToArray();
                float left = Mathf.Clamp01(projected.Min(vertex => vertex.x));
                float right = Mathf.Clamp01(projected.Max(vertex => vertex.x));
                float bottom = Mathf.Clamp01(projected.Min(vertex => vertex.y));
                float top = Mathf.Clamp01(projected.Max(vertex => vertex.y));
                Assert.That((right - left) * (top - bottom), Is.LessThanOrEqualTo(0.30f),
                    "The projected mesh's bounding rectangle is an upper bound on viewport coverage.");
                Assert.That((left + right) * 0.5f, Is.GreaterThan(0.5f));
                Assert.That((bottom + top) * 0.5f, Is.LessThan(0.5f));
            }
            finally
            {
                UnityEngine.Object.Destroy(baked);
                Use(false);
            }
        }

        [UnityTest]
        public IEnumerator LevelFourCompanionDigsWhileCrabIsHeldAndReloadsHeldWithSediment()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            var station = Station(1);
            CreatureAtLevel(1, 3);
            var growth = player.Content.FindGrowth(ExcavationToolKind.Vacuum);
            var economy = SalvageWorld.Find(scene).Economy;
            Assert.That(growth.TryPurchase(economy, 4), Is.EqualTo(EconomyResult.Success));
            // Mid-size creatures never go to the hand: the slot names the level and points to the field command.
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
            Assert.That(dig.EquipmentSlotLockReason(1), Is.EqualTo(ExcavationTool.FieldOnlyReason));
            Assert.That(dig.EquipmentSlotName(1), Does.Contain("Sv 4"));
            Assert.That(dig.SelectEquipmentSlot(0), Is.True);

            AimAtStation(1);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Follow, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            long primed = actor.Stock.CapacityGrams - 90_000L;
            FillCompanionFromSand(Station(0).Patch.State, actor.Stock, primed);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following));
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
            Assert.That(dig.ActiveTool.kind, Is.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out message), Is.True, message);

            for (int frame = 0; frame < 240 && actor.State != CompanionState.Digging; frame++)
                yield return null;
            Assert.That(actor.State, Is.EqualTo(CompanionState.Digging), actor.Reason);
            Use(true);
            for (int frame = 0; frame < 300 && (actor.State != CompanionState.Waiting || dig.Stock.Grams == 0); frame++)
                yield return null;
            Use(false);
            yield return null;
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(actor.Reason, Is.EqualTo("Dolu"));
            Assert.That(player.LastMessage, Does.Contain("dolu"));
            Assert.That(dig.Stock.Grams, Is.Positive);
            long carried = actor.Stock.Grams;
            long removed = station.Patch.State.RemovedGrams;
            Assert.That(carried, Is.GreaterThan(0));
            Assert.That(carried - primed + dig.Stock.Grams, Is.EqualTo(removed));
            Assert.That(station.Patch.TryPublishedGroundHeight(new Ray(actor.transform.position + Vector3.up, Vector3.down),
                out float ground), Is.True);
            Assert.That(actor.transform.position.y - ground, Is.InRange(0f, 0.06f));

            var vitals = player.GetComponent<PlayerVitals>();
            vitals.ReturnToCheckpoint();
            Physics.SyncTransforms();
            yield return null;
            Assert.That(vitals.IsRefilling, Is.True);
            long sequence = saves.SaveSequence;
            yield return Tap(Key.F5);
            yield return WaitForSave(sequence);
            yield return Load(Playground);
            dig = player.GetComponent<ExcavationTool>();
            actor = dig.Companions.Get(growth.kind);
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            // ATL-C02: a field creature reloads where it was saved and waits there instead of returning to the hand.
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried));

            player.GetComponent<PlayerSwimController>().enabled = false;
            AimAtStation(1);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Follow, out message), Is.True, message);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Recall, out message), Is.True, message);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Returning));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Wait, out message), Is.True, message);
            Physics.SyncTransforms();

            AimAtCompanion(actor);
            long playerBefore = dig.Stock.Grams;
            dig.Stock.CapacityGrams = playerBefore + carried / 2;
            yield return Tap(Key.E);
            Assert.That(dig.Stock.Grams, Is.EqualTo(playerBefore + carried / 2));
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried - carried / 2));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.PickUp, out message), Is.True, message);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(actor.Status, Is.EqualTo("Yanında"));
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
        }

        [UnityTest]
        public IEnumerator CompanionDigOrderReachesBeyondTheHandToolRange()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var station = Station(0);
            AimAtPatch(station.Position, station.Patch, eyeHeight: 8f);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out string message), Is.True, message);
            Assert.That(dig.Companions.Get(growth.kind).State, Is.EqualTo(CompanionState.MovingToTarget));
        }

        [UnityTest]
        public IEnumerator CompanionKeepsFollowingASprintingPlayer()
        {
            yield return Load(Playground);
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var floor = InScene<BoxCollider>().Single(collider => collider.bounds.size.x > 28f &&
                collider.bounds.size.z > 28f && Mathf.Abs(collider.bounds.max.y - (EquipmentPlayground.FloorY - 1.4f)) < 0.02f);
            // Start at the near edge so 5 s of sprinting stays above the playground floor.
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position = new Vector3(floor.bounds.center.x, player.transform.position.y, floor.bounds.min.z + 2f);
            capsule.enabled = true;
            Physics.SyncTransforms();
            player.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            Assert.That(dig.Companions.TryDeploy(growth, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);

            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                // Sprint (4.5 m/s) outpaces the L4 crab (3.6 m/s) for longer than the old 3.75 s stall abort.
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                for (int frame = 0; frame < 300; frame++)
                {
                    yield return null;
                    Assert.That(actor.State, Is.EqualTo(CompanionState.Following), actor.Reason);
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int frame = 0; frame < 30; frame++)
                    yield return null;
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
            }
            Vector3 gap = player.transform.position - actor.transform.position;
            gap.y = 0f;
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following), actor.Reason);
            Assert.That(gap.magnitude, Is.LessThan(15f), $"player {player.transform.position} companion {actor.transform.position}");
        }

        [UnityTest]
        public IEnumerator HeldCreatureLeavesTheAimClearAndSitsLowerRightAtEveryPitch([Values(0, 1)] int slot,
            [ValueSource(nameof(CreatureLevels))] int level, [ValueSource(nameof(HoldPitches))] float pitch)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
            var creature = CreatureAtLevel(slot, level);
            var camera = player.GetComponentInChildren<Camera>();
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            AimAtStation(slot);
            player.GetComponent<FirstPersonLook>().SetView(player.transform.eulerAngles.y, pitch);
            yield return WaitForClip(creature, "Idle");
            yield return null;

            AssertGripAlignment(creature, body);
            Vector3 center = camera.WorldToViewportPoint(creature.transform.TransformPoint(creature.HoldCenter));
            Assert.That(center.z, Is.GreaterThan(camera.nearClipPlane));
            Assert.That(center.x, Is.InRange(0.55f, 0.95f), $"{creature.name} at {pitch}°");
            Assert.That(center.y, Is.InRange(0.05f, 0.45f), $"{creature.name} at {pitch}°");
            AssertAimRayClear(camera, creature, body);
        }

        [UnityTest]
        public IEnumerator WorkingHeldCreatureLeavesTheAimClearAtEightyFiveDegrees([Values(0, 1)] int slot,
            [Values(1, 3)] int level)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
            var creature = CreatureAtLevel(slot, level);
            var camera = player.GetComponentInChildren<Camera>();
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            var station = Station(slot);
            const float eyeHeight = 1.55f, pitch = 85f;
            AimAtPatch(station.Position, station.Patch, eyeHeight, eyeHeight / Mathf.Tan(pitch * Mathf.Deg2Rad));
            yield return WaitForClip(creature, "Idle");
            Assert.That(player.GetComponent<FirstPersonLook>().Pitch, Is.EqualTo(pitch).Within(0.01f));
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Diggable));

            bool biteOccurred = false;
            void RecordBite(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point) => biteOccurred = true;
            if (slot == 0)
                dig.Dug += RecordBite;
            Use(true);
            try
            {
                if (slot == 0)
                {
                    for (int frame = 0; frame < 30 && !biteOccurred; frame++)
                        yield return null;
                    Assert.That(biteOccurred, Is.True, "The crab never reached its first bite.");
                    // Sample the pose applied in LateUpdate of the first bite frame.
                    yield return null;
                }
                else
                {
                    yield return WaitForClip(creature, "SuckLoop");
                    Assert.That(dig.IsSuctionActive, Is.True);
                }

                Assert.That(creature.gameObject.activeInHierarchy, Is.True);
                AssertAimRayClear(camera, creature, body);
            }
            finally
            {
                Use(false);
                dig.Dug -= RecordBite;
            }
        }

        [UnityTest]
        public IEnumerator BuyingMidSizeMovesTheCreatureFromTheHandToTheField()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(0), Is.True);
            var growth = BuyMidSize(0);
            yield return null;
            Assert.That(dig.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(dig.EquipmentSlotLockReason(0), Is.EqualTo(ExcavationTool.FieldOnlyReason));
            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            Assert.That(player.LastMessage, Does.Contain(ExcavationTool.FieldOnlyReason));
            Assert.That(Creature(growth.At(CreatureGrowthDefinition.LastHandLevel).prefab.name).gameObject.activeSelf, Is.False);

            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Follow, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following));
            yield return null;
            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            // Deploy places it beside the diver, inside pickup range.
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.PickUp, out message), Is.True, message);
            Assert.That(actor.Status, Is.EqualTo("Yanında"));
            Assert.That(dig.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
        }

        [UnityTest]
        public IEnumerator RestoringALockedCreatureSlotSelectsAnAvailableTool()
        {
            yield return Load(Coral);
            var dig = player.GetComponent<ExcavationTool>();
            BuyMidSize(0);
            CreatureAtLevel(1, 1);
            dig.RestoreSelectedTool("Shovel");
            Assert.That(dig.ActiveTool?.kind, Is.EqualTo(ExcavationToolKind.Vacuum));

            BuyMidSize(1);
            dig.RestoreSelectedTool("Shovel");
            Assert.That(dig.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(dig.EquipmentSlotKind(dig.EquipmentSlot), Is.EqualTo(EquipmentKind.Detector));
        }

        [UnityTest]
        public IEnumerator FollowingCompanionEscapesAWallPocketAndRejoinsThePlayer() =>
            CheckFollowingCompanionEscapesWallPocket(blockPlacementSides: false);

        [UnityTest]
        public IEnumerator FollowingCompanionRejoinsWhenBothSidePlacementPointsAreBlocked() =>
            CheckFollowingCompanionEscapesWallPocket(blockPlacementSides: true);

        private IEnumerator CheckFollowingCompanionEscapesWallPocket(bool blockPlacementSides)
        {
            yield return Load(Playground);
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var floor = InScene<BoxCollider>().Single(collider => collider.bounds.size.x > 28f &&
                collider.bounds.size.z > 28f && Mathf.Abs(collider.bounds.max.y - (EquipmentPlayground.FloorY - 1.4f)) < 0.02f);
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position = new Vector3(floor.bounds.center.x, player.transform.position.y, floor.bounds.min.z + 4f);
            capsule.enabled = true;
            Physics.SyncTransforms();
            player.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            Assert.That(dig.Companions.TryDeploy(growth, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            yield return null;

            // A pocket open away from the diver: the follower cannot detour backwards out of it.
            Vector3 inside = actor.transform.position;
            float top = floor.bounds.max.y;
            var walls = new List<GameObject>
            {
                Wall(new Vector3(inside.x, top + 1f, inside.z + 1.2f), new Vector3(3.4f, 2f, 0.3f)),
                Wall(new Vector3(inside.x - 1.6f, top + 1f, inside.z + 0.4f), new Vector3(0.3f, 2f, 1.9f)),
                Wall(new Vector3(inside.x + 1.6f, top + 1f, inside.z + 0.4f), new Vector3(0.3f, 2f, 1.9f))
            };
            capsule.enabled = false;
            player.transform.position = new Vector3(inside.x, player.transform.position.y, inside.z + 7f);
            capsule.enabled = true;
            if (blockPlacementSides)
            {
                Vector3 behind = player.transform.position - player.transform.forward * 0.5f;
                behind.y = top + 1f;
                Vector3 side = player.transform.right * 0.9f;
                var size = new Vector3(0.6f, 2f, 0.6f);
                walls.Add(Wall(behind - side, size));
                walls.Add(Wall(behind + side, size));
            }
            Physics.SyncTransforms();
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Follow, out message), Is.True, message);

            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                for (int frame = 0; frame < 480; frame++)
                    yield return null;
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
                foreach (var wall in walls)
                    UnityEngine.Object.Destroy(wall);
            }
            Vector3 gap = player.transform.position - actor.transform.position;
            gap.y = 0f;
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following), actor.Reason);
            Assert.That(gap.magnitude, Is.LessThan(3.5f), $"player {player.transform.position} companion {actor.transform.position}");

            static GameObject Wall(Vector3 center, Vector3 size)
            {
                var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                wall.transform.position = center;
                wall.transform.localScale = size;
                return wall;
            }
        }

        [UnityTest]
        public IEnumerator FarBehindCompanionCatchesUpBesideThePlayer()
        {
            yield return Load(Playground);
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var floor = InScene<BoxCollider>().Single(collider => collider.bounds.size.x > 28f &&
                collider.bounds.size.z > 28f && Mathf.Abs(collider.bounds.max.y - (EquipmentPlayground.FloorY - 1.4f)) < 0.02f);
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position = new Vector3(floor.bounds.center.x, player.transform.position.y, floor.bounds.min.z + 2f);
            capsule.enabled = true;
            Physics.SyncTransforms();
            player.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            Assert.That(dig.Companions.TryDeploy(growth, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            yield return null;

            // Jump the player past the 12 m catch-up distance in one step.
            capsule.enabled = false;
            player.transform.position += Vector3.forward * 18f;
            capsule.enabled = true;
            Physics.SyncTransforms();
            for (int frame = 0; frame < 10; frame++)
                yield return null;

            Vector3 gap = player.transform.position - actor.transform.position;
            gap.y = 0f;
            Assert.That(actor.State, Is.EqualTo(CompanionState.Following), actor.Reason);
            Assert.That(gap.magnitude, Is.LessThan(3f), $"player {player.transform.position} companion {actor.transform.position}");
        }

        [UnityTest]
        public IEnumerator CompanionFollowsSwimmingPlayerOnThePublishedSeabed()
        {
            yield return Load(Playground);
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var floor = InScene<BoxCollider>().Single(collider => collider.bounds.size.x > 28f &&
                collider.bounds.size.z > 28f && Mathf.Abs(collider.bounds.max.y - (EquipmentPlayground.FloorY - 1.4f)) < 0.02f);
            player.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            Assert.That(dig.Companions.TryDeploy(growth, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            float startZ = actor.transform.position.z;

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.Space));
            for (int frame = 0; frame < 72; frame++)
            {
                yield return null;
                AssertOnFloor();
            }

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int frame = 0; frame < 35; frame++)
            {
                yield return null;
                AssertOnFloor();
            }

            Assert.That(actor.State, Is.EqualTo(CompanionState.Following), actor.Reason);
            Assert.That(actor.transform.position.z, Is.GreaterThan(startZ + 2f));
            Assert.That(player.transform.position.z - actor.transform.position.z, Is.InRange(2f, 3f));
            Assert.That(player.transform.position.y - actor.transform.position.y, Is.GreaterThan(2f));

            void AssertOnFloor()
            {
                Vector3 feet = actor.transform.position;
                Assert.That(floor.Raycast(new Ray(feet + Vector3.up, Vector3.down), out var ground, 2f), Is.True);
                Assert.That(feet.y - ground.point.y, Is.InRange(0f, 0.06f));
            }
        }

        [UnityTest]
        public IEnumerator MidSizeCrabWalksWithPlantedFeetThenIdlesAndIsCarriedOnPickup()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.Companions.TryDeploy(growth, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            var visual = AssertWorldModel(actor);
            Assert.That(visual.transform.localScale.x, Is.LessThan(growth.At(4).prefab.transform.localScale.x));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Wait, out message), Is.True, message);
            for (int frame = 0; frame < 9; frame++)
                yield return null;
            Assert.That(visual.transform.localScale, Is.EqualTo(growth.At(4).prefab.transform.localScale));

            // Use a straight route on the authored flat seabed so body turn and slope are outside the pad measurement.
            Vector3 playerSpot = actor.transform.position + Vector3.forward * 5.8f;
            playerSpot.y = player.transform.position.y;
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position = playerSpot;
            capsule.enabled = true;
            player.GetComponent<FirstPersonLook>().SetView(0f, 0f);
            Physics.SyncTransforms();
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Follow, out message), Is.True, message);
            Transform pad = visual.Rig.GetComponentsInChildren<Transform>().Single(bone => bone.name == "Leg1.Foot.R");
            float previousPhase = -1f;
            Vector3 previousPad = default;
            int supportPairs = 0;
            for (int frame = 0; frame < 30; frame++)
            {
                yield return null;
                if (visual.CurrentClip != visual.WalkClip)
                    continue;
                float phase = visual.CurrentClipTime / visual.WalkClip.length;
                if (phase < 17f / 30f && previousPhase >= 0f && previousPhase < phase)
                {
                    Assert.That(Vector3.Distance(pad.position, previousPad), Is.LessThanOrEqualTo(0.045f));
                    supportPairs++;
                }
                previousPhase = phase;
                previousPad = pad.position;
            }
            Assert.That(supportPairs, Is.GreaterThan(1));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Wait, out message), Is.True, message);
            yield return null;
            Assert.That(visual.CurrentClip, Is.SameAs(visual.IdleClip));

            // Bring the diver into interaction range while retaining the actor's world pose.
            capsule.enabled = false;
            player.transform.position = actor.transform.position + Vector3.up * 0.4f + Vector3.right;
            capsule.enabled = true;
            Physics.SyncTransforms();
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.PickUp, out message), Is.True, message);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(visual.gameObject.activeSelf, Is.False);
            Assert.That(dig.ActiveTool?.kind, Is.Not.EqualTo(growth.kind));
            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            Assert.That(player.LastMessage, Does.Contain(ExcavationTool.FieldOnlyReason));
        }

        [UnityTest]
        public IEnumerator CrabTerrainEditsSampleStrikeAndHoldAtTheirAuthoredContactFrames()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var growth = BuyMidSize(0);
            var dig = player.GetComponent<ExcavationTool>();
            var station = Station(0);
            var patch = station.Patch;
            AimAtPatch(station.Position + new Vector3(0.58f, 0f, 0.12f), patch);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out string message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            var visual = AssertWorldModel(actor);
            var contacts = new List<(string clip, float time)>();
            patch.Dug += RecordBite;
            for (int frame = 0; frame < 240 && contacts.Count < 2; frame++)
                yield return null;
            patch.Dug -= RecordBite;
            Assert.That(contacts.Count, Is.GreaterThanOrEqualTo(2), actor.Reason);
            Assert.That(contacts[0].clip, Is.EqualTo("DigStrike"));
            Assert.That(contacts[0].time, Is.EqualTo(11f / 30f).Within(0.001f));
            Assert.That(contacts[1].clip, Is.EqualTo("DigHold"));
            Assert.That(contacts[1].time, Is.EqualTo(8f / 30f).Within(0.001f));

            void RecordBite(DigOutcome outcome, Vector3 point) => contacts.Add((visual.CurrentClip.name, visual.CurrentClipTime));
        }

        [UnityTest]
        public IEnumerator CompanionEntersAHoleDugByHandAndRecallsWithoutCrossingTheGround()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var crab = BuyMidSize(0);
            CreatureAtLevel(1, 1);
            var dig = player.GetComponent<ExcavationTool>();
            var station = Station(0);
            var site = station.Patch;
            var pit = station.Position + new Vector3(0.3f, 0f, 0.45f);
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            AimAtPatch(pit, site, eyeDistance: 1.05f);
            Assert.That(site.TryGroundHeight(pit, out float original), Is.True);
            yield return null;
            const float holeDepth = 0.23f;
            float depthPerTick = dig.ActiveTool.ArcadeBrush(0f, 0f).Depth;
            float deadline = Time.time + Mathf.Ceil(holeDepth / depthPerTick) * site.IntervalSeconds(dig.ActiveTool) + 1f;
            Use(true);
            float lowered = original;
            while (original - lowered < holeDepth && Time.time < deadline)
            {
                yield return null;
                Assert.That(site.TryGroundHeight(pit, out lowered), Is.True);
            }
            Use(false);
            yield return null;
            site.RefreshPublishedWorld();
            Physics.SyncTransforms();
            Assert.That(original - lowered, Is.GreaterThanOrEqualTo(holeDepth));
            Assert.That(dig.Stock.Grams, Is.Positive);
            AimAtPatch(pit, site, eyeDistance: 1.05f);

            Assert.That(dig.Companions.TryOrder(crab, CompanionOrder.Dig, out string message), Is.True, message);
            var actor = dig.Companions.Get(crab.kind);
            for (int frame = 0; frame < 435 && actor.State == CompanionState.MovingToTarget; frame++)
            {
                yield return null;
                AssertOnPublishedPatch(actor, site);
            }
            Assert.That(actor.State, Is.EqualTo(CompanionState.Digging), actor.Reason);
            Assert.That(actor.transform.position.y, Is.LessThan(original - 0.12f));

            AimAtPatch(pit, site, eyeDistance: 0.55f);
            Assert.That(dig.Companions.TryOrder(crab, CompanionOrder.Recall, out message), Is.True, message);
            for (int frame = 0; frame < 435 && actor.State == CompanionState.Returning; frame++)
            {
                yield return null;
                AssertOnPublishedPatch(actor, site);
            }
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            if (actor.Reason == null)
                Assert.That(actor.transform.position.y, Is.GreaterThan(original - 0.12f), "A completed recall should reach the rim.");
            else
                Assert.That(actor.Reason, Is.EqualTo("Hedefe ulaşılamıyor"));
        }

        [UnityTest]
        public IEnumerator NearFullCompanionStopsAndETransfersOnlyThePlayersFreeGrams()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var snail = BuyMidSize(1);
            var dig = player.GetComponent<ExcavationTool>();
            AimAtStation(1);
            Assert.That(dig.Companions.TryDeploy(snail, out string message), Is.True, message);
            var actor = dig.Companions.Get(snail.kind);

            // Prime with real sand in a different patch, keeping the original ledger and full-size capacity.
            var source = Station(0).Patch.State;
            long capacity = actor.Stock.CapacityGrams;
            long primed = capacity - 12_000L;
            FillCompanionFromSand(source, actor.Stock, primed);
            Assert.That(actor.Stock.Free, Is.EqualTo(12_000L));

            var workPatch = Station(1).Patch;
            var work = workPatch.State;
            var visual = AssertWorldModel(actor);
            bool sawStart = false;
            var suctionClips = new List<string>();
            workPatch.Dug += RecordSuction;
            Assert.That(dig.Companions.TryOrder(snail, CompanionOrder.Dig, out message), Is.True, message);
            for (int frame = 0; frame < 435 && actor.State != CompanionState.Waiting; frame++)
            {
                yield return null;
                sawStart |= visual.CurrentClip.name == "SuckStart";
            }
            workPatch.Dug -= RecordSuction;
            Assert.That(sawStart, Is.True);
            Assert.That(suctionClips, Is.Not.Empty);
            Assert.That(suctionClips, Is.All.EqualTo("SuckLoop"));
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(actor.Reason, Is.EqualTo("Dolu"));
            Assert.That(actor.Stock.Free, Is.LessThan(16L));
            Assert.That(actor.Summary, Is.EqualTo($"Salyangoz · Dolu · {actor.FillText}"));
            Assert.That(actor.FillText, Does.EndWith($"/{snail.At(4).companionCapacityLitres} L"));
            Assert.That(player.LastMessage, Is.EqualTo($"Salyangoz dolu · {actor.FillText}"));
            Assert.That(work.RemovedGrams, Is.Positive);
            Assert.That(work.RemovedGrams, Is.EqualTo(actor.Stock.Grams - primed));
            Assert.That(work.DispersedGrams, Is.Zero);

            long carried = actor.Stock.Grams;
            long total = source.RemovedGrams + work.RemovedGrams;
            long dispersed = source.DispersedGrams + work.DispersedGrams;
            Assert.That(carried + dispersed, Is.EqualTo(total));
            long lastDig = work.LastCommandId;
            bool sawStop = false;
            for (int frame = 0; frame < 30; frame++)
            {
                yield return null;
                sawStop |= visual.CurrentClip.name == "SuckStop";
            }
            Assert.That(sawStop, Is.True);
            Assert.That(visual.CurrentClip.name, Is.EqualTo("Idle"));
            Assert.That(work.LastCommandId, Is.EqualTo(lastDig));
            Assert.That(work.RemovedGrams, Is.EqualTo(carried - primed));
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried));

            const long transfer = 173_421;
            dig.Stock.CapacityGrams = transfer;
            AimAtCompanion(actor);
            yield return Tap(Key.E);
            Assert.That(dig.Stock.Grams, Is.EqualTo(Math.Min(carried, transfer)));
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried - transfer));
            Assert.That(dig.Stock.Grams + actor.Stock.Grams + dispersed, Is.EqualTo(total));

            void RecordSuction(DigOutcome outcome, Vector3 point) => suctionClips.Add(visual.CurrentClip.name);
        }

        [UnityTest]
        public IEnumerator GMenuConsumesGameplayKeysAndSubmitsTheSelectedSpeciesOrder()
        {
            yield return Load(Playground);
            var crab = BuyMidSize(0);
            var snail = BuyMidSize(1);
            var dig = player.GetComponent<ExcavationTool>();
            var reader = player.GetComponent<PlayerInputReader>();
            var interactor = player.GetComponent<PlayerInteractor>();
            var reset = Station(0);
            interactor.Override = reset;
            int q = 0, handUse = 0;
            reader.CommandPressed += () => q++;
            reader.UseToolPressed += () => handUse++;
            // Both creatures are mid-size and field-only, so neither can be held.
            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            int slot = dig.EquipmentSlot;

            yield return Tap(Key.G);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            Assert.That(player.GetComponent<PlayerSwimController>().enabled, Is.False);
            yield return Tap(Key.Q);
            yield return Tap(Key.E);
            yield return Tap(Key.R);
            yield return Tap(Key.Z);
            Use(true);
            yield return null;
            Use(false);
            yield return null;
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            Assert.That(q, Is.Zero);
            Assert.That(handUse, Is.Zero);
            Assert.That(reset.ResetCount, Is.Zero);
            Assert.That(dig.EquipmentSlot, Is.EqualTo(slot));

            yield return Tap(Key.Escape);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            Assert.That(player.GetComponent<PlayerSwimController>().enabled, Is.True);
            yield return Tap(Key.Q);
            yield return Tap(Key.E);
            Assert.That(q, Is.EqualTo(1));
            Assert.That(reset.ResetCount, Is.EqualTo(1));
            yield return Tap(Key.R);
            Assert.That(dig.EquipmentSlot, Is.Not.EqualTo(slot));
            yield return Tap(Key.Z);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));

            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            yield return Tap(Key.G);
            yield return Tap(Key.RightArrow);
            yield return Tap(Key.Enter);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            Assert.That(dig.Companions.Get(crab.kind), Is.Null);
            Assert.That(dig.Companions.Get(snail.kind)?.State, Is.EqualTo(CompanionState.Following));

            yield return Tap(Key.G);
            yield return Tap(Key.RightArrow);
            yield return Tap(Key.DownArrow);
            yield return Tap(Key.DownArrow);
            Assert.That(reader.SelectedRow, Is.EqualTo(2));
            yield return Tap(Key.Enter);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            Assert.That(dig.Companions.Get(snail.kind).State, Is.EqualTo(CompanionState.Waiting));
        }

        [UnityTest]
        public IEnumerator RideUsesItsSeatAndCameraThenReturnsControlToTheDiver([ValueSource(nameof(RideSpecies))] int slot)
        {
            yield return Load(Playground);
            var actor = DeployRide(slot);
            var camera = player.GetComponentInChildren<Camera>();
            var swim = player.GetComponent<PlayerSwimController>();
            var controller = player.GetComponent<CharacterController>();
            var interactor = player.GetComponent<PlayerInteractor>();
            PositionForMount(actor);
            yield return null;
            Vector3 firstPersonPosition = camera.transform.localPosition;
            Quaternion firstPersonRotation = camera.transform.localRotation;
            int firstPersonMask = camera.cullingMask;
            int headMask = LayerMask.GetMask(AtlanteanPlayerVisual.HeadLayer);

            Assert.That(interactor.CurrentPrompt, Does.StartWith("Bin"));
            yield return Tap(Key.E);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Ridden), player.LastMessage);
            Assert.That(interactor.Override, Is.SameAs(actor));
            Assert.That(swim.enabled || controller.enabled, Is.False);
            Assert.That(player.GetComponent<ExcavationTool>().ActiveTool, Is.Null);
            Assert.That(camera.cullingMask & headMask, Is.EqualTo(headMask));
            Assert.That(Vector3.Distance(camera.transform.position, player.transform.position), Is.GreaterThan(5f));
            var seat = actor.GetComponentsInChildren<Transform>().Single(bone => bone.name == "Seat");
            // The seat link comes from the visual layer's own rig, not fixed anatomy (ATL-ART03 hand-off).
            var riderVisual = player.GetComponent<IRiderVisual>();
            Assert.That(riderVisual, Is.Not.Null);
            Assert.That(riderVisual.SeatedEyeHeight, Is.InRange(0.3f, 1.4f));
            Assert.That(Vector3.Distance(seat.position, player.transform.position), Is.LessThan(0.02f));

            Vector3 mountStart = actor.transform.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            for (int frame = 0; frame < 8; frame++)
            {
                yield return null;
                Assert.That(Vector3.Distance(seat.position, player.transform.position), Is.LessThan(0.02f));
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(Vector3.Distance(actor.transform.position, mountStart), Is.GreaterThan(0.25f));

            Vector3 unblocked = camera.transform.position;
            var wall = AddRideTestWall(Vector3.Lerp(player.transform.position, unblocked, 0.5f), new Vector3(7f, 5f, 0.3f),
                Quaternion.Euler(0f, player.transform.eulerAngles.y, 0f));
            Physics.SyncTransforms();
            yield return null;
            Assert.That(Vector3.Distance(camera.transform.position, player.transform.position), Is.LessThan(4f));
            UnityEngine.Object.Destroy(wall);
            yield return null;
            yield return Tap(Key.E);

            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting), player.LastMessage);
            Assert.That(interactor.Override, Is.Null);
            Assert.That(swim.enabled && controller.enabled, Is.True);
            Assert.That(camera.cullingMask, Is.EqualTo(firstPersonMask));
            Assert.That(Vector3.Distance(camera.transform.localPosition, firstPersonPosition), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(camera.transform.localRotation, firstPersonRotation), Is.LessThan(0.05f));
        }

        private static readonly int[] RideSpecies = { 0, 1 };

        [UnityTest]
        public IEnumerator PickingUpMountRestoresCameraAndControlsOnTheSamePlayer()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            var diver = player;
            var commands = diver.GetComponent<ExcavationTool>().Companions;
            var camera = diver.GetComponentInChildren<Camera>();
            var look = diver.GetComponent<FirstPersonLook>();
            var swim = diver.GetComponent<PlayerSwimController>();
            var controller = diver.GetComponent<CharacterController>();
            var interactor = diver.GetComponent<PlayerInteractor>();
            PositionForMount(actor);
            look.SetView(0f, -30f);
            camera.transform.localPosition += new Vector3(0.04f, 0.02f, -0.05f);
            Vector3 firstPersonPosition = camera.transform.localPosition;
            Quaternion firstPersonRotation = camera.transform.localRotation;
            int firstPersonMask = camera.cullingMask;
            float firstPersonPitch = look.Pitch;

            Assert.That(actor.TryMount(out string message), Is.True, message);
            yield return null;
            Assert.That(interactor.Override, Is.SameAs(actor));
            Assert.That(swim.enabled || controller.enabled, Is.False);
            Assert.That(camera.cullingMask, Is.Not.EqualTo(firstPersonMask));
            Assert.That(look.Pitch, Is.GreaterThan(0f));

            Assert.That(commands.TryOrder(actor.Growth, CompanionOrder.PickUp, out message), Is.True, message);
            yield return null;

            Assert.That(InScene<PlayerInventory>().Single(), Is.SameAs(diver));
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(commands.Mounted, Is.Null);
            Assert.That(interactor.Override, Is.Null);
            Assert.That(swim.enabled && controller.enabled, Is.True);
            Assert.That(camera.cullingMask, Is.EqualTo(firstPersonMask));
            Assert.That(Vector3.Distance(camera.transform.localPosition, firstPersonPosition), Is.LessThan(0.001f));
            Assert.That(Quaternion.Angle(camera.transform.localRotation, firstPersonRotation), Is.LessThan(0.05f));
            Assert.That(look.Pitch, Is.EqualTo(firstPersonPitch).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator RideResumesDrivingAndDiggingAfterFocusReturns()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            PositionForRideDig(actor, Station(0));
            Assert.That(actor.TryMount(out string message), Is.True, message);
            player.GetComponent<FirstPersonLook>().SetView(0f, 12f);
            var reader = player.GetComponent<PlayerInputReader>();

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            reader.SendMessage("OnApplicationFocus", false);
            yield return null;
            reader.SendMessage("OnApplicationFocus", true);

            Vector3 start = actor.transform.position;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z, Key.W));
            yield return null;
            Assert.That(actor.transform.position.z, Is.EqualTo(start.z).Within(0.02f));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            for (int i = 0; i < 8; i++)
                yield return null;
            Assert.That(actor.transform.position.z - start.z, Is.GreaterThan(0.35f));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;

            Use(true);
            yield return null;
            Use(false);
            for (int i = 0; i < 50 && actor.Stock.Grams == 0; i++)
                yield return null;
            Assert.That(actor.Stock.Grams, Is.Positive);
        }

        [UnityTest]
        public IEnumerator RideFollowsItsOwnHeadingStopsAtWallsAndReturnsToCheckpoint(
            [ValueSource(nameof(RideSpecies))] int slot)
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(slot);
            var look = player.GetComponent<FirstPersonLook>();
            look.SetView(90f, 12f);
            Vector3 start = actor.transform.position;
            var wall = AddRideTestWall(start + new Vector3(0f, 1.2f, 3.1f), new Vector3(7f, 4f, 0.2f), Quaternion.identity);
            Physics.SyncTransforms();
            yield return RideInputForFrames(24, Key.W);
            Assert.That(Mathf.DeltaAngle(look.transform.eulerAngles.y, 90f), Is.EqualTo(0f).Within(0.5f));
            Assert.That(actor.transform.position.z - start.z, Is.GreaterThan(0.6f));
            Assert.That(actor.LastRideSweepBlocker, Is.Null);
            yield return RideInputForFrames(60, Key.W);
            Assert.That(actor.transform.position.z - start.z, Is.InRange(1.1f, 2.2f));
            Assert.That(actor.transform.position.y, Is.EqualTo(start.y).Within(0.08f));
            Assert.That(actor.transform.position.x, Is.EqualTo(start.x).Within(0.02f));
            Assert.That(Vector3.Angle(actor.transform.forward, Vector3.forward), Is.LessThan(1f));
            Assert.That(actor.LastRideSweepBlocker, Is.EqualTo(wall.GetComponent<Collider>()));
            UnityEngine.Object.Destroy(wall);

            Vector3 stopped = actor.transform.position;
            yield return RideInputForFrames(32, Key.W);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(actor.transform.position.z - stopped.z, Is.GreaterThan(0.65f));

            var vitals = player.GetComponent<PlayerVitals>();
            vitals.ReturnToCheckpoint();
            Assert.That(actor.IsRidden, Is.False);
            Assert.That(player.transform.position, Is.EqualTo(vitals.CheckpointPosition));
            Assert.That(player.GetComponent<CharacterController>().enabled, Is.True);
            Assert.That(player.GetComponent<PlayerInteractor>().Override, Is.Null);
        }

        [UnityTest]
        public IEnumerator RideBrakesThroughAForwardToReverseChangeWithoutTurning(
            [ValueSource(nameof(RideSpecies))] int slot)
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(slot);
            float speed = actor.Growth.At(CreatureGrowthDefinition.RideLevel).walkSpeed;
            float yaw = actor.transform.eulerAngles.y;

            yield return RideInputForFrames(42, Key.W, Key.LeftShift);
            float beforeSprintFrame = actor.transform.position.z;
            yield return null;
            float switchPoint = actor.transform.position.z;
            float sprintStep = switchPoint - beforeSprintFrame;
            Assert.That(sprintStep, Is.EqualTo(speed * 1.3f / 60f).Within(0.002f));

            yield return RideInputForFrames(1, Key.S, Key.LeftShift);
            Assert.That(actor.transform.position.z - switchPoint, Is.InRange(0.01f, sprintStep - 0.001f));
            yield return RideInputForFrames(64, Key.S, Key.LeftShift);
            float beforeReverseFrame = actor.transform.position.z;
            yield return null;
            Assert.That(actor.transform.position.z, Is.LessThan(switchPoint - 0.45f));
            Assert.That(beforeReverseFrame - actor.transform.position.z, Is.EqualTo(speed * 0.55f / 60f).Within(0.002f));
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, actor.transform.eulerAngles.y)), Is.LessThan(1f));

            yield return RideInputForFrames(30);
            Vector3 stopped = actor.transform.position;
            yield return RideInputForFrames(6);
            Assert.That(Vector3.Distance(actor.transform.position, stopped), Is.LessThan(0.005f));
        }

        [UnityTest]
        public IEnumerator RideCrabSprintStopsAtRidgeBehindAdjacentChunkLipAndCanReverse()
        {
            const float frameStep = 0.06f, footClearance = 0.025f, radius = 1.25f;
            Time.captureDeltaTime = frameStep;
            yield return Load(Playground);
            var actor = DeployRide(0);
            var patch = CreateRideRidgePatch();
            Vector3 start = new(-3.75f, EquipmentPlayground.FloorY + footClearance, 0.0625f);
            actor.transform.SetPositionAndRotation(start, Quaternion.LookRotation(Vector3.right));
            PositionForMount(actor);
            Assert.That(actor.TryMount(out string message), Is.True, message);

            yield return RideInputForFrames(11, Key.W, Key.LeftShift);
            float before = actor.transform.position.x;
            yield return null;
            float sprintStep = actor.transform.position.x - before;
            float speed = actor.Growth.At(CreatureGrowthDefinition.RideLevel).walkSpeed;
            Assert.That(Time.deltaTime, Is.EqualTo(frameStep).Within(0.00001f));
            Assert.That(sprintStep, Is.EqualTo(speed * 1.3f * frameStep).Within(0.002f));

            // Preserve full sprint speed and put the body just into the lip on the east chunk.
            Vector3 feet = new(-0.58f, start.y, start.z);
            actor.transform.position = feet;
            Physics.SyncTransforms();
            Vector3 travel = Vector3.right * sprintStep;
            Vector3 end = feet + travel;
            Assert.That(end.x, Is.LessThan(0f), "The support ray stays in the west chunk.");
            Assert.That(patch.TryGroundHeight(end, out float ground), Is.True);
            Assert.That(ground + footClearance, Is.EqualTo(feet.y).Within(0.001f));

            var east = patch.transform.Find("Excavation Chunk 1,0").GetComponent<MeshCollider>();
            Vector3 low = feet + Vector3.up * (radius + 0.08f);
            Vector3 high = feet + Vector3.up * (2.6f - radius);
            Vector3 lift = Vector3.up * (0.42f - 0.08f);
            const QueryTriggerInteraction triggers = QueryTriggerInteraction.Ignore;
            int layers = Physics.DefaultRaycastLayers;
            Assert.That(Physics.CapsuleCastAll(low, high, radius, Vector3.right, sprintStep, layers, triggers)
                .Any(hit => hit.collider == east && hit.distance <= 0.001f && hit.normal.y < 0.67f), Is.True,
                "The unraised sweep hits the adjacent mesh at the lip immediately.");
            Assert.That(Physics.OverlapCapsule(low + lift, high + lift, radius, layers, triggers), Has.No.Member(east),
                "The raised capsule is clear at the start.");
            Assert.That(Physics.CapsuleCastAll(low + lift, high + lift, radius, Vector3.right, sprintStep, layers, triggers)
                .Any(hit => hit.collider == east), Is.True, "The raised sweep reaches the ridge on the same mesh.");
            Assert.That(Physics.OverlapCapsule(low + lift + travel, high + lift + travel, radius, layers, triggers), Has.Member(east),
                "The proposed endpoint would overlap the ridge.");

            yield return null;
            Assert.That(actor.transform.position.x, Is.EqualTo(feet.x).Within(0.005f));
            Assert.That(actor.IsShortSwimming, Is.False);

            yield return RideInputForFrames(8, Key.S);
            Assert.That(actor.transform.position.x, Is.LessThan(feet.x - 0.6f));
            Assert.That(actor.transform.position.y, Is.EqualTo(feet.y).Within(0.005f));
            Assert.That(actor.IsRidden, Is.True);
        }

        [UnityTest]
        public IEnumerator RideSteersInPlaceAndFollowsAnArc([ValueSource(nameof(RideSpecies))] int slot)
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(slot);
            Vector3 start = actor.transform.position;
            float startYaw = actor.transform.eulerAngles.y;

            yield return RideInputForFrames(36, Key.D);
            float rightYaw = actor.transform.eulerAngles.y;
            Assert.That(Mathf.DeltaAngle(startYaw, rightYaw), Is.InRange(30f, 55f));
            Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.02f));

            yield return RideInputForFrames(60, Key.A);
            Assert.That(Mathf.DeltaAngle(rightYaw, actor.transform.eulerAngles.y), Is.LessThan(-30f));
            Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.02f));
            yield return RideInputForFrames(30);

            Vector3 forward = actor.transform.forward, right = actor.transform.right;
            float arcStartYaw = actor.transform.eulerAngles.y;
            yield return RideInputForFrames(48, Key.W, Key.A);
            Vector3 travel = actor.transform.position - start;
            Assert.That(Mathf.DeltaAngle(arcStartYaw, actor.transform.eulerAngles.y), Is.LessThan(-40f));
            Assert.That(Vector3.Dot(travel, forward), Is.GreaterThan(0.6f));
            Assert.That(Vector3.Dot(travel, right), Is.LessThan(-0.25f));
        }

        [UnityTest]
        public IEnumerator RideCameraCarriesTheMouseOffsetThenRecenters()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(0);
            var look = player.GetComponent<FirstPersonLook>();
            var camera = player.GetComponentInChildren<Camera>();
            var rider = player.GetComponent<AtlanteanPlayerVisual>().Character;
            look.SetView(0f, 12f);
            look.Sensitivity = 0.1f;
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(350f, 0f));
            yield return RideInputForFrames(120);
            float initialYaw = actor.transform.eulerAngles.y;
            float cameraYaw = camera.transform.eulerAngles.y;
            float Offset() => Mathf.DeltaAngle(actor.transform.eulerAngles.y, look.transform.eulerAngles.y);
            Assert.That(Mathf.DeltaAngle(0f, initialYaw), Is.EqualTo(0f).Within(0.5f));
            Assert.That(Offset(), Is.EqualTo(35f).Within(0.5f));

            yield return RideInputForFrames(54, Key.D);
            Assert.That(Offset(), Is.EqualTo(35f).Within(0.5f), "Two seconds at rest do not count toward recentering.");

            float pitchBefore = look.Pitch;
            InputSystem.QueueDeltaStateEvent(mouse.delta, new Vector2(0f, -10f));
            yield return RideInputForFrames(10, Key.D);
            Assert.That(look.Pitch, Is.EqualTo(pitchBefore + 1f).Within(0.05f));
            float yawChange = Mathf.DeltaAngle(initialYaw, actor.transform.eulerAngles.y);
            Assert.That(yawChange, Is.EqualTo(90f).Within(4f));
            float cameraYawChange = Mathf.DeltaAngle(cameraYaw, camera.transform.eulerAngles.y);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yawChange, cameraYawChange)), Is.LessThan(20f));
            Assert.That(Offset(), Is.EqualTo(35f).Within(0.5f), "Pitch input resets the recenter delay.");
            Assert.That(Vector3.Angle(actor.transform.forward, rider.transform.forward), Is.LessThan(0.5f));

            // Allow about 0.25 s for steering to brake, then another 0.5 s for the camera arm to settle.
            yield return RideInputForFrames(45);
            yawChange = Mathf.DeltaAngle(initialYaw, actor.transform.eulerAngles.y);
            cameraYawChange = Mathf.DeltaAngle(cameraYaw, camera.transform.eulerAngles.y);
            Assert.That(Mathf.Abs(Mathf.DeltaAngle(yawChange, cameraYawChange)), Is.LessThanOrEqualTo(3f));

            yield return RideInputForFrames(120);
            yield return RideInputForFrames(24, Key.D);
            Assert.That(Offset(), Is.EqualTo(35f).Within(0.5f));
            yield return RideInputForFrames(18, Key.D);
            Assert.That(Offset(), Is.InRange(18f, 31f), "Steering resumes the countdown from before the stop.");
            yield return RideInputForFrames(24, Key.D);
            Assert.That(Offset(), Is.EqualTo(0f).Within(0.5f));
        }

        private static readonly Key[] RideCrabGaits = { Key.W, Key.S, Key.D };

        [UnityTest]
        public IEnumerator RideCrabKeepsItsFacingAndPlantsItsPads([ValueSource(nameof(RideCrabGaits))] Key key)
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(0);
            var visual = actor.GetComponentInChildren<CreatureToolVisual>();
            var prefab = actor.Growth.At(CreatureGrowthDefinition.RideLevel).prefab.GetComponent<CreatureToolVisual>();
            Quaternion restFacing = prefab.Rig.transform.parent.localRotation;
            Transform[] bones = visual.Rig.GetComponentsInChildren<Transform>();
            var pads = Enumerable.Range(1, 3).SelectMany(number => new[] { "R", "L" }
                .Select(side => bones.Single(bone => bone.name == $"Leg{number}.Foot.{side}"))).ToArray();
            var support = new int[pads.Length];
            var anchors = new Vector3[pads.Length];
            var previousPhases = Enumerable.Repeat(1f, pads.Length).ToArray();
            yield return RideInputForFrames(16);

            const float stance = 17f / 30f;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            for (int frame = 0; frame < 78; frame++)
            {
                yield return null;
                Assert.That(Quaternion.Angle(visual.Rig.transform.parent.rotation, actor.transform.rotation * restFacing),
                    Is.LessThan(0.05f));
                for (int i = 0; i < pads.Length; i++)
                {
                    float phase = visual.RideFootPhase(i);
                    Vector3 pad = pads[i].position;
                    if (phase > previousPhases[i] && phase <= stance)
                    {
                        Assert.That(Vector3.Distance(pad, anchors[i]), Is.LessThan(0.02f), $"{key} {pads[i].name}");
                        support[i]++;
                    }
                    else
                        anchors[i] = pad;
                    previousPhases[i] = phase;
                }
            }
            Assert.That(support, Is.All.GreaterThan(8));
        }

        [UnityTest]
        public IEnumerator RideCrabReplantsOutsidePadsAfterASprintTurnSpansACycle()
        {
            Time.captureDeltaTime = 0.06f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(0);
            var visual = actor.GetComponentInChildren<CreatureToolVisual>();
            var model = visual.Rig.transform.parent;
            const System.Reflection.BindingFlags fields =
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var legs = (Array)typeof(CreatureToolVisual).GetField("legs", fields).GetValue(visual);
            Type legType = legs.GetType().GetElementType();
            var anchor = legType.GetField("planted", fields);
            var rest = legType.GetField("rest", fields);
            const float stance = 17f / 30f, stride = 0.36f;
            int crossedStances = 0;
            yield return RideInputForFrames(4);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.LeftShift, Key.W, Key.D));
            for (int frame = 0; frame < 48; frame++)
            {
                Vector3 position = actor.transform.position;
                float yaw = actor.transform.eulerAngles.y;
                var previousPhases = Enumerable.Range(0, legs.Length).Select(visual.RideFootPhase).ToArray();
                var previousAnchors = legs.Cast<object>().Select(leg => (Vector3)anchor.GetValue(leg)).ToArray();
                yield return null;
                Assert.That(Time.deltaTime, Is.EqualTo(0.06f).Within(0.00001f));
                Vector3 heading = actor.transform.forward;
                Vector3 translation = heading * Vector3.Dot(actor.transform.position - position, heading);
                float yawRadians = Mathf.DeltaAngle(yaw, actor.transform.eulerAngles.y) * Mathf.Deg2Rad;
                for (int i = 0; i < legs.Length; i++)
                {
                    object leg = legs.GetValue(i);
                    Vector3 offset = model.TransformPoint((Vector3)rest.GetValue(leg)) - model.position;
                    float travel = (translation + yawRadians * Vector3.Cross(Vector3.up, offset)).magnitude;
                    float phase = visual.RideFootPhase(i), previous = previousPhases[i];
                    // Both wrapped phases are in stance and increasing. Only the unwrapped travel reveals the new step.
                    if (travel <= stride || previous > stance || phase > stance || phase <= previous)
                        continue;
                    Assert.That(Vector3.Distance((Vector3)anchor.GetValue(leg), previousAnchors[i]), Is.GreaterThan(0.05f),
                        $"Leg {i} kept an anchor from the previous stance at frame {frame}.");
                    crossedStances++;
                }
            }
            Assert.That(crossedStances, Is.Positive);
        }

        [UnityTest]
        public IEnumerator RideSnailReversesItsGlideAndKeepsTheFootWaveDuringSuction()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(1);
            var visual = actor.GetComponentInChildren<CreatureToolVisual>();
            Transform[] bones = visual.Rig.GetComponentsInChildren<Transform>();
            var foot = bones.Single(bone => bone.name == "Foot.01");
            var feet = bones.Where(bone => bone.name.StartsWith("Foot.", StringComparison.Ordinal)).ToArray();
            var mouth = bones.Single(bone => bone.name == "Mouth");
            var neck = bones.Single(bone => bone.name == "Spine.02");
            var shell = bones.Single(bone => bone.name == "Shell");
            yield return RideInputForFrames(16);
            Vector3 closedMouth = mouth.localScale;
            Quaternion restNeck = neck.localRotation, restShell = shell.localRotation;
            Vector3[] FootScales() => feet.Select(bone => bone.localScale).ToArray();
            Vector3[] restScales = FootScales();

            float GlideAngle() => 360f * visual.CurrentClipTime / visual.WalkClip.length;
            yield return RideInputForFrames(5, Key.S);
            Assert.That(visual.CurrentClip, Is.SameAs(visual.WalkClip));
            float phase = GlideAngle();
            for (int frame = 0; frame < 20; frame++)
            {
                yield return null;
                Assert.That(Mathf.DeltaAngle(phase, GlideAngle()), Is.LessThan(0f));
                phase = GlideAngle();
            }
            yield return RideInputForFrames(30);

            yield return RideInputForFrames(8, Key.D);
            Assert.That(visual.CurrentClip, Is.SameAs(visual.WalkClip));
            phase = GlideAngle();
            yield return null;
            Assert.That(Mathf.DeltaAngle(phase, GlideAngle()), Is.GreaterThan(0f));
            yield return RideInputForFrames(30);

            Use(true);
            yield return RideInputForFrames(43, Key.W);
            Assert.That(visual.CurrentClip.name, Is.EqualTo("SuckLoop"));
            Assert.That(Vector3.Distance(mouth.localScale, closedMouth), Is.GreaterThan(0.1f));
            Vector3 footScale = foot.localScale;
            float wave = 0f;
            for (int frame = 0; frame < 16; frame++)
            {
                yield return null;
                Assert.That(visual.CurrentClip.name, Is.EqualTo("SuckLoop"));
                wave = Mathf.Max(wave, Vector3.Distance(foot.localScale, footScale));
            }
            Assert.That(wave, Is.GreaterThan(0.05f));

            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Vector3[] lastGlide = null, firstRest = null;
            for (int frame = 0; frame < 24; frame++)
            {
                Vector3 position = actor.transform.position;
                Vector3[] scales = FootScales();
                yield return null;
                Assert.That(visual.CurrentClip.name, Is.EqualTo("SuckLoop"));
                if (Vector3.ProjectOnPlane(actor.transform.position - position, Vector3.up).sqrMagnitude > 0.00000001f)
                    continue;
                lastGlide = scales;
                firstRest = FootScales();
                break;
            }
            Assert.That(lastGlide, Is.Not.Null, "The snail must finish braking with suction held.");
            float glideToRest = lastGlide.Zip(restScales, Vector3.Distance).Max();
            Assert.That(glideToRest, Is.GreaterThan(0.05f));
            Assert.That(lastGlide.Zip(firstRest, Vector3.Distance).Max(), Is.LessThan(glideToRest * 0.3f));
            for (int frame = 0; frame < 14; frame++)
            {
                yield return null;
                Assert.That(visual.CurrentClip.name, Is.EqualTo("SuckLoop"));
                Assert.That(Vector3.Distance(mouth.localScale, closedMouth), Is.GreaterThan(0.1f));
            }
            Assert.That(FootScales().Zip(restScales, Vector3.Distance).Max(), Is.LessThan(0.01f));
            Assert.That(Quaternion.Angle(neck.localRotation, restNeck), Is.GreaterThan(1f), "Stationary suction bends the neck.");
            Assert.That(Quaternion.Angle(shell.localRotation, restShell), Is.GreaterThan(3f), "Stationary suction tilts the shell beyond idle sway.");

            yield return RideInputForFrames(8, Key.W);
            Vector3 mouthBeforeRelease = mouth.localScale;
            Use(false);
            yield return null;
            Assert.That(visual.CurrentClip.name, Is.EqualTo("SuckStop"));
            Assert.That(Vector3.Distance(mouth.localScale, mouthBeforeRelease), Is.LessThan(0.01f));
            for (int frame = 0; frame < 60 && visual.CurrentClip != visual.WalkClip; frame++)
                yield return null;
            Assert.That(visual.CurrentClip, Is.SameAs(visual.WalkClip));
        }

        [UnityTest]
        public IEnumerator RideDigsIntoItsOwnStockAndGTransfersRegionalMass([ValueSource(nameof(RideSpecies))] int slot)
        {
            yield return Load(Playground);
            var actor = DeployRide(slot);
            var dig = player.GetComponent<ExcavationTool>();
            CreatureCompanion other = null;
            if (slot == 0)
            {
                var snail = BuyMidSize(1);
                AimAtStation(1);
                Assert.That(dig.Companions.TryOrder(snail, CompanionOrder.Dig, out string order), Is.True, order);
                other = dig.Companions.Get(snail.kind);
                for (int i = 0; i < 120 && other.State == CompanionState.MovingToTarget; i++)
                    yield return null;
                Assert.That(other.State, Is.EqualTo(CompanionState.Digging), other.Reason);
            }
            var station = Station(slot);
            var patch = station.Patch;
            PositionForRideDig(actor, station);
            Assert.That(actor.TryMount(out string message), Is.True, message);
            player.GetComponent<FirstPersonLook>().SetView(0f, 12f);
            long otherBefore = other?.Stock.Grams ?? 0;
            int bites = 0;
            long creditedGrams = 0;
            Vector3 firstBite = default, creditedBite = default;
            dig.RideDug += (rider, outcome, point, _) =>
            {
                Assert.That(rider, Is.SameAs(actor));
                if (bites == 0)
                    firstBite = point;
                bites++;
                if (outcome.CarriedGrams > 0)
                    creditedBite = point;
                creditedGrams += outcome.CarriedGrams;
            };

            Use(true);
            yield return null;
            Assert.That(bites, Is.Zero, "Digging waits for the animation contact.");
            if (slot == 0)
            {
                Use(false);
                for (float until = Time.time + 3f; Time.time < until && bites == 0;)
                    yield return null;
            }
            else
            {
                for (int i = 0; i < 50 && bites == 0; i++)
                    yield return null;
                Assert.That(bites, Is.Positive, "The snail must touch the sand while stationary.");
                Vector3 start = actor.transform.position;
                Vector3 forward = Vector3.ProjectOnPlane(actor.transform.forward, Vector3.up).normalized;
                long creditedBeforeDrive = creditedGrams;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                // The level-five intake ticks every 0.4 s and can reach one moving contact on this 4 m patch.
                for (float until = Time.time + 3f; Time.time < until && creditedGrams == creditedBeforeDrive;)
                    yield return null;
                Assert.That(creditedGrams, Is.GreaterThan(creditedBeforeDrive), "A contact while driving must collect sediment.");
                Assert.That(actor.Stock.Grams, Is.EqualTo(creditedGrams));
                Vector3 contactTravel = Vector3.ProjectOnPlane(creditedBite - firstBite, Vector3.up);
                Assert.That(contactTravel.magnitude, Is.GreaterThan(0.05f), "The moving contact must reach a different point on the sand.");
                Assert.That(Vector3.Dot(actor.transform.position - start, forward), Is.GreaterThan(0.05f),
                    "W must move the mount forward from its starting position.");
            }
            Use(false);
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            for (int i = 0; i < 30; i++)
                yield return null;
            if (slot == 0)
            {
                Assert.That(bites, Is.EqualTo(1));
                Assert.That(actor.Stock.Grams, Is.LessThan(actor.Stock.CapacityGrams / 100),
                    "One mounted level-five crab strike should use less than 1% of its stock.");
            }
            Assert.That(actor.Stock.Grams, Is.Positive);
            Assert.That(patch.State.RemovedGrams, Is.EqualTo(actor.Stock.Grams + patch.State.DispersedGrams));
            if (other != null)
            {
                Assert.That(dig.Companions.ActiveCount, Is.EqualTo(2));
                Assert.That(other.Stock.Grams, Is.GreaterThan(otherBefore));
            }
            long earned = actor.Stock.Grams;

            yield return Tap(Key.G);
            for (int i = 0; i < 5; i++)
                yield return Tap(Key.DownArrow);
            yield return Tap(Key.Enter);
            Assert.That(actor.IsRidden, Is.True);
            Assert.That(actor.Stock.Grams, Is.Zero);
            Assert.That(dig.Stock.CaptureRegions().Single(entry => entry.regionId == patch.RegionId).grams, Is.EqualTo(earned));

            actor.Stock.CapacityGrams = 0;
            Use(true);
            yield return null;
            Assert.That(player.LastMessage, Does.Contain("Dolu").And.Contain(actor.FillText));
            Assert.That(patch.State.RemovedGrams, Is.EqualTo(earned + patch.State.DispersedGrams));
            Use(false);
        }

        [UnityTest]
        public IEnumerator CreatureMenuTransfersSedimentAfterFocusReturns()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            PositionForRideDig(actor, Station(0));
            Assert.That(actor.TryMount(out string message), Is.True, message);
            player.GetComponent<FirstPersonLook>().SetView(0f, 12f);
            var reader = player.GetComponent<PlayerInputReader>();
            var stock = player.GetComponent<ExcavationTool>().Stock;

            Use(true);
            yield return null;
            Use(false);
            for (int i = 0; i < 50 && actor.Stock.Grams == 0; i++)
                yield return null;
            long carried = actor.Stock.Grams;
            long playerGrams = stock.Grams;
            Assert.That(carried, Is.Positive);

            yield return Tap(Key.G);
            yield return Tap(Key.UpArrow);
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            Assert.That(reader.SelectedRow, Is.EqualTo(5));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            reader.SendMessage("OnApplicationFocus", false);
            yield return null;
            reader.SendMessage("OnApplicationFocus", true);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z, Key.Enter));
            yield return null;
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            Assert.That(actor.Stock.Grams, Is.EqualTo(carried));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            yield return Tap(Key.Enter);

            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None), player.LastMessage);
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            Assert.That(actor.IsRidden, Is.True);
            Assert.That(actor.Stock.Grams, Is.Zero);
            Assert.That(stock.Grams, Is.EqualTo(playerGrams + carried));
        }

        [UnityTest]
        public IEnumerator RideDigRequiresAPressAfterMounting([ValueSource(nameof(RideSpecies))] int slot)
        {
            yield return Load(Playground);
            var actor = DeployRide(slot);
            PositionForRideDig(actor, Station(slot));
            Use(true);
            yield return null;
            Assert.That(player.GetComponent<PlayerInputReader>().IsUseToolHeld, Is.True);

            Assert.That(actor.TryMount(out string message), Is.True, message);
            player.GetComponent<FirstPersonLook>().SetView(0f, 12f);
            for (int i = 0; i < 45; i++)
            {
                yield return null;
                Assert.That(actor.RideSuctionActive, Is.False);
            }
            Assert.That(actor.Stock.Grams, Is.Zero);

            Use(false);
            yield return null;
            Use(true);
            for (int i = 0; i < 50 && actor.Stock.Grams == 0; i++)
                yield return null;
            Use(false);
            Assert.That(actor.Stock.Grams, Is.Positive);
        }

        // ATL-D06.3 balance report: litres per second of hand L3, field L4 and ridden L5 at the same station.
        [UnityTest]
        public IEnumerator DigRatesAcrossHandFieldAndRideLevels([ValueSource(nameof(RideSpecies))] int slot)
        {
            const int frames = 300;
            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                yield return Load(Playground);
                player.GetComponent<PlayerSwimController>().enabled = false;
                var dig = player.GetComponent<ExcavationTool>();
                Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
                CreatureAtLevel(slot, 3);
                dig.Stock.CapacityGrams = long.MaxValue / 4;
                AimAtStation(slot);
                yield return null;
                long before = dig.Stock.Grams;
                Use(true);
                for (int i = 0; i < frames; i++)
                    yield return null;
                Use(false);
                float hand = (dig.Stock.Grams - before) / 1000f / (frames / 60f);

                yield return Load(Playground);
                player.GetComponent<PlayerSwimController>().enabled = false;
                dig = player.GetComponent<ExcavationTool>();
                var growth = BuyMidSize(slot);
                AimAtStation(slot);
                Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out string message), Is.True, message);
                var field = dig.Companions.Get(growth.kind);
                field.Stock.CapacityGrams = long.MaxValue / 4;
                for (int i = 0; i < 300 && field.State != CompanionState.Digging; i++)
                    yield return null;
                Assert.That(field.State, Is.EqualTo(CompanionState.Digging), field.Reason);
                before = field.Stock.Grams;
                for (int i = 0; i < frames; i++)
                    yield return null;
                float fieldRate = (field.Stock.Grams - before) / 1000f / (frames / 60f);

                yield return Load(Playground);
                var actor = DeployRide(slot);
                PositionForRideDig(actor, Station(slot));
                Assert.That(actor.TryMount(out message), Is.True, message);
                player.GetComponent<FirstPersonLook>().SetView(0f, 12f);
                actor.Stock.CapacityGrams = long.MaxValue / 4;
                before = actor.Stock.Grams;
                Use(true);
                for (int i = 0; i < frames; i++)
                    yield return null;
                Use(false);
                float ride = (actor.Stock.Grams - before) / 1000f / (frames / 60f);
                var level5 = growth.At(CreatureGrowthDefinition.RideLevel);
                string report = $"[D063Rate] {growth.id} handL3={hand:F1} L/s fieldL4={fieldRate:F1} L/s rideL5={ride:F1} L/s " +
                    $"L5fill={level5.companionCapacityLitres / Mathf.Max(ride, 0.001f):F0} s";
                Debug.Log(report);
                TestContext.WriteLine(report);
                Assert.That(hand, Is.Positive);
                Assert.That(fieldRate, Is.Positive);
                Assert.That(ride, Is.Positive);
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
            }
        }

        // Ledge hop landing check: a walkable slope under the feet fits; a ridge inside the footprint does not.
        [UnityTest]
        public IEnumerator LedgeLandingCheckAcceptsSlopesAndRejectsRidgesInsideTheFootprint()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            var check = typeof(CreatureCompanion).GetMethod("LandingClear",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Assert.That(check, Is.Not.Null);
            // Far above the playground so only these test colliders can overlap.
            Vector3 feet = new Vector3(0f, 200f, 0f);
            foreach (float tilt in new[] { 21f, 47.5f })
            {
                Quaternion rotation = Quaternion.Euler(tilt, 0f, 0f);
                var slope = AddRideTestWall(feet - rotation * Vector3.up * 0.5f, new Vector3(12f, 1f, 12f), rotation);
                Physics.SyncTransforms();
                Assert.That((bool)check.Invoke(actor, new object[] { feet, rotation * Vector3.up, Vector3.forward }), Is.True,
                    $"A walkable {tilt}° slope under the feet fits.");
                UnityEngine.Object.DestroyImmediate(slope);
            }

            var floor = AddRideTestWall(feet - Vector3.up * 0.5f, new Vector3(12f, 1f, 12f), Quaternion.identity);
            Physics.SyncTransforms();
            Assert.That((bool)check.Invoke(actor, new object[] { feet, Vector3.up, Vector3.forward }), Is.True, "A flat floor fits.");
            foreach (float distance in new[] { 0.625f, 1.1f })
            {
                var ridge = AddRideTestWall(feet + new Vector3(distance, 0.3f, 0f), new Vector3(0.2f, 0.6f, 4f), Quaternion.identity);
                Physics.SyncTransforms();
                Assert.That((bool)check.Invoke(actor, new object[] { feet, Vector3.up, Vector3.forward }), Is.False,
                    $"A 0.6 m ridge {distance} m from the feet cuts the footprint.");
                UnityEngine.Object.DestroyImmediate(ridge);
            }
            var low = AddRideTestWall(feet + new Vector3(0.625f, 0.15f, 0f), new Vector3(0.2f, 0.3f, 4f), Quaternion.identity);
            Physics.SyncTransforms();
            Assert.That((bool)check.Invoke(actor, new object[] { feet, Vector3.up, Vector3.forward }), Is.True,
                "A bump lower than a step fits.");
            UnityEngine.Object.DestroyImmediate(low);
            UnityEngine.Object.DestroyImmediate(floor);
        }

        [UnityTest]
        public IEnumerator RideCrabBacksOverALowLipWithoutChangingYaw()
        {
            Time.captureDeltaTime = 1f / 60f;
            yield return Load(Playground);
            var actor = MountRideOnFlatFloor(0);
            yield return RideInputForFrames(4);
            Vector3 start = actor.transform.position;
            float yaw = actor.transform.eulerAngles.y;
            // The lip clips the capsule during a ground step and sits below the short hop arc.
            var lip = AddRideTestWall(start + new Vector3(0f, 0.055f, -0.38f), new Vector3(0.6f, 0.1f, 0.02f),
                Quaternion.identity);
            try
            {
                Physics.SyncTransforms();
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.S));
                bool hopped = false;
                for (int frame = 0; frame < 60; frame++)
                {
                    yield return null;
                    hopped |= actor.IsShortSwimming;
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(yaw, actor.transform.eulerAngles.y)), Is.LessThan(0.05f));
                    if (hopped && !actor.IsShortSwimming)
                        break;
                }
                Assert.That(hopped, Is.True, "Reverse input must start a short hop across the lip.");
                Assert.That(actor.IsShortSwimming, Is.False);
                Assert.That(actor.transform.position.z, Is.LessThan(start.z - 0.6f));
                Assert.That(actor.transform.position.y, Is.EqualTo(start.y).Within(0.02f));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(lip);
            }
        }

        // Space hops onto a ledge only when the landing and the path fit. Otherwise the creature stays put.
        [UnityTest]
        public IEnumerator RideHopsOntoALedgeOnlyWhenTheLandingAndPathFit()
        {
            // Fixed frame time, so a hop cannot finish inside the two frames before a mid-hop change.
            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                yield return LedgeHopCases();
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
            }
        }

        private IEnumerator LedgeHopCases()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            var look = player.GetComponent<FirstPersonLook>();
            ExcavationSite patch = null;

            void Ledge(int heightMm)
            {
                if (patch != null)
                    UnityEngine.Object.DestroyImmediate(patch.gameObject);
                patch = CreateRideLedge(heightMm);
            }

            // The ledge edge is at world x = 1.25; the crab starts 2.25 m before it, facing it.
            Vector3 start = RideLedgeStart;
            IEnumerator Hop()
            {
                actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
                Physics.SyncTransforms();
                look.SetView(90f, 12f);
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                for (int i = 0; i < 600 && actor.IsShortSwimming; i++)
                    yield return null;
            }

            Ledge(1000);
            actor.transform.position = start;
            PositionForMount(actor);
            Assert.That(actor.TryMount(out string message), Is.True, message);
            yield return Hop();
            Vector3 landed = actor.transform.position;
            Assert.That(landed.y, Is.EqualTo(EquipmentPlayground.FloorY + 1.025f).Within(0.05f), "Lands on the 1 m ledge.");
            Assert.That(landed.x, Is.GreaterThan(1.25f + 0.5f * 1.25f - 0.01f), "Lands with the body on the ledge.");
            Assert.That(actor.IsShortSwimming, Is.False);

            // Refused hops must not leave the ground at all.
            IEnumerator Refused(string reason)
            {
                actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
                Physics.SyncTransforms();
                look.SetView(90f, 12f);
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
                float highest = start.y;
                for (int i = 0; i < 20; i++)
                {
                    yield return null;
                    Assert.That(actor.IsShortSwimming, Is.False, reason);
                    highest = Mathf.Max(highest, actor.transform.position.y);
                }
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return null;
                Assert.That(highest - start.y, Is.LessThan(0.01f), reason);
                Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.05f), reason);
            }

            IEnumerator StartHop() => StartRideLedgeHop(actor);

            IEnumerator Land() => WaitForRideHopToEnd(actor);

            Ledge(1700);
            yield return Refused("A 1.7 m ledge is more than the climb height.");

            Ledge(1000);
            var block = AddRideTestWall(new Vector3(2.2f, EquipmentPlayground.FloorY + 1.6f, 0f), new Vector3(0.6f, 1.2f, 3f),
                Quaternion.identity);
            Physics.SyncTransforms();
            yield return Refused("Something on the ledge top: the landing does not fit.");
            UnityEngine.Object.DestroyImmediate(block);

            // Something moves into the path after the hop started; the start is still clear, so the creature returns.
            Physics.SyncTransforms();
            yield return StartHop();
            block = AddRideTestWall(new Vector3(0.6f, EquipmentPlayground.FloorY + 2.6f, 0f), new Vector3(0.3f, 3f, 4f),
                Quaternion.identity);
            Physics.SyncTransforms();
            yield return Land();
            Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.05f), "An interrupted hop goes back.");
            Assert.That(actor.IsRidden, Is.True);
            UnityEngine.Object.DestroyImmediate(block);

            // The landing is dug away during the hop: it is checked again and the creature returns.
            Physics.SyncTransforms();
            yield return StartHop();
            var target = new Vector3(landed.x, EquipmentPlayground.FloorY + 1f, 0f);
            // A 1 m dig at the landing only; the start, 3 m back, keeps its ground.
            Assert.That(patch.Dig(target, 1f, 0.4f).Result, Is.EqualTo(DigResult.Dug));
            patch.RebuildAll();
            Physics.SyncTransforms();
            Assert.That(patch.TryGroundHeight(target, out float dug), Is.True);
            Assert.That(EquipmentPlayground.FloorY + 1f - dug, Is.GreaterThan(0.05f), "The dig lowered the landing.");
            Assert.That(actor.IsShortSwimming, Is.True, "Still in the air when the landing changes.");
            yield return Land();
            Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.05f),
                $"A changed landing is refused; ended at {actor.transform.position}, planned {landed}, dug to {dug}.");

            // The start becomes occupied while the creature is in the air: no return into the obstacle.
            Ledge(1000);
            yield return StartHop();
            block = AddRideTestWall(start + Vector3.up * 1.2f, new Vector3(0.6f, 1.2f, 0.6f), Quaternion.identity);
            var pathBlock = AddRideTestWall(new Vector3(0.6f, EquipmentPlayground.FloorY + 2.6f, 0f), new Vector3(0.3f, 3f, 4f),
                Quaternion.identity);
            Physics.SyncTransforms();
            yield return Land();
            Assert.That(actor.IsRidden, Is.False, "With no safe return the creature is collected.");
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            UnityEngine.Object.DestroyImmediate(block);
            UnityEngine.Object.DestroyImmediate(pathBlock);
            Physics.SyncTransforms();
            yield return null;
            Assert.That(actor.TryMount(out message), Is.False, "A held creature is not mounted from the hand.");
            // Place it again through the normal command path and mount.
            var commands = player.GetComponent<ExcavationTool>().Companions;
            Assert.That(commands.TryDeploy(actor.Growth, out message), Is.True, message);
            Assert.That(commands.TryOrder(actor.Growth, CompanionOrder.Wait, out message), Is.True, message);
            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
            PositionForMount(actor);
            Assert.That(actor.TryMount(out message), Is.True, message);

            // Dismounting mid-hop: the creature finishes the checked path, and cannot be mounted until it lands.
            yield return StartHop();
            Assert.That(actor.TryDismount(force: true), Is.True);
            Assert.That(actor.TryMount(out message), Is.False, "No mounting during a hop.");
            yield return Land();
            Assert.That(actor.transform.position.y, Is.EqualTo(landed.y).Within(0.05f), "It lands on the checked ledge.");

            // Dismounted mid-hop, with the start and the path blocked: the creature is collected, not returned
            // into the obstacle.
            Ledge(1000);
            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
            PositionForMount(actor);
            Assert.That(actor.TryMount(out message), Is.True, message);
            yield return StartHop();
            Assert.That(actor.TryDismount(force: true), Is.True);
            block = AddRideTestWall(start + Vector3.up * 1.2f, new Vector3(0.6f, 1.2f, 0.6f), Quaternion.identity);
            pathBlock = AddRideTestWall(new Vector3(0.6f, EquipmentPlayground.FloorY + 2.6f, 0f), new Vector3(0.3f, 3f, 4f),
                Quaternion.identity);
            Physics.SyncTransforms();
            yield return Land();
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held), "No return into an occupied start without a rider.");
            UnityEngine.Object.DestroyImmediate(block);
            UnityEngine.Object.DestroyImmediate(pathBlock);
            Physics.SyncTransforms();
            Assert.That(commands.TryDeploy(actor.Growth, out message), Is.True, message);
            Assert.That(commands.TryOrder(actor.Growth, CompanionOrder.Wait, out message), Is.True, message);

            // The landing sinks by less than the 5 cm tolerance and a low slab (not ground) sits there: the last sweep
            // uses the real placement height, so the creature does not settle into the slab.
            Ledge(1000);
            float ledgeTop = EquipmentPlayground.FloorY + 1f;
            var slab = AddRideTestWall(new Vector3(landed.x, ledgeTop + 0.075f, 0f), new Vector3(2f, 0.04f, 2f),
                Quaternion.identity);
            Physics.SyncTransforms();
            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
            PositionForMount(actor);
            Assert.That(actor.TryMount(out message), Is.True, message);
            yield return StartHop();
            target = new Vector3(landed.x, ledgeTop, 0f);
            Assert.That(patch.Dig(target, 1f, 0.04f).Result, Is.EqualTo(DigResult.Dug));
            patch.RebuildAll();
            Physics.SyncTransforms();
            Assert.That(patch.TryGroundHeight(target, out float sunk), Is.True);
            Assert.That(ledgeTop - sunk, Is.InRange(0.015f, 0.05f), "The landing sank within the tolerance.");
            yield return Land();
            Assert.That(Vector3.Distance(actor.transform.position, start), Is.LessThan(0.05f),
                $"The slab blocks the real landing; ended at {actor.transform.position}.");
            UnityEngine.Object.DestroyImmediate(slab);

            // Releasing Ctrl while Space stays held is not a new Space press.
            Ledge(1000);
            Physics.SyncTransforms();
            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 270f, 0f));
            look.SetView(270f, 12f);
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.LeftCtrl));
            for (int i = 0; i < 3; i++)
                yield return null;
            Assert.That(actor.IsShortSwimming, Is.False, "No ledge behind the creature.");
            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
            look.SetView(90f, 12f);
            Physics.SyncTransforms();
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Assert.That(actor.IsShortSwimming, Is.False, "Ctrl release must not start a hop.");
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;

            actor.transform.SetPositionAndRotation(start, Quaternion.Euler(0f, 90f, 0f));
            look.SetView(90f, 12f);
            Physics.SyncTransforms();
            yield return RideInputForFrames(2, Key.S, Key.Space);
            Assert.That(actor.IsShortSwimming, Is.False, "Reverse cannot launch a ledge hop.");
            yield return RideInputForFrames(16);

            // Space held through the G menu is not a new press when the menu closes; a real press then hops.
            var reader = player.GetComponent<PlayerInputReader>();
            actor.transform.position = start;
            Physics.SyncTransforms();
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.G));
            yield return null;
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.CreatureCommands));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.G));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            for (int i = 0; i < 10; i++)
            {
                yield return null;
                Assert.That(actor.IsShortSwimming, Is.False, "Closing the menu over a held Space must not hop.");
            }
            Assert.That(reader.Menu, Is.EqualTo(PlayerMenu.None));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(actor.IsShortSwimming, Is.True, "A fresh Space press after the menu hops.");
            yield return Land();
            Assert.That(actor.transform.position.y, Is.EqualTo(landed.y).Within(0.05f));

            // Space on open ground with no ledge does nothing.
            Ledge(0);
            Assert.That(actor.IsRidden, Is.True);
            yield return Refused("No ledge, no hop.");
            Assert.That(actor.IsRidden, Is.True);
        }

        [UnityTest]
        public IEnumerator RideLedgeHopSurvivesDeathMidHop()
        {
            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                yield return Load(Playground);
                var actor = DeployRide(0);
                CreateRideLedge(1000);
                var vitals = player.GetComponent<PlayerVitals>();
                bool diedMidHop = false;
                bool respawned = false;
                float liftAtDeath = 0f;
                vitals.Died += () =>
                {
                    diedMidHop = actor.IsRidden && actor.IsShortSwimming;
                    liftAtDeath = actor.transform.position.y - RideLedgeStart.y;
                };
                vitals.Respawned += () => respawned = true;

                actor.transform.position = RideLedgeStart;
                PositionForMount(actor);
                Assert.That(actor.TryMount(out string message), Is.True, message);
                yield return StartRideLedgeHop(actor);

                // The takeoff is inside the spawn refill zone. Let PlayerVitals.Update deliver the lethal tick.
                InScene<RefillZone>().Single(zone => zone.IsCamp).enabled = false;
                vitals.Vitals.Tick(new VitalsInput { DeltaTime = 200f, Depth = vitals.Depth, Immortal = true });
                vitals.FreezeVitals = false;
                for (int i = 0; i < 30 && !respawned; i++)
                    yield return null;

                Assert.That(diedMidHop, Is.True, "The diver dies during the mounted hop.");
                Assert.That(liftAtDeath, Is.GreaterThan(0.1f), "The creature has lifted off when the diver dies.");
                Assert.That(respawned, Is.True);
                Assert.That(vitals.Vitals.IsDead, Is.False);
                Assert.That(actor.IsRidden, Is.False);
                Assert.That(player.GetComponent<PlayerSwimController>().enabled, Is.True);
                Assert.That(player.GetComponent<CharacterController>().enabled, Is.True);

                yield return WaitForRideHopToEnd(actor);
                Assert.That(actor.IsShortSwimming, Is.False);
                Assert.That(actor.State, Is.Not.EqualTo(CompanionState.Held));
                Vector3 feet = actor.transform.position;
                bool reachedLedge = Mathf.Abs(feet.y - (EquipmentPlayground.FloorY + 1.025f)) <= 0.05f &&
                    feet.x > 1.25f + 0.5f * 1.25f - 0.01f;
                bool returnedToStart = Vector3.Distance(feet, RideLedgeStart) <= 0.05f;
                Assert.That(reachedLedge || returnedToStart, Is.True,
                    $"The creature settles at the ledge or takeoff point. It ended at {feet}.");
                Assert.That(HasGroundBelow(actor, 0.1f), Is.True, "There is ground within 0.1 m below the creature's feet.");

                PositionForMount(actor);
                Assert.That(actor.TryMount(out message), Is.True, message);
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
            }
        }

        [UnityTest]
        public IEnumerator RideLedgeHopIsClosedBySaveAndLoad()
        {
            float previousCapture = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 60f;
            try
            {
                yield return Load(Playground);
                Assert.That(saves.ResolvedSaveRoot, Is.EqualTo(Path.GetFullPath(root)));
                var actor = DeployRide(0);
                CreateRideLedge(1000);

                // Seed sediment from a saved patch so the creature is recreated by loading the save.
                var station = Station(0);
                Assert.That(station.Patch.Dig(station.Position, 0.25f, 0.01f).Result, Is.EqualTo(DigResult.Dug));
                long carried = station.Patch.Stock.TransferTo(actor.Stock);
                Assert.That(carried, Is.Positive);

                actor.transform.position = RideLedgeStart;
                PositionForMount(actor);
                Assert.That(actor.TryMount(out string message), Is.True, message);
                yield return StartRideLedgeHop(actor);
                yield return null; // Give the feet time to clear the takeoff height by 0.1 m.

                long sequence = saves.SaveSequence;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.F5));
                for (int i = 0; i < 60 && saves.SaveSequence <= sequence; i++)
                {
                    // SaveManager writes in LateUpdate. Verify the current frame before yielding.
                    int frame = Time.frameCount;
                    Assert.That(actor.IsRidden, Is.True, $"The creature should be ridden on frame {frame}.");
                    Assert.That(actor.IsShortSwimming, Is.True, $"The hop should be active on frame {frame}.");
                    Assert.That(actor.transform.position.y - RideLedgeStart.y, Is.GreaterThan(0.1f),
                        $"The creature should have lifted off on frame {frame}.");
                    Assert.That(HasGroundBelow(actor, 0.1f), Is.False,
                        $"The creature should clear the ground by more than 0.1 m on frame {frame}.");
                    yield return null;
                    if (i == 0)
                        InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                }
                Assert.That(saves.SaveSequence, Is.GreaterThan(sequence), player.LastMessage);
                long writtenSequence = saves.SaveSequence;
                var growth = actor.Growth;
                yield return Load(Playground);

                Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
                Assert.That(saves.SaveSequence, Is.EqualTo(writtenSequence));
                var commands = player.GetComponent<ExcavationTool>().Companions;
                actor = commands.Get(growth.kind);
                Assert.That(actor, Is.Not.Null);
                // ATL-C02: the creature reloads in the field, settled and waiting; the hop and the ride are closed.
                Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
                Assert.That(actor.IsShortSwimming, Is.False);
                Assert.That(actor.IsRidden, Is.False);
                Assert.That(actor.Stock.Grams, Is.EqualTo(carried));
                for (int i = 0; i < 3; i++)
                {
                    yield return null;
                    Assert.That(actor.IsShortSwimming, Is.False, "The redeployed creature stays settled.");
                }
                Assert.That(HasGroundBelow(actor, 0.1f), Is.True, "The redeployed creature has ground within 0.1 m of its feet.");
                PositionForMount(actor);
                Assert.That(actor.TryMount(out message), Is.True, message);
            }
            finally
            {
                Time.captureDeltaTime = previousCapture;
            }
        }

        private bool HasGroundBelow(CreatureCompanion actor, float maxDistance)
        {
            var isPlaygroundGround = typeof(EquipmentPlayground).GetMethod("IsPlaygroundFloor",
                System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
            Assert.That(isPlaygroundGround, Is.Not.Null);
            Physics.SyncTransforms();
            return Physics.RaycastAll(actor.transform.position, Vector3.down, maxDistance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                .Any(hit =>
                {
                    Collider collider = hit.collider;
                    return !collider.transform.IsChildOf(actor.transform) && !collider.transform.IsChildOf(player.transform) &&
                        (ExcavationSite.OwnerOf(collider) != null || collider is TerrainCollider ||
                            (bool)isPlaygroundGround.Invoke(null, new object[] { collider }));
                });
        }

        private ExcavationSite CreateRideRidgePatch()
        {
            const int cells = ExcavationGrid.ChunkCells, spacingMm = 125, samplesX = 2 * cells + 1;
            var surface = new int[samplesX * (cells + 1)];
            // The east chunk has a sloped lip at x=0 reaching 0.29 m and a 1.10 m ridge at x=0.75.
            for (int z = 0; z <= cells; z++)
            {
                surface[z * samplesX + cells] = 280;
                for (int x = cells + 1; x < samplesX; x++)
                    surface[z * samplesX + x] = x < cells + 6 ? 290 : 1100;
            }

            var root = new GameObject("Ride ridge test");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = new Vector3(-4f, EquipmentPlayground.FloorY, -2f);
            var patch = root.AddComponent<ExcavationSite>();
            var floor = Enumerable.Repeat(-1100, surface.Length).ToArray();
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/Atlantis/Content/Models/Materials/Visual_Sand.mat");
            patch.Configure("excavation.test.ride_ridge", 1, 2, 1, spacingMm, 1000,
                EquipmentPlayground.SedimentCapacity, sand, surface, floor);
            root.SetActive(true);
            Physics.SyncTransforms();
            return patch;
        }

        private ExcavationSite CreateRideLedge(int heightMm)
        {
            const int chunks = 2;
            const int side = chunks * ExcavationGrid.ChunkCells;
            const int spacingMm = 250;
            var ledge = new GameObject("Ride ledge test");
            ledge.SetActive(false);
            SceneManager.MoveGameObjectToScene(ledge, scene);
            ledge.transform.position = new Vector3(-8f, EquipmentPlayground.FloorY, -8f);
            var patch = ledge.AddComponent<ExcavationSite>();
            var surface = new int[(side + 1) * (side + 1)];
            for (int z = 0; z <= side; z++)
            for (int x = 0; x <= side; x++)
                surface[z * (side + 1) + x] = x >= 37 ? heightMm : 0;
            var floor = Enumerable.Repeat(-1100, surface.Length).ToArray();
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/Atlantis/Content/Models/Materials/Visual_Sand.mat");
            patch.Configure("excavation.test.ride_ledge", 1, chunks, chunks, spacingMm, 1000,
                EquipmentPlayground.SedimentCapacity, sand, surface, floor);
            ledge.SetActive(true);
            patch.RebuildAll();
            player.GetComponent<ExcavationTool>().RestrictDiggingToSavedSites(InScene<ExcavationSite>().Select(site => site.State));
            Physics.SyncTransforms();
            return patch;
        }

        private IEnumerator StartRideLedgeHop(CreatureCompanion actor)
        {
            actor.transform.SetPositionAndRotation(RideLedgeStart, Quaternion.Euler(0f, 90f, 0f));
            Physics.SyncTransforms();
            player.GetComponent<FirstPersonLook>().SetView(90f, 12f);
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space));
            yield return null;
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(actor.IsShortSwimming, Is.True, "The hop has started.");
        }

        private static IEnumerator WaitForRideHopToEnd(CreatureCompanion actor)
        {
            for (int i = 0; i < 600 && actor.IsShortSwimming; i++)
                yield return null;
        }

        private const float CreatureRideMargin = 1.6f;

        [UnityTest]
        public IEnumerator RideTracksWalkableSlopeWithoutLeavingTheGround()
        {
            yield return Load(Playground);
            var actor = DeployRide(1);
            var station = Station(1);
            Vector3 start = station.Position + Vector3.back * 1.25f;
            Assert.That(station.Patch.TryGroundHeight(start, out float ground), Is.True);
            start.y = ground + 0.025f;
            actor.transform.SetPositionAndRotation(start, Quaternion.identity);
            PositionForMount(actor);
            Assert.That(actor.TryMount(out string message), Is.True, message);
            player.GetComponent<FirstPersonLook>().SetView(0f, 12f);

            float highest = start.y;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
            for (int i = 0; i < 18; i++)
            {
                yield return null;
                AssertOnPublishedPatch(actor, station.Patch);
                highest = Mathf.Max(highest, actor.transform.position.y);
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Assert.That(highest - start.y, Is.GreaterThan(0.25f));
            Assert.That(actor.transform.position.z - start.z, Is.GreaterThan(1.3f));
        }

        [UnityTest]
        public IEnumerator RideDoesNotHopOntoASteepNaturalSlope()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            const float floor = EquipmentPlayground.FloorY - 1.4f;
            const int resolution = 33;
            var terrainData = new TerrainData { heightmapResolution = resolution, size = new Vector3(8f, 5f, 4f) };
            var slope = new GameObject("Ride test natural slope");
            SceneManager.MoveGameObjectToScene(slope, scene);
            try
            {
                var heights = new float[resolution, resolution];
                for (int z = 0; z < resolution; z++)
                    for (int x = 0; x < resolution; x++)
                        heights[z, x] = (float)z / (resolution - 1);
                terrainData.SetHeights(0, 0, heights);
                slope.transform.position = new Vector3(-4f, floor, 0f);
                var terrain = slope.AddComponent<TerrainCollider>();
                terrain.terrainData = terrainData;

                Vector3 start = new(0f, floor + 0.025f, -0.7f);
                actor.transform.SetPositionAndRotation(start, Quaternion.identity);
                PositionForMount(actor);
                Assert.That(terrain.Raycast(new Ray(new Vector3(0f, floor + 3f, 0.5f), Vector3.down),
                    out var steepGround, 3f), Is.True);
                Assert.That(steepGround.normal.y, Is.LessThan(0.67f));
                Assert.That(ExcavationSite.OwnerOf(steepGround.collider), Is.Null);
                Assert.That(actor.TryMount(out string message), Is.True, message);
                var look = player.GetComponent<FirstPersonLook>();
                look.SetView(0f, 12f);

                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Space, Key.W));
                float highest = start.y;
                for (int i = 0; i < 40; i++)
                {
                    yield return null;
                    highest = Mathf.Max(highest, actor.transform.position.y);
                }
                Assert.That(highest - start.y, Is.LessThan(0.47f), "A slope steeper than walkable is not a ledge.");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return new WaitForSeconds(0.5f);

                Vector3 settled = actor.transform.position;
                Assert.That(settled.y, Is.EqualTo(start.y).Within(0.08f));
                Assert.That(settled.z, Is.LessThan(0f));
                Assert.That(actor.IsShortSwimming, Is.False);
                yield return RideInputForFrames(29, Key.D);
                yield return RideInputForFrames(8);
                Assert.That(actor.transform.eulerAngles.y, Is.EqualTo(90f).Within(4f));
                yield return RideInputForFrames(24, Key.W);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Assert.That(actor.transform.position.x - settled.x, Is.GreaterThan(0.7f));
            }
            finally
            {
                UnityEngine.Object.Destroy(slope);
                UnityEngine.Object.Destroy(terrainData);
            }
        }

        [UnityTest]
        public IEnumerator RideClimbsOutOfAnExcavatedPitInFourDirections()
        {
            yield return Load(Playground);
            var actor = DeployRide(0);
            const int chunks = 2;
            const int side = chunks * ExcavationGrid.ChunkCells;
            const int spacingMm = 250;
            Vector3 center = new(0f, EquipmentPlayground.FloorY, 0f);
            float half = side * spacingMm / 2000f;
            var patchRoot = new GameObject("Ride pit test");
            patchRoot.SetActive(false);
            SceneManager.MoveGameObjectToScene(patchRoot, scene);
            patchRoot.transform.position = center - new Vector3(half, 0f, half);
            var patch = patchRoot.AddComponent<ExcavationSite>();
            var surface = new int[(side + 1) * (side + 1)];
            var floor = Enumerable.Repeat(-1100, surface.Length).ToArray();
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/Atlantis/Content/Models/Materials/Visual_Sand.mat");
            patch.Configure("excavation.test.ride_pit", 1, chunks, chunks, spacingMm, 1000,
                EquipmentPlayground.SedimentCapacity, sand, surface, floor);
            patchRoot.SetActive(true);
            var dig = player.GetComponent<ExcavationTool>();
            dig.RestrictDiggingToSavedSites(InScene<ExcavationSite>().Select(site => site.State));
            for (int i = 0; i < 4; i++)
                Assert.That(patch.DigWide(center).Result, Is.EqualTo(DigResult.Dug));
            patch.RebuildAll();
            Physics.SyncTransforms();
            Assert.That(patch.TryGroundHeight(center, out float bottom), Is.True);
            Assert.That(center.y - bottom, Is.GreaterThan(0.75f).And.LessThanOrEqualTo(1.5f));
            Assert.That(patch.TryPublishedGroundHeight(new Ray(center + Vector3.up, Vector3.down), out float colliderBottom), Is.True);
            Assert.That(colliderBottom, Is.EqualTo(bottom).Within(0.02f));
            float rim = center.y;
            center.y = bottom + 0.025f;
            actor.transform.position = center;
            PositionForMount(actor);
            Assert.That(actor.TryMount(out string message), Is.True, message);

            foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
            {
                actor.transform.SetPositionAndRotation(center, Quaternion.Euler(0f, yaw, 0f));
                Vector3 heading = actor.transform.forward;
                player.GetComponent<FirstPersonLook>().SetView(yaw, 12f);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W));
                for (int i = 0; i < 28; i++)
                    yield return null;
                Assert.That(actor.transform.position.y, Is.LessThan(bottom + 0.5f));
                Assert.That(Vector3.Dot(actor.transform.position - center, heading), Is.LessThan(3.25f), $"yaw {yaw}");
                float climbStart = actor.transform.position.y;
                float highest = climbStart;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.Space));
                yield return null;
                yield return null;
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                Assert.That(actor.IsShortSwimming, Is.True, $"yaw {yaw}: the ledge hop starts");
                for (int i = 0; i < 600 && actor.IsShortSwimming; i++)
                {
                    yield return null;
                    highest = Mathf.Max(highest, actor.transform.position.y);
                }
                Assert.That(actor.transform.position.y, Is.EqualTo(rim + 0.025f).Within(0.12f), $"yaw {yaw}");
                Assert.That(Vector3.Dot(actor.transform.position - center, heading), Is.GreaterThan(3.25f), $"yaw {yaw}");
                Assert.That(highest - climbStart, Is.GreaterThan(0.75f).And.LessThanOrEqualTo(1.65f), $"yaw {yaw}");
                Assert.That(actor.IsShortSwimming, Is.False, $"yaw {yaw}");
            }
        }

        [UnityTest]
        public IEnumerator LevelThreeStrokeIsCancelledWhenCrabBecomesFieldOnly(
            [ValueSource(nameof(CrabLongFrameCases))] bool afterContact)
        {
            yield return Load(Playground);
            var growth = player.Content.FindGrowth(ExcavationToolKind.Shovel);
            var dig = player.GetComponent<ExcavationTool>();
            var patch = Station(0).Patch;
            player.GetComponent<PlayerSwimController>().enabled = false;
            AimAtStation(0);
            var current = CreatureAtLevel(0, 3);
            yield return WaitForClip(current, "Idle");
            Use(true);
            for (int i = 0; i < 10 && double.IsNegativeInfinity(dig.ShovelStarted); i++)
                yield return null;
            Assert.That(dig.ShovelProgress, Is.LessThan(ExcavationTool.ShovelBiteProgress));
            if (afterContact)
                for (int i = 0; i < 45 && patch.State.RemovedGrams == 0; i++)
                    yield return null;
            long removed = patch.State.RemovedGrams;
            Assert.That(removed > 0, Is.EqualTo(afterContact));
            var economy = SalvageWorld.Find(scene).Economy;
            Assert.That(growth.TryPurchase(economy, 4), Is.EqualTo(EconomyResult.Success));
            Assert.That(dig.ShovelStarted, Is.EqualTo(double.NegativeInfinity));
            Assert.That(dig.ActiveTool?.kind, Is.Not.EqualTo(ExcavationToolKind.Shovel));
            for (int i = 0; i < 30; i++)
                yield return null;
            Use(false);
            Assert.That(patch.State.RemovedGrams, Is.EqualTo(removed));
            Assert.That(patch.State.RemovedGrams, Is.EqualTo(dig.Stock.Grams + patch.State.DispersedGrams));
        }

        [UnityTest]
        public IEnumerator ThirdCreatureCanDeployWhileBothPrimariesAreInTheWorld()
        {
            yield return Load(Playground);
            var crab = BuyMidSize(0);
            var snail = BuyMidSize(1);
            var dig = player.GetComponent<ExcavationTool>();
            var commands = dig.Companions;
            Assert.That(commands.TryDeploy(crab, out string message), Is.True, message);
            Assert.That(commands.TryDeploy(snail, out message), Is.True, message);
            Assert.That(commands.ActiveCount, Is.EqualTo(2));
            Assert.That(dig.SelectEquipmentSlot(0), Is.False);
            Assert.That(dig.SelectEquipmentSlot(1), Is.False);
            Assert.That(commands.TryOrder(crab, CompanionOrder.Wait, out message), Is.True, message);

            // ATL-C02 permits a third actor, while deploying the same actor twice is still refused.
            Assert.That(commands.TryDeploy(crab, out message), Is.False);
            Assert.That(message, Is.EqualTo("Canlı zaten sahada"));
            var economy = SalvageWorld.Find(scene).Economy;
            economy.CreditIncome(crab.fleetPrice);
            Assert.That(commands.TryBuyExtra(crab, 2), Is.EqualTo(EconomyResult.Success));
            Assert.That(commands.TryDeploy(crab.id + ".2", out message), Is.True, message);
            Assert.That(commands.ActiveCount, Is.EqualTo(3));
            Assert.That(InScene<CreatureCompanion>().Length, Is.EqualTo(3));
            Assert.That(commands.Get(crab.kind).State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(commands.TryOrder(crab, CompanionOrder.Follow, out message), Is.True, message);
        }

        [UnityTest]
        public IEnumerator CompanionSaveAtTheOldCapacityLoadsIntoTheLargerStock(
            [ValueSource(nameof(LegacyCompanionCapacities))] (int Slot, int Level, int Litres) legacy)
        {
            yield return Load(Playground);
            Assert.That(saves.ResolvedSaveRoot, Is.EqualTo(Path.GetFullPath(root)));
            var commands = player.GetComponent<ExcavationTool>().Companions;
            CreatureCompanion actor;
            if (legacy.Level == CreatureGrowthDefinition.RideLevel)
                actor = DeployRide(legacy.Slot);
            else
            {
                var growth = BuyMidSize(legacy.Slot);
                Assert.That(commands.TryDeploy(growth, out string message), Is.True, message);
                actor = commands.Get(growth.kind);
            }

            var track = actor.Growth;
            long oldCapacity = legacy.Litres * 1000L;
            actor.Stock.CapacityGrams = oldCapacity;
            var source = Station(0).Patch.State;
            FillCompanionFromSand(source, actor.Stock, oldCapacity);
            Assert.That(actor.Stock.Free, Is.Zero);
            long sequence = saves.SaveSequence;
            saves.SaveOnExit();
            Assert.That(saves.SaveSequence, Is.GreaterThan(sequence));
            var snapshot = ReadSnapshot(saves);
            var saved = snapshot.playerStates[0].companionSediment.Single();
            Assert.That(saved.grams, Is.EqualTo(oldCapacity));

            // ATL-C02 restores field placement for new saves. Remove the fleet block to exercise the old format.
            string path = MainFile(saves);
            string legacyJson = File.ReadAllText(path).Replace("\"fleet\":" + JsonUtility.ToJson(snapshot.fleet) + ",", "");
            Assert.That(legacyJson, Does.Not.Contain("\"fleet\""));
            File.WriteAllText(path, legacyJson);

            yield return Load(Playground);
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            actor = player.GetComponent<ExcavationTool>().Companions.Get(track.kind);
            Assert.That(actor, Is.Not.Null);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Held));
            Assert.That(actor.Stock.CapacityGrams, Is.EqualTo(track.At(legacy.Level).CompanionCapacityGrams));
            Assert.That(actor.Stock.Free, Is.Positive);
            Assert.That(actor.Stock.Grams, Is.EqualTo(oldCapacity));
            Assert.That(actor.Stock.CaptureRegions().Single().regionId, Is.EqualTo(source.RegionId));
        }

        [UnityTest]
        public IEnumerator LegacyGrowthSaveWithoutCompanionBlockLoadsWithEmptyHeldCreatures()
        {
            yield return Load(Playground);
            CreatureAtLevel(0, 3);
            CreatureAtLevel(1, 3);
            long sequence = saves.SaveSequence;
            yield return Tap(Key.F5);
            yield return WaitForSave(sequence);
            string path = MainFile(saves);
            string json = File.ReadAllText(path).Replace("\"companionSediment\":[],", string.Empty)
                .Replace("\"companionSediment\":null,", string.Empty);
            Assert.That(json, Does.Not.Contain("\"companionSediment\""));
            var old = SaveData.ParseJson(json);
            Assert.That(old.schemaVersion, Is.EqualTo(7));
            Assert.That(old.playerStates[0].companionSediment, Is.Null);
            File.WriteAllText(path, json);

            yield return Load(Playground);
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.Companions.ActiveCount, Is.Zero);
            Assert.That(InScene<CreatureCompanion>(), Is.Empty);
            Assert.That(dig.Companions.CaptureSediment(), Is.Null);
            foreach (var kind in new[] { ExcavationToolKind.Shovel, ExcavationToolKind.Vacuum })
            {
                var growth = player.Content.FindGrowth(kind);
                Assert.That(dig.CreatureLevel(growth), Is.EqualTo(3));
                Assert.That(dig.EquipmentSlotLockReason((int)kind), Is.Null);
                Assert.That(dig.Companions.TryDeploy(growth, out _), Is.False);
            }

            var crab = BuyMidSize(0);
            AimAtStation(0);
            Assert.That(dig.Companions.TryDeploy(crab, out string message), Is.True, message);
            Physics.SyncTransforms();
            Assert.That(dig.Companions.Get(crab.kind).Stock.Grams, Is.Zero);
            Assert.That(dig.Companions.TryOrder(crab, CompanionOrder.PickUp, out message), Is.True, message);
            Assert.That(dig.Companions.Get(crab.kind).State, Is.EqualTo(CompanionState.Held));
        }

        [UnityTest]
        public IEnumerator CompanionRejectsInvalidAimAndStopsAtObstacleWithinRouteTimeout()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            CreatureAtLevel(0, 3);
            var growth = player.Content.FindGrowth(ExcavationToolKind.Shovel);
            Assert.That(growth.TryPurchase(SalvageWorld.Find(scene).Economy, 4), Is.EqualTo(EconomyResult.Success));
            var dig = player.GetComponent<ExcavationTool>();
            var look = player.GetComponent<FirstPersonLook>();
            look.SetView(0f, -60f);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out string message), Is.False);
            Assert.That(message, Is.EqualTo(dig.TargetHint(ExcavationTarget.Outside)));
            var station = Station(0);
            // Companion orders use the 20 m command range, not the 3 m hand reach.
            AimAtPatch(station.Position, station.Patch, eyeHeight: ExcavationTool.CompanionCommandRange + 2f);
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out message), Is.False);
            Assert.That(message, Is.EqualTo(dig.TargetHint(ExcavationTarget.TooFar)));
            AimAtStation(0);
            dig.RestrictDiggingToSavedSites(Array.Empty<ExcavationState>());
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out message), Is.False);
            Assert.That(message, Is.EqualTo(dig.TargetHint(ExcavationTarget.Locked)));
            dig.RestrictDiggingToSavedSites(InScene<ExcavationSite>().Select(site => site.State));
            Assert.That(dig.Companions.TryOrder(growth, CompanionOrder.Dig, out message), Is.True, message);
            var actor = dig.Companions.Get(growth.kind);
            var wall = new GameObject("D06.2 route obstacle");
            SceneManager.MoveGameObjectToScene(wall, scene);
            Vector3 path = station.Position - actor.transform.position;
            path.y = 0f;
            var towardTarget = path.normalized;
            Vector3 midpoint = actor.transform.position + path * 0.5f;
            wall.transform.SetPositionAndRotation(midpoint + Vector3.up, Quaternion.LookRotation(path));
            wall.AddComponent<BoxCollider>().size = new Vector3(5f, 2.2f, 0.16f);
            Physics.SyncTransforms();

            for (int frame = 0; frame < 435 && actor.State == CompanionState.MovingToTarget; frame++)
            {
                Assert.That(Vector3.Dot(actor.transform.position - midpoint, towardTarget), Is.LessThan(0f));
                yield return null;
            }
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(actor.Reason, Is.EqualTo("Hedefe ulaşılamıyor"));
            Assert.That(actor.Stock.Grams, Is.Zero);
        }

        [UnityTest]
        public IEnumerator CreatureDigEventsUseTheGrownFootprintPowerAndCadence([ValueSource(nameof(CreatureSlots))] int slot)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            var station = Station(slot);
            var growth = player.Content.FindGrowth(slot == 0 ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum);
            var baseline = slot == 0 ? dig.Shovel : dig.Vacuum;
            double previousVolume = 0d;
            float starterFootprint = 0f;
            foreach (int level in CreatureLevels)
            {
                station.Interact(player);
                var model = CreatureAtLevel(slot, level);
                Assert.That(dig.SelectEquipmentSlot(slot), Is.True);
                AimAtStation(slot);
                yield return WaitForClip(model, "Idle");
                var state = station.Patch.State;
                long firstCommand = state.LastCommandId;
                int samples = slot == 0 ? 3 : 20;
                var times = new List<(double Time, long Command)>();
                ExcavationToolDefinition applied = null;
                double volume = 0d;
                float footprint = 0f;
                Vector3 centre = default;
                dig.Dug += Measure;
                Use(true);
                for (int frame = 0; frame < 100 && state.LastCommandId - firstCommand < samples; frame++)
                    yield return null;
                Use(false);
                dig.Dug -= Measure;

                Assert.That(state.LastCommandId - firstCommand, Is.EqualTo(samples));
                Assert.That(times.Count, Is.GreaterThanOrEqualTo(3), $"Level {level}");
                CreatureGrowthLevel stats = growth.At(level);
                Assert.That(applied.ArcadeRadius, Is.EqualTo(baseline.ArcadeRadius * stats.width).Within(0.0001f));
                float interval = baseline.ArcadeIntervalSeconds / (slot == 0 ? stats.speed : 1f);
                // Vacuum commands whose cut is still fractional may fall between two published terrain changes.
                Assert.That(times[2].Time - times[0].Time,
                    Is.EqualTo(interval * (times[2].Command - times[0].Command)).Within(Time.captureDeltaTime * 2f));
                if (slot == 1)
                    MeasureFootprint();
                Assert.That(volume, Is.GreaterThan(previousVolume));
                previousVolume = volume;
                if (level == 1)
                    starterFootprint = footprint;
                if (level == 3)
                    Assert.That(footprint, Is.GreaterThan(starterFootprint));
                yield return null;

                void Measure(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point)
                {
                    if (outcome.Result != DigResult.Dug)
                        return;
                    times.Add((Time.timeAsDouble, state.LastCommandId));
                    if (slot == 1 || times.Count == 1)
                        volume += outcome.VolumeLitres;
                    if (times.Count == 1)
                    {
                        applied = definition;
                        centre = station.Patch.ToLocal(point);
                        if (slot == 0)
                            MeasureFootprint();
                    }
                }

                void MeasureFootprint()
                {
                    var grid = state.Grid;
                    for (int z = 0; z < grid.SamplesZ; z++)
                    for (int x = 0; x < grid.SamplesX; x++)
                        if (grid.HeightMm(x, z) < grid.BaseMm(x, z))
                            footprint = Mathf.Max(footprint, Vector2.Distance(new Vector2(centre.x, centre.z),
                                new Vector2(x, z) * grid.Spacing));
                }
            }
        }

        [UnityTest]
        public IEnumerator CrabGrowthFinishesTheCurrentStrokeWithItsOriginalStatsAndModel(
            [ValueSource(nameof(CrabLongFrameCases))] bool longFrame)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            AimAtStation(0);
            var starterModel = CreatureAtLevel(0, 1);
            yield return WaitForClip(starterModel, "Idle");
            var starter = dig.ActiveTool;
            var bites = new List<ExcavationToolDefinition>();
            float captureDelta = Time.captureDeltaTime;
            float maxDelta = Time.maximumDeltaTime;
            try
            {
                Use(true);
                for (int frame = 0; frame < 8 && double.IsNegativeInfinity(dig.ShovelStarted); frame++)
                    yield return null;
                Assert.That(dig.ShovelProgress, Is.LessThan(ExcavationTool.ShovelBiteProgress));
                CreatureToolVisual grown = CreatureAtLevel(0, 2);
                int biteFrame = -1;
                dig.Dug += (definition, _, _) =>
                {
                    Assert.That(starterModel.gameObject.activeInHierarchy, Is.True);
                    Assert.That(grown.gameObject.activeInHierarchy, Is.False);
                    bites.Add(definition);
                    biteFrame = Time.frameCount;
                };
                Assert.That(dig.ActiveTool, Is.SameAs(starter));
                Assert.That(dig.EquipmentSlot, Is.Zero);
                Use(false);
                if (longFrame)
                {
                    float interval = dig.Site.IntervalSeconds(starter);
                    Time.maximumDeltaTime = Mathf.Max(maxDelta, interval + 0.05f);
                    Time.captureDeltaTime = interval + 0.05f;
                }
                for (int frame = 0; frame < 30 && bites.Count == 0; frame++)
                    yield return null;
                Assert.That(bites, Is.EqualTo(new[] { starter }));
                if (longFrame)
                {
                    Time.captureDeltaTime = captureDelta;
                    Time.maximumDeltaTime = maxDelta;
                    Assert.That(Time.frameCount, Is.EqualTo(biteFrame));
                    Assert.That(dig.ShovelStarted, Is.EqualTo(double.NegativeInfinity), "The bite frame also ended the stroke.");
                    Assert.That(dig.ActiveTool, Is.Not.SameAs(starter), "The grown stats are ready before the bite frame renders.");
                }
                else
                    yield return null;
                Assert.That(starterModel.gameObject.activeInHierarchy, Is.True, "Keep the starter visible through the bite frame.");
                Assert.That(grown.gameObject.activeInHierarchy, Is.False);
                for (int frame = 0; frame < 60 && (dig.ActiveTool == starter || !grown.gameObject.activeSelf); frame++)
                    yield return null;
                Assert.That(bites, Is.EqualTo(new[] { starter }));
                Assert.That(grown.gameObject.activeSelf, Is.True);
                Assert.That(starterModel.gameObject.activeSelf, Is.False);
                Assert.That(dig.ActiveTool, Is.Not.SameAs(starter));
                Assert.That(dig.EquipmentSlot, Is.Zero);
            }
            finally
            {
                Time.captureDeltaTime = captureDelta;
                Time.maximumDeltaTime = maxDelta;
            }
        }

        private static void AssertSnailRimUnoccluded(Camera camera, AtlanteanCharacter body, CreatureToolVisual snail)
        {
            Transform[] rim = snail.EffectSocket.parent.GetComponentsInChildren<Transform>()
                .Where(bone => bone.name.StartsWith("Lip.", StringComparison.Ordinal)).ToArray();
            Assert.That(rim.Length, Is.EqualTo(8));
            foreach (Transform point in rim)
            {
                Vector3 projected = camera.WorldToViewportPoint(point.position);
                Assert.That(projected.z, Is.GreaterThan(camera.nearClipPlane), point.name);
                Assert.That(projected.x, Is.InRange(0f, 1f), point.name);
                Assert.That(projected.y, Is.InRange(0f, 1f), point.name);
            }
            var snailSkin = snail.GetComponentInChildren<SkinnedMeshRenderer>();
            var surfaces = body.GetComponentsInChildren<SkinnedMeshRenderer>().Where(skin =>
                skin.name == "Body_Clothing_Hands" || skin.name.StartsWith("Patterned_Cuff_", StringComparison.Ordinal));
            var occlusions = new List<string>();
            foreach (SkinnedMeshRenderer skin in surfaces)
            {
                var mesh = new Mesh();
                var probe = new GameObject("Snail visibility probe") { layer = 2 };
                try
                {
                    skin.BakeMesh(mesh);
                    probe.transform.SetParent(skin.transform, false);
                    var collider = probe.AddComponent<MeshCollider>();
                    collider.sharedMesh = mesh;
                    Physics.SyncTransforms();
                    // The rim bones sit inside the lip. Allow its own skin at the end of the ray.
                    float surfaceTolerance = skin == snailSkin ? 0.022f : 0.003f;
                    foreach (Transform point in rim.Append(snail.EffectSocket))
                    {
                        Vector3 ray = point.position - camera.transform.position;
                        if (collider.Raycast(new Ray(camera.transform.position, ray), out RaycastHit hit, ray.magnitude - surfaceTolerance))
                        {
                            string surface = skin == snailSkin || skin.name == "Body_Clothing_Hands"
                                ? $"{skin.name} (dominant bone {DominantHitBone(skin, mesh, hit)})" : skin.name;
                            occlusions.Add($"{surface} blocks the view of {point.name} " +
                                $"{(ray.magnitude - hit.distance) * 1000f:F0} mm in front of the point.");
                            if (skin == snailSkin)
                            {
                                Transform socket = snail.EffectSocket;
                                TestContext.WriteLine($"{point.name} in funnel space. " +
                                    $"Eye {socket.InverseTransformPoint(camera.transform.position):F4}, " +
                                    $"hit {socket.InverseTransformPoint(hit.point):F4}.");
                            }
                        }
                    }
                }
                finally
                {
                    probe.SetActive(false);
                    UnityEngine.Object.Destroy(probe);
                    UnityEngine.Object.Destroy(mesh);
                }
            }
            Vector3 forward = camera.transform.forward;
            float pitch = Vector3.Angle(forward, Vector3.ProjectOnPlane(forward, Vector3.up));
            Assert.That(occlusions.Count, Is.Zero, $"Camera pitch {pitch:F1} degrees. {string.Join(" ", occlusions)}");
        }

        private static string DominantHitBone(SkinnedMeshRenderer skin, Mesh baked, RaycastHit hit)
        {
            if (hit.triangleIndex < 0)
                return "unavailable";

            int[] triangles = baked.triangles;
            Transform[] bones = skin.bones;
            int first = hit.triangleIndex * 3;
            if (first + 2 >= triangles.Length || bones.Length == 0)
                return "unavailable";
            if (!skin.sharedMesh.isReadable)
                return DominantBakedHitBone(skin, baked, hit, triangles, first, bones);
            BoneWeight[] weights = skin.sharedMesh.boneWeights;
            if (weights.Length != baked.vertexCount)
                return "unavailable";

            var influence = new float[bones.Length];
            Vector3 barycentric = hit.barycentricCoordinate;
            for (int i = 0; i < 3; i++)
            {
                BoneWeight weight = weights[triangles[first + i]];
                float contribution = barycentric[i];
                influence[weight.boneIndex0] += contribution * weight.weight0;
                influence[weight.boneIndex1] += contribution * weight.weight1;
                influence[weight.boneIndex2] += contribution * weight.weight2;
                influence[weight.boneIndex3] += contribution * weight.weight3;
            }
            return bones[Array.IndexOf(influence, influence.Max())]?.name ?? "unavailable";
        }

        private static string DominantBakedHitBone(SkinnedMeshRenderer skin, Mesh baked, RaycastHit hit,
            int[] triangles, int first, Transform[] bones)
        {
            // The snail FBXs disable read/write. Move each bone in isolation and measure its influence on the hit.
            Vector3 baseline = HitPoint(baked);
            Vector3 offset = skin.transform.TransformVector(Vector3.right * 0.01f);
            string dominant = "unavailable";
            float maxInfluence = 0f;
            var sample = new Mesh();
            try
            {
                foreach (Transform bone in bones)
                {
                    if (bone == null)
                        continue;
                    Vector3 bonePosition = bone.localPosition;
                    var childPositions = new Vector3[bone.childCount];
                    for (int i = 0; i < childPositions.Length; i++)
                        childPositions[i] = bone.GetChild(i).localPosition;
                    try
                    {
                        bone.position += offset;
                        for (int i = 0; i < childPositions.Length; i++)
                            bone.GetChild(i).position -= offset;
                        skin.BakeMesh(sample);
                        float influence = HitPoint(sample).x - baseline.x;
                        if (influence > maxInfluence)
                        {
                            maxInfluence = influence;
                            dominant = bone.name;
                        }
                    }
                    finally
                    {
                        bone.localPosition = bonePosition;
                        for (int i = 0; i < childPositions.Length; i++)
                            bone.GetChild(i).localPosition = childPositions[i];
                    }
                }
            }
            finally
            {
                UnityEngine.Object.Destroy(sample);
            }
            return dominant;

            Vector3 HitPoint(Mesh mesh)
            {
                Vector3[] vertices = mesh.vertices;
                Vector3 barycentric = hit.barycentricCoordinate;
                return vertices[triangles[first]] * barycentric.x + vertices[triangles[first + 1]] * barycentric.y +
                    vertices[triangles[first + 2]] * barycentric.z;
            }
        }

        // Nothing held, and no part of the diver's own body, may sit on the aim ray in front of the dig point.
        private static void AssertAimRayClear(Camera camera, CreatureToolVisual creature, AtlanteanCharacter body)
        {
            // Geometry nearer than the near clip plane is never rendered, so the visible aim ray starts there.
            var ray = new Ray(camera.transform.position + camera.transform.forward * camera.nearClipPlane, camera.transform.forward);
            float limit = Physics.Raycast(ray, out RaycastHit ground, 4f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                ? ground.distance : 4f;
            var blockers = new List<string>();
            foreach (var skin in creature.GetComponentsInChildren<SkinnedMeshRenderer>()
                         .Concat(body.GetComponentsInChildren<SkinnedMeshRenderer>()))
            {
                if (!skin.enabled || !skin.gameObject.activeInHierarchy || (camera.cullingMask & (1 << skin.gameObject.layer)) == 0)
                    continue;
                var mesh = new Mesh();
                var probe = new GameObject("Aim ray probe") { layer = 2 };
                try
                {
                    skin.BakeMesh(mesh);
                    probe.transform.SetParent(skin.transform, false);
                    var collider = probe.AddComponent<MeshCollider>();
                    collider.sharedMesh = mesh;
                    Physics.SyncTransforms();
                    if (collider.Raycast(ray, out RaycastHit hit, limit))
                        blockers.Add($"{skin.name} at {hit.distance:F2} m");
                }
                finally
                {
                    probe.SetActive(false);
                    UnityEngine.Object.Destroy(probe);
                    UnityEngine.Object.Destroy(mesh);
                }
            }
            Vector3 forward = camera.transform.forward;
            Assert.That(blockers, Is.Empty, $"Aim ray at {Vector3.Angle(forward, Vector3.ProjectOnPlane(forward, Vector3.up)):F0}° pitch");
        }

        // The held creature stays in the lower view and turns its claw or funnel toward the dig point.
        private static void AssertWorkingEndFacesTarget(Camera camera, CreatureToolVisual creature, Vector3 target, float maxAngle)
        {
            Transform tip = creature.EffectSocket;
            Vector3 screen = camera.WorldToViewportPoint(tip.position);
            Assert.That(screen.z, Is.GreaterThan(camera.nearClipPlane));
            Assert.That(screen.x, Is.InRange(0f, 1f));
            Assert.That(screen.y, Is.InRange(0f, 0.6f));
            Transform joint = creature.IsSnail ? tip.parent : tip.parent.parent.parent;
            Vector3 axis = creature.IsSnail ? tip.forward : tip.position - joint.position;
            Vector3 goal = target - (creature.IsSnail ? tip.position : joint.position);
            Assert.That(Vector3.Angle(axis, goal), Is.LessThan(maxAngle), $"{creature.name} working end off the target.");
            Vector3 bearing = Vector3.ProjectOnPlane(target - creature.transform.position, Vector3.up);
            Vector3 heading = Vector3.ProjectOnPlane(creature.transform.forward, Vector3.up);
            if (bearing.sqrMagnitude > 0.04f)
                Assert.That(Vector3.Angle(heading, bearing), Is.LessThan(25f), $"{creature.name} does not face the dig bearing.");
        }

        private static void AssertCrabClawUnoccluded(Camera camera, CreatureToolVisual crab)
        {
            var skin = crab.GetComponentInChildren<SkinnedMeshRenderer>();
            var baked = new Mesh();
            var probe = new GameObject("Crab visibility test mesh") { layer = 2 };
            try
            {
                skin.BakeMesh(baked);
                probe.transform.SetParent(skin.transform, false);
                var collider = probe.AddComponent<MeshCollider>();
                collider.sharedMesh = baked;
                Physics.SyncTransforms();
                Vector3 tip = crab.EffectSocket.position;
                Vector3 eye = camera.transform.position;
                if (!collider.Raycast(new Ray(eye, tip - eye), out RaycastHit hit, Vector3.Distance(eye, tip) - 0.005f))
                    return;

                // A nearer intersection is allowed inside the large claw's bounds, including its moving jaw.
                Transform claw = crab.EffectSocket.parent;
                Vector3 span = tip - claw.position;
                float along = Mathf.Clamp01(Vector3.Dot(hit.point - claw.position, span) / span.sqrMagnitude);
                Assert.That(Vector3.Distance(hit.point, claw.position + along * span), Is.LessThan(0.048f),
                    "The ray to ClawTip hit the crab outside the large claw.");
            }
            finally
            {
                probe.SetActive(false);
                UnityEngine.Object.Destroy(probe);
                UnityEngine.Object.Destroy(baked);
            }
        }

        [UnityTest]
        public IEnumerator CrabBiteFollowsReachAndPuffsAtTheDigPoint([ValueSource(nameof(CrabBiteDistances))] float reach)
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            var crab = Creature("Tool_Crab");
            var station = Station(0);
            var camera = player.GetComponentInChildren<Camera>();
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            AimAtPatch(station.Position, station.Patch, eyeHeight: reach * 0.875f, eyeDistance: reach * 0.484f);
            yield return WaitForClip(crab, "Equip");
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Diggable));
            Vector3? bite = null;
            dig.Dug += (_, outcome, point) =>
            {
                if (outcome.Result == DigResult.Dug)
                    bite = point;
            };
            Use(true);
            for (int frame = 0; frame < 30 && !bite.HasValue; frame++)
            {
                yield return null;
                AssertGripAlignment(crab, body);
            }
            yield return null;
            Use(false);
            Assert.That(bite.HasValue, Is.True);
            Assert.That(Vector3.Distance(camera.transform.position, bite.Value), Is.EqualTo(reach).Within(0.1f));
            AssertWorkingEndFacesTarget(camera, crab, bite.Value, 30f);
            AssertGripAlignment(crab, body);
            // The strike lunges toward the bite; at the shortest reach the claw may touch the sand.
            Assert.That(Vector3.Distance(camera.transform.position, crab.EffectSocket.position), Is.LessThan(reach + 0.05f));
            AssertContactPuffAt(bite.Value, 0.12f);
        }

        [UnityTest]
        public IEnumerator CreatureToolsShowDiggingAndFeedbackWhileCarrying()
        {
            yield return Load(Playground);
            var uncover = new EquipmentPlaygroundRun(player, keyboard, mouse);
            yield return uncover.Run(1, reset: false);
            Assert.That(uncover.Completed, Is.True, uncover.Failure);
            var cargo = Station(1).Targets.Single();
            var carrier = player.GetComponent<SalvageCarrier>();
            Assert.That(carrier.TryGrab(cargo), Is.EqualTo(SalvageResult.Success));
            player.GetComponent<PlayerSwimController>().enabled = false;

            var dig = player.GetComponent<ExcavationTool>();
            var patch = Station(0).Patch;
            var body = player.GetComponent<AtlanteanPlayerVisual>().Character;
            CreatureToolVisual snail = Creature("Tool_Snail");
            CreatureToolVisual crab = Creature("Tool_Crab");
            CreatureToolVisual previousTool = null;
            Assert.That(dig.SelectEquipmentSlot(0), Is.True);
            AimAtStation(0);
            yield return WaitForCarry();
            Assert.That(crab.gameObject.activeSelf, Is.False, "Idle equipment should yield to the cargo.");
            long before = dig.Stock.Grams;
            Vector3 contact = default;
            dig.Dug += (_, _, point) => contact = point;
            Use(true);
            yield return WaitForClip(crab, "DigStrike", CheckVisibleGrips);
            Use(false);
            for (int frame = 0; frame < 30 && patch.State.LastCommandId == 0; frame++)
            {
                CheckVisibleGrips();
                yield return null;
            }
            yield return null;
            Assert.That(patch.State.LastCommandId, Is.EqualTo(1));
            Assert.That(dig.Stock.Grams, Is.GreaterThan(before));
            Assert.That(crab.gameObject.activeSelf, Is.True);
            CheckVisibleGrips();
            AssertContactPuffAt(contact, 0.22f);

            before = dig.Stock.Grams;
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            double pressedAt = Time.timeAsDouble;
            double firstCredit = double.PositiveInfinity;
            dig.Dug += RecordFirstSuctionCredit;
            Use(true);
            yield return WaitForClip(snail, "SuckStart", CheckVisibleGrips);
            for (int frame = 0; frame < 20 && !dig.IsSuctionActive; frame++)
            {
                CheckVisibleGrips();
                yield return null;
            }
            yield return null;
            Assert.That(dig.IsSuctionActive, Is.True);
            // D06.2.2 opens the funnel before the first tick, so count from active suction: one frame, then at
            // most 0.1 seconds of sub-millimetre ticks (D06.3.1) before sediment arrives.
            double creditDeadline = Math.Max(pressedAt, Time.timeAsDouble) + Time.captureDeltaTime + 0.1d + 0.00001d;
            while (double.IsPositiveInfinity(firstCredit) && Time.timeAsDouble < creditDeadline)
            {
                yield return null;
                CheckVisibleGrips();
            }
            dig.Dug -= RecordFirstSuctionCredit;
            Assert.That(firstCredit, Is.LessThanOrEqualTo(creditDeadline));
            Assert.That(dig.Stock.Grams, Is.GreaterThan(before));
            // The first credited tick queues grains in Update. LateUpdate puts them in the particle system.
            yield return null;
            Assert.That(SuctionParticles().particleCount, Is.Positive);
            Assert.That(carrier.Held, Is.SameAs(cargo));
            Use(false);
            yield return WaitForCarry();
            carrier.Release();
            yield return WaitForClip(snail, "Equip", CheckVisibleGrips);

            void RecordFirstSuctionCredit(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 _)
            {
                if (definition.kind == ExcavationToolKind.Vacuum && outcome.CarriedGrams > 0)
                    firstCredit = Math.Min(firstCredit, Time.timeAsDouble);
            }

            void CheckVisibleGrips()
            {
                CreatureToolVisual visible = crab.gameObject.activeSelf ? crab : snail.gameObject.activeSelf ? snail : null;
                CheckSampledGrip(visible, ref previousTool, body);
            }

            IEnumerator WaitForCarry()
            {
                Animator rig = body.Rig;
                for (int frame = 0; frame < 60; frame++)
                {
                    yield return null;
                    CheckVisibleGrips();
                    if (!rig.IsInTransition(1) && rig.GetCurrentAnimatorStateInfo(1).IsName("Arms.Carry") &&
                        rig.GetLayerWeight(1) == 1f)
                        yield break;
                }
                Assert.Fail("The arm layer did not settle into the carry pose.");
            }
        }

        [UnityTest]
        public IEnumerator SnailEarlyReleaseBlendsFromCurrentMouthPose()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            Assert.That(player.GetComponent<ExcavationTool>().SelectEquipmentSlot(1), Is.True);
            AimAtStation(1);
            yield return null;

            var snail = Creature("Tool_Snail");
            Use(true);
            yield return WaitForClip(snail, "SuckStart");
            yield return null;
            yield return null;
            Transform mouth = snail.EffectSocket.parent;
            float opening = mouth.localScale.z;
            Use(false);
            yield return WaitForClip(snail, "SuckStop");
            Assert.That(mouth.localScale.z, Is.EqualTo(opening).Within(0.08f),
                "The first release frame should preserve the sampled opening.");
            yield return WaitForClip(snail, "Idle");
        }

        [UnityTest]
        public IEnumerator TappingTheSnailCompletesOneContactAndReturnsToRest()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);
            AimAtStation(1);
            var snail = Creature("Tool_Snail");
            yield return WaitForClip(snail, "Idle");
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Diggable));

            int ticks = 0;
            void Count(ExcavationToolDefinition definition, DigOutcome outcome, Vector3 point) => ticks++;
            dig.Dug += Count;
            float captureDelta = Time.captureDeltaTime;
            try
            {
                Use(true);
                yield return null;
                Use(false);
                // A delayed frame can cross several tick boundaries, but the released tap owes one tick.
                Time.captureDeltaTime = 0.6f;
                yield return null;
                Time.captureDeltaTime = captureDelta;
                yield return new WaitForSeconds(0.55f);
                Assert.That(ticks, Is.EqualTo(1));
                Assert.That(dig.IsSuctionActive, Is.False);
            }
            finally
            {
                Use(false);
                dig.Dug -= Count;
                Time.captureDeltaTime = captureDelta;
            }
        }
        [UnityTest]
        public IEnumerator SnailDrainsGrainsFromATickThatExhaustsItsTarget()
        {
            yield return Load(Playground);
            player.GetComponent<PlayerSwimController>().enabled = false;
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.SelectEquipmentSlot(1), Is.True);

            const int side = ExcavationGrid.ChunkCells;
            const int spacingMm = 125;
            var spot = new Vector3(0f, EquipmentPlayground.FloorY, -17f);
            float half = side * spacingMm / 2000f;
            var root = new GameObject("Thin Suction Test Patch");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = spot - new Vector3(half, 0f, half);
            var patch = root.AddComponent<ExcavationSite>();
            var surface = new int[(side + 1) * (side + 1)];
            int middle = side / 2;
            surface[middle * (side + 1) + middle] = 1;
            var sand = AssetDatabase.LoadAssetAtPath<Material>("Assets/Atlantis/Content/Models/Materials/Visual_Sand.mat");
            patch.Configure("excavation.test.thin_suction", 1, 1, 1, spacingMm, 1000,
                EquipmentPlayground.SedimentCapacity, sand, surface, new int[surface.Length]);
            patch.ConfigureProfiles(null, null, Station(1).Patch.Profile);
            root.SetActive(true);
            dig.RestrictDiggingToSavedSites(InScene<ExcavationSite>().Select(site => site.State));
            AimAtPatch(spot, patch);
            yield return null;
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Diggable));

            long before = dig.Stock.Grams;
            Use(true);
            yield return WaitForClip(Creature("Tool_Snail"), "SuckStart");
            // D06.2.2: opening the funnel is the wind-up before the first contact tick. D06.3.1: a tick cuts a
            // fraction of a millimetre, so the 1 mm patch needs several ticks after the wind-up.
            int finalTick = Mathf.CeilToInt(0.5f / (dig.ActiveTool.ArcadeBrush(0f, 0f).Depth * 1000f));
            double deadline = Time.timeAsDouble + 0.5d + finalTick * patch.IntervalSeconds(dig.ActiveTool);
            while (patch.State.LastCommandId < finalTick && Time.timeAsDouble < deadline)
                yield return null;
            Assert.That(patch.State.LastCommandId, Is.EqualTo(finalTick));
            Assert.That(patch.State.RemovedGrams, Is.Positive);
            Assert.That(dig.Stock.Grams - before, Is.EqualTo(patch.State.RemovedGrams));
            Assert.That(dig.Target, Is.EqualTo(ExcavationTarget.Floor));
            Assert.That(dig.IsSuctionActive, Is.False);
            Assert.That(dig.IsVacuumRunning, Is.True);
            var stream = SuctionParticles();
            yield return null;
            Assert.That(stream.particleCount, Is.Positive, "The last cut should still send grains into the visible mouth.");
            yield return new WaitForSeconds(0.55f);
            Assert.That(dig.IsVacuumRunning, Is.True);
            Assert.That(stream.particleCount, Is.Zero);
            Assert.That(stream.isPlaying, Is.False);
            Use(false);
        }

        [UnityTest]
        public IEnumerator WheelMouseClickAndGamepadReleaseCoexistWithCycleAndCommand()
        {
            yield return Load(Playground);
            var reader = player.GetComponent<PlayerInputReader>();
            var dig = player.GetComponent<ExcavationTool>();
            var gear = player.GetComponent<DiverEquipment>();
            var look = player.GetComponent<FirstPersonLook>();
            float yaw = player.transform.eulerAngles.y;
            float pitch = look.Pitch;
            int commands = 0;
            reader.CommandPressed += () => commands++;

            yield return Tap(Key.Q);
            Assert.That(commands, Is.EqualTo(1));
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.True);
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = PlayerInputReader.EquipmentSlotDirection(5, 9) * 40f }
                .WithButton(MouseButton.Left));
            yield return null;
            Assert.That(dig.EquipmentSlot, Is.EqualTo(5));
            Assert.That(gear.ScanCount, Is.Zero);
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            InputSystem.QueueStateEvent(mouse, new MouseState
                { delta = PlayerInputReader.EquipmentSlotDirection(2, 9) * 40f });
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.False, "A confirmed wheel stays closed until Z is released.");
            Assert.That(dig.EquipmentSlot, Is.EqualTo(5));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);

            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = PlayerInputReader.EquipmentSlotDirection(7, 9),
                rightTrigger = 1f }.WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.That(reader.UsesGamepad, Is.True);
            Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(7));
            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f }.WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(7), "The stick can recenter before releasing the D-pad.");
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.That(dig.EquipmentSlot, Is.EqualTo(7));
            Assert.That(gear.Cutting, Is.False);
            Assert.That(gear.ScanCount, Is.Zero);
            Assert.That(Mathf.DeltaAngle(yaw, player.transform.eulerAngles.y), Is.Zero.Within(0.01f));
            Assert.That(look.Pitch, Is.EqualTo(pitch).Within(0.01f));
            Assert.That(reader.HasMenu, Is.False);
            Assert.That(commands, Is.EqualTo(1));

            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.RightStick));
            yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.That(dig.EquipmentSlot, Is.EqualTo(8));
            yield return Tap(Key.R);
            Assert.That(dig.EquipmentSlot, Is.Zero);
        }

        [UnityTest]
        public IEnumerator WheelCancelsOnFocusLossAndApplicationPauseUntilTheControlIsNeutral()
        {
            yield return Load(Playground);
            var reader = player.GetComponent<PlayerInputReader>();
            var dig = player.GetComponent<ExcavationTool>();
            Vector2 detector = PlayerInputReader.EquipmentSlotDirection(4, 9);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = detector * 40f });
            yield return null;
            Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(4));
            reader.SendMessage("OnApplicationFocus", false);
            AssertCancelled();
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            reader.SendMessage("OnApplicationFocus", true);
            yield return null;
            AssertCancelled();

            var hold = new GamepadState { rightStick = detector }.WithButton(GamepadButton.DpadDown);
            InputSystem.QueueStateEvent(pad, hold);
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.True);
            Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(4));
            reader.SendMessage("OnApplicationPause", true);
            AssertCancelled();
            yield return null;
            reader.SendMessage("OnApplicationPause", false);
            yield return null;
            AssertCancelled();

            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            AssertCancelled();
            InputSystem.QueueStateEvent(pad, hold);
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.True);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.That(dig.EquipmentSlot, Is.EqualTo(4));

            void AssertCancelled()
            {
                Assert.That(reader.IsEquipmentWheelOpen, Is.False);
                Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(-1));
                Assert.That(reader.EquipmentWheelPointer, Is.EqualTo(Vector2.zero));
                Assert.That(dig.EquipmentSlot, Is.Zero);
            }
        }

        [UnityTest]
        public IEnumerator WheelSamplesFinalMouseDeltaAndRightStickOnRelease()
        {
            yield return Load(Playground);
            var reader = player.GetComponent<PlayerInputReader>();
            var dig = player.GetComponent<ExcavationTool>();
            Vector2 initial = PlayerInputReader.EquipmentSlotDirection(2, 9);
            Vector2 final = PlayerInputReader.EquipmentSlotDirection(6, 9);

            foreach (Vector2 destination in new[] { final, Vector2.zero })
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = initial * 40f });
                yield return null;
                Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(2));
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(mouse, new MouseState { delta = (destination - initial) * 20f });
                yield return null;
                Assert.That(reader.IsEquipmentWheelOpen, Is.False);
                Assert.That(dig.EquipmentSlot, Is.EqualTo(6), "A final mouse delta can aim at slot 6 or return to the current tool.");
            }

            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = initial }.WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.That(reader.HighlightedEquipmentSlot, Is.EqualTo(2));
            InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = PlayerInputReader.EquipmentSlotDirection(7, 9) });
            yield return null;
            Assert.That(reader.IsEquipmentWheelOpen, Is.False);
            Assert.That(dig.EquipmentSlot, Is.EqualTo(7));
        }

        [UnityTest]
        public IEnumerator WheelKeepsScannerContactsUntilToolSwitch()
        {
            yield return Load(Playground);
            var run = new EquipmentPlaygroundRun(player, keyboard, mouse);
            yield return run.Run(5, reset: false);
            Assert.That(run.Completed, Is.True, run.Failure);
            var gear = player.GetComponent<DiverEquipment>();
            var contacts = gear.Contacts.ToArray();
            Assert.That(contacts, Is.Not.Empty);

            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Z));
            yield return null;
            Assert.That(player.GetComponent<PlayerInputReader>().IsEquipmentWheelOpen, Is.True);
            Assert.That(gear.Contacts, Is.EqualTo(contacts));
            InputSystem.QueueStateEvent(mouse, new MouseState { delta = PlayerInputReader.EquipmentSlotDirection(6, 9) * 40f });
            yield return null;
            Assert.That(gear.Contacts, Is.EqualTo(contacts));
            Assert.That(gear.Selected, Is.EqualTo(DiverTool.Scanner));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
            Assert.That(gear.Selected, Is.EqualTo(DiverTool.Magnet));
            Assert.That(gear.Contacts, Is.Empty);
        }

        [UnityTest]
        public IEnumerator WheelKeepsWinchAttachedUntilExplicitRelease()
        {
            yield return Load(Playground);
            var run = new EquipmentPlaygroundRun(player, keyboard, mouse);
            yield return run.Run(8, reset: false);
            Assert.That(run.Completed, Is.True, run.Failure);
            var gear = player.GetComponent<DiverEquipment>();
            SalvageObject anchor = gear.Towed;
            int releases = gear.TowReleases;

            InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 1f }.WithButton(GamepadButton.DpadDown));
            yield return null;
            Assert.That(player.GetComponent<PlayerInputReader>().IsEquipmentWheelOpen, Is.True);
            Assert.That(gear.Towed, Is.SameAs(anchor));
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return null;
            Assert.That(gear.Towed, Is.SameAs(anchor));
            Assert.That(gear.TowReleases, Is.EqualTo(releases));

            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(gear.Towed, Is.Null);
            Assert.That(gear.TowReleases, Is.EqualTo(releases + 1));
        }

        [UnityTest]
        public IEnumerator ResetOneStationKeepsTheOtherRegionsSediment()
        {
            yield return Load(Playground);
            EquipmentPracticeStation first = Station(0);
            EquipmentPracticeStation second = Station(2);
            ExcavationToolDefinition jet = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(
                "Assets/Atlantis/Content/Data/Excavation/Tool_Jet.asset");
            foreach (EquipmentPracticeStation station in new[] { first, second })
            {
                Assert.That(station.Patch.Dig(station.Position, 0.25f, 0.01f).Result, Is.EqualTo(DigResult.Dug));
                Assert.That(station.Patch.Dig(station.Position, jet).Result, Is.EqualTo(DigResult.Dug));
            }

            ExcavationSaveData firstRegion = first.Patch.Capture(shared: true);
            ExcavationSaveData secondRegion = second.Patch.Capture(shared: true);
            SedimentStock stock = first.Patch.Stock;
            Assert.That(second.Patch.Stock, Is.SameAs(stock));
            Assert.That(firstRegion.dispersedGrams, Is.Positive);
            Assert.That(secondRegion.dispersedGrams, Is.Positive);
            long secondCarried = secondRegion.removedGrams - secondRegion.dispersedGrams;
            Assert.That(secondCarried, Is.Positive);
            Assert.That(stock.Grams, Is.EqualTo(firstRegion.removedGrams - firstRegion.dispersedGrams + secondCarried));
            Assert.That(stock.DispersedGrams, Is.EqualTo(firstRegion.dispersedGrams + secondRegion.dispersedGrams));
            Assert.That(stock.CaptureRegions().Select(region => region.regionId),
                Is.EquivalentTo(new[] { firstRegion.regionId, secondRegion.regionId }));

            first.Interact(player);
            Assert.That(first.ResetCount, Is.EqualTo(1));
            Assert.That(first.Patch.Capture(shared: true).removedGrams, Is.Zero);
            Assert.That(JsonUtility.ToJson(second.Patch.Capture(shared: true)), Is.EqualTo(JsonUtility.ToJson(secondRegion)));
            Assert.That(stock.Grams, Is.EqualTo(secondCarried));
            Assert.That(stock.DispersedGrams, Is.EqualTo(secondRegion.dispersedGrams));
            Assert.That(stock.CaptureRegions().Single().regionId, Is.EqualTo(secondRegion.regionId));
            Assert.That(stock.CaptureRegions().Single().grams, Is.EqualTo(secondCarried));
            long sequence = saves.SaveSequence;
            saves.SaveOnExit();
            Assert.That(saves.SaveSequence, Is.GreaterThan(sequence));
            SaveData snapshot = ReadSnapshot(saves);
            Assert.That(SedimentSaveData.Balances(snapshot.excavationRegions, snapshot.playerStates[0].sediment), Is.True);
        }

        [UnityTest]
        public IEnumerator LockedStationRefusesResetAndPreservesPendingSedimentOnSave()
        {
            yield return Load(Playground);
            EquipmentPracticeStation station = Station(2);
            ExcavationToolDefinition jet = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(
                "Assets/Atlantis/Content/Data/Excavation/Tool_Jet.asset");
            Assert.That(station.Patch.Dig(station.Position, jet).Result, Is.EqualTo(DigResult.Dug));
            saves.SaveOnExit();
            SaveData oldSave = ReadSnapshot(saves);
            ExcavationSaveData pending = oldSave.excavationRegions.Single(region => region.regionId == station.Patch.RegionId);
            Assert.That(pending.dispersedGrams, Is.Positive);
            Assert.That(pending.gridVersion, Is.GreaterThan(1));
            pending.gridVersion--;
            File.WriteAllText(MainFile(saves), JsonUtility.ToJson(oldSave));

            LogAssert.Expect(LogType.Warning, "Excavation save belongs to another region layout; it is kept and digging is locked.");
            yield return Load(Playground);
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            station = Station(2);
            Assert.That(station.Patch.IsLocked, Is.True);
            string prompt = station.GetPrompt(player);
            Assert.That(prompt, Does.Contain("sıfırlanamaz"));
            station.Interact(player);
            Assert.That(player.LastMessage, Is.EqualTo(prompt));
            Assert.That(station.ResetCount, Is.Zero);
            Assert.That(station.Patch.Stock.DispersedGrams, Is.EqualTo(pending.dispersedGrams));

            long sequence = saves.SaveSequence;
            saves.SaveOnExit();
            Assert.That(saves.SaveSequence, Is.GreaterThan(sequence));
            SaveData snapshot = ReadSnapshot(saves);
            Assert.That(SedimentSaveData.Balances(snapshot.excavationRegions, snapshot.playerStates[0].sediment), Is.True);
            var persisted = snapshot.excavationRegions.Single(region => region.regionId == pending.regionId);
            Assert.That(JsonUtility.ToJson(persisted), Is.EqualTo(JsonUtility.ToJson(pending)));
        }

        [UnityTest]
        public IEnumerator MagnetResetRestoresBagCountBeforeRecollection()
        {
            yield return Load(Playground);
            EquipmentPracticeStation station = Station(6);
            string itemId = station.Targets[0].Definition.inventoryItemId;
            int initial = player.State.Bag.Count(itemId);
            var run = new EquipmentPlaygroundRun(player, keyboard, mouse);
            yield return run.Run(6, reset: false);
            Assert.That(run.Completed, Is.True, run.Failure);
            Assert.That(player.State.Bag.Count(itemId), Is.EqualTo(initial + 3));

            station.Interact(player);
            Assert.That(station.ResetCount, Is.EqualTo(1));
            Assert.That(player.State.Bag.Count(itemId), Is.EqualTo(initial));
            yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState().WithButton(MouseButton.Left));
            float end = Time.time + 6f;
            while (Time.time < end && player.State.Bag.Count(itemId) < initial + 3)
                yield return null;
            InputSystem.QueueStateEvent(mouse, new MouseState());
            yield return null;
            Assert.That(player.State.Bag.Count(itemId), Is.EqualTo(initial + 3));
            var world = SalvageWorld.Find(scene);
            Assert.That(station.Targets.All(item => world.Authority.Get(item.SalvageId).Status == SalvageStatus.Collected),
                Is.True);
        }

        [UnityTest]
        public IEnumerator AdditivePlaygroundLoadNeverEntersCoralSnapshot()
        {
            yield return Load(Coral);
            SalvageWorld.Find(scene).Goals.Mark("sonar");
            saves.SaveOnExit();
            Assert.That(saves.SaveSequence, Is.Positive);

            yield return Load(Playground);
            additiveScene = EditorSceneManager.LoadSceneInPlayMode(Coral, new LoadSceneParameters(LoadSceneMode.Additive));
            yield return null;
            SceneManager.SetActiveScene(scene);
            SalvageWorld playgroundWorld = SalvageWorld.Find(scene);
            SalvageWorld coralWorld = SalvageWorld.Find(additiveScene);
            SaveManager coralSaves = InScene<SaveManager>(additiveScene).Single();
            Assert.That(coralSaves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(coralWorld.Goals.IsDone("sonar"), Is.True);
            Assert.That(playgroundWorld.Goals.IsDone("sonar"), Is.False);

            SalvageObject anchor = Station(8).Targets.Single();
            Assert.That(playgroundWorld.FindObject(anchor.SalvageId), Is.SameAs(anchor));
            Assert.That(coralWorld.FindObject(anchor.SalvageId), Is.Null);
            Vector3 inward = -Station(8).Position;
            inward.y = 0f;
            anchor.RestorePosition(anchor.HomePosition + inward.normalized * 0.8f);
            Assert.That(Vector3.Distance(anchor.transform.position, anchor.HomePosition), Is.GreaterThan(0.5f));
            long coralSequence = coralSaves.SaveSequence;
            coralSaves.SaveOnExit();
            saves.SaveOnExit();
            Assert.That(coralSaves.SaveSequence, Is.GreaterThan(coralSequence));
            Assert.That(saves.SaveSequence, Is.Positive);
            Assert.That(ReadSnapshot(coralSaves).salvagePositions.Select(position => position.id), Does.Not.Contain(anchor.SalvageId));
            Assert.That(ReadSnapshot(saves).salvagePositions.Select(position => position.id), Does.Contain(anchor.SalvageId));
        }

        [UnityTest]
        public IEnumerator PlaygroundSaveUsesItsOwnWorldAndUnlimitedFlagsStayInScene()
        {
            yield return Load(Coral);
            string coralId = saves.WorldId;
            long coralCapacity = player.GetComponent<ExcavationTool>().Stock.CapacityGrams;
            Assert.That(player.GetComponent<PlayerVitals>().FreezeVitals, Is.False);
            Assert.That(coralCapacity, Is.LessThan(EquipmentPlayground.SedimentCapacity));
            string coralFile = Path.Combine(root, coralId, SaveFileStore.MainFile);
            long sequence = saves.SaveSequence;
            yield return Tap(Key.F5);
            yield return WaitForSave(sequence);
            Assert.That(File.Exists(coralFile), Is.True);
            byte[] original = File.ReadAllBytes(coralFile);

            yield return Load(Playground);
            Assert.That(saves.WorldId, Is.EqualTo(EquipmentPlayground.WorldId));
            Assert.That(player.GetComponent<EquipmentPlayground>().UnlimitedResources, Is.True);
            var vitals = player.GetComponent<PlayerVitals>();
            Assert.That(vitals.FreezeVitals, Is.True);
            var dig = player.GetComponent<ExcavationTool>();
            Assert.That(dig.EquipmentSlotCount, Is.EqualTo(9));
            Assert.That(dig.Stock.CapacityGrams, Is.EqualTo(EquipmentPlayground.SedimentCapacity));
            Assert.That(SalvageWorld.Find().Economy.Balance, Is.Zero);

            sequence = saves.SaveSequence;
            yield return Tap(Key.F5);
            yield return WaitForSave(sequence);
            string playgroundFile = Path.Combine(root, saves.WorldId, SaveFileStore.MainFile);
            var snapshot = SaveData.ParseJson(File.ReadAllText(playgroundFile));
            Assert.That(snapshot.worldId, Is.EqualTo(EquipmentPlayground.WorldId));
            Assert.That(File.ReadAllBytes(coralFile), Is.EqualTo(original));

            yield return Load(Coral);
            Assert.That(saves.WorldId, Is.EqualTo(coralId));
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(player.GetComponent<PlayerVitals>().FreezeVitals, Is.False);
            Assert.That(player.GetComponent<ExcavationTool>().Stock.CapacityGrams, Is.EqualTo(coralCapacity));
        }

        private IEnumerator Load(string path)
        {
            Assert.That(AssetDatabase.LoadAssetAtPath<SceneAsset>(path), Is.Not.Null,
                "Generate Equipment_Playground in Edit Mode using Atlantis/Build Equipment_Playground Scene.");
            scene = EditorSceneManager.LoadSceneInPlayMode(path, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            player = InScene<PlayerInventory>().Single();
            saves = InScene<SaveManager>().Single();
        }

        private EquipmentPracticeStation Station(int slot) =>
            InScene<EquipmentPracticeStation>().Single(station => station.Slot == slot);

        private static void FillCompanionFromSand(ExcavationState source, SedimentStock stock, long grams)
        {
            long capacity = stock.CapacityGrams;
            stock.CapacityGrams = grams;
            try
            {
                var fill = new DigBrush(2f, 2f, 1.6f, 0.4f, mask: DigMask.Disc, falloffWidth: 0.1f);
                for (int cut = 0; cut < 3 && source.HasDigCapacity(stock); cut++)
                    Assert.That(source.Dig(source.NextCommandId, fill, stock).Result, Is.EqualTo(DigResult.Dug));
                Assert.That(stock.Grams, Is.EqualTo(grams));
            }
            finally
            {
                stock.CapacityGrams = capacity;
            }
        }

        private CreatureToolVisual Creature(string modelName) =>
            player.GetComponentsInChildren<CreatureToolVisual>(true).Single(model => model.name == modelName);

        private CreatureToolVisual CreatureAtLevel(int slot, int level)
        {
            var kind = slot == 0 ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum;
            var growth = player.Content.FindGrowth(kind);
            var economy = SalvageWorld.Find(scene).Economy;
            var snapshot = economy.ToSaveData(null);
            snapshot.balance = 10_000;
            economy.Restore(snapshot);
            if (slot == 1 && !growth.IsOwned(economy))
                Assert.That(economy.TryPurchase(growth.ownership.id, 2, growth.ownership.MaxLevel, growth.ownership.At(2).price),
                    Is.EqualTo(EconomyResult.Success));
            for (int next = economy.Level(growth.id) + 1; next <= level; next++)
                Assert.That(growth.TryPurchase(economy, next), Is.EqualTo(EconomyResult.Success));
            return Creature(growth.At(level).prefab.name);
        }

        private CreatureGrowthDefinition BuyMidSize(int slot)
        {
            CreatureAtLevel(slot, CreatureGrowthDefinition.LastHandLevel);
            var growth = player.Content.FindGrowth(slot == 0 ? ExcavationToolKind.Shovel : ExcavationToolKind.Vacuum);
            var economy = SalvageWorld.Find(scene).Economy;
            Assert.That(growth.TryPurchase(economy, CreatureGrowthDefinition.CommandLevel), Is.EqualTo(EconomyResult.Success));
            return growth;
        }

        private CreatureCompanion DeployRide(int slot)
        {
            var growth = BuyMidSize(slot);
            var economy = SalvageWorld.Find(scene).Economy;
            var snapshot = economy.ToSaveData(null);
            snapshot.balance = 20_000;
            economy.Restore(snapshot);
            Assert.That(growth.TryPurchase(economy, CreatureGrowthDefinition.RideLevel), Is.EqualTo(EconomyResult.Success));
            var commands = player.GetComponent<ExcavationTool>().Companions;
            Assert.That(commands.TryDeploy(growth, out string message), Is.True, message);
            Assert.That(commands.TryOrder(growth, CompanionOrder.Wait, out message), Is.True, message);
            return commands.Get(growth.kind);
        }

        private CreatureCompanion MountRideOnFlatFloor(int slot)
        {
            var actor = DeployRide(slot);
            Vector3 start = new(0f, EquipmentPlayground.FloorY - 1.4f + 0.025f, 0f);
            actor.transform.SetPositionAndRotation(start, Quaternion.identity);
            PositionForMount(actor);
            Assert.That(actor.TryMount(out string message), Is.True, message);
            return actor;
        }

        private IEnumerator RideInputForFrames(int frames, params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            for (int frame = 0; frame < frames; frame++)
                yield return null;
        }

        private void PositionForMount(CreatureCompanion actor)
        {
            var capsule = player.GetComponent<CharacterController>();
            var camera = player.GetComponentInChildren<Camera>();
            Vector3 target = actor.transform.position + Vector3.up * 1.1f;
            capsule.enabled = false;
            player.transform.position = target + Vector3.back * 2.7f;
            capsule.enabled = true;
            Vector3 look = Quaternion.LookRotation(target - camera.transform.position).eulerAngles;
            player.GetComponent<FirstPersonLook>().SetView(look.y, Mathf.DeltaAngle(0f, look.x));
            Physics.SyncTransforms();
        }

        private void PositionForRideDig(CreatureCompanion actor, EquipmentPracticeStation station)
        {
            Vector3 stance = station.Position - Vector3.forward * 1.4f;
            Assert.That(station.Patch.TryGroundHeight(stance, out float floor), Is.True);
            stance.y = floor + 0.025f;
            actor.transform.SetPositionAndRotation(stance, Quaternion.identity);
            PositionForMount(actor);
        }

        private static GameObject AddRideTestWall(Vector3 position, Vector3 scale, Quaternion rotation)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = "Ride test wall";
            wall.transform.SetPositionAndRotation(position, rotation);
            wall.transform.localScale = scale;
            return wall;
        }

        private void AimAtCompanion(CreatureCompanion actor)
        {
            Vector3 eye = player.GetComponentInChildren<Camera>().transform.position;
            Vector3 angles = Quaternion.LookRotation(actor.transform.position + Vector3.up * 0.36f - eye).eulerAngles;
            player.GetComponent<FirstPersonLook>().SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            Physics.SyncTransforms();
        }

        private static CreatureToolVisual AssertWorldModel(CreatureCompanion actor)
        {
            var prefab = actor.Growth.At(CreatureGrowthDefinition.CommandLevel).prefab.GetComponent<CreatureToolVisual>();
            var visual = actor.GetComponentInChildren<CreatureToolVisual>(true);
            Assert.That(visual.name, Does.StartWith(prefab.name));
            Assert.That(visual.WalkClip, Is.SameAs(prefab.WalkClip));
            Assert.That(visual.SwimClip, Is.SameAs(prefab.SwimClip));
            Assert.That(visual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh,
                Is.SameAs(prefab.GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh));
            return visual;
        }

        private static void AssertOnPublishedPatch(CreatureCompanion actor, ExcavationSite site)
        {
            Vector3 feet = actor.transform.position;
            Assert.That(site.TryPublishedGroundHeight(new Ray(feet + Vector3.up, Vector3.down), out float ground), Is.True);
            Assert.That(feet.y - ground, Is.InRange(0f, actor.IsShortSwimming ? 0.24f : 0.06f));
        }

        private ParticleSystem SuctionParticles() =>
            player.transform.Find("Excavation Suction Particles").GetComponent<ParticleSystem>();

        private void AssertContactPuffAt(Vector3 point, float radius)
        {
            var puffs = player.transform.Find("Excavation Particles").GetComponent<ParticleSystem>();
            var grains = new ParticleSystem.Particle[puffs.main.maxParticles];
            int count = puffs.GetParticles(grains);
            // The larger rising grain distinguishes the crab's contact lift from the generic dig burst.
            var contactGrains = grains.Take(count).Where(grain => Mathf.Abs(grain.startSize - 0.042f) < 0.001f).ToArray();
            Assert.That(contactGrains, Is.Not.Empty, "The crab should emit a rising contact grain.");
            Assert.That(contactGrains.All(grain => (grain.position - point).sqrMagnitude < radius * radius),
                Is.True, "The crab contact lift should originate at the dig point.");
        }

        private static void AssertGripAlignment(CreatureToolVisual creature, AtlanteanCharacter body)
        {
            Assert.That(creature.transform.parent, Is.SameAs(body.ChestAnchor));
            Assert.That(Vector3.Distance(creature.LeftGrip.position, body.LeftGrip.position), Is.LessThan(0.035f), creature.name);
            Assert.That(Vector3.Distance(creature.RightGrip.position, body.RightGrip.position), Is.LessThan(0.035f), creature.name);
        }

        private static void CheckSampledGrip(CreatureToolVisual visible, ref CreatureToolVisual previous, AtlanteanCharacter body)
        {
            // A tool enabled in Update has its first Equip pose and IK sample in LateUpdate.
            if (visible != null && (visible == previous || visible.CurrentClip != visible.IdleClip))
                AssertGripAlignment(visible, body);
            previous = visible;
        }

        private void AimAtStation(int slot)
        {
            var station = Station(slot);
            AimAtPatch(station.Position, station.Patch);
        }

        private void AimAtPatch(Vector3 target, ExcavationSite patch, float eyeHeight = 1.55f, float eyeDistance = 0.65f)
        {
            Assert.That(patch.TryGroundHeight(target, out float ground), Is.True);
            target.y = ground;
            Vector3 outward = new Vector3(target.x, 0f, target.z).normalized;
            Vector3 eye = target + Vector3.up * eyeHeight - outward * eyeDistance;
            Vector3 angles = Quaternion.LookRotation(target - eye).eulerAngles;
            player.GetComponent<FirstPersonLook>().SetView(angles.y, Mathf.DeltaAngle(0f, angles.x));
            var capsule = player.GetComponent<CharacterController>();
            capsule.enabled = false;
            player.transform.position += eye - player.GetComponentInChildren<Camera>().transform.position;
            capsule.enabled = true;
            Physics.SyncTransforms();
        }

        private void Use(bool pressed) => InputSystem.QueueStateEvent(mouse, pressed
            ? new MouseState().WithButton(MouseButton.Left) : new MouseState());

        private static IEnumerator WaitForClip(CreatureToolVisual model, string expected, Action checkFrame = null)
        {
            yield return null;
            for (int i = 0; i < 75 && (!model.gameObject.activeSelf || model.CurrentClip.name != expected); i++)
            {
                checkFrame?.Invoke();
                yield return null;
            }
            checkFrame?.Invoke();
            Assert.That(model.gameObject.activeSelf, Is.True, $"Expected {model.name} to be visible in {expected}.");
            Assert.That(model.CurrentClip.name, Is.EqualTo(expected));
        }

        private string MainFile(SaveManager manager) => Path.Combine(root, manager.WorldId, SaveFileStore.MainFile);
        private SaveData ReadSnapshot(SaveManager manager) => SaveData.ParseJson(File.ReadAllText(MainFile(manager)));

        private T[] InScene<T>() where T : Component => InScene<T>(scene);
        private static T[] InScene<T>(Scene loadedScene) where T : Component =>
            loadedScene.GetRootGameObjects().SelectMany(rootObject => rootObject.GetComponentsInChildren<T>(true)).ToArray();

        private IEnumerator Tap(Key key)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private IEnumerator WaitForSave(long sequence)
        {
            for (int i = 0; i < 60 && saves.SaveSequence <= sequence; i++)
                yield return null;
            Assert.That(saves.SaveSequence, Is.GreaterThan(sequence), player.LastMessage);
        }
    }
}
#endif
