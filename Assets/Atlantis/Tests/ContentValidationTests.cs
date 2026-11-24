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
