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
#if UNITY_EDITOR || ATLANTIS_DEV
        [DataMember(EmitDefaultValue = false)]
        public long developerSupplyGrams;
#endif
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
    public sealed class CompanionSedimentSaveData
    {
        [DataMember(IsRequired = true)] public string creatureId;
        [DataMember(IsRequired = true)] public long grams;
        // The same regional gram amounts the player's stock needs for mineral processing.
        [DataMember(IsRequired = true)] public SedimentRegionMass[] regions;
    }

    [Serializable, DataContract]
    public sealed class SedimentSaveData
    {
        [DataMember] public long carriedGrams;
        [DataMember] public long depositedGrams;
        [DataMember] public long dispersedGrams;
        [DataMember(EmitDefaultValue = false)] public SedimentRegionMass[] carriedRegions;

        public static bool Balances(ExcavationSaveData[] regions, SedimentSaveData stock,
            SedimentProcessingSaveData processing = null, bool allowDeveloperSupply = false,
            CompanionSedimentSaveData[] companions = null)
        {
            long removed = 0, dispersed = 0;
            var availableByRegion = new Dictionary<string, long>(StringComparer.Ordinal);
            try
            {
                foreach (var region in regions ?? Array.Empty<ExcavationSaveData>())
                {
                    if (region == null || string.IsNullOrWhiteSpace(region.regionId) ||
                        region.gridVersion <= 0 || region.chunks == null || region.exposed == null ||
                        region.sedimentGrams != 0 || region.depositedGrams != 0 ||
                        region.dispersedGrams < 0 || region.removedGrams < region.dispersedGrams ||
                        !ValidRegionMass(region))
                        return false;
                    long supply = 0;
#if UNITY_EDITOR || ATLANTIS_DEV
                    supply = region.developerSupplyGrams;
                    if (supply < 0 || (supply != 0 && !allowDeveloperSupply))
                        return false;
#endif
                    if (!availableByRegion.TryAdd(region.regionId, checked(region.removedGrams - region.dispersedGrams + supply)))
                        return false;
                    removed = checked(removed + region.removedGrams + supply);
                    dispersed = checked(dispersed + region.dispersedGrams);
                }

                stock ??= new SedimentSaveData();
                if (stock.carriedGrams < 0 || stock.depositedGrams < 0 || stock.dispersedGrams != dispersed)
                    return false;
                if (stock.carriedRegions?.Length > 0 &&
                    (!ValidMasses(stock.carriedRegions, availableByRegion, out long carried) || carried != stock.carriedGrams))
                    return false;

                long total = checked(stock.carriedGrams + stock.depositedGrams);
                foreach (var companion in companions ?? Array.Empty<CompanionSedimentSaveData>())
                {
                    if (companion?.regions == null || companion.grams <= 0 ||
                        !ValidMasses(companion.regions, availableByRegion, out long grams) || grams != companion.grams)
                        return false;
                    total = checked(total + grams);
                }
                if (!SedimentProcessingSaveData.IsEmpty(processing))
                {
                    if (processing.regions == null ||
                        (stock.carriedGrams > 0 && (stock.carriedRegions == null || stock.carriedRegions.Length == 0)))
                        return false;
                    var committed = new Dictionary<string, long>(StringComparer.Ordinal);
                    foreach (var region in processing.regions)
                    {
                        if (region == null || string.IsNullOrWhiteSpace(region.regionId) ||
                            region.rawGrams < 0 || region.committedGrams < 0 ||
                            !committed.TryAdd(region.regionId, region.committedGrams))
                            return false;
                        long mass = checked(region.rawGrams + region.committedGrams);
                        if (!availableByRegion.TryGetValue(region.regionId, out long available) || mass > available)
                            return false;
                        total = checked(total + mass);
                    }
                    var reserved = new Dictionary<string, (long Start, long End)>(StringComparer.Ordinal);
                    if (!ValidBatch(processing.manual, committed, reserved) ||
                        !ValidBatch(processing.sluice, committed, reserved))
                        return false;
                }
                return total == removed - dispersed;
            }
            catch (OverflowException)
            {
                return false;
            }
        }

        private static bool ValidBatch(SedimentBatchSaveData batch, Dictionary<string, long> committed,
            Dictionary<string, (long Start, long End)> reserved)
        {
            if (SedimentBatchSaveData.IsEmpty(batch))
                return true;
            if (!double.IsFinite(batch.elapsed) || !double.IsFinite(batch.duration) || batch.duration <= 0 ||
                batch.elapsed < 0 || batch.elapsed > batch.duration || batch.input == null || batch.input.Length == 0)
                return false;

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in batch.input)
            {
                if (string.IsNullOrWhiteSpace(source.regionId) || !seen.Add(source.regionId) ||
                    !committed.TryGetValue(source.regionId, out long limit) ||
                    source.startGrams < 0 || source.startGrams > limit ||
                    source.grams <= 0 || source.grams > limit - source.startGrams)
                    return false;

                long end = source.startGrams + source.grams;
                if (reserved.TryGetValue(source.regionId, out var range) &&
                    source.startGrams < range.End && range.Start < end)
                    return false;
                reserved.TryAdd(source.regionId, (source.startGrams, end));
            }
            return true;
        }

        private static bool ValidMasses(SedimentRegionMass[] masses, Dictionary<string, long> availableByRegion,
            out long total)
        {
            total = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var mass in masses)
            {
                if (string.IsNullOrWhiteSpace(mass.regionId) || !seen.Add(mass.regionId) || mass.grams <= 0 ||
                    !availableByRegion.TryGetValue(mass.regionId, out long available) || mass.grams > available)
                    return false;
                availableByRegion[mass.regionId] = available - mass.grams;
                total = checked(total + mass.grams);
            }
            return true;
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
