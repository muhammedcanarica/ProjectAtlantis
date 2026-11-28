using System.Linq;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

namespace Atlantis.Tests.EditMode
{
    public sealed class ExcavationTests
    {
        private const int Spacing = 500;
        private const int Density = 1600;

        private static ExcavationState Make(int chunksX = 2, int chunksZ = 1, int baseMm = 0, int floorMm = -3000,
            int spacing = Spacing, int version = 1, ExcavationProfile profile = null, string profileId = null,
            int? density = null)
        {
            int count = (chunksX * ExcavationGrid.ChunkCells + 1) * (chunksZ * ExcavationGrid.ChunkCells + 1);
            var grid = new ExcavationGrid(chunksX, chunksZ, spacing, Enumerable.Repeat(baseMm, count).ToArray(),
                Enumerable.Repeat(floorMm, count).ToArray());
            return new ExcavationState("region.test", version, grid, density ?? profile?.DensityKgPerM3 ?? Density,
                profileId, profile?.SlopePercent ?? 50);
        }

        // Exact invariant: everything dug (grams × denominator + remainder) equals the triangle volume of the
        // current surface relative to its base.
        private static void AssertMassConserved(ExcavationState state, long dugGrams)
        {
            ExcavationGrid grid = state.Grid;
            long sum = grid.CornerDropSum(0, 0, grid.CellsX, grid.CellsZ,
                i => grid.BaseMm(i % grid.SamplesX, i / grid.SamplesX) - grid.HeightMm(i % grid.SamplesX, i / grid.SamplesX));
            long numerator = sum * grid.SpacingMm * grid.SpacingMm * state.DensityKgPerM3;
            Assert.That(dugGrams * 6_000_000 + state.Remainder, Is.EqualTo(numerator));
        }

        private static ExcavationToolDefinition LoadTool(string name)
        {
            var definition = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(
                $"Assets/Atlantis/Content/Data/Excavation/Tool_{name}.asset");
            Assert.That(definition, Is.Not.Null);
            return definition;
        }

        private static ExcavationProfile LoadProfile(string name)
        {
            var profile = AssetDatabase.LoadAssetAtPath<ExcavationProfile>(
                $"Assets/Atlantis/Content/Data/Excavation/Profile_{name}.asset");
            Assert.That(profile, Is.Not.Null);
            return profile;
        }

        [TestCase("A_Balanced")]
        [TestCase("B_Arcade")]
        public void ProfileShovelHitsVolumeAndLowersOneSpotToTheFloor(string name)
        {
            ExcavationProfile profile = LoadProfile(name);
            ExcavationState state = Make(spacing: 125, floorMm: -600, profile: profile, profileId: name);
            var stock = new SedimentStock(profile.CapacityGrams);
            var brush = profile.Brush(ExcavationToolMode.Press, 4.375f, 2.375f);
            float target = profile.Balance(ExcavationToolMode.Press).targetLitres;
            int height = 0;
            for (int i = 0; i < 240 && height > -600; i++)
            {
                DigOutcome dig = state.Dig(state.NextCommandId, brush, stock);
                Assert.That(dig.Result, Is.EqualTo(DigResult.Dug), $"Stroke {i + 1}");
                int next = state.Grid.HeightMm(35, 19);
                if (i < 10)
                {
                    Assert.That(dig.VolumeLitres, Is.EqualTo(target).Within(target * 0.15));
                    Assert.That(next, Is.LessThan(height), $"Stroke {i + 1}");
                }
                height = next;
            }
            Assert.That(height, Is.EqualTo(-600));
            AssertMassConserved(state, stock.Grams + stock.DepositedGrams);
            Assert.That(state.IsValid(state.Capture(stock, null)), Is.True);
        }

