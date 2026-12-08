using System;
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
        private const string Data = "Assets/Atlantis/Content/Data/";
        private const string CoralGardens = "Assets/Atlantis/Scenes/Prototype_CoralGardens.unity";
        private const BindingFlags InstanceMethod = BindingFlags.Instance | BindingFlags.NonPublic;

        [Test]
        public void LevelFourIsAvailableInReleaseAndExtraAuthoredLevelsRequireDeveloperBuild()
        {
            var growth = ScriptableObject.CreateInstance<CreatureGrowthDefinition>();
            try
            {
                growth.levels = Enumerable.Range(1, 5).Select(_ => new CreatureGrowthLevel()).ToArray();
                Assert.That(growth.At(4), Is.SameAs(growth.levels[3]));
#if ATLANTIS_DEV
                Assert.That(growth.MaxLevel, Is.EqualTo(5));
#else
                Assert.That(growth.MaxLevel, Is.EqualTo(4));
                Assert.That(growth.At(5), Is.Null);
#endif
            }
            finally
            {
                Object.DestroyImmediate(growth);
            }
        }

        [TestCase(ExcavationToolKind.Shovel, 5000, 300)]
        [TestCase(ExcavationToolKind.Vacuum, 4000, 600)]
        public void OnlyMidSizeGrowthEnablesCompanionCommands(ExcavationToolKind kind, int price, int litres)
        {
            var growth = LoadContent().FindGrowth(kind);
            Assert.That(growth.levels.Take(3).Select(level => level.commandable), Is.All.EqualTo(false));
            var midSize = growth.At(4);
            Assert.That(midSize.commandable, Is.True);
            Assert.That(midSize.price, Is.EqualTo(price));
            Assert.That(midSize.CompanionCapacityGrams, Is.EqualTo(litres * 1000L));
            Assert.That(midSize.walkSpeed, Is.Positive);
            Assert.That(midSize.digInterval, Is.Positive);
        }

        [Test]
        public void CompanionCommandsCoverEveryStateAndBothPickupRanges()
        {
            var fromHeld = new CompanionState?[] { CompanionState.Following, CompanionState.MovingToTarget, null, null, null };
            var deployed = new CompanionState?[] { CompanionState.Following, CompanionState.MovingToTarget,
                CompanionState.Waiting, CompanionState.Returning, CompanionState.Held };
            foreach (CompanionState state in Enum.GetValues(typeof(CompanionState)))
            foreach (CompanionOrder order in Enum.GetValues(typeof(CompanionOrder)))
            foreach (bool inRange in new[] { true, false })
            {
                CompanionState? expected = (state == CompanionState.Held ? fromHeld : deployed)[(int)order];
                if (expected == CompanionState.Held && !inRange)
                    expected = CompanionState.Returning;
                bool accepted = CompanionOrders.TryResolve(state, order, inRange, out CompanionState next);
                Assert.That(accepted, Is.EqualTo(expected.HasValue), $"{state} / {order} / {inRange}");
                Assert.That(next, Is.EqualTo(expected ?? state));
            }

            Assert.That(CompanionCapacity.Current, Is.EqualTo(2));
            Assert.That(CompanionCapacity.CanDeploy(0) && CompanionCapacity.CanDeploy(1), Is.True);
            Assert.That(CompanionCapacity.CanDeploy(2), Is.False);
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

        [TestCase(160.6f, 65f, true)]
        [TestCase(160.6f, 69f, true)]
        [TestCase(154.3f, 65.3f, false)]
        public void WristLimitedSnailFunnelYieldsTheCameraAngleWhenItCannotFaceTheSand(
            float separation, float cameraCap, bool needsFallback)
        {
            var funnel = new GameObject("Funnel");
            try
            {
                var mouth = new GameObject("Mouth").transform;
                mouth.SetParent(funnel.transform, false);
                mouth.localPosition = new Vector3(0.01f, 0f, 0.12f);
                funnel.transform.rotation = Quaternion.AngleAxis(cameraCap, Vector3.up);
                Vector3 rim = mouth.position;
                Vector3 eye = rim + Vector3.forward * 0.54f;
                Vector3 target = rim + Quaternion.AngleAxis(separation, Vector3.up) * Vector3.forward * 2.5f;
                Assert.That(Vector3.Angle(mouth.forward, target - rim) >= 90f, Is.EqualTo(needsFallback));

                var aim = typeof(AtlanteanCharacter).GetMethod("KeepSnailOpenToSand", BindingFlags.Static | BindingFlags.NonPublic);
                Assert.That(aim.Invoke(null, new object[] { mouth, eye, target }), Is.EqualTo(needsFallback));
                Assert.That(Vector3.Distance(mouth.position, rim), Is.LessThan(0.0001f));
                Assert.That(Vector3.Angle(mouth.forward, target - rim), Is.LessThan(90f));
                float expectedCameraAngle = needsFallback ? separation - 88f : cameraCap;
                Assert.That(Vector3.Angle(mouth.forward, eye - rim), Is.EqualTo(expectedCameraAngle).Within(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(funnel);
            }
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

            const int funds = 25_000;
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
                Assert.That(track.TryPurchase(economy, 5), Is.EqualTo(EconomyResult.MaxLevel));
            }
            Assert.That(economy.Balance, Is.EqualTo(funds - unlockPrice - crab.At(2).price - crab.At(3).price -
                crab.At(4).price - snail.At(2).price - snail.At(3).price - snail.At(4).price));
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
            Assert.That(growth.MaxLevel, Is.EqualTo(4));
            Assert.That(growth.At(1).price, Is.Zero);
            Assert.That(new[] { growth.At(1).power, growth.At(1).width, growth.At(1).speed, growth.At(1).size },
                Is.All.EqualTo(1f));
            for (int level = 1; level <= 3; level++)
            {
                var stats = growth.At(level);
                var copy = (ExcavationToolDefinition)copyForGrowth.Invoke(original, new object[] { stats });
                try
                {
                    Assert.That(copy, Is.Not.SameAs(original));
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
            Assert.That(growth.MaxLevel, Is.EqualTo(4));
            for (int level = 1; level <= CreatureGrowthDefinition.CommandLevel; level++)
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

                if (level == CreatureGrowthDefinition.CommandLevel)
                {
                    Assert.That(visual.SupportsCompanion, Is.True);
                    Assert.That(visual.Rig.applyRootMotion, Is.False);
                    Assert.That(visual.WalkClip.name, Is.EqualTo("Walk"));
                    Assert.That(visual.SwimClip.name, Is.EqualTo("Swim"));
                    string modelPath = AssetDatabase.GetAssetPath(visual.WalkClip);
                    Assert.That(modelPath, Does.EndWith("_L4.fbx"));
                    Assert.That(AssetDatabase.GetAssetPath(visual.SwimClip), Is.EqualTo(modelPath));
                    var clips = ((ModelImporter)AssetImporter.GetAtPath(modelPath)).clipAnimations;
                    string[] loops = { "Idle", "Walk", "Swim", visual.IsSnail ? "SuckLoop" : "DigHold" };
                    Assert.That(clips.Where(clip => clip.loopTime).Select(clip => clip.name), Is.EquivalentTo(loops));
                    string[] actions = visual.IsSnail ? new[] { "SuckStart", "SuckStop", "Equip" } : new[] { "DigStrike", "Equip" };
                    Assert.That(actions.Except(clips.Where(clip => !clip.loopTime).Select(clip => clip.name)), Is.Empty);
                    var material = visual.GetComponentInChildren<SkinnedMeshRenderer>().sharedMaterial;
                    Assert.That(material.GetTexture("_BaseMap").name, Does.EndWith("_L4_BaseColor"));
                    Assert.That(material.GetTexture("_BumpMap").name, Does.EndWith("_L4_Normal"));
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
                var roots = scene.GetRootGameObjects();
                var createState = typeof(ExcavationSite).GetMethod("CreateState", InstanceMethod);
                long minerals = 0;
                long shallowIncome = 0;
                foreach (var site in roots.SelectMany(root => root.GetComponentsInChildren<ExcavationSite>(true)))
                {
                    var grid = ((ExcavationState)createState.Invoke(site, null)).Grid;
                    var distribution = settings.otherRegions.FirstOrDefault(region => region.regionId == site.RegionId)
                        ?? settings.defaultRegion;
                    long value = MineralValue(distribution, SedimentMass(grid, distribution));
                    minerals += value;
                    TestContext.WriteLine($"{site.RegionId}: {value} minimum mineral value at the authored floor.");
                    if (!site.IsLargeDig)
                        continue;

                    // West outer quarter, first 10 cm only. This avoids the central buried loads and needs only the starter crab.
                    long available = SedimentMass(grid, distribution, 100, grid.CellsX / 4);
                    const long sampleLitres = 52_000;
                    long sampleMass = sampleLitres * distribution.profile.DensityKgPerM3;
                    Assert.That(available, Is.GreaterThanOrEqualTo(sampleMass));
                    shallowIncome = MineralValue(distribution, sampleMass);
                }

                var fixedLoot = roots.SelectMany(root => root.GetComponentsInChildren<SalvageObject>(true))
                    .Where(item => item.Definition != null && !item.Definition.isStoryItem).ToArray();
                Assert.That(fixedLoot.Select(item => item.SalvageId), Is.Unique);
                long salvage = fixedLoot.Sum(item => (long)item.Definition.baseValue);

                var reserves = content.recipes.SelectMany(recipe => recipe.costs).ToLookup(cost => cost.itemId);
                long resources = 0;
                foreach (var nodes in roots.SelectMany(root => root.GetComponentsInChildren<ResourceNode>(true))
                    .GroupBy(node => node.ItemId))
                {
                    int price = content.FindSalvageForItem(nodes.Key)?.baseValue ?? content.FindItem(nodes.Key).salePrice;
                    int surplus = Math.Max(0, nodes.Sum(node => node.Stock) - reserves[nodes.Key].Sum(cost => cost.amount));
                    resources += (long)price * surplus;
                }

                TestContext.WriteLine($"Finite income: minerals {minerals}, fixed salvage {salvage}, resource surplus {resources}.");
                // The shallow budget is accessible before any purchase and excludes fixed loot and all respawns.
                // Spending any subset of the budget cannot block a remaining prerequisite or growth payment.
                TestContext.WriteLine($"Finite total margin: {SpendBudget(content, minerals + salvage + resources)}.");
                TestContext.WriteLine($"Shallow starter budget margin: {SpendBudget(content, shallowIncome)}.");
            }
            finally
            {
                if (opened)
                    EditorSceneManager.CloseScene(scene, removeScene: true);
            }
        }

        private static long SedimentMass(ExcavationGrid grid, SedimentRegionDefinition distribution,
            int depthLimit = int.MaxValue, int xLimit = int.MaxValue)
        {
            long corners = grid.CornerDropSum(0, 0, grid.CellsX, grid.CellsZ, index =>
            {
                int x = index % grid.SamplesX, z = index / grid.SamplesX;
                return x < xLimit ? Math.Min(depthLimit, grid.BaseMm(x, z) - grid.HardTopMm(x, z)) : 0;
            });
            return corners * grid.SpacingMm * grid.SpacingMm * distribution.profile.DensityKgPerM3 / 6_000_000;
        }

        private static long MineralValue(SedimentRegionDefinition distribution, long grams) =>
            distribution.yields.Sum(yield => grams * (1000 - distribution.wastePermille) * yield.unitsPerKiloLitre /
                (distribution.profile.DensityKgPerM3 * 1_000_000L) * yield.mineral.price);

        private static long SpendBudget(GameContent content, long income)
        {
            var economy = new OperationEconomy();
            Sell(economy, "test.budget", checked((int)income));
            foreach (var upgrade in content.upgrades.Where(upgrade => upgrade.stat != UpgradeStat.DigPower))
                for (int level = 2; level <= upgrade.MaxLevel; level++)
                    BuyEquipment(economy, upgrade, level);
            foreach (var growth in content.creatureGrowth)
                for (int level = 2; level <= growth.MaxLevel; level++)
                    Assert.That(growth.TryPurchase(economy, level), Is.EqualTo(EconomyResult.Success), $"{growth.id} {level}");
            Assert.That(economy.Balance, Is.Positive);
            return economy.Balance;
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
