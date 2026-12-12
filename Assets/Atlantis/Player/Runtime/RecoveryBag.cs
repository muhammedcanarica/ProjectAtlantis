using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Atlantis.Player
{
    public sealed class RecoveryBag : MonoBehaviour, IInteractable
    {
        private const float Radius = 0.3f;
        private const float RefillOffset = 1.25f;
        private readonly ResourceStore resources = new(int.MaxValue);

        public string Id { get; private set; }
        public double CreatedAt { get; private set; } = -1;
        public IReadOnlyDictionary<string, int> Resources => resources.Items;

        internal static void Spawn(PlayerVitals vitals, Vector3 position, IReadOnlyDictionary<string, int> dropped) =>
            Restore(vitals, Guid.NewGuid().ToString("N"), position,
                dropped.Select(item => new ItemAmount(item.Key, item.Value)), -1);

        public void StampCreation(double worldClock)
        {
            if (CreatedAt < 0)
                CreatedAt = worldClock;
        }

        public static void Restore(PlayerVitals vitals, string id, Vector3 position, IEnumerable<ItemAmount> dropped,
            double createdAt)
        {
            if (GameplayRules.LegacySystems)
                position = FindSafeRecoveryPosition(vitals, position);
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Recovery Bag";
            SceneManager.MoveGameObjectToScene(marker, vitals.gameObject.scene);
            marker.transform.position = position;
            marker.transform.localScale = Vector3.one * (2f * Radius);
            marker.GetComponent<SphereCollider>().isTrigger = true;

            RecoveryBag bag = marker.AddComponent<RecoveryBag>();
            bag.Id = id;
            bag.CreatedAt = createdAt;
            foreach (ItemAmount item in dropped)
                bag.resources.TryAdd(item.itemId, item.amount);
            if (!GameplayRules.LegacySystems)
                marker.SetActive(false);
        }

        private static Vector3 FindSafeRecoveryPosition(PlayerVitals vitals, Vector3 position)
        {
            DiverVitals current = vitals.Vitals;
            CharacterController diver = vitals.GetComponent<CharacterController>();
            WorldBoundary boundary = vitals.GetComponent<WorldBoundary>();
            bool IsSafeDepth(Vector3 point) => IsFinite(point) &&
                Mathf.Max(0f, current.Settings.waterSurfaceY - point.y) <= current.SafeDepth;

            bool CanPlace(Vector3 point)
            {
                if (!IsSafeDepth(point) || (boundary != null && !boundary.CanPlaceRecoveryBag(point, Radius)))
                    return false;
                if (!Physics.CheckSphere(point, Radius, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                    return true;

                // The diver can overlap the drop point just before respawn or just after loading.
                return Physics.OverlapSphere(point, Radius, Physics.AllLayers, QueryTriggerInteraction.Ignore)
                    .All(collider => collider == diver);
            }

            if (CanPlace(position))
                return position;

            Vector3 origin = IsFinite(position) ? position : vitals.CheckpointPosition;
            Vector3 fallback = vitals.CheckpointPosition;
            Vector3 nearest = CanPlace(fallback + Vector3.up * RefillOffset)
                ? fallback + Vector3.up * RefillOffset
                : fallback;
            double nearestDistance = double.PositiveInfinity;
            foreach (RefillZone zone in FindObjectsByType<RefillZone>(FindObjectsSortMode.None))
            {
                if (!zone.isActiveAndEnabled || zone.gameObject.scene != vitals.gameObject.scene)
                    continue;

                Vector3 point = zone.RespawnPoint.position;
                if (!IsSafeDepth(point))
                    continue;

                Vector3 drop = point + Vector3.up * RefillOffset;
                if (!CanPlace(drop))
                {
                    if (!CanPlace(point))
                        continue;
                    drop = point;
                }

                double dx = (double)point.x - origin.x;
                double dy = (double)point.y - origin.y;
                double dz = (double)point.z - origin.z;
                double distance = dx * dx + dy * dy + dz * dz;
                if (distance < nearestDistance)
                {
                    nearestDistance = distance;
                    nearest = drop;
                }
            }

            return nearest;
        }

        private static bool IsFinite(Vector3 position) =>
            float.IsFinite(position.x) && float.IsFinite(position.y) && float.IsFinite(position.z);

        public string GetPrompt(PlayerInventory inventory)
        {
            if (resources.Total == 0)
                return string.Empty;

            string contents = string.Join(", ", resources.Items.Select(item =>
                $"{inventory.DisplayName(item.Key)} {item.Value}"));
            int free = inventory.State.Bag.Capacity - inventory.State.Bag.Total;
            string capacity = free <= 0 ? " · Çanta dolu" : free < resources.Total ? " · Kısmi alım" : "";
            return $"Kurtarma çantası: {contents}{capacity}";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (resources.Total == 0)
                return;

            int amount = inventory.State.TakeFrom(resources);
            bool emptied = resources.Total == 0;
            if (emptied)
            {
                gameObject.SetActive(false);
                Destroy(gameObject);
            }

            string message = amount == 0 ? "Çanta dolu — kaynaklar kurtarma çantasında kaldı"
                : emptied ? $"{amount} kaynak geri alındı"
                : $"Kısmi alım: {amount} alındı, {resources.Total} kaldı";
            inventory.Report(message, amount > 0);
            if (emptied && amount > 0 && inventory.TryGetComponent(out PlayerExploration exploration) &&
                !FindObjectsByType<RecoveryBag>(FindObjectsSortMode.None).Any(bag => bag.gameObject.scene == gameObject.scene))
                exploration.Tutorial.RecoverBag = false;
            if (amount > 0)
                inventory.RequestSave();
        }
    }
}
