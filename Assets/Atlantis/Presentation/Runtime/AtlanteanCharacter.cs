using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class AtlanteanCharacter : MonoBehaviour
    {
        public enum Arms { Free, HoldCrab, DigCrab, HoldSnail, SuckSnail, Equip, Carry, Wave }

        public const string StrokeTime = "StrokeTime";
        private const float ArmBlendSeconds = 0.18f;
        private const int ArmsLayer = 1;
        // The held creature sits in the lower right of the view at every pitch, so it never covers the aim point.
        internal const float HoldViewportX = 0.66f, HoldViewportY = 0.27f;
        // Depth per metre of creature size keeps each level at a similar screen size; limits keep it within arm reach.
        private const float HoldDepthPerSpan = 2f, MinHoldDepth = 0.32f, MaxHoldDepth = 0.5f;
        // The body leans toward the dig point; the claw or funnel turns the rest of the way.
        private const float MaxBodyPitch = 35f, MinBodyPitch = -10f;
        private const float RestAimShare = 0.6f, MaxCrabAim = 90f, MaxSnailAim = 90f;
        private const float StrikeLunge = 0.10f;
        // Both hands cup the flanks from below: palms tilted from straight up toward the body.
        private const float PalmTilt = 50f, HandOutset = 0.3f;
        // The authored hold keeps the hand's bend on the forearm; only forearm roll turns the palm, within this range.
        private const float MaxForearmRoll = 80f;
        private static readonly int StrokeTimeHash = Animator.StringToHash(StrokeTime);
        private static readonly int[] ArmStates =
        {
            State("Arms.Free"), State("Arms.HoldCrab"), State("Arms.DigCrab"), State("Arms.HoldSnail"),
            State("Arms.SuckSnail"), State("Arms.Equip"), State("Arms.Carry"), State("Arms.Wave")
        };
        private static readonly int Idle = State("Base Layer.Idle"), Walk = State("Base Layer.Walk"),
            Swim = State("Base Layer.Swim"), SwimIdle = State("Base Layer.SwimIdle");

        [SerializeField] private Animator rig;
        [SerializeField] private Transform chestAnchor, leftGrip, rightGrip;
        [SerializeField] private GameObject bubble;
        [SerializeField] private Transform[] accessorySockets;
        [SerializeField] private float eyeOffset, waveDuration;
        // Hips height above the sitting surface in bind-pose metres; each character prefab sets its own.
        [SerializeField, Min(0f)] private float seatClearance = 0.09f;

        private Arm left, right;
        private int locomotion;
        private Arms arms;
        private Transform aimedJoint;
        private Quaternion unsteeredRotation;
        private float waveEnds = float.NegativeInfinity;

        public Animator Rig => rig;
        public Transform ChestAnchor => chestAnchor;
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public GameObject Bubble => bubble;
        public float EyeOffset => eyeOffset;
        public float SeatClearance => seatClearance;
        internal bool IsWaving => Time.time < waveEnds;

        public void Configure(Animator animator, Transform anchor, Transform leftHandGrip, Transform rightHandGrip,
            GameObject oxygenBubble, Transform[] sockets, float eyeForwardOffset, float waveSeconds)
        {
            rig = animator;
            chestAnchor = anchor;
            leftGrip = leftHandGrip;
            rightGrip = rightHandGrip;
            bubble = oxygenBubble;
            accessorySockets = sockets;
            eyeOffset = eyeForwardOffset;
            waveDuration = waveSeconds;
        }

        private static int State(string name) => Animator.StringToHash(name);

        private void Awake()
        {
            left = new Arm(leftGrip, Finger(HumanBodyBones.LeftMiddleProximal), Finger(HumanBodyBones.LeftThumbProximal),
                Finger(HumanBodyBones.LeftIndexProximal), Finger(HumanBodyBones.LeftLittleProximal), false);
            right = new Arm(rightGrip, Finger(HumanBodyBones.RightMiddleProximal), Finger(HumanBodyBones.RightThumbProximal),
                Finger(HumanBodyBones.RightIndexProximal), Finger(HumanBodyBones.RightLittleProximal), true);

            Transform Finger(HumanBodyBones bone) => rig != null && rig.isHuman ? rig.GetBoneTransform(bone) : null;
        }

        public void SetLocomotion(bool submerged, bool moving)
        {
            int next = submerged ? (moving ? Swim : SwimIdle) : (moving ? Walk : Idle);
            if (next != locomotion)
            {
                rig.CrossFadeInFixedTime(next, 0.16f, 0);
                locomotion = next;
            }
        }

        public void SetArms(Arms pose, float stroke = 0f)
        {
            if (pose == Arms.DigCrab)
                rig.SetFloat(StrokeTimeHash, stroke);
            float weight = rig.GetLayerWeight(ArmsLayer);
            if (pose != arms && pose != Arms.Free)
            {
                if (weight <= 0f)
                    rig.Play(ArmStates[(int)pose], ArmsLayer, 0f);
                else
                    rig.CrossFadeInFixedTime(ArmStates[(int)pose], ArmBlendSeconds, ArmsLayer);
            }
            arms = pose;
            rig.SetLayerWeight(ArmsLayer,
                Mathf.MoveTowards(weight, pose == Arms.Free ? 0f : 1f, Time.deltaTime / ArmBlendSeconds));
        }

        public void PlayWave()
        {
            waveEnds = Time.time + waveDuration;
            if (arms == Arms.Wave)
                rig.Play(ArmStates[(int)Arms.Wave], ArmsLayer, 0f);
            else
                SetArms(Arms.Wave);
        }

        internal void RestoreToolPose()
        {
            if (aimedJoint != null)
                aimedJoint.localRotation = unsteeredRotation;
            aimedJoint = null;
        }

        // Camera-relative hold: frame the creature in the lower right, lean it toward the dig point, cup both palms
        // on its lower flanks and solve the arms to them. The working joint turns toward the target.
        internal void Hold(CreatureToolVisual tool, Camera camera, bool hasTarget, Vector3 target,
            bool working, float strikeReach, float lift = 0f)
        {
            bool snail = tool.IsSnail;
            Transform view = camera.transform;
            Transform root = tool.transform;

            Vector3 anchor = camera.ViewportToWorldPoint(new Vector3(HoldViewportX, HoldViewportY,
                Mathf.Clamp(tool.HoldSpan * HoldDepthPerSpan, MinHoldDepth, MaxHoldDepth)));
            Vector3 toTarget = hasTarget ? target - anchor : view.forward;
            Vector3 flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            // Looking straight down the target is under the hold; keep the creature facing away from the diver.
            if (flat.sqrMagnitude < 0.04f * toTarget.sqrMagnitude)
                flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            float pitch = Mathf.Atan2(-toTarget.y, Vector3.ProjectOnPlane(toTarget, Vector3.up).magnitude) * Mathf.Rad2Deg;
            root.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(Mathf.Clamp(pitch, MinBodyPitch, MaxBodyPitch), 0f, 0f);
            tool.SetModelFacing(root.rotation);
            root.position = anchor - root.TransformVector(tool.HoldCenter) + Vector3.up * lift;

            float handWidth = Mathf.Max(left.HandWidth, right.HandWidth);
            tool.SetGripSpacing(0.55f * handWidth, HandOutset * handWidth);
            // A positive roll about the body axis turns up toward -x, so the left palm takes the negative tilt.
            Vector3 leftPalm = Quaternion.AngleAxis(-PalmTilt, root.forward) * root.up;
            Vector3 rightPalm = Quaternion.AngleAxis(PalmTilt, root.forward) * root.up;

            Transform tip = tool.EffectSocket;
            if (hasTarget && strikeReach > 0f)
                root.position += Vector3.ClampMagnitude(target - tip.position, StrikeLunge) * strikeReach;
            // Keep both palms on the supports: translate the creature toward the shoulders until both arms reach.
            for (int i = 0; i < 6; i++)
            {
                root.position += left.ReachCorrection(tool.LeftGrip.position);
                root.position += right.ReachCorrection(tool.RightGrip.position);
            }

            // The claw arm carries both jaws; the snail's funnel pivots on its own joint.
            Transform joint = snail ? tip.parent : tip.parent.parent.parent;
            aimedJoint = joint;
            unsteeredRotation = joint.localRotation;
            if (hasTarget)
            {
                float share = snail ? (working ? 1f : RestAimShare) : Mathf.Lerp(RestAimShare, 1f, strikeReach);
                Vector3 axis = snail ? tip.forward : tip.position - joint.position;
                Vector3 goal = target - (snail ? tip.position : joint.position);
                if (axis.sqrMagnitude > 0.000001f && goal.sqrMagnitude > 0.000001f)
                    joint.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(axis, goal),
                        (snail ? MaxSnailAim : MaxCrabAim) * share) * joint.rotation;
            }

            // Elbows hang down and out so the forearms meet only at the cupped hands.
            Vector3 leftPole = -transform.up - 0.7f * transform.right, rightPole = -transform.up + 0.7f * transform.right;
            left.Solve(tool.LeftGrip.position, leftPole, leftPalm, MaxForearmRoll);
            right.Solve(tool.RightGrip.position, rightPole, rightPalm, MaxForearmRoll);
        }

        private struct Arm
        {
            private readonly Transform upper, forearm, hand, index, little;
            private readonly Vector3 gripOffset;
            private readonly Vector3 palmAxis;

            public Arm(Transform grip, Transform middle, Transform thumb, Transform indexFinger, Transform littleFinger, bool rightSide)
            {
                hand = grip.parent;
                forearm = hand.parent;
                upper = forearm.parent;
                gripOffset = grip.localPosition;
                index = indexFinger;
                little = littleFinger;
                palmAxis = Vector3.zero;
                if (middle == null || thumb == null)
                    return;
                // Finger and thumb roots are rigid children of the hand, so the palm axes hold in any animated pose.
                Vector3 fingers = hand.InverseTransformPoint(middle.position).normalized;
                Vector3 thumbSide = hand.InverseTransformPoint(thumb.position).normalized;
                // In the humanoid T-pose palms face down with thumbs forward, which fixes the cross-product sign per side.
                Vector3 palm = Vector3.Cross(fingers, thumbSide) * (rightSide ? 1f : -1f);
                palmAxis = palm.normalized;
            }

            public Vector3 Shoulder => upper.position;
            private float UpperLength => Vector3.Distance(upper.position, forearm.position);
            private float LowerLength => Vector3.Distance(forearm.position, hand.position);
            private float MaxReach => UpperLength + LowerLength - 0.002f;
            private Vector3 WristOffset(Quaternion wrist) => wrist * Vector3.Scale(hand.lossyScale, gripOffset);
            public float HandWidth => index != null && little != null ? 1.3f * Vector3.Distance(index.position, little.position) : 0.08f;

            // Predict reach with a straight wrist: clip poses such as Equip bend the hand far off the forearm.
            public Vector3 ReachCorrection(Vector3 grip)
            {
                Vector3 step = grip - Shoulder;
                return Vector3.ClampMagnitude(step, MaxReach + Vector3.Scale(hand.lossyScale, gripOffset).magnitude) - step;
            }

            // Solve after native animation so the rendered hands follow the creature supports. The hand keeps its
            // authored bend on the forearm; a forearm roll turns the palm toward the goal, and a few passes let the
            // grip land on the rolled hand.
            public void Solve(Vector3 grip, Vector3 pole, Vector3 palmGoal, float maxRoll)
            {
                Quaternion handLocal = hand.localRotation;
                for (int pass = 0; pass < 3; pass++)
                    SolveOnce(grip, Roll(forearm.rotation * handLocal, palmGoal, maxRoll), pole);
            }

            private Quaternion Roll(Quaternion wrist, Vector3 palmGoal, float maxRoll)
            {
                Vector3 axis = hand.position - forearm.position;
                Vector3 palm = Vector3.ProjectOnPlane(wrist * palmAxis, axis);
                Vector3 goal = Vector3.ProjectOnPlane(palmGoal, axis);
                if (axis.sqrMagnitude < 0.000001f || palm.sqrMagnitude < 0.000001f || goal.sqrMagnitude < 0.000001f)
                    return wrist;
                return Quaternion.AngleAxis(Mathf.Clamp(Vector3.SignedAngle(palm, goal, axis), -maxRoll, maxRoll), axis) * wrist;
            }

            private void SolveOnce(Vector3 grip, Quaternion wrist, Vector3 pole)
            {
                Vector3 start = Shoulder;
                Vector3 delta = grip - WristOffset(wrist) - start;
                if (delta.sqrMagnitude < 0.000001f)
                    return;
                float upperLength = UpperLength, lowerLength = LowerLength;
                float distance = Mathf.Clamp(delta.magnitude, Mathf.Abs(upperLength - lowerLength) + 0.002f,
                    upperLength + lowerLength - 0.001f);
                Vector3 axis = delta.normalized;
                Vector3 bend = Vector3.ProjectOnPlane(pole, axis).normalized;
                if (bend.sqrMagnitude < 0.001f)
                    bend = Vector3.ProjectOnPlane(forearm.position - start, axis).normalized;
                float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
                float height = Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
                Vector3 elbow = start + axis * along + bend * height;
                Vector3 end = start + axis * distance;
                upper.rotation = Quaternion.FromToRotation(forearm.position - start, elbow - start) * upper.rotation;
                forearm.rotation = Quaternion.FromToRotation(hand.position - forearm.position, end - forearm.position) *
                    forearm.rotation;
                hand.rotation = wrist;
            }
        }
    }
}
