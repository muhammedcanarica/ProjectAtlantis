using System;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    // Schema 3: only chunks that differ from the authored surface are stored, as millimetre drops per sample.
    [Serializable, DataContract]
    public sealed class ExcavationSaveData
    {
        [DataMember(IsRequired = true)]
        public string regionId;
        [DataMember(IsRequired = true)]
        public int gridVersion;
        // Older schema 3 saves omit these fields and belong to the unprofiled 1600 kg/m³ rule set.
        [DataMember]
        public string profileId;
        [DataMember]
        public int densityKgPerM3;
        [DataMember(IsRequired = true)]
        public long lastCommandId;
        // Gram rounding remainder (numerator units), so repeated small digs neither lose nor create mass.
        [DataMember(IsRequired = true)]
        public long remainder;
        [DataMember(IsRequired = true)]
        public long sedimentGrams;
        [DataMember(IsRequired = true)]
        public long depositedGrams;
        [DataMember]
        public long dispersedGrams;
        // Optional signed sub-millimetre vacuum remainders, sparse and sorted by global sample index.
        [DataMember(EmitDefaultValue = false)]
        public ExcavationVacuumRemainderSaveData[] vacuumRemainders;
        [DataMember]
        public string[] brokenRocks;
        [DataMember]
        public ExcavationRockSaveData[] damagedRocks;
        [DataMember(IsRequired = true)]
        public ExcavationChunkSaveData[] chunks;
        // Buried objects already uncovered far enough to be taken.
        [DataMember(IsRequired = true)]
        public string[] exposed;
    }

    [Serializable, DataContract]
    public struct ExcavationVacuumRemainderSaveData
    {
        [DataMember(IsRequired = true)]
        public int sampleIndex;
        [DataMember(IsRequired = true)]
        public double fractionMm;
    }

    [Serializable, DataContract]
    public sealed class ExcavationRockSaveData
    {
        [DataMember(IsRequired = true)]
        public string id;
        [DataMember(IsRequired = true)]
        public int hits;
    }

    [Serializable, DataContract]
    public sealed class ExcavationChunkSaveData
    {
        [DataMember(IsRequired = true)]
        public int chunkX;
        [DataMember(IsRequired = true)]
        public int chunkZ;
        [DataMember(IsRequired = true)]
        public int revision;
        [DataMember(IsRequired = true)]
        public int[] dropMm;
    }
}
