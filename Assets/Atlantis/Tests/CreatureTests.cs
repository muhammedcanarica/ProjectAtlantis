using Atlantis.Core;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public class CreatureTests
    {
        private const string SaddleId = "item.saddle";

        [Test]
        public void SonarAcceptsFirstScanAndReopensAtEightSeconds()
        {
            var sonar = new SonarScanner(8, 15);
            Assert.That(sonar.CooldownRemaining(20), Is.Zero);
            Assert.That(sonar.TryScan(20), Is.True);
            Assert.That(sonar.TryScan(20), Is.False);
            Assert.That(sonar.CooldownRemaining(23), Is.EqualTo(5));
            Assert.That(sonar.TryScan(27.999), Is.False);
            Assert.That(sonar.TryScan(28), Is.True);
            Assert.That(sonar.CooldownRemaining(28), Is.EqualTo(8));
        }

        [Test]
        public void RevealedSignalExpiresAtFifteenSecondsButRemainsDiscovered()
        {
            const string signalId = "signal.tablet_cave";
            var sonar = new SonarScanner(8, 15);
            Assert.That(sonar.IsVisible(signalId, 20), Is.False);
            Assert.That(sonar.WasRevealed(signalId), Is.False);
            Assert.That(sonar.VisibleRemaining(signalId, 20), Is.Zero);

            Assert.That(sonar.TryScan(20), Is.True);
            sonar.Reveal(signalId, 20);
            Assert.That(sonar.VisibleRemaining(signalId, 20), Is.EqualTo(15));
            Assert.That(sonar.VisibleRemaining(signalId, 24), Is.EqualTo(11));
            Assert.That(sonar.IsVisible(signalId, 34.999), Is.True);
            Assert.That(sonar.IsVisible(signalId, 35), Is.False);
            Assert.That(sonar.VisibleRemaining(signalId, 36), Is.Zero);
            Assert.That(sonar.WasRevealed(signalId), Is.True);
            Assert.That(sonar.WasRevealed("signal.outside"), Is.False);
        }

        [Test]
        public void RouteReorientsTwiceAtTwoSecondIntervalsAndAbortsOnThirdStall()
        {
            var route = new RouteProgress();
            Assert.That(route.Update(10f, 10), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(10f, 11.999), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(10f, 12), Is.EqualTo(RouteStatus.Reorient));
            Assert.That(route.Attempts, Is.EqualTo(1));
            Assert.That(route.Update(10f, 13.999), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(10f, 14), Is.EqualTo(RouteStatus.Reorient));
            Assert.That(route.Attempts, Is.EqualTo(2));
            Assert.That(route.Update(10f, 15.999), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(10f, 16), Is.EqualTo(RouteStatus.Abort));
            Assert.That(route.Attempts, Is.EqualTo(3));
            Assert.That(route.Update(8f, 17), Is.EqualTo(RouteStatus.Abort));

            route.Reset(18);
            Assert.That(route.Attempts, Is.Zero);
            Assert.That(route.Update(12f, 18), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(12f, 20), Is.EqualTo(RouteStatus.Reorient));
        }

        [Test]
        public void RouteProgressRestartsStallIntervalButKeepsFailedAttempts()
        {
            var route = new RouteProgress();
            route.Update(10f, 0);
            Assert.That(route.Update(10f, 2), Is.EqualTo(RouteStatus.Reorient));
            Assert.That(route.Update(9.75f, 3), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Attempts, Is.EqualTo(1));
            Assert.That(route.Update(9.75f, 4.999), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(9.75f, 5), Is.EqualTo(RouteStatus.Reorient));
            Assert.That(route.Update(9.5f, 6), Is.EqualTo(RouteStatus.Progressing));
            Assert.That(route.Update(9.5f, 8), Is.EqualTo(RouteStatus.Abort),
                "Small gains between stalls must not keep a blocked task alive.");
        }

        [TestCase(-0.01, false)]
        [TestCase(0.0, false)]
        [TestCase(0.79, false)]
        [TestCase(0.8, true)]
        [TestCase(1.0, true)]
        [TestCase(1.2, true)]
        [TestCase(1.21, false)]
        [TestCase(2.0, false)]
        [TestCase(2.75, false)]
        [TestCase(3.0, true)]
        [TestCase(5.0, true)]
        public void FeedingTimingHonorsInclusiveWindowAndWrapsEveryTwoSeconds(double elapsed, bool expected)
        {
            Assert.That(FeedingTiming.IsInWindow(elapsed, 2, 0.4, 0.6), Is.EqualTo(expected));
        }

        [TestCase(0.8, 0)]
        [TestCase(1.99, 0)]
        [TestCase(2.0, 1)]
        [TestCase(5.0, 2)]
        public void FeedingCycleChangesOnlyAtPeriodBoundary(double elapsed, int expected)
        {
            Assert.That(FeedingTiming.GetCycle(elapsed, 2), Is.EqualTo(expected));
        }

        [Test]
        public void ThreeValidStepsAdvanceProgressAndPermanentlyBond()
        {
            var session = new BondingSession();
            Assert.That(session.TryStart(0), Is.True);
            Assert.That(session.TryStart(0), Is.False);
            Assert.That(session.Progress, Is.Zero);
            for (int step = 1; step <= 3; step++)
            {
                session.Submit(step - 1, true, step);
                Assert.That(session.Progress, Is.EqualTo(step));
                Assert.That(session.State, Is.EqualTo(step < 3 ? BondingState.Active : BondingState.Succeeded));
            }

            session.Update(100);
            Assert.That(session.IsBonded, Is.True);
            Assert.That(session.TryStart(100), Is.False);
        }

        [Test]
        public void DuplicateTargetLeavesSessionUnchangedAndCanBeSubmittedInNextSession()
        {
            const int targetId = 7;
            var session = new BondingSession();
            Assert.That(session.TryStart(0), Is.True);
            Assert.That(session.Submit(targetId, true, 1), Is.True);

            Assert.That(session.Submit(targetId, true, 2), Is.False);
            Assert.That(session.State, Is.EqualTo(BondingState.Active));
            Assert.That(session.Progress, Is.EqualTo(1));
            Assert.That(session.Submit(targetId, false, 3), Is.False);
            Assert.That(session.State, Is.EqualTo(BondingState.Active));
            Assert.That(session.Progress, Is.EqualTo(1));

            session.Cancel();
            Assert.That(session.TryStart(4), Is.True);
            Assert.That(session.Progress, Is.Zero);
            Assert.That(session.Submit(targetId, true, 5), Is.True);
            Assert.That(session.State, Is.EqualTo(BondingState.Active));
            Assert.That(session.Progress, Is.EqualTo(1));
        }

        [Test]
        public void InvalidStepFailsAndRetryStartsWithZeroProgressAtTenSeconds()
        {
            var session = new BondingSession();
            Assert.That(session.TryStart(0), Is.True);
            session.Submit(0, true, 1);
            session.Submit(1, false, 2);

            Assert.That(session.State, Is.EqualTo(BondingState.Failed));
            Assert.That(session.IsBonded, Is.False);
            Assert.That(session.Progress, Is.EqualTo(1));
            Assert.That(session.CooldownRemaining(2), Is.EqualTo(10));
            Assert.That(session.TryStart(11.999), Is.False);
            Assert.That(session.TryStart(12), Is.True);
            Assert.That(session.Progress, Is.Zero);
        }

        [Test]
        public void TimeoutRejectsStepAtDeadlineAndAppliesCooldown()
        {
            var session = new BondingSession();
            Assert.That(session.TryStart(10), Is.True);
            session.Submit(0, true, 11);
            session.Submit(1, true, 12);
            session.Update(69.999);
            Assert.That(session.State, Is.EqualTo(BondingState.Active));
            session.Submit(2, true, 70);

            Assert.That(session.State, Is.EqualTo(BondingState.Failed));
            Assert.That(session.Progress, Is.EqualTo(2));
            Assert.That(session.CooldownRemaining(70), Is.EqualTo(10));
        }

        [Test]
        public void CancelAllowsImmediateRetry()
        {
            var session = new BondingSession();
            Assert.That(session.TryStart(0), Is.True);
            session.Submit(0, true, 1);
            session.Cancel();

            Assert.That(session.State, Is.EqualTo(BondingState.Cancelled));
            Assert.That(session.CooldownRemaining(1), Is.Zero);
            Assert.That(session.TryStart(1), Is.True);
            Assert.That(session.Progress, Is.Zero);
        }

        [TestCase(BondingState.Idle)]
        [TestCase(BondingState.Cancelled)]
        [TestCase(BondingState.Failed)]
        [TestCase(BondingState.Succeeded)]
        public void SubmitOutsideActiveSessionIsIgnored(BondingState inactiveState)
        {
            var session = new BondingSession(requiredSteps: 1);
            if (inactiveState != BondingState.Idle)
                session.TryStart(0);
            if (inactiveState == BondingState.Cancelled)
                session.Cancel();
            if (inactiveState == BondingState.Failed || inactiveState == BondingState.Succeeded)
                session.Submit(0, inactiveState == BondingState.Succeeded, 1);

            Assert.That(session.State, Is.EqualTo(inactiveState));
            int progress = session.Progress;
            session.Submit(1, true, 2);
            session.Submit(2, false, 2);

            Assert.That(session.State, Is.EqualTo(inactiveState));
            Assert.That(session.Progress, Is.EqualTo(progress));
        }

        [Test]
        public void BondRequiresAnOwnerAndKeepsTheFirstOwner()
        {
            var creature = new CreatureState("manta.test");
            creature.Bond(" ");
            Assert.That(creature.IsBonded, Is.False);

            creature.Bond("diver.one");
            creature.Bond("diver.two");
            Assert.That(creature.IsBonded, Is.True);
            Assert.That(creature.OwnerId, Is.EqualTo("diver.one"));
        }

        [Test]
        public void EquipRequiresBondAndOwnedSaddleAndLeavesInventoryUnchanged()
        {
            var creature = new CreatureState("manta.test");
            var inventory = new InventoryState(12);
            inventory.Equipment.Add("item.shark_sonar");
            inventory.Equipment.Add(SaddleId);
            Assert.That(creature.TryEquip(SaddleId, inventory.Equipment), Is.False, "Unbonded manta.");
            Assert.That(creature.Equipped, Is.Empty);

            creature.Bond("diver.one");
            inventory.Equipment.Remove(SaddleId);
            Assert.That(creature.TryEquip(SaddleId, inventory.Equipment), Is.False, "Saddle not owned.");
            Assert.That(creature.Equipped, Is.Empty);

            inventory.Equipment.Add(SaddleId);
            Assert.That(creature.TryEquip(SaddleId, inventory.Equipment), Is.True);
            Assert.That(creature.TryEquip(SaddleId, inventory.Equipment), Is.False, "Already equipped.");
            Assert.That(creature.Equipped, Is.EquivalentTo(new[] { SaddleId }));
            Assert.That(inventory.Equipment, Is.EquivalentTo(new[] { SaddleId, "item.shark_sonar" }));
        }
    }
}
