using System;
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    // Only chunks that differ from the authored surface are stored, as millimetre drops per sample.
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
        // Schema 3 balances are read during migration. Schema 4 keeps the balance on the player.
        [DataMember]
        public long sedimentGrams;
        [DataMember]
        public long depositedGrams;
        [DataMember]
        public long dispersedGrams;
        [DataMember]
        public long removedGrams;
        // Zero means schema 3 did not record the old layout's sample spacing.
        [DataMember]
        public int sampleSpacingMm;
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
    public sealed class SedimentSaveData
    {
        [DataMember] public long carriedGrams;
        [DataMember] public long depositedGrams;
        [DataMember] public long dispersedGrams;

        public static bool Balances(ExcavationSaveData[] regions, SedimentSaveData stock)
        {
            long removed = 0, dispersed = 0;
            var ids = new HashSet<string>(StringComparer.Ordinal);
            try
            {
                foreach (var region in regions ?? Array.Empty<ExcavationSaveData>())
                {
                    if (region == null || string.IsNullOrWhiteSpace(region.regionId) || !ids.Add(region.regionId) ||
                        region.gridVersion <= 0 || region.chunks == null || region.exposed == null ||
                        region.sedimentGrams != 0 || region.depositedGrams != 0 ||
                        region.dispersedGrams < 0 || region.removedGrams < region.dispersedGrams ||
                        !ValidRegionMass(region))
                        return false;
                    removed = checked(removed + region.removedGrams);
                    dispersed = checked(dispersed + region.dispersedGrams);
                }
            }
            catch (OverflowException)
            {
                return false;
            }

            stock ??= new SedimentSaveData();
            return stock.carriedGrams >= 0 && stock.depositedGrams >= 0 && stock.dispersedGrams == dispersed &&
                stock.carriedGrams <= removed - dispersed &&
                stock.depositedGrams == removed - dispersed - stock.carriedGrams;
        }

        private static bool ValidRegionMass(ExcavationSaveData region)
        {
            if (region.sampleSpacingMm < 0 || region.remainder < 0 ||
                region.remainder >= ExcavationState.GramDenominator)
                return false;

            // Migrated blocks may need their original layout to validate the geometry. Keep the old ledger
            // until that layout is available. New blocks carry enough information to audit pending mass.
            if (region.sampleSpacingMm == 0)
                return true;

            int density = region.densityKgPerM3;
            if (density <= 0)
                return false;
            const int cells = ExcavationGrid.ChunkCells;
            const int samples = cells + 1;
            var chunks = new Dictionary<(int x, int z), ExcavationChunkSaveData>();
            foreach (var chunk in region.chunks)
                if (chunk?.dropMm?.Length != samples * samples || chunk.chunkX < 0 || chunk.chunkZ < 0 ||
                    !chunks.TryAdd((chunk.chunkX, chunk.chunkZ), chunk))
                    return false;

            long uniqueDrops = 0;
            foreach (var chunk in region.chunks)
            {
                int cx = chunk.chunkX, cz = chunk.chunkZ;
                for (int z = 0; z <= cells; z++)
                for (int x = 0; x <= cells; x++)
                {
                    int drop = chunk.dropMm[z * samples + x];
                    if (drop < 0)
                        return false;
                    int dx = x == 0 ? -1 : x == cells ? 1 : 0;
                    int dz = z == 0 ? -1 : z == cells ? 1 : 0;
                    int otherX = x == 0 ? cells : 0, otherZ = z == 0 ? cells : 0;
                    if ((dx != 0 && !Agrees(cx + dx, cz, otherX, z, drop)) ||
                        (dz != 0 && !Agrees(cx, cz + dz, x, otherZ, drop)) ||
                        (dx != 0 && dz != 0 && !Agrees(cx + dx, cz + dz, otherX, otherZ, drop)))
                        return false;
                    // Shared copies are checked above. Count each sample once in its canonical chunk.
                    if (x > 0 && z > 0)
                        uniqueDrops = checked(uniqueDrops + drop);
                }
            }

            long numerator = checked(6 * uniqueDrops * region.sampleSpacingMm * region.sampleSpacingMm * density);
            return region.removedGrams == numerator / ExcavationState.GramDenominator &&
                region.remainder == numerator % ExcavationState.GramDenominator;

            bool Agrees(int cx, int cz, int x, int z, int drop) =>
                chunks.TryGetValue((cx, cz), out var neighbour) ? neighbour.dropMm[z * samples + x] == drop : drop == 0;
        }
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
