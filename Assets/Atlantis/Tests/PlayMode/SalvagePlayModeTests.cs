#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Atlantis.Core;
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

namespace Atlantis.Tests.PlayMode
{
    public sealed class SalvagePlayModeTests
    {
        private const string Prototype = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";

        private readonly PlayModeInputSettings inputSettings = new();
        private readonly List<GameObject> extraDivers = new();
        private Scene scene;
        private string saveRoot;
        private float originalCaptureDelta;
        private Keyboard keyboard;
        private InputActionAsset actions;
        private ReadOnlyArray<InputDevice>? originalDevices;
        private PlayerInventory inventory;
        private PlayerInteractor interactor;
        private SalvageCarrier carrier;
        private CharacterController player;
        private FirstPersonLook look;
        private Camera view;

        private SalvageWorld World => InScene<SalvageWorld>().Single();

        [SetUp]
        public void SetUp()
        {
            originalCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-Salvage-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            foreach (GameObject diver in extraDivers)
                if (diver != null)
                    UnityEngine.Object.Destroy(diver);
            extraDivers.Clear();
            if (scene.IsValid() && scene.isLoaded)
            {
                Scene empty = SceneManager.CreateScene("Salvage Test Cleanup " + Guid.NewGuid().ToString("N"));
                SceneManager.SetActiveScene(empty);
                yield return SceneManager.UnloadSceneAsync(scene);
            }

            Time.captureDeltaTime = originalCaptureDelta;
            SaveManager.TestSaveRoot = null;
            if (keyboard != null)
            {
                actions.devices = originalDevices;
                InputSystem.RemoveDevice(keyboard);
                inputSettings.Restore();
                keyboard = null;
                originalDevices = null;
            }
            if (Directory.Exists(saveRoot))
                Directory.Delete(saveRoot, recursive: true);
        }

        [UnityTest]
        public IEnumerator TestAreaIsPlayableWithAllSalvageWithinSafeDepth()
        {
            yield return Load();
            SalvageObject[] items = InScene<SalvageObject>().ToArray();
            Assert.That(items.Length, Is.EqualTo(12));
            Assert.That(items.Select(item => item.SalvageId).Distinct().Count(), Is.EqualTo(12));
            Assert.That(items.Select(item => item.Definition.weightClass).Distinct().Count(), Is.EqualTo(4));
            Assert.That(items.All(item => item.transform.position.y > -30f && item.transform.position.y < -10f), Is.True);
            Assert.That(items.Max(item => -item.transform.position.y) - items.Min(item => -item.transform.position.y),
                Is.GreaterThan(6f), "Salvage should sit at different depths.");
            Assert.That(InScene<LiftBalloonRack>().Select(rack => rack.CapacityKg), Is.EquivalentTo(new[] { 150f, 500f }));
            Assert.That(InScene<SalvageDeliveryZone>().Count(), Is.EqualTo(1));
            Assert.That(carrier, Is.Not.Null);
            Assert.That(inventory.Content.FindItem("item.gold_coin"), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator SmallLootGoesToBagExactlyOnce()
        {
            yield return Load();
            SalvageObject coin = Item("salvage.gold_coin.01");
            yield return Face(coin);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Topla"));
            Assert.That(((SalvageObject)interactor.Current).InfoText, Does.Contain("Tahmini değer: 150"));

            interactor.Interact();
            yield return null;
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
            Assert.That(coin.gameObject.activeSelf, Is.False);
            Assert.That(World.Authority.Get(coin.SalvageId).Status, Is.EqualTo(SalvageStatus.Collected));

            interactor.Interact();
            SalvageCarrier other = ExtraDiver(coin.transform.position);
            Assert.That(World.Authority.TryCollect(other.PlayerId, coin.SalvageId), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ChestIsCarriedReleasedSettlesAndRegrabbed()
        {
            yield return Load();
            SalvageObject chest = Item("salvage.treasure_chest.01");
            float restY = chest.transform.position.y;
            yield return Face(chest);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Tut"));

            interactor.Interact();
            yield return null;
            SalvageRecord record = World.Authority.Get(chest.SalvageId);
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried));
            Assert.That(interactor.Override, Is.SameAs(chest));
            Assert.That(player.GetComponent<PlayerSwimController>().SpeedMultiplier, Is.LessThan(1f));

            Teleport(player.transform.position + new Vector3(3f, 2f, 0f));
            yield return Seconds(1.5f);
            Assert.That(Vector3.Distance(chest.transform.position, carrier.HoldPoint), Is.LessThan(0.4f));
            Vector3 before = chest.transform.position;
            yield return null;
            Assert.That(Vector3.Distance(before, chest.transform.position), Is.LessThan(0.05f), "Carried load must not jitter.");

            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(interactor.Override, Is.Null);
            Assert.That(player.GetComponent<PlayerSwimController>().SpeedMultiplier, Is.EqualTo(1f));
            yield return Seconds(4f);
            float settled = chest.transform.position.y;
            yield return Seconds(0.5f);
            Assert.That(chest.transform.position.y, Is.EqualTo(settled).Within(0.01f), "Dropped load comes to rest.");
            Assert.That(settled, Is.LessThan(before.y));
            Assert.That(Mathf.Abs(settled - restY), Is.LessThan(2.5f), "It lands on the seabed near where it was dropped.");

            yield return Face(chest);
            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried));
        }

