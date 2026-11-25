using System.Collections.Generic;
using System.Linq;
using Atlantis.Creatures;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;

namespace Atlantis.Tests.EditMode
{
    public class ContentValidationTests
    {
        private const string ContentPath = "Assets/Atlantis/Content/Data/GameContent.asset";

        private GameContent content;

        [SetUp]
        public void SetUp()
        {
            content = AssetDatabase.LoadAssetAtPath<GameContent>(ContentPath);
            Assert.That(content, Is.Not.Null, ContentPath);
            Assert.That(content.items, Is.Not.Empty);
            Assert.That(content.recipes, Is.Not.Empty);
        }

        [Test]
        public void MantaBondingAndMountEquipmentMatchDesign()
        {
            const string path = "Assets/Atlantis/Content/Data/Creature_Manta.asset";
            var manta = AssetDatabase.LoadAssetAtPath<CreatureDefinition>(path);
            Assert.That(manta, Is.Not.Null, path);
            Assert.That(manta.id, Is.EqualTo("creature.manta"));
            Assert.That(manta.wanderSpeed, Is.EqualTo(1.5f));
            Assert.That(manta.turnSpeedDegrees, Is.EqualTo(90f));
            Assert.That(manta.arriveDistance, Is.EqualTo(1.5f));
            Assert.That(manta.requiredEquipmentId, Is.Null.Or.Empty);
            Assert.That(manta.bondSteps, Is.EqualTo(3));
            Assert.That(manta.bondTimeout, Is.EqualTo(60f));
            Assert.That(manta.retryCooldown, Is.EqualTo(10f));
            Assert.That(manta.requiredMountItemId, Is.EqualTo("item.saddle"));
            AssertItemKind(manta.requiredMountItemId, ItemKind.Equipment, manta.id);
            Assert.That(content.FindItem(manta.requiredMountItemId).mountSpeed, Is.EqualTo(6f));

            foreach (string guid in AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets/Atlantis/Content/Data" }))
            {
                string itemPath = AssetDatabase.GUIDToAssetPath(guid);
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(itemPath);
                if (item.id != manta.requiredMountItemId)
                    Assert.That(item.mountSpeed, Is.Zero, itemPath);
            }
        }

        [Test]
        public void SharkBondingMovementAndSonarEquipmentMatchDesign()
        {
            const string path = "Assets/Atlantis/Content/Data/Creature_Shark.asset";
            var shark = AssetDatabase.LoadAssetAtPath<CreatureDefinition>(path);
            Assert.That(shark, Is.Not.Null, path);
            Assert.That(shark.id, Is.EqualTo("creature.shark"));
            Assert.That(shark.wanderSpeed, Is.EqualTo(2f));
            Assert.That(shark.turnSpeedDegrees, Is.EqualTo(120f));
            Assert.That(shark.arriveDistance, Is.EqualTo(1.5f));
            Assert.That(shark.swimSpeed, Is.EqualTo(5f));
            Assert.That(shark.followDistance, Is.EqualTo(4f));
            Assert.That(shark.bondSteps, Is.EqualTo(3));
            Assert.That(shark.bondTimeout, Is.EqualTo(60f));
            Assert.That(shark.retryCooldown, Is.EqualTo(10f));
            Assert.That(shark.feedingPeriod, Is.EqualTo(2f));
            Assert.That(shark.feedingWindowStart, Is.EqualTo(0.4f));
            Assert.That(shark.feedingWindowEnd, Is.EqualTo(0.6f));
            Assert.That(shark.requiredEquipmentId, Is.EqualTo("item.shark_sonar"));
            AssertItemKind(shark.requiredEquipmentId, ItemKind.Equipment, shark.id);
        }

        [Test]
        public void OnlySharkSonarItemHasSonarSettings()
        {
            const string sonarPath = "Assets/Atlantis/Content/Data/Item_SharkSonar.asset";
            var sonar = AssetDatabase.LoadAssetAtPath<ItemDefinition>(sonarPath);
            Assert.That(sonar, Is.Not.Null, sonarPath);
            Assert.That(content.FindItem("item.shark_sonar"), Is.SameAs(sonar));
            Assert.That(sonar.sonarRadius, Is.EqualTo(40f));
            Assert.That(sonar.sonarCooldown, Is.EqualTo(8f));
            Assert.That(sonar.signalDuration, Is.EqualTo(15f));

            foreach (string guid in AssetDatabase.FindAssets("t:ItemDefinition", new[] { "Assets/Atlantis/Content/Data" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var item = AssetDatabase.LoadAssetAtPath<ItemDefinition>(path);
                if (item == sonar)
                    continue;
                Assert.That(item.sonarRadius, Is.Zero, path);
                Assert.That(item.sonarCooldown, Is.Zero, path);
                Assert.That(item.signalDuration, Is.Zero, path);
            }
        }

        [Test]
        public void ItemAndRecipeIdsAreNonBlankAndUnique()
        {
            var ids = new HashSet<string>();
            foreach (ItemDefinition item in content.items)
            {
                Assert.That(item, Is.Not.Null);
                Assert.That(string.IsNullOrWhiteSpace(item.id), Is.False, item.name);
                Assert.That(ids.Add(item.id), Is.True, $"Duplicate content ID: {item.id}");
            }

            foreach (RecipeDefinition recipe in content.recipes)
            {
                Assert.That(recipe, Is.Not.Null);
                Assert.That(string.IsNullOrWhiteSpace(recipe.id), Is.False, recipe.name);
                Assert.That(ids.Add(recipe.id), Is.True, $"Duplicate content ID: {recipe.id}");
            }
        }

        [Test]
        public void JournalEntriesHaveUniqueIdsAndNonBlankTitlesAndText()
        {
            Assert.That(content.journalEntries, Is.Not.Empty);
            var ids = new HashSet<string>(content.items.Select(item => item.id).Concat(content.recipes.Select(recipe => recipe.id)));
            foreach (JournalEntry entry in content.journalEntries)
            {
                Assert.That(entry, Is.Not.Null);
                Assert.That(string.IsNullOrWhiteSpace(entry.id), Is.False);
                Assert.That(ids.Add(entry.id), Is.True, entry.id);
                Assert.That(string.IsNullOrWhiteSpace(entry.title), Is.False, entry.id);
                Assert.That(string.IsNullOrWhiteSpace(entry.text), Is.False, entry.id);
            }
        }

        [Test]
        public void RecipesReferenceDefinedOutputResourcesAndPlans()
        {
            foreach (RecipeDefinition recipe in content.recipes)
            {
                Assert.That(recipe, Is.Not.Null);
                Assert.That(recipe.output, Is.Not.Null, recipe.id);
                Assert.That(content.FindItem(recipe.output.id), Is.SameAs(recipe.output), recipe.id);
                Assert.That(recipe.costs, Is.Not.Empty, recipe.id);
                foreach (var cost in recipe.costs)
                {
                    Assert.That(cost.amount, Is.Positive, $"{recipe.id}: {cost.itemId}");
                    AssertItemKind(cost.itemId, ItemKind.Resource, recipe.id);
                }

                if (!string.IsNullOrEmpty(recipe.requiredPlanId))
                    AssertItemKind(recipe.requiredPlanId, ItemKind.Plan, recipe.id);
            }
        }

        [TestCase("saddle", ItemKind.Equipment, RecipeEffect.Equipment, "fiber", 3, 2)]
        [TestCase("shark_sonar", ItemKind.Equipment, RecipeEffect.Equipment, "crystal", 2, 2)]
        [TestCase("bag_expansion", ItemKind.Upgrade, RecipeEffect.BagCapacity, "fiber", 2, 4)]
        [TestCase("depth_module_1", ItemKind.Upgrade, RecipeEffect.DepthTier, "crystal", 4, 2)]
        public void InitialRecipesMatchDesign(string name, ItemKind outputKind, RecipeEffect effect,
            string secondaryResource, int scrapAmount, int secondaryAmount)
        {
            RecipeDefinition recipe = content.recipes.SingleOrDefault(candidate => candidate?.id == $"recipe.{name}");
            Assert.That(recipe, Is.Not.Null, name);
            Assert.That(recipe.output, Is.Not.Null, name);
            Assert.That(recipe.output.id, Is.EqualTo($"item.{name}"));
            Assert.That(recipe.output.kind, Is.EqualTo(outputKind));
            Assert.That(recipe.effect, Is.EqualTo(effect));
            Assert.That(recipe.costs.Select(cost => (cost.itemId, cost.amount)),
                Is.EquivalentTo(new[] { ("item.scrap", scrapAmount), ($"item.{secondaryResource}", secondaryAmount) }));

            if (effect == RecipeEffect.BagCapacity)
                Assert.That(recipe.bagCapacity, Is.EqualTo(20));

            if (effect == RecipeEffect.DepthTier)
            {
                Assert.That(recipe.requiredPlanId, Is.EqualTo("plan.depth_module_1"));
                Assert.That(recipe.oxygenCapacity, Is.EqualTo(180f));
                Assert.That(recipe.safeDepth, Is.EqualTo(80f));
            }
            else
            {
                Assert.That(recipe.requiredPlanId, Is.Null.Or.Empty);
            }
        }

        private void AssertItemKind(string itemId, ItemKind kind, string recipeId)
        {
            Assert.That(string.IsNullOrWhiteSpace(itemId), Is.False, recipeId);
            ItemDefinition item = content.FindItem(itemId);
            Assert.That(item, Is.Not.Null, $"{recipeId}: {itemId}");
            Assert.That(item.kind, Is.EqualTo(kind), $"{recipeId}: {itemId}");
        }
    }
}
