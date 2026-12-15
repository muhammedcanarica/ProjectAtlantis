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
        private enum Pose { Idle, Equip, Start, Loop, Stop, Walk, Swim, Multi2, Multi4, Multi8, Transfer, Wait, Turn, Carry, TurnRight }

        private const float ContactBlendSeconds = CreatureDigStroke.BlendSeconds;
        private const float MotionHoldSeconds = 0.15f;
        private const float GaitBlendSeconds = 0.15f;
        private const float TransferSpeed = 0.65f;
        private const float StrikeContact = 11f / 30f;
        private const float HoldContact = 8f / 30f;
        private const float SuctionReleaseBlend = 0.14f;
        private const float CrabStride = 0.36f;
        private const float SnailStride = 0.58f;
        private const float Stance = 17f / 30f;
        private const float RideCrabStepLift = 0.12f;
        private const float RideSnailTurnRadius = 0.45f;
        private const float RideSnailMaxBend = 18f;
        private const float RideSnailBendPerYawRate = 0.24f;
        private const float RideSnailBendSpeed = 90f;
        private const float RideSnailRestBlend = 0.18f;
        // Palms cup the lower flanks a little behind the body centre, so both hands show beside the creature.
        private const float RearSupportShare = 0.6f, FlankLiftShare = 0.3f;

        [SerializeField] private Animator rig;
        [SerializeField] private Transform effectSocket, leftGrip, rightGrip;
        [SerializeField] private AnimationClip idle, equip, start, loop, stop, walk, swim;
        [SerializeField] private string contactSpecies;
        [SerializeField] private Transform[] contactSockets;
        [SerializeField] private Transform mouthSocket;
        [SerializeField] private AnimationClip multi2, multi4, multi8, transfer, wait, turn, carry, turnRight, run;

        private PlayableGraph graph;
        private AnimationPlayableOutput output;
        private AnimationMixerPlayable releaseMixer, rideBaseMixer, contactMixer, locomotionMixer;
        private AnimationClipPlayable runPlayable;
        private float[] blendFrom, contactRates;
        private float contactBlendAge, motionHold;
        private AnimationLayerMixerPlayable rideSuctionMixer;
        private AnimationClipPlayable rideGlide, rideRest, rideSuctionGlide;
        private AnimationClipPlayable[] poses;
        private Transform modelOrientation;
        private Quaternion modelRestRotation;
        private Pose pose, releaseSource;
        private float elapsed, releaseSourceTime;
        private bool equipped, repeating, posingRide;
        private double strokeStart = double.NegativeInfinity;
        private CrabLeg[] legs;
        private float gaitPhase;
        private float contactGaitPhase, runWeight;
        private Transform snailNeck, snailHead, snailTail;
        private float snailBend, rideGlideWeight, rideRestTime;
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
        public bool UsesContactRig => !string.IsNullOrEmpty(contactSpecies);
        internal string ContactSpecies => contactSpecies;
        public Transform MouthSocket => mouthSocket;
        public System.Collections.Generic.IReadOnlyList<Transform> ContactSockets => contactSockets;
        public AnimationClip IdleClip => idle;
        public AnimationClip WalkClip => walk;
        public AnimationClip SwimClip => swim;
        public float CurrentClipTime => elapsed;
        public float CurrentClipWeight => contactMixer.IsValid() ? contactMixer.GetInputWeight((int)pose) : 1f;
        private float TransferOpening => contactSpecies == CreatureGrowthDefinition.LobsterId ? 25f / 30f : 21f / 30f;
        public float TransferSeconds => transfer != null ? (transfer.length - TransferOpening) / TransferSpeed : 0f;
        public bool SupportsCompanion => walk != null && swim != null;
        public Transform CompanionToolSocket => effectSocket;
        public bool FinishingCompanionSuction => IsSnail && FinishingSuction;
        public AnimationClip CurrentClip => poses != null ? poses[(int)pose].GetAnimationClip() : idle;
        internal float CurrentRunWeight => runWeight;
        internal float GaitPhase => contactGaitPhase;
        internal bool HasLocomotionMixer => locomotionMixer.IsValid();
        internal (float Walk, float Run, float Carry) GaitClipPhases =>
            ((float)poses[(int)Pose.Walk].GetTime() / walk.length, (float)runPlayable.GetTime() / run.length,
                (float)poses[(int)Pose.Carry].GetTime() / carry.length);
        internal float TurnClipTime(bool right) => (float)poses[(int)(right ? Pose.TurnRight : Pose.Turn)].GetTime();
        private float EffectiveRunWeight => HasLocomotionMixer
            ? contactMixer.GetInputWeight((int)Pose.Walk) * locomotionMixer.GetInputWeight(1) : 0f;
        float ICreatureCompanionVisual.ContactTurnSeconds => turn != null ? turn.length : 0f;
        (string Clip, float RunWeight, float Phase) ICreatureCompanionVisual.ContactPlayback =>
            (pose == Pose.Walk && EffectiveRunWeight >= 0.5f ? run.name : CurrentClip.name,
                EffectiveRunWeight, contactGaitPhase);
        internal bool FinishingSuction => pose is Pose.Start or Pose.Loop or Pose.Stop;
        internal bool Equipping => !equipped || pose == Pose.Equip;
        internal float RideFootPhase(int index) => legs[index].RidePhase;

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

        public void ConfigureContacts(string species, Transform[] tips, Transform mouth,
            AnimationClip two, AnimationClip four, AnimationClip eight, AnimationClip transferClip,
            AnimationClip waitClip = null, AnimationClip turnClip = null, AnimationClip carryClip = null,
            AnimationClip turnRightClip = null, AnimationClip runClip = null)
        {
            contactSpecies = species;
            contactSockets = tips;
            mouthSocket = mouth;
            multi2 = two;
            multi4 = four;
            multi8 = eight;
            transfer = transferClip;
            wait = waitClip;
            turn = turnClip;
            carry = carryClip;
            turnRight = turnRightClip;
            run = runClip;
        }

        private void Awake()
        {
            modelOrientation = rig.transform.parent;
            modelRestRotation = modelOrientation.localRotation;
            if (!UsesContactRig || !SupportsCompanion)
                MeasureHold();
            graph = PlayableGraph.Create(name);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            output = AnimationPlayableOutput.Create(graph, "Creature Tool", rig);
            poses = new AnimationClipPlayable[(int)Pose.TurnRight + 1];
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
            if (UsesContactRig)
            {
                Add(Pose.Multi2, multi2);
                if (multi4 != null)
                    Add(Pose.Multi4, multi4);
                if (multi8 != null)
                    Add(Pose.Multi8, multi8);
                Add(Pose.Transfer, transfer);
            }
            if (SupportsCompanion)
            {
                Add(Pose.Walk, walk);
                Add(Pose.Swim, swim);
                if (!IsSnail && !UsesContactRig)
                    ConfigureLegs();
            }
            if (UsesContactRig)
            {
                if (wait != null)
                    Add(Pose.Wait, wait);
                if (turn != null)
                    Add(Pose.Turn, turn);
                if (turnRight != null)
                    Add(Pose.TurnRight, turnRight);
                if (carry != null)
                    Add(Pose.Carry, carry);
                contactMixer = AnimationMixerPlayable.Create(graph, poses.Length);
                blendFrom = new float[poses.Length];
                contactRates = new float[poses.Length];
                for (int i = 0; i < poses.Length; i++)
                    if (poses[i].IsValid())
                        contactMixer.ConnectInput(i, poses[i], 0, 0f);
                if (run != null && SupportsCompanion)
                {
                    runPlayable = AnimationClipPlayable.Create(graph, run);
                    runPlayable.SetSpeed(0d);
                    locomotionMixer = AnimationMixerPlayable.Create(graph, 2);
                    graph.Disconnect(contactMixer, (int)Pose.Walk);
                    locomotionMixer.ConnectInput(0, poses[(int)Pose.Walk], 0, 1f);
                    locomotionMixer.ConnectInput(1, runPlayable, 0, 0f);
                    contactMixer.ConnectInput((int)Pose.Walk, locomotionMixer, 0, 0f);
                }
                output.SetSourcePlayable(contactMixer);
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
        // Field companions skip this in Awake; the diver's hand copies of contact rigs measure here (ATL-C05-A).
        internal void MeasureHold()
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
                // Thin lobster antennae would otherwise set the hold size and push the body out of the hands.
                bool[] skip = null;
                BoneWeight[] weights = null;
                if (UsesContactRig && skin.sharedMesh != null && skin.sharedMesh.vertexCount == vertices.Length)
                {
                    skip = Array.ConvertAll(skin.bones, bone => bone != null && bone.name.StartsWith("Antenna", StringComparison.Ordinal));
                    weights = Array.Exists(skip, value => value) ? skin.sharedMesh.boneWeights : null;
                }
                Bounds bounds = default;
                bool any = false;
                for (int i = 0; i < vertices.Length; i++)
                {
                    if (weights != null && weights.Length == vertices.Length && skip[weights[i].boneIndex0])
                        continue;
                    if (any)
                        bounds.Encapsulate(vertices[i]);
                    else
                        bounds = new Bounds(vertices[i], Vector3.zero);
                    any = true;
                }
                if (!any)
                    return;
                holdCenter = bounds.center;
                holdSpan = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);

                if (UsesContactRig)
                    return;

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
            if (UsesContactRig)
                return;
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

        private void OnEnable()
        {
            if (UsesContactRig)
                SampleContact(Pose.Idle, 0f, 0f, 1f, force: true);
            equipped = false;
        }

        private void OnDisable()
        {
            DisconnectRideSuctionSource();
            DisconnectReleaseSource();
            equipped = false;
            pose = Pose.Idle;
            elapsed = 0f;
            repeating = false;
            strokeStart = double.NegativeInfinity;
            posingRide = false;
            snailBend = 0f;
            ResetGait();
            if (UsesContactRig)
            {
                motionHold = 0f;
                Array.Clear(contactRates, 0, contactRates.Length);
                for (int i = 0; i < poses.Length; i++)
                    if (poses[i].IsValid())
                        poses[i].SetTime(0d);
            }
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

        public void PoseContactStroke(int points, float progress, bool field, float strokeSeconds, float deltaTime,
            bool recovering = false)
        {
            var (pose, clip) = CreatureDigStroke.Clip(contactSpecies, points, field) switch
            {
                "DigHold" => (Pose.Loop, loop),
                "MultiDig2" or "DualDig" => (Pose.Multi2, multi2),
                "MultiDig4" => (Pose.Multi4, multi4),
                "MultiDig8" => (Pose.Multi8, multi8),
                _ => (Pose.Start, start)
            };
            SetModelFacing(transform.rotation);
            motionHold = 0f;
            float bite = CreatureDigStroke.Bite(contactSpecies, points, field);
            float blendSeconds = Mathf.Min(ContactBlendSeconds, bite * strokeSeconds);
            // The field clock owns a pending bite. If this pose becomes a blend source, keep its last sample.
            float outgoingRate = field && progress < bite ? 0f : clip.length / strokeSeconds;
            SampleContact(pose, Mathf.Clamp01(progress) * clip.length, deltaTime, outgoingRate,
                force: !recovering && progress >= bite, blendSeconds: blendSeconds);
        }

        internal void PoseHeldContacts(int points, float progress, bool contact, float strokeSeconds, float deltaTime)
        {
            if (contact || progress < 1f)
                PoseContactStroke(points, progress, field: false, strokeSeconds, deltaTime);
            else if (!equipped)
                SampleContact(Pose.Equip, 0f, deltaTime, 1f);
            else if (pose == Pose.Equip && elapsed + deltaTime < equip.length)
                SampleContact(Pose.Equip, elapsed + deltaTime, deltaTime, 1f);
            else
                AdvanceContact(Pose.Idle, deltaTime, 1f);
        }

        public void PoseTransfer(float elapsed)
        {
            SetModelFacing(transform.rotation);
            motionHold = 0f;
            float sample = TransferOpening + Mathf.Max(0f, elapsed) * TransferSpeed;
            SampleContact(Pose.Transfer, Mathf.Min(sample, transfer.length), Time.deltaTime, TransferSpeed);
        }

        public void PoseContactMotion(ContactMotion intent, float distance, float speed, float yawDegrees,
            CreatureGrowthLevel stats, float deltaTime)
        {
            SetModelFacing(transform.rotation);
            float walkStride = Mathf.Max(0.001f, stats.walkStride > 0f ? stats.walkStride : stats.walkSpeed / 0.8f);
            BlendRun(intent == ContactMotion.Walk ? speed : 0f, walkStride, stats.runStride, deltaTime);
            if (intent is ContactMotion.Walk or ContactMotion.Carry or ContactMotion.Turn)
                motionHold = MotionHoldSeconds;
            else if (intent == ContactMotion.Idle)
            {
                motionHold -= deltaTime;
                if (motionHold > 0f && pose is (Pose.Walk or Pose.Carry or Pose.Turn or Pose.TurnRight))
                {
                    AdvanceContact(pose, deltaTime, 0f);
                    return;
                }
            }
            else
                motionHold = 0f;

            Pose next = intent switch
            {
                ContactMotion.Wait when wait != null => Pose.Wait,
                ContactMotion.Swim when swim != null => Pose.Swim,
                ContactMotion.Turn when yawDegrees > 0f && turnRight != null => Pose.TurnRight,
                ContactMotion.Turn when yawDegrees <= 0f && turn != null => Pose.Turn,
                ContactMotion.Carry when carry != null => Pose.Carry,
                ContactMotion.Turn or ContactMotion.Carry or ContactMotion.Walk when walk != null => Pose.Walk,
                _ => Pose.Idle
            };
            if ((next is Pose.Walk or Pose.Carry) && intent != ContactMotion.Turn)
            {
                float stride = next == Pose.Walk && stats.runStride > 0f
                    ? Mathf.Lerp(walkStride, stats.runStride, runWeight) : walkStride;
                SampleGait(next, distance, stride, deltaTime);
                return;
            }
            float rate = 1f;
            if (intent == ContactMotion.Turn && next != Pose.Idle && deltaTime > 0f)
            {
                AnimationClip clip = poses[(int)next].GetAnimationClip();
                rate = Mathf.Abs(yawDegrees) * clip.length / (stats.TurnDegrees * deltaTime);
            }
            AdvanceContact(next, deltaTime, rate);
        }

        private void BlendRun(float speed, float walkStride, float runStride, float deltaTime)
        {
            if (!locomotionMixer.IsValid())
                return;
            float targetWeight = runStride > 0f ? Mathf.InverseLerp(walkStride / walk.length, runStride / run.length, speed) : 0f;
            float weight = Mathf.Lerp(runWeight, targetWeight, 1f - Mathf.Exp(-deltaTime / GaitBlendSeconds));
            if (Mathf.Abs(weight - targetWeight) < 0.001f)
                weight = targetWeight;
            if (weight == runWeight)
                return;
            runWeight = weight;
            locomotionMixer.SetInputWeight(0, 1f - weight);
            locomotionMixer.SetInputWeight(1, weight);
        }

        private void SampleGait(Pose next, float distance, float stride, float deltaTime)
        {
            contactGaitPhase = Mathf.Repeat(contactGaitPhase + distance / stride, 1f);
            float walkTime = contactGaitPhase * walk.length;
            if (runPlayable.IsValid())
                runPlayable.SetTime(contactGaitPhase * run.length);
            if (next == Pose.Carry)
                poses[(int)Pose.Walk].SetTime(walkTime);
            else if (carry != null)
                poses[(int)Pose.Carry].SetTime(contactGaitPhase * carry.length);
            SampleContact(next, next == Pose.Carry ? contactGaitPhase * carry.length : walkTime, deltaTime, 0f);
        }

        private void AdvanceContact(Pose next, float deltaTime, float rate) =>
            SampleContact(next, AdvanceClip(next, rate * deltaTime), deltaTime, rate);

        private float AdvanceClip(Pose slot, float step)
        {
            var playable = poses[(int)slot];
            AnimationClip clip = playable.GetAnimationClip();
            float time = (float)playable.GetTime() + step;
            return clip.isLooping ? Mathf.Repeat(time, clip.length) : Mathf.Clamp(time, 0f, clip.length);
        }

        private void SampleContact(Pose next, float seconds, float deltaTime, float rate, bool force = false,
            float blendSeconds = ContactBlendSeconds)
        {
            if (!equipped)
                force = true;
            if (next != pose && !force)
            {
                // Capture the live mix so an interrupted fade keeps the visible pose continuous.
                for (int i = 0; i < poses.Length; i++)
                    blendFrom[i] = contactMixer.GetInputWeight(i);
                contactBlendAge = 0f;
            }
            int target = (int)next;
            if (!equipped || next != pose || contactBlendAge < ContactBlendSeconds)
            {
                contactBlendAge = force ? ContactBlendSeconds : contactBlendAge + deltaTime;
                float weight = Mathf.SmoothStep(0f, 1f, contactBlendAge / blendSeconds);
                if (weight >= 1f)
                    contactBlendAge = ContactBlendSeconds;
                for (int i = 0; i < poses.Length; i++)
                {
                    Pose source = (Pose)i;
                    if (i != target && source is not (Pose.Turn or Pose.TurnRight) &&
                        contactRates[i] != 0f && contactMixer.GetInputWeight(i) > 0f && weight < 1f)
                        poses[i].SetTime(AdvanceClip(source, contactRates[i] * deltaTime));
                    contactMixer.SetInputWeight(i, Mathf.Lerp(blendFrom[i], i == target ? 1f : 0f, weight));
                }
            }
            pose = next;
            elapsed = seconds;
            equipped = true;
            contactRates[target] = rate;
            poses[target].SetTime(seconds);
            graph.Evaluate(0f);
        }

        public bool PoseCompanionWork(float progress, double started, bool contact, Vector3 target, float deltaTime,
            (float forwardDistance, float yawDegrees)? rideMotion = null)
        {
            if (rideMotion.HasValue)
                BeginRideMotion();
            else
            {
                posingRide = false;
                snailBend = 0f;
                ResetGait();
            }
            SetModelFacing(transform.rotation);
            if (IsSnail)
            {
                if (rideMotion is { } snailMotion)
                    PoseRideSnail(snailMotion.forwardDistance, snailMotion.yawDegrees, true, deltaTime);
                else
                    PoseSnail(true, deltaTime);
            }
            else
            {
                PoseCrab(progress, started, contact, deltaTime);
                if (rideMotion is { } crabMotion)
                    PlaceRideFeet(crabMotion.forwardDistance, crabMotion.yawDegrees, deltaTime);
            }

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
            if (posingRide)
            {
                posingRide = false;
                snailBend = 0f;
                ResetGait();
            }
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

        public void PoseRideMotion(float forwardDistance, float yawDegrees, float deltaTime)
        {
            BeginRideMotion();
            SetModelFacing(transform.rotation);
            strokeStart = double.NegativeInfinity;
            repeating = false;
            if (IsSnail)
                PoseRideSnail(forwardDistance, yawDegrees, false, deltaTime);
            else
            {
                Sample(Pose.Idle, pose == Pose.Idle ? Mathf.Repeat(elapsed + deltaTime, idle.length) : 0f);
                PlaceRideFeet(forwardDistance, yawDegrees, deltaTime);
            }
        }

        private void BeginRideMotion()
        {
            if (posingRide)
                return;
            posingRide = true;
            ResetGait();
            rideGlideWeight = rideRestTime = 0f;
            if (IsSnail && !rideSuctionMixer.IsValid())
                ConfigureRideSuction();
        }

        private void ConfigureRideSuction()
        {
            Transform root = rig.transform;
            Transform[] bones = root.GetComponentsInChildren<Transform>(true);
            snailNeck = Array.Find(bones, bone => bone.name == "Spine.02");
            snailHead = Array.Find(bones, bone => bone.name == "Head");
            snailTail = Array.Find(bones, bone => bone.name == "Spine.04");

            // The generic clip bindings are relative to the Animator, even when this rig is nested under the rider.
            var mask = new AvatarMask { transformCount = bones.Length };
            for (int i = 0; i < bones.Length; i++)
            {
                Transform bone = bones[i];
                string path = string.Empty;
                for (Transform part = bone; part != root; part = part.parent)
                    path = path.Length == 0 ? part.name : part.name + "/" + path;
                mask.SetTransformPath(i, path);
                mask.SetTransformActive(i, bone != snailHead && !bone.IsChildOf(snailHead));
            }
            rideGlide = AnimationClipPlayable.Create(graph, walk);
            rideGlide.SetSpeed(0d);
            rideRest = AnimationClipPlayable.Create(graph, idle);
            rideRest.SetSpeed(0d);
            rideBaseMixer = AnimationMixerPlayable.Create(graph, 2);
            rideBaseMixer.ConnectInput(0, rideRest, 0, 1f);
            rideBaseMixer.ConnectInput(1, rideGlide, 0, 0f);
            rideSuctionGlide = AnimationClipPlayable.Create(graph, walk);
            rideSuctionGlide.SetSpeed(0d);
            rideSuctionMixer = AnimationLayerMixerPlayable.Create(graph, 2);
            rideSuctionMixer.ConnectInput(1, rideSuctionGlide, 0, 0f);
            rideSuctionMixer.SetLayerMaskFromAvatarMask(1, mask);
            Destroy(mask);
        }

        private void PlaceRideFeet(float forwardDistance, float yawDegrees, float deltaTime)
        {
            Vector3 translation = transform.forward * forwardDistance;
            float yawRadians = yawDegrees * Mathf.Deg2Rad;
            foreach (var leg in legs)
                leg.PlaceRide(modelOrientation, translation, yawRadians, transform.up, deltaTime);
        }

        private void PoseRideSnail(float forwardDistance, float yawDegrees, bool sucking, float deltaTime)
        {
            float turnDistance = Mathf.Abs(yawDegrees) * Mathf.Deg2Rad * RideSnailTurnRadius;
            float distance = forwardDistance + Mathf.Sign(forwardDistance) * turnDistance;
            bool moving = Mathf.Abs(distance) > 0.0001f;
            if (moving)
            {
                gaitPhase = Mathf.Repeat(gaitPhase + distance / SnailStride, 1f);
                float glideTime = gaitPhase * walk.length;
                rideGlide.SetTime(glideTime);
                rideSuctionGlide.SetTime(glideTime);
            }
            // The glide overlays the body while moving and fades into the full suction pose at rest.
            rideGlideWeight = moving ? 1f : Mathf.MoveTowards(rideGlideWeight, 0f, deltaTime / RideSnailRestBlend);
            float glideWeight = Mathf.SmoothStep(0f, 1f, rideGlideWeight);
            rideRestTime = Mathf.Repeat(rideRestTime + deltaTime, idle.length);
            rideRest.SetTime(rideRestTime);
            rideBaseMixer.SetInputWeight(0, 1f - glideWeight);
            rideBaseMixer.SetInputWeight(1, glideWeight);
            rideSuctionMixer.SetInputWeight(1, glideWeight);
            if (sucking || FinishingSuction)
                PoseSnail(sucking, deltaTime, riding: true);
            else
                SampleRideSnailMotion();

            float targetBend = Mathf.Clamp(yawDegrees / deltaTime * RideSnailBendPerYawRate,
                -RideSnailMaxBend, RideSnailMaxBend);
            snailBend = Mathf.MoveTowards(snailBend, targetBend, RideSnailBendSpeed * deltaTime);
            snailNeck.rotation = Quaternion.AngleAxis(snailBend * 0.55f, transform.up) * snailNeck.rotation;
            snailHead.rotation = Quaternion.AngleAxis(snailBend * 0.45f, transform.up) * snailHead.rotation;
            snailTail.rotation = Quaternion.AngleAxis(-snailBend * 0.35f, transform.up) * snailTail.rotation;
        }

        private void SampleRideSnailMotion()
        {
            if (rideGlideWeight > 0f)
                Sample(Pose.Walk, gaitPhase * walk.length, riding: true);
            else
                Sample(Pose.Idle, rideRestTime, riding: true);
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
            private Quaternion plantedRotation;
            private float previousPhase = 1f;
            private float rideGait;
            private Vector3 rideHeading;

            public float RidePhase => Mathf.Repeat(rideGait + phaseOffset, 1f);

            public CrabLeg(Transform upper, Transform lower, Transform foot, Transform model, float phaseOffset)
            {
                this.upper = upper;
                this.lower = lower;
                this.foot = foot;
                rest = model.InverseTransformPoint(foot.position);
                this.phaseOffset = phaseOffset;
            }

            public void Reset()
            {
                previousPhase = 1f;
                rideGait = 0f;
                rideHeading = Vector3.zero;
            }

            public void PlaceRide(Transform model, Vector3 translation, float yawRadians, Vector3 up, float deltaTime)
            {
                Vector3 offset = model.TransformPoint(rest) - model.position;
                Vector3 movement = translation + yawRadians * Vector3.Cross(Vector3.up, offset);
                float distance = movement.magnitude;
                bool crossedCycle = false;
                if (distance > 0.0001f)
                {
                    float nextGait = rideGait + distance / CrabStride;
                    crossedCycle = Mathf.Floor(nextGait + phaseOffset) > Mathf.Floor(rideGait + phaseOffset);
                    rideGait = Mathf.Repeat(nextGait, 1f);
                    rideHeading = movement / distance;
                }
                if (rideHeading != Vector3.zero)
                    Place(model, rideHeading, up, rideGait, Mathf.Clamp01(distance / deltaTime), crossedCycle);
            }

            public void Place(Transform model, Vector3 heading, Vector3 up, float gait, float? rideLiftWeight = null,
                bool crossedCycle = false)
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
                    if (crossedCycle || previousPhase > Stance || phase < previousPhase)
                    {
                        planted = pad + heading * (lead - phase * CrabStride);
                        plantedRotation = foot.rotation;
                    }
                    target = planted;
                }
                else
                {
                    float swing = (phase - Stance) / (1f - Stance);
                    float lift = rideLiftWeight is float weight ? RideCrabStepLift * weight * Mathf.Sin(swing * Mathf.PI)
                        : Mathf.Max(0f, Vector3.Dot(foot.position - pad, up));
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
                Quaternion padRotation = rideLiftWeight.HasValue && phase <= Stance ? plantedRotation : foot.rotation;
                upper.rotation = Quaternion.FromToRotation(lower.position - hip, knee - hip) * upper.rotation;
                lower.rotation = Quaternion.FromToRotation(foot.position - lower.position,
                    hip + axis * reach - lower.position) * lower.rotation;
                foot.rotation = padRotation;
            }
        }

        internal void PoseSnail(bool sucking, float deltaTime, bool riding = false)
        {
            if (sucking)
            {
                if (pose is not (Pose.Start or Pose.Loop))
                    Sample(Pose.Start, 0f, riding);
                else if (pose == Pose.Start && elapsed + deltaTime >= start.length)
                    Sample(Pose.Loop, Mathf.Repeat(elapsed + deltaTime - start.length, loop.length), riding);
                else
                    Sample(pose, pose == Pose.Start ? elapsed + deltaTime : Mathf.Repeat(elapsed + deltaTime, loop.length),
                        riding);
            }
            else if (pose is Pose.Start or Pose.Loop)
                BeginRelease(riding);
            else if (pose == Pose.Stop && elapsed + deltaTime < stop.length)
                SampleRelease(elapsed + deltaTime, riding);
            else if (riding)
                SampleRideSnailMotion();
            else
                PoseRest(deltaTime);
        }

        private void BeginRelease(bool riding = false)
        {
            // Keep the last sampled pose frozen as the blend source.
            releaseSource = pose;
            releaseSourceTime = elapsed;
            DisconnectRideSuctionSource();
            graph.Connect(poses[(int)pose], 0, releaseMixer, 0);
            SampleRelease(0f, riding);
        }

        private void SampleRelease(float seconds, bool riding = false)
        {
            float weight = Mathf.SmoothStep(0f, 1f, seconds / SuctionReleaseBlend);
            releaseMixer.SetInputWeight(0, 1f - weight);
            releaseMixer.SetInputWeight(1, weight);
            Evaluate(Pose.Stop, seconds, riding);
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

        private void Sample(Pose next, float seconds, bool riding = false)
        {
            if (UsesContactRig)
            {
                SampleContact(next, seconds, 0f, 1f, force: true);
                return;
            }
            if (pose == Pose.Stop && next != Pose.Stop)
                DisconnectReleaseSource();
            Evaluate(next, seconds, riding);
        }

        private void DisconnectRideSuctionSource()
        {
            if (rideSuctionMixer.IsValid() && rideSuctionMixer.GetInput(0).IsValid())
                graph.Disconnect(rideSuctionMixer, 0);
        }

        private void DisconnectReleaseSource()
        {
            if (releaseMixer.IsValid() && releaseMixer.GetInput(0).IsValid())
                graph.Disconnect(releaseMixer, 0);
        }

        private void Evaluate(Pose next, float seconds, bool riding)
        {
            pose = next;
            equipped = true;
            elapsed = seconds;
            Playable source = next == Pose.Stop ? releaseMixer : poses[(int)next];
            if (riding && next is (Pose.Start or Pose.Loop or Pose.Stop))
            {
                if (!rideSuctionMixer.GetInput(0).Equals(source))
                {
                    DisconnectRideSuctionSource();
                    rideSuctionMixer.ConnectInput(0, source, 0, 1f);
                }
                source = rideSuctionMixer;
            }
            else
            {
                DisconnectRideSuctionSource();
                if (riding)
                    source = rideBaseMixer;
            }
            if (!output.GetSourcePlayable().Equals(source))
                output.SetSourcePlayable(source);
            poses[(int)next].SetTime(seconds);
            graph.Evaluate(0f);
        }
    }
}
