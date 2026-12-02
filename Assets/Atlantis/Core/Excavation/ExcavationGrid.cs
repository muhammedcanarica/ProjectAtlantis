using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    // Heightfield of one excavation region. Heights are integer millimetres relative to the region origin.
    // Samples are stored once for the whole region, so chunks share their border samples (no seams, no double
    // counting). Each cell (i, j) is split along the a(i,j)-d(i+1,j+1) diagonal into triangles (a, c, d) and
    // (a, d, b), with c = (i, j+1) and b = (i+1, j); renderers, colliders and queries must use the same split.
    public sealed class ExcavationGrid
    {
        public const int ChunkCells = 32;

        private readonly int[] baseMm;
        private readonly int[] floorMm;
        private readonly int[] hardTopMm;
        private readonly int[] heightMm;
        private readonly int[] chunkRevision;
        private readonly int[] loweredSamples;
        private readonly long[] pendingBatch;
        private readonly Queue<int> dirty;
        private readonly HashSet<int> touched;
        private readonly HashSet<long> overlappingBatches;
        private long lastBatch;

        public int CellsX { get; }
        public int CellsZ { get; }
        public int SpacingMm { get; }
        public int SamplesX => CellsX + 1;
        public int SamplesZ => CellsZ + 1;
        public int ChunksX => CellsX / ChunkCells;
        public int ChunksZ => CellsZ / ChunkCells;
        public float Spacing => SpacingMm / 1000f;
        public int DirtyCount => dirty.Count;

        // floorMm is the lowest allowed height per sample. The outer ring is pinned to the base height so the
        // region always meets the surrounding ground.
        public ExcavationGrid(int chunksX, int chunksZ, int spacingMm, int[] baseHeightsMm, int[] floorHeightsMm,
            int[] hardTopsMm = null)
        {
            if (chunksX <= 0 || chunksZ <= 0 || spacingMm <= 0)
                throw new ArgumentOutOfRangeException(nameof(chunksX));
            CellsX = chunksX * ChunkCells;
            CellsZ = chunksZ * ChunkCells;
            SpacingMm = spacingMm;
            int count = SamplesX * SamplesZ;
            if (baseHeightsMm == null || floorHeightsMm == null || baseHeightsMm.Length != count ||
                floorHeightsMm.Length != count || (hardTopsMm != null && hardTopsMm.Length != count))
                throw new ArgumentException("One base and one floor height per sample are required.");

            baseMm = (int[])baseHeightsMm.Clone();
            floorMm = new int[count];
            hardTopMm = new int[count];
            heightMm = (int[])baseHeightsMm.Clone();
            for (int z = 0; z < SamplesZ; z++)
            for (int x = 0; x < SamplesX; x++)
            {
                int i = Index(x, z);
                bool border = x == 0 || z == 0 || x == CellsX || z == CellsZ;
                floorMm[i] = border ? baseMm[i] : Math.Min(baseMm[i], floorHeightsMm[i]);
                hardTopMm[i] = Math.Clamp(hardTopsMm?[i] ?? floorMm[i], floorMm[i], baseMm[i]);
            }
            chunkRevision = new int[ChunksX * ChunksZ];
            loweredSamples = new int[chunkRevision.Length];
            pendingBatch = new long[chunkRevision.Length];
            dirty = new Queue<int>(chunkRevision.Length);
            touched = new HashSet<int>(chunkRevision.Length);
            overlappingBatches = new HashSet<long>(chunkRevision.Length);
        }

        public int Index(int x, int z) => z * SamplesX + x;
        public int HeightMm(int x, int z) => heightMm[Index(x, z)];
        public int BaseMm(int x, int z) => baseMm[Index(x, z)];
        public int FloorMm(int x, int z) => floorMm[Index(x, z)];
        public int HardTopMm(int x, int z) => hardTopMm[Index(x, z)];
        public int Revision(int chunk) => chunkRevision[chunk];
        internal bool HasDrops(int chunk) => loweredSamples[chunk] > 0;
        public int ChunkIndex(int chunkX, int chunkZ) => chunkZ * ChunksX + chunkX;

        // Limit each new cut against the pre-cut neighbours. Lowering both ends can only make the
        // edge gentler than this bound. Existing steep edges are allowed to relax as the high side is dug.
        internal int ReposeDropLimitMm(int x, int z, int maxStepMm, int maxDiagonalStepMm)
        {
            if (x == 0 || z == 0 || x == CellsX || z == CellsZ)
                return 0;

            int highest = Math.Max(Math.Max(HeightMm(x - 1, z), HeightMm(x + 1, z)),
                Math.Max(HeightMm(x, z - 1), HeightMm(x, z + 1)));
            // Each cell uses the a–d diagonal, so the other two diagonals do not share a mesh edge.
            int highestDiagonal = Math.Max(HeightMm(x - 1, z - 1), HeightMm(x + 1, z + 1));
            int limit = Math.Max(FloorMm(x, z), Math.Max(highest - maxStepMm, highestDiagonal - maxDiagonalStepMm));
            return Math.Max(0, HeightMm(x, z) - limit);
        }

        // Height in metres at a region-local point, interpolated on the same triangles the mesh uses.
        public float SampleHeight(float x, float z) => SampleHeight(x, z, heightMm);
        public float SampleBaseHeight(float x, float z) => SampleHeight(x, z, baseMm);

        private float SampleHeight(float x, float z, int[] heights)
        {
            float gx = Math.Clamp(x / Spacing, 0f, CellsX);
            float gz = Math.Clamp(z / Spacing, 0f, CellsZ);
            int i = Math.Min((int)gx, CellsX - 1);
            int j = Math.Min((int)gz, CellsZ - 1);
            float u = gx - i, v = gz - j;
            float a = heights[Index(i, j)], b = heights[Index(i + 1, j)],
                c = heights[Index(i, j + 1)], d = heights[Index(i + 1, j + 1)];
            float mm = v >= u ? a + (d - c) * u + (c - a) * v : a + (b - a) * u + (d - b) * v;
            return mm / 1000f;
        }

        // Σ over triangles of the sum of their three corner drops (mm), for the cells touching [x0..x1]×[z0..z1].
        // Volume (m³) = sum × spacing² / 6, with spacing in metres and drops in metres.
        public long CornerDropSum(int x0, int z0, int x1, int z1, Func<int, int> drop)
        {
            long sum = 0;
            int ci0 = Math.Max(0, x0 - 1), cj0 = Math.Max(0, z0 - 1);
            int ci1 = Math.Min(CellsX - 1, x1), cj1 = Math.Min(CellsZ - 1, z1);
            for (int j = cj0; j <= cj1; j++)
            for (int i = ci0; i <= ci1; i++)
            {
                long a = drop(Index(i, j)), b = drop(Index(i + 1, j));
                long c = drop(Index(i, j + 1)), d = drop(Index(i + 1, j + 1));
                sum += 2 * a + b + c + 2 * d;
            }
            return sum;
        }

        // Lowers samples; heights only ever move down and never below the floor.
        internal void Lower(IReadOnlyList<(int index, int heightMm)> changes)
        {
            touched.Clear();
            for (int i = 0; i < changes.Count; i++)
            {
                (int index, int height) = changes[i];
                int clamped = Math.Max(floorMm[index], height);
                if (clamped >= heightMm[index])
                    continue;
                SetHeight(index, clamped);
            }
            QueueTouched();
        }

        private void QueueTouched()
        {
            if (touched.Count == 0)
                return;
            long batch = ++lastBatch;
            overlappingBatches.Clear();
            foreach (int chunk in touched)
            {
                chunkRevision[chunk]++;
                long existing = pendingBatch[chunk];
                if (existing != 0)
                {
                    batch = Math.Min(batch, existing);
                    overlappingBatches.Add(existing);
                }
            }

            // Pending commands that share a chunk must be snapshotted and published together.
            if (overlappingBatches.Count > 1)
                foreach (int chunk in dirty)
                    if (overlappingBatches.Contains(pendingBatch[chunk]))
                        pendingBatch[chunk] = batch;

            foreach (int chunk in touched)
                QueueDirty(chunk, batch);
        }

        private void SetHeight(int index, int height)
        {
            int delta = (height < baseMm[index] ? 1 : 0) - (heightMm[index] < baseMm[index] ? 1 : 0);
            heightMm[index] = height;
            int x = index % SamplesX, z = index / SamplesX;
            // All chunks sharing this sample must publish together and save the same drop.
            for (int cz = FirstChunkAt(z); cz <= LastChunkAt(z, ChunksZ); cz++)
            for (int cx = FirstChunkAt(x); cx <= LastChunkAt(x, ChunksX); cx++)
            {
                int chunk = ChunkIndex(cx, cz);
                touched.Add(chunk);
                loweredSamples[chunk] += delta;
            }
        }

        public bool TryTakeDirty(out int chunk, out int revision)
        {
            if (dirty.Count == 0)
            {
                chunk = revision = -1;
                return false;
            }
            chunk = dirty.Dequeue();
            pendingBatch[chunk] = 0;
            revision = chunkRevision[chunk];
            return true;
        }

        public void MarkAllDirty()
        {
            long batch = ++lastBatch;
            for (int chunk = 0; chunk < chunkRevision.Length; chunk++)
                QueueDirty(chunk, batch);
        }

        public bool TryTakeDirtyBatch(List<int> chunks)
        {
            chunks.Clear();
            if (dirty.Count == 0)
                return false;

            long batch = pendingBatch[dirty.Peek()];
            int count = dirty.Count;
            for (int i = 0; i < count; i++)
            {
                int chunk = dirty.Dequeue();
                if (pendingBatch[chunk] == batch)
                {
                    pendingBatch[chunk] = 0;
                    chunks.Add(chunk);
                }
                else
                    dirty.Enqueue(chunk);
            }
            return true;
        }

        private void QueueDirty(int chunk, long batch)
        {
            if (pendingBatch[chunk] == 0)
                dirty.Enqueue(chunk);
            pendingBatch[chunk] = batch;
        }

        // An interior border sample belongs to both adjoining chunks on that axis.
        private static int FirstChunkAt(int sample) => Math.Max(0, (sample - 1) / ChunkCells);
        private static int LastChunkAt(int sample, int chunkCount) => Math.Min(sample / ChunkCells, chunkCount - 1);

        internal bool HasAllChunksOf(int x, int z, HashSet<int> chunks)
        {
            for (int cz = FirstChunkAt(z); cz <= LastChunkAt(z, ChunksZ); cz++)
            for (int cx = FirstChunkAt(x); cx <= LastChunkAt(x, ChunksX); cx++)
                if (!chunks.Contains(ChunkIndex(cx, cz)))
                    return false;
            return true;
        }

        // Share of samples inside the footprint whose height is at or below topMm (1 when no sample falls inside).
        public float ExposedFraction(float minX, float minZ, float maxX, float maxZ, int topMm)
        {
            int x0 = (int)Math.Ceiling(minX / Spacing), x1 = (int)Math.Floor(maxX / Spacing);
            int z0 = (int)Math.Ceiling(minZ / Spacing), z1 = (int)Math.Floor(maxZ / Spacing);
            x0 = Math.Max(0, x0); z0 = Math.Max(0, z0);
            x1 = Math.Min(CellsX, x1); z1 = Math.Min(CellsZ, z1);
            int total = 0, open = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                total++;
                if (HeightMm(x, z) <= topMm)
                    open++;
            }
            return total == 0 ? 1f : (float)open / total;
        }

        internal int[] CopyHeights() => (int[])heightMm.Clone();
        public void CopyHeightsTo(int[] destination) => Array.Copy(heightMm, destination, heightMm.Length);

        public void CopyChunkHeightsTo(int chunk, int[] destination)
        {
            int x = chunk % ChunksX * ChunkCells;
            int z = chunk / ChunksX * ChunkCells;
            for (int row = z; row <= z + ChunkCells; row++)
            {
                int start = Index(x, row);
                Array.Copy(heightMm, start, destination, start, ChunkCells + 1);
            }
        }
        internal void RestoreDrops(int[] drops)
        {
            touched.Clear();
            for (int i = 0; i < heightMm.Length; i++)
            {
                int height = baseMm[i] - drops[i];
                if (height != heightMm[i])
                    SetHeight(i, height);
            }
            QueueTouched();
        }
    }
}
