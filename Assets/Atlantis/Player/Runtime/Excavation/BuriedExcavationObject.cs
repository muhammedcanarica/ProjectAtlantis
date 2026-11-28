using System;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(-25)]
    [RequireComponent(typeof(SalvageObject), typeof(Collider))]
    public sealed class BuriedExcavationObject : MonoBehaviour
    {
        private const float ExposureThreshold = 0.6f;
        private const float CastSkin = 0.015f;
        private const float BlockedRetrySeconds = 0.5f;

        [SerializeField] private ExcavationSite site;
        [SerializeField] private ExcavationLoot loot;
        [SerializeField] private float authoredDepth;
        [SerializeField, Min(0.1f)] private float liftClearance = 1.5f;

        private SalvageObject salvage;
        private Collider body;
        private bool subscribed;

        public ExcavationSite Site => site;
        public ExcavationLoot Loot => loot;
        public bool IsExposed { get; private set; }
        public event Action<Vector3> Revealed;

        public void Configure(ExcavationSite region, ExcavationLoot kind = ExcavationLoot.None, float depth = 0f)
        {
            site = region;
            loot = kind;
            authoredDepth = depth;
        }

        private void Awake()
        {
            salvage = GetComponent<SalvageObject>();
            body = GetComponent<Collider>();
            if (loot != ExcavationLoot.None && site != null && site.Profile != null)
                transform.position += Vector3.down * (site.Profile.LootDepth(loot) - authoredDepth);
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

        private void OnDisable()
        {
            CancelInvoke(nameof(Evaluate));
            Unsubscribe();
        }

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
            {
                // Uncovered but blocked (diver, carried load): no further dig may come, so check again shortly.
                CancelInvoke(nameof(Evaluate));
                Invoke(nameof(Evaluate), BlockedRetrySeconds);
                return;
            }

            site.MarkExposed(id);
            Open();
            Revealed?.Invoke(new Vector3(footprint.center.x, top, footprint.center.z));
        }

        private void Open()
        {
            IsExposed = true;
            salvage.enabled = true;
            CancelInvoke(nameof(Evaluate));
            Unsubscribe();
            // Next frame, after saved positions were applied: see LiftIfBuried.
            if (site.State.Locked)
                Invoke(nameof(LiftIfBuried), 0f);
        }

        // A save from another region layout keeps the exposure but not the hole, and a saved drop spot may point
        // into the undug ground; the object is lifted onto the surface so it stays takeable.
        private void LiftIfBuried()
        {
            if (site.TryGroundHeight(body.bounds.center, out float ground) && body.bounds.min.y < ground)
                transform.position += Vector3.up * (ground - body.bounds.min.y);
            salvage.ResetGroundRest();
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
