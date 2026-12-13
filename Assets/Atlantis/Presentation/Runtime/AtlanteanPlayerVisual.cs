using System;
using System.Collections.Generic;
using Atlantis.Persistence;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [DefaultExecutionOrder(125)] // Read the current vitals and excavation state before Animator evaluation.
    [DisallowMultipleComponent]
    public sealed class AtlanteanPlayerVisual : MonoBehaviour, IRiderVisual
    {
        public enum CharacterChoice { Male, Female, Nerisi, ReefKeeper }

        public const string CharacterArgument = "-atlantisCharacter";
        public const string HeadLayer = FirstPersonLook.CharacterHeadLayer;
        public const float EyeHeight = 1.055f;

        [SerializeField] private CharacterChoice defaultCharacter;
        [SerializeField] private AtlanteanCharacter male, female, nerisi, reefKeeper;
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
        private float bodyScale = 1f, supportOffset;
        private Vector3 eyeInBind;
        private bool? bubblePreview;
        private CharacterChoice gameplayBody;
        private readonly Dictionary<CharacterChoice, AtlanteanCharacter> instances = new();

        public AtlanteanCharacter Character { get; private set; }
        public CharacterChoice Selected { get; private set; }
        public Camera EyeCamera => firstPersonCamera;
        public Camera ReviewCamera { get; set; }

        public static Camera ResolveDisplayCamera(Camera camera) =>
            camera != null ? camera.GetComponentInParent<AtlanteanPlayerVisual>()?.ReviewCamera ?? camera : null;
        public AtlanteanCharacter NerisiPrefab => nerisi;
        public AtlanteanCharacter LegacyPrefab => gameplayBody == CharacterChoice.Female ? female : male;
        public bool IsMounted => excavation?.IsMounted == true;
        public float SeatedEyeHeight => Character != null
            ? (Character.EyesAboveHips + Character.SeatClearance) * bodyScale : 0.45f;
        public bool HasNerisi => nerisi != null;

        private const string ExplorerId = "nerisi-explorer", ReefId = "nerisi-reef-keeper";
        private static CharacterChoice? sessionChoice;

        public static CharacterChoice? RememberedChoice => sessionChoice ?? (SaveManager.ReadCharacterPreference() switch
        {
            ExplorerId => (CharacterChoice?)CharacterChoice.Nerisi,
            ReefId => CharacterChoice.ReefKeeper,
            _ => null
        });

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetSessionChoice() => sessionChoice = null;

        public static void ConfirmCharacter(CharacterChoice choice)
        {
            if (choice is not (CharacterChoice.Nerisi or CharacterChoice.ReefKeeper))
                throw new ArgumentOutOfRangeException(nameof(choice));
            sessionChoice = choice;
            SaveManager.WriteCharacterPreference(choice == CharacterChoice.ReefKeeper ? ReefId : ExplorerId);
        }

        public static CharacterChoice SelectCharacter(string[] args, CharacterChoice fallback)
        {
            int index = Array.IndexOf(args, CharacterArgument);
            if (index < 0 || index + 1 >= args.Length)
                return fallback;
            return args[index + 1]?.ToLowerInvariant() switch
            {
                "male" => CharacterChoice.Male,
                "female" => CharacterChoice.Female,
                "nerisi" => CharacterChoice.Nerisi,
                "reefkeeper" => CharacterChoice.ReefKeeper,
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

        public void ConfigureNerisi(AtlanteanCharacter prefab, AtlanteanCharacter reef = null)
        {
            nerisi = prefab;
            reefKeeper = reef;
        }

        private void Awake()
        {
            vitals = GetComponent<PlayerVitals>();
            swim = GetComponent<PlayerSwimController>();
            capsule = GetComponent<CharacterController>();
            excavation = GetComponent<ExcavationTool>();
            if (firstPersonCamera != null)
                eyeInBind = transform.InverseTransformPoint(firstPersonCamera.transform.position);
            gameplayBody = SelectCharacter(Environment.GetCommandLineArgs(),
                nerisi != null ? RememberedChoice ?? defaultCharacter : defaultCharacter);
            if (gameplayBody == CharacterChoice.ReefKeeper && reefKeeper == null)
                gameplayBody = CharacterChoice.Nerisi;
            if (gameplayBody == CharacterChoice.Nerisi && nerisi == null)
                gameplayBody = CharacterChoice.Male;
            SelectBody(gameplayBody);
            if (firstPersonCamera != null)
                firstPersonCamera.cullingMask &= ~LayerMask.GetMask(HeadLayer);
        }

        public void CompareLegacy(bool legacy) => SelectBody(legacy ?
            (gameplayBody == CharacterChoice.Female ? CharacterChoice.Female : CharacterChoice.Male) : CharacterChoice.Nerisi);

        public void RestoreBodyChoice() => SelectBody(gameplayBody);

        public void PreviewBubble(bool? on) => bubblePreview = on;

        private void SelectBody(CharacterChoice choice)
        {
            if (Character != null && Selected == choice)
                return;
            AtlanteanCharacter prefab = choice switch
            {
                CharacterChoice.Nerisi => nerisi,
                CharacterChoice.ReefKeeper => reefKeeper,
                CharacterChoice.Female => female,
                _ => male
            };
            if (prefab == null)
                return;

            AtlanteanCharacter previous = Character;
            if (!instances.TryGetValue(choice, out var instance) || instance == null)
            {
                instance = Instantiate(prefab, transform);
                instances[choice] = instance;
            }
            Character = instance;
            if (!Character.gameObject.activeSelf)
                Character.gameObject.SetActive(true);
            Selected = choice;
            float eyeHeight = Character.BindEyeHeight;
            bodyScale = 1f;
            Character.transform.localScale = prefab.transform.localScale;
            Character.transform.localRotation = prefab.transform.localRotation;
            if (firstPersonCamera != null)
            {
                // Fit the bind pose between the capsule sole and the existing first-person eyes.
                Vector3 eye = eyeInBind;
                float sole = capsule != null ? capsule.center.y - 0.5f * capsule.height : eye.y - eyeHeight;
                float scale = (eye.y - sole) / eyeHeight;
                Character.transform.localScale *= scale;
                Character.transform.localPosition = new Vector3(eye.x, sole, eye.z - Character.EyeOffset * scale);
                bodyScale = scale;
            }
            else if (capsule != null)
                Character.transform.localPosition = capsule.center - Vector3.up * (0.5f * capsule.height);
            if (equipmentVisual != null)
                equipmentVisual.AttachCharacter(Character);
            if (previous != null)
                previous.gameObject.SetActive(false);
            bodyPosition = Character.transform.localPosition;
            bodyRotation = Character.transform.localRotation;
            var rig = Character.Rig;
            if (Character.Nerisi != null)
            {
                var motion = Character.Nerisi;
                (hips, leftThigh, leftShin, leftFoot) = (motion.Hips, motion.LeftThigh, motion.LeftShin, motion.LeftFoot);
                (rightThigh, rightShin, rightFoot) = (motion.RightThigh, motion.RightShin, motion.RightFoot);
            }
            else if (rig != null && rig.isHuman)
            {
                hips = rig.GetBoneTransform(HumanBodyBones.Hips);
                leftThigh = rig.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
                leftShin = rig.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
                leftFoot = rig.GetBoneTransform(HumanBodyBones.LeftFoot);
                rightThigh = rig.GetBoneTransform(HumanBodyBones.RightUpperLeg);
                rightShin = rig.GetBoneTransform(HumanBodyBones.RightLowerLeg);
                rightFoot = rig.GetBoneTransform(HumanBodyBones.RightFoot);
            }
        }

        private void Update()
        {
            if (Character == null)
                return;
            var commands = excavation?.ExistingCompanions;
            var mount = commands?.MountedWhale?.transform ?? commands?.Mounted?.transform;
            var settings = vitals != null ? vitals.Vitals?.Settings : null;
            bool submerged = mount == null && settings != null && vitals.Depth > settings.surfaceRefillDepth;
            var motion = Character.Nerisi;
            if (motion?.IsPreviewing == true && (mount != null || vitals?.Vitals?.IsDead == true))
                motion.Preview(null);
            Character.transform.localRotation = mount != null
                ? Quaternion.Euler(0f, Mathf.DeltaAngle(transform.eulerAngles.y, mount.eulerAngles.y), 0f)
                : bodyRotation;
            bool firstPerson = mount == null && ReviewCamera == null && firstPersonCamera != null;
            if (motion != null)
                motion.LocalEye = firstPerson ? firstPersonCamera : null;
            if (firstPerson)
            {
                float lookDown = Mathf.Clamp01(-firstPersonCamera.transform.forward.y);
                float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.97f, lookDown));
                float level = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.6f, lookDown));
                // The short Nerisi arms cannot reach the old humanoid shift. Its broad front still stays behind the aim.
                bool snailGrip = excavation?.ActiveTool?.kind == ExcavationToolKind.Vacuum;
                float lean = motion != null ? (snailGrip ? 0.16f : 0.12f) : LevelLookBodyLean;
                float shift = motion != null ? 0.024f : SteepLookBodyShift;
                float collarClearance = motion != null && submerged && !snailGrip ? 0.055f * level : 0f;
                Character.transform.localPosition = bodyPosition + bodyScale *
                    (Vector3.forward * (lean * level - shift * steep) - Vector3.up * collarClearance);
            }
            if (mount != null)
                Character.transform.localPosition = Vector3.down * (0.5f * bodyScale);
            else if (!firstPerson)
                Character.transform.localPosition = bodyPosition;
            if (motion != null && mount == null)
            {
                float offset = !submerged ? FindSupportOffset() : 0f;
                supportOffset = Mathf.MoveTowards(supportOffset, offset, Time.deltaTime * 2f);
                Character.transform.position += Vector3.up * supportOffset;
            }
            else
                supportOffset = 0f;
            Vector3 eyes = firstPersonCamera != null ? firstPersonCamera.transform.position :
                Character.transform.TransformPoint(0f, EyeHeight, Character.EyeOffset);
            bool bubbleVisible = bubblePreview ?? (settings != null && eyes.y < settings.waterSurfaceY);
            if (Character.Bubble.activeSelf != bubbleVisible)
                Character.Bubble.SetActive(bubbleVisible);
            Vector3 velocity = swim != null ? swim.Velocity : Vector3.zero;
            if (motion != null)
                motion.Tick(submerged, velocity, swim != null && swim.IsSprinting, mount != null, transform.eulerAngles.y);
            else
                Character.SetLocomotion(submerged, velocity.sqrMagnitude > 0.04f);
            if (mount != null)
                Character.SetArms(AtlanteanCharacter.Arms.Free, allowRelease: false);
            else if (equipmentVisual != null && equipmentVisual.isActiveAndEnabled)
                equipmentVisual.PrepareCharacterPose();
            else
                Character.SetArms(Character.IsWaving ? AtlanteanCharacter.Arms.Wave : AtlanteanCharacter.Arms.Free);
        }

        private float FindSupportOffset()
        {
            if (capsule == null || !capsule.enabled)
                return 0f;
            // CharacterController keeps a skin gap above the deck while moving. Close it in the render rig.
            float verticalScale = transform.lossyScale.y;
            Vector3 sole = transform.TransformPoint(capsule.center - Vector3.up * (capsule.height * 0.5f));
            const float startHeight = 0.045f;
            return Physics.Raycast(sole + Vector3.up * startHeight, Vector3.down, out var hit,
                startHeight + capsule.skinWidth * verticalScale + 0.035f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && hit.normal.y >= 0.7f
                ? hit.point.y - sole.y : 0f;
        }

        private void LateUpdate()
        {
            bool mounted = IsMounted;
            float lookDown = firstPersonCamera != null && ReviewCamera == null ?
                Mathf.Clamp01(-firstPersonCamera.transform.forward.y) : 0f;
            Character?.Nerisi?.AfterAnimation(mounted, lookDown);
            if (!mounted || hips == null)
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
