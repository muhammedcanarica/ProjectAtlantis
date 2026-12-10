using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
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
            int? density = null, int? hardTop = null, bool overflow = false)
        {
            int count = (chunksX * ExcavationGrid.ChunkCells + 1) * (chunksZ * ExcavationGrid.ChunkCells + 1);
            var grid = new ExcavationGrid(chunksX, chunksZ, spacing, Enumerable.Repeat(baseMm, count).ToArray(),
                Enumerable.Repeat(floorMm, count).ToArray(),
                hardTop.HasValue ? Enumerable.Repeat(hardTop.Value, count).ToArray() : null);
            return new ExcavationState("region.test", version, grid, density ?? profile?.DensityKgPerM3 ?? Density,
                profileId, profile?.SlopePercent ?? 50, overflow);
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

        [Test]
        public void ShovelRepeatsOnlyWhileHeldAndCompletesOneReleasedStroke()
        {
            var stroke = new ShovelStroke();
            Assert.That(stroke.Tick(0d, 1d, pressed: true, held: true, canStart: true), Is.False);
            Assert.That(stroke.Tick(0.41d, 1d, false, true, true), Is.True);
            Assert.That(stroke.Tick(0.75d, 1d, false, true, true), Is.False);
            Assert.That(stroke.Tick(1d, 1d, false, true, true), Is.False);
            Assert.That(stroke.Progress(1d, 1d), Is.Zero);
            Assert.That(stroke.Tick(1.41d, 1d, false, false, true), Is.True, "Released stroke reaches its bite.");
            Assert.That(stroke.Tick(2d, 1d, false, false, true), Is.False);
            Assert.That(stroke.Tick(3d, 1d, false, false, true), Is.False);
            Assert.That(stroke.Progress(3d, 1d), Is.EqualTo(1f));

            stroke.Tick(4d, 1d, true, false, true);
            Assert.That(stroke.Tick(4.41d, 1d, false, false, true), Is.True, "A tap still bites.");
            stroke.Tick(6d, 1d, true, true, true);
            stroke.Cancel();
            Assert.That(stroke.Tick(7d, 1d, false, false, true), Is.False);
        }

        [Test]
        public void JetIsDirectionalAndRoundTripsExactDispersedMassWithAFullBag()
        {
            ExcavationProfile profile = LoadProfile("B_Arcade");
            ExcavationState state = Make(spacing: 125, profile: profile, profileId: "B");
            var stock = new SedimentStock(profile.CapacityGrams);
            state.Dig(state.NextCommandId, profile.Brush(ExcavationToolMode.Press, 2f, 2f), stock);
            Assert.That(stock.DepositAll(), Is.GreaterThan(0));
            state.Dig(state.NextCommandId, profile.Brush(ExcavationToolMode.Hold, 2f, 2f), stock);
            long bagBefore = stock.Grams;
            stock.CapacityGrams = bagBefore;

            var jet = LoadTool("Jet");
            DigBrush brush = jet.Brush(4f, 2f, profile.DensityKgPerM3, axisX: 1f, axisZ: 0f);
            for (int i = 0; i < 9; i++)
                Assert.That(state.Dig(state.NextCommandId, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Grid.SampleHeight(5f, 2f), Is.LessThan(0f));
            Assert.That(state.Grid.SampleHeight(4f, 3f), Is.Zero);
            Assert.That(stock.Grams, Is.EqualTo(bagBefore));
            Assert.That(state.DispersedGrams, Is.GreaterThan(0));
            AssertMassConserved(state, stock.Grams + stock.DepositedGrams + state.DispersedGrams);

            ExcavationSaveData saved = ReadExcavation(JsonUtility.ToJson(state.Capture(stock, null)));
            ExcavationState restored = Make(spacing: 125, profile: profile, profileId: "B");
            var restoredStock = new SedimentStock(profile.CapacityGrams);
            Assert.That(restored.Restore(saved, restoredStock), Is.True);
            Assert.That(restored.DispersedGrams, Is.EqualTo(state.DispersedGrams));
            Assert.That(restoredStock.Grams, Is.EqualTo(bagBefore));
            AssertMassConserved(restored, restoredStock.Grams + restoredStock.DepositedGrams + restored.DispersedGrams);
            saved.dispersedGrams++;
            Assert.That(restored.IsValid(saved), Is.False);
            saved.dispersedGrams = long.MaxValue;
            saved.depositedGrams = long.MaxValue;
            Assert.That(restored.IsValid(saved), Is.False);
        }

        [TestCase("A_Balanced", "A", 200)]
        [TestCase("B_Arcade", "B", 150)]
        public void D012ProfileSaveWithoutNewFieldsStillLoads(string name, string id, int density)
        {
            ExcavationProfile profile = LoadProfile(name);
            Assert.That(profile.DensityKgPerM3, Is.EqualTo(density));
            var stock = new SedimentStock(profile.CapacityGrams);
            ExcavationState state = Make(spacing: 125, profile: profile, profileId: id);
            state.Dig(1, profile.Brush(ExcavationToolMode.Press, 4f, 2f), stock);
            string legacyJson = Regex.Replace(JsonUtility.ToJson(state.Capture(stock, null)),
                ",\"(dispersedGrams|brokenRocks|damagedRocks)\":(0|\\[\\])", "");
            Assert.That(legacyJson, Does.Not.Contain("dispersedGrams"));

            // Add the band over a sample that was already below its top in an older save.
            ExcavationState restored = Make(spacing: 125, profile: profile, profileId: id, hardTop: -10);
            var newStock = new SedimentStock(profile.CapacityGrams);
            Assert.That(restored.Restore(ReadExcavation(legacyJson), newStock), Is.True);
            Assert.That(restored.DispersedGrams, Is.Zero);
            Assert.That(restored.Grid.HeightMm(32, 16), Is.EqualTo(state.Grid.HeightMm(32, 16)).And.LessThan(-10));
            Assert.That(newStock.Grams, Is.EqualTo(stock.Grams));
            Assert.That(restored.IsRockBroken("rock.excavation.1"), Is.False);
        }

        [TestCase("Shovel")]
        [TestCase("Vacuum")]
        [TestCase("Jet")]
        [TestCase("Drill")]
        public void ToolCutsOnlyDownAndRespectsHardTopFloorAndMeshEdges(string name)
        {
            const int band = -35, floor = -195;
            ExcavationProfile profile = LoadProfile("B_Arcade");
            ExcavationToolDefinition tool = LoadTool(name);
            foreach (bool hardGround in new[] { true, false })
            {
                ExcavationState state = Make(spacing: 125, floorMm: floor, profile: profile,
                    hardTop: hardGround ? band : (int?)null);
                ExcavationGrid grid = state.Grid;
                var stock = new SedimentStock(profile.CapacityGrams);
                DigBrush brush = tool.CollectsSediment ? profile.Brush(tool.mode, 4.125f, 2f) :
                    tool.Brush(4.125f, 2f, profile.DensityKgPerM3);
                var previous = new int[grid.SamplesX * grid.SamplesZ];
                DigResult result = DigResult.Dug;
                for (int i = 0; i < 500 && result == DigResult.Dug; i++)
                {
                    result = state.Dig(state.NextCommandId, brush, stock).Result;
                    for (int z = 0; z <= grid.CellsZ; z++)
                    for (int x = 0; x <= grid.CellsX; x++)
                    {
                        int index = grid.Index(x, z), height = grid.HeightMm(x, z);
                        if (height > previous[index] || height < floor)
                            Assert.Fail($"{name}, tick {i}: invalid height at ({x}, {z}).");
                        previous[index] = height;
                        if ((x > 0 && Mathf.Abs(height - grid.HeightMm(x - 1, z)) > 165) ||
                            (z > 0 && Mathf.Abs(height - grid.HeightMm(x, z - 1)) > 165) ||
                            (x > 0 && z > 0 && Mathf.Abs(height - grid.HeightMm(x - 1, z - 1)) > 233))
                            Assert.Fail($"{name}, tick {i}: slope exceeded at ({x}, {z}).");
                    }
                }
                if (hardGround && name != "Drill")
                {
                    Assert.That(result, Is.EqualTo(DigResult.HardLayer));
                    Assert.That(previous.Min(), Is.EqualTo(band));
                }
                else
                    Assert.That(previous.Min(), Is.EqualTo(name == "Jet" ? -85 : floor));
                AssertMassConserved(state, stock.Grams + state.DispersedGrams);
            }
        }

        [Test]
        public void RockPartialDamageAndBrokenIdsRoundTrip()
        {
            ExcavationState state = Make();
            var stock = new SedimentStock(0);
            Assert.That(state.HitRock("rock.1", 2), Is.True);
            Assert.That(state.HitsOnRock("rock.1"), Is.EqualTo(1));
            Assert.That(state.IsRockBroken("rock.1"), Is.False);
            Assert.That(state.HitRock("rock.2", 1), Is.True);

            ExcavationState restored = Make();
            var saved = ReadExcavation(JsonUtility.ToJson(state.Capture(stock, null)));
            Assert.That(restored.Restore(saved, stock), Is.True);
            Assert.That(restored.IsRockBroken("rock.2"), Is.True);
            Assert.That(restored.HitRock("rock.2", 1), Is.False);
            Assert.That(restored.HitsOnRock("rock.1"), Is.EqualTo(1));
            Assert.That(restored.HitRock("rock.1", 2), Is.True);
            Assert.That(restored.IsRockBroken("rock.1"), Is.True);
            Assert.That(restored.HitsOnRock("rock.1"), Is.Zero);
            saved.brokenRocks = new[] { "rock.1" };
            Assert.That(restored.IsValid(saved), Is.False, "A rock cannot be both broken and partially damaged.");
        }

        private static ExcavationSaveData ReadExcavation(string json)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
            return (ExcavationSaveData)new DataContractJsonSerializer(typeof(ExcavationSaveData)).ReadObject(stream);
        }

        [Test]
        public void DefaultProfileIsCAndEachProfileHasItsOwnSaveWorld()
        {
            Assert.That(DigProfileArgument.TryParse(System.Array.Empty<string>(), out var defaultChoice), Is.True);
            Assert.That(defaultChoice, Is.EqualTo(DigProfileChoice.C));
            Assert.That(LoadProfile("C_SimpleArcade").SlopePercent, Is.Zero);
            Assert.That(DigProfileArgument.TryParse(new[] { DigProfileArgument.Argument, "A" }, out var explicitChoice), Is.True);
            Assert.That(explicitChoice, Is.EqualTo(DigProfileChoice.A));
            Assert.That(DigProfileArgument.WorldId(explicitChoice), Is.EqualTo("world.test_excavation.a"));
            CollectionAssert.AreEqual(new[] { "world.test_excavation.a", "world.test_excavation.b", "world.test_excavation.c" },
                new[] { DigProfileChoice.A, DigProfileChoice.B, DigProfileChoice.C }.Select(DigProfileArgument.WorldId));
        }

        [TestCase("Shovel", null, -18)]
        [TestCase("Shovel", -25, -25)]
        [TestCase("Vacuum", null, -18)]
        [TestCase("Vacuum", -25, -25)]
        [TestCase("Jet", null, -18)]
        [TestCase("Jet", -25, -25)]
        public void ArcadeMasksAreLowerOnlyAndStopAtTheFloorOrHardTop(string name, int? hardTop, int expected)
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(1, 1, floorMm: hardTop.HasValue ? -300 : -18, spacing: 125, profile: profile, profileId: "C",
                hardTop: hardTop);
            var stock = new SedimentStock(profile.CapacityGrams);
            var brush = LoadTool(name).ArcadeBrush(2f, 2f);
            int height = 0;
            int ticks = Mathf.Max(30, Mathf.CeilToInt(-expected / (brush.Depth * 1000f)) + 1);
            for (int i = 0; i < ticks; i++)
            {
                state.Dig(state.NextCommandId, brush, stock);
                int next = state.Grid.HeightMm(16, 16);
                Assert.That(next, Is.InRange(expected, height));
                height = next;
            }
            Assert.That(height, Is.EqualTo(expected));
            Assert.That(state.Grid.HeightMm(0, 0), Is.Zero);
            // The vacuum rim can still have sub-mm cuts after the centre reaches the clamp.
            if (name == "Vacuum")
                brush = new DigBrush(2f, 2f, 0.01f, 0.002f, mask: DigMask.Disc, falloffWidth: 0.01f);
            Assert.That(state.Dig(state.NextCommandId, brush, stock).Result,
                Is.EqualTo(hardTop.HasValue ? DigResult.HardLayer : DigResult.NothingToDig));
            AssertMassConserved(state, stock.Grams + state.DispersedGrams);
        }

        [Test]
        public void ArcadeVacuumAccumulatesSubMillimetreRimCutsAtAnOffGridAim()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(2, 2, spacing: 125, profile: profile, profileId: "C");
            var stock = new SedimentStock(profile.CapacityGrams);
            var brush = LoadTool("Vacuum").ArcadeBrush(3.03125f, 3.046875f);
            const int rimX = 33, rimZ = 25;
            Assert.That(state.Dig(1, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Grid.HeightMm(rimX, rimZ), Is.Zero);
            int rimIndex = state.Grid.Index(rimX, rimZ);
            double firstFraction = state.Capture(stock, null).vacuumRemainders
                .Single(sample => sample.sampleIndex == rimIndex).fractionMm;
            Assert.That(firstFraction, Is.GreaterThan(0d).And.LessThan(0.5d));

            for (int tick = 2; tick <= 6; tick++)
                Assert.That(state.Dig(tick, brush, stock).Result, Is.EqualTo(DigResult.Dug));

            int centreDrop = Mathf.RoundToInt(6 * brush.Depth * 1000f);
            Assert.That(state.Grid.HeightMm(24, 24), Is.EqualTo(-centreDrop));
            Assert.That(state.Grid.HeightMm(rimX, rimZ), Is.EqualTo(-1));
            Assert.That(state.Grid.HeightMm(rimX + 1, rimZ), Is.Zero);
            for (int x = rimX - 3; x <= rimX; x++)
                Assert.That(state.Grid.HeightMm(x + 1, rimZ) - state.Grid.HeightMm(x, rimZ),
                    Is.InRange(0, Mathf.CeilToInt(centreDrop * 0.5f)));
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void ArcadeVacuumRimAdvancesThroughZeroDropTicksAndSaveRestore()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(1, 1, spacing: 125, profile: profile, profileId: "C");
            var stock = new SedimentStock(profile.CapacityGrams);
            // The four cardinal neighbours request 0.4 mm per tick at this aim.
            var brush = new DigBrush(2.125f, 2f, 0.1f, 0.0008f, mask: DigMask.Disc, falloffWidth: 0.05f);
            // Pin the full-depth centre at its floor so only the rim can advance.
            var centre = new DigBrush(2.125f, 2f, 0.01f, 3f);
            Assert.That(state.Dig(1, centre, stock).Result, Is.EqualTo(DigResult.Dug));
            long grams = stock.Grams;
            DigOutcome zero = state.Dig(2, brush, stock);
            Assert.That(zero.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(zero.ChangedSamples, Is.Zero);
            Assert.That(zero.VolumeLitres, Is.Zero);
            Assert.That(stock.Grams, Is.EqualTo(grams));
            Assert.That(state.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Duplicate));

            var restored = Make(1, 1, spacing: 125, profile: profile, profileId: "C");
            var restoredStock = new SedimentStock(profile.CapacityGrams);
            var saved = ReadExcavation(JsonUtility.ToJson(state.Capture(stock, null)));
            var fractions = saved.vacuumRemainders;
            Assert.That(fractions, Has.Length.EqualTo(4));
            saved.vacuumRemainders = new[] { fractions[0], fractions[0] };
            Assert.That(restored.IsValid(saved), Is.False, "A sample can only carry one remainder.");
            var invalid = fractions[0];
            invalid.fractionMm = double.NaN;
            saved.vacuumRemainders = new[] { invalid };
            Assert.That(restored.IsValid(saved), Is.False, "The remainder must be finite.");
            saved.vacuumRemainders = fractions;
            Assert.That(restored.Restore(saved, restoredStock), Is.True);
            Assert.That(restored.NextCommandId, Is.EqualTo(3));
            Assert.That(restored.Dig(restored.NextCommandId, brush, restoredStock).ChangedSamples, Is.EqualTo(4));
            Assert.That(restored.Grid.HeightMm(16, 16), Is.EqualTo(-1));
            AssertMassConserved(restored, restoredStock.Grams);
        }

        [Test]
        public void ArcadeVacuumCapacityClipConsumesOnlyTheSelectedRimSamplesFraction()
        {
            var profile = LoadProfile("C_SimpleArcade");
            const int width = 2 * ExcavationGrid.ChunkCells + 1;
            var floors = new int[width * (ExcavationGrid.ChunkCells + 1)];
            // Only two rim candidates and one separate spot to fill the bag are movable.
            floors[8 * width + 8] = floors[24 * width + 38] = floors[26 * width + 38] = -600;
            var grid = new ExcavationGrid(2, 1, 125, new int[floors.Length], floors);
            var state = new ExcavationState("region.test", 3, grid, profile.DensityKgPerM3, "C", profile.SlopePercent);
            var stock = new SedimentStock(266);
            var fill = new DigBrush(1f, 1f, 0.05f, 0.008f);
            Assert.That(state.Dig(1, fill, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Dig(2, fill, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(stock.Free, Is.EqualTo(16));

            // These two samples are equally far into the feather and each advances by about 0.30 mm per tick.
            var vacuum = LoadTool("Vacuum").ArcadeBrush(3.8f, 3.125f);
            Assert.That(state.Dig(3, vacuum, stock).ChangedSamples, Is.Zero);
            DigOutcome clipped = state.Dig(4, vacuum, stock);
            Assert.That(clipped.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(clipped.ChangedSamples, Is.EqualTo(1));
            Assert.That(grid.HeightMm(38, 24), Is.EqualTo(-1));
            Assert.That(grid.HeightMm(38, 26), Is.Zero);
            Assert.That(stock.Grams, Is.LessThanOrEqualTo(stock.CapacityGrams));

            stock.DepositAll();
            DigOutcome resumed = state.Dig(5, vacuum, stock);
            Assert.That(resumed.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(resumed.ChangedSamples, Is.EqualTo(1));
            Assert.That(grid.HeightMm(38, 24), Is.EqualTo(-1), "The clipped cut already spent this fraction.");
            Assert.That(grid.HeightMm(38, 26), Is.EqualTo(-1), "The skipped sample kept its fraction.");
            AssertMassConserved(state, stock.Grams + stock.DepositedGrams);
        }

        [TestCase("A")]
        [TestCase("B")]
        [TestCase("")]
        public void NonArcadeProfilesRejectSavedVacuumRemainders(string profileId)
        {
            var state = Make(2, 1, spacing: 125, version: 2, profileId: profileId);
            var stock = new SedimentStock(100_000);
            // Supply a disc that would leave a fractional rim in C, independent of C's tool balance.
            var vacuum = new DigBrush(3.06f, 3f, 1.4f, 0.002f, surfaceLimitMm: 550, mask: DigMask.Disc,
                falloffWidth: 0.375f);
            Assert.That(state.Dig(1, vacuum, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Dig(2, vacuum, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Grid.HeightMm(38, 24), Is.Zero);
            ExcavationSaveData save = state.Capture(stock, null);
            Assert.That(save.vacuumRemainders, Is.Null);
            Assert.That(state.IsValid(save), Is.True);

            save.vacuumRemainders = new[] { new ExcavationVacuumRemainderSaveData
                { sampleIndex = state.Grid.Index(38, 24), fractionMm = 0.25d } };
            Assert.That(state.IsValid(save), Is.False);
            save.gridVersion = 1;
            Assert.That(state.IsValid(save), Is.False, "Other layouts cannot bypass profile validation.");
        }

        [Test]
        public void ArcadeVacuumAlternatingAimKeepsEachRimWithinOneMillimetreAfterReload()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(3, 3, spacing: 125, profile: profile, profileId: "C", version: 3);
            var restored = Make(3, 3, spacing: 125, profile: profile, profileId: "C", version: 3);
            var stock = new SedimentStock(profile.CapacityGrams);
            var restoredStock = new SedimentStock(profile.CapacityGrams);
            var vacuum = LoadTool("Vacuum");
            var left = vacuum.ArcadeBrush(4.175f, 6f);
            var right = vacuum.ArcadeBrush(7.825f, 6f);
            const int reloadAfter = 117;
            const int ticks = 400;
            for (int i = 1; i <= ticks; i++)
            {
                var brush = i % 2 != 0 ? left : right;
                Assert.That(state.Dig(i, brush, stock).Result, Is.EqualTo(DigResult.Dug));
                if (i == reloadAfter)
                    Assert.That(restored.Restore(ReadExcavation(JsonUtility.ToJson(state.Capture(stock, null))),
                        restoredStock), Is.True);
                if (i > reloadAfter)
                    Assert.That(restored.Dig(i, brush, restoredStock).Result, Is.EqualTo(DigResult.Dug));
            }

            AssertRim(left, 24);
            AssertRim(right, 72);
            Assert.That(restoredStock.Grams, Is.EqualTo(stock.Grams));
            AssertMassConserved(restored, restoredStock.Grams);

            void AssertRim(DigBrush brush, int x)
            {
                double distance = System.Math.Abs(x * state.Grid.Spacing - brush.X);
                double t = (brush.OuterRadius - distance) / brush.FalloffWidth;
                double expectedMm = ticks / 2 * brush.Depth * 1000d * t * t * (3d - 2d * t);
                int height = state.Grid.HeightMm(x, 48);
                Assert.That(-height, Is.EqualTo(expectedMm).Within(1d));
                Assert.That(restored.Grid.HeightMm(x, 48), Is.EqualTo(height));
            }
        }

        [Test]
        public void ArcadeStarterToolsSustainTheNewDigRateAndVacuumCarriesFractionalDepth()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var (shovel, _) = Hold("Shovel");
            var (vacuum, firstSecond) = Hold("Vacuum");
            Assert.That(shovel / 10d, Is.EqualTo(24d).Within(1.2d));
            Assert.That(vacuum / 10d, Is.EqualTo(24d).Within(1.2d));

            var tool = LoadTool("Vacuum");
            var brush = tool.ArcadeBrush(2.25f, 2.25f);
            double r = brush.Radius, band = brush.FalloffWidth;
            // Integrate the full disc and the smoothstep-weighted outer band.
            double area = System.Math.PI * (r * r + r * band + 0.3d * band * band);
            double expected = area * brush.Depth * 1000d / tool.ArcadeIntervalSeconds;
            Assert.That(firstSecond, Is.EqualTo(expected).Within(expected * 0.05d));

            (double Litres, double FirstSecond) Hold(string name)
            {
                var state = Make(1, 1, spacing: 125, profile: profile, profileId: "C");
                var stock = new SedimentStock(profile.CapacityGrams);
                var tool = LoadTool(name);
                var brush = tool.ArcadeBrush(2.25f, 2.25f);
                double cadence = System.Math.Round(tool.ArcadeIntervalSeconds, 5);
                double bite = tool.mode == ExcavationToolMode.Press ? cadence * ShovelStroke.BiteProgress : 0d;
                double litres = 0, firstSecondLitres = 0;
                for (int use = 0; bite + use * cadence < 10d; use++)
                {
                    DigOutcome outcome = state.Dig(state.NextCommandId, brush, stock);
                    Assert.That(outcome.Result, Is.Not.EqualTo(DigResult.Full));
                    litres += outcome.VolumeLitres;
                    if (bite + use * cadence < 1d)
                        firstSecondLitres += outcome.VolumeLitres;
                }
                Assert.That(stock.Free, Is.Positive, "Measure the brush with space left in the sediment stock.");
                AssertMassConserved(state, stock.Grams);
                return (litres, firstSecondLitres);
            }
        }

        [TestCase("Shovel", 250, 1, 110, 83)]
        [TestCase("Vacuum", 375, 20, 6, 3)]
        [TestCase("Jet", 250, 1, 30, 23)]
        public void ArcadeSoftBrushKeepsItsCentreDepthAndFeathersAcrossNeighbourSamples(
            string name, int bandMm, int ticks, int centreMm, int maxStepMm)
        {
            var profile = LoadProfile("C_SimpleArcade");
            var tool = LoadTool(name);
            var centre = Make(2, 2, spacing: 125, profile: profile, profileId: "C");
            var stock = new SedimentStock(profile.CapacityGrams);
            DigBrush brush = tool.ArcadeBrush(3f, 3f);
            Assert.That(brush.FalloffWidth, Is.EqualTo(bandMm / 1000f));
            for (int tick = 1; tick <= ticks; tick++)
                Assert.That(centre.Dig(tick, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(centre.Grid.HeightMm(24, 24), Is.EqualTo(-centreMm));
            Assert.That(centre.Dig(ticks, brush, stock).Result, Is.EqualTo(DigResult.Duplicate));
            AssertMassConserved(centre, stock.Grams + centre.DispersedGrams);

            // Put a real grid sample on the inner edge, then walk across the band to its zero-depth rim.
            float extent = brush.Mask == DigMask.Strip ? brush.OuterHalfWidth : brush.OuterRadius;
            var edge = Make(2, 2, spacing: 125, profile: profile, profileId: "C");
            var edgeStock = new SedimentStock(profile.CapacityGrams);
            brush = tool.ArcadeBrush(3f - (extent - brush.FalloffWidth), 3f);
            for (int tick = 1; tick <= ticks; tick++)
                Assert.That(edge.Dig(tick, brush, edgeStock).Result, Is.EqualTo(DigResult.Dug));
            int previous = -edge.Grid.HeightMm(24, 24);
            Assert.That(previous, Is.EqualTo(centreMm));
            int bandSamples = bandMm / edge.Grid.SpacingMm;
            for (int step = 1; step <= bandSamples; step++)
            {
                int drop = -edge.Grid.HeightMm(24 + step, 24);
                Assert.That(previous - drop, Is.InRange(0, maxStepMm));
                if (step < bandSamples)
                    Assert.That(drop, Is.InRange(1, centreMm - 1));
                previous = drop;
            }
            Assert.That(previous, Is.Zero);
            Assert.That(edge.Grid.HeightMm(25 + bandSamples, 24), Is.Zero);
            AssertMassConserved(edge, edgeStock.Grams + edge.DispersedGrams);
        }

        [Test]
        public void ArcadeJetStampsAFlatDirectionalStripAndNeverDeepensPastItsLayer()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(1, 1, spacing: 125, profile: profile);
            var stock = new SedimentStock(0);
            float diagonal = Mathf.Sqrt(0.5f);
            DigBrush strip = LoadTool("Jet").ArcadeBrush(2f, 2f, diagonal, diagonal);

            Assert.That(state.Dig(1, strip, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(state.Grid.HeightMm(16, 16), Is.EqualTo(-30));
            Assert.That(state.Grid.HeightMm(21, 20), Is.EqualTo(-30));
            Assert.That(state.Grid.HeightMm(23, 20), Is.InRange(-29, -1));
            Assert.That(state.Grid.HeightMm(21, 11), Is.Zero);
            Assert.That(state.Dig(2, strip, stock).Result, Is.EqualTo(DigResult.Dug));
            for (int i = 2; i < 40; i++)
                state.Dig(state.NextCommandId, strip, stock);
            Assert.That(state.Dig(state.NextCommandId, strip, stock).Result, Is.EqualTo(DigResult.NothingToDig));
            Assert.That(state.Grid.HeightMm(16, 16), Is.EqualTo(-40));
            Assert.That(state.Grid.HeightMm(23, 20), Is.EqualTo(-40));
            Assert.That(stock.Grams, Is.Zero);
            AssertMassConserved(state, state.DispersedGrams);
        }

        [Test]
        public void ArcadeDrillRequiresConsecutiveUniqueTicksAndDropsOneWholeTile()
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(2, 2, floorMm: -profile.HardBandDepthMm, spacing: 125, profile: profile, hardTop: 0);
            var stock = new SedimentStock(0);
            var drill = LoadTool("Drill");
            DigBrush tile = drill.ArcadeBrush(4.25f, 4.25f);
            int stageTicks = drill.ArcadeTicksPerStage;

            for (int hit = 0; hit < stageTicks; hit++)
                Assert.That(Tick(tile).Result, Is.EqualTo(DigResult.Drilling));
            Assert.That(state.DrillStage, Is.EqualTo(1));
            Assert.That(state.DrillTile(state.LastCommandId, tile, stock, stageTicks).Result, Is.EqualTo(DigResult.Duplicate));
            Assert.That(state.DrillStage, Is.EqualTo(1));
            state.ResetDrill();
            Assert.That(state.DrillStage, Is.Zero);
            Assert.That(Tick(drill.ArcadeBrush(3.75f, 4.25f)).Result, Is.EqualTo(DigResult.Drilling));

            for (int hit = 1; hit < stageTicks * 3; hit++)
            {
                Assert.That(Tick(tile).Result, Is.EqualTo(DigResult.Drilling));
                Assert.That(state.DrillStage, Is.EqualTo(hit / stageTicks));
                Assert.That(state.Grid.HeightMm(34, 34), Is.Zero);
                Assert.That(state.DispersedGrams, Is.Zero);
            }
            DigOutcome broken = Tick(tile);
            Assert.That(broken.Result, Is.EqualTo(DigResult.Dug));
            Assert.That(broken.ChangedSamples, Is.EqualTo(16));
            Assert.That(broken.VolumeLitres, Is.EqualTo(75d));
            Assert.That(state.DrillStage, Is.Zero);
            for (int z = 32; z < 36; z++)
            for (int x = 32; x < 36; x++)
                Assert.That(state.Grid.HeightMm(x, z), Is.EqualTo(-300));
            Assert.That(state.Grid.HeightMm(31, 34), Is.Zero);
            Assert.That(state.Grid.HeightMm(36, 34), Is.Zero);
            Assert.That(Tick(tile).Result, Is.EqualTo(DigResult.NothingToDig));
            AssertMassConserved(state, state.DispersedGrams);

            DigOutcome Tick(DigBrush target) => state.DrillTile(state.NextCommandId, target, stock, stageTicks);
        }

        [Test]
        public void ArcadeDrillRejectsAOneColumnHardTileBeforeAdvancingCracks()
        {
            const int n = ExcavationGrid.ChunkCells + 1;
            var floor = Enumerable.Repeat(-300, n * n).ToArray();
            var hard = (int[])floor.Clone();
            for (int z = 16; z < 20; z++)
                hard[z * n + 16] = 0;
            var grid = new ExcavationGrid(1, 1, 125, new int[n * n], floor, hard);
            var state = new ExcavationState("region.test", 3, grid, 1000, "C", 0);
            var drill = LoadTool("Drill");
            var tile = drill.ArcadeBrush(2.25f, 2.25f);

            Assert.That(state.DrillTile(1, tile, new SedimentStock(0), drill.ArcadeTicksPerStage).Result,
                Is.EqualTo(DigResult.NothingToDig));
            Assert.That(state.DrillStage, Is.Zero);
            Assert.That(state.LastCommandId, Is.Zero);
        }

        [TestCase(0)]
        [TestCase(150)]
        public void ArcadeSaveRejectsAPartiallyLoweredHardTileWithExactAccounting(int editedDrop)
        {
            var profile = LoadProfile("C_SimpleArcade");
            var state = Make(1, 1, floorMm: -300, spacing: 125, profile: profile, profileId: "C", hardTop: 0);
            var stock = new SedimentStock(0);
            var drill = LoadTool("Drill");
            var tile = drill.ArcadeBrush(2.25f, 2.25f);
            for (int i = 0; i < drill.ArcadeTicksPerStage * 3; i++)
                state.DrillTile(state.NextCommandId, tile, stock, drill.ArcadeTicksPerStage);
            var save = state.Capture(stock, null);
            Assert.That(state.IsValid(save), Is.True);
            Assert.That(save.dispersedGrams, Is.EqualTo(75_000));

            int sample = 18 * (ExcavationGrid.ChunkCells + 1) + 18;
            Assert.That(save.chunks[0].dropMm[sample], Is.EqualTo(300));
            save.chunks[0].dropMm[sample] = editedDrop;
            long numerator = save.dispersedGrams * 6_000_000 + save.remainder -
                6L * (300 - editedDrop) * 125 * 125 * profile.DensityKgPerM3;
            save.dispersedGrams = numerator / 6_000_000;
            save.remainder = numerator % 6_000_000;
            Assert.That(state.IsValid(save), Is.False);
            Assert.Throws<System.ArgumentException>(() => state.Restore(save, stock));
        }

        [TestCase("A_Balanced", "A")]
        [TestCase("B_Arcade", "B")]
        public void ArcadeCapacityClipsAndSaveRoundTripKeepsProfilesIsolated(string legacyAsset, string legacyId)
        {
            var arcade = LoadProfile("C_SimpleArcade");
            var legacy = LoadProfile(legacyAsset);
            var state = Make(1, 1, spacing: 125, profile: arcade, profileId: "C");
            var stock = new SedimentStock(2_000);
            var brush = LoadTool("Vacuum").ArcadeBrush(2f, 2f);
            Assert.That(state.Dig(1, brush, stock).ChangedSamples, Is.Zero);
            Assert.That(state.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Dug));
            Assert.That(stock.Grams, Is.EqualTo(2_000));
            Assert.That(state.Dig(2, brush, stock).Result, Is.EqualTo(DigResult.Duplicate));
            Assert.That(state.Dig(3, brush, stock).Result, Is.EqualTo(DigResult.Full));
            stock.DepositAll();
            state.Dig(3, LoadTool("Jet").ArcadeBrush(2f, 2f), stock);
            AssertMassConserved(state, stock.Grams + stock.DepositedGrams + state.DispersedGrams);

            ExcavationSaveData data = JsonUtility.FromJson<ExcavationSaveData>(JsonUtility.ToJson(state.Capture(stock, new[] { "coin" })));
            var reloaded = Make(1, 1, spacing: 125, profile: arcade, profileId: "C");
            var reloadedStock = new SedimentStock(2_000);
            Assert.That(reloaded.IsValid(data), Is.True);
            Assert.That(reloaded.Restore(data, reloadedStock), Is.True);
            Assert.That(reloaded.Grid.HeightMm(16, 16), Is.EqualTo(state.Grid.HeightMm(16, 16)));
            Assert.That(reloaded.DispersedGrams, Is.EqualTo(state.DispersedGrams));
            Assert.That(reloaded.Remainder, Is.EqualTo(state.Remainder));
            Assert.That(reloadedStock.DepositedGrams, Is.EqualTo(stock.DepositedGrams));

            var other = Make(1, 1, spacing: 125, profile: legacy, profileId: legacyId);
            var otherStock = new SedimentStock(legacy.CapacityGrams);
            Assert.That(other.IsValid(data), Is.False);
            Assert.Throws<System.ArgumentException>(() => other.Restore(data, otherStock));
            other.Dig(1, legacy.Brush(ExcavationToolMode.Press, 2f, 2f), otherStock);
            Assert.That(reloaded.IsValid(other.Capture(otherStock, null)), Is.False);
            data.dispersedGrams++;
            Assert.That(reloaded.IsValid(data), Is.False);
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
        public void LargeDigBudgetKeepsNineChunkSnapshotAtomicDuringAnotherDig()
        {
            const int samples = 4 * ExcavationGrid.ChunkCells + 1;
            var root = new GameObject("Dig publisher fixture");
            try
            {
                var site = root.AddComponent<ExcavationSite>();
                site.Configure("region.budget", 1, 4, 4, 125, 1000, 100_000_000, null,
                    new int[samples * samples], Enumerable.Repeat(-4000, samples * samples).ToArray());
                site.ColliderCookBudgetPerFrame = 2;
                site.Initialize();
                var frame = typeof(ExcavationSite).GetMethod("LateUpdate",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var grid = site.State.Grid;
                MeshCollider west = root.transform.Find("Excavation Chunk 0,1").GetComponent<MeshCollider>();
                MeshCollider east = root.transform.Find("Excavation Chunk 1,1").GetComponent<MeshCollider>();
                Mesh original = west.sharedMesh;
                Assert.That(site.DigWide(new Vector3(6f, 0f, 6f)).Result, Is.EqualTo(DigResult.Dug));
                float firstEdge = grid.HeightMm(32, 48) / 1000f;
                int lastCooks = site.ColliderCookCount;
                int lastPublishes = site.RebuildCount;
                for (int i = 0; i < 5; i++)
                {
                    frame.Invoke(site, null);
                    Assert.That(site.ColliderCookCount - lastCooks, Is.InRange(1, 2));
                    lastCooks = site.ColliderCookCount;
                    if (i < 4)
                    {
                        Assert.That(west.sharedMesh, Is.SameAs(original));
                        Assert.That(site.RebuildCount, Is.EqualTo(lastPublishes));
                    }
                    if (i == 0)
                        Assert.That(site.DigWide(new Vector3(4f, 0f, 6f)).Result, Is.EqualTo(DigResult.Dug));
                }
                Assert.That(site.RebuildCount - lastPublishes, Is.EqualTo(9));
                Assert.That(site.HasPendingRebuilds, Is.True);
                AssertSharedEdge(firstEdge);
                float secondEdge = grid.HeightMm(32, 48) / 1000f;
                Assert.That(secondEdge, Is.LessThan(firstEdge));
                for (int i = 0; i < 8 && site.HasPendingRebuilds; i++)
                {
                    frame.Invoke(site, null);
                    Assert.That(site.ColliderCookCount - lastCooks, Is.InRange(1, 2));
                    lastCooks = site.ColliderCookCount;
                }
                Assert.That(site.HasPendingRebuilds, Is.False);
                AssertSharedEdge(secondEdge);

                void AssertSharedEdge(float expected)
                {
                    const int side = ExcavationGrid.ChunkCells + 1;
                    Assert.That(west.sharedMesh.vertices[16 * side + 32].y, Is.EqualTo(expected).Within(0.00001f));
                    Assert.That(east.sharedMesh.vertices[16 * side].y, Is.EqualTo(expected).Within(0.00001f));
                    Assert.That(west.GetComponent<MeshFilter>().sharedMesh.bounds,
                        Is.EqualTo(west.sharedMesh.bounds));
                    Assert.That(site.BuiltRevision(grid.ChunkIndex(3, 3)), Is.Zero);
                }
            }
            finally { Object.DestroyImmediate(root); }
        }

        [Test]
        public void SparseCaptureAndRestoreQueueOnlyChangedChunksIncludingSharedSamples()
        {
            ExcavationState source = Make(8, 8, spacing: 125);
            var stock = new SedimentStock(long.MaxValue);
            ExcavationSaveData clean = source.Capture(stock, null, shared: true);
            Assert.That(clean.chunks, Is.Empty);
            source.Dig(1, new DigBrush(4f, 2f, 0.15f, 0.05f), stock);
            ExcavationSaveData snapshot = source.Capture(stock, null, shared: true);
            Assert.That(snapshot.chunks.Select(chunk => (chunk.chunkX, chunk.chunkZ)), Is.EqualTo(new[] { (0, 0), (1, 0) }));
            var restored = Make(8, 8, spacing: 125);
            Assert.That(restored.Restore(snapshot, stock, shared: true), Is.True);
            Assert.That(restored.Grid.DirtyCount, Is.EqualTo(2));
            while (restored.Grid.TryTakeDirty(out _, out _)) { }
            Assert.That(restored.Restore(snapshot, stock, shared: true), Is.True);
            Assert.That(restored.Grid.DirtyCount, Is.Zero);
            Assert.That(restored.Restore(clean, stock, shared: true), Is.True);
            Assert.That(restored.Grid.DirtyCount, Is.EqualTo(2));
            Assert.That(restored.Capture(stock, null, shared: true).chunks, Is.Empty);
        }

        [Test]
        public void LegacyOverflowSaveKeepsItsDiscardedMassAfterOverflowIsDisabled()
        {
            ExcavationState state = Make(2, 2, spacing: 125, profileId: "C", density: 1000, overflow: true);
            var stock = new SedimentStock(600_000);
            var brush = new DigBrush(4f, 4f, 3f, 0.3f, mask: DigMask.Disc);
            DigOutcome first = state.Dig(1, brush, stock);
            DigOutcome second = state.Dig(2, brush, stock);
            Assert.That(first.CarriedGrams, Is.EqualTo(600_000));
            Assert.That(first.DiscardedGrams, Is.Positive);
            Assert.That(second.CarriedGrams, Is.Zero);
            Assert.That(second.DiscardedGrams, Is.Positive);
            Assert.That(first.Grams + second.Grams, Is.EqualTo(stock.Grams + stock.DispersedGrams));
            AssertMassConserved(state, state.RemovedGrams);
            ExcavationSaveData save = state.Capture(stock, null);
            var restored = Make(2, 2, spacing: 125, profileId: "C", density: 1000);
            var restoredStock = new SedimentStock(600_000);
            Assert.That(restored.Restore(save, restoredStock), Is.True);
            Assert.That(restored.DispersedGrams, Is.EqualTo(first.DiscardedGrams + second.DiscardedGrams));
            Assert.That(restoredStock.DispersedGrams, Is.EqualTo(restored.DispersedGrams));
            Assert.That(restored.Dig(restored.NextCommandId, brush, restoredStock).Result, Is.EqualTo(DigResult.Full));
            AssertMassConserved(restored, restoredStock.Grams + restoredStock.DispersedGrams);
        }

        [Test]
        public void FullCompanionStockStopsTheCutEvenInAnOverflowRegion()
        {
            var state = Make(1, 1, spacing: 125, profileId: "C", density: 1000, overflow: true);
            var stock = new SedimentStock(1_000, allowsOverflow: false);
            var brush = LoadTool("Vacuum").ArcadeBrush(2f, 2f);
            Assert.That(state.Dig(1, brush, stock).VolumeLitres, Is.Zero);
            Assert.That(state.Dig(2, brush, stock).CarriedGrams, Is.EqualTo(stock.CapacityGrams));
            Assert.That(state.HasDigCapacity(stock), Is.False);

            int height = state.Grid.HeightMm(16, 16);
            Assert.That(state.Dig(3, brush, stock).Result, Is.EqualTo(DigResult.Full));
            Assert.That(state.Grid.HeightMm(16, 16), Is.EqualTo(height));
            Assert.That(state.LastCommandId, Is.EqualTo(2));
            Assert.That(state.RemovedGrams, Is.EqualTo(stock.Grams));
            Assert.That(state.DispersedGrams, Is.Zero);
            AssertMassConserved(state, stock.Grams);
        }

        [Test]
        public void WideWallSlopeReachesFourMetresAndKeepsExactMass()
        {
            ExcavationState state = Make(4, 4, floorMm: -4000, spacing: 125, profileId: "C", density: 1000);
            var stock = new SedimentStock(100_000_000);
            for (int i = 0; i < 24; i++)
            {
                var brush = new DigBrush(8f + (i % 2 == 0 ? -0.4f : 0.4f), 8f, 2.5f, 0.3f,
                    mask: DigMask.Disc, falloffWidth: 0.75f, wallSlopePercent: 170);
                state.Dig(state.NextCommandId, brush, stock);
            }
            ExcavationGrid grid = state.Grid;
            Assert.That(grid.HeightMm(64, 64), Is.EqualTo(-4000));
            int maxStep = 0;
            int maxDiagonal = 0;
            for (int z = 0; z < grid.CellsZ; z++)
            for (int x = 0; x < grid.CellsX; x++)
            {
                int y = grid.HeightMm(x, z);
                int edge = System.Math.Max(System.Math.Abs(y - grid.HeightMm(x + 1, z)),
                    System.Math.Abs(y - grid.HeightMm(x, z + 1)));
                maxStep = System.Math.Max(maxStep, edge);
                maxDiagonal = System.Math.Max(maxDiagonal, System.Math.Abs(y - grid.HeightMm(x + 1, z + 1)));
            }
            Assert.That(maxStep, Is.LessThanOrEqualTo(212));
            Assert.That(maxDiagonal, Is.LessThanOrEqualTo(299));
            Assert.That(stock.DispersedGrams, Is.Zero);
            AssertMassConserved(state, stock.Grams);
            Assert.That(state.IsValid(state.Capture(stock, null, shared: true), shared: true), Is.True);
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
