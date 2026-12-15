using System;
using System.Collections.Generic;

namespace Atlantis.Core
{
    public enum DigResult { Dug, Duplicate, Full, NothingToDig, Locked, HardLayer, Protected, RockHit, Drilling }
    public enum DigMask { Legacy, Scoop, Disc, Strip, HardTile }

    // A brush in region-local metres. A mass-targeted brush uses Depth as its maximum centre drop.
    public readonly struct DigBrush
    {
        public readonly float X, Z, Radius, Depth;
        public readonly double TargetGrams;
        public readonly float RadiusGrowthPerMetre;
        public readonly bool Disperses, CutsHardLayer;
        public readonly float AxisX, AxisZ, Aspect;
        public readonly int SurfaceLimitMm;
        public readonly DigMask Mask;
        public readonly float FalloffWidth;
        public readonly int WallSlopePercent;

        // Scoop and strip feather across the nominal edge. The vacuum keeps its entire original disc.
        public float OuterRadius => Radius + (Mask == DigMask.Disc ? FalloffWidth : FalloffWidth * 0.5f);
        public float OuterHalfWidth => Mask == DigMask.Strip ? Radius * Aspect + FalloffWidth * 0.5f : OuterRadius * Aspect;

        public DigBrush(float x, float z, float radius, float depth, double targetGrams = 0,
            float radiusGrowthPerMetre = 0f, bool disperses = false, bool cutsHardLayer = false,
            float axisX = 0f, float axisZ = 1f, float aspect = 1f, int surfaceLimitMm = 0, DigMask mask = DigMask.Legacy,
            float falloffWidth = 0f, int wallSlopePercent = 0)
        {
            X = x;
            Z = z;
            Radius = radius;
            Depth = depth;
            TargetGrams = targetGrams;
            RadiusGrowthPerMetre = radiusGrowthPerMetre;
            Disperses = disperses;
            CutsHardLayer = cutsHardLayer;
            AxisX = axisX;
            AxisZ = axisZ;
            Aspect = aspect;
            SurfaceLimitMm = surfaceLimitMm;
            Mask = mask;
            FalloffWidth = mask is DigMask.Scoop or DigMask.Disc or DigMask.Strip ? Math.Max(0f, falloffWidth) : 0f;
            WallSlopePercent = wallSlopePercent;
        }
    }

    public readonly struct DigOutcome
    {
        public readonly DigResult Result;
        public readonly long Grams;
        public readonly int ChangedSamples;
        public readonly double VolumeLitres;
        public readonly long CarriedGrams, DiscardedGrams;

        public DigOutcome(DigResult result, long grams = 0, int changedSamples = 0, double volumeLitres = 0,
            long carriedGrams = 0, long discardedGrams = 0)
        {
            Result = result;
            Grams = grams;
            ChangedSamples = changedSamples;
            VolumeLitres = volumeLitres;
            CarriedGrams = carriedGrams;
            DiscardedGrams = discardedGrams;
        }
    }

    // Shared diver sediment in grams. Region amounts retain the origin of material taken to the boat.
    public sealed class SedimentStock
    {
        private readonly Dictionary<string, long> regions = new(StringComparer.Ordinal);
        private List<string> transferRegionIds;
        private readonly HashSet<string> registeredRegions = new(StringComparer.Ordinal);
        private HashSet<ExcavationState> savedRegions;
        public long Grams { get; private set; }
        private long capacityGrams;
        public long CapacityGrams
        {
            get
            {
#if UNITY_EDITOR || ATLANTIS_DEV
                if (DeveloperUnlimitedCapacity)
                    return long.MaxValue;
#endif
                return capacityGrams;
            }
            set => capacityGrams = value;
        }
#if UNITY_EDITOR || ATLANTIS_DEV
        private const double DeveloperDigWindow = 5d;
        private Queue<(double Time, double Litres)> developerDigs;
        private double developerRecentLitres;
        internal bool DeveloperUnlimitedCapacity { get; set; }
        internal long NormalCapacityGrams => capacityGrams;
        internal double DeveloperDugLitres { get; private set; }

        // Public: ExcavationSite (Atlantis.Player) records digs; Core grants internals only to DevTools and tests.
        public void RecordDeveloperDig(double now, double litres)
        {
            developerDigs ??= new Queue<(double, double)>();
            developerDigs.Enqueue((now, litres));
            developerRecentLitres += litres;
            DeveloperDugLitres += litres;
            TrimDeveloperDigs(now);
        }

        internal double DeveloperDigRate(double now)
        {
            TrimDeveloperDigs(now);
            return developerRecentLitres / DeveloperDigWindow;
        }

        private void TrimDeveloperDigs(double now)
        {
            if (developerDigs == null)
                return;
            while (developerDigs.TryPeek(out var dig) && dig.Time <= now - DeveloperDigWindow)
                developerRecentLitres -= developerDigs.Dequeue().Litres;
            if (developerDigs.Count == 0)
                developerRecentLitres = 0d;
        }

