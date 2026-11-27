using Atlantis.Core;
using Atlantis.Player;
using UnityEngine;

namespace Atlantis.Presentation
{
    // Lift bag on a load: inflates when attached, hangs on a visible line, and trails bubbles while rising.
    public sealed class LiftBalloonVisual : MonoBehaviour
    {
        [SerializeField] private Material ropeMaterial;
        [SerializeField] private Material bubbleMaterial;
        [SerializeField, Min(0.1f)] private float inflateSeconds = 0.8f;

        private SalvageObject load;
        private LineRenderer rope;
        private ParticleSystem bubbles;
        private float age;

        public void Configure(Material rope, Material bubble)
        {
            ropeMaterial = rope;
            bubbleMaterial = bubble;
        }

        private void Awake()
        {
            load = GetComponentInParent<SalvageObject>();
            rope = gameObject.AddComponent<LineRenderer>();
            rope.sharedMaterial = ropeMaterial;
            rope.widthMultiplier = 0.04f;
            rope.positionCount = 2;
            rope.useWorldSpace = true;
            rope.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var host = new GameObject("Bubbles");
            host.transform.SetParent(transform, false);
            bubbles = host.AddComponent<ParticleSystem>();
            bubbles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = bubbles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = 2.5f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 0.8f);
            main.gravityModifier = -0.25f;
            main.startColor = new Color(0.85f, 0.95f, 1f, 0.7f);
            ParticleSystem.ShapeModule shape = bubbles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;
            host.GetComponent<ParticleSystemRenderer>().sharedMaterial = bubbleMaterial;
            bubbles.Play();
        }

        private void OnEnable()
        {
            age = 0f;
            transform.localScale = Vector3.one * 0.15f;
            AudioSource.PlayClipAtPoint(ProceduralAudio.Whoosh, transform.position, 0.6f);
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            float t = Mathf.Clamp01(age / inflateSeconds);
            // Overshoots a touch, then settles: reads as a bag filling with air.
            float scale = Mathf.Lerp(0.15f, 1f, 1f - Mathf.Pow(1f - t, 3f)) + Mathf.Sin(t * Mathf.PI) * 0.08f;
            transform.localScale = Vector3.one * scale;

            if (load != null)
            {
                rope.SetPosition(0, transform.position);
                rope.SetPosition(1, load.transform.position + Vector3.up * (transform.localPosition.y - 0.35f));
                SalvageRecord record = SalvageWorld.Find()?.Authority.Get(load.SalvageId);
                ParticleSystem.EmissionModule emission = bubbles.emission;
                emission.rateOverTime = record != null && record.Status == SalvageStatus.Lifting ? 18f : 1.5f;
            }
        }
    }
}
