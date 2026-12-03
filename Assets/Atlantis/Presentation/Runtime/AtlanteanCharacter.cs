using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class AtlanteanCharacter : MonoBehaviour
    {
        public enum Arms { Free, HoldCrab, DigCrab, HoldSnail, SuckSnail, Equip, Carry, Wave }

        public const string StrokeTime = "StrokeTime";
        private const int ArmsLayer = 1;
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
            left = new Arm(leftGrip);
            right = new Arm(rightGrip);
        }

        public void SetLocomotion(bool submerged, bool moving)
        {
            int next = submerged ? (moving ? Swim : SwimIdle) : (moving ? Walk : Idle);
            if (next != locomotion)
            {
                rig.CrossFadeInFixedTime(next, 0.16f, 0);
                locomotion = next;
            }
            if (bubble.activeSelf != submerged)
                bubble.SetActive(submerged);
        }

        public void SetArms(Arms pose, float stroke = 0f)
        {
            if (pose == Arms.DigCrab)
                rig.SetFloat(StrokeTimeHash, stroke);
            if (pose == arms)
                return;
            arms = pose;
            rig.SetLayerWeight(ArmsLayer, pose == Arms.Free ? 0f : 1f);
            if (pose != Arms.Free)
                rig.Play(ArmStates[(int)pose], ArmsLayer, 0f);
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
            left.RestoreReach();
            right.RestoreReach();
        }

        internal void Hold(CreatureToolVisual tool, Camera camera, bool hasTarget, Vector3 target,
            bool sucking, float strikeReach, float lift = 0f)
        {
            bool snail = tool.IsSnail;
            Transform view = camera.transform;
            Vector3 gripMid = (leftGrip.position + rightGrip.position) * 0.5f;
            Vector3 shoulderMid = (left.Shoulder + right.Shoulder) * 0.5f;
            Quaternion pitch = Quaternion.FromToRotation(transform.forward, view.forward);
            gripMid = shoulderMid + Quaternion.Slerp(Quaternion.identity, pitch, 0.62f) * (gripMid - shoulderMid);
            float lookDown = Mathf.Clamp01(-view.forward.y);
            float shallowBiteRaise = 0.08f * (1f - lookDown) * strikeReach;
            gripMid += view.right * (snail ? 0.11f : 0.12f) + view.forward * 0.075f +
                view.up * (Mathf.Lerp(0.10f, 0.045f, lookDown) + lift + shallowBiteRaise);

            Vector3 aim = hasTarget ? camera.WorldToViewportPoint(target) : default;
            if (aim.z <= camera.nearClipPlane)
            {
                hasTarget = false;
                aim = new Vector3(0.5f, 0.5f, 0f);
            }
            Vector3 bearing = Vector3.ProjectOnPlane(hasTarget ? target - view.position : view.forward, Vector3.up);
            if (bearing.sqrMagnitude < 0.001f)
                bearing = transform.forward;
            Transform root = tool.transform;
            Quaternion heading = Quaternion.LookRotation(bearing);
            // Pitch from the horizon. Applying this tilt to the camera would double it when the diver looks down.
            root.rotation = heading * (snail ? Quaternion.Euler(40f, -17f, 0f) : Quaternion.Euler(40f, -16f, 8f));
            if (snail)
            {
                // Ease the nose dip on steep dives so the foot stays below the shell on screen.
                float bodyPitch = Mathf.Clamp(25f * view.up.y, 0f, 10f);
                tool.SetModelFacing(heading * Quaternion.Euler(bodyPitch, -135f, 0f));
            }
            root.position += gripMid - (tool.LeftGrip.position + tool.RightGrip.position) * 0.5f;

            Transform tip = tool.EffectSocket;
            // The claw arm carries both jaws. The snail's funnel pivots independently of its eye stalks.
            Transform joint = snail ? tip.parent : tip.parent.parent.parent;
            Quaternion animationRotation = joint.localRotation;
            float targetDepth = aim.z;
            bool canReachSand = hasTarget && !snail && targetDepth <= 0.75f;
            // The big claw rests on the open side of the shell and crosses to the bite point during the stroke.
            float clawRestX = Mathf.Lerp(-0.02f, -0.063f, lookDown);
            aim.x = Mathf.Clamp(aim.x + (snail ? 0.035f : Mathf.Lerp(clawRestX, 0f, strikeReach)), 0.04f, 0.96f);
            float biteOffset = canReachSand ? 0.004f : 0.022f;
            aim.y = Mathf.Clamp(aim.y - (snail ? 0.14f : Mathf.Lerp(0.068f, biteOffset, strikeReach)), 0.08f, 0.9f);
            Ray tipRay = camera.ViewportPointToRay(aim);
            AimWorkingEnd();
            root.position += Vector3.ClampMagnitude(ProjectTip() - tip.position, snail ? 0.22f : 0.28f);
            joint.localRotation = animationRotation;

            Quaternion leftWrist = leftGrip.parent.rotation;
            Quaternion rightWrist = rightGrip.parent.rotation;
            // Translate the whole creature together. Each iteration removes an out-of-reach wrist offset.
            for (int i = 0; i < 5; i++)
            {
                root.position += left.ReachCorrection(tool.LeftGrip.position, leftWrist);
                root.position += right.ReachCorrection(tool.RightGrip.position, rightWrist);
            }
            aimedJoint = joint;
            unsteeredRotation = animationRotation;
            AimWorkingEnd();

            // At the bite the claw leads. Move both socket targets with it and let the shoulders follow.
            if (!snail && hasTarget && strikeReach > 0f)
                root.position += (ProjectTip() - tip.position) * strikeReach;
            float shoulderReach = !snail && hasTarget ? 0.18f * strikeReach : 0f;
            left.Solve(tool.LeftGrip.position, leftWrist, -transform.right - transform.up, shoulderReach);
            right.Solve(tool.RightGrip.position, rightWrist, transform.right - transform.up, shoulderReach);

            Vector3 ProjectTip()
            {
                Vector3 goal = aim;
                goal.z = Mathf.Max(0.24f, camera.WorldToViewportPoint(tip.position).z);
                if (canReachSand)
                    goal.z = Mathf.Lerp(goal.z, targetDepth, strikeReach);
                return camera.ViewportToWorldPoint(goal);
            }

            void AimWorkingEnd()
            {
                if (snail)
                {
                    if (!sucking || !hasTarget)
                        return;
                    Vector3 toEye = view.position - joint.position;
                    Vector3 tangent = Vector3.ProjectOnPlane(target - joint.position, toEye).normalized;
                    if (tangent.sqrMagnitude < 0.001f)
                        tangent = Vector3.ProjectOnPlane(view.up, toEye).normalized;

                    // Reserve room for the change in viewing angle between the funnel pivot and the lips.
                    float lipDistance = Vector3.Distance(joint.position, tip.position);
                    float parallax = Mathf.Asin(Mathf.Clamp01(lipDistance / Mathf.Max(toEye.magnitude, 0.001f)));
                    float openingAngle = Mathf.Clamp(65f * Mathf.Deg2Rad - parallax, 0f, 52f * Mathf.Deg2Rad);
                    Vector3 normal = Vector3.RotateTowards(toEye.normalized, tangent, openingAngle, 0f);
                    joint.rotation = Quaternion.FromToRotation(tip.forward, normal) * joint.rotation;
                    return;
                }

                Vector3 extension = tip.position - joint.position;
                float closest = Mathf.Max(0.12f, Vector3.Dot(joint.position - tipRay.origin, tipRay.direction));
                float gap = (tipRay.GetPoint(closest) - joint.position).sqrMagnitude;
                float reach = Mathf.Sqrt(Mathf.Max(0f, extension.sqrMagnitude - gap));
                Vector3 projected = tipRay.GetPoint(closest + reach);
                if ((projected - joint.position).sqrMagnitude > 0.000001f)
                    joint.rotation = Quaternion.FromToRotation(extension, projected - joint.position) * joint.rotation;
            }
        }

        private struct Arm
        {
            private readonly Transform upper, forearm, hand;
            private readonly Vector3 gripOffset;
            private Vector3 unextendedPosition, extendedPosition;
            private bool extended;

            public Arm(Transform grip)
            {
                hand = grip.parent;
                forearm = hand.parent;
                upper = forearm.parent;
                gripOffset = grip.localPosition;
                unextendedPosition = default;
                extendedPosition = default;
                extended = false;
            }

            public Vector3 Shoulder => upper.position;
            private float UpperLength => Vector3.Distance(upper.position, forearm.position);
            private float LowerLength => Vector3.Distance(forearm.position, hand.position);
            private Vector3 WristOffset(Quaternion wrist) => wrist * Vector3.Scale(hand.lossyScale, gripOffset);

            public Vector3 ReachCorrection(Vector3 grip, Quaternion wrist)
            {
                Vector3 step = grip - WristOffset(wrist) - Shoulder;
                return Vector3.ClampMagnitude(step, UpperLength + LowerLength - 0.002f) - step;
            }

            public void RestoreReach()
            {
                // An animation sample may already have written this bone's next local position.
                if (extended && upper.localPosition == extendedPosition)
                    upper.localPosition = unextendedPosition;
                extended = false;
            }

            // Solve after native animation so the same rig and grip timing work on Generic and Humanoid.
            public void Solve(Vector3 grip, Quaternion wrist, Vector3 pole, float shoulderReach)
            {
                if (shoulderReach > 0f)
                {
                    Vector3 correction = Vector3.ClampMagnitude(ReachCorrection(grip, wrist), shoulderReach);
                    if (correction.sqrMagnitude > 0.000001f)
                    {
                        unextendedPosition = upper.localPosition;
                        extended = true;
                        upper.position -= correction;
                        extendedPosition = upper.localPosition;
                    }
                }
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
