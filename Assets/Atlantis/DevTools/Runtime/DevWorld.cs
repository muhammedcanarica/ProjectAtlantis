using System;
using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.DevTools
{
    internal sealed partial class DevSession
    {
        private const string OceanScene = "Prototype_CoralGardens";
        private const string LargeDigPoi = "poi.large_dig";
        private const string DeepHoard = "salvage.large_dig.hoard.01";
        private const float TreasureAimRange = 30f;
        private static readonly float[] CompanionViewBearings = { 35f, -35f, 90f, -90f, 180f };

        private ExcavationSite LargeDig => Array.Find(sites, site => site.IsLargeDig);
        private ExcavationSite CurrentDig => Array.Find(sites, site => site.Contains(Input.transform.position));
        private ExcavationSite DigRegion => CurrentDig ?? LargeDig;
        private ExcavationSite SedimentSource => CurrentDig ?? excavation?.HomeSite ?? LargeDig;
        private bool HasRawSediment => Stock != null && (Stock.Grams > 0 || processor?.State.RawGrams > 0);

        internal string Boat()
        {
            if (EquipmentPlayground.IsPlayground(scene))
                return ChangeScene(OceanScene, arriveAtBoat: true);
            return camp != null ? Teleport(camp.RespawnPoint.position).Message : "Bu sahnede tekne bulunamadı";
        }

        private DevResult TeleportLargeDig()
        {
            PointOfInterest point = world != null ? world.FindPoint(LargeDigPoi) : null;
            return point != null && LargeDig != null ? TeleportAbove(LargeDig, point.transform.position, 2f) :
                DevResult.Failed("Büyük kazı alanı bu sahnede yok");
        }

        private DevResult TeleportLargeDigCenter()
        {
            ExcavationSite site = LargeDig;
            ExcavationGrid grid = site?.State?.Grid;
            if (grid == null)
                return DevResult.Failed("Büyük kazı alanı bu sahnede yok");

            var center = new Vector2Int(grid.CellsX / 2, grid.CellsZ / 2);
            int radius = Mathf.CeilToInt(3f / grid.Spacing);
            Vector2Int nearest = default;
            int nearestDistance = int.MaxValue;
            for (int z = radius; z <= grid.CellsZ - radius; z++)
            for (int x = radius; x <= grid.CellsX - radius; x++)
            {
                var sample = new Vector2Int(x, z);
                int distance = (sample - center).sqrMagnitude;
                if (distance >= nearestDistance || !HasOpenSand(grid, sample, radius))
                    continue;
                nearest = sample;
                nearestDistance = distance;
            }
            if (nearestDistance == int.MaxValue)
                return DevResult.Failed("Açık kumda güvenli varış noktası bulunamadı");

            Vector3 destination = site.transform.position + new Vector3(nearest.x, 0f, nearest.y) * grid.Spacing;
            DevResult moved = TeleportAbove(site, destination, 2f);
            if (moved.Success && Input.TryGetComponent(out FirstPersonLook look))
                look.SetView(0f, look.Pitch);
            return moved;
        }

        private static bool HasOpenSand(ExcavationGrid grid, Vector2Int sample, int radius)
        {
            // The scene builder pins sand at its base height under kelp and solid structures.
            for (int z = -radius; z <= radius; z++)
            for (int x = -radius; x <= radius; x++)
                if (x * x + z * z <= radius * radius &&
                    grid.BaseMm(sample.x + x, sample.y + z) <= grid.FloorMm(sample.x + x, sample.y + z))
                    return false;
            return true;
        }

        private string DeepHoardUnavailableReason()
        {
            SalvageRecord record = world != null ? world.Authority.Get(DeepHoard) : null;
            if (record?.IsGone == true)
                return "Derin hazine zaten teslim edildi";
            return hoard != null && hoard.isActiveAndEnabled && record != null
                ? null : "Derin hazine bu sahnede etkin değil";
        }

        private DevResult TeleportDeepHoard()
        {
            string unavailable = DeepHoardUnavailableReason();
            if (unavailable != null)
                return DevResult.Failed(unavailable);
            Vector3 position = hoard.transform.position;
            const float clearance = 1.4f;
            return hoard.IsExposed ? Teleport(position + Vector3.up * clearance) :
                TeleportAbove(hoard.Site, position, clearance);
        }

        private DevResult TeleportAbove(ExcavationSite site, Vector3 point, float clearance) =>
            site != null && site.TryGroundHeight(point, out float height)
                ? Teleport(new Vector3(point.x, height + clearance, point.z))
                : DevResult.Failed("Güvenli varış noktası bulunamadı");

        private DevResult LookAtCompanion(CreatureCompanion actor)
        {
            if (actor == null || actor.IsHeld)
                return DevResult.Failed("Önce canlıyı sahaya bırak");
            if (camera == null || !Input.TryGetComponent(out FirstPersonLook look) ||
                !Input.TryGetComponent(out CharacterController controller) || !controller.enabled)
                return DevResult.Failed("Canlı kamerası için önce binekten in");

            // Capture shot: hold the small detector so the hand creature does not cover the companion.
            if (excavation != null)
                for (int slot = 0; slot < excavation.EquipmentSlotCount; slot++)
                    if (excavation.EquipmentSlotKind(slot) == EquipmentKind.Detector)
                    {
                        excavation.SelectEquipmentSlot(slot);
                        break;
                    }

            const float distance = 3.6f;
            const float pitch = 25f;
            float horizontal = distance * Mathf.Cos(pitch * Mathf.Deg2Rad);
            Vector3 target = actor.transform.position + Vector3.up * 0.32f;
            Vector3 forward = Vector3.ProjectOnPlane(actor.transform.forward, Vector3.up).normalized;
            float oldYaw = Input.transform.eulerAngles.y;
            float oldPitch = look.Pitch;
            foreach (float angle in CompanionViewBearings)
            {
                Vector3 away = Quaternion.AngleAxis(angle, Vector3.up) * forward;
                Vector3 eye = target + away * horizontal + Vector3.up * (distance * Mathf.Sin(pitch * Mathf.Deg2Rad));
                Vector3 direction = (target - eye).normalized;
                if (Physics.RaycastAll(eye, direction, distance - 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(hit => !hit.transform.IsChildOf(Input.transform)))
                    continue;

                look.SetView(Quaternion.LookRotation(-away).eulerAngles.y, pitch);
                Vector3 shift = eye - camera.transform.position;
                Vector3 point = Input.transform.position + shift;
                if (Input.TryGetComponent(out WorldBoundary boundary) && !boundary.Contains(point, controller.radius))
                    continue;
                Vector3 center = Input.transform.TransformPoint(controller.center) + shift;
                Vector3 extent = Vector3.up * Mathf.Max(0f, controller.height * 0.5f - controller.radius);
                if (Physics.OverlapCapsule(center - extent, center + extent, controller.radius,
                        Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    .Any(hit => !hit.transform.IsChildOf(Input.transform)))
                    continue;

                DevResult moved = Teleport(point);
                if (!moved.Success)
                {
                    look.SetView(oldYaw, oldPitch);
                    return moved;
                }

                // A follower would walk out of the shot when the player turns to face it.
                if (actor.State is CompanionState.Following or CompanionState.Returning)
                    excavation.Companions.TryOrder(actor.Growth, CompanionOrder.Wait, out _);
                companionCapturePose = true;
                return DevResult.Ok($"{actor.Summary} · Kamera 3,6 m / 25°");
            }

            look.SetView(oldYaw, oldPitch);
            return DevResult.Failed("Canlının çevresinde görüşü açık kamera konumu bulunamadı");
        }

        private DevResult Teleport(Vector3 point)
        {
            excavation?.ExistingCompanions?.Mounted?.TryDismount(force: true);
            CharacterController controller = Input.GetComponent<CharacterController>();
            if (swim == null || controller == null || !controller.enabled)
                return DevResult.Failed("Işınlanmak için önce binekten in");
            Input.GetComponent<SalvageCarrier>()?.Release();
            Input.GetComponent<DiverEquipment>()?.ReleaseDeveloperTow();
            controller.enabled = false;
            Input.transform.position = point;
            controller.enabled = true;
            Physics.SyncTransforms();
            return DevResult.Ok($"Işınlanıldı · {point:F2}");
        }

        private string ResetDig()
        {
            ExcavationSite site = DigRegion;
            if (site == null || site.IsLocked)
                return "Bu kazı alanı sıfırlanamıyor";

            var burials = InScene<BuriedExcavationObject>().Where(item => item.Site == site).ToArray();
            foreach (var buried in burials.Where(item => item.DeveloperTransient))
            {
                buried.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(buried.gameObject);
            }

            var practice = InScene<EquipmentPracticeStation>().FirstOrDefault(station => station.Patch == site);
            if (practice != null)
            {
                practice.Interact(inventory);
                MoveAboveRestoredSand(site);
                return "Eğitim istasyonu sıfırlandı";
            }

            site.ResetDeveloperPatch();
            foreach (var buried in burials.Where(item => !item.DeveloperTransient))
            {
                var target = buried.GetComponent<SalvageObject>();
                Economy.RemoveDeveloperCargo(target.SalvageId);
                world.Expedition.ResetDeveloperDig(buried.LegacyBuriedId);
                buried.RestoreDeveloperHome(target);
                target.ResetPracticeTarget(world);
            }
            foreach (var entrance in InScene<ExcavatedEntrance>().Where(item => item.Site == site))
                entrance.ResetDeveloperEntrance();
            Physics.SyncTransforms();
            site.RefreshPublishedWorld();
            MoveAboveRestoredSand(site);
            return "Kazı alanı sıfırlandı";
        }

        private void MoveAboveRestoredSand(ExcavationSite site)
        {
            Vector3 position = Input.transform.position;
            if (site.TryGroundHeight(position, out float ground) && position.y < ground + 0.9f)
                Teleport(new Vector3(position.x, ground + 1.4f, position.z));
        }

        private string AddMinerals()
        {
            int added = 0;
            foreach (var mineral in Content.items.OfType<SedimentMineralDefinition>())
            {
                int units = 1;
                added += inventory.State.Harvest(mineral.id, ref units, 0).Accepted;
            }
            return added > 0 ? $"Çantaya {added} mineral eklendi" : "Çantada yer yok veya mineral tanımı bulunamadı";
        }

        private string AddSediment()
        {
            ExcavationSite site = SedimentSource;
            long grams = site.State.AddDeveloperSediment(Stock, 100L * site.State.DensityKgPerM3);
            return grams > 0 ? $"Tortu eklendi · {SedimentDepositZone.Litres(grams, site.State.DensityKgPerM3)} L"
                : "Tortu eklenemedi";
        }

        private string FillSediment()
        {
            ExcavationSite site = SedimentSource;
            long added = site.State.AddDeveloperSediment(Stock, Stock.NormalCapacityGrams - Stock.Grams);
            if (processor != null)
            {
                var boat = processor.State;
                var delivery = new SedimentStock(boat.CapacityGrams);
                site.State.AddDeveloperSediment(delivery, boat.CapacityGrams - boat.RawGrams);
                added += boat.Deposit(delivery);
            }
            return added > 0 ? "Tortu stokları dolduruldu" : "Tortu stokları zaten dolu";
        }

        private string EmptySediment()
        {
            if (processor != null)
                processor.State.DrainDeveloperRaw(Stock);
            else
                Stock.DepositAll();
            return "Ham tortu stokları boşaltıldı";
        }

        private string SpawnTreasure()
        {
            if (!Physics.Raycast(camera.transform.position, camera.transform.forward, out var hit,
                    TreasureAimRange, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                !(ExcavationSite.OwnerOf(hit.collider) is ExcavationSite site) || site.IsLocked)
                return "Kazılabilir kuma nişan al";

            SalvageObject source = TreasureTemplate();
            if (source == null)
                return "Küçük hazine tanımı bulunamadı";

            // Configure the existing collectible and burial components before either Awake runs.
            var staging = new GameObject("Test hazinesi hazırlığı");
            SceneManager.MoveGameObjectToScene(staging, scene);
            staging.SetActive(false);
            GameObject clone = UnityEngine.Object.Instantiate(source.gameObject, staging.transform);
            clone.SetActive(false);
            clone.transform.SetParent(null, true);
            UnityEngine.Object.Destroy(staging);
            clone.name = "Test hazinesi";
            var item = clone.GetComponent<SalvageObject>();
            item.Configure(source.Definition, "salvage.dev." + Guid.NewGuid().ToString("N"), 0f);
            item.Spawned = true;
            item.SealBehind(null);
            item.SealBehindEntrance(null);
            var burial = clone.GetComponent<BuriedExcavationObject>();
            if (burial == null)
                burial = clone.AddComponent<BuriedExcavationObject>();
            burial.Configure(site);
            burial.ConfigureLegacyDig(null, 0);
            burial.ConfigureLiftFootprint(default);
            burial.DeveloperTransient = true;
            BoxCollider box = clone.GetComponent<BoxCollider>();
            float top = box != null ? Vector3.Scale(box.center + box.size * 0.5f, clone.transform.lossyScale).y : 0f;
            clone.transform.SetPositionAndRotation(hit.point - Vector3.up * (0.2f + top), Quaternion.identity);
            // The template may have been collected in this session.
            clone.GetComponent<Collider>().enabled = true;
            clone.SetActive(true);
            return "Nişan alınan kuma test hazinesi gömüldü";
        }

        private SalvageObject TreasureTemplate() => InScene<SalvageObject>()
            .FirstOrDefault(item => !item.Spawned && item.GetComponent<BuriedExcavationObject>() != null &&
                item.Definition != null && item.Definition.methods == SalvageTransport.Inventory &&
                !string.IsNullOrEmpty(item.Definition.inventoryItemId));
    }
}
