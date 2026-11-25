using System;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    [Serializable, DataContract]
    public sealed class ExplorationSaveData
    {
        [DataMember(IsRequired = true)]
        public string[] signals;
        [DataMember(IsRequired = true)]
        public string[] locations;
        [DataMember(IsRequired = true)]
        public string[] findings;
        [DataMember(IsRequired = true)]
        public string[] journalEntries;
        [DataMember(IsRequired = true)]
        public VisitedCell[] cells;
        [DataMember(IsRequired = true)]
        public MapMarker[] markers;
    }

    [Serializable, DataContract]
    public struct VisitedCell : IEquatable<VisitedCell>
    {
        [DataMember(IsRequired = true)]
        public string regionId;
        [DataMember(IsRequired = true)]
        public int depthLayer;
        [DataMember(IsRequired = true)]
        public int x;
        [DataMember(IsRequired = true)]
        public int z;

        public bool Equals(VisitedCell other) =>
            regionId == other.regionId && depthLayer == other.depthLayer && x == other.x && z == other.z;

        public override bool Equals(object obj) => obj is VisitedCell other && Equals(other);
        public override int GetHashCode() => HashCode.Combine(regionId, depthLayer, x, z);
    }

    [Serializable, DataContract]
    public struct MapMarker
    {
        [DataMember(IsRequired = true)]
        public string regionId;
        [DataMember(IsRequired = true)]
        public float x;
        [DataMember(IsRequired = true)]
        public float y;
        [DataMember(IsRequired = true)]
        public float z;
    }
}
