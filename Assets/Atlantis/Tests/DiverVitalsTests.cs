using System;
using Atlantis.Core;
using NUnit.Framework;

namespace Atlantis.Tests.EditMode
{
    public class DiverVitalsTests
    {
        private DiverVitals vitals;

        private bool previousLegacySystems;

        [TearDown]
        public void RestoreGameplayRules() => GameplayRules.LegacySystems = previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            vitals = new DiverVitals(new VitalsSettings());
        }

        [Test]
        public void NormalOxygenRunsOutAt120SecondsWithTenthsOfASecondTicks()
        {
            for (int i = 0; i < 1190; i++)
                Tick(0.1f);
            Assert.That(vitals.Oxygen, Is.Positive, "After 119 seconds.");

            for (int i = 0; i < 10; i++)
                Tick(0.1f);
            Assert.That(vitals.Oxygen, Is.EqualTo(0f).Within(0.01f), "After 120 seconds.");
        }

        [Test]
        public void SprintOxygenRunsOutAt80Seconds()
        {
            for (int i = 0; i < 790; i++)
                Tick(0.1f, sprinting: true);
            Assert.That(vitals.Oxygen, Is.Positive, "After 79 seconds.");

            for (int i = 0; i < 10; i++)
                Tick(0.1f, sprinting: true);
            Assert.That(vitals.Oxygen, Is.Zero, "After 80 seconds.");
        }

        [Test]
        public void RefillRestoresBothVitalsAt20PerSecondAndCapsThem()
        {
            Tick(123f);
            Assert.That(vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Health, Is.EqualTo(70f));

            Tick(1f, sprinting: true, refilling: true);
            Assert.That(vitals.Oxygen, Is.EqualTo(20f), "Refill suspends oxygen consumption.");
            Assert.That(vitals.Health, Is.EqualTo(90f));

            Tick(10f, sprinting: true, refilling: true);
            Assert.That(vitals.Oxygen, Is.EqualTo(120f));
            Assert.That(vitals.Health, Is.EqualTo(100f));
        }

        [Test]
        public void LowOxygenEventsFireOnlyWhenCrossingTheQuarterCapacityThreshold()
        {
            Assert.That(Tick(89f), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.Oxygen, Is.EqualTo(31f));
            Assert.That(vitals.IsLowOxygen, Is.False);

            Assert.That(Tick(1f), Is.EqualTo(VitalsEvents.LowOxygenEntered));
            Assert.That(vitals.Oxygen, Is.EqualTo(30f));
            Assert.That(vitals.IsLowOxygen, Is.True);
            Assert.That(Tick(1f), Is.EqualTo(VitalsEvents.None));

            Assert.That(Tick(0.05f, refilling: true), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.Oxygen, Is.EqualTo(30f));
            Assert.That(vitals.IsLowOxygen, Is.True);
            Assert.That(Tick(0.05f, refilling: true), Is.EqualTo(VitalsEvents.LowOxygenCleared));
            Assert.That(vitals.IsLowOxygen, Is.False);
            Assert.That(Tick(0.05f, refilling: true), Is.EqualTo(VitalsEvents.None));
        }

        [Test]
        public void SuffocationOnlyDamagesForTheTimeSpentWithoutOxygen()
        {
            Tick(119.5f);
            Assert.That(vitals.Health, Is.EqualTo(100f));

            Tick(1f);
            Assert.That(vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Health, Is.EqualTo(95f), "Only half of this tick lacked oxygen.");

            Tick(1f);
            Assert.That(vitals.Health, Is.EqualTo(85f));
        }

