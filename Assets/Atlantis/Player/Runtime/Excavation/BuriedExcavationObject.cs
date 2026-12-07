using System;
using System.Collections.Generic;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(-25)]
    [RequireComponent(typeof(SalvageObject), typeof(Collider))]
    public sealed class BuriedExcavationObject : MonoBehaviour, IMetalDetectorTarget
    {
        private const float ExposureThreshold = 0.6f;
        private const float CastSkin = 0.015f;
        private const float BlockedRetrySeconds = 0.5f;

        [SerializeField] private ExcavationSite site;
        [SerializeField] private ExcavationLoot loot;
        [SerializeField] private float authoredDepth;
        [SerializeField, Min(0.1f)] private float liftClearance = 1.5f;
        [SerializeField] private Bounds liftFootprint;
        [SerializeField] private bool requireFullClearance;
        [SerializeField] private GameObject surfaceSand;

        [SerializeField] private ExcavationRock[] coveringRocks;
        [SerializeField] private string legacyBuriedId;
        [SerializeField] private int legacyRequiredWork;

        private SalvageObject salvage;
        private Collider body;
        private static readonly RaycastHit[] ClearanceHits = new RaycastHit[32];
        private bool subscribed;
        private float pinpointAfter;

        public ExcavationSite Site => site;
#if UNITY_EDITOR || ATLANTIS_DEV
        internal bool DeveloperTransient { get; set; }
        internal Vector3 DeveloperAuthoredPosition { get; private set; }

        internal void RestoreDeveloperHome(SalvageObject item)
        {
            item.transform.position = DeveloperAuthoredPosition;
            item.ResetHomeToCurrentPosition();
        }
#endif
        public ExcavationLoot Loot => loot;
        public bool IsExposed { get; private set; }
        public string LegacyBuriedId => legacyBuriedId;
        public bool Pinpointed { get; private set; }
        public bool CanDetect => isActiveAndEnabled && !IsExposed;
        public SalvageDefinition Definition => salvage != null ? salvage.Definition : null;
        public float ExposureFraction { get; private set; }
        private Bounds ExposureBounds
        {
            get
            {
                if (liftFootprint.size == Vector3.zero)
                    return body.bounds;
                var bounds = new Bounds(transform.TransformPoint(liftFootprint.center), Vector3.zero);
                for (int x = -1; x <= 1; x += 2)
                for (int y = -1; y <= 1; y += 2)
                for (int z = -1; z <= 1; z += 2)
                    bounds.Encapsulate(transform.TransformPoint(liftFootprint.center +
                        Vector3.Scale(liftFootprint.extents, new Vector3(x, y, z))));
                return bounds;
            }
        }
        public float RemainingDepth(Vector3 surface) => Mathf.Max(0f, surface.y - body.bounds.max.y);
        public Vector3 DetectorPosition
        {
            get
            {
                Vector3 point = transform.position;
                return site != null && site.TryGroundHeight(point, out float y) ? new Vector3(point.x, y, point.z) : point;
            }
        }
        public void Pinpoint()
        {
            if (Time.time >= pinpointAfter)
                Pinpointed = true;
        }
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

        public void ConfigureLegacyDig(string id, int work)
        {
            legacyBuriedId = id;
            legacyRequiredWork = work;
        }

        public void ConfigureLiftFootprint(Bounds footprint, GameObject sand = null, bool fullClearance = false)
        {
            liftFootprint = footprint;
            surfaceSand = sand;
            requireFullClearance = fullClearance;
        }

        public static float LegacyDepth(float depth, int progress, int requiredWork) =>
            depth * (1f - Mathf.Clamp01(progress / (float)Mathf.Max(1, requiredWork)));

        // Keep work points in Expedition. Earned work removes the same fraction of the burial depth.
        public void ApplyLegacyDig(int progress, bool previouslyMoved)
        {
            if (string.IsNullOrEmpty(legacyBuriedId) || (progress <= 0 && !previouslyMoved))
                return;
            bool complete = previouslyMoved || progress >= legacyRequiredWork;
            float rise = authoredDepth - LegacyDepth(authoredDepth, progress, legacyRequiredWork);
            transform.position += Vector3.up * (complete ? authoredDepth + body.bounds.size.y : rise);
            salvage.ResetHomeToCurrentPosition();
            if (complete)
                site.MarkExposed(salvage.SalvageId);
        }

        private void Awake()
        {
            salvage = GetComponent<SalvageObject>();
            body = GetComponent<Collider>();
            if (loot != ExcavationLoot.None && site != null && site.Profile != null)
                transform.position += Vector3.down * (site.Profile.LootDepth(loot) - authoredDepth);
#if UNITY_EDITOR || ATLANTIS_DEV
            DeveloperAuthoredPosition = transform.position;
#endif
            salvage.enabled = salvage.HasLiftSockets;
            if (SalvageWorld.Find(gameObject.scene) is SalvageWorld world)
            {
                if (!string.IsNullOrEmpty(legacyBuriedId))
                    world.Expedition.RegisterDig(legacyBuriedId, legacyRequiredWork);
                world.RegisterDetector(this);
            }
        }

        private void OnEnable()
        {
            if (site == null || IsExposed)
                return;

            site.ChunksRebuilt += EvaluateChangedFootprint;
            subscribed = true;
            Evaluate();
        }

        private void OnDisable()
        {
            CancelInvoke(nameof(Evaluate));
            Unsubscribe();
        }

        private void OnDestroy() => SalvageWorld.Find(gameObject.scene)?.UnregisterDetector(this);

        internal void ResetPracticeBurial()
        {
            CancelInvoke(nameof(Evaluate));
            Unsubscribe();
            IsExposed = Pinpointed = false;
            ExposureFraction = 0f;
            if (surfaceSand != null)
                surfaceSand.SetActive(true);
            pinpointAfter = Time.time + 0.75f;
            salvage.enabled = salvage.HasLiftSockets;
            if (isActiveAndEnabled)
            {
                site.ChunksRebuilt += EvaluateChangedFootprint;
                subscribed = true;
            }
        }

        private void EvaluateChangedFootprint()
        {
            if (site.WasPublishedInCurrentRefresh(ClearanceFootprint(ExposureBounds, body.bounds)))
                Evaluate();
        }

        private static Bounds ClearanceFootprint(Bounds exposure, Bounds bodyFootprint)
        {
            // The authored exposure samples can cover less ground than the body sweep.
            exposure.Encapsulate(bodyFootprint);
            exposure.Expand(new Vector3(2f * CastSkin, 0f, 2f * CastSkin));
            return exposure;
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

            Bounds exposure = ExposureBounds;
            Bounds footprint = body.bounds;
            if (!site.Contains(exposure.center) || !site.IsPublished(ClearanceFootprint(exposure, footprint)))
                return;
            ExposureFraction = site.ExposedFraction(exposure, exposure.max.y);
            if (ExposureFraction < (requireFullClearance ? 1f : ExposureThreshold))
                return;

            float top = footprint.max.y;
            Vector3 halfExtents = new(footprint.extents.x, CastSkin, footprint.extents.z);
            Vector3 start = new(footprint.center.x, top + 2f * CastSkin, footprint.center.z);
            Vector3 end = start + Vector3.up * liftClearance;
            // The reverse sweep also checks the front faces of the heightfield above the chest.
            // The diver clearing or connecting a socket can be directly in the sweep.
            bool ignoreDiver = salvage.HasLiftSockets || (salvage.Definition.methods & SalvageTransport.Inventory) != 0;
            if (PathBlocked(start, halfExtents, Vector3.up, ignoreDiver) ||
                PathBlocked(end, halfExtents, Vector3.down, ignoreDiver))
            {
                // A blocker can move without any further digging or publication.
                CancelInvoke(nameof(Evaluate));
                Invoke(nameof(Evaluate), BlockedRetrySeconds);
                return;
            }

#if UNITY_EDITOR || ATLANTIS_DEV
            if (!DeveloperTransient)
#endif
                site.MarkExposed(id);
            Open();
            Revealed?.Invoke(new Vector3(footprint.center.x, top, footprint.center.z));
        }

        private bool PathBlocked(Vector3 start, Vector3 halfExtents, Vector3 direction, bool ignoreDiver)
        {
            if (!Physics.BoxCast(start, halfExtents, direction, out RaycastHit first, Quaternion.identity,
                    liftClearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return false;
            if (!ignoreDiver || !IsDiver(first.collider))
                return true;

            // Check for solids behind the diver as well.
            int count = Physics.BoxCastNonAlloc(start, halfExtents, direction, ClearanceHits, Quaternion.identity,
                liftClearance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            if (count == ClearanceHits.Length)
                return true;
            for (int i = 0; i < count; i++)
                if (!IsDiver(ClearanceHits[i].collider))
                    return true;
            return false;
        }

        private static bool IsDiver(Collider blocker) =>
            blocker is CharacterController && blocker.GetComponentInParent<PlayerInputReader>() != null;

        private void Open()
        {
            IsExposed = true;
            ExposureFraction = 1f;
            if (surfaceSand != null)
                surfaceSand.SetActive(false);
            salvage.enabled = true;
            CancelInvoke(nameof(Evaluate));
            Unsubscribe();
            // Next frame, after saved positions were applied: see LiftIfBuried.
            if (site.State.Locked)
                Invoke(nameof(LiftIfBuried), 0f);
        }

        internal void RestoreLegacyExposure()
        {
            site.MarkExposed(salvage.SalvageId);
            Open();
        }

        // A save from another region layout keeps the exposure but not the hole, and a saved drop spot may point
        // into the undug ground; the object is lifted onto the surface so it stays takeable.
        private void LiftIfBuried()
        {
            if (SalvageWorld.Find(gameObject.scene)?.Authority.Get(salvage.SalvageId)?.IsFloating == true)
                return;
            if (site.TryGroundHeight(body.bounds.center, out float ground) && body.bounds.min.y < ground)
                transform.position += Vector3.up * (ground - body.bounds.min.y);
            salvage.ResetGroundRest();
        }

        private void Unsubscribe()
        {
            if (!subscribed)
                return;
            site.ChunksRebuilt -= EvaluateChangedFootprint;
            subscribed = false;
        }
    }
}
