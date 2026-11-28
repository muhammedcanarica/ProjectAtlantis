#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Linq;
using Atlantis.Core;
using Atlantis.Persistence;
using Atlantis.Player;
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
        private readonly PlayModeInputSettings inputSettings = new();

        private Scene scene;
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

        [UnitySetUp]
        public IEnumerator SetUp()
        {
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
            keyboard = InputSystem.AddDevice<Keyboard>();
            mouse = InputSystem.AddDevice<Mouse>();
            InputSystem.RegisterLayout<ExcavationTestGamepad>();
            gamepad = InputSystem.AddDevice<ExcavationTestGamepad>();
            actions.devices = new InputDevice[] { keyboard, mouse, gamepad };

            SaveManager.TestSaveRoot = string.Empty;
            DigProfileArgument.Select(DigProfileChoice.A);
            yield return LoadScene();
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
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
                DigProfileArgument.Select(DigProfileChoice.A);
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
        public void ProfileArgumentDefaultsToAAndRejectsInvalidInput()
        {
            string flag = DigProfileArgument.Argument;
            Assert.That(DigProfileArgument.TryParse(Array.Empty<string>(), out DigProfileChoice choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.A));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "A" }, out choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.A));
            Assert.That(DigProfileArgument.TryParse(new[] { flag, "B" }, out choice), Is.True);
            Assert.That(choice, Is.EqualTo(DigProfileChoice.B));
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
            Vector3 point = At(8.375f, 8.375f);
            Assert.That(site.Dig(point, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            float dugHeight = HeightAt(point);
            long dugGrams = site.Stock.Grams;

            yield return SwitchProfile(input);
            ExcavationSite arcade = Find<ExcavationSite>();
            Assert.That(arcade.ProfileChoice, Is.EqualTo(DigProfileChoice.B));
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo("world.test_excavation.b"));
            Assert.That(arcade.Stock.Grams, Is.Zero);
            Assert.That(arcade.TryGroundHeight(point, out float cleanHeight), Is.True);
            Assert.That(cleanHeight, Is.GreaterThan(dugHeight));

            yield return SwitchProfile(Find<ExcavationTool>().GetComponent<PlayerInputReader>());
            Assert.That(Find<SaveManager>().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Find<SaveManager>().WorldId, Is.EqualTo(WorldId));
            ExcavationSite balanced = Find<ExcavationSite>();
            Assert.That(balanced.Stock.Grams, Is.EqualTo(dugGrams));
            Assert.That(balanced.TryGroundHeight(point, out float restoredHeight), Is.True);
            Assert.That(restoredHeight, Is.EqualTo(dugHeight));
            Assert.That(File.Exists(Path.Combine(saveRoot, "world.test_excavation.b", SaveFileStore.MainFile)), Is.True);
            Assert.That(File.Exists(Path.Combine(saveRoot, DigProfileArgument.LegacyWorldId, SaveFileStore.MainFile)), Is.False);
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
        public IEnumerator FourChunkJunctionPublishesMatchingEdgesEveryFrame()
        {
            site.DigBudgetPerFrame = 1;
            Vector3 junction = At(16f, 8f);
            MeshCollider sw = GetChunk(11), se = GetChunk(12), nw = GetChunk(19), ne = GetChunk(20);
            MeshCollider eastOfNe = GetChunk(21);
            Assert.That(site.Dig(At(2f, 2f), tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(site.Dig(junction, tool.Shovel).Result, Is.EqualTo(DigResult.Dug));
            // The second cut overlaps the pending corner cut and also extends into another chunk.
            Assert.That(site.Dig(At(19.875f, 9f), tool.Shovel).Result, Is.EqualTo(DigResult.Dug));

            for (int frame = 0; frame < 5; frame++)
            {
                AssertEdge(sw, se, east: true);
                AssertEdge(nw, ne, east: true);
                AssertEdge(sw, nw, east: false);
                AssertEdge(se, ne, east: false);
                AssertEdge(ne, eastOfNe, east: true);
                if (!site.HasPendingRebuilds)
                    break;
                yield return null;
            }

            Assert.That(site.HasPendingRebuilds, Is.False);
            Assert.That(HeightAt(junction), Is.LessThan(junction.y));
            Assert.That(VertexY(ne, 0, 0), Is.EqualTo(HeightAt(junction)).Within(0.001f));

            void AssertEdge(MeshCollider a, MeshCollider b, bool east)
            {
                const int cells = ExcavationGrid.ChunkCells;
                float spacing = site.State.Grid.Spacing;
                Vector3 normal = east ? Vector3.right : Vector3.forward;
                Vector3 tangent = east ? Vector3.forward : Vector3.right;
                Vector3 start = b.transform.position;
                Mesh meshA = a.sharedMesh;
                Mesh meshB = b.sharedMesh;
                Vector3[] verticesA = meshA.vertices, verticesB = meshB.vertices;
                for (int i = 0; i <= cells; i++)
                {
                    float yA = verticesA[east ? i * (cells + 1) + cells : cells * (cells + 1) + i].y;
                    float yB = verticesB[east ? i * (cells + 1) : i].y;
                    Assert.That(yA, Is.EqualTo(yB).Within(0.00001f));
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
                MouseDown(false);
                switch (cancellation)
                {
                    case 0:
                        Assert.That(tool.SwitchTool(), Is.True);
                        Assert.That(tool.SwitchTool(), Is.True);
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
                input.CloseMenu(PlayerMenu.Inventory);
            }
        }

        [UnityTest]
        public IEnumerator VacuumHoldMatchesConfiguredRateAndStopsAudioAndRumble()
        {
            Assert.That(tool.SwitchTool(), Is.True);
            AimAtGround(At(11.375f, 9.375f));
            AudioSource[] loops = tool.transform.Find("Excavation Audio").GetComponents<AudioSource>()
                .Where(source => source.loop).ToArray();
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
        public IEnumerator ShovelDigsAtBiteAndVacuumStopsOnReleaseMenuAndRespawn()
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
            yield return TapShovelFromHeld();
            yield return WaitFor(() => site.State.LastCommandId == 1, "The windup did not produce a bite.");
            Assert.That(tool.ShovelProgress, Is.InRange(ExcavationTool.ShovelBiteProgress, 0.5f));
            Assert.That(HeightAt(ground), Is.LessThan(ground.y));
            Assert.That(bites, Is.EqualTo(1));
            yield return new WaitForSeconds(site.IntervalSeconds(tool.Shovel));
            Assert.That(site.State.LastCommandId, Is.EqualTo(1), "Holding the shovel must not repeat.");
            Assert.That(bites, Is.EqualTo(1), "A press during windup must not queue another stroke.");
            MouseDown(false);
            yield return null;

            ToolSwitchStation station = Find<ToolSwitchStation>();
            yield return UseStation(station);
            Assert.That(tool.ActiveTool, Is.SameAs(tool.Vacuum));
            AimAtGround(At(11f, 8f));
            TriggerDown(true);
            yield return WaitFor(() => site.State.LastCommandId >= 4, "Holding RT should dig repeatedly.");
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
        public IEnumerator NewLootIsTakeableOnlyAfterItsSurfaceIsExposed()
        {
            var expected = new (string key, ExcavationLoot kind, string inventoryItem)[]
            {
                ("coin", ExcavationLoot.Coin, "item.gold_coin"),
                ("chest", ExcavationLoot.Chest, null),
                ("ceramic", ExcavationLoot.Ceramic, null),
                ("ring", ExcavationLoot.Ring, "item.ancient_ring")
            };
            BuriedExcavationObject[] items = BuriedItems();
            CollectionAssert.AreEquivalent(expected.Select(item => $"salvage.excavation.{item.key}"),
                items.Select(item => item.GetComponent<SalvageObject>().SalvageId));
            var bag = tool.GetComponent<PlayerInventory>().State.Bag;
            SalvageWorld world = Find<SalvageWorld>();
            foreach ((string key, ExcavationLoot kind, string inventoryItem) in expected)
            {
                string id = $"salvage.excavation.{key}";
                BuriedExcavationObject item = items.Single(candidate => candidate.GetComponent<SalvageObject>().SalvageId == id);
                SalvageObject loot = item.GetComponent<SalvageObject>();
                SalvageRecord record = world.Authority.Get(id);
                int countBefore = inventoryItem != null ? bag.Count(inventoryItem) : 0;
                Collider body = loot.GetComponent<Collider>();
                Bounds bounds = body.bounds;
                Assert.That(HeightAt(bounds.center) - bounds.max.y, Is.EqualTo(site.Profile.LootDepth(kind)).Within(0.001f));
                AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -0.09f));
                yield return TapKey(Key.E);
                Assert.That(loot.enabled, Is.False);
                Assert.That(interactor.Current, Is.Not.SameAs(loot));
                Assert.That(carrier.Held, Is.Null);
                Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld), id);
                if (inventoryItem != null)
                    Assert.That(bag.Count(inventoryItem), Is.EqualTo(countBefore), id);

                // Leave the lift path clear while the collider is rebuilt.
                AimAt(bounds.center, bounds.center + new Vector3(0f, 2.2f, -1.5f));
                VacuumUntilExposed(item, bounds, sweep: kind == ExcavationLoot.Ring);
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
            yield return WaitFor(() => Mathf.Abs(body.bounds.min.y - ground.y) < 0.02f, "The dropped chest did not settle.");

            for (int i = 0; i < 4; i++)
            {
                site.Stock.DepositAll();
                Assert.That(site.Dig(ground, tool.Shovel.radius, 0.04f).Result, Is.EqualTo(DigResult.Dug));
            }
            site.RebuildAll();
            float lower = HeightAt(body.bounds.center);
            Assert.That(lower, Is.LessThan(ground.y - 0.1f));
            yield return WaitFor(() => Mathf.Abs(body.bounds.min.y - lower) < 0.025f,
                "The dropped chest did not settle on the new excavation surface.");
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
            Assert.That(snapshot.excavation.exposed, Does.Contain(chest.SalvageId));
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

        private MeshCollider GetChunk(int index) => site.transform.GetChild(index).GetComponent<MeshCollider>();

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

        private IEnumerator TapShovelFromHeld()
        {
            MouseDown(false);
            yield return null;
            MouseDown(true);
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
