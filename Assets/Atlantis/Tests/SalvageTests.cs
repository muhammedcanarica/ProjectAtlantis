using System;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEditor;

namespace Atlantis.Tests.EditMode
{
    public sealed class SalvageTests
    {
        private const string Host = "player.host";
        private const string Client = "player.client";
        private SalvageAuthority authority;

        [SetUp]
        public void SetUp()
        {
            authority = new SalvageAuthority();
            authority.Register("coin", 0f, SalvageTransport.Inventory);
            authority.Register("chest", 30f, SalvageTransport.Carry);
            authority.Register("chest.2", 30f, SalvageTransport.Carry);
            authority.Register("heavy", 80f, SalvageTransport.CoopCarry);
            authority.Register("statue", 400f, SalvageTransport.Balloon);
        }

        [Test]
        public void ItemIsCollectedOnlyOnceAcrossPlayers()
        {
            Assert.That(authority.TryCollect(Host, "coin"), Is.EqualTo(SalvageResult.Success));
            Assert.That(authority.Get("coin").Status, Is.EqualTo(SalvageStatus.Collected));
            Assert.That(authority.TryCollect(Host, "coin"), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(authority.TryCollect(Client, "coin"), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(authority.TryGrab(Client, "coin", 40f), Is.EqualTo(SalvageResult.Unavailable));
        }

        [Test]
        public void InvalidRequestsAreRejectedWithoutSideEffects()
        {
            Assert.That(authority.TryCollect(Host, "missing"), Is.EqualTo(SalvageResult.UnknownObject));
            Assert.That(authority.TryCollect("", "coin"), Is.EqualTo(SalvageResult.InvalidPlayer));
            Assert.That(authority.TryCollect(Host, "chest"), Is.EqualTo(SalvageResult.WrongMethod));
            Assert.That(authority.TryGrab(Host, "statue", 1000f), Is.EqualTo(SalvageResult.WrongMethod));
            Assert.That(authority.TryGrab(Host, "chest", float.NaN), Is.EqualTo(SalvageResult.InvalidPlayer));
            Assert.That(authority.TryAttachBalloon(Host, "chest", 500f), Is.EqualTo(SalvageResult.WrongMethod));
            Assert.That(authority.Release(Host), Is.EqualTo(SalvageResult.NotHolding));
            Assert.That(authority.TryDeliver("chest"), Is.False, "An idle object cannot be delivered.");
            Assert.That(authority.Get("chest").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(authority.Get("coin").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.Throws<ArgumentException>(() => authority.Register("coin", 0f, SalvageTransport.Inventory));
        }

        [Test]
        public void CarriedObjectCanBeReleasedAndGrabbedAgain()
        {
            Assert.That(authority.TryGrab(Host, "chest", 40f), Is.EqualTo(SalvageResult.Success));
            Assert.That(authority.Get("chest").Status, Is.EqualTo(SalvageStatus.Carried));
            Assert.That(authority.HeldObject(Host), Is.EqualTo("chest"));
            Assert.That(authority.TryGrab(Client, "chest", 40f), Is.EqualTo(SalvageResult.Unavailable),
                "A single-carry object belongs to one diver at a time.");
            Assert.That(authority.TryGrab(Host, "chest.2", 40f), Is.EqualTo(SalvageResult.AlreadyHolding));

            Assert.That(authority.Release(Host), Is.EqualTo(SalvageResult.Success));
            Assert.That(authority.Get("chest").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(authority.TryGrab(Client, "chest", 40f), Is.EqualTo(SalvageResult.Success));
        }

        [Test]
        public void InsufficientCapacityBlocksSingleCarry()
        {
            Assert.That(authority.TryGrab(Host, "chest", 20f), Is.EqualTo(SalvageResult.InsufficientCapacity));
            Assert.That(authority.Get("chest").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(authority.HeldObject(Host), Is.Null);
        }

        [Test]
        public void CoopCapacitySumsAndRecomputesWhenAPlayerLeaves()
        {
            SalvageRecord heavy = authority.Get("heavy");
            Assert.That(authority.TryGrab(Host, "heavy", 40f), Is.EqualTo(SalvageResult.Success));
            Assert.That(heavy.Status, Is.EqualTo(SalvageStatus.Held), "One 40 kg diver only grips an 80 kg load.");
            Assert.That(authority.TryGrab(Client, "heavy", 40f), Is.EqualTo(SalvageResult.Success));
            Assert.That(heavy.Status, Is.EqualTo(SalvageStatus.Carried));
            Assert.That(heavy.CarryCapacityKg, Is.EqualTo(80f));

            authority.PlayerLeft(Client);
            Assert.That(heavy.Status, Is.EqualTo(SalvageStatus.Held));
            Assert.That(heavy.Carriers, Is.EquivalentTo(new[] { Host }));
            authority.PlayerLeft(Host);
            Assert.That(heavy.Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(heavy.Carriers, Is.Empty);
            Assert.That(authority.TryGrab(Client, "heavy", 80f), Is.EqualTo(SalvageResult.Success));
            Assert.That(heavy.Status, Is.EqualTo(SalvageStatus.Carried), "A strong enough diver lifts it alone.");
        }

        [Test]
        public void DeathReleasesEverythingTheDiverHeld()
        {
            authority.TryGrab(Host, "chest", 40f);
            authority.PlayerLeft(Host);
            Assert.That(authority.Get("chest").Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(authority.HeldObject(Host), Is.Null);
            Assert.That(authority.TryGrab(Client, "chest", 40f), Is.EqualTo(SalvageResult.Success));
        }

        [Test]
        public void BalloonLiftsOnlyWithEnoughCapacityAndSurfacedLoadIsTowedAndDeliveredOnce()
        {
            SalvageRecord statue = authority.Get("statue");
            Assert.That(authority.TryAttachBalloon(Host, "statue", 150f), Is.EqualTo(SalvageResult.InsufficientCapacity));
            Assert.That(statue.Status, Is.EqualTo(SalvageStatus.InWorld));
            Assert.That(authority.TryAttachBalloon(Host, "statue", 500f), Is.EqualTo(SalvageResult.Success));
            Assert.That(statue.Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(authority.TryAttachBalloon(Client, "statue", 500f), Is.EqualTo(SalvageResult.Unavailable));
            Assert.That(authority.MarkSurfaced("statue"), Is.True);
            Assert.That(authority.MarkSurfaced("statue"), Is.False);

            Assert.That(authority.TryGrab(Client, "statue", 40f), Is.EqualTo(SalvageResult.Success),
                "A floating load is towed by any diver.");
            Assert.That(statue.Status, Is.EqualTo(SalvageStatus.Carried));
            Assert.That(authority.TryDeliver("statue"), Is.True);
            Assert.That(statue.Status, Is.EqualTo(SalvageStatus.Delivered));
            Assert.That(authority.HeldObject(Client), Is.Null);
            Assert.That(authority.TryDeliver("statue"), Is.False, "Delivery happens only once.");
            Assert.That(authority.TryGrab(Host, "statue", 40f), Is.EqualTo(SalvageResult.Unavailable));
        }

        [Test]
        public void RestoredRecoveriesStayGone()
        {
            authority.TryGrab(Host, "chest", 40f);
            authority.MarkGone("chest", SalvageStatus.Delivered);
            authority.MarkGone("coin", SalvageStatus.Collected);
            Assert.That(authority.Get("chest").IsGone && authority.Get("coin").IsGone, Is.True);
            Assert.That(authority.HeldObject(Host), Is.Null);
            Assert.That(authority.TryCollect(Client, "coin"), Is.EqualTo(SalvageResult.Unavailable));
        }

        [Test]
        public void FloatingLoadsRestoreOnlyWithBalloonTransportAndEnoughCapacity()
        {
            Assert.That(authority.RestoreFloating("chest", 40f, surfaced: true), Is.False);
            Assert.That(authority.RestoreFloating("statue", 150f, surfaced: true), Is.False);
            Assert.That(authority.RestoreFloating("statue", float.PositiveInfinity, surfaced: true), Is.False);
            Assert.That(authority.RestoreFloating("missing", 500f, surfaced: true), Is.False);
            Assert.That(authority.RestoreFloating("statue", 500f, surfaced: false), Is.True);
            Assert.That(authority.Get("statue").Status, Is.EqualTo(SalvageStatus.Lifting));
            Assert.That(authority.RestoreFloating("statue", 500f, surfaced: true), Is.False, "Only a resting load is restored.");
            authority.Register("anchor", 80f, SalvageTransport.Balloon);
            Assert.That(authority.RestoreFloating("anchor", 150f, surfaced: true), Is.True);
            Assert.That(authority.TryGrab(Client, "anchor", 1f), Is.EqualTo(SalvageResult.Success), "A floating load is towed by anyone.");
        }

        [Test]
        public void OperationGoalsAreOrderFreeMilestones()
        {
            var goals = new OperationGoals();
            Assert.That(goals.Current, Is.EqualTo("swim"));
            Assert.That(goals.Mark("sell"), Is.True, "Goals can be reached out of order.");
            Assert.That(goals.Mark("sell"), Is.False);
            Assert.That(goals.Mark("not.a.goal"), Is.False);
            Assert.That(goals.Current, Is.EqualTo("swim"));
            Assert.That(goals.CompletedCount, Is.EqualTo(1));
            foreach (string step in OperationGoals.Steps)
                goals.Mark(step);
            Assert.That(goals.AllDone, Is.True);
            Assert.That(goals.Current, Is.Null);

            var restored = new OperationGoals();
            restored.Restore(new[] { "carry", "unknown", "carry" });
            Assert.That(restored.ToSaveData(), Is.EqualTo(new[] { "carry" }));
            restored.Restore(null);
            Assert.That(restored.CompletedCount, Is.Zero);
        }

        [Test]
        public void HeavierShareSlowsTheDiverWithinBounds()
        {
            Assert.That(SalvageCarrier.SpeedFactor(0f, 40f, 0.45f), Is.EqualTo(1f));
            Assert.That(SalvageCarrier.SpeedFactor(30f, 40f, 0.45f), Is.EqualTo(0.5875f).Within(1e-4f));
            Assert.That(SalvageCarrier.SpeedFactor(400f, 40f, 0.45f), Is.EqualTo(0.45f));
        }

        [TestCase("GoldCoin", 0.1f, 25, SalvageTransport.Inventory, SalvageWeightClass.Small)]
        [TestCase("ScrapMetal", 5f, 10, SalvageTransport.Inventory, SalvageWeightClass.Small)]
        [TestCase("TreasureChest", 30f, 120, SalvageTransport.Carry, SalvageWeightClass.Medium)]
        [TestCase("HeavyMetal", 80f, 220, SalvageTransport.CoopCarry | SalvageTransport.Balloon, SalvageWeightClass.Heavy)]
        [TestCase("ShipPart", 120f, 380, SalvageTransport.CoopCarry | SalvageTransport.Balloon, SalvageWeightClass.Heavy)]
        [TestCase("AncientStatue", 400f, 700, SalvageTransport.Balloon, SalvageWeightClass.Massive)]
        public void TestDefinitionsMatchTheBrief(string file, float weight, int value, SalvageTransport method,
            SalvageWeightClass weightClass)
        {
            var definition = AssetDatabase.LoadAssetAtPath<SalvageDefinition>(
                $"Assets/Atlantis/Content/Data/Salvage/Salvage_{file}.asset");
            Assert.That(definition, Is.Not.Null, "Rebuild Prototype_CoralGardens to create salvage data.");
            Assert.That(definition.weightKg, Is.EqualTo(weight));
            Assert.That(definition.baseValue, Is.EqualTo(value));
            Assert.That(definition.methods, Is.EqualTo(method));
            Assert.That(definition.weightClass, Is.EqualTo(weightClass));
            Assert.That(definition.id, Does.StartWith("salvage.def."));
            Assert.That(string.IsNullOrWhiteSpace(definition.displayName), Is.False);
            Assert.That(definition.isStoryItem, Is.False);
            if (method == SalvageTransport.Inventory)
                Assert.That(definition.inventoryItemId, Is.Not.Empty);
        }
    }
}