        internal long DrainDeveloperCompanion(SedimentStock companion)
        {
            long grams = companion.Grams;
            foreach (var region in companion.CaptureRegions())
                companion.Take(region.regionId, region.grams);
            DepositedGrams += grams;
            return grams;
        }
#endif
        public long DepositedGrams { get; private set; }
        public long DispersedGrams { get; private set; }
        public long Free => Math.Max(0, CapacityGrams - Grams);

        internal bool AllowsOverflow { get; }

        public SedimentStock(long capacityGrams, bool allowsOverflow = true)
        {
            CapacityGrams = Math.Max(0, capacityGrams);
            AllowsOverflow = allowsOverflow;
        }

        public long TransferTo(SedimentStock destination) => TransferTo(destination, long.MaxValue);

        public long TransferTo(SedimentStock destination, long maxGrams)
        {
            if (destination == null || destination == this || maxGrams <= 0)
                return 0;

            long remaining = Math.Min(maxGrams, Math.Min(Grams, destination.Free));
            if (remaining == 0)
                return 0;
            if (regions.Count == 1)
            {
                var source = regions.GetEnumerator();
                source.MoveNext();
                var entry = source.Current;
                long amount = Math.Min(remaining, entry.Value);
                destination.Add(entry.Key, Take(entry.Key, amount));
                return amount;
            }

            // The stock mutates as it is transferred. Reuse a sorted list of keys to keep region order stable.
            transferRegionIds ??= new List<string>(regions.Count);
            foreach (var region in regions)
            {
                int index = transferRegionIds.Count;
                transferRegionIds.Add(region.Key);
                // A stock usually has one region. Insert the few remaining keys in ordinal order.
                while (index > 0 && StringComparer.Ordinal.Compare(transferRegionIds[index - 1], region.Key) > 0)
                {
                    transferRegionIds[index] = transferRegionIds[index - 1];
                    index--;
                }
                transferRegionIds[index] = region.Key;
            }
            long moved = 0;
            foreach (string regionId in transferRegionIds)
            {
                long amount = Math.Min(remaining, regions[regionId]);
                destination.Add(regionId, Take(regionId, amount));
                moved += amount;
                remaining -= amount;
                if (remaining == 0)
                    break;
            }
            transferRegionIds.Clear();
            return moved;
        }

        public void RestrictDiggingTo(IEnumerable<ExcavationState> registeredRegions) =>
            savedRegions = new HashSet<ExcavationState>(registeredRegions);

        internal bool AllowsDigging(ExcavationState region) => savedRegions == null || savedRegions.Contains(region);

        public void RegisterRegion(string regionId)
        {
            registeredRegions.Add(regionId);
            regions.EnsureCapacity(registeredRegions.Count + regions.Count);
        }

        internal void Add(string regionId, long grams)
        {
            Grams += grams;
            if (grams > 0)
                regions[regionId] = regions.TryGetValue(regionId, out long current) ? current + grams : grams;
        }
        internal void Disperse(long grams) => DispersedGrams += grams;

        public void ReplaceResetRegion(ExcavationState previous, ExcavationState replacement)
        {
            if (previous.RegionId != replacement.RegionId)
                throw new ArgumentException("A reset must keep the region ID.", nameof(replacement));
            RemoveCarriedRegion(previous.RegionId);
            DispersedGrams -= previous.DispersedGrams;
            if (savedRegions?.Remove(previous) == true)
                savedRegions.Add(replacement);
        }

        public long RemoveCarriedRegion(string regionId) =>
            regions.TryGetValue(regionId, out long carried) ? Take(regionId, carried) : 0;

        public SedimentRegionMass[] CaptureRegions()
        {
            var result = new SedimentRegionMass[regions.Count];
            int index = 0;
            foreach (var region in regions)
                result[index++] = new SedimentRegionMass { regionId = region.Key, grams = region.Value };
            Array.Sort(result, (left, right) => StringComparer.Ordinal.Compare(left.regionId, right.regionId));
            return result;
        }

        internal long Take(string regionId, long grams)
        {
            long remaining = regions[regionId] - grams;
            if (remaining == 0)
                regions.Remove(regionId);
            else
                regions[regionId] = remaining;
            Grams -= grams;
            return grams;
        }

        internal void RecordDeposit(long grams) => DepositedGrams += grams;

        public long DepositAll()
        {
            long moved = Grams;
            RecordDeposit(moved);
            Grams = 0;
            regions.Clear();
            return moved;
        }

        public void Restore(long grams, long deposited, long dispersed = 0, SedimentRegionMass[] carriedRegions = null)
        {
            Grams = Math.Max(0, grams);
            DepositedGrams = Math.Max(0, deposited);
            DispersedGrams = Math.Max(0, dispersed);
            regions.Clear();
            foreach (var region in carriedRegions ?? Array.Empty<SedimentRegionMass>())
                regions.Add(region.regionId, region.grams);
            regions.EnsureCapacity(registeredRegions.Count + regions.Count);
        }
    }

