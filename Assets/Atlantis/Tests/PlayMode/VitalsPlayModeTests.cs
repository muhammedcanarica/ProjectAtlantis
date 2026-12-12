using System.Collections;
using System.Reflection;
using Atlantis.Core;
using Atlantis.Player;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public class VitalsPlayModeTests
    {
        private const float SafeY = -10f;
        private const float DeepY = -35f;
        private const float PositionTolerance = 0.001f;
        private const float SuffocationSetupSeconds = 129.9f;
        private const float PressureSetupSeconds = 24.8f;
        private const float DeathWaitSeconds = 0.3f;

        private GameObject arena;
        private VitalsProfile profile;
        private CharacterController controller;
        private PlayerSwimController swim;
        private PlayerVitals playerVitals;
        private DiverVitals Vitals => playerVitals.Vitals;

        private bool previousLegacySystems;

        [SetUp]
        public void SetUp()
        {
            previousLegacySystems = GameplayRules.LegacySystems;
            GameplayRules.LegacySystems = true;
            Assert.That(Time.timeScale, Is.EqualTo(1f), "The vitals tests require normal game time.");

            arena = new GameObject("Vitals test arena");
            arena.transform.position = new Vector3(1000f, 0f, 1000f);
            var player = new GameObject("Test diver");
            player.SetActive(false);
            player.transform.SetParent(arena.transform, false);
            player.transform.localPosition = Vector3.up * SafeY;

            controller = player.AddComponent<CharacterController>();
            swim = player.AddComponent<PlayerSwimController>();
            var look = player.AddComponent<FirstPersonLook>();
            var cameraPivot = new GameObject("Camera pivot").transform;
            cameraPivot.SetParent(player.transform, false);
            SetSerializedField(look, "cameraPivot", cameraPivot);

            playerVitals = player.AddComponent<PlayerVitals>();
            profile = ScriptableObject.CreateInstance<VitalsProfile>();
            SetSerializedField(playerVitals, "profile", profile);
            player.SetActive(true);
        }

        [UnityTearDown]
        public IEnumerator TearDown()
        {
            GameplayRules.LegacySystems = previousLegacySystems;
            if (arena != null)
                Object.Destroy(arena);
            if (profile != null)
                Object.Destroy(profile);
            yield return null;
        }

        [UnityTest]
        public IEnumerator V2KeepsOxygenAndHealthWithoutDyingAtDepth()
        {
            GameplayRules.LegacySystems = false;
            MovePlayerTo(arena.transform.position + Vector3.up * DeepY);
            int deaths = 0;
            playerVitals.Died += () => deaths++;

            Vitals.Tick(new VitalsInput { DeltaTime = PressureSetupSeconds, Depth = -DeepY });
            float oxygen = Vitals.Oxygen;
            float health = Vitals.Health;
            float pressureSeconds = Vitals.PressureSeconds;
            Assert.That(oxygen, Is.Positive);
            Assert.That(health, Is.EqualTo(1f).Within(0.01f));

            yield return new WaitForSeconds(DeathWaitSeconds);
            Assert.That(playerVitals.Depth, Is.EqualTo(-DeepY).Within(PositionTolerance));
            Assert.That(Vitals.Oxygen, Is.EqualTo(oxygen));
            Assert.That(Vitals.Health, Is.EqualTo(health));
            Assert.That(Vitals.PressureSeconds, Is.EqualTo(pressureSeconds));
            Assert.That(Vitals.IsDead, Is.False);
            Assert.That(deaths, Is.Zero);
        }

        [UnityTest]
        public IEnumerator DepthFollowsWorldYAndStartsPressureWarningBelowSafeDepth()
        {
            int warnings = 0;
            playerVitals.VitalsChanged += events =>
            {
                if ((events & VitalsEvents.PressureWarningStarted) != 0)
                    warnings++;
            };

            MovePlayerTo(arena.transform.position + Vector3.up * DeepY);
            yield return null;

            Assert.That(playerVitals.Depth, Is.EqualTo(35f).Within(PositionTolerance));
            Assert.That(warnings, Is.EqualTo(1));
            Assert.That(Vitals.IsOverSafeDepth, Is.True);
            Assert.That(Vitals.IsTakingPressureDamage, Is.False);

            MovePlayerTo(arena.transform.position + Vector3.up * SafeY);
            yield return null;

            Assert.That(playerVitals.Depth, Is.EqualTo(10f).Within(PositionTolerance));
            Assert.That(Vitals.PressureSeconds, Is.Zero);
            Assert.That(warnings, Is.EqualTo(1));

            MovePlayerTo(arena.transform.position + Vector3.up);
            yield return null;

            Assert.That(playerVitals.Depth, Is.Zero);
        }

        [UnityTest]
        public IEnumerator SprintInputConsumesExtraOxygenOnlyWithMovementInput()
        {
            swim.SprintInput = true;
            yield return null;
            Assert.That(swim.IsSprinting, Is.False);
            yield return AssertOxygenChangeAfterGameTime(2f, -2f, 0.15f);

            swim.MoveInput = Vector2.up;
            yield return null;
            Assert.That(swim.IsSprinting, Is.True);
            Assert.That(swim.Velocity.sqrMagnitude, Is.Positive);
            yield return AssertOxygenChangeAfterGameTime(2f, -3f, 0.15f);
        }

        [UnityTest]
        public IEnumerator RefillTriggerSetsCheckpointAndOverlappingZonesDoNotStack()
        {
            Vitals.Tick(new VitalsInput { DeltaTime = 80f });
            Vector3 stationPosition = arena.transform.position + new Vector3(8f, SafeY, 0f);
            RefillZone station = CreateRefillZone(stationPosition);
            Assert.That(playerVitals.CheckpointPosition, Is.Not.EqualTo(station.RespawnPoint.position));

            MovePlayerTo(stationPosition);
            yield return null;
            Assert.That(playerVitals.IsRefilling, Is.True);
            Assert.That(playerVitals.CheckpointPosition, Is.EqualTo(station.RespawnPoint.position));
            yield return AssertOxygenChangeAfterGameTime(0.5f, 10f, 0.15f);

            CreateRefillZone(stationPosition + Vector3.forward * 0.5f);
            yield return null;
            Assert.That(playerVitals.IsRefilling, Is.True);
            yield return AssertOxygenChangeAfterGameTime(0.5f, 10f, 0.15f);

            MovePlayerTo(arena.transform.position + Vector3.up * SafeY);
            yield return null;
            Assert.That(playerVitals.IsRefilling, Is.False);
        }

        [UnityTest]
        public IEnumerator RefillZoneWithUnsafeRespawnPointKeepsExistingCheckpoint()
        {
            Vector3 checkpoint = playerVitals.CheckpointPosition;
            Vector3 stationPosition = arena.transform.position + new Vector3(8f, SafeY, 0f);
            RefillZone station = CreateRefillZone(stationPosition);
            station.RespawnPoint.position += Vector3.up * (DeepY - SafeY);

            MovePlayerTo(stationPosition);
            yield return null;

            Assert.That(playerVitals.IsRefilling, Is.True);
            Assert.That(playerVitals.CheckpointPosition, Is.EqualTo(checkpoint));
        }

        [UnityTest]
        public IEnumerator OverlappingRefillZonesChooseNearestThenKeepExistingCheckpoint()
        {
            Vector3 stationPosition = arena.transform.position + new Vector3(8f, SafeY, 0f);
            RefillZone first = CreateRefillZone(stationPosition);
            RefillZone second = CreateRefillZone(stationPosition + Vector3.forward * 2f);

            MovePlayerTo(stationPosition + Vector3.forward * 1.75f);
            yield return null;

            Assert.That(playerVitals.IsRefilling, Is.True);
            Assert.That(playerVitals.CheckpointPosition, Is.EqualTo(second.RespawnPoint.position),
                "With no current checkpoint in the overlap, choose the nearer respawn point.");

            MovePlayerTo(stationPosition + Vector3.forward * 0.25f);
            yield return null;

            Assert.That(playerVitals.CheckpointPosition, Is.EqualTo(second.RespawnPoint.position),
                $"Keep the existing checkpoint even when {first.RespawnPoint.position} is nearer.");
        }

        [UnityTest]
        public IEnumerator DeathKeepsPreviouslyDisabledSwimDisabled()
        {
            Vector3 checkpoint = playerVitals.CheckpointPosition;
            MovePlayerTo(checkpoint + Vector3.forward * 5f);
            swim.enabled = false;
            int respawns = 0;
            playerVitals.Respawned += () => respawns++;

            Vitals.RestoreFull();
            Vitals.Tick(new VitalsInput { DeltaTime = SuffocationSetupSeconds, Depth = -SafeY });
            Assert.That(Vitals.Health, Is.EqualTo(1f).Within(0.01f));
            Assert.That(Vitals.IsDead, Is.False);
            yield return new WaitForSeconds(DeathWaitSeconds);

            Assert.That(respawns, Is.EqualTo(1));
            Assert.That(swim.enabled, Is.False);
            AssertAtRestAtCheckpoint(checkpoint, "Respawn with swim disabled.");
        }

        [UnityTest]
        public IEnumerator P07SuffocationReturnsToCheckpointThreeTimes()
        {
            yield return AssertSafeReturns(pressure: false);
        }

        [UnityTest]
        public IEnumerator P07PressureReturnsToCheckpointThreeTimes()
        {
            yield return AssertSafeReturns(pressure: true);
        }

        [UnityTest]
        [Category("Acceptance")]
        public IEnumerator P01NormalSwimmingDepletesOxygenIn120SecondsOfGameTime()
        {
            Assert.That(Time.timeScale, Is.EqualTo(1f));
            swim.MoveInput = Vector2.up;
            Vitals.RestoreFull();
            double startTime = Time.timeAsDouble;
            double realtimeDeadline = Time.realtimeSinceStartupAsDouble + 180d;
            do
            {
                yield return null;
                Assert.That(Time.timeScale, Is.EqualTo(1f));
                Assert.That(Time.realtimeSinceStartupAsDouble, Is.LessThan(realtimeDeadline), "Game time stalled.");
                Assert.That(playerVitals.Depth, Is.EqualTo(10f).Within(PositionTolerance));
                Assert.That(playerVitals.IsRefilling, Is.False);
                Assert.That(swim.IsSprinting, Is.False);
            }
            while (Vitals.Oxygen > 0f && Time.timeAsDouble - startTime < 122d);

            Assert.That(Vitals.Oxygen, Is.Zero, "Oxygen must run out by the 122-second deadline.");
            Assert.That(Time.timeAsDouble - startTime, Is.EqualTo(120d).Within(2d));
        }

        private IEnumerator AssertSafeReturns(bool pressure)
        {
            Vector3 stationPosition = arena.transform.position + new Vector3(8f, SafeY, 0f);
            Vector3 checkpoint = CreateRefillZone(stationPosition).RespawnPoint.position;
            MovePlayerTo(stationPosition);
            yield return null;
            Assert.That(playerVitals.CheckpointPosition, Is.EqualTo(checkpoint));

            int deaths = 0;
            int respawns = 0;
            int deathFlags = 0;
            playerVitals.Died += () => deaths++;
            playerVitals.Respawned += () => respawns++;
            playerVitals.VitalsChanged += events =>
            {
                if ((events & VitalsEvents.Died) != 0)
                    deathFlags++;
            };

            float failureY = pressure ? DeepY : SafeY;
            Vector3 failurePosition = arena.transform.position + Vector3.up * failureY;
            for (int attempt = 1; attempt <= 3; attempt++)
            {
                MovePlayerTo(failurePosition);
                swim.MoveInput = Vector2.up;
                yield return new WaitForSeconds(0.15f);
                Assert.That(swim.Velocity.magnitude, Is.GreaterThan(0.1f));
                Assert.That(playerVitals.IsRefilling, Is.False);

                // Leave one health point for Unity updates to remove.
                Vitals.RestoreFull();
                if (pressure)
                {
                    Vitals.Tick(new VitalsInput { DeltaTime = PressureSetupSeconds, Depth = -failureY });
                    Assert.That(Vitals.Oxygen, Is.Positive);
                    Assert.That(Vitals.IsTakingPressureDamage, Is.True);
                }
                else
                {
                    Vitals.Tick(new VitalsInput { DeltaTime = SuffocationSetupSeconds, Depth = -failureY });
                    Assert.That(Vitals.Oxygen, Is.Zero);
                    Assert.That(Vitals.IsTakingPressureDamage, Is.False);
                }

                Assert.That(Vitals.Health, Is.EqualTo(1f).Within(0.01f));
                Assert.That(Vitals.IsDead, Is.False);
                yield return new WaitForSeconds(DeathWaitSeconds);

                string context = $"Safe return {attempt}/3.";
                Assert.That(deaths, Is.EqualTo(attempt), context);
                Assert.That(deathFlags, Is.EqualTo(attempt), context);
                Assert.That(respawns, Is.EqualTo(attempt), context);
                Assert.That(Vitals.Oxygen, Is.EqualTo(120f), context);
                Assert.That(Vitals.Health, Is.EqualTo(100f), context);
                Assert.That(Vitals.IsDead, Is.False, context);
                Assert.That(Vitals.PressureSeconds, Is.Zero, context);
                AssertAtRestAtCheckpoint(checkpoint, context);

                yield return new WaitForSeconds(0.2f);
                AssertAtRestAtCheckpoint(checkpoint, context);
                Assert.That(deaths, Is.EqualTo(attempt), context);
                Assert.That(deathFlags, Is.EqualTo(attempt), context);
                Assert.That(respawns, Is.EqualTo(attempt), context);
            }
        }

        private void AssertAtRestAtCheckpoint(Vector3 checkpoint, string context)
        {
            Assert.That(Vector3.Distance(playerVitals.transform.position, checkpoint), Is.LessThan(PositionTolerance), context);
            Assert.That(swim.Velocity, Is.EqualTo(Vector3.zero), context);
        }

        private IEnumerator AssertOxygenChangeAfterGameTime(float seconds, float expectedChange, float tolerance)
        {
            float startOxygen = Vitals.Oxygen;
            double startTime = Time.timeAsDouble;
            double elapsed;
            do
            {
                yield return null;
                elapsed = Time.timeAsDouble - startTime;
            }
            while (elapsed < seconds);

            // Rescale the observed change to account for the last frame extending past the target time.
            double oxygenChange = (Vitals.Oxygen - startOxygen) * seconds / elapsed;
            Assert.That(oxygenChange, Is.EqualTo(expectedChange).Within(tolerance));
        }

        private RefillZone CreateRefillZone(Vector3 position)
        {
            var station = new GameObject("Test refill zone");
            station.transform.SetParent(arena.transform);
            station.transform.position = position;
            var trigger = station.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = Vector3.one * 4f;

            var respawnPoint = new GameObject("Respawn point").transform;
            respawnPoint.SetParent(station.transform, false);
            respawnPoint.localPosition = Vector3.right * 0.75f;

            var zone = station.AddComponent<RefillZone>();
            SetSerializedField(zone, "respawnPoint", respawnPoint);
            Physics.SyncTransforms();
            return zone;
        }

        private void MovePlayerTo(Vector3 position)
        {
            controller.enabled = false;
            playerVitals.transform.position = position;
            controller.enabled = true;
            Physics.SyncTransforms();
        }

        private static void SetSerializedField<T>(T component, string name, Object value)
        {
            FieldInfo field = typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, $"Expected serialized field {typeof(T).Name}.{name}.");
            field.SetValue(component, value);
        }
    }
}
