using Atlantis.Core;
using UnityEngine;

namespace Atlantis.Player
{
    [DefaultExecutionOrder(150)]
    [RequireComponent(typeof(PlayerInventory))]
    public sealed class PlayerExploration : MonoBehaviour
    {
        [SerializeField] private string regionId = "region.coral_gardens";

        private PlayerInventory inventory;
        private PlayerVitals vitals;
        private VisitedCell? previousCell;

        public DiscoveryState Discovery { get; private set; } = new();
        public MapState Map { get; private set; } = new();
        public string RegionId => regionId;
        public float SurfaceY => vitals != null ? vitals.Vitals?.Settings.waterSurfaceY ?? 0f : 0f;
        public VisitedCell? CurrentCell => previousCell;
        public int DiscoveredCaves => Discovery.Locations.Count;
        public int CollectedTablets => Discovery.Findings.Count;

        private void Awake()
        {
            inventory = GetComponent<PlayerInventory>();
            vitals = GetComponent<PlayerVitals>();
        }

        private void LateUpdate()
        {
            Vector3 position = transform.position;
            float y = position.y - SurfaceY;
            if (!Map.TryGetCell(regionId, position.x, y, position.z, out VisitedCell cell) ||
                (previousCell.HasValue && previousCell.Value.Equals(cell)))
                return;

            previousCell = cell;
            Map.Visit(cell);
        }

        public bool MarkSignal(string id)
        {
            bool discovered = Discovery.MarkSignal(id);
            if (discovered)
                inventory.RequestSave();
            return discovered;
        }

        public void Discover(ExplorationSite site)
        {
            if (!site.IsAvailableTo(this) || !Discovery.DiscoverLocation(site.LocationId))
                return;

            Discovery.AddJournalEntry(site.JournalEntryId);
            inventory.Report($"Keşfedildi: {site.DisplayName}");
            inventory.RequestSave();
        }

        public bool CollectTablet(string findingId, string displayName, string journalEntryId)
        {
            if (!Discovery.CollectFinding(findingId))
                return false;

            Discovery.AddJournalEntry(journalEntryId);
            inventory.Report($"Günlüğe eklendi: {displayName}");
            inventory.RequestSave();
            return true;
        }

        public void PlaceMarker()
        {
            Vector3 position = transform.position;
            bool added = Map.TryAddMarker(regionId, position.x, position.y - SurfaceY, position.z, out string reason);
            inventory.Report(added ? $"Kişisel işaret {Map.Markers.Count}/{MapState.MarkerLimit} eklendi" : reason);
        }

        public ExplorationSaveData ToSaveData() => Map.ToSaveData(Discovery.ToSaveData());

        public void LoadSaveData(ExplorationSaveData data)
        {
            Discovery = DiscoveryState.FromSaveData(data);
            Map = MapState.FromSaveData(data, Map.DepthLayerSize);
            previousCell = null;
        }
    }
}
