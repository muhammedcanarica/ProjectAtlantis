using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [DefaultExecutionOrder(180)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SalvageCarrier))]
    public sealed class CarrySway : MonoBehaviour
    {
        private SalvageCarrier carrier;
        private PlayerSwimController swim;
        private SalvageObject current;
        private Transform model;
        private Quaternion restRotation;
        private float sway;

        private void Awake()
        {
            carrier = GetComponent<SalvageCarrier>();
            swim = GetComponent<PlayerSwimController>();
        }

        private void LateUpdate()
        {
            SalvageObject held = carrier.Held;
            SalvageWorld world = held != null ? SalvageWorld.Find(gameObject.scene) : null;
            SalvageRecord record = world != null ? world.Authority.Get(held.SalvageId) : null;
            if (record?.Status != SalvageStatus.Carried)
                held = null;
            if (held != current)
            {
                RestoreModel();
                current = held;
                // Let the current visual owner restore the base rotation before a co-carrier takes over.
                if (current != null && HasVisualOwner(world, current))
                    current = null;
                if (current != null)
                {
                    Transform candidate = current.transform.Find("Model");
                    if (candidate != null && candidate.GetComponentInChildren<Collider>(true) == null &&
                        candidate.GetComponentInChildren<Rigidbody>(true) == null)
                    {
                        model = candidate;
                        restRotation = model.localRotation;
                    }
                }
            }
            if (model == null)
                return;

            float speed = swim != null ? swim.Velocity.magnitude : 0f;
            sway = Mathf.MoveTowards(sway, Mathf.Clamp01(speed / 2.5f), Time.deltaTime * 3f);
            float phase = Time.time * 4.2f;
            model.localRotation = restRotation * Quaternion.Euler(
                Mathf.Sin(phase * 0.85f) * 1.8f * sway, 0f, Mathf.Sin(phase) * 2.7f * sway);
        }

        private void OnDisable() => RestoreModel();

        private bool HasVisualOwner(SalvageWorld world, SalvageObject item)
        {
            foreach (SalvageCarrier teammate in world.Carriers)
                if (teammate != null && teammate != carrier && teammate.TryGetComponent(out CarrySway other) &&
                    other.current == item && other.model != null)
                    return true;
            return false;
        }

        private void RestoreModel()
        {
            if (model != null)
                model.localRotation = restRotation;
            current = null;
            model = null;
            sway = 0f;
        }
    }
}