        [Test]
        public void PressureGraceRestartsAfterReturningToTheSafeDepth()
        {
            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.PressureWarningStarted));
            Assert.That(Tick(4f, depth: 31f), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.PressureSeconds, Is.EqualTo(5f));
            Assert.That(vitals.Health, Is.EqualTo(100f));
            Assert.That(vitals.IsTakingPressureDamage, Is.False);

            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.PressureDamageStarted));
            Assert.That(vitals.IsTakingPressureDamage, Is.True);
            Assert.That(vitals.Health, Is.EqualTo(95f));
            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.Health, Is.EqualTo(90f));

            Assert.That(Tick(1f, depth: 30f), Is.EqualTo(VitalsEvents.PressureCleared));
            Assert.That(vitals.PressureSeconds, Is.Zero);
            Assert.That(vitals.IsOverSafeDepth, Is.False);
            Assert.That(vitals.IsTakingPressureDamage, Is.False);
            Assert.That(vitals.Health, Is.EqualTo(90f));
            Assert.That(Tick(1f, depth: 30f), Is.EqualTo(VitalsEvents.None));

            Assert.That(Tick(5f, depth: 31f), Is.EqualTo(VitalsEvents.PressureWarningStarted));
            Assert.That(vitals.Health, Is.EqualTo(90f), "A new descent gets the full grace period.");
            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.PressureDamageStarted));
            Assert.That(vitals.Health, Is.EqualTo(85f));
        }

        [Test]
        public void PressureImmunityTracksGraceWithoutFlaggingDamage()
        {
            float beyondGrace = vitals.Settings.pressureGraceSeconds + 1f;
            float depth = vitals.SafeDepth + 1f;
            float startHealth = vitals.Health;
            Assert.That(vitals.Tick(new VitalsInput { DeltaTime = beyondGrace, Depth = depth, IgnorePressureDamage = true }),
                Is.EqualTo(VitalsEvents.PressureWarningStarted));
            Assert.That(vitals.IsOverSafeDepth, Is.True);
            Assert.That(vitals.PressureSeconds, Is.EqualTo(beyondGrace));
            Assert.That(vitals.IsTakingPressureDamage, Is.False);
            Assert.That(vitals.Health, Is.EqualTo(startHealth));

            Assert.That(Tick(1f, depth: depth), Is.EqualTo(VitalsEvents.PressureDamageStarted));
            Assert.That(vitals.IsTakingPressureDamage, Is.True);
            float damagedHealth = vitals.Health;
            Assert.That(damagedHealth, Is.LessThan(startHealth));
            Assert.That(vitals.Tick(new VitalsInput { DeltaTime = 1f, Depth = depth, IgnorePressureDamage = true }),
                Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.IsTakingPressureDamage, Is.False);
            Assert.That(vitals.Health, Is.EqualTo(damagedHealth));
            Assert.That(Tick(1f, depth: vitals.SafeDepth), Is.EqualTo(VitalsEvents.PressureCleared));
            Assert.That(vitals.PressureSeconds, Is.Zero);
        }

        [Test]
        public void PressureAndSuffocationDamageStack()
        {
            Tick(115f);
            Tick(5f, depth: 31f);
            Assert.That(vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Health, Is.EqualTo(100f));

            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.PressureDamageStarted));
            Assert.That(vitals.Health, Is.EqualTo(85f));
        }

        [Test]
        public void DeathClampsVitalsAndStopsTicksUntilRestored()
        {
            Tick(120f);
            Assert.That(Tick(30f, depth: 31f),
                Is.EqualTo(VitalsEvents.PressureWarningStarted | VitalsEvents.PressureDamageStarted | VitalsEvents.Died));
            Assert.That(vitals.IsDead, Is.True);
            Assert.That(vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Health, Is.Zero);
            float pressureSecondsAtDeath = vitals.PressureSeconds;

            Assert.That(Tick(1f, refilling: true), Is.EqualTo(VitalsEvents.None));
            Assert.That(Tick(1f, depth: 31f), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.Oxygen, Is.Zero);
            Assert.That(vitals.Health, Is.Zero);
            Assert.That(vitals.PressureSeconds, Is.EqualTo(pressureSecondsAtDeath));
            Assert.That(vitals.IsDead, Is.True);
            Assert.That(vitals.IsLowOxygen, Is.True);

            vitals.RestoreFull();

            Assert.That(vitals.Oxygen, Is.EqualTo(120f));
            Assert.That(vitals.Health, Is.EqualTo(100f));
            Assert.That(vitals.PressureSeconds, Is.Zero);
            Assert.That(vitals.IsDead, Is.False);
            Assert.That(vitals.IsLowOxygen, Is.False);
        }

        [TestCase(0f)]
        [TestCase(-1f)]
        public void NonPositiveTimeDoesNotChangeStateOrEmitEvents(float deltaTime)
        {
            Tick(95f);
            Tick(2f, depth: 31f);
            float oxygen = vitals.Oxygen;
            float health = vitals.Health;
            float pressureSeconds = vitals.PressureSeconds;
            Assert.That(vitals.IsDead, Is.False);
            Assert.That(vitals.IsLowOxygen, Is.True);
            Assert.That(pressureSeconds, Is.Positive);

            Assert.That(Tick(deltaTime, refilling: true), Is.EqualTo(VitalsEvents.None));
            Assert.That(vitals.Oxygen, Is.EqualTo(oxygen));
            Assert.That(vitals.Health, Is.EqualTo(health));
            Assert.That(vitals.PressureSeconds, Is.EqualTo(pressureSeconds));
            Assert.That(vitals.IsLowOxygen, Is.True);
            Assert.That(vitals.IsDead, Is.False);
        }

        [Test]
        public void NullSettingsAreRejected()
        {
            Assert.That(() => new DiverVitals(null), Throws.ArgumentNullException.With.Property("ParamName").EqualTo("settings"));
        }

        private VitalsEvents Tick(float duration, bool sprinting = false, bool refilling = false, float depth = 10f)
        {
            return vitals.Tick(new VitalsInput
            {
                DeltaTime = duration,
                Sprinting = sprinting,
                Refilling = refilling,
                Depth = depth
            });
        }
    }
}