        [TestCase("A_Balanced")]
        [TestCase("B_Arcade")]
        public void ProfileVacuumHitsVolumePerSecondOnFlatGrid(string name)
        {
            ExcavationProfile profile = LoadProfile(name);
            ExcavationState state = Make(spacing: 125, profile: profile, profileId: name);
            var stock = new SedimentStock(profile.CapacityGrams);
            var brush = profile.Brush(ExcavationToolMode.Hold, 4.1f, 2.06f);
            var balance = profile.Balance(ExcavationToolMode.Hold);
            int ticksPerSecond = Mathf.RoundToInt(1 / balance.intervalSeconds);
            for (int second = 0; second < 4; second++)
            {
                double litres = 0;
                for (int i = 0; i < ticksPerSecond; i++)
                    litres += state.Dig(state.NextCommandId, brush, stock).VolumeLitres;
                Assert.That(litres, Is.EqualTo(balance.targetLitres).Within(balance.targetLitres * 0.15));
            }
            AssertMassConserved(state, stock.Grams);
        }

        [TestCase("A_Balanced", ExcavationToolMode.Press)]
        [TestCase("A_Balanced", ExcavationToolMode.Hold)]
        [TestCase("B_Arcade", ExcavationToolMode.Press)]
        [TestCase("B_Arcade", ExcavationToolMode.Hold)]
        public void CoinAndChestFirstExposureMeetPacingWithinOneBag(string name, ExcavationToolMode mode)
        {
            ExcavationProfile profile = LoadProfile(name);
            ExcavationState state = Make(chunksX: 4, chunksZ: 3, spacing: 125, profile: profile, profileId: name);
            var stock = new SedimentStock(profile.CapacityGrams);
            float interval = profile.Balance(mode).intervalSeconds;
            float bite = mode == ExcavationToolMode.Press ? interval * ExcavationTool.ShovelBiteProgress : 0;
            Measure(ExcavationLoot.Coin, "GoldCoin", 4f, 10, 20);
            Measure(ExcavationLoot.Chest, "SmallChest", 9f, 30, 60);
            Assert.That(stock.Free, Is.GreaterThan(0));
            AssertMassConserved(state, stock.Grams);

            void Measure(ExcavationLoot item, string meshName, float x, float earliest, float latest)
            {
                Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Atlantis/Content/Models/Meshes/Loot_{meshName}.asset");
                Assert.That(mesh, Is.Not.Null);
                float z = 4f + mesh.bounds.center.z, y = -profile.LootDepth(item);
                float modelY = y - mesh.bounds.max.y;
                Vector3[] vertices = mesh.vertices;
                var brush = profile.Brush(mode, x, z);
                float first = -1f;
                for (int i = 0; i < Mathf.CeilToInt(100 / interval); i++)
                {
                    Assert.That(state.Dig(state.NextCommandId, brush, stock).Result, Is.EqualTo(DigResult.Dug), item.ToString());
                    if (first < 0 && vertices.Any(vertex => state.Grid.SampleHeight(x + vertex.x, 4f + vertex.z)
                        < modelY + vertex.y - 0.0005f))
                    {
                        first = bite + i * interval;
                        Assert.That(first, Is.InRange(earliest, latest), $"First exposure of {item}");
                    }
                    if (first >= 0 && state.Grid.ExposedFraction(x - mesh.bounds.extents.x, z - mesh.bounds.extents.z,
                        x + mesh.bounds.extents.x, z + mesh.bounds.extents.z, Mathf.RoundToInt(y * 1000)) >= 0.6f)
                        return;
                }
                Assert.Fail($"{item} did not expose enough of its footprint.");
            }
        }

