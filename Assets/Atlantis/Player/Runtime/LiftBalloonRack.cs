using UnityEngine;

namespace Atlantis.Player
{
    // Boat balloon rack: hands out one balloon of the size the team owns. A fixed capacity (> 0) is only for
    // tests and development scenes; the playable scenes never place one, so the shop gates balloon size.
    [RequireComponent(typeof(Collider))]
    public sealed class LiftBalloonRack : MonoBehaviour, IInteractable
    {
        [SerializeField] private string label = "Kaldırma balonu";
        [SerializeField, Min(0f)] private float capacityKg;

        public float CapacityKg => capacityKg;
        public bool UsesOwnedBalloon => capacityKg <= 0f;

        private static float Capacity(LiftBalloonRack rack, SalvageCarrier carrier) =>
            rack.UsesOwnedBalloon ? carrier.OwnedBalloonKg : rack.capacityKg;

        public void Configure(string balloonLabel, float capacity)
        {
            label = balloonLabel;
            capacityKg = capacity;
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (inventory == null || !inventory.TryGetComponent(out SalvageCarrier carrier))
                return string.Empty;
            float capacity = Capacity(this, carrier);
            if (capacity <= 0f)
                return $"{label}: önce mağazadan balon al";
            return Mathf.Approximately(carrier.BalloonCapacityKg, capacity)
                ? $"{label} hazır ({capacity:0} kg)"
                : $"Al: {label} ({capacity:0} kg)";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (inventory != null && inventory.TryGetComponent(out SalvageCarrier carrier) &&
                inventory.TryGetComponent(out PlayerInteractor interactor) &&
                interactor.IsInRange(GetComponent<Collider>()))
                if (Capacity(this, carrier) > 0f)
                    carrier.GiveBalloon(Capacity(this, carrier));
        }
    }
}
