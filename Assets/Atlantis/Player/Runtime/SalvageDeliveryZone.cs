using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Temporary boat drop-off: carried or floated salvage inside the box is recovered exactly once.
    [RequireComponent(typeof(BoxCollider))]
    public sealed class SalvageDeliveryZone : MonoBehaviour
    {
        private BoxCollider area;
        private PlayerInventory reporter;

        private void Awake()
        {
            area = GetComponent<BoxCollider>();
            area.isTrigger = true;
        }

        private void Update()
        {
            SalvageWorld world = SalvageWorld.Find();
            if (world == null)
                return;

            Bounds bounds = area.bounds;
            foreach (SalvageObject item in world.Objects)
            {
                if (item == null || !item.isActiveAndEnabled || !bounds.Contains(item.transform.position))
                    continue;
                if (!world.Authority.TryDeliver(item.SalvageId))
                    continue;

                world.RecordDelivery(item.Definition);
                reporter ??= FindFirstObjectByType<PlayerInventory>();
                if (reporter != null)
                {
                    string value = item.Definition.isStoryItem ? "hikâye eşyası kaydedildi" : $"+{item.Definition.baseValue}";
                    reporter.Report($"Tekneye teslim edildi: {item.Definition.displayName} ({value})");
                    reporter.RequestSave();
                }
            }
        }
    }
}