        [Test]
        public void DifferentProfileOrDensityIsRejectedBeforeRestoringTerrainOrSediment()
        {
            ExcavationProfile profile = LoadProfile("A_Balanced");
            ExcavationState original = Make(spacing: 125, profile: profile, profileId: "A");
            var stock = new SedimentStock(profile.CapacityGrams);
            original.Dig(original.NextCommandId, profile.Brush(ExcavationToolMode.Press, 4, 2), stock);
            ExcavationSaveData snapshot = original.Capture(stock, new[] { "coin" });
            Assert.That(original.IsValid(snapshot), Is.True);
            ExcavationState legacy = Make();
            ExcavationSaveData oldSnapshot = legacy.Capture(new SedimentStock(0), null);
            oldSnapshot.densityKgPerM3 = 0;
            Assert.That(legacy.IsValid(oldSnapshot), Is.True);
            Assert.That(original.IsValid(oldSnapshot), Is.False);

            foreach (ExcavationState other in new[]
            {
                Make(spacing: 125, profile: profile, profileId: "B"),
                Make(spacing: 125, profile: profile, profileId: "A", density: profile.DensityKgPerM3 + 1)
            })
            {
                var emptyStock = new SedimentStock(profile.CapacityGrams);
                Assert.That(other.IsValid(snapshot), Is.False);
                Assert.Throws<System.ArgumentException>(() => other.Restore(snapshot, emptyStock));
                Assert.That(other.Grid.SampleHeight(4, 2), Is.Zero);
                Assert.That(emptyStock.Grams, Is.Zero);
            }
        }