        [UnityTest]
        public IEnumerator WeakDiverCannotLiftChest()
        {
            yield return Load();
            typeof(SalvageCarrier).GetField("liftCapacityKg", BindingFlags.NonPublic | BindingFlags.Instance)
                .SetValue(carrier, 20f);
            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return Face(chest);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Yetersiz kaldırma kapasitesi"));
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(chest.SalvageId).Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(inventory.LastMessage, Does.Contain("Yetersiz kaldırma kapasitesi"));
        }

        [UnityTest]
        public IEnumerator HeavyLoadNeedsTwoDiversAndDropsSafelyWhenOneLeaves()
        {
            yield return Load();
            SalvageObject heavy = Item("salvage.heavy_metal.01");
            SalvageRecord record = World.Authority.Get(heavy.SalvageId);
            Vector3 start = heavy.transform.position;
            yield return Face(heavy);
            Assert.That(interactor.CurrentPrompt, Does.Contain("Birlikte taşı"));

            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Held));
            yield return Seconds(1f);
            Assert.That(Vector3.Distance(heavy.transform.position, start), Is.LessThan(0.2f), "One diver cannot move it.");

            SalvageCarrier partner = ExtraDiver(start + new Vector3(-1.5f, 1f, 0f));
            Assert.That(partner.TryGrab(heavy), Is.EqualTo(SalvageResult.Success));
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried));
            Assert.That(record.CarryCapacityKg, Is.EqualTo(80f));
            partner.transform.position += Vector3.up * 2f;
            Teleport(player.transform.position + Vector3.up * 2f);
            yield return Seconds(1.5f);
            Assert.That(heavy.transform.position.y, Is.GreaterThan(start.y + 1f), "Two divers lift it together.");

            // Disconnect: the partner disappears and the load falls back to one grip.
            UnityEngine.Object.Destroy(partner.gameObject);
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Held));
            Assert.That(record.Carriers, Is.EquivalentTo(new[] { carrier.PlayerId }));

            Teleport(player.transform.position + new Vector3(8f, 0f, 0f));
            yield return null;
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld), "Swimming away lets go instead of locking it.");
            Assert.That(carrier.Held, Is.Null);
            Assert.That(interactor.Override, Is.Null);
        }

        [UnityTest]
        public IEnumerator DeathReleasesTheCarriedLoad()
        {
            yield return Load();
            SalvageObject chest = Item("salvage.treasure_chest.02");
            yield return Face(chest);
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(chest.SalvageId).Status, Is.EqualTo(SalvageStatus.Carried));

            PlayerVitals vitals = player.GetComponent<PlayerVitals>();
            var died = (Action)typeof(PlayerVitals).GetField("Died", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(vitals);
            died.Invoke();
            yield return null;
            Assert.That(World.Authority.Get(chest.SalvageId).Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(carrier.Held, Is.Null);
            SalvageCarrier other = ExtraDiver(chest.transform.position + Vector3.up);
            Assert.That(other.TryGrab(chest), Is.EqualTo(SalvageResult.Success), "Nothing stays locked to the dead diver.");
        }

        [UnityTest]
        public IEnumerator BalloonNeedsEnoughCapacityThenLiftsStatueWithoutOvershootAndBoatRecoversIt()
        {
            yield return Load();
            SalvageObject statue = Item("salvage.ancient_statue.01");
            SalvageRecord record = World.Authority.Get(statue.SalvageId);
            yield return Face(statue);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Kaldırma balonu gerekli"));
            Assert.That(((SalvageObject)interactor.Current).InfoText, Does.Contain("Ağırlık: 400 kg")
                .And.Contain("Gerekli ekipman: Kaldırma balonu"));

            carrier.GiveBalloon(150f);
            yield return null;
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Yetersiz kaldırma kapasitesi"));
            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f), "A rejected balloon is not consumed.");

            carrier.GiveBalloon(500f);
            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(carrier.BalloonCapacityKg, Is.Zero);

            float highest = float.NegativeInfinity;
            for (int frame = 0; frame < 30 * 30 && record.Status == SalvageStatus.Lifting; frame++)
            {
                highest = Mathf.Max(highest, statue.transform.position.y);
                yield return null;
            }
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Surfaced));
            for (int frame = 0; frame < 90; frame++)
            {
                highest = Mathf.Max(highest, statue.transform.position.y);
                yield return null;
            }
            Assert.That(highest, Is.LessThanOrEqualTo(statue.SurfaceRestY + 0.06f), "Surfaced load must not fly up.");

            Teleport(new Vector3(statue.transform.position.x - 1.5f, -1.2f, statue.transform.position.z));
            yield return Face(statue);
            interactor.Interact();
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried), "Any diver can tow a floating load.");

            Teleport(SalvageZoneCenter() + new Vector3(-1.5f, 0f, 0f));
            for (int frame = 0; frame < 120 && record.Status != SalvageStatus.Delivered; frame++)
                yield return null;
            // Coroutines resume before LateUpdate, where the object hides itself.
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Delivered));
            Assert.That(statue.gameObject.activeSelf, Is.False);
            Assert.That(World.DeliveredValue, Is.EqualTo(500));
            Assert.That(World.DeliveredCount, Is.EqualTo(1));
            Assert.That(carrier.Held, Is.Null);
        }

        [UnityTest]
        public IEnumerator RecoveredSalvageStaysGoneAfterSaveAndReload()
        {
            yield return Load();
            SalvageObject coin = Item("salvage.gold_coin.02");
            yield return Face(coin);
            interactor.Interact();
            yield return null;
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(World.Authority.Get("salvage.gold_coin.02").Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(Item("salvage.gold_coin.02").gameObject.activeSelf, Is.False);
            Assert.That(World.Authority.Get("salvage.gold_coin.01").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1), "Reload neither loses nor duplicates loot.");
        }

        private IEnumerator Load()
        {
            if (keyboard == null)
            {
                actions = AssetDatabase.LoadAssetAtPath<InputActionAsset>(
                    "Assets/Atlantis/Player/Input/AtlantisControls.inputactions");
                if (actions.devices.HasValue)
                    originalDevices = actions.devices.Value.ToArray();
                inputSettings.Apply();
                keyboard = InputSystem.AddDevice<Keyboard>();
                actions.devices = new InputDevice[] { keyboard };
            }
            scene = EditorSceneManager.LoadSceneInPlayMode(Prototype, new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;
            yield return null;
            Assert.That(scene.isLoaded, Is.True);
            PlayerVitals vitals = InScene<PlayerVitals>().Single();
            inventory = vitals.GetComponent<PlayerInventory>();
            interactor = vitals.GetComponent<PlayerInteractor>();
            carrier = vitals.GetComponent<SalvageCarrier>();
            player = vitals.GetComponent<CharacterController>();
            look = vitals.GetComponent<FirstPersonLook>();
            view = vitals.GetComponentInChildren<Camera>();
            Assert.That(InScene<SalvageWorld>().Count(), Is.EqualTo(1), "Rebuild Prototype_CoralGardens from the Atlantis menu.");
        }

        private SalvageObject Item(string id) => InScene<SalvageObject>().Single(item => item.SalvageId == id);

        private SalvageCarrier ExtraDiver(Vector3 position)
        {
            var diver = new GameObject("Second Diver");
            diver.transform.position = position;
            extraDivers.Add(diver);
            return diver.AddComponent<SalvageCarrier>();
        }

        private Vector3 SalvageZoneCenter() => InScene<SalvageDeliveryZone>().Single().GetComponent<BoxCollider>().bounds.center;

        private void Teleport(Vector3 position)
        {
            player.enabled = false;
            player.transform.position = position;
            player.enabled = true;
        }

        // Places the diver 1.8 m from the target at its height and aims the camera at its centre.
        private IEnumerator Face(SalvageObject target)
        {
            Vector3 center = target.GetComponent<Collider>().bounds.center;
            Vector3 offset = new Vector3(-1.8f, 0.6f, 0f);
            Vector3 eye = view.transform.position - player.transform.position;
            Teleport(center + offset - eye);
            Vector3 toTarget = center - (center + offset);
            float yaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
            float pitch = -Mathf.Atan2(toTarget.y, new Vector2(toTarget.x, toTarget.z).magnitude) * Mathf.Rad2Deg;
            look.SetView(yaw, pitch);
            yield return null;
            yield return null;
        }

        private static IEnumerator Seconds(float seconds)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += Time.deltaTime)
                yield return null;
        }

        private IEnumerable<T> InScene<T>() where T : Component =>
            scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true));
    }
}
#endif
