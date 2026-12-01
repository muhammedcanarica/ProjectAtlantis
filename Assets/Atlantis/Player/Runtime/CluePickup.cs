using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // An Atlantis clue in the world. Reading it records the clue for the whole team; it never enters the bag.
    [RequireComponent(typeof(Collider))]
    public sealed class CluePickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private ClueDefinition clue;

        private Collider body;
        private Renderer[] visuals;

        public ClueDefinition Clue => clue;

        public void Configure(ClueDefinition found) => clue = found;

        private void Awake()
        {
            body = GetComponent<Collider>();
            visuals = GetComponentsInChildren<Renderer>(true);
        }

        private void LateUpdate()
        {
            bool available = IsAvailable(out _);
            if (body.enabled != available)
                body.enabled = available;
            foreach (Renderer visual in visuals)
                visual.enabled = available;
        }

        public bool IsAvailable(out ExpeditionState expedition)
        {
            expedition = SalvageWorld.Find(gameObject.scene)?.Expedition;
            if (expedition == null || clue == null || expedition.HasClue(clue.id))
                return false;
            ClueRule rule = expedition.Clue(clue.id);
            if (rule == null || (!string.IsNullOrEmpty(rule.PoiId) && !expedition.IsUnlocked(rule.PoiId)))
                return false;
            foreach (string required in rule.RequiredClues)
                if (!expedition.HasClue(required))
                    return false;
            return true;
        }

        public string GetPrompt(PlayerInventory inventory) => IsAvailable(out _) ? $"İncele: {clue.title}" : string.Empty;

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || !IsAvailable(out ExpeditionState expedition) ||
                !inventory.TryGetComponent(out PlayerInteractor interactor) || !interactor.IsInRange(body))
                return;
            if (expedition.TryFindClue(clue.id) != ExpeditionResult.Success)
                return;

            SalvageWorld.Find(gameObject.scene).NoteClueFound(clue);
            SalvageWorld.Find(gameObject.scene).Goals.Mark("clue");
            inventory.Report($"Atlantis ipucu bulundu: {clue.title}", changed: true);
            inventory.RequestSave();
        }
    }
}
