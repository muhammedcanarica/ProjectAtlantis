using System;
using System.Collections.Generic;
using Atlantis.Core;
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

        [SerializeField] private ExcavationRock[] coveringRocks;

        private SalvageObject salvage;
        private Collider body;
        private bool subscribed;

        public ExcavationSite Site => site;
        public ExcavationLoot Loot => loot;
        public bool IsExposed { get; private set; }
        public event Action<Vector3> Revealed;

        internal bool MatchesSavedCovers(HashSet<string> exposed, HashSet<string> broken)
        {
            if (coveringRocks == null || !exposed.Contains(GetComponent<SalvageObject>().SalvageId))
                return true;
            foreach (ExcavationRock rock in coveringRocks)
                if (rock != null && !broken.Contains(rock.Id))
                    return false;
            return true;
        }

        public void Configure(ExcavationSite region, ExcavationLoot kind = ExcavationLoot.None, float depth = 0f,
            ExcavationRock[] covers = null)
        {
            site = region;
            loot = kind;
            authoredDepth = depth;
            coveringRocks = covers;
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
            if (coveringRocks != null)
                foreach (ExcavationRock rock in coveringRocks)
                    if (rock != null && rock.gameObject.activeSelf)
                        return;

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
            bool goesInBag = (salvage.Definition.methods & SalvageTransport.Inventory) != 0;
            if (PathBlocked(start, halfExtents, Vector3.up, goesInBag) ||
                PathBlocked(end, halfExtents, Vector3.down, goesInBag))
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

        private bool PathBlocked(Vector3 start, Vector3 halfExtents, Vector3 direction, bool goesInBag)
        {
            if (!Physics.BoxCast(start, halfExtents, direction, out RaycastHit first, Quaternion.identity,
                    liftClearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            if (!goesInBag || !IsDiver(first.collider))
                return true;

            // A diver hovering over a hand pickup does not need space to lift a physical load.
            // Other solids still block the path, including anything behind the diver.
            foreach (RaycastHit hit in Physics.BoxCastAll(start, halfExtents, direction, Quaternion.identity,
                         liftClearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                if (!IsDiver(hit.collider))
                    return true;
            return false;
        }

        private static bool IsDiver(Collider blocker) =>
            blocker is CharacterController && blocker.GetComponentInParent<PlayerInputReader>() != null;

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
