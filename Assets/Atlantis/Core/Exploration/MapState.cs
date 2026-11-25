using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public sealed class MapState
    {
        public const int CellSize = 25;
        public const int MarkerLimit = 5;
        public const float DefaultDepthLayerSize = 10f;

        private readonly HashSet<VisitedCell> visited = new();
        private readonly List<VisitedCell> cells = new();
        private readonly List<MapMarker> markers = new();

        public float DepthLayerSize { get; }
        public IReadOnlyCollection<VisitedCell> VisitedCells { get; }
        public IReadOnlyList<MapMarker> Markers { get; }
        public int Revision { get; private set; }

        public MapState(float depthLayerSize = DefaultDepthLayerSize)
        {
            if (!float.IsFinite(depthLayerSize) || depthLayerSize <= 0f)
                throw new ArgumentOutOfRangeException(nameof(depthLayerSize));

            DepthLayerSize = depthLayerSize;
            VisitedCells = cells.AsReadOnly();
            Markers = markers.AsReadOnly();
        }

        // Y is relative to the water surface.
        public bool TryGetCell(string regionId, float x, float y, float z, out VisitedCell cell)
        {
            cell = new VisitedCell { regionId = regionId };
            return IsValidRegion(regionId) &&
                TryFloor(x, CellSize, out cell.x) &&
                TryFloor(z, CellSize, out cell.z) &&
                TryFloor(Math.Max(0f, -y), DepthLayerSize, out cell.depthLayer) &&
                float.IsFinite(y);
        }

        public bool Visit(string regionId, float x, float y, float z) =>
            TryGetCell(regionId, x, y, z, out VisitedCell cell) && VisitCell(cell);

        public bool Visit(VisitedCell cell) =>
            IsValidRegion(cell.regionId) && cell.depthLayer >= 0 && VisitCell(cell);

        public bool HasVisited(VisitedCell cell) => visited.Contains(cell);

        public bool TryAddMarker(string regionId, float x, float y, float z, out string reason)
        {
            if (markers.Count >= MarkerLimit)
            {
                reason = "Kişisel işaret sınırı dolu";
                return false;
            }

            if (!TryGetCell(regionId, x, y, z, out _))
            {
                reason = "İşaret konumu geçersiz";
                return false;
            }

            markers.Add(new MapMarker { regionId = regionId, x = x, y = y, z = z });
            Revision++;
            reason = string.Empty;
            return true;
        }

        public ExplorationSaveData ToSaveData(ExplorationSaveData data = null)
        {
            data ??= new ExplorationSaveData();
            data.cells = cells.ToArray();
            data.markers = markers.ToArray();
            return data;
        }

        public static MapState FromSaveData(ExplorationSaveData data, float depthLayerSize = DefaultDepthLayerSize)
        {
            var state = new MapState(depthLayerSize);
            foreach (VisitedCell cell in data?.cells ?? Array.Empty<VisitedCell>())
                state.Visit(cell);

            foreach (MapMarker marker in data?.markers ?? Array.Empty<MapMarker>())
            {
                if (state.markers.Count == MarkerLimit)
                    break;
                state.TryAddMarker(marker.regionId, marker.x, marker.y, marker.z, out _);
            }

            return state;
        }

        private bool VisitCell(VisitedCell cell)
        {
            if (!visited.Add(cell))
                return false;

            cells.Add(cell);
            Revision++;
            return true;
        }

        private static bool IsValidRegion(string id) => !string.IsNullOrWhiteSpace(id) && id.Trim() == id;

        private static bool TryFloor(float value, float size, out int index)
        {
            double floor = Math.Floor((double)value / size);
            if (floor >= int.MinValue && floor <= int.MaxValue)
            {
                index = (int)floor;
                return true;
            }

            index = 0;
            return false;
        }
    }
}
