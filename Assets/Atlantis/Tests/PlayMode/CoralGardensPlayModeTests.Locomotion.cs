#if UNITY_EDITOR
using System.Collections;
using Atlantis.Core;
using Atlantis.Player;
using Atlantis.Presentation;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;

namespace Atlantis.Tests.PlayMode
{
    public sealed partial class CoralGardensPlayModeTests
    {
        [UnityTest]
        public IEnumerator IdleMoveIdle([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, _) = DeployLocomotionDigger(species, 4);
            var stats = actor.Growth.At(4);
            Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
            PlaceLocomotionGoal(actor.transform.position, facing);
            yield return ClipAdvances(visual, "Idle");
            Assert.That(visual.HasLocomotionMixer, Is.True);

            Vector3 goal = actor.transform.position + facing * 7.5f;
            PlaceLocomotionGoal(goal, facing);
            float firstSpeed = 0f, peakWeight = 0f;
            bool risingWeight = false;
            double end = Time.timeAsDouble + 6d;
            while (Vector3.Distance(FlatLocomotion(actor.transform.position), FlatLocomotion(goal)) > 0.25f &&
                Time.timeAsDouble < end)
            {
                Vector3 previous = actor.transform.position;
                float previousPhase = visual.GaitPhase, previousWeight = visual.CurrentRunWeight;
                yield return null;
                float distance = FlatLocomotion(actor.transform.position - previous).magnitude;
                if (distance <= 0.0001f)
                    continue;
                Assert.That(visual.CurrentClip.name, Is.EqualTo("Walk"));
                if (firstSpeed == 0f)
                {
                    firstSpeed = distance / Time.deltaTime;
                    Assert.That(visual.CurrentRunWeight, Is.LessThan(0.1f));
                }
                float weight = visual.CurrentRunWeight;
                Assert.That(actor.ContactPlayback.RunWeight, Is.EqualTo(visual.CurrentClipWeight * weight).Within(0.0001f));
                AssertGaitClipPhases(visual);
                risingWeight |= weight > previousWeight + 0.001f;
                peakWeight = Mathf.Max(peakWeight, weight);
                float expected = distance / Mathf.Lerp(stats.walkStride, stats.runStride, weight);
                float phaseDelta = Mathf.Repeat(visual.GaitPhase - previousPhase, 1f);
                Assert.That(phaseDelta, Is.EqualTo(expected).Within(expected * 0.15f));
            }
            Assert.That(firstSpeed, Is.Positive.And.LessThan(stats.walkSpeed * 0.4f));
            Assert.That(risingWeight, Is.True);
            Assert.That(peakWeight, Is.GreaterThanOrEqualTo(0.8f));
            Assert.That(FlatLocomotion(actor.transform.position - goal).magnitude, Is.LessThanOrEqualTo(0.25f));
            yield return FleetWait(() => visual.CurrentClip.name == "Idle" && visual.CurrentClipWeight > 0.99f,
                0.5d, "Idle completes its blend within half a second of arrival.");
        }