    // Authority for one excavation region: applies dig commands to the grid and the sediment stock in one step.
    public sealed class ExcavationState
    {
        // grams = cornerDropSum[mm] × spacing[mm]² × density[kg/m³] / 6e6; the remainder carries between digs.
        internal const long GramDenominator = 6_000_000;
        public const int LegacyDensityKgPerM3 = 1600;
        public const int HardTileSizeMm = 500;
        public const float HardTileSize = HardTileSizeMm / 1000f;

        private readonly (int index, float weight, int drop)[] samples;
        private readonly List<(int index, int heightMm)> changes;
        private readonly HashSet<string> brokenRocks = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> damagedRocks = new(StringComparer.Ordinal);
        private int sampleCount;
        private bool blockedByHardLayer;
        private bool fractionalVacuum;
        private double[] vacuumRemainders, plannedVacuumRemainders;
        private ExcavationSaveData pending;
        private readonly int maxSlopeStepMm, maxDiagonalSlopeStepMm;
        private int drillTileX, drillTileZ, drillTicks;

        public ExcavationGrid Grid { get; }
        public string RegionId { get; }
        public int GridVersion { get; }
        public int DensityKgPerM3 { get; }
        public string ProfileId { get; }
        public long Remainder { get; private set; }
        public long DispersedGrams { get; private set; }
        public long RemovedGrams { get; private set; }
#if UNITY_EDITOR || ATLANTIS_DEV
        // Test supply is accounted separately from the mass measured by the excavation grid.
        private long developerSupplyGrams;

        internal long AddDeveloperSediment(SedimentStock stock, long grams)
        {
            if (stock == null || grams <= 0 || IsLockedFor(stock))
                return 0;
            long added = Math.Min(grams, stock.Free);
            developerSupplyGrams = checked(developerSupplyGrams + added);
            stock.Add(RegionId, added);
            return added;
        }

        public void PreserveDeveloperSedimentOnReset(ExcavationState previous, SedimentStock stock, long companionDiscarded = 0)
        {
            long carried = Array.Find(stock.CaptureRegions(), entry => entry.regionId == RegionId).grams;
            developerSupplyGrams = checked(previous.RemovedGrams - previous.DispersedGrams +
                previous.developerSupplyGrams - carried - companionDiscarded);
        }
#endif
        public bool DiscardOverflow { get; }
        public long LastCommandId { get; private set; }
        public int DrillStage { get; private set; }
        // A save made for another grid version is kept but not applied; digging stays off so the same sediment
        // cannot be dug and sold twice.
        public bool Locked { get; private set; }

        public ExcavationState(string regionId, int gridVersion, ExcavationGrid grid, int densityKgPerM3,
            string profileId = null, int slopePercent = 50, bool discardOverflow = false)
        {
            if (string.IsNullOrWhiteSpace(regionId) || grid == null || densityKgPerM3 <= 0 || slopePercent < 0)
                throw new ArgumentException("A region id, a grid, a positive density and a nonnegative slope are required.");
            RegionId = regionId;
            GridVersion = gridVersion;
            Grid = grid;
            DensityKgPerM3 = densityKgPerM3;
            ProfileId = profileId ?? string.Empty;
            DiscardOverflow = discardOverflow;
            if (slopePercent > 0)
            {
                double slopeStepMm = grid.SpacingMm * (double)slopePercent / 100;
                maxSlopeStepMm = Math.Max(1, (int)Math.Floor(slopeStepMm));
                maxDiagonalSlopeStepMm = Math.Max(1, (int)Math.Floor(slopeStepMm * Math.Sqrt(2)));
            }
            samples = new (int, float, int)[grid.SamplesX * grid.SamplesZ];
            changes = new List<(int, int)>(samples.Length);
            if (ProfileId == "C")
            {
                vacuumRemainders = new double[samples.Length];
                plannedVacuumRemainders = new double[samples.Length];
            }
        }

        private long GramFactor => (long)Grid.SpacingMm * Grid.SpacingMm * DensityKgPerM3;
        private int HardTileSamples => HardTileSizeMm % Grid.SpacingMm == 0 ? HardTileSizeMm / Grid.SpacingMm : 0;

        public long NextCommandId => LastCommandId + 1;

        // The perimeter is pinned. Every movable sample contributes to six triangle corners.
        public bool HasDigCapacity(SedimentStock stock) => (DiscardOverflow && stock.AllowsOverflow) || (stock.Free > 0 &&
            (6 * GramFactor + Remainder) / GramDenominator <= stock.Free);

        public bool CanDig(DigBrush brush, SedimentStock stock) => Preview(brush, stock) == DigResult.Dug;

