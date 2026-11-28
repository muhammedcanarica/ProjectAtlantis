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
        private const string WorldId = "world.test_excavation";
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
        private Gamepad gamepad;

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
            gamepad = InputSystem.AddDevice<Gamepad>();
            actions.devices = new InputDevice[] { keyboard, mouse, gamepad };

            SaveManager.TestSaveRoot = string.Empty;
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
                inputSettings.Restore();
                Time.timeScale = 1f;
                Time.captureDeltaTime = previousCaptureDeltaTime;
                Cursor.lockState = previousCursorLock;
                Cursor.visible = previousCursorVisibility;
                SaveManager.TestSaveRoot = null;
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
            input = tool.GetComponent<PlayerInputReader>();
            interactor = tool.GetComponent<PlayerInteractor>();
            controller = tool.GetComponent<CharacterController>();
            view = tool.GetComponentInChildren<Camera>().transform;
            tool.GetComponent<PlayerSwimController>().enabled = false;
            tool.GetComponent<FirstPersonLook>().enabled = false;
            tool.GetComponent<PlayerVitals>().FreezeVitals = true;
            carrier = tool.GetComponent<SalvageCarrier>();
            buried = Find<BuriedExcavationObject>();
            chest = buried.GetComponent<SalvageObject>();
            yield return null;
        }

        [UnityTest]
        public IEnumerator ShovelLowersGridMeshAndColliderOnlyWhenFirstSolidHitIsDiggable()
        {
            Vector3 target = At(8f, 8f);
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
            Assert.That(site.Stock.Grams, Is.GreaterThan(0));

            float y = HeightAt(target);
            Assert.That(y, Is.LessThan(target.y));
            MeshCollider chunk = GetChunk(0);
            Assert.That(RayHeight(target, out Collider ground), Is.EqualTo(y).Within(0.01f));
            Assert.That(ground, Is.SameAs(chunk));
            Assert.That(VertexY(chunk, 16, 16), Is.EqualTo(y).Within(0.01f));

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
            Vector3 seam = At(16f, 8f);
            Assert.That(site.Dig(seam, tool.Shovel.radius, tool.Shovel.depth).Result, Is.EqualTo(DigResult.Dug));
            yield return null;

            MeshCollider left = GetChunk(0), right = GetChunk(1);
            float y = HeightAt(seam);
            Assert.That(y, Is.LessThan(seam.y));
            Assert.That(VertexY(left, ExcavationGrid.ChunkCells, 16), Is.EqualTo(y).Within(0.01f));
            Assert.That(VertexY(right, 0, 16), Is.EqualTo(y).Within(0.01f));
            Assert.That(site.BuiltRevision(0), Is.EqualTo(site.State.Grid.Revision(0)));
            Assert.That(site.BuiltRevision(1), Is.EqualTo(site.State.Grid.Revision(1)));

            Vector3 a = seam - Vector3.right * 0.05f, b = seam + Vector3.right * 0.05f;
            float leftY = RayHeight(a, out Collider leftHit);
            float rightY = RayHeight(b, out Collider rightHit);
            Assert.That(leftHit, Is.SameAs(left));
            Assert.That(rightHit, Is.SameAs(right));
            Assert.That(leftY, Is.EqualTo(HeightAt(a)).Within(0.01f));
            Assert.That(rightY, Is.EqualTo(HeightAt(b)).Within(0.01f));
            Assert.That(leftY, Is.EqualTo(rightY).Within(0.01f));
        }

        [UnityTest]
        public IEnumerator ShovelIsPressBasedAndVacuumStopsOnReleaseMenuAndRespawn()
        {
            site.Stock.CapacityGrams = 2_000_000;
            AimAtGround(At(8f, 8f));
            MouseDown(true);
            yield return null;
            Assert.That(site.State.LastCommandId, Is.EqualTo(1));
            yield return TapShovelFromHeld();
            Assert.That(site.State.LastCommandId, Is.EqualTo(1), "A press inside the cooldown must be ignored.");
            yield return new WaitForSeconds(0.5f);
            Assert.That(site.State.LastCommandId, Is.EqualTo(1), "Holding the shovel must not repeat.");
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
                Assert.That(site.Dig(ground, tool.Shovel.radius, tool.Shovel.depth).Result, Is.EqualTo(DigResult.Dug));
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
            Assert.That(site.Dig(sample, tool.Shovel.radius, tool.Shovel.depth).Result, Is.EqualTo(DigResult.Dug));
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
            AimAtGround(point);
            yield return TapShovel();
            Assert.That(HeightAt(point), Is.LessThan(point.y));
            Assert.That(HeightAt(point), Is.GreaterThan(point.y - tool.Shovel.depth), "The first dig should be clipped.");
            Assert.That(site.Stock.Grams, Is.InRange(59_000L, 60_000L));
            yield return new WaitForSeconds(tool.Shovel.intervalSeconds);
            yield return TapShovel();
            Assert.That(tool.Target, Is.EqualTo(ExcavationTarget.Full));
            long grams = site.Stock.Grams;
            float height = HeightAt(point);
            yield return new WaitForSeconds(tool.Shovel.intervalSeconds);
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

        private void ClearChestFootprint()
        {
            Vector3 at = chest.GetComponent<Collider>().bounds.center;
            // Empty the prototype bag between preparation strokes. Each stroke still obeys normal capacity.
            for (int i = 0; i < 55; i++)
            {
                site.Stock.DepositAll();
                Assert.That(site.Dig(at, tool.Vacuum.radius, tool.Vacuum.depth).Result, Is.EqualTo(DigResult.Dug));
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

        private Vector3 At(float x, float z) => site.transform.position + new Vector3(x, 0f, z);

        private float HeightAt(Vector3 point)
        {
            Assert.That(site.TryGroundHeight(point, out float y), Is.True);
            return y;
        }

        private MeshCollider GetChunk(int index) => site.transform.GetChild(index).GetComponent<MeshCollider>();

        private static float VertexY(MeshCollider chunk, int x, int z)
        {
            Mesh mesh = chunk.GetComponent<MeshFilter>().sharedMesh;
            Assert.That(mesh, Is.SameAs(chunk.sharedMesh));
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
            yield return null;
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
}
#endif
