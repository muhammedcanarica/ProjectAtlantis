using System.Collections.Generic;
using System.Linq;
using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    // Scene anchor of a point of interest. Its children are what it holds: salvage, buried digs and a clue pickup.
    // A diver inside the radius discovers it; once everything is recovered it counts as completed.
    [DefaultExecutionOrder(-50)]
    public sealed class PointOfInterest : MonoBehaviour
    {
        [SerializeField] private PointOfInterestDefinition definition;
        [Tooltip("Atlantis clue found here, if any.")]
        [SerializeField] private ClueDefinition clue;
        [SerializeField, Min(1f)] private float discoveryRadius = 14f;

        private float nextCheck;

        public PointOfInterestDefinition Definition => definition;
        public ClueDefinition Clue => clue;
        public float DiscoveryRadius => discoveryRadius;
        public string Id => definition != null ? definition.id : null;

        public void Configure(PointOfInterestDefinition point, ClueDefinition foundHere, float radius)
        {
            definition = point;
            clue = foundHere;
            discoveryRadius = radius;
        }

        private void Awake()
        {
            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            if (definition == null || string.IsNullOrWhiteSpace(definition.id) || world == null)
            {
                Debug.LogError("PointOfInterest needs a definition and a SalvageWorld.", this);
                enabled = false;
                return;
            }
            world.Register(this);
        }

        internal static PoiRule Rule(PointOfInterestDefinition point) =>
            new(point.id, point.requiredClue != null ? point.requiredClue.id : null, point.startsLocated);

        internal static ClueRule Rule(ClueDefinition found, string poiId) => new(found.id, poiId,
            (found.requiredClues ?? new ClueDefinition[0]).Where(item => item != null).Select(item => item.id).ToArray(),
            (found.unlocks ?? new PointOfInterestDefinition[0]).Where(item => item != null).Select(item => item.id).ToArray());

        private void Update()
        {
            if (Time.time < nextCheck)
                return;
            nextCheck = Time.time + 0.25f;

            SalvageWorld world = SalvageWorld.Find(gameObject.scene);
            ExpeditionState expedition = world.Expedition;
            PoiStatus status = expedition.Status(Id);
            if (status < PoiStatus.Discovered && expedition.IsUnlocked(Id) && NearestDiver() is { } diver &&
                expedition.TryDiscover(Id) == ExpeditionResult.Success)
            {
                if (definition.kind == PoiKind.Shipwreck)
                    world.Goals.Mark("wreck");
                Announce(diver, $"Keşfedildi: {definition.displayName} ({definition.KindLabel})");
            }
            else if (status == PoiStatus.Discovered && IsCleared(world) &&
                     expedition.TryComplete(Id) == ExpeditionResult.Success)
                Announce(NearestDiver(), $"Keşif tamamlandı: {definition.displayName}");
        }

        // Everything held here has left the world, every dig is done and the clue (if any) was found.
        public bool IsCleared(SalvageWorld world)
        {
            if (clue != null && !world.Expedition.HasClue(clue.id))
                return false;
            foreach (BuriedSalvage buried in GetComponentsInChildren<BuriedSalvage>(true))
                if (!world.Expedition.IsExcavated(buried.BuriedId))
                    return false;
            // Renewable spawn-point loot never blocks completion.
            foreach (SalvageObject item in GetComponentsInChildren<SalvageObject>(true))
                if (!item.Spawned && world.Authority.Get(item.SalvageId) is not { IsGone: true })
                    return false;
            return true;
        }

        public (int Recovered, int Total) Progress(SalvageWorld world)
        {
            SalvageObject[] items = GetComponentsInChildren<SalvageObject>(true).Where(item => !item.Spawned).ToArray();
            int recovered = items.Count(item => world.Authority.Get(item.SalvageId) is { IsGone: true });
            return (recovered, items.Length);
        }

        private PlayerInventory NearestDiver()
        {
            float limit = discoveryRadius * discoveryRadius;
            foreach (SalvageCarrier carrier in SalvageWorld.Find(gameObject.scene).Carriers)
                if (carrier.isActiveAndEnabled && carrier.TryGetComponent(out PlayerInventory diver) &&
                    (diver.transform.position - transform.position).sqrMagnitude <= limit)
                    return diver;
            return null;
        }

        private static void Announce(PlayerInventory diver, string message)
        {
            if (diver == null)
                return;
            diver.Report(message, changed: true);
            diver.RequestSave();
        }
    }
}
