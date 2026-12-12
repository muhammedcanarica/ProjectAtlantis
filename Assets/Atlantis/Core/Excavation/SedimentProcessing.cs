using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.Serialization;

namespace Atlantis.Core
{
    public enum SedimentStation { Manual, Sluice }

    public readonly struct SedimentYield
    {
        public SedimentYield(string itemId, int unitsPerKiloLitre)
        {
            ItemId = itemId;
            UnitsPerKiloLitre = unitsPerKiloLitre;
        }

        public string ItemId { get; }
        public int UnitsPerKiloLitre { get; }
    }

    public sealed class SedimentDistribution
    {
        private const int PerMille = 1000;
        private readonly int retainedPermille, density;
        private readonly SedimentYield[] yields;

        public SedimentDistribution(int density, int wastePermille, SedimentYield[] yields)
        {
            if (density <= 0 || wastePermille is < 0 or > PerMille || yields == null ||
                yields.Any(yield => string.IsNullOrWhiteSpace(yield.ItemId) || yield.UnitsPerKiloLitre < 0) ||
                yields.Select(yield => yield.ItemId).Distinct(StringComparer.Ordinal).Count() != yields.Length)
                throw new ArgumentException("Invalid sediment distribution.");

            this.density = density;
            retainedPermille = PerMille - wastePermille;
            this.yields = yields.ToArray();
        }

        internal void AddOutputs(int seed, string regionId, long start, long end, Dictionary<string, int> outputs)
        {
            long denominator = (long)density * 1000 * PerMille;
            foreach (SedimentYield yield in yields)
            {
                long offset = StableHash(seed, regionId, yield.ItemId) % denominator;
                decimal rate = (decimal)retainedPermille * yield.UnitsPerKiloLitre;
                decimal Units(long grams)
                {
                    // Split the quotient before multiplication to retain exact integer arithmetic for long saves.
                    long blocks = grams / denominator;
                    long remainder = grams % denominator;
                    decimal numerator = remainder * rate + offset;
                    return blocks * rate + (numerator - numerator % denominator) / denominator;
                }

                int count = checked((int)(Units(end) - Units(start)));
                if (count > 0)
                    outputs[yield.ItemId] = checked(outputs.GetValueOrDefault(yield.ItemId) + count);
            }
        }

        private static long StableHash(int seed, string regionId, string itemId)
        {
            unchecked
            {
                ulong hash = (14695981039346656037UL ^ (uint)seed) * 1099511628211UL;
                foreach (char value in regionId)
                    hash = (hash ^ value) * 1099511628211UL;
                hash *= 1099511628211UL;
                foreach (char value in itemId)
                    hash = (hash ^ value) * 1099511628211UL;
                return (long)(hash & long.MaxValue);
            }
        }
    }

    // Each region's cumulative input is the cursor in its seeded yield table. Adjacent ranges
    // telescope at any batch size. A running machine reserves its range and outputs together.
    public sealed class SedimentProcessing
    {
        public const int RateRule = 1;
        private readonly SortedDictionary<string, SedimentProcessingRegion> regions = new(StringComparer.Ordinal);
        private int seed;
        private long manualCollectedThrough, sluiceCollectedThrough;
        private bool drainingLegacyRaw;

        public SedimentProcessing(long capacityGrams, int seed)
        {
            CapacityGrams = capacityGrams > 0 ? capacityGrams : throw new ArgumentOutOfRangeException(nameof(capacityGrams));
            this.seed = seed;
        }

        public long CapacityGrams { get; }
        public long RawGrams { get; private set; }
        public long InProcessGrams => RunningMass(Manual) + RunningMass(Sluice);
        public long ProcessedGrams => regions.Values.Sum(region => region.committedGrams) - InProcessGrams;
        public SedimentBatchSaveData Manual { get; private set; }
        public SedimentBatchSaveData Sluice { get; private set; }

        public SedimentBatchSaveData Batch(SedimentStation station) => station == SedimentStation.Manual ? Manual : Sluice;

        public long Deposit(SedimentStock stock)
        {
            long free = CapacityGrams - RawGrams;
            if (free <= 0 || stock.Grams == 0)
                return 0;

            long moved = 0;
            foreach (var carried in stock.CaptureRegions())
            {
                long grams = Math.Min(free - moved, carried.grams);
                if (grams == 0)
                    break;
                if (!regions.TryGetValue(carried.regionId, out var region))
                    regions.Add(carried.regionId, region = new SedimentProcessingRegion { regionId = carried.regionId });
                stock.Take(carried.regionId, grams);
                region.rawGrams += grams;
                moved += grams;
            }
            RawGrams += moved;
            return moved;
        }

