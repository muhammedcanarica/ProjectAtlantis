using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Atlantis.Core;
using Atlantis.Player;
using Atlantis.Player.Editor;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Atlantis.Tests.EditMode
{
    public sealed class CreatureGrowthTests
    {
        private bool previousLegacySystems;

        [TearDown]
        public void RestoreGameplayRules() => GameplayRules.LegacySystems = previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
        }

        private const string Data = "Assets/Atlantis/Content/Data/";
        private const string CoralGardens = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void LevelFiveIsAvailableInReleaseAndExtraAuthoredLevelsRequireDeveloperBuild()
        {
            var growth = ScriptableObject.CreateInstance<CreatureGrowthDefinition>();
            try
            {
                growth.levels = Enumerable.Range(1, 6).Select(_ => new CreatureGrowthLevel()).ToArray();
                Assert.That(growth.At(5), Is.SameAs(growth.levels[4]));
#if ATLANTIS_DEV
                Assert.That(growth.MaxLevel, Is.EqualTo(6));
#else
                Assert.That(growth.MaxLevel, Is.EqualTo(5));
                Assert.That(growth.At(6), Is.Null);
#endif
            }
            finally
            {
                Object.DestroyImmediate(growth);
            }
        }

        [TestCase(ExcavationToolKind.Shovel, 5000, 6000, 1.58f, 1.2f, 1.4f, 3.6f, 0.7f)]
        [TestCase(ExcavationToolKind.Vacuum, 4000, 7200, 3.6f, 1.6f, 3.6f, 3.25f, 0.1f)]
        public void LevelFourEnablesCompanionCommandsWithoutRiding(ExcavationToolKind kind, int price, int litres,
            float power, float width, float speed, float walkSpeed, float interval)
        {
            var growth = LoadContent().FindGrowth(kind);
            Assert.That(growth.levels.Take(3).Select(level => level.commandable), Is.All.EqualTo(false));
            var midSize = growth.At(4);
            Assert.That(midSize.commandable, Is.True);
            Assert.That(growth.levels.Take(4).Select(level => level.rideable), Is.All.False);
            Assert.That(midSize.CompanionCapacityGrams, Is.EqualTo(litres * 1000L));
            Assert.That((midSize.price, midSize.power, midSize.width, midSize.speed, midSize.walkSpeed, midSize.digInterval),
                Is.EqualTo((price, power, width, speed, walkSpeed, interval)));
        }

        [TestCase(ExcavationToolKind.Shovel, 12000, 16000, 1.83f, 1.5f, 1f, 4.5f, 0.9f)]
        [TestCase(ExcavationToolKind.Vacuum, 10000, 21000, 3.5f, 1.8f, 3.5f, 3.8f, 0.4f)]
        public void LevelFiveHasRideAndCompanionStats(ExcavationToolKind kind, int price, int litres,
            float power, float width, float speed, float walkSpeed, float interval)
        {
            var level = LoadContent().FindGrowth(kind).At(CreatureGrowthDefinition.RideLevel);
            Assert.That(level.rideable && level.commandable, Is.True);
            Assert.That((level.price, level.companionCapacityLitres, level.power, level.width, level.speed,
                level.walkSpeed, level.digInterval), Is.EqualTo((price, litres, power, width, speed, walkSpeed, interval)));
        }

        [Test]
        public void CompanionCommandsCoverEveryStateAndBothPickupRanges()
        {
            // ATL-C02 allows an area assignment for held and deployed creatures, excluding riders.
            var fromHeld = new CompanionState?[] { CompanionState.Following, CompanionState.MovingToTarget, null, null, null,
                CompanionState.Assigned };
            var deployed = new CompanionState?[] { CompanionState.Following, CompanionState.MovingToTarget,
                CompanionState.Waiting, CompanionState.Returning, CompanionState.Held, CompanionState.Assigned };
            foreach (CompanionState state in Enum.GetValues(typeof(CompanionState)))
            foreach (CompanionOrder order in Enum.GetValues(typeof(CompanionOrder)))
            foreach (bool inRange in new[] { true, false })
            {
                CompanionState? expected = state == CompanionState.Ridden ? null :
                    (state == CompanionState.Held ? fromHeld : deployed)[(int)order];
                if (expected == CompanionState.Held && !inRange)
                    expected = CompanionState.Returning;
                bool accepted = CompanionOrders.TryResolve(state, order, inRange, out CompanionState next);
                Assert.That(accepted, Is.EqualTo(expected.HasValue), $"{state} / {order} / {inRange}");
                Assert.That(next, Is.EqualTo(expected ?? state));
            }

            // ATL-C02 removes the deployment limit until boat capacity is introduced.
            Assert.That(CompanionCapacity.CanDeploy(50), Is.True);
        }

        [TestCase(CreatureGrowthDefinition.OctopusId)]
        [TestCase(CreatureGrowthDefinition.LobsterId)]
        public void ContactDiggerGrowthHasFiveDistinctAuthoredLevels(string species)
        {
            var content = LoadContent();
            var growth = content.FindGrowth(species);
            var crab = content.FindGrowth(ExcavationToolKind.Shovel);
            bool octopus = species == CreatureGrowthDefinition.OctopusId;
            Assert.That(crab.id, Is.EqualTo("creature.crab"));
            Assert.That(growth, Is.Not.Null);
            Assert.That(growth.role, Is.EqualTo(CreatureRole.Digger));
            Assert.That(growth.kind, Is.EqualTo(ExcavationToolKind.Shovel));
            Assert.That(growth.MaxLevel, Is.EqualTo(5));
            Assert.That(growth.IsOwned(new OperationEconomy()), Is.False);
            Assert.That(content.upgrades.Count(upgrade => upgrade.id == growth.ownership.id), Is.EqualTo(1));
            Assert.That(growth.ownership.At(2).price, Is.EqualTo(octopus ? 8000 : 9000));
            Assert.That(growth.fleetPrice, Is.EqualTo(octopus ? 9000 : 10000));
            Assert.That(growth.levels.Select(level => level.price),
                Is.EqualTo(octopus ? new[] { 0, 3000, 5000, 8000, 18000 } : new[] { 0, 3500, 6000, 9000, 20000 }));
            Assert.That(growth.levels.Select(level => level.DigPoints),
                Is.EqualTo(octopus ? new[] { 1, 2, 4, 4, 8 } : new[] { 1, 1, 2, 2, 2 }));
            Assert.That(growth.At(4).digReach, Is.GreaterThan(growth.At(3).digReach));
            Assert.That(growth.At(5).digReach, Is.GreaterThan(growth.At(4).digReach));
            Assert.That(growth.At(4).walkSpeed, Is.EqualTo(octopus ? 3.2f : 2.6f));
            Assert.That(growth.At(5).walkSpeed, Is.EqualTo(octopus ? 3.8f : 3.2f));
            Assert.That(growth.At(4).digInterval, Is.EqualTo(octopus ? 1.4f : 1.8f));
            Assert.That(growth.At(5).digInterval, Is.EqualTo(octopus ? 1.6f : 1.8f));
            Assert.That(growth.At(4).power / growth.At(4).digInterval,
                Is.EqualTo(octopus ? 2.5f / 1.4f : 3.16f / 1.3f).Within(0.00001f));
            Assert.That(growth.At(5).power / growth.At(5).digInterval,
                Is.EqualTo(octopus ? 1.83f / 0.9f : 3.66f / 1.5f).Within(0.00001f));
            Assert.That(growth.At(4).companionCapacityLitres, Is.EqualTo(octopus ? 9000 : 10000));
            Assert.That(growth.At(5).companionCapacityLitres, Is.EqualTo(octopus ? 24000 : 28000));
            Assert.That(growth.levels.Select(level => level.commandable), Is.EqualTo(new[] { false, false, false, true, true }));
            Assert.That(growth.levels.Select(level => level.rideable), Is.EqualTo(new[] { false, false, false, false, true }));

            for (int level = 1; level <= growth.MaxLevel; level++)
            {
                var stats = growth.At(level);
                Assert.That(stats.prefab, Is.Not.Null, "Run Atlantis > Setup Creature Growth.");
                Assert.That(stats.icon, Is.Not.Null, "Run Atlantis > Bake Equipment Icons.");
                var visual = stats.prefab.GetComponent<CreatureToolVisual>();
                Assert.That(visual.ContactSockets.Count, Is.EqualTo(octopus ? 8 : 2));
                Assert.That(visual.ContactSockets.All(socket => socket != null), Is.True);
                Assert.That(visual.MouthSocket.name, Is.EqualTo("MouthTip"));
                Assert.That(visual.LeftGrip.name, Is.EqualTo("Grip_L"));
                Assert.That(visual.RightGrip.name, Is.EqualTo("Grip_R"));
                Assert.That(visual.Rig.runtimeAnimatorController, Is.Not.Null);
                if (level >= 4)
                    Assert.That(stats.prefab.GetComponent<LODGroup>().lodCount, Is.EqualTo(2));
                if (level == 5)
                    Assert.That(stats.prefab.GetComponentsInChildren<Transform>().Count(bone => bone.name == "Seat"), Is.EqualTo(1));
            }
        }

        [Test]
        public void DigAreaGroupsAreBoundedPartialAndExclusiveAcrossActors()
        {
            var area = new DigArea(new DigAreaSaveData { id = "area.1", sizeX = 4f, sizeZ = 2f }, 1f);
            var octopus = new int[8];
            var lobster = new int[2];
            int octopusCount = area.ClaimGroup("octopus", -1.5f, -0.5f, 8, 1.01f, octopus);
            int lobsterCount = area.ClaimGroup("lobster", -1.5f, -0.5f, 2, 1.01f, lobster);

            Assert.That(octopusCount, Is.EqualTo(3), "Corner anchor has only two neighbours within reach.");
            Assert.That(lobsterCount, Is.EqualTo(2));
            var claims = octopus.Take(octopusCount).Concat(lobster.Take(lobsterCount)).ToArray();
            Assert.That(claims.Distinct().Count(), Is.EqualTo(claims.Length));
            Assert.That(area.ClaimCount, Is.EqualTo(claims.Length));

            var sameActor = new int[8];
            int otherCount = area.ClaimGroup("octopus", -1.5f, -0.5f, 8, 1.01f, sameActor);
            Assert.That(sameActor.Take(otherCount).Intersect(claims), Is.Empty);
            Assert.That(area.Release("lobster", octopus[0]), Is.False);
            for (int i = 0; i < octopusCount; i++)
                area.Release("octopus", octopus[i]);
            Assert.That(area.ClaimNearest("crab", -1.5f, -0.5f), Is.EqualTo(octopus[0]));
            Assert.That(area.ClaimCount, Is.EqualTo(lobsterCount + otherCount + 1));
        }

        // A contact blocked by a movable collider releases its cell unfinished; it is retried, not retired.
        [Test]
        public void DigAreaObstructedCellIsRetriedAfterItsDelayAndNeverCompleted()
        {
            var area = new DigArea(new DigAreaSaveData { id = "area.1", sizeX = 2f, sizeZ = 1f }, 1f);
            var claims = new int[2];
            Assert.That(area.ClaimGroup("octopus", -0.5f, 0f, 2, 1.01f, claims, now: 10d), Is.EqualTo(2));
            Assert.That(area.Release("octopus", claims[0], done: true), Is.False);
            Assert.That(area.Release("octopus", claims[1], retryAt: 16d), Is.False);
            Assert.That(area.IsComplete, Is.False, "Sand under the obstruction is still owed.");
            Assert.That(area.ClaimNearest("octopus", -0.5f, 0f, now: 12d), Is.EqualTo(-1));
            Assert.That(area.ClaimNearest("octopus", -0.5f, 0f, now: 16d), Is.EqualTo(claims[1]));
        }

        [Test]
        public void DigAreaClaimsAreUniqueAndCancellationReopensTheNearestCell()
        {
            var area = new DigArea(new DigAreaSaveData { sizeX = 12f, sizeZ = 12f }, DigArea.DefaultSpacing);
            var (x, z) = area.CentreOf(13);
            Assert.That(area.ClaimNearest("first", x, z), Is.EqualTo(13));
            Assert.That(area.ClaimNearest("first", -20f, -20f), Is.EqualTo(13));
            var claims = new HashSet<int> { 13 };
            for (int i = 1; i < 50; i++)
                Assert.That(claims.Add(area.ClaimNearest($"creature.{i}", x, z)), Is.True);
            Assert.That(area.ClaimCount, Is.EqualTo(50));
            area.Release("different creature", 13);
            Assert.That(area.ClaimCount, Is.EqualTo(50));
            area.Release("first", 13);
            Assert.That(area.ClaimNearest("replacement", x, z), Is.EqualTo(13));
        }

        [Test]
        public void AdjacentCrabCellsLowerTheSandBetweenTheirCentres()
        {
            var tool = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(
                "Assets/Atlantis/Content/Data/Excavation/Tool_Shovel.asset");
            var stats = LoadContent().FindGrowth(ExcavationToolKind.Shovel).At(CreatureGrowthDefinition.CommandLevel);
            var authored = tool.ArcadeBrush(0f, 0f);
            int width = 2 * ExcavationGrid.ChunkCells + 1;
            var grid = new ExcavationGrid(2, 2, 125, new int[width * width],
                Enumerable.Repeat(-4000, width * width).ToArray());
            var site = new ExcavationState("area-coverage", 3, grid, 1000, "C", 0);
            var stock = new SedimentStock(20_000_000);
            var area = new DigArea(new DigAreaSaveData { x = 2f, z = 2f, sizeX = 3f, sizeZ = 3f },
                DigArea.CoveringSpacing(CrabBrush(0f, 0f)));
            var (firstX, firstZ) = area.CentreOf(0);
            var (secondX, _) = area.CentreOf(1);
            float spacing = secondX - firstX;
            int columns = Mathf.RoundToInt(area.SizeX / spacing);
            Assert.That(area.Overlaps(2.5f, 2f, 3f, 3f), Is.True);
            Assert.That(area.Overlaps(5f, 2f, 3f, 3f), Is.False);
            for (int cell = 0; cell < area.CellCount; cell++)
            {
                var (x, z) = area.CentreOf(cell);
                site.Dig(site.NextCommandId, CrabBrush(x, z), stock);
            }
            for (int row = 0; row < columns - 1; row++)
                for (int column = 0; column < columns - 1; column++)
                    Assert.That(grid.SampleHeight(firstX + (column + 0.5f) * spacing,
                        firstZ + (row + 0.5f) * spacing), Is.LessThan(0f));

            DigBrush CrabBrush(float x, float z) => new(x, z, authored.Radius * stats.width,
                authored.Depth * stats.power, mask: authored.Mask, aspect: authored.Aspect,
                falloffWidth: authored.FalloffWidth * stats.width);
        }

        [Test]
        public void DigAreaCompletesOnlyAfterEveryCellAndClampsSizes()
        {
            Assert.That(DigArea.ClampSize(1f, 4f, 32f), Is.EqualTo(4f));
            Assert.That(DigArea.ClampSize(10f, 4f, 32f), Is.EqualTo(10f));
            Assert.That(DigArea.ClampSize(50f, 4f, 32f), Is.EqualTo(32f));
            var area = new DigArea(new DigAreaSaveData { sizeX = 4f, sizeZ = 6f }, DigArea.DefaultSpacing);
            for (int i = 0; i < area.CellCount; i++)
            {
                int claimed = area.ClaimNearest("digger", 0f, 0f);
                Assert.That(claimed, Is.GreaterThanOrEqualTo(0));
                Assert.That(area.Release("digger", claimed, done: true), Is.EqualTo(i == area.CellCount - 1));
            }
            Assert.That(area.IsComplete, Is.True);
            Assert.That(area.ClaimNearest("late", 0f, 0f), Is.EqualTo(-1));
        }

        [Test]
        public void FleetNumbersContinuePerSpeciesAfterRestore()
        {
            var economy = new OperationEconomy();
            var fleet = new CreatureFleet();
            Assert.That(fleet.TryBuy(economy, "creature.crab", 2, 0), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryBuy(economy, "creature.crab", 3, 0), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryBuy(economy, "creature.snail", 2, 0), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.Extras.Select(creature => creature.Id), Is.EquivalentTo(
                new[] { "creature.crab.2", "creature.crab.3", "creature.snail.2" }));

            fleet.Restore(new[] { new FleetCreatureSaveData { speciesId = "creature.crab", number = 3, level = 4 } });
            Assert.That(fleet.NextNumber("creature.crab"), Is.EqualTo(4));
            Assert.That(fleet.TryBuy(economy, "creature.crab", 2, 0), Is.EqualTo(EconomyResult.AlreadyOwned));
        }

        [Test]
        public void FleetChargesOnceAndResolvesEachCreatureLevel()
        {
            const string crab = "creature.crab";
            var economy = new OperationEconomy();
            economy.Restore(new EconomySaveData { balance = 14_000 });
            var fleet = new CreatureFleet();
            int changes = 0;
            economy.Changed += () =>
            {
                changes++;
                Assert.That(fleet.Get(crab + ".2"), Is.Not.Null, "Observers must see the paid-for creature.");
            };

            Assert.That(fleet.TryBuy(economy, crab, 2, 6_000), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryBuy(economy, crab, 2, 6_000), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(fleet.TryBuy(economy, crab, 3, 9_000), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(fleet.TryUpgrade(economy, crab + ".2", 5, 5, 9_000), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(fleet.Get(crab + ".2").ResolveLevel(economy), Is.EqualTo(4));
            Assert.That(fleet.TryUpgrade(economy, crab + ".2", 5, 5, 8_000), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryUpgrade(economy, crab + ".2", 5, 5, 8_000), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That((economy.Balance, changes), Is.EqualTo((0L, 2)));

            Assert.That(economy.TryPurchase(crab, 2, 5, 0), Is.EqualTo(EconomyResult.Success));
            Assert.That(FleetCreature.Primary(crab).ResolveLevel(economy), Is.EqualTo(2));
            Assert.That(fleet.Get(crab + ".2").ResolveLevel(economy), Is.EqualTo(5));
        }

        [Test]
        public void WhaleBuysAndUpgradesAsAnIndependentFleetCreature()
        {
            const string whale = FleetCreature.WhaleSpeciesId;
            var economy = new OperationEconomy();
            economy.CreditIncome(12_000);
            var fleet = new CreatureFleet();

            Assert.That(fleet.NextNumber(whale), Is.EqualTo(1));
            Assert.That(fleet.TryBuy(economy, whale, 1, 8_000), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryBuy(economy, whale, 1, 8_000), Is.EqualTo(EconomyResult.AlreadyOwned));
            var first = fleet.Get("creature.whale.1");
            Assert.That(first.IsPrimary, Is.False);
            Assert.That(first.ResolveLevel(economy), Is.EqualTo(1));
            Assert.That(fleet.TryUpgrade(economy, first.Id, 2, 5, 4_000), Is.EqualTo(EconomyResult.Success));
            Assert.That(fleet.TryUpgrade(economy, first.Id, 2, 5, 4_000), Is.EqualTo(EconomyResult.AlreadyOwned));
            Assert.That(economy.Balance, Is.Zero);
            Assert.That(economy.Level(whale), Is.EqualTo(1));

            fleet.Restore(new[] { new FleetCreatureSaveData { id = first.Id, speciesId = whale, number = 1, level = 2 } });
            Assert.That(fleet.Get(first.Id).ResolveLevel(economy), Is.EqualTo(2));
            Assert.That(fleet.NextNumber(whale), Is.EqualTo(2));
        }

        [TestCase(1, false, false, false, 4000, 5f)]
        [TestCase(2, false, false, false, 8000, 6f)]
        [TestCase(3, true, false, false, 14000, 7f)]
        // R01 cruise tuning for the 14 m and 23 m hulls.
        [TestCase(4, true, true, false, 24000, 10f)]
        [TestCase(5, true, true, true, 40000, 11f)]
        public void WhaleAbilitiesAndCapacityComeFromGrowthData(int level, bool multi, bool auto, bool ride, int litres, float speed)
        {
            var growth = LoadContent().FindGrowth(FleetCreature.WhaleSpeciesId);
            Assert.That(growth, Is.Not.Null, "Run Atlantis > Setup Whale.");
            Assert.That(growth.role, Is.EqualTo(CreatureRole.Hauler));
            var stats = growth.At(level);
            Assert.That((stats.multiPickup, stats.autoHaul, stats.rideable), Is.EqualTo((multi, auto, ride)));
            Assert.That((stats.companionCapacityLitres, stats.swimSpeed), Is.EqualTo((litres, speed)));
            Assert.That(stats.prefab, Is.Not.Null);
        }

        [Test]
        public void WhaleReservationsAreExclusiveAndRankingUsesFillThenDistance()
        {
            var reservations = new HaulReservations<string, string>();
            Assert.That(reservations.TryReserve("digger", "whale.1"), Is.True);
            Assert.That(reservations.TryReserve("digger", "whale.2"), Is.False);
            reservations.Release("digger", "whale.2");
            Assert.That(reservations.TryReserve("digger", "whale.2"), Is.False);
            reservations.Release("digger", "whale.1");
            Assert.That(reservations.TryReserve("digger", "whale.2"), Is.True);
            Assert.That(reservations.Cancel("digger", out var previous), Is.True);
            Assert.That(previous, Is.EqualTo("whale.2"));

            Assert.That(HaulReservations<string, string>.PreferTarget(true, 0.8f, 50f, 0.7f, 1f), Is.True);
            Assert.That(HaulReservations<string, string>.PreferTarget(true, 0.8f, 50f, 0.8f, 1f), Is.False);
            Assert.That(HaulReservations<string, string>.PreferTarget(false, 0.8f, 1f, 0.9f, 50f), Is.True);
        }

        [Test]
        public void WhaleTransferObeysStepAndCapacityAndDoesNotPay()
        {
            var digger = new SedimentStock(6_000);
            digger.Add("region.test", 5_500);
            var whale = new SedimentStock(4_000);
            var economy = new OperationEconomy();
            Assert.That(digger.TransferTo(whale, 1_200), Is.EqualTo(1_200));
            Assert.That(digger.TransferTo(whale, 4_000), Is.EqualTo(2_800));
            Assert.That(digger.TransferTo(whale, 4_000), Is.Zero);
            Assert.That(digger.Grams + whale.Grams, Is.EqualTo(5_500));
            Assert.That(whale.CaptureRegions().Single().grams, Is.EqualTo(4_000));
            Assert.That(economy.Balance, Is.Zero);
        }

        [Test]
        public void GrowthChimeIsAudibleAndStartsAndEndsNearSilence()
        {
            AudioClip clip = ProceduralAudio.CreatureGrowth;
            Assert.That(clip.length, Is.InRange(0.3f, 1.5f));
            var samples = new float[clip.samples * clip.channels];
            Assert.That(clip.GetData(samples, 0), Is.True);
            Assert.That(samples.Any(float.IsNaN), Is.False);
            Assert.That(samples.Max(sample => Mathf.Abs(sample)), Is.LessThanOrEqualTo(1f));
            Assert.That(Math.Sqrt(samples.Average(sample => (double)sample * sample)), Is.GreaterThan(0.02d));

            int edgeSamples = Mathf.CeilToInt(clip.frequency * 0.005f) * clip.channels;
            float startPeak = samples.Take(edgeSamples).Max(sample => Mathf.Abs(sample));
            float endPeak = samples.Skip(samples.Length - edgeSamples).Max(sample => Mathf.Abs(sample));
            Assert.That(startPeak, Is.LessThan(0.05f), "First 5 ms");
            Assert.That(endPeak, Is.LessThan(0.05f), "Last 5 ms");
        }

        [Test]
        public void GrowthRequiresOwnershipAndChargesEachLevelOnlyOnce()
        {
            GameContent content = LoadContent();
            var crab = content.FindGrowth(ExcavationToolKind.Shovel);
            var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
            var economy = new OperationEconomy();
            Assert.That(crab.IsOwned(economy), Is.True);
            Assert.That(snail.IsOwned(economy), Is.False);
            Assert.That(economy.Level(crab.id), Is.EqualTo(1));
            Assert.That(crab.TryPurchase(economy, 2), Is.EqualTo(EconomyResult.InsufficientFunds));
            Assert.That(snail.TryPurchase(economy, 2), Is.EqualTo(EconomyResult.MissingRequirement));
            Assert.That(economy.Balance, Is.Zero);

            const int funds = 50_000;
            Sell(economy, "test.sale", funds);
            Assert.That(crab.TryPurchase(economy, 3), Is.EqualTo(EconomyResult.RequiresPreviousLevel));
            int unlockPrice = snail.ownership.At(2).price;
            Assert.That(unlockPrice, Is.EqualTo(500));
            Assert.That(new[] { crab.At(2).price, crab.At(3).price }, Is.EqualTo(new[] { 2000, 3000 }));
            Assert.That(new[] { snail.At(2).price, snail.At(3).price }, Is.EqualTo(new[] { 1500, 2500 }));
            BuyEquipment(economy, snail.ownership, 2);
            Assert.That(snail.IsOwned(economy), Is.True);
            Assert.That(economy.Level(snail.id), Is.EqualTo(1));
            foreach (var track in new[] { crab, snail })
            {
                for (int level = 2; level <= track.MaxLevel; level++)
                {
                    long before = economy.Balance;
                    Assert.That(track.TryPurchase(economy, level), Is.EqualTo(EconomyResult.Success));
                    Assert.That(track.TryPurchase(economy, level), Is.EqualTo(EconomyResult.AlreadyOwned));
                    Assert.That(economy.Level(track.id), Is.EqualTo(level));
                    Assert.That(economy.Balance, Is.EqualTo(before - track.At(level).price));
                }
                Assert.That(track.TryPurchase(economy, 6), Is.EqualTo(EconomyResult.MaxLevel));
            }
            Assert.That(economy.Balance, Is.EqualTo(funds - unlockPrice - crab.At(2).price - crab.At(3).price -
                crab.At(4).price - crab.At(5).price - snail.At(2).price - snail.At(3).price -
                snail.At(4).price - snail.At(5).price));
        }

        [TestCase(ExcavationToolKind.Shovel, "Shovel")]
        [TestCase(ExcavationToolKind.Vacuum, "Vacuum")]
        public void RuntimeCopiesUseLevelMultipliersAndKeepToolIdentityAndLimits(ExcavationToolKind kind, string toolFile)
        {
            var growth = LoadContent().FindGrowth(kind);
            var original = AssetDatabase.LoadAssetAtPath<ExcavationToolDefinition>(Data + $"Excavation/Tool_{toolFile}.asset");
            var copyForGrowth = typeof(ExcavationToolDefinition).GetMethod("CopyForGrowth", InstanceMethod);
            bool snail = kind == ExcavationToolKind.Vacuum;
            var originalArcade = original.ArcadeBrush(0f, 0f);
            Assert.That(growth.MaxLevel, Is.EqualTo(5));
            Assert.That(growth.At(1).price, Is.Zero);
            Assert.That(new[] { growth.At(1).power, growth.At(1).width, growth.At(1).speed, growth.At(1).size },
                Is.All.EqualTo(1f));
            for (int level = 1; level <= 3; level++)
            {
                var stats = growth.At(level);
                var copy = (ExcavationToolDefinition)copyForGrowth.Invoke(original, new object[] { stats, growth });
                try
                {
                    Assert.That(copy, Is.Not.SameAs(original));
                    Assert.That(copy.Species, Is.SameAs(growth));
                    Assert.That((copy.id, copy.kind, copy.displayName), Is.EqualTo((original.id, original.kind, original.displayName)));
                    float tolerance = level == 1 ? 0f : 0.000001f;
                    Assert.That(copy.radius, Is.EqualTo(original.radius * stats.width).Within(tolerance));
                    Assert.That(copy.maxDepth, Is.EqualTo(original.maxDepth * stats.power).Within(tolerance));
                    Assert.That(copy.targetGrams, Is.EqualTo(Mathf.RoundToInt(original.targetGrams * (stats.power * (snail ? stats.speed : 1f)))));
                    Assert.That(copy.intervalSeconds, Is.EqualTo(original.intervalSeconds / (snail ? 1f : stats.speed)).Within(tolerance));
                    Assert.That(copy.ArcadeIntervalSeconds, Is.EqualTo(original.ArcadeIntervalSeconds / (snail ? 1f : stats.speed)).Within(tolerance));
                    Assert.That(copy.Reach(true), Is.EqualTo(original.Reach(true)));
                    Assert.That(copy.Reach(false), Is.EqualTo(original.Reach(false)));
                    DigBrush brush = copy.ArcadeBrush(0f, 0f);
                    Assert.That(brush.Radius, Is.EqualTo(originalArcade.Radius * stats.width).Within(tolerance));
                    Assert.That(brush.FalloffWidth, Is.EqualTo(originalArcade.FalloffWidth * stats.width).Within(tolerance));
                    Assert.That(brush.Depth, Is.EqualTo(originalArcade.Depth * stats.power * (snail ? stats.speed : 1f)).Within(tolerance));
                    Assert.That(brush.SurfaceLimitMm, Is.EqualTo(originalArcade.SurfaceLimitMm));
                    Assert.That(brush.CutsHardLayer, Is.False);
                }
                finally
                {
                    Object.DestroyImmediate(copy);
                }
            }
        }

        [TestCase(ExcavationToolKind.Shovel, EquipmentKind.Shovel)]
        [TestCase(ExcavationToolKind.Vacuum, EquipmentKind.Vacuum)]
        public void CreatureLevelsReferenceTheirSocketedPrefabsAndBakedIcons(ExcavationToolKind kind, EquipmentKind iconKind)
        {
            var growth = LoadContent().FindGrowth(kind);
            Assert.That(growth.MaxLevel, Is.EqualTo(5));
            for (int level = 1; level <= CreatureGrowthDefinition.RideLevel; level++)
            {
                var data = growth.At(level);
                string prefabPath = CreatureToolSetup.GrowthPrefabPath(kind, level);
                Assert.That(data.prefab, Is.Not.Null, $"Run Atlantis > Setup Creature Growth for {prefabPath}.");
                Assert.That(AssetDatabase.GetAssetPath(data.prefab), Is.EqualTo(prefabPath));
                Assert.That(data.prefab.TryGetComponent(out CreatureToolVisual visual), Is.True);
                Assert.That(visual.LeftGrip.name, Is.EqualTo("Grip_L"));
                Assert.That(visual.RightGrip.name, Is.EqualTo("Grip_R"));
                Assert.That(visual.EffectSocket.name, Is.EqualTo(kind == ExcavationToolKind.Shovel ? "Claw Socket" : "Mouth Socket"));
                string tip = kind == ExcavationToolKind.Shovel ? "ClawTip" : "MouthTip";
                Assert.That(visual.Rig.GetComponentsInChildren<Transform>(true).Any(bone => bone.name == tip), Is.True);

                string iconPath = EquipmentIconBaker.GrowthIconPath(iconKind, level);
                Assert.That(data.icon, Is.Not.Null, $"Run Atlantis > Bake Equipment Icons for {iconPath}.");
                Assert.That(AssetDatabase.GetAssetPath(data.icon), Is.EqualTo(iconPath));
                Assert.That(data.icon.width, Is.EqualTo(256));
                Assert.That(data.icon.height, Is.EqualTo(256));
                Assert.That(AssetDatabase.LoadAssetAtPath<Sprite>(iconPath), Is.Not.Null);

                if (level >= CreatureGrowthDefinition.CommandLevel)
                {
                    Assert.That(visual.SupportsCompanion, Is.True);
                    Assert.That(visual.Rig.applyRootMotion, Is.False);
                    Assert.That(visual.WalkClip.name, Is.EqualTo("Walk"));
                    Assert.That(visual.SwimClip.name, Is.EqualTo("Swim"));
                    string modelPath = AssetDatabase.GetAssetPath(visual.WalkClip);
                    Assert.That(modelPath, Does.EndWith($"_L{level}.fbx"));
                    Assert.That(AssetDatabase.GetAssetPath(visual.SwimClip), Is.EqualTo(modelPath));
                    var clips = ((ModelImporter)AssetImporter.GetAtPath(modelPath)).clipAnimations;
                    string[] loops = { "Idle", "Walk", "Swim", visual.IsSnail ? "SuckLoop" : "DigHold" };
                    Assert.That(clips.Where(clip => clip.loopTime).Select(clip => clip.name), Is.EquivalentTo(loops));
                    string[] actions = visual.IsSnail ? new[] { "SuckStart", "SuckStop", "Equip" } : new[] { "DigStrike", "Equip" };
                    Assert.That(actions.Except(clips.Where(clip => !clip.loopTime).Select(clip => clip.name)), Is.Empty);
                    var material = visual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
                    Assert.That(material.GetTexture("_BaseMap").name, Does.EndWith($"_L{level}_BaseColor"));
                    Assert.That(material.GetTexture("_BumpMap").name, Does.EndWith($"_L{level}_Normal"));
                    if (level == CreatureGrowthDefinition.RideLevel)
                        Assert.That(visual.Rig.GetComponentsInChildren<Transform>(true).Any(bone => bone.name == "Seat"), Is.True);
                }
            }
        }

        [Test]
        public void CoralGardensAuthoredIncomeBudgetCoversEveryGrowthAndShopLevel()
        {
            GameContent content = LoadContent();
            var settings = AssetDatabase.LoadAssetAtPath<BoatSedimentDefinition>(Data + "Excavation/Boat_Sediment.asset");
            Scene scene = SceneManager.GetSceneByPath(CoralGardens);
            bool opened = !scene.isLoaded;
            if (opened)
                scene = EditorSceneManager.OpenScene(CoralGardens, OpenSceneMode.Additive);
            try
            {
                var createState = typeof(ExcavationSite).GetMethod("CreateState", InstanceMethod);
                int deliveryDensity = settings.defaultRegion.profile.DensityKgPerM3;
                long totalGrams = 0;
                long shallowGrams = 0;
                foreach (var site in scene.GetRootGameObjects()
                    .SelectMany(root => root.GetComponentsInChildren<ExcavationSite>(true)))
                {
                    var state = (ExcavationState)createState.Invoke(site, null);
                    long grams = SedimentMass(state);
                    totalGrams += grams;
                    TestContext.WriteLine($"{site.RegionId}: {grams / deliveryDensity:N0} L of authored sand above hard ground.");
                    if (site.IsLargeDig)
                    {
                        // West outer third, first 10 cm only. This is accessible with the starter crab.
                        shallowGrams = SedimentMass(state, 100, state.Grid.CellsX / 3);
                    }
                }

                const long starterSampleLitres = 100_000;
                var crab = content.FindGrowth(ExcavationToolKind.Shovel);
                var snail = content.FindGrowth(ExcavationToolKind.Vacuum);
                long starterCost = crab.At(2).price + snail.ownership.At(2).price;
                long shallowLitres = shallowGrams / deliveryDensity;
                long starterIncome = starterSampleLitres * settings.pricePerLitre;
                TestContext.WriteLine($"Shallow sand: {shallowLitres:N0} L. Starter sample: {starterSampleLitres:N0} L, " +
                    $"income {starterIncome:N0}, tutorial purchases {starterCost:N0}, margin {starterIncome - starterCost:N0}.");
                Assert.That(shallowLitres, Is.GreaterThanOrEqualTo(starterSampleLitres));
                Assert.That(starterIncome, Is.GreaterThanOrEqualTo(starterCost));

                long litres = totalGrams / deliveryDensity;
                long income = litres * settings.pricePerLitre;
                Assert.That(content.creatureGrowth.Select(growth => growth.MaxLevel), Is.All.EqualTo(CreatureGrowthDefinition.RideLevel));
                SpendBudget(content, litres, income);
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        private static long SedimentMass(ExcavationState state, int depthLimit = int.MaxValue, int xLimit = int.MaxValue)
        {
            var grid = state.Grid;
            long corners = grid.CornerDropSum(0, 0, grid.CellsX, grid.CellsZ, index =>
            {
                int x = index % grid.SamplesX, z = index / grid.SamplesX;
                return x < xLimit ? Math.Min(depthLimit, grid.BaseMm(x, z) - grid.HardTopMm(x, z)) : 0;
            });
            return corners * grid.SpacingMm * grid.SpacingMm * state.DensityKgPerM3 / 6_000_000;
        }

        private static void SpendBudget(GameContent content, long litres, long income)
        {
            var diggers = content.creatureGrowth.Where(growth => growth.role == CreatureRole.Digger).ToArray();
            var upgrades = diggers.Select(growth => growth.ownership)
                .Where(ownership => ownership != null)
                .Append(content.FindUpgrade(UpgradeStat.SedimentCarry))
                .Distinct()
                .ToArray();
            var ship = content.ship;
            long cost = upgrades.Sum(upgrade => upgrade.levels.Skip(1).Sum(level => (long)level.price)) +
                diggers.Sum(growth => growth.levels.Skip(1).Sum(level => (long)level.price)) +
                ship.levels.Skip(1).Sum(level => (long)level.price);
            TestContext.WriteLine($"Finite v2 sand: {litres:N0} L, delivery income {income:N0}, shop cost {cost:N0}, " +
                $"margin {income - cost:N0}.");
            var economy = new OperationEconomy();
            Assert.That(economy.CreditIncome(income), Is.True);
            foreach (var upgrade in upgrades)
                for (int level = 2; level <= upgrade.MaxLevel; level++)
                    BuyEquipment(economy, upgrade, level);
            foreach (var growth in diggers)
                for (int level = 2; level <= growth.MaxLevel; level++)
                    Assert.That(growth.TryPurchase(economy, level), Is.EqualTo(EconomyResult.Success), $"{growth.id} {level}");
            for (int level = 2; level <= ship.MaxLevel; level++)
                Assert.That(ship.TryUpgrade(economy), Is.EqualTo(EconomyResult.Success), $"{ship.id} {level}");
            Assert.That(economy.Balance, Is.EqualTo(income - cost));
            Assert.That(economy.Balance, Is.Positive);
        }

        private static void BuyEquipment(OperationEconomy economy, EquipmentUpgradeDefinition upgrade, int level) =>
            Assert.That(economy.TryPurchase(upgrade.id, level, upgrade.MaxLevel, upgrade.At(level).price,
                upgrade.requiredUpgradeId, upgrade.requiredLevel), Is.EqualTo(EconomyResult.Success), $"{upgrade.id} {level}");

        private static void Sell(OperationEconomy economy, string id, int value)
        {
            Assert.That(economy.TryAddCargo(new CargoEntry(id, "test.cargo", value, false)), Is.True);
            Assert.That(economy.TrySell(id, out int earned), Is.EqualTo(EconomyResult.Success));
            Assert.That(earned, Is.EqualTo(value));
        }

        internal static GameContent LoadContent()
        {
            var content = AssetDatabase.LoadAssetAtPath<GameContent>(Data + "GameContent.asset");
            Assert.That(content.FindGrowth(ExcavationToolKind.Shovel), Is.Not.Null, "Run Atlantis > Setup Creature Growth.");
            Assert.That(content.FindGrowth(ExcavationToolKind.Vacuum), Is.Not.Null, "Run Atlantis > Setup Creature Growth.");
            return content;
        }
    }
}
