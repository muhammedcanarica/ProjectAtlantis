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

        private PlayerVitals vitals;
        private PlayerSwimController swim;
        private CharacterController capsule;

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
                // Align the bind-pose eyes to the existing pivot, independent of locomotion bob.
                Vector3 eye = transform.InverseTransformPoint(firstPersonCamera.transform.position);
                Character.transform.localPosition = eye - new Vector3(0f, EyeHeight, Character.EyeOffset);
                firstPersonCamera.cullingMask &= ~LayerMask.GetMask(HeadLayer);
            }
            else if (capsule != null)
                Character.transform.localPosition = capsule.center - Vector3.up * (0.5f * capsule.height);
            if (equipmentVisual != null)
                equipmentVisual.AttachCharacter(Character);
        }

        private void Update()
        {
            bool submerged = vitals != null && vitals.Vitals != null &&
                vitals.Depth > vitals.Vitals.Settings.surfaceRefillDepth;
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
