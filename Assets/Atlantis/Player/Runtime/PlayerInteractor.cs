using System;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private Transform view;
        [SerializeField, Min(0f)] private float range = 3f;

        private PlayerInventory inventory;

        public IInteractable Current { get; private set; }
        public string CurrentPrompt => Current?.GetPrompt(inventory) ?? string.Empty;

        private Transform View => view != null ? view : Camera.main?.transform;

        private void Awake() => inventory = GetComponent<PlayerInventory>();

        private void LateUpdate() => Current = FindTarget();

        private void OnDisable() => Current = null;

        public void Interact()
        {
            Current = FindTarget();
            if (inventory != null)
                Current?.Interact(inventory);
            Current = FindTarget();
        }

        internal bool IsInRange(Collider target)
        {
            Transform origin = View;
            return origin != null && target != null &&
                (target.ClosestPoint(origin.position) - origin.position).sqrMagnitude <= range * range;
        }

        private IInteractable FindTarget()
        {
            Transform origin = View;
            if (origin == null || inventory == null || !inventory.isActiveAndEnabled || !isActiveAndEnabled)
                return null;

            RaycastHit[] hits = Physics.RaycastAll(origin.position, origin.forward, range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide);
            Array.Sort(hits, (left, right) => left.distance.CompareTo(right.distance));

            foreach (RaycastHit hit in hits)
            {
                Collider collider = hit.collider;
                if (collider.transform.IsChildOf(transform))
                    continue;
                if (collider.GetComponentInParent<IInteractable>() is Behaviour target && target.isActiveAndEnabled)
                    return (IInteractable)target;
                if (!collider.isTrigger)
                    break;
            }

            return null;
        }
    }
}
