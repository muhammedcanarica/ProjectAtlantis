using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // ATL-C04: shows the ship model of the current ship level in place of the authored boat. The operation
    // platform, stations and the delivery shell stay where they are, so every interaction keeps working.
    public sealed class ShipGrowthVisual : MonoBehaviour
    {
        private Transform anchor;
        private ShipGrowthDefinition ship;
        private OperationEconomy economy;
        private GameObject model;

        public int ShownLevel { get; private set; }
        public GameObject Model => model;

        internal void Initialize(Transform authoredBoat, ShipGrowthDefinition definition, OperationEconomy operation)
        {
            anchor = authoredBoat;
            ship = definition;
            economy = operation;
            foreach (var renderer in authoredBoat.GetComponentsInChildren<Renderer>(true))
                renderer.enabled = false;
            economy.Changed += Refresh;
            Refresh();
        }

        private void Refresh()
        {
            int level = ship.Level(economy);
            if (level == ShownLevel && model != null)
                return;
            GameObject prefab = ship.At(level)?.prefab;
            if (prefab == null)
                return;
            if (model != null)
                Destroy(model);
            // Keep the model root's own import rotation (FBX axis conversion) under the boat's heading.
            model = Instantiate(prefab, anchor.position, anchor.rotation * prefab.transform.rotation, transform);
            model.name = $"Ship L{level}";
            // Scenery like the authored boat: divers surface beside and under it, so it never traps them.
            foreach (var collider in model.GetComponentsInChildren<Collider>(true))
                Destroy(collider);
            ShownLevel = level;
        }

        // After an upgrade the bigger hull may enclose a diver who surfaced beside the old boat.
        public bool MovePlayerOutOfHull(PlayerInventory actor)
        {
            Refresh();
            if (actor == null || model == null)
                return false;
            Bounds hull = default;
            bool any = false;
            foreach (var renderer in model.GetComponentsInChildren<Renderer>())
            {
                if (!any)
                    hull = renderer.bounds;
                else
                    hull.Encapsulate(renderer.bounds);
                any = true;
            }
            hull.Expand(0.8f);
            Vector3 position = actor.transform.position;
            if (!any || !hull.Contains(position) || InPlatformClearance(position))
                return false;
            // The boat checkpoint stands on the operation platform, which every hull leaves clear.
            var refill = transform.GetComponentInChildren<RefillZone>();
            Vector3 safe = refill != null ? refill.RespawnPoint.position : anchor.position + Vector3.down * 1.2f;
            var controller = actor.GetComponent<CharacterController>();
            bool enabled = controller != null && controller.enabled;
            if (enabled)
                controller.enabled = false;
            actor.transform.position = safe;
            if (enabled)
                controller.enabled = true;
            Physics.SyncTransforms();
            return true;
        }

        // Every ship model leaves the 5.92 × 5.12 m operation platform column below the waterline empty
        // (Art/Ships/README.md), so a diver there is under the hull, not inside it.
        public bool InPlatformClearance(Vector3 position)
        {
            Vector3 local = anchor.InverseTransformPoint(position);
            return local.y < 0f && Mathf.Abs(local.x) < 2.96f && Mathf.Abs(local.z) < 2.56f;
        }

        private void OnDestroy()
        {
            if (economy != null)
                economy.Changed -= Refresh;
        }
    }
}