        public (long MovedGrams, long PaidLitres, long Earned) Deliver(SedimentStock stock, int density,
            int pricePerLitre, OperationEconomy economy, SedimentStock ledger = null)
        {
            long moved = Deposit(stock);
            if (GameplayRules.LegacySystems || density <= 0 || pricePerLitre <= 0 || economy == null)
                return (moved, 0, 0);

            long litres = Math.Min(RawGrams / density, (long.MaxValue - economy.Balance) / pricePerLitre);
            if (litres == 0)
                return (moved, 0, 0);

            long paidGrams = litres * density;
            long remaining = paidGrams;
            foreach (var region in regions.Values)
            {
                long consumed = Math.Min(remaining, region.rawGrams);
                region.rawGrams -= consumed;
                remaining -= consumed;
                if (remaining == 0)
                    break;
            }
            RawGrams -= paidGrams;
            // Keep paid sand in the existing save mass ledger, without advancing the sieve's yield cursor.
            (ledger ?? stock).RecordDeposit(paidGrams);
            long earned = litres * pricePerLitre;
            economy.CreditIncome(earned);
            return (moved, litres, earned);
        }

        public (long MovedGrams, long PaidLitres, long Earned) DeliverCreatureStock(SedimentStock stock,
            SedimentStock ledger, int density, int pricePerLitre, OperationEconomy economy)
        {
            if (GameplayRules.LegacySystems || stock == null || ledger == null || density <= 0 ||
                pricePerLitre <= 0 || economy == null)
                return default;

            long moved = 0, litres = 0, earned = 0;
            while (stock.Grams > 0)
            {
                var payment = Deliver(stock, density, pricePerLitre, economy, ledger);
                moved += payment.MovedGrams;
                litres += payment.PaidLitres;
                earned += payment.Earned;
                if (payment.MovedGrams == 0 && payment.PaidLitres == 0)
                    break;
            }
            return (moved, litres, earned);
        }

#if UNITY_EDITOR || ATLANTIS_DEV
        internal long DrainDeveloperRaw(SedimentStock stock)
        {
            long drained = RawGrams;
            foreach (var region in regions.Values)
            {
                stock.Add(region.regionId, region.rawGrams);
                region.rawGrams = 0;
            }
            RawGrams = 0;
            drainingLegacyRaw = false;
            stock.DepositAll();
            return drained;
        }
#endif

        public bool TryStart(SedimentStation station, long capacityGrams, double fullSeconds,
            Func<string, SedimentDistribution> distribution, int ruleVersion = 0)
        {
            long mass = Math.Min(capacityGrams, RawGrams);
            long collectedThrough = CollectedThrough(station);
            if (!GameplayRules.LegacySystems || mass <= 0 || Batch(station) != null || collectedThrough == long.MaxValue ||
                !double.IsFinite(fullSeconds) || fullSeconds <= 0 || ruleVersion is < 0 or > RateRule)
                return false;

            // Calculate and validate all outputs before touching the store.
            long remaining = mass;
            var input = new List<SedimentBatchInput>();
            foreach (var region in regions.Values)
            {
                long grams = Math.Min(remaining, region.rawGrams);
                if (grams == 0)
                    continue;
                input.Add(new SedimentBatchInput { regionId = region.regionId, startGrams = region.committedGrams, grams = grams });
                remaining -= grams;
                if (remaining == 0)
                    break;
            }

            var outputs = GenerateOutputs(seed, input, distribution);
            foreach (var source in input)
            {
                var region = regions[source.regionId];
                region.rawGrams -= source.grams;
                region.committedGrams += source.grams;
            }
            RawGrams -= mass;
            SetBatch(station, new SedimentBatchSaveData
            {
                index = collectedThrough + 1,
                ruleVersion = ruleVersion,
                input = input.ToArray(),
                duration = BatchDuration(station, mass, capacityGrams, fullSeconds, ruleVersion),
                outputs = outputs
            });
            return true;
        }

        public bool Tick(double seconds)
        {
            if (!GameplayRules.LegacySystems || !double.IsFinite(seconds) || seconds <= 0)
                return false;

            bool manualFinished = Advance(Manual, seconds);
            bool sluiceFinished = Advance(Sluice, seconds);
            return manualFinished || sluiceFinished;
        }

