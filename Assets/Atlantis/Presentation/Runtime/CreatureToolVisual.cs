using System;
using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace Atlantis.Presentation
{
    public sealed class CreatureToolVisual : MonoBehaviour, ICreatureCompanionVisual
    {
        private enum Pose { Idle, Equip, Start, Loop, Stop, Walk, Swim }

        private const float StrikeContact = 11f / 30f;
        private const float HoldContact = 8f / 30f;
        private const float SuctionReleaseBlend = 0.14f;
        private const float CrabStride = 0.36f;
        private const float SnailStride = 0.58f;
        private const float Stance = 17f / 30f;
        // Palms cup the lower flanks a little behind the body centre, so both hands show beside the creature.
        private const float RearSupportShare = 0.6f, FlankLiftShare = 0.3f;

        [SerializeField] private Animator rig;
        [SerializeField] private Transform effectSocket, leftGrip, rightGrip;
        [SerializeField] private AnimationClip idle, equip, start, loop, stop, walk, swim;

        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationMixerPlayable releaseMixer;
        private AnimationClipPlayable[] poses;
        private Transform modelOrientation;
        private Quaternion modelRestRotation;
        private Pose pose, releaseSource;
        private float elapsed, releaseSourceTime;
        private bool equipped, repeating;
        private double strokeStart = double.NegativeInfinity;
        private CrabLeg[] legs;
        private float gaitPhase;
        private Vector3 holdCenter, leftSupport, rightSupport;
        private float holdSpan;

        public Animator Rig => rig;
        // Root-space center and largest extent of the rest mesh; the hand hold frames every species and level from these.
        internal Vector3 HoldCenter => holdCenter;
        internal float HoldSpan => holdSpan * transform.lossyScale.x;
        public Transform EffectSocket => effectSocket;
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public bool IsSnail => stop != null;
        public AnimationClip IdleClip => idle;
        public AnimationClip WalkClip => walk;
        public AnimationClip SwimClip => swim;
        public float CurrentClipTime => elapsed;
        public bool SupportsCompanion => walk != null && swim != null;
        public Transform CompanionToolSocket => effectSocket;
        public bool FinishingCompanionSuction => IsSnail && FinishingSuction;
        public AnimationClip CurrentClip => poses != null ? poses[(int)pose].GetAnimationClip() : idle;
        internal bool FinishingSuction => pose is Pose.Start or Pose.Loop or Pose.Stop;
        internal bool Equipping => !equipped || pose == Pose.Equip;

        public void Configure(Animator animator, Transform socket, AnimationClip idleClip, AnimationClip equipClip,
            AnimationClip startClip, AnimationClip loopClip, AnimationClip stopClip = null,
            Transform leftHand = null, Transform rightHand = null, AnimationClip walkClip = null,
            AnimationClip swimClip = null)
        {
            rig = animator;
            effectSocket = socket;
            leftGrip = leftHand;
            rightGrip = rightHand;
            walk = walkClip;
            swim = swimClip;
            idle = idleClip;
            equip = equipClip;
            start = startClip;
            loop = loopClip;
            stop = stopClip;
        }

        private void Awake()
        {
            modelOrientation = rig.transform.parent;
            modelRestRotation = modelOrientation.localRotation;
            MeasureHold();
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Creature Tool", rig);
            poses = new AnimationClipPlayable[7];
            Add(Pose.Idle, idle);
            Add(Pose.Equip, equip);
            Add(Pose.Start, start);
            Add(Pose.Loop, loop);
            if (stop != null)
            {
                Add(Pose.Stop, stop);
                releaseMixer = AnimationMixerPlayable.Create(graph, 2);
                graph.Connect(poses[(int)Pose.Stop], 0, releaseMixer, 1);
            }
            if (SupportsCompanion)
            {
                Add(Pose.Walk, walk);
                Add(Pose.Swim, swim);
                if (!IsSnail)
                    ConfigureLegs();
            }
            graph.Play();

            void Add(Pose slot, AnimationClip clip)
            {
                var playable = AnimationClipPlayable.Create(graph, clip);
                playable.SetSpeed(0d);
                poses[(int)slot] = playable;
            }
        }

        // Turn the skin and its grip sockets together while the equipment root keeps its hold bearing.
        internal void SetModelFacing(Quaternion facing) => modelOrientation.rotation = facing * modelRestRotation;

        // Replace the authored side sockets with palm supports on the lower flanks, measured from this model's rest mesh.
        // The supports ride the body bone, so the palms follow the creature's own animation.
        private void MeasureHold()
        {
            var skin = rig.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (skin == null || leftGrip == null || rightGrip == null || leftGrip.parent == null)
                return;
            var mesh = new Mesh();
            try
            {
                skin.BakeMesh(mesh);
                Vector3[] vertices = mesh.vertices;
                if (vertices.Length == 0)
                    return;
                Matrix4x4 toRoot = transform.worldToLocalMatrix * skin.transform.localToWorldMatrix;
                for (int i = 0; i < vertices.Length; i++)
                    vertices[i] = toRoot.MultiplyPoint3x4(vertices[i]);
                var bounds = new Bounds(vertices[0], Vector3.zero);
                foreach (Vector3 vertex in vertices)
                    bounds.Encapsulate(vertex);
                holdCenter = bounds.center;
                holdSpan = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

                Transform body = leftGrip.parent;
                Vector3 bodyCenter = transform.InverseTransformPoint(body.position);
                float halfWidth = 0.5f * Mathf.Abs(transform.InverseTransformPoint(rightGrip.position).x -
                    transform.InverseTransformPoint(leftGrip.position).x);
                // The belly is the lowest skin in a column under the body, not a leg tip or claw.
                float belly = float.PositiveInfinity;
                float columnX = Mathf.Max(halfWidth, 0.15f * bounds.size.x), columnZ = 0.2f * bounds.size.z;
                foreach (Vector3 vertex in vertices)
                    if (Mathf.Abs(vertex.x) <= columnX && Mathf.Abs(vertex.z - bodyCenter.z) <= columnZ)
                        belly = Mathf.Min(belly, vertex.y);
                if (float.IsInfinity(belly))
                    belly = bounds.min.y;
                float rear = bodyCenter.z - RearSupportShare * halfWidth;
                float flank = belly + FlankLiftShare * halfWidth;
                leftSupport = body.InverseTransformPoint(transform.TransformPoint(new Vector3(-halfWidth, flank, rear)));
                rightSupport = body.InverseTransformPoint(transform.TransformPoint(new Vector3(halfWidth, flank, rear)));
                leftGrip = Support("Hand Support L", leftSupport);
                rightGrip = Support("Hand Support R", rightSupport);
            }
            finally
            {
                Destroy(mesh);
            }

            Transform Support(string supportName, Vector3 local)
            {
                var support = new GameObject(supportName).transform;
                support.SetParent(leftGrip.parent, false);
                support.localPosition = local;
                return support;
            }
        }

        // Two palms side by side need at least a hand's width; small creatures widen their supports to fit.
        // The outset moves both palms past the flanks so the fingers show around the body from above.
        internal void SetGripSpacing(float minimumHalfWidth, float outset)
        {
            Transform body = leftGrip.parent;
            Vector3 left = body.TransformPoint(leftSupport), right = body.TransformPoint(rightSupport);
            Vector3 axis = right - left;
            float half = 0.5f * axis.magnitude;
            if (half < 0.0001f)
                return;
            axis /= 2f * half;
            float extra = Mathf.Max(outset, minimumHalfWidth - half);
            leftGrip.position = left - axis * extra;
            rightGrip.position = right + axis * extra;
        }

        private void OnEnable() => equipped = false;

        private void OnDisable()
        {
            DisconnectReleaseSource();
            equipped = false;
            pose = Pose.Idle;
            elapsed = 0f;
            repeating = false;
            strokeStart = double.NegativeInfinity;
            ResetGait();
        }

        private void OnDestroy()
        {
            if (graph.IsValid())
                graph.Destroy();
        }

        internal void WarmUp()
        {
            Sample(Pose.Equip, 0f);
            Sample(Pose.Start, 0f);
            Sample(Pose.Loop, 0f);
            if (stop != null)
            {
                BeginRelease();
                SampleRelease(SuctionReleaseBlend);
            }
            Sample(Pose.Idle, 0f);
        }

        internal void MatchPose(CreatureToolVisual previous)
        {
            if (!previous.equipped)
                return;
            repeating = previous.repeating;
            strokeStart = previous.strokeStart;
            if (previous.pose == Pose.Stop)
            {
                Sample(previous.releaseSource, previous.releaseSourceTime);
                BeginRelease();
                SampleRelease(previous.elapsed);
            }
            else
                Sample(previous.pose, previous.elapsed);
        }

        internal void PoseCrab(float progress, double started, bool contact, float deltaTime)
        {
            bool wasDigging = pose is Pose.Start or Pose.Loop;
            bool wasRepeating = repeating;
            if (started != strokeStart)
            {
                repeating = !double.IsNegativeInfinity(started) && !double.IsNegativeInfinity(strokeStart);
                strokeStart = started;
            }
            if (progress >= 1f && !contact)
            {
                PoseRest(deltaTime);
                return;
            }

            // A long frame can apply the old bite and start the next stroke in the same Update.
            bool hold = contact && wasDigging ? wasRepeating : repeating;
            Pose dig = hold ? Pose.Loop : Pose.Start;
            float bite = ShovelStroke.BiteProgress;
            float hit = hold ? HoldContact : StrikeContact;
            float length = hold ? loop.length : start.length;
            float sample = contact ? hit : progress < bite ? hit * (progress / bite)
                : Mathf.Lerp(hit, length, (progress - bite) / (1f - bite));
            Sample(dig, sample);
        }

        public bool PoseCompanionWork(float progress, double started, bool contact, Vector3 target, float deltaTime)
        {
            ResetGait();
            SetModelFacing(transform.rotation);
            if (IsSnail)
                PoseSnail(true, deltaTime);
            else
                PoseCrab(progress, started, contact, deltaTime);

            // The actor sets the bearing. Steer the working joint modestly so the pose still reads as authored.
            Transform pivot = IsSnail ? effectSocket.parent : effectSocket.parent.parent;
            Vector3 axis = IsSnail ? effectSocket.forward : effectSocket.position - pivot.position;
            Vector3 desired = target - (IsSnail ? effectSocket.position : pivot.position);
            if (axis.sqrMagnitude > 0.0001f && desired.sqrMagnitude > 0.0001f)
            {
                Quaternion turn = Quaternion.FromToRotation(axis, desired);
                pivot.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 25f) * pivot.rotation;
            }
            return IsSnail ? pose == Pose.Loop : contact;
        }

        public void PoseCompanionMotion(float distance, bool swimming, float deltaTime)
        {
            strokeStart = double.NegativeInfinity;
            repeating = false;
            if (swimming)
            {
                ResetGait();
                SetModelFacing(transform.rotation);
                Sample(Pose.Swim, pose == Pose.Swim ? Mathf.Repeat(elapsed + 3f * deltaTime, swim.length) : 0f);
                return;
            }
            if (distance > 0.0001f)
            {
                // The crab's Walk take is a sideways scuttle. Keep the actor's heading for navigation.
                SetModelFacing(IsSnail ? transform.rotation : transform.rotation * Quaternion.Euler(0f, -90f, 0f));
                gaitPhase = Mathf.Repeat(gaitPhase + distance / (IsSnail ? SnailStride : CrabStride), 1f);
                Sample(Pose.Walk, gaitPhase * walk.length);
                if (legs != null)
                    foreach (var leg in legs)
                        leg.Place(modelOrientation, transform.forward, transform.up, gaitPhase);
                return;
            }

            ResetGait();
            SetModelFacing(transform.rotation);
            if (FinishingCompanionSuction)
                PoseSnail(false, deltaTime);
            else
                Sample(Pose.Idle, pose == Pose.Idle ? Mathf.Repeat(elapsed + deltaTime, idle.length) : 0f);
        }

        private void ConfigureLegs()
        {
            Transform[] bones = rig.GetComponentsInChildren<Transform>(true);
            legs = new CrabLeg[6];
            for (int i = 0; i < legs.Length; i++)
            {
                int number = i / 2 + 1;
                bool right = i % 2 == 0;
                string suffix = right ? "R" : "L";
                Transform Find(string part)
                {
                    string boneName = $"Leg{number}.{part}.{suffix}";
                    return Array.Find(bones, bone => bone.name == boneName);
                }
                legs[i] = new CrabLeg(Find("Upper"), Find("Lower"), Find("Foot"), modelOrientation,
                    right == (number % 2 == 1) ? 0f : 0.5f);
            }
        }

        private void ResetGait()
        {
            gaitPhase = 0f;
            if (legs != null)
                foreach (var leg in legs)
                    leg.Reset();
        }

        private sealed class CrabLeg
        {
            private readonly Transform upper, lower, foot;
            private readonly Vector3 rest;
            private readonly float phaseOffset;
            private Vector3 planted;
            private float previousPhase = 1f;

            public CrabLeg(Transform upper, Transform lower, Transform foot, Transform model, float phaseOffset)
            {
                this.upper = upper;
                this.lower = lower;
                this.foot = foot;
                rest = model.InverseTransformPoint(foot.position);
                this.phaseOffset = phaseOffset;
            }

            public void Reset() => previousPhase = 1f;

            public void Place(Transform model, Vector3 heading, Vector3 up, float gait)
            {
                float phase = Mathf.Repeat(gait + phaseOffset, 1f);
                Vector3 pad = model.TransformPoint(rest);
                Vector3 hip = upper.position;
                float thigh = Vector3.Distance(hip, lower.position);
                float shin = Vector3.Distance(lower.position, foot.position);
                if (thigh <= 0f || shin <= 0f)
                    return;

                // The outside leg starts close to its extension limit. Bias its support interval
                // toward the body so the whole travelled stance stays within the two-bone reach.
                float stride = CrabStride * Stance;
                Vector3 offset = pad - hip;
                float alongStride = Vector3.Dot(offset, heading);
                float reachBudget = thigh + shin - 0.008f;
                float chord = Mathf.Sqrt(Mathf.Max(0f, reachBudget * reachBudget -
                    (offset - heading * alongStride).sqrMagnitude));
                float front = chord - alongStride;
                float back = chord + alongStride;
                float lead = Mathf.Clamp(stride * 0.5f, Mathf.Min(front, stride - back), front);
                Vector3 target;
                if (phase <= Stance)
                {
                    // Freeze the planted pad in world space across the whole support phase.
                    if (previousPhase > Stance || phase < previousPhase)
                        planted = pad + heading * (lead - phase * CrabStride);
                    target = planted;
                }
                else
                {
                    float swing = (phase - Stance) / (1f - Stance);
                    float lift = Mathf.Max(0f, Vector3.Dot(foot.position - pad, up));
                    target = pad + heading * Mathf.SmoothStep(lead - stride, lead, swing) + up * lift;
                }
                previousPhase = phase;

                Vector3 axis = target - hip;
                if (axis.sqrMagnitude < 0.000001f)
                    return;
                float reach = Mathf.Clamp(axis.magnitude, Mathf.Abs(thigh - shin) + 0.001f, thigh + shin - 0.001f);
                axis.Normalize();
                Vector3 bend = Vector3.ProjectOnPlane(lower.position - hip, axis).normalized;
                if (bend.sqrMagnitude < 0.001f)
                    bend = Vector3.ProjectOnPlane(up, axis).normalized;
                float along = (thigh * thigh - shin * shin + reach * reach) / (2f * reach);
                Vector3 knee = hip + axis * along + bend * Mathf.Sqrt(Mathf.Max(0f, thigh * thigh - along * along));
                Quaternion padRotation = foot.rotation;
                upper.rotation = Quaternion.FromToRotation(lower.position - hip, knee - hip) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(foot.position - lower.position,
                    hip + axis * reach - lower.position) * lower.rotation;
                foot.rotation = padRotation;
            }
        }

        internal void PoseSnail(bool sucking, float deltaTime)
        {
            if (sucking)
            {
                if (pose is not (Pose.Start or Pose.Loop))
                    Sample(Pose.Start, 0f);
                else if (pose == Pose.Start && elapsed + deltaTime >= start.length)
                    Sample(Pose.Loop, Mathf.Repeat(elapsed + deltaTime - start.length, loop.length));
                else
                    Sample(pose, pose == Pose.Start ? elapsed + deltaTime : Mathf.Repeat(elapsed + deltaTime, loop.length));
            }
            else if (pose is Pose.Start or Pose.Loop)
                BeginRelease();
            else if (pose == Pose.Stop && elapsed + deltaTime < stop.length)
                SampleRelease(elapsed + deltaTime);
            else
                PoseRest(deltaTime);
        }

        private void BeginRelease()
        {
            // Keep the last sampled pose frozen as the blend source.
            releaseSource = pose;
            releaseSourceTime = elapsed;
            graph.Connect(poses[(int)pose], 0, releaseMixer, 0);
            output.SetSourcePlayable(releaseMixer);
            SampleRelease(0f);
        }

        private void SampleRelease(float seconds)
        {
            float weight = Mathf.SmoothStep(0f, 1f, seconds / SuctionReleaseBlend);
            releaseMixer.SetInputWeight(0, 1f - weight);
            releaseMixer.SetInputWeight(1, weight);
            Evaluate(Pose.Stop, seconds);
        }

        private void PoseRest(float deltaTime)
        {
            if (!equipped)
                Sample(Pose.Equip, 0f);
            else if (pose == Pose.Equip && elapsed + deltaTime < equip.length)
                Sample(Pose.Equip, elapsed + deltaTime);
            else
                Sample(Pose.Idle, pose == Pose.Idle ? Mathf.Repeat(elapsed + deltaTime, idle.length) : 0f);
        }

        private void Sample(Pose next, float seconds)
        {
            if (!equipped || next != pose)
            {
                output.SetSourcePlayable(poses[(int)next]);
                if (pose == Pose.Stop)
                    DisconnectReleaseSource();
            }
            Evaluate(next, seconds);
        }

        private void DisconnectReleaseSource()
        {
            if (releaseMixer.IsValid() && releaseMixer.GetInput(0).IsValid())
                graph.Disconnect(releaseMixer, 0);
        }

        private void Evaluate(Pose next, float seconds)
        {
            pose = next;
            equipped = true;
            elapsed = seconds;
            poses[(int)next].SetTime(seconds);
            graph.Evaluate(0f);
        }
    }
}