        public bool IsLockedFor(SedimentStock stock) => Locked || stock?.AllowsDigging(this) == false;

        public DigResult Preview(DigBrush brush, SedimentStock stock) =>
            IsLockedFor(stock) ? DigResult.Locked : Plan(NextCommandId, brush, stock, out _, out _);

        public bool IsRockBroken(string id) => brokenRocks.Contains(id);
        public int HitsOnRock(string id) => damagedRocks.TryGetValue(id, out int hits) ? hits : 0;

        // A hit is one drill tick. Keep only partial damage until the stable id moves to the broken set.
        public bool HitRock(string id, int hitPoints)
        {
            if (Locked || string.IsNullOrWhiteSpace(id) || hitPoints <= 0 || IsRockBroken(id))
                return false;
            int hits = HitsOnRock(id);
            if (hits < hitPoints - 1)
                damagedRocks[id] = hits + 1;
            else
            {
                damagedRocks.Remove(id);
                brokenRocks.Add(id);
            }
            return true;
        }

        public DigOutcome Dig(long commandId, DigBrush brush, SedimentStock stock)
        {
            if (brush.Mask == DigMask.HardTile)
                throw new ArgumentException("A hard tile requires a staged drill tick.", nameof(brush));
            return CommitDig(commandId, brush, stock);
        }

        public void ResetDrill()
        {
            drillTicks = 0;
            DrillStage = 0;
        }

        // One accepted tick per command. An unfinished tile stroke is transient, like a shovel windup.
        public DigOutcome DrillTile(long commandId, DigBrush tile, SedimentStock stock, int ticksPerStage)
        {
            if (tile.Mask != DigMask.HardTile || !tile.Disperses || ticksPerStage <= 0)
                throw new ArgumentException("A dispersing hard tile and a positive stage duration are required.");
            if (IsLockedFor(stock))
                return new DigOutcome(DigResult.Locked);
            if (commandId <= LastCommandId)
                return new DigOutcome(DigResult.Duplicate);
            DigResult result = Preview(tile, stock);
            if (result != DigResult.Dug)
            {
                ResetDrill();
                return new DigOutcome(result);
            }

            int x = (int)Math.Floor(tile.X / HardTileSize);
            int z = (int)Math.Floor(tile.Z / HardTileSize);
            if (drillTileX != x || drillTileZ != z)
                ResetDrill();
            drillTileX = x;
            drillTileZ = z;
            DrillStage = ++drillTicks / ticksPerStage;
            if (DrillStage >= 3)
            {
                ResetDrill();
                return CommitDig(commandId, tile, stock);
            }

            LastCommandId = commandId;
            return new DigOutcome(DigResult.Drilling);
        }

        private DigOutcome CommitDig(long commandId, DigBrush brush, SedimentStock stock)
        {
            if (IsLockedFor(stock))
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
                if (fractionalVacuum)
                    vacuumRemainders[index] = plannedVacuumRemainders[i];
                if (drop > 0)
                    changes.Add((index, Grid.HeightMm(index % Grid.SamplesX, index / Grid.SamplesX) - drop));
            }
            LastCommandId = commandId;
            if (changes.Count > 0)
                Grid.Lower(changes);
            double volumeLitres = (numerator - Remainder) / (double)GramDenominator / DensityKgPerM3;
            long dug = numerator / GramDenominator;
            Remainder = numerator % GramDenominator;
            long carried = brush.Disperses ? 0 : Math.Min(dug, stock.Free);
            long discarded = brush.Disperses ? 0 : dug - carried;
            long dispersed = dug - carried;
            RemovedGrams += dug;
            if (dispersed > 0)
            {
                DispersedGrams += dispersed;
                stock.Disperse(dispersed);
            }
            stock.Add(RegionId, carried);
            return new DigOutcome(DigResult.Dug, dug, changes.Count, volumeLitres, carried, discarded);
        }