        [UnityTest]
        public IEnumerator MoveTurnMove([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, _) = DeployLocomotionDigger(species, 4);
            float turnSeconds = ((ICreatureCompanionVisual)visual).ContactTurnSeconds;
            Assert.That(turnSeconds, Is.Positive);
            float turnRate = Mathf.Clamp(2.5f * actor.Growth.At(4).turnDegreesPerCycle / turnSeconds, 90f, 240f);
            foreach (int side in new[] { -1, 1 })
            {
                Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
                PlaceLocomotionGoal(actor.transform.position + facing * 4f, facing);
                yield return ClipAdvances(visual, "Walk");
                Vector3 desired = Quaternion.AngleAxis(side * 179f, Vector3.up) * facing;
                Vector3 goal = actor.transform.position + desired * 4f;
                PlaceLocomotionGoal(goal, desired);
                bool turned = false, walked = false;
                double end = Time.timeAsDouble + 4d;
                while (!walked && Time.timeAsDouble < end)
                {
                    Quaternion previous = actor.transform.rotation;
                    Vector3 position = actor.transform.position;
                    float bearing = Vector3.Angle(FlatLocomotion(previous * Vector3.forward), FlatLocomotion(goal - position));
                    float turnTime = visual.TurnClipTime(side > 0);
                    yield return null;
                    float yaw = Mathf.DeltaAngle(previous.eulerAngles.y, actor.transform.eulerAngles.y);
                    float distance = FlatLocomotion(actor.transform.position - position).magnitude;
                    Assert.That(Mathf.Abs(yaw), Is.LessThanOrEqualTo(turnRate * Time.deltaTime + 1f));
                    if (bearing > 90f)
                    {
                        Assert.That(distance, Is.LessThan(0.001f));
                        Assert.That(visual.CurrentClip.name, Is.EqualTo(side < 0 ? "Turn" : "TurnRight"));
                        Assert.That(yaw * side, Is.Positive);
                        turned = true;
                    }
                    else if (distance > 0.001f)
                    {
                        Assert.That(visual.CurrentClip.name, Is.EqualTo("Walk"));
                        Assert.That(bearing, Is.GreaterThan(55f), "The digger walks forward while still turning.");
                        Assert.That(visual.TurnClipTime(side > 0), Is.EqualTo(turnTime).Within(0.0001f),
                            "The outgoing turn pose holds through the walk crossfade.");
                        Assert.That(Vector3.Angle(FlatLocomotion(actor.transform.forward),
                            FlatLocomotion(actor.transform.position - position)), Is.LessThan(1f));
                        walked = true;
                    }
                }
                Assert.That(turned && walked, Is.True, "The planted turn must finish and move forward.");
            }
        }

        [UnityTest]
        public IEnumerator RecallEndsWhileGoalKeepsChangingSides([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, commands, site) = DeployLocomotionDigger(species, 4);
            Vector3 origin = actor.transform.position;
            // The box intersects the walking and hop sweeps and leaves the recall samples outside it.
            var blocker = new GameObject("Blocked recall test");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(blocker, scene);
            blocker.transform.position = origin + Vector3.up * 0.4f;
            blocker.AddComponent<BoxCollider>().size = new Vector3(1.1f, 0.7f, 1.1f);
            Physics.SyncTransforms();
            PlaceBehind(1);
            Assert.That(commands.TryOrder(species, CompanionOrder.Recall, out string message), Is.True, message);
            Assert.That(actor.State, Is.EqualTo(CompanionState.Returning));
            double end = Time.timeAsDouble + CreatureCompanion.RouteTimeLimit + 1d;
            int pivots = 0, swings = 0;
            double nextSwing = Time.timeAsDouble + 0.8d;
            int side = 1;
            while (actor.State == CompanionState.Returning && Time.timeAsDouble < end)
            {
                if (Time.timeAsDouble >= nextSwing)
                {
                    side = -side;
                    PlaceBehind(side);
                    nextSwing += 0.8d;
                    swings++;
                }
                yield return null;
                if (visual.CurrentClip.name is "Turn" or "TurnRight")
                    pivots++;
            }
            Assert.That(pivots, Is.GreaterThan(6), "The moving recall goal caused repeated planted turns.");
            Assert.That(swings, Is.GreaterThanOrEqualTo(2), "Recall remains active through multiple blocked approaches.");
            Assert.That(Time.timeAsDouble, Is.LessThanOrEqualTo(end));
            Assert.That(actor.State, Is.EqualTo(CompanionState.Waiting));
            Assert.That(actor.Reason, Is.EqualTo("Hedefe ulaşılamıyor"));

            void PlaceBehind(int direction)
            {
                Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
                Vector3 desired = Quaternion.AngleAxis(direction * 150f, Vector3.up) * facing;
                Assert.That(site.TryGroundHeight(origin + desired * 1.1f, out _), Is.True);
                Place(origin + Vector3.up * 1.3f, Quaternion.LookRotation(-desired));
            }
        }

