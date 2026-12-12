#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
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
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public sealed class SalvagePlayModeTests
    {
        private const string Prototype = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const string CannonId = "salvage.wreck.bronze_cannon.01";
        private const string StarterStatueId = "salvage.ancient_statue.01";
        private const string MerchantStatueId = "salvage.wreck.ancient_statue.01";
        private const string ShipPartId = "salvage.wreck.ship_part.01";
        private const string CargoCrateId = "salvage.wreck.bound_cargo_crate.01";
        private const string CargoBellId = "salvage.wreck.bronze_bell.01";
        private const string AnnexMaskId = "salvage.ruin.golden_mask.01";
        private const string AnnexIdolId = "salvage.ruin.jeweled_idol.01";

        private readonly PlayModeInputSettings inputSettings = new();
        private readonly List<GameObject> extraDivers = new();
        private Scene scene;
        private string saveRoot;
        private float originalCaptureDelta;
        private Keyboard keyboard;
        private Mouse operationMouse;
        private InputActionAsset actions;
        private ReadOnlyArray<InputDevice>? originalDevices;
        private PlayerInventory inventory;
        private PlayerInteractor interactor;
        private SalvageCarrier carrier;
        private CharacterController player;
        private FirstPersonLook look;
        private Camera view;

        private SalvageWorld World => InScene<SalvageWorld>().Single();

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            originalCaptureDelta = Time.captureDeltaTime;
            Time.captureDeltaTime = 1f / 30f;
            saveRoot = Path.Combine(Path.GetTempPath(), "Atlantis-Salvage-" + Guid.NewGuid().ToString("N"));
            SaveManager.TestSaveRoot = saveRoot;
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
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
                if (operationMouse != null)
                    InputSystem.RemoveDevice(operationMouse);
                operationMouse = null;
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
            // Standalone equipment salvage is outside the loot field's POI and completion count.
            SalvageObject[] items = InScene<SalvageObject>()
                .Where(item => !item.Spawned && item.GetComponentsInParent<PointOfInterest>(true)
                    .Any(point => point.Id == "poi.coral_loot_field"))
                .ToArray();
            Assert.That(items.Length, Is.EqualTo(12));
            Assert.That(items.Select(item => item.SalvageId).Distinct().Count(), Is.EqualTo(12));
            Assert.That(items.Select(item => item.Definition.weightClass).Distinct().Count(), Is.EqualTo(4));
            Assert.That(items.All(item => item.transform.position.y > -30f && item.transform.position.y < -10f), Is.True);
            Assert.That(items.Max(item => -item.transform.position.y) - items.Min(item => -item.transform.position.y),
                Is.GreaterThan(6f), "Salvage should sit at different depths.");
            // The rack hands out the team's current size, including the free 150 kg balloon.
            Assert.That(InScene<LiftBalloonRack>().Single().UsesOwnedBalloon, Is.True);
            Assert.That(InScene<SalvageDeliveryZone>().Count(), Is.EqualTo(1));
            Assert.That(InScene<BoatTerminal>().Select(terminal => terminal.Kind),
                Is.EquivalentTo(new[] { BoatTerminalKind.Sales, BoatTerminalKind.Shop }));
            Assert.That(InScene<RefillZone>().Count(zone => zone.name == "Boat Refill"), Is.EqualTo(1));
            SalvageSpawnPoint[] points = InScene<SalvageSpawnPoint>().ToArray();
            Assert.That(points.Length, Is.EqualTo(9));
            Assert.That(points.All(point => !point.Definition.isStoryItem && point.Current != null), Is.True);
            Assert.That(points.All(point => point.transform.position.y > -30f), Is.True);
            var starter = points.Where(point => point.PointId.StartsWith("spawn.boat.", StringComparison.Ordinal)).ToArray();
            Assert.That(starter.Length, Is.EqualTo(2));
            Assert.That(starter.All(point => point.Current.Definition.methods == SalvageTransport.Inventory), Is.True);
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(carrier.LiftCapacityKg, Is.EqualTo(50f));
            Assert.That(carrier.OwnedBalloonKg, Is.EqualTo(150f));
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
            Assert.That(((SalvageObject)interactor.Current).InfoText, Does.Contain("Tahmini değer: 25"));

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
        public IEnumerator DownwardCarryDropAndOldBuriedPoseRecoverAboveOrdinaryTerrain()
        {
            yield return Load();
            const string id = "salvage.treasure_chest.01";
            SalvageObject chest = Item(id);
            yield return Face(chest);
            yield return PressInteract();
            Assert.That(carrier.Held, Is.SameAs(chest));

            Vector3 bed = new(9f, 0f, -92f);
            Assert.That(InScene<ExcavationSite>().Any(site => site.Contains(bed)), Is.False);
            var terrain = InScene<Terrain>().Single();
            float Ground(Vector3 point) => terrain.transform.position.y + terrain.SampleHeight(point);
            bed.y = Ground(bed);
            Vector3 eye = view.transform.position - player.transform.position;
            Teleport(bed + Vector3.up * 2.22f - eye);
            look.SetView(0f, 85f);
            yield return Seconds(2.4f);
            Physics.SyncTransforms();
            Vector3 heldPose = chest.transform.position;
            var body = chest.GetComponent<Collider>();
            // Player collision keeps the held load above the bed here, so the buried hold pose is forced in the release frame.
            Vector3 buriedPose = new(heldPose.x, Ground(heldPose) - 0.35f, heldPose.z);
            chest.transform.position = buriedPose;
            Physics.SyncTransforms();
            Assert.That(body.bounds.min.y, Is.LessThan(Ground(buriedPose) - 0.18f), "Precondition: the held collider is under the seabed.");

            carrier.Release();
            yield return null;
            Physics.SyncTransforms();
            Assert.That(World.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(body.bounds.min.y, Is.GreaterThanOrEqualTo(Ground(buriedPose) - 0.015f),
                "The first settling frame lifts a buried load clear of the seabed.");
            Assert.That(Vector2.Distance(new Vector2(chest.transform.position.x, chest.transform.position.z),
                new Vector2(buriedPose.x, buriedPose.z)), Is.LessThan(0.02f), "It is lifted straight up, not moved away.");
            yield return Face(chest);
            Assert.That(interactor.Current, Is.SameAs(chest));

            var saves = InScene<SaveManager>().Single();
            saves.SaveOnExit();
            string path = Path.Combine(saveRoot, saves.WorldId, SaveFileStore.MainFile);
            SaveData fixture = SaveData.ParseJson(File.ReadAllText(path));
            var position = fixture.salvagePositions.Single(item => item.id == id);
            position.x = buriedPose.x;
            position.y = buriedPose.y;
            position.z = buriedPose.z;
            File.WriteAllText(path, JsonUtility.ToJson(fixture));

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            terrain = InScene<Terrain>().Single();
            chest = Item(id);
            body = chest.GetComponent<Collider>();
            Physics.SyncTransforms();
            Assert.That(body.bounds.min.y, Is.GreaterThanOrEqualTo(Ground(buriedPose) - 0.015f));
            Assert.That(Vector2.Distance(new Vector2(chest.transform.position.x, chest.transform.position.z),
                new Vector2(buriedPose.x, buriedPose.z)), Is.LessThan(0.05f), "An unobstructed reload keeps the saved X/Z.");
            Bounds recoveredBounds = body.bounds;
            yield return Face(chest);
            Assert.That(interactor.Current, Is.SameAs(chest));
            yield return PressInteract();
            Assert.That(carrier.Held, Is.SameAs(chest));
            carrier.Release();
            yield return null;

            // The old drop has no body-sized room above it once an overhang occupies the repaired pose.
            var blocker = new GameObject("Closed drop clearance");
            blocker.transform.position = recoveredBounds.center;
            blocker.AddComponent<BoxCollider>().size = recoveredBounds.size * 0.9f;
            chest.RestorePosition(buriedPose);
            Vector3 fromHome = chest.transform.position - chest.HomePosition;
            Assert.That(new Vector2(fromHome.x, fromHome.z).sqrMagnitude, Is.LessThan(0.0004f));
        }

        [UnityTest]
        public IEnumerator ChestReleasedBesideWreckBulkheadSettlesOnDeckAndReloadsThere()
        {
            yield return Load();
            const string id = "salvage.treasure_chest.01";
            var chest = Item(id);
            var body = chest.GetComponent<Collider>();
            Transform hull = Hull("poi.merchant_wreck");
            var wreck = hull.Find("Model").GetComponent<MeshCollider>();
            Vector3 extents = body.bounds.extents;
            Vector3 rootOffset = chest.transform.position - body.bounds.center;
            Vector3? deck = null;
            const float dropHeight = 0.45f;
            // The cabin's forward bulkhead and the aft deck are triangles of the same collider. Find a spot where
            // the old low box sweep starts against the wall, while the load's restore clearance stays open.
            // Scan the whole hull footprint; the first offline guess (a single line) missed the authored geometry.
            for (int i = 0; i < 25 * 73 && !deck.HasValue; i++)
            {
                Vector3 above = hull.TransformPoint(new Vector3(-3f + (i % 25) * 0.25f, 4f, -9f + (i / 25) * 0.25f));
                if (!wreck.Raycast(new Ray(above, Vector3.down), out RaycastHit floor, 1f))
                    continue;
                Vector3 release = floor.point + Vector3.up * (dropHeight + 0.06f);
                bool touchesWall = Physics.BoxCastAll(release, new Vector3(extents.x, 0.01f, extents.z),
                    Vector3.down, Quaternion.identity, 1f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(hit => hit.collider == wreck && hit.distance <= 0f);
                Vector3 suspendedCenter = floor.point + Vector3.up * (extents.y + dropHeight);
                bool blockedOnReload = Physics.OverlapBox(suspendedCenter, extents * 0.85f, Quaternion.identity,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore).Contains(wreck);
                if (touchesWall && !blockedOnReload)
                    deck = floor.point;
            }
            if (!deck.HasValue)
                Assert.Inconclusive("The authored wreck has no deck spot where a low sweep starts inside the shared bulkhead collider.");
            Vector3 support = deck.Value;

            Assert.That(carrier.TryGrab(chest), Is.EqualTo(SalvageResult.Success));
            yield return null;
            chest.transform.position = support + rootOffset + Vector3.up * (extents.y + dropHeight);
            Physics.SyncTransforms();
            carrier.Release();
            // Capture the released position while the load is still in the water column.
            InScene<SaveManager>().Single().SaveOnExit();
            yield return Seconds(1.2f);
            Assert.That(body.bounds.min.y, Is.EqualTo(support.y).Within(0.035f));
            Vector3 settled = chest.transform.position;

            yield return Load();
            yield return Seconds(1.2f);
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Vector3.Distance(Item(id).transform.position, settled), Is.LessThan(0.05f));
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
            Assert.That(record.CarryCapacityKg, Is.EqualTo(100f), "Two starting carry kits (50 kg each).");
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
            SalvageObject statue = Item(MerchantStatueId);
            SalvageRecord record = World.Authority.Get(statue.SalvageId);
            yield return FaceCollider(statue.GetComponent<Collider>(), Hull("poi.merchant_wreck").right);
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
            // The merchant statue starts farther from the boat than the former starter-statue fixture.
            float arrival = Time.time + Vector3.Distance(statue.transform.position, carrier.HoldPoint) / 8f + 2f;
            while (Time.time < arrival && record.Status != SalvageStatus.Delivered)
                yield return null;
            // Coroutines resume before LateUpdate, where the object hides itself.
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Delivered));
            Assert.That(statue.gameObject.activeSelf, Is.False);
            Assert.That(World.Economy.Cargo.Select(entry => entry.Id), Is.EqualTo(new[] { statue.SalvageId }));
            Assert.That(World.Economy.SellableValue, Is.EqualTo(700));
            Assert.That(World.Economy.Balance, Is.Zero, "Delivery alone pays nothing.");
            Assert.That(carrier.Held, Is.Null);
        }

        [UnityTest]
        public IEnumerator DeliveredChestIsSoldOnceAtTheSalesTerminal()
        {
            yield return Load();
            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return DeliverByHand(chest);
            Assert.That(World.Economy.Cargo.Single().Id, Is.EqualTo(chest.SalvageId));
            Assert.That(World.Economy.Balance, Is.Zero);

            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            Teleport(InScene<RefillZone>().Single(zone => zone.IsCamp).RespawnPoint.position);
            yield return null;
            Assert.That(sales.Sell(inventory, chest.SalvageId), Is.EqualTo(EconomyResult.UnknownItem),
                "The terminal only works for a diver at the boat.");
            yield return AtTerminal(sales);
            Assert.That(interactor.CurrentPrompt, Is.EqualTo("Satış terminalini aç"));
            interactor.Interact();
            yield return null;
            Assert.That(player.GetComponent<PlayerInputReader>().Menu, Is.EqualTo(PlayerMenu.Terminal));

            Assert.That(sales.Sell(inventory, chest.SalvageId), Is.EqualTo(EconomyResult.Success));
            Assert.That(World.Economy.Balance, Is.EqualTo(120));
            Assert.That(sales.Sell(inventory, chest.SalvageId), Is.EqualTo(EconomyResult.UnknownItem), "Sold once only.");
            Assert.That(sales.SellAll(inventory), Is.Zero);
            Assert.That(World.Economy.Balance, Is.EqualTo(120));
            Assert.That(World.Authority.TryDeliver(chest.SalvageId), Is.False, "A sold load cannot come back as cargo.");
        }

        [UnityTest]
        public IEnumerator SellAllKeepsCraftingScrapAndUpgradesAreBoughtOnce()
        {
            yield return Load();
            yield return Collect("salvage.gold_coin.01");
            yield return Collect("salvage.scrap_metal.01");
            BoatTerminal shop = Terminal(BoatTerminalKind.Shop);
            EquipmentUpgradeDefinition carry = inventory.Content.FindUpgrade(UpgradeStat.CarryCapacity);
            yield return AtTerminal(shop);
            Assert.That(shop.Buy(inventory, carry), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(carrier.LiftCapacityKg, Is.EqualTo(50f));

            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            yield return AtTerminal(sales);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(25), "Sell all keeps workbench materials.");
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.Zero);
            Assert.That(inventory.State.Bag.Count("item.scrap"), Is.EqualTo(1));
            Assert.That(sales.SellItem(inventory, "item.scrap"), Is.EqualTo(EconomyResult.InvalidAmount),
                "The per-item sale keeps the same crafting reserve.");
            Assert.That(sales.SellItem(inventory, "item.gold_coin"), Is.EqualTo(EconomyResult.InvalidAmount));
            Assert.That(World.Economy.Balance, Is.EqualTo(25));

            World.Economy.Restore(new EconomySaveData
            {
                balance = carry.At(2).price, cargo = Array.Empty<CargoSaveData>(), upgrades = Array.Empty<UpgradeLevelSaveData>(),
                spawnPoints = Array.Empty<SpawnPointSaveData>()
            });
            yield return AtTerminal(shop);
            Assert.That(shop.Buy(inventory, carry), Is.EqualTo(EconomyResult.Success));
            Assert.That(World.Economy.TryPurchase(carry.id, 2, carry.MaxLevel, carry.At(2).price), Is.EqualTo(EconomyResult.AlreadyOwned),
                "A repeated purchase request is rejected.");
            Assert.That(World.Economy.TryPurchase(carry.id, 4, carry.MaxLevel, 0), Is.EqualTo(EconomyResult.MaxLevel));
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(carrier.LiftCapacityKg, Is.EqualTo(100f));
        }

        [UnityTest]
        public IEnumerator BoatRackHandsOutOnlyTheBalloonTheTeamOwns()
        {
            yield return Load();
            LiftBalloonRack rack = InScene<LiftBalloonRack>().Single();
            yield return AtTerminal(rack.GetComponent<Collider>());
            interactor.Interact();
            yield return null;
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f));

            World.Economy.Restore(new EconomySaveData
            {
                balance = 450, cargo = Array.Empty<CargoSaveData>(), upgrades = Array.Empty<UpgradeLevelSaveData>(),
                spawnPoints = Array.Empty<SpawnPointSaveData>()
            });
            yield return AtTerminal(Terminal(BoatTerminalKind.Shop));
            Assert.That(Terminal(BoatTerminalKind.Shop).Buy(inventory,
                inventory.Content.FindUpgrade(UpgradeStat.BalloonCapacity)), Is.EqualTo(EconomyResult.Success));
            Assert.That(carrier.OwnedBalloonKg, Is.EqualTo(500f));
            yield return AtTerminal(rack.GetComponent<Collider>());
            interactor.Interact();
            yield return null;
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(500f));
        }

        [UnityTest]
        public IEnumerator FinsOxygenAndBagUpgradesChangeTheDiver()
        {
            yield return Load();
            var swim = player.GetComponent<PlayerSwimController>();
            PlayerVitals vitals = player.GetComponent<PlayerVitals>();
            World.Economy.Restore(new EconomySaveData
            {
                balance = 780, cargo = Array.Empty<CargoSaveData>(), upgrades = Array.Empty<UpgradeLevelSaveData>(),
                spawnPoints = Array.Empty<SpawnPointSaveData>()
            });
            yield return AtTerminal(Terminal(BoatTerminalKind.Shop));
            foreach (UpgradeStat stat in new[] { UpgradeStat.SwimSpeed, UpgradeStat.OxygenCapacity, UpgradeStat.BagCapacity })
                Assert.That(Terminal(BoatTerminalKind.Shop).Buy(inventory, inventory.Content.FindUpgrade(stat)),
                    Is.EqualTo(EconomyResult.Success), stat.ToString());
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(swim.UpgradeSpeedMultiplier, Is.EqualTo(1.25f));
            Assert.That(vitals.Vitals.OxygenCapacity, Is.EqualTo(160f));
            Assert.That(inventory.State.Bag.Capacity, Is.EqualTo(24));
        }

        [UnityTest]
        public IEnumerator BalanceCargoAndUpgradesSurviveSaveAndReload()
        {
            yield return Load();
            yield return Collect("salvage.gold_coin.01");
            yield return Collect("salvage.gold_coin.02");
            yield return Collect("salvage.gold_coin.03");
            SalvageObject sold = Item("salvage.treasure_chest.02");
            yield return DeliverByHand(sold);
            yield return AtTerminal(Terminal(BoatTerminalKind.Sales));
            Assert.That(Terminal(BoatTerminalKind.Sales).SellAll(inventory), Is.EqualTo(195));
            yield return AtTerminal(Terminal(BoatTerminalKind.Shop));
            Assert.That(Terminal(BoatTerminalKind.Shop).Buy(inventory, inventory.Content.FindUpgrade(UpgradeStat.BagCapacity)),
                Is.EqualTo(EconomyResult.Success));
            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return DeliverByHand(chest);
            Assert.That(World.Economy.Balance, Is.EqualTo(15));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(World.Economy.Balance, Is.EqualTo(15));
            Assert.That(World.Economy.Cargo.Single().Id, Is.EqualTo(chest.SalvageId), "Unsold cargo is kept.");
            Assert.That(World.Economy.Level("upgrade.bag"), Is.EqualTo(2));
            Assert.That(inventory.State.Bag.Capacity, Is.EqualTo(24));
            Assert.That(Item(chest.SalvageId).gameObject.activeSelf, Is.False);
        }

        [UnityTest]
        public IEnumerator OlderSaveWithoutEconomyLoadsAndKeepsDeliveriesAsUnsoldCargo()
        {
            yield return Load();
            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return DeliverByHand(chest);
            InScene<SaveManager>().Single().SaveOnExit();
            string path = Path.Combine(saveRoot, "world.prototype_coral_gardens", "world.json");
            File.WriteAllText(path, WithoutMember(File.ReadAllText(path), "economy"));
            File.Delete(path + ".bak");

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(World.Economy.Cargo.Select(entry => entry.Id), Is.EqualTo(new[] { chest.SalvageId }));
        }

        [UnityTest]
        public IEnumerator SpawnPointRenewsOnlyAfterRecoveryOutOfSightAndReloadCannotDuplicate()
        {
            yield return Load();
            SalvageSpawnPoint point = InScene<SalvageSpawnPoint>().First(spawn => spawn.Definition.methods == SalvageTransport.Inventory);
            SalvageObject first = point.Current;
            string itemId = first.Definition.inventoryItemId;
            yield return Face(first);
            interactor.Interact();
            InScene<SaveManager>().Single().SaveOnExit(); // Capture before the spawn point's next Update.
            string path = Path.Combine(saveRoot, "world.prototype_coral_gardens", SaveFileStore.MainFile);
            var consumed = SaveData.ParseJson(File.ReadAllText(path)).economy.spawnPoints.Single(entry => entry.pointId == point.PointId);
            Assert.That(consumed.active, Is.False);
            Assert.That(consumed.remainingSeconds, Is.EqualTo(90f));
            yield return null;
            yield return null;
            Assert.That(point.Active, Is.False);
            Assert.That(point.RemainingSeconds, Is.GreaterThan(60f));
            int carried = inventory.State.Bag.Count(itemId);

            InScene<SaveManager>().Single().SaveOnExit();
            yield return Load();
            point = InScene<SalvageSpawnPoint>().Single(spawn => spawn.PointId == point.PointId);
            Assert.That(point.Active, Is.False, "Reloading does not restock the point.");
            Assert.That(point.RemainingSeconds, Is.GreaterThan(60f), "Reloading does not reset the timer early.");
            Assert.That(point.Current, Is.Null);
            Assert.That(inventory.State.Bag.Count(itemId), Is.EqualTo(carried));

            point.ExpireTimer();
            Teleport(point.transform.position + Vector3.up * 3f);
            yield return null;
            yield return null;
            Assert.That(point.Active, Is.False, "Loot never pops in next to a diver.");

            Teleport(point.transform.position + Vector3.right * 60f);
            yield return null;
            yield return null;
            Assert.That(point.Active, Is.True);
            Assert.That(point.Generation, Is.EqualTo(2));
            Assert.That(point.Current.SalvageId, Is.Not.EqualTo(first.SalvageId));
            Assert.That(InScene<SalvageObject>().Count(item => item.Spawned && item.transform.IsChildOf(point.transform) &&
                item.gameObject.activeSelf), Is.EqualTo(1), "One item per point.");
            var generation = point.Current.SalvageId;
            var chosen = point.Current.Definition.id;
            int seed = point.ToSaveData().seed;
            Assert.That(seed, Is.Not.Zero);
            InScene<SaveManager>().Single().SaveOnExit();
            yield return Load();
            point = InScene<SalvageSpawnPoint>().Single(spawn => spawn.PointId == point.PointId);
            Assert.That(point.Current.SalvageId, Is.EqualTo(generation));
            Assert.That(point.Current.Definition.id, Is.EqualTo(chosen));
            Assert.That(point.ToSaveData().seed, Is.EqualTo(seed));
        }

        // --- V02: exploration sites stay swimmable -----------------------------------------------------------

        // A diver-sized capsule (r 0.4, 1.8 m) is swept along each route chain (every waypoint and every segment
        // between consecutive waypoints). Ruin points are (x, height above the seabed, z) around (-80, 60).
        [UnityTest]
        public IEnumerator RuinRouteFromGateToTabletAndSideChambersIsSwimmable()
        {
            yield return Load();
            Func<Vector3, Vector3> ruin = local =>
            {
                Terrain terrain = Terrain.activeTerrain;
                var p = new Vector3(-80f + local.x, 0f, 60f + local.z);
                p.y = terrain.SampleHeight(p) + terrain.transform.position.y + local.y;
                return p;
            };
            AssertRoute("ruin", ruin, ("approach", new Vector3(0f, 2.5f, -34f)), ("gate", new Vector3(0f, 3.4f, -22f)),
                ("over the inner steps", new Vector3(0f, 3.4f, -15f)), ("avenue", new Vector3(0f, 1.6f, -12f)), ("sanctum door", new Vector3(0f, 1.6f, -7.5f)),
                ("above tablet", new Vector3(0f, 1.8f, -1.2f)));
            AssertRoute("ruin", ruin, ("west opening", new Vector3(-7.6f, 1.3f, 0f)), ("west passage", new Vector3(-11f, 1.3f, 0f)),
                ("west chamber", new Vector3(-17f, 1.3f, 0f)));
            AssertRoute("ruin", ruin, ("east opening", new Vector3(7.6f, 1.3f, 0f)), ("east passage", new Vector3(11f, 1.3f, 0f)),
                ("east chamber", new Vector3(17f, 1.3f, 0f)));
            AssertRoute("ruin", ruin, ("north exit over the fallen wall", new Vector3(0f, 4.2f, 7.5f)), ("north outside, past the glyph slab", new Vector3(3.5f, 4.2f, 14f)));
            Assert.That(InScene<BuriedSalvage>().Any(dig => dig.BuriedId == "buried.ruin.tablet"), Is.True);
        }

        // Wreck routes in each hull's own frame (the hull transform carries yaw, the 8° list and the scale); balloon
        // loads need their whole footprint free all the way up.
        [UnityTest]
        public IEnumerator WreckSectionsAreSwimmableAndBalloonLoadsHaveOpenWater()
        {
            yield return Load();
            Transform merchant = GameObject.Find("Eski ticaret gemisi").transform.Find("Hull");
            Transform vessel = GameObject.Find("Kayıp araştırma gemisi").transform.Find("Hull");
            Func<Vector3, Vector3> m = merchant.TransformPoint, v = vessel.TransformPoint;
            AssertRoute("merchant", m, ("breach outside", new Vector3(4.6f, 2.6f, 2.03f)), ("hold", new Vector3(0.15f, 2.6f, 2.03f)));
            AssertRoute("merchant", m, ("hold rear", new Vector3(0f, 2.79f, 3.8f)), ("lower deck", new Vector3(0f, 3.0f, 5.5f)));
            AssertRoute("merchant", m, ("bow passage", new Vector3(-1.39f, 3.29f, 7.25f)), ("bow gap", new Vector3(-1.39f, 3.29f, 8.62f)),
                ("hidden corner", new Vector3(-1.15f, 3.29f, 9.34f)));
            AssertRoute("merchant", m, ("below hatch", new Vector3(-0.38f, 2.4f, -1.35f)), ("deck hatch", new Vector3(-0.38f, 4.77f, -1.35f)));
            AssertRoute("merchant", m, ("cabin door", new Vector3(0f, 4.77f, -5.75f)), ("captain's cabin", new Vector3(0f, 4.77f, -6.82f)));
            AssertRoute("vessel", v, ("aft door", new Vector3(0f, 6.745f, -3.35f)), ("lab", new Vector3(0f, 6.825f, -0.95f)));
            AssertRoute("vessel", v, ("starboard breach", new Vector3(3.12f, 2.875f, -5.875f)));
            string[] lifted = { "statue", "cannon" };
            foreach (string kind in lifted)
            {
                SalvageObject load = InScene<SalvageObject>().Single(item => item.SalvageId.StartsWith("salvage.wreck.") && item.SalvageId.Contains(kind));
                Bounds bounds = load.GetComponent<Collider>().bounds;
                bool roofed = Physics.BoxCastAll(new Vector3(bounds.center.x, bounds.max.y + 0.1f, bounds.center.z),
                        new Vector3(bounds.extents.x, 0.05f, bounds.extents.z), Vector3.up, Quaternion.identity, 25f, ~0,
                        QueryTriggerInteraction.Ignore)
                    .Any(hit => !hit.transform.IsChildOf(load.transform) && hit.collider.GetComponent<CharacterController>() == null);
                Assert.That(roofed, Is.False, $"{load.SalvageId} needs open water above its whole footprint for the balloon.");
            }
        }

        // A drop spot saved before V02 that is now inside new geometry falls back to the item's home position.
        [UnityTest]
        public IEnumerator RestoredDropSpotInsideNewGeometryFallsBackHome()
        {
            yield return Load();
            SalvageObject chest = World.FindObject("salvage.wreck.treasure_chest.01");
            Vector3 home = chest.HomePosition;
            Transform gate = InScene<MeshCollider>().First(collider => collider.name == "Ruin_Gate").transform;
            chest.RestorePosition(gate.TransformPoint(new Vector3(5.25f, 3f, 0f)));
            Assert.That(chest.transform.position, Is.EqualTo(home), "Inside a pylon: back home.");
            Vector3 open = home + Vector3.up * 3f;
            chest.RestorePosition(open);
            Assert.That(chest.transform.position, Is.EqualTo(open), "Open water keeps the saved spot.");
        }

        private static readonly Func<Collider, bool> Solid = hit => hit.GetComponent<CharacterController>() == null &&
            hit.GetComponentInParent<SalvageObject>() == null && hit.GetComponentInParent<CluePickup>() == null;

        private static void AssertRoute(string site, Func<Vector3, Vector3> toWorld, params (string name, Vector3 local)[] chain)
        {
            Vector3? previous = null;
            string previousName = null;
            foreach ((string name, Vector3 local) in chain)
            {
                Vector3 p = toWorld(local);
                bool blocked = Physics.OverlapCapsule(p + Vector3.down * 0.5f, p + Vector3.up * 0.5f, 0.4f, ~0,
                    QueryTriggerInteraction.Ignore).Any(Solid);
                Assert.That(blocked, Is.False, $"{site} {name} at {p} is blocked for a diver.");
                if (previous is Vector3 from)
                {
                    Vector3 delta = p - from;
                    bool cut = Physics.CapsuleCastAll(from + Vector3.down * 0.5f, from + Vector3.up * 0.5f, 0.4f, delta.normalized,
                        delta.magnitude, ~0, QueryTriggerInteraction.Ignore).Any(hit => Solid(hit.collider));
                    Assert.That(cut, Is.False, $"{site}: the way from {previousName} to {name} is blocked.");
                }
                previous = p;
                previousName = name;
            }
        }

        // --- V01: models must not change what players interact with -----------------------------------------

        [UnityTest]
        public IEnumerator EveryInteractableModelSitsInsideItsGameplayCollider()
        {
            yield return Load();
            // Buried finds are inactive until dug out (their bounds are empty); they share the same Visual() path.
            foreach (Behaviour target in InScene<Behaviour>().Where(item => item.gameObject.activeInHierarchy &&
                         (item is SalvageObject || item is CluePickup || item is BoatTerminal || item is LiftBalloonRack)))
            {
                Collider body = target.GetComponent<Collider>();
                Renderer model = target.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.GetComponent<TextMesh>() == null);
                Assert.That(model, Is.Not.Null, $"{target.name} has a visible model.");
                Assert.That(new[] { "Cube", "Sphere", "Cylinder", "Capsule" }, Does.Not.Contain(model.GetComponent<MeshFilter>().sharedMesh.name),
                    $"{target.name} still uses a placeholder primitive.");
                if (!body.enabled) continue; // already collected/hidden: a disabled collider has empty bounds
                Bounds expanded = body.bounds;
                expanded.Expand(0.1f);
                Assert.That(expanded.Contains(model.bounds.center), Is.True, $"{target.name}: collider and model drifted apart.");
            }
            Assert.That(player.GetComponent<Atlantis.Presentation.InteractionHighlight>(), Is.Not.Null);
            Assert.That(player.GetComponentInChildren<Atlantis.Presentation.DiverViewModel>(true), Is.Not.Null);
        }

        // --- P5: sonar, metal detector, wreck and the Atlantis clue chain ----------------------------------

        [UnityTest]
        public IEnumerator ExplorationContentIsHiddenUntilFoundAndWithinSafeDepth()
        {
            yield return Load();
            PointOfInterest[] points = InScene<PointOfInterest>().ToArray();
            Assert.That(points.Select(point => point.Definition.kind).Distinct().Count(), Is.EqualTo(4));
            Assert.That(points.Count(point => World.Expedition.Status(point.Id) != PoiStatus.Unknown), Is.EqualTo(1),
                "Only the camp loot field is on the map at the start.");
            Assert.That(points.All(point => point.transform.position.y > -30f), Is.True);
            PointOfInterest wreck = Point("poi.merchant_wreck");
            SalvageObject[] wreckLoot = wreck.GetComponentsInChildren<SalvageObject>(true);
            Assert.That(wreckLoot.Select(item => item.Definition.weightClass).Distinct().Count(), Is.EqualTo(4),
                "The wreck holds small, medium, heavy and massive salvage.");
            Assert.That(wreck.Clue.id, Is.EqualTo("clue.captains_log"));
            var physicalDigs = InScene<BuriedExcavationObject>().ToArray();
            Assert.That(physicalDigs.Count(dig => dig.Site == player.GetComponent<ExcavationTool>().HomeSite), Is.EqualTo(5));
            Assert.That(points.Where(point => point.Id.StartsWith("poi.operation_", StringComparison.Ordinal))
                .Select(point => point.Id), Is.EquivalentTo(new[]
                { "poi.operation_cannon", "poi.operation_statue", "poi.operation_wreck_cargo", "poi.operation_ancient_annex" }));
            Assert.That(InScene<BuriedSalvage>().Select(dig => dig.BuriedId),
                Is.EquivalentTo(new[] { "buried.ruin.tablet", "buried.ruin.ceramic" }));
            Assert.That(player.GetComponent<DiverInstruments>(), Is.Not.Null);
        }

        [UnityTest]
        public IEnumerator SonarFindsPointsByRangeAndTheUpgradeReachesFurther()
        {
            yield return Load();
            var sonar = player.GetComponent<DiverInstruments>();
            Teleport(InScene<RefillZone>().Single(zone => zone.IsCamp).RespawnPoint.position);
            yield return null;
            Assert.That(sonar.SonarRange, Is.EqualTo(40f));
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Success));
            Assert.That(sonar.Contacts.Select(point => point.Id), Does.Not.Contain("poi.merchant_wreck"), "81 m is out of range.");
            Assert.That(World.Expedition.Status("poi.merchant_wreck"), Is.EqualTo(PoiStatus.Unknown));
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Cooldown));

            World.Economy.Restore(new EconomySaveData
            {
                balance = 400, cargo = Array.Empty<CargoSaveData>(), upgrades = Array.Empty<UpgradeLevelSaveData>(),
                spawnPoints = Array.Empty<SpawnPointSaveData>()
            });
            yield return AtTerminal(Terminal(BoatTerminalKind.Shop));
            Assert.That(Terminal(BoatTerminalKind.Shop).Buy(inventory, inventory.Content.FindUpgrade(UpgradeStat.SonarRange)),
                Is.EqualTo(EconomyResult.Success));
            Assert.That(sonar.SonarRange, Is.EqualTo(100f));
            var reader = player.GetComponent<PlayerInputReader>();
            Assert.That(reader.TryOpenMenu(PlayerMenu.Inventory), Is.True);
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Unavailable), "No scans from inside a menu.");
            reader.CloseMenu(PlayerMenu.Inventory);

            Teleport(InScene<RefillZone>().Single(zone => zone.IsCamp).RespawnPoint.position);
            yield return Seconds(3.2f);
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Success));
            Assert.That(sonar.Contacts.Select(point => point.Id), Does.Contain("poi.merchant_wreck"));
            Assert.That(sonar.Contacts.Select(point => point.Id), Does.Not.Contain("poi.research_vessel"),
                "Clue-locked points stay hidden whatever the range.");
            Assert.That(World.Expedition.Status("poi.merchant_wreck"), Is.EqualTo(PoiStatus.Located));
            PointOfInterest wreck = Point("poi.merchant_wreck");
            Assert.That(sonar.Strength(wreck), Is.GreaterThan(0f).And.LessThan(0.3f));
            Teleport(wreck.transform.position + new Vector3(0f, 6f, -20f));
            yield return null;
            Assert.That(sonar.Strength(wreck), Is.GreaterThan(0.7f), "The signal grows stronger up close.");
            Assert.That(sonar.Bearing(wreck.transform.position), Does.Contain(" m"));
        }

        [UnityTest]
        public IEnumerator MetalDetectorPinpointsAndTheDigRevealsLootExactlyOnce()
        {
            yield return Load();
            var instruments = player.GetComponent<DiverInstruments>();
            const string id = "salvage.cache.old_coin";
            BuriedExcavationObject coin = PhysicalDig(id);
            Teleport(coin.DetectorPosition + new Vector3(5f, 2f, 0f));
            yield return null;
            Assert.That(instruments.DetectorTarget, Is.SameAs(coin));
            float far = instruments.DetectorStrength;
            Assert.That(far, Is.GreaterThan(0f));
            Assert.That(coin.Pinpointed, Is.False);

            FaceFromAbove(coin.DetectorPosition);
            yield return null;
            Assert.That(instruments.DetectorStrength, Is.GreaterThan(far), "The detector reacts more strongly up close.");
            Assert.That(coin.Pinpointed, Is.True);
            interactor.Interact();
            yield return null;
            Assert.That(World.Expedition.DigProgress(coin.LegacyBuriedId), Is.Zero);
            Assert.That(coin.IsExposed, Is.False);
            Teleport(coin.DetectorPosition + new Vector3(4f, 3f, 0f));
            var shovel = player.GetComponent<ExcavationTool>().ActiveTool;
            Bounds footprint = coin.GetComponent<Collider>().bounds;
            for (int i = 0; i < 150 && !coin.IsExposed; i++)
            {
                // Overlap the starter shovel's scoops across the pickup collider for a clear path above it.
                Vector3 offset = new((i % 2 == 0 ? -0.5f : 0.5f) * footprint.extents.x, 0f,
                    (i % 4 < 2 ? -0.5f : 0.5f) * footprint.extents.z);
                DigWithBoatDeposit(coin.Site, footprint.center + offset, shovel);
                coin.Site.RebuildAll();
            }
            Assert.That(coin.IsExposed, Is.True);

            FaceFromAbove(coin.GetComponent<Collider>().bounds.center);
            yield return null;
            interactor.Interact();
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(PhysicalDig(id).gameObject.activeSelf, Is.False);
            Assert.That(World.Authority.Get(id).IsGone, Is.True, "Dug loot is not restored after pickup.");
            Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
        }

        [UnityTest]
        public IEnumerator ChestStraddlingCutAndTransitionSettlesOnItsFootprintAndReloadsAboveIt()
        {
            yield return Load();
            const string id = "salvage.treasure_chest.01";
            var chest = Item(id);
            var body = chest.GetComponent<Collider>();
            var ground = InScene<Seabed>().Single();
            var tool = player.GetComponent<ExcavationTool>();
            Vector3 center = new(-92f + Mathf.Min(0.30f, body.bounds.extents.x * 0.65f), 0f, -42f);
            const float centreCut = 0.18f;
            int ticks = Mathf.CeilToInt(centreCut / tool.Vacuum.ArcadeBrush(0f, 0f).Depth);
            for (int i = 0; i < ticks; i++)
                DigWithBoatDeposit(tool.HomeSite, center, tool.Vacuum);
            tool.HomeSite.RebuildAll();
            Assert.That(ground.TryGetSeabedHeight(center, out float cutY), Is.True);
            Vector3 stripPoint = center - Vector3.right * (body.bounds.extents.x * 0.95f);
            Assert.That(stripPoint.x, Is.LessThan(-92f));
            Assert.That(ground.TryGetSeabedHeight(stripPoint, out float stripY), Is.True);
            Assert.That(stripY, Is.GreaterThan(cutY + 0.12f));

            Vector3 offset = chest.transform.position - body.bounds.center;
            center.y = stripY + 1f;
            chest.RestorePosition(center + offset);
            yield return Seconds(2f);
            Assert.That(body.bounds.min.y, Is.GreaterThanOrEqualTo(stripY - 0.03f));
            float supportedBottom = body.bounds.min.y;

            var saves = InScene<SaveManager>().Single();
            saves.SaveOnExit();
            string path = Path.Combine(saveRoot, saves.WorldId, SaveFileStore.MainFile);
            SaveData snapshot = SaveData.ParseJson(File.ReadAllText(path));
            SalvagePositionSaveData saved = snapshot.salvagePositions.Single(item => item.id == id);
            saved.y -= supportedBottom - cutY; // A legacy centre-ray settlement penetrated the strip.
            File.WriteAllText(path, JsonUtility.ToJson(snapshot));
            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Item(id).GetComponent<Collider>().bounds.min.y, Is.EqualTo(supportedBottom).Within(0.04f));
        }

        [UnityTest]
        public IEnumerator LegacyCacheWorkSurvivesMigrationAndRecoveredLootStaysGone()
        {
            yield return Load();
            const string ringId = "salvage.cache.ancient_ring", coinId = "salvage.cache.old_coin";
            const string chestId = "salvage.cache.small_chest", ceramicId = "salvage.cache.ceramic";
            const string soldId = "salvage.treasure_chest.02";
            var chestDrop = new Vector3(-86f, 0f, -41f);
            Assert.That(InScene<Seabed>().Single().TryGetSeabedHeight(chestDrop, out float dropGround), Is.True);
            chestDrop.y = dropGround + 0.3f;
            float originalTop = PhysicalDig(ringId).GetComponent<Collider>().bounds.max.y;
            var saves = InScene<SaveManager>().Single();
            saves.SaveOnExit();
            string directory = Path.Combine(saveRoot, saves.WorldId);
            string path = Path.Combine(directory, SaveFileStore.MainFile);
            SaveData old = SaveData.ParseJson(File.ReadAllText(path));
            old.schemaVersion = 3;
            old.excavationRegions = null;
            old.playerStates[0].sediment = null;
            const long balance = 175;
            old.economy.balance = balance;
            var diver = old.playerStates.Single();
            diver.equipment = new[] { "item.saddle" };
            diver.bag = new[] { new ItemAmount("item.gold_coin", 1) };
            var manta = old.creatureStates.Single(item => item.creatureId == "creature.manta.traversal");
            manta.ownerId = diver.stablePlayerId;
            manta.equipped = new[] { "item.saddle" };
            old.exploration.signals = new[] { "signal.lagoon_wreck" };
            old.exploration.locations = new[] { "location.crystal_cave" };
            old.exploration.journalEntries = new[] { "journal.crystal_cave" };
            old.expedition.pois = old.expedition.pois.Where(item => item.poiId != "poi.buried_cache")
                .Append(new PoiSaveData { poiId = "poi.buried_cache", status = (int)PoiStatus.Discovered }).ToArray();
            old.expedition.digs = new[]
            {
                new DigSaveData { buriedId = "buried.cache.ancient_ring", progress = 1 },
                new DigSaveData { buriedId = "buried.cache.old_coin", progress = 2 },
                new DigSaveData { buriedId = "buried.cache.small_chest", progress = 6 },
                new DigSaveData { buriedId = "buried.cache.ceramic", progress = 4 },
            };
            old.recoveredSalvage = new[] { coinId, soldId }; // inventory pickup and a sold load
            old.salvagePositions = new[]
            {
                new SalvagePositionSaveData { id = chestId, x = chestDrop.x, y = chestDrop.y, z = chestDrop.z }
            };
            Assert.That(old.economy.cargo, Is.Empty);
            string legacyJson = Regex.Replace(JsonUtility.ToJson(old), "\"sediment\":(?:null|\\{[^{}]*\\}),", "");
            legacyJson = Regex.Replace(legacyJson,
                ",\"(?:excavationRegions|sediment|removedGrams|sampleSpacingMm)\":(?:null|\\[\\]|\\{[^{}]*\\}|0)", "");
            Assert.That(legacyJson, Does.Not.Contain("\"sediment\"").And.Not.Contain("\"excavationRegions\""));
            File.WriteAllText(path, legacyJson);

            yield return Load();
            saves = InScene<SaveManager>().Single();
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            var ring = PhysicalDig(ringId);
            Assert.That(World.Expedition.DigProgress(ring.LegacyBuriedId), Is.EqualTo(1));
            Assert.That(ring.GetComponent<Collider>().bounds.max.y - originalTop,
                Is.EqualTo(ring.Site.Profile.LootDepth(ExcavationLoot.Ring) / 3f).Within(0.002f));
            Assert.That(ring.IsExposed, Is.False);
            Assert.That(PhysicalDig(ceramicId).IsExposed, Is.True);
            foreach (string id in old.recoveredSalvage)
            {
                Assert.That(Item(id).gameObject.activeSelf, Is.False);
                Assert.That(World.Authority.Get(id).IsGone, Is.True);
            }
            Assert.That(ring.Site.Stock.Grams, Is.Zero);
            yield return Seconds(0.4f);
            AssertLegacyProgress();
            Vector3 migratedChestPosition = Item(chestId).transform.position;
            saves.SaveOnExit();
            Assert.That(File.ReadAllText(Path.Combine(directory, SaveFileStore.OlderSchemaFile(3))), Is.EqualTo(legacyJson));

            yield return Load();
            Assert.That(World.Expedition.DigProgress("buried.cache.ancient_ring"), Is.EqualTo(1));
            Assert.That(PhysicalDig(ceramicId).IsExposed, Is.True);
            Assert.That(PhysicalDig(coinId).gameObject.activeSelf, Is.False);
            Assert.That(Item(soldId).gameObject.activeSelf, Is.False);
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            AssertLegacyProgress();
            Assert.That(Vector3.Distance(Item(chestId).transform.position, migratedChestPosition), Is.LessThan(0.05f));

            void AssertLegacyProgress()
            {
                Assert.That(World.Economy.Balance, Is.EqualTo(balance));
                Assert.That(World.Economy.Cargo, Is.Empty);
                Assert.That(inventory.State.Equipment, Does.Contain("item.saddle"));
                Assert.That(inventory.State.Bag.Count("item.gold_coin"), Is.EqualTo(1));
                var bonded = InScene<MantaCreature>().Single().State;
                Assert.That(bonded.IsBonded, Is.True);
                Assert.That(bonded.Equipped, Does.Contain("item.saddle"));
                var discovery = inventory.GetComponent<PlayerExploration>().Discovery;
                Assert.That(discovery.Signals, Does.Contain("signal.lagoon_wreck"));
                Assert.That(discovery.Locations, Does.Contain("location.crystal_cave"));
                Assert.That(discovery.JournalEntries, Does.Contain("journal.crystal_cave"));
                Assert.That(World.Expedition.Status("poi.buried_cache"), Is.EqualTo(PoiStatus.Discovered));
                Assert.That(World.Authority.TryCollect(carrier.PlayerId, coinId), Is.Not.EqualTo(SalvageResult.Success));
                Assert.That(World.Authority.TryDeliver(soldId), Is.False);
                var movedChest = PhysicalDig(chestId);
                Assert.That(movedChest.IsExposed && movedChest.gameObject.activeSelf, Is.True);
                Assert.That(World.Expedition.DigProgress(movedChest.LegacyBuriedId), Is.EqualTo(6));
                Assert.That(World.Authority.Get(chestId).Status, Is.EqualTo(SalvageStatus.InWorld));
                Vector3 placed = movedChest.transform.position;
                Assert.That(new Vector2(placed.x, placed.z), Is.EqualTo(new Vector2(chestDrop.x, chestDrop.z)));
                Assert.That(placed.y, Is.EqualTo(dropGround).Within(0.15f));
            }
        }

        [UnityTest]
        public IEnumerator CaptainsLogStartsAThreeClueChainThatCountsOnceAndSurvivesDeath()
        {
            yield return Load();
            PointOfInterest wreck = Point("poi.merchant_wreck");
            Teleport(wreck.transform.position + Vector3.up * 4f);
            yield return Seconds(0.5f);
            Assert.That(World.Expedition.Status(wreck.Id), Is.EqualTo(PoiStatus.Discovered));
            Assert.That(World.Expedition.Status("poi.research_vessel"), Is.EqualTo(PoiStatus.Unknown));

            CluePickup research = Clue("clue.research_record");
            Assert.That(research.IsAvailable(out _), Is.False, "The record needs the captain's log first.");
            CluePickup log = Clue("clue.captains_log");
            yield return FaceCollider(log.GetComponent<Collider>(), Hull("poi.merchant_wreck").forward);
            Assert.That(interactor.CurrentPrompt, Is.EqualTo("İncele: Kaptanın günlüğü"));
            interactor.Interact();
            yield return null;
            Assert.That(World.Expedition.HasClue("clue.captains_log"), Is.True);
            Assert.That(World.LastClue.id, Is.EqualTo("clue.captains_log"));
            Assert.That(World.Expedition.Status("poi.research_vessel"), Is.EqualTo(PoiStatus.Located), "The log reveals the vessel.");
            yield return null;
            Assert.That(log.GetComponent<Collider>().enabled, Is.False, "A found clue cannot be read again.");
            Assert.That(World.Expedition.TryFindClue("clue.captains_log"), Is.EqualTo(ExpeditionResult.AlreadyDone));
            Assert.That(World.Economy.Cargo, Is.Empty, "Story clues never become cargo.");

            PlayerVitals vitals = player.GetComponent<PlayerVitals>();
            ((Action)typeof(PlayerVitals).GetField("Died", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(vitals)).Invoke();
            yield return null;
            Assert.That(World.Expedition.HasClue("clue.captains_log"), Is.True, "Death never loses a clue.");

            yield return FaceCollider(research.GetComponent<Collider>(), Hull("poi.research_vessel").right);
            interactor.Interact();
            yield return null;
            Assert.That(World.Expedition.Status("poi.ancient_ruin"), Is.EqualTo(PoiStatus.Located));

            BuriedSalvage tabletDig = Buried("buried.ruin.tablet");
            yield return FaceCollider(tabletDig.GetComponent<Collider>());
            for (int i = 0; i < tabletDig.RequiredWork; i++)
            {
                interactor.Interact();
                yield return null;
            }
            Assert.That(tabletDig.Excavated, Is.True);
            CluePickup tablet = Clue("clue.ancient_tablet");
            yield return null;
            yield return FaceCollider(tablet.GetComponent<Collider>());
            interactor.Interact();
            yield return null;
            Assert.That(World.Expedition.FoundClues,
                Is.EqualTo(new[] { "clue.captains_log", "clue.research_record", "clue.ancient_tablet" }));
        }

        [UnityTest]
        public IEnumerator ExpeditionProgressAndDroppedSalvageSurviveReload()
        {
            yield return Load();
            CluePickup log = Clue("clue.captains_log");
            yield return FaceCollider(log.GetComponent<Collider>(), Hull("poi.merchant_wreck").forward);
            interactor.Interact();
            yield return null;
            var chestDig = PhysicalDig("salvage.cache.small_chest");
            Vector3 digPoint = chestDig.DetectorPosition;
            Assert.That(chestDig.Site.Dig(digPoint, player.GetComponent<ExcavationTool>().Shovel).Result,
                Is.EqualTo(DigResult.Dug));
            Assert.That(chestDig.Site.TryGroundHeight(digPoint, out float dugY), Is.True);

            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return Face(chest);
            interactor.Interact();
            yield return null;
            Teleport(player.transform.position + new Vector3(6f, 1f, 0f));
            yield return Seconds(1.5f);
            interactor.Interact();
            yield return Seconds(4f);
            Vector3 dropped = chest.transform.position;
            Assert.That(Vector3.Distance(dropped, chest.HomePosition), Is.GreaterThan(3f));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(World.Expedition.HasClue("clue.captains_log"), Is.True);
            Assert.That(World.Expedition.Status("poi.research_vessel"), Is.EqualTo(PoiStatus.Located));
            Assert.That(PhysicalDig("salvage.cache.small_chest").Site.TryGroundHeight(digPoint, out float restoredY), Is.True);
            Assert.That(restoredY, Is.EqualTo(dugY));
            yield return Seconds(2f);
            Assert.That(Vector3.Distance(Item("salvage.treasure_chest.01").transform.position, dropped), Is.LessThan(1f),
                "A dropped load stays where it was left.");
        }

        [UnityTest]
        public IEnumerator SaveWithoutExpeditionDataLoadsWithTheStartingMap()
        {
            yield return Load();
            CluePickup log = Clue("clue.captains_log");
            yield return FaceCollider(log.GetComponent<Collider>(), Hull("poi.merchant_wreck").forward);
            interactor.Interact();
            yield return null;
            InScene<SaveManager>().Single().SaveOnExit();
            string path = Path.Combine(saveRoot, "world.prototype_coral_gardens", "world.json");
            string json = WithoutMember(File.ReadAllText(path), "expedition");
            json = System.Text.RegularExpressions.Regex.Replace(json, ",\"salvagePositions\":\\[[^\\]]*\\]", "");
            File.WriteAllText(path, json);
            File.Delete(path + ".bak");

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(World.Expedition.FoundClues, Is.Empty);
            Assert.That(World.Expedition.Status("poi.coral_loot_field"), Is.Not.EqualTo(PoiStatus.Unknown),
                "The camp loot field is known from the start (and discovered as soon as the diver spawns next to it).");
            Assert.That(World.Expedition.Status("poi.research_vessel"), Is.EqualTo(PoiStatus.Unknown));
        }

        private Transform Hull(string id) => Point(id).transform.Find("Hull");

        // --- P6: sonar key rule, stale contacts, balloon saves and the full new-player loop -------------------

        [UnityTest]
        public IEnumerator SonarKeyGoesToANearbyCompanionOtherwiseTheHandSonar()
        {
            yield return Load();
            var sonar = player.GetComponent<DiverInstruments>();
            var reader = player.GetComponent<PlayerInputReader>();
            var pressed = (Action)typeof(PlayerInputReader).GetField("SonarPressed", BindingFlags.NonPublic | BindingFlags.Instance)
                .GetValue(reader);
            sonar.CompanionSonar = () => true;
            pressed.Invoke();
            Assert.That(sonar.LastScanTime, Is.EqualTo(float.NegativeInfinity), "The companion's sonar takes the key.");
            sonar.CompanionSonar = () => false;
            pressed.Invoke();
            Assert.That(sonar.LastScanTime, Is.GreaterThan(float.NegativeInfinity), "Without it the hand sonar scans.");
            sonar.CompanionSonar = null;
        }

        [UnityTest]
        public IEnumerator ContactsGiveLiveBearingOnlyInsideSonarRange()
        {
            yield return Load();
            var sonar = player.GetComponent<DiverInstruments>();
            PointOfInterest wreck = Point("poi.merchant_wreck");
            Teleport(wreck.transform.position + new Vector3(-30f, 6f, 0f));
            yield return null;
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Success));
            Assert.That(sonar.Contacts, Does.Contain(wreck));
            Assert.That(sonar.InRange(wreck), Is.True);
            Teleport(wreck.transform.position + new Vector3(-70f, 6f, 0f));
            yield return null;
            Assert.That(sonar.InRange(wreck), Is.False, "Out of range the contact only keeps its map pin.");
        }

        [UnityTest]
        public IEnumerator BalloonLoadsKeepRisingOrFloatingAcrossReloadAndHeldLoadsAreDropped()
        {
            yield return Load();
            SalvageObject statue = Item(MerchantStatueId);
            yield return FaceCollider(statue.GetComponent<Collider>(), Hull("poi.merchant_wreck").right);
            carrier.GiveBalloon(500f);
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(statue.SalvageId).Status, Is.EqualTo(SalvageStatus.Lifting));
            SalvageObject chest = Item("salvage.treasure_chest.01");
            yield return Face(chest);
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(chest.SalvageId).Status, Is.EqualTo(SalvageStatus.Carried));
            Vector3 heldAt = chest.transform.position;
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            SalvageRecord lifting = World.Authority.Get(MerchantStatueId);
            Assert.That(lifting.Status, Is.EqualTo(SalvageStatus.Lifting), "A rising load keeps its balloon.");
            Assert.That(lifting.BalloonCapacityKg, Is.EqualTo(500f));
            Assert.That(World.Authority.Get(chest.SalvageId).Status, Is.EqualTo(SalvageStatus.InWorld),
                "A load in a diver's hands is dropped on reload.");
            Assert.That(Vector3.Distance(Item(chest.SalvageId).transform.position, heldAt), Is.LessThan(1f));
            for (int frame = 0; frame < 30 * 30 && lifting.Status == SalvageStatus.Lifting; frame++)
                yield return null;
            Assert.That(lifting.Status, Is.EqualTo(SalvageStatus.Surfaced));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            SalvageObject floating = Item(MerchantStatueId);
            Assert.That(World.Authority.Get(floating.SalvageId).Status, Is.EqualTo(SalvageStatus.Surfaced),
                "A surfaced load stays at the surface instead of sinking.");
            yield return Seconds(1f);
            Assert.That(floating.transform.position.y, Is.EqualTo(floating.SurfaceRestY).Within(0.1f));
        }

        [UnityTest]
        public IEnumerator CannonNeedsExcavationThenFreeBalloonLiftsTowsAndSellsOnce()
        {
            yield return Load();
            const float cannonAimDistance = 2.55f;
            SalvageObject cannon = Item(CannonId);
            var buried = cannon.GetComponent<BuriedExcavationObject>();
            Assert.That(cannon.NeedsExcavation, Is.True);
            Transform sandBanks = cannon.transform.Find("Burial sand banks");
            Transform readySocket = cannon.GetComponentsInChildren<Transform>(true)
                .Single(child => child.name == "Gear_LiftSocketReady");
            Assert.That(sandBanks.gameObject.activeSelf, Is.True);
            Assert.That(readySocket.gameObject.activeSelf, Is.False);
            yield return AtTerminal(InScene<LiftBalloonRack>().Single());
            yield return PressInteract();
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f));

            yield return Face(cannon, cannonAimDistance);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Önce kazarak çıkar"));
            var sonar = player.GetComponent<DiverInstruments>();
            Assert.That(sonar.Scan(), Is.EqualTo(SonarScanResult.Success));
            Assert.That(sonar.Contacts, Does.Contain(cannon.GetComponentInParent<PointOfInterest>()));
            yield return PressInteract();
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f));
            Assert.That(World.Authority.Get(CannonId).Attachments, Is.Empty);

            operationMouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, operationMouse };
            Bounds cannonBounds = cannon.GetComponent<Collider>().bounds;
            Vector3 sand = new(cannonBounds.min.x - 0.24f, cannonBounds.min.y, cannonBounds.center.z);
            Assert.That(buried.Site.TryGroundHeight(sand, out float sandY), Is.True);
            sand.y = sandY;
            FaceFromAbove(sand);
            yield return null;
            long before = buried.Site.State.LastCommandId;
            InputSystem.QueueStateEvent(operationMouse, new MouseState().WithButton(MouseButton.Left));
            yield return null;
            InputSystem.QueueStateEvent(operationMouse, new MouseState());
            yield return Seconds(0.8f);
            Assert.That(buried.Site.State.LastCommandId, Is.GreaterThan(before), "A real shovel click digs the operation patch.");
            Teleport(cannon.transform.position + Vector3.left * 4f + Vector3.up * 2f);
            yield return null;
            DigOperation(cannon, radius: 1.85f);

            yield return Face(cannon, cannonAimDistance);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Balon bağla").And.Contain("0/1"));
            Assert.That(sandBanks.gameObject.activeSelf, Is.False);
            Assert.That(readySocket.gameObject.activeSelf, Is.True);
            yield return PressInteract();
            Assert.That(readySocket.gameObject.activeSelf, Is.False);
            SalvageRecord record = World.Authority.Get(CannonId);
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(record.Attachments["top"], Is.EqualTo(150f));
            Assert.That(World.Authority.TryBeginTow(carrier.PlayerId, CannonId), Is.False);
            for (int frame = 0; frame < 900 && record.Status == SalvageStatus.Lifting; frame++)
                yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Surfaced));
            Assert.That(cannon.transform.position.x, Is.EqualTo(cannon.HomePosition.x).Within(0.1f), "Normal ascent needs no rescue.");

            yield return Face(cannon, cannonAimDistance);
            yield return PressInteract();
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried));
            Teleport(SalvageZoneCenter() + Vector3.left * 1.5f);
            for (int frame = 0; frame < 450 && !record.IsGone; frame++)
                yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Delivered));
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(World.Economy.Cargo.Single().Value, Is.EqualTo(500));
            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            yield return AtTerminal(sales);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(500));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(World.Authority.Get(CannonId).IsGone, Is.True);
            Assert.That(Item(CannonId).gameObject.activeSelf, Is.False);
            Assert.That(World.Economy.Cargo, Is.Empty);
            Assert.That(World.Economy.Balance, Is.EqualTo(500));
        }

        [UnityTest]
        public IEnumerator StatueKeepsFirstSocketAcrossReloadRejectsTwoFreeBalloonsAndRescuesTheLift()
        {
            yield return Load();
            SalvageObject statue = Item(StarterStatueId);
            DigOperation(statue);
            carrier.GiveBalloon(150f);
            yield return Face(statue);
            yield return PressInteract();
            Assert.That(World.Authority.Get(StarterStatueId).Status, Is.EqualTo(SalvageStatus.InWorld));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            statue = Item(StarterStatueId);
            SalvageRecord record = World.Authority.Get(StarterStatueId);
            Assert.That(statue.NeedsExcavation, Is.False);
            Assert.That(record.Attachments.Count, Is.EqualTo(1));
            Assert.That(record.EffectiveLoadKg, Is.EqualTo(400f));
            carrier.GiveBalloon(150f);
            yield return Face(statue);
            Assert.That(interactor.CurrentPrompt, Does.Contain("Bağlantı 1/2 · 150/400 kg · gereken 400 kg"));
            yield return PressInteract();
            Assert.That(inventory.LastMessage, Is.EqualTo("Kapasite yetersiz: 300/400 kg"));
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f));
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.InWorld));

            carrier.GiveBalloon(500f);
            yield return PressInteract();
            Assert.That(carrier.BalloonCapacityKg, Is.Zero);
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(record.BalloonCapacityKg, Is.EqualTo(650f));
            statue.transform.position += Vector3.right * 200f;
            yield return null;
            yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Surfaced));
            Assert.That(record.Attachments.Count, Is.EqualTo(2));
            Assert.That(statue.transform.position.x, Is.EqualTo(statue.HomePosition.x - 3f).Within(0.05f));
            yield return Face(statue);
            yield return PressInteract();
            Assert.That(carrier.Held, Is.SameAs(statue), "The rescue point is reachable and the load is towable.");
            Teleport(SalvageZoneCenter() + Vector3.left * 1.5f);
            for (int frame = 0; frame < 450 && !record.IsGone; frame++)
                yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Delivered));
            Assert.That(World.Economy.Cargo.Single().Value, Is.EqualTo(1100));
        }

        [UnityTest]
        public IEnumerator WreckCargoHasSeparateCutsAndBellKeepsPartialLiftBeforeOneSale()
        {
            yield return Load();
            carrier.GiveBalloon(150f);
            string[] cargoIds = { ShipPartId, CargoCrateId, CargoBellId };
            foreach (string id in cargoIds)
            {
                var load = Item(id);
                Assert.That(load.NeedsExcavation, Is.True, id);
                Assert.That(carrier.TryAttachBalloon(load), Is.EqualTo(SalvageResult.Unavailable), id);
                Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(150f), id);
            }
            SalvageObject bell = Item(CargoBellId);
            Assert.That(Point("poi.operation_wreck_cargo").GetComponentsInChildren<SalvageObject>()
                .Select(item => item.SalvageId), Is.EquivalentTo(cargoIds));
            DigOperation(bell);
            Assert.That(Item(ShipPartId).NeedsExcavation && Item(CargoCrateId).NeedsExcavation, Is.True);
            yield return Face(bell);
            Assert.That(interactor.CurrentPrompt, Does.StartWith("Balon bağla"));
            yield return PressInteract();
            Assert.That(World.Authority.Get(CargoBellId).Status, Is.EqualTo(SalvageStatus.InWorld));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            bell = Item(CargoBellId);
            SalvageRecord record = World.Authority.Get(CargoBellId);
            Assert.That(bell.NeedsExcavation, Is.False);
            Assert.That(record.Attachments["front"], Is.EqualTo(150f));
            Assert.That(record.EffectiveLoadKg, Is.EqualTo(800f));
            carrier.GiveBalloon(500f);
            yield return Face(bell);
            yield return PressInteract();
            Assert.That(inventory.LastMessage, Is.EqualTo("Kapasite yetersiz: 650/800 kg"));
            Assert.That(carrier.BalloonCapacityKg, Is.EqualTo(500f));
            Assert.That(record.Attachments.Count, Is.EqualTo(1));

            carrier.GiveBalloon(1000f);
            yield return PressInteract();
            Assert.That(carrier.BalloonCapacityKg, Is.Zero);
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(record.BalloonCapacityKg, Is.EqualTo(1150f));
            for (int frame = 0; frame < 900 && record.Status == SalvageStatus.Lifting; frame++)
                yield return null;
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Surfaced));
            Assert.That(bell.transform.position.x, Is.EqualTo(bell.HomePosition.x).Within(0.1f));
            yield return Face(bell);
            yield return PressInteract();
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Carried));
            yield return MoveHeldLoadToBoat(bell);
            Assert.That(World.Economy.Cargo.Single().Value, Is.EqualTo(1600));
            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            yield return AtTerminal(sales);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(1600));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(World.Authority.Get(CargoBellId).IsGone, Is.True);
            Assert.That(Item(CargoBellId).gameObject.activeSelf, Is.False);
            Assert.That(World.Economy.Cargo, Is.Empty);
            Assert.That(World.Economy.Balance, Is.EqualTo(1600));
            Assert.That(Item(ShipPartId).NeedsExcavation && Item(CargoCrateId).NeedsExcavation, Is.True);
        }

        [UnityTest]
        public IEnumerator AnnexOpensWithShovelAimedAtPlugAndRelicsSellOnceAcrossReloads()
        {
            const string entranceId = "entrance.ruin.ancient_annex";
            yield return Load();
            var entrance = InScene<ExcavatedEntrance>().Single();
            Assert.That(entrance.Id, Is.EqualTo(entranceId));
            Assert.That(entrance.Opened, Is.False);
            Assert.That(entrance.GetPrompt(inventory), Does.StartWith("Girişi kazarak aç"));
            Vector3 door = entrance.transform.position;
            Vector3 outside = door + new Vector3(0f, 1.14f, -1.35f);
            Assert.That(Physics.Raycast(outside, Vector3.forward, out RaycastHit closedHit, 2.5f), Is.True);
            Assert.That(closedHit.collider.GetComponentInParent<ExcavatedEntrance>(), Is.SameAs(entrance));
            Assert.That(carrier.TryGrab(Item(AnnexMaskId)), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(carrier.TryGrab(Item(AnnexIdolId)), Is.EqualTo(SalvageResult.Unavailable));

            var site = entrance.Site;
            var tool = player.GetComponent<ExcavationTool>();
            Assert.That(tool.ActiveTool, Is.SameAs(tool.Shovel));
            operationMouse = inputSettings.AddDevice<Mouse>();
            actions.devices = new InputDevice[] { keyboard, operationMouse };
            float step = site.State.Grid.Spacing;
            int left = Mathf.CeilToInt(site.ToLocal(entrance.Footprint.min).x / step);
            int right = Mathf.FloorToInt(site.ToLocal(entrance.Footprint.max).x / step);
            AimAtColumn(left);
            yield return null;
            long before = site.State.LastCommandId;
            InputSystem.QueueStateEvent(operationMouse, new MouseState().WithButton(MouseButton.Left));
            for (int frame = 0; frame < 45 && site.State.LastCommandId == before; frame++)
                yield return null;
            InputSystem.QueueStateEvent(operationMouse, new MouseState());
            yield return null;
            Assert.That(site.State.LastCommandId, Is.GreaterThan(before), "The first cut comes from the normal shovel input.");
            Assert.That(entrance.Opened, Is.False, "One shovel stroke does not clear the doorway.");

            var boat = InScene<BoatSedimentProcessor>().Single();
            for (int column = left; column <= right && !entrance.Opened; column++)
            {
                AimAtColumn(column);
                yield return null;
                InputSystem.QueueStateEvent(operationMouse, new MouseState().WithButton(MouseButton.Left));
                int quietFrames = 0;
                for (int frame = 0; frame < 900 && !entrance.Opened && quietFrames < 3; frame++)
                {
                    if (tool.Target == ExcavationTarget.Full)
                        Assert.That(boat.Deposit(inventory), Is.Positive);
                    quietFrames = tool.Target is ExcavationTarget.Diggable or ExcavationTarget.Full ? 0 : quietFrames + 1;
                    yield return null;
                }
                InputSystem.QueueStateEvent(operationMouse, new MouseState());
                yield return null;
            }
            Assert.That(entrance.Opened, Is.True);
            Physics.SyncTransforms();
            AssertRoute("ancient annex", point => door + point,
                ("approach", new Vector3(0f, 1.55f, -1.35f)),
                ("threshold", new Vector3(0f, 1.14f, 0f)),
                ("room", new Vector3(0f, 1.14f, 2.45f)));
            var saves = InScene<SaveManager>().Single();
            saves.SaveOnExit();
            string path = Path.Combine(saveRoot, saves.WorldId, SaveFileStore.MainFile);
            var saved = SaveData.ParseJson(File.ReadAllText(path));
            Assert.That(saved.excavationRegions.Single(region => region.regionId == site.RegionId).exposed, Does.Contain(entranceId));

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(InScene<ExcavatedEntrance>().Single().Opened, Is.True);
            foreach (string id in new[] { AnnexMaskId, AnnexIdolId })
            {
                var relic = Item(id);
                Assert.That(relic.GetComponent<Collider>().bounds.min.y,
                    Is.EqualTo(door.y + 0.88f).Within(0.04f), "The relic stays on the interior shelf.");
                yield return FaceCollider(relic.GetComponent<Collider>(), Vector3.back);
                Assert.That(interactor.Current, Is.SameAs(relic), id);
                yield return PressInteract();
                Assert.That(carrier.Held, Is.SameAs(relic), id);
                yield return MoveHeldLoadToBoat(relic);
            }
            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            yield return AtTerminal(sales);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(700));
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(InScene<ExcavatedEntrance>().Single().Opened, Is.True);
            Assert.That(World.Authority.Get(AnnexMaskId).IsGone && World.Authority.Get(AnnexIdolId).IsGone, Is.True);
            Assert.That(Item(AnnexMaskId).gameObject.activeSelf || Item(AnnexIdolId).gameObject.activeSelf, Is.False);
            Assert.That(World.Economy.Balance, Is.EqualTo(700));
            Assert.That(World.Economy.Cargo, Is.Empty);

            void AimAtColumn(int column)
            {
                Vector3 eye = new(site.transform.position.x + column * step, outside.y, outside.z);
                Teleport(eye - (view.transform.position - player.transform.position));
                look.SetView(0f, 0f);
                Physics.SyncTransforms();
            }
        }

        [UnityTest]
        public IEnumerator SchemaSixKeepsDeliveredCannonPriceAndSoldStatueGone()
        {
            yield return Load();
            string path = WriteSchemaSixFixture(save =>
            {
                save.recoveredSalvage = new[] { CannonId, StarterStatueId };
                save.economy.balance = 700;
                save.economy.cargo = new[]
                {
                    new CargoSaveData { id = CannonId, definitionId = "salvage.def.bronze_cannon", value = 1100 }
                };
            });
            yield return Load();
            var saves = InScene<SaveManager>().Single();
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(Item(CannonId).gameObject.activeSelf || Item(StarterStatueId).gameObject.activeSelf, Is.False);
            Assert.That(World.Economy.Cargo.Single().Value, Is.EqualTo(1100));
            BoatTerminal sales = Terminal(BoatTerminalKind.Sales);
            yield return AtTerminal(sales);
            Assert.That(sales.SellAll(inventory), Is.EqualTo(1100));
            saves.SaveOnExit();
            Assert.That(File.Exists(Path.Combine(Path.GetDirectoryName(path), SaveFileStore.OlderSchemaFile(6))), Is.True);

            yield return Load();
            Assert.That(World.Economy.Balance, Is.EqualTo(1800));
            Assert.That(World.Economy.Cargo, Is.Empty);
            Assert.That(World.Authority.Get(CannonId).IsGone && World.Authority.Get(StarterStatueId).IsGone, Is.True);
        }

        [UnityTest]
        public IEnumerator SchemaSixScalarCannonKeepsRisingAndMovedStatueKeepsItsDropSpot()
        {
            yield return Load();
            Vector3 cannon = Item(CannonId).transform.position + Vector3.up * 4f;
            var moved = new Vector3(7f, -19f, -84f);
            WriteSchemaSixFixture(save =>
            {
                save.salvagePositions = new[]
                {
                    new SalvagePositionSaveData { id = CannonId, x = cannon.x, y = cannon.y, z = cannon.z, floating = 1, balloonKg = 1000f },
                    new SalvagePositionSaveData { id = StarterStatueId, x = moved.x, y = moved.y, z = moved.z }
                };
            });
            yield return Load();
            var saves = InScene<SaveManager>().Single();
            Assert.That(saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            SalvageRecord record = World.Authority.Get(CannonId);
            Assert.That(record.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(record.BalloonCapacityKg, Is.EqualTo(1000f));
            Assert.That(record.Attachments, Is.Empty);
            Assert.That(Item(CannonId).NeedsExcavation, Is.False);
            Assert.That(Item(StarterStatueId).NeedsExcavation, Is.False);
            Assert.That(Item(StarterStatueId).transform.position.x, Is.EqualTo(moved.x));
            Assert.That(Item(StarterStatueId).transform.position.z, Is.EqualTo(moved.z));
            saves.SaveOnExit();
            yield return Load();
            Assert.That(World.Authority.Get(CannonId).Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(Item(StarterStatueId).transform.position.x, Is.EqualTo(moved.x));
            Assert.That(Item(StarterStatueId).transform.position.z, Is.EqualTo(moved.z));
        }

        private IEnumerator PressInteract()
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.E));
            yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            yield return null;
        }

        private void DigOperation(SalvageObject item, float? radius = null)
        {
            var burial = item.GetComponent<BuriedExcavationObject>();
            var boat = InScene<BoatSedimentProcessor>().Single();
            Bounds bounds = item.GetComponent<Collider>().bounds;
            float cutRadius = radius ?? Mathf.Max(bounds.extents.x, bounds.extents.z) + 0.35f;
            for (int cut = 0; cut < 20 && !burial.IsExposed; cut++)
            {
                if (burial.Site.Dig(bounds.center, cutRadius, 0.55f).Result == DigResult.Full)
                    Assert.That(boat.Deposit(inventory), Is.Positive);
                burial.Site.RebuildAll();
            }
            Assert.That(burial.IsExposed, Is.True, $"{item.SalvageId}: {burial.ExposureFraction:P0} exposed");
        }

        private string WriteSchemaSixFixture(Action<SaveData> arrange)
        {
            var saves = InScene<SaveManager>().Single();
            saves.SaveOnExit();
            string path = Path.Combine(saveRoot, saves.WorldId, SaveFileStore.MainFile);
            SaveData fixture = SaveData.ParseJson(File.ReadAllText(path));
            fixture.schemaVersion = 6;
            fixture.excavationRegions = fixture.excavationRegions.Where(region => region.regionId == "excavation.coral_gardens.west_cache").ToArray();
            fixture.expedition.pois = fixture.expedition.pois.Where(poi => !poi.poiId.StartsWith("poi.operation_", StringComparison.Ordinal)).ToArray();
            arrange(fixture);
            File.WriteAllText(path, JsonUtility.ToJson(fixture));
            return path;
        }

        // The whole prototype loop from a fresh save, through normal play only: no money, gear or progress is granted.
        [UnityTest]
        public IEnumerator NewPlayerCompletesTheWholeLoopAndEverythingSurvivesReload()
        {
            yield return Load();
            Assert.That(World.Economy.Balance, Is.Zero);
            Assert.That(World.Goals.Current, Is.EqualTo("swim"));
            Teleport(player.transform.position + Vector3.up * 0.5f);
            yield return null;
            Assert.That(World.Goals.IsDone("swim"), Is.False, "Being moved is not swimming.");
            InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState(Key.W));
            yield return Seconds(2f);
            InputSystem.QueueStateEvent(keyboard, new UnityEngine.InputSystem.LowLevel.KeyboardState());
            yield return Seconds(1f); // let the swim glide stop before aiming at loot
            Assert.That(World.Goals.IsDone("swim"), Is.True, "Swimming a few metres completes the first goal.");

            for (int i = 1; i <= 3; i++)
                yield return Collect($"salvage.gold_coin.0{i}");
            // Coin 04 is tucked under an outcrop; it is reached from the south.
            yield return FaceCollider(Item("salvage.gold_coin.04").GetComponent<Collider>(), Vector3.back);
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get("salvage.gold_coin.04").Status, Is.EqualTo(SalvageStatus.Collected));
            yield return DeliverByHand(Item("salvage.treasure_chest.01"));
            yield return AtTerminal(Terminal(BoatTerminalKind.Sales));
            Assert.That(Terminal(BoatTerminalKind.Sales).SellAll(inventory), Is.EqualTo(220));
            yield return DeliverByHand(Item("salvage.treasure_chest.03"));
            yield return AtTerminal(Terminal(BoatTerminalKind.Sales));
            Assert.That(Terminal(BoatTerminalKind.Sales).SellAll(inventory), Is.EqualTo(120));

            SalvageObject heavy = Item("salvage.heavy_metal.01");
            yield return Face(heavy);
            Assert.That(interactor.CurrentPrompt, Does.Contain("Birlikte taşı"), "Too heavy alone before the upgrade.");
            yield return AtTerminal(Terminal(BoatTerminalKind.Shop));
            Assert.That(Terminal(BoatTerminalKind.Shop).Buy(inventory, inventory.Content.FindUpgrade(UpgradeStat.CarryCapacity)),
                Is.EqualTo(EconomyResult.Success));
            yield return DeliverByHand(heavy);
            yield return AtTerminal(Terminal(BoatTerminalKind.Sales));
            Terminal(BoatTerminalKind.Sales).SellAll(inventory);
            Assert.That(World.Economy.Balance, Is.EqualTo(310));

            PointOfInterest wreck = Point("poi.merchant_wreck");
            Teleport(wreck.transform.position + new Vector3(-32f, 6f, 0f));
            yield return Seconds(3.2f);
            Assert.That(player.GetComponent<DiverInstruments>().Scan(), Is.EqualTo(SonarScanResult.Success));
            Assert.That(World.Expedition.Status(wreck.Id), Is.EqualTo(PoiStatus.Located));
            Teleport(wreck.transform.position + Vector3.up * 4f);
            yield return Seconds(0.5f);
            Assert.That(World.Expedition.Status(wreck.Id), Is.EqualTo(PoiStatus.Discovered));
            yield return Collect("salvage.wreck.gold_coin.01");
            yield return FaceCollider(Clue("clue.captains_log").GetComponent<Collider>(), Hull("poi.merchant_wreck").forward);
            interactor.Interact();
            yield return null;
            yield return FaceCollider(Clue("clue.research_record").GetComponent<Collider>(), Hull("poi.research_vessel").right);
            interactor.Interact();
            yield return null;
            BuriedSalvage tabletDig = Buried("buried.ruin.tablet");
            yield return FaceCollider(tabletDig.GetComponent<Collider>());
            for (int i = 0; i < tabletDig.RequiredWork; i++)
            {
                interactor.Interact();
                yield return null;
            }
            yield return null;
            yield return FaceCollider(Clue("clue.ancient_tablet").GetComponent<Collider>());
            interactor.Interact();
            yield return null;
            Assert.That(World.Expedition.FoundClues.Count, Is.EqualTo(3));

            var coinDig = PhysicalDig("salvage.cache.old_coin");
            Vector3 digPoint = coinDig.DetectorPosition;
            Assert.That(coinDig.Site.Dig(digPoint, player.GetComponent<ExcavationTool>().ActiveTool).Result,
                Is.EqualTo(DigResult.Dug));
            yield return DeliverByHand(Item("salvage.treasure_chest.02"));
            Assert.That(World.Goals.AllDone, Is.True, "Every operation goal was reached through play.");
            long balance = World.Economy.Balance;
            InScene<SaveManager>().Single().SaveOnExit();

            yield return Load();
            Assert.That(InScene<SaveManager>().Single().LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            Assert.That(World.Economy.Balance, Is.EqualTo(balance));
            Assert.That(World.Economy.Cargo.Single().Id, Is.EqualTo("salvage.treasure_chest.02"));
            Assert.That(World.Economy.Level("upgrade.carry"), Is.EqualTo(2));
            Assert.That(carrier.LiftCapacityKg, Is.EqualTo(100f));
            Assert.That(World.Expedition.FoundClues.Count, Is.EqualTo(3));
            Assert.That(World.Expedition.Status("poi.merchant_wreck"), Is.GreaterThanOrEqualTo(PoiStatus.Discovered));
            Assert.That(PhysicalDig("salvage.cache.old_coin").DetectorPosition.y, Is.LessThan(digPoint.y));
            Assert.That(World.Authority.Get("salvage.wreck.gold_coin.01").IsGone, Is.True);
            Assert.That(World.Authority.Get("salvage.heavy_metal.01").IsGone, Is.True);
            Assert.That(World.Goals.AllDone, Is.True);

            yield return AtTerminal(Terminal(BoatTerminalKind.Sales));
            Assert.That(Terminal(BoatTerminalKind.Sales).SellAll(inventory), Is.GreaterThan(0), "The loop keeps going after reload.");
            Assert.That(World.Economy.Balance, Is.GreaterThan(balance));
        }

        private PointOfInterest Point(string id) => InScene<PointOfInterest>().Single(point => point.Id == id);

        private BuriedSalvage Buried(string id) => InScene<BuriedSalvage>().Single(buried => buried.BuriedId == id);

        private BuriedExcavationObject PhysicalDig(string id) => Item(id).GetComponent<BuriedExcavationObject>();

        private void DigWithBoatDeposit(ExcavationSite site, Vector3 point, ExcavationToolDefinition tool)
        {
            if (site.Dig(point, tool).Result != DigResult.Full)
                return;
            var boat = InScene<BoatSedimentProcessor>().Single();
            Assert.That(boat.Deposit(inventory), Is.Positive, "The cut needs room in the diver's sediment stock.");
            site.Dig(point, tool);
        }

        private void FaceFromAbove(Vector3 point)
        {
            Vector3 lookFrom = new(0f, 1.85f, -0.38f);
            Teleport(point + lookFrom - (view.transform.position - player.transform.position));
            look.SetView(0f, Mathf.Atan2(lookFrom.y, -lookFrom.z) * Mathf.Rad2Deg);
            Physics.SyncTransforms();
        }

        private CluePickup Clue(string id) => InScene<CluePickup>().Single(pickup => pickup.Clue.id == id);

        // Like Face, but for any collider (clues, digs).
        private IEnumerator FaceCollider(Collider target) => FaceCollider(target, Vector3.left);

        // Approaches from a horizontal direction, e.g. through a wreck cabin's open front.
        private IEnumerator FaceCollider(Collider target, Vector3 from)
        {
            Vector3 center = target.bounds.center;
            from.y = 0f;
            Vector3 offset = from.normalized * 1.6f + Vector3.up * 0.8f;
            Vector3 eye = view.transform.position - player.transform.position;
            Teleport(center + offset - eye);
            Vector3 toTarget = -offset;
            look.SetView(Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg,
                -Mathf.Atan2(toTarget.y, new Vector2(toTarget.x, toTarget.z).magnitude) * Mathf.Rad2Deg);
            yield return null;
            yield return null;
        }

        private IEnumerator Collect(string id)
        {
            yield return Face(Item(id));
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(id).Status, Is.EqualTo(SalvageStatus.Collected), id);
        }

        private IEnumerator DeliverByHand(SalvageObject load)
        {
            yield return Face(load);
            interactor.Interact();
            yield return null;
            Assert.That(World.Authority.Get(load.SalvageId).Status, Is.EqualTo(SalvageStatus.Carried));
            yield return MoveHeldLoadToBoat(load);
        }

        private IEnumerator MoveHeldLoadToBoat(SalvageObject load)
        {
            Teleport(SalvageZoneCenter() + new Vector3(-1.8f, 0f, 0f));
            // Teleporting the diver leaves the carried load following at at most 8 m/s.
            float distance = Vector3.Distance(load.transform.position, carrier.HoldPoint);
            float deadline = Time.time + distance / 8f + 2f;
            while (Time.time < deadline && World.Authority.Get(load.SalvageId).Status != SalvageStatus.Delivered)
                yield return null;
            Assert.That(World.Authority.Get(load.SalvageId).Status, Is.EqualTo(SalvageStatus.Delivered), load.SalvageId);
        }

        private BoatTerminal Terminal(BoatTerminalKind kind) => InScene<BoatTerminal>().Single(terminal => terminal.Kind == kind);

        private IEnumerator AtTerminal(Component target) => AtTerminal(target.GetComponent<Collider>());

        // Aims the diver at a boat station from 1.5 m away.
        private IEnumerator AtTerminal(Collider target)
        {
            Vector3 center = target.bounds.center;
            Vector3 eye = view.transform.position - player.transform.position;
            Teleport(center + new Vector3(0f, 0f, -1.5f) - eye);
            look.SetView(0f, 0f);
            yield return null;
            yield return null;
        }

        // Removes one top-level JSON member, as written by JsonUtility, to fake an older save.
        private static string WithoutMember(string json, string name)
        {
            int start = json.IndexOf($",\"{name}\":", StringComparison.Ordinal);
            Assert.That(start, Is.GreaterThan(0));
            int index = json.IndexOf('{', start);
            int depth = 0;
            do
            {
                if (json[index] == '{')
                    depth++;
                else if (json[index] == '}')
                    depth--;
                index++;
            } while (depth > 0);
            return json.Remove(start, index - start);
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
                keyboard = inputSettings.AddDevice<Keyboard>();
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

        // Places the diver beside the target and aims the camera at its centre.
        private IEnumerator Face(SalvageObject target, float distance = 1.8f)
        {
            Vector3 center = target.GetComponent<Collider>().bounds.center;
            Vector3 offset = new Vector3(-distance, 0.6f, 0f);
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
