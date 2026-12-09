using System;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [DefaultExecutionOrder(125)] // Read the current vitals and excavation state before Animator evaluation.
    [DisallowMultipleComponent]
    public sealed class AtlanteanPlayerVisual : MonoBehaviour, IRiderVisual
    {
        public enum CharacterChoice { Male, Female }

        public const string CharacterArgument = "-atlantisCharacter";
        public const string HeadLayer = FirstPersonLook.CharacterHeadLayer;
        public const float EyeHeight = 1.055f;

        [SerializeField] private CharacterChoice defaultCharacter;
        [SerializeField] private AtlanteanCharacter male, female;
        [SerializeField] private Camera firstPersonCamera;
        [SerializeField] private DiverViewModel equipmentVisual;

        // Looking straight down, the body slides back behind the eyes so the chest never covers the aim point.
        // Looking level, it leans in so short arms can hold a creature inside the lower view.
        private const float SteepLookBodyShift = 0.2f, LevelLookBodyLean = 0.08f;

        private PlayerVitals vitals;
        private PlayerSwimController swim;
        private CharacterController capsule;
        private ExcavationTool excavation;
        private Vector3 bodyPosition;
        private Quaternion bodyRotation;
        private Transform hips, leftThigh, leftShin, leftFoot, rightThigh, rightShin, rightFoot;
        private float bodyScale = 1f;
        private float eyesAboveHips;

        // Measured from this character's own rig, so another humanoid needs no gameplay change.
        public float SeatedEyeHeight => eyesAboveHips + Character.SeatClearance * bodyScale;

        public AtlanteanCharacter Character { get; private set; }
        public CharacterChoice Selected { get; private set; }

        public static CharacterChoice SelectCharacter(string[] args, CharacterChoice fallback)
        {
            int index = Array.IndexOf(args, CharacterArgument);
            if (index < 0 || index + 1 >= args.Length)
                return fallback;
            return args[index + 1]?.ToLowerInvariant() switch
            {
                "male" => CharacterChoice.Male,
                "female" => CharacterChoice.Female,
                _ => fallback
            };
        }

        public void Configure(AtlanteanCharacter malePrefab, AtlanteanCharacter femalePrefab, Camera camera,
            DiverViewModel gear)
        {
            male = malePrefab;
            female = femalePrefab;
            firstPersonCamera = camera;
            equipmentVisual = gear;
        }

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            swim = GetComponent<PlayerSwimController>();
            capsule = GetComponent<CharacterController>();
            excavation = GetComponent<ExcavationTool>();
            Selected = SelectCharacter(Environment.GetCommandLineArgs(), defaultCharacter);
            Character = Instantiate(Selected == CharacterChoice.Female ? female : male, transform);
            var rig = Character.Rig;
            Vector3? bindEyes = null;
            if (rig != null && rig.isHuman)
            {
                hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                leftThigh = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                leftShin = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                leftFoot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightThigh = rig.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                rightShin = rig.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                rightFoot = rig.GetBoneTransform(HumanBodyBones.RightFoot);
                Transform leftEye = rig.GetBoneTransform(HumanBodyBones.LeftEye);
                Transform rightEye = rig.GetBoneTransform(HumanBodyBones.RightEye);
                bindEyes = leftEye != null && rightEye != null ? (leftEye.position + rightEye.position) * 0.5f :
                    (leftEye != null ? leftEye : rightEye)?.position;
                Vector3? seatedEyes = bindEyes ?? rig.GetBoneTransform(HumanBodyBones.Head)?.position;
                if (hips != null && seatedEyes is Vector3 focus)
                    eyesAboveHips = Vector3.Dot(focus - hips.position, Character.transform.up);
            }

            if (firstPersonCamera != null)
            {
                // Fit the bind pose between the capsule sole and the existing first-person eyes.
                Vector3 eye = transform.InverseTransformPoint(firstPersonCamera.transform.position);
                float bindHeight = bindEyes is Vector3 eyes
                    ? transform.InverseTransformPoint(eyes).y - Character.transform.localPosition.y : EyeHeight;
                if (bindHeight <= 0f)
                    bindHeight = EyeHeight;
                float sole = capsule != null ? capsule.center.y - 0.5f * capsule.height : eye.y - bindHeight;
                float scale = (eye.y - sole) / bindHeight;
                Character.transform.localScale *= scale;
                Character.transform.localPosition = new Vector3(eye.x, sole, eye.z - Character.EyeOffset * scale);
                bodyScale = scale;
                eyesAboveHips *= scale;
                firstPersonCamera.cullingMask &= ~LayerMask.GetMask(HeadLayer);
            }
            else if (capsule != null)
                Character.transform.localPosition = capsule.center - Vector3.up * (0.5f * capsule.height);
            if (equipmentVisual != null)
                equipmentVisual.AttachCharacter(Character);
            bodyPosition = Character.transform.localPosition;
            bodyRotation = Character.transform.localRotation;
        }

        private void Update()
        {
            var mount = excavation?.ExistingCompanions?.Mounted;
            var settings = vitals != null ? vitals.Vitals?.Settings : null;
            bool submerged = mount == null && settings != null && vitals.Depth > settings.surfaceRefillDepth;
            Character.transform.localRotation = mount != null
                ? Quaternion.Euler(0f, Mathf.DeltaAngle(transform.eulerAngles.y, mount.transform.eulerAngles.y), 0f)
                : bodyRotation;
            if (firstPersonCamera != null)
            {
                float lookDown = Mathf.Clamp01(-firstPersonCamera.transform.forward.y);
                float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.97f, lookDown));
                float level = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.6f, lookDown));
                Character.transform.localPosition = bodyPosition +
                    Vector3.forward * (bodyScale * (LevelLookBodyLean * level - SteepLookBodyShift * steep));
            }
            if (mount != null)
                Character.transform.localPosition = Vector3.down * (0.5f * bodyScale);
            else if (firstPersonCamera == null)
                Character.transform.localPosition = bodyPosition;
            Vector3 eyes = firstPersonCamera != null ? firstPersonCamera.transform.position :
                Character.transform.TransformPoint(0f, EyeHeight, Character.EyeOffset);
            bool bubbleVisible = settings != null && eyes.y < settings.waterSurfaceY;
            if (Character.Bubble.activeSelf != bubbleVisible)
                Character.Bubble.SetActive(bubbleVisible);
            Vector3 velocity = swim != null ? swim.Velocity : Vector3.zero;
            Character.SetLocomotion(submerged, velocity.sqrMagnitude > 0.04f);
            if (mount != null)
                Character.SetArms(AtlanteanCharacter.Arms.Free);
            else if (equipmentVisual != null && equipmentVisual.isActiveAndEnabled)
                equipmentVisual.PrepareCharacterPose();
            else
                Character.SetArms(Character.IsWaving ? AtlanteanCharacter.Arms.Wave : AtlanteanCharacter.Arms.Free);
        }

        private void LateUpdate()
        {
            if (excavation?.IsMounted != true || hips == null)
                return;
            Transform body = Character.transform;
            body.position += transform.position + Vector3.up * (Character.SeatClearance * bodyScale) - hips.position;
            PoseLeg(leftThigh, leftShin, leftFoot, -1f);
            PoseLeg(rightThigh, rightShin, rightFoot, 1f);

            void PoseLeg(Transform thigh, Transform shin, Transform foot, float side)
            {
                if (thigh == null || shin == null || foot == null)
                    return;
                Vector3 towardKnee = body.forward * 0.72f + body.right * (side * 0.7f) - Vector3.up * 0.18f;
                thigh.rotation = Quaternion.FromToRotation(shin.position - thigh.position, towardKnee) * thigh.rotation;
                Vector3 towardFoot = Vector3.down + body.right * (side * 0.25f);
                shin.rotation = Quaternion.FromToRotation(foot.position - shin.position, towardFoot) * shin.rotation;
            }
        }

        [ContextMenu("Play Wave")]
        public void PlayWave()
        {
            if (Application.isPlaying && Character != null)
                Character.PlayWave();
        }
    }
}
