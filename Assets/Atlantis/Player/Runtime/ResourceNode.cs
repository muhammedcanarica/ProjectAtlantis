using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class ResourceNode : MonoBehaviour, IInteractable
    {
        [SerializeField] private string nodeId;
        [SerializeField] private ItemDefinition item;
        [SerializeField, Min(0)] private int stock;
        [SerializeField, Min(0)] private int requiredToolTier;

        public string NodeId => nodeId;
        public int Stock => stock;
        public string ItemId => item != null ? item.id : null;

        public void RestoreStock(int amount)
        {
            stock = amount;
            if (stock == 0)
                Hide();
        }

        private void Awake()
        {
            if (stock <= 0)
                Hide();
        }

        public string GetPrompt(PlayerInventory inventory) =>
            item != null && stock > 0 ? $"{item.displayName} topla ({stock})" : string.Empty;

        public void Interact(PlayerInventory inventory)
        {
            if (item == null)
                return;

            HarvestOutcome outcome = inventory.State.Harvest(item.id, ref stock, requiredToolTier);
            string message = outcome.Result switch
            {
                HarvestResult.Success => $"{item.displayName} +{outcome.Accepted}",
                HarvestResult.Partial => $"{item.displayName} +{outcome.Accepted} · Düğümde {stock} kaldı",
                HarvestResult.BagFull => "Çanta dolu — kaynak düğümde kaldı",
                HarvestResult.ToolTooLow => "Alet yetersiz",
                _ => "Kaynak tükendi"
            };
            if (stock <= 0)
                Hide();
            inventory.Report(message, outcome.Accepted > 0);
            if (outcome.Accepted > 0 && inventory.TryGetComponent(out PlayerExploration exploration))
                exploration.RecordHarvest(ItemId, outcome.Accepted);
        }

        private void Hide()
        {
            foreach (Renderer visual in GetComponentsInChildren<Renderer>())
                visual.enabled = false;
            foreach (Collider target in GetComponentsInChildren<Collider>())
                target.enabled = false;
        }
    }
}
