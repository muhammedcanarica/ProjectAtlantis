using System;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    public enum NerisiClip
    {
        Idle, Walk, Run, Swim, FastSwim, SwimIdle, Turn,
        CrabHold, CrabDig, SnailHold, SnailSuction, Equip, Release,
        Wave, Cheer, Surprise, Anger, Sad, Dance
    }

    public enum NerisiExpression { Neutral, Happy, Surprised, Angry, Sad }

    [DefaultExecutionOrder(-100)] // Stabilize the sampled body before DiverViewModel solves the hands.
    [DisallowMultipleComponent]
    public sealed class NerisiMotion : MonoBehaviour
    {
        public const string EquipmentLayer = "Equipment";
        public const string StrideParameter = "StrideRate";
        public const string BiteParameter = "BitePhase";

        private const float Fade = 0.16f;
        private static readonly int Stride = Animator.StringToHash(StrideParameter);
        private static readonly int Bite = Animator.StringToHash(BiteParameter);
        private static readonly NerisiClip[] Clips = (NerisiClip[])Enum.GetValues(typeof(NerisiClip));
        private static readonly int[] BaseStates = Array.ConvertAll(Clips, clip => Animator.StringToHash("Base Layer." + clip));
        private static readonly int[] GearStates = Array.ConvertAll(Clips, clip => Animator.StringToHash(EquipmentLayer + "." + clip));

        [SerializeField] private Animator rig;
        [SerializeField] private SkinnedMeshRenderer eyes;
        [SerializeField] private Transform hips, leftThigh, leftShin, leftFoot, rightThigh, rightShin, rightFoot;
        [SerializeField] private Transform leftMiddle, leftThumb, leftIndex, leftOuter, rightMiddle, rightThumb, rightIndex, rightOuter;
        [SerializeField] private float eyeHeight = 0.948f;
        [SerializeField] private string[] expressions = { "Mutlu", "Şaşkın", "Kızgın", "Üzgün" };

        private NerisiClip current, gear;
        private NerisiClip? preview, social;
        private NerisiExpression? expression;
        private float socialEnds, releaseEnds, lastHeading, turnCooldown;
        private bool wasHolding, yawReady, movingOnLand;
        private int equipmentLayer, plantGeneration;
        private readonly int[] shape = new int[4];
        private FootPlant leftPlant, rightPlant;
        private AnimatorUpdateMode originalUpdateMode;
        private Transform motionRoot;
        private Vector3 restRoot, sampledPosition;
        private Quaternion restRotation, sampledRotation;
        private bool restoreRoot;

        internal Camera LocalEye { get; set; }
        internal bool IsLocalSwimPose => restoreRoot;

        public float EyeHeight => eyeHeight;
        public Transform Hips => hips;
        public Transform LeftThigh => leftThigh;
        public Transform LeftShin => leftShin;
        public Transform LeftFoot => leftFoot;
        public Transform RightThigh => rightThigh;
        public Transform RightShin => rightShin;
        public Transform RightFoot => rightFoot;
        public NerisiClip CurrentClip => current;
        public bool IsPreviewing => preview.HasValue;
        public NerisiClip? PreviewClip => preview;
        public float PreviewPhase => Mathf.Clamp01(rig.GetCurrentAnimatorStateInfo(0).normalizedTime);
        public bool IsSocial => social.HasValue && Time.time < socialEnds;

        public void Configure(Animator animator, SkinnedMeshRenderer eyeMesh, Transform pelvis,
            Transform[] leftLeg, Transform[] rightLeg, Transform[] leftDigits, Transform[] rightDigits, float height)
        {
            rig = animator;
            eyes = eyeMesh;
            hips = pelvis;
            (leftThigh, leftShin, leftFoot) = (leftLeg[0], leftLeg[1], leftLeg[2]);
            (rightThigh, rightShin, rightFoot) = (rightLeg[0], rightLeg[1], rightLeg[2]);
            (leftMiddle, leftThumb, leftIndex, leftOuter) = (leftDigits[0], leftDigits[1], leftDigits[2], leftDigits[3]);
            (rightMiddle, rightThumb, rightIndex, rightOuter) = (rightDigits[0], rightDigits[1], rightDigits[2], rightDigits[3]);
            eyeHeight = height;
        }

        internal (Transform Middle, Transform Thumb, Transform Index, Transform Outer) Fingers(bool right) =>
            right ? (rightMiddle, rightThumb, rightIndex, rightOuter) : (leftMiddle, leftThumb, leftIndex, leftOuter);

        private void Awake()
        {
            originalUpdateMode = rig.updateMode;
            motionRoot = hips.parent; // The FBX Root bone owns the authored swimming rise and pitch.
            restRoot = transform.InverseTransformPoint(motionRoot.position);
            restRotation = Quaternion.Inverse(transform.rotation) * motionRoot.rotation;
            equipmentLayer = rig.GetLayerIndex(EquipmentLayer);
            for (int i = 0; i < shape.Length; i++)
                shape[i] = FindExpression(eyes.sharedMesh, expressions[i]);
            leftPlant = new FootPlant(leftThigh, leftShin, leftFoot);
            rightPlant = new FootPlant(rightThigh, rightShin, rightFoot);
            rig.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        }

        public static int FindExpression(Mesh mesh, string name)
        {
            for (int i = 0; i < mesh.blendShapeCount; i++)
            {
                string channel = mesh.GetBlendShapeName(i);
                if (channel == name || channel.EndsWith("." + name, StringComparison.Ordinal))
                    return i;
            }
            return -1;
        }

        public static bool IsLoop(NerisiClip clip) => clip is NerisiClip.Idle or NerisiClip.Walk or NerisiClip.Run
            or NerisiClip.Swim or NerisiClip.FastSwim or NerisiClip.SwimIdle or NerisiClip.CrabHold
            or NerisiClip.SnailHold or NerisiClip.SnailSuction or NerisiClip.Dance;

        public static int State(NerisiClip clip) => BaseStates[(int)clip];

        internal void Tick(bool submerged, Vector3 velocity, bool sprint, bool riding, float heading)
        {
            if (preview.HasValue)
                return;

            Vector3 horizontal = Vector3.ProjectOnPlane(velocity, Vector3.up);
            float speed = horizontal.magnitude;
            bool moving = (submerged ? velocity.magnitude : speed) > 0.16f;
            float turn = yawReady ? Mathf.Abs(Mathf.DeltaAngle(lastHeading, heading)) : 0f;
            yawReady = true;
            lastHeading = heading;
            movingOnLand = moving && !submerged && !riding;
            NerisiClip next;
            if (riding)
                next = NerisiClip.Idle;
            else if (IsSocial)
                next = social.Value;
            else if (submerged)
                next = moving ? (sprint ? NerisiClip.FastSwim : NerisiClip.Swim) : NerisiClip.SwimIdle;
            else if (moving)
                next = sprint ? NerisiClip.Run : NerisiClip.Walk;
            else
                next = NerisiClip.Idle;

            if (next == NerisiClip.Idle && !riding && (turn > 12f || current == NerisiClip.Turn && Time.time < turnCooldown))
            {
                if (current != NerisiClip.Turn)
                    turnCooldown = Time.time + 0.55f;
                next = NerisiClip.Turn;
            }
            if (next == NerisiClip.Walk || next == NerisiClip.Run)
            {
                // Adjust cadence in the visual layer as the controller accelerates or slows.
                float cycleDistance = eyeHeight * transform.lossyScale.y * (next == NerisiClip.Run ? 0.82f : 0.64f);
                float seconds = next == NerisiClip.Run ? 28f / 24f : 36f / 24f;
                rig.SetFloat(Stride, Mathf.Clamp(speed * seconds / Mathf.Max(0.2f, cycleDistance), 0.38f, 3.35f),
                    0.13f, Time.deltaTime);
            }
            SwitchBase(next);
        }

        private void SwitchBase(NerisiClip next, bool restart = false)
        {
            if (next == current && !restart)
                return;
            current = next;
            plantGeneration++;
            rig.CrossFadeInFixedTime(State(next), Fade, 0, 0f);
        }

        internal void PoseEquipment(AtlanteanCharacter.Arms pose, float stroke, bool allowRelease)
        {
            if (preview.HasValue || equipmentLayer < 0)
                return;
            var next = pose switch
            {
                AtlanteanCharacter.Arms.HoldCrab => NerisiClip.CrabHold,
                AtlanteanCharacter.Arms.DigCrab => NerisiClip.CrabDig,
                AtlanteanCharacter.Arms.HoldSnail or AtlanteanCharacter.Arms.Carry => NerisiClip.SnailHold,
                AtlanteanCharacter.Arms.SuckSnail => NerisiClip.SnailSuction,
                AtlanteanCharacter.Arms.Equip => NerisiClip.Equip,
                _ => NerisiClip.Idle
            };
            if (next == NerisiClip.CrabDig)
            {
                const float mark = ExcavationTool.ShovelBiteProgress;
                rig.SetFloat(Bite, stroke <= mark
                    ? Mathf.Lerp(0, 0.4f, Mathf.InverseLerp(0, mark, stroke))
                    : Mathf.Lerp(0.4f, 1, Mathf.InverseLerp(mark, 1, stroke)));
            }
            bool holding = next != NerisiClip.Idle;
            if (!allowRelease)
                releaseEnds = 0;
            if (wasHolding && !holding && !IsSocial && allowRelease)
                releaseEnds = Time.time + 0.72f;
            wasHolding = holding;
            if (!holding && Time.time < releaseEnds && !IsSocial)
                next = NerisiClip.Release;

            float weight = rig.GetLayerWeight(equipmentLayer);
            if (next != NerisiClip.Idle && next != gear)
            {
                if (weight < 0.01f)
                    rig.Play(GearStates[(int)next], equipmentLayer, 0f);
                else
                    rig.CrossFadeInFixedTime(GearStates[(int)next], Fade, equipmentLayer, 0f);
            }
            gear = next;
            rig.SetLayerWeight(equipmentLayer,
                Mathf.MoveTowards(weight, gear == NerisiClip.Idle ? 0f : 1f, Time.deltaTime / Fade));
        }

        public void PlaySocial(NerisiClip clip, float duration)
        {
            if ((int)clip < (int)NerisiClip.Wave || (int)clip > (int)NerisiClip.Dance)
                throw new ArgumentOutOfRangeException(nameof(clip));
            social = clip;
            socialEnds = Time.time + duration;
            SwitchBase(clip, true);
        }

        public void Preview(NerisiClip? clip)
        {
            preview = clip;
            if (equipmentLayer >= 0)
                rig.SetLayerWeight(equipmentLayer, 0f);
            rig.updateMode = clip.HasValue ? AnimatorUpdateMode.UnscaledTime : originalUpdateMode;
            rig.SetFloat(Stride, 1f);
            social = null;
            if (clip.HasValue)
            {
                current = clip.Value;
                rig.Play(State(current), 0, 0f);
            }
            else
            {
                current = NerisiClip.Idle;
                gear = NerisiClip.Idle;
                rig.CrossFadeInFixedTime(State(current), Fade, 0, 0f);
            }
            plantGeneration++;
        }

        public void SetExpression(NerisiExpression? value) => expression = value;

        internal void AfterAnimation(bool mounted, float lookDown)
        {
            if (!mounted && lookDown > 0.82f && (IsLocalSwimPose || current == NerisiClip.Idle))
            {
                // As the view approaches vertical, keep the toes beyond the tunic and to either side of the aim.
                float amount = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 0.98f, lookDown));
                float forward = IsLocalSwimPose ? 0.145f : 0.105f;
                leftPlant.Offset(transform.TransformVector(new Vector3(-0.026f, 0, forward)) * amount);
                rightPlant.Offset(transform.TransformVector(new Vector3(0.026f, 0, forward)) * amount);
            }
            if (!movingOnLand || preview.HasValue || IsSocial || mounted ||
                current is not (NerisiClip.Walk or NerisiClip.Run) || rig.IsInTransition(0))
            {
                leftPlant.Clear();
                rightPlant.Clear();
                return;
            }
            float phase = rig.GetCurrentAnimatorStateInfo(0).normalizedTime;
            float stance = current == NerisiClip.Run ? 0.40f : 0.61f;
            leftPlant.Solve(phase, stance, plantGeneration);
            rightPlant.Solve(phase + 0.5f, stance, plantGeneration);
        }

        private void Update() => RestoreSwimRoot();

        private void OnDisable()
        {
            RestoreSwimRoot();
            LocalEye = null;
        }

        private void RestoreSwimRoot()
        {
            if (!restoreRoot)
                return;
            motionRoot.SetLocalPositionAndRotation(sampledPosition, sampledRotation);
            restoreRoot = false;
        }

        private void StabilizeSwimRoot()
        {
            if (LocalEye == null)
                return;

            static bool WaterPose(int state) => state == State(NerisiClip.Swim) ||
                state == State(NerisiClip.FastSwim) || state == State(NerisiClip.SwimIdle);

            // Use the sampled motion on both sides of a crossfade, including the last swim frame as we surface.
            if (!WaterPose(rig.GetCurrentAnimatorStateInfo(0).fullPathHash) &&
                (!rig.IsInTransition(0) || !WaterPose(rig.GetNextAnimatorStateInfo(0).fullPathHash)))
                return;

            sampledPosition = motionRoot.localPosition;
            sampledRotation = motionRoot.localRotation;
            restoreRoot = true;

            // The third-person clips lift Root by 84 cm and tip it up to 75 degrees.
            // Under a fixed eye camera, keep the body near its bind origin and let the limbs still stroke/kick.
            Vector3 rise = transform.InverseTransformPoint(motionRoot.position) - restRoot;
            rise.y *= 0.075f;
            float lookDown = -LocalEye.transform.forward.y;
            float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.68f, 0.98f, lookDown));
            // As the optical axis points down, the collar and front of the tunic recede beneath it.
            rise.z -= 0.075f * steep;
            Quaternion turn = Quaternion.Inverse(transform.rotation) * motionRoot.rotation *
                Quaternion.Inverse(restRotation);
            Vector3 angles = turn.eulerAngles;
            angles.x = Mathf.DeltaAngle(0f, angles.x) * 0.09f - 11f * steep;
            motionRoot.SetPositionAndRotation(transform.TransformPoint(restRoot + rise),
                transform.rotation * Quaternion.Euler(angles) * restRotation);
        }

        private void LateUpdate()
        {
            StabilizeSwimRoot();
            if (!expression.HasValue)
                return;
            for (int i = 0; i < shape.Length; i++)
                if (shape[i] >= 0)
                    eyes.SetBlendShapeWeight(shape[i], i + 1 == (int)expression.Value ? 100f : 0f);
        }

        private sealed class FootPlant
        {
            private readonly Transform thigh, shin, foot;
            private Vector3 locked;
            private int generation, cycle = int.MinValue;
            private float releasePhase;

            public FootPlant(Transform thigh, Transform shin, Transform foot)
            {
                this.thigh = thigh;
                this.shin = shin;
                this.foot = foot;
            }

            public void Clear() => cycle = int.MinValue;

            public void Solve(float time, float stance, int poseGeneration)
            {
                int step = Mathf.FloorToInt(time);
                float phase = time - step;
                if (step != cycle || poseGeneration != generation)
                {
                    if (phase >= stance)
                        return;
                    locked = foot.position;
                    cycle = step;
                    generation = poseGeneration;
                    releasePhase = stance;
                }

                Vector3 ankle = foot.position;
                Vector3 anchor = new(locked.x, ankle.y, locked.z);
                float reach = Vector3.Distance(thigh.position, shin.position) + Vector3.Distance(shin.position, ankle);
                // Release into the swing early when the compact leg uses its reach.
                // Horizontal catch-up happens with the boot lifted, following the authored swing.
                if (releasePhase > phase && (anchor - ankle).sqrMagnitude > reach * reach * 0.04f &&
                    (anchor - thigh.position).sqrMagnitude > reach * reach * 0.998f)
                    releasePhase = phase;
                float release = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(releasePhase, releasePhase + 0.16f, phase));
                if (release >= 1f)
                    return;
                Vector3 target = Vector3.Lerp(anchor, ankle, release);
                target.y += Mathf.Sin(Mathf.PI * release) * reach * 0.14f;
                Offset(target - ankle);
            }

            public void Offset(Vector3 offset)
            {
                Vector3 a = thigh.position, b = shin.position, c = foot.position;
                float first = (b - a).magnitude, second = (c - b).magnitude;
                Vector3 delta = c + offset - a;
                float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(first - second) + 0.001f, first + second - 0.002f);
                Vector3 direction = delta.normalized;
                Vector3 pole = Vector3.ProjectOnPlane(b - a, direction).normalized;
                if (pole.sqrMagnitude < 0.01f || direction.sqrMagnitude < 0.5f)
                    return;
                float along = (first * first - second * second + distance * distance) / (2f * distance);
                float height = Mathf.Sqrt(Mathf.Max(0f, first * first - along * along));
                Vector3 knee = a + direction * along + pole * height;
                Quaternion shoe = foot.rotation;
                thigh.rotation = Quaternion.FromToRotation(b - a, knee - a) * thigh.rotation;
                shin.rotation = Quaternion.FromToRotation(foot.position - shin.position, a + direction * distance - shin.position) *
                    shin.rotation;
                foot.rotation = shoe;
            }
        }
    }
}
