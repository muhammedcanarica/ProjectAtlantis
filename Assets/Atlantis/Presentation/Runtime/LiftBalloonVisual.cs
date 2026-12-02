using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Lift bag on a load: inflates when attached, hangs on a visible line, and trails bubbles while rising.
    [DefaultExecutionOrder(180)]
    public sealed class LiftBalloonVisual : MonoBehaviour
    {
        internal static event System.Action<Vector3, bool> SoundRequested;

        [SerializeField] private Material ropeMaterial;
        [SerializeField] private Material bubbleMaterial;
        [SerializeField, Min(0.1f)] private float inflateSeconds = 0.8f;

        private SalvageObject load;
        private LineRenderer rope;
        private ParticleSystem bubbles;
        private SalvageRecord record;
        private Vector3 restPosition;
        private Quaternion restRotation;
        private Vector3 restScale;
        private float age, phase;
        private bool posed;
        private bool sawLift;

        public void Configure(Material rope, Material bubble)
        {
            ropeMaterial = rope;
            bubbleMaterial = bubble;
        }

        private void Awake()
        {
            load = GetComponentInParent<SalvageObject>();
            restRotation = transform.localRotation;
            restScale = transform.localScale;
            rope = gameObject.AddComponent<LineRenderer>();
            rope.sharedMaterial = ropeMaterial;
            rope.widthMultiplier = 0.04f;
            rope.positionCount = 3;
            rope.useWorldSpace = true;
            rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var host = new GameObject("Bubbles");
            host.transform.SetParent(transform, false);
            bubbles = host.AddComponent<ParticleSystem>();
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = bubbles.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            main.gravityModifier = -0.25f;
            main.startColor = new Color(0.85f, 0.95f, 1f, 0.7f);
            main.maxParticles = 80;
            ParticleSystem.ShapeModule shape = bubbles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.28f;
            ParticleSystem.EmissionModule emission = bubbles.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ColorOverLifetimeModule fade = bubbles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
            host.GetComponent<ParticleSystemRenderer>().sharedMaterial = bubbleMaterial;
        }

        private void OnEnable()
        {
            age = 0f;
            posed = false;
            record = load != null ? SalvageWorld.Find(load.gameObject.scene)?.Authority.Get(load.SalvageId) : null;
            sawLift = record?.Status == SalvageStatus.Lifting;
            rope.enabled = false;
            if (bubbleMaterial != null)
                bubbles.Play();
        }

        private void OnDisable()
        {
            if (posed)
                transform.localPosition = restPosition;
            transform.localRotation = restRotation;
            transform.localScale = restScale;
            rope.enabled = false;
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void LateUpdate()
        {
            if (load == null)
                return;
            record ??= SalvageWorld.Find(load.gameObject.scene)?.Authority.Get(load.SalvageId);
            bool lifting = record?.Status == SalvageStatus.Lifting;
            bool socketed = transform.parent != load.transform;
            bool surfaced = record?.Status == SalvageStatus.Surfaced || (socketed && record?.IsFloating == true && !lifting);
            bool inflatingOnAttach = lifting || (socketed && !surfaced);
            if (!posed)
            {
                // The gameplay component sets the bag's offset after Instantiate returns.
                restPosition = transform.localPosition;
                age = inflatingOnAttach ? 0f : inflateSeconds;
                phase = Time.time * 1.55f;
                posed = true;
                rope.enabled = ropeMaterial != null;
                if (inflatingOnAttach)
                    SoundRequested?.Invoke(transform.position, false);
            }

            age += Time.deltaTime;
            float fill = Mathf.Clamp01(age / Mathf.Max(0.1f, inflateSeconds));
            float scale = 0.15f + 0.34f * Stage(fill, 0f, 0.24f) + 0.32f * Stage(fill, 0.34f, 0.56f) +
                0.19f * Stage(fill, 0.67f, 1f);
            transform.localScale = Vector3.Scale(restScale, new Vector3(scale, Mathf.Lerp(0.24f, 1f, scale), scale));
            phase += Time.deltaTime * (lifting ? 2.1f : 1.55f);
            float sway = lifting ? 1f : 0.68f;
            float tension = lifting ? Stage(fill, 0.15f, 0.85f) : surfaced ? 0.35f : 0.7f;
            transform.localPosition = restPosition + new Vector3(Mathf.Sin(phase) * 0.075f * sway,
                -0.12f * (1f - tension), Mathf.Sin(phase * 0.73f) * 0.055f * sway);
            transform.localRotation = restRotation * Quaternion.Euler(3.5f * Mathf.Sin(phase * 0.73f) * sway, 0f,
                5f * Mathf.Sin(phase) * sway);

            Vector3 anchor = socketed ? transform.parent.position :
                load.transform.TransformPoint(restPosition - Vector3.up * 0.35f);
            Vector3 harness = transform.TransformPoint(Vector3.up * 0.02f);
            rope.SetPosition(0, anchor);
            rope.SetPosition(1, Vector3.Lerp(anchor, harness, 0.5f) +
                new Vector3(Mathf.Cos(phase) * 0.09f, -0.035f, Mathf.Sin(phase) * 0.05f) * (1f - tension));
            rope.SetPosition(2, harness);

            if (bubbleMaterial != null)
            {
                ParticleSystem.EmissionModule emission = bubbles.emission;
                emission.rateOverTime = lifting ? Mathf.Lerp(7f, 18f, fill) : socketed && fill < 1f ? 7f : 0f;
                if (sawLift && surfaced)
                    SurfaceBurst();
            }
            if (sawLift && surfaced)
                SoundRequested?.Invoke(transform.position, true);
            sawLift = lifting;
        }

        private void SurfaceBurst()
        {
            Vector3 center = transform.TransformPoint(Vector3.up * 0.85f);
            var emit = new ParticleSystem.EmitParams();
            for (int i = 0; i < 26; i++)
            {
                Vector3 scatter = Random.insideUnitSphere;
                emit.position = center + scatter * 0.38f;
                emit.velocity = Vector3.up * 0.9f + scatter * 0.75f;
                emit.startLifetime = Random.Range(0.23f, 0.7f);
                bubbles.Emit(emit, 1);
            }
        }

        private static float Stage(float fill, float start, float end) =>
            Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(start, end, fill));
    }
}