        public bool TryCollect(SedimentStation station, ResourceStore destination)
        {
            var batch = Batch(station);
            if (!GameplayRules.LegacySystems || batch?.IsComplete != true || !IsNextBatch(batch.index, CollectedThrough(station)) ||
                batch.outputs.Sum(item => (long)item.amount) > destination.Capacity - destination.Total)
                return false;

            foreach (var item in batch.outputs)
                destination.TryAdd(item.itemId, item.amount);
            if (station == SedimentStation.Manual)
                manualCollectedThrough = batch.index;
            else
                sluiceCollectedThrough = batch.index;
            SetBatch(station, null);
            return true;
        }

        public SedimentProcessingSaveData Capture() => new()
        {
            seed = seed,
            legacyRawGrams = drainingLegacyRaw && RawGrams > CapacityGrams ? RawGrams : 0,
            manualCollectedThrough = manualCollectedThrough,
            sluiceCollectedThrough = sluiceCollectedThrough,
            regions = regions.Values.Select(region => region.Copy()).ToArray(),
            manual = Manual?.Copy(),
            sluice = Sluice?.Copy()
        };

        public void Restore(SedimentProcessingSaveData data, bool legacySnapshot = false)
        {
            if (data == null)
                return;
            seed = data.seed;
            manualCollectedThrough = data.manualCollectedThrough;
            sluiceCollectedThrough = data.sluiceCollectedThrough;
            regions.Clear();
            foreach (var region in data.regions)
                regions.Add(region.regionId, region.Copy());
            RawGrams = regions.Values.Sum(region => region.rawGrams);
            drainingLegacyRaw = RawGrams > CapacityGrams && (legacySnapshot || data.legacyRawGrams == RawGrams);
            Manual = data.manual?.Copy();
            Sluice = data.sluice?.Copy();
        }

        // Called after the excavation ledger validates masses and reservations.
        // Each reservation keeps its original timing. A legal over-cap store can still be drained.
        public bool IsValidSave(SedimentProcessingSaveData data,
            Func<SedimentStation, (long CapacityGrams, double FullSeconds)> settings,
            Func<string, SedimentDistribution> distribution,
            Func<SedimentStation, (long CapacityGrams, double FullSeconds)> legacySettings = null,
            bool legacySnapshot = false)
        {
            try
            {
                long raw = data.regions.Sum(region => region.rawGrams);
                // Migration may introduce an over-cap store once. Later snapshots identify its remaining
                // mass while deposits are blocked; the marker disappears as soon as the store fits.
                bool validRaw = data.legacyRawGrams == 0 ? legacySnapshot || raw <= CapacityGrams :
                    !legacySnapshot && raw > CapacityGrams && data.legacyRawGrams == raw;
                return validRaw && data.manualCollectedThrough >= 0 && data.sluiceCollectedThrough >= 0 &&
                    checked(data.manualCollectedThrough + data.sluiceCollectedThrough) <=
                        data.regions.Sum(region => region.committedGrams) &&
                    ValidBatch(SedimentStation.Manual, data.manual, data.manualCollectedThrough) &&
                    ValidBatch(SedimentStation.Sluice, data.sluice, data.sluiceCollectedThrough);
            }
            catch (OverflowException)
            {
                return false;
            }

            bool ValidBatch(SedimentStation station, SedimentBatchSaveData batch, long collectedThrough)
            {
                if (SedimentBatchSaveData.IsEmpty(batch))
                    return true;
                if (!IsNextBatch(batch.index, collectedThrough) || batch.ruleVersion is < 0 or > RateRule)
                    return false;
                var (capacity, seconds) = batch.ruleVersion == 0 && legacySettings != null
                    ? legacySettings(station) : settings(station);
                long mass = batch.Grams;
                return capacity > 0 && mass <= capacity && double.IsFinite(seconds) && seconds > 0 &&
                    Math.Abs(batch.duration - BatchDuration(station, mass, capacity, seconds, batch.ruleVersion)) <= 0.000001d &&
                    batch.outputs != null && GenerateOutputs(data.seed, batch.input, distribution).SequenceEqual(batch.outputs);
            }
        }

        private long CollectedThrough(SedimentStation station) =>
            station == SedimentStation.Manual ? manualCollectedThrough : sluiceCollectedThrough;

        private static bool IsNextBatch(long index, long collectedThrough) => index > 0 && index - 1 == collectedThrough;

        private static double BatchDuration(SedimentStation station, long mass, long capacity, double fullSeconds, int version)
        {
            double fraction = (double)mass / capacity;
            return version == RateRule ? fullSeconds * fraction :
                station == SedimentStation.Manual ? fullSeconds : fullSeconds * Math.Max(0.15d, fraction);
        }

