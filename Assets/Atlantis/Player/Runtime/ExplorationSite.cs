using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider), typeof(Rigidbody))]
    public sealed class ExplorationSite : MonoBehaviour
    {
        [SerializeField] private string locationId;
        [SerializeField] private string displayName;
        [SerializeField] private string journalEntryId;
        [SerializeField] private string signalId;

        private PlayerExploration localPlayer;
        private CharacterController localController;
        private BoxCollider volume;

        public string LocationId => locationId;
        public string DisplayName => displayName;
        public string JournalEntryId => journalEntryId;
        public string SignalId => signalId;

        private void Start()
        {
            volume = GetComponent<BoxCollider>();
            localPlayer = FindFirstObjectByType<PlayerExploration>();
            if (localPlayer != null)
                localController = localPlayer.GetComponent<CharacterController>();
        }

        private void FixedUpdate()
        {
            // The diver's character controller is disabled while riding the manta.
            if (localPlayer == null || !localPlayer.isActiveAndEnabled || localController == null ||
                localController.enabled || localPlayer.Discovery.HasLocation(locationId))
                return;

            Vector3 position = localPlayer.transform.position;
            if (volume.enabled && volume.ClosestPoint(position) == position)
                localPlayer.Discover(this);
        }

        public bool IsAvailableTo(PlayerExploration player) =>
            string.IsNullOrEmpty(signalId) || player.Discovery.HasSignal(signalId);

        private void OnTriggerEnter(Collider other) => CheckPlayer(other);

        // A scan can finish while the player is already inside the volume.
        private void OnTriggerStay(Collider other) => CheckPlayer(other);

        private void CheckPlayer(Collider other)
        {
            var player = other.GetComponentInParent<PlayerExploration>();
            if (isActiveAndEnabled && player != null && player.isActiveAndEnabled)
                player.Discover(this);
        }
    }
}