        [UnityTest]
        public IEnumerator FollowCatchUpDoesNotAdvanceGait([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, _) = DeployLocomotionDigger(species, 4);
            Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
            PlaceLocomotionGoal(actor.transform.position + facing * 4f, facing);
            yield return ClipAdvances(visual, "Walk");
            Vector3 previous = actor.transform.position;
            float phase = visual.GaitPhase;
            PlaceLocomotionGoal(previous + facing * 13f, facing);
            yield return null;
            Assert.That(FlatLocomotion(actor.transform.position - previous).magnitude, Is.GreaterThan(8f));
            Assert.That(visual.GaitPhase, Is.EqualTo(phase).Within(0.0001f));
        }

        [UnityTest]
        public IEnumerator CloseDigBehindDiggerAlignsBeforeWindup([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, site) = DeployLocomotionDigger(species, 4);
            Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
            Vector3 target = actor.transform.position - facing * 0.30f;
            Assert.That(site.TryGroundHeight(target, out target.y), Is.True);
            var growth = actor.Growth.At(4);
            string digClip = CreatureDigStroke.Clip(species, growth.DigPoints, field: true);
            long removed = site.State.RemovedGrams;
            Assert.That(actor.Issue(CompanionOrder.Dig, site, target, inRange: true), Is.True);
            bool sawTurn = false;
            double end = Time.timeAsDouble + 4d;
            while (visual.CurrentClip.name != digClip && Time.timeAsDouble < end)
            {
                yield return null;
                sawTurn |= visual.CurrentClip.name is "Turn" or "TurnRight";
            }
            Assert.That(sawTurn, Is.True);
            Assert.That(visual.CurrentClip.name, Is.EqualTo(digClip));
            Assert.That(Vector3.Angle(FlatLocomotion(actor.transform.forward),
                FlatLocomotion(target - actor.transform.position)), Is.LessThanOrEqualTo(5.01f));
            Assert.That(visual.CurrentClipTime, Is.EqualTo(0f).Within(0.001f));
            Assert.That(site.State.RemovedGrams, Is.EqualTo(removed));
            yield return FleetWait(() => site.State.RemovedGrams > removed, 3d, "The aligned windup commits a cut.");
            Assert.That(Vector3.Angle(FlatLocomotion(actor.transform.forward),
                FlatLocomotion(target - actor.transform.position)), Is.LessThanOrEqualTo(5.01f));
        }

        [UnityTest]
        public IEnumerator AiAreaMovement([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, commands, site) = DeployLocomotionDigger(species, 4);
            Vector3 centre = site.transform.position + new Vector3(9f, 0f, 45f);
            Assert.That(commands.TryCreateArea(site, centre, Vector2.one * 4f, out string area), Is.True);
            Assert.That(commands.TryAssignArea(species, area, out string message), Is.True, message);
            yield return FleetWait(IsWalkingToCell, 6d, "The assigned digger walks to its reserved cell.");
            float phase = visual.GaitPhase;
            yield return null;
            Assert.That(IsWalkingToCell(), Is.True);
            Assert.That(Mathf.Abs(visual.GaitPhase - phase), Is.GreaterThan(0.0001f));
            AssertGaitClipPhases(visual);

            bool IsWalkingToCell() => actor.State == CompanionState.MovingToTarget &&
                (visual.CurrentClip.name is "Walk" or "Carry") && actor.ClaimedCells.Count > 0;
        }