        private static ItemAmount[] GenerateOutputs(int seed, IEnumerable<SedimentBatchInput> input,
            Func<string, SedimentDistribution> distribution)
        {
            var outputs = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var source in input)
                distribution(source.regionId).AddOutputs(seed, source.regionId, source.startGrams,
                    checked(source.startGrams + source.grams), outputs);
            return outputs.OrderBy(item => item.Key, StringComparer.Ordinal)
                .Select(item => new ItemAmount(item.Key, item.Value)).ToArray();
        }

        private static long RunningMass(SedimentBatchSaveData batch) =>
            batch != null && !batch.IsComplete ? batch.Grams : 0;

        private static bool Advance(SedimentBatchSaveData batch, double seconds)
        {
            if (batch == null || batch.IsComplete)
                return false;
            batch.elapsed = Math.Min(batch.duration, batch.elapsed + seconds);
            return batch.IsComplete;
        }

        private void SetBatch(SedimentStation station, SedimentBatchSaveData batch)
        {
            if (station == SedimentStation.Manual)
                Manual = batch;
            else
                Sluice = batch;
        }
    }

    [Serializable, DataContract]
    public struct SedimentRegionMass
    {
        [DataMember(IsRequired = true)] public string regionId;
        [DataMember(IsRequired = true)] public long grams;
    }

    [Serializable, DataContract]
    public struct SedimentBatchInput
    {
        [DataMember(IsRequired = true)] public string regionId;
        [DataMember(IsRequired = true)] public long startGrams;
        [DataMember(IsRequired = true)] public long grams;
    }

    [Serializable, DataContract]
    public sealed class SedimentProcessingRegion
    {
        [DataMember(IsRequired = true)] public string regionId;
        [DataMember(IsRequired = true)] public long rawGrams;
        [DataMember(IsRequired = true)] public long committedGrams;

        internal SedimentProcessingRegion Copy() => (SedimentProcessingRegion)MemberwiseClone();
    }

    [Serializable, DataContract]
    public sealed class SedimentBatchSaveData
    {
        [DataMember(EmitDefaultValue = false)] public long index;
        [DataMember(EmitDefaultValue = false)] public int ruleVersion;
        [DataMember(IsRequired = true)] public SedimentBatchInput[] input;
        [DataMember(IsRequired = true)] public ItemAmount[] outputs;
        [DataMember(IsRequired = true)] public double duration;
        [DataMember(IsRequired = true)] public double elapsed;

        public bool IsComplete => elapsed >= duration;
        public float Progress => (float)(elapsed / duration);
        public long Grams => input.Sum(source => source.grams);

        internal static bool IsEmpty(SedimentBatchSaveData data) =>
            data == null || (data.index == 0 && data.ruleVersion == 0 && data.duration == 0 && data.elapsed == 0 &&
                (data.input == null || data.input.Length == 0) &&
                (data.outputs == null || data.outputs.Length == 0));

        internal SedimentBatchSaveData Copy() => new()
        {
            index = index,
            ruleVersion = ruleVersion,
            input = (SedimentBatchInput[])input.Clone(),
            outputs = (ItemAmount[])outputs.Clone(),
            duration = duration,
            elapsed = elapsed
        };
    }

    [Serializable, DataContract]
    public sealed class SedimentProcessingSaveData
    {
        [DataMember(IsRequired = true)] public int seed;
        [DataMember(EmitDefaultValue = false)] public long legacyRawGrams;
        [DataMember(EmitDefaultValue = false)] public long manualCollectedThrough;
        [DataMember(EmitDefaultValue = false)] public long sluiceCollectedThrough;
        [DataMember(IsRequired = true)] public SedimentProcessingRegion[] regions;
        [DataMember(EmitDefaultValue = false)] public SedimentBatchSaveData manual;
        [DataMember(EmitDefaultValue = false)] public SedimentBatchSaveData sluice;

        internal static bool IsEmpty(SedimentProcessingSaveData data) =>
            data == null || (data.seed == 0 && data.legacyRawGrams == 0 &&
                data.manualCollectedThrough == 0 && data.sluiceCollectedThrough == 0 &&
                (data.regions == null || data.regions.Length == 0) &&
                SedimentBatchSaveData.IsEmpty(data.manual) && SedimentBatchSaveData.IsEmpty(data.sluice));

        // JsonUtility serializes absent inline classes as default-valued objects.
        internal static SedimentProcessingSaveData NormalizeEmptyBlocks(SedimentProcessingSaveData data)
        {
            if (IsEmpty(data))
                return null;
            if (SedimentBatchSaveData.IsEmpty(data.manual))
                data.manual = null;
            if (SedimentBatchSaveData.IsEmpty(data.sluice))
                data.sluice = null;
            return data;
        }
    }
}
