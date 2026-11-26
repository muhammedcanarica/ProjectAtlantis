using UnityEngine;

namespace Atlantis.Player
{
    // Temporary balloon source until the shop exists (P4). Each diver carries one balloon at a time.
    [RequireComponent(typeof(Collider))]
    public sealed class LiftBalloonRack : MonoBehaviour, IInteractable
    {
        [SerializeField] private string label = "Kaldırma balonu";
        [SerializeField, Min(1f)] private float capacityKg = 500f;

        public float CapacityKg => capacityKg;

        public void Configure(string balloonLabel, float capacity)
        {
            label = balloonLabel;
            capacityKg = capacity;
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (inventory == null || !inventory.TryGetComponent(out SalvageCarrier carrier))
                return string.Empty;
            return Mathf.Approximately(carrier.BalloonCapacityKg, capacityKg)
                ? $"{label} hazır ({capacityKg:0} kg)"
                : $"Al: {label} ({capacityKg:0} kg)";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (inventory != null && inventory.TryGetComponent(out SalvageCarrier carrier) &&
                inventory.TryGetComponent(out PlayerInteractor interactor) &&
                interactor.IsInRange(GetComponent<Collider>()))
                carrier.GiveBalloon(capacityKg);
        }
    }
}
