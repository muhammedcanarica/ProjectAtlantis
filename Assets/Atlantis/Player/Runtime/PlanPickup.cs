using UnityEngine;

namespace Atlantis.Player
{
    public sealed class PlanPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string planId;
        [SerializeField] private string displayName;

        public void RestorePickup(PlayerInventory inventory)
        {
            if (inventory.State.Plans.Contains(planId))
                gameObject.SetActive(false);
        }

        public string GetPrompt(PlayerInventory inventory) => $"{displayName} al";

        public void Interact(PlayerInventory inventory)
        {
            if (!gameObject.activeInHierarchy)
                return;

            bool added = inventory.State.AddPlan(planId);
            gameObject.SetActive(false);
            inventory.Report(added ? $"{displayName} alındı" : "Bu plan zaten var", added);
            if (added)
                inventory.RequestSave();
        }
    }
}
