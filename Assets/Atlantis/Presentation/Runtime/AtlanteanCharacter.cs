using Atlantis.Player;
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
        [SerializeField, Min(0f)] private float seatClearance = 0.09f;

        private Arm left, right;
        private int locomotion;
        private Arms arms;
        private Transform aimedJoint;
        private Quaternion unsteeredRotation;
        private Vector3 unsteeredPosition;
        private Transform contactMouth;
        private Vector3 preContactMouthPosition;
        private Quaternion preContactMouthRotation;
        private float waveEnds = float.NegativeInfinity;

        public Animator Rig => rig;
        public NerisiMotion Nerisi { get; private set; }
        public Transform ChestAnchor => chestAnchor;
        public Transform LeftGrip => leftGrip;
        public Transform RightGrip => rightGrip;
        public GameObject Bubble => bubble;
        public float EyeOffset => eyeOffset;
        public float SeatClearance => seatClearance;
        internal float BindEyeHeight { get; private set; } = AtlanteanPlayerVisual.EyeHeight;
        internal float EyesAboveHips { get; private set; } = 0.36f;
        internal bool IsWaving => Nerisi != null ? Nerisi.IsSocial : Time.time < waveEnds;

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
            Nerisi = GetComponent<NerisiMotion>();
            if (Nerisi != null)
            {
                BindEyeHeight = Nerisi.EyeHeight;
                EyesAboveHips = BindEyeHeight - transform.InverseTransformPoint(Nerisi.Hips.position).y;
                var l = Nerisi.Fingers(false);
                var r = Nerisi.Fingers(true);
                left = new Arm(leftGrip, l.Middle, l.Thumb, l.Index, l.Outer, false, true);
                right = new Arm(rightGrip, r.Middle, r.Thumb, r.Index, r.Outer, true, true);
                return;
            }
            if (rig != null && rig.isHuman)
            {
                Transform leftEye = rig.GetBoneTransform(HumanBodyBones.LeftEye);
                Transform rightEye = rig.GetBoneTransform(HumanBodyBones.RightEye);
                Vector3? eyes = leftEye != null && rightEye != null
                    ? (leftEye.position + rightEye.position) * 0.5f : (leftEye != null ? leftEye : rightEye)?.position;
                if (eyes is Vector3 bindEyes)
                {
                    float eyeHeight = transform.InverseTransformPoint(bindEyes).y;
                    if (eyeHeight > 0f)
                        BindEyeHeight = eyeHeight;
                }
                Transform hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                Vector3? focus = eyes ?? rig.GetBoneTransform(HumanBodyBones.Head)?.position;
                if (hips != null && focus is Vector3 point)
                    EyesAboveHips = transform.InverseTransformPoint(point).y - transform.InverseTransformPoint(hips.position).y;
            }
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

        public void SetArms(Arms pose, float stroke = 0f, bool allowRelease = true)
        {
            if (Nerisi != null)
            {
                Nerisi.PoseEquipment(pose, stroke, allowRelease);
                return;
            }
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
            if (Nerisi != null)
            {
                Nerisi.PlaySocial(NerisiClip.Wave, waveDuration);
                return;
            }
            waveEnds = Time.time + waveDuration;
            if (arms == Arms.Wave)
                rig.Play(ArmStates[(int)Arms.Wave], ArmsLayer, 0f);
            else
                SetArms(Arms.Wave);
        }

        internal void RestoreToolPose()
        {
            RestoreContactMouth();
            if (aimedJoint != null)
                aimedJoint.SetLocalPositionAndRotation(unsteeredPosition, unsteeredRotation);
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

            // The tall shell needs more room below the aim during the local swim pose.
            // The same reach correction and palm sockets still drive the two hands.
            bool localSwim = Nerisi?.IsLocalSwimPose == true;
            bool swimSnail = snail && localSwim;
            Vector3 anchor = camera.ViewportToWorldPoint(new Vector3(
                swimSnail ? 0.70f : HoldViewportX, swimSnail ? 0.20f : HoldViewportY,
                Mathf.Clamp(tool.HoldSpan * HoldDepthPerSpan, MinHoldDepth, MaxHoldDepth)));
            // Short arms keep the weight below the eyes when looking up. Following the optical axis
            // into that unreachable region pulls large shells past the near plane during the reach solve.
            float elevation = localSwim ? Mathf.Asin(Mathf.Clamp(view.forward.y, -1f, 1f)) * Mathf.Rad2Deg : 0f;
            float excess = Mathf.Max(0f, elevation - 28f);
            Quaternion drop = Quaternion.AngleAxis(excess * Mathf.SmoothStep(0f, 1f, excess / 10f), view.right);
            if (excess > 0f)
                anchor = view.position + drop * (anchor - view.position);
            Vector3 toTarget = hasTarget ? target - anchor : drop * view.forward;
            Vector3 flat = Vector3.ProjectOnPlane(toTarget, Vector3.up);
            // Looking straight down the target is under the hold; keep the creature facing away from the diver.
            if (flat.sqrMagnitude < 0.04f * toTarget.sqrMagnitude)
                flat = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            float pitch = Mathf.Atan2(-toTarget.y, Vector3.ProjectOnPlane(toTarget, Vector3.up).magnitude) * Mathf.Rad2Deg;
            root.rotation = Quaternion.LookRotation(flat) * Quaternion.Euler(Mathf.Clamp(pitch, MinBodyPitch, MaxBodyPitch), 0f, 0f);
            tool.SetModelFacing(root.rotation);
            root.position = anchor - root.TransformVector(tool.HoldCenter) + Vector3.up * lift;

            float handWidth = Mathf.Max(left.HandWidth, right.HandWidth);
            // Nerisi's broad pads need a little more separation while keeping the same authored tool axis.
            tool.SetGripSpacing((Nerisi != null ? 0.62f : 0.55f) * handWidth, HandOutset * handWidth);
            // A positive roll turns up toward -x. The broad Nerisi palm cups the underside at a shallower angle.
            bool nerisi = Nerisi != null;
            float palmTilt = nerisi ? 27f : PalmTilt;
            float splay = snail ? 0.30f : 0.17f;
            Vector3 leftPalm = Quaternion.AngleAxis(-palmTilt, root.forward) * root.up;
            Vector3 rightPalm = Quaternion.AngleAxis(palmTilt, root.forward) * root.up;
            Quaternion leftWrist = Quaternion.identity, rightWrist = Quaternion.identity;

            Transform tip = tool.EffectSocket;
            if (hasTarget && strikeReach > 0f)
                root.position += Vector3.ClampMagnitude(target - tip.position, StrikeLunge) * strikeReach;
            if (nerisi)
            {
                FitPalms();
                if (hasTarget)
                {
                    // Reach correction shifts the prop relative to very close targets. Refit the model's bearing.
                    for (int pass = 0; pass < 2; pass++)
                    {
                        Vector3 bearing = Vector3.ProjectOnPlane(target - root.position, Vector3.up);
                        if (bearing.sqrMagnitude <= 0.04f)
                            break;
                        Vector3 center = root.TransformPoint(tool.HoldCenter);
                        root.rotation = Quaternion.LookRotation(bearing) *
                            Quaternion.Euler(Mathf.Clamp(pitch, MinBodyPitch, MaxBodyPitch), 0, 0);
                        tool.SetModelFacing(root.rotation);
                        root.position += center - root.TransformPoint(tool.HoldCenter);
                        FitPalms();
                    }
                }
            }
            else
            {
                for (int pass = 0; pass < 6; pass++)
                {
                    root.position += left.ReachCorrection(tool.LeftGrip.position);
                    root.position += right.ReachCorrection(tool.RightGrip.position);
                }
            }

            void FitPalms()
            {
                leftPalm = Quaternion.AngleAxis(-palmTilt, root.forward) * root.up;
                rightPalm = Quaternion.AngleAxis(palmTilt, root.forward) * root.up;
                leftWrist = left.OrientPalm(root.forward - root.right * splay, leftPalm);
                rightWrist = right.OrientPalm(root.forward + root.right * splay, rightPalm);
                for (int pass = 0; pass < 6; pass++)
                {
                    root.position += left.ReachCorrection(tool.LeftGrip.position, leftWrist);
                    root.position += right.ReachCorrection(tool.RightGrip.position, rightWrist);
                }
            }

            // Aim the crusher at its arm bone. The octopus follows its authored arm motion.
            Transform joint = tool.UsesContactRig ? tip.parent?.parent?.parent : snail ? tip.parent : tip.parent.parent.parent;
            if (tool.UsesContactRig && (tool.ContactSpecies != CreatureGrowthDefinition.LobsterId || joint?.name != "Claw.R.Arm"))
                joint = null;
            if (joint != null)
            {
                aimedJoint = joint;
                unsteeredRotation = joint.localRotation;
                unsteeredPosition = joint.localPosition;
                if (hasTarget)
                {
                    float share = snail ? (working ? 1f : RestAimShare) : Mathf.Lerp(RestAimShare, 1f, strikeReach);
                    Vector3 axis = snail ? tip.forward : tip.position - joint.position;
                    Vector3 goal = target - (snail ? tip.position : joint.position);
                    if (axis.sqrMagnitude > 0.000001f && goal.sqrMagnitude > 0.000001f)
                        joint.rotation = Quaternion.RotateTowards(Quaternion.identity, Quaternion.FromToRotation(axis, goal),
                            (snail ? MaxSnailAim : MaxCrabAim) * share) * joint.rotation;
                }
            }

            if (nerisi && !snail && joint != null && elevation < 40f)
            {
                Vector3 center = root.TransformPoint(tool.HoldCenter);
                float shellRadius = tool.HoldSpan * 0.34f;
                for (int pass = 0; pass < 3; pass++)
                {
                    Vector3 start = tip.position;
                    Vector3 eyeToTip = start - view.position;
                    Vector3 line = eyeToTip.normalized;
                    float centerDepth = Vector3.Dot(center - view.position, line);
                    Vector3 shellToRay = view.position + line * centerDepth - center;
                    if (centerDepth > camera.nearClipPlane && centerDepth < eyeToTip.magnitude &&
                        shellToRay.sqrMagnitude < shellRadius * shellRadius)
                    {
                        Vector3 away = shellToRay.sqrMagnitude > 0.000001f ? shellToRay.normalized : view.up;
                        start += away * (shellRadius - shellToRay.magnitude + 0.010f);
                    }
                    Vector3 screen = camera.WorldToViewportPoint(start);
                    screen.z = Mathf.Max(screen.z, camera.nearClipPlane + 0.06f);
                    screen.x = Mathf.Clamp(screen.x, 0.044f, 0.956f);
                    screen.y = Mathf.Clamp(screen.y, 0.038f, strikeReach > 0.8f ? 0.57f : 0.95f);
                    Vector3 visible = camera.ViewportToWorldPoint(screen);
                    if ((visible - tip.position).sqrMagnitude < 0.000004f)
                        break;
                    Vector3 goalDirection = visible - joint.position;
                    if (hasTarget && strikeReach > 0.74f)
                    {
                        Vector3 aim = target - joint.position;
                        goalDirection = Vector3.RotateTowards(aim, goalDirection, 27f * Mathf.Deg2Rad, Mathf.Infinity);
                    }
                    Quaternion correction = Quaternion.FromToRotation(tip.position - joint.position, goalDirection);
                    joint.rotation = Quaternion.RotateTowards(Quaternion.identity, correction, 30f) * joint.rotation;
                }

                // A short-arm wind-up can put the entire claw joint above the view. Tip the shell toward
                // the sand around its support center, then refit both palms and keep the working end in view.
                Vector3 tipScreen = camera.WorldToViewportPoint(tip.position);
                if (tipScreen.z > camera.nearClipPlane && tipScreen.y > 0.95f)
                {
                    if (strikeReach < 0.74f)
                    {
                        float tilt = Mathf.Clamp((tipScreen.y - 0.88f) * 94f, 0f, 26f);
                        root.rotation = Quaternion.AngleAxis(tilt, view.right) * root.rotation;
                        tool.SetModelFacing(root.rotation);
                        root.position += center - root.TransformPoint(tool.HoldCenter);
                        FitPalms();
                    }
                    tipScreen = camera.WorldToViewportPoint(tip.position);
                    Vector3 lower = camera.ViewportToWorldPoint(new Vector3(
                        Mathf.Clamp(tipScreen.x, 0.05f, 0.95f), 0.82f, Mathf.Max(tipScreen.z, 0.12f)));
                    if (strikeReach < 0.74f)
                        joint.rotation = Quaternion.FromToRotation(tip.position - joint.position, lower - joint.position) * joint.rotation;
                    if (camera.WorldToViewportPoint(tip.position).y > 0.95f)
                    {
                        root.position += Vector3.ClampMagnitude(lower - tip.position, 0.22f);
                        FitPalms();
                    }

                    // A small recovery lean keeps the grip intact when neither wrist can reach any farther.
                    // The Animator restores the authored hips on the next sample.
                    tipScreen = camera.WorldToViewportPoint(tip.position);
                    if (tipScreen.z > camera.nearClipPlane && tipScreen.y > 0.95f && strikeReach < 0.74f)
                    {
                        Vector3 framed = camera.ViewportToWorldPoint(new Vector3(tipScreen.x, 0.91f, tipScreen.z));
                        Vector3 lean = Vector3.ClampMagnitude(framed - tip.position, 0.06f);
                        Vector3 heldPosition = root.position;
                        Nerisi.Hips.position += lean;
                        root.position = heldPosition + lean;
                    }
                }
            }

            // Elbows hang down and out so the forearms meet only at the cupped hands.
            Vector3 leftPole = -transform.up - 0.7f * transform.right, rightPole = -transform.up + 0.7f * transform.right;
            if (nerisi)
            {
                left.SolveOnce(tool.LeftGrip.position, leftWrist, leftPole);
                right.SolveOnce(tool.RightGrip.position, rightWrist, rightPole);
            }
            else
            {
                left.Solve(tool.LeftGrip.position, leftPole, leftPalm, MaxForearmRoll);
                right.Solve(tool.RightGrip.position, rightPole, rightPalm, MaxForearmRoll);
            }
        }

        internal void AimMouthAtSand(Transform tip, Vector3 digPoint, float weight)
        {
            Transform joint = tip.parent;
            contactMouth = joint;
            preContactMouthPosition = joint.localPosition;
            preContactMouthRotation = joint.localRotation;
            Vector3 centre = tip.position;
            Quaternion turn = Quaternion.FromToRotation(tip.forward, digPoint - centre);
            joint.rotation = Quaternion.RotateTowards(Quaternion.identity, turn, 80f * weight) * joint.rotation;
            // Keep the mouth on the working point as the soft neck changes direction.
            joint.position += centre - tip.position;
        }

        internal void RestoreContactMouth()
        {
            if (contactMouth != null)
                contactMouth.SetLocalPositionAndRotation(preContactMouthPosition, preContactMouthRotation);
            contactMouth = null;
        }

        private struct Arm
        {
            private readonly Transform upper, forearm, hand, index, little;
            private readonly Vector3 gripOffset;
            private readonly Vector3 palmAxis;
            private readonly Vector3 fingersAxis;

            public Arm(Transform grip, Transform middle, Transform thumb, Transform indexFinger, Transform littleFinger,
                bool rightSide, bool padInGrip = false)
            {
                hand = grip.parent;
                forearm = hand.parent;
                upper = forearm.parent;
                gripOffset = grip.localPosition;
                index = indexFinger;
                little = littleFinger;
                palmAxis = Vector3.zero;
                fingersAxis = Vector3.forward;
                if (middle == null || thumb == null)
                    return;
                // Finger and thumb roots are rigid children of the hand, so the palm axes hold in any animated pose.
                Vector3 fingers = hand.InverseTransformPoint(middle.position).normalized;
                fingersAxis = fingers;
                Vector3 thumbSide = hand.InverseTransformPoint(thumb.position).normalized;
                // In the humanoid T-pose palms face down with thumbs forward, which fixes the cross-product sign per side.
                Vector3 palm = padInGrip ? Vector3.ProjectOnPlane(gripOffset, fingers) :
                    Vector3.Cross(fingers, thumbSide) * (rightSide ? 1f : -1f);
                palmAxis = palm.normalized;
            }

            public Vector3 Shoulder => upper.position;
            private float UpperLength => Vector3.Distance(upper.position, forearm.position);
            private float LowerLength => Vector3.Distance(forearm.position, hand.position);
            private float MaxReach => UpperLength + LowerLength - 0.002f;
            private Vector3 WristOffset(Quaternion wrist) => wrist * Vector3.Scale(hand.lossyScale, gripOffset);
            public float HandWidth => index != null && little != null ? 1.3f * Vector3.Distance(index.position, little.position) : 0.08f;

            public Quaternion OrientPalm(Vector3 fingerGoal, Vector3 palmGoal) =>
                Quaternion.LookRotation(fingerGoal, palmGoal) * Quaternion.Inverse(Quaternion.LookRotation(fingersAxis, palmAxis));

            public Vector3 ReachCorrection(Vector3 grip, Quaternion wrist)
            {
                Vector3 step = grip - WristOffset(wrist) - Shoulder;
                return Vector3.ClampMagnitude(step, MaxReach) - step;
            }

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

            public void SolveOnce(Vector3 grip, Quaternion wrist, Vector3 pole)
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
