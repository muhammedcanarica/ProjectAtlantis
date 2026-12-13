using System;
using System.Globalization;

namespace Atlantis.Core
{
    public sealed class DigArea
    {
        public const float DefaultMinSize = 4f;
        public const float DefaultMaxSize = 32f;
        public const float DefaultSize = 10f;
        public const float DefaultSpacing = 1.5f;

        private struct Cell
        {
            public string Claimant;
            public bool Done;
            // Worked passes: the area is dug layer by layer, because a deep single pit slows each stroke.
            public int Visits;
        }

        private readonly Cell[] cells;
        private readonly int columns, rows;
        private readonly float stepX, stepZ;
        private int remaining;

        public DigArea(DigAreaSaveData data, float spacing)
        {
            Id = data.id;
            Number = data.number;
            RegionId = data.regionId;
            X = data.x;
            Z = data.z;
            SizeX = data.sizeX;
            SizeZ = data.sizeZ;
            columns = (int)Math.Ceiling(SizeX / spacing);
            rows = (int)Math.Ceiling(SizeZ / spacing);
            stepX = SizeX / columns;
            stepZ = SizeZ / rows;
            cells = new Cell[columns * rows];
            remaining = cells.Length;
        }

        public string Id { get; }
        public int Number { get; }
        public string RegionId { get; }
        public float X { get; }
        public float Z { get; }
        public float SizeX { get; }
        public float SizeZ { get; }
        public int CellCount => cells.Length;
        public int ClaimCount { get; private set; }
        public bool IsComplete => remaining == 0;
        public static string MakeId(int number) => "area." + number.ToString(CultureInfo.InvariantCulture);
        public static float ClampSize(float size, float minimum, float maximum) => Math.Clamp(size, minimum, maximum);

        // The corner between four square cells must still lie inside the dig brush's narrowest axis.
        public static float CoveringSpacing(DigBrush brush) =>
            brush.Radius * Math.Min(1f, brush.Aspect) * 1.2f;

        public bool Overlaps(float x, float z, float sizeX, float sizeZ) =>
            Math.Abs(X - x) < (SizeX + sizeX) * 0.5f &&
            Math.Abs(Z - z) < (SizeZ + sizeZ) * 0.5f;

        public (float X, float Z) CentreOf(int index) =>
            (X - SizeX * 0.5f + (index % columns + 0.5f) * stepX,
                Z - SizeZ * 0.5f + (index / columns + 0.5f) * stepZ);

        public int ClaimNearest(string creatureId, float x, float z)
        {
            if (string.IsNullOrEmpty(creatureId))
                return -1;
            int nearest = -1, fewest = int.MaxValue;
            float best = float.PositiveInfinity;
            for (int i = 0; i < cells.Length; i++)
            {
                ref var cell = ref cells[i];
                if (cell.Claimant == creatureId)
                    return i;
                if (cell.Done || cell.Claimant != null)
                    continue;
                var (cellX, cellZ) = CentreOf(i);
                float dx = cellX - x, dz = cellZ - z;
                float distance = dx * dx + dz * dz;
                if (cell.Visits > fewest || cell.Visits == fewest && distance >= best)
                    continue;
                fewest = cell.Visits;
                best = distance;
                nearest = i;
            }
            if (nearest >= 0)
            {
                cells[nearest].Claimant = creatureId;
                ClaimCount++;
            }
            return nearest;
        }

        public bool Release(string creatureId, int index, bool done = false, bool worked = false)
        {
            if (string.IsNullOrEmpty(creatureId) || index < 0 || index >= cells.Length ||
                cells[index].Claimant != creatureId)
                return false;
            cells[index].Claimant = null;
            if (worked)
                cells[index].Visits++;
            ClaimCount--;
            if (done)
            {
                cells[index].Done = true;
                remaining--;
            }
            return done && IsComplete;
        }

        public DigAreaSaveData Capture() => new()
        {
            id = Id, number = Number, regionId = RegionId, x = X, z = Z, sizeX = SizeX, sizeZ = SizeZ
        };
    }
}
