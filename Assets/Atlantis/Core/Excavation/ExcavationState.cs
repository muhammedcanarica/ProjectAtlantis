using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public enum DigResult { Dug, Duplicate, Full, NothingToDig, Locked }

    // A brush in region-local metres: the drop is `depth` at the centre and falls off to zero at `radius`.
    public readonly struct DigBrush
    {
        public readonly float X, Z, Radius, Depth;

        public DigBrush(float x, float z, float radius, float depth)
        {
            X = x;
            Z = z;
            Radius = radius;
            Depth = depth;
        }
    }

    public readonly struct DigOutcome
    {
        public readonly DigResult Result;
        public readonly long Grams;
        public readonly int ChangedSamples;

        public DigOutcome(DigResult result, long grams = 0, int changedSamples = 0)
        {
            Result = result;
            Grams = grams;
            ChangedSamples = changedSamples;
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

        private ExcavationSaveData pending;

        public ExcavationGrid Grid { get; }
        public string RegionId { get; }
        public int GridVersion { get; }
        public int DensityKgPerM3 { get; }
        public long Remainder { get; private set; }
        public long LastCommandId { get; private set; }
        // A save made for another grid version is kept but not applied; digging stays off so the same sediment
        // cannot be dug and sold twice.
        public bool Locked { get; private set; }

        public ExcavationState(string regionId, int gridVersion, ExcavationGrid grid, int densityKgPerM3)
        {
            if (string.IsNullOrWhiteSpace(regionId) || grid == null || densityKgPerM3 <= 0)
                throw new ArgumentException("A region id, a grid and a positive density are required.");
            RegionId = regionId;
            GridVersion = gridVersion;
            Grid = grid;
            DensityKgPerM3 = densityKgPerM3;
        }

        private long GramFactor => (long)Grid.SpacingMm * Grid.SpacingMm * DensityKgPerM3;

        public long NextCommandId => LastCommandId + 1;

        public DigOutcome Dig(long commandId, DigBrush brush, SedimentStock stock)
        {
            if (Locked)
                return new DigOutcome(DigResult.Locked);
            if (commandId <= LastCommandId)
                return new DigOutcome(DigResult.Duplicate);
            if (stock == null || brush.Radius <= 0f || brush.Depth <= 0f)
                return new DigOutcome(DigResult.NothingToDig);

            List<(int index, int drop)> desired = Plan(brush, out int x0, out int z0, out int x1, out int z1);
            if (desired.Count == 0)
                return new DigOutcome(DigResult.NothingToDig);
            if (stock.Free <= 0)
                return new DigOutcome(DigResult.Full);

            // Shrink the whole dig uniformly until the sediment fits; nothing is dropped or created.
            List<(int index, int heightMm)> changes = Scaled(desired, 1.0);
            long numerator = Numerator(changes, x0, z0, x1, z1);
            if (numerator / GramDenominator > stock.Free)
            {
                double low = 0.0, high = 1.0;
                changes = null;
                for (int step = 0; step < 24; step++)
                {
                    double mid = (low + high) / 2;
                    List<(int, int)> trial = Scaled(desired, mid);
                    long value = Numerator(trial, x0, z0, x1, z1);
                    if (value / GramDenominator <= stock.Free)
                    {
                        low = mid;
                        changes = trial;
                        numerator = value;
                    }
                    else
                        high = mid;
                }
            }
            if (changes == null || changes.Count == 0)
                return new DigOutcome(DigResult.Full);

            LastCommandId = commandId;
            Grid.Lower(changes);
            long dug = numerator / GramDenominator;
            Remainder = numerator % GramDenominator;
            stock.Add(dug);
            return new DigOutcome(DigResult.Dug, dug, changes.Count);
        }

        private List<(int index, int drop)> Plan(DigBrush brush, out int x0, out int z0, out int x1, out int z1)
        {
            var result = new List<(int, int)>();
            float spacing = Grid.Spacing;
            x0 = Math.Max(0, (int)Math.Floor((brush.X - brush.Radius) / spacing));
            z0 = Math.Max(0, (int)Math.Floor((brush.Z - brush.Radius) / spacing));
            x1 = Math.Min(Grid.CellsX, (int)Math.Ceiling((brush.X + brush.Radius) / spacing));
            z1 = Math.Min(Grid.CellsZ, (int)Math.Ceiling((brush.Z + brush.Radius) / spacing));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x * spacing - brush.X, dz = z * spacing - brush.Z;
                float t = (dx * dx + dz * dz) / (brush.Radius * brush.Radius);
                if (t >= 1f)
                    continue;
                int index = Grid.Index(x, z);
                int current = Grid.HeightMm(x, z);
                int room = current - Grid.FloorMm(x, z);
                int drop = Math.Min(room, (int)Math.Round(brush.Depth * (1f - t) * 1000f));
                if (drop > 0)
                    result.Add((index, drop));
            }
            return result;
        }

        private List<(int, int)> Scaled(List<(int index, int drop)> desired, double scale)
        {
            var changes = new List<(int, int)>(desired.Count);
            foreach ((int index, int drop) in desired)
            {
                int scaled = (int)Math.Floor(drop * scale);
                if (scaled > 0)
                    changes.Add((index, HeightAt(index) - scaled));
            }
            return changes;
        }

        private long Numerator(List<(int index, int heightMm)> changes, int x0, int z0, int x1, int z1) =>
            Sum(changes, x0, z0, x1, z1) * GramFactor + Remainder;

        private int HeightAt(int index) => Grid.HeightMm(index % Grid.SamplesX, index / Grid.SamplesX);

        // Triangle-weighted drop of the applied (quantised) changes: the same numbers drive grams and the save.
        private long Sum(List<(int index, int heightMm)> changes, int x0, int z0, int x1, int z1)
        {
            var drops = new Dictionary<int, int>(changes.Count);
            foreach ((int index, int height) in changes)
                drops[index] = HeightAt(index) - height;
            return Grid.CornerDropSum(x0, z0, x1, z1, i => drops.TryGetValue(i, out int d) ? d : 0);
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
                if (drops[index] != 0)
                    foreach (int chunk in Grid.ChunksOf(index % Grid.SamplesX, index / Grid.SamplesX))
                        if (!seen.Contains(chunk))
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
