using System;
using System.Linq;
using UnityEngine;

namespace Atlantis.Presentation
{
    public sealed class CharacterSelectionStage : MonoBehaviour
    {
        [SerializeField] private Camera stageCamera;
        [SerializeField] private AtlanteanCharacter character;
        [SerializeField] private Transform pivot;
        [SerializeField] private Light key;
        [SerializeField] private ParticleSystem celebration;
        [SerializeField] private float facing;
        [SerializeField] private NerisiClip reaction;

        private Animator rig;
        private SkinnedMeshRenderer eyes;
        private Transform[] flutter;
        private Quaternion[] unmodified;
        private int happy, surprised;
        private float idlePeriod, idleOffset, keyIntensity, yaw, happyWeight, surpriseWeight;
        private float reactionEnd;
        private bool restoreFlutter;
        private RenderTexture target;

        public RenderTexture Target => target;
        public AtlanteanPlayerVisual.CharacterChoice Choice => characterChoice;
        internal NerisiClip Reaction => reaction;
        internal Animator Rig => rig;

        public void Configure(Camera camera, AtlanteanCharacter model, Transform turntable, Light keyLight,
            ParticleSystem particles, float restAngle, NerisiClip social, AtlanteanPlayerVisual.CharacterChoice choice)
        {
            stageCamera = camera;
            character = model;
            pivot = turntable;
            key = keyLight;
            celebration = particles;
            facing = restAngle;
            reaction = social;
            characterChoice = choice;
        }

        [SerializeField] private AtlanteanPlayerVisual.CharacterChoice characterChoice;

        private void Awake()
        {
            rig = character.Rig;
            rig.updateMode = AnimatorUpdateMode.UnscaledTime;
            character.Bubble.SetActive(true);
            eyes = rig.GetComponentsInChildren<SkinnedMeshRenderer>()
                .First(renderer => NerisiMotion.FindExpression(renderer.sharedMesh, "Mutlu") >= 0);
            happy = NerisiMotion.FindExpression(eyes.sharedMesh, "Mutlu");
            surprised = NerisiMotion.FindExpression(eyes.sharedMesh, "Şaşkın");
            flutter = rig.GetComponentsInChildren<Transform>().Where(bone =>
                bone.name.StartsWith("Hair", StringComparison.OrdinalIgnoreCase) ||
                bone.name.StartsWith("Coral", StringComparison.OrdinalIgnoreCase) ||
                bone.name is "Lantern" or "Shell" or "Satchel" or "Hood" or "Head").ToArray();
            unmodified = new Quaternion[flutter.Length];
            keyIntensity = key.intensity;
            idlePeriod = reaction == NerisiClip.Wave ? 6.9f : 8.2f;
            idleOffset = reaction == NerisiClip.Wave ? 3.1f : 6.8f;
            yaw = facing;
            rig.Play(NerisiMotion.State(NerisiClip.Idle), 0, reaction == NerisiClip.Wave ? 0.22f : 0.69f);
        }

        public void Allocate(int width, int height)
        {
            if (target != null && target.width == width && target.height == height)
                return;

            Release();
            target = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32)
            {
                name = name + " Preview",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            target.Create();
            stageCamera.targetTexture = target;
            stageCamera.aspect = (float)width / height;
            stageCamera.enabled = true;
        }

        public void Release()
        {
            stageCamera.enabled = false;
            stageCamera.targetTexture = null;
            if (target == null)
                return;

            target.Release();
            Destroy(target);
            target = null;
        }

        public void Celebrate()
        {
            AnimationClip clip = Array.Find(rig.runtimeAnimatorController.animationClips, item => item.name == reaction.ToString());
            reactionEnd = Time.unscaledTime + clip.length - 0.12f;
            rig.CrossFadeInFixedTime(NerisiMotion.State(reaction), 0.16f, 0, 0);
            celebration.Clear();
            celebration.Play();
            celebration.Emit(22);
        }

        public void Rest()
        {
            if (reactionEnd <= 0)
                return;

            reactionEnd = 0;
            rig.CrossFadeInFixedTime(NerisiMotion.State(NerisiClip.Idle), 0.24f, 0);
        }

        public void Frame(float cameraCentre, float focus, float dive, Vector2 parallax, float dt)
        {
            float clock = Time.unscaledTime;
            if (reactionEnd > 0 && clock >= reactionEnd)
                Rest();

            float response = 1f - Mathf.Exp(-dt * 6f);
            yaw = Mathf.Lerp(yaw, Mathf.Lerp(facing, facing * 0.16f, focus) + parallax.x * 1.6f, response);
            pivot.localRotation = Quaternion.Euler(0, yaw, 0);
            key.intensity = keyIntensity * (1f + 0.29f * focus + 0.12f * dive);

            float zoom = 1f - 0.047f * focus - 0.155f * dive;
            float distance = 3.70f * zoom;
            float height = 0.695f + 0.035f * focus + dive * 0.18f;
            float sway = (parallax.x * 0.035f + Mathf.Sin(clock * 0.31f + idleOffset) * 0.021f) * (1f - dive);
            stageCamera.transform.localPosition = new Vector3(sway, height + parallax.y * 0.032f, distance);
            stageCamera.transform.localRotation = Quaternion.Euler(3.2f + 0.85f * dive, 180f, 0f);
            float sensorAspect = stageCamera.sensorSize.x / stageCamera.sensorSize.y;
            float shift = -cameraCentre * stageCamera.aspect / sensorAspect;
            stageCamera.lensShift = new Vector2(shift + 0.018f * dive * Mathf.Sign(facing), 0.018f);

            float phase = Mathf.Repeat(clock + idleOffset, idlePeriod);
            float expression = Mathf.SmoothStep(0, 1, phase / 0.26f) *
                               (1f - Mathf.SmoothStep(0, 1, (phase - 0.71f) / 0.36f));
            float delight = reactionEnd > clock ? 86f : Mathf.Max(13f * focus, expression * 43f);
            happyWeight = Mathf.Lerp(happyWeight, delight, response);
            surpriseWeight = Mathf.Lerp(surpriseWeight,
                reactionEnd > clock || reaction == NerisiClip.Wave ? 0f : expression * 27f, response);
        }

        private void Update()
        {
            if (!restoreFlutter)
                return;

            for (int i = 0; i < flutter.Length; i++)
                flutter[i].localRotation = unmodified[i];
            restoreFlutter = false;
        }

        private void LateUpdate()
        {
            eyes.SetBlendShapeWeight(happy, happyWeight);
            if (surprised >= 0)
                eyes.SetBlendShapeWeight(surprised, surpriseWeight);

            for (int i = 0; i < flutter.Length; i++)
            {
                Transform bone = flutter[i];
                unmodified[i] = bone.localRotation;
                float motion = Mathf.Sin(Time.unscaledTime * 1.19f + i * 0.71f + idleOffset) * (bone.name == "Head" ? 0.55f : 1.8f);
                bone.localRotation *= Quaternion.Euler(motion * 0.5f, 0, motion);
            }
            restoreFlutter = true;
        }

        private void OnDisable()
        {
            Update();
            Release();
        }
    }
}
