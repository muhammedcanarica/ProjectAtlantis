using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public enum DigResult { Dug, Duplicate, Full, NothingToDig, Locked }

    // A brush in region-local metres. A mass-targeted brush uses Depth as its maximum centre drop.
    public readonly struct DigBrush
    {
        public readonly float X, Z, Radius, Depth;
        public readonly double TargetGrams;
        public readonly float RadiusGrowthPerMetre;

        public DigBrush(float x, float z, float radius, float depth, double targetGrams = 0,
            float radiusGrowthPerMetre = 0f)
        {
            X = x;
            Z = z;
            Radius = radius;
            Depth = depth;
            TargetGrams = targetGrams;
            RadiusGrowthPerMetre = radiusGrowthPerMetre;
        }
    }

    public readonly struct DigOutcome
    {
        public readonly DigResult Result;
        public readonly long Grams;
        public readonly int ChangedSamples;
        public readonly double VolumeLitres;

        public DigOutcome(DigResult result, long grams = 0, int changedSamples = 0, double volumeLitres = 0)
        {
            Result = result;
            Grams = grams;
            ChangedSamples = changedSamples;
            VolumeLitres = volumeLitres;
        }
    }

    // Sediment the diver carries, in grams. D01 only fills and empties it; selling is D02.
    public sealed class SedimentStock
    {
        public long Grams { get; private set; }
        public long CapacityGrams { get; set; }
        public long DepositedGrams { get; private set; }
        public long Free => Math.Max(0, CapacityGrams - Grams);

        public SedimentStock(long capacityGrams) => CapacityGrams = Math.Max(0, capacityGrams);

        internal void Add(long grams) => Grams += grams;

        public long DepositAll()
        {
            long moved = Grams;
            DepositedGrams += moved;
            Grams = 0;
            return moved;
        }

        public void Restore(long grams, long deposited)
        {
            Grams = Math.Max(0, grams);
            DepositedGrams = Math.Max(0, deposited);
        }
    }

    // Authority for one excavation region: applies dig commands to the grid and the sediment stock in one step.
    public sealed class ExcavationState
    {
        // grams = cornerDropSum[mm] × spacing[mm]² × density[kg/m³] / 6e6; the remainder carries between digs.
        private const long GramDenominator = 6_000_000;
        public const int LegacyDensityKgPerM3 = 1600;

        private readonly (int index, float weight, int drop)[] samples;
        private readonly List<(int index, int heightMm)> changes = new(128);
        private int sampleCount;
        private ExcavationSaveData pending;
        private readonly int maxSlopeStepMm, maxDiagonalSlopeStepMm;

        public ExcavationGrid Grid { get; }
        public string RegionId { get; }
        public int GridVersion { get; }
        public int DensityKgPerM3 { get; }
        public string ProfileId { get; }
        public long Remainder { get; private set; }
        public long LastCommandId { get; private set; }
        // A save made for another grid version is kept but not applied; digging stays off so the same sediment
        // cannot be dug and sold twice.
        public bool Locked { get; private set; }

        public ExcavationState(string regionId, int gridVersion, ExcavationGrid grid, int densityKgPerM3,
            string profileId = null, int slopePercent = 50)
        {
            if (string.IsNullOrWhiteSpace(regionId) || grid == null || densityKgPerM3 <= 0 || slopePercent <= 0)
                throw new ArgumentException("A region id, a grid, a positive density and a positive slope are required.");
            RegionId = regionId;
            GridVersion = gridVersion;
            Grid = grid;
            DensityKgPerM3 = densityKgPerM3;
            ProfileId = profileId ?? string.Empty;
            double slopeStepMm = grid.SpacingMm * (double)slopePercent / 100;
            maxSlopeStepMm = Math.Max(1, (int)Math.Floor(slopeStepMm));
            maxDiagonalSlopeStepMm = Math.Max(1, (int)Math.Floor(slopeStepMm * Math.Sqrt(2)));
            samples = new (int, float, int)[grid.SamplesX * grid.SamplesZ];
        }

        private long GramFactor => (long)Grid.SpacingMm * Grid.SpacingMm * DensityKgPerM3;

        public long NextCommandId => LastCommandId + 1;

        // The perimeter is pinned. Every movable sample contributes to six triangle corners.
        public bool HasDigCapacity(SedimentStock stock) => stock.Free > 0 &&
            (6 * GramFactor + Remainder) / GramDenominator <= stock.Free;

        public bool CanDig(DigBrush brush, SedimentStock stock) => !Locked &&
            Plan(NextCommandId, brush, stock, out _, out _) == DigResult.Dug;

        public DigOutcome Dig(long commandId, DigBrush brush, SedimentStock stock)
        {
            if (Locked)
                return new DigOutcome(DigResult.Locked);
            if (commandId <= LastCommandId)
                return new DigOutcome(DigResult.Duplicate);
            DigResult result = Plan(commandId, brush, stock, out double scale, out long numerator);
            if (result != DigResult.Dug)
                return new DigOutcome(result);

            changes.Clear();
            for (int i = 0; i < sampleCount; i++)
            {
                int drop = ScaledDrop(i, scale);
                int index = samples[i].index;
                if (drop > 0)
                    changes.Add((index, Grid.HeightMm(index % Grid.SamplesX, index / Grid.SamplesX) - drop));
            }
            LastCommandId = commandId;
            Grid.Lower(changes);
            double volumeLitres = (numerator - Remainder) / (double)GramDenominator / DensityKgPerM3;
            long dug = numerator / GramDenominator;
            Remainder = numerator % GramDenominator;
            stock.Add(dug);
            return new DigOutcome(DigResult.Dug, dug, changes.Count, volumeLitres);
        }

        private DigResult Plan(long commandId, DigBrush brush, SedimentStock stock, out double scale, out long numerator)
        {
            scale = 1.0;
            numerator = 0;
            if (stock == null || brush.Radius <= 0f || brush.Depth <= 0f)
                return DigResult.NothingToDig;

            bool byMass = brush.TargetGrams > 0;
            if (byMass && !HasDigCapacity(stock))
                return DigResult.Full;
            if (byMass && brush.RadiusGrowthPerMetre > 0f)
            {
                // A fixed footprint eventually hits a wall of pinned neighbours. Widen the cut as the
                // pit deepens so the surrounding slope can recede with the centre.
                float drop = Grid.SampleBaseHeight(brush.X, brush.Z) - Grid.SampleHeight(brush.X, brush.Z);
                brush = new DigBrush(brush.X, brush.Z, brush.Radius + drop * brush.RadiusGrowthPerMetre,
                    brush.Depth, brush.TargetGrams, brush.RadiusGrowthPerMetre);
            }
            GetBounds(brush, out int x0, out int z0, out int x1, out int z1);
            sampleCount = 0;
            if (byMass)
                PlanMass(brush, commandId, stock.Free, x0, z0, x1, z1);
            else
                PlanDepth(brush, x0, z0, x1, z1);
            numerator = Numerator(scale);
            if (numerator == Remainder)
                return DigResult.NothingToDig;
            if (stock.Free <= 0)
                return DigResult.Full;
            if (numerator / GramDenominator <= stock.Free)
                return DigResult.Dug;

            // Shrink the whole dig uniformly until the sediment fits; nothing is dropped or created.
            scale = 0.0;
            numerator = Remainder;
            double high = 1.0;
            for (int step = 0; step < 24; step++)
            {
                double mid = (scale + high) / 2.0;
                long value = Numerator(mid);
                if (value / GramDenominator <= stock.Free)
                {
                    scale = mid;
                    numerator = value;
                }
                else
                    high = mid;
            }
            return numerator == Remainder ? DigResult.Full : DigResult.Dug;
        }

        private void GetBounds(DigBrush brush, out int x0, out int z0, out int x1, out int z1)
        {
            float spacing = Grid.Spacing;
            x0 = Math.Max(0, (int)Math.Floor((brush.X - brush.Radius) / spacing));
            z0 = Math.Max(0, (int)Math.Floor((brush.Z - brush.Radius) / spacing));
            x1 = Math.Min(Grid.CellsX, (int)Math.Ceiling((brush.X + brush.Radius) / spacing));
            z1 = Math.Min(Grid.CellsZ, (int)Math.Ceiling((brush.Z + brush.Radius) / spacing));
        }

        private float Falloff(DigBrush brush, int x, int z)
        {
            float dx = x * Grid.Spacing - brush.X, dz = z * Grid.Spacing - brush.Z;
            return Math.Max(0f, 1f - (dx * dx + dz * dz) / (brush.Radius * brush.Radius));
        }

        private void PlanDepth(DigBrush brush, int x0, int z0, int x1, int z1)
        {
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                int room = Grid.HeightMm(x, z) - Grid.FloorMm(x, z);
                int drop = Math.Min(room, (int)Math.Round(brush.Depth * Falloff(brush, x, z) * 1000f));
                if (drop > 0)
                    samples[sampleCount++] = (Grid.Index(x, z), 0f, drop);
            }
        }

        private void PlanMass(DigBrush brush, long commandId, long freeGrams,
            int x0, int z0, int x1, int z1)
        {
            double totalWeight = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float falloff = Falloff(brush, x, z);
                int limit = falloff > 0f ? Grid.ReposeDropLimitMm(x, z, maxSlopeStepMm, maxDiagonalSlopeStepMm) : 0;
                if (limit <= 0)
                    continue;
                float weight = falloff * falloff * (3f - 2f * falloff);
                samples[sampleCount++] = (Grid.Index(x, z), weight, limit);
                totalWeight += weight;
            }

            if (sampleCount == 0)
                return;

            long numeratorPerMm = 6 * GramFactor;
            double targetMm = brush.TargetGrams * GramDenominator / numeratorPerMm;
            if (freeGrams < brush.TargetGrams + (double)numeratorPerMm / GramDenominator)
            {
                double allowedMm = Math.Floor((freeGrams * (double)GramDenominator +
                    GramDenominator - 1 - Remainder) / numeratorPerMm);
                targetMm = Math.Min(targetMm, allowedMm);
            }
            int maxDepthMm = (int)Math.Floor(brush.Depth * 1000f);
            double depthMm = Math.Min(maxDepthMm, targetMm / totalWeight);
            if (brush.RadiusGrowthPerMetre > 0f && depthMm < maxDepthMm && DropSumAt(depthMm) < targetMm - 0.5)
            {
                // If a sample reaches the floor or slope limit, spend the unused volume on the rest
                // of the footprint up to the tool's per-use depth limit.
                double high = maxDepthMm;
                for (int step = 0; step < 16; step++)
                {
                    double mid = (depthMm + high) / 2;
                    if (DropSumAt(mid) <= targetMm)
                        depthMm = mid;
                    else
                        high = mid;
                }
            }
            // Carry sub-mm drops between samples so shallow vacuum ticks still remove real volume.
            // Rotate the starting sample between commands to avoid a stationary quantisation pattern.
            int start = (int)(commandId % sampleCount);
            double fraction = 0.5;
            for (int i = 0; i < sampleCount; i++)
            {
                int sample = (start + i) % sampleCount;
                var candidate = samples[sample];
                double dropMm = Math.Min(candidate.drop, depthMm * candidate.weight) + fraction;
                int drop = (int)dropMm;
                fraction = dropMm - drop;
                samples[sample].drop = drop;
            }
        }

        private double DropSumAt(double depthMm)
        {
            double sum = 0;
            for (int i = 0; i < sampleCount; i++)
                sum += Math.Min(samples[i].drop, depthMm * samples[i].weight);
            return sum;
        }

        private int ScaledDrop(int sample, double scale) => (int)Math.Floor(samples[sample].drop * scale);

        private long Numerator(double scale)
        {
            // Every movable sample is interior and contributes its drop to exactly six triangle corners.
            long dropMm = 0;
            for (int i = 0; i < sampleCount; i++)
                dropMm += ScaledDrop(i, scale);
            return 6 * dropMm * GramFactor + Remainder;
        }

        // Grams that a given total height change would hold; used by tests and the HUD.
        public long GramsForCornerSum(long cornerSum) => cornerSum * GramFactor / GramDenominator;

        public ExcavationSaveData Capture(SedimentStock stock, IEnumerable<string> exposed)
        {
            if (Locked && pending != null)
                return pending;
            var chunks = new List<ExcavationChunkSaveData>();
            int n = ExcavationGrid.ChunkCells + 1;
            for (int cz = 0; cz < Grid.ChunksZ; cz++)
            for (int cx = 0; cx < Grid.ChunksX; cx++)
            {
                var drops = new int[n * n];
                bool any = false;
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int gx = cx * ExcavationGrid.ChunkCells + x, gz = cz * ExcavationGrid.ChunkCells + z;
                    int drop = Grid.BaseMm(gx, gz) - Grid.HeightMm(gx, gz);
                    drops[z * n + x] = drop;
                    any |= drop != 0;
                }
                if (any)
                    chunks.Add(new ExcavationChunkSaveData
                    {
                        chunkX = cx, chunkZ = cz, revision = Grid.Revision(Grid.ChunkIndex(cx, cz)), dropMm = drops
                    });
            }
            return new ExcavationSaveData
            {
                regionId = RegionId,
                gridVersion = GridVersion,
                profileId = ProfileId,
                densityKgPerM3 = DensityKgPerM3,
                lastCommandId = LastCommandId,
                remainder = Remainder,
                sedimentGrams = stock?.Grams ?? 0,
                depositedGrams = stock?.DepositedGrams ?? 0,
                chunks = chunks.ToArray(),
                exposed = exposed != null ? new List<string>(exposed).ToArray() : Array.Empty<string>()
            };
        }

        public bool IsValid(ExcavationSaveData data)
        {
            if (IsEmpty(data))
                return true;
            if (string.IsNullOrEmpty(data.regionId) || data.chunks == null || data.exposed == null ||
                Array.IndexOf(data.exposed, null) >= 0 || data.remainder < 0 || data.remainder >= GramDenominator ||
                data.lastCommandId < 0 || data.lastCommandId == long.MaxValue || data.sedimentGrams < 0 ||
                data.depositedGrams < 0)
                return false;
            int savedDensity = data.densityKgPerM3 == 0 && string.IsNullOrEmpty(data.profileId)
                ? LegacyDensityKgPerM3 : data.densityKgPerM3;
            if ((data.profileId ?? string.Empty) != ProfileId || savedDensity != DensityKgPerM3)
                return false;
            if (data.regionId != RegionId || data.gridVersion != GridVersion)
                return true; // kept as is and locked, never applied
            int n = ExcavationGrid.ChunkCells + 1;
            var seen = new HashSet<int>();
            var drops = new int[Grid.SamplesX * Grid.SamplesZ];
            var written = new bool[drops.Length];
            foreach (ExcavationChunkSaveData chunk in data.chunks)
            {
                if (chunk?.dropMm == null || chunk.dropMm.Length != n * n || chunk.chunkX < 0 || chunk.chunkZ < 0 ||
                    chunk.chunkX >= Grid.ChunksX || chunk.chunkZ >= Grid.ChunksZ ||
                    !seen.Add(Grid.ChunkIndex(chunk.chunkX, chunk.chunkZ)))
                    return false;
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int gx = chunk.chunkX * ExcavationGrid.ChunkCells + x, gz = chunk.chunkZ * ExcavationGrid.ChunkCells + z;
                    int index = Grid.Index(gx, gz), drop = chunk.dropMm[z * n + x];
                    // Chunks share border samples: two copies of one sample must agree.
                    // Compared in 64-bit so a huge drop cannot wrap past the floor check.
                    if (drop < 0 || drop > (long)Grid.BaseMm(gx, gz) - Grid.FloorMm(gx, gz) ||
                        (written[index] && drops[index] != drop))
                        return false;
                    drops[index] = drop;
                    written[index] = true;
                }
            }
            // Capture writes every chunk that holds a lowered sample, so a missing copy means an edited save.
            for (int index = 0; index < drops.Length; index++)
                if (drops[index] != 0 && !Grid.HasAllChunksOf(index % Grid.SamplesX, index / Grid.SamplesX, seen))
                    return false;
            // Every gram ever dug is still carried or was deposited.
            // shortcut: exact while sediment only leaves by deposit; D02 selling/sifting must add its own counter here.
            // Compared as quotient and remainder so huge edited gram counts cannot wrap around.
            long dug;
            try
            {
                dug = checked(Grid.CornerDropSum(0, 0, Grid.CellsX, Grid.CellsZ, i => drops[i]) * GramFactor);
            }
            catch (OverflowException)
            {
                return false;
            }
            long grams = dug / GramDenominator;
            return data.remainder == dug % GramDenominator && data.sedimentGrams <= grams &&
                data.depositedGrams == grams - data.sedimentGrams;
        }

        // JsonUtility writes an absent block as an empty object; both mean "nothing dug yet".
        public static bool IsEmpty(ExcavationSaveData data) =>
            data == null || (string.IsNullOrEmpty(data.regionId) && data.gridVersion == 0 && data.lastCommandId == 0 &&
                string.IsNullOrEmpty(data.profileId) && data.densityKgPerM3 == 0 &&
                data.remainder == 0 && data.sedimentGrams == 0 && data.depositedGrams == 0 &&
                (data.chunks == null || data.chunks.Length == 0) && (data.exposed == null || data.exposed.Length == 0));

        // Returns false when the save belongs to another region layout; it is then kept and digging is locked.
        public bool Restore(ExcavationSaveData data, SedimentStock stock)
        {
            if (IsEmpty(data))
                return true;
            if (!IsValid(data))
                throw new ArgumentException("Invalid excavation save.");
            if (data.regionId != RegionId || data.gridVersion != GridVersion)
            {
                pending = data;
                Locked = true;
                return false;
            }
            int n = ExcavationGrid.ChunkCells + 1;
            foreach (ExcavationChunkSaveData chunk in data.chunks)
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int gx = chunk.chunkX * ExcavationGrid.ChunkCells + x, gz = chunk.chunkZ * ExcavationGrid.ChunkCells + z;
                    Grid.RestoreHeight(Grid.Index(gx, gz), Grid.BaseMm(gx, gz) - chunk.dropMm[z * n + x]);
                }
            LastCommandId = data.lastCommandId;
            Remainder = data.remainder;
            stock?.Restore(data.sedimentGrams, data.depositedGrams);
            Grid.MarkAllDirty();
            return true;
        }
    }
}