        [UnityTest]
        public IEnumerator RideMovement([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, _) = DeployLocomotionDigger(species, 5);
            swim.enabled = true;
            Assert.That(actor.DeveloperMount(out string message), Is.True, message);
            actor.DeveloperAutoDrive(2f, Vector2.up);
            yield return ClipAdvances(visual, "Walk");
            yield return FleetWait(() => visual.CurrentRunWeight >= 0.8f, 2d, "Forward riding blends into Run.");
            try
            {
                float phase = visual.GaitPhase;
                yield return null;
                float cruiseRate = Mathf.Repeat(visual.GaitPhase - phase, 1f) / Time.deltaTime;
                Assert.That(cruiseRate, Is.Positive);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.W, Key.LeftShift));
                float sprintRate = 0f;
                double end = Time.timeAsDouble + 1.2d;
                while (Time.timeAsDouble < end)
                {
                    phase = visual.GaitPhase;
                    yield return null;
                    sprintRate = Mathf.Repeat(visual.GaitPhase - phase, 1f) / Time.deltaTime;
                    if (actor.ContactPlayback.RunWeight >= 0.9999f && sprintRate > cruiseRate * 1.15f)
                        break;
                }
                Assert.That(actor.ContactPlayback.RunWeight, Is.EqualTo(1f).Within(0.0001f));
                Assert.That(sprintRate, Is.GreaterThan(cruiseRate * 1.15f));
                AssertGaitClipPhases(visual);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.A));
                yield return ClipAdvances(visual, "Turn");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D));
                yield return ClipAdvances(visual, "TurnRight");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            }
            yield return ClipAdvances(visual, "Idle");
        }

        [UnityTest]
        public IEnumerator SaveLoadLocomotion([ValueSource(nameof(ContactSpecies))] string species)
        {
            GameplayRules.LegacySystems = false;
            yield return Load(Prototype);
            var (actor, visual, _, _) = DeployLocomotionDigger(species, 4);
            Vector3 facing = FlatLocomotion(actor.transform.forward).normalized;
            PlaceLocomotionGoal(actor.transform.position + facing * 6f, facing);
            yield return ClipAdvances(visual, "Walk");
            Assert.That(Saves.IsIsolatedSaveRoot, Is.True);
            Saves.SaveOnExit();

            yield return Load(Prototype);
            Assert.That(Saves.LoadResult, Is.EqualTo(SaveLoadResult.LoadedMain));
            FreezeForEquipment();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            actor = commands.Get(species);
            Assert.That(actor.Level, Is.EqualTo(4));
            facing = FlatLocomotion(actor.transform.forward).normalized;
            PlaceLocomotionGoal(actor.transform.position + facing * 5f, facing);
            Assert.That(commands.TryOrder(species, CompanionOrder.Follow, out string message), Is.True, message);
            visual = actor.GetComponentInChildren<CreatureToolVisual>();
            yield return ClipAdvances(visual, "Walk");
            Assert.That(visual.HasLocomotionMixer, Is.True);
        }

        private (CreatureCompanion Actor, CreatureToolVisual Visual, CreatureCompanionCommands Commands, ExcavationSite Site)
            DeployLocomotionDigger(string species, int level)
        {
            var site = RequireLargeDig();
            var commands = player.GetComponent<ExcavationTool>().Companions;
            BuyDiggerLevel(SalvageWorld.Find(scene).Economy, inventory.Content.FindGrowth(species), level);
            PlaceForFleet(site, site.transform.position + new Vector3(10f, 0f, 49f));
            Assert.That(commands.TryDeploy(species, out string message), Is.True, message);
            var actor = commands.Get(species);
            return (actor, actor.GetComponentInChildren<CreatureToolVisual>(), commands, site);
        }

        private void PlaceLocomotionGoal(Vector3 goal, Vector3 facing)
        {
            Quaternion rotation = Quaternion.LookRotation(facing);
            player.GetComponent<FirstPersonLook>().SetView(rotation.eulerAngles.y, 20f);
            Place(goal + facing * 2.5f + Vector3.up * 1.3f, rotation);
        }

        private static Vector3 FlatLocomotion(Vector3 vector) => new(vector.x, 0f, vector.z);

        private static void AssertGaitClipPhases(CreatureToolVisual visual)
        {
            var (walk, run, carry) = visual.GaitClipPhases;
            Assert.That(walk, Is.EqualTo(visual.GaitPhase).Within(0.0001f), "Walk phase");
            Assert.That(run, Is.EqualTo(visual.GaitPhase).Within(0.0001f), "Run phase");
            Assert.That(carry, Is.EqualTo(visual.GaitPhase).Within(0.0001f), "Carry phase");
        }
    }
}
#endif
