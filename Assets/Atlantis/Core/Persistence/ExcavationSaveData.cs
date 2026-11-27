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
        [DataMember(IsRequired = true)]
        public long lastCommandId;
        // Gram rounding remainder (numerator units), so repeated small digs neither lose nor create mass.
        [DataMember(IsRequired = true)]
        public long remainder;
        [DataMember(IsRequired = true)]
        public long sedimentGrams;
        [DataMember(IsRequired = true)]
        public long depositedGrams;
        [DataMember(IsRequired = true)]
        public ExcavationChunkSaveData[] chunks;
        // Buried objects already uncovered far enough to be taken.
        [DataMember(IsRequired = true)]
        public string[] exposed;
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
