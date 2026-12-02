using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Boat drop-off: carried or floated salvage inside the box goes into the cargo hold exactly once.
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
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (world == null)
                return;

            Bounds bounds = area.bounds;
            foreach (SalvageObject item in world.Objects)
            {
                if (item == null || !item.isActiveAndEnabled || !bounds.Contains(item.transform.position))
                    continue;
                if (!world.Authority.TryDeliver(item.SalvageId))
                    continue;

                world.RecordDelivery(item);
                if (reporter == null)
                    foreach (SalvageCarrier carrier in world.Carriers)
                        if (carrier != null && carrier.TryGetComponent(out reporter))
                            break;
                if (reporter != null)
                {
                    string value = item.Definition.isStoryItem
                        ? "hikâye eşyası, satılamaz"
                        : $"tahmini değer {item.Definition.baseValue}, satış terminalinden sat";
                    string phase = item.HasLiftSockets ? "Teslim edildi" : "Kargoya alındı";
                    reporter.Report($"{phase}: {item.Definition.displayName} ({value})", changed: true);
                    reporter.RequestSave();
                }
            }
        }
    }
}