        private DigResult Plan(long commandId, DigBrush brush, SedimentStock stock, out double scale, out long numerator)
        {
            scale = 1.0;
            numerator = 0;
            if (stock == null || brush.Radius <= 0f || (brush.Mask != DigMask.HardTile && brush.Depth <= 0f))
                return DigResult.NothingToDig;

            bool discardOverflow = DiscardOverflow && stock.AllowsOverflow;
            bool byMass = brush.TargetGrams > 0;
            if (!brush.Disperses && byMass && !HasDigCapacity(stock))
                return DigResult.Full;
            // As the pit deepens, collecting tools widen their cut so its slopes can recede.
            float radius = brush.Radius;
            if (byMass && brush.RadiusGrowthPerMetre > 0f)
                radius += (Grid.SampleBaseHeight(brush.X, brush.Z) - Grid.SampleHeight(brush.X, brush.Z)) *
                    brush.RadiusGrowthPerMetre;
            sampleCount = 0;
            blockedByHardLayer = false;
            fractionalVacuum = ProfileId == "C" && !byMass && brush.Mask == DigMask.Disc && brush.FalloffWidth > 0f;
            if (brush.Mask == DigMask.HardTile)
                PlanHardTile(brush);
            else
            {
                GetBounds(brush, radius, out int x0, out int z0, out int x1, out int z1);
                if (byMass)
                    PlanMass(brush, radius, commandId, brush.Disperses || discardOverflow ? long.MaxValue : stock.Free,
                        x0, z0, x1, z1);
                else
                    PlanDepth(brush, radius, x0, z0, x1, z1);
            }
            numerator = Numerator(scale);
            if (numerator == Remainder)
            {
                // An eligible vacuum tick can round to zero when only the rim has room.
                // Keep that fraction without lowering any samples or accounting for any sediment.
                if (fractionalVacuum && sampleCount > 0)
                    return brush.Disperses || HasDigCapacity(stock) ? DigResult.Dug : DigResult.Full;
                return blockedByHardLayer ? DigResult.HardLayer : DigResult.NothingToDig;
            }
            if (brush.Disperses || discardOverflow)
                return DigResult.Dug;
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
            if (brush.Mask != DigMask.Legacy)
            {
                // A flat mask quantizes many samples at once. Spend the remaining capacity in 1 mm
                // increments so a bag with less than one full millimetre of the mask still collects sand.
                long perMm = 6 * GramFactor;
                long allowedMm = (stock.Free * GramDenominator + GramDenominator - 1 - Remainder) / perMm;
                long usedMm = (numerator - Remainder) / perMm;
                int start = (int)(commandId % sampleCount);
                for (int i = 0; i < sampleCount; i++)
                {
                    int sample = (start + i) % sampleCount;
                    int drop = ScaledDrop(sample, scale);
                    if (usedMm < allowedMm && drop < samples[sample].drop)
                    {
                        drop++;
                        usedMm++;
                    }
                    // A fully applied cut consumes its planned fraction. For a smaller cut the accepted
                    // depth is the applied whole millimetres, so its previous fraction stays available.
                    if (fractionalVacuum && (drop == 0 || drop < samples[sample].drop))
                        plannedVacuumRemainders[sample] = vacuumRemainders[samples[sample].index];
                    samples[sample].drop = drop;
                }
                scale = 1d;
                numerator = usedMm * perMm + Remainder;
            }
            return numerator == Remainder ? DigResult.Full : DigResult.Dug;
        }

        private void GetBounds(DigBrush brush, float radius, out int x0, out int z0, out int x1, out int z1)
        {
            float spacing = Grid.Spacing;
            float growth = radius - brush.Radius;
            float outer = brush.OuterRadius + growth;
            float halfWidth = brush.OuterHalfWidth + growth * brush.Aspect;
            float extentX = brush.Mask == DigMask.Strip
                ? outer * Math.Abs(brush.AxisX) + halfWidth * Math.Abs(brush.AxisZ) : outer;
            float extentZ = brush.Mask == DigMask.Strip
                ? outer * Math.Abs(brush.AxisZ) + halfWidth * Math.Abs(brush.AxisX) : outer;
            x0 = Math.Max(0, (int)Math.Floor((brush.X - extentX) / spacing));
            z0 = Math.Max(0, (int)Math.Floor((brush.Z - extentZ) / spacing));
            x1 = Math.Min(Grid.CellsX, (int)Math.Ceiling((brush.X + extentX) / spacing));
            z1 = Math.Min(Grid.CellsZ, (int)Math.Ceiling((brush.Z + extentZ) / spacing));
        }

        private float Falloff(DigBrush brush, float radius, int x, int z)
        {
            float dx = x * Grid.Spacing - brush.X, dz = z * Grid.Spacing - brush.Z;
            float width = brush.FalloffWidth;
            if (width > 0f && brush.Mask == DigMask.Strip)
            {
                float along = Math.Abs(dx * brush.AxisX + dz * brush.AxisZ);
                float across = Math.Abs(dx * brush.AxisZ - dz * brush.AxisX);
                float growth = radius - brush.Radius;
                return SoftEdge((brush.OuterRadius + growth - along) / width) *
                    SoftEdge((brush.OuterHalfWidth + growth * brush.Aspect - across) / width);
            }
            if (brush.Aspect < 1f || brush.Mask == DigMask.Strip)
            {
                float across = (dx * brush.AxisZ - dz * brush.AxisX) / brush.Aspect;
                dx = dx * brush.AxisX + dz * brush.AxisZ;
                dz = across;
            }
            if (brush.Mask == DigMask.Strip)
                return Math.Abs(dx) <= radius && Math.Abs(dz) <= radius ? 1f : 0f;

            float distanceSquared = dx * dx + dz * dz;
            if (width > 0f && brush.Mask is DigMask.Scoop or DigMask.Disc)
            {
                float outer = brush.OuterRadius + (radius - brush.Radius);
                float inner = Math.Max(0f, outer - width);
                if (distanceSquared <= inner * inner)
                    return 1f;
                return distanceSquared >= outer * outer ? 0f : SoftEdge((outer - (float)Math.Sqrt(distanceSquared)) / width);
            }
            float falloff = 1f - distanceSquared / (radius * radius);
            return brush.Mask switch
            {
                DigMask.Scoop => (float)Math.Sqrt(Math.Max(0f, falloff)),
                DigMask.Disc => falloff >= 0f ? 1f : 0f,
                _ => Math.Max(0f, falloff)
            };
        }