        [Test]
        public void ShovelAssetMovesHalfToTwoKgPerStrokeOnFineGrid()
        {
            ExcavationToolDefinition shovel = LoadTool("Shovel");
            var stock = new SedimentStock(60_000);
            ExcavationState state = Make(spacing: 125);
            for (int i = 0; i < 10; i++)
            {
                DigOutcome result = state.Dig(state.NextCommandId, shovel.Brush(0.65f + i * 0.73f, 2.03f), stock);
                Assert.That(result.Result, Is.EqualTo(DigResult.Dug));
                Assert.That(result.Grams, Is.InRange(500L, 2000L));
            }
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void ShovelPreviewMatchesDigThroughQuantizedExhaustion()
        {
            ExcavationState state = Make(chunksX: 3, chunksZ: 3, spacing: 125);
            DigBrush brush = LoadTool("Shovel").Brush(8.375f, 8.375f);
            var stock = new SedimentStock(60_000);
            for (int i = 0; i < 500; i++)
            {
                stock.DepositAll();
                bool canDig = state.CanDig(brush, stock);
                DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                Assert.That(canDig, Is.EqualTo(result.Result == DigResult.Dug), $"Stroke {i + 1}");
                if (result.Result == DigResult.NothingToDig)
                {
                    Assert.That(i, Is.GreaterThan(0));
                    AssertMassConserved(state, stock.Grams + stock.DepositedGrams);
                    return;
                }
                Assert.That(result.Result, Is.EqualTo(DigResult.Dug));
            }
            Assert.Fail("The fixed shovel footprint did not reach quantized exhaustion.");
        }

        [Test]
        public void VacuumAssetMovesThreeToSixKgPerSecondOnFineGrid()
        {
            ExcavationToolDefinition vacuum = LoadTool("Vacuum");
            var stock = new SedimentStock(60_000);
            ExcavationState state = Make(spacing: 125);
            const int seconds = 4;
            int ticks = (int)System.Math.Round(seconds / vacuum.intervalSeconds);
            for (int i = 0; i < ticks; i++)
            {
                DigOutcome result = state.Dig(state.NextCommandId, vacuum.Brush(3.1f + i * 0.025f, 2.06f), stock);
                Assert.That(result.Result, Is.EqualTo(DigResult.Dug));
            }
            Assert.That(stock.Grams / (double)seconds, Is.InRange(3000.0, 6000.0));
            AssertMassConserved(state, stock.Grams);
        }

        [TestCase("A_Balanced")]
        [TestCase("B_Arcade")]
        public void ProfileMassDigRespectsEveryMeshEdge(string name)
        {
            ExcavationProfile profile = LoadProfile(name);
            ExcavationState state = Make(spacing: 125, profile: profile, profileId: name);
            var stock = new SedimentStock(profile.CapacityGrams);
            ExcavationGrid grid = state.Grid;
            int cardinal = grid.SpacingMm * profile.SlopePercent / 100;
            int diagonal = (int)System.Math.Floor(grid.SpacingMm * profile.SlopePercent / 100d * System.Math.Sqrt(2));
            const float x = 4f, z = 2f;

            // The four cardinal neighbours are already low, while both mesh-connected diagonals are flat.
            foreach ((float dx, float dz) in new[] { (0.125f, 0f), (-0.125f, 0f), (0f, 0.125f), (0f, -0.125f) })
                state.Dig(state.NextCommandId, new DigBrush(x + dx, z + dz, 0.1f, cardinal / 1000f), stock);
            var cut = new DigBrush(x, z, 0.1f, 0.4f, targetGrams: 10_000);
            Assert.That(state.Dig(state.NextCommandId, cut, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(grid.HeightMm(32, 16), Is.EqualTo(-diagonal));

            for (int j = 0; j <= grid.CellsZ; j++)
            for (int i = 0; i <= grid.CellsX; i++)
            {
                int height = grid.HeightMm(i, j);
                if (i > 0)
                    Assert.That(System.Math.Abs(height - grid.HeightMm(i - 1, j)), Is.LessThanOrEqualTo(cardinal));
                if (j > 0)
                    Assert.That(System.Math.Abs(height - grid.HeightMm(i, j - 1)), Is.LessThanOrEqualTo(cardinal));
                if (i > 0 && j > 0)
                    Assert.That(System.Math.Abs(height - grid.HeightMm(i - 1, j - 1)), Is.LessThanOrEqualTo(diagonal));
            }
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void MassBrushKeepsSlopesBoundedWhileOnlyLoweringAndConservingMass()
        {
            ExcavationState state = Make(spacing: 125, floorMm: -115);
            ExcavationGrid grid = state.Grid;
            var stock = new SedimentStock(2825);
            var before = new int[grid.SamplesX * grid.SamplesZ];
            for (int i = 0; i < 30; i++)
            {
                var brush = new DigBrush(i % 2 == 0 ? 4f : 4.25f, 2.125f, 0.32f, 0.2f, 150_000);
                DigOutcome result = state.Dig(state.NextCommandId, brush, stock);
                Assert.That(result.Result, Is.EqualTo(DigResult.Dug));
                Assert.That(stock.Grams, Is.LessThanOrEqualTo(stock.CapacityGrams));
                for (int z = 0; z <= grid.CellsZ; z++)
                for (int x = 0; x <= grid.CellsX; x++)
                {
                    int height = grid.HeightMm(x, z), index = grid.Index(x, z);
                    Assert.That(height, Is.InRange(grid.FloorMm(x, z), before[index]));
                    if (x > 0)
                        Assert.That(System.Math.Abs(height - grid.HeightMm(x - 1, z)), Is.LessThanOrEqualTo(62));
                    if (z > 0)
                        Assert.That(System.Math.Abs(height - grid.HeightMm(x, z - 1)), Is.LessThanOrEqualTo(62));
                    before[index] = height;
                }
                stock.DepositAll();
            }
            Assert.That(grid.HeightMm(32, 17), Is.LessThan(-62));
            AssertMassConserved(state, stock.Grams + stock.DepositedGrams);
            Assert.That(state.IsValid(state.Capture(stock, null)), Is.True);
        }

        [Test]
        public void SingleInteriorSampleDropMatchesTriangleVolume()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            // A brush that only reaches the sample at (10, 10): radius smaller than one spacing.
            DigOutcome outcome = state.Dig(1, new DigBrush(5f, 5f, 0.3f, 1f), stock);
            Assert.That(outcome.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Grid.HeightMm(10, 10), Is.EqualTo(-1000));
            // An interior sample touches six triangles: 1 m × 0.25 m² = 0.25 m³ → 400 kg at 1600 kg/m³.
            Assert.That(outcome.Grams, Is.EqualTo(400_000));
            Assert.That(state.Remainder, Is.Zero);
        }

        [Test]
        public void RegionBorderIsPinnedSoNoSedimentComesFromOutside()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            state.Dig(1, new DigBrush(0f, 5f, 1.2f, 1f), stock);
            Assert.That(state.Grid.HeightMm(0, 10), Is.Zero, "border sample must stay at base");
            Assert.That(state.Grid.HeightMm(1, 10), Is.LessThan(0));
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void DigAcrossChunkBorderMarksBothChunksAndCountsSharedSamplesOnce()
        {
            ExcavationState state = Make();
            while (state.Grid.TryTakeDirty(out _, out _)) { }
            var stock = new SedimentStock(long.MaxValue);
            float border = ExcavationGrid.ChunkCells * state.Grid.Spacing; // x = 16 m
            state.Dig(1, new DigBrush(border, 8f, 2f, 0.5f), stock);

            var dirty = new System.Collections.Generic.List<int>();
            while (state.Grid.TryTakeDirty(out int chunk, out int revision))
            {
                dirty.Add(chunk);
                Assert.That(revision, Is.EqualTo(1));
            }
            Assert.That(dirty, Is.EquivalentTo(new[] { 0, 1 }));
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void FloorStopsTheDigAndFurtherDigsYieldNothing()
        {
            ExcavationState state = Make(floorMm: -400);
            var stock = new SedimentStock(long.MaxValue);
            for (int i = 1; i <= 10; i++)
                state.Dig(i, new DigBrush(8f, 8f, 1.5f, 0.5f), stock);
            Assert.That(state.Grid.HeightMm(16, 16), Is.EqualTo(-400));
            long before = stock.Grams;
            DigOutcome again = state.Dig(11, new DigBrush(8f, 8f, 0.4f, 0.5f), stock);
            Assert.That(again.Result, Is.EqualTo(DigResult.NothingToDig));
            Assert.That(stock.Grams, Is.EqualTo(before));
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void ManySmallDigsKeepTheRoundingRemainderAndConserveMass()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            var random = new System.Random(7);
            for (int i = 1; i <= 200; i++)
                state.Dig(i, new DigBrush((float)random.NextDouble() * 32f, (float)random.NextDouble() * 16f,
                    0.3f + (float)random.NextDouble(), 0.003f + (float)random.NextDouble() * 0.05f), stock);
            Assert.That(stock.Grams, Is.GreaterThan(0));
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void FullCapacityClipsTheDigWithoutLosingOrCreatingMass()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(50_000);
            DigOutcome first = state.Dig(1, new DigBrush(8f, 8f, 2f, 1f), stock);
            Assert.That(first.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(stock.Grams, Is.LessThanOrEqualTo(50_000).And.GreaterThan(48_000));
            AssertMassConserved(state, stock.Grams);

            while (stock.Free > 0 && state.Dig(state.NextCommandId, new DigBrush(8f, 8f, 2f, 1f), stock).Result == DigResult.Dug) { }
            Assert.That(state.Dig(state.NextCommandId, new DigBrush(12f, 8f, 2f, 1f), stock).Result, Is.EqualTo(DigResult.Full));
            Assert.That(stock.Grams, Is.LessThanOrEqualTo(50_000));
            AssertMassConserved(state, stock.Grams);

            stock.DepositAll();
            Assert.That(stock.Grams, Is.Zero);
            Assert.That(state.Dig(state.NextCommandId, new DigBrush(12f, 8f, 2f, 1f), stock).Result, Is.EqualTo(DigResult.Dug));
        }

        [Test]
        public void RepeatedCommandIdIsRejectedWithoutSediment()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            Assert.That(state.Dig(1, new DigBrush(8f, 8f, 1f, 0.2f), stock).Result, Is.EqualTo(DigResult.Dug));
            long grams = stock.Grams;
            int height = state.Grid.HeightMm(16, 16);
            Assert.That(state.Dig(1, new DigBrush(8f, 8f, 1f, 0.2f), stock).Result, Is.EqualTo(DigResult.Duplicate));
            Assert.That(state.Dig(0, new DigBrush(8f, 8f, 1f, 0.2f), stock).Result, Is.EqualTo(DigResult.Duplicate));
            Assert.That(stock.Grams, Is.EqualTo(grams));
            Assert.That(state.Grid.HeightMm(16, 16), Is.EqualTo(height));
        }

        [Test]
        public void SampleHeightFollowsTheMeshTriangles()
        {
            ExcavationState state = Make();
            state.Dig(1, new DigBrush(5f, 5f, 0.3f, 1f), new SedimentStock(long.MaxValue));
            Assert.That(state.Grid.SampleHeight(5f, 5f), Is.EqualTo(-1f).Within(1e-4f));
            // Halfway along the a–d diagonal of cell (9, 9): a = 0, d = -1.
            Assert.That(state.Grid.SampleHeight(4.75f, 4.75f), Is.EqualTo(-0.5f).Within(1e-4f));
            // Cell (10, 9) corners: a=(10,9) 0, b=(11,9) 0, c=(10,10) -1, d=(11,10) 0; point on the a–c edge.
            Assert.That(state.Grid.SampleHeight(5f, 4.75f), Is.EqualTo(-0.5f).Within(1e-4f));
        }

        [Test]
        public void ExposureCountsSamplesBelowTheObjectTop()
        {
            ExcavationState state = Make(baseMm: 0);
            Assert.That(state.Grid.ExposedFraction(7.6f, 7.6f, 8.4f, 8.4f, -300), Is.Zero);
            var stock = new SedimentStock(long.MaxValue);
            for (int i = 1; i <= 6; i++)
                state.Dig(i, new DigBrush(8f, 8f, 2.5f, 0.2f), stock);
            Assert.That(state.Grid.ExposedFraction(7.6f, 7.6f, 8.4f, 8.4f, -300), Is.EqualTo(1f));
        }

        [Test]
        public void CaptureAndRestoreRoundTripsHeightsSedimentAndRemainder()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            for (int i = 1; i <= 20; i++)
                state.Dig(i, new DigBrush(10f + i * 0.5f, 8f, 1.2f, 0.07f), stock);
            stock.DepositAll();
            state.Dig(21, new DigBrush(20f, 4f, 1f, 0.1f), stock);
            ExcavationSaveData saved = state.Capture(stock, new[] { "buried.chest" });
            Assert.That(saved.chunks.Length, Is.EqualTo(2));

            ExcavationState loaded = Make();
            var loadedStock = new SedimentStock(long.MaxValue);
            Assert.That(loaded.IsValid(saved), Is.True);
            Assert.That(loaded.Restore(saved, loadedStock), Is.True);
            for (int z = 0; z < state.Grid.SamplesZ; z++)
            for (int x = 0; x < state.Grid.SamplesX; x++)
                Assert.That(loaded.Grid.HeightMm(x, z), Is.EqualTo(state.Grid.HeightMm(x, z)));
            Assert.That(loaded.Remainder, Is.EqualTo(state.Remainder));
            Assert.That(loadedStock.Grams, Is.EqualTo(stock.Grams));
            Assert.That(loadedStock.DepositedGrams, Is.EqualTo(stock.DepositedGrams));
            Assert.That(loaded.Dig(21, new DigBrush(20f, 4f, 1f, 0.1f), loadedStock).Result, Is.EqualTo(DigResult.Duplicate));
            AssertMassConserved(loaded, loadedStock.Grams + loadedStock.DepositedGrams);
        }

        [Test]
        public void SaveFromAnotherGridVersionIsKeptButNotAppliedAndLocksDigging()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            state.Dig(1, new DigBrush(8f, 8f, 1f, 0.2f), stock);
            ExcavationSaveData saved = state.Capture(stock, new string[0]);
            ExcavationState loaded = Make(spacing: 125, version: 2);
            Assert.That(loaded.Restore(saved, new SedimentStock(long.MaxValue)), Is.False);
            Assert.That(loaded.Locked, Is.True);
            Assert.That(loaded.Grid.HeightMm(16, 16), Is.Zero);
            Assert.That(loaded.Dig(5, new DigBrush(8f, 8f, 1f, 0.2f), new SedimentStock(long.MaxValue)).Result,
                Is.EqualTo(DigResult.Locked));
            Assert.That(loaded.Capture(null, null), Is.SameAs(saved), "the foreign save is written back unchanged");
        }

        [Test]
        public void EditedSavesThatWouldReleaseSedimentAgainAreRejected()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(long.MaxValue);
            state.Dig(1, new DigBrush(16f, 8f, 1.6f, 0.4f), stock); // across the chunk border at x = 16 m
            int n = ExcavationGrid.ChunkCells + 1;
            int shared = 16 * n; // local (0, 16) of chunk 1 = local (32, 16) of chunk 0
            ExcavationSaveData Fresh() => state.Capture(stock, new string[0]);
            Assert.That(state.IsValid(Fresh()), Is.True);

            ExcavationSaveData conflicting = Fresh();
            ExcavationChunkSaveData right = conflicting.chunks.Single(chunk => chunk.chunkX == 1);
            Assert.That(right.dropMm[shared], Is.GreaterThan(0));
            right.dropMm[shared] = 0;
            Assert.That(state.IsValid(conflicting), Is.False, "two copies of a shared sample disagree");

            ExcavationSaveData missing = Fresh();
            missing.chunks = missing.chunks.Where(chunk => chunk.chunkX == 0).ToArray();
            Assert.That(state.IsValid(missing), Is.False, "a lowered border sample lost its neighbour copy");

            ExcavationSaveData moreSediment = Fresh();
            moreSediment.sedimentGrams += 1;
            Assert.That(state.IsValid(moreSediment), Is.False, "grams no longer match the dug volume");

            ExcavationSaveData wrapped = state.Capture(new SedimentStock(long.MaxValue), new string[0]);
            wrapped.chunks = new ExcavationChunkSaveData[0];
            wrapped.sedimentGrams = 0;
            wrapped.depositedGrams = 144115188075855872; // × 6e6 wraps to 0 in 64-bit
            wrapped.remainder = 0;
            Assert.That(state.IsValid(wrapped), Is.False, "overflowing gram counts must not pass the mass check");

            ExcavationSaveData lastId = Fresh();
            lastId.lastCommandId = long.MaxValue;
            Assert.That(state.IsValid(lastId), Is.False, "the next command id would overflow");

            ExcavationSaveData hugeDrop = Fresh();
            hugeDrop.chunks[0].dropMm[5 * n + 5] = int.MaxValue;
            Assert.That(state.IsValid(hugeDrop), Is.False, "a drop must not wrap past the floor");

            ExcavationSaveData noExposed = Fresh();
            noExposed.exposed = null;
            Assert.That(state.IsValid(noExposed), Is.False);

            var unnamed = new ExcavationSaveData { sedimentGrams = 5, chunks = new ExcavationChunkSaveData[0], exposed = new string[0] };
            Assert.That(ExcavationState.IsEmpty(unnamed), Is.False, "a block with content is not empty without a region id");
            Assert.That(state.IsValid(unnamed), Is.False);
            Assert.That(ExcavationState.IsEmpty(new ExcavationSaveData()), Is.True);
        }

        [Test]
        public void InvalidSavesAreRejected()
        {
            ExcavationState state = Make(floorMm: -500);
            ExcavationSaveData saved = state.Capture(new SedimentStock(0), null);
            int n = ExcavationGrid.ChunkCells + 1;
            saved.chunks = new[] { new ExcavationChunkSaveData { chunkX = 0, chunkZ = 0, dropMm = new int[n * n] } };
            Assert.That(state.IsValid(saved), Is.True);
            saved.chunks[0].dropMm[n * 5 + 5] = 600; // below the floor
            Assert.That(state.IsValid(saved), Is.False);
            saved.chunks[0].dropMm[n * 5 + 5] = -1; // above the authored surface
            Assert.That(state.IsValid(saved), Is.False);
            saved.chunks[0].dropMm = new int[3];
            Assert.That(state.IsValid(saved), Is.False);
            saved.chunks = new[] { new ExcavationChunkSaveData { chunkX = 5, chunkZ = 0, dropMm = new int[n * n] } };
            Assert.That(state.IsValid(saved), Is.False);
        }
    }
}
