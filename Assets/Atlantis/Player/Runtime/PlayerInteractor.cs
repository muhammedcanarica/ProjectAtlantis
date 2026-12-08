using System;
using UnityEngine;

namespace Atlantis.Player
{
    public sealed class PlayerInteractor : MonoBehaviour
    {
        [SerializeField] private Transform view;
        [SerializeField, Min(0f)] private float range = 3f;

        private PlayerInventory inventory;

        private IInteractable current;
        private RaycastHit[] aimHits = new RaycastHit[16];
        private static readonly System.Collections.Generic.Comparer<RaycastHit> ByDistance =
            System.Collections.Generic.Comparer<RaycastHit>.Create((left, right) => left.distance.CompareTo(right.distance));

        public IInteractable Override { get; set; }
        public IInteractable Current => Override ?? current;
        public string CurrentPrompt => Current?.GetPrompt(inventory) ?? string.Empty;

        private Transform View => view != null ? view : Camera.main?.transform;

        private void Awake() => inventory = GetComponent<PlayerInventory>();

        private void LateUpdate() => current = Override == null ? FindTarget() : null;

        private void OnDisable() => current = null;

        public void Interact()
        {
            if (!isActiveAndEnabled)
                return;

            current = Override == null ? FindTarget() : null;
            if (inventory != null)
                Current?.Interact(inventory);
            current = Override == null ? FindTarget() : null;
        }

        internal bool TryUseResource()
        {
            if (Override != null || FindTarget() is not ResourceNode node)
                return false;
            node.Interact(inventory);
            return true;
        }

        public bool IsInRange(Collider target)
        {
            Transform origin = View;
            return origin != null && IsInRange(target, origin.position);
        }

        internal bool IsInRange(Collider target, Vector3 origin)
        {
            if (target == null)
                return false;

            Vector3 closest = target is CharacterController
                ? target.bounds.ClosestPoint(origin)
                : target.ClosestPoint(origin);
            return (closest - origin).sqrMagnitude <= range * range;
        }

        private IInteractable FindTarget()
        {
            Transform origin = View;
            if (origin == null || inventory == null || !inventory.isActiveAndEnabled || !isActiveAndEnabled)
                return null;

            int count;
            while ((count = Physics.RaycastNonAlloc(origin.position, origin.forward, aimHits, range,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Collide)) == aimHits.Length)
                Array.Resize(ref aimHits, aimHits.Length * 2);
            Array.Sort(aimHits, 0, count, ByDistance);

            for (int i = 0; i < count; i++)
            {
                Collider collider = aimHits[i].collider;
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
