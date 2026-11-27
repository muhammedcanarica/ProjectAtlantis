using System;
using UnityEngine;

namespace Atlantis.Player
{
    [RequireComponent(typeof(SalvageObject), typeof(Collider))]
    public sealed class BuriedExcavationObject : MonoBehaviour
    {
        private const float ExposureThreshold = 0.6f;
        private const float CastSkin = 0.015f;

        [SerializeField] private ExcavationSite site;
        [SerializeField, Min(0.1f)] private float liftClearance = 1.5f;

        private SalvageObject salvage;
        private Collider body;
        private bool subscribed;

        public ExcavationSite Site => site;
        public bool IsExposed { get; private set; }
        public event Action<Vector3> Revealed;

        public void Configure(ExcavationSite region) => site = region;

        private void Awake()
        {
            salvage = GetComponent<SalvageObject>();
            body = GetComponent<Collider>();
            salvage.enabled = false;
        }

        private void OnEnable()
        {
            if (site == null || IsExposed)
                return;

            site.ChunksRebuilt += Evaluate;
            subscribed = true;
            Evaluate();
        }

        private void OnDisable() => Unsubscribe();

        private void Evaluate()
        {
            string id = salvage.SalvageId;
            if (site.IsExposed(id))
            {
                Open();
                return;
            }

            Bounds footprint = body.bounds;
            float top = footprint.max.y;
            if (!site.Contains(footprint.center) || !site.IsPublished(footprint) ||
                site.ExposedFraction(footprint, top) < ExposureThreshold)
                return;

            Vector3 halfExtents = new(footprint.extents.x, CastSkin, footprint.extents.z);
            Vector3 start = new(footprint.center.x, top + 2f * CastSkin, footprint.center.z);
            Vector3 end = start + Vector3.up * liftClearance;
            // The reverse sweep also checks the front faces of the heightfield above the chest.
            if (Physics.BoxCast(start, halfExtents, Vector3.up, Quaternion.identity, liftClearance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                Physics.BoxCast(end, halfExtents, Vector3.down, Quaternion.identity, liftClearance,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return;

            site.MarkExposed(id);
            Open();
            Revealed?.Invoke(new Vector3(footprint.center.x, top, footprint.center.z));
        }

        private void Open()
        {
            IsExposed = true;
            salvage.enabled = true;
            Unsubscribe();
        }

        private void Unsubscribe()
        {
            if (!subscribed)
                return;
            site.ChunksRebuilt -= Evaluate;
            subscribed = false;
        }
    }
}
