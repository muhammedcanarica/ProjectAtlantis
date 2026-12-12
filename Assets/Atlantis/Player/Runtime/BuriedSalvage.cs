using System;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public interface IMetalDetectorTarget
    {
        Vector3 DetectorPosition { get; }
        bool CanDetect { get; }
        bool Pinpointed { get; }
        void Pinpoint();
    }

    // A sand mound hiding salvage or a clue. The metal detector pinpoints it; each dig action adds the team's dig
    // power. The excavation completes once (saved), then the hidden content is revealed in place.
    [RequireComponent(typeof(Collider))]
    public sealed class BuriedSalvage : MonoBehaviour, IInteractable, IMetalDetectorTarget
    {
        [SerializeField] private string buriedId;
        [SerializeField] private string label = "Gömülü nesne";
        [SerializeField, Min(1)] private int requiredWork = 4;
        [Tooltip("Inactive child shown when the dig completes (a SalvageObject or a CluePickup).")]
        [SerializeField] private GameObject content;

        private Collider body;
        private Renderer mound;
        private ExpeditionState expedition;
        private bool revealed;
        private static readonly Color Marked = new(0.95f, 0.78f, 0.35f);

        // Visual hook: one dig action landed (true when it finished the excavation).
        public static event Action<BuriedSalvage, PlayerInventory, bool> Dug;

        public string BuriedId => buriedId;
        public int RequiredWork => requiredWork;
        public GameObject Content => content;
        public bool Pinpointed { get; private set; }
        public bool Excavated => expedition != null && expedition.IsExcavated(buriedId);
        public Vector3 DetectorPosition => transform.position;
        public bool CanDetect => isActiveAndEnabled && !Excavated;
        public SalvageDefinition Definition =>
            content != null && content.TryGetComponent(out SalvageObject item) ? item.Definition : null;
        public bool ContainsMetal => Definition != null && Definition.isMetal;

        public void Configure(string id, string name, int work, GameObject hidden)
        {
            buriedId = id;
            label = name;
            requiredWork = work;
            content = hidden;
        }

        private void Awake()
        {
            body = GetComponent<Collider>();
            // The mound is the only active renderer below; the hidden content is still inactive.
            mound = GetComponentInChildren<Renderer>();
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null || string.IsNullOrWhiteSpace(buriedId) || content == null)
            {
                Debug.LogError("BuriedSalvage needs an id, hidden content and a SalvageWorld.", this);
                enabled = false;
                return;
            }
            expedition = world.Expedition;
            expedition.RegisterDig(buriedId, requiredWork);
            world.Register(this);
            expedition.Changed += Refresh;
            Refresh();
        }

        private void OnDestroy()
        {
            if (expedition != null)
                expedition.Changed -= Refresh;
            SalvageWorld.Find(gameObject.scene)?.UnregisterDetector(this);
        }

        // Called by a diver's metal detector when it is close enough to mark the exact spot.
        public void Pinpoint()
        {
            if (Pinpointed || Excavated)
                return;
            Pinpointed = true;
            if (mound != null)
                mound.material.color = Marked;
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (Excavated || !enabled)
                return string.Empty;
            return Pinpointed || !ContainsMetal
                ? $"Kum yığınını kaz ({expedition.DigProgress(buriedId)}/{requiredWork})"
                : "Kum yığını — metal dedektörüyle yerini bul";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (!enabled || Excavated || inventory == null || !inventory.TryGetComponent(out PlayerInteractor interactor) ||
                !interactor.IsInRange(body))
                return;
            if (!Pinpointed && ContainsMetal)
            {
                inventory.Report("Önce metal dedektörüyle tam yerini bul");
                return;
            }

            int work = Mathf.Max(1, Mathf.RoundToInt(inventory.Content != null
                ? inventory.Content.UpgradeValue(SalvageWorld.Find(gameObject.scene)?.Economy, UpgradeStat.DigPower, 1f) : 1f));
            if (expedition.TryDig(buriedId, work, out bool done) != ExpeditionResult.Success)
                return;
            Dug?.Invoke(this, inventory, done);
            inventory.Report(done ? $"Ortaya çıkarıldı: {label}" : $"Kazılıyor: {expedition.DigProgress(buriedId)}/{requiredWork}",
                changed: done);
            if (done)
                inventory.RequestSave();
        }

        private void Refresh()
        {
            if (!GameplayRules.LegacySystems || revealed || !Excavated)
                return;
            revealed = true;
            // The hidden SalvageObject registers itself in Awake when it becomes active.
            content.SetActive(true);
            body.enabled = false;
            if (mound != null)
                mound.enabled = false;
        }
    }
}
