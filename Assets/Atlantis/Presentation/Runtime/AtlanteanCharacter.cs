using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class AtlanteanCharacter : MonoBehaviour
    {
        public enum Arms { Free, HoldCrab, DigCrab, HoldSnail, SuckSnail, Equip, Carry, Wave }

        public const string StrokeTime = "StrokeTime";
        private const float ArmBlendSeconds = 0.18f;
        private const float StarterSnailFunnelLength = 0.10f;
        private const float GrownSnailFunnelBlendLength = 0.02f;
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
        private const float SteepSnailMouthViewportY = 0.48f;
        private const float GrownSnailMouthViewportY = 0.485f;
        private const float SnailFunnelClearanceScale = 3f;
        // Grown funnels sit lower on steep dives; shift them right so the hips do not cover the lips.
        private const float SnailSideClearanceScale = 6.5f;
        private const float SnailSandAngle = 78f;
        private const float SnailRimViewAngle = 69f;
        private const float ShallowSnailSandAngle = 87f;
        private const float SnailFallbackSandAngle = 88f;
        private const float ShallowSnailRimViewAngle = 65f;
        private const float ShallowSnailRimRoll = 24f;
        private const float ShallowSnailShellTiltPerMeter = 640f;
        private const float ShallowSnailShellTiltLimit = 30f;
        private static readonly Vector2[] SnailApproachDirections =
        {
            new(0.96f, -0.28f), new(0.80f, -0.60f), new(0.50f, -0.866f), new(0f, -1f),
            new(-0.50f, -0.866f), new(-0.80f, -0.60f), new(-0.96f, -0.28f)
        };

        private Arm left, right;
        private Transform leftThumb, rightThumb;
        private int locomotion;
        private Arms arms;
        private Transform aimedJoint;
        private Quaternion unsteeredRotation;
        private Vector3 unsteeredPosition;
        private bool shiftedFunnel;
        private Transform tiltedShell, scaledSnail;
        private Vector3 originalSnailScale;
        private Quaternion untiltedShellRotation;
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
            if (rig != null && rig.isHuman)
            {
                leftThumb = rig.GetBoneTransform(HumanBodyBones.LeftThumbIntermediate);
                rightThumb = rig.GetBoneTransform(HumanBodyBones.RightThumbIntermediate);
            }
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
            {
                aimedJoint.localRotation = unsteeredRotation;
                if (shiftedFunnel)
                    aimedJoint.localPosition = unsteeredPosition;
            }
            aimedJoint = null;
            shiftedFunnel = false;
            if (tiltedShell != null)
                tiltedShell.localRotation = untiltedShellRotation;
            tiltedShell = null;
            if (scaledSnail != null)
                scaledSnail.localScale = originalSnailScale;
            scaledSnail = null;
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
            float topDown = snail ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.985f, 0.996f, lookDown)) : 0f;
            if (topDown > 0f)
            {
                scaledSnail = tool.Rig.transform.parent;
                originalSnailScale = scaledSnail.localScale;
                scaledSnail.localScale *= Mathf.Lerp(1f, 0.67f, topDown);
            }
            float steepSnailHold = snail ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.85f, lookDown)) : 0f;
            float steepSuction = snail && sucking ? Mathf.InverseLerp(0.75f, 0.85f, lookDown) : 0f;
            float shallowBiteRaise = 0.08f * (1f - lookDown) * strikeReach;
            gripMid += view.right * (snail ? 0.11f : 0.12f) + view.forward * 0.075f +
                view.up * (Mathf.Lerp(0.10f, 0.045f, lookDown) + lift + shallowBiteRaise + (snail ? 0.10f : 0f));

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
                // Turn the funnel farther across the view on steep dives to separate it from the hands.
                float bodyPitch = Mathf.Clamp(25f * view.up.y, 0f, 10f);
                float yaw = Mathf.Lerp(-145f, -90f, steepSnailHold);
                tool.SetModelFacing(heading * Quaternion.Euler(bodyPitch, yaw, 0f));
            }
            root.position += gripMid - (tool.LeftGrip.position + tool.RightGrip.position) * 0.5f;

            Transform tip = tool.EffectSocket;
            // The authored mouth socket measures the funnel from its pivot. L1 fits inside the starter allowance.
            float extraFunnel = snail && sucking ? Mathf.Max(0f, tip.localPosition.magnitude - StarterSnailFunnelLength) : 0f;
            // The claw arm carries both jaws. The snail's funnel pivots independently of its eye stalks.
            Transform joint = snail ? tip.parent : tip.parent.parent.parent;
            Quaternion animationRotation = joint.localRotation;
            // The big claw rests on the open side of the shell and crosses to the bite point during the stroke.
            float clawRestX = Mathf.Lerp(-0.02f, -0.063f, lookDown);
            aim.x = Mathf.Clamp(aim.x + (snail ? 0.015f : Mathf.Lerp(clawRestX, 0f, strikeReach)), 0.04f, 0.96f);
            aim.y = Mathf.Clamp(aim.y - (snail ? 0.07f * Mathf.InverseLerp(0.75f, 0.9f, lookDown) : Mathf.Lerp(0.068f, 0.004f, strikeReach)), 0.08f, 0.9f);
            if (topDown > 0f)
            {
                aim.x = Mathf.Lerp(aim.x, 0.73f, topDown);
                aim.y = Mathf.Lerp(aim.y, 0.29f, topDown);
            }
            Ray tipRay = camera.ViewportPointToRay(aim);
            AimWorkingEnd();
            root.position += Vector3.ClampMagnitude(ProjectTip() - tip.position, snail ? 0.40f : 0.28f);
            // Raise the entire rim above the body silhouette, then let both arms limit the reach.
            if (snail)
                // Push along the horizontal bearing: view.forward points into the body/hips on steep dives.
                root.position += (heading * Vector3.forward * 0.10f + Vector3.up * 0.14f) * steepSnailHold +
                    (heading * Vector3.forward * SnailFunnelClearanceScale + view.right * SnailSideClearanceScale) * (extraFunnel * steepSnailHold);
            // Keep the crab's grips right of center at rest while the claw can still aim across them.
            else
                root.position += view.right * (0.08f * (1f - strikeReach));
            joint.localRotation = animationRotation;

            Quaternion leftWrist = leftGrip.parent.rotation;
            Quaternion rightWrist = rightGrip.parent.rotation;
            // Translate the whole creature together. Each iteration removes an out-of-reach wrist offset.
            for (int i = 0; i < 8; i++)
            {
                root.position += left.ReachCorrection(tool.LeftGrip.position, leftWrist);
                root.position += right.ReachCorrection(tool.RightGrip.position, rightWrist);
            }
            aimedJoint = joint;
            unsteeredRotation = animationRotation;
            AimWorkingEnd();
            float snoutLimit = Mathf.Lerp(SteepSnailMouthViewportY, GrownSnailMouthViewportY,
                Mathf.Clamp01(extraFunnel / GrownSnailFunnelBlendLength));
            float mouthLimit = Mathf.Lerp(0.5f, snoutLimit, steepSuction);

            // Fit the strike along the aim ray inside the reach of both wrists.
            if (!snail && hasTarget && strikeReach > 0f)
            {
                float sandDistance = Vector3.Dot(target - tipRay.origin, tipRay.direction);
                if (TryReach(tipRay, sandDistance, out Vector3 goal))
                    root.position += (goal - tip.position) * strikeReach;
                else
                {
                    Vector3 lateral = ProjectTip() - tip.position;
                    if (lateral.sqrMagnitude > 0.000001f &&
                        TryReach(new Ray(tip.position, lateral), lateral.magnitude, out goal))
                        root.position += (goal - tip.position) * strikeReach;
                }
            }
            else if (steepSuction > 0f)
            {
                // The steep hold lift and the wrist clamps can raise the mouth after the initial aim fit.
                Vector3 mouth = camera.WorldToViewportPoint(tip.position);
                if (mouth.z > camera.nearClipPlane && mouth.y > mouthLimit)
                {
                    mouth.y = mouthLimit;
                    Vector3 correction = camera.ViewportToWorldPoint(mouth) - tip.position;
                    if ((extraFunnel > 0f && TryLowerWithoutLosingClearance(mouth, out Vector3 goal)) ||
                        TryReach(new Ray(tip.position, correction.normalized), correction.magnitude, out goal))
                    {
                        root.position += goal - tip.position;
                        joint.localRotation = animationRotation;
                        AimWorkingEnd();
                    }
                }
            }
            if (snail && sucking && hasTarget)
            {
                if (topDown == 0f)
                    FitSnailApproach();
                // Turn and roll the funnel around its opening to clear the lip at shallow pitch.
                // Holding the opening in place preserves the fitted reach and screen gap.
                Vector3 rim = tip.position;
                unsteeredPosition = joint.localPosition;
                float sandAngle = Vector3.Angle(tip.forward, target - rim);
                float shallowSuction = 1f - steepSuction;
                if (shallowSuction > 0f)
                {
                    shiftedFunnel = true;
                    float shallowAim = shallowSuction * Mathf.InverseLerp(86f, 90f, sandAngle);
                    joint.rotation = Quaternion.Slerp(Quaternion.identity, SnailAimTurn(rim), shallowAim) * joint.rotation;
                    joint.rotation = Quaternion.AngleAxis(ShallowSnailRimRoll * shallowSuction, tip.forward) * joint.rotation;
                    joint.position += rim - tip.position;

                    // Lean the grown shell out of the upper lip's sight line without moving the mouth or grips.
                    Transform shell = extraFunnel > 0f ? tool.LeftGrip.parent.Find("Shell") : null;
                    if (shell != null)
                    {
                        tiltedShell = shell;
                        untiltedShellRotation = shell.localRotation;
                        float tilt = Mathf.Min(extraFunnel * ShallowSnailShellTiltPerMeter, ShallowSnailShellTiltLimit);
                        Quaternion lean = Quaternion.FromToRotation(shell.up, tip.up);
                        shell.rotation = Quaternion.RotateTowards(Quaternion.identity, lean, tilt * shallowSuction) * shell.rotation;
                    }
                }
                shiftedFunnel |= KeepSnailOpenToSand(tip, view.position, target);
            }
            if (topDown > 0f)
            {
                Vector3 mouth = camera.WorldToViewportPoint(tip.position);
                Vector3 desired = camera.ViewportToWorldPoint(new Vector3(0.73f, 0.29f,
                    Mathf.Max(0.38f, mouth.z)));
                Vector3 correction = (desired - tip.position) * topDown;
                if (correction.sqrMagnitude > 0.000001f &&
                    TryReach(new Ray(tip.position, correction.normalized), correction.magnitude, out Vector3 goal))
                    root.position += goal - tip.position;
            }
            // On steep dives, bend both elbows down in the view so the cuffs stay behind the foot.
            Vector3 elbowDown = Vector3.Lerp(-transform.up, -1.5f * view.up, steepSnailHold);
            left.Solve(tool.LeftGrip.position, leftWrist, elbowDown - transform.right);
            right.Solve(tool.RightGrip.position, rightWrist, elbowDown + transform.right);

            bool TryLowerWithoutLosingClearance(Vector3 viewport, out Vector3 goal)
            {
                goal = default;
                // Drop along world vertical when both wrists can reach the screen-height plane from here.
                Ray edge = camera.ViewportPointToRay(viewport);
                var heightPlane = new Plane(Vector3.Cross(view.right, edge.direction), edge.origin);
                var drop = new Ray(tip.position, Vector3.down);
                return heightPlane.Raycast(drop, out float distance) &&
                    TryReach(drop, distance, out goal) && (goal - drop.GetPoint(distance)).sqrMagnitude <= 0.000001f;
            }

            void FitSnailApproach()
            {
                // Keep the authored hold as the fallback. Fit the rim within both wrists' reach
                // so the two sight lines can open up without moving the grips into the funnel.
                Vector3 sand = camera.WorldToViewportPoint(target);
                float span = Mathf.Lerp(0.293f, 0.24f, steepSuction);
                Vector3 extension = tip.position - joint.position;
                Vector3 gripMidpoint = (tool.LeftGrip.position + tool.RightGrip.position) * 0.5f;
                Vector3 leftThumbOffset = leftThumb != null ? leftThumb.position - leftGrip.position : Vector3.zero;
                Vector3 rightThumbOffset = rightThumb != null ? rightThumb.position - rightGrip.position : Vector3.zero;
                float thumbClearance = 0.038f + 0.4f * extraFunnel;
                float bestScore = AimError(Vector3.Angle(tip.forward, target - tip.position));
                Vector3 bestShift = Vector3.zero;
                Quaternion bestTurn = Quaternion.identity;

                Consider(tip.position);
                foreach (Vector2 direction in SnailApproachDirections)
                {
                    ConsiderRay(direction * span);
                    ConsiderRay(direction * (span * 0.82f));
                }
                root.position += bestShift;
                joint.rotation = bestTurn * joint.rotation;

                void ConsiderRay(Vector2 offset)
                {
                    var viewport = new Vector3(sand.x + offset.x / camera.aspect, sand.y + offset.y);
                    Ray ray = camera.ViewportPointToRay(viewport);
                    bool reachable = TryReach(ray, float.MaxValue, out Vector3 furthest);
                    if (!reachable)
                    {
                        if (steepSuction >= 1f)
                            return;
                        // A turned funnel can put the rim on a ray the unturned pose cannot reach.
                        float depth = Vector3.Dot(tip.position - ray.origin, view.forward);
                        furthest = ray.GetPoint(Mathf.Max(0f, depth / Vector3.Dot(ray.direction, view.forward)));
                    }
                    // Funnel rotation moves the rim relative to the shell. Refit the wrist interval with that offset.
                    Vector3 rimShift = SnailAimTurn(furthest) * extension - extension;
                    if (TryReach(new Ray(ray.origin - rimShift, ray.direction), float.MaxValue, out Vector3 refit))
                        furthest = refit + rimShift;
                    else if (!reachable)
                        return;
                    Consider(furthest - ray.direction * 0.005f);
                    Consider(furthest - ray.direction * 0.025f);
                }

                // Keep clearance for marginal fits, but always favor a funnel that opens toward the sand.
                static float AimError(float angle) => Mathf.Max(0f, angle - SnailSandAngle) + (angle >= 90f ? 15f : 0f);

                void Consider(Vector3 mouth)
                {
                    Vector3 projected = camera.WorldToViewportPoint(mouth);
                    if (projected.z <= camera.nearClipPlane || projected.y > mouthLimit ||
                        projected.x < 0.04f || projected.x > 0.96f || projected.y < 0.08f)
                        return;

                    Quaternion turn = SnailAimTurn(mouth);
                    Vector3 shift = mouth - joint.position - turn * extension;
                    Vector3 leftTarget = tool.LeftGrip.position + shift;
                    Vector3 rightTarget = tool.RightGrip.position + shift;
                    Vector3 gripScreen = camera.WorldToViewportPoint(gripMidpoint + shift);
                    if (gripScreen.x <= 0.524f || gripScreen.y >= 0.5f ||
                        left.ReachCorrection(leftTarget, leftWrist).sqrMagnitude > 0.000001f ||
                        right.ReachCorrection(rightTarget, rightWrist).sqrMagnitude > 0.000001f)
                        return;

                    Vector3 sight = mouth - view.position;
                    float distance = sight.magnitude;
                    Vector3 sightAxis = sight / distance;
                    if (ThumbCoversRim(leftTarget + leftThumbOffset) || ThumbCoversRim(rightTarget + rightThumbOffset))
                        return;

                    float error = Vector3.Angle(turn * tip.forward, target - mouth);
                    float score = AimError(error) + shift.magnitude * 6f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        bestShift = shift;
                        bestTurn = turn;
                    }

                    bool ThumbCoversRim(Vector3 thumb)
                    {
                        Vector3 offset = thumb - view.position;
                        float depth = Vector3.Dot(offset, sightAxis);
                        return depth > 0f && depth < distance &&
                            (offset - sightAxis * depth).sqrMagnitude < thumbClearance * thumbClearance;
                    }
                }
            }

            Quaternion SnailAimTurn(Vector3 mouth)
            {
                Vector3 toEye = (view.position - mouth).normalized;
                Vector3 toSand = (target - mouth).normalized;
                float sandAngle = Mathf.Lerp(ShallowSnailSandAngle, SnailSandAngle, steepSuction);
                float rimViewAngle = Mathf.Lerp(ShallowSnailRimViewAngle, SnailRimViewAngle, steepSuction);
                float fromEye = Mathf.Clamp(Vector3.Angle(toEye, toSand) - sandAngle, 0f, rimViewAngle);
                Vector3 normal = Vector3.RotateTowards(toEye, toSand, fromEye * Mathf.Deg2Rad, 0f);
                return Quaternion.FromToRotation(tip.forward, normal);
            }

            bool TryReach(Ray path, float desired, out Vector3 goal)
            {
                goal = default;
                Vector3 offset = path.origin - tip.position;
                if (!left.GetReachInterval(tool.LeftGrip.position + offset, leftWrist, path.direction,
                        out float leftEntry, out float leftExit) ||
                    !right.GetReachInterval(tool.RightGrip.position + offset, rightWrist, path.direction,
                        out float rightEntry, out float rightExit))
                    return false;
                float entry = Mathf.Max(0f, Mathf.Max(leftEntry, rightEntry));
                float exit = Mathf.Min(leftExit, rightExit);
                if (entry > exit)
                    return false;
                goal = path.GetPoint(Mathf.Clamp(desired, entry, exit));
                return true;
            }

            Vector3 ProjectTip()
            {
                Vector3 goal = aim;
                goal.z = Mathf.Max(0.24f, camera.WorldToViewportPoint(tip.position).z);
                return camera.ViewportToWorldPoint(goal);
            }

            void AimWorkingEnd()
            {
                if (snail)
                {
                    if (!sucking)
                        return;
                    Vector3 toEye = view.position - joint.position;
                    Vector3 toSand = hasTarget ? (target - joint.position).normalized : view.forward;
                    Vector3 lead = tip.forward + 0.55f * toSand;
                    Vector3 tangent = Vector3.ProjectOnPlane(lead, toEye).normalized;
                    if (tangent.sqrMagnitude < 0.001f)
                        tangent = Vector3.ProjectOnPlane(view.up, toEye).normalized;

                    // Place the shell from its authored hold before fitting the independent funnel.
                    float lipDistance = Vector3.Distance(joint.position, tip.position);
                    float parallax = Mathf.Asin(Mathf.Clamp01(lipDistance / Mathf.Max(toEye.magnitude, 0.001f)));
                    float openingAngle = Mathf.Clamp(65f * Mathf.Deg2Rad - parallax, 0f, 52f * Mathf.Deg2Rad);
                    float tilt = Mathf.Min(openingAngle, Vector3.Angle(toEye, lead) * Mathf.Deg2Rad);
                    Vector3 normal = Vector3.RotateTowards(toEye.normalized, tangent, tilt, 0f);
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

        private static bool KeepSnailOpenToSand(Transform mouth, Vector3 eye, Vector3 target)
        {
            Vector3 rim = mouth.position;
            Vector3 toSand = target - rim;
            if (Vector3.Dot(mouth.forward, toSand) > 0f || toSand.sqrMagnitude < 0.000001f)
                return false;

            // The wrists can rule out every pose that faces both the eye and the sand.
            // In that case let the camera angle widen while preserving the fitted mouth position.
            Vector3 toEye = (eye - rim).normalized;
            float sandTurn = Mathf.Min(Vector3.Angle(toSand, toEye), SnailFallbackSandAngle);
            Vector3 normal = Vector3.RotateTowards(toSand.normalized, toEye, sandTurn * Mathf.Deg2Rad, 0f);
            Transform funnel = mouth.parent;
            funnel.rotation = Quaternion.FromToRotation(mouth.forward, normal) * funnel.rotation;
            funnel.position += rim - mouth.position;
            return true;
        }

        private struct Arm
        {
            private readonly Transform upper, forearm, hand;
            private readonly Vector3 gripOffset;

            public Arm(Transform grip)
            {
                hand = grip.parent;
                forearm = hand.parent;
                upper = forearm.parent;
                gripOffset = grip.localPosition;
            }

            public Vector3 Shoulder => upper.position;
            private float UpperLength => Vector3.Distance(upper.position, forearm.position);
            private float LowerLength => Vector3.Distance(forearm.position, hand.position);
            private float MaxReach => UpperLength + LowerLength - 0.002f;
            private Vector3 WristOffset(Quaternion wrist) => wrist * Vector3.Scale(hand.lossyScale, gripOffset);

            public Vector3 ReachCorrection(Vector3 grip, Quaternion wrist)
            {
                Vector3 step = grip - WristOffset(wrist) - Shoulder;
                return Vector3.ClampMagnitude(step, MaxReach) - step;
            }

            public bool GetReachInterval(Vector3 grip, Quaternion wrist, Vector3 direction, out float entry, out float exit)
            {
                Vector3 toShoulder = Shoulder - (grip - WristOffset(wrist));
                float along = Vector3.Dot(toShoulder, direction);
                float reach = MaxReach;
                float chord = reach * reach - (toShoulder - direction * along).sqrMagnitude;
                float half = Mathf.Sqrt(Mathf.Max(0f, chord));
                entry = along - half;
                exit = along + half;
                return chord >= 0f;
            }

            // Solve after native animation so the rendered hands follow the creature sockets.
            public void Solve(Vector3 grip, Quaternion wrist, Vector3 pole)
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
