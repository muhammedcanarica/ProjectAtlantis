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
        private readonly int[] heightMm;
        private readonly int[] chunkRevision;
        private readonly bool[] queued;
        private readonly Queue<int> dirty = new();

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
        public ExcavationGrid(int chunksX, int chunksZ, int spacingMm, int[] baseHeightsMm, int[] floorHeightsMm)
        {
            if (chunksX <= 0 || chunksZ <= 0 || spacingMm <= 0)
                throw new ArgumentOutOfRangeException(nameof(chunksX));
            CellsX = chunksX * ChunkCells;
            CellsZ = chunksZ * ChunkCells;
            SpacingMm = spacingMm;
            int count = SamplesX * SamplesZ;
            if (baseHeightsMm == null || floorHeightsMm == null || baseHeightsMm.Length != count ||
                floorHeightsMm.Length != count)
                throw new ArgumentException("One base and one floor height per sample are required.");

            baseMm = (int[])baseHeightsMm.Clone();
            floorMm = new int[count];
            heightMm = (int[])baseHeightsMm.Clone();
            for (int z = 0; z < SamplesZ; z++)
            for (int x = 0; x < SamplesX; x++)
            {
                int i = Index(x, z);
                bool border = x == 0 || z == 0 || x == CellsX || z == CellsZ;
                floorMm[i] = border ? baseMm[i] : Math.Min(baseMm[i], floorHeightsMm[i]);
            }
            chunkRevision = new int[ChunksX * ChunksZ];
            queued = new bool[chunkRevision.Length];
        }

        public int Index(int x, int z) => z * SamplesX + x;
        public int HeightMm(int x, int z) => heightMm[Index(x, z)];
        public int BaseMm(int x, int z) => baseMm[Index(x, z)];
        public int FloorMm(int x, int z) => floorMm[Index(x, z)];
        public int Revision(int chunk) => chunkRevision[chunk];
        public int ChunkIndex(int chunkX, int chunkZ) => chunkZ * ChunksX + chunkX;

        // Height in metres at a region-local point, interpolated on the same triangles the mesh uses.
        public float SampleHeight(float x, float z)
        {
            float gx = Math.Clamp(x / Spacing, 0f, CellsX);
            float gz = Math.Clamp(z / Spacing, 0f, CellsZ);
            int i = Math.Min((int)gx, CellsX - 1);
            int j = Math.Min((int)gz, CellsZ - 1);
            float u = gx - i, v = gz - j;
            float a = HeightMm(i, j), b = HeightMm(i + 1, j), c = HeightMm(i, j + 1), d = HeightMm(i + 1, j + 1);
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
            var touched = new HashSet<int>();
            foreach ((int index, int height) in changes)
            {
                int clamped = Math.Max(floorMm[index], height);
                if (clamped >= heightMm[index])
                    continue;
                heightMm[index] = clamped;
                int x = index % SamplesX, z = index / SamplesX;
                // Normals use the four neighbours, so chunks holding those samples change shading too.
                foreach (int chunk in ChunksOf(x, z))
                    touched.Add(chunk);
                foreach (int chunk in ChunksOf(Math.Max(0, x - 1), z))
                    touched.Add(chunk);
                foreach (int chunk in ChunksOf(Math.Min(CellsX, x + 1), z))
                    touched.Add(chunk);
                foreach (int chunk in ChunksOf(x, Math.Max(0, z - 1)))
                    touched.Add(chunk);
                foreach (int chunk in ChunksOf(x, Math.Min(CellsZ, z + 1)))
                    touched.Add(chunk);
            }
            foreach (int chunk in touched)
                MarkDirty(chunk);
        }

        public bool TryTakeDirty(out int chunk, out int revision)
        {
            if (dirty.Count == 0)
            {
                chunk = revision = -1;
                return false;
            }
            chunk = dirty.Dequeue();
            queued[chunk] = false;
            revision = chunkRevision[chunk];
            return true;
        }

        public void MarkAllDirty()
        {
            for (int chunk = 0; chunk < chunkRevision.Length; chunk++)
                if (!queued[chunk])
                {
                    queued[chunk] = true;
                    dirty.Enqueue(chunk);
                }
        }

        private void MarkDirty(int chunk)
        {
            chunkRevision[chunk]++;
            if (queued[chunk])
                return;
            queued[chunk] = true;
            dirty.Enqueue(chunk);
        }

        // A border sample belongs to every chunk that contains it.
        internal IEnumerable<int> ChunksOf(int x, int z)
        {
            int cx = Math.Min(x / ChunkCells, ChunksX - 1), cz = Math.Min(z / ChunkCells, ChunksZ - 1);
            bool left = x % ChunkCells == 0 && x > 0 && x < CellsX;
            bool down = z % ChunkCells == 0 && z > 0 && z < CellsZ;
            yield return ChunkIndex(cx, cz);
            if (left)
                yield return ChunkIndex(cx - 1, cz);
            if (down)
                yield return ChunkIndex(cx, cz - 1);
            if (left && down)
                yield return ChunkIndex(cx - 1, cz - 1);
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
        internal void RestoreHeight(int index, int height) => heightMm[index] = Math.Max(floorMm[index], Math.Min(baseMm[index], height));
    }
}
