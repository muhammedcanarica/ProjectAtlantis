using System;

namespace Atlantis.Core
{
    [Serializable]
    public sealed class ExplorationSaveData
    {
        public string[] signals;
        public string[] locations;
        public string[] findings;
        public string[] journalEntries;
        public VisitedCell[] cells;
        public MapMarker[] markers;
    }

    [Serializable]
    public struct VisitedCell : IEquatable<VisitedCell>
    {
        public string regionId;
        public int depthLayer;
        public int x;
        public int z;

        public bool Equals(VisitedCell other) =>
            regionId == other.regionId && depthLayer == other.depthLayer && x == other.x && z == other.z;

        public override bool Equals(object obj) => obj is VisitedCell other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(regionId, depthLayer, x, z);
    }

    [Serializable]
    public struct MapMarker
    {
        public string regionId;
        public float x;
        public float y;
        public float z;
    }
}
