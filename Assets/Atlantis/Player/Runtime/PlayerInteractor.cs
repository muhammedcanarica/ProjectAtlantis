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

        public void UseTool()
        {
            if (Override == null && FindTarget() is ResourceNode node)
                node.Interact(inventory);
        }

        public bool IsInRange(Collider target)
        {
            Transform origin = View;
            if (origin == null || target == null)
                return false;

            Vector3 closest = target is CharacterController
                ? target.bounds.ClosestPoint(origin.position)
                : target.ClosestPoint(origin.position);
            return (closest - origin.position).sqrMagnitude <= range * range;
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
