using System;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    [DefaultExecutionOrder(125)] // Read the current vitals and excavation state before Animator evaluation.
    [DisallowMultipleComponent]
    public sealed class AtlanteanPlayerVisual : MonoBehaviour
    {
        public enum CharacterChoice { Male, Female }

        public const string CharacterArgument = "-atlantisCharacter";
        public const string HeadLayer = "AtlanteanHead";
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
        private Vector3 bodyPosition;
        private float bodyScale = 1f;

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
            Selected = SelectCharacter(Environment.GetCommandLineArgs(), defaultCharacter);
            Character = Instantiate(Selected == CharacterChoice.Female ? female : male, transform);
            if (firstPersonCamera != null)
            {
                // Fit the bind pose between the capsule sole and the existing first-person eyes.
                Vector3 eye = transform.InverseTransformPoint(firstPersonCamera.transform.position);
                float sole = capsule != null ? capsule.center.y - 0.5f * capsule.height : eye.y - EyeHeight;
                float scale = (eye.y - sole) / EyeHeight;
                Character.transform.localScale *= scale;
                Character.transform.localPosition = new Vector3(eye.x, sole, eye.z - Character.EyeOffset * scale);
                bodyScale = scale;
                firstPersonCamera.cullingMask &= ~LayerMask.GetMask(HeadLayer);
            }
            else if (capsule != null)
                Character.transform.localPosition = capsule.center - Vector3.up * (0.5f * capsule.height);
            if (equipmentVisual != null)
                equipmentVisual.AttachCharacter(Character);
            bodyPosition = Character.transform.localPosition;
        }

        private void Update()
        {
            var settings = vitals != null ? vitals.Vitals?.Settings : null;
            bool submerged = settings != null && vitals.Depth > settings.surfaceRefillDepth;
            if (firstPersonCamera != null)
            {
                float lookDown = Mathf.Clamp01(-firstPersonCamera.transform.forward.y);
                float steep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.6f, 0.97f, lookDown));
                float level = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.2f, 0.6f, lookDown));
                Character.transform.localPosition = bodyPosition +
                    Vector3.forward * (bodyScale * (LevelLookBodyLean * level - SteepLookBodyShift * steep));
            }
            Vector3 eyes = firstPersonCamera != null ? firstPersonCamera.transform.position :
                Character.transform.TransformPoint(0f, EyeHeight, Character.EyeOffset);
            bool bubbleVisible = settings != null && eyes.y < settings.waterSurfaceY;
            if (Character.Bubble.activeSelf != bubbleVisible)
                Character.Bubble.SetActive(bubbleVisible);
            Vector3 velocity = swim != null ? swim.Velocity : Vector3.zero;
            Character.SetLocomotion(submerged, velocity.sqrMagnitude > 0.04f);
            if (equipmentVisual != null && equipmentVisual.isActiveAndEnabled)
                equipmentVisual.PrepareCharacterPose();
            else
                Character.SetArms(Character.IsWaving ? AtlanteanCharacter.Arms.Wave : AtlanteanCharacter.Arms.Free);
        }

        [ContextMenu("Play Wave")]
        public void PlayWave()
        {
            if (Application.isPlaying && Character != null)
                Character.PlayWave();
        }
    }
}
