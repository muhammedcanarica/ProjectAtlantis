using System;
using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class RecoveryBag : MonoBehaviour, IInteractable
    {
        private readonly ResourceStore resources = new(int.MaxValue);

        public string Id { get; } = Guid.NewGuid().ToString("N");

        internal static void Spawn(Vector3 position, IReadOnlyDictionary<string, int> dropped)
        {
            GameObject marker = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            marker.name = "Recovery Bag";
            marker.transform.position = position;
            marker.transform.localScale = Vector3.one * 0.6f;
            marker.GetComponent<SphereCollider>().isTrigger = true;

            RecoveryBag bag = marker.AddComponent<RecoveryBag>();
            foreach (var item in dropped)
                bag.resources.TryAdd(item.Key, item.Value);
        }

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
        }
    }
}