        private static float SoftEdge(float t)
        {
            t = Math.Clamp(t, 0f, 1f);
            return t * t * (3f - 2f * t);
        }

        private int CutLimit(DigBrush brush, int x, int z, bool limitSlope)
        {
            int height = Grid.HeightMm(x, z);
            int floor = Grid.FloorMm(x, z);
            if (brush.SurfaceLimitMm > 0)
                floor = Math.Max(floor, Grid.BaseMm(x, z) - brush.SurfaceLimitMm);
            int hardTop = Grid.HardTopMm(x, z);
            if (!brush.CutsHardLayer && hardTop > floor)
            {
                blockedByHardLayer |= height <= hardTop;
                floor = hardTop;
            }
            int room = Math.Max(0, height - floor);
            return limitSlope && maxSlopeStepMm > 0
                ? Math.Min(room, Grid.ReposeDropLimitMm(x, z, maxSlopeStepMm, maxDiagonalSlopeStepMm)) : room;
        }

        private void PlanDepth(DigBrush brush, float radius, int x0, int z0, int x1, int z1)
        {
            int wallStepMm = Grid.SpacingMm * brush.WallSlopePercent / 100;
            int wallDiagonalStepMm = (int)(wallStepMm * Math.Sqrt(2));
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float depthMm = brush.Depth * Falloff(brush, radius, x, z) * 1000f;
                if (depthMm <= 0f)
                    continue;
                int index = Grid.Index(x, z);
                double totalMm = depthMm;
                if (fractionalVacuum)
                    totalMm += vacuumRemainders[index];
                int requested = fractionalVacuum ? (int)Math.Floor(totalMm + 0.5d) : (int)Math.Round(depthMm);
                if (requested <= 0 && !fractionalVacuum)
                    continue;

                int room = CutLimit(brush, x, z, brush.Mask == DigMask.Legacy && brush.Disperses);
                if (wallStepMm > 0)
                    room = Math.Min(room, Grid.ReposeDropLimitMm(x, z, wallStepMm, wallDiagonalStepMm));
                if (room <= 0)
                    continue;
                int drop = Math.Min(requested, room);
                if (fractionalVacuum)
                    plannedVacuumRemainders[sampleCount] = drop == room ? 0d : totalMm - requested;
                samples[sampleCount++] = (index, 0f, drop);
            }
        }

        private void PlanHardTile(DigBrush tile)
        {
            int side = HardTileSamples;
            int x0 = (int)Math.Floor(tile.X / HardTileSize) * side;
            int z0 = (int)Math.Floor(tile.Z / HardTileSize) * side;
            // A half-open tile owns each interior sample once, even at a chunk boundary.
            if (side == 0 || x0 <= 0 || z0 <= 0 || x0 + side > Grid.CellsX || z0 + side > Grid.CellsZ)
                return;
            for (int z = z0; z < z0 + side; z++)
            for (int x = x0; x < x0 + side; x++)
            {
                int floor = Grid.FloorMm(x, z), hardTop = Grid.HardTopMm(x, z);
                if (hardTop <= floor || Grid.HeightMm(x, z) != hardTop)
                {
                    sampleCount = 0;
                    return;
                }
                samples[sampleCount++] = (Grid.Index(x, z), 0f, hardTop - floor);
            }
        }

        private void PlanMass(DigBrush brush, float radius, long commandId, long freeGrams,
            int x0, int z0, int x1, int z1)
        {
            double totalWeight = 0;
            for (int z = z0; z <= z1; z++)
            for (int x = x0; x <= x1; x++)
            {
                float falloff = Falloff(brush, radius, x, z);
                int limit = falloff > 0f ? CutLimit(brush, x, z, limitSlope: true) : 0;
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

        public ExcavationSaveData Capture(SedimentStock stock, IEnumerable<string> exposed, bool shared = false)
        {
            if (Locked && pending != null)
                return pending;
            var chunks = new List<ExcavationChunkSaveData>();
            int n = ExcavationGrid.ChunkCells + 1;
            for (int cz = 0; cz < Grid.ChunksZ; cz++)
            for (int cx = 0; cx < Grid.ChunksX; cx++)
            {
                int index = Grid.ChunkIndex(cx, cz);
                if (!Grid.HasDrops(index))
                    continue;
                var drops = new int[n * n];
                for (int z = 0; z < n; z++)
                for (int x = 0; x < n; x++)
                {
                    int gx = cx * ExcavationGrid.ChunkCells + x, gz = cz * ExcavationGrid.ChunkCells + z;
                    drops[z * n + x] = Grid.BaseMm(gx, gz) - Grid.HeightMm(gx, gz);
                }
                chunks.Add(new ExcavationChunkSaveData
                {
                    chunkX = cx, chunkZ = cz, revision = Grid.Revision(index), dropMm = drops
                });
            }
            var partial = new List<ExcavationRockSaveData>();
            foreach (var rock in damagedRocks)
                partial.Add(new ExcavationRockSaveData { id = rock.Key, hits = rock.Value });
            List<ExcavationVacuumRemainderSaveData> fractions = null;
            if (vacuumRemainders != null)
                for (int i = 0; i < vacuumRemainders.Length; i++)
                    if (vacuumRemainders[i] != 0d)
                    {
                        fractions ??= new List<ExcavationVacuumRemainderSaveData>();
                        fractions.Add(new ExcavationVacuumRemainderSaveData { sampleIndex = i, fractionMm = vacuumRemainders[i] });
                    }
            return new ExcavationSaveData
            {
                regionId = RegionId,
                gridVersion = GridVersion,
                profileId = ProfileId,
                densityKgPerM3 = DensityKgPerM3,
                sampleSpacingMm = shared ? Grid.SpacingMm : 0,
                lastCommandId = LastCommandId,
                remainder = Remainder,
                sedimentGrams = shared ? 0 : stock?.Grams ?? 0,
                depositedGrams = shared ? 0 : stock?.DepositedGrams ?? 0,
                dispersedGrams = DispersedGrams,
                removedGrams = shared ? RemovedGrams : 0,
#if UNITY_EDITOR || ATLANTIS_DEV
                developerSupplyGrams = shared ? developerSupplyGrams : 0,
#endif
                vacuumRemainders = fractions?.ToArray(),
                brokenRocks = new List<string>(brokenRocks).ToArray(),
                damagedRocks = partial.ToArray(),
                chunks = chunks.ToArray(),
                exposed = exposed != null ? new List<string>(exposed).ToArray() : Array.Empty<string>()
            };
        }

        public bool IsValid(ExcavationSaveData data, bool shared = false) => Validate(data, shared, out _);

        private bool Validate(ExcavationSaveData data, bool shared, out int[] drops)
        {
            drops = null;
            if (IsEmpty(data))
                return true;
            if (string.IsNullOrEmpty(data.regionId) || data.chunks == null || data.exposed == null ||
                Array.IndexOf(data.exposed, null) >= 0 || data.remainder < 0 || data.remainder >= GramDenominator ||
                data.lastCommandId < 0 || data.lastCommandId == long.MaxValue || data.sedimentGrams < 0 ||
                data.depositedGrams < 0 || data.dispersedGrams < 0 || !ValidRocks(data))
                return false;
            if (shared && (data.sedimentGrams != 0 || data.depositedGrams != 0 ||
                data.removedGrams < data.dispersedGrams))
                return false;
            if (shared && (data.regionId != RegionId || data.gridVersion != GridVersion))
                return true; // The original layout is needed to validate and apply its geometry.
            if (shared && data.sampleSpacingMm != 0 && data.sampleSpacingMm != Grid.SpacingMm)
                return false;
            int savedDensity = data.densityKgPerM3 == 0 && string.IsNullOrEmpty(data.profileId)
                ? LegacyDensityKgPerM3 : data.densityKgPerM3;
            if ((data.profileId ?? string.Empty) != ProfileId || savedDensity != DensityKgPerM3)
                return false;
            if (ProfileId != "C" && data.vacuumRemainders?.Length > 0)
                return false;
            if (data.regionId != RegionId || data.gridVersion != GridVersion)
                return true; // kept as is and locked, never applied
            int previousSample = -1;
            if (data.vacuumRemainders != null)
                foreach (var entry in data.vacuumRemainders)
                {
                    if (data.lastCommandId == 0 || entry.sampleIndex <= previousSample || entry.sampleIndex >= samples.Length ||
                        !(entry.fractionMm >= -0.5d && entry.fractionMm < 0.5d))
                        return false;
                    int x = entry.sampleIndex % Grid.SamplesX, z = entry.sampleIndex / Grid.SamplesX;
                    if (Grid.BaseMm(x, z) <= Grid.FloorMm(x, z))
                        return false;
                    previousSample = entry.sampleIndex;
                }
            int n = ExcavationGrid.ChunkCells + 1;
            var seen = new HashSet<int>();
            var savedDrops = new int[Grid.SamplesX * Grid.SamplesZ];
            drops = savedDrops;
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
            if (ProfileId == "C" && !ValidHardTiles(drops))
                return false;
            // Every gram ever dug is carried, deposited or dispersed.
            // Compared as quotient and remainder so huge edited gram counts cannot wrap around.
            long dug;
            try
            {
                dug = checked(Grid.CornerDropSum(0, 0, Grid.CellsX, Grid.CellsZ, i => savedDrops[i]) * GramFactor);
            }
            catch (OverflowException)
            {
                return false;
            }
            long grams = dug / GramDenominator;
            if (shared)
                return data.remainder == dug % GramDenominator && data.removedGrams == grams;
            return data.remainder == dug % GramDenominator && data.sedimentGrams <= grams &&
                data.depositedGrams <= grams - data.sedimentGrams &&
                data.dispersedGrams == grams - data.sedimentGrams - data.depositedGrams;
        }

        private bool ValidHardTiles(int[] drops)
        {
            int side = HardTileSamples;
            if (side == 0)
                return false;
            for (int z0 = 0; z0 < Grid.CellsZ; z0 += side)
            for (int x0 = 0; x0 < Grid.CellsX; x0 += side)
            {
                int x1 = Math.Min(Grid.CellsX, x0 + side), z1 = Math.Min(Grid.CellsZ, z0 + side);
                bool complete = x0 > 0 && z0 > 0 && x1 == x0 + side && z1 == z0 + side;
                bool hardCut = false;
                for (int z = z0; z < z1; z++)
                for (int x = x0; x < x1; x++)
                {
                    int hardTop = Grid.HardTopMm(x, z), floor = Grid.FloorMm(x, z);
                    int drop = drops[Grid.Index(x, z)], original = Grid.BaseMm(x, z);
                    hardCut |= hardTop > floor && drop > (long)original - hardTop;
                    complete &= hardTop > floor && drop == (long)original - floor;
                }
                if (hardCut && !complete)
                    return false;
            }
            return true;
        }

        private static bool ValidRocks(ExcavationSaveData data)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (data.brokenRocks != null)
                foreach (string id in data.brokenRocks)
                    if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                        return false;
            if (data.damagedRocks != null)
                foreach (var rock in data.damagedRocks)
                    if (rock == null || string.IsNullOrWhiteSpace(rock.id) || rock.hits <= 0 || !ids.Add(rock.id))
                        return false;
            return true;
        }

        // JsonUtility writes an absent block as an empty object; both mean "nothing dug yet".
        public static bool IsEmpty(ExcavationSaveData data) =>
            data == null || (string.IsNullOrEmpty(data.regionId) && data.gridVersion == 0 && data.lastCommandId == 0 &&
                string.IsNullOrEmpty(data.profileId) && data.densityKgPerM3 == 0 &&
                data.remainder == 0 && data.sedimentGrams == 0 && data.depositedGrams == 0 && data.removedGrams == 0 &&
                data.sampleSpacingMm == 0 &&
                data.dispersedGrams == 0 && (data.vacuumRemainders == null || data.vacuumRemainders.Length == 0) &&
                (data.brokenRocks == null || data.brokenRocks.Length == 0) &&
                (data.damagedRocks == null || data.damagedRocks.Length == 0) &&
                (data.chunks == null || data.chunks.Length == 0) && (data.exposed == null || data.exposed.Length == 0));

        // Returns false when the save belongs to another region layout; it is then kept and digging is locked.
        public bool Restore(ExcavationSaveData data, SedimentStock stock, bool shared = false)
        {
            if (IsEmpty(data))
                return true;
            if (!Validate(data, shared, out int[] drops))
                throw new ArgumentException("Invalid excavation save.");
            ResetDrill();
            if (data.regionId != RegionId || data.gridVersion != GridVersion)
            {
                pending = data;
                Locked = true;
                return false;
            }
            brokenRocks.Clear();
            damagedRocks.Clear();
            if (data.brokenRocks != null)
                brokenRocks.UnionWith(data.brokenRocks);
            if (data.damagedRocks != null)
                foreach (var rock in data.damagedRocks)
                    damagedRocks.Add(rock.id, rock.hits);
            Grid.RestoreDrops(drops);
            LastCommandId = data.lastCommandId;
            Remainder = data.remainder;
            DispersedGrams = data.dispersedGrams;
            RemovedGrams = shared ? data.removedGrams : data.sedimentGrams + data.depositedGrams + data.dispersedGrams;
#if UNITY_EDITOR || ATLANTIS_DEV
            developerSupplyGrams = shared ? data.developerSupplyGrams : 0;
#endif
            if (vacuumRemainders != null)
                Array.Clear(vacuumRemainders, 0, vacuumRemainders.Length);
            if (data.vacuumRemainders?.Length > 0)
            {
                foreach (var entry in data.vacuumRemainders)
                    vacuumRemainders[entry.sampleIndex] = entry.fractionMm;
            }
            if (!shared)
                stock?.Restore(data.sedimentGrams, data.depositedGrams, data.dispersedGrams);
            return true;
        }
    }
}
