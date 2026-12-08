using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class EquipmentPracticeStation : MonoBehaviour, IInteractable
    {
        private const string LockedResetPrompt = "Eski kayıt düzeni · istasyon sıfırlanamaz";
        [SerializeField] private int slot;
        [SerializeField] private ExcavationSite patch;
        [SerializeField] private SalvageObject[] targets;
        [SerializeField] private CuttableBarrier barrier;

        public int Slot => slot;
        public ExcavationSite Patch => patch;
        public CuttableBarrier Barrier => barrier;
        public System.Collections.Generic.IReadOnlyList<SalvageObject> Targets => targets;
        public Vector3 Position => EquipmentPlayground.StationPosition(slot);
        public int ResetCount { get; private set; }

        public void Configure(int equipmentSlot, ExcavationSite site, CuttableBarrier door, SalvageObject[] items)
        {
            slot = equipmentSlot;
            patch = site;
            barrier = door;
            targets = items;
        }

        public string GetPrompt(PlayerInventory inventory)
        {
            if (!EquipmentPlayground.IsPlayground(gameObject.scene))
                return string.Empty;
            return patch != null && patch.IsLocked ? LockedResetPrompt : "Bu istasyonu sıfırla";
        }

        public void Interact(PlayerInventory inventory)
        {
            if (inventory == null || inventory.gameObject.scene != gameObject.scene ||
                !EquipmentPlayground.IsPlayground(gameObject.scene) ||
                SalvageWorld.Find(gameObject.scene) is not SalvageWorld world)
                return;
            if (patch != null && patch.IsLocked)
            {
                inventory.Report(LockedResetPrompt);
                return;
            }

            inventory.GetComponent<DiverEquipment>().ResetPracticeSelection(slot, targets, barrier);
            var excavation = inventory.GetComponent<ExcavationTool>();
            excavation.ResetPracticeAim(patch);
            patch?.ResetPracticePatch(excavation.ExistingCompanions);
            barrier?.Restore(null);
            foreach (SalvageObject target in targets)
            {
                if (world.Authority.Get(target.SalvageId)?.Status == SalvageStatus.Collected)
                    inventory.State.Bag.Remove(target.Definition.inventoryItemId, 1);
                target.ResetPracticeTarget(world);
            }
            Physics.SyncTransforms();
            patch?.RefreshPublishedWorld();
            ResetCount++;
            inventory.Report("İstasyon sıfırlandı", changed: true);
            inventory.RequestSave();
        }
    }
}
