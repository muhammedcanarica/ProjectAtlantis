using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(BoxCollider), typeof(MeshRenderer))]
    public sealed class TabletPickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string findingId;
        [SerializeField] private string displayName;
        [SerializeField] private string journalEntryId;
        [SerializeField] private string requiredSignalId;

        private BoxCollider interactionTrigger;
        private MeshRenderer visual;
        private PlayerExploration localPlayer;

        public string FindingId => findingId;
        public string JournalEntryId => journalEntryId;
        public string RequiredSignalId => requiredSignalId;

        private void Awake()
        {
            interactionTrigger = GetComponent<BoxCollider>();
            visual = GetComponent<MeshRenderer>();
            RefreshVisibility();
        }

        private void Start() => localPlayer = FindFirstObjectByType<PlayerExploration>();

        private void LateUpdate() => RefreshVisibility();

        public bool IsAvailableTo(PlayerExploration player) =>
            isActiveAndEnabled && player != null && player.isActiveAndEnabled &&
            !player.Discovery.HasFinding(findingId) &&
            (string.IsNullOrEmpty(requiredSignalId) || player.Discovery.HasSignal(requiredSignalId));

        public string GetPrompt(PlayerInventory inventory) =>
            inventory != null && inventory.TryGetComponent(out PlayerExploration player) && IsAvailableTo(player)
                ? $"{displayName} incele"
                : string.Empty;

        public void Interact(PlayerInventory inventory)
        {
            if (inventory != null && inventory.TryGetComponent(out PlayerExploration player) &&
                IsAvailableTo(player) && inventory.TryGetComponent(out PlayerInteractor interactor) &&
                interactor.IsInRange(interactionTrigger) &&
                player.CollectTablet(findingId, displayName, journalEntryId))
                RefreshVisibility();
        }

        private void RefreshVisibility()
        {
            bool available = IsAvailableTo(localPlayer);
            if (visual.enabled != available)
                visual.enabled = available;
            if (interactionTrigger.enabled != available)
                interactionTrigger.enabled = available;
        }
    }
}
